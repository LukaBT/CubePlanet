namespace CubePlanet;

/// <summary>
/// How a room on a planet or a moon loses its heat (rooms on vessels: <see cref="GasRooms.HullU"/>, with what air outside does to it). Through every face of its walls, block by block outward:
/// <list type="bullet">
/// <item><b>Into the wall</b> from the room's air (8 W/m^2 K; in a vacuum only what it radiates).</item>
/// <item><b>Through each block</b> by what it is made of: a metre of steel lets 40 W/m^2 through a kelvin, stone and concrete 1.6, wood 0.15, ice 2.2, sand and soil 0.7, regolith 0.1, insulation
/// 0.035. A wall two blocks thick holds twice as well.</item>
/// <item><b>Out of it</b> into the air: by how dense the air is (Earth 10 W/m^2 K, Mars's thin air 1, Titan's 21) and by what it radiates at the temperature outside; into a lake 300. In a vacuum
/// only radiation: a habitat on the Moon cools slowly however cold the night.</item>
/// <item><b>Into the ground</b>, where solid goes on for more than six blocks (a room dug in): to the ground's own temperature there.</item>
/// </list>
/// The temperature outside is the place's own (<see cref="Climate"/>): day and night, season, latitude. Sunlight on the roof is not counted.
/// </summary>
public static class WallHeat
{
    const double Sigma = 5.670374e-8, Deep = 6;
    static double[] k;
    /// <summary>W/m K of a block's stuff (a metre of it: W/m^2 K).</summary>
    public static double K(int id)
    {
        if (k == null || k.Length != DEFS.Length)
        {
            var a = new double[DEFS.Length];
            for (int i = 1; i < a.Length; i++)
            {
                if (DEFS[i] is not { } d) continue; string n = d.IdName ?? ""; bool Has(params string[] s) => s.Any(n.Contains);
                a[i] = Has("insulation") ? .035 : Has("wool") ? .04 : Has("glass", "window") ? 1 : Has("snow") ? .25 : Has("ice") ? 2.2 : Has("regolith") && !Has("brick") ? .1 : Has("plank", "log", "wood", "door", "bed") ? .15
                     : Has("steel", "iron", "copper", "alumin", "titanium", "nickel", "metal", "tank", "hull", "reactor", "battery", "pipe") ? 40 : Has("sand", "dirt", "gravel", "clay", "grass", "podzol", "ash", "mud", "tholin") ? .7 : d.Mass < 700 ? .2 : 1.6;
            }
            k = a;
        }
        return id > 0 && id < k.Length ? k[id] : 1;
    }
    /// <summary>Out of a wall into what is outside it (W/m^2 K): moving air by how dense it is, and what radiates away at that temperature.</summary>
    public static double Out(Atmosphere.Air a, double t) => (a.IsVacuum ? 0 : 10 * Math.Clamp(Math.Sqrt(a.Density / 1.2), .05, 3)) + 4 * .9 * Sigma * t * t * t;

    /// <summary>Looks at its walls again: W/K to the outside air and to the ground, and the ground's temperature. False: a wall is in land not loaded (it stays as it was).</summary>
    public static bool Survey(GasRoom r)
    {
        if (r.Cells is not { } c || !r.Valve.Loaded) return false; var air = Atmosphere.Outside(r.Valve); double tOut = GasRooms.OutsideT(r.Valve), hOut = Out(air, tOut), hIn = r.Bar > .05 ? 8 : 4 * .9 * Sigma * Math.Pow(r.Temp, 3);
        double toAir = 0, toGround = 0;
        foreach (var w in c.Walls)
        {
            if (w.InCore) continue; if (!w.Loaded) return false;
            for (int d = 0; d < 6; d++)
            {
                if (!w.TryStep(d, out var n, out _) || !c.List.Contains(n)) continue; // a face of the wall the room touches; the heat goes on the other way
                int o = d ^ 1; double R = 1 / hIn; var cur = w; bool done = false;
                for (int i = 0; i < Deep && !done; i++)
                {
                    int id = cur.Id; R += (AIRT[id] ? 1 : .1) / K(id);
                    if (!cur.TryStep(o, out var next, out _)) { toAir += 1 / (R + 1 / hOut); done = true; break; }
                    if (next.InCore) break; if (!next.Loaded) return false;
                    if (c.List.Contains(next)) { done = true; break; } // the room again on the other side: a wall within it
                    int ni = next.Id; if (ni == 0 || !LIQ[ni] && !AIRT[ni] && DEFS[ni]?.Mass < 300) { toAir += 1 / (R + 1 / hOut); done = true; break; }
                    if (LIQ[ni]) { toAir += 1 / (R + 1 / 300.0); done = true; break; }
                    cur = next;
                }
                if (!done) toGround += 1 / (R + 1.5 / K(cur.Id));
            }
        }
        V3 v = r.Valve.Center; r.UAir = toAir; r.UGround = toGround; r.TGround = toGround > 0 ? Climate.At(v - M.Nrm(v) * Deep).T : tOut; r.Surveyed = Kinetics.Clock; return true;
    }
}
