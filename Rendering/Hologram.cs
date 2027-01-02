namespace CubePlanet;

/// <summary>
/// What builders and scanners show in the world: a structure still to be built as blue light, its edges drawn, a bright line going up through it, red where something is in the way; the drones' beams, and the block each is making, growing from its
/// foot up; a scanner's box, the side one is setting lit. Drawn while it is built, and before and after as long as its outline is on ("show"), or only while the machine's page is open. The drones themselves: MovingParts.AddDrones.
/// </summary>
public static class Hologram
{
    const double Range = 260; const int MostQuads = 14000;
    sealed class Shape { public int Ver = -1; public double At; public V3 Org; /** <summary>Aboard: the ship whose frame it is in (it turns and flies along).</summary> */ public Vessel On; public readonly List<float> Blue = new(), Red = new(); public double Low, High; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Shape> shapes = new(); static readonly List<BlockEntity> builders = new(), scanners = new(); static long looked; static int seenCount = -1; static GAlloc tri, line; static float[] buf = new float[4096]; static double last;
    /// <summary>The side of a scanner's box the mouse is on in its page (-1: none).</summary>
    public static int Side = -1;
    /// <summary>The machine whose page is open.</summary>
    public static BlockPos? Open;
    /// <summary>Quads drawn last (tests, benches).</summary>
    public static int Quads;

    static void Find()
    {
        long now = Environment.TickCount64; if (BlockStates.entities.Count == seenCount && now - looked < 1000) return; seenCount = BlockStates.entities.Count; looked = now; builders.Clear(); scanners.Clear(); foreach (var e in BlockStates.entities.Values) if (BEH[e.BlockId] is BuilderBehavior) builders.Add(e); else if (BEH[e.BlockId] is ScannerBehavior) scanners.Add(e);
    }
    internal static IReadOnlyList<BlockEntity> Builders { get { Find(); return builders; } }
    static bool Opened(BlockEntity e) => Open is { } o && o.Equals(e.Pos);

