namespace CubePlanet;

/// <summary>
/// Rivers of terrain version 3: worked out for the whole planet when the world opens, as water would run. The ground is looked at on a grid (at most 512 x
/// 512 cells a cube face: 920 blocks apart on this Earth); from the sea upward every cell finds the way its water leaves (a priority flood: over the
/// lowest rim of every hollow), the rain on it is added up on the way down, and where enough comes together there is a river. Its bed only ever goes
/// down: where it has to pass a rim it has cut a gorge through it. So every river begins in higher ground, takes in others, widens and ends in the sea.
/// <para>Water stands in level reaches: at each block of fall a sill of rock a few blocks long holds the reach above, so no water stands against air and
/// nothing runs when something stirs it.</para>
/// </summary>
public static class Rivers
{
    struct Reach { public V3 A, B; public float Sa, Sb, W; }
    static int N; static double ang, cell; static int[] at; static Reach[] reach; public static int Count; public static double LongestKm, WidestM;
    static int Id(int f, int i, int j) => (f * N + i) * N + j;
    static V3 Centre(int f, double i, double j) => GpA(f, -PI / 4 + (i + .5) * ang, -PI / 4 + (j + .5) * ang, 1);
    static int CellOf(V3 p, out int f, out int i, out int j)
    {
        f = FaceOf(p.X, p.Y, p.Z); double pn = M.Dot(p, Cube.N[f]);
        i = Math.Clamp((int)((Math.Atan2(M.Dot(p, Cube.U[f]), pn) + PI / 4) / ang), 0, N - 1); j = Math.Clamp((int)((Math.Atan2(M.Dot(p, Cube.V[f]), pn) + PI / 4) / ang), 0, N - 1); return Id(f, i, j);
    }
    static int CellAt(int f, int i, int j) => i >= 0 && i < N && j >= 0 && j < N ? Id(f, i, j) : CellOf(Centre(f, i, j), out _, out _, out _);
    public static void Clear() { at = null; reach = null; Count = 0; }

    /// <summary>ground: a height at a direction without rivers, seen at a spacing; rain: how wet (0..1).</summary>
    public static void Build(Func<V3, double, (double h, double rain)> ground)
    {
        Clear(); N = (int)Math.Clamp(Math.Round(PI / 2 * R / 920), Math.Clamp(PI / 2 * R / 56, 24, 256), 512); ang = PI / 2 / N; cell = ang * R; int n = 6 * N * N; var h = new float[n]; var flow = new float[n]; double km2 = cell * cell / 1e6;
        Parallel.For(0, 6 * N, row => { int f = row / N, i = row % N; for (int j = 0; j < N; j++) { var (g, rain) = ground(Centre(f, i, j), cell * .7); int c = Id(f, i, j); h[c] = (float)g; flow[c] = (float)(km2 * (.08 + .92 * rain)); } });
        var down = new int[n]; var order = new List<int>(n / 3); var done = new bool[n]; var pq = new PriorityQueue<int, float>(); Array.Fill(down, -1);
        for (int c = 0; c < n; c++) if (h[c] < 0) { done[c] = true; int j = c % N, i = c / N % N, f = c / (N * N); for (int k = 0; k < 8; k++) if (h[CellAt(f, i + DI[k], j + DJ[k])] >= 0) { pq.Enqueue(c, -1); break; } }
        if (pq.Count == 0) return;
        while (pq.TryDequeue(out int c, out float fill))
        {
            int j = c % N, i = c / N % N, f = c / (N * N); if (h[c] >= 0) order.Add(c);
            for (int k = 0; k < 8; k++) { int m = CellAt(f, i + DI[k], j + DJ[k]); if (done[m]) continue; done[m] = true; down[m] = c; pq.Enqueue(m, Math.Max(h[m], fill + 1e-3f)); }
        }
        for (int k = order.Count - 1; k >= 0; k--) flow[down[order[k]]] += flow[order[k]];
        // the beds: each river's a little under its ground, and never higher than the bed above it
        double least = Math.Max(9 * km2, 2e-3); var bed = new float[n]; foreach (int c in order) bed[c] = (float)Math.Max(.7, h[c] - Math.Min(1 + Wide(flow[c]) * .12, h[c] * .3)); for (int k = order.Count - 1; k >= 0; k--) { int c = order[k], d = down[c]; if (flow[c] >= least && h[d] >= 0 && bed[d] > bed[c]) bed[d] = bed[c]; }
        at = new int[n]; Array.Fill(at, -1); var l = new List<Reach>(); var len = new float[n]; LongestKm = WidestM = 0;
        V3 Spot(int c) { int j = c % N, i = c / N % N, f = c / (N * N); return Centre(f, i + .56 * (Features.HH(f, i, 71, j) - .5), j + .56 * (Features.HH(f, i, 72, j) - .5)) * R; }
        for (int k = order.Count - 1; k >= 0; k--)
        {
            int c = order[k], d = down[c]; if (flow[c] < least) continue; V3 a = Spot(c), b = Spot(d); bool sea = h[d] < 0; float step = (float)(a - b).Len; len[d] = Math.Max(len[d], len[c] + step); if (sea) LongestKm = Math.Max(LongestKm, len[d] / 1000);
            at[c] = l.Count; double w = Wide(flow[c]); WidestM = Math.Max(WidestM, w * 2); l.Add(new Reach { A = a, B = b, Sa = bed[c], Sb = sea ? .3f : bed[d], W = (float)w });
        }
        reach = l.ToArray(); Count = reach.Length;
    }
    static readonly int[] DI = { -1, -1, -1, 0, 0, 1, 1, 1 }, DJ = { -1, 0, 1, -1, 1, -1, 0, 1 };
    /// <summary>Half a river's width (m) with the rain of so many km^2 in it.</summary>
    static double Wide(double km2) => Math.Min(75, 2.2 + 1.5 * Math.Pow(km2, .46));

