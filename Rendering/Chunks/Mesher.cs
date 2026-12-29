namespace CubePlanet;

/// <summary>Turns chunk block data into packed vertices: faces, skylight, ambient occlusion, water surfaces.</summary>
public static class Mesher
{
    /// <summary>Meshing time per phase (Stopwatch ticks, all threads) for --genprofile: 1 skylight, 2 cubes + liquids + faces, 3 boxes / plants, 4 packing.</summary>
    public static readonly long[] Prof = new long[5];
    internal static readonly int[][] OPN_PR =
    {
        new[]{1,0,3}, new[]{-1,0,3}, new[]{0,1,3}, new[]{0,-1,3}, new[]{1,0,6}, new[]{-1,0,6}, new[]{0,1,6}, new[]{0,-1,6},
        new[]{1,1,4}, new[]{1,-1,4}, new[]{-1,1,4}, new[]{-1,-1,4}
    };
    internal static bool Cul(int v, bool wt, int id) => wt ? (v == id || (id == Water && UWP[v]) || OPQ[v] != 0 || TGR[v] >= 2) : (OPQ[v] != 0 || (TGR[id] != 0 && TGR[v] == TGR[id]));
    // scratch buffers reused by every Build on the same thread (meshing runs on the worker threads) so meshing doesn't churn the GC
    [ThreadStatic] internal static List<float> pVs, pWv, pGv;
    /// <summary>Also list the lit cube faces with equal ones side by side merged, for far away (<see cref="ChunkMeshes.FarFrom"/>; Settings mergefar).</summary>
    public static bool MergeFar = true;
    /// <summary>What a lit face looks like (texture, light, corner shading; 0: not merged) and its cell, by direction, as they are put in pGx.</summary>
    [ThreadStatic] static List<ulong>[] pKey; [ThreadStatic] static List<int>[] pCell; [ThreadStatic] static int[] sAt;
    /// <summary>Statistics: opaque indices emitted in all, and by plants (cross / vine / special models).</summary>
    public static long StatAllIdx, StatPlantIdx, StatFaces, StatDarkFaces, StatCoarseIdx;
    /// <summary>Also build the coarse (2 x 2 x 2) mesh for far away (Settings lodmesh &gt; 0).</summary>
    public static bool CoarseMeshes = true;
    [ThreadStatic] internal static List<uint> pIx, pWi, pGi;
    /// <summary>Opaque cube faces by direction (+x, -x, +y, -y, +z, -z), then the same six for faces in complete darkness (no sky or block light:
    /// deep in caves): the mesh lists them grouped so the renderer skips groups facing away, and dark ones far away while the camera is outside.</summary>
    [ThreadStatic] internal static List<uint>[] pGx; [ThreadStatic] internal static List<uint> pPl;
    /// <summary>Order of the direction groups in a mesh's index buffer (then group 6: plants, box models), chosen so the groups seen together
    /// from most places (+y, +x, +z or their opposites) mostly sit next to each other and draw as one or two ranges.</summary>
    internal static readonly int[] GroupOrder = { 2, 0, 4, 3, 1, 5 };
    /// <summary>Index groups of an opaque mesh: 6 lit directions, 6 dark directions, box models and the rest, plants.</summary>
    internal const int Groups = 14;
    [ThreadStatic] internal static byte[] sOp, sLt; [ThreadStatic] internal static int[] sQ; [ThreadStatic] internal static ushort[] sPad; [ThreadStatic] internal static int[] sLow;
    [ThreadStatic] internal static List<long> tWait; [ThreadStatic] static double[] sTu, sTv, sLX, sLY, sLZ, sLL; [ThreadStatic] static List<uint> sAll; [ThreadStatic] static byte[] sBl, sBo; [ThreadStatic] static Queue<int> sBq;
    /// <summary>From a cell's index in its chunk to the three beside corner i of its face fc, in the layer in front of it (its sides, its diagonal): the ambient
    /// occlusion of cells at least two from the chunk's border, whose neighbours are all in it.</summary>
    static readonly int[] AoStep = MakeAoStep();
    static int[] MakeAoStep()
    {
        var o = new int[6 * 4 * 3]; int[] st = { 1, CS * CS, CS };
        for (int fc = 0; fc < 6; fc++)
        {
            int axn = DX[fc] != 0 ? 0 : DY[fc] != 0 ? 1 : 2, t1 = axn == 0 ? 1 : 0, t2 = axn == 2 ? 1 : 2, n = DX[fc] + DY[fc] * CS * CS + DZ[fc] * CS;
            for (int i = 0; i < 4; i++) { int a = CN[fc][i * 3 + t1] == 1 ? st[t1] : -st[t1], b = CN[fc][i * 3 + t2] == 1 ? st[t2] : -st[t2], k = (fc * 4 + i) * 3; o[k] = n + a; o[k + 1] = n + b; o[k + 2] = n + a + b; }
        }
        return o;
    }
    internal static bool WLGet(long k, out int lv) { if (BlockStates.TryGet(k, out ushort s)) { lv = LevelOf(s); return true; } lv = 0; return false; } // water level (state of a water cell)

    /// <summary>Meshes a chunk (thread-safe for non-core chunks). wait = neighbour chunk keys that were missing (the chunk is re-lit when they appear).</summary>
    public static BuildResult Build(Chunk ch, out List<long> wait)
    {
        tWait = null; var r = BuildImpl(ch); wait = tWait; tWait = null; return r;
    }

