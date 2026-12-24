namespace CubePlanet;

/// <summary>
/// Routing energy through cables with limits: a maximum flow (Dinic) from what machines make to what machines take, through the network's
/// blocks. A cable block carries at most its capacity (definition key "cable": {"capacity": E/s}) per second; machines pass any amount
/// (machines touching each other connect directly). So a thin cable only limits the branch it is on, and parallel cables add up.
/// </summary>
public static class CableFlow
{
    public const double Inf = 1e18;

    /// <summary>A network's blocks (cables and machines), their capacities per step (Inf for machines) and the joins between them.</summary>
    public sealed class Graph
    {
        public readonly List<long> Keys = new(); public readonly List<double> Cap = new(); public readonly List<(int a, int b)> Edges = new();
        public readonly Dictionary<long, int> Index = new();
        public int Add(long key, double cap) { int i = Keys.Count; Keys.Add(key); Cap.Add(cap); Index[key] = i; return i; }
    }

    /// <summary>Actual energy each machine makes / takes this step and the flow through every block (index = graph node), given what the
    /// balance planned (made / got per machine, at graph nodes machineNode).</summary>
    public static (double[] made, double[] got, double[] through) Route(Graph g, int[] machineNode, double[] made, double[] got)
    {
        int n = g.Keys.Count, S = 2 * n, T = 2 * n + 1; var d = new Dinic(2 * n + 2);
        var thru = new int[n];
        for (int v = 0; v < n; v++) thru[v] = d.Edge(2 * v, 2 * v + 1, g.Cap[v]);
        foreach (var (a, b) in g.Edges) { d.Edge(2 * a + 1, 2 * b, Inf); d.Edge(2 * b + 1, 2 * a, Inf); }
        int m = machineNode.Length; var src = new int[m]; var snk = new int[m];
        for (int i = 0; i < m; i++)
        {
            src[i] = made[i] > 0 ? d.Edge(S, 2 * machineNode[i], made[i]) : -1;
            snk[i] = got[i] > 0 ? d.Edge(2 * machineNode[i] + 1, T, got[i]) : -1;
        }
        d.Run(S, T);
        var mo = new double[m]; var go = new double[m]; var th = new double[n];
        for (int i = 0; i < m; i++) { mo[i] = src[i] < 0 ? 0 : d.Flow(src[i]); go[i] = snk[i] < 0 ? 0 : d.Flow(snk[i]); }
        for (int v = 0; v < n; v++) th[v] = d.Flow(thru[v]);
        return (mo, go, th);
    }