    // ---------- its faces ----------
    static readonly (int x, int y, int z)[] F = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    static readonly double[][][] Corner = { new[] { new double[] { 1, 0, 0 }, new double[] { 1, 1, 0 }, new double[] { 1, 1, 1 }, new double[] { 1, 0, 1 } }, new[] { new double[] { 0, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 1, 1 }, new double[] { 0, 0, 1 } }, new[] { new double[] { 0, 1, 0 }, new double[] { 1, 1, 0 }, new double[] { 1, 1, 1 }, new double[] { 0, 1, 1 } }, new[] { new double[] { 0, 0, 0 }, new double[] { 1, 0, 0 }, new double[] { 1, 0, 1 }, new double[] { 0, 0, 1 } }, new[] { new double[] { 0, 0, 1 }, new double[] { 1, 0, 1 }, new double[] { 1, 1, 1 }, new double[] { 0, 1, 1 } }, new[] { new double[] { 0, 0, 0 }, new double[] { 1, 0, 0 }, new double[] { 1, 1, 0 }, new double[] { 0, 1, 0 } } };
    /// <summary>The outside of what is still to be built: whole cells joined into long faces, thin things (plates, pipes) by their own box.</summary>
    static void Make(BuilderBehavior.Job j, Shape s)
    {
        s.Blue.Clear(); s.Red.Clear(); var b = j.B; var host = s.On = j.On.Mid.Vessel; V3 In(V3 w) => host != null ? host.ToLocal(w) : w; s.Org = In(j.On.Point(b.Cells[0], .5, .5, .5)); V3 up = UpOf(j); s.Low = 1e18; s.High = -1e18; var left = new Dictionary<(int, int, int), (int cell, bool shut)>(); var thin = new List<(int cell, bool shut)>();
        for (int p = 0; p < b.Pieces.Count; p++) if (!j.There[p] && !j.Busy.Contains(p)) foreach (int i in b.Pieces[p].Cells) { var c = b.Cells[i]; if (MODEL[c.Id] == ModelCube || DEFS[c.Id].Parts.Length > 0) left[(c.X, c.Y, c.Z)] = (i, j.Shut[p]); else thin.Add((i, j.Shut[p])); }
        void Add(bool shut, V3 a, V3 q, V3 r, V3 t) { var l = shut ? s.Red : s.Blue; if (l.Count / 12 >= MostQuads) return; foreach (V3 w in new[] { a, q, r, t }) { V3 d = In(w) - s.Org; l.Add((float)d.X); l.Add((float)d.Y); l.Add((float)d.Z); double h = M.Dot(d, up); s.Low = Math.Min(s.Low, h); s.High = Math.Max(s.High, h); } }
        var done = new HashSet<(int, int, int, int)>(); foreach (var ((x, y, z), (i, shut)) in left) for (int f = 0; f < 6; f++)
        {
            var (fx, fy, fz) = F[f]; if (left.ContainsKey((x + fx, y + fy, z + fz)) || done.Contains((x, y, z, f))) continue; var (ux, uz) = f < 2 ? (0, 1) : (1, 0); bool Same(int k) => left.TryGetValue((x + ux * k, y, z + uz * k), out var o) && o.shut == shut && !left.ContainsKey((x + ux * k + fx, y + fy, z + uz * k + fz)); // (as long as it goes on the same)
            int lo = 0, hi = 0; while (lo > -32 && Same(lo - 1)) lo--; while (hi < 32 && Same(hi + 1)) hi++; for (int k = lo; k <= hi; k++) done.Add((x + ux * k, y, z + uz * k, f)); var c0 = b.Cells[left[(x + ux * lo, y, z + uz * lo)].cell]; var c1 = b.Cells[left[(x + ux * hi, y, z + uz * hi)].cell];
            V3 P(int n) { var q = Corner[f][n]; bool far = (ux != 0 ? q[0] : q[2]) > .5; return j.On.Point(far ? c1 : c0, q[0], q[1], q[2]); } Add(shut, P(0), P(1), P(2), P(3));
        }
        foreach (var (i, shut) in thin) { var c = b.Cells[i]; var sel = SelectionOf(c.Id, j.On.State(c)); if (sel == null || sel.Length == 0) continue; var q = BlockBox.Bounds(sel); for (int f = 0; f < 6; f++) { V3 P(int n) { var k = Corner[f][n]; return j.On.Point(c, k[0] > .5 ? q.X1 : q.X0, k[1] > .5 ? q.Y1 : q.Y0, k[2] > .5 ? q.Z1 : q.Z0); } Add(shut, P(0), P(1), P(2), P(3)); } }
    }

    /// <summary>Up, in the frame its shape is in.</summary>
    static V3 UpOf(BuilderBehavior.Job j) { var m = j.On.Mid; return m.Vessel is { } v ? v.CellAxes(m.X, m.Y, m.Z).y : M.Nrm(m.Center); }

