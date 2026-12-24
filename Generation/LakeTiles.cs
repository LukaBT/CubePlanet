namespace CubePlanet;

/// <summary>
/// Lakes of worlds made since terrain version 2 (<see cref="World.TerrainV"/>; README, World generation). The ground is looked at in tiles of
/// 1,024 x 1,024 blocks, every 8 blocks, the first time something in one is asked for; each hollow in it fills up to its lowest rim, as water
/// would (a priority flood in from the tile's edge and the sea). A lake never crosses a tile's edge: the edge counts as open, so its water
/// stands no higher than the lowest ground there, the same seen from both sides. The shore is where the real ground comes through the water.
/// (Before, the whole planet had one map of at most 512 x 512 cells a cube face: on a planet of 300 km a cell was 920 blocks, and lakes were
/// squares that size with their rims raised like dams, standing metres over the rivers that ran through them.)
/// </summary>
public static class LakeTiles
{
    public const int Cell = 8, Side = 128;
    /// <summary>The least lake: how deep (m), how many samples (64 m² each).</summary>
    const double Deep = 1.6; const int Least = 24;
    public sealed class Tile { public int N1, N2, Lakes; public byte[] Id; public float[] Level = new float[256]; }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<long, Lazy<Tile>> tiles = new(); static int gen = -1; static readonly object genLock = new();
    static double ang; static int cells;
    /// <summary>Tiles made, and the time it took (benches).</summary>
    public static long Made, Ticks;

    static void Sync() { if (gen == Columns.WGEN) return; lock (genLock) { if (gen == Columns.WGEN) return; tiles.Clear(); var B = bands[bandOf(R)]; ang = Cell * B.d; cells = B.cols / Cell; gen = Columns.WGEN; } }
    static long Key(int f, int i, int j) => ((long)f * 1048576 + i) * 1048576 + j;
    static Tile Get(int f, int i, int j, bool make)
    {
        long k = Key(f, i, j); if (tiles.TryGetValue(k, out var z)) return make || z.IsValueCreated ? z.Value : null; if (!make) return null;
        if (tiles.Count > 1500) tiles.Clear();
        return tiles.GetOrAdd(k, _ => new Lazy<Tile>(() => Build(f, i, j))).Value;
    }

