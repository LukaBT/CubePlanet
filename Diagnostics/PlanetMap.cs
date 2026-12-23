namespace CubePlanet;

/// <summary>--planetmap file.png (no window; with --planet, --radius, --seed): the whole planet as a map, shaded, with what can be held against the real one: how
/// much is sea, how high and deep it is, its rivers, its climate. --planets U[:S] lists a star's planets; --findearth N looks for the most Earth-like one.</summary>
public static class PlanetMap
{
    public static int Run(double radius, int seed, string png, PlanetDef planet)
    {
        var t0 = System.Diagnostics.Stopwatch.StartNew(); World.InitWorldData(radius, seed, 3, planet); double made = t0.Elapsed.TotalMilliseconds; const int w = 1600, h = 800; var H = new float[w * h]; var T = new ushort[w * h]; var B = new byte[w * h]; double lw = R * PI / h;
        Parallel.For(0, h, y => { double la = PI / 2 - (y + .5) * PI / h; for (int x = 0; x < w; x++) { double lo = (x + .5) * 2 * PI / w - PI; Terrain(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo), lw); int k = y * w + x; H[k] = (float)gH; T[k] = (ushort)gT; B[k] = (byte)gB; } });
        double sea = 0, all = 0, land = 0, deep = 0, hi = 0, lo2 = 0; var bio = new double[BNM.Length]; var lands = new List<(float h, float a)>(); bool wet = Planet.Sea > 0;
        for (int y = 0; y < h; y++) { double a = Math.Cos(PI / 2 - (y + .5) * PI / h); for (int x = 0; x < w; x++) { int k = y * w + x; all += a; if (wet && H[k] < 0) { sea += a; deep += a * -H[k]; lo2 = Math.Min(lo2, H[k]); } else { land += a * H[k]; hi = Math.Max(hi, H[k]); lands.Add((H[k], (float)a)); bio[B[k]] += a; } } }
        // the real heights of the summits: the highest places looked at closely
        var top = Enumerable.Range(0, w * h).OrderByDescending(k => H[k]).Take(400).ToArray(); double peak = 0; object gate = new();
        Parallel.ForEach(top, k => { double la = PI / 2 - (k / w + .5) * PI / h, lo = (k % w + .5) * 2 * PI / w - PI, m = 0; for (int i = 0; i < 400; i++) { double a = la + (i % 20 - 10) / 20.0 * PI / h, b = lo + (i / 20 - 10) / 20.0 * 2 * PI / w; Terrain(Math.Cos(a) * Math.Sin(b), Math.Sin(a), Math.Cos(a) * Math.Cos(b), 0); m = Math.Max(m, gH); } lock (gate) peak = Math.Max(peak, m); });
        lands.Sort((a, b) => a.h.CompareTo(b.h)); string Where(int k) => $"{(PI / 2 - (k / w + .5) * PI / h) * 180 / PI:0.00},{((k % w + .5) * 2 * PI / w - PI) * 180 / PI:0.00}"; int Best(Func<int, double> f) { int b = 0; double m = double.NegativeInfinity; for (int k = 0; k < w * h; k++) { double q = f(k); if (q > m) { m = q; b = k; } } return b; }
        V3 rv = Rivers.Widest(40), rl = Rivers.Widest(4);
        Console.WriteLine($"PLANETMAP places (lat,lon): highest {Where(top[0])}; highest range {Where(Best(k => { if (H[k] < peak * .3) return -1; double la = PI / 2 - (k / w + .5) * PI / h, lo = (k % w + .5) * 2 * PI / w - PI; var (up, hh) = PlanetTerrain.RangeAt(new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo))); return up > .3 && Math.Abs(la) < 1.05 ? hh : -1; }))}; warm mountains {Where(Best(k => B[k] is 6 or 7 or 11 or 2 && Math.Abs(k / w - h / 2) < h / 4 ? H[k] : -1e9))}; big river {Math.Asin(rl.Y) * 180 / PI:0.000},{Math.Atan2(rl.X, rl.Z) * 180 / PI:0.000}, in the hills {Math.Asin(rv.Y) * 180 / PI:0.000},{Math.Atan2(rv.X, rv.Z) * 180 / PI:0.000}; volcano {Where(Best(k => B[k] == 30 ? H[k] : -1e9))}; canyon {Where(Best(k => B[k] == 17 ? H[k] : -1e9))}; desert {Where(Best(k => B[k] == 8 ? H[k] : -1e9))}; jungle {Where(Best(k => B[k] == 6 ? H[k] : -1e9))}");
        {   // how steep the ranges are: the ground's slope over 8 m, and how far it goes up and down within 2 km, at places in them
            var sl = new List<double>(); var relief = new List<double>(); object g2 = new(); Parallel.For(0, 60000, i => { double y = 1 - 2 * (i + .5) / 60000, q = Math.Sqrt(1 - y * y), ga = PI * (3 - Math.Sqrt(5)); V3 u = new(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i)); var (up, _) = PlanetTerrain.RangeAt(u); if (up < .5) return;
                V3 e = M.Nrm(M.Cross(u, new V3(.31, .83, .47))), n = M.Cross(u, e); double At(double a, double b) { V3 p = M.Nrm(u * R + e * a + n * b); TerrainGen.Land(p.X, p.Y, p.Z, 0); return gH; } double h0 = At(0, 0), dx = At(8, 0) - h0, dy = At(0, 8) - h0, lo = h0, hi2 = h0; for (int k = 0; k < 48; k++) { double a = k * 2.4, r = 2000 * Math.Sqrt((k + 1) / 48.0), v2 = At(r * Math.Cos(a), r * Math.Sin(a)); lo = Math.Min(lo, v2); hi2 = Math.Max(hi2, v2); } lock (g2) { sl.Add(Math.Atan(Math.Sqrt(dx * dx + dy * dy) / 8) * 180 / PI); relief.Add(hi2 - lo); } });
            sl.Sort(); relief.Sort(); if (sl.Count > 20) Console.WriteLine($"PLANETMAP ranges: {sl.Count / 600.0:0.0} % of the planet; their slopes {sl.Average():0} degrees on average, a tenth over {sl[sl.Count * 9 / 10]:0}; within 2 km they go up and down {relief[relief.Count / 2]:0} m, a tenth over {relief[relief.Count * 9 / 10]:0}");
        }
        double la2 = lands.Sum(q => (double)q.a); double At(double f) { double s = 0; foreach (var q in lands) { s += q.a; if (s >= la2 * f) return q.h; } return 0; }
        double v = Planet.High; Console.WriteLine("PLANET " + Planet.Text); Console.WriteLine($"PLANETMAP made in {made:0} ms; sea {sea / all * 100:0.0} %, its mean depth {deep / Math.Max(1e-9, sea):0} m, deepest seen {-lo2:0}; land on average {land / la2:0} m high, half of it under {At(.5):0}, nine tenths under {At(.9):0}, a hundredth over {At(.99):0}; highest summit {peak:0} m (allowed {Planet.Mountains * v:0})");
        if (Planet.Name == "Earth") Console.WriteLine($"PLANETMAP the real Earth at this scale: sea 70.8 %, mean depth {3688 * v:0}, deepest {10935 * v:0}; land on average {840 * v:0}, half under {480 * v:0}, nine tenths under {2200 * v:0}, a hundredth over {5200 * v:0}; highest {8849 * v:0}");
        if (Rivers.Count > 0) Console.WriteLine($"PLANETMAP rivers: {Rivers.Count} reaches, the longest {Rivers.LongestKm:0} km, the widest {Rivers.WidestM:0} m (the Nile at this scale: {6650 / Planet.Scale:0} km)");
        Console.WriteLine("PLANETMAP land: " + string.Join(", ", bio.Select((a, i) => (a, i)).Where(q => q.a > 0).OrderByDescending(q => q.a).Take(26).Select(q => $"{BNM[q.i]} {q.a / la2 * 100:0.0}%")));
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int k = y * w + x; var c = TileColor(T[k]); double dx = (H[k] - H[y * w + (x + w - 1) % w]), dy = (H[k] - H[Math.Max(0, y - 1) * w + x]), sh = Math.Clamp(1 + (dx * 1.1 + dy * .8) / Math.Max(30, Planet.Mountains * v * .16), .5, 1.5), r = c[0], g = c[1], b = c[2];
                if (wet && H[k] < 0) { double d = Math.Clamp(-H[k] / (4300 * v * 1.5), 0, 1), s = H[k] > -140 * v * 1.3 ? 1 : 0; (r, g, b) = (28 + 60 * s - 20 * d, 84 + 70 * s - 55 * d, 150 + 50 * s - 80 * d); sh = Math.Clamp(1 + (dx + dy) / (900 * v * 2), .7, 1.3); if (B[k] == 23) (r, g, b) = (214, 228, 238); }
                px[k * 4] = (byte)Math.Clamp(r * sh, 0, 255); px[k * 4 + 1] = (byte)Math.Clamp(g * sh, 0, 255); px[k * 4 + 2] = (byte)Math.Clamp(b * sh, 0, 255); px[k * 4 + 3] = 255;
            }
        Png.WriteRgba(png, px, w, h); return 0;
    }
    /// <summary>--planetat lat,lon: the chunk column there, as it is made: its ground, which chunks are passed over as holding nothing, and their blocks.</summary>
    public static int At(double radius, int seed, double lat, double lon, PlanetDef planet)
    {
        World.InitWorldData(radius, seed, 3, planet); ChunkGenerator.mainTid = -1; double la = lat * PI / 180, lo = lon * PI / 180; V3 u = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); double h = gH; V3 at = u * (R + h); int bi = P2b(at.X, at.Y, at.Z), f = PF, x = PX, z = PZ, cy = PY >> 5; var B = bands[bi];
        Console.WriteLine($"PLANETAT {lat},{lon}: ground {h:0.0} m, {BNM[gB]}; band {bi} face {f} block {x},{PY},{z}");
        for (int k = -2; k <= 2; k++)
        {
            int cx = (x >> 5) + k, cz = z >> 5; var c = Columns.ColsOf(B, f, cx, cz); string s = ""; for (int d = 3; d >= -5; d--) { var ch = new Chunk { key = ck(bi, f, cx, cy + d, cz), band = bi, face = f, cx = cx, cy = cy + d, cz = cz }; ChunkGenerator.Ensure(ch); int n = 0, top = -1; for (int i = 0; i < 32768; i++) if (ch.d[i] != 0) { n++; top = Math.Max(top, i >> 10); } s += $"  {d:+0;-0;0}:{(Columns.Nothing(B, f, cx, cy + d, cz) ? "nothing" : "made")} {n * 100 / 32768}%{(ch.solid ? " solid" : "")}{(ch.emp ? " empty" : "")}"; World.AddChunk(ch); }
            Console.WriteLine($"PLANETAT   chunk column {cx},{cz}: ground {c.lo:0} to {c.hi:0} m ({(c.lo + R - B.inner) / 32 - cy:0.0} to {(c.hi + R - B.inner) / 32 - cy:0.0} chunks);{s}");
        }
        foreach (var ch in chunks.Values.ToList()) { var r = Mesher.Build(ch, out var wait); if (ch.cx == x >> 5) Console.WriteLine($"PLANETAT   mesh of {ch.cy - cy:+0;-0;0}: {(r?.o == null ? "none" : $"{r.o.near / 6} faces, {r.o.nearV} corners, groups {string.Join(" ", r.groups.Select((g, i) => i == 0 ? 0 : (g - r.groups[i - 1]) / 6).Skip(1))}")}; waits for {wait?.Count ?? 0}"); }
        return 0;
    }
    /// <summary>--hunt U N: among the first N stars of a universe those with the most worlds to live on, giants with the most living moons, and the bodies that come nearest to each other.</summary>
    public static int Hunt(int u, long n)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); static bool Good(PlanetDef p) => p.Life && p.Bar * .21 > Breathing.LowO2 && p.Bar < 3 && p.Temp is > 273 and < 308 && p.Gravity < 15; // (alive, air to breathe, neither freezing nor scalding)
        static double Look(PlanetDef b, double km) => 2 * Math.Asin(Math.Min(1, b.RadiusE * PlanetDef.EarthKm / Math.Max(km, b.RadiusE * PlanetDef.EarthKm))) * 180 / Math.PI; const double AU = 149.598e6;
        var all = Enumerable.Range(0, 7).Select(_ => new List<(double score, string say)>()).ToArray(); object key = new(); void Add(int k, double score, string say) { lock (key) { all[k].Add((score, say)); if (all[k].Count > 4000) { all[k] = all[k].OrderByDescending(q => q.score).Take(12).ToList(); } } } var worst = new double[6];
        Parallel.For(1L, n + 1, s =>
        {
            var st = Universe.StarOf(u, s); if (st.Kind is StarKind.Neutron or StarKind.Hole or StarKind.Brown) return; var l = Universe.Planets(u, s).Where(p => !p.Little).ToList(); if (l.Count == 0) return; int good = 0, live = 0; string where = ""; string Star() => $"star {s} ({st.What}, {Universe.Where(u, s).Len:0} light years from star 0)";
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i]; if (p.Life) live++; if (Good(p)) { good++; where += $" {p.At.Text}"; } int lm = 0, gm = 0; string mw = "";
                if (st.Kind == StarKind.Main) { var ms = Universe.Moons(p); for (int j = 0; j < ms.Count; j++) { var m = ms[j]; if (m.Life) { live++; lm++; } if (Good(m)) { good++; gm++; mw += $" {m.At.Text} ({m.Gravity:0.0} m/s2, {m.Temp - 273.15:0} C, {m.Bar:0.0} bar, {m.Sea * 100:0} % sea)"; where += $" {m.At.Text}"; } if (m.Shape != MoonShape.Rock) { double near = Look(p, m.Round.Km * (1 - m.Round.Oval)); if (near > 45) Add(6, near, $"moon {m.At.Text} ({m.What}, {(m.Shape == MoonShape.Round ? "round" : "lumpy")}, radius {PlanetDef.Length(m.GameRadius)}): its {(p.NoGround ? "gas giant" : "planet")} {near:0} degrees wide in the sky, round in {m.Round.GameMonth / 60:0} minutes here"); }
                        if (m.Shape == MoonShape.Round && !m.NoGround) { double ang = Look(p, m.Round.Km * (1 - m.Round.Oval)); if (m.Bar > .1 || ang > 25) Add(4, ang + (Good(m) ? 100 : 0), $"moon {m.At.Text}: its {(p.NoGround ? "gas giant" : "planet")} {ang:0} degrees wide in the sky, round in {m.Round.GameMonth / 60:0} minutes here; {m.Look}, {m.Temp - 273.15:0} C, {(m.Life ? "alive" : "dead")}"); }
                        if (j > 0 && ms[j - 1].Shape == MoonShape.Round && m.Shape == MoonShape.Round) { double gap = m.Round.Km * (1 - m.Round.Oval) - ms[j - 1].Round.Km * (1 + ms[j - 1].Round.Oval), a1 = Look(m, gap); if (gap > 0) Add(3, a1 * ((m.Life ? 2 : 1) * (ms[j - 1].Life ? 2 : 1)), $"moons {ms[j - 1].At.Text} and {m.At.Moon}: {gap:N0} km apart at the nearest ({gap / PlanetDef.Game:N0} here); {m.At.Moon} is then {a1:0.0} degrees wide in the other's sky, {(ms[j - 1].Life ? "alive" : "dead")} and {(m.Life ? "alive" : "dead")}, {(p.NoGround ? "round a gas giant" : "")}"); } } }
                if (!p.NoGround) { double wide = 2 * Math.Asin(Math.Min(1, st.Radius * 695700 / (p.Distance * (1 - p.Oval) * AU))) * 180 / Math.PI; if (wide > 8) Add(5, wide, $"{p.At.Text}, {Star()}: its star {wide:0} degrees wide in the sky, a year {p.GameYear / 3600:0.0} hours here; {p.Look}, {p.Temp - 273.15:0} C, {(p.Life ? "alive" : "dead")}"); }
                if (p.Kind == PlanetKind.Gas && lm > 0) Add(1, gm * 10 + lm, $"{p.At.Text}, a gas giant of {p.Mass:0} Earths, {Star()}: {lm} living moons, {gm} with air to breathe:{mw}");
                if (i > 0 && !l[i - 1].NoGround && !p.NoGround) { var q = l[i - 1]; double gap = p.Distance / q.Distance > 1.75 ? 0 : Orrery.Nearest(q, p) * AU, ang = gap > 0 ? Look(p, gap) : 0; if (ang > .05) Add(2, ang * (Good(p) ? 2 : 1) * (Good(q) ? 2 : 1), $"planets {q.At.Text} and {p.At.Planet}, {Star()}: {gap / 1e6:0.00} million km apart at the nearest ({gap / PlanetDef.Game / 1000:0} thousand here), years of {q.YearHours / 24:0.0} and {p.YearHours / 24:0.0} days; the outer is then {ang:0.00} degrees wide in the sky (the Moon: 0.5); {(Good(q) ? "GOOD" : q.Look)} and {(Good(p) ? "GOOD" : p.Look)}"); }
            }
            if (good >= 2) Add(0, good * 10 + live, $"{Star()}: {good} worlds with air to breathe, {live} alive in all:{where}");
        });
        string[] heads = { "THE MOST WORLDS TO LIVE ON", "GAS GIANTS WITH LIVING MOONS", "PLANETS THAT PASS NEAREST", "MOONS THAT PASS NEAREST", "THE BIGGEST PLANET IN A MOON'S SKY", "PLANETS CLOSEST TO THEIR STAR", "MOONS CLOSEST TO THEIR PLANET" };
        for (int k = 0; k < heads.Length; k++) { Console.WriteLine($"HUNT {heads[k]} ({all[k].Count})"); foreach (var (score, say) in all[k].OrderByDescending(q => q.score).Take(6)) Console.WriteLine($"HUNT   {say}"); }
        Console.WriteLine($"HUNT {n:N0} stars in {clock.Elapsed.TotalSeconds:0} s"); return 0;
    }
    /// <summary>--starcount U N: of the first N stars of a universe, how many are of each kind, the biggest and the smallest, and how many planets they have.</summary>
    public static int Kinds(int u, long n)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); var all = new System.Collections.Concurrent.ConcurrentDictionary<string, (long n, double lo, double hi, long at)>(); long planets = 0, live = 0, looked = 0;
        Parallel.For(1L, n + 1, s =>
        {
            var st = Universe.StarOf(u, s); all.AddOrUpdate(st.What, (1, st.Radius, st.Radius, s), (_, o) => (o.n + 1, Math.Min(o.lo, st.Radius), Math.Max(o.hi, st.Radius), st.Radius > o.hi ? s : o.at));
            if (s % 40 == 0) { var l = Universe.Planets(u, s); Interlocked.Add(ref planets, l.Count(p => !p.Little)); Interlocked.Add(ref live, l.Count(p => p.Life)); Interlocked.Increment(ref looked); }
        });
        foreach (var (k, v) in all.OrderByDescending(q => q.Value.n)) Console.WriteLine($"KINDS {k,-20} {v.n,9:N0}  1 in {(double)n / v.n:N0}  ({v.n * 100.0 / n:0.0000} %)  radius {v.lo:0.000000} to {v.hi:0.000000} Suns, the biggest star {v.at}");
        Console.WriteLine($"KINDS {n:N0} stars in {clock.Elapsed.TotalSeconds:0.0} s; {(double)planets / looked:0.0} planets a star, one with life for {(double)looked / Math.Max(1, live):0} stars"); return 0;
    }
    /// <summary>--planets U: the universe's home star and the six nearest to it; U:S: that star (a number, or "sun"). With their planets and moons.</summary>
    public static int List(string what)
    {
        var p = what.Split(':'); long one = 0; if (!int.TryParse(p[0], out int u) || p.Length > 1 && !Universe.StarNumber(p[1], out one)) { Console.WriteLine("--planets UNIVERSE or UNIVERSE:STAR"); return 1; }
        var stars = p.Length > 1 ? new List<long> { one } : Universe.Near(u, new V3(), 20).Take(7).Select(q => q.star).ToList(); var home = Universe.Home(u).At;
        foreach (long s in stars)
        {
            var st = Universe.StarOf(u, s); Console.WriteLine($"STAR {u}:{(s == Universe.Sun ? "sun" : s.ToString())}  {st.What}, {st.Mass:0.00} Suns, {st.Age:0.0} of {st.Life:0.0} billion years old, light {st.Light:0.000}, {st.Heat:0} K{(s > 0 ? $", {Universe.Where(u, s).Len:0.0} light years from home" : "")}"); int i = 0;
            foreach (var q in Universe.Planets(u, s)) { Console.WriteLine($"  {++i}  {q.Distance:0.000} AU, {(q.Mass < .001 ? q.Mass.ToString("0.0E0") : $"{q.Mass:0.000}")} Earths{(q.Plates ? ", plates" : "")}{(q.At == home ? ", HOME" : q.Life ? ", LIFE" : "")}, {q.Text}"); int k = 0; foreach (var m in Universe.Moons(q)) Console.WriteLine($"       moon {++k}  {m.Text}"); }
        }
        return 0;
    }
    /// <summary>--stars U[:S]: the 20 stars nearest to one.</summary>
    public static int Stars(string what)
    {
        var p = what.Split(':'); long one = 0; if (!int.TryParse(p[0], out int u) || p.Length > 1 && (!Universe.StarNumber(p[1], out one) || one < 0)) { Console.WriteLine("--stars UNIVERSE or UNIVERSE:STAR"); return 1; }
        var at = Universe.Where(u, one); Console.WriteLine($"STARS nearest to {u}:{one}, which is at {at.X:0.0}, {at.Y:0.0}, {at.Z:0.0} light years from home");
        foreach (var (s, ly) in Universe.Near(u, at, 14).Take(20)) { var st = Universe.StarOf(u, s); var l = Universe.Planets(u, s); var live = l.Where(q => q.Life).Select(q => q.At.Text).ToList(); Console.WriteLine($"STARS   {u}:{s,-6} {ly,5:0.0} light years, {st.What}, {st.Mass:0.00} Suns, {l.Count} planets, {l.Sum(q => Universe.Moons(q).Count)} moons{(live.Count > 0 ? ", LIFE on " + string.Join(" and ", live) : "")}"); }
        return 0;
    }
    /// <summary>--findseed N: the universe whose planet sun:3 is this game's Earth of seed N, and the planet's values.</summary>
    public static int Exact(int seed)
    {
        int u = Universe.WithEarthSeed(seed); if (u == 0) { Console.WriteLine($"FINDSEED no universe's Earth has the seed {seed}"); return 1; } var p = Universe.Find($"{u}:sun:3", out _); World.InitWorldData(0, 0, 3, p); long a = Print(); World.InitWorldData(300000, seed, 3); long b = Print();
        Console.WriteLine($"FINDSEED {u}:sun:3 is Earth with the seed {p.Seed}, {p.GameRadius:0} m: its ground {(a == b ? "is the same, sample for sample" : "DIFFERS")} ({a:X16}, {b:X16})"); Console.WriteLine($"FINDSEED   its sun {p.GameStarKm:0} km in radius, {p.GameDistanceKm:N0} km away; year {p.GameYear / 86400:0.00} days, day {p.GameDay / 3600:0.00} h"); return a == b ? 0 : 1;
    }
    /// <summary>The ground at 20,000 places as one number: the same for the same planet only. (31 m apart: without the lakes, whose maps take 40 ms a place.)</summary>
    public static long Print() { const int n = 20000; var h = new long[n]; double ga = PI * (3 - Math.Sqrt(5)); Parallel.For(0, n, i => { double y = 1 - 2 * (i + .5) / n, q = Math.Sqrt(1 - y * y); Terrain(q * Math.Cos(ga * i), y, q * Math.Sin(ga * i), 31); h[i] = BitConverter.DoubleToInt64Bits(gH) * 31 + gT * 7 + gB; }); long s = 17; foreach (long v in h) s = unchecked(s * 1099511628211L ^ v); return s; }
    public static int Twin(int universes)
    {
        var t0 = System.Diagnostics.Stopwatch.StartNew(); object gate = new(); double best = 1e9; PlanetDef bp = null; long seen = 0, live = 0;
        Parallel.For(1, universes + 1, u => { double mb = 1e9; PlanetDef mp = null; long n = 0, l = 0; for (int s = 1; s <= 40; s++) foreach (var q in Universe.Planets(u, s)) { n++; if (!q.Life) continue; l++; double d = q.Unlike; if (d < mb) { mb = d; mp = q; } } lock (gate) { seen += n; live += l; if (mb < best) { best = mb; bp = mp; } } });
        Console.WriteLine($"FINDEARTH {seen:N0} planets of {universes * 40L:N0} stars looked at in {t0.Elapsed.TotalSeconds:0} s: {live:N0} with life ({live * 100.0 / seen:0.0} %); the most like Earth ({Math.Sqrt(best):0.000} off): {bp.At.Text}"); Console.WriteLine($"FINDEARTH   star {bp.Star.Mass:0.000} Suns, {bp.Star.Age:0.00} billion years; {bp.Distance:0.000} AU, oval {bp.Oval:0.000}; {bp.Mass:0.000} Earths, iron {bp.Iron:0.00}, water {bp.Water:0.00}, air {bp.Air:0.00} bar, day {bp.Day:0.0} h, tilt {bp.Tilt:0.0}, seed {bp.Seed}"); Console.WriteLine("FINDEARTH   " + bp.Text); return 0;
    }
}