    /// <summary>A network's flow graph built once (the network's shape is kept between steps): each step only sets the capacities and runs.
    /// Blocks that pass any amount (machines, generators, anchors: everything but cables, wires and transformers) and touch each other are
    /// merged into one node first: energy moves freely inside such a group, so only the blocks that can limit it are left to route through.
    /// A floor of 400 coal generators under a factory is then one node instead of 400 paths for the search. What a group makes / takes is
    /// shared among its machines in proportion to what each planned.</summary>
    public sealed class Solver
    {
        readonly Dinic d; readonly int[] thru, src, snk, group, machineGroup; readonly int n, m, k, S, T;
        readonly double[] gMade, gGot; double[] lastCap; int warmRuns;
        /// <summary>Routings started from nothing, and from the last step's flows (tests, benches).</summary>
        public static long Cold, Warm;
        static bool Free(double cap) => cap >= Inf * .5;
        public Solver(Graph g, int[] machineNode)
        {
            n = g.Keys.Count; m = machineNode.Length;
            // union the free blocks that touch
            var parent = new int[n]; for (int v = 0; v < n; v++) parent[v] = v;
            int Find(int v) { while (parent[v] != v) { parent[v] = parent[parent[v]]; v = parent[v]; } return v; }
            foreach (var (a, b) in g.Edges) if (Free(g.Cap[a]) && Free(g.Cap[b])) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }
            // and the runs of limited blocks (cables) with just two neighbours each: the same flow goes through every block of such a run,
            // at most its weakest one's (a ring station's power main is 1,257 cables in a row: the flow found over thousands of nodes every
            // machine step took 20 ms)
            var nb = new HashSet<long>(); var deg = new int[n];
            foreach (var (a, b) in g.Edges) if (a != b && nb.Add(((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b))) { deg[a]++; deg[b]++; }
            foreach (var (a, b) in g.Edges) if (a != b && !Free(g.Cap[a]) && !Free(g.Cap[b]) && deg[a] == 2 && deg[b] == 2) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }
            group = new int[n]; var idOf = new Dictionary<int, int>();
            for (int v = 0; v < n; v++) { int r = Find(v); if (!idOf.TryGetValue(r, out int gi)) idOf[r] = gi = idOf.Count; group[v] = gi; }
            k = idOf.Count; S = 2 * k; T = 2 * k + 1; d = new Dinic(2 * k + 2);
            // a group's "through" edge: its limited block (cable, wire, transformer; a run of them: the weakest), or no limit for free blocks
            thru = new int[k]; for (int gi = 0; gi < k; gi++) thru[gi] = d.Edge(2 * gi, 2 * gi + 1, Inf);
            var seen = new HashSet<long>();
            foreach (var (a, b) in g.Edges)
            {
                int ga = group[a], gb = group[b]; if (ga == gb) continue;
                long key = ((long)Math.Min(ga, gb) << 32) | (uint)Math.Max(ga, gb); if (!seen.Add(key)) continue;
                d.Edge(2 * ga + 1, 2 * gb, Inf); d.Edge(2 * gb + 1, 2 * ga, Inf);
            }
            machineGroup = machineNode.Select(v => group[v]).ToArray();
            src = new int[k]; snk = new int[k]; gMade = new double[k]; gGot = new double[k];
            for (int gi = 0; gi < k; gi++) { src[gi] = d.Edge(S, 2 * gi, 0); snk[gi] = d.Edge(2 * gi + 1, T, 0); }
        }
        /// <summary>
        /// The step's routing: a maximum flow from what the machines make to what they take. Started from the last step's flows when the
        /// limited blocks' capacities are the same (the step as long): each source's and consumer's amount set to this step's, flow taken back
        /// along its paths where an amount fell, then only what is missing is searched for. The same maximum as from nothing (a maximum flow
        /// is one wherever it starts), found in a few rounds instead of dozens: a ring station's grid (766 groups, 50 solar panels, 43
        /// consumers, one of them held back by a cable at its limit) took 44 rounds over its 9,700 joins, 5 ms every machine step.
        /// </summary>
        public (double[] made, double[] got, double[] through) Route(Graph g, double[] made, double[] got)
        {
            var cap = new double[k]; Array.Fill(cap, Inf);
            for (int v = 0; v < n; v++) if (!Free(g.Cap[v])) cap[group[v]] = Math.Min(cap[group[v]], g.Cap[v]); // (a run: its weakest block)
            Array.Clear(gMade); Array.Clear(gGot);
            for (int i = 0; i < m; i++) { if (made[i] > 0) gMade[machineGroup[i]] += made[i]; if (got[i] > 0) gGot[machineGroup[i]] += got[i]; }
            bool warm = lastCap != null && warmRuns < 200; for (int gi = 0; gi < k && warm; gi++) warm = cap[gi] == lastCap[gi];
            if (warm)
            {   // last step's flows kept; the sources' and consumers' amounts changed (flow taken back where one fell)
                warmRuns++; Warm++;
                for (int gi = 0; gi < k; gi++) { d.ChangeCap(src[gi], gMade[gi], S, T); d.ChangeCap(snk[gi], gGot[gi], S, T); }
            }
            else
            {   // from nothing (the first step, capacities changed, or now and then so rounding can't pile up)
                warmRuns = 0; Cold++; d.ResetFlows();
                for (int gi = 0; gi < k; gi++) d.SetCap(thru[gi], cap[gi]);
                for (int gi = 0; gi < k; gi++) { d.SetCap(src[gi], gMade[gi]); d.SetCap(snk[gi], gGot[gi]); }
            }
            lastCap = cap;
            d.Run(S, T);
            var mo = new double[m]; var go = new double[m]; var th = new double[n];
            for (int i = 0; i < m; i++)
            {
                int gi = machineGroup[i];
                mo[i] = made[i] > 0 && gMade[gi] > 0 ? made[i] * d.Flow(src[gi]) / gMade[gi] : 0;
                go[i] = got[i] > 0 && gGot[gi] > 0 ? got[i] * d.Flow(snk[gi]) / gGot[gi] : 0;
            }
            for (int v = 0; v < n; v++) th[v] = d.Flow(thru[group[v]]);
            return (mo, go, th);
        }
    }

    sealed class Dinic
    {
        public int Count => to.Count;
        /// <summary>Every edge back to its original capacity (no flow).</summary>
        public void ResetFlows() { for (int e = 0; e < cap.Count; e++) cap[e] = orig[e]; }
        /// <summary>Sets an edge's capacity (and its reverse edge empty), before a run.</summary>
        public void SetCap(int e, double c) { cap[e] = c; orig[e] = c; cap[e ^ 1] = 0; orig[e ^ 1] = 0; }
        int[] bq = Array.Empty<int>();
        readonly List<int> to = new(), next = new(); readonly List<double> cap = new(), orig = new();
        readonly int[] head, level, it; const double Eps = 1e-9;
        public Dinic(int n) { head = new int[n]; Array.Fill(head, -1); level = new int[n]; it = new int[n]; }
        public int Edge(int a, int b, double c)
        {
            int e = to.Count;
            to.Add(b); cap.Add(c); orig.Add(c); next.Add(head[a]); head[a] = e;
            to.Add(a); cap.Add(0); orig.Add(0); next.Add(head[b]); head[b] = e + 1;
            return e;
        }
        public double Flow(int e) => orig[e] - cap[e];
        /// <summary>A source edge (from s) or a sink edge (into t) given a new capacity, its flow kept where it fits; where it no longer does,
        /// the excess is taken back along paths of flow: on to t from a source edge, back to s from a sink edge.</summary>
        public void ChangeCap(int e, double c, int s, int t)
        {
            double f = cap[e ^ 1]; // (its flow)
            if (f > c + Eps)
            {
                double x = f - c; bool fromS = to[e ^ 1] == s;
                while (x > Eps) { double r = TakeBack(e, fromS, x, s, t); if (r <= 0) break; x -= r; }
                f = cap[e ^ 1];
            }
            orig[e] = c; cap[e] = Math.Max(0, c - f); cap[e ^ 1] = Math.Max(0, f); orig[e ^ 1] = 0;
        }
        int[] mark = Array.Empty<int>(); int markGen; readonly List<int> pathE = new(), pathV = new(), pathIt = new();
        /// <summary>One path of flow through edge e0 (on to t from its end, or back to s from its start), its flow lowered by up to x: how
        /// much (0: none found).</summary>
        double TakeBack(int e0, bool forward, double x, int s, int t)
        {
            if (mark.Length < head.Length) mark = new int[head.Length]; markGen++;
            int start = forward ? to[e0] : to[e0 ^ 1], end = forward ? t : s;
            pathE.Clear(); pathV.Clear(); pathIt.Clear(); pathV.Add(start); pathIt.Add(head[start]); mark[start] = markGen;
            while (pathV.Count > 0 && pathV[^1] != end)
            {
                int e = pathIt[^1]; bool on = false;
                for (; e >= 0; e = next[e])
                {
                    // forward: an edge out of the node that carries flow; back: one into it (its pair in the node's list)
                    int fe = forward ? e : e ^ 1;
                    if ((fe & 1) != 0 || cap[fe ^ 1] <= Eps || mark[to[e]] == markGen) continue; // (the flow is the pair's room: exact, where 1e18 - cap is not)
                    pathIt[^1] = next[e]; pathE.Add(fe); pathV.Add(to[e]); pathIt.Add(head[to[e]]); mark[to[e]] = markGen; on = true; break;
                }
                if (!on) { pathV.RemoveAt(pathV.Count - 1); pathIt.RemoveAt(pathIt.Count - 1); if (pathE.Count > 0) pathE.RemoveAt(pathE.Count - 1); } // dead end
            }
            if (pathV.Count == 0) return 0;
            double b = Math.Min(x, cap[e0 ^ 1]); foreach (int fe in pathE) b = Math.Min(b, cap[fe ^ 1]);
            if (b <= Eps) return 0;
            cap[e0] += b; cap[e0 ^ 1] -= b; foreach (int fe in pathE) { cap[fe] += b; cap[fe ^ 1] -= b; }
            return b;
        }
        bool Bfs(int s, int t)
        {
            Array.Fill(level, -1); if (bq.Length < level.Length) bq = new int[level.Length]; int qh = 0, qt = 0; bq[qt++] = s; level[s] = 0;
            while (qh < qt)
            {
                int v = bq[qh++];
                for (int e = head[v]; e >= 0; e = next[e]) if (cap[e] > Eps && level[to[e]] < 0) { level[to[e]] = level[v] + 1; bq[qt++] = to[e]; }
            }
            return level[t] >= 0;
        }
        int[] path = new int[64];
        // all the paths there are in the level graph (iterative: a cable line can be thousands of blocks long). After each the search goes on from where the first full edge of it begins, not from the source again
        void Augment(int s, int t)
        {
            int n = 0, v = s;
            while (true)
            {
                if (v == t)
                {
                    double f = Inf; for (int i = 0; i < n; i++) f = Math.Min(f, cap[path[i]]); int full = -1;
                    for (int i = 0; i < n; i++) { int e = path[i]; cap[e] -= f; cap[e ^ 1] += f; if (full < 0 && cap[e] <= Eps) full = i; }
                    if (full < 0) return; v = to[path[full] ^ 1]; n = full; continue; // (none full: more than any number can hold went through; never)
                }
                bool moved = false;
                for (; it[v] >= 0; it[v] = next[it[v]])
                {
                    int e = it[v];
                    if (cap[e] > Eps && level[to[e]] == level[v] + 1) { if (n == path.Length) Array.Resize(ref path, n * 2); path[n++] = e; v = to[e]; moved = true; break; }
                }
                if (moved) continue;
                if (n == 0) return;
                level[v] = -1; int back = path[--n]; v = to[back ^ 1]; it[v] = next[it[v]]; // dead end: step back and skip it
            }
        }
        public void Run(int s, int t)
        {
            while (Bfs(s, t))
            {
                Array.Copy(head, it, head.Length);
                Augment(s, t);
            }
        }
    }
}