    static readonly int[] DI = { -1, -1, -1, 0, 0, 1, 1, 1 }, DJ = { -1, 0, 1, -1, 1, -1, 0, 1 };
    static Tile Build(int f, int ti, int tj)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int i0 = ti * Side, j0 = tj * Side, n1 = Math.Min(Side, cells - i0), n2 = Math.Min(Side, cells - j0), w = n2 + 1, n = (n1 + 1) * w;
        var t = new Tile { N1 = n1, N2 = n2, Id = new byte[n] }; var h = new float[n]; var fill = new float[n]; var dry = new bool[n]; var done = new bool[n];
        // (on several cores: the few times one is needed at once, the game waits for it)
        Parallel.For(0, n1 + 1, i => { for (int j = 0; j <= n2; j++)
            {
                V3 d = GpA(f, -PI / 4 + (i0 + i) * ang, -PI / 4 + (j0 + j) * ang, 1); TerrainGen.Land(d.X, d.Y, d.Z, 0); int k = i * w + j; h[k] = (float)gH;
                dry[k] = gB is 8 or 9 or 16 or 17 or 30; // (deserts, badlands, canyons, oases with their own pools, volcanoes)
            } });
        var q = new PriorityQueue<int, float>();
        for (int k = 0; k < n; k++) { int i = k / w, j = k % w; if (h[k] < 0 || i == 0 || j == 0 || i == n1 || j == n2) { done[k] = true; fill[k] = Math.Max(h[k], 0); q.Enqueue(k, fill[k]); } }
        while (q.TryDequeue(out int c, out _))
        {
            int i = c / w, j = c % w;
            for (int k = 0; k < 8; k++) { int a = i + DI[k], b = j + DJ[k]; if (a < 0 || b < 0 || a > n1 || b > n2) continue; int m = a * w + b; if (done[m]) continue; done[m] = true; fill[m] = Math.Max(h[m], fill[c]); q.Enqueue(m, fill[m]); }
        }
        // each hollow by itself: its water's level a whole block, under its rim
        var seen = new bool[n]; var part = new List<int>();
        for (int k0 = 0; k0 < n && t.Lakes < 255; k0++)
        {
            if (seen[k0] || fill[k0] - h[k0] < .01f) continue; float F = fill[k0]; part.Clear(); part.Add(k0); seen[k0] = true;
            for (int p = 0; p < part.Count; p++) { int c = part[p], i = c / w, j = c % w; for (int k = 0; k < 8; k++) { int a = i + DI[k], b = j + DJ[k]; if (a < 0 || b < 0 || a > n1 || b > n2) continue; int m = a * w + b; if (!seen[m] && fill[m] - h[m] >= .01f && fill[m] == F) { seen[m] = true; part.Add(m); } } }
            double level = Math.Floor(F - .2), deep = 0; int wet = 0, dr = 0; if (level < 1) continue; foreach (int c in part) if (h[c] < level) { wet++; deep = Math.Max(deep, level - h[c]); if (dry[c]) dr++; }
            if (wet < Least || deep < Deep || dr * 4 > wet) continue;
            t.Lakes++; t.Level[t.Lakes] = (float)level; foreach (int c in part) if (h[c] < level) t.Id[c] = (byte)t.Lakes;
        }
        Interlocked.Increment(ref Made); Interlocked.Add(ref Ticks, System.Diagnostics.Stopwatch.GetTimestamp() - t0); return t;
    }

    static int asked; static V3 lastPos;
    /// <summary>Each frame: the tiles round the camera, and where it will be in a second, made in the background before anything asks for them
    /// (made by the game's own thread when it first looked at one, each was a stutter of 40 ms).</summary>
    public static void Ahead(V3 at)
    {
        if (TerrainV < 2 || at.Len < R * .5 || at.Len > R + 4000) return; Sync(); V3 step = at - lastPos; lastPos = at; if (asked > 8) return; Around(at, 1); if (step.Len is > .5 and < 400) { V3 go = step * 60; double most = 6000; if (go.Len > most) go = go * (most / go.Len); for (int k = 1; k <= 4; k++) Around(at + go * (k / 4.0), 1); }
    }
    static void Around(V3 at, int r)
    {
        V3 p = M.Nrm(at); int f = FaceOf(p.X, p.Y, p.Z); double pn = M.Dot(p, Cube.N[f]); int ti = (int)(Math.Clamp((Math.Atan2(M.Dot(p, Cube.U[f]), pn) + PI / 4) / ang, 0, cells - 1) / Side), tj = (int)(Math.Clamp((Math.Atan2(M.Dot(p, Cube.V[f]), pn) + PI / 4) / ang, 0, cells - 1) / Side), last = (cells - 1) / Side;
        for (int i = Math.Max(0, ti - r); i <= Math.Min(last, ti + r); i++) for (int j = Math.Max(0, tj - r); j <= Math.Min(last, tj + r); j++)
            {
                long k = Key(f, i, j); if (tiles.ContainsKey(k) || asked > 8) continue; int a = i, b = j; var z = new Lazy<Tile>(() => Build(f, a, b)); if (!tiles.TryAdd(k, z)) continue; Interlocked.Increment(ref asked);
                ThreadPool.UnsafeQueueUserWorkItem(_ => { try { _ = z.Value; } catch { } finally { Interlocked.Decrement(ref asked); } }, null);
            }
    }

    /// <summary>The lakes at a column whose ground is in the g* slots (lw 0), or at a vertex of the distant terrain (lw: how far apart those are):
    /// water, a shore, or nothing.</summary>
    public static void Apply(double ux, double uy, double uz, double lw)
    {
        Lakes.gLS = Lakes.gLN = double.NaN; if (gH < -2 && lw > 0 || lw > 160) return; Sync(); bool far = lw > 0;
        double r = Math.Sqrt(ux * ux + uy * uy + uz * uz); if (!(r > 1e-9) || double.IsInfinity(r)) return; /* (no direction at all: no lake there) */ V3 p = new(ux / r, uy / r, uz / r); int f = FaceOf(p.X, p.Y, p.Z); V3 fn = Cube.N[f], fu = Cube.U[f], fv = Cube.V[f]; double pn = M.Dot(p, fn);
        double gi = Math.Clamp((Math.Atan2(M.Dot(p, fu), pn) + PI / 4) / ang, 0, cells - 1e-9), gj = Math.Clamp((Math.Atan2(M.Dot(p, fv), pn) + PI / 4) / ang, 0, cells - 1e-9); int ti = (int)gi / Side, tj = (int)gj / Side;
        double H = gH, hs = gS; int top = gT, fi = gF, fd = gFD, ic = gI, bi = gB; // (making a tile uses the same slots)
        var t = Get(f, ti, tj, lw <= 30); gH = H; gS = hs; gT = top; gF = fi; gFD = fd; gI = ic; gB = bi; Lakes.gLS = Lakes.gLN = double.NaN; if (t == null || t.Lakes == 0) return;
        gi -= ti * Side; gj -= tj * Side; int i = Math.Min((int)gi, t.N1 - 1), j = Math.Min((int)gj, t.N2 - 1), w = t.N2 + 1; double x = gi - i, y = gj - j;
        // how much of each lake there is at the four samples round it (m: 1 in it, 0 a sample out of it)
        int a = t.Id[i * w + j], b = t.Id[i * w + j + 1], c = t.Id[(i + 1) * w + j], d = t.Id[(i + 1) * w + j + 1];
        if ((a | b | c | d) != 0)
        {
            int one = a != 0 ? a : b != 0 ? b : c != 0 ? c : d, two = a != 0 && a != one ? a : b != 0 && b != one ? b : c != 0 && c != one ? c : d != 0 && d != one ? d : 0;
            double Of(int id) => (a == id ? (1 - x) * (1 - y) : 0) + (b == id ? (1 - x) * y : 0) + (c == id ? x * (1 - y) : 0) + (d == id ? x * y : 0);
            double m1 = Of(one), m2 = two != 0 ? Of(two) : 0; if (m2 > m1) { (one, two) = (two, one); (m1, m2) = (m2, m1); } double S = t.Level[one];
            if (far) { if (m1 >= .4 && gH < S) { gH = S; gT = SeaId; Lakes.gLS = S; } return; }
            // the rim: the ground stands at least to the water all the way round where the samples missed a dip (no step: it fades in and out)
            static double Rim(double S, double m) => m < .1 ? S + .8 - 20 * (.1 - m) : S + .8 - 8 * Math.Max(0, m - .25) - 60 * Math.Max(0, m - .6);
            double rim = Rim(S, m1); if (two != 0) rim = Math.Max(rim, m2 > .1 && m1 > .1 ? Math.Max(S, t.Level[two]) + .8 : Rim(t.Level[two], m2)); if (gH < rim) gH = rim;
            if (gH < S && m1 > .2) { Lakes.gLS = S; if (SeaId != Water) { gT = gF = Tholin; gFD = 2; } else if (gH > S - 3) { gT = gB is 5 or 13 or 18 or 20 ? Gravel : Sand; gF = gT; gFD = 2; } else if (gT != Stone) { gT = Dirt; gF = Dirt; } }
        }
        else if (far) return;
        for (int e = Math.Max(0, i - 1); e <= Math.Min(t.N1, i + 2); e++) for (int g = Math.Max(0, j - 1); g <= Math.Min(t.N2, j + 2); g++) { int id = t.Id[e * w + g]; if (id != 0 && !(Lakes.gLN > t.Level[id])) Lakes.gLN = t.Level[id]; }
    }
}