    // ---------- drawing ----------
    static void Index()
    {
        if (tri != null) return; const int N = 65536 / 4; var a = new ushort[N * 6]; var l = new ushort[N * 8]; for (int q = 0; q < N; q++) { int b = q * 4; int[] t = { 0, 1, 2, 0, 2, 3 }, e = { 0, 1, 1, 2, 2, 3, 3, 0 }; for (int k = 0; k < 6; k++) a[q * 6 + k] = (ushort)(b + t[k]); for (int k = 0; k < 8; k++) l[q * 8 + k] = (ushort)(b + e[k]); }
        tri = Gpu.Upload(a, a.Length, Array.Empty<byte>(), 0); line = Gpu.Upload(l, l.Length, Array.Empty<byte>(), 0);
    }
    /// <summary>Quads (12 floats each, from org) in one colour, filled or their edges. from, to: only those with a corner between two heights.</summary>
    static void Put(List<float> q, V3 org, float r, float g, float b, float a, bool edges, Vessel on = null)
    {
        int n = Math.Min(q.Count / 12, 65536 / 4); if (n == 0) return; Index(); if (buf.Length < n * 12) buf = new float[n * 12]; if (on != null) org = on.ToWorld(org); float ox = (float)(org.X - C0.X), oy = (float)(org.Y - C0.Y), oz = (float)(org.Z - C0.Z); var s = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(q); if (on != null) { float ax = (float)on.Ex.X, ay = (float)on.Ex.Y, az = (float)on.Ex.Z, bx = (float)on.Ey.X, by = (float)on.Ey.Y, bz = (float)on.Ey.Z, cx = (float)on.Ez.X, cy = (float)on.Ez.Y, cz = (float)on.Ez.Z; for (int i = 0; i < n * 12; i += 3) { float x = s[i], y = s[i + 1], z = s[i + 2]; buf[i] = ax * x + bx * y + cx * z + ox; buf[i + 1] = ay * x + by * y + cy * z + oy; buf[i + 2] = az * x + bz * y + cz * z + oz; } }
        else for (int i = 0; i < n * 12; i += 3) { buf[i] = s[i] + ox; buf[i + 1] = s[i + 1] + oy; buf[i + 2] = s[i + 2] + oz; }
        Gpu.Bind(edges ? pHlLine : pHlTri); Gpu.PushK(r, g, b, a); Gpu.DrawDynamicIndexed(buf, n * 12, edges ? line : tri, (uint)(n * (edges ? 8 : 6)), 0); Quads += n;
    }
    static V3 C0; static readonly List<float> tmp = new();
    static void Quad(V3 a, V3 b, V3 c, V3 d) { foreach (V3 w in new[] { a, b, c, d }) { V3 q = w - C0; tmp.Add((float)q.X); tmp.Add((float)q.Y); tmp.Add((float)q.Z); } }
    static void Flush(float r, float g, float b, float a, bool edges = false) { Put(tmp, C0, r, g, b, a, edges); tmp.Clear(); }
    /// <summary>A ray of light from a to b, so wide, turned to the eye.</summary>
    static void Ray(V3 a, V3 b, double wide) { V3 s = M.Cross(b - a, (a + b) * .5 - C0); if (s.Len < 1e-6) return; s = M.Nrm(s) * (wide / 2); Quad(a - s, a + s, b + s, b - s); }

