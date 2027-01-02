namespace CubePlanet;

/// <summary>--places [--planet NAME] [--near LAT,LON]: the villages, ruins and wrecks nearest to a place (without one: where one begins), a few of each kind with their biome, for looking at them (a bench's at=LAT,LON).</summary>
public static class WorldPlaces
{
    /// <summary>The buildings round a direction, so many 96 m squares each way, the nearest first.</summary>
    internal static List<(Feat f, int band, int face, V3 at, string biome, double away)> Round(V3 d, int squares)
    {
        var l = new List<(Feat, int, int, V3, string, double)>(); d = M.Nrm(d); V3 p = d * (World.R + 1); int b = BlockAccess.P2b(p.X, p.Y, p.Z), f = BlockAccess.PF, qx = BlockAccess.PX / 96, qz = BlockAccess.PZ / 96; var B = World.bands[b];
        for (int a = -squares; a <= squares; a++) for (int c = -squares; c <= squares; c++) if (qx + a >= 0 && qz + c >= 0 && StructAt(B, f, qx + a, qz + c) is { } F) { V3 t = GpA(f, -Math.PI / 4 + (F.z + .5) * B.d, -Math.PI / 4 + (F.x + .5) * B.d, 1); ColT(B, f, F.x, F.z); l.Add((F, b, f, M.Nrm(t) * (World.R + gH), TerrainGen.BNM[gB], (M.Nrm(t) - d).Len * World.R)); }
        return l.OrderBy(q => q.Item6).ToList();
    }
    public static void Run(string planet, string near)
    {
        World.InitWorldData(0, 0, Universe.Find(planet, out _)); var at = near?.Split(',').Select(q => double.Parse(q, System.Globalization.CultureInfo.InvariantCulture) / 57.29578).ToArray(); var all = Round(at == null ? new V3(Camera.C.x, Camera.C.y, Camera.C.z) : OrbitPlan.Dir(at[0], at[1]), 80); Console.WriteLine($"PLACES {all.Count} within 8 km");
        foreach (var g in all.GroupBy(q => q.f.what).OrderBy(g => g.Key)) foreach (var q in g.GroupBy(q => q.biome).SelectMany(h => h.Take(2))) Console.WriteLine($"  {g.Key,-22} {q.biome,-18} {OrbitPlan.Lat(M.Nrm(q.at)) * 57.29578:0.0000},{OrbitPlan.Lon(M.Nrm(q.at)) * 57.29578:0.0000}  {q.away / 1000:0.0} km, {g.Count()} of them");
    }
}
