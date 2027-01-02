namespace CubePlanet;

/// <summary>
/// Ladders on the ground (aboard a vessel: <see cref="Riding.OnLadder(Vessel, V3)"/>): walking against one or the jump key climbs it, sneak goes down, letting go of everything one hangs there; a step away from it lets go. It works wherever a ladder can
/// be put: on a house, down a shaft, in the core, on a moon.
/// </summary>
public static class Ladders
{
    /// <summary>How far past the body's side a rung is reached (m), and how much of the way one walks has to go against it to climb.</summary>
    public const double Reach = .35, Push = .3;
    static int id = -2; static int Id => id != -2 ? id : id = GameAssets.BlockReg.Has("ladder") ? GameAssets.BlockReg.Id("ladder") : -1;

    /// <summary>Is a ladder within reach of someone whose feet are at p? toward: the way to it, level (nothing: one stands in it).
    /// rising: one climbs it now: over its top end the feet still find it, so that one gets over the edge.</summary>
    public static bool At(V3 p, V3 up, out V3 toward, bool rising = false)
    {
        toward = default; if (Id <= 0) return false; double best = PlayerPhysics.HW + Reach; bool any = false; var (tu, tv) = GridAx(p, up);
        foreach (double h in stackalloc[] { .1, .9, 1.6, -.25 })
        {
            if (h < 0 && (!rising || any)) break;
            V3 q = p + up * h; for (int i = 0; i < 5; i++)
            {
                V3 s = i == 0 ? q : q + (i < 3 ? tu : tv) * ((i & 1) != 0 ? best : -best); if (GetAt(s.X, s.Y, s.Z) != Id || !BlockPos.TryAt(s.X, s.Y, s.Z, out var c)) continue;
                // how far off its rungs are: the box it is picked by, in its cell
                var (ax, ay, az) = c.Axes(); V3 d = q - c.Center; var b = BlockBox.Bounds(SelectionOf(Id, c.State)); double x = M.Dot(d, ax) + .5, z = M.Dot(d, az) + .5, ox = Math.Clamp(x, b.X0, b.X1) - x, oz = Math.Clamp(z, b.Z0, b.Z1) - z, far = Math.Sqrt(ox * ox + oz * oz);
                if (far > best + 1e-9 || any && far >= best) continue; any = true; best = far; V3 to = ax * ox + az * oz; toward = far > .02 ? M.Nrm(to) : default;
            }
        }
        return any;
    }
    /// <summary>Does one hold on? Standing on the ground only to go up it (walking past a ladder is walking); in the air unless one steps away from it.</summary>
    public static bool Holds(bool ground, V3 walk, V3 toward, bool jump, bool sneak) { double to = M.Dot(walk, toward); return ground ? jump || to > Push : sneak || jump || to > -Push; }
}
