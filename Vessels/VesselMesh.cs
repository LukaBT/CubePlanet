namespace CubePlanet;

/// <summary>
/// The quads of a vessel in its local coordinates, rebuilt when its cells change (Vessel.Ver); each frame they are turned and moved to the
/// vessel's frame and drawn with the terrain pipeline (MovingParts.AddVessels). Full cubes and model boxes with their face textures in each
/// block's state (turned with its facing), crossed sprites for plants; faces against an opaque neighbour cube are left out.
/// </summary>
public static class VesselMesh
{
    /// <summary>A quad: corners A, B, C, D (texture u0 v0, u0 v1, u1 v1, u1 v0), its normal, texture layer and coordinates. Flip (sections):
    /// A, B, C, D run clockwise seen from the front, so it is drawn D, C, B, A.</summary>
    public struct LQ { public V3 A, B, C, D, N; public float Lay, U0, V0, U1, V1; public bool Flip, Water; public ushort Sh; } // Sh: its light (VesselLight.Shade)

    public static List<LQ> Get(Vessel v)
    {
        if (v.Mesh != null && v.MeshVer == v.Ver) return v.Mesh;
        v.Mesh = Build(v); v.MeshVer = v.Ver; return v.Mesh;
    }

    /// <summary>A part of a vessel's mesh within ~16 m of its own origin O (vessel frame): drawn as one batch around it, left out when out of
    /// view (Camera.Vis with radius Rad). Each quad is wound so its front faces along N (drawn one sided).</summary>
    public sealed class Section { public V3 O; public double Rad; public LQ[] Q, W; public int ExtN; internal object G; } // (G: its copy on the GPU, MovingParts) // (W: its water's faces, drawn in the water pass; ExtN: Q's first ExtN face outside, the rest inside: only those outside cast sun shadows)
    /// <summary>The vessel's mesh in sections, one per 16^3 chunk of its grid (a ring's: 16 cells around, 16 layers, 16 along its axis:
    /// about 16 m), each made again only when a change touched it (Vessel.MarkMesh): placing a block on a big station rebuilds a few
    /// sections, not the whole mesh.</summary>
    public static List<Section> Sections(Vessel v)
    {
        if (v.MeshByChunk == null)
        {
            if (v.Light is not { Built: true }) VesselLight.Build(v); else v.Light.SkyCols.Clear();
            v.MeshByChunk = new(); v.MeshDirty.Clear(); v.LightDirty.Clear(); v.MeshSections = null;
            // all at once on all cores; drawn, a big one by its nearest parts first over some frames (a ring station's 3,000 sections, one after
            // the other before anything was drawn, held the first frame up by two seconds)
            if (double.IsPositiveInfinity(MeshBudgetMs) || v.Chunks.Count <= Few) RebuildAll(v, v.Chunks.Keys.ToArray(), double.PositiveInfinity, false, out _); else v.MeshDirty.UnionWith(v.Chunks.Keys);
        }
        {
            VesselLight.CheckRooms(); // a room filled, opened or went: inside and out change in its cells
            if (v.MeshDirty.Count > 0) Remeshed(v);
            if (v.LightDirty.Count > 0) Relit(v);
        }
        return v.MeshSections ??= v.MeshByChunk.Values.ToList();
    }
    /// <summary>Milliseconds a frame for sections made again after a change (all vessels), nearest the camera first, at least one a
    /// frame; the rest keep their old meshes till their turn. Infinite (all at once) unless the renderer sets it: water spilling across a
    /// ring station's park changed a few sections every 0.1 s, and making them all at once on the main thread took frames of 20 to 37 ms.</summary>
    public static double MeshBudgetMs = double.PositiveInfinity; static long meshFrame = -1; static double meshUsed;
    /// <summary>Up to this many sections to make again are an edit; more, a vessel first seen: it gets more of the frame.</summary>
    const int Few = 64; const double FirstBudgetMs = 10;
    static void Remeshed(Vessel v)
    {
        if (meshFrame != ChunkLoader.frameNo) { meshFrame = ChunkLoader.frameNo; meshUsed = 0; }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); double Ms() => (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        long[] order; bool first = v.MeshDirty.Count > Few; double budget = first ? Math.Max(MeshBudgetMs, FirstBudgetMs) : MeshBudgetMs;
        if (double.IsPositiveInfinity(MeshBudgetMs) || v.MeshDirty.Count == 1) order = v.MeshDirty.ToArray();
        else
        {   // the nearest first; many: by the batches they are drawn in (2 x 2 x 2 sections: MovingParts), so each is uploaded once, whole
            V3 cam = v.ToLocal(new V3(C.x, C.y, C.z)); int s = first ? 2 : 1;
            order = v.MeshDirty.Select(k => { var (cx, cy, cz) = Vessel.Unkey(k); int bx = first ? cx >> 1 : cx, by = first ? cy >> 1 : cy, bz = first ? cz >> 1 : cz; return (k, b: Vessel.CellKey(bx, by, bz), d: (v.Point((bx + .5) * 16 * s, (by + .5) * 16 * s, (bz + .5) * 16 * s) - cam).Len2); }).OrderBy(q => q.d).ThenBy(q => q.b).Select(q => q.k).ToArray();
        }
        int n = RebuildAll(v, order, budget - meshUsed - Ms(), false, out _);
        for (int i = 0; i < n; i++) { v.LightDirty.Remove(order[i]); v.MeshDirty.Remove(order[i]); }
        meshUsed += Ms(); v.MeshSections = null;
    }
    /// <summary>Milliseconds a frame for sections made again for their light only (a room filled: a ring station's whole town, over seconds).</summary>
    public static double LightBudgetMs = 4; static long budgetFrame = -1; static double budgetUsed;
    /// <summary>Sections whose light changed, nearest the camera first, within <see cref="LightBudgetMs"/> (their old meshes drawn till then).</summary>
    static void Relit(Vessel v)
    {
        if (budgetFrame != ChunkLoader.frameNo) { budgetFrame = ChunkLoader.frameNo; budgetUsed = 0; } // (one budget for all vessels)
        if (budgetUsed > LightBudgetMs) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); V3 cam = v.ToLocal(new V3(C.x, C.y, C.z));
        var order = v.LightDirty.Select(k => { var (cx, cy, cz) = Vessel.Unkey(k); return (k, d: (v.Point(cx * 16 + 8, cy * 16 + 8, cz * 16 + 8) - cam).Len2); }).OrderBy(t => t.d).Select(t => t.k).ToArray();
        int n = RebuildAll(v, order, LightBudgetMs - budgetUsed, true, out bool other); if (other) v.MeshSections = null; for (int i = 0; i < n; i++) v.LightDirty.Remove(order[i]);
        budgetUsed += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
    [ThreadStatic] static List<LQ> quads;
    /// <summary>The box lo..hi grown to hold a face's corners.</summary>
    public static void Grow(ref V3 lo, ref V3 hi, in LQ q) { Grow(ref lo, ref hi, q.A); Grow(ref lo, ref hi, q.B); Grow(ref lo, ref hi, q.C); Grow(ref lo, ref hi, q.D); }
    static void Grow(ref V3 lo, ref V3 hi, V3 p) { lo = new V3(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new V3(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); }
    [ThreadStatic] static ushort curSh; // (set by each cell before its faces)
    /// <summary>A face's light: from the cell it faces; a face inside its cell (a plate's, a post's) from the cell beyond it that way too when
    /// light passes there (a hull plate at the top of its cell: its outer face is outside, though its cell is in the hall), else the cell's own.</summary>
    static ushort FaceShade(Vessel v, int x, int y, int z, int fc, bool edge, bool sky)
    {
        int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc];
        return edge || VesselLight.Pass(v.Get(nx, ny, nz)) ? VesselLight.Shade(v, nx, ny, nz, sky) : VesselLight.Shade(v, x, y, z, sky);
    }
    static bool SameLight(LQ[] a, LQ[] b) { for (int i = 0; i < a.Length; i++) if (a[i].Sh != b[i].Sh || a[i].Lay != b[i].Lay) return false; return true; }
    /// <summary>Sections made again (for a change, for light) and their time (Stopwatch ticks; the benches).</summary>
    public static long Rebuilds, RebuildTicks, RebuildMax, LightRebuilds;
    /// <summary>Does jobs 0, 1, 2 ... of n on all cores, each core the next one as it gets free, until ms have gone by (at least one is done); the
    /// caller waits. How many were done: the first so many of them.</summary>
    public static int SideBySide(int n, double ms, Action<int> job)
    {
        if (n <= 0) return 0; if (n == 1) { job(0); return 1; }
        long end = double.IsPositiveInfinity(ms) ? long.MaxValue : System.Diagnostics.Stopwatch.GetTimestamp() + (long)(Math.Max(0, ms) * System.Diagnostics.Stopwatch.Frequency / 1000); int next = 0;
        void Work() { do { int i = Interlocked.Increment(ref next) - 1; if (i >= n) return; job(i); } while (System.Diagnostics.Stopwatch.GetTimestamp() < end); }
        int cores = Math.Min(n, Environment.ProcessorCount); Parallel.For(0, cores, new ParallelOptions { MaxDegreeOfParallelism = cores }, w => { if (w == 0 || System.Diagnostics.Stopwatch.GetTimestamp() < end) Work(); });
        return Math.Min(n, next);
    }
    /// <summary>Makes the sections keys[0..] again side by side for ms (they only read the vessel; the caller waits, so nothing changes it meanwhile).
    /// How many were made; other: any is another than before.</summary>
    static int RebuildAll(Vessel v, long[] keys, double ms, bool lightOnly, out bool other)
    {
        var made = new Section[keys.Length]; int n = SideBySide(keys.Length, ms, i => made[i] = Rebuild(v, keys[i], lightOnly)); other = false;
        for (int i = 0; i < n; i++)
        {
            long k = keys[i]; v.MeshByChunk.TryGetValue(k, out var was); if (ReferenceEquals(was, made[i])) continue;
            other = true; v.MeshByChunk.Remove(k); if (made[i] != null) v.MeshByChunk[k] = made[i];
        }
        return n;
    }
    static Section Rebuild(Vessel v, long key, bool lightOnly)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { return Make(v, key, lightOnly); }
        finally
        {
            long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0; Interlocked.Increment(ref Rebuilds); Interlocked.Add(ref RebuildTicks, dt); RebuildMax = Math.Max(RebuildMax, dt); if (lightOnly) Interlocked.Increment(ref LightRebuilds);
            if (Environment.GetEnvironmentVariable("LIGHT_DBG") != null && dt * 1000.0 / System.Diagnostics.Stopwatch.Frequency > 6) { var (cx, cy, cz) = Vessel.Unkey(key); Console.WriteLine($"  MESHDBG {v.Name} section {cx * 16 - (v.InRing(cx * 16) ? Vessel.RX : 0)},{cy * 16},{cz * 16} {(v.InRing(cx * 16) ? "ring" : "straight")}: {dt * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.0} ms, {(v.MeshByChunk.TryGetValue(key, out var sct) ? sct.Q.Length + sct.W.Length : 0)} faces, {(v.Chunks.TryGetValue(key, out var ch) ? ch.Count : 0)} blocks"); }
        }
    }
    /// <summary>The section of one chunk (null: nothing to draw in it); made for its light alone and the same as before: the one before.</summary>
    static Section Make(Vessel v, long key, bool lightOnly)
    {
        var keep = lightOnly && v.MeshByChunk.TryGetValue(key, out var was) ? was : null;
        if (!v.Chunks.TryGetValue(key, out var ch) || ch.Count == 0 || v.Rock != null && Deep(v, ch)) return null;
        var l = quads ??= new(); l.Clear(); // (each thread's own, used again: a station's sections made garbage by the hundred MB)
        VesselLight.BeginSection(v, ch.CX, ch.CZ);
        try
        {
            for (int i = 0; i < ch.Ids.Length; i++)
                if (ch.Ids[i] != 0 && !(v.Rock != null && Inside(ch.Ids, i))) CellQuads(l, v, ch.CX * 16 + (i & 15), ch.CY * 16 + (i >> 8), ch.CZ * 16 + ((i >> 4) & 15), ch.Ids[i], ch.St?[i] ?? 0);
        }
        finally { VesselLight.EndSection(); }
        if (l.Count == 0) return null;
        V3 lo = new(1e18, 1e18, 1e18), hi = -lo; int water = 0, outside = 0;
        for (int i = 0; i < l.Count; i++)
        {
            var q = l[i]; q.Flip = M.Dot(M.Cross(q.B - q.A, q.C - q.A), q.N) < 0; l[i] = q; // drawn counter-clockwise seen from the front
            Grow(ref lo, ref hi, q); if (q.Water) water++; else if ((q.Sh & 4095) == VesselLight.Exterior) outside++;
        }
        V3 ctr = (lo + hi) * .5;
        // the faces outside first (they alone cast the sun's shadows: inside a sealed room no sunlight falls, and what is inside is behind
        // the walls that are outside)
        var qs = new LQ[l.Count - water]; var ws = water > 0 ? new LQ[water] : Array.Empty<LQ>(); int ie = 0, ii = outside, iw = 0;
        foreach (var q in l) if (q.Water) ws[iw++] = q; else if ((q.Sh & 4095) == VesselLight.Exterior) qs[ie++] = q; else qs[ii++] = q;
        var ns = new Section { O = ctr, Rad = (hi - ctr).Len, Q = qs, W = ws, ExtN = outside };
        // made again for its light alone and the same as before: the old one kept (no upload)
        if (keep != null && keep.Q.Length == ns.Q.Length && keep.W.Length == ns.W.Length && keep.ExtN == ns.ExtN && SameLight(keep.Q, ns.Q)) ns = keep;
        return ns;
    }

    /// <summary>A loose moon's chunk with solid ones on all sides: nothing of it to see (and no need to work out what is in it).</summary>
    static bool Deep(Vessel v, VesselChunk c) { if (!c.Solid) return false; for (int k = 0; k < 6; k++) if (!(v.Chunks.TryGetValue(Vessel.CellKey(c.CX + DX[k], c.CY + DY[k], c.CZ + DZ[k]), out var n) && n.Solid)) return false; return true; }
    /// <summary>A cell with solid cubes all round it in its own chunk: most of a loose moon's (asked cell by cell in the vessel's table they took ten times as long).</summary>
    static bool Inside(ushort[] d, int i) { int x = i & 15, z = i >> 4 & 15, y = i >> 8; return x is > 0 and < 15 && y is > 0 and < 15 && z is > 0 and < 15 && OPQ[d[i]] != 0 && OPQ[d[i - 1]] != 0 && OPQ[d[i + 1]] != 0 && OPQ[d[i - 16]] != 0 && OPQ[d[i + 16]] != 0 && OPQ[d[i - 256]] != 0 && OPQ[d[i + 256]] != 0; }
    static readonly BlockBox Full = new(0, 0, 0, 1, 1, 1);
    public static List<LQ> Build(Vessel v)
    {
        var o = new List<LQ>();
        foreach (var (x, y, z, id, state) in v.Cells()) CellQuads(o, v, x, y, z, id, state);
        return o;
    }
    /// <summary>The quads of one cell (faces against an opaque neighbour, or the same block the same way round, left out).</summary>
    static void CellQuads(List<LQ> o, Vessel v, int x, int y, int z, int id, int state)
    {
        {
            var d = DEFS[id]; if (d == null) return;
            if (LIQ[id])
            {   // loose water on a vessel (VesselWater): a block of it, its faces only toward what isn't water (or opaque), its surface an
                // eighth below the cell's top unless more lies over it
                int n0 = o.Count;
                WaterQuads(o, v, x, y, z, id, d.Faces);
                for (int i = n0; i < o.Count; i++) { var q = o[i]; q.Water = true; o[i] = q; } // drawn as water (MovingParts.DrawVesselWater), not as a block
                return;
            }
            if (id == Blocks.Ice && state is > 0 and < 8) { Box(o, v, x, y, z, new BlockBox(0, 0, 0, 1, state / 8.0, 1), d.Faces, id, state); return; } // ice of a few levels (VesselWater)
            var va = Varies(id, state) ? Variant(id, state) : null;
            var faces = va?.Faces ?? d.Faces;
            curSh = VesselLight.Shade(v, x, y, z); // (crossed quads, a sign's letters: their own cell; Box sets each face's)
            if (d.Model == "flames")
            {   // fire aboard: its sheets on the sides it clings to
                V3 P(V3 q) => v.Point(x + q.X, y + q.Y, z + q.Z); V3 nu = v.CellDir(x, y, z, new V3(0, 1, 0)); float fl = LayTex(id, d.Faces[0]);
                Flames.Sheets(Flames.Sides(k => k switch { 0 => v.Get(x, y - 1, z), 1 => v.Get(x + 1, y, z), 2 => v.Get(x - 1, y, z), 3 => v.Get(x, y, z + 1), 4 => v.Get(x, y, z - 1), _ => v.Get(x, y + 1, z) }), (a, b, c, e) => { V3 n = M.Nrm(M.Cross(P(c) - P(a), P(e) - P(b))); if (n.Len2 < .5) n = nu; Add(o, P(a), P(b), P(c), P(e), n, fl, 0, 0, 16, 16); Add(o, P(a), P(b), P(c), P(e), -n, fl, 0, 0, 16, 16); });
                return;
            }
            if (d.Model == "cross")
            {   // crossed quads, turned with the block any way up (a crop on farmland on a wall); v = 0 at their bottom like the boxes' sides
                int po = ORIENT[id] ? BlockOrient.Of(state) : 0;
                float lay = LayTex(id, (HASVAR[id] ? Variant(id, state & ~BlockOrient.Mask).Faces : d.Faces)[0]);
                V3 T(double a, double b, double c) { var t = BlockOrient.TurnPoint(po, a, b, c); return v.Point(x + t.X, y + t.Y, z + t.Z); } // a ring cell: bent onto the ring
                // each from both sides: the pipeline culls back faces, so one side each left a plant (grass, flowers, crops) invisible from a
                // quarter of the directions round it, where both quads face away (the planet's mesher draws them both ways)
                V3 n1 = v.CellDir(x, y, z, M.Nrm(BlockOrient.Turn(po, new V3(1, 0, -1)))), n2 = v.CellDir(x, y, z, M.Nrm(BlockOrient.Turn(po, new V3(1, 0, 1))));
                V3 a1 = T(0, 0, 0), b1 = T(0, 1, 0), c1 = T(1, 1, 1), d1 = T(1, 0, 1), a2 = T(1, 0, 0), b2 = T(1, 1, 0), c2 = T(0, 1, 1), d2 = T(0, 0, 1);
                Add(o, a1, b1, c1, d1, n1, lay, 0, 0, 16, 16); Add(o, a1, b1, c1, d1, -n1, lay, 0, 0, 16, 16);
                Add(o, a2, b2, c2, d2, n2, lay, 0, 0, 16, 16); Add(o, a2, b2, c2, d2, -n2, lay, 0, 0, 16, 16);
                return;
            }
            if (d.Cabin != null)
            {   // a cabin: drawn whole with its main cell, a smooth shell, outside in the daylight, inside in its own light
                if (d.PartOf((uint)state) != 0) return; var turn = Cabin.Turner(d, state); V3 zero = turn(new V3()); var seat = Cabin.Seat(v.At(x, y, z)); ushort shIn = VesselLight.Shade(v, seat.X, seat.Y, seat.Z), shOut = VesselLight.Exterior; V3 at = new(x, y, z);
                foreach (var q in d.Cabin.Look(Cabin.Open(id, state, Cabin.DoorField), Cabin.Open(id, state, Cabin.TopField))) { curSh = q.In ? shIn : shOut; Add(o, at + turn(q.A), at + turn(q.B), at + turn(q.C), at + turn(q.D), turn(q.N) - zero, LayTex(id, d.Texture(q.Tex)), q.U0, q.V0, q.U1, q.V1); }
                return;
            }
            if (d.Model == "boxes")
            {
                foreach (var mb in va?.Boxes ?? d.Boxes) Box(o, v, x, y, z, mb.Box, mb.Faces, id, state);
                if (SignBehavior.IsSign(id) && v.Entity(x, y, z) is { } se)
                {   // a sign's letters, in the mesh (drawn every frame they cost more than the town's other drawing)
                    V3 n = v.CellDir(x, y, z, SignBehavior.Face(se).outN);
                    foreach (var (bl, tl, tr, br, tex) in SignBehavior.Glyphs(se))
                        Add(o, v.Point(x + bl.X, y + bl.Y, z + bl.Z), v.Point(x + tl.X, y + tl.Y, z + tl.Z), v.Point(x + tr.X, y + tr.Y, z + tr.Z), v.Point(x + br.X, y + br.Y, z + br.Z), n, LayTex(id, tex), 0, 0, 16, 16);
                }
                return;
            }
            Box(o, v, x, y, z, Full, faces, id, state); // cube (and attached / other models: a cube for now)
        }
    }

    /// <summary>Height of a liquid cell's surface in it (0..1, flat: for checks and maps; drawn, each corner is the mean of the cells round it):
    /// its cell's top when it reaches it (WaterSurface.ToTop), else its level's.</summary>
    internal static double WaterTop(Vessel v, int x, int y, int z)
    {
        int lv = VesselWater.Level(v, x, y, z);
        return WaterSurface.ToTop(v.Get(x, y + 1, z), lv) ? 1 : WaterSurface.Height(lv);
    }
    /// <summary>A liquid cell's faces by <see cref="WaterSurface"/>'s rules, the same as the planet's (Mesher): its surface smooth from cell to
    /// cell, the step down beside an open surface, its surface under a cover it doesn't reach, ledges, faces against a block that isn't opaque
    /// a centimetre in. Its corners bent onto a ring like its blocks'.</summary>
    static void WaterQuads(List<LQ> o, Vessel v, int x, int y, int z, int id, int[] faces)
    {
        int ua = v.Get(x, y + 1, z); bool toTop = WaterSurface.ToTop(ua, VesselWater.Level(v, x, y, z));
        curSh = VesselLight.Shade(v, x, y, z); // (inside a ring's hall or a sealed room its water is lit as its blocks are: MovingParts.UploadQuads)
        double Vh(int vx, int vy, int vz) // a surface corner's height: the mean of the surface cells round it
        {
            var m = new WaterSurface.Mean();
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++)
                {
                    int cx = vx - 1 + a, cz = vz - 1 + b;
                    if (WaterSurface.Surface(v.Get(cx, vy - 1, cz), v.Get(cx, vy, cz))) m.Add(VesselWater.Level(v, cx, vy - 1, cz));
                }
            return m.Value;
        }
        for (int fc = 0; fc < 6; fc++)
        {
            int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc], nb = v.Get(nx, ny, nz);
            bool wall = WaterSurface.Wall(fc, nb, toTop, DY[fc] == 0 && Wet(nb) ? v.Get(nx, y + 1, nz) : 0);
            if (WaterSurface.Hidden(fc, id, nb, wall, toTop)) continue;
            bool led = DY[fc] == 0 && WaterSurface.Ledge(fc, wall, v.Get(x, y - 1, z), v.Get(nx, y - 1, nz));
            double ins = WaterSurface.InsetOf(fc, nb); var c = CN[fc]; var p = new V3[4];
            for (int i = 0; i < 4; i++)
            {
                int cx = c[i * 3], c1 = c[i * 3 + 1], cz = c[i * 3 + 2];
                double yy = WaterSurface.CornerOf(c1 == 1, toTop, wall, led) switch
                {
                    WaterSurface.Corner.Surface => y + Vh(x + cx, y + 1, z + cz),
                    WaterSurface.Corner.Ledge => y - 1 + Vh(x + cx, y, z + cz),
                    _ => y + c1
                };
                p[i] = v.Point(x + cx - DX[fc] * ins, yy - DY[fc] * ins, z + cz - DZ[fc] * ins);
            }
            var n = v.CellDir(x, y, z, new V3(DX[fc], DY[fc], DZ[fc]));
            Add(o, p[0], p[1], p[2], p[3], n, LayTex(id, faces[fc]), 0, 0, 16, 16);
        }
    }
    static void Box(List<LQ> o, Vessel v, int x, int y, int z, BlockBox b, int[] faces, int id, int state)
    {
        double[] lo = { b.X0, b.Y0, b.Z0 }, hi = { b.X1, b.Y1, b.Z1 };
        if (v.Ring is { Hull: true } && !v.InRing(x) && v.CutBySkin(x, y, z)) { CutBox(o, v, x, y, z, lo, hi, faces, id, state); return; }
        for (int fc = 0; fc < 6; fc++)
        {
            int k = fc / 2; bool pos = fc % 2 == 0; double c = pos ? hi[k] : lo[k];
            // a face on the cell's side against an opaque cube next to it is hidden
            // so is one against the same block the same way round next to it, when the box reaches right across the cell that way: the two
            // faces are the same square (a wall of plates: the edges between them)
            if (pos && c >= 1 || !pos && c <= 0)
            {
                int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc], nid = v.Get(nx, ny, nz);
                if (OPQ[nid] != 0 || nid == id && lo[k] <= 0 && hi[k] >= 1 && v.StateAt(nx, ny, nz) == state) continue;
            }
            int ia = k == 0 ? 2 : 0, ib = k == 1 ? 2 : 1; // face plane axes: x -> (z, y), y -> (x, z), z -> (x, y)
            curSh = FaceShade(v, x, y, z, fc, pos && c >= 1 || !pos && c <= 0, RINGSKY[id]);
            // every corner through the vessel's cell mapping: a ring cell's box is bent onto the ring like the planet's band cells
            V3 P(double a, double bb) { var q = new double[3]; q[k] = c; q[ia] = a; q[ib] = bb; return v.Point(x + q[0], y + q[1], z + q[2]); }
            double a0 = lo[ia], a1 = hi[ia], b0 = lo[ib], b1 = hi[ib];
            float V(double t) => (float)(t * 16); // this pipeline: v = 0 at the bottom of a side face (as MovingParts boxes)
            var n = v.CellDir(x, y, z, new V3(k == 0 ? (pos ? 1 : -1) : 0, k == 1 ? (pos ? 1 : -1) : 0, k == 2 ? (pos ? 1 : -1) : 0));
            Add(o, P(a0, b0), P(a0, b1), P(a1, b1), P(a1, b0), n, LayTex(id, faces[fc]), (float)(a0 * 16), V(b0), (float)(a1 * 16), V(b1));
        }
    }
    /// <summary>A box in a straight cell the hull's skin cuts, trimmed to the skin's inner face (a deck's or a bulkhead's edge: VESSELS.md
    /// section 19, step 4). Its faces across the axis (a deck's top and bottom) in strips 1/8 m wide, each a trapezoid to the circle; its faces
    /// along the axis cut straight where they meet it. The curved cut itself is against the skin: not drawn.</summary>
    static void CutBox(List<LQ> o, Vessel v, int x, int y, int z, double[] lo, double[] hi, int[] faces, int id, int state)
    {
        var r = v.Ring; double ax = r.Cy - x, az = r.Cx - z, wy = y - r.Z0; // the axis in the cell's own 0..1 coordinates (x, z: a hull's axis is y)
        double Ri(double h) => r.RinAt(wy + h); // the skin's inner radius at height h in the cell (its nose narrows up)
        double Hr(double ri, double d) => d * d >= ri * ri ? 0 : Math.Sqrt(ri * ri - d * d); // half the circle's chord at distance d from the axis
        for (int fc = 0; fc < 6; fc++)
        {
            int k = fc / 2; bool pos = fc % 2 == 0; double c = pos ? hi[k] : lo[k];
            if (pos && c >= 1 || !pos && c <= 0)
            {
                int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc], nid = v.Get(nx, ny, nz);
                if (nid == id && lo[k] <= 0 && hi[k] >= 1 && v.StateAt(nx, ny, nz) == state) continue; // (an opaque neighbour may itself be cut: drawn)
            }
            int ia = k == 0 ? 2 : 0, ib = k == 1 ? 2 : 1;
            curSh = FaceShade(v, x, y, z, fc, pos && c >= 1 || !pos && c <= 0, false);
            V3 P(double a, double bb) { var q = new double[3]; q[k] = c; q[ia] = a; q[ib] = bb; return new V3(x + q[0], y + q[1], z + q[2]); }
            var n = new V3(k == 0 ? (pos ? 1 : -1) : 0, k == 1 ? (pos ? 1 : -1) : 0, k == 2 ? (pos ? 1 : -1) : 0); float lay = LayTex(id, faces[fc]);
            double a0 = lo[ia], a1 = hi[ia], b0 = lo[ib], b1 = hi[ib];
            if (k == 0 || k == 2)
            {   // along the axis: a plane at x (or z) = c, the circle cuts it to a band of z (or x); up a nose the band narrows with height
                // (strips 1/8 m high, each a trapezoid)
                double dd = c - (k == 0 ? ax : az), m = k == 0 ? az : ax; int nh = Math.Abs(Ri(b0) - Ri(b1)) < 1e-9 ? 1 : Math.Max(1, (int)Math.Ceiling((b1 - b0) * 8));
                for (int j = 0; j < nh; j++)
                {
                    double y0 = b0 + (b1 - b0) * j / nh, y1 = b0 + (b1 - b0) * (j + 1) / nh, h0 = Hr(Ri(y0), dd), h1 = Hr(Ri(y1), dd);
                    double l0 = Math.Max(a0, m - h0), u0 = Math.Min(a1, m + h0), l1 = Math.Max(a0, m - h1), u1 = Math.Min(a1, m + h1);
                    if (u0 - l0 < 1e-4 && u1 - l1 < 1e-4) continue;
                    if (u0 < l0) l0 = u0 = Math.Clamp(m, a0, a1); if (u1 < l1) l1 = u1 = Math.Clamp(m, a0, a1);
                    Add(o, P(l0, y0), P(l1, y1), P(u1, y1), P(u0, y0), n, lay, (float)((l0 + l1) * 8), (float)(y0 * 16), (float)((u0 + u1) * 8), (float)(y1 * 16));
                }
                continue;
            }
            double ri = Ri(c); if (ri <= 0) continue; double H(double d) => Hr(ri, d); // across the axis: the circle at this face's height
            // across the axis (x = a, z = b): strips along x, each a trapezoid in z to the circle's chord, only where the chord reaches the
            // face's z range (at its ends it just touches the range's edge nearest the axis)
            double db = az < b0 ? b0 - az : az > b1 ? az - b1 : 0; if (db >= ri) continue;
            double ext = Math.Sqrt(ri * ri - db * db); a0 = Math.Max(a0, ax - ext); a1 = Math.Min(a1, ax + ext); if (a1 - a0 < 1e-4) continue;
            int ns = Math.Max(1, (int)Math.Ceiling((a1 - a0) * 8));
            for (int i = 0; i < ns; i++)
            {
                double s0 = a0 + (a1 - a0) * i / ns, s1 = a0 + (a1 - a0) * (i + 1) / ns, h0 = H(s0 - ax), h1 = H(s1 - ax);
                double l0 = Math.Max(b0, az - h0), u0 = Math.Min(b1, az + h0), l1 = Math.Max(b0, az - h1), u1 = Math.Min(b1, az + h1);
                if (u0 <= l0 && u1 <= l1) continue;
                if (u0 < l0) l0 = u0 = Math.Clamp(az, b0, b1); if (u1 < l1) l1 = u1 = Math.Clamp(az, b0, b1); // (rounding: the chord just at the range's edge)
                Add(o, P(s0, l0), P(s0, u0), P(s1, u1), P(s1, l1), n, lay, (float)(s0 * 16), (float)((l0 + l1) * 8), (float)(s1 * 16), (float)((u0 + u1) * 8));
            }
        }
    }
    static void Add(List<LQ> o, V3 a, V3 b, V3 c, V3 d, V3 n, float lay, float u0, float v0, float u1, float v1) =>
        o.Add(new LQ { A = a, B = b, C = c, D = d, N = n, Lay = lay, U0 = u0, V0 = v0, U1 = u1, V1 = v1, Sh = curSh });
}
