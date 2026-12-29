using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Chunk mesh pipeline on the main thread: uploads finished meshes, hands out mesh / generation jobs, meshes edited chunks.</summary>
public static class ChunkMeshes
{
    // ---------- mesh upload ----------
    internal static Mesh MkMesh(MeshData md)
    {
        var m = new Mesh { a = md.i16 != null ? Gpu.Upload(md.vb, md.bytes, md.i16, md.n) : Gpu.Upload(md.vb, md.bytes, md.i32, md.n), vb = (uint)md.bytes, n = md.n, i16 = md.i16 != null };
        md.Done(); return m;
    }
    internal static void DropMesh(Mesh m) { if (m != null) Gpu.Free(m.a); }
    internal static void DrawM(Mesh m, uint count, uint first = 0) => Gpu.DrawMesh(m.a, m.vb, count, first, m.i16 ? IndexType.Uint16 : IndexType.Uint32);
    /// <summary>
    /// The opaque mesh without its face groups that point away from the camera (every face of a group faces the same block direction; a
    /// group is skipped only when the camera is behind the plane of the chunk's farthest face in that direction, with room for the planet's
    /// curvature). Visible groups next to each other are drawn as one range. Returns the indices drawn.
    /// </summary>
    internal static int DrawFacing(Mesh m, double cx, double cy, double cz, bool dark = true, bool plants = true, bool far = false, int from = 0, int to = Mesher.Groups)
    {
        var g = m.groups; bool all = from == 0 && to == Mesher.Groups;
        if (g == null) { if (to < Mesher.Groups) return 0; DrawM(m, (uint)m.n); return m.n; } // (a mesh without groups: all of it with the discarding shader)
        if (!FaceCull) { if (all) { DrawM(m, (uint)m.n); return m.n; } int a0 = g[from], b0 = g[to]; if (b0 > a0) DrawM(m, (uint)(b0 - a0), (uint)a0); return b0 - a0; }
        V3 cam = new(cx, cy, cz);
        int runA = -1, runB = -1, drawn = 0;
        for (int k = from; k < to; k++)
        {
            int a = far ? m.far[k * 2] : g[k], b = far ? m.far[k * 2 + 1] : g[k + 1]; if (b == a) continue;
            bool vis = k < 12 && k >= 6 ? dark : k == 13 ? plants : true;
            if (vis && k < 12) vis = CanFace(m.cen, m.ax, m.half, m.ang, cam, Mesher.GroupOrder[k % 6]);
            if (vis) { if (runB == a) runB = b; else { if (runA >= 0) { DrawM(m, (uint)(runB - runA), (uint)runA); drawn += runB - runA; } runA = a; runB = b; } }
            else if (runA >= 0) { DrawM(m, (uint)(runB - runA), (uint)runA); drawn += runB - runA; runA = runB = -1; }
        }
        if (runA >= 0) { DrawM(m, (uint)(runB - runA), (uint)runA); drawn += runB - runA; }
        return drawn;
    }
    /// <summary>Can any face of a chunk that looks this way (0 to 5) be seen from there?</summary>
    internal static bool CanFace(V3 cen, V3[] ax, double[] half, double ang, V3 cam, int fc)
    {
        V3 d = cam - cen; double s = M.Dot(d, ax[fc >> 1]); if ((fc & 1) != 0) s = -s; return s > -(half[fc >> 1] + (d.Len + 28) * ang + .5);
    }
    /// <summary>Skip face groups facing away from the camera (--set facecull=0 / Program flag turns it off to compare).</summary>
    public static bool FaceCull = true;
    /// <summary>Shadow maps: the mesh without its dark (cave) groups while the camera is outside: those faces lie under the lit surface, which
    /// always casts the shadow first. Everything otherwise.</summary>
    internal static void DrawShadowCaster(Mesh m, bool far = false)
    {
        var g = m.groups;
        if (far)
        {
            int f0 = m.far[0], f1 = m.far[11], rest = DarkCull && CamOutside ? g[12] : g[6]; if (f1 > f0) DrawM(m, (uint)(f1 - f0), (uint)f0); if (g[14] > rest) DrawM(m, (uint)(g[14] - rest), (uint)rest); return;
        }
        if (g == null || !DarkCull || !CamOutside) { DrawM(m, (uint)m.n); return; }
        if (g[6] > 0) DrawM(m, (uint)g[6]);                                   // lit faces
        if (g[14] > g[12]) DrawM(m, (uint)(g[14] - g[12]), (uint)g[12]);     // box models, plants
    }
    /// <summary>Faces in complete darkness (deep in caves) are not drawn for chunks farther than DarkNear blocks while the camera has open sky above
    /// it (it cannot see into caves that far; light reaches 15 blocks into any opening, so the dark part starts deeper than that).</summary>
    public static bool DarkCull = true; public static bool CamOutside; public const double DarkNear = 64;
    /// <summary>Plants (grass tufts, flowers ...) are drawn up to this far (Settings plantdist; 0 = everywhere): farther they are a pixel or two.</summary>
    public static double PlantDist = 160;
    /// <summary>Chunks farther than this draw their coarse (2 x 2 x 2 blocks) mesh (Settings lodmesh; 0 = always the full one).</summary>
    public static double CoarseDist = 160;
    /// <summary>The mesh to draw for a chunk at squared distance d2: the coarse one far away when it has one.</summary>
    internal static Mesh Pick(Chunk ch, double d2) => CoarseDist > 0 && ch.cmesh != null && d2 > (CoarseDist + ch.cr) * (CoarseDist + ch.cr) ? ch.cmesh : ch.mesh;
    /// <summary>Chunks farther than this draw their equal faces merged (Settings mergefar): the same land with a third fewer triangles. Nearer, leaves sway
    /// corner by corner.</summary>
    public const double FarFrom = 128; public static bool MergeFar = true;
    internal static bool Far(Chunk ch, Mesh m, double d2) => MergeFar && m.far != null && d2 > (FarFrom + ch.cr) * (FarFrom + ch.cr);
    static int outsideFrame = -100;
    /// <summary>Is there open sky above the camera (no opaque block in the 64 cells above it)? Checked every 10 frames.</summary>
    internal static void UpdateOutside()
    {
        if (frameNo - outsideFrame < 10 && frameNo >= outsideFrame) return; outsideFrame = frameNo;
        V3 c = new(C.x, C.y, C.z), up = M.Nrm(c); bool open = true;
        for (int k = 0; k < 64 && open; k++) { V3 q = c + up * (k + .5); if (OPQ[GetAt(q.X, q.Y, q.Z)] != 0) open = false; }
        CamOutside = open;
    }
    internal static void Upload(Chunk ch, BuildResult m, List<long> wait, bool clearDirty = true)
    {
        ShadowTouches(ch);
        DropMesh(ch.mesh); DropMesh(ch.wmesh); DropMesh(ch.cmesh); ch.mesh = ch.wmesh = ch.cmesh = null; if (clearDirty) ch.dirty = false; ch.built = true; ch.wait = wait; ch.waitStamp = -1; meshVer++;
        if (m == null) return;
        if (m.o != null) { ch.mesh = MkMesh(m.o); ch.mesh.org = m.org; ch.mesh.n = m.o.near; ch.mesh.groups = m.groups; ch.mesh.far = m.far; ch.mesh.cen = m.cen; ch.mesh.ax = m.ax; ch.mesh.half = m.half; ch.mesh.ang = m.ang; }
        if (m.c != null) { ch.cmesh = MkMesh(m.c); ch.cmesh.org = m.org; ch.cmesh.groups = m.cgroups; ch.cmesh.cen = m.cen; ch.cmesh.ax = m.ax; ch.cmesh.half = m.half; ch.cmesh.ang = m.ang; }
        if (m.w != null) { ch.wmesh = MkMesh(m.w); ch.wmesh.org = m.org; ch.wmesh.nw = m.nw; }
    }
    /// <summary>Marks every chunk for a background re-mesh (e.g. after toggling ambient occlusion).</summary>
    public static void RemeshAll() { foreach (var ch in chunks.Values) if (ch.built) { if (ch.core) ch.dirty = true; else ch.relight = true; } }
    public static void FreeChunk(Chunk ch)
    {
        GridCache.OnUnload(ch); // power lines and plants keep working while unloaded
        if (ch.mesh != null) ShadowTouches(ch);
        DropMesh(ch.mesh); DropMesh(ch.wmesh); DropMesh(ch.cmesh); ch.mesh = ch.wmesh = ch.cmesh = null; chunks.Remove(ch.key); chunkMap.TryRemove(ch.key, out _); if (blkCh == ch) blkCh = null; chunksVer++; meshVer++;
    }
    /// <summary>Main-thread mesh (edited chunks, core chunks, failed background jobs).</summary>
    internal static void BuildSync(Chunk ch)
    {
        if (ch.built) profRebuild++;
        long tp = Stopwatch.GetTimestamp(); var br = Build(ch, out var wl); profBuildTicks += Stopwatch.GetTimestamp() - tp; profBuildN++;
        ch.mfail = false; ch.relight = false; Upload(ch, br, wl);
    }
    /// <summary>True when every existing same-band neighbour (3x3x3) already has block data, so lighting won't need a second pass.</summary>
    internal static bool NeighborsReady(Chunk ch)
    {
        if (ch.core) return true;
        Band B = bands[ch.band]; int nrow = B.rows / CS;
        for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    int x = ch.cx + dx, y = ch.cy + dy, z = ch.cz + dz;
                    if (x < 0 || z < 0 || x >= B.fc || z >= B.fc || y < 0 || y >= nrow) continue;
                    if (chunks.TryGetValue(ck(ch.band, ch.face, x, y, z), out var n)) { if (Volatile.Read(ref n.d) == null && !n.gfail) return false; }
                    else if (moving && Coming(B, ch.face, x, y, z)) return false;
                }
        return true;
    }
    static V3 camWas, camSpeed; static double camT; static bool moving;
    /// <summary>The camera's speed (m/s, over the last quarter of a second), for <see cref="Coming"/>.</summary>
    static void NoteCamera()
    {
        double t = NowMs, dt = (t - camT) / 1000; if (dt < .25) return; V3 at = new(C.x, C.y, C.z);
        camSpeed = dt < 1 ? (at - camWas) / dt : new V3(); if (camSpeed.Len > 2000) camSpeed = new V3(); camWas = at; camT = t; moving = camSpeed.Len > 20;
    }
    /// <summary>Is a chunk that isn't there yet about to be: in range within half a second at the camera's speed, and at a height chunks are made at
    /// (ChunkLoader.ScanCore)? Flying, the chunks at the edge were meshed without the next ones and again as those came: a quarter of all meshes, the
    /// more the faster a mesh was made.</summary>
    static bool Coming(Band B, int f, int x, int y, int z)
    {
        double rMin = B.inner + y * CS; if (Columns.Nothing(B, f, x, y, z)) return false;
        V3 at = Gp(B, f, z * CS + 16, x * CS + 16, rMin + 16), cam = new(C.x, C.y, C.z); double range = RD * CS;
        return (at - cam).Len < range || (at - (cam + camSpeed * .5)).Len < range;
    }
    internal static readonly List<(double d, Chunk c)> meshQ = new();
    internal static int meshPubFrame;
    /// <summary>
    /// Chunk pipeline step: apply finished background meshes, hand new mesh jobs to the workers (nearest first, chunks in view first,
    /// only once their neighbours are generated); edited chunks go to the front of the workers' list.
    /// </summary>
    internal static void ChunkWork(double t0)
    {
        while (NowMs - t0 < 4 && meshDone.TryDequeue(out var r))
        {
            var ch = r.ch; Volatile.Write(ref ch.mst, 0);
            if (!chunks.TryGetValue(ch.key, out var cur) || cur != ch) continue; // freed meanwhile
            if (r.failed) { ch.mfail = true; continue; }
            ch.relight = ch.ver != r.ver; if (!ch.relight) ch.urgent = false; ch.shownAt = NowMs; Upload(ch, r.r, r.wait, false); // changed while it was meshed (flowing water, another edit): mesh it again
        }
        PublishGen(); NoteCamera();
        buildQ.Clear(); meshQ.Clear(); bool urgent = false; double snowed = 0;
        foreach (var ch in chunks.Values)
        {
            if (Volatile.Read(ref ch.mst) != 0) continue;
            if (!ch.core && ch.d == null && !ch.gfail) continue; // still being generated by a worker thread
            // re-light when a chunk it was waiting for has appeared (only re-check after the chunk set actually changed)
            if (ch.built && !ch.dirty && !ch.relight && ch.wait != null && ch.wait.Count > 0 && ch.waitStamp != chunksVer)
            {
                ch.waitStamp = chunksVer;
                foreach (var k in ch.wait) if (chunks.ContainsKey(k)) { ch.relight = true; break; }
            }
            bool edited = ch.built && ch.dirty;
            // a player edit on a chunk that already has a mesh: the worker threads re-mesh it first thing (the old mesh stays drawn until the
            // new one arrives, a frame or two later). Meshing it here on the main thread cost 4 ms a chunk, up to ~20 ms an edit: a visible hitch.
            if (edited && !ch.core && !ch.gfail && !ch.mfail && !Program.SyncMesh && !Program.EditSync) { ch.dirty = false; ch.relight = true; ch.urgent = true; edited = false; urgent = true; }
            if (!edited && ch.built && !ch.relight && !ch.mfail) continue;
            double dx = ch.mx - C.x, dy = ch.my - C.y, dz = ch.mz - C.z, d2 = dx * dx + dy * dy + dz * dz;
            // what changes by itself (water, lamps, growth) is shown at once near the camera, a few times a second farther off: a well whose level goes up and down had its chunk made anew ten times a second
            if (ch.built && !edited && !ch.urgent && !ch.mfail && !ch.core && d2 > 48 * 48 && NowMs - ch.shownAt < (d2 > 110 * 110 ? 600 : 250)) continue;
            bool vis = Vis(ch.mx, ch.my, ch.mz, ch.cr);
            if (edited || ch.core || ch.gfail || ch.mfail || Program.SyncMesh)
            {
                if (vis || edited) buildQ.Add((edited ? d2 - 1e12 : d2, ch));
                continue;
            }
            if (!ch.built && !NeighborsReady(ch) && ++ch.readyWait < 90) continue;
            if (!ch.built) { if (snowed > 4) continue; double t1 = NowMs; SnowCover.Dress(ch); snowed += NowMs - t1; } // (a whole land coming at once: a few of them a frame)
            if (!ch.built) ch.dirty = false; // the background build reads the current data; an edit during it sets dirty again
            meshQ.Add((ch.urgent ? d2 - 1e12 : vis ? d2 : d2 * 4, ch));
        }
        if (meshQ.Count > 0 && (frameNo - meshPubFrame >= 3 || urgent))
        {
            meshPubFrame = frameNo; meshQ.Sort((a, b) => a.d.CompareTo(b.d));
            var arr = new Chunk[meshQ.Count]; for (int i = 0; i < arr.Length; i++) arr[i] = meshQ[i].c;
            SetMeshList(arr);
        }
        if (buildQ.Count > 0)
        {
            if (buildQ.Count > 1) buildQ.Sort((a, b) => a.d.CompareTo(b.d));
            foreach (var (_, bc) in buildQ) { if (NowMs - t0 >= 6) break; BuildSync(bc); }
        }
    }

    internal static readonly List<(double d, Chunk c)> buildQ = new();
    internal static readonly List<(double d, Chunk c)> genTmp = new();
    internal static long genVer = -1;
    // hand the chunks that still need block data to the worker threads, nearest first (chunks outside the view count as twice as far)
    internal static void PublishGen()
    {
        if (genVer == chunksVer && frameNo % 8 != 0) return;
        genVer = chunksVer; genTmp.Clear();
        foreach (var ch in chunks.Values)
        {
            if (ch.core || ch.d != null || ch.gst != 0) continue;
            double dx = ch.mx - C.x, dy = ch.my - C.y, dz = ch.mz - C.z, d2 = dx * dx + dy * dy + dz * dz;
            if (!Vis(ch.mx, ch.my, ch.mz, ch.cr)) d2 *= 4;
            genTmp.Add((d2, ch));
        }
        if (genTmp.Count == 0) return;
        genTmp.Sort((a, b) => a.d.CompareTo(b.d));
        var arr = new Chunk[genTmp.Count];
        for (int i = 0; i < arr.Length; i++) arr[i] = genTmp[i].c;
        SetGenList(arr);
    }
}
