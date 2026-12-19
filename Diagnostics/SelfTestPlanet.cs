namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Planets from their values (PlanetDef, Universe) and the ground made of them (terrain version 3).</summary>
    static void PlanetTest()
    {
        try
        {
            // ---- the rules against the planets there are: from mass, iron, distance and air alone
            var sun = Universe.Planets(1, Universe.Sun); (string name, double km, double g, double c)[] real = { ("Mercury", 2440, 3.70, 167), ("Venus", 6052, 8.87, 464), ("Earth", 6371, 9.81, 15), ("Mars", 3390, 3.72, -63) }; bool near = true; string said = "";
            foreach (var (name, km, g, c) in real) { var p = sun.First(q => q.Name == name); double k = p.RadiusE * 6371; near &= Math.Abs(k / km - 1) < .12 && Math.Abs(p.Gravity / g - 1) < .2 && Math.Abs(p.Temp - 273.15 - c) < 12; said += $"{name} {k:0} km, {p.Gravity:0.0} m/s2, {p.Temp - 273.15:0} C (really {km}, {g:0.0}, {c}); "; }
            var e = sun[2]; Check(near && e.Life && e.Plates && !sun[1].Plates && sun[0].Bar == 0 && sun[3].Look == PlanetLook.Desert && sun[1].Look == PlanetLook.Hothouse, "planets from their values: " + said + "only Earth has plates and life, Mercury no air");
            Check(Math.Abs(e.Mountains * e.High - 1920) < 2 && Math.Abs(e.GameRadius - 300000) < 1 && Math.Abs(e.GameYear / 86400 - 79.26) < .05 && sun[3].Volcanoes is > 18000 and < 26000, $"Earth in the game: {e.GameRadius:0} m, mountains to {e.Mountains * e.High:0} m, its sun {e.GameDistanceKm:N0} km off, a year of {e.GameYear / 86400:0.0} days; Mars's volcanoes to {sun[3].Volcanoes / 1000:0} km (Olympus Mons: 22)");

            // ---- the universe: home, where stars are, moons
            {
                int bad = 0; var clock = System.Diagnostics.Stopwatch.StartNew(); var gates = new object(); double worst = 0, sumG = 0; const int many = 3000; Parallel.For(0, many, u => { var h = Universe.Home(u); bool ok = h.Life && h.Sea is > .3 and < .9 && h.Gravity is > 6 and < 13 && h.At.Star == 0 && Universe.Find(u.ToString(), out _) == h && Universe.Find(h.At.Text, out _) == h; lock (gates) { if (!ok) bad++; worst = Math.Max(worst, h.Unlike); sumG += h.Gravity; } });
                double took = clock.Elapsed.TotalMilliseconds; World.InitWorldData(0, 0, 3, Universe.Home(414)); double o2 = Atmosphere.Outside(World.R + 300).O2Bar;
                Check(bad == 0 && o2 > Breathing.LowO2 && Universe.Home(414) != Universe.Home(415) && Universe.Planets(414, 0).SequenceEqual(Universe.Planets(414, 0)), $"{many} universes: star 0 of every one has a living home with land and sea ({sumG / many:0.0} m/s2 on average), by its number alone always the same ({took / many:0.00} ms each); 414's, with {o2:0.00} bar of oxygen 300 m up, is {Universe.Home(414).Text}");
                long off = 0; for (long c = 0; c < 300000; c++) { var (x, y, z) = Universe.CubeOf(c); if (Universe.CubeNumber(x, y, z) != c) off++; } var rnd = new Random(5); for (int i = 0; i < 100000; i++) { long c = rnd.NextInt64(Universe.MaxStar / Universe.PerCube); var (x, y, z) = Universe.CubeOf(c); if (Universe.CubeNumber(x, y, z) != c) off++; }
                int miss = 0; double next = 0; for (int i = 0; i < 40; i++) { var from = Universe.Where(414, rnd.Next(500)); var close = Universe.Near(414, from, 12); var all = Enumerable.Range(0, 4 * 729).Select(s => (long)s).Where(s => (Universe.Where(414, s) - from).Len <= 12).ToHashSet(); if (!all.SetEquals(close.Select(q => q.star))) miss++; next += close[1].ly / 40; }
                Check(off == 0 && miss == 0 && next is > 2.6 and < 4.4, $"400,000 cubes of space to their numbers and back ({off} wrong); the stars near 40 places are the ones of the whole list ({miss} wrong), the next star {next:0.0} light years off on average (round the Sun: 3.5)");
                int moons = 0, astray = 0, gasP = 0, rockP = 0, gasM = 0, rockM = 0; var shapes = new int[3]; double small = 1e9, large = 0;
                for (long s = 0; s < 1500; s++) foreach (var p in Universe.Planets(414, s))
                    {
                        var l = Universe.Moons(p); if (p.Kind == PlanetKind.Gas) { gasP++; gasM += l.Count; } else { rockP++; rockM += l.Count; } double hill = p.Distance * 149.598e6 * (1 - p.Oval) * Math.Cbrt(p.Mass / (3 * p.Star.Mass * 332946)), last = p.RadiusE * 6371 * 2.2;
                        foreach (var m in l) { moons++; shapes[(int)m.Shape]++; small = Math.Min(small, m.Body.GameRadius); large = Math.Max(large, m.Body.GameRadius); if (m.Km * (1 - m.Oval) < last || m.Km * (1 + m.Oval) > hill * .5 || m.Body.Mass > p.Mass * .05 || m.Body.At.Moon != l.IndexOf(m) + 1 || !double.IsFinite(m.Body.Temp + m.Body.Gravity + m.GameReachKm) || m.GameReachKm * 1000 < m.Body.GameRadius * .5 && m.Shape == MoonShape.Round) astray++; last = m.Km * (1 + m.Oval); }
                    }
                Check(astray == 0 && shapes.All(q => q > 50) && gasM > gasP && rockM > rockP / 10, $"{moons} moons of 1,500 stars ({gasM / (double)gasP:0.0} a giant, {rockM / (double)rockP:0.00} another planet): {shapes[0]} round, {shapes[1]} lumpy, {shapes[2]} loose rocks, {small:0} m to {large / 1000:0} km; {astray} out of their planet's hold or in each other's way");
                var ours = Enumerable.Range(0, 8).SelectMany(i => Universe.Moons(sun[i])).ToDictionary(m => m.Body.Name); var mo = ours["Moon"]; bool right = true; string told = ""; foreach (var (name, km, g) in new[] { ("Moon", 1737.0, 1.62), ("Io", 1821, 1.80), ("Europa", 1561, 1.31), ("Ganymede", 2634, 1.43), ("Callisto", 2410, 1.24), ("Titan", 2575, 1.35), ("Triton", 1353, .78) }) { var m = ours[name].Body; right &= Math.Abs(m.RadiusE * 6371 / km - 1) < .12 && Math.Abs(m.Gravity / g - 1) < .22; told += $"{name} {m.RadiusE * 6371:0} km, {m.Gravity:0.00} m/s2 (really {km}, {g:0.00}); "; }
                Check(right && ours.Count == 22 && Math.Abs(mo.GameMonth / 86400 - 5.93) < .03 && Math.Abs(mo.GameKm - 18101) < 1 && ours["Phobos"].Shape == MoonShape.Lumpy && ours["Mimas"].Shape is MoonShape.Lumpy && mo.Shape == MoonShape.Round && ours["Titan"].Body.Bar > 1 && mo.Body.Bar == 0, told + $"the Moon {mo.GameKm:N0} km off in the game, round in {mo.GameMonth / 86400:0.00} days");
                var far = Universe.Planets(414, 1)[0]; var j = System.Text.Json.Nodes.JsonNode.Parse(far.Save().ToJsonString()); var back = PlanetDef.Load(j); var old = System.Text.Json.Nodes.JsonNode.Parse(sun[0].Save().ToJsonString()).AsObject(); old.Remove("rules"); old.Remove("at"); var was = PlanetDef.Load(old);
                Check(back == far && back.At.Text == "414:1:1" && was.Rules == 1 && Math.Abs(was.RadiusE - (1.0693 - .21 * .7) * Math.Pow(.0553, .27)) < 1e-15 && Universe.Find("414:1:99", out string no1) == null && Universe.Find("414:1", out string no2) == null && Universe.Find("moon", out string no3) == null && Universe.Find("414:sun:3:1", out string no4) == null && Universe.Find("x:1:2", out string no5) == null && no1 != null && no2 != null && no3 != null && no4 != null && no5 != null && Universe.Find("2027294810:sun:3", out _)?.Seed == 1337 && Universe.Find("2027294810:sun:3", out _).IsEarth,
                      "a planet is saved with its place; one saved before keeps its size; 2027294810:sun:3 is the Earth of seed 1337; what is no planet is said so");
            }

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
