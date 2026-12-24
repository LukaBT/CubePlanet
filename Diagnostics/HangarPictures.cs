using System.Globalization;

namespace CubePlanet;

/// <summary>
/// --hangar [FOLDER]: builds every vessel of the creative window's tab once (Vessels/Hangar.cs) and writes their catalogue (mass, blocks, size) and pictures into FOLDER (none: only says how long each takes).
/// To run again, into the project's Assets, when one of them or the list changes: HangarTest says so.
/// </summary>
public static class HangarPictures
{
    public static int Run(string folder)
    {
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Vessels.Clear(); GasRooms.Reset(); P.on = false; const int W = Hangar.PicW, H = Hangar.PicH; var sheet = new byte[W * H * Hangar.All.Length * 4]; var lines = new List<string>(); V3 up = M.Nrm(new V3(.3, .5, .8)), along = M.Nrm(M.Cross(new V3(0, 1, 0), up)); int no = 0, bad = 0;
        foreach (var d in Hangar.All)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); List<Vessel> l; try { l = Hangar.Raw(d, up, along); } catch (InvalidOperationException e) { Console.WriteLine($"HANGAR {d.Name}: {e.Message}"); bad++; no++; continue; } double ms = clock.Elapsed.TotalMilliseconds;
            var (kg, n, box) = Measure(l); lines.Add($"{d.Name}|{kg.ToString("0", CultureInfo.InvariantCulture)}|{n}|{string.Join(',', box)}"); Console.WriteLine($"HANGAR {d.Name}: {ms:0} ms, {l.Count} vessels, {n} blocks, {kg / 1000:0.0} t, box {string.Join(',', box)}"); if (folder != null) Draw(l, sheet, no * W, W * Hangar.All.Length); no++; Vessels.Clear(); GasRooms.Reset();
        }
        if (folder == null || bad > 0) return bad; File.WriteAllLines(Path.Combine(folder, Hangar.Catalogue), lines); Png.WriteRgba(Path.Combine(folder, Hangar.Pictures), sheet, W * Hangar.All.Length, H); Console.WriteLine($"HANGAR written to {folder}"); return 0;
    }
    /// <summary>All of them together: mass and blocks; the first one's box (a ring's: all round).</summary>
    public static (double kg, int blocks, int[] box) Measure(List<Vessel> l)
    {
        var v = l[0]; V3 lo = new(1e9, 1e9, 1e9), hi = lo * -1; foreach (var c in v.Cells()) { V3 p = v.ToLocal(v.ToWorld(c.x + .5, c.y + .5, c.z + .5)); lo = new(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); } int F(double a) => (int)Math.Floor(a); // (a hull's cells lie round it)
        return (l.Sum(o => o.Mass), l.Sum(o => o.Count), new[] { F(lo.X), F(hi.X), F(lo.Y), F(hi.Y), F(lo.Z), F(hi.Z) });
    }

    /// <summary>Seen from ahead, from its right and a little from above, without perspective; what is much taller than wide lies at a slant. Each block's boxes, in its texture's mean colour.</summary>
    static void Draw(List<Vessel> l, byte[] sheet, int left, int sheetW)
    {
        const int K = 4, W = Hangar.PicW * K, H = Hangar.PicH * K; var v0 = l[0]; l = l.Where(v => Bearings.Of(v) != null || (v.BoundsCentre - v0.BoundsCentre).Len < v0.BoundsRadius * 1.5).ToList(); /* (not a station it stands off from) */ var bx3 = Measure(l).box; double tall = bx3[3] - bx3[2] + 1, wide = Math.Max(bx3[1] - bx3[0], bx3[5] - bx3[4]) + 1; V3 eye = M.Nrm(v0.Ex * .75 + v0.Ey * (tall > 3 * wide ? .25 : .5) - v0.Ez * .8), right = M.Nrm(M.Cross(v0.Ey, eye)), top = M.Cross(eye, right);
        if (tall > 3 * wide) { double a = -52 * Math.PI / 180; right = M.Rot(right, eye, a); top = M.Rot(top, eye, a); } var sun = M.Nrm(eye + top * .8 + right * -.5);
        double x0 = 1e18, x1 = -1e18, y0 = 1e18, y1 = -1e18; V3 mid = v0.BoundsCentre; (double x, double y, double z) P3(V3 p) { V3 q = p - mid; return (M.Dot(q, right), M.Dot(q, top), M.Dot(q, eye)); }
        foreach (var v in l) foreach (var c in v.Cells()) { var (x, y, _) = P3(v.ToWorld(c.x + .5, c.y + .5, c.z + .5)); x0 = Math.Min(x0, x - 1); x1 = Math.Max(x1, x + 1); y0 = Math.Min(y0, y - 1); y1 = Math.Max(y1, y + 1); }
        foreach (var v in l) foreach (var q in VesselPhysics.Get(v).Rotors) if (Math.Abs(v.DirToWorld(q.Dir).Len) > 0 && M.Dot(M.Nrm(v.DirToWorld(q.Dir)), v.Ey) > .5) { var (x, y, _) = P3(v.ToWorld(q.X + .5, q.Y + .5, q.Z + .5)); double r = (q.D.Diameter / 2) * .95; x0 = Math.Min(x0, x - r); x1 = Math.Max(x1, x + r); y0 = Math.Min(y0, y - r * .55); y1 = Math.Max(y1, y + r * .55); }
        double k = Math.Min((W - 4 * K) / (x1 - x0), (H - 4 * K) / (y1 - y0)), ox = W / 2.0 - (x0 + x1) / 2 * k, oy = H / 2.0 + (y0 + y1) / 2 * k; var z = new float[W * H]; Array.Fill(z, float.MinValue); var col = new (float r, float g, float b)[W * H]; var mean = new Dictionary<int, (float, float, float)>();
        foreach (var v in l) foreach (var c in v.Cells())
            {
                bool Shut(int dx, int dy, int dz) { int n = v.Get(c.x + dx, c.y + dy, c.z + dz); return n != 0 && DEFS[n] is { } nd && Whole(n); } if (Shut(1, 0, 0) && Shut(-1, 0, 0) && Shut(0, 1, 0) && Shut(0, -1, 0) && Shut(0, 0, 1) && Shut(0, 0, -1)) continue;
                if (!mean.TryGetValue(c.id, out var cm)) mean[c.id] = cm = Mean(c.id); var boxes = !v.InRing(c.x) && SEL[c.id] is { Length: > 0 } sb && !Whole(c.id) ? Blocks.CollisionOf(c.id, c.state) is { Length: > 0 } cb ? cb : sb : new[] { new BlockBox(0, 0, 0, 1, 1, 1) };
                bool inside = !v.InRing(c.x) && v.InHull(c.x, c.y, c.z); V3 In(V3 p) { if (!inside) return p; var r = v.Ring; V3 b = r.FromVessel(v.ToLocal(p)); double dx = b.X - r.Cx, dy = b.Y - r.Cy, rho = Math.Sqrt(dx * dx + dy * dy), most = r.RoutAt(b.Z - r.Z0) * .985; return rho <= most ? p : v.ToWorld(r.ToVessel(r.Cx + dx * most / rho, r.Cy + dy * most / rho, b.Z)); } // (what is built in is trimmed to the hull)
                foreach (var b in boxes) for (int f = 0; f < 6; f++)
                    {
                        V3 A(double i, double j) { double lo0 = b.X0, hi0 = b.X1, lo1 = b.Y0, hi1 = b.Y1, lo2 = b.Z0, hi2 = b.Z1; double x = f == 0 ? hi0 : f == 1 ? lo0 : lo0 + (hi0 - lo0) * i, y = f == 2 ? hi1 : f == 3 ? lo1 : lo1 + (hi1 - lo1) * (f < 2 ? i : j), q = f == 4 ? hi2 : f == 5 ? lo2 : lo2 + (hi2 - lo2) * (f < 2 ? j : f < 4 ? i : 0); if (f is 2 or 3) { x = lo0 + (hi0 - lo0) * i; q = lo2 + (hi2 - lo2) * j; } return In(v.ToWorld(c.x + x, c.y + y, c.z + q)); }
                        V3 p0 = A(0, 0), p1 = A(1, 0), p2 = A(1, 1), p3 = A(0, 1), n = M.Nrm(M.Cross(p1 - p0, p3 - p0)), m = v.ToWorld(c.x + (b.X0 + b.X1) / 2.0, c.y + (b.Y0 + b.Y1) / 2.0, c.z + (b.Z0 + b.Z1) / 2.0); V3 way = (p0 + p2) * .5 - m; if (v.InRing(c.x) && v.Ring.Hull) { if (f is not (2 or 3)) continue; way = v.ToWorld(c.x + .5, c.y + (f == 2 ? 6 : -5), c.z + .5) - m; } /* (a hull is 6 cm thick and bent: its outside by which way is out) */ if (M.Dot(n, way) < 0) n = n * -1; if (M.Dot(n, eye) <= 0) continue; float s = (float)(.42 + .62 * Math.Max(0, M.Dot(n, sun))); Tri(p0, p1, p2, s, cm); Tri(p0, p2, p3, s, cm);
                    }
            }
        foreach (var v in l) foreach (var q in VesselPhysics.Get(v).Rotors) for (int i = 0; i < 4; i++)
                {   // its blades
                    V3 ax = M.Nrm(v.DirToWorld(q.Dir)), u = M.Nrm(M.Cross(ax, v.Ex * .8 + v.Ez * .6 + v.Ey * .3)), w = M.Rot(u, ax, i * Math.PI / 2 + .35), side = M.Cross(ax, w) * ((q.D.Diameter / 2) * .05), hub = v.ToWorld(q.X + .5, q.Y + .5, q.Z + .5) + ax * .55, tip = hub + w * (q.D.Diameter / 2); Tri(hub - side, tip - side, tip + side, .55f, (.55f, .57f, .6f)); Tri(hub - side, tip + side, hub + side, .55f, (.55f, .57f, .6f));
                }
        void Tri(V3 a, V3 b, V3 c, float s, (float r, float g, float b) m)
        {
            var (ax, ay, az) = P3(a); var (bx, by, bz) = P3(b); var (cx, cy, cz) = P3(c); ax = ax * k + ox; bx = bx * k + ox; cx = cx * k + ox; ay = oy - ay * k; by = oy - by * k; cy = oy - cy * k; double area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Math.Abs(area) < 1e-9) return;
            int xa = Math.Max(0, (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx)))), xb = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)))), ya = Math.Max(0, (int)Math.Floor(Math.Min(ay, Math.Min(by, cy)))), yb = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
            for (int y = ya; y <= yb; y++) for (int x = xa; x <= xb; x++) { double px = x + .5, py = y + .5, w1 = ((px - ax) * (cy - ay) - (cx - ax) * (py - ay)) / area, w2 = ((bx - ax) * (py - ay) - (px - ax) * (by - ay)) / area, w0 = 1 - w1 - w2; if (w0 < -1e-6 || w1 < -1e-6 || w2 < -1e-6) continue; float d = (float)(az * w0 + bz * w1 + cz * w2); int o = y * W + x; if (d <= z[o]) continue; z[o] = d; col[o] = (m.r * s, m.g * s, m.b * s); }
        }
        for (int y = 0; y < Hangar.PicH; y++) for (int x = 0; x < Hangar.PicW; x++)
            {
                float r = 0, g = 0, b = 0; int n = 0; for (int j = 0; j < K; j++) for (int i = 0; i < K; i++) { int o = (y * K + j) * W + x * K + i; if (z[o] == float.MinValue) continue; r += col[o].r; g += col[o].g; b += col[o].b; n++; } if (n == 0) continue; int q = (y * sheetW + left + x) * 4; byte B(float c) => (byte)Math.Clamp(c / n * 255, 0, 255); sheet[q] = B(r); sheet[q + 1] = B(g); sheet[q + 2] = B(b); sheet[q + 3] = (byte)(255 * n / (K * K));
            }
    }
    static bool Whole(int id) => COLL[id] is null || COLL[id] is { Length: 1 } b && b[0].X0 <= 0 && b[0].Y0 <= 0 && b[0].Z0 <= 0 && b[0].X1 >= 1 && b[0].Y1 >= 1 && b[0].Z1 >= 1;
    static (float, float, float) Mean(int id)
    {
        int t = TEX[id], w = GameAssets.BlockTexW, h = GameAssets.BlockTexH; double r = 0, g = 0, b = 0, a = 0; for (int i = 0; i < w * h; i++) { int o = (t * w * h + i) * 4; if (o + 3 >= GameAssets.BlockLayers.Length) break; double al = GameAssets.BlockLayers[o + 3]; r += GameAssets.BlockLayers[o] * al; g += GameAssets.BlockLayers[o + 1] * al; b += GameAssets.BlockLayers[o + 2] * al; a += al; }
        if (a <= 0) return (.7f, .7f, .75f); return ((float)(r / a / 255), (float)(g / a / 255), (float)(b / a / 255));
    }
}
