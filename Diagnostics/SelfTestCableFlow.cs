namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The cable routing started from the last step's flows (CableFlow.Solver, warm) finds the same maximum as from nothing: a random
    /// network (a 12 x 12 grid of cable runs and junctions, machines hanging off it, some thin cables that limit it), 300 steps of what each
    /// machine makes and wants drifting, jumping and switching off; each step compared with a fresh solver, and the warm flow checked to fit
    /// every block's capacity, to give no machine more than it planned, and to deliver what is made (minus nothing: the losses come later).
    /// </summary>
    static void CableFlowTest()
    {
        var rnd = new Random(11); var g = new CableFlow.Graph(); int W = 12;
        int Node(double cap) => g.Add(g.Keys.Count + 1, cap);
        var grid = new int[W, W];
        for (int x = 0; x < W; x++) for (int z = 0; z < W; z++) grid[x, z] = (x + z) % 3 == 0 ? Node(CableFlow.Inf) : Node(rnd.Next(4) == 0 ? .5 + rnd.NextDouble() : 4 + 4 * rnd.NextDouble());
        for (int x = 0; x < W; x++) for (int z = 0; z < W; z++) { if (x + 1 < W && rnd.Next(5) > 0) g.Edges.Add((grid[x, z], grid[x + 1, z])); if (z + 1 < W && rnd.Next(5) > 0) g.Edges.Add((grid[x, z], grid[x, z + 1])); }
        var machines = new List<int>();
        for (int i = 0; i < 60; i++) { int m = Node(CableFlow.Inf); g.Edges.Add((m, grid[rnd.Next(W), rnd.Next(W)])); machines.Add(m); }
        var node = machines.ToArray(); int n = node.Length;
        var warm = new CableFlow.Solver(g, node); var made = new double[n]; var got = new double[n];
        for (int i = 0; i < n; i++) { if (i % 3 == 0) made[i] = 2 + 3 * rnd.NextDouble(); else got[i] = rnd.NextDouble() * 3; }
        int worse = 0, over = 0, more = 0, steps = 0; double worst = 0, delivered = 0; long w0 = CableFlow.Solver.Warm;
        for (int st = 0; st < 300; st++)
        {
            for (int i = 0; i < n; i++)
            {
                double r = rnd.NextDouble();
                ref double a = ref (i % 3 == 0 ? ref made[i] : ref got[i]);
                if (r < .6) a = Math.Max(0, a * (1 + (rnd.NextDouble() - .5) * .04)); // drifting (the sun, a heater's thermostat)
                else if (r < .63) a = 0; // switched off
                else if (r < .66) a = rnd.NextDouble() * 5; // switched on, a jump
            }
            var (mo, go, th) = warm.Route(g, made, got);
            var (mo2, go2, _) = new CableFlow.Solver(g, node).Route(g, made, got);
            double fw = go.Sum(), fc = go2.Sum(); delivered += fc; steps++;
            if (Math.Abs(fw - fc) > 1e-6 * Math.Max(1, fc)) { worse++; worst = Math.Max(worst, Math.Abs(fw - fc)); }
            if (Math.Abs(mo.Sum() - fw) > 1e-6 * Math.Max(1, fw)) worse++;
            for (int v = 0; v < g.Keys.Count; v++) if (th[v] > g.Cap[v] * (1 + 1e-9) + 1e-9) over++;
            for (int i = 0; i < n; i++) if (mo[i] > made[i] + 1e-9 || go[i] > got[i] + 1e-9) more++;
        }
        long warmRuns = CableFlow.Solver.Warm - w0;
        Check(worse == 0 && over == 0 && more == 0 && warmRuns >= 250 && delivered > 0,
              $"the cable routing from the last step's flows finds the same maximum as from nothing in {steps} steps of drifting, jumping and switching machines ({warmRuns} warm; {worse} differ, worst {worst:0.000}; {over} blocks over their capacity, {more} machines given more than they planned; {delivered:0} delivered in all)");
    }
}
