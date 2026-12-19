namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Planets from their values (PlanetDef, Universe) and the ground made of them (terrain version 3).</summary>
    static void PlanetTest()
    {
        try
        {
            // ---- the rules against the planets there are: from mass, iron, distance and air alone
            var sun = Universe.Planets(1, 0); (string name, double km, double g, double c)[] real = { ("Mercury", 2440, 3.70, 167), ("Venus", 6052, 8.87, 464), ("Earth", 6371, 9.81, 15), ("Mars", 3390, 3.72, -63) }; bool near = true; string said = "";
            foreach (var (name, km, g, c) in real) { var p = sun.First(q => q.Name == name); double k = p.RadiusE * 6371; near &= Math.Abs(k / km - 1) < .12 && Math.Abs(p.Gravity / g - 1) < .2 && Math.Abs(p.Temp - 273.15 - c) < 12; said += $"{name} {k:0} km, {p.Gravity:0.0} m/s2, {p.Temp - 273.15:0} C (really {km}, {g:0.0}, {c}); "; }
            var e = sun[2]; Check(near && e.Life && e.Plates && !sun[1].Plates && sun[0].Bar == 0 && sun[3].Look == PlanetLook.Desert && sun[1].Look == PlanetLook.Hothouse, "planets from their values: " + said + "only Earth has plates and life, Mercury no air");
            Check(Math.Abs(e.Mountains * e.High - 1920) < 2 && Math.Abs(e.GameRadius - 300000) < 1 && Math.Abs(e.GameYear / 86400 - 79.26) < .05 && sun[3].Volcanoes is > 18000 and < 26000, $"Earth in the game: {e.GameRadius:0} m, mountains to {e.Mountains * e.High:0} m, its sun {e.GameDistanceKm:N0} km off, a year of {e.GameYear / 86400:0.0} days; Mars's volcanoes to {sun[3].Volcanoes / 1000:0} km (Olympus Mons: 22)");

            // ---- the same values, the same planet, however they came; another seed, another
            World.InitWorldData(300000, 1337, 3); long a = PlanetMap.Print(); var saved = PlanetDef.Load(System.Text.Json.Nodes.JsonNode.Parse(World.Planet.Save().ToJsonString())); World.InitWorldData(1, 2, 3, saved); long b = PlanetMap.Print(); double g0 = PlanetBody.Surface;
            World.InitWorldData(0, 0, 3, e with { Seed = 1337 }); long c2 = PlanetMap.Print(); World.InitWorldData(0, 0, 3, e with { Seed = 1338 }); long d = PlanetMap.Print(); World.InitWorldData(0, 0, 3, e with { Seed = 1337, Water = .6 }); long dry = PlanetMap.Print();
            Check(a == b && a == c2 && a != d && a != dry && g0 == 9.81 && Atmosphere.Own != null, "the same values give the same ground (by radius and seed, saved and loaded, as planet 3 of the Sun), another seed or less water another");

            // ---- Earth: how much is sea, how high it is, its rivers
            World.InitWorldData(300000, 1337, 3); int n = 40000, wet = 0; double ga = Math.PI * (3 - Math.Sqrt(5)), land = 0, top = 0, deep = 0; object gate = new();
            Parallel.For(0, n, i => { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y); TerrainGen.Terrain(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i), 31); lock (gate) { if (TerrainGen.gH < 0) { wet++; deep += TerrainGen.gH; } else { land += TerrainGen.gH; top = Math.Max(top, TerrainGen.gH); } } });
            double sea = wet * 100.0 / n; land /= n - wet; deep /= wet; Check(Math.Abs(sea - 71) < 2 && land is > 100 and < 260 && top is > 900 and < 1960 && -deep is > 600 and < 1000 && Rivers.Count > 20000, $"this Earth: {sea:0.0} % sea (71), {-deep:0} m deep on average (800), land {land:0} m high on average (182), the highest of {n} places {top:0} m, {Rivers.Count} reaches of rivers, the longest {Rivers.LongestKm:0} km");
            int walls = 0, lakes = 0; long cols = 0; foreach (var (bb, f, x, z) in TerrainAudit.Places(36)) { var s = TerrainAudit.Look(bb, f, x, z); walls += s.Walls; lakes += s.Lake; cols += 320 * 320; } Check(walls == 0 && lakes > 500, $"36 places, {cols / 1e6:0.0} million columns: {lakes} of river and lake, {walls} blocks of water standing against air");

            // ---- made of blocks high up: ground where it says, caves only near it, stone below, nothing over it
            V3 hi = new(); double best = 0; for (int i = 0; i < n; i++) { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y); TerrainGen.Terrain(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i), 200); if (TerrainGen.gH > best) { best = TerrainGen.gH; hi = new V3(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i)); } }
            TerrainGen.Terrain(hi.X, hi.Y, hi.Z, 0); V3 at = hi * (World.R + TerrainGen.gH); int bi = BlockAccess.P2b(at.X, at.Y, at.Z), ff = BlockAccess.PF, cx = BlockAccess.PX >> 5, cy = BlockAccess.PY >> 5, cz = BlockAccess.PZ >> 5; var B = World.bands[bi]; var col = Columns.ColsOf(B, ff, cx, cz); int wrong = 0, air = 0, solid = 0;
            for (int dy = -8; dy <= 2; dy++)
            {
                var ch = new Chunk { key = BlockAccess.ck(bi, ff, cx, cy + dy, cz), band = bi, face = ff, cx = cx, cy = cy + dy, cz = cz }; ChunkGenerator.Ensure(ch); double r0 = B.inner + (cy + dy) * 32;
                for (int i = 0; i < 1024; i += 7) for (int y = 0; y < 32; y++) { double s = World.R + col.h[i] - (r0 + y + .5); int id = ch.d[i + 1024 * y]; if (s < -40 && id != 0 || s > World.CAVB && id == 0) wrong++; if (s is > 3 and < 100) { if (id == 0) air++; else solid++; } }
                if (Columns.Nothing(B, ff, cx, cy + dy, cz) && r0 + 32 > World.R + col.lo - World.CAVB && r0 < World.R + col.hi) wrong += 1000;
            }
            Check(best > 700 && wrong == 0 && solid > air * 2, $"a mountain of {TerrainGen.gH:0} m in blocks: air over it, rock in it with caves in its upper hundred metres ({air * 100.0 / (air + solid):0} %), solid below");

            // ---- any planet the universe makes: all of them have ground, within what rock bears, and none falls over
            var looks = new Dictionary<PlanetLook, int>(); int made = 0, badH = 0; var said2 = new List<string>();
            for (int st = 1; st < 60 && made < 30; st++) foreach (var p in Universe.Planets(7, st))
                {
                    if (p.Kind == PlanetKind.Gas || made >= 30 || looks.GetValueOrDefault(p.Look) >= 8) continue; World.InitWorldData(0, 0, 3, p); made++; looks[p.Look] = looks.GetValueOrDefault(p.Look) + 1; double most = World.HMAX;
                    Parallel.For(0, 1500, i => { double y = 1 - 2 * (i + .5) / 1500, q = Math.Sqrt(1 - y * y); TerrainGen.Terrain(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i), 31); if (!double.IsFinite(TerrainGen.gH) || TerrainGen.gH > most || TerrainGen.gT <= 0 || p.Sea == 0 && TerrainGen.gH < 1.4) Interlocked.Increment(ref badH); });
                }
            Check(made == 30 && badH == 0 && looks.Count >= 4, $"{made} planets of other stars made: {string.Join(", ", looks.Select(q => $"{q.Value} {q.Key.ToString().ToLowerInvariant()}"))}; {badH} places without proper ground");
            // ---- a world on Mars saved and opened again is on Mars; one of before, on the Earth of its radius
            {
                string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_mars"); if (Directory.Exists(dir)) Directory.Delete(dir, true); World.InitWorldData(0, 0, 3, sun[3]); long m0 = PlanetMap.Print(); WorldSave.SaveTo(dir, "mars"); var j = WorldSave.ReadInfo(dir); World.InitWorldData(1200, 5, 1);
                World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); long m1 = PlanetMap.Print(); bool same = m0 == m1 && World.Planet == sun[3] && Math.Abs(PlanetBody.Surface - sun[3].Gravity) < 1e-12 && Atmosphere.Planet.Bar == sun[3].Bar; Directory.Delete(dir, true);
                j["terrain"] = 2; World.InitWorldData(1200, 1337, WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); Check(same && World.Planet.IsEarth && World.TerrainV == 2 && PlanetBody.Surface == 9.81 && Atmosphere.Own == null, "a world on Mars saved and opened again: the same ground, gravity and air; a world of terrain version 2 is on Earth as it was");
            }
            World.InitWorldData(0, 0, 3, sun[3]); Check(Math.Abs(PlanetBody.Gravity(World.R) - sun[3].Gravity) < 1e-9 && Math.Abs(PlayerPhysics.GravK(World.R) * 9.81 - sun[3].Gravity) < 1e-9 && Atmosphere.Outside(World.R).Bar is > .004 and < .008, $"standing on Mars: {PlayerPhysics.GravK(World.R) * 9.81:0.00} m/s2, {Atmosphere.Outside(World.R).Bar:0.0000} bar of carbon dioxide at {Atmosphere.Planet.T - 273.15:0} C");
        }
        finally { World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