    /// <summary>The middle of the widest river at least so high over the sea (for pictures).</summary>
    public static V3 Widest(double over) { V3 p = new(); double w = 0; if (reach != null) foreach (var r in reach) if (r.Sb > over && r.W > w) { w = r.W; p = M.Nrm(r.A + r.B); } return p; }
    /// <summary>The river's water level here (a whole block), NaN: none; how far the nearest river's edge is (m).</summary>
    [ThreadStatic] public static double Level, Edge;
    /// <summary>Half the width (m) of the nearest river (distant land paints it).</summary>
    [ThreadStatic] public static double Half;
    /// <summary>The ground H at u (unit), with the rivers' beds, banks and valleys cut into it; lw: how far apart the samples are.</summary>
    public static double Cut(V3 u, double H, double lw)
    {
        Level = double.NaN; Edge = 1e9; Half = 0; var map = at; if (map == null || H < -3) return H; int c = CellOf(u, out int f, out int i, out int j); bool any = false; Span<int> near = stackalloc int[9]; int nn = 0;
        for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) { int m = i + a >= 0 && i + a < N && j + b >= 0 && j + b < N ? map[Id(f, i + a, j + b)] : map[CellAt(f, i + a, j + b)]; if (m >= 0) { near[nn++] = m; any = true; } }
        if (!any) return H; V3 p = u * R;
        // it winds: the place is looked up a little to the side of where it is
        double l1 = cell * .8, l2 = cell * .2, a1 = cell * .17, a2 = cell * .035;
        V3 by = new(Fb(p.X, p.Y, p.Z, l1, 2, 20, lw) * a1 + Fb(p.X, p.Y, p.Z, l2, 2, 23, lw) * a2, Fb(p.X, p.Y, p.Z, l1, 2, 21, lw) * a1 + Fb(p.X, p.Y, p.Z, l2, 2, 24, lw) * a2, Fb(p.X, p.Y, p.Z, l1, 2, 22, lw) * a1 + Fb(p.X, p.Y, p.Z, l2, 2, 25, lw) * a2);
        V3 q = p + (by - u * M.Dot(by, u)) * 2.2; // (along the ground, not up or down)
        double was = H, best = 1e9, bs = 0, bw = 0, fall = 0, low = 1e9, bank = -1e9;
        for (int k = 0; k < nn; k++)
        {
            ref Reach r = ref reach[near[k]]; V3 ab = r.B - r.A; double L2 = ab.Len2, t = L2 > 0 ? Math.Clamp(M.Dot(q - r.A, ab) / L2, 0, 1) : 0, d = (q - (r.A + ab * t)).Len - r.W, s = r.Sa + (r.Sb - r.Sa) * t;
            // its valley: flat beside it, then rising, steeper the farther
            double v = Math.Max(0, d), shut = Math.Pow(v / (cell * .62), 5), wide = 26 + r.W * 5, lim = s + 1.1 + v * .05 + v * v / wide * .035 + Math.Max(0, v - wide * 3) * .3 + shut * PlanetTerrain.Top; if (lim < low) low = lim;
            bank = Math.Max(bank, s + .95 - v * .12 - shut * PlanetTerrain.Top); // (and its banks no lower than its water)
            if (d < best) { best = d; bs = s; bw = r.W; double len = Math.Sqrt(L2); fall = len > 0 ? (r.Sa - r.Sb) / len : 0; }
        }
        // (the valley's rim rounded off, not an edge)
        { double k = 3, m = Math.Max(0, k - Math.Abs(H - low)); H = Math.Min(H, low) - m * m / (4 * k); }
        if (H < bank) H = bank; if (lw > 60) H = was + (H - was) * M.Sm(420, 60, lw); Edge = best; Half = bw; if (lw > 0 && bw * 2 < lw * .8) return H; if (best >= 0) return H;
        double level = Math.Floor(bs), part = bs - level, sill = fall > 0 && level >= 1 ? part / fall : 1e9; double depth = Math.Min(7, .9 + bw * .13), x = 1 + best / bw; // (x: 0 in the middle, 1 at its edge)
        if (level < 1) return Math.Min(H, -.2 - depth * (1 - x * x)); // (at the sea's level: the sea comes up it)
        if (sill < 2.5) return level + .25; // a sill: the reach above stands behind it
        Level = level; return level - .35 - depth * (1 - x * x);
    }
}
