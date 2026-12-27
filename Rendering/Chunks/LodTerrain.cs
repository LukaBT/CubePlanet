using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Distant terrain: quadtree of curved LOD patches per cube face.</summary>
public static class LodTerrain
{
    // ---------- LOD: quadtree of curved terrain patches per cube face ----------
    internal static readonly Dictionary<long, LodMesh> lodMap = new();
    internal static readonly List<long> lodDrop = new();

    // LOD patches are built on thread-pool threads (each needs 121 terrain samples, and turning around used to create hundreds of them
    // in one frame); until a patch is ready its parent is drawn instead.
    internal static readonly HashSet<long> lodPending = new();
    internal static readonly System.Collections.Concurrent.ConcurrentQueue<(long k, float[] vd, V3 o, int gen)> lodDone = new();
    internal const int LOD_INFLIGHT = 48;
    /// <summary>Bench: places drawn one level coarser for a missing patch, and places that had to go further up; CP_LODOLD=1: the old keeping (to compare).</summary>
    public static long FellBack, FellBackFar; public static readonly bool LodOld = Environment.GetEnvironmentVariable("CP_LODOLD") == "1";
    /// <summary>Cells along a patch's side (its vertices: Grid + 3 a side with the skirts). 16: the planet from orbit twice as detailed as with 8
    /// (the triangles cost little; the patches' pixels cost the time).</summary>
    internal const int Grid = 16;
    internal static long LodKey(int f, int lv, int i, int j) => (((long)f * 16 + lv) * 4096 + i) * 4096 + j;
    internal static LodMesh TryLod(int f, int lv, int i, int j)
    {
        if (lodMap.TryGetValue(LodKey(f, lv, i, j), out var m)) { m.t = frameNo; m.tm = NowMs; return m; }
        return null;
    }
    /// <summary>Patches asked for and not there yet.</summary>
    internal static int Waiting => lodPending.Count;
    internal static void RequestLod(int f, int lv, int i, int j)
    {
        long k = LodKey(f, lv, i, j);
        if (lodPending.Count >= LOD_INFLIGHT || !lodPending.Add(k)) return;
        // background work runs below the main thread's priority (it took the CPU away from it: frames of 25 - 33 ms when flying fast)
        int gen = WGEN;
        ThreadPool.UnsafeQueueUserWorkItem(_ => { var th = Thread.CurrentThread; var pr = th.Priority; th.Priority = ThreadPriority.BelowNormal; try { var (vd, o) = BuildLodData(f, lv, i, j); lodDone.Enqueue((k, vd, o, gen)); } catch { } finally { th.Priority = pr; } }, null);
    }
    /// <summary>Uploads finished LOD patches (before any render pass of the frame).</summary>
    internal static void LodUploads(double t0)
    {
        while (NowMs - t0 < 12 && lodDone.TryDequeue(out var d))
        {
            if (d.gen != WGEN) continue; // built for a world that was left meanwhile
            lodPending.Remove(d.k);
            if (lodMap.ContainsKey(d.k)) continue;
            var lm = LodMesh.Of(d.vd, d.o); lm.a = Gpu.Upload(d.vd, d.vd.Length, Array.Empty<byte>(), 0); lm.o = d.o; lm.t = frameNo; lm.tm = NowMs; lodMap[d.k] = lm;
        }
    }
    /// <summary>Drops every patch (leaving a world).</summary>
    internal static void Reset()
    {
        foreach (var m in lodMap.Values) Gpu.Free(m.a);
        lodMap.Clear(); lodDrop.Clear(); lodPending.Clear(); lodQ.Clear(); while (lodDone.TryDequeue(out _)) { }
    }
    internal static (float[] vd, V3 o) BuildLodData(int f, int lv, int i, int j)
    {
        double a = PI / 2 / (1 << lv), u0 = -PI / 4 + i * a, v0 = -PI / 4 + j * a; const int G = Grid, S = G + 3;
        double sk = a * R * .12 + 1, lw = a * R / G * 1.2, seg = a * R / G; int seaSk = (int)Math.Ceiling(seg * seg / (8 * R) * 2 + 2);
        V3 o = GpA(f, u0 + a / 2, v0 + a / 2, R);
        var vd = new float[S * S * 12]; var pp = new double[S * S * 3]; int p = 0;
        for (int gi = 0; gi < S; gi++)
            for (int gj = 0; gj < S; gj++)
            {
                int ci = Math.Min(Math.Max(gi - 1, 0), G), cj = Math.Min(Math.Max(gj - 1, 0), G); bool edge = gi == 0 || gj == 0 || gi == S - 1 || gj == S - 1;
                double au = u0 + ci * a / G, av = v0 + cj * a / G; V3 t = GpA(f, au, av, 1);
                Terrain(t.X, t.Y, t.Z, lw);
                double rd = R + gH - 2.2 - (edge ? sk : 0); var c0 = TileColor(gT); double cr = c0[0], cgr = c0[1], cbl = c0[2], river = 0;
                if (gH > .3 && Rivers.Edge < lw * .6) { river = Rivers.Edge <= 0 ? 1 : (1 - Rivers.Edge / (lw * .6)) * Math.Clamp((2 * Rivers.Half + lw * .2) / lw, .25, 1); cr += (34 - cr) * river; cgr += (74 - cgr) * river; cbl += (132 - cbl) * river; } // (rivers narrower than a cell: its colour, as much as of it is water)
                var (cov, tall, leaf) = river > .5 ? (0, 0, 0) : Canopy(gB, gT, gH, gI); if (cov > 0) { var lc = TileColor(leaf); double k2 = cov * .7; cr += (lc[0] - cr) * k2; cgr += (lc[1] - cgr) * k2; cbl += (lc[2] - cbl) * k2; if (!edge) rd += cov * tall; } // (forests: their trees' tops, as far as they cover it)
                double kk = (gB == 6 || gB == 14 || gB == 26 || gB == 28) ? .8 : (gB == 2 || gB == 3 || gB == 4 || gB == 10 || gB == 19) ? .86 : 1;
                double x = t.X * rd - o.X, y = t.Y * rd - o.Y, z = t.Z * rd - o.Z; int q = (gi * S + gj) * 3;
                pp[q] = x; pp[q + 1] = y; pp[q + 2] = z;
                vd[p++] = (float)x; vd[p++] = (float)y; vd[p++] = (float)z; vd[p++] = (float)au; vd[p++] = (float)av;
                // the ice flag also carries the sea skirt depth for edge vertices (ice + 4*depth): the LOD sea is projected onto the sea sphere,
                // so without this its skirts collapse and patches of different detail leave cracks
                vd[p++] = (float)(cr / 255.0 * kk); vd[p++] = (float)(cgr / 255.0 * kk); vd[p++] = (float)(cbl / 255.0 * kk); vd[p++] = gI + (edge ? 4 * seaSk : 0); p += 3;
            }
        // smooth per-vertex normals from the height grid (one-sided at the patch border); skirt vertices copy their neighbour
        for (int gi = 1; gi < S - 1; gi++)
            for (int gj = 1; gj < S - 1; gj++)
            {
                int a0 = Math.Max(gi - 1, 1), a1 = Math.Min(gi + 1, S - 2), b0 = Math.Max(gj - 1, 1), b1 = Math.Min(gj + 1, S - 2);
                int pA = (a1 * S + gj) * 3, pB = (a0 * S + gj) * 3, pC = (gi * S + b1) * 3, pD = (gi * S + b0) * 3;
                double ux = pp[pA] - pp[pB], uy = pp[pA + 1] - pp[pB + 1], uz = pp[pA + 2] - pp[pB + 2], vx = pp[pC] - pp[pD], vy = pp[pC + 1] - pp[pD + 1], vz = pp[pC + 2] - pp[pD + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx; double l = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (l == 0) l = 1; nx /= l; ny /= l; nz /= l;
                int q = (gi * S + gj) * 3;
                if (nx * (pp[q] + o.X) + ny * (pp[q + 1] + o.Y) + nz * (pp[q + 2] + o.Z) < 0) { nx = -nx; ny = -ny; nz = -nz; }
                int w = (gi * S + gj) * 12 + 9; vd[w] = (float)nx; vd[w + 1] = (float)ny; vd[w + 2] = (float)nz;
            }
        for (int gi = 0; gi < S; gi++)
            for (int gj = 0; gj < S; gj++)
            {
                if (gi > 0 && gi < S - 1 && gj > 0 && gj < S - 1) continue;
                int s = (Math.Min(Math.Max(gi, 1), S - 2) * S + Math.Min(Math.Max(gj, 1), S - 2)) * 12 + 9, w = (gi * S + gj) * 12 + 9;
                vd[w] = vd[s]; vd[w + 1] = vd[s + 1]; vd[w + 2] = vd[s + 2];
            }
        return (vd, o);
    }
    /// <summary>How much of the ground trees cover where Features would grow them (by its biome and top, as PlantAt does), how high their tops stand, their leaves.</summary>
    internal static (double cover, double tall, int leaf) Canopy(int b, int top, double h, double ice)
    {
        if (ice != 0 || h < (b is 16 or 25 or 26 ? .3 : 1.2)) return (0, 0, 0);
        bool grass = Array.IndexOf(Features.GR, top) >= 0; (double p, int k, double t, int leaf) = b switch
        {
            1 => (.03, 0, 6, OakLeaves), 2 => (.8, 1, 7, BirchLeaves), 3 => (.75, 0, 6, OakLeaves), 4 => (.8, 2, 9, SpruceLeaves), 5 => (.08, 2, 9, SpruceLeaves), 6 => (.95, 3, 13, JungleLeaves),
            7 => (.12, 4, 7, AcaciaLeaves), 10 => (.4, 0, 6, OakLeaves), 14 => (.85, 9, 6, AzaleaLeaves), 15 => (.5, 10, 7, CherryLeaves), 16 => (.55, 11, 8, PalmLeaves), 18 => (.75, 13, 9, SnowySpruceLeaves),
            19 => (.85, 12, 12, SpruceLeaves), 25 => (.24, 11, 8, PalmLeaves), 26 => (.9, 11, 8, PalmLeaves), 28 => (.95, 3, 13, JungleLeaves), 29 => (.015, 0, 6, OakLeaves), _ => (0, -1, 0, 0),
        };
        if (k < 0 || !(grass || k == 11 && (top == Sand || top == CoralSand))) return (0, 0, 0);
        return (Math.Min(1, p * 1.25), t * .8, leaf);
    }
    /// <summary>The finest level drawn: the planet's (<see cref="World.MAXL"/>) with "Fine distant terrain near the ground" on, else 8 at most, as it was.</summary>
    internal static int Finest => LODNEAR ? MAXL : Math.Min(MAXL, 8);
    public static int lodDrawn;
    internal static readonly List<(LodMesh m, float x, float y, float z)> lodQ = new();
    // Where the ground can be under this camera. From over the sea's level it is looked for round that level, up to the highest mountain. Down in a sea it lies far below it: looked for only at
    // the surface, a floor 4 km down right under the camera counted as out of view, was not drawn, and the far side of the planet showed through the hole.
    /// <summary>The ground's level nearest to the camera, the middle and half of all it reaches through, and the level no line of sight goes under (m from the middle).</summary>
    static double near, middle, half, under;
    /// <summary>Set up for a camera r from the middle; how far round the planet it sees at that lowest level (radians).</summary>
    static double Eye(double r)
    {
        double low = R + Math.Min(PlanetTerrain.Low, 0); if (r >= R) { near = middle = under = R; half = HMAX; return Math.Acos(R / r); }
        near = Math.Max(r, low); middle = (low + R + HMAX) / 2; half = (R + HMAX - low) / 2; under = low; return r > low ? Math.Acos(low / r) : PI;
    }
    /// <summary>How much farther ground so high (m over the sea) is seen.</summary>
    static double Past(double top) => Math.Acos(Math.Min(1, under / (R + top)));
    // walk the quadtree and collect the visible patches; missing ones are requested from the workers and covered by their parent
    // meanwhile. Returns false when this node could not be covered at all (so the caller falls back to its own patch).
    internal static bool LodWalk(int f, int lv, int i, int j, double hor, V3 cd)
    {
        double a = PI / 2 / (1 << lv); V3 u = GpA(f, -PI / 4 + (i + .5) * a, -PI / 4 + (j + .5) * a, 1), c = u * near, mid = u * middle;
        double cr = R * a * 1.1 + 3, ang = Math.Acos(M.Clamp(M.Dot(u, cd), -1, 1));
        if (ang - cr / R > hor + Past(HMAX) + .02 || !Vis(mid.X, mid.Y, mid.Z, cr + half)) return true;
        double centre = Math.Sqrt((c.X - C.x) * (c.X - C.x) + (c.Y - C.y) * (c.Y - C.y) + (c.Z - C.z) * (c.Z - C.z)), dist = Math.Max(centre - cr, 1), edge = R * a * 1.2;
        if (under == R && centre + cr < (RD - 1) * CS) return true; // (all of it within the near land the shader leaves to the chunks: it would only be thrown away)
        if (lv < Finest && (lv < MINL || edge / dist * LODK > .6))
        {
            // this patch stays at hand (and is made if it isn't) while its children are drawn: when one of them is missing (a new one, turned
            // into view) it covers for them, one level coarser, instead of a whole region dropping back to the coarsest patches for a few frames
            if (!LodOld && lv > MINL && TryLod(f, lv, i, j) == null) RequestLod(f, lv, i, j);
            int mark = lodQ.Count; bool ok = true;
            for (int di = 0; di < 2; di++) for (int dj = 0; dj < 2; dj++) ok &= LodWalk(f, lv + 1, i * 2 + di, j * 2 + dj, hor, cd);
            if (ok) return true;
            var own = TryLod(f, lv, i, j);
            if (own == null) { FellBackFar++; return false; } // (a level further up covers: the flash, when it is far up)
            FellBack++;
            lodDrawn -= lodQ.Count - mark; lodQ.RemoveRange(mark, lodQ.Count - mark);
            lodQ.Add((own, (float)(own.o.X - C.x), (float)(own.o.Y - C.y), (float)(own.o.Z - C.z))); lodDrawn++;
            return true;
        }
        var m = TryLod(f, lv, i, j);
        if (m == null) { RequestLod(f, lv, i, j); return false; }
        if (under < R && (m.c - new V3(C.x, C.y, C.z)).Len + m.r < (RD - 1) * CS) return true; // (the same down in a sea, where the floor right under the camera can be far off)
        // (it is there: by what is really in it, not by the highest mountain there could be)
        if (!Vis(m.c.X, m.c.Y, m.c.Z, m.r) || ang - cr / R > hor + Past(m.top) + .002) return true;
        lodQ.Add((m, (float)(m.o.X - C.x), (float)(m.o.Y - C.y), (float)(m.o.Z - C.z))); lodDrawn++;
        return true;
    }
    internal static void CollectLod()
    {
        lodDrawn = 0; lodQ.Clear(); if (!LODON || World.Void || PlanetTerrain.Inside(new V3(C.x, C.y, C.z))) return; // (down in a sea under the ice the far side of the world showed through its middle)
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z), hor = Eye(r); V3 cd = new(C.x / r, C.y / r, C.z / r);
        for (int f = 0; f < 6; f++) for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) LodWalk(f, 2, i, j, hor, cd);
        // keep the coarse level-2 patches (48 of them) around so there is always something to fall back to
        for (int f = 0; f < 6; f++) for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) if (TryLod(f, 2, i, j) == null) RequestLod(f, 2, i, j);
    }
    internal static void DrawLod(Pipe p)
    {
        if (lodQ.Count == 0) return;
        Gpu.Bind(p);
        foreach (var (m, x, y, z) in lodQ) { Gpu.Push(x, y, z, 0); Gpu.DrawShared(m.a, lodIdx, IndexType.Uint16, lodN); }
    }
}
