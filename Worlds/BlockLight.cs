namespace CubePlanet;

/// <summary>The cells block light spreads through, as <see cref="BlockLight"/> sees them: a planet chunk's window (Mesher: an array round the
/// chunk being meshed) or a vessel's light field (VesselLight: its chunks of levels, a ring's band wrapping round).</summary>
public interface ILightCells<C> where C : struct
{
    /// <summary>The cell is in the space being lit (the planet's window).</summary>
    bool Ok(in C c);
    C Next(in C c, int face);
    /// <summary>Light passes it (<see cref="BlockLight.Pass"/> of its block).</summary>
    bool Pass(in C c);
    int Get(in C c);
    void Set(in C c, int level);
}

/// <summary>
/// Block light (lamps, sea lanterns, lava), the same on the planet (Mesher) and on vessels (VesselLight): a light of level L lights its own
/// cell L and each cell one less a block away through cells light passes (<see cref="Pass"/>), the brightest way in. Before, each had its
/// own rule of what light passes (the planet's anything not opaque, through plates and walls; a vessel's not opaque and not airtight, so
/// not through glass either) and its own flood. Each keeps how it stores and when it works the light out (the planet a window round each
/// chunk it meshes; a vessel a field kept up to date edit by edit), and calls <see cref="Spread"/> to flood it.
/// </summary>
public static class BlockLight
{
    /// <summary>Light passes a cell of block <paramref name="id"/>: air, glass and ice, a block neither opaque nor airtight (a plant, a
    /// fence); not an opaque block, nor one that seals (a floor plate, a wall: solid, though not a whole cube).</summary>
    public static bool Pass(int id) => id == 0 || OPQ[id] == 0 && (!AIRT[id] || TGR[id] >= 2);

    /// <summary>From the cells in <paramref name="q"/> (each already at its level), light spreads on: a cell light passes, darker than one
    /// less than its neighbour's, takes that, and spreads on in turn.</summary>
    public static void Spread<C, G>(ref G g, Queue<C> q) where C : struct where G : struct, ILightCells<C>
    {
        while (q.Count > 0)
        {
            var c = q.Dequeue(); int lv = g.Get(c) - 1; if (lv <= 0) continue;
            for (int k = 0; k < 6; k++)
            {
                var n = g.Next(c, k);
                if (!g.Ok(n) || g.Get(n) >= lv || !g.Pass(n)) continue;
                g.Set(n, lv); q.Enqueue(n);
            }
        }
    }
}
