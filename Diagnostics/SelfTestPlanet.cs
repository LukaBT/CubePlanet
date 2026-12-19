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
                        foreach (var m in l) { moons++; shapes[(int)m.Shape]++; small = Math.Min(small, m.GameRadius); large = Math.Max(large, m.GameRadius); var o = m.Round; if (o.Km * (1 - o.Oval) < last || o.Km * (1 + o.Oval) > hill * .5 || m.Mass > p.Mass * .05 || m.At.Moon != l.IndexOf(m) + 1 || !double.IsFinite(m.Temp + m.Gravity + m.GameReachKm + m.Kneaded) || m.GameReachKm * 1000 < m.GameRadius * .5 && m.Shape == MoonShape.Round) astray++; last = o.Km * (1 + o.Oval); }
                    }
                Check(astray == 0 && shapes.All(q => q > 50) && gasM > gasP && rockM > rockP / 10, $"{moons} moons of 1,500 stars ({gasM / (double)gasP:0.0} a giant, {rockM / (double)rockP:0.00} another planet): {shapes[0]} round, {shapes[1]} lumpy, {shapes[2]} loose rocks, {small:0} m to {large / 1000:0} km; {astray} out of their planet's hold or in each other's way");
                var ours = Enumerable.Range(0, 8).SelectMany(i => Universe.Moons(sun[i])).ToDictionary(m => m.Name); var mo = ours["Moon"]; bool right = true; string told = ""; foreach (var (name, km, g) in new[] { ("Moon", 1737.0, 1.62), ("Io", 1821, 1.80), ("Europa", 1561, 1.31), ("Ganymede", 2634, 1.43), ("Callisto", 2410, 1.24), ("Titan", 2575, 1.35), ("Triton", 1353, .78) }) { var m = ours[name]; right &= Math.Abs(m.RadiusE * 6371 / km - 1) < .12 && Math.Abs(m.Gravity / g - 1) < .22; told += $"{name} {m.RadiusE * 6371:0} km, {m.Gravity:0.00} m/s2 (really {km}, {g:0.00}); "; }
                Check(right && ours.Count == 22 && Math.Abs(mo.Round.GameMonth / 86400 - 5.93) < .03 && Math.Abs(mo.Round.GameKm - 18101) < 1 && ours["Phobos"].Shape == MoonShape.Lumpy && ours["Mimas"].Shape is MoonShape.Lumpy && mo.Shape == MoonShape.Round && ours["Titan"].Bar > 1 && mo.Bar == 0 && ours["Io"].Volcanic && ours["Europa"].Craters == 0 && ours["Europa"].Kneaded < .3 && mo.Craters == 1 && ours.Count(q => q.Value.Volcanic) == 1, told + $"the Moon {mo.Round.GameKm:N0} km off in the game, round in {mo.Round.GameMonth / 86400:0.00} days; Io alone kneaded into volcanoes");
                var far = Universe.Planets(414, 1)[0]; var j = System.Text.Json.Nodes.JsonNode.Parse(far.Save().ToJsonString()); var back = PlanetDef.Load(j); var old = System.Text.Json.Nodes.JsonNode.Parse(sun[0].Save().ToJsonString()).AsObject(); old.Remove("rules"); old.Remove("at"); var was = PlanetDef.Load(old);
                Check(back == far && back.At.Text == "414:1:1" && was.Rules == 1 && Math.Abs(was.RadiusE - (1.0693 - .21 * .7) * Math.Pow(.0553, .27)) < 1e-15 && Universe.Find("414:1:99", out string no1) == null && Universe.Find("414:1", out string no2) == null && Universe.Find("moons", out string no3) == null && Universe.Find("414:0:3:1", out string no4) == null && Universe.Find("x:1:2", out string no5) == null && no1 != null && no2 != null && no3 != null && no4 != null && no5 != null && Universe.Find("2027294810:sun:3", out _)?.Seed == 1337 && Universe.Find("2027294810:sun:3", out _).IsEarth,
                      "a planet is saved with its place; one saved before keeps its size; 2027294810:sun:3 is the Earth of seed 1337; what is no planet, or too small a moon, is said so");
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
    /// <summary>Worlds on moons: round and lumpy ones, their ground across the bands of the chunk grid, saved and opened, walking and jumping on them.</summary>
    static void MoonTest()
    {
        bool wasOn = P.on; double wasReal = Settings.SET.realgrav;
        try
        {
            double ga = Math.PI * (3 - Math.Sqrt(5)); V3 Dir(int i, int n) { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i)); }
            // ---- moons of every size: their ground within what is loaded for it, and the blocks where the ground says, also where it crosses from one band into the next
            var moons = new[] { "moon", "phobos", "deimos", "io", "europa", "titan", "mimas", "enceladus", "miranda" }.Select(n => Universe.Find(n, out _)).ToList();
            for (int s = 0; s < 60 && moons.Count < 34; s++) foreach (var p in Universe.Planets(414, s)) moons.AddRange(Universe.Moons(p).Where(m => m.Shape != MoonShape.Rock).Take(1)); int places = 0, hollow = 0, badH = 0, badB = 0, across = 0, lumpy = 0; double widest = 0;
            foreach (var m in moons)
            {
                World.InitWorldData(0, 0, 3, m); double lo = 1e9, hi = 0; object gate = new(); Parallel.For(0, 4000, i => { V3 u = Dir(i, 4000); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); double h = TerrainGen.gH; lock (gate) { if (!double.IsFinite(h) || h < 1.4 || h > World.HMAX) badH++; lo = Math.Min(lo, h); hi = Math.Max(hi, h); } });
                if (m.Shape == MoonShape.Lumpy) { lumpy++; widest = Math.Max(widest, (World.R + hi) / (World.R + lo)); } int b0 = World.bandOf(World.R + lo), b1 = World.bandOf(World.R + hi); if (b0 != b1) across++; double edge = World.CORE << b1; int looked = 0;
                for (int i = 0; i < 4000 && looked < 24; i++)
                {
                    V3 u = Dir(i, 4000); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); double g = World.R + TerrainGen.gH; if (b0 != b1 && Math.Abs(g - edge) > 6) continue; looked++; // (by the edge of two bands, when the ground crosses one)
                    V3 c = u * (g + .5); int bi = BlockAccess.P2b(c.X, c.Y, c.Z); var B = World.bands[bi]; V3 w = M.Nrm(BlockAccess.Gp(B, BlockAccess.PF, BlockAccess.PZ + .5, BlockAccess.PX + .5, 1)); TerrainGen.Terrain(w.X, w.Y, w.Z, 0); g = World.R + TerrainGen.gH; // (the middle of a column)
                    for (double d = 1.6; d < 40; d += 3) { V3 over = w * (g + d); if (BlockAccess.GetAt(over.X, over.Y, over.Z) != 0) { badB++;  } }
                    int solid = 0; for (double d = 1.6; d < 12; d += 1) { V3 under = w * (g - d); if (BlockAccess.GetAt(under.X, under.Y, under.Z) != 0) solid++; } places++; if (solid < 4) hollow++;
                }
                World.chunks.Clear(); World.chunkMap.Clear();
            }
            Check(badH == 0 && badB == 0 && hollow < places * .1 && across >= 4 && lumpy >= 6, $"{moons.Count} moons made, {lumpy} lumpy (up to {widest:0.00} times as far out at one place as at another), the ground of {across} across two bands of the chunk grid: {badH} places out of bounds, {badB} blocks over the ground, rock under it at {places - hollow} of {places} places (caves at the others)");

            // ---- every chunk there is of three small ones is made and meshed (none fails: one that does is left out without a word)
            foreach (string name in new[] { "deimos", "phobos", "414:2:2:2" })
            {
                World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(0, 0, 3, Universe.Find(name, out _)); var all = new List<Chunk>(); for (int b = 0; b < World.BC; b++) { var B = World.bands[b]; for (int f = 0; f < 6; f++) for (int cx = 0; cx < B.fc; cx++) for (int cz = 0; cz < B.fc; cz++) for (int cy = 0; cy < B.rows / 32; cy++) if (!Columns.Nothing(B, f, cx, cy, cz)) { V3 t = BlockAccess.Gp(B, f, cz * 32 + 16, cx * 32 + 16, B.inner + cy * 32 + 16); all.Add(new Chunk { key = BlockAccess.ck(b, f, cx, cy, cz), band = b, face = f, cx = cx, cy = cy, cz = cz, mx = t.X, my = t.Y, mz = t.Z }); } }
                var why = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); foreach (var ch in all) World.AddChunk(ch); int was = ChunkGenerator.mainTid; ChunkGenerator.mainTid = -1; int faces = 0;
                Parallel.ForEach(all, ch => { try { ChunkGenerator.Generate(ch); ch.HasGrid(); } catch (Exception e) { why.AddOrUpdate($"{ch.band}:{ch.face}:{ch.cx},{ch.cy},{ch.cz} {e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}", 1, (_, n) => n + 1); } });
                if (why.IsEmpty) Parallel.ForEach(all, ch => { try { var r = Mesher.Build(ch, out var w); if (r?.o != null) Interlocked.Increment(ref faces); } catch (Exception e) { why.AddOrUpdate($"mesh {ch.band}:{ch.face}:{ch.cx},{ch.cy},{ch.cz} {e.GetType().Name} {e.StackTrace?.Split('\n')[0].Trim()}", 1, (_, n) => n + 1); } });
                ChunkGenerator.mainTid = was; Check(why.IsEmpty && faces > 100, $"all {all.Count} chunks of {World.Planet.Name} ({PlanetDef.Length(World.Planet.GameRadius)}) made and meshed, {faces} with something to see; {why.Count} failed{(why.IsEmpty ? "" : ": " + string.Join(" | ", why.Keys.Take(4)))}");
            }

            // ---- a moon is saved with its orbit and its planet, and is the same when it is opened again
            {
                var ph = Universe.Find("414:sun:4:1", out _); string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_moon"); if (Directory.Exists(dir)) Directory.Delete(dir, true); World.InitWorldData(0, 0, 3, ph); long a = PlanetMap.Print(); WorldSave.SaveTo(dir, "phobos"); var j = WorldSave.ReadInfo(dir);
                World.InitWorldData(1200, 5, 1); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); long b = PlanetMap.Print(); Directory.Delete(dir, true); V3 s = new(Camera.C.x, Camera.C.y, Camera.C.z);
                double mid = ph.GameRadius; Check(a == b && World.Planet == ph && World.Planet.Round.Planet.Name == "Mars" && Math.Abs(PlanetBody.Gravity(mid) - ph.Gravity) < 1e-9 && M.Nrm(s).Z > .4 && Atmosphere.Outside(World.R + 100).IsVacuum, $"a world on Phobos saved and opened again: the same ground, {PlanetBody.Gravity(mid):0.0000} m/s2 at its mean radius, Mars still its planet; it begins on the side Mars stands over");
            }
            // ---- walking and jumping on it
            {
                P.on = true; P.fly = P.space = false; P.ride = null; World.Started = false; P.ready = true; V3 u = M.Nrm(new V3(Camera.C.x, Camera.C.y, Camera.C.z)); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); P.p = u * (World.R + TerrainGen.gH + 3); PlayerPhysics.SyncCam(); V3 side = M.Nrm(M.Cross(u, new V3(0, 1, 0))); Camera.C.u = u; Camera.C.f = side; Camera.C.rt = M.Nrm(M.Cross(side, u)); Camera.C.up = u;
                double Over() { V3 q = M.Nrm(P.p); TerrainGen.Terrain(q.X, q.Y, q.Z, 0); return P.p.Len - World.R - TerrainGen.gH; }
                for (int i = 0; i < 240; i++) PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); bool stands = P.gnd && !P.space; V3 from = P.p; int off = 0; double high = 0;
                for (int i = 0; i < 600; i++) { PlayerPhysics.PlayerUpdate(1 / 60.0, 1, 0, false, false, false); if (!P.gnd) off++; high = Math.Max(high, Over()); } double went = (P.p - from).Len; bool held = !P.space;
                for (int i = 0; i < 60 && !P.gnd; i++) PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false);
                PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, true, false, false); bool flies = P.space; double v0 = P.vel.Len, esc = PlanetBody.EscapeSpeed(P.p.Len); for (int i = 0; i < 3600; i++) PlayerPhysics.SpaceTick(1 / 60.0, 0, 0, false, false); double up = Over(); bool away = P.space;
                // back down by the suit's push: towards the ground, braking over it
                int steps = 0; for (; steps < 36000 && P.space; steps++) { V3 g = M.Nrm(P.p); Camera.C.f = -g; double alt = Over(), down = -M.Dot(P.vel, g), want = Math.Min(15, Math.Sqrt(Math.Max(0, alt) * 1.2) + .5); V3 sideways = P.vel + g * down; P.vel -= sideways * .02; PlayerPhysics.SpaceTick(1 / 60.0, Math.Clamp(want - down, -1, 1), 0, false, false); } bool back = !P.space && Over() < 3;
                for (int i = 0; i < 120; i++) PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, true, false, false); bool again = P.space; PlayerPhysics.ToggleFly(); bool fly = P.fly && !P.space; P.fly = false;
                Check(stands && held && went > 12 && high < 6 && flies && away && Math.Abs(v0 - 4.95) < .2 && v0 > esc && up > 60, $"on Phobos one stands and walks ({went:0} m in 10 s, never over {high:0.0} m up); a jump of {v0:0.0} m/s beats the {esc:0.0} m/s it takes to leave: {up:0} m up after a minute");
                Check(back && again && fly, $"the suit's push brings one back down ({steps / 60.0:0} s); double Space after a jump flies");
            }
            {
                Settings.SET.realgrav = 1; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(0, 0, 3, Universe.Find("moon", out _)); P.space = P.fly = false; V3 u = M.Nrm(new V3(Camera.C.x, Camera.C.y, Camera.C.z)); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); P.p = u * (World.R + TerrainGen.gH + 2); P.vu = 0; P.vh = new V3(); for (int i = 0; i < 300; i++) PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false);
                double r0 = P.p.Len, top = 0, air = 0; bool stood = P.gnd; PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, true, false, false); for (int i = 0; i < 900 && !P.gnd; i++) { PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); top = Math.Max(top, P.p.Len - r0); air += 1 / 60.0; }
                P.p = u * (P.p.Len + 3000); P.vu = 0; double fast = 0; for (int i = 0; i < 12000 && !(P.gnd && i > 5); i++) { PlayerPhysics.PlayerUpdate(1 / 60.0, 0, 0, false, false, false); fast = Math.Max(fast, -P.vu); }
                Check(stood && !P.space && Math.Abs(top - 4.95 * 4.95 / 2 / 1.509) < .5 && Math.Abs(air - 2 * 4.95 / 1.509) < .5 && fast is > 85 and < 100, $"on the Moon the jump that is 1.25 m on Earth goes {top:0.0} m up and lasts {air:0.0} s; from 3 km up one lands at {fast:0} m/s, no air slowing the fall");
            }
        }
        finally { P.on = wasOn; P.space = P.fly = false; P.vu = 0; P.vh = P.vel = new V3(); Settings.SET.realgrav = wasReal; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
