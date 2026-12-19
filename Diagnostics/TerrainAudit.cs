namespace CubePlanet;

/// <summary>
/// --terrainaudit [--radius N] [--seed N] [--sites N] [--auditpng DIR] (no window): terrain columns as the chunks have them, at places spread over
/// the whole planet's land, looked through for what no landscape has: water standing against air (a lake's surface higher than the ground and the water
/// beside it), steps in the ground many blocks high from one column to the next, long dead straight ones among them, and dry holes below the
/// water beside them. The worst places as pictures (seen from above, shaded; what is wrong in red and magenta).
/// </summary>
public static class TerrainAudit
{
    public sealed class Site { public int F, X, Z, Band; public int Walls, Steps, Straight, Lake, Land, Sea; public double Worst, High; public string Cause = ""; public double Score => Walls * 2 + Steps + Straight * 5; }
    const int Size = 320;
    static string LatLon(Site s) { V3 d = M.Nrm(new BlockPos(false, s.Band, s.F, s.X + Size / 2, (int)(R - bands[s.Band].inner), s.Z + Size / 2).Center); return $"{Math.Asin(d.Y) * 180 / PI:0.0000},{Math.Atan2(d.X, d.Z) * 180 / PI:0.0000}"; }
    public static Site Look(int bi, int f, int x0, int z0, string png = null)
    {
        var B = bands[bi]; var s = new Site { F = f, X = x0, Z = z0, Band = bi }; int n = Size; var h = new float[n * n]; var w = new float[n * n]; var t = new ushort[n * n]; var bio = new byte[n * n];
        for (int cz = z0 >> 5; cz < (z0 + n) >> 5; cz++) for (int cx = x0 >> 5; cx < (x0 + n) >> 5; cx++)
            {
                var c = Columns.ColsOf(B, f, cx, cz);
                for (int i = 0; i < 1024; i++) { int x = cx * 32 + (i & 31) - x0, z = cz * 32 + (i >> 5) - z0, k = z * n + x; h[k] = c.h[i]; w[k] = !float.IsNaN(c.rs[i]) && c.rs[i] > c.h[i] ? c.rs[i] : c.h[i] < 0 ? 0 : float.NaN; t[k] = c.t[i]; bio[k] = c.b[i]; }
            }
        var bad = new byte[n * n]; var runs = new Dictionary<string, int>();
        for (int k = 0; k < n * n; k++) { if (float.IsNaN(w[k])) s.Land++; else if (w[k] > 0) s.Lake++; else s.Sea++; s.High = Math.Max(s.High, h[k]); }
        for (int dir = 0; dir < 2; dir++) for (int a = 0; a < n; a++)
            {
                // (along a line, the steps across it: the same step at the same place in line after line is a straight wall)
                for (int b = 0; b + 1 < n; b++)
                {
                    int k = dir == 0 ? a * n + b : b * n + a, m = dir == 0 ? k + 1 : k + n; float wk = w[k], wm = w[m], gk = Math.Max(h[k], float.IsNaN(wk) ? -999 : wk), gm = Math.Max(h[m], float.IsNaN(wm) ? -999 : wm);
                    if (!float.IsNaN(wk) && wk > gm + .99f) { s.Walls++; bad[k] = 2; s.Worst = Math.Max(s.Worst, wk - gm); } else if (!float.IsNaN(wm) && wm > gk + .99f) { s.Walls++; bad[m] = 2; s.Worst = Math.Max(s.Worst, wm - gk); }
                    else if (Math.Abs(h[k] - h[m]) >= 5 && Math.Max(h[k], h[m]) > 0) { s.Steps++; bad[k] = Math.Max(bad[k], (byte)1); s.Worst = Math.Max(s.Worst, Math.Abs(h[k] - h[m])); string c = BNM[bio[k]] + "/" + BNM[bio[m]]; runs[c] = runs.GetValueOrDefault(c) + 1; }
                }
            }
        // dead straight: 24 bad ones in a row along a grid line
        for (int dir = 0; dir < 2; dir++) for (int a = 0; a < n; a++) { int run = 0; for (int b = 0; b < n; b++) { if (bad[dir == 0 ? a * n + b : b * n + a] != 0) { if (++run == 24) s.Straight++; } else run = 0; } }
        s.Cause = string.Join(", ", runs.OrderByDescending(q => q.Value).Take(3).Select(q => $"{q.Key} {q.Value}"));
        if (png != null)
        {
            var px = new byte[n * n * 4];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
                {
                    int k = z * n + x; var c = DEFS[t[k]]?.LodColor ?? new[] { 128, 128, 128 }; double hx = h[k] - h[z * n + Math.Max(0, x - 1)], hz = h[k] - h[Math.Max(0, z - 1) * n + x], sh = Math.Clamp(1 + .16 * hx + .12 * hz, .45, 1.5); double r = c[0] * sh, g = c[1] * sh, b = c[2] * sh;
                    if (!float.IsNaN(w[k])) { double d = Math.Clamp((w[k] - h[k]) / 14, .15, 1); (r, g, b) = w[k] > 0 ? (60 - 30 * d, 190 - 90 * d, 235 - 40 * d) : (50 - 30 * d, 110 - 60 * d, 200 - 70 * d); }
                    if (bad[k] == 2) (r, g, b) = (255, 0, 0); else if (bad[k] == 1) (r, g, b) = (255, 0, 255);
                    px[k * 4] = (byte)Math.Clamp(r, 0, 255); px[k * 4 + 1] = (byte)Math.Clamp(g, 0, 255); px[k * 4 + 2] = (byte)Math.Clamp(b, 0, 255); px[k * 4 + 3] = 255;
                }
            Png.WriteRgba(png, px, n, n);
        }
        return s;
    }
    /// <summary>Places spread evenly over the planet (those whose middle is land, or near it), in the band the ground is in.</summary>
    public static List<(int b, int f, int x, int z)> Places(int count)
    {
        var l = new List<(int, int, int, int)>(); double ga = PI * (3 - Math.Sqrt(5)); int total = count * 8;
        for (int i = 0; i < total && l.Count < count; i++)
        {
            int q = (int)((long)i * 7919 % total); double y = 1 - 2 * (q + .5) / total, rr = Math.Sqrt(1 - y * y); V3 d = new(Math.Cos(ga * q) * rr, y, Math.Sin(ga * q) * rr); Terrain(d.X, d.Y, d.Z, 60); if (gH < -1.5) continue; V3 p = d * (R + 2); int b = P2b(p.X, p.Y, p.Z); if (b < 0) continue;
            int cols = bands[b].fc * 32; l.Add((b, PF, Math.Clamp(PX - Size / 2, 0, cols - Size - 32) & ~31, Math.Clamp(PZ - Size / 2, 0, cols - Size - 32) & ~31));
        }
        return l;
    }
    /// <summary>--terrainblocks: the blocks themselves, made as in the game, at some places: water with air beside or under it (it would run as soon as
    /// something stirs it), by where it is.</summary>
    public static int Blocks(double radius, int seed, int sites, int version)
    {
        World.InitWorldData(radius, seed, version, Program.PlanetArg); long water = 0, open = 0, under = 0, cave = 0, sea = 0; var worst = new System.Collections.Concurrent.ConcurrentBag<(int n, string where)>();
        Parallel.ForEach(Places(sites), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 2 / 3) }, q =>
        {
            var B = bands[q.b]; int cx0 = (q.x + 160) >> 5, cz0 = (q.z + 160) >> 5; double hi = 2; for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) hi = Math.Max(hi, Columns.ColsOf(B, q.f, cx0 + a, cz0 + b).hi);
            int cy0 = (int)((R - 70 - B.inner) / 32), cy1 = Math.Min(B.rows / 32 - 1, (int)((R + hi + 2 - B.inner) / 32)), ny = cy1 - cy0 + 1, n = 96; var d = new ushort[n * n * ny * 32]; int At(int x, int y, int z) => (y * n + z) * n + x;
            for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) for (int cy = cy0; cy <= cy1; cy++)
                    { var ch = new Chunk { key = ck(q.b, q.f, cx0 + a, cy, cz0 + b), band = q.b, face = q.f, cx = cx0 + a, cy = cy, cz = cz0 + b }; ChunkGenerator.Ensure(ch); for (int i = 0; i < 32768; i++) d[At(a * 32 + (i & 31), (cy - cy0) * 32 + (i >> 10), b * 32 + ((i >> 5) & 31))] = ch.d[i]; }
            long w = 0, o = 0, un = 0, cv = 0, se = 0; string first = null;
            for (int y = 1; y < ny * 32; y++) for (int z = 1; z < n - 1; z++) for (int x = 1; x < n - 1; x++)
                    {
                        if (d[At(x, y, z)] != Water) continue; w++; bool dn = d[At(x, y - 1, z)] == 0, sd = d[At(x - 1, y, z)] == 0 || d[At(x + 1, y, z)] == 0 || d[At(x, y, z - 1)] == 0 || d[At(x, y, z + 1)] == 0; if (!dn && !sd) continue;
                        double rel = B.inner + (cy0 * 32) + y + .5 - R; if (dn) un++; else o++; int bx = cx0 * 32 + x, bz = cz0 * 32 + z; var c = Columns.ColsOf(B, q.f, bx >> 5, bz >> 5); double h = c.h[(bx & 31) + 32 * (bz & 31)]; if (rel < h - 1) cv++; else se++; first ??= $"rel {rel:0.0}, ground {h:0.0}, lake {c.rs[(bx & 31) + 32 * (bz & 31)]:0.0}, biome {BNM[c.b[(bx & 31) + 32 * (bz & 31)]]}, below {d[At(x, y - 1, z)]}, above {(y + 1 < ny * 32 ? d[At(x, y + 1, z)] : -1)}";
                    }
            Interlocked.Add(ref water, w); Interlocked.Add(ref open, o); Interlocked.Add(ref under, un); Interlocked.Add(ref cave, cv); Interlocked.Add(ref sea, se); if (o + un > 0) worst.Add(((int)(o + un), $"band {q.b} face {q.f} x {cx0 * 32} z {cz0 * 32}: {o + un}, the first at {first}"));
        });
        Console.WriteLine($"TERRAINBLOCKS terrain {version}, radius {radius:0}, seed {seed}, {sites} places of 96 x 96: {water} blocks of water, {open} with air beside them, {under} over air ({cave} in caves, {sea} at lakes, rivers and the sea)"); foreach (var (_, l) in worst.OrderByDescending(q => q.n).Take(5)) Console.WriteLine("TERRAINBLOCKS   " + l); return 0;
    }
    /// <summary>--terrainmap DIR: maps of some places from further up (512 x 512 samples, 'step' blocks apart): how coasts, rivers and biomes run.</summary>
    public static void Map(V3 d, double step, string png)
    {
        const int n = 512; var h = new float[n * n]; var w = new float[n * n]; var t = new ushort[n * n]; V3 e = M.Nrm(Math.Abs(d.Y) < .9 ? M.Cross(new V3(0, 1, 0), d) : M.Cross(new V3(1, 0, 0), d)), s = M.Cross(e, d);
        Parallel.For(0, n, z => { for (int x = 0; x < n; x++) { V3 q = M.Nrm(d * R + e * ((x - n / 2) * step) + s * ((z - n / 2) * step)); Terrain(q.X, q.Y, q.Z, 0); int k = z * n + x; h[k] = (float)gH; t[k] = (ushort)gT; w[k] = !double.IsNaN(Lakes.gLS) ? (float)Lakes.gLS : gH < 0 ? 0 : float.NaN; } });
        var px = new byte[n * n * 4];
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                int k = z * n + x; var c = DEFS[t[k]]?.LodColor ?? new[] { 128, 128, 128 }; double sh = Math.Clamp(1 + (1.3 * (h[k] - h[z * n + Math.Max(0, x - 1)]) + (h[k] - h[Math.Max(0, z - 1) * n + x])) / step, .45, 1.5), r = c[0] * sh, g = c[1] * sh, b = c[2] * sh;
                if (!float.IsNaN(w[k])) { double dp = Math.Clamp((w[k] - h[k]) / 14, .15, 1); (r, g, b) = w[k] > 0 ? (70 - 30 * dp, 200 - 80 * dp, 240 - 30 * dp) : (50 - 30 * dp, 110 - 60 * dp, 200 - 70 * dp); }
                px[k * 4] = (byte)Math.Clamp(r, 0, 255); px[k * 4 + 1] = (byte)Math.Clamp(g, 0, 255); px[k * 4 + 2] = (byte)Math.Clamp(b, 0, 255); px[k * 4 + 3] = 255;
            }
        Png.WriteRgba(png, px, n, n);
    }
    public static int Maps(double radius, int seed, string dir, double step, int version, int count)
    {
        World.InitWorldData(radius, seed, version, Program.PlanetArg); Directory.CreateDirectory(dir); int i = 0; foreach (var (b, f, x, z) in Places(count)) Map(M.Nrm(new BlockPos(false, b, f, x + 160, (int)(R - bands[b].inner), z + 160).Center), step, Path.Combine(dir, $"{i++:00}.png")); return 0;
    }
    public static int Run(double radius, int seed, int sites, string dir, int version)
    {
        World.InitWorldData(radius, seed, version, Program.PlanetArg); var t0 = System.Diagnostics.Stopwatch.StartNew(); var places = Places(sites); var res = new System.Collections.Concurrent.ConcurrentBag<Site>();
        Parallel.ForEach(places, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 2 / 3) }, p => res.Add(Look(p.b, p.f, p.x, p.z)));
        var l = res.OrderByDescending(s => s.Score).ToList(); long cols = (long)l.Count * Size * Size;
        Console.WriteLine($"TERRAINAUDIT terrain {version}, radius {radius:0}, seed {seed}: {l.Count} places of {Size} x {Size} blocks ({cols / 1e6:0.0} million columns, {t0.Elapsed.TotalSeconds:0} s): {l.Sum(s => (long)s.Walls)} blocks of water standing against air at {l.Count(s => s.Walls > 0)} places; {l.Sum(s => (long)s.Steps)} steps of 5 blocks or more at {l.Count(s => s.Steps > 0)}; {l.Sum(s => (long)s.Straight)} dead straight ones at {l.Count(s => s.Straight > 0)}; lakes at {l.Count(s => s.Lake > 0)} ({l.Sum(s => (long)s.Lake) * 100.0 / cols:0.0} % of it)");
        var causes = new Dictionary<string, int>(); foreach (var s in l) foreach (var c in s.Cause.Split(", ", StringSplitOptions.RemoveEmptyEntries)) { int sp = c.LastIndexOf(' '); causes[c[..sp]] = causes.GetValueOrDefault(c[..sp]) + int.Parse(c[(sp + 1)..]); }
        Console.WriteLine("TERRAINAUDIT steps between: " + string.Join(", ", causes.OrderByDescending(q => q.Value).Take(12).Select(q => $"{q.Key} {q.Value}")));
        foreach (var s in l.Take(12)) Console.WriteLine($"TERRAINAUDIT   band {s.Band} face {s.F} x {s.X} z {s.Z} ({LatLon(s)}): {s.Walls} water walls, {s.Steps} steps, {s.Straight} straight, worst {s.Worst:0} m, lake {s.Lake * 100.0 / (Size * Size):0} %, sea {s.Sea * 100.0 / (Size * Size):0} %, up to {s.High:0} m; {s.Cause}");
        foreach (var s in l.Where(q => q.Lake > 6000).OrderByDescending(q => q.High).Take(4)) Console.WriteLine($"TERRAINAUDIT   a lake: {LatLon(s)}, {s.Lake * 100.0 / (Size * Size):0} % of it, up to {s.High:0} m; {s.Cause}");
        if (LakeTiles.Made > 0) Console.WriteLine($"TERRAINAUDIT lake tiles: {LakeTiles.Made}, {LakeTiles.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / LakeTiles.Made:0} ms each");
        if (dir != null) { Directory.CreateDirectory(dir); int i = 0; foreach (var s in l.Take(12).Concat(l.Skip(l.Count / 2).Take(6)).Concat(l.Where(q => q.Lake > 2000).Take(6))) Look(s.Band, s.F, s.X, s.Z, Path.Combine(dir, $"{i++:00}.png")); }
        return 0;
    }
}
