namespace CubePlanet;

/// <summary>
/// Moving parts of blocks (properties.definition.moving_parts: blades, shafts, rotors): built every frame on the CPU, turned to the block
/// entity's current angle (rotation network, see Kinetics; numbers "angle" + "speed" since the last tick), and drawn with the terrain pipeline
/// in one batch (same lighting as the world). Only blocks with a block entity and within <see cref="Range"/> blocks are drawn.
/// </summary>
public static class MovingParts
{
    public const double Range = 96;
    public static long EntProfTicks, EntProfCalls, EntProfQuads; public static long DrawTicks, DrawCalls;
    /// <summary>Entities (animals, items) are drawn up to this far (and not behind the camera).</summary>
    public const double EntityRange = 80;
    const int MaxQuads = 16000; // below 65536 / 4 so 16-bit indices reach every vertex
    static GAlloc quadIx; static readonly List<float> vs = new();

    public static void Draw()
    {
        long d0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { DrawInner(); } finally { DrawTicks += System.Diagnostics.Stopwatch.GetTimestamp() - d0; DrawCalls++; }
    }
    static void DrawInner()
    {
        if ((BlockStates.entities.Count == 0 && Wires.Links.Count == 0 && GasRooms.All.Count == 0 && Entities.All.Count <= 1 && Vessels.All.Count == 0 && Explosions.Fx.Count == 0 && Pouring.Falling.Count == 0 && !Geysers.Any)) return;
        vs.Clear(); int quads = 0;
        V3 org = new(Math.Floor(C.x), Math.Floor(C.y), Math.Floor(C.z)); double since = Kinetics.SinceTick;
        float day = (float)RingDay.Now; Gpu.PushR(0, 0, 0, 0, 0, 0, day, 0); // a ring's daylight for what is drawn aboard (uVA.z; the vessels' sections push theirs)
        Lists();
        quads = AddMovers(org, quads, since);
        quads = AddWires(org, quads);
        quads = AddTanks(org, quads);
        quads = AddPlatforms(org, quads);
        quads = AddSprays(org, quads);
        quads = AddSigns(org, quads);
        quads = AddBelts(org, quads);
        AddDrills(org, since);
        long tv0 = System.Diagnostics.Stopwatch.GetTimestamp(); AddVessels(org); VesTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tv0;
        AddBlasts(org); AddGeysers(org); AddParachutes(org);
        long pe = System.Diagnostics.Stopwatch.GetTimestamp(); flushed = 0; int q0 = QN; quads = AddEntities(org, quads); EntProfTicks += System.Diagnostics.Stopwatch.GetTimestamp() - pe; EntProfQuads += QN + flushed - q0; EntProfCalls++;
        Flush(org);
    }
    static int flushed; static bool noDraw;
    /// <summary>The block entities with moving parts, the signs and the sprinklers, picked out of all of them (a ring station has tens of
    /// thousands, mostly crops: going through them all three times a frame took 5 ms) when their number changes and every 2 s.</summary>
    static readonly List<BlockEntity> movers = new(), signs = new(), sprinklers = new(), belts = new(), cabins = new(), drills = new(); static int listCount = -1; static long listAt;
    static void Lists()
    {
        long now = Environment.TickCount64; if (BlockStates.entities.Count == listCount && now - listAt < 2000) return;
        listCount = BlockStates.entities.Count; listAt = now; movers.Clear(); signs.Clear(); sprinklers.Clear(); belts.Clear(); cabins.Clear(); drills.Clear();
        foreach (var e in BlockStates.entities.Values)
        {
            var d = DEFS[e.BlockId]; if (d == null) continue;
            if (d.MovingParts.Length > 0) movers.Add(e); if (d.Cabin != null && e.Pos.V == 0) cabins.Add(e); // (aboard they are in the vessel's mesh)
            if (BEH[e.BlockId] is SignBehavior) signs.Add(e); else if (BEH[e.BlockId] is SprinklerBehavior) sprinklers.Add(e); else if (Conveyor.IsBelt(e.BlockId)) belts.Add(e); else if (BEH[e.BlockId] is DrillRigBehavior) drills.Add(e);
        }
    }
    /// <summary>The shared index buffer of quads (16384 quads x 6 indices: vertices stay below 65536).</summary>
    static GAlloc QuadIx()
    {
        if (quadIx != null) return quadIx;
        var ix = new ushort[65536 / 4 * 6];
        for (int q = 0, k = 0; q < 65536 / 4; q++) { int b = q * 4; ix[k++] = (ushort)b; ix[k++] = (ushort)(b + 1); ix[k++] = (ushort)(b + 2); ix[k++] = (ushort)b; ix[k++] = (ushort)(b + 2); ix[k++] = (ushort)(b + 3); }
        return quadIx = Gpu.Upload(Array.Empty<byte>(), 0, ix, ix.Length);
    }
    /// <summary>Draws the quads built so far as one batch (16-bit indices: at most MaxQuads a batch) and empties the list; returns 0 (the new count).</summary>
    static int Flush(V3 org)
    {
        int quads = QN; if (quads == 0) return 0;
        flushed += quads;
        if (noDraw) { vs.Clear(); pkN = 0; return 0; }
        QuadIx();
        Gpu.Push((float)(org.X - C.x), (float)(org.Y - C.y), (float)(org.Z - C.z), 0);
        if (vs.Count > 0)
        {
            var md = Mesher.Pack(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs), ReadOnlySpan<uint>.Empty);
            Gpu.DrawDynamicIndexedBytes(md.vb, md.bytes, quadIx, (uint)(Math.Min(vs.Count / 40, 65536 / 4) * 6)); vs.Clear(); md.Done();
        }
        if (pkN > 0) { Gpu.DrawDynamicIndexedBytes(pk, pkN, quadIx, (uint)(Math.Min(pkN / 64, 65536 / 4) * 6)); pkN = 0; }
        return 0;
    }
    /// <summary>Quads waiting to be drawn: float vertices (packed when drawn) and entity quads written straight in the GPU's 16-byte format.</summary>
    static int QN => vs.Count / 40 + pkN / 64;
    /// <summary>The light the next quads are drawn with: the world's (sky 0.9) or, aboard a vessel, its light there (VesselLight.ShadeAt) with
    /// the vessel flag (the shader lights it as the vessel's faces round it).</summary>
    static ushort lightSh = VesselLight.Exterior; static float lightSkyF = .9f; static int lightFlag; static float lightFlagF;
    static void LightWorld() { lightSh = VesselLight.Exterior; lightSkyF = .9f; lightFlag = 0; lightFlagF = 0; }
    static void LightAboard(Vessel v, V3 local) { lightSh = VesselLight.ShadeAt(v, local); lightSkyF = VesselLight.AsFloat(lightSh); lightFlag = VesselLight.FlagVessel << 16; lightFlagF = lightFlag; }
    static byte[] pk = new byte[1 << 18]; static int pkN;
    /// <summary>One vertex in the packed format (see Mesher.Pack): position x 256, layer, sky 0.9, uv word, normal x 127, material flags.</summary>
    static void PV(V3 q, int lay, int uvw, V3 n)
    {
        if (pkN + 16 > pk.Length) Array.Resize(ref pk, pk.Length * 2);
        PackV(pk, pkN, q, lay | lightFlag, uvw, n, lightSh); pkN += 16;
    }
    static unsafe void PackV(byte[] buf, int at, V3 q, int lay, int uvw, V3 n, int shade = 108)
    {
        fixed (byte* b = &buf[at])
        {
            short* s = (short*)b; s[0] = Mesher.Q16(q.X * 256); s[1] = Mesher.Q16(q.Y * 256); s[2] = Mesher.Q16(q.Z * 256); s[3] = (short)(lay & 0xFFFF);
            ushort* u = (ushort*)(b + 8); u[0] = (ushort)shade; u[1] = (ushort)uvw;
            sbyte* nn = (sbyte*)(b + 12); nn[0] = (sbyte)Math.Round(n.X * 127); nn[1] = (sbyte)Math.Round(n.Y * 127); nn[2] = (sbyte)Math.Round(n.Z * 127); b[15] = (byte)(lay >> 16);
        }
    }

    /// <summary>The packed uv word (Mesher.Pack): u and v in 1/16 block (0..16), no ambient occlusion.</summary>
    static int Uv(float u, float v) => ((int)u & 31) | (((int)v & 31) << 5) | (3 << 10);

    // block-local point -> world (the curved block grid), relative to org
    static V3 World(BlockPos p, double lx, double ly, double lz, V3 org)
    {
        if (p.V != 0) return p.Vessel is { } v ? v.ToWorld(v.Point(p.X + lx, p.Y + ly, p.Z + lz)) - org : -org; // on a vessel: its grid (a ring's bent onto it), as it moves
        Band B = bands[p.B]; V3 w = Gp(B, p.F, p.Z + lz, p.X + lx, B.inner + p.Y + ly); return w - org;
    }
    /// <summary>A part's axis as the world turns it: always pointing toward +x / +y / +z, so every part of a line (shafts placed either way
    /// round, turbines facing each other) turns the same way for the same network angle.</summary>
    public static V3 WorldAxis(V3 axis) { var a = M.Nrm(axis); return a.X + a.Y + a.Z < 0 ? a * -1 : a; }
    static V3 Rot(V3 q, V3 axis, double a)
    {
        double c = Math.Cos(a), s = Math.Sin(a); V3 k = axis; double d = M.Dot(k, q);
        return q * c + M.Cross(k, q) * s + k * (d * (1 - c));
    }
    static void AddBox(BlockPos p, BlockDefinition.ModelBox mb, BlockDefinition.MovingPart m, double ang, V3 org, double ang2 = 0)
    {
        var b = mb.Box; V3 ax = WorldAxis(m.Axis);
        V3 C8(int i)
        {
            var q = new V3((i & 1) != 0 ? b.X1 : b.X0, (i & 2) != 0 ? b.Y1 : b.Y0, (i & 4) != 0 ? b.Z1 : b.Z0) - m.Pivot;
            if (m.Axis2 is V3 a2 && ang2 != 0) q = Rot(q, WorldAxis(a2), ang2); // the second turn first (a 2-axis tracker's tilt)
            q = Rot(q, ax, ang) + m.Pivot; return World(p, q.X, q.Y, q.Z, org);
        }
        var pts = new V3[8]; for (int i = 0; i < 8; i++) pts[i] = C8(i);
        // faces in the mesher's order (+x, -x, +y, -y, +z, -z), corners wound outward
        int[][] F = { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } };
        for (int fc = 0; fc < 6; fc++)
        {
            var f = F[fc]; V3 a = pts[f[0]], bb = pts[f[1]], c = pts[f[2]], dd = pts[f[3]];
            Quad(a, bb, c, dd, M.Nrm(M.Cross(c - a, dd - bb)), LayTex(p.Id, mb.Faces[fc]));
        }
    }
    static readonly float[] cu = { 0, 0, 1, 1 }, cv = { 0, 1, 1, 0 };
    // one quad, both windings (two-sided): the terrain pipeline culls back faces, and a turned box's winding is not worth getting wrong
    static void Quad(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay)
    {
        for (int side = 0; side < 2; side++)
            for (int kk = 0; kk < 4; kk++)
            {
                int k = side == 0 ? kk : 3 - kk; V3 q = k == 0 ? a : k == 1 ? bb : k == 2 ? c : dd; double sg = side == 0 ? 1 : -1;
                vs.Add((float)q.X); vs.Add((float)q.Y); vs.Add((float)q.Z); vs.Add(cu[k] * 16); vs.Add(cv[k] * 16); vs.Add(lay + lightFlagF); vs.Add(lightSkyF);
                vs.Add((float)(n.X * sg)); vs.Add((float)(n.Y * sg)); vs.Add((float)(n.Z * sg));
            }
    }

    // a quad with its own texture coordinates (in texels, 16 = one texture; they repeat): a -> (u0, v0), bb -> (u0, v1), c -> (u1, v1), dd -> (u1, v0)
    static void QuadUV(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay, float u0, float v0, float u1, float v1)
    {
        float[] us = { u0, u0, u1, u1 }, vv = { v0, v1, v1, v0 };
        for (int side = 0; side < 2; side++)
            for (int kk = 0; kk < 4; kk++)
            {
                int k = side == 0 ? kk : 3 - kk; V3 q = k == 0 ? a : k == 1 ? bb : k == 2 ? c : dd; double sg = side == 0 ? 1 : -1;
                vs.Add((float)q.X); vs.Add((float)q.Y); vs.Add((float)q.Z); vs.Add(us[k]); vs.Add(vv[k]); vs.Add(lay + lightFlagF); vs.Add(lightSkyF);
                vs.Add((float)(n.X * sg)); vs.Add((float)(n.Y * sg)); vs.Add((float)(n.Z * sg));
            }
    }
    /// <summary>A box in cell a's block-local coordinates with a texture per face (+x, -x, +y, -y, +z, -z).</summary>
    static void LocalBoxFaces(BlockPos a, double x0, double y0, double z0, double x1, double y1, double z1, float[] lays, V3 org)
    {
        V3[] c = new V3[8];
        for (int i = 0; i < 8; i++) c[i] = World(a, (i & 1) != 0 ? x1 : x0, (i & 2) != 0 ? y1 : y0, (i & 4) != 0 ? z1 : z0, org);
        for (int fc = 0; fc < 6; fc++) { var f = BoxFaces[fc]; V3 q0 = c[f[0]], q1 = c[f[1]], q2 = c[f[2]], q3 = c[f[3]]; Quad(q0, q1, q2, q3, M.Nrm(M.Cross(q2 - q0, q3 - q1)), lays[fc]); }
    }

    /// <summary>Vessels (VesselMesh): their mesh sections are kept on the GPU in the vessel's own frame (<see cref="PrepareVessels"/>) and
    /// drawn each frame turned and moved by the vessel's rotation and position (the terrain shader turns them: the rotation as a quaternion
    /// in its spare push constant uK, zero for everything else), so a big station costs the CPU only a draw per section in view.</summary>
    public const double VesselRange = 3000;
    /// <summary>A section's GPU copy: vertices around O (its corner in the vessel's frame, whole metres; the packed format reaches 128 m),
    /// in parts of at most 16384 quads (16-bit indices).</summary>
    sealed class GSec { public V3 O; public GAlloc[] Parts, WParts; public int[] Quads, WQuads, ExtQuads; public VesselMesh.LQ[] Q; public int Seen; }
    static readonly Dictionary<VesselMesh.Section, GSec> gsecs = new(ReferenceEqualityComparer.Instance);
    /// <summary>A batch: the sections of 2 x 2 x 2 chunks of a vessel (about 32 m) in one GPU copy, drawn with one push and a draw a part (a ring
    /// station drew 2,700 sections one by one: the CPU recording them was what held its frame rate). Their outside faces first (ExtQuads), as in a
    /// section. Made again when one of its sections is (an edit); the sections keep only their water on the GPU.</summary>
    sealed class GBatch
    {
        public V3 O, C; public double Rad; public GAlloc[] Parts; public int[] Quads, ExtQuads; public VesselMesh.Section[] Of; public int Seen, Bytes; public byte[][] Packed;
        /// <summary>Its faces by the way they face (outside 0..5, inside 6..11: the cube's six ways in the vessel's frame, by a face's normal's largest
        /// part): where each group starts (GStart[12] = all), its mean normal, how far any normal in it is off that (|n - mean|), its box.</summary>
        public int[] GStart; public V3[] GN, GLo, GHi; public double[] GOff;
    }
    /// <summary>Groups of a batch's faces all facing away from the camera are not drawn (CP_VESFACING=0: all drawn, to compare).</summary>
    static readonly bool VesFacing = Environment.GetEnvironmentVariable("CP_VESFACING") != "0";
    static int FaceGroup(V3 n) { double ax = Math.Abs(n.X), ay = Math.Abs(n.Y), az = Math.Abs(n.Z); return ax >= ay && ax >= az ? (n.X >= 0 ? 0 : 1) : ay >= az ? (n.Y >= 0 ? 2 : 3) : (n.Z >= 0 ? 4 : 5); }
    /// <summary>Could any face of group g face the camera (at camL, the vessel's frame)? Its normals are within GOff of GN and its points in its box:
    /// the most any face there can face the camera is dot(GN, cam) less the box's least dot(GN, p), plus GOff times the farthest the camera is from a
    /// point of the box (bent faces round a ring: a few degrees apart in a batch).</summary>
    static bool GroupFaces(GBatch b, int g, V3 camL)
    {
        V3 n = b.GN[g], lo = b.GLo[g], hi = b.GHi[g];
        double least = (n.X >= 0 ? lo.X : hi.X) * n.X + (n.Y >= 0 ? lo.Y : hi.Y) * n.Y + (n.Z >= 0 ? lo.Z : hi.Z) * n.Z;
        double most = M.Dot(n, camL) - least;
        if (b.GOff[g] > 0) most += b.GOff[g] * ((camL - (lo + hi) * .5).Len + (hi - lo).Len * .5);
        return most > -1e-3;
    }
    /// <summary>The batch's faces from quad a to quad e, a draw for each part it reaches.</summary>
    static int DrawRange(GBatch b, GAlloc ix, int a, int e)
    {
        int drawn = 0;
        for (int p = 0, p0 = 0; p < b.Parts.Length; p0 += b.Quads[p], p++)
        {
            int lo = Math.Max(a, p0), hi = Math.Min(e, p0 + b.Quads[p]); if (hi <= lo) continue;
            Gpu.DrawShared(b.Parts[p], ix, Silk.NET.Vulkan.IndexType.Uint16, (uint)((hi - lo) * 6), (uint)((lo - p0) * 6)); VesselDraws++; drawn += hi - lo;
        }
        return drawn;
    }
    static readonly Dictionary<(int v, long k), GBatch> gbat = new();
    sealed class VGroups { public List<VesselMesh.Section> For; public readonly List<(long k, VesselMesh.Section[] of)> G = new(); }
    static readonly Dictionary<Vessel, VGroups> vgroups = new(ReferenceEqualityComparer.Instance);
    /// <summary>Sections drawn in batches (CP_VESBATCH=0: one by one, as before, to compare).</summary>
    static readonly bool VesBatch = Environment.GetEnvironmentVariable("CP_VESBATCH") != "0";
    /// <summary>v's sections by batch (kept while its section list is the same object: any section made again makes a new list).</summary>
    static List<(long k, VesselMesh.Section[] of)> GroupsOf(Vessel v)
    {
        var secs = v.MeshSections; if (vgroups.TryGetValue(v, out var vg) && (secs == null || ReferenceEquals(vg.For, secs))) return vg.G;
        if (secs == null || v.MeshByChunk == null) return null;
        vg = new VGroups { For = secs }; var d = new Dictionary<long, List<(long k, VesselMesh.Section s)>>();
        foreach (var (k, sc) in v.MeshByChunk) { var (cx, cy, cz) = Vessel.Unkey(k); long bk = Vessel.CellKey(cx >> 1, cy >> 1, cz >> 1); if (!d.TryGetValue(bk, out var l)) d[bk] = l = new(); l.Add((k, sc)); }
        foreach (var (bk, l) in d) { l.Sort((a, b) => a.k.CompareTo(b.k)); vg.G.Add((bk, l.Select(q => q.s).ToArray())); }
        vgroups[v] = vg; return vg.G;
    }
    static bool SameOf(VesselMesh.Section[] a, VesselMesh.Section[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (!ReferenceEquals(a[i], b[i])) return false; return true; }
    /// <summary>A batch made ready (its faces sorted and packed; on any thread), then given to the GPU (<see cref="Finish"/>: the main one).</summary>
    static GBatch MakeBatch(VesselMesh.Section[] of)
    {
        V3 lo = new(1e18, 1e18, 1e18), hi = -lo; int n = 0, ne = 0;
        foreach (var sc in of) { V3 r = new(sc.Rad, sc.Rad, sc.Rad), a = sc.O - r, b2 = sc.O + r; lo = new V3(Math.Min(lo.X, a.X), Math.Min(lo.Y, a.Y), Math.Min(lo.Z, a.Z)); hi = new V3(Math.Max(hi.X, b2.X), Math.Max(hi.Y, b2.Y), Math.Max(hi.Z, b2.Z)); n += sc.Q.Length; ne += sc.ExtN; }
        // the outside faces of all first, then the inside ones; each by the way it faces
        if (sorted == null || sorted.Length < n) sorted = new VesselMesh.LQ[Math.Max(n, 4096)]; var all = sorted; Span<int> start = stackalloc int[13], put = stackalloc int[12];
        foreach (var sc in of) for (int i = 0; i < sc.Q.Length; i++) start[FaceGroup(sc.Q[i].N) + (i < sc.ExtN ? 0 : 6) + 1]++;
        for (int g = 0; g < 12; g++) { start[g + 1] += start[g]; put[g] = start[g]; }
        foreach (var sc in of) for (int i = 0; i < sc.Q.Length; i++) all[put[FaceGroup(sc.Q[i].N) + (i < sc.ExtN ? 0 : 6)]++] = sc.Q[i];
        V3 c = (lo + hi) * .5; var b = new GBatch { O = new V3(Math.Floor(c.X), Math.Floor(c.Y), Math.Floor(c.Z)), C = c, Of = of, Bytes = n * 64, GStart = new int[13], GN = new V3[12], GLo = new V3[12], GHi = new V3[12], GOff = new double[12] };
        for (int g = 0; g < 12; g++)
        {
            b.GStart[g] = start[g]; var l = all.AsSpan(start[g], start[g + 1] - start[g]); if (l.Length == 0) continue;
            V3 sum = new(), glo = new(1e18, 1e18, 1e18), ghi = -glo;
            foreach (ref readonly var q in l) { sum += q.N; VesselMesh.Grow(ref glo, ref ghi, q); }
            V3 mean = sum.Len > 1e-9 ? M.Nrm(sum) : new V3(1, 0, 0); double off = 0; foreach (var q in l) off = Math.Max(off, (M.Nrm(q.N) - mean).Len);
            b.GN[g] = mean; b.GOff[g] = off < 1e-6 ? 0 : off; b.GLo[g] = glo; b.GHi[g] = ghi;
        }
        b.GStart[12] = n;
        foreach (var sc in of) b.Rad = Math.Max(b.Rad, (sc.O - c).Len + sc.Rad);
        b.Packed = PackQuads(all, n, b.O, 108, out b.Quads);
        b.ExtQuads = new int[b.Quads.Length]; for (int p = 0, q0 = 0; p < b.Quads.Length; q0 += b.Quads[p], p++) b.ExtQuads[p] = Math.Clamp(ne - q0, 0, b.Quads[p]);
        return b;
    }
    static void Finish(GBatch b) { b.Parts = Send(b.Packed, b.Quads); b.Packed = null; }
    /// <summary>Packed faces (<see cref="PackQuads"/>: quads[p] in part p) given to the GPU.</summary>
    static GAlloc[] Send(byte[][] packed, int[] quads)
    {
        var ga = new GAlloc[packed.Length];
        for (int p = 0; p < ga.Length; p++) { int bytes = quads[p] * 64; ga[p] = Gpu.Upload(packed[p], bytes, Array.Empty<ushort>(), 0); System.Buffers.ArrayPool<byte>.Shared.Return(packed[p]); VesselUploads++; VesselUploadBytes += bytes; }
        return ga;
    }
    [ThreadStatic] static VesselMesh.LQ[] sorted;
    static void FreeBatch(GBatch b) { if (b.Parts != null) foreach (var a in b.Parts) Gpu.Free(a); b.Parts = null; }
    /// <summary>The vessels' batches up to date (after their sections): a batch whose sections changed is made again, within the upload budget
    /// (till then its old copy is drawn); batches no longer in use freed.</summary>
    static void PrepareBatches(ref int budget, V3 cam)
    {
        List<((int v, long k) key, VesselMesh.Section[] of, double d)> due = null;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || (v.BoundsCentre - cam).Len > VesselRange + v.BoundsRadius || GroupsOf(v) is not { } gs) continue;
            foreach (var (bk, of) in gs)
            {
                var key = (v.Id, bk); bool have = gbat.TryGetValue(key, out var b);
                if (have && SameOf(b.Of, of)) { b.Seen = prepFrame; continue; }
                if (have) b.Seen = prepFrame;
                var (bx, by, bz) = Vessel.Unkey(bk);
                if (v.MeshDirty.Count > 64)
                {   // a vessel first seen: a batch once all of its sections are made
                    bool whole = true; for (int i = 0; i < 8 && whole; i++) whole = !v.MeshDirty.Contains(Vessel.CellKey(bx * 2 + (i & 1), by * 2 + (i >> 1 & 1), bz * 2 + (i >> 2))); if (!whole) continue;
                }
                (due ??= new()).Add((key, of, (v.ToWorld(v.Point((bx + .5) * 32, (by + .5) * 32, (bz + .5) * 32)) - cam).Len2));
            }
        }
        if (due != null)
        {   // the nearest first, on all cores, as long as the frame's share of time and bytes lasts (at least one)
            if (due.Count > 1) due.Sort((a, b) => a.d.CompareTo(b.d));
            // (by the bytes their faces take: 64 each)
            int most = 0; for (long bytes = 0; most < due.Count && bytes < budget; most++) foreach (var s in due[most].of) if (s != null) bytes += s.Q.Length * 64L;
            var made = new GBatch[most]; int n = VesselMesh.SideBySide(most, UploadMs, i => made[i] = MakeBatch(due[i].of));
            for (int i = 0; i < n; i++) { if (gbat.TryGetValue(due[i].key, out var old)) FreeBatch(old); Finish(made[i]); made[i].Seen = prepFrame; gbat[due[i].key] = made[i]; budget -= made[i].Bytes; }
            if (n > 0) Shadows.cas[0].dirty = Shadows.cas[1].dirty = true;
        }
        List<(int, long)> gone = null; foreach (var (k, b) in gbat) if (b.Seen != prepFrame) (gone ??= new()).Add(k);
        if (gone != null) foreach (var k in gone) { FreeBatch(gbat[k]); gbat.Remove(k); }
        if (vgroups.Count > Vessels.All.Count) foreach (var v in vgroups.Keys.Where(x => !Vessels.All.Contains(x)).ToList()) vgroups.Remove(v);
    }
    static int prepFrame;
    /// <summary>Vertices uploaded per frame at most (bytes): a big station first seen appears over a few frames instead of stalling one.</summary>
    public const int UploadBudget = 12 << 20; const double UploadMs = 6;
    public static long VesselUploads, VesselUploadBytes;
    /// <summary>Before the frame's render passes (uploads are recorded outside them): sections made again since the last frame (an edit)
    /// or not yet on the GPU are uploaded, those in view first; copies of sections that are gone (rebuilt, the vessel far away or removed)
    /// are freed.</summary>
    public static void PrepareVessels()
    {
        VesselMesh.MeshBudgetMs = 4; // (drawing: changed sections made again within 4 ms a frame, nearest first)
        prepFrame++; int budget = UploadBudget, seen = 0; var cam = new V3(C.x, C.y, C.z); bool missing = false;
        if (Vessels.All.Count > 0)
            for (int pass = 0; pass < 2 && (pass == 0 || missing); pass++) // 0: in view, 1: the rest (when any is not up to date)
                foreach (var v in Vessels.All)
                {
                    if (v.Count == 0 || (v.BoundsCentre - cam).Len > VesselRange + v.BoundsRadius) continue;
                    foreach (var s in VesselMesh.Sections(v))
                    {
                        var g = s.G as GSec;
                        if (g != null && g.Q == s.Q) { if (g.Seen != prepFrame) { g.Seen = prepFrame; seen++; } continue; }
                        missing = true;
                        if (pass == 0) { V3 sw = v.Pos + v.DirToWorld(s.O); if (!Camera.Vis(sw.X, sw.Y, sw.Z, s.Rad)) continue; }
                        if (budget <= 0) continue;
                        if (g != null) FreeSec(g);
                        g = Upload(s); g.Seen = prepFrame; seen++; gsecs[s] = g; s.G = g; budget -= (VesBatch ? s.W?.Length ?? 0 : s.Q.Length) * 64;
                        Shadows.cas[0].dirty = Shadows.cas[1].dirty = true; // its shadow changed (a resting vessel edited)
                    }
                }
        if (VesBatch) PrepareBatches(ref budget, cam);
        if (seen == gsecs.Count) return; // all still in use (a section made again, or a vessel gone, leaves one unseen)
        List<VesselMesh.Section> gone = null;
        foreach (var (s, g) in gsecs) if (g.Seen != prepFrame) (gone ??= new()).Add(s);
        if (gone != null) foreach (var s in gone) { FreeSec(gsecs[s]); gsecs.Remove(s); s.G = null; }
    }
    /// <summary>Vessels' sections into shadow cascade k (Shadows.ShadowDraw, its pipeline bound): those in the cascade's box, turned and
    /// moved as drawn (the shadow shader turns them by uK too).</summary>
    internal static void DrawVesselShadows(Shadows.Casc cs, int k)
    {
        var cam = new V3(C.x, C.y, C.z); var ix = QuadIx(); bool any = false;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || v.MeshSections == null || (v.BoundsCentre - cam).Len > v.BoundsRadius + Shadows.VesselShadowRange) continue;
            var (qx, qy, qz, qw) = Quat(v.Ex, v.Ey, v.Ez);
            if (VesBatch)
            {
                if (GroupsOf(v) is { } gs)
                    foreach (var (bk, _) in gs)
                    {
                        if (!gbat.TryGetValue((v.Id, bk), out var b) || b.Parts == null) continue;
                        V3 bw = v.Pos + v.DirToWorld(b.C); if (!Shadows.InCasc(cs, bw.X, bw.Y, bw.Z, b.Rad)) continue;
                        V3 bo = v.Pos + v.DirToWorld(b.O) - cam;
                        Gpu.Push((float)bo.X, (float)bo.Y, (float)bo.Z, k); Gpu.PushK((float)qx, (float)qy, (float)qz, (float)qw); any = true;
                        for (int p = 0; p < b.Parts.Length; p++) if (b.ExtQuads[p] > 0) Gpu.DrawShared(b.Parts[p], ix, Silk.NET.Vulkan.IndexType.Uint16, (uint)(b.ExtQuads[p] * 6));
                    }
                continue;
            }
            foreach (var s in v.MeshSections)
            {
                if (s.ExtN == 0 || s.G is not GSec g || g.Parts == null || g.Q != s.Q) continue;
                V3 sw = v.Pos + v.DirToWorld(s.O); if (!Shadows.InCasc(cs, sw.X, sw.Y, sw.Z, s.Rad)) continue;
                V3 o = v.Pos + v.DirToWorld(g.O) - cam;
                Gpu.Push((float)o.X, (float)o.Y, (float)o.Z, k); Gpu.PushK((float)qx, (float)qy, (float)qz, (float)qw); any = true;
                for (int p = 0; p < g.Parts.Length; p++) if (g.ExtQuads[p] > 0) Gpu.DrawShared(g.Parts[p], ix, Silk.NET.Vulkan.IndexType.Uint16, (uint)(g.ExtQuads[p] * 6));
            }
        }
        if (any) Gpu.Push(0, 0, 0, k);
    }
    static void FreeSec(GSec g) { if (g.Parts != null) foreach (var a in g.Parts) Gpu.Free(a); g.Parts = null; if (g.WParts != null) foreach (var a in g.WParts) Gpu.Free(a); g.WParts = null; }
    /// <summary>Vessels' water (<see cref="VesselMesh.Section.W"/>) in the water pass, with the planet's water shading: the terrain shader's
    /// vessel water (uWt 1.25) takes the section's corner in the vessel's frame (uVO.xyz) to find each point's place in it, its up (in a
    /// ring's band toward its axis through uVA.xy, uVO.w = 1; else the vessel's y) and its ripples (fixed to the vessel, not racing with a
    /// spinning ring).</summary>
    public static void DrawVesselWater()
    {
        if (Vessels.All.Count == 0) return;
        var cam = new V3(C.x, C.y, C.z); var ix = QuadIx(); bool any = false;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || v.MeshSections == null) continue;
            V3 c = v.BoundsCentre; if ((c - cam).Len > VesselRange + v.BoundsRadius) continue;
            var (qx, qy, qz, qw) = Quat(v.Ex, v.Ey, v.Ez); bool ring = v.Ring is { Hull: false }; float day = (float)RingDay.Now; // (uVA.z: the light inside)
            foreach (var s in v.MeshSections)
            {
                if (s.W == null || s.W.Length == 0 || s.G is not GSec g || g.WParts == null || g.WParts.Length == 0 || g.Q != s.Q) continue;
                V3 sw = v.Pos + v.DirToWorld(s.O); if (!Camera.Vis(sw.X, sw.Y, sw.Z, s.Rad)) continue;
                V3 o = v.Pos + v.DirToWorld(g.O) - cam;
                Gpu.Push((float)o.X, (float)o.Y, (float)o.Z, 1.25f); Gpu.PushK((float)qx, (float)qy, (float)qz, (float)qw);
                Gpu.PushR((float)g.O.X, (float)g.O.Y, (float)g.O.Z, ring ? 1 : 0, ring ? (float)v.Ring.Cx : 0, ring ? (float)v.Ring.Cy : 0, day, 0); any = true;
                for (int p = 0; p < g.WParts.Length; p++) { Gpu.DrawShared(g.WParts[p], ix, Silk.NET.Vulkan.IndexType.Uint16, (uint)(g.WQuads[p] * 6)); VesselDraws++; }
            }
        }
        if (any) { Gpu.Push(0, 0, 0, 1); Gpu.PushR(0, 0, 0, 0, 0, 0, (float)RingDay.Now, 0); }
    }
    static GSec Upload(VesselMesh.Section s)
    {
        var g = new GSec { O = new V3(Math.Floor(s.O.X), Math.Floor(s.O.Y), Math.Floor(s.O.Z)), Q = s.Q };
        (g.Parts, g.Quads) = VesBatch ? (null, Array.Empty<int>()) : UploadQuads(s.Q, g.O, 108); // (batched: its faces go in its batch's copy)
        g.ExtQuads = new int[g.Quads.Length]; for (int p = 0, q0 = 0; p < g.Quads.Length; q0 += g.Quads[p], p++) g.ExtQuads[p] = Math.Clamp(s.ExtN - q0, 0, g.Quads[p]); // (the outside faces come first)
        (g.WParts, g.WQuads) = UploadQuads(s.W ?? Array.Empty<VesselMesh.LQ>(), g.O, WaterShade);
        return g;
    }
    /// <summary>The shade a vessel's water is drawn with: the water shader's depth (vS) for a pool a few metres deep, its floor seen through it.</summary>
    const int WaterShade = 40;
    /// <summary>A vessel water quad's shade word: outside, <see cref="WaterShade"/> (lit by the sun); inside a ring's hall or a sealed room its
    /// cell's (VesselLight: 1..1.45 and its lamps' light), the shader lighting it with its ring's day as the blocks there. (Lit by the sun its
    /// surface turned with a spinning ring: a ring's lake went light and dark once a turn, half a minute.)</summary>
    internal static int WaterSh(int sh) { int s = sh & 4095; return s >= VesselLight.InteriorBase && s < VesselLight.SkyGlow ? sh : WaterShade; }
    static (GAlloc[], int[]) UploadQuads(VesselMesh.LQ[] qs, V3 o, int shade)
    {
        var packed = PackQuads(qs, qs.Length, o, shade, out var gq);
        return (Send(packed, gq), gq);
    }
    /// <summary>Quads as the GPU takes them (64 bytes each), in parts of at most 16384.</summary>
    static byte[][] PackQuads(VesselMesh.LQ[] qs, int count, V3 o, int shade, out int[] gq)
    {
        const int Max = 65536 / 4; int parts = (count + Max - 1) / Max; gq = new int[parts]; var res = new byte[parts][];
        for (int p = 0; p < parts; p++)
        {
            int q0 = p * Max, n = Math.Min(Max, count - q0), bytes = n * 64; var secBuf = res[p] = System.Buffers.ArrayPool<byte>.Shared.Rent(bytes); // (given back once uploaded: Send)
            for (int i = 0; i < n; i++)
            {
                var q = qs[q0 + i]; bool wq = shade == WaterShade; int lay = (int)q.Lay | (wq ? 0 : VesselLight.FlagVessel << 16), at = i * 64, sh = wq ? WaterSh(q.Sh) : q.Sh != 0 ? q.Sh : VesselLight.Exterior;
                if (!q.Flip)
                {
                    PackV(secBuf, at, q.A - o, lay, Uv(q.U0, q.V0), q.N, sh); PackV(secBuf, at + 16, q.B - o, lay, Uv(q.U0, q.V1), q.N, sh);
                    PackV(secBuf, at + 32, q.C - o, lay, Uv(q.U1, q.V1), q.N, sh); PackV(secBuf, at + 48, q.D - o, lay, Uv(q.U1, q.V0), q.N, sh);
                }
                else
                {
                    PackV(secBuf, at, q.D - o, lay, Uv(q.U1, q.V0), q.N, sh); PackV(secBuf, at + 16, q.C - o, lay, Uv(q.U1, q.V1), q.N, sh);
                    PackV(secBuf, at + 32, q.B - o, lay, Uv(q.U0, q.V1), q.N, sh); PackV(secBuf, at + 48, q.A - o, lay, Uv(q.U0, q.V0), q.N, sh);
                }
            }
            gq[p] = n;
        }
        return res;
    }
    /// <summary>The unit quaternion (x, y, z, w) of the rotation taking the vessel's frame to the world's (columns Ex, Ey, Ez): the shader
    /// turns a vector p as p + w t + q x t with t = 2 q x p.</summary>
    public static (double x, double y, double z, double w) Quat(V3 ex, V3 ey, V3 ez)
    {
        double m00 = ex.X, m10 = ex.Y, m20 = ex.Z, m01 = ey.X, m11 = ey.Y, m21 = ey.Z, m02 = ez.X, m12 = ez.Y, m22 = ez.Z, tr = m00 + m11 + m22, x, y, z, w;
        if (tr > 0) { double k = Math.Sqrt(tr + 1) * 2; w = .25 * k; x = (m21 - m12) / k; y = (m02 - m20) / k; z = (m10 - m01) / k; }
        else if (m00 > m11 && m00 > m22) { double k = Math.Sqrt(1 + m00 - m11 - m22) * 2; w = (m21 - m12) / k; x = .25 * k; y = (m01 + m10) / k; z = (m02 + m20) / k; }
        else if (m11 > m22) { double k = Math.Sqrt(1 + m11 - m00 - m22) * 2; w = (m02 - m20) / k; x = (m01 + m10) / k; y = .25 * k; z = (m12 + m21) / k; }
        else { double k = Math.Sqrt(1 + m22 - m00 - m11) * 2; w = (m10 - m01) / k; x = (m02 + m20) / k; y = (m12 + m21) / k; z = .25 * k; }
        double l = Math.Sqrt(x * x + y * y + z * z + w * w); return (x / l, y / l, z / l, w / l);
    }
    /// <summary>The shader's turn of p by quaternion q (for checks).</summary>
    public static V3 Turn((double x, double y, double z, double w) q, V3 p)
    {
        V3 qv = new(q.x, q.y, q.z), t = M.Cross(qv, p) * 2; return p + t * q.w + M.Cross(qv, t);
    }
    public static long VesselDraws, VesTicks, VesselQuadsDrawn;
    /// <summary>Beyond this far (m) past a section's edge, a vessel the camera is not inside draws only that section's outside faces.</summary>
    public const double InteriorRange = 150;
    /// <summary>The interior left out far off (CP_VESLOD=0: always drawn, to compare).</summary>
    static readonly bool VesLod = Environment.GetEnvironmentVariable("CP_VESLOD") != "0";
    /// <summary>Is the camera in one of v's sealed spaces (a room of its, or its ring's hall)?</summary>
    static bool CamInside(Vessel v, V3 cam)
    {
        V3 l = v.ToLocal(cam);
        if (v.Ring is { Hull: false } && v.RingCellAt(l, out _, out _, out _, out _)) return true; // (anywhere in a ring's band: its hall, a building or a spoke's foot in it)
        return GasRooms.Around(v.At((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z))) != null;
    }
    static bool InReach(Vessel v, V3 cam) => (v.BoundsCentre - cam).Len < v.BoundsRadius + 2;
    /// <summary>Is v drawn whole (inside and out)? When the camera is in one of its sealed spaces, or in any vessel's sealed space within its reach
    /// (a station's hub looks down its spokes into the ring's hall: another vessel's). Seen from open space or from beyond its reach, what is inside
    /// it can only be seen through a window close by.</summary>
    static bool DrawWhole(Vessel v, V3 cam, ref int camSealed)
    {
        if (!VesLod || CamInside(v, cam)) return true;
        if (Bearings.Of(v) is { } br && br.Other(v) is { } ov && CamInside(ov, cam)) return true; // (a ring station's two halves: the hall and the hub see into each other up the spokes)
        if (!InReach(v, cam)) return false;
        if (camSealed < 0) { camSealed = 0; foreach (var o in Vessels.All) if (o.Count > 0 && InReach(o, cam) && CamInside(o, cam)) { camSealed = 1; break; } }
        return camSealed > 0;
    }
    static void AddVessels(V3 org)
    {
        if (Vessels.All.Count == 0) return;
        Flush(org); var cam = new V3(C.x, C.y, C.z); var ix = QuadIx(); int camSealed = -1; // (-1: not looked up yet this frame)
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0) continue;
            V3 c = v.BoundsCentre; if ((c - cam).Len > VesselRange + v.BoundsRadius) continue;
            // its sections on the GPU, those out of view left out; one push (where and how turned) and a draw each
            var (qx, qy, qz, qw) = Quat(v.Ex, v.Ey, v.Ez); bool any = false, ringV = v.Ring is { Hull: false };
            // seen from outside it, its far sections show only their outside faces: a ring station's town (most of its million blocks) is
            // inside its sealed hall, out of sight from a ship docked at its hub or one flying by
            bool whole = DrawWhole(v, cam, ref camSealed); V3 camL = v.ToLocal(cam);
            if (VesBatch && GroupsOf(v) is { } gs)
                foreach (var (bk, _) in gs)
                {
                    if (!gbat.TryGetValue((v.Id, bk), out var gb) || gb.Parts == null) continue; // (not uploaded yet)
                    V3 bw = v.Pos + v.DirToWorld(gb.C); if (!Camera.Vis(bw.X, bw.Y, bw.Z, gb.Rad)) continue;
                    V3 o = v.Pos + v.DirToWorld(gb.O) - cam;
                    Gpu.PushAll((float)o.X, (float)o.Y, (float)o.Z, 0, (float)qx, (float)qy, (float)qz, (float)qw,
                                (float)gb.O.X, (float)gb.O.Y, (float)gb.O.Z, ringV ? 1 : 0, ringV ? (float)v.Ring.Cx : 0, ringV ? (float)v.Ring.Cy : 0, (float)RingDay.Now, 0); any = true;
                    bool outer = !whole && (bw - cam).Len - gb.Rad > InteriorRange;
                    // its groups facing the camera, runs of them in one draw (a part each); far off and seen from outside: its outside faces only
                    int gEnd = outer ? 6 : 12, run = -1;
                    for (int g = 0; g <= gEnd; g++)
                    {
                        bool empty = g < gEnd && gb.GStart[g + 1] == gb.GStart[g], on = g < gEnd && !empty && (!VesFacing || GroupFaces(gb, g, camL));
                        if (empty) continue;
                        if (on) { if (run < 0) run = gb.GStart[g]; continue; }
                        if (run >= 0) { VesselQuadsDrawn += DrawRange(gb, ix, run, gb.GStart[g]); run = -1; }
                    }
                }
            else if (v.MeshSections != null)
                foreach (var s in v.MeshSections)
                {
                    if (s.G is not GSec g || g.Parts == null || g.Q != s.Q) continue; // not uploaded yet
                    V3 sw = v.Pos + v.DirToWorld(s.O); if (!Camera.Vis(sw.X, sw.Y, sw.Z, s.Rad)) continue;
                    V3 o = v.Pos + v.DirToWorld(g.O) - cam;
                    // where it is and how turned; its corner in the vessel's frame and its ring's axis (the faces inside find their up: toward the
                    // axis), the ring's daylight (one push for all of it)
                    Gpu.PushAll((float)o.X, (float)o.Y, (float)o.Z, 0, (float)qx, (float)qy, (float)qz, (float)qw,
                                (float)g.O.X, (float)g.O.Y, (float)g.O.Z, ringV ? 1 : 0, ringV ? (float)v.Ring.Cx : 0, ringV ? (float)v.Ring.Cy : 0, (float)RingDay.Now, 0); any = true;
                    bool outer = !whole && (sw - cam).Len - s.Rad > InteriorRange;
                    for (int p = 0; p < g.Parts.Length; p++)
                    {
                        int n = outer ? g.ExtQuads[p] : g.Quads[p]; if (n == 0) continue;
                        Gpu.DrawShared(g.Parts[p], ix, Silk.NET.Vulkan.IndexType.Uint16, (uint)(n * 6)); VesselDraws++; VesselQuadsDrawn += n;
                    }
                }
            if (any) { Gpu.Push(0, 0, 0, 0); Gpu.PushR(0, 0, 0, 0, 0, 0, (float)RingDay.Now, 0); } // the turn off again (Push clears uK)
            V3 vorg = new(Math.Floor(c.X), Math.Floor(c.Y), Math.Floor(c.Z)), b = v.Pos - vorg;
            V3 W(V3 l) => b + v.Ex * l.X + v.Ey * l.Y + v.Ez * l.Z;
            if (v.Hot != null) ReentryLook.Quads(v, Environment.TickCount64 * .001, (p0, p1, p2, p3, n, tex) => { if (QN + 2 > MaxQuads) Flush(vorg); Quad(W(p0), W(p1), W(p2), W(p3), v.DirToWorld(n), LayTex(Lava, GameAssets.BlockTex(tex))); }); // (hot from the air)
            // flames of the burning engines: a glowing box out of the nozzle, longer with the throttle (flickering)
            if ((v.Engines.Count > 0 && v.Throttle > 0) || v.Trans.Len2 > 0)
            {
                var inf = VesselPhysics.Get(v); float fl = LayTex(Lava, TEXF[Lava * 6]); double flick = .85 + .15 * Math.Sin(Environment.TickCount64 * .05 + v.Id);
                foreach (var e in inf.Engines)
                {
                    if (e.Fire <= 0) continue;
                    if (QN + 12 > MaxQuads) Flush(vorg);
                    V3 n = -e.Dir, c0 = e.At + n * .5, a = Math.Abs(n.X) > .5 ? new V3(0, 1, 0) : new V3(1, 0, 0), bb = M.Cross(n, a);
                    double len = (e.D.Rcs ? .3 + .5 * e.Fire : .6 + 2.4 * e.Fire) * flick, wid = e.D.Rcs ? .1 : .28;
                    var cs = new V3[8];
                    for (int i = 0; i < 8; i++) { double t = (i & 4) != 0 ? len : 0, s = (i & 4) != 0 ? wid * .4 : wid; cs[i] = W(c0 + n * t + a * ((i & 1) != 0 ? s : -s) + bb * ((i & 2) != 0 ? s : -s)); }
                    int[][] F = { new[] { 0, 1, 5, 4 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 3, 7, 5 }, new[] { 4, 5, 7, 6 } };
                    foreach (var f in F) Quad(cs[f[0]], cs[f[1]], cs[f[2]], cs[f[3]], v.DirToWorld(n), fl);
                }
            }
            Flush(vorg);
        }
    }

    /// <summary>Conveyor belts (<see cref="Conveyor"/>): the belt surface moving along the belt's path (its texture scrolls) and the items riding on it.</summary>
    static int AddBelts(V3 org, int quads)
    {
        V3 cam = new(C.x, C.y, C.z); double time = Kinetics.Time, since = Kinetics.SinceTick;
        foreach (var e in belts)
        {
            if (!Conveyor.IsBelt(e.BlockId) || e.Pos.Core || !e.Pos.Loaded || (e.Pos.Center - cam).Len > Range) continue;
            if (quads + 80 > MaxQuads) return quads;
            var p = e.Pos; if (p.Id != e.BlockId) continue;
            string facing = Conveyor.Facing(p), slope = Conveyor.Slope(p), shape = slope == "flat" ? Conveyor.Shape(p) : "straight";
            float lay = LayTex(e.BlockId, GameAssets.BeltTexture); double scroll = time * ConveyorBehavior.Speed % 1;
            V3 Wp(double x, double y, double z) { var q = Conveyor.Turn(facing, x, y, z); return World(p, q.X, q.Y, q.Z, org); }
            double y0 = ConveyorBehavior.Top + .002;
            if (shape == "left" || shape == "right")
            {
                const int N = 6; double len = Math.PI / 4;
                for (int k = 0; k < N; k++)
                {
                    double a0 = k * Math.PI / 2 / N, a1 = (k + 1) * Math.PI / 2 / N;
                    V3 P(double r, double a) => shape == "left" ? Wp(r * Math.Sin(a), y0, r * Math.Cos(a)) : Wp(1 - r * Math.Sin(a), y0, r * Math.Cos(a));
                    float v0 = (float)((k / (double)N * len - scroll) * 16), v1 = (float)(((k + 1) / (double)N * len - scroll) * 16);
                    V3 i0 = P(.0625, a0), i1 = P(.0625, a1), o1 = P(.9375, a1), o0 = P(.9375, a0);
                    QuadUV(i0, i1, o1, o0, M.Nrm(i0 + org), lay, 0, -v0, 16, -v1); quads += 2;
                }
            }
            else
            {
                double ya = y0, yb = y0, len = 1; if (slope == "up") yb += 1; else if (slope == "down") ya += 1;
                if (slope != "flat") len = Math.Sqrt(2);
                V3 a = Wp(.0625, ya, 1), b = Wp(.0625, yb, 0), c = Wp(.9375, yb, 0), d = Wp(.9375, ya, 1);
                float v0 = (float)(-scroll * 16), v1 = (float)((len - scroll) * 16);
                QuadUV(a, b, c, d, M.Nrm(a + org), lay, 0, -v0, 16, -v1); quads += 2;
            }
            // the items riding on it
            var inv = e.Inv("belt"); if (inv == null) continue;
            for (int i = 0; i < inv.Length; i++)
            {
                var s = inv[i]; if (s == null || s.IsEmpty) continue;
                double t = Math.Min(1, e.Num("p" + i) + (e.Num("m" + i) > 0 ? ConveyorBehavior.Speed * since : 0));
                var c = Conveyor.Path(shape, slope, facing, t); int bid = s.Def?.PlacesBlockId ?? 0;
                if (bid > 0)
                {   // a block item: a small cube with the block's faces
                    const double h = .14; var lays = new float[6]; for (int f = 0; f < 6; f++) lays[f] = LayTex(bid, TEXF[bid * 6 + f]);
                    LocalBoxFaces(p, c.X - h, c.Y + .003, c.Z - h, c.X + h, c.Y + .003 + 2 * h, c.Z + h, lays, org);
                }
                else
                {   // another item: its picture as a thin tile lying on the belt
                    const double h = .19; float il = GameAssets.ItemWorldLayer(s.Item); var lays = new float[] { il, il, il, il, il, il };
                    LocalBoxFaces(p, c.X - h, c.Y + .003, c.Z - h, c.X + h, c.Y + .03, c.Z + h, lays, org);
                }
                quads += 12;
            }
        }
        return quads;
    }

    /// <summary>
    /// Entities (<see cref="Entities"/>): dropped items spin and bob above the ground like Minecraft's (block items as small cubes, other items
    /// as their picture; bigger stacks show 2-5 copies); entities with a model draw its boxes turned to where they face, legs swinging while
    /// they walk. The player is not drawn (first person).
    /// </summary>
    /// <summary>Builds the entity quads without drawing (--benchlife): how many.</summary>
    /// <summary>The moving parts of block entities in range (on the planet and on vessels).</summary>
    static int AddMovers(V3 org, int quads, double since)
    {
        foreach (var e in movers)
        {
            var d = DEFS[e.BlockId]; if (d == null || d.MovingParts.Length == 0 || e.Pos.InCore) continue; // (a vessel cell has Core set too: its parts are drawn)
            var p = e.Pos; V3 c = p.Center; if ((c - new V3(C.x, C.y, C.z)).Len > Range || !p.Loaded) continue;
            int pst = p.State; var v = Varies(e.BlockId, pst) ? Variant(e.BlockId, pst) : null;
            var parts = v?.Moving ?? d.MovingParts;
            if (p.V != 0 && p.Vessel is { } pv) LightAboard(pv, new V3(p.X + .5, p.Y + .5, p.Z + .5)); else LightWorld(); // (a straight cell's middle; a ring cell's: near enough for its light)
            double ang = e.Num("angle") + e.Num("speed") * since;
            double ang2 = e.Num("angle2");
            foreach (var m in parts)
            {
                if (m.HideAtRest && Math.Abs(ang) < 1e-6 && e.Num("speed") == 0) continue;
                foreach (var mb in m.Boxes) { if (quads + 12 > MaxQuads) break; AddBox(p, mb, m, ang * m.Speed, org, ang2); quads += 12; }
            }
        }
        foreach (var e in cabins)
        {   // command pods not on a vessel yet: drawn as aboard, bent as the ground's blocks are
            var d = DEFS[e.BlockId]; var p = e.Pos; if (d?.Cabin == null || p.V != 0 || !p.Loaded || p.Id != e.BlockId || (p.Center - new V3(C.x, C.y, C.z)).Len > Range) continue; int st = p.State; var turn = Cabin.Turner(d, st); bool lit = e.Num("energy") > 0;
            var look = d.Cabin.Look(Cabin.Open(e.BlockId, st, Cabin.DoorField), Cabin.Open(e.BlockId, st, Cabin.TopField)); if (quads + look.Length * 2 > MaxQuads) break; float skyF = lightSkyF;
            V3 W(V3 q) { q = turn(q); return World(p, q.X, q.Y, q.Z, org); }
            foreach (var q in look) { lightSkyF = q.In ? (lit ? CabinBehavior.Light : 0) * 100 + .3f : skyF; V3 a = W(q.A), b = W(q.B), c = W(q.C), dd = W(q.D), n = M.Nrm(W(q.A + q.N) - a); QuadUV1(a, b, c, dd, n, LayTex(e.BlockId, d.Texture(q.Tex)), q.U0, q.V0, q.U1, q.V1); } lightSkyF = skyF; quads += look.Length * 2;
        }
        LightWorld(); return quads;
    }
    /// <summary>One side of a quad, seen from where n points.</summary>
    static void QuadUV1(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay, float u0, float v0, float u1, float v1)
    {
        bool flip = M.Dot(M.Cross(bb - a, c - a), n) < 0; Span<V3> q = stackalloc V3[] { a, bb, c, dd }; Span<float> us = stackalloc float[] { u0, u0, u1, u1 }, uv = stackalloc float[] { v0, v1, v1, v0 };
        for (int kk = 0; kk < 4; kk++) { int k = flip ? 3 - kk : kk; vs.Add((float)q[k].X); vs.Add((float)q[k].Y); vs.Add((float)q[k].Z); vs.Add(us[k]); vs.Add(uv[k]); vs.Add(lay + lightFlagF); vs.Add(lightSkyF); vs.Add((float)n.X); vs.Add((float)n.Y); vs.Add((float)n.Z); }
    }
    /// <summary>For checks: the quads the moving parts in range of the camera make (nothing drawn).</summary>
    internal static int BuildMoversOnly() { vs.Clear(); noDraw = true; listCount = -1; Lists(); int n = AddMovers(new V3(Math.Floor(C.x), Math.Floor(C.y), Math.Floor(C.z)), 0, 0); vs.Clear(); pkN = 0; noDraw = false; return n; }
    internal static int BuildEntitiesOnly() { vs.Clear(); noDraw = true; flushed = 0; AddEntities(new V3(Math.Floor(C.x), Math.Floor(C.y), Math.Floor(C.z)), 0); int n = flushed + QN; vs.Clear(); pkN = 0; noDraw = false; return n; }
    static int AddEntities(V3 org, int quads)
    {
        V3 cam = new(C.x, C.y, C.z); double time = Environment.TickCount64 / 1000.0;
        camRel = cam - org; cullBack = true; try { return AddEntitiesIn(org, quads, cam, time); } finally { cullBack = false; LightWorld(); }
    }
    /// <summary>Entity box faces turned away from the camera are left out (the pipeline would cull them anyway): half the quads to build and send.</summary>
    static bool cullBack; static V3 camRel;
    static int AddEntitiesIn(V3 org, int quads, V3 cam, double time)
    {
        foreach (var e in Entities.All)
        {
            if (e.Removed || e == Entities.Player) continue;
            V3 ep = e.DrawPos;
            V3 rel = ep - cam; double dist = rel.Len, size = e.Def.Width + e.Def.Height;
            if (dist > EntityRange) continue;
            if (dist > size + 2 && M.Dot(rel, C.f) < -size) continue; // behind the camera
            if (QN + 12 * 6 > MaxQuads) Flush(org);
            V3 g = e.Ride != null ? e.Up : EntityPhysics.Up(ep);
            if (e.Ride is { } erv) LightAboard(erv, e.LPos + new V3(M.Dot(g, erv.Ex), M.Dot(g, erv.Ey), M.Dot(g, erv.Ez)) * .4); else LightWorld();
            if (e.Item is { IsEmpty: false } s)
            {
                double spin = time * 1.6 + (e.Uid % 64) * .7, bob = .12 + Math.Sin(time * 2.4 + e.Uid) * .05;
                var (a1, a2) = e.Ride is { } rv ? (rv.DirToWorld(EntityRiding.LocalSides(e).a), rv.DirToWorld(EntityRiding.LocalSides(e).b)) : GridAx(ep, g); V3 fx = a1 * Math.Cos(spin) + a2 * Math.Sin(spin), fz = M.Cross(fx, g);
                int copies = dist > 24 ? 1 : s.Count > 48 ? 5 : s.Count > 32 ? 4 : s.Count > 16 ? 3 : s.Count > 1 ? 2 : 1; // the stacked copies only up close
                int bid = s.Def?.PlacesBlockId ?? 0; float il = GameAssets.ItemWorldLayer(s.Item);
                var lays = itemLays; Array.Clear(lays);
                if (bid > 0 && (SPC[bid] != 0 || LIQ[bid] || s.Def.Icon == "texture"))
                {   // plants, vines, liquids and items with their own picture (door) lie as a flat picture like their inventory icon
                    Array.Fill(lays, s.Def.Icon == "texture" ? il : LayTex(bid, TEXF[bid * 6])); bid = 0;
                }
                if (bid > 0) for (int f = 0; f < 6; f++) lays[f] = LayTex(bid, TEXF[bid * 6 + f]); else if (lays[0] == 0) Array.Fill(lays, il);
                for (int k = 0; k < copies; k++)
                {
                    double ox = k == 0 ? 0 : ((e.Uid * 7 + k * 13) % 9 - 4) * .025, oz = k == 0 ? 0 : ((e.Uid * 5 + k * 11) % 9 - 4) * .025;
                    V3 o = ep + g * (bob + k * (bid > 0 ? .03 : .02)) + fx * ox + fz * oz;
                    if (bid > 0) FrameBox(o, fx, g, fz, -.125, 0, -.125, .125, .25, .125, lays, org);  // a quarter-size block
                    else FrameBox(o, fx, g, fz, -.2, 0, -.012 - k * .03, .2, .4, .012 - k * .03, lays, org); // the item's picture, upright
                    quads += 6;
                }
                continue;
            }
            if (e.Def.Model.Length == 0) continue;
            // model frame: z = where it faces (arrows: along their flight, also up / down), y = up, x = right
            V3 look = e.DrawLook; V3 fwd = look.Len2 > 1e-9 ? M.Nrm(look) : GridAx(ep, g).Item1;
            V3 upv = Math.Abs(M.Dot(fwd, g)) > .99 ? GridAx(ep, g).Item1 : M.Nrm(g - fwd * M.Dot(g, fwd)), right = M.Cross(upv, fwd);
            double swing = Math.Sin(e.DrawAnim) * .6; bool far = dist > 32;
            foreach (var b in e.Def.Model)
            {
                if (QN + 6 > MaxQuads) Flush(org);
                if (far && Math.Max(b.X1 - b.X0, Math.Max(b.Y1 - b.Y0, b.Z1 - b.Z0)) < 3) continue; // ears, horns, tails: not drawn far away
                skinBox = b; skinDef = e.Def;
                if (b.Swing == 0) { FrameBox(ep, right, upv, fwd, b.X0 / 16, b.Y0 / 16, b.Z0 / 16, b.X1 / 16, b.Y1 / 16, b.Z1 / 16, null, org); quads += 6; continue; }
                // a leg: turn about the right axis through its pivot
                double a = swing * b.Swing, ca = Math.Cos(a), sa = Math.Sin(a);
                V3 pv = ep + right * (b.PX / 16) + upv * (b.PY / 16) + fwd * (b.PZ / 16);
                V3 ty = upv * ca + fwd * sa, tz = fwd * ca - upv * sa;
                FrameBox(pv, right, ty, tz, (b.X0 - b.PX) / 16, (b.Y0 - b.PY) / 16, (b.Z0 - b.PZ) / 16, (b.X1 - b.PX) / 16, (b.Y1 - b.PY) / 16, (b.Z1 - b.PZ) / 16, null, org);
                quads += 6;
            }
        }
        return quads;
    }
    /// <summary>A box in a free frame (origin o, axes ax / ay / az) with a texture per face (+x, -x, +y, -y, +z, -z).</summary>
    static readonly float[] itemLays = new float[6], boxLays = new float[6]; static readonly V3[] corners = new V3[8];
    static void FrameBox(V3 o, V3 ax, V3 ay, V3 az, double x0, double y0, double z0, double x1, double y1, double z1, float[] lays, V3 org)
    {
        var c = corners;
        for (int i = 0; i < 8; i++) c[i] = o + ax * ((i & 1) != 0 ? x1 : x0) + ay * ((i & 2) != 0 ? y1 : y0) + az * ((i & 4) != 0 ? z1 : z0) - org;
        for (int fc = 0; fc < 6; fc++)
        {   // one side only, wound counter-clockwise seen from outside like the mesher's faces (the pipeline culls back faces)
            var f = BoxFaces[fc]; V3 q0 = c[f[0]], q1 = c[f[1]], q2 = c[f[2]], q3 = c[f[3]];
            V3 outw = (fc >> 1) switch { 0 => ax, 1 => ay, _ => az }; if ((fc & 1) != 0) outw = -outw;
            if (cullBack && M.Dot(outw, camRel - q0) < 0) continue; // turned away from the camera
            bool ccw = M.Dot(M.Cross(q2 - q0, q3 - q1), outw) >= 0; V3 n = ccw ? outw : -outw; // the frames are orthonormal: the face normal is its axis
            if (lays == null)
            {   // a model box: this face's rectangle of the entity's skin
                var (fx0, fy0, fx1, fy1) = skinBox.Faces[fc]; double L = GameAssets.EntityTex.W, LH = GameAssets.EntityTex.H;
                for (int k = 0; k < 4; k++)
                {
                    int cn = f[k], bx = cn & 1, by = (cn >> 1) & 1, bz = (cn >> 2) & 1; double s, t;
                    switch (fc)
                    {   // s: across the face from the left of its skin rectangle, t: down from its top (faces continue across the seams of the layout)
                        case 0: s = 1 - bz; t = 1 - by; break;   // +x side
                        case 1: s = bz; t = 1 - by; break;       // -x side
                        case 4: s = bx; t = 1 - by; break;       // front
                        case 5: s = 1 - bx; t = 1 - by; break;   // back
                        default: s = bx; t = bz; break;          // top, bottom
                    }
                    suv[k] = (float)((fx0 + s * (fx1 - fx0)) / L * 256); svv[k] = (float)((LH - (fy0 + t * (fy1 - fy0))) / LH * 256); // layer rows are flipped (row 0 at the bottom)
                }
                float lay = skinDef.SkinLayer | (MatSkin << 16);
                if (ccw) QuadSkin(q0, q1, q2, q3, n, lay, 0, 1, 2, 3); else QuadSkin(q3, q2, q1, q0, -n, lay, 3, 2, 1, 0);
                continue;
            }
            if (ccw) QuadOne(q0, q1, q2, q3, n, lays[fc]); else QuadOne(q3, q2, q1, q0, -n, lays[fc]);
        }
    }
    static EntityDefinition.ModelBox skinBox; static EntityDefinition skinDef; static readonly float[] suv = new float[4], svv = new float[4];
    static void QuadSkin(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay, int ka, int kb, int kc, int kd)
    {
        for (int k = 0; k < 4; k++)
        {
            V3 q = k == 0 ? a : k == 1 ? bb : k == 2 ? c : dd; int i = k == 0 ? ka : k == 1 ? kb : k == 2 ? kc : kd;
            PV(q, (int)lay, Math.Clamp((int)Math.Round(suv[i]), 0, 255) | Math.Clamp((int)Math.Round(svv[i]), 0, 255) << 8, n);
        }
    }
    static void QuadOne(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay)
    {
        for (int k = 0; k < 4; k++)
        {
            V3 q = k == 0 ? a : k == 1 ? bb : k == 2 ? c : dd; int ui = (int)(cu[k] * 16), vi = (int)(cv[k] * 16);
            PV(q, (int)lay, (ui & 31) | (vi & 31) << 5 | 3 << 10, n);
        }
    }

    static readonly int[][] BoxFaces = { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } };
    /// <summary>A box in the block-local coordinates of cell a (12 quads).</summary>
    static void LocalBox(BlockPos a, double x0, double y0, double z0, double x1, double y1, double z1, float lay, V3 org)
    {
        V3[] c = new V3[8];
        for (int i = 0; i < 8; i++) c[i] = World(a, (i & 1) != 0 ? x1 : x0, (i & 2) != 0 ? y1 : y0, (i & 4) != 0 ? z1 : z0, org);
        foreach (var f in BoxFaces) { V3 q0 = c[f[0]], q1 = c[f[1]], q2 = c[f[2]], q3 = c[f[3]]; Quad(q0, q1, q2, q3, M.Nrm(M.Cross(q2 - q0, q3 - q1)), lay); }
    }

    /// <summary>Drill rigs (<see cref="DrillRigBehavior"/>): the frame that carries them over their shaft, the string with its screw turning (its pipes are blocks; through a vessel they are drawn here), and the bit's arms, as long as the
    /// shaft is wide, with their cutters.</summary>
    static void AddDrills(V3 org, double since)
    {
        V3 cam = new(C.x, C.y, C.z); var lays = boxLays;
        foreach (var e in drills)
        {
            var p = e.Pos; int deep = (int)e.Num("deep"); if (!p.Loaded || (p.Center - cam).Len > Range + deep) continue; int r = DrillRigBehavior.Radius((int)e.Num("bit_id")); double a = e.Num("angle") + e.Num("speed") * since, ca = Math.Cos(a), sa = Math.Sin(a);
            if (p.V != 0 && p.Vessel is { } pv) LightAboard(pv, new V3(p.X + .5, p.Y + .5, p.Z + .5)); else LightWorld(); if (QN + 200 > MaxQuads) Flush(org);
            void Box(V3 o, V3 ax, V3 ay, V3 az, double x0, double y0, double z0, double x1, double y1, double z1, string tex) { if (TooFar(o - org, 8)) return; float l = LayTex(0, GameAssets.BlockTex(tex)); for (int i = 0; i < 6; i++) lays[i] = l; FrameBox(o, ax, ay, az, x0, y0, z0, x1, y1, z1, lays, org); }
            var (rx, ry, rz) = p.Axes(); V3 c = p.Center; int thru = DrillRigBehavior.Through(e);
            if (deep <= 0) continue;
            // two beams across the shaft, out over its rim, that carry the rig; the drive's collar on it
            if (p.V == 0) { double w = r + 1.2; Box(c, rx, ry, rz, -w, -.5, .3, w, -.28, .5, "steel_dark"); Box(c, rx, ry, rz, -w, -.5, -.5, w, -.28, -.3, "steel_dark"); Box(c, rx, ry, rz, .3, -.5, -w, .5, -.28, w, "steel_dark"); Box(c, rx, ry, rz, -.5, -.5, -w, -.3, -.28, w, "steel_dark"); }
            Box(c, rx * ca + rz * sa, ry, rz * ca - rx * sa, -.3, .5, -.3, .3, .66, .3, "drill_bit");
            for (int k = 1; k <= deep; k++)
            {
                BlockPos q; if (p.V == 0) { if (!p.TryOffset(0, -k, 0, out q)) break; } else { if (k > thru && k < deep) continue; q = default; }
                V3 o = p.V == 0 ? q.Center : c - ry * k; if (k < deep && (o - cam).Len > 32) continue; if (QN + 60 > MaxQuads) Flush(org); var (qx, qy, qz) = p.V == 0 ? q.Axes() : (rx, ry, rz); V3 ax = qx * ca + qz * sa, az = qz * ca - qx * sa;
                if (p.V != 0 && k <= thru) Box(o, rx, ry, rz, -.16, -.5, -.16, .16, .5, .16, "drill_pipe");
                if (k < deep) { V3 bx = k % 2 == 0 ? ax : az, bz = k % 2 == 0 ? az : ax * -1; Box(o, bx, qy, bz, -.3, -.3, -.05, .3, -.2, .05, "steel"); Box(o, bz, qy, bx, -.3, .15, -.05, .3, .25, .05, "steel"); continue; }
                for (int s = 0; s < 4; s++)
                {   // the arms, a cutter every metre along each
                    V3 ux = s switch { 0 => ax, 1 => az, 2 => ax * -1, _ => az * -1 }, uz = M.Cross(ux, qy); double end = r + .42; Box(o, ux, qy, uz, .2, -.05, -.12, end, .22, .12, "steel_dark");
                    for (int m = 1; m <= r; m++) Box(o, ux, qy, uz, m - .2 + s * .1, -.48, -.2, m + .1 + s * .1, .0, .14, "drill_bit"); Box(o, ux, qy, uz, end - .12, -.48, -.16, end, .3, .16, "drill_bit");
                }
            }
        }
        LightWorld();
    }

    /// <summary>Elevator cars (<see cref="Elevator"/>): the floor, railings, the frame with guide shoes on the rails, the hoist cable up to the motor
    /// and the counterweight in the rail column moving the other way.</summary>
    static int AddPlatforms(V3 org, int quads)
    {
        if (Elevator.Cars.IsEmpty) return quads;
        V3 cam = new(C.x, C.y, C.z);
        float T(string n) => LayTex(0, GameAssets.BlockTex(n));
        float floorT = T("cabin_floor"), steelT = T("steel"), darkT = T("steel_dark");
        foreach (var l in Elevator.Cars.Values)
        {
            var e = l.E; var a = e.Pos; int n = (int)e.Num("car"); if (n <= 0 || !a.Loaded || ((a.V != 0 ? a.Center : l.At) - cam).Len > Range * 2 || TooFar((a.V != 0 ? a.Center : l.At) - org, 14)) continue; // (a vessel's moves)
            if (quads + 400 > MaxQuads) return quads;
            int fx = (int)e.Num("cdx"), fz = (int)e.Num("cdz"), lx = fz, lz = -fx; double fy = e.Num("fy"), hw = n / 2.0;
            // a box given in car coordinates: u away from the rails (0 = the rail column's centre), v across, y relative to the motor cell
            void B(double u0, double u1, double v0, double v1, double y0, double y1, float lay)
            {
                double xa = .5 + fx * u0 + lx * v0, xb = .5 + fx * u1 + lx * v1, za = .5 + fz * u0 + lz * v0, zb = .5 + fz * u1 + lz * v1;
                LocalBox(a, Math.Min(xa, xb), y0, Math.Min(za, zb), Math.Max(xa, xb), y1, Math.Max(za, zb), lay, org); quads += 12;
            }
            B(.5, n + .5, -hw, hw, fy - Elevator.Thick, fy + .003, floorT);                                    // floor
            foreach (double s in new[] { -1.0, 1.0 })
            {   // railings along both sides: kick plate, hand rail, posts
                double v0 = s < 0 ? -hw : hw - .06, v1 = v0 + .06;
                B(.5, n + .5, v0, v1, fy, fy + .15, steelT); B(.5, n + .5, v0, v1, fy + .95, fy + 1.02, steelT);
                for (int k = 0; k <= n; k++) { double u = .5 + k - (k == n ? .06 : 0); B(u, u + .06, v0, v1, fy, fy + 1, steelT); }
                B(.5, .62, v0, v1, fy, fy + 2.35, darkT);                                                     // frame stiles on the rail side
            }
            B(.5, .62, -hw, hw, fy + 2.2, fy + 2.35, darkT);                                                    // crosshead
            B(.5, .62, -hw, hw, fy - .25, fy - Elevator.Thick, darkT);                                          // plank under the floor
            B(.32, .5, -.12, .12, fy + .05, fy + .3, darkT); B(.32, .5, -.12, .12, fy + 2.05, fy + 2.3, darkT);  // guide shoes on the rail
            B(.38, .44, -.03, .03, fy + 2.35, 0, darkT);                                                        // hoist cable up to the motor
            // counterweight: in the rail column behind the rail, moving the other way
            double bottom = -Elevator.Rails(e), cw = -1.35 - (fy - bottom);
            B(-.45, -.18, -.32, .32, cw, cw + 1.2, darkT); B(-.34, -.29, -.03, .03, cw + 1.2, 0, darkT);
        }
        return quads;
    }

    /// <summary>Signs (<see cref="SignBehavior"/>): each letter a quad with its glyph's texture (the HUD's 5x7 font as block textures
    /// glyph_N), on the board's front, as large as fits it.</summary>
    static int AddSigns(V3 org, int quads)
    {
        V3 cam = new(C.x, C.y, C.z);
        foreach (var e in signs)
        {
            if (!SignBehavior.IsSign(e.BlockId) || e.Pos.Core || !e.Pos.Loaded) continue; // (a vessel's signs are in its mesh: VesselMesh)
            var lines = SignBehavior.Lines(e); if (lines.Length == 0) continue;
            if ((e.Pos.Center - cam).Len > Range) continue;
            var (mid, right, up, n, w, h) = SignBehavior.Face(e);
            int longest = Math.Max(1, lines.Max(l => l.Length)); double s = Math.Min(w / (longest * .75), h / lines.Length); // a glyph's quad: 12 of its 16 pixels wide a letter
            for (int li = 0; li < lines.Length; li++)
            {
                string l = lines[li]; double ly = ((lines.Length - 1) / 2.0 - li) * s;
                for (int i = 0; i < l.Length; i++)
                {
                    if (l[i] == ' ') continue; int tex = GameAssets.BlockTex("glyph_" + (int)l[i]); if (tex == 0) continue;
                    if (quads + 2 > MaxQuads) return quads;
                    V3 c = mid + right * ((i - (l.Length - 1) / 2.0) * s * .75) + up * ly, hr = right * (s / 2), hu = up * (s / 2);
                    V3 tl = c - hr + hu, bl = c - hr - hu, br = c + hr - hu, tr = c + hr + hu;
                    V3 W(V3 q) => World(e.Pos, q.X, q.Y, q.Z, org);
                    V3 a = W(bl), b = W(tl), cc = W(tr), d = W(br); // (the texture's v runs up from the quad's first corner here)
                    Quad(a, b, cc, d, M.Nrm(M.Cross(cc - a, d - b)), LayTex(e.BlockId, tex)); quads += 2;
                }
            }
        }
        return quads;
    }

    /// <summary>Explosions (Explosions.Fx): fire, smoke, spray and flying bits of blocks, each a turning cube.</summary>
    static void AddBlasts(V3 org)
    {
        if (Explosions.Fx.Count == 0 && Pouring.Falling.Count == 0) return; Flush(org); var all = Explosions.Fx.Concat(Pouring.Falling);
        float fire = LayTex(Lava, TEXF[Lava * 6]), smoke = LayTex(OakLeaves, GameAssets.BlockTex("smoke_dark")), ash = LayTex(OakLeaves, GameAssets.BlockTex("smoke_light")), mist = LayTex(OakLeaves, GameAssets.BlockTex("mist")), water = LayTex(Water, TEXF[Water * 6 + 2]);
        int[][] F = { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } }; var cs = new V3[8]; V3 cam = new(C.x, C.y, C.z);
        // a corner lies at most 128 m from where its draw begins: bits farther off are drawn from places of their own, those of one place together
        static long Place(V3 p) => ((long)Math.Floor(p.X / 100) & 0xFFFFF) << 40 | ((long)Math.Floor(p.Y / 100) & 0xFFFFF) << 20 | (long)Math.Floor(p.Z / 100) & 0xFFFFF; bool far = all.Any(b => (b.P - cam).Len2 > 110 * 110);
        foreach (var b in far ? all.OrderBy(b => Place(b.P)) : all)
        {
            if (b.T < 0 || (b.P - cam).Len2 > 4e6) continue; V3 away = b.P - org; if (QN + 12 > MaxQuads || Math.Max(Math.Abs(away.X), Math.Max(Math.Abs(away.Y), Math.Abs(away.Z))) + b.Size > 122) { Flush(org); if (far) org = new(Math.Floor(b.P.X), Math.Floor(b.P.Y), Math.Floor(b.P.Z)); }
            double q = b.T / b.Life, s = b.Size * (b.Kind == 0 ? Math.Min(1, b.T * 14 + .3) * (1 - q * q * .7) : b.Kind == 1 ? Math.Min(1, .35 + q * 2) * (1 - Math.Max(0, q - .45) / .55) : b.Kind == 3 ? 1 - q : b.Kind == 4 ? 1 : b.Kind == 5 ? Math.Min(1, .3 + q * 2.5) * (1 - Math.Max(0, q - .4) / .6) : Math.Min(1, (1 - q) * 5)) * .5; if (s < .01) continue;
            float lay = b.Kind == 0 ? (q < .72 ? fire : smoke) : b.Kind == 1 ? (q < .35 + b.Spin * .1 ? smoke : ash) : b.Kind == 3 ? water : b.Kind == 5 ? mist : LayTex(b.Id, TEXF[b.Id * 6 + (b.Kind == 4 ? 2 : 0)]);
            double a = b.Spin * b.T + b.Size * 9, c = Math.Cos(a), n = Math.Sin(a); V3 x = new(c, n * .6, n * .8), y = M.Nrm(M.Cross(new V3(-n * .3, .9, c * .4), x)), z = M.Cross(x, y), p = b.P - org;
            for (int i = 0; i < 8; i++) cs[i] = p + x * ((i & 1) != 0 ? s : -s) + y * ((i & 2) != 0 ? s : -s) + z * ((i & 4) != 0 ? s : -s);
            foreach (var f in F) { V3 u = cs[f[0]], v = cs[f[1]], w = cs[f[2]], d = cs[f[3]]; Quad(u, v, w, d, M.Nrm(M.Cross(w - u, d - v)), lay); }
        }
        Flush(org);
    }

    /// <summary>A quad seen from its own side only (a closed cube's: its insides are never seen).</summary>
    static void Quad1(V3 a, V3 bb, V3 c, V3 dd, V3 n, float lay)
    {
        for (int k = 0; k < 4; k++) { V3 q = k == 0 ? a : k == 1 ? bb : k == 2 ? c : dd; vs.Add((float)q.X); vs.Add((float)q.Y); vs.Add((float)q.Z); vs.Add(cu[k] * 16); vs.Add(cv[k] * 16); vs.Add(lay + lightFlagF); vs.Add(lightSkyF); vs.Add((float)n.X); vs.Add((float)n.Y); vs.Add((float)n.Z); }
    }
    /// <summary>What geysers blow out: cubes of frost, bigger the higher they are.</summary>
    static void AddGeysers(V3 org)
    {
        if (!Geysers.Any) return; Flush(org); int[][] F = { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } }; var cs = new V3[8];
        foreach (var b in Geysers.Seen(new V3(C.x, C.y, C.z))) // (each from the bottom up)
        {
            V3 far = b.P - org; if (Math.Max(Math.Abs(far.X), Math.Max(Math.Abs(far.Y), Math.Abs(far.Z))) + b.Size > 120 || QN + 6 > MaxQuads) { Flush(org); org = new(Math.Floor(b.P.X), Math.Floor(b.P.Y), Math.Floor(b.P.Z)); } /* (a corner lies at most 128 m from where its draw begins: each part of a plume has its own) */
            double s = b.Size * .5, c = Math.Cos(b.Turn), n = Math.Sin(b.Turn); float lay = LayTex(b.Id, TEXF[b.Id * 6 + 2]); V3 x = new(c, n * .6, n * .8), y = M.Nrm(M.Cross(new V3(-n * .3, .9, c * .4), x)), z = M.Cross(x, y), p = b.P - org;
            for (int i = 0; i < 8; i++) cs[i] = p + x * ((i & 1) != 0 ? s : -s) + y * ((i & 2) != 0 ? s : -s) + z * ((i & 4) != 0 ? s : -s);
            foreach (var f in F) { V3 u = cs[f[0]], v = cs[f[1]], w = cs[f[2]], d = cs[f[3]]; Quad1(u, v, w, d, M.Nrm(M.Cross(w - u, d - v)), lay); }
        }
        Flush(org);
    }

    /// <summary>Sprinklers that just sprayed (<see cref="SprinklerBehavior"/>): water drops flying out in turning arcs to the edge of its reach.</summary>
    static int AddSprays(V3 org, int quads)
    {
        V3 cam = new(C.x, C.y, C.z); double t = Environment.TickCount64 / 1000.0; float lay = LayTex(Water, TEXF[Water * 6 + 2]);
        foreach (var e in sprinklers)
        {
            if (e.Num("spray") <= 0 || BEH[e.BlockId] is not SprinklerBehavior || e.Pos.InCore || !e.Pos.Loaded || (e.Pos.Center - cam).Len > Range) continue;
            const int N = 40;
            for (int i = 0; i < N; i++)
            {
                if (quads + 12 > MaxQuads) return quads;
                double ph = (t * .8 + i * .618) % 1, ang = i * (2 * PI / N) * 3 + t * 1.3, d = ph * SprinklerBehavior.Reach;
                double x = .5 + Math.Cos(ang) * d, z = .5 + Math.Sin(ang) * d, y = .65 + 2.6 * ph - 3.2 * ph * ph, s = .035;
                LocalBox(e.Pos, x - s, y - s, z - s, x + s, y + s, z + s, lay, org); quads += 12;
            }
        }
        return quads;
    }

    /// <summary>The liquid in rooms (<see cref="GasRoom"/>): its surface, and its sides where a wall lets you see in (tank windows, glass).</summary>
    /// <summary>A corner lies at most 128 m from where its draw begins (<see cref="PackV"/>): farther off it would be drawn nearer, in the sky as often as not.</summary>
    static bool TooFar(V3 d, double size = 2) => Math.Max(Math.Abs(d.X), Math.Max(Math.Abs(d.Y), Math.Abs(d.Z))) > 127 - size;
    static int AddTanks(V3 org, int quads)
    {
        if (GasRooms.All.Count == 0) return quads;
        V3 cam = new(C.x, C.y, C.z);
        int[][] F = { new[] { 1, 3, 7, 5 }, new[] { 4, 6, 2, 0 }, new[] { 2, 6, 7, 3 }, new[] { 4, 0, 1, 5 }, new[] { 5, 7, 6, 4 }, new[] { 0, 2, 3, 1 } };
        foreach (var r in GasRooms.All.Values)
        {
            if (r.Water < 1 || r.Cells == null || !r.Valve.Loaded || (r.Valve.Center - cam).Len > Range * 2 + Math.Sqrt(r.Free)) continue;
            int liq = r.Holds; float lay = LayTex(liq, TEXF[liq * 6 + 2]);
            if (r.Leaking && r.HoleCells is { } holes && r.Valve.Vessel is { } hv0)
                for (int i = 0; i < holes.Count && i < 64; i++)
                {   // what stands in its holes: the liquid seen from outside, as high as it is in them
                    if (!GasRooms.HoleOut(r, holes[i], out V3 at, out V3 way, out double low) || TooFar(at - org) || quads + 2 > MaxQuads) continue; double top = Math.Clamp(r.SurfaceY - low, 0, 1); if (top < .03) continue; V3 up = hv0.Ey, side = M.Cross(up, way); if (side.Len < .3) continue;
                    side = M.Nrm(side) * .5; V3 mid = at + way * .2 - up * .5 - org; Quad(mid - side, mid + side, mid + side + up * top, mid - side + up * top, way, lay); quads += 2;
                }
            foreach (var (p, face, h) in PoolFaces(r))
            {
                if (TooFar(p.Center - org)) continue;
                if (quads + 2 > MaxQuads) return quads;
                double e = .01, hh = Math.Max(.02, h - .02);
                V3 P(double x, double y, double z) => World(p, x, y, z, org);
                if (p.V != 0 && p.Vessel is { Ring: { Hull: true } hr } hv && !hv.InRing(p.X) && hv.CutBySkin(p.X, p.Y, p.Z))
                {   // a cell a hull's skin cuts: only its surface, trimmed to the skin's inner face (strips 1/8 m wide), as the blocks there are
                    if (face != 2) continue;
                    double ri = hr.RinAt(p.Y + hh - hr.Z0), ax = hr.Cy - p.X, az = hr.Cx - p.Z; double Hc(double d) => d * d >= ri * ri ? 0 : Math.Sqrt(ri * ri - d * d);
                    double db = az < 0 ? -az : az > 1 ? az - 1 : 0; if (db >= ri) continue;
                    double ext = Math.Sqrt(ri * ri - db * db), xa = Math.Max(0, ax - ext), xb = Math.Min(1, ax + ext); if (xb - xa < 1e-4) continue;
                    for (int i = 0; i < 8; i++)
                    {
                        if (quads + 2 > MaxQuads) return quads;
                        double s0 = xa + (xb - xa) * i / 8, s1 = xa + (xb - xa) * (i + 1) / 8, h0 = Hc(s0 - ax), h1 = Hc(s1 - ax);
                        double l0 = Math.Max(0, az - h0), u0 = Math.Min(1, az + h0), l1 = Math.Max(0, az - h1), u1 = Math.Min(1, az + h1);
                        if (u0 <= l0 && u1 <= l1) continue;
                        if (u0 < l0) l0 = u0 = Math.Clamp(az, 0, 1); if (u1 < l1) l1 = u1 = Math.Clamp(az, 0, 1);
                        V3 a0 = P(s0, hh, l0), a1 = P(s0, hh, u0), a2 = P(s1, hh, u1), a3 = P(s1, hh, l1);
                        Quad(a0, a1, a2, a3, M.Nrm(hv.DirToWorld(new V3(0, 1, 0))), lay); quads += 2;
                    }
                    continue;
                }
                V3[] c = { P(e, 0, e), P(1 - e, 0, e), P(e, hh, e), P(1 - e, hh, e), P(e, 0, 1 - e), P(1 - e, 0, 1 - e), P(e, hh, 1 - e), P(1 - e, hh, 1 - e) };
                var f = F[face]; V3 q0 = c[f[0]], q1 = c[f[1]], q2 = c[f[2]], q3 = c[f[3]];
                Quad(q0, q1, q2, q3, M.Nrm(M.Cross(q2 - q0, q3 - q1)), lay); quads += 2;
            }
        }
        return quads;
    }
    /// <summary>The pool's faces to draw (cell, face in the order +x -x +y -y +z -z, liquid height in it), kept until the room or its level
    /// changes: the top where the liquid ends (under the room's gas, or under a wall you can see through), the sides and bottom against a
    /// wall you can see through. Found again a slice at a time (<see cref="PoolBudgetMs"/> a frame for all rooms: a ring station's room of
    /// millions of cells took a quarter of a second at once), the faces found before drawn meanwhile (none at first).</summary>
    static List<(BlockPos p, int face, double h)> PoolFaces(GasRoom r)
    {
        var key = (r.Cells, (int)Math.Round(r.SurfaceY * 16));
        if (r.DrawFaces != null && Equals(r.DrawKey, key)) return r.DrawFaces;
        if (r.PoolWork is not PoolJob job || !Equals(job.Key, key)) r.PoolWork = job = new PoolJob { Key = key, It = PoolSteps(r, r.SurfaceY).GetEnumerator() };
        if (poolFrame != ChunkLoader.frameNo) { poolFrame = ChunkLoader.frameNo; poolUsed = 0; }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), lim = (long)((PoolBudgetMs - poolUsed) * System.Diagnostics.Stopwatch.Frequency / 1000);
        bool done = false;
        try
        {
            for (int n = 0; ; n++)
            {
                if ((n & 255) == 0 && System.Diagnostics.Stopwatch.GetTimestamp() - t0 > lim) break;
                if (!job.It.MoveNext()) { done = true; break; }
            }
        }
        catch (InvalidOperationException) { r.PoolWork = null; } // (the room's cells changed under it: start again next frame)
        poolUsed += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (done) { r.DrawFaces = job.List; r.DrawKey = key; r.PoolWork = null; }
        return r.DrawFaces ?? noFaces;
    }
    sealed class PoolJob { public object Key; public IEnumerator<bool> It; public readonly List<(BlockPos p, int face, double h)> List = new(); }
    static readonly List<(BlockPos p, int face, double h)> noFaces = new();
    const double PoolBudgetMs = 1; static int poolFrame; static double poolUsed;
    static IEnumerable<bool> PoolSteps(GasRoom r, double s)
    {
        var list = ((PoolJob)r.PoolWork).List; var keys = r.Cells.List;
        bool SeeThrough(BlockPos n) => !n.InCore && OPQ[n.Id] == 0; var hull = r.Valve.V != 0 && r.Valve.Vessel is { Ring: { Hull: true } } hv ? hv : null; var rim = new HashSet<long>();
        foreach (var c in keys.Under(s - 1e-3)) // (only where the liquid reaches)
        {
            double h = Math.Clamp(s - c.Y, 0, 1); if (h <= 1e-3) continue;
            if (c.TryOffset(0, 1, 0, out var up))
            {
                bool inRoom = keys.Contains(up);
                if (h < 1 - 1e-6 || (inRoom ? s - (c.Y + 1) <= 1e-3 : SeeThrough(up)))
                {
                    list.Add((c, 2, h)); if (hull != null && !hull.InRing(c.X)) for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) // (a round hull: the slivers between its cells and the skin, in cells that are not the room's)
                                if ((a != 0 || b != 0) && hull.At(c.X + a, c.Y, c.Z + b) is var q && !keys.Contains(q) && hull.CutBySkin(q.X, q.Y, q.Z) && rim.Add(q.Key)) list.Add((q, 2, h));
                }
            }
            for (int d = 0; d < 6; d++)
            {
                if (d == 2 || !c.TryOffset(DX[d], DY[d], DZ[d], out var n) || keys.Contains(n)) continue;
                if (SeeThrough(n)) list.Add((c, d, h));
            }
            yield return true;
        }
    }

    /// <summary>Power line wires (<see cref="Wires"/>): a sagging line between the two attach points, as two crossed thin ribbons in 16 pieces.</summary>
    /// <summary>How far off an open parachute is drawn (m), and how long a collapsed one takes to sink (s).</summary>
    const double ChuteRange = 6000, ChuteSink = 6;
    /// <summary>Open parachutes: the canopy (gores of its two cloths in turn, a hole at the top) behind the block it hangs from, as wide as it is filled, and
    /// its lines; each drawn from a place of its own (a corner lies at most 128 m from where its draw begins). Several together lean apart.</summary>
    static void AddParachutes(V3 org)
    {
        bool begun = false; V3 cam = new(C.x, C.y, C.z); const int Gores = 20, Rings = 5; long now = Environment.TickCount64;
        foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || (v.BoundsCentre - cam).Len > ChuteRange + v.BoundsRadius) continue; var chutes = VesselPhysics.Get(v).Chutes; if (chutes.Count == 0) continue;
            int n = 0, k = 0; foreach (var c in chutes) if (Parachutes.State(v, c) == Parachutes.Open) n++;
            foreach (var c in chutes)
            {
                var e = Parachutes.Ent(v, c); if (e == null) continue; int st = (int)e.Num("state"); var look = Parachutes.LookOf(e); double sink = st == Parachutes.Used && look.Down > 0 ? (now - look.Down) / 1000.0 / ChuteSink : 0;
                if (st != Parachutes.Open && !(st == Parachutes.Used && look.Down > 0 && sink < 1)) continue;
                V3 at = v.ToWorld(c.At), up = M.Nrm(at), dir = look.Dir.Len2 > .5 ? look.Dir : up;
                V3 s1 = M.Nrm(M.Cross(dir, Math.Abs(M.Dot(dir, v.Ex)) < .9 ? v.Ex : v.Ez)), s2 = M.Cross(dir, s1); double D = c.D.Diameter;
                // laid flat D across: filled it is two thirds of that, its lines as long as it is wide; limp it is a rope of cloth
                double fill = st == Parachutes.Open ? e.Num("open") : 1, wide = .335 * D * Math.Sqrt(Math.Max(.004, fill)), deep = .5 * D - .5 * Math.Min(wide, .335 * D), lines = D * .9;
                if (st == Parachutes.Open) lines *= Math.Min(1, .1 + (now - look.At) / 1200.0); // (just out: its lines run out first)
                if (n > 1 && st == Parachutes.Open) { double an = 2 * Math.PI * k++ / n; dir = M.Nrm(dir * lines + (s1 * Math.Cos(an) + s2 * Math.Sin(an)) * (wide / Math.Sin(Math.PI / n) * 1.02)); s1 = M.Nrm(M.Cross(dir, s2)); s2 = M.Cross(dir, s1); }
                if (sink > 0) { V3 side = M.Nrm(s1 + s2 * .4); double t = sink * sink * (3 - 2 * sink); dir = M.Nrm(dir * (1 - t) + side * t + up * .05); s1 = M.Nrm(M.Cross(dir, s2)); s2 = M.Cross(dir, s1); wide *= 1 - .5 * t; deep *= 1 - .8 * t; }
                if (!begun) { Flush(org); begun = true; LightWorld(); }
                if (QN > 0) Flush(org); V3 mid = at + dir * (lines * .5); org = new(Math.Floor(mid.X), Math.Floor(mid.Y), Math.Floor(mid.Z)); at -= org;
                if (!Camera.Vis(mid.X, mid.Y, mid.Z, lines)) continue;
                var cloth = c.D.Canopy; var lay = new float[cloth.Length]; for (int i = 0; i < lay.Length; i++) lay[i] = LayTex(0, GameAssets.BlockTex(cloth[i])); float line = LayTex(0, GameAssets.BlockTex("parachute_white"));
                double sway = st == Parachutes.Open && fill < .9 ? .12 : .03, time = now / 1000.0;
                V3 Pt(int g, int r) // ring 0: the hole at the top, the last: the skirt (drawn in a little)
                {
                    double a = 2 * Math.PI * g / Gores, q = (r + .35) / (Rings + .35), w = Math.Sin(q * Math.PI * .56) * (1 + (g % 2 == 0 ? .03 : 0) + sway * q * Math.Sin(time * 7 + g * 1.9 + r)), hgt = Math.Cos(q * Math.PI * .56);
                    return at + dir * (lines + deep * hgt) + (s1 * Math.Cos(a) + s2 * Math.Sin(a)) * (wide * w);
                }
                for (int g = 0; g < Gores; g++)
                {
                    for (int r = 0; r < Rings; r++) { V3 a = Pt(g, r), b = Pt(g + 1 == Gores ? 0 : g + 1, r), cc = Pt(g + 1 == Gores ? 0 : g + 1, r + 1), d = Pt(g, r + 1); V3 nn = M.Cross(cc - a, d - b); if (nn.Len2 < 1e-12) continue; nn = M.Nrm(nn); if (M.Dot(nn, (a + cc) * .5 - at - dir * lines) < 0) nn = nn * -1; Quad(a, b, cc, d, nn, lay[g % lay.Length]); }
                    if (g % 2 != 0) continue;
                    V3 end = Pt(g, Rings), ld = end - at, w1 = M.Cross(ld, dir); if (w1.Len2 < 1e-9) w1 = s1; w1 = M.Nrm(w1) * .04; V3 w2 = M.Nrm(M.Cross(ld, w1)) * .04;
                    Quad(at - w1, at + w1, end + w1, end - w1, M.Nrm(w2), line); Quad(at - w2, at + w2, end + w2, end - w2, M.Nrm(w1), line);
                }
                Flush(org);
            }
        }
    }
    static int AddWires(V3 org, int quads)
    {
        V3 cam = new(C.x, C.y, C.z); float lay = LayTex(0, Wires.WireSpec.Texture);
        foreach (var (a, b) in FuellingArmBehavior.Hoses())
        {   // a fuelling arm's hose, thick, hanging in a bow
            if (((a + b) * .5 - cam).Len > Range * 2) continue; V3 up = M.Nrm((a + b) * .5); double len = (b - a).Len; const int N = 14; V3 prev = a - org;
            for (int i = 1; i <= N; i++) { if (quads + 4 > MaxQuads) return quads; double t = i / (double)N; V3 cur = a + (b - a) * t + up * (len * .22 * 4 * t * (1 - t)) - org, dir = cur - prev, s1 = M.Nrm(M.Cross(dir, up)) * .13, s2 = M.Nrm(M.Cross(dir, s1)) * .13; Quad(prev - s1, prev + s1, cur + s1, cur - s1, M.Nrm(s2), lay); Quad(prev - s2, prev + s2, cur + s2, cur - s2, M.Nrm(s1), lay); quads += 4; prev = cur; }
        }
        if (Wires.Links.Count == 0) return quads;
        foreach (var l in Wires.Links)
        {
            if ((!l.A.Loaded && !l.B.Loaded) || !Wires.IsAnchor(l.A, out var la) || !Wires.IsAnchor(l.B, out var lb)) continue; // one end may be in unloaded land
            V3 a = Wires.AttachPoint(l.A, la), b = Wires.AttachPoint(l.B, lb);
            if (((a + b) * .5 - cam).Len > Range * 2) continue;
            V3 up = M.Nrm((a + b) * .5); double len = (b - a).Len, sag = .03 * len + .1; const int N = 16;
            V3 prev = a - org;
            for (int i = 1; i <= N; i++)
            {
                if (quads + 4 > MaxQuads) return quads;
                double t = i / (double)N; V3 cur = a + (b - a) * t - up * (sag * 4 * t * (1 - t)) - org;
                V3 dir = cur - prev; V3 s1 = M.Nrm(M.Cross(dir, up)) * .035, s2 = M.Nrm(M.Cross(dir, s1)) * .035;
                Quad(prev - s1, prev + s1, cur + s1, cur - s1, M.Nrm(s2), lay);
                Quad(prev - s2, prev + s2, cur + s2, cur - s2, M.Nrm(s1), lay);
                quads += 4; prev = cur;
            }
        }
        return quads;
    }
}