    internal static short Q16(double v) => (short)Math.Clamp(Math.Round(v), -32767, 32767);
    /// <summary>Converts the mesher's 10-float vertices (x,y,z,u,v,layer,sky,nx,ny,nz; u and v in 1/16 block (0..16), u also carries 32*(3-ao), layer carries texture | material flags &lt;&lt; 16, see Blocks.Lay) into the packed GPU format.
    /// sky carries the block light too: sky + 100 x level (0..15), packed into the top 4 bits of the sky word.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] internal static unsafe MeshData Pack(ReadOnlySpan<float> v, ReadOnlySpan<uint> ix)
    {
        int nv = v.Length / 10; var vb = System.Buffers.ArrayPool<byte>.Shared.Rent(nv * 16); // (given back once uploaded: MeshData.Done)
        fixed (byte* pb = vb)
            for (int k = 0; k < nv; k++)
            {
                int o = k * 10; short* s = (short*)(pb + k * 16);
                s[0] = Q16(v[o] * 256); s[1] = Q16(v[o + 1] * 256); s[2] = Q16(v[o + 2] * 256); int lf = (int)v[o + 5]; s[3] = (short)(lf & 0xFFFF);
                ushort* u = (ushort*)(pb + k * 16 + 8);
                double sv = v[o + 6]; int blk = Math.Clamp((int)(sv / 100), 0, 15); sv -= blk * 100;
                u[0] = (ushort)(Math.Clamp((int)Math.Round(sv * 120), 0, 4095) | blk << 12); // bits 0..11 sky (x120, + water flags), 12..15 block light
                int ui = (int)v[o + 3], ao = 3 - ((ui >> 5) & 3);
                int fl = (ui >> 7) & 63; // water flow (water faces only; the water pass has no ambient occlusion): replaces the ao bits, 6 bits
                if (((lf >> 16) & Blocks.MatSkin) != 0) u[1] = (ushort)(Math.Clamp((int)Math.Round(v[o + 3]), 0, 255) | Math.Clamp((int)Math.Round(v[o + 4]), 0, 255) << 8); // entity skin: u, v in 1/256 of the layer
                else u[1] = (ushort)((ui & 31) | (((int)v[o + 4] & 31) << 5) | (fl != 0 ? fl << 10 : ao << 10)); // bits: u (5, 1/16 block), v (5), ao (2) or flow (6)
                sbyte* nn = (sbyte*)(pb + k * 16 + 12);
                nn[0] = (sbyte)Math.Round(v[o + 7] * 127); nn[1] = (sbyte)Math.Round(v[o + 8] * 127); nn[2] = (sbyte)Math.Round(v[o + 9] * 127); ((byte*)nn)[3] = (byte)(lf >> 16); // 4th byte: material flags (Blocks.Mat*)
            }
        var md = new MeshData { vb = vb, bytes = nv * 16, n = ix.Length, near = ix.Length, nearV = nv };
        if (nv < 65536) { md.i16 = System.Buffers.ArrayPool<ushort>.Shared.Rent(ix.Length); for (int i = 0; i < ix.Length; i++) md.i16[i] = (ushort)ix[i]; }
        else { md.i32 = System.Buffers.ArrayPool<uint>.Shared.Rent(ix.Length); ix.CopyTo(md.i32); }
        return md;
    }
    internal static bool Sup(int b) => OPQ[b] != 0 || TGR[b] == 1;
    // which block-local axis the texture u / v of each face follows (and whether it runs backwards), derived from CN / CU / CV, so a box face
    // shows the same part of the texture as that region of a full cube face
    /// <summary>Which way the faces across each of a block's three axes look: at right angles to the other two axes. Near a corner of the cube the planet is made of the axes themselves stand up to 120 degrees
    /// apart, and by them faces turned towards the camera were taken for turned away: holes in the ground.</summary>
    /// <param name="c0">the chunk's middle; ex, ey, ez: two blocks along each axis there</param>
    internal static (V3 cen, V3[] ax, double[] half, double ang) Facing(V3 c0, V3 ex, V3 ey, V3 ez)
    {
        V3 N(V3 a, V3 b, V3 along) { V3 n = M.Nrm(M.Cross(a, b)); return M.Dot(n, along) < 0 ? -n : n; } V3 x = N(ey, ez, ex), y = N(ez, ex, ey), z = N(ex, ey, ez); return (c0, new[] { x, y, z }, new[] { M.Dot(ex, x) * 8 + .1, M.Dot(ey, y) * 8 + .1, M.Dot(ez, z) * 8 + .1 }, 32 * Math.Max(ex.Len, ez.Len) * .5 / Math.Max(1, c0.Len) * 1.5 + .002);
    }
    static readonly int[] SnowFaces = { 2, 0, 1, 4, 5 };
    static readonly int[] UAX = new int[6], VAX = new int[6]; static readonly bool[] UFL = new bool[6], VFL = new bool[6];
    static Mesher()
    {
        for (int fc = 0; fc < 6; fc++)
            for (int a = 0; a < 3; a++)
            {
                bool su = true, fu = true, sv = true, fv = true;
                for (int i = 0; i < 4; i++)
                {
                    int q = CN[fc][i * 3 + a];
                    su &= q == CU[i]; fu &= q == 1 - CU[i]; sv &= q == CV[i]; fv &= q == 1 - CV[i];
                }
                if (su || fu) { UAX[fc] = a; UFL[fc] = fu; }
                if (sv || fv) { VAX[fc] = a; VFL[fc] = fv; }
            }
    }
    /// <summary>Corners of one face of a box (block-local, 0..1) and their texture coordinates.</summary>
    static void BoxFace(BlockBox bx, int fc, double[][] q, float[] uv)
    {
        var c = CN[fc];
        for (int i = 0; i < 4; i++)
        {
            q[i][0] = c[i * 3] != 0 ? bx.X1 : bx.X0; q[i][1] = c[i * 3 + 1] != 0 ? bx.Y1 : bx.Y0; q[i][2] = c[i * 3 + 2] != 0 ? bx.Z1 : bx.Z0;
            double u = q[i][UAX[fc]], v = q[i][VAX[fc]]; uv[i * 2] = (float)(UFL[fc] ? 1 - u : u); uv[i * 2 + 1] = (float)(VFL[fc] ? 1 - v : v);
        }
    }
    /// <summary>False for box faces of zero area; edge = the face lies on the block boundary (an opaque neighbour hides it).</summary>
    /// <summary>The block light window round a chunk being meshed (its cells by index, -1 past its sides) as the shared flood sees it.</summary>
    readonly struct LightWindow : ILightCells<int>
    {
        readonly byte[] bl, bo; readonly int W, H;
        public LightWindow(byte[] bl, byte[] bo, int w, int h) { this.bl = bl; this.bo = bo; W = w; H = h; }
        public bool Ok(in int i) => i >= 0;
        public int Next(in int i, int face)
        {
            int gx = i % W, gz = (i / W) % W, gy = i / (W * W);
            return face switch { 0 => gx < W - 1 ? i + 1 : -1, 1 => gx > 0 ? i - 1 : -1, 2 => gy < H - 1 ? i + W * W : -1, 3 => gy > 0 ? i - W * W : -1, 4 => gz < W - 1 ? i + W : -1, _ => gz > 0 ? i - W : -1 };
        }
        public bool Pass(in int i) => bo[i] == 0;
        public int Get(in int i) => bl[i];
        public void Set(in int i, int level) => bl[i] = (byte)level;
    }
    static bool BoxFaceInfo(BlockBox bx, int fc, out bool edge)
    {
        int ax = DX[fc] != 0 ? 0 : DY[fc] != 0 ? 1 : 2; int sg = DX[fc] + DY[fc] + DZ[fc];
        float lo = ax == 0 ? bx.X0 : ax == 1 ? bx.Y0 : bx.Z0, hi = ax == 0 ? bx.X1 : ax == 1 ? bx.Y1 : bx.Z1;
        edge = sg > 0 ? hi >= 1 : lo <= 0;
        bool areaX = bx.X1 > bx.X0, areaY = bx.Y1 > bx.Y0, areaZ = bx.Z1 > bx.Z0;
        return ax == 0 ? areaY && areaZ : ax == 1 ? areaX && areaZ : areaX && areaY;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] internal static BuildResult BuildImpl(Chunk ch)
    {
        if (ch.core) return BuildCore(ch);
        pVs ??= new(1 << 16); pWv ??= new(1 << 12); pGv ??= new(1 << 12); pIx ??= new(1 << 16); pWi ??= new(1 << 12); pGi ??= new(1 << 12); if (pGx == null) { pGx = new List<uint>[18]; for (int g = 0; g < 18; g++) pGx[g] = new(1 << 14); } /* (12..17: see-through faces by direction) */ pPl ??= new(1 << 14);
        bool aoOn = SET.ao > .5;
        Band B = bands[ch.band]; double R0 = B.inner + ch.cy * CS; int f = ch.face; V3 n = N[f], u = U[f], v = V[f];
        bool ed; lock (EditLock) ed = ecount.ContainsKey(ch.key);
        if (!ed && R0 > R + HMAX + 1) return null;
        Ensure(ch);
        if (ch.emp && !ed) return null;
        ushort[] d = ch.d; int nFaces = 0, nDark = 0, nPlant = 0; /* (counted here, added to the shared counts once: bumped face by face by all the workers they waited for each other) */ long tB = System.Diagnostics.Stopwatch.GetTimestamp(), tL = 0, tX = 0, tP = 0; // phase times for --genprofile (Prof)
        var tu = sTu ??= new double[CS + 1]; var tv = sTv ??= new double[CS + 1];
        for (int i = 0; i <= CS; i++) { tu[i] = Math.Tan(-PI / 4 + (ch.cz * CS + i) * B.d); tv[i] = Math.Tan(-PI / 4 + (ch.cx * CS + i) * B.d); }
        // the grid directions of the 33 x 33 integer corners (most vertices sit on them): the same arithmetic as below, done once per corner
        var LX = sLX ??= new double[(CS + 1) * (CS + 1)]; var LY2 = sLY ??= new double[LX.Length]; var LZ = sLZ ??= new double[LX.Length]; var LL = sLL ??= new double[LX.Length];
        for (int zi = 0; zi <= CS; zi++) for (int xi = 0; xi <= CS; xi++)
            {
                double a = tu[zi], b = tv[xi], X = n.X + u.X * a + v.X * b, Y = n.Y + u.Y * a + v.Y * b, Z = n.Z + u.Z * a + v.Z * b; int k = zi * (CS + 1) + xi;
                LX[k] = X; LY2[k] = Y; LZ[k] = Z; LL[k] = Math.Sqrt(X * X + Y * Y + Z * Z);
            }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] V3 Pt(double x, double y, double z)
        {
            int xi = (int)x, zi = (int)z;
            if (xi == x && zi == z && x >= 0 && x <= CS && z >= 0 && z <= CS) { int k = zi * (CS + 1) + xi; double sk = (R0 + y) / LL[k]; return new V3(LX[k] * sk, LY2[k] * sk, LZ[k] * sk); }
            double a = (z == Math.Floor(z) && z >= 0 && z <= CS) ? tu[(int)z] : Math.Tan(-PI / 4 + (ch.cz * CS + z) * B.d);
            double b = (x == Math.Floor(x) && x >= 0 && x <= CS) ? tv[(int)x] : Math.Tan(-PI / 4 + (ch.cx * CS + x) * B.d);
            double X = n.X + u.X * a + v.X * b, Y = n.Y + u.Y * a + v.Y * b, Z = n.Z + u.Z * a + v.Z * b;
            double s = (R0 + y) / Math.Sqrt(X * X + Y * Y + Z * Z);
            return new V3(X * s, Y * s, Z * s);
        }
        // ---- skylight: open columns are level 15, light spreads into covered cells losing 2 per block and cannot pass solid blocks (sealed rooms stay dark)
        // reads real block data from neighbouring chunks (ensuring them when needed) and across cube-face seams via Blk(); chunks waiting on a missing neighbour are re-lit when it appears
        Col cols = ColsOf(B, f, ch.cx, ch.cz);
        byte[] LT = null; const int LM = 8, LY = 8; int LW = CS + 2 * LM, LH = CS + 8 + LY;
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] void LightInit()
        {
            int N3 = LW * LW * LH;
            if (sOp == null || sOp.Length < N3) { sOp = new byte[N3]; sLt = new byte[N3]; sQ = new int[N3]; } else Array.Clear(sLt, 0, N3);
            var op = sOp; var lt = sLt; var q = sQ; int qh = 0, qt = 0;
            var lowLit = sLow ??= new int[LW * LW];
            var n27 = new Chunk[27]; var n27s = new bool[27];
            LT = lt; tWait = new List<long>();
            if (R0 + CS + 8 < R + cols.lo - 8)
            { // deep under the generated surface: dark, unless something above was dug (edited or saved chunks between here and the surface)
                bool dug = false; int cyTop = Math.Min(B.rows / CS - 1, (int)((R + cols.hi - B.inner) / CS) + 1);
                lock (EditLock)
                    for (int cy2 = ch.cy + 1; cy2 <= cyTop && !dug; cy2++) for (int dz = -1; dz <= 1 && !dug; dz++) for (int dx = -1; dx <= 1; dx++)
                                if (ecount.ContainsKey(ck(ch.band, f, ch.cx + dx, cy2, ch.cz + dz))) { dug = true; break; }
                if (!dug) return;
            }
            if (R0 - LY > R + cols.hi + 20) { Array.Fill(lt, (byte)15); return; }
            var nch = new Dictionary<long, Chunk>(); var hc = new Dictionary<long, Col>(); int bw = B.cols, nrow = B.rows / CS;
            double HAt(int gx, int gz)
            {
                if (gx >= 0 && gx < CS && gz >= 0 && gz < CS) return cols.h[gx + CS * gz];
                int bx = ch.cx * CS + gx, bz = ch.cz * CS + gz, ff = f;
                if (bx < 0 || bz < 0 || bx >= bw || bz >= bw)
                {
                    if (!Wrap(B, f, bx, bz)) return cols.h[Math.Min(CS - 1, Math.Max(0, gx)) + CS * Math.Min(CS - 1, Math.Max(0, gz))];
                    ff = WF; bx = WX; bz = WZ;
                }
                long key = ((long)ff * 1048576 + (bx >> 5)) * 1048576 + (bz >> 5);
                if (!hc.TryGetValue(key, out var c)) { c = ColsOf(B, ff, bx >> 5, bz >> 5); hc[key] = c; }
                return c.h[(bx & 31) + 32 * (bz & 31)];
            }
            bool tpB = ch.band < BC - 1 && (ch.cy + 1) * CS >= B.rows;
            double HUp(int gx, int gz)
            {
                int bx = ch.cx * CS + gx, bz = ch.cz * CS + gz;
                if (bx < 0 || bz < 0 || bx >= bw || bz >= bw) return 1e9;
                double m = 1e9; Band B2 = bands[ch.band + 1];
                for (int a = 0; a < 2; a++) for (int c = 0; c < 2; c++)
                    {
                        int X = bx * 2 + a, Z = bz * 2 + c; Col cc = ColsOf(B2, f, X >> 5, Z >> 5); double h = cc.h[(X & 31) + 32 * (Z & 31)]; if (h < m) m = h;
                    }
                return m;
            }
            Chunk Nc(long key)
            {
                if (!nch.TryGetValue(key, out var nc))
                {
                    chunkMap.TryGetValue(key, out nc);
                    if (nc != null) { if (nc.d == null) Ensure(nc); } else tWait.Add(key);
                    nch[key] = nc;
                }
                return nc;
            }
            // fast path (most chunks): away from cube-face edges and band borders, with all 26 neighbours generated, the opacity box is copied
            // row by row from the 27 chunks (the same values the per-cell code below reads, without its per-cell checks)
            bool fast = ch.cx > 0 && ch.cz > 0 && ch.cx < B.fc - 1 && ch.cz < B.fc - 1 && ch.cy > 0 && ch.cy + 1 < nrow;
            var fc27 = new ushort[27][];
            if (fast)
                for (int k = 0; k < 27 && fast; k++)
                {
                    int ox = k % 3 - 1, oz = (k / 3) % 3 - 1, oy = k / 9 - 1;
                    if (ox == 0 && oy == 0 && oz == 0) { fc27[k] = d; continue; }
                    chunkMap.TryGetValue(ck(ch.band, f, ch.cx + ox, ch.cy + oy, ch.cz + oz), out var nc);
                    if (nc == null) { fast = false; break; }
                    if (nc.d == null) Ensure(nc);
                    fc27[k] = nc.d; if (fc27[k] == null) fast = false;
                }
            if (fast)
            {
                for (int gy = -LY; gy < CS + 8; gy++)
                {
                    int oy = gy < 0 ? 0 : gy >= CS ? 2 : 1, ly = gy < 0 ? gy + CS : gy >= CS ? gy - CS : gy, gi = gy + LY;
                    for (int gz = -LM; gz < CS + LM; gz++)
                    {
                        int oz = gz < 0 ? 0 : gz >= CS ? 2 : 1, lz = gz & 31, row = (gi * LW + gz + LM) * LW + LM;
                        var c0 = fc27[(oy * 3 + oz) * 3]; var c1 = fc27[(oy * 3 + oz) * 3 + 1]; var c2 = fc27[(oy * 3 + oz) * 3 + 2]; int b0 = 32 * (lz + 32 * ly);
                        for (int gx = -LM; gx < 0; gx++) op[row + gx] = OPQ[c0[(gx & 31) + b0]];
                        for (int gx = 0; gx < CS; gx++) op[row + gx] = OPQ[c1[gx + b0]];
                        for (int gx = CS; gx < CS + LM; gx++) op[row + gx] = OPQ[c2[(gx & 31) + b0]];
                    }
                }
            }
            else
            for (int gy = -LY; gy < CS + 8; gy++)
            {
                double rr = R0 + gy + .5; int ky = ch.cy + (gy < 0 ? -1 : gy >= CS ? 1 : 0), ly = gy < 0 ? gy + CS : gy >= CS ? gy - CS : gy, gi = gy + LY;
                for (int gz = -LM; gz < CS + LM; gz++)
                    for (int gx = -LM; gx < CS + LM; gx++)
                    {
                        int o = 0;
                        if (gx >= 0 && gx < CS && gz >= 0 && gz < CS && gy >= 0 && gy < CS) o = OPQ[d[gx + CS * (gz + CS * gy)]];
                        else
                        {
                            int bx = ch.cx * CS + gx, bz = ch.cz * CS + gz; bool known = false;
                            if (bx < 0 || bz < 0 || bx >= bw || bz >= bw || ky < 0 || ky >= nrow)
                            {
                                known = true;
                                // above the band's top row each cell has 2x2 cells of the next band: it only blocks light if all four are opaque
                                if (ky >= nrow && bx >= 0 && bz >= 0 && bx < bw && bz < bw && ch.band < BC - 1)
                                {
                                    int yy = ch.cy * CS + gy - B.rows; Nc(ck(ch.band + 1, f, (bx * 2) >> 5, yy >> 5, (bz * 2) >> 5));
                                    o = 1;
                                    for (int a2 = 0; a2 < 2 && o != 0; a2++) for (int c2 = 0; c2 < 2; c2++) if (OPQ[Blk(ch.band + 1, f, bx * 2 + a2, yy, bz * 2 + c2)] == 0) { o = 0; break; }
                                }
                                else if (Norm(ch.band, f, bx, ch.cy * CS + gy, bz))
                                {
                                    long kk = ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5); int nx = NX, ny = NY, nz = NZ;
                                    Chunk nc = Nc(kk);
                                    o = nc != null && nc.d != null ? OPQ[nc.d[(nx & 31) + 32 * ((nz & 31) + 32 * (ny & 31))]] : OPQ[Blk(ch.band, f, bx, ch.cy * CS + gy, bz)];
                                }
                                else o = OPQ[NCV];
                            }
                            else
                            {
                                int ci = (((gy < 0 ? 0 : gy >= CS ? 2 : 1) * 3) + (gz < 0 ? 0 : gz >= CS ? 2 : 1)) * 3 + (gx < 0 ? 0 : gx >= CS ? 2 : 1); Chunk nc;
                                if (n27s[ci]) nc = n27[ci]; else { nc = Nc(ck(ch.band, f, bx >> 5, ky, bz >> 5)); n27[ci] = nc; n27s[ci] = true; }
                                if (nc != null && nc.d != null) { o = OPQ[nc.d[(bx & 31) + 32 * ((bz & 31) + 32 * ly)]]; known = true; }
                            }
                            if (!known) o = rr < R + HAt(gx, gz) ? 1 : 0;
                        }
                        op[(gi * LW + gz + LM) * LW + gx + LM] = (byte)o;
                    }
            }
            for (int gz = -LM; gz < CS + LM; gz++)
                for (int gx = -LM; gx < CS + LM; gx++)
                {
                    int cI = (gz + LM) * LW + gx + LM; lowLit[cI] = LH; // lowest sky-lit cell of the column (LH: none)
                    if (op[((LH - 1) * LW + gz + LM) * LW + gx + LM] != 0) continue;
                    double top = Math.Min(HAt(gx, gz), tpB ? HUp(gx, gz) : 1e9);
                    if (!(R0 + CS + 7.5 > R + top) && !OpenAbove(gx, gz, top)) continue;
                    for (int gi = LH - 1; gi >= 0; gi--)
                    {
                        int i = (gi * LW + gz + LM) * LW + gx + LM;
                        if (op[i] != 0) break;
                        lt[i] = 15; lowLit[cI] = gi;
                    }
                }
            // only sky-lit cells next to a cell that is not (beside them, the cells above / below are lit or opaque) can pass light on: seed just
            // those (in open air nearly every cell of the box was queued and checked its six neighbours for nothing); the result is the same
            for (int cz2 = 0; cz2 < LW; cz2++)
                for (int cx2 = 0; cx2 < LW; cx2++)
                {
                    int cI = cz2 * LW + cx2, lo = lowLit[cI]; if (lo >= LH) continue;
                    int lW = cx2 > 0 ? lowLit[cI - 1] : 0, lE = cx2 < LW - 1 ? lowLit[cI + 1] : 0, lN = cz2 > 0 ? lowLit[cI - LW] : 0, lS = cz2 < LW - 1 ? lowLit[cI + LW] : 0;
                    int need = Math.Max(Math.Max(lW, lE), Math.Max(lN, lS)); // neighbours are sky-lit from 'their low' up: below that they are not
                    for (int gi = lo; gi < LH && gi < need; gi++) q[qt++] = gi * LW * LW + cI;
                }
            int SY = LW * LW;
            // the box's top lies below the generated surface but its top cell is open (a pit or shaft dug down, a cave opening): the column is
            // sky-lit if the real blocks above (edits, loaded / saved chunks, else generated) are all see-through up to that surface
            bool OpenAbove(int gx, int gz, double top)
            {
                int bx = ch.cx * CS + gx, bz = ch.cz * CS + gz;
                for (int gy = CS + 8; gy < CS + 8 + 400; gy++)
                {
                    if (R0 + gy > R + top + 1) return true;
                    if (OPQ[Blk(ch.band, f, bx, ch.cy * CS + gy, bz)] != 0) return false;
                }
                return false;
            }
            void Tn(int j, int val) { if (op[j] == 0 && lt[j] < val) { lt[j] = (byte)val; q[qt++] = j; } }
            while (qh < qt)
            {
                int i = q[qh++], val = lt[i] - 2; if (val <= 0) continue;
                int gx = i % LW, gz = (i / LW) % LW, gi = i / SY;
                if (gx > 0) Tn(i - 1, val); if (gx < LW - 1) Tn(i + 1, val);
                if (gz > 0) Tn(i - LW, val); if (gz < LW - 1) Tn(i + LW, val);
                if (gi > 0) Tn(i - SY, val); if (gi < LH - 1) Tn(i + SY, val);
            }
        }
        // ---- block light: lit lamps (BlockLights) and blocks with a "light_level" (Sea Lantern, Ceiling / Street Light, lava, magma) in this
        // chunk or its neighbours: level L at the light, one less per block through non-opaque cells, out to 15 blocks (its own margin BM, the
        // sky light's is 8); built only when a lamp is within reach or a neighbour chunk holds a light block (Chunk.HasLight, cached)
        byte[] BL = null; bool blDone = false; const int BM = 15; int BW = CS + 2 * BM, BH = CS + 2 * BM;
        void BlInit()
        {
            blDone = true; if (ch.core) return;
            int x0b = ch.cx * CS - BM, y0b = ch.cy * CS - BM, z0b = ch.cz * CS - BM; var seeds = new List<(int i, int lv)>();
            if (!BlockLights.All.IsEmpty)
                foreach (var l in BlockLights.All.Values)
                {
                    if (l.B != ch.band || l.F != f) continue;
                    int gx = l.X - x0b, gy = l.Y - y0b, gz = l.Z - z0b;
                    if (gx < 0 || gx >= BW || gz < 0 || gz >= BW || gy < 0 || gy >= BH) continue;
                    seeds.Add(((gy * BW + gz) * BW + gx, Math.Min(15, l.Level)));
                }
            // a light gives one level less a block: one farther from the chunk (and the cells round it its faces look at) than its level lights nothing in it.
            // (With lava anywhere in the 27 chunks the box of 62 x 62 x 62 cells was made and flooded, a millisecond a chunk)
            bool Reaches(int lx, int ly, int lz, int lv) => Math.Max(0, Math.Max(-1 - lx, lx - CS)) + Math.Max(0, Math.Max(-1 - ly, ly - CS)) + Math.Max(0, Math.Max(-1 - lz, lz - CS)) < lv;
            seeds.RemoveAll(s => !Reaches(s.i % BW - BM, s.i / (BW * BW) - BM, s.i / BW % BW - BM, s.lv));
            var nb = new ushort[27][];
            for (int i = 0; i < 27; i++)
            {
                int ox = i % 3 - 1, oy = i / 9 - 1, oz = (i / 3) % 3 - 1; chunkMap.TryGetValue(ck(ch.band, f, ch.cx + ox, ch.cy + oy, ch.cz + oz), out var c); if (c == null || (nb[i] = c.d) == null || !c.HasLight()) continue;
                foreach (int k in c.Lights())
                {
                    int lv = LIGHTL[nb[i][k]], lx = ox * CS + (k & 31), lz = oz * CS + (k >> 5 & 31), ly = oy * CS + (k >> 10);
                    if (lv > 0 && Reaches(lx, ly, lz, lv) && lx >= -BM && lx < CS + BM && ly >= -BM && ly < CS + BM && lz >= -BM && lz < CS + BM) seeds.Add((((ly + BM) * BW + lz + BM) * BW + lx + BM, lv));
                }
            }
            if (seeds.Count == 0) return;
            int N3 = BW * BW * BH; var bl = sBl ??= new byte[N3]; var bo = sBo ??= new byte[N3]; Array.Clear(bl); var q = sBq ??= new(); q.Clear();
            for (int gy = 0; gy < BH; gy++) for (int gz = 0; gz < BW; gz++)
                {
                    int ly = gy - BM, lz = gz - BM, cr = (ly < 0 ? 0 : ly >= CS ? 2 : 1) * 9 + (lz < 0 ? 0 : lz >= CS ? 2 : 1) * 3, at = (gy * BW + gz) * BW + BM, from = 32 * ((lz & 31) + 32 * (ly & 31));
                    for (int o = 0; o < 3; o++)
                    {
                        int x0 = o == 0 ? -BM : o == 1 ? 0 : CS, x1 = o == 0 ? 0 : o == 1 ? CS : CS + BM; var cd = nb[cr + o];
                        if (cd == null) { bo.AsSpan(at + x0, x1 - x0).Fill(1); continue; }
                        for (int x = x0; x < x1; x++) bo[at + x] = BlockLight.Pass(cd[from + (x & 31)]) ? (byte)0 : (byte)1; // (the same rule as vessels')
                    }
                }
            foreach (var (i, lv) in seeds) if (bl[i] < lv) { bl[i] = (byte)lv; q.Enqueue(i); }
            var win = new LightWindow(bl, bo, BW, BH); BlockLight.Spread(ref win, q); // (the same flood as vessels')
            BL = bl;
        }
        int BlAt(int nx, int ny, int nz)
        {
            if (!blDone) BlInit(); if (BL == null) return 0;
            if (ny < -BM || ny >= CS + BM || nx < -BM || nx >= CS + BM || nz < -BM || nz >= CS + BM) return 0;
            return BL[((ny + BM) * BW + nz + BM) * BW + nx + BM];
        }
        double LightAt(int nx, int ny, int nz)
        {
            if (LT == null) { long tq = System.Diagnostics.Stopwatch.GetTimestamp(); LightInit(); long e = System.Diagnostics.Stopwatch.GetTimestamp() - tq; tL += e; Interlocked.Add(ref Prof[1], e); }
            ny += LY; if (ny < 0) ny = 0;
            if (ny >= LH || nx < -LM || nx >= CS + LM || nz < -LM || nz >= CS + LM) return 1;
            return LT[(ny * LW + nz + LM) * LW + nx + LM] / 15.0;
        }

        bool topB = ch.band < BC - 1 && (ch.cy + 1) * CS >= B.rows;
        V3 org = Pt(0, 0, 0);
        var vs = pVs; var ix = pIx; var wv = pWv; var wi = pWi; var gv = pGv; var gi2 = pGi; vs.Clear(); ix.Clear(); wv.Clear(); wi.Clear(); gv.Clear(); gi2.Clear();
        var gx = pGx; foreach (var g in gx) g.Clear();
        if (pKey == null) { pKey = new List<ulong>[12]; pCell = new List<int>[12]; for (int g = 0; g < 12; g++) { pKey[g] = new(1 << 12); pCell[g] = new(1 << 12); } } var fKey = pKey; var fCell = pCell; for (int g = 0; g < 12; g++) { fKey[g].Clear(); fCell[g].Clear(); }
        var plantIx = pPl; plantIx.Clear(); List<uint> pqTarget = ix; // plants (cross / vine / special models) get their own group
        V3 Pw(double a, double b, double c) { V3 t = Pt(a, b, c); return new V3(t.X - org.X, t.Y - org.Y, t.Z - org.Z); }
        void PQ(ReadOnlySpan<V3> p, bool rev, float lay, double sky, V3 nn)
        {
            uint first = (uint)(vs.Count / 10);
            for (int i = 0; i < 4; i++)
            {
                int uvi = rev ? 3 - i : i;
                vs.Add((float)p[i].X); vs.Add((float)p[i].Y); vs.Add((float)p[i].Z); vs.Add(CU[uvi] * 16); vs.Add(CV[uvi] * 16); vs.Add(lay); vs.Add((float)sky);
                vs.Add((float)nn.X); vs.Add((float)nn.Y); vs.Add((float)nn.Z);
            }
            var T = pqTarget; T.Add(first); T.Add(first + 1); T.Add(first + 2); T.Add(first); T.Add(first + 2); T.Add(first + 3);
        }
        void PQUV(ReadOnlySpan<V3> p, float lay, double sky, V3 nn, float[] uv)
        {
            uint first = (uint)(vs.Count / 10);
            for (int i = 0; i < 4; i++)
            {
                vs.Add((float)p[i].X); vs.Add((float)p[i].Y); vs.Add((float)p[i].Z); vs.Add(MathF.Round(uv[i * 2] * 16)); vs.Add(MathF.Round(uv[i * 2 + 1] * 16)); vs.Add(lay); vs.Add((float)sky);
                vs.Add((float)nn.X); vs.Add((float)nn.Y); vs.Add((float)nn.Z);
            }
            ix.Add(first); ix.Add(first + 1); ix.Add(first + 2); ix.Add(first); ix.Add(first + 2); ix.Add(first + 3);
        }
        void Two(ReadOnlySpan<V3> p, float lay, double sky, V3 nn) { PQ(p, false, lay, sky, nn); PQ(stackalloc V3[] { p[3], p[2], p[1], p[0] }, true, lay, sky, nn); }
        int StAt(int x, int y, int z) => ch.st?[x + CS * (z + CS * y)] ?? 0; // state word of a cell of this chunk
        // blocks of the 1-block border around the chunk, looked up once each (ambient occlusion and face culling ask for them many times)
        var pad = sPad ??= new ushort[(CS + 2) * (CS + 2) * (CS + 2)]; Array.Fill(pad, (ushort)0xFFFF);
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)] int Gb(int x, int y, int z)
        {
            if ((uint)x < CS && (uint)y < CS && (uint)z < CS) return d[x + CS * (z + CS * y)];
            if ((uint)(x + 1) <= CS + 1 && (uint)(y + 1) <= CS + 1 && (uint)(z + 1) <= CS + 1)
            {
                int pi = (x + 1) + (CS + 2) * ((z + 1) + (CS + 2) * (y + 1)); int pv = pad[pi];
                if (pv == 0xFFFF) pad[pi] = (ushort)(pv = Blk(ch.band, f, ch.cx * CS + x, ch.cy * CS + y, ch.cz * CS + z));
                return pv;
            }
            return Blk(ch.band, f, ch.cx * CS + x, ch.cy * CS + y, ch.cz * CS + z);
        }

        // "boxes" models (slabs, stairs, fences, ...): every box face goes through the same curved corner mapping as the cubes;
        // faces on the block boundary are hidden by opaque neighbours, faces inside the block are always drawn
        // snow that lies: its top, and its sides where what is beside it is lower (at the chunk's border always: the next one's depth can change without this one being made again)
        void SnowModel(int id, int x, int y, int z)
        {
            double h = SnowCover.Layers(StAt(x, y, z)) / 8.0; float lay = Lay(id, 2);
            foreach (int fc in SnowFaces)
            {
                int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc]; if (fc == 2 ? h >= 1 && OPQ[Gb(nx, ny, nz)] != 0 : Gb(nx, ny, nz) is var nb && (OPQ[nb] != 0 || nb == id && (uint)nx < CS && (uint)nz < CS && SnowCover.Layers(StAt(nx, ny, nz)) / 8.0 >= h)) continue;
                var c = CN[fc]; Span<V3> p = stackalloc V3[4]; for (int i = 0; i < 4; i++) p[i] = Pw(x + c[i * 3], y + c[i * 3 + 1] * h, z + c[i * 3 + 2]);
                double ax = p[2].X - p[0].X, ay = p[2].Y - p[0].Y, az = p[2].Z - p[0].Z, bx = p[3].X - p[1].X, by = p[3].Y - p[1].Y, bz = p[3].Z - p[1].Z, sky = fc == 2 && h < 1 ? LightAt(x, y, z) + 100 * BlAt(x, y, z) : LightAt(nx, ny, nz) + 100 * BlAt(nx, ny, nz);
                PQ(p, false, lay, sky, M.Nrm(new V3(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx)));
            }
        }
        void BoxModel(int id, int x, int y, int z)
        {
            if (SnowCover.Is(id)) { SnowModel(id, x, y, z); return; }
            var q = new[] { new double[3], new double[3], new double[3], new double[3] }; var uv = new float[8];
            int bst = StAt(x, y, z);
            foreach (var mb in Varies(id, bst) ? Variant(id, bst).Boxes : MBOX[id])
                for (int fc = 0; fc < 6; fc++)
                {
                    if (!BoxFaceInfo(mb.Box, fc, out bool edge)) continue;
                    int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc];
                    if (edge && OPQ[Gb(nx, ny, nz)] != 0) continue;
                    BoxFace(mb.Box, fc, q, uv); var p = new V3[4];
                    for (int i = 0; i < 4; i++) p[i] = Pw(x + q[i][0], y + q[i][1], z + q[i][2]);
                    double sky = (EMI[id] ? 1 : edge ? LightAt(nx, ny, nz) : LightAt(x, y, z)) + 100 * (edge ? BlAt(nx, ny, nz) : BlAt(x, y, z)); // + block light, see Pack
                    double ax = p[2].X - p[0].X, ay = p[2].Y - p[0].Y, az = p[2].Z - p[0].Z, bx = p[3].X - p[1].X, by = p[3].Y - p[1].Y, bz = p[3].Z - p[1].Z;
                    PQUV(p, LayTex(id, mb.Faces[fc]), sky, M.Nrm(new V3(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx)), uv);
                }
        }
        // plants (crossed quads), vines (thin planes on supporting sides) and cocoa pods (small boxes)
        void Special(int id, int x, int y, int z)
        {
            double sky = LightAt(x, y, z) + 100 * BlAt(x, y, z); V3 up = M.Nrm(Pt(x + .5, y + .5, z + .5));
            // plants with state (crop stages): the texture of their current state, not the base one
            int pst = StAt(x, y, z), po = ORIENT[id] ? BlockOrient.Of(pst) : 0;
            float lay = HASVAR[id] ? LayTex(id, Variant(id, pst & ~BlockOrient.Mask).Faces[2]) : Lay(id);
            if (MODEL[id] == ModelFlames)
            {   // fire: its sheets on the sides it clings to
                Flames.Sheets(Flames.Sides(k => k switch { 0 => Gb(x, y - 1, z), 1 => Gb(x + 1, y, z), 2 => Gb(x - 1, y, z), 3 => Gb(x, y, z + 1), 4 => Gb(x, y, z - 1), _ => Gb(x, y + 1, z) }), (a, b, c, e) => Two(stackalloc V3[] { Pw(x + a.X, y + a.Y, z + a.Z), Pw(x + e.X, y + e.Y, z + e.Z), Pw(x + c.X, y + c.Y, z + c.Z), Pw(x + b.X, y + b.Y, z + b.Z) }, lay, sky, up)); return;
            }
            if (ATT[id] == 1) // vine
            {
                bool any = false;
                foreach (int fc in new[] { 0, 1, 4, 5 })
                {
                    bool ok = false;
                    for (int k = 0; k < 8; k++) { if (k != 0 && Gb(x, y + k, z) != id) break; if (Sup(Gb(x + DX[fc], y + k, z + DZ[fc]))) { ok = true; break; } }
                    if (ok)
                    {
                        any = true; var c = CN[fc]; var p = new V3[4];
                        for (int i = 0; i < 4; i++) p[i] = Pw(x + c[i * 3] - DX[fc] * .06, y + c[i * 3 + 1], z + c[i * 3 + 2] - DZ[fc] * .06);
                        Two(p, lay, sky, up);
                    }
                }
                if (Sup(Gb(x, y + 1, z)))
                {
                    any = true; var c = CN[2]; var p = new V3[4];
                    for (int i = 0; i < 4; i++) p[i] = Pw(x + c[i * 3], y + c[i * 3 + 1] - .06, z + c[i * 3 + 2]);
                    Two(p, lay, sky, up);
                }
                if (!any)
                {
                    var c = CN[0]; var p = new V3[4];
                    for (int i = 0; i < 4; i++) p[i] = Pw(x + c[i * 3] - .06, y + c[i * 3 + 1], z + c[i * 3 + 2]);
                    Two(p, lay, sky, up);
                }
            }
            else if (ATT[id] == 2) // pod (cocoa)
            {
                double sx = 0, sz = 0;
                foreach (int fc in new[] { 0, 1, 4, 5 }) if (LOGID[Gb(x + DX[fc], y, z + DZ[fc])]) { sx = DX[fc] * .25; sz = DZ[fc] * .25; break; }
                double x0 = .25 + sx, x1 = .75 + sx, z0 = .25 + sz, z1 = .75 + sz, y0 = .3, y1 = .85;
                for (int fc = 0; fc < 6; fc++)
                {
                    var c = CN[fc]; var p = new V3[4];
                    for (int i = 0; i < 4; i++) p[i] = Pw(x + (c[i * 3] != 0 ? x1 : x0), y + (c[i * 3 + 1] != 0 ? y1 : y0), z + (c[i * 3 + 2] != 0 ? z1 : z0));
                    double ax = p[2].X - p[0].X, ay = p[2].Y - p[0].Y, az = p[2].Z - p[0].Z, bx = p[3].X - p[1].X, by = p[3].Y - p[1].Y, bz = p[3].Z - p[1].Z;
                    PQ(p, false, lay, sky, M.Nrm(new V3(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx)));
                }
            }
            else
            {
                double jit = JIT[id] ? .3 : 0, X = (HH(f, ch.cx * CS + x, ch.cz * CS + z, 77) - .5) * jit, Z = (HH(f, ch.cx * CS + x, ch.cz * CS + z, 78) - .5) * jit, lo = .1, hi = .9;
                if (po != 0)
                {   // turned any way up (a crop on farmland on a wall): the same quads turned about the cell's centre, lit along its own up
                    V3 Tp(double a, double b, double c) { var t = BlockOrient.TurnPoint(po, a, b, c); return Pw(x + t.X, y + t.Y, z + t.Z); }
                    var (ux, uy, uz) = BlockOrient.Dir[po]; V3 tu = M.Nrm(Pw(x + .5 + ux, y + .5 + uy, z + .5 + uz) - Pw(x + .5, y + .5, z + .5));
                    Two(stackalloc V3[] { Tp(lo + X, 0, lo + Z), Tp(hi + X, 0, hi + Z), Tp(hi + X, 1, hi + Z), Tp(lo + X, 1, lo + Z) }, lay, sky, tu);
                    Two(stackalloc V3[] { Tp(lo + X, 0, hi + Z), Tp(hi + X, 0, lo + Z), Tp(hi + X, 1, lo + Z), Tp(lo + X, 1, hi + Z) }, lay, sky, tu);
                    return;
                }
                Two(stackalloc V3[] { Pw(x + lo + X, y, z + lo + Z), Pw(x + hi + X, y, z + hi + Z), Pw(x + hi + X, y + 1, z + hi + Z), Pw(x + lo + X, y + 1, z + lo + Z) }, lay, sky, up);
                Two(stackalloc V3[] { Pw(x + lo + X, y, z + hi + Z), Pw(x + hi + X, y, z + lo + Z), Pw(x + hi + X, y + 1, z + lo + Z), Pw(x + lo + X, y + 1, z + hi + Z) }, lay, sky, up);
            }
        }
        // water surface openness (used to fade waves in small ponds): ocean-like if most of the surrounding surface is water
        var oc = new Dictionary<int, int>(); var deeps = new Dictionary<int, int>();
        int Opn(int vx, int vy, int vz)
        {
            int k = ((vx + 16) * 128 + vz + 16) * 64 + vy;
            if (oc.TryGetValue(k, out int vv)) return vv;
            // waves move only surface vertices: pin every corner that touches something other than open water (a block, ice, a capped or
            // higher water column, air on the surface row), otherwise the moving surface pulls away from the faces next to it and leaves gaps
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    int cx = vx - 1 + a, cz = vz - 1 + b, w = Gb(cx, vy - 1, cz), u = Gb(cx, vy, cz);
                    if (!Wet(w) || Wet(u) || OPQ[u] != 0 || TGR[u] >= 2) { oc[k] = 0; return 0; }
                }
            int cnt = 0;
            foreach (var pr in OPN_PR) { int dx = pr[0], dz = pr[1], r = pr[2]; if (Gb(vx + dx * r - (dx < 0 ? 1 : 0), vy - 1, vz + dz * r - (dz < 0 ? 1 : 0)) == Water) cnt++; }
            vv = (int)M.JsRound(8 * M.Sm(.7, 1, cnt / 12.0));
            oc[k] = vv; return vv;
        }
        // how deep the water is under a corner of its surface (m, 15 at most; the shallowest of the four cells round it): the waves there are no higher than it lets them be (wave.glsl, shoal)
        int Deep(int vx, int vy, int vz)
        {
            int k = ((vx + 16) * 128 + vz + 16) * 64 + vy; if (deeps.TryGetValue(k, out int v)) return v; v = 15;
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) { int n = 0; while (n < v && Wet(Gb(vx - 1 + a, vy - 1 - n, vz - 1 + b))) n++; v = n; }
            deeps[k] = v; return v;
        }
        // flow drawn on a water face (WaterFlow snapshot): top faces get the direction (8 steps, measured in the shader's tangent frame
        // t1 = normalize(cross(up, (.31, .83, .47))), t2 = cross(up, t1)) and strength; side faces get the falling strength
        int FlowBits(int x, int y, int z, int fc)
        {
            if (!Norm(ch.band, f, ch.cx * CS + x, ch.cy * CS + y, ch.cz * CS + z)) return 0;
            int code = WaterFlow.CodeAt(ek()); if (code == 0) return 0;
            if (DY[fc] == 0) { int fs = (code >> 6) & 7; return fs == 0 ? 0 : fs << 3; }
            if (fc != 2) return 0;
            int s = (code >> 3) & 7; if (s == 0) return 0;
            double ang = (code & 7) * Math.PI / 4, gx = Math.Cos(ang), gz = Math.Sin(ang);
            V3 c0 = Pt(x + .5, y + 1, z + .5), ex = Pt(x + 1, y + 1, z + .5) - Pt(x, y + 1, z + .5), ez = Pt(x + .5, y + 1, z + 1) - Pt(x + .5, y + 1, z);
            V3 w = ex * gx + ez * gz, upv = M.Nrm(c0), t1 = M.Nrm(M.Cross(upv, new V3(.31, .83, .47))), t2 = M.Cross(upv, t1);
            int bin = ((int)Math.Round(Math.Atan2(M.Dot(w, t2), M.Dot(w, t1)) / (Math.PI / 4)) + 8) & 7;
            return bin | s << 3;
        }
        // disturbed water cells carry a level 1..8 (their state word); a surface corner's height is the mean of the surface cells round it
        // (WaterSurface: the rules of a liquid's faces, the same on vessels)
        int Wlv(int x, int y, int z) => Norm(ch.band, f, ch.cx * CS + x, ch.cy * CS + y, ch.cz * CS + z) && WLGet(ek(), out int lv) ? lv : 0;
        double Vh(int vx, int vy, int vz)
        {
            if (BlockStates.Count == 0) return WaterSurface.Full;
            var m = new WaterSurface.Mean();
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++)
                {
                    int cx = vx - 1 + a, cz = vz - 1 + b;
                    if (WaterSurface.Surface(Gb(cx, vy - 1, cz), Gb(cx, vy, cz))) m.Add(Wlv(cx, vy - 1, cz));
                }
            return m.Value;
        }
        int[] groups = new int[Groups + 1]; int nearIx = 0, nearV = 0, nBox = 0;
        // the lit faces again with equal ones merged into rectangles, after the mesh in the same buffers (a face that stays alone by its own vertices):
        // where each group starts and ends (the dark, box and plant groups: the mesh's own). Null: nothing to merge
        int[] Merge()
        {
            var at = sAt ??= new int[CS * CS * CS]; int most = Math.Clamp((int)Math.Sqrt(.16 * R), 1, 31), made = 0; var far = new int[Groups * 2]; // (as long as the planet's curve under it stays within 2 cm)
            int cutAt = 0;
            for (int k = 0; k < 12; k++) // (6 to 11: the see-through faces, merged among themselves into group 12: drawn by the shader that throws away see-through pixels)
            {
                int fc = GroupOrder[k % 6], fk = k < 6 ? fc : 6 + fc; var key = fKey[fk]; var cell = fCell[fk]; var src = gx[k < 6 ? fc : 12 + fc]; var c = CN[fc]; if (k < 6) far[k * 2] = ix.Count; else if (k == 6) cutAt = ix.Count;
                int ua = c[0] != c[3] ? 0 : c[1] != c[4] ? 1 : 2, va = c[3] != c[6] ? 0 : c[4] != c[7] ? 1 : 2, su = ua == 0 ? 1 : ua == 1 ? CS * CS : CS, sv = va == 0 ? 1 : va == 1 ? CS * CS : CS; // (its texture's u and v: along which axes)
                static int Along(int cell, int axis) => axis == 0 ? cell & 31 : axis == 1 ? cell >> 10 : cell >> 5 & 31;
                for (int j = 0; j < key.Count; j++) if (key[j] != 0) at[cell[j]] = j + 1;
                for (int j = 0; j < key.Count; j++)
                {
                    int p = cell[j], lu = 1, lv = 1; ulong q = key[j]; if (q != 0 && at[p] != j + 1) continue; // (in one already)
                    if (q != 0)
                    {
                        int mu = Math.Min(most, CS - Along(p, ua)), mv = Math.Min(most, CS - Along(p, va));
                        bool Same(int i) { int f2 = at[i]; return f2 != 0 && key[f2 - 1] == q; }
                        while (lu < mu && Same(p + lu * su)) lu++;
                        for (; lv < mv; lv++) { bool row = true; for (int i = 0; i < lu && row; i++) row = Same(p + lv * sv + i * su); if (!row) break; }
                        for (int b2 = 0; b2 < lv; b2++) for (int a2 = 0; a2 < lu; a2++) at[p + b2 * sv + a2 * su] = 0;
                    }
                    if (lu * lv == 1) { for (int i = 0; i < 6; i++) ix.Add(src[j * 6 + i]); continue; }
                    made++; uint first = (uint)(vs.Count / 10); int like = (int)src[j * 6] * 10, x = p & 31, y = p >> 10, z = p >> 5 & 31, ao = (int)(q >> 56 & 3);
                    float lay = vs[like + 5], sky = vs[like + 6], fx = vs[like + 7], fy = vs[like + 8], fz = vs[like + 9]; Span<V3> pt = stackalloc V3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        int L(int axis) => axis == ua ? lu : axis == va ? lv : 1; V3 t = Pt(x + c[i * 3] * L(0), y + c[i * 3 + 1] * L(1), z + c[i * 3 + 2] * L(2)); pt[i] = new V3(t.X - org.X, t.Y - org.Y, t.Z - org.Z);
                    }
                    // 2 cm larger all round: its long sides don't show a hair of what is behind them where the faces beside it have more corners
                    V3 du = M.Nrm(pt[1] - pt[0]) * .02, dv = M.Nrm(pt[3] - pt[0]) * .02;
                    for (int i = 0; i < 4; i++)
                    {
                        V3 t = pt[i] + du * (CU[i] * 2 - 1) + dv * (CV[i] * 2 - 1); vs.Add((float)t.X); vs.Add((float)t.Y); vs.Add((float)t.Z);
                        vs.Add(CU[i] * lu + 128 * (ao | 4)); vs.Add(CV[i] * lv); vs.Add(lay); vs.Add(sky); vs.Add(fx); vs.Add(fy); vs.Add(fz); // (128 x: Pack's flow bits: the corner shading, and that u and v are whole blocks)
                    }
                    ix.Add(first); ix.Add(first + 1); ix.Add(first + 2); ix.Add(first); ix.Add(first + 2); ix.Add(first + 3);
                }
                if (k < 6) far[k * 2 + 1] = ix.Count;
            }
            for (int k = 6; k < Groups; k++) { far[k * 2] = groups[k]; far[k * 2 + 1] = groups[k + 1]; }
            for (int i = groups[12]; i < groups[12] + nBox; i++) ix.Add(ix[i]); far[24] = cutAt; far[25] = ix.Count; // (group 12 far away: the merged see-through faces and the box models as they are)
            if (made > 0) return far; ix.RemoveRange(nearIx, ix.Count - nearIx); return null;
        }
        var qd = new double[12]; var aoq = new int[4];
        // rows of cells as bits (bit x + 1; the rows just outside from the chunks beside it, nothing known there: 0): opaque ones, water, opaque ones that
        // are no liquid; and of the chunk's own rows those with a block, and plain ones (no plant or box model: drawn even when walled in)
        const int RW = CS + 2; Span<ulong> opaque = stackalloc ulong[RW * RW], water = stackalloc ulong[RW * RW], block = stackalloc ulong[RW * RW]; opaque.Clear(); water.Clear(); block.Clear();
        Span<uint> full = stackalloc uint[CS * CS], plain = stackalloc uint[CS * CS];
        for (int k = 0; k < CS * CS; k++)
        {
            uint bf = 0, bo = 0, bp = 0, bw2 = 0, bb = 0; var row = d.AsSpan(k * CS, CS);
            for (int x = 0; x < CS; x++)
            {
                int id = row[x]; if (id == 0) continue; uint m = 1u << x; bf |= m; if (WAT[id]) { bw2 |= m; continue; }
                if (OPQ[id] != 0) { bo |= m; if (!LIQ[id]) bb |= m; } if (MODEL[id] != ModelBoxes && SPC[id] == 0) bp |= m;
            }
            int r = (k & (CS - 1)) + 1 + RW * ((k >> 5) + 1); full[k] = bf; plain[k] = bp; opaque[r] = (ulong)bo << 1; water[r] = (ulong)bw2 << 1; block[r] = (ulong)bb << 1;
        }
        ushort[] Beside(int dx, int dy, int dz)
        {
            int x = ch.cx + dx, y = ch.cy + dy, z = ch.cz + dz; if (x < 0 || y < 0 || z < 0 || x >= B.fc || z >= B.fc || y >= B.rows / CS) return null;
            return chunkMap.TryGetValue(ck(ch.band, f, x, y, z), out var nc) ? Volatile.Read(ref nc.d) : null;
        }
        for (int s = -1; s <= 1; s += 2)
        {
            int at = s < 0 ? CS - 1 : 0, bit = s < 0 ? 0 : CS + 1; // (the neighbour's layer next to this chunk; a row's bit for it)
            if (Beside(s, 0, 0) is { } nx0) for (int k = 0; k < CS * CS; k++) { int id = nx0[at + CS * k]; if (id == 0) continue; int r = (k & (CS - 1)) + 1 + RW * ((k >> 5) + 1); Bits(id, r, 1UL << bit, opaque, water, block); }
            if (Beside(0, s, 0) is { } ny0) for (int z = 0; z < CS; z++) for (int x = 0; x < CS; x++) { int id = ny0[x + CS * (z + CS * at)]; if (id != 0) Bits(id, z + 1 + RW * (s < 0 ? 0 : CS + 1), 2UL << x, opaque, water, block); }
            if (Beside(0, 0, s) is { } nz0) for (int y = 0; y < CS; y++) for (int x = 0; x < CS; x++) { int id = nz0[x + CS * (at + CS * y)]; if (id != 0) Bits(id, (s < 0 ? 0 : CS + 1) + RW * (y + 1), 2UL << x, opaque, water, block); }
        }
        static void Bits(int id, int r, ulong m, Span<ulong> opaque, Span<ulong> water, Span<ulong> block)
        { if (WAT[id]) water[r] |= m; else if (OPQ[id] != 0) { opaque[r] |= m; if (!LIQ[id]) block[r] |= m; } }
        for (int y = 0; y < CS; y++)
        {
            if (!ed) { if (R0 + y > R + HMAX) break; if (R0 + y + 1 < R - DEP) continue; }
            for (int z = 0; z < CS; z++)
            {
                int rk = z + CS * y; uint look = full[rk]; if (look == 0) continue;
                int r = z + 1 + RW * (y + 1); ulong o0 = opaque[r], k0 = block[r], w0 = water[r];
                // buried: all six neighbours (inside this chunk) opaque -> no face of any kind can show (most cells of a chunk)
                if (y > 0 && y < CS - 1 && z > 0 && z < CS - 1) look &= ~(plain[rk] & (uint)(o0 >> 1) & 0x7FFFFFFEu & (uint)((o0 << 1 & o0 >> 1 & opaque[r - 1] & opaque[r + 1] & opaque[r - RW] & opaque[r + RW]) >> 1));
                // the same at the chunk's border, against the chunks beside it (a liquid there may show a step: not those)
                look &= ~(plain[rk] & (uint)((k0 & k0 << 1 & k0 >> 1 & block[r - 1] & block[r + 1] & block[r - RW] & block[r + RW]) >> 1));
                // water with water over it, water or something solid under it, and on each side a block, or water that is covered too: no face of it shows
                // (WaterSurface.Hidden, Wall). The sea's inside, cell by cell and side by side, was nineteen of every twenty sides looked at
                if (w0 != 0)
                {
                    ulong up = water[r + RW], cov = up | opaque[r + RW], side = k0 | w0 & cov;
                    ulong zm = block[r - 1] | water[r - 1] & (water[r - 1 + RW] | opaque[r - 1 + RW]), zp = block[r + 1] | water[r + 1] & (water[r + 1 + RW] | opaque[r + 1 + RW]);
                    look &= ~(uint)((w0 & up & (water[r - RW] | opaque[r - RW]) & side << 1 & side >> 1 & zm & zp) >> 1);
                }
                for (; look != 0; look &= look - 1)
                {
                    int x = System.Numerics.BitOperations.TrailingZeroCount(look), id = d[x + CS * rk];
                    if (MODEL[id] == ModelBoxes) { long tq = System.Diagnostics.Stopwatch.GetTimestamp(); BoxModel(id, x, y, z); long e = System.Diagnostics.Stopwatch.GetTimestamp() - tq; tX += e; continue; }
                    if (SPC[id] != 0)
                    {
                        { long tq = System.Diagnostics.Stopwatch.GetTimestamp(); int pv0 = plantIx.Count; pqTarget = plantIx; Special(id, x, y, z); pqTarget = ix; nPlant += plantIx.Count - pv0; long e = System.Diagnostics.Stopwatch.GetTimestamp() - tq; tX += e; }
                        if (!UWP[id]) continue;
                        id = Water; // an underwater plant sits inside water: give its cell the water faces too (otherwise it leaves a hole in the surface)
                    }
                    if (ch.solid && x > 0 && x < CS - 1 && y > 0 && y < CS - 1 && z > 0 && z < CS - 1) continue;
                    // (a plant under water: its cell's water, walled in)
                    if (x > 0 && x < CS - 1 && y > 0 && y < CS - 1 && z > 0 && z < CS - 1)
                    {
                        int ci = x + CS * (z + CS * y);
                        if (OPQ[d[ci - 1]] != 0 && OPQ[d[ci + 1]] != 0 && OPQ[d[ci - CS]] != 0 && OPQ[d[ci + CS]] != 0 && OPQ[d[ci - CS * CS]] != 0 && OPQ[d[ci + CS * CS]] != 0) continue;
                    }
                    bool lq = LIQ[id], wt = WAT[id]; // every liquid gets a surface; water (a methane world's seas too) is drawn by the water shader, the others opaque
                    for (int fc = 0; fc < 6; fc++)
                    {
                        int nx = x + DX[fc], ny = y + DY[fc], nz = z + DZ[fc];
                        int nb = Gb(nx, ny, nz);
                        // band seam: the next band has 2x2 cells above one cell of this band; Blk() only sees one of them, so look at all four and keep the face if any is open
                        if (fc == 2 && ny == CS && topB && Cul(nb, lq, id))
                        {
                            bool op = false;
                            for (int a = 0; a < 2 && !op; a++) for (int c2 = 0; c2 < 2; c2++)
                                {
                                    int vv = Blk(ch.band + 1, f, (ch.cx * CS + x) * 2 + a, 0, (ch.cz * CS + z) * 2 + c2);
                                    if (!Cul(vv, lq, id)) { nb = vv; op = true; break; }
                                }
                        }
                        // a liquid's faces by WaterSurface's rules: the step down beside an open surface from a cell reaching its top, its surface
                        // under a cover it doesn't reach, a ledge over a block
                        int ua = lq ? Gb(x, y + 1, z) : 0;
                        bool toTop = !lq || WaterSurface.ToTop(ua, WaterSurface.Covers(ua) && !Wet(ua) && BlockStates.Count > 0 ? Wlv(x, y, z) : 0);
                        bool wallW = lq && WaterSurface.Wall(fc, nb, toTop, DY[fc] == 0 && Wet(nb) ? Gb(nx, y + 1, nz) : 0);
                        if (fc == 2 && ny < CS && SnowCover.Is(nb)) continue; // (snow lies on it; not at the chunk's upper border: the snow over that is another chunk's, and may be gone before this one is drawn again)
                        if (lq ? WaterSurface.Hidden(fc, id, nb, wallW, toTop) : Cul(nb, false, id)) continue;
                        bool isT = TGR[id] >= 2; // glass / ice
                        var A = wt ? wv : isT ? gv : vs; var I = wt ? wi : isT ? gi2 : gx[fc]; // opaque faces: their direction's group
                        uint first = (uint)(A.Count / 10); var c = CN[fc];
                        bool ab = lq && !toTop;
                        bool led = lq && DY[fc] == 0 && WaterSurface.Ledge(fc, wallW, Gb(x, y - 1, z), Gb(nx, y - 1, nz));
                        double ins = lq ? WaterSurface.InsetOf(fc, nb) : 0;
                        for (int i = 0; i < 4; i++)
                        {
                            int c1 = c[i * 3 + 1];
                            double yy = WaterSurface.CornerOf(c1 == 1, toTop, wallW, led) switch
                            {
                                WaterSurface.Corner.Surface => y + Vh(x + c[i * 3], y + 1, z + c[i * 3 + 2]),
                                WaterSurface.Corner.Ledge => y - 1 + Vh(x + c[i * 3], y, z + c[i * 3 + 2]),
                                _ => y + c1
                            };
                            V3 t = ins == 0 ? Pt(x + c[i * 3], yy, z + c[i * 3 + 2]) : Pt(x + c[i * 3] - DX[fc] * ins, yy - DY[fc] * ins, z + c[i * 3 + 2] - DZ[fc] * ins);
                            qd[i * 3] = t.X - org.X; qd[i * 3 + 1] = t.Y - org.Y; qd[i * 3 + 2] = t.Z - org.Z;
                        }
                        // world-space face normal from the quad diagonals (vertices wind counter-clockwise seen from outside)
                        double ax = qd[6] - qd[0], ay = qd[7] - qd[1], az = qd[8] - qd[2], bx = qd[9] - qd[3], by = qd[10] - qd[4], bz = qd[11] - qd[5];
                        double fx = ay * bz - az * by, fy = az * bx - ax * bz, fz = ax * by - ay * bx;
                        double fl2 = Math.Sqrt(fx * fx + fy * fy + fz * fz); double il = 1 / (fl2 != 0 ? fl2 : 1); fx *= il; fy *= il; fz *= il;
                        double sky;
                        if (wt)
                        {
                            if (fc == 2)
                            {
                                int k = 1, gp2 = 0;
                                for (int j = 1; j <= 8; j++) { if (Wet(Gb(x, y - j, z))) { k++; gp2 = 0; } else if (++gp2 > 3) break; }
                                sky = Math.Min(k, 8) / 8.0;
                            }
                            else sky = .5;
                        }
                        else sky = LightAt(nx, ny, nz);
                        if (EMI[id]) sky = 1; // self-lit blocks (lava, magma, sea lanterns)
                        bool dark = A == vs && sky <= 0 && !EMI[id];
                        if (!wt) { int bl = BlAt(nx, ny, nz); sky += 100 * bl; if (bl > 0) dark = false; } // block light (lamps), see Pack
                        if (dark) { I = gx[fc + 6]; nDark++; } // no light at all: deep in a cave
                        bool cut = A == vs && CUTC[id]; if (cut) I = gx[12 + fc]; // (see-through pixels: in group 12 with the box models, never in the solid groups)
                        if (A == vs) nFaces++;
                        int fst = StAt(x, y, z); float lay = Varies(id, fst) ? LayTex(id, Variant(id, fst).Faces[fc]) : Lay(id, fc);
                        int flow = wt && WaterFlow.Any ? FlowBits(x, y, z, fc) : 0;
                        // ambient occlusion: per corner, count the opaque blocks touching it in the layer in front of the face (2 sides + diagonal)
                        bool doAO = aoOn && !wt && !isT && OPQ[id] != 0;
                        if (doAO && x > 1 && x < CS - 2 && y > 1 && y < CS - 2 && z > 1 && z < CS - 2)
                        {
                            int ci = x + CS * rk; var st = AoStep.AsSpan(fc * 12, 12);
                            for (int i = 0; i < 4; i++)
                            {
                                int sA = OPQ[d[ci + st[i * 3]]] != 0 ? 1 : 0, sB = OPQ[d[ci + st[i * 3 + 1]]] != 0 ? 1 : 0, cr = OPQ[d[ci + st[i * 3 + 2]]] != 0 ? 1 : 0;
                                aoq[i] = sA + sB == 2 ? 0 : 3 - (sA + sB + cr);
                            }
                        }
                        else if (doAO)
                        {
                            int axn = DX[fc] != 0 ? 0 : DY[fc] != 0 ? 1 : 2, t1 = axn == 0 ? 1 : 0, t2 = axn == 2 ? 1 : 2;
                            for (int i = 0; i < 4; i++)
                            {
                                int s1 = c[i * 3 + t1] == 1 ? 1 : -1, s2 = c[i * 3 + t2] == 1 ? 1 : -1;
                                int e1x = t1 == 0 ? s1 : 0, e1y = t1 == 1 ? s1 : 0, e1z = t1 == 2 ? s1 : 0, e2x = t2 == 0 ? s2 : 0, e2y = t2 == 1 ? s2 : 0, e2z = t2 == 2 ? s2 : 0;
                                int sA = OPQ[Gb(nx + e1x, ny + e1y, nz + e1z)] != 0 ? 1 : 0, sB = OPQ[Gb(nx + e2x, ny + e2y, nz + e2z)] != 0 ? 1 : 0;
                                int cr = OPQ[Gb(nx + e1x + e2x, ny + e1y + e2y, nz + e1z + e2z)] != 0 ? 1 : 0;
                                aoq[i] = sA + sB == 2 ? 0 : 3 - (sA + sB + cr);
                            }
                        }
                        else { aoq[0] = aoq[1] = aoq[2] = aoq[3] = 3; }
                        // 4 vertices x 10 floats and 6 indices written straight into the lists' storage (46 List.Add calls a face were a good part of meshing)
                        int a0 = A.Count; System.Runtime.InteropServices.CollectionsMarshal.SetCount(A, a0 + 40); var sa = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(A).Slice(a0, 40);
                        for (int i = 0, o = 0; i < 4; i++, o += 10)
                        {
                            sa[o] = (float)qd[i * 3]; sa[o + 1] = (float)qd[i * 3 + 1]; sa[o + 2] = (float)qd[i * 3 + 2]; sa[o + 3] = CU[i] * 16 + 32 * (3 - aoq[i]) + 128 * flow; sa[o + 4] = CV[i] * 16; sa[o + 5] = lay;
                            sa[o + 6] = (float)(sky + (wt && ab && c[i * 3 + 1] == 1 ? 2 + 2 * Opn(x + c[i * 3], y + 1, z + c[i * 3 + 2]) + 100 * Deep(x + c[i * 3], y + 1, z + c[i * 3 + 2]) : 0));
                            sa[o + 7] = (float)fx; sa[o + 8] = (float)fy; sa[o + 9] = (float)fz;
                        }
                        if (A == vs && (!dark || cut))
                        {   // (a liquid's surface and corners shaded unlike each other are never merged)
                            fKey[cut ? 6 + fc : fc].Add(lq || aoq[0] != aoq[1] || aoq[0] != aoq[2] || aoq[0] != aoq[3] ? 0 : 1UL << 63 | (ulong)aoq[0] << 56 | (ulong)(uint)Math.Round(sky * 120) << 32 | (uint)lay); fCell[cut ? 6 + fc : fc].Add(x + CS * rk);
                        }
                        // split the quad along the diagonal that keeps the occlusion gradient smooth
                        int i0 = I.Count; System.Runtime.InteropServices.CollectionsMarshal.SetCount(I, i0 + 6); var si = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(I).Slice(i0, 6);
                        if (aoq[0] + aoq[2] < aoq[1] + aoq[3]) { si[0] = first + 1; si[1] = first + 2; si[2] = first + 3; si[3] = first + 1; si[4] = first + 3; si[5] = first; }
                        else { si[0] = first; si[1] = first + 1; si[2] = first + 2; si[3] = first; si[4] = first + 2; si[5] = first + 3; }
                    }
                }
            }
        }
        // opaque indices: the six direction groups in GroupOrder, then everything else (plants, box models); group starts kept for the renderer
        int nOpq = ix.Count + plantIx.Count; foreach (var g in gx) nOpq += g.Count;
        {
            var all = sAll ??= new(); all.Clear(); all.EnsureCapacity(nOpq);
            for (int k = 0; k < 12; k++) { groups[k] = all.Count; all.AddRange(gx[GroupOrder[k % 6] + (k >= 6 ? 6 : 0)]); }
            groups[12] = all.Count; all.AddRange(ix); nBox = ix.Count; for (int k = 0; k < 6; k++) all.AddRange(gx[12 + GroupOrder[k]]); groups[13] = all.Count; all.AddRange(plantIx); groups[14] = all.Count;
            ix.Clear(); ix.AddRange(all);
        }
        nearIx = ix.Count; nearV = vs.Count / 10; int[] farR = MergeFar ? Merge() : null;
        Interlocked.Add(ref StatAllIdx, nearIx); Interlocked.Add(ref StatFaces, nFaces); Interlocked.Add(ref StatDarkFaces, nDark); Interlocked.Add(ref StatPlantIdx, nPlant); Interlocked.Add(ref Prof[3], tX);
        int nw = wi.Count, goff = wv.Count / 10;
        if (ix.Count == 0 && nw == 0 && gi2.Count == 0) return null;
        var res = new BuildResult { org = org };
        { // which way the faces of its blocks look at its centre (for the renderer's facing test), its half size that way, its angular size
            V3 c0 = Pt(16, 16, 16), ex = Pt(17, 16, 16) - Pt(15, 16, 16), ey = Pt(16, 17, 16) - Pt(16, 15, 16), ez = Pt(16, 16, 17) - Pt(16, 16, 15);
            res.groups = groups; res.far = farR; (res.cen, res.ax, res.half, res.ang) = Facing(c0, ex, ey, ez);
        }
        if (ix.Count > 0) { long tq = System.Diagnostics.Stopwatch.GetTimestamp(); res.o = Pack(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ix)); tP += System.Diagnostics.Stopwatch.GetTimestamp() - tq; Interlocked.Add(ref Prof[4], System.Diagnostics.Stopwatch.GetTimestamp() - tq); }
        if (res.o != null) { res.o.near = nearIx; res.o.nearV = nearV; }
        // ---- the coarse mesh for far away (ChunkMeshes.CoarseDist): 2 x 2 x 2 blocks a cell, 16^3 cells. A cell is solid when any of its blocks
        // is (its top half wins: the topmost solid block gives the look), unless its top half holds liquid and no solid block (shallow water
        // stays water); so coarse terrain covers the real one and a fine chunk next to a coarse one shows no gaps: a face on the chunk border is
        // drawn whenever any of the 4 real blocks beside it is open. Corners sit on the curved grid at even block positions; textures are
        // stretched over the 2 blocks; light from the real light grid, ambient occlusion from coarse neighbours; same index groups as above.
        if (CoarseMeshes && res.o != null)
        {
            vs.Clear(); ix.Clear(); foreach (var g in gx) g.Clear(); plantIx.Clear(); var cutIx = new List<uint>(); // (see-through faces: their own group, 12)
            static bool FS(int id) => id != 0 && !LIQ[id] && TGR[id] < 2 && (OPQ[id] != 0 || LEAFS[id] || (MODEL[id] == ModelBoxes && SPC[id] == 0));
            const int CW = 18; var cc = new ushort[CW * CW * CW]; // coarse cells -1..16 (the ring around the chunk is the neighbours, coarse too)
            for (int Y = -1; Y <= 16; Y++) for (int Z = -1; Z <= 16; Z++) for (int X = -1; X <= 16; X++)
                    {
                        int top = 0, bot = 0; bool topLiq = false, inside = X >= 0 && X < 16 && Y >= 0 && Y < 16 && Z >= 0 && Z < 16;
                        if (!inside && (Math.Abs(X - 7.5) > 8 ? 1 : 0) + (Math.Abs(Y - 7.5) > 8 ? 1 : 0) + (Math.Abs(Z - 7.5) > 8 ? 1 : 0) > 1) continue; // edges / corners of the ring: only AO looks there, rarely
                        for (int dy = 1; dy >= 0; dy--) for (int dz = 0; dz < 2; dz++) for (int dx = 0; dx < 2; dx++)
                                {
                                    // ring cells (only ambient occlusion looks at them): the block layer next to the chunk is enough (cached), not two out
                                    int gx2 = Math.Clamp(X * 2 + dx, -1, CS), gy2 = Math.Clamp(Y * 2 + dy, -1, CS), gz2 = Math.Clamp(Z * 2 + dz, -1, CS);
                                    int id = Gb(gx2, gy2, gz2);
                                    if (FS(id)) { if (dy == 1) { if (top == 0) top = id; } else if (bot == 0) bot = id; }
                                    else if (dy == 1 && LIQ[id]) topLiq = true;
                                }
                        if (inside && (top != 0 || bot != 0) && !SnowCover.Is(top) && !SnowCover.Is(bot)) for (int dz = 0; dz < 2 && !SnowCover.Is(top); dz++) for (int dx = 0; dx < 2; dx++) if (SnowCover.Is(Gb(X * 2 + dx, Y * 2 + 2, Z * 2 + dz))) { top = SnowCover.Layer; break; }
                        cc[(X + 1) + CW * ((Z + 1) + CW * (Y + 1))] = (ushort)(top != 0 ? top : topLiq ? 0 : bot);
                    }
            int Cc(int X, int Y, int Z) => (uint)(X + 1) < CW && (uint)(Y + 1) < CW && (uint)(Z + 1) < CW ? cc[(X + 1) + CW * ((Z + 1) + CW * (Y + 1))] : 0;
            var cq = new double[12];
            for (int Y = 0; Y < 16; Y++)
            {
                if (!ed && (R0 + Y * 2 > R + HMAX || R0 + Y * 2 + 2 < R - DEP)) continue;
                for (int Z = 0; Z < 16; Z++)
                    for (int X = 0; X < 16; X++)
                    {
                        int id = cc[(X + 1) + CW * ((Z + 1) + CW * (Y + 1))]; if (id == 0) continue;
                        if (X > 0 && X < 15 && Y > 0 && Y < 15 && Z > 0 && Z < 15 && Cc(X - 1, Y, Z) != 0 && Cc(X + 1, Y, Z) != 0 && Cc(X, Y - 1, Z) != 0 && Cc(X, Y + 1, Z) != 0 && Cc(X, Y, Z - 1) != 0 && Cc(X, Y, Z + 1) != 0) continue; // buried
                        for (int fc = 0; fc < 6; fc++)
                        {
                            int NX = X + DX[fc], NY = Y + DY[fc], NZ = Z + DZ[fc];
                            bool border = NX < 0 || NX > 15 || NY < 0 || NY > 15 || NZ < 0 || NZ > 15;
                            // the 4 real blocks beside the face: open ones make it visible (always on the chunk border), and they give its light
                            int fx0 = DX[fc] > 0 ? X * 2 + 2 : DX[fc] < 0 ? X * 2 - 1 : X * 2, fy0 = DY[fc] > 0 ? Y * 2 + 2 : DY[fc] < 0 ? Y * 2 - 1 : Y * 2, fz0 = DZ[fc] > 0 ? Z * 2 + 2 : DZ[fc] < 0 ? Z * 2 - 1 : Z * 2;
                            bool anyOpen = false; double sky = 0; int bl = 0;
                            for (int a = 0; a < 2; a++) for (int b2 = 0; b2 < 2; b2++)
                                {
                                    int qx = fx0 + (DX[fc] != 0 ? 0 : a), qy = fy0 + (DY[fc] != 0 ? 0 : (DX[fc] != 0 ? a : b2)), qz = fz0 + (DZ[fc] != 0 ? 0 : b2);
                                    { int beside = Gb(qx, qy, qz); if (!FS(beside) || SnowCover.Is(beside)) anyOpen = true; } // (snow in the chunk beside it: gone without this one being drawn again)
                                    sky = Math.Max(sky, LightAt(qx, qy, qz)); bl = Math.Max(bl, BlAt(qx, qy, qz));
                                }
                            if (border ? !anyOpen : Cc(NX, NY, NZ) != 0) continue;
                            var c = CN[fc];
                            for (int i = 0; i < 4; i++) { V3 t = Pt(X * 2 + 2 * c[i * 3], Y * 2 + 2 * c[i * 3 + 1], Z * 2 + 2 * c[i * 3 + 2]); cq[i * 3] = t.X - org.X; cq[i * 3 + 1] = t.Y - org.Y; cq[i * 3 + 2] = t.Z - org.Z; }
                            double ax = cq[6] - cq[0], ay = cq[7] - cq[1], az = cq[8] - cq[2], bx = cq[9] - cq[3], by = cq[10] - cq[4], bz = cq[11] - cq[5];
                            double nfx = ay * bz - az * by, nfy = az * bx - ax * bz, nfz = ax * by - ay * bx, nl = Math.Sqrt(nfx * nfx + nfy * nfy + nfz * nfz); nl = 1 / (nl != 0 ? nl : 1); nfx *= nl; nfy *= nl; nfz *= nl;
                            if (EMI[id]) sky = 1;
                            bool dark = sky <= 0 && bl == 0 && !EMI[id];
                            float lay = Lay(id, fc);
                            if (aoOn && OPQ[id] != 0)
                            {
                                int axn = DX[fc] != 0 ? 0 : DY[fc] != 0 ? 1 : 2, t1 = axn == 0 ? 1 : 0, t2 = axn == 2 ? 1 : 2;
                                for (int i = 0; i < 4; i++)
                                {
                                    int s1 = c[i * 3 + t1] == 1 ? 1 : -1, s2 = c[i * 3 + t2] == 1 ? 1 : -1;
                                    int e1x = t1 == 0 ? s1 : 0, e1y = t1 == 1 ? s1 : 0, e1z = t1 == 2 ? s1 : 0, e2x = t2 == 0 ? s2 : 0, e2y = t2 == 1 ? s2 : 0, e2z = t2 == 2 ? s2 : 0;
                                    int sA = Cc(NX + e1x, NY + e1y, NZ + e1z) != 0 ? 1 : 0, sB = Cc(NX + e2x, NY + e2y, NZ + e2z) != 0 ? 1 : 0, cr = Cc(NX + e1x + e2x, NY + e1y + e2y, NZ + e1z + e2z) != 0 ? 1 : 0;
                                    aoq[i] = sA + sB == 2 ? 0 : 3 - (sA + sB + cr);
                                }
                            }
                            else { aoq[0] = aoq[1] = aoq[2] = aoq[3] = 3; }
                            uint first = (uint)(vs.Count / 10);
                            int a0 = vs.Count; System.Runtime.InteropServices.CollectionsMarshal.SetCount(vs, a0 + 40); var sa = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs).Slice(a0, 40);
                            for (int i = 0, o = 0; i < 4; i++, o += 10)
                            {
                                sa[o] = (float)cq[i * 3]; sa[o + 1] = (float)cq[i * 3 + 1]; sa[o + 2] = (float)cq[i * 3 + 2]; sa[o + 3] = CU[i] * 16 + 32 * (3 - aoq[i]); sa[o + 4] = CV[i] * 16; sa[o + 5] = lay;
                                sa[o + 6] = (float)(sky + 100 * bl); sa[o + 7] = (float)nfx; sa[o + 8] = (float)nfy; sa[o + 9] = (float)nfz;
                            }
                            var I = CUTC[id] ? cutIx : gx[fc + (dark ? 6 : 0)]; int i0 = I.Count; System.Runtime.InteropServices.CollectionsMarshal.SetCount(I, i0 + 6); var si = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(I).Slice(i0, 6);
                            if (aoq[0] + aoq[2] < aoq[1] + aoq[3]) { si[0] = first + 1; si[1] = first + 2; si[2] = first + 3; si[3] = first + 1; si[4] = first + 3; si[5] = first; }
                            else { si[0] = first; si[1] = first + 1; si[2] = first + 2; si[3] = first; si[4] = first + 2; si[5] = first + 3; }
                        }
                    }
            }
            var cgroups = new int[Groups + 1]; var callIx = new List<uint>();
            for (int k = 0; k < 12; k++) { cgroups[k] = callIx.Count; callIx.AddRange(gx[GroupOrder[k % 6] + (k >= 6 ? 6 : 0)]); }
            cgroups[12] = callIx.Count; callIx.AddRange(cutIx); cgroups[13] = cgroups[14] = callIx.Count;
            if (callIx.Count > 0) { res.c = Pack(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(callIx)); res.cgroups = cgroups; Interlocked.Add(ref StatCoarseIdx, callIx.Count); }
        }

        if (nw > 0 || gi2.Count > 0)
        {
            var wvs = new float[wv.Count + gv.Count]; wv.CopyTo(wvs, 0); gv.CopyTo(wvs, wv.Count);
            var wix = new uint[nw + gi2.Count]; wi.CopyTo(wix, 0);
            for (int i = 0; i < gi2.Count; i++) wix[nw + i] = gi2[i] + (uint)goff;
            { long tq = System.Diagnostics.Stopwatch.GetTimestamp(); res.w = Pack(wvs, wix); tP += System.Diagnostics.Stopwatch.GetTimestamp() - tq; Interlocked.Add(ref Prof[4], System.Diagnostics.Stopwatch.GetTimestamp() - tq); } res.nw = nw;
        }
        Interlocked.Add(ref Prof[2], System.Diagnostics.Stopwatch.GetTimestamp() - tB - tL - tX - tP); return res;
    }

    internal static BuildResult BuildCore(Chunk ch)
    {
        CoreEnsure(ch);
        if (ch.empty) return null;
        ushort[] d = ch.d; int a = ch.cc[0] * 32, b = ch.cc[1] * 32, c = ch.cc[2] * 32; var org = new V3(a + 16, b + 16, c + 16);
        var vs = new List<float>(); var ix = new List<uint>(); const float SK = .3f;
        void Quad(double[][] p, float lay, double nx, double ny, double nz, bool rev, float[] uv = null)
        {
            uint f0 = (uint)(vs.Count / 10);
            for (int i = 0; i < 4; i++)
            {
                int uu = rev ? 3 - i : i;
                vs.Add((float)p[i][0]); vs.Add((float)p[i][1]); vs.Add((float)p[i][2]);
                if (uv != null) { vs.Add(MathF.Round(uv[i * 2] * 16)); vs.Add(MathF.Round(uv[i * 2 + 1] * 16)); } else { vs.Add(CU[uu] * 16); vs.Add(CV[uu] * 16); }
                vs.Add(lay); vs.Add(SK);
                vs.Add((float)nx); vs.Add((float)ny); vs.Add((float)nz);
            }
            ix.Add(f0); ix.Add(f0 + 1); ix.Add(f0 + 2); ix.Add(f0); ix.Add(f0 + 2); ix.Add(f0 + 3);
        }
        int Nb(int nx, int ny, int nz)
        {
            if (nx >= 0 && nx < 32 && ny >= 0 && ny < 32 && nz >= 0 && nz < 32) return d[nx + 32 * (nz + 32 * ny)];
            int gi = a + nx, gj = b + ny, gk = c + nz, nb = CoreCell(gi, gj, gk);
            if (nb == 0 && !coreEd.ContainsKey(cEk(gi, gj, gk)) && CoreOpqFar(gi, gj, gk)) nb = Stone;
            return nb;
        }
        var bq = new[] { new double[3], new double[3], new double[3], new double[3] }; var buv = new float[8];
        for (int y = 0; y < 32; y++)
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                {
                    int id = d[x + 32 * (z + 32 * y)];
                    if (id == 0 || id == Water) continue;
                    if (MODEL[id] == ModelBoxes)
                    {
                        int cst = ch.st?[x + 32 * (z + 32 * y)] ?? 0;
                        foreach (var mb in Varies(id, cst) ? Variant(id, cst).Boxes : MBOX[id])
                            for (int fc = 0; fc < 6; fc++)
                            {
                                if (!BoxFaceInfo(mb.Box, fc, out bool edge) || (edge && OPQ[Nb(x + DX[fc], y + DY[fc], z + DZ[fc])] != 0)) continue;
                                BoxFace(mb.Box, fc, bq, buv); var pp = new double[4][];
                                for (int i = 0; i < 4; i++) pp[i] = new[] { x + bq[i][0] - 16, y + bq[i][1] - 16, z + bq[i][2] - 16 };
                                Quad(pp, LayTex(id, mb.Faces[fc]), DX[fc], DY[fc], DZ[fc], false, buv);
                            }
                        continue;
                    }
                    if (SPC[id] != 0)
                    {
                        int X = x - 16, Y = y - 16, Z = z - 16; double lo = .1, hi = .9;
                        void Pl(double[][] qq) { Quad(qq, Lay(id), 0, 1, 0, false); Quad(new[] { qq[3], qq[2], qq[1], qq[0] }, Lay(id), 0, 1, 0, true); }
                        if (MODEL[id] == ModelFlames) { double[] D(V3 q) => new[] { X + q.X, Y + q.Y, Z + q.Z }; Flames.Sheets(Flames.Sides(k => k switch { 0 => Nb(x, y - 1, z), 1 => Nb(x + 1, y, z), 2 => Nb(x - 1, y, z), 3 => Nb(x, y, z + 1), 4 => Nb(x, y, z - 1), _ => Nb(x, y + 1, z) }), (a, b, c, e) => Pl(new[] { D(a), D(e), D(c), D(b) })); continue; }
                        Pl(new[] { new[] { X + lo, (double)Y, Z + lo }, new[] { X + hi, (double)Y, Z + hi }, new[] { X + hi, Y + 1.0, Z + hi }, new[] { X + lo, Y + 1.0, Z + lo } });
                        Pl(new[] { new[] { X + lo, (double)Y, Z + hi }, new[] { X + hi, (double)Y, Z + lo }, new[] { X + hi, Y + 1.0, Z + lo }, new[] { X + lo, Y + 1.0, Z + hi } });
                        continue;
                    }
                    for (int fc = 0; fc < 6; fc++)
                    {
                        int nb = Nb(x + DX[fc], y + DY[fc], z + DZ[fc]);
                        if (OPQ[nb] != 0 || (TGR[id] != 0 && TGR[nb] == TGR[id])) continue;
                        var cn = CN[fc]; var pp = new double[4][];
                        for (int i = 0; i < 4; i++) pp[i] = new double[] { x + cn[i * 3] - 16, y + cn[i * 3 + 1] - 16, z + cn[i * 3 + 2] - 16 };
                        int qst = ch.st?[x + 32 * (z + 32 * y)] ?? 0;
                        Quad(pp, Varies(id, qst) ? LayTex(id, Variant(id, qst).Faces[fc]) : Lay(id, fc), DX[fc], DY[fc], DZ[fc], false);
                    }
                }
        if (ix.Count == 0) return null;
        return new BuildResult { o = Pack(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vs), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ix)), org = org };
    }
}