    /// <summary>Each frame, after the world: all of it.</summary>
    internal static void Draw()
    {
        Quads = 0; Find(); double now = Renderer.NowMs / 1000, dt = Math.Clamp(now - last, 0, .1); last = now; if (builders.Count + scanners.Count == 0) return; C0 = new(C.x, C.y, C.z);
        foreach (var e in builders)
        {
            if (!e.Pos.Loaded || (e.Pos.Center - C0).Len > Range) continue; bool on = e.Num("build") > .5, page = Opened(e), open = page || e.Num("show") > .5 && e.Text.Length > 0; if (!on && !open && BuilderBehavior.Crewed(e) == 0) continue; var j = on ? BuilderBehavior.Of(e) : open ? BuilderBehavior.Fresh(e, page) : BuilderBehavior.Of(e); Fly(e, j, dt); if (j.B == null || j.On == null || !on && !open || j.Why != null || BuilderBehavior.Stands(e, j)) continue;
            var s = shapes.GetOrCreateValue(e); if (s.Ver != j.Ver && now - s.At > (j.B.Cells.Length > 8000 ? 1.2 : j.B.Cells.Length > 1500 ? .4 : .1)) { s.Ver = j.Ver; s.At = now; Make(j, s); }
            float beat = (float)(.5 + .5 * Math.Sin(now * 2.2)); Put(s.Blue, s.Org, .22f, .62f, 1, .055f + .03f * beat, false, s.On); Put(s.Blue, s.Org, .45f, .8f, 1, .3f, true, s.On); Put(s.Red, s.Org, 1, .2f, .12f, .28f, false, s.On); Put(s.Red, s.Org, 1, .4f, .3f, .6f, true, s.On); Sweep(s, UpOf(j), now); Work(e, j, dt);
        }
        foreach (var e in scanners) if ((Opened(e) || e.Num("show") > .5) && e.Pos.Loaded && !e.Pos.InCore && (e.Pos.Center - C0).Len < Range) Scan(e, now);
    }
    /// <summary>A bright line that goes up through what is still to be built.</summary>
    static void Sweep(Shape s, V3 up, double now)
    {
        if (s.Blue.Count == 0 || s.High <= s.Low) return; double h = s.Low + (s.High - s.Low) * (now / 3.5 % 1), band = Math.Max(.25, (s.High - s.Low) * .02); var q = s.Blue; for (int i = 0; i + 11 < q.Count; i += 12)
        {   // where the faces that stand cross it
            double a = 1e9, b = -1e9; for (int k = 0; k < 12; k += 3) { double v = q[i + k] * up.X + q[i + k + 1] * up.Y + q[i + k + 2] * up.Z; a = Math.Min(a, v); b = Math.Max(b, v); } if (b - a < .3 || h < a || h > b) continue;
            V3 P(int k) => s.Org + new V3(q[i + k * 3], q[i + k * 3 + 1], q[i + k * 3 + 2]); V3? one = null, two = null; for (int k = 0; k < 4; k++) { V3 u = P(k), w = P((k + 1) & 3); double hu = M.Dot(u - s.Org, up), hw = M.Dot(w - s.Org, up); if (hu <= h == hw <= h || Math.Abs(hw - hu) < 1e-6) continue; V3 x = u + (w - u) * ((h - hu) / (hw - hu)); if (one == null) one = x; else two = x; } if (one is { } l && two is { } r) { V3 W(V3 w) => s.On != null ? s.On.ToWorld(w) : w; Quad(W(l), W(r), W(r - up * band), W(l - up * band)); }
        }
        Flush(.6f, .95f, 1.3f, .4f);
    }
    /// <summary>The drones on their way: to over where they work, or home onto the builder.</summary>
    static void Fly(BlockEntity e, BuilderBehavior.Job j, double dt)
    {
        var (ax, up, az) = e.Pos.Axes(); double t = Renderer.NowMs / 1000; for (int i = 0; i < j.Drones.Count; i++)
        {
            var d = j.Drones[i]; V3 pad = Pad(e, i); if (!d.Out && d.Piece < 0) { d.Goes(e, pad); continue; } V3 to, at = d.Seen(e); if (d.Piece >= 0 && d.Piece < j.B.Pieces.Count) { V3 m = Middle(j, d.Piece); double a = i * 2.4 + t * .5, r = 1.1; to = m + up * (1.9 + .12 * Math.Sin(t * 3 + i)) + ax * (Math.Cos(a) * r) + az * (Math.Sin(a) * r); } else to = e.Num("build") > .5 && j.Idle <= 0 ? at : pad;
            V3 o = to - at; double far = o.Len, most = Math.Max(14, far * 2.5) * dt, go = Math.Min(far * (1 - Math.Exp(-5 * dt)), most); if (far > 1e-6) d.Goes(e, at + o * (go / far)); if (far < .03 && d.Piece < 0 && to.Equals(pad)) d.Out = false;
        }
    }
    /// <summary>Where a drone rests: on one of the builder's four pads (the fifth and on: inside it).</summary>
    internal static V3 Pad(BlockEntity e, int i) => MovingParts.PointOf(e.Pos, (i & 1) == 0 ? .25 : .75, i < 4 ? 1.06 : .6, (i & 2) == 0 ? .25 : .75);
    internal static V3 Middle(BuilderBehavior.Job j, int piece) { var p = j.B.Pieces[piece]; V3 s = new(); foreach (int i in p.Cells) s += j.On.Point(j.B.Cells[i], .5, .5, .5); return s / p.Cells.Length; }
    /// <summary>The drones' beams, the edge of the block each is making, and sparks.</summary>
    static void Work(BlockEntity e, BuilderBehavior.Job j, double dt)
    {
        if (j.Share < .01) return; foreach (var d in j.Drones) if (d.Piece >= 0) { V3 to = Edge(j, d, out _); Ray(d.Seen(e), to, .16); } Flush(.35f, .8f, 1.4f, .3f); foreach (var d in j.Drones) if (d.Piece >= 0) Ray(d.Seen(e), Edge(j, d, out _), .045); Flush(2.2f, 2.8f, 3.4f, .9f);
        foreach (var d in j.Drones) if (d.Piece >= 0) { foreach (int i in j.B.Pieces[d.Piece].Cells) { var c = j.B.Cells[i]; var q = Box(j, c); double f = Math.Clamp(d.Done / Math.Max(.01, d.Takes), 0, 1), y = q.Y0 + (q.Y1 - q.Y0) * f; Quad(j.On.Point(c, q.X0, y, q.Z0), j.On.Point(c, q.X1, y, q.Z0), j.On.Point(c, q.X1, y, q.Z1), j.On.Point(c, q.X0, y, q.Z1)); } if (rnd.NextDouble() < 12 * dt) Particles.Summon("welding", Edge(j, d, out V3 up), 1, up, ship: BuilderBehavior.Host(e)); } Flush(1.6f, 2.4f, 3, .65f);
    }
    static readonly Random rnd = new(5);
    internal static BlockBox Box(BuilderBehavior.Job j, Blueprint.Cell c) { var s = MODEL[c.Id] == ModelCube ? null : SelectionOf(c.Id, j.On.State(c)); return s == null || s.Length == 0 ? new BlockBox(0, 0, 0, 1, 1, 1) : BlockBox.Bounds(s); }
    /// <summary>Where a beam meets the block it makes: on its growing top, going round.</summary>
    static V3 Edge(BuilderBehavior.Job j, BuilderBehavior.Drone d, out V3 up)
    {
        var cells = j.B.Pieces[d.Piece].Cells; double t = Renderer.NowMs / 1000, f = Math.Clamp(d.Done / Math.Max(.01, d.Takes), 0, 1); var c = j.B.Cells[cells[(int)(t * 3) % cells.Length]]; var q = Box(j, c); double a = t * 9 + d.Piece; up = j.On.Axes(c).y; return j.On.Point(c, (q.X0 + q.X1) / 2 + (q.X1 - q.X0) * .45 * Math.Cos(a), q.Y0 + (q.Y1 - q.Y0) * f, (q.Z0 + q.Z1) / 2 + (q.Z1 - q.Z0) * .45 * Math.Sin(a * 1.3));
    }
    /// <summary>A scanner's box: its edges, a sheet of light going up and down in it, the side one is setting lit.</summary>
    static void Scan(BlockEntity e, double now)
    {
        var b = ScannerBehavior.Box(e); V3 P(double x, double y, double z) => MovingParts.PointOf(e.Pos, x, y, z); double x0 = b.x0 - .02, x1 = b.x1 + 1.02, y0 = b.y0 - .02, y1 = b.y1 + 1.02, z0 = b.z0 - .02, z1 = b.z1 + 1.02; void Face(int f) { V3 K(int n) { var c = Corner[f][n]; return P(c[0] > .5 ? x1 : x0, c[1] > .5 ? y1 : y0, c[2] > .5 ? z1 : z0); } Quad(K(0), K(1), K(2), K(3)); }
        for (int f = 0; f < 6; f++) Face(f); Put(tmp, C0, .22f, .62f, 1, .05f, false); Flush(.55f, .9f, 1.2f, .9f, true); if (Side >= 0 && Opened(e)) { Face(Side); Flush(1, .8f, .25f, .3f); }
        double y = y0 + (y1 - y0) * (.5 - .5 * Math.Cos(now * 1.5)); Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1)); Put(tmp, C0, .4f, .85f, 1.2f, .16f, false); Flush(.8f, 1.5f, 2, .9f, true);
        // its corners: short bright bars along the edges
        double lx = Math.Min(1, (x1 - x0) / 4), ly = Math.Min(1, (y1 - y0) / 4), lz = Math.Min(1, (z1 - z0) / 4); foreach (double x in new[] { x0, x1 }) foreach (double h in new[] { y0, y1 }) foreach (double z in new[] { z0, z1 }) { V3 k = P(x, h, z); Ray(k, P(x + (x == x0 ? lx : -lx), h, z), .06); Ray(k, P(x, h + (h == y0 ? ly : -ly), z), .06); Ray(k, P(x, h, z + (z == z0 ? lz : -lz)), .06); } Flush(1.2f, 2, 2.6f, .9f);
    }
}
