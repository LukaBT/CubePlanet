namespace CubePlanet;

/// <summary>
/// The Ring Frame (VESSELS.md section 18, step 4): a block on a vessel in orbit that builds a ring station round its own axis. Its face (the
/// ring picture) points along the ring's axis, which must be the vessel's north or south (z: a vessel's ring turns about its z). Its screen
/// sets the radius, the width (cells along the axis), the layers (0: 10 % of the radius free between floor and ceiling, plus those two),
/// 1, 2 or 4 spokes and a strip of windows, shows the plan and its bill of materials, and builds it a few hundred blocks a tick:
/// <list type="bullet">
/// <item>a hub: a hollow 3 x 3 x 3 room of aluminium plates in front of its face (the frame in the middle of its back wall, so all it
/// builds hangs on the vessel through it);</item>
/// <item>the spokes along +x, -x, +y, -y: plate tubes 3 x 3 inside, carrying on the hub's walls out to the band's inner face;</item>
/// <item>the band: side walls, floor and ceiling of plates (each turned to lie on the hall's side of its cell), reinforced glass windows
/// along the ceiling's middle; where a spoke meets it the ceiling opens over the spoke's inside and the cells round the opening are
/// reinforced glass (a plate fills only its hall side: air would get past it).</item>
/// </list>
/// Hub first, then the spokes outward, then the band round from the first spoke: every block it puts touches one already there, so the
/// vessel stays one piece all the way. A cell already taken is left as it is. Free under the game's creative rules (the default), or
/// taking the plates and glass from its slots and the chests on the vessel, waiting when they run out.
/// </summary>
public sealed class RingFrameBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    /// <summary>Blocks put a tick (10 ticks a second): a 60 m ring (about 15,000 blocks) in 4 s, a 200 m one 100 wide (300,000) in 75 s.</summary>
    public const int PerTick = 400;
    public static readonly int[] SpokeCounts = { 1, 2, 4 };
    /// <summary>The power trunk's cable by the "power" setting: none, copper (64 E/s at LV), gold (256 at LV), diamond (1,024: 8,192 at MV).</summary>
    public static readonly string[] PowerCables = { null, "copper_cable", "gold_cable", "diamond_cable" };

    /// <summary>What a frame would build with its settings now: the vessel, the ring's band, the blocks in order, the bill of materials;
    /// Why: why it can't (null: it can).</summary>
    public sealed class Plan
    {
        public string Key, Why; public Vessel V; public RingBand Band; public int R, T, W, Spokes, Plates, Glass, Thrusters, Tanks; public bool Windows, Bearing, Rcs;
        /// <summary>Its spin thrusters (RCS or vacuum engines: <see cref="SpinNames"/>) and how long they take to spin it up to 1 g (game s).</summary>
        public int Spin, Thruster, TanksH, TanksO, Pipes; public double SpinTime, Ia;
        /// <summary>The power trunk's cable (0: none) and how many go in; the ladders up the spokes; the slip rings on the spine.</summary>
        public int Cable, Cables, Ladders, SlipRings;
        /// <summary>With RCS: the propellant its spin-up to 1 g takes (kg, with a fifth more) and what fits in its tanks (kg).</summary>
        public double PropNeed, PropHeld;
        /// <summary>With a bearing: where its block goes (it engages once all is built); the vestibule's end, its 3 x 3 opening for a Docking
        /// Hatch (its corner cells) and the way out through it.</summary>
        public (int x, int y, int z) BearingAt; public (int x, int y, int z)[] HatchCorners; public V3 HatchLook;
        public readonly List<(int x, int y, int z, int id, int st)> Cells = new();
        // the ring's shape (all but its fittings), kept to put the fittings in again without working it out again (the power setting)
        internal Dictionary<(int, int, int), (int id, int st)> Map; internal HashSet<(int i, int k)> Open; internal BlockPos P; internal int F, SEnd, Z0;
        internal List<(int dx, int dy)> Dirs;
        /// <summary>A plan with this one's shape and its cells so far (the fittings go on after).</summary>
        internal Plan Copy()
        {
            var c = new Plan { Why = Why, V = V, Band = Band, R = R, T = T, W = W, Spokes = Spokes, Plates = Plates, Glass = Glass, Thrusters = Thrusters, Tanks = Tanks, Windows = Windows,
                               Bearing = Bearing, Rcs = Rcs, Spin = Spin, Thruster = Thruster, TanksH = TanksH, TanksO = TanksO, Pipes = Pipes, SpinTime = SpinTime, Ia = Ia, PropNeed = PropNeed, PropHeld = PropHeld, BearingAt = BearingAt, HatchCorners = HatchCorners, HatchLook = HatchLook };
            c.Cells.AddRange(Cells); return c;
        }
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Plan> shapes = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Plan> plans = new();

    static int Plate() => DemoWorld.Plate();
    static int Glass() => GameAssets.BlockReg.Id("reinforced_glass");

    /// <summary>The frame's plan (made again only when its settings, its place or its vessel's ring changed).</summary>
    public static Plan PlanOf(BlockEntity e) => PlanOf(e, true);
    /// <summary>Plans' shapes being worked out on another thread (a 200 m ring's takes 0.4 s: looking at its frame held the game up that long).</summary>
    sealed record Making(string key, Task<Plan> made);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Making> making = new();
    /// <param name="wait">false: null while its shape is being worked out.</param>
    static Plan PlanOf(BlockEntity e, bool wait)
    {
        var p = e.Pos; var v = p.Vessel;
        int R = (int)Math.Clamp(Math.Round(e.Num("radius")), RingBand.MinRadius, 2000), W = (int)Math.Clamp(Math.Round(e.Num("width")), 3, 400);
        int L = (int)Math.Max(0, Math.Round(e.Num("layers"))), sp = SpokeCounts[Math.Clamp((int)e.Num("spokes"), 0, 2)]; bool win = e.Num("windows") > .5, brg = e.Num("bearing") > .5; int rcs = Math.Clamp((int)Math.Round(e.Num("rcs")), 0, 2); // 0 off, 1 RCS, 2 engines
        int pw = Math.Clamp((int)Math.Round(e.Num("power")), 0, PowerCables.Length - 1);
        string skey = $"{p.Key} {p.State} {v?.Id} {v?.Ring?.N} {R} {W} {L} {sp} {win} {brg} {rcs}", key = skey + " " + pw;
        if (plans.TryGetValue(e, out var old) && old.Key == key) return old;
        int f = v == null ? 0 : (int)Math.Round(VesselPhysics.NorthDir(DEFS[p.Id], p.State).Z);
        if (making.TryGetValue(e, out var m) && m.key != skey) { making.Remove(e); m = null; }
        if (!wait && (!shapes.TryGetValue(e, out var sh0) || sh0.Key != skey) && (m == null || !m.made.IsCompleted))
        {
            if (m == null) making.Add(e, new Making(skey, Task.Run(() => Make(p, v, f, R, W, L, sp, win, brg, rcs)))); return null;
        }
        // the shape again only when it changed: the power setting only puts the fittings in again (a 200 m ring: half a second, a millisecond)
        if (!shapes.TryGetValue(e, out var shape) || shape.Key != skey) { shape = m != null ? m.made.Result : Make(p, v, f, R, W, L, sp, win, brg, rcs); making.Remove(e); shape.Key = skey; shapes.AddOrUpdate(e, shape); }
        var pl = shape.Copy(); if (pl.Why == null) Fittings(shape, pl, pw); pl.Key = key; plans.AddOrUpdate(e, pl); return pl;
    }

    /// <summary>The spine's vestibule with a bearing: its inside's length along the axis past the hub (m).</summary>
    public const int Vestibule = 6;
    /// <param name="f">the way its face looks along the axis (1 or -1; 0: not along it).</param>
    static Plan Make(BlockPos p, Vessel v, int f, int R, int W, int L, int spokes, bool windows, bool bearing, int spin)
    {
        var pl = new Plan { V = v, R = R, W = W, Spokes = spokes, Windows = windows, Bearing = bearing, Rcs = spin > 0, Spin = spin };
        if (v == null) { pl.Why = "A ring frame builds on a vessel: put it on one in orbit (its hub)"; return pl; }
        if (v.InRing(p.X)) { pl.Why = "It goes on a straight cell (the hub), not on a ring's band"; return pl; }
        if (f == 0) { pl.Why = "Turn it so its face (the ring picture) points north or south"; return pl; }
        int T = L > 0 ? L : Math.Min(RingBand.MaxLayers(R) + 2, RingBand.MaxLayers(R, RingBand.MaxNarrowing)); pl.T = T;
        if (spokes > 0 && W < 7) { pl.Why = "Spokes need the ring at least 7 wide"; return pl; }
        // the axis through the frame's middle; the band's outer face R + 0.5 m out, so its inner face meets the grid's cell faces (a spoke's
        // square end meets it evenly); the band centred on the hub, 2 cells in front of the frame's face
        int hz = p.Z + 2 * f, z0 = hz - (W - 1) / 2; double cx = p.X + .5, cy = p.Y + .5;
        try { pl.Band = new RingBand(R + .5, T, W, cx, cy, z0); } catch (ArgumentException ex) { pl.Why = ex.Message; return pl; }
        if (v.Ring is { Hull: true }) { pl.Why = "This vessel has a hull skin: one curved band a vessel (for now)"; return pl; }
        if (v.Ring is { } vr && (vr.N, vr.T, vr.W, vr.Rout, vr.Cx, vr.Cy, vr.Z0) != (pl.Band.N, pl.Band.T, pl.Band.W, pl.Band.Rout, pl.Band.Cx, pl.Band.Cy, pl.Band.Z0))
        { pl.Why = $"This vessel has a ring already (radius {vr.Rout:0} m): one ring a vessel"; return pl; }
        int plate = Plate(), glass = Glass(); if (glass <= 0) glass = GameAssets.BlockReg.Id("glass");
        int F(string facing) => DemoWorld.PlateFacing(plate, facing);
        var cells = new Dictionary<(int, int, int), (int id, int st)>(); var order = new List<(int, int, int)>();
        void Put(int x, int y, int z, int id, int st) { if (!cells.ContainsKey((x, y, z))) order.Add((x, y, z)); cells[(x, y, z)] = (id, st); }
        int Zo(int o) => p.Z + f * o; // o along the ring's axis from the frame (0) out past its face; the hub's and spokes' inside is o = 1..3
        // the inside: the hub's (3 x 3 x 3 in front of the frame's face) and the spokes' (3 x 3 across, from the hub out to the band's
        // inner face) along +x (1 spoke), -x (2), +y and -y (4)
        var dirs = new List<(int dx, int dy)> { (1, 0) }; if (spokes >= 2) dirs.Add((-1, 0)); if (spokes >= 4) { dirs.Add((0, 1)); dirs.Add((0, -1)); }
        int sEnd = R - T; var inside = new HashSet<(int, int, int)>(); var ends = new List<(int x, int y, int z)>();
        // with a bearing the hub's front is open into the spine's vestibule, 3 x 3 inside on along the axis: the bearing's seal plane is
        // across it between o = 4 (the ring's) and 5 (the spine's), its passage the 3 x 3 inside
        int oEnd = bearing ? 4 + Vestibule : 3;
        // with a bearing, the vestibule's end wall has a 3 x 3 opening for a Docking Hatch (put in once built: ships dock there and their
        // crews come in)
        var hatchHole = new HashSet<(int, int, int)>();
        if (bearing) for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) hatchHole.Add((p.X + a, p.Y + c, Zo(oEnd + 1)));
        for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) for (int o = 1; o <= oEnd; o++) inside.Add((p.X + a, p.Y + c, Zo(o)));
        foreach (var (dx, dy) in dirs)
            for (int s = 2; s <= sEnd; s++)
                for (int u = -1; u <= 1; u++)
                    for (int o = 1; o <= 3; o++)
                    {
                        var q = dx != 0 ? (p.X + dx * s, p.Y + u, Zo(o)) : (p.X + u, p.Y + dy * s, Zo(o));
                        inside.Add(q); if (s == sEnd) ends.Add(q);
                    }
        // its walls: every straight cell touching the inside (edges and corners too, so the walls share faces: one piece) outside the band.
        // One face on the inside: a plate on that face; two or more (where spokes and the hub meet): reinforced glass, a whole block
        bool ReachesBand(int x, int y, int z)
        {
            for (int i = 0; i < 27; i++)
            {
                double px = x + .1 + .4 * (i % 3) - cx, py = y + .1 + .4 * (i / 3 % 3) - cy, pz = z + .1 + .4 * (i / 9) - z0, rho = Math.Sqrt(px * px + py * py);
                if (rho >= pl.Band.Rin && rho <= pl.Band.Rout && pz >= 0 && pz <= W) return true;
            }
            return false;
        }
        string[] faceName = { "east", "west", "up", "down", "south", "north" }; int collarBlock = GameAssets.BlockReg.Id("tank_wall");
        var shell = new HashSet<(int, int, int)>();
        foreach (var (x, y, z) in inside)
            for (int i = 0; i < 27; i++)
            {
                var q = (x + i % 3 - 1, y + i / 3 % 3 - 1, z + i / 9 - 1);
                if (!inside.Contains(q) && q != (p.X, p.Y, p.Z) && !ReachesBand(q.Item1, q.Item2, q.Item3) && !hatchHole.Contains(q)) shell.Add(q);
            }
        // in order out from the frame through the walls (each touches one before it: the vessel stays one piece as it grows)
        var seen = new HashSet<(int, int, int)> { (p.X, p.Y, p.Z) }; var bfs = new Queue<(int, int, int)>(); bfs.Enqueue((p.X, p.Y, p.Z));
        while (bfs.Count > 0)
        {
            var (x, y, z) = bfs.Dequeue();
            for (int k = 0; k < 6; k++)
            {
                var q = (x + DX[k], y + DY[k], z + DZ[k]); if (!shell.Contains(q) || !seen.Add(q)) continue;
                int faces = 0, at = -1; for (int m = 0; m < 6; m++) if (inside.Contains((q.Item1 + DX[m], q.Item2 + DY[m], q.Item3 + DZ[m]))) { faces++; at = m; }
                // the spoke's last ring of wall, against the band, is glass too: the opening in the ceiling is a little wider than the spoke
                // (its cells are narrower than the spoke's), under these cells' band side, which a plate on their inside would leave open
                bool atEnd = dirs.Exists(d => (d.dx != 0 ? (q.Item1 - p.X) * d.dx : (q.Item2 - p.Y) * d.dy) == sEnd && Math.Abs(d.dx != 0 ? q.Item2 - p.Y : q.Item1 - p.X) <= 2);
                // with a bearing, the walls either side of its seal plane (the hub's last ring, the vestibule's first) are whole blocks: the ring's
                // square turns against the spine's, and a plate lies only on its cell's inside face, so at 45 degrees the corners of one
                // square would open past the other's plates into space. Whole on both sides, every point of the plane out to 2.5 m is covered
                // by one side or the other, whatever the angle (the passage inside 1.5 m is open on both)
                bool collar = bearing && (q.Item3 == Zo(4) || q.Item3 == Zo(5)) && Math.Abs(q.Item1 - p.X) <= 2 && Math.Abs(q.Item2 - p.Y) <= 2;
                if (collar) Put(q.Item1, q.Item2, q.Item3, collarBlock, 0);
                else if (faces >= 2 || atEnd) Put(q.Item1, q.Item2, q.Item3, glass, 0); else Put(q.Item1, q.Item2, q.Item3, plate, F(faceName[Math.Max(0, at)]));
                bfs.Enqueue(q);
            }
        }
        var b = pl.Band; int top = T - 1, g0 = (W - 1) / 2 - 1, g1 = (W - 1) / 2 + 1;
        // where the spokes meet the band: every ceiling cell whose inner face overlaps a spoke's inside opens; the ceiling round the opening is glass
        var open = new HashSet<(int i, int k)>(); var endSet = new HashSet<(int, int, int)>(ends);
        if (ends.Count > 0)
            for (int i = 0; i < b.N; i++)
            {
                double a0 = i * b.Da, rIn = b.Rin - .01; // a quick look first: only cells near a spoke's direction
                if (!dirs.Exists(d => Math.Abs(Math.IEEERemainder(a0 - Math.Atan2(d.dy, d.dx), 2 * Math.PI)) < 4 / b.Rin)) continue;
                for (int k = g0; k <= g1; k++)
                    for (double uu = .02; uu < 1; uu += .06)
                    {
                        double a = (i + uu) * b.Da; int sx = (int)Math.Floor(cx + rIn * Math.Cos(a)), sy = (int)Math.Floor(cy + rIn * Math.Sin(a));
                        if (endSet.Contains((sx, sy, z0 + k))) { open.Add((i, k)); break; }
                    }
            }
        for (int i = 0; i < b.N; i++)
            for (int k = 0; k < W; k++)
                for (int j = 0; j < T; j++)
                {
                    int x = Vessel.RX + i; bool wall = k == 0 || k == W - 1;
                    if (wall) Put(x, j, k, plate, F(k == 0 ? "south" : "north"));
                    else if (j == 0) Put(x, j, k, plate, F("up"));
                    else if (j == top)
                    {
                        if (open.Contains((i, k))) continue;
                        bool seal = open.Contains(((i + 1) % b.N, k)) || open.Contains(((i - 1 + b.N) % b.N, k)) || open.Contains((i, k + 1)) || open.Contains((i, k - 1));
                        if (seal || windows && k >= g0 && k <= g1) Put(x, j, k, glass, 0); else Put(x, j, k, plate, F("down"));
                    }
                }
        if (bearing)
        {   // the bearing in the hub's side wall where it meets the seal plane (off the passage), facing along the axis to the spine; a docking
            // port on the vestibule's end, outside, facing out; a reaction wheel on its side, outside (the spine's SAS holds it still)
            int rb = GameAssets.BlockReg.Id("ring_bearing"), port = GameAssets.BlockReg.Id("docking_hatch_1"), wheel = GameAssets.BlockReg.Id("reaction_wheel");
            int Fb(int blk, string fs) { var ff = DEFS[blk].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, fs))); }
            pl.BearingAt = (p.X + 2, p.Y, Zo(4)); cells[pl.BearingAt] = (rb, Fb(rb, f > 0 ? "south" : "north"));
            cells[(p.X - 2, p.Y, Zo(4))] = (rb, Fb(rb, f > 0 ? "south" : "north")); // its other half opposite: the ring balanced (2.4 t each, 2 m out)
            var wheelAt = (p.X - 3, p.Y, Zo(6));
            Put(wheelAt.Item1, wheelAt.Item2, wheelAt.Item3, wheel, 0);
            pl.HatchCorners = new[] { (p.X - 1, p.Y - 1, Zo(oEnd + 1)), (p.X + 1, p.Y - 1, Zo(oEnd + 1)), (p.X - 1, p.Y + 1, Zo(oEnd + 1)), (p.X + 1, p.Y + 1, Zo(oEnd + 1)) };
            pl.HatchLook = new V3(0, 0, f); // from inside, looking out along the axis
            // they go right after the straight walls (before the band): move them up the order there
            order.Remove(wheelAt); int firstRing = order.FindIndex(c => c.Item1 >= Vessel.RX / 2); if (firstRing < 0) firstRing = order.Count;
            order.Insert(firstRing, wheelAt);
        }
        if (spin > 0) Thrusters(pl, p, f, dirs, sEnd, Zo, cells, order, spin);
        pl.Map = cells; pl.Open = open; pl.P = p; pl.F = f; pl.SEnd = sEnd; pl.Z0 = z0; pl.Dirs = dirs;
        foreach (var c in order) if (cells.TryGetValue(c, out var bs)) { pl.Cells.Add((c.Item1, c.Item2, c.Item3, bs.id, bs.st)); if (bs.id == plate) pl.Plates++; else if (bs.id == glass) pl.Glass++; }
        return pl;
    }

    /// <summary>Game time the ENGINES spin setting aims at for the spin-up to 1 g (s): as many vacuum engines as that takes, up to
    /// <see cref="MaxEngineRows"/> rows of them by each spoke's end.</summary>
    public const double SpinUpTarget = 30 * 60; public const int MaxEngineRows = 8;
    public static readonly string[] SpinNames = { "SPIN: OFF", "SPIN: RCS (SLOW)", "SPIN: ENGINES" };
    /// <summary>
    /// Thrusters to spin the ring up (and down), by each spoke's outer end outside its walls, their nozzles pointing either way round (one
    /// side pushes the ring round, the other back): RCS (kind 1: one each way by each spoke, 450 N: a big ring takes days), or vacuum
    /// engines (kind 2: 110 kN each, in rows of three along the axis, as many rows as a spin-up to 1 g in about half an hour takes). Liquid
    /// hydrogen and oxygen tanks along the spokes' sides from the hub out (the mass near the axis), the same on every spoke, as many as the
    /// spin-up to 1 g takes with a fifth more: L = Ia w over (the thrusters' arm x Isp g0), whatever the number of thrusters (more only
    /// burn it faster); or as many as fit (Plan.PropHeld less than PropNeed).
    /// </summary>
    static void Thrusters(Plan pl, BlockPos p, int f, List<(int dx, int dy)> dirs, int sEnd, Func<int, int> Zo, Dictionary<(int, int, int), (int id, int st)> cells, List<(int, int, int)> order, int kind)
    {
        int thrId = GameAssets.BlockReg.Id(kind == 2 ? "vacuum_engine" : "rcs_thruster"), h2 = GameAssets.BlockReg.Id("liquid_hydrogen_tank"), o2 = GameAssets.BlockReg.Id("liquid_oxygen_tank");
        var ed = thrId > 0 ? DEFS[thrId]?.Vessel?.Engine : null; if (ed == null || h2 <= 0 || o2 <= 0) return;
        pl.Thruster = thrId;
        int F(string fs) { var ff = DEFS[thrId].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, fs))); }
        static string Name(int x, int y) => x > 0 ? "east" : x < 0 ? "west" : y > 0 ? "up" : "down";
        int firstRing = order.FindIndex(c => c.Item1 >= Vessel.RX / 2); if (firstRing < 0) firstRing = order.Count;
        var put = new List<(int, int, int)>(); // (in order before the band, all at once: one by one into a list of 300,000 is slow)
        bool Add(int x, int y, int z, int id, int st) { if (cells.ContainsKey((x, y, z))) return false; cells[(x, y, z)] = (id, st); put.Add((x, y, z)); return true; }
        (int, int, int) C(int dx, int dy, int s, int u, int o) => dx != 0 ? (p.X + dx * s, p.Y + u, Zo(o)) : (p.X + u, p.Y + dy * s, Zo(o));
        int sT = sEnd - 1, k = dirs.Count;
        // the spin 1 g takes and the ring's inertia about its axis (its band cells at their radius): its angular momentum then
        double ia = 0, cx = p.X + .5, cy = p.Y + .5;
        foreach (var (c, bs) in cells)
        {
            double rho = c.Item1 >= Vessel.RX / 2 ? pl.Band.Rout - (c.Item2 + .5) : Math.Sqrt((c.Item1 + .5 - cx) * (c.Item1 + .5 - cx) + (c.Item2 + .5 - cy) * (c.Item2 + .5 - cy));
            ia += Vessel.CellMass(bs.id, null) * rho * rho;
        }
        pl.Ia = ia;
        double w = Math.Sqrt(PlanetBody.G0 / (pl.Band.Rout - 1)), L = ia * w, F0 = ed.Thrust(0);
        // rows (engines: three along the axis each side of each spoke; RCS: one, in the middle), out from sT toward the hub
        // engines: each spoke, each way round, as many as the target time takes (at least one), in rows of up to three along the axis (the
        // middle first) from the spoke's end in; RCS: one each way by each spoke
        int perSpoke = 1;
        if (kind == 2) perSpoke = Math.Clamp((int)Math.Ceiling(L / (SpinUpTarget * F0 * (sT + .5)) / k), 1, 3 * Math.Min(MaxEngineRows, sT - 6));
        int rows = (perSpoke + 2) / 3; double torque = 0;
        for (int r = 0; r < rows; r++)
        {
            int s = sT - r, inRow = Math.Min(3, perSpoke - 3 * r);
            foreach (var (dx, dy) in dirs)
            {
                int su = dx != 0 ? dx : -dy; // which way across the spoke is round the ring (counter-clockwise about +z)
                foreach (int side in new[] { 1, -1 })
                    foreach (int o in new[] { 2, 1, 3 }.Take(inRow))
                    {   // at u = 3 su the nozzle points round (+t), away from the spoke: it pushes back round (-t); at u = -3 su the other way
                        var (x, y, z) = C(dx, dy, s, 3 * su * side, o);
                        V3 nozzle = dx != 0 ? new V3(0, su * side, 0) : new V3(su * side, 0, 0);
                        Add(x, y, z, thrId, F(Name((int)nozzle.X, (int)nozzle.Y))); pl.Thrusters++;
                        if (side == 1) torque += F0 * (s + .5);
                    }
            }
        }
        pl.SpinTime = torque > 0 ? L / torque : 0;
        pl.PropNeed = 1.2 * L / ((sT + .5 - (rows - 1) * .5) * ed.IspVac * VesselPart.G0);
        double mh = Vessel.CellMass(h2, null) - DEFS[h2].Mass, mo = Vessel.CellMass(o2, null) - DEFS[o2].Mass; // what a full tank holds
        int nO = (int)Math.Ceiling(pl.PropNeed * ed.Mix / (1 + ed.Mix) / mo), nH = (int)Math.Ceiling(pl.PropNeed / (1 + ed.Mix) / mh);
        // the same on every spoke: round up to a multiple of their number; from 4 m out (nearer, four spokes' sides meet at the hub's
        // corners: one cell would be two spokes' tank), both sides, along the axis 1..3, H2 and O2 mixed; the propellant held counted from the
        // tanks put
        nO = (nO + k - 1) / k * k; nH = (nH + k - 1) / k * k; int perO = nO / k, perH = nH / k, putO = 0, putH = 0, inO = 0, inH = 0;
        // columns beside the spoke 3 m from its middle, then further out (4, 5, 6: a big ring's hydrogen, light, takes thousands of tanks),
        // each from one cell further out than it is wide of the spoke (nearer, neighbouring spokes' columns would meet)
        for (int depth = 3; depth <= 6 && (putO < perO || putH < perH); depth++)
        for (int s = depth + 1; s < sT - rows && (putO < perO || putH < perH); s++)
            foreach (int u in new[] { depth, -depth })
                for (int o = 1; o <= 3 && (putO < perO || putH < perH); o++)
                {
                    bool oxy = putH >= perH || putO < perO && (putO + 1) * perH <= (putH + 1) * perO; // keep them in proportion
                    foreach (var (dx, dy) in dirs) { int su = dx != 0 ? dx : -dy; var (x, y, z) = C(dx, dy, s, u * su, o); if (Add(x, y, z, oxy ? o2 : h2, 0)) { if (oxy) inO++; else inH++; } } // u taken round the ring (su): every spoke the same turned, the ring balanced
                    if (oxy) putO++; else putH++;
                }
        pl.Tanks = inO + inH; pl.TanksH = inH; pl.TanksO = inO;
        // fuel lines (an engine burns only what reaches it: VesselPhysics.FuelGroups): on each side of each spoke a pipe along the tank column
        // out to the thrusters, beside every thruster (depth 4, along its rows) and across the gap row before them (depth 3 and 4); behind the spoke
        // (o = 0 and -1, out past its back wall) a bridge from one side to the other, so the thrusters firing either way draw on both sides'
        // tanks
        int pipe = GameAssets.BlockReg.Id("liquid_pipe");
        if (pipe > 0)
            foreach (var (dx, dy) in dirs)
            {
                int su = dx != 0 ? dx : -dy, gap = sT - rows;
                foreach (int side in new[] { 1, -1 })
                {
                    // along the tank column's middle from the hub-end tanks out to the thrusters (where tanks fill it, they carry it)
                    for (int s = 4; s < gap; s++) { var (x, y, z) = C(dx, dy, s, 3 * su * side, 2); if (Add(x, y, z, pipe, 0)) pl.Pipes++; }
                    foreach (int o in new[] { 1, 2, 3 }) { var (x, y, z) = C(dx, dy, gap, 3 * su * side, o); if (Add(x, y, z, pipe, 0)) pl.Pipes++; }
                    for (int s = gap; s <= sT; s++) foreach (int o in new[] { 1, 2, 3 }) { var (x, y, z) = C(dx, dy, s, 4 * su * side, o); if (Add(x, y, z, pipe, 0)) pl.Pipes++; }
                    { var (x, y, z) = C(dx, dy, gap, 4 * su * side, 0); if (Add(x, y, z, pipe, 0)) pl.Pipes++; }
                }
                for (int u = -4; u <= 4; u++) { var (x, y, z) = C(dx, dy, gap, u, -1); if (Add(x, y, z, pipe, 0)) pl.Pipes++; }
            } pl.PropHeld = Math.Min(inO * mo / ed.Mix * (1 + ed.Mix), inH * mh * (1 + ed.Mix)); // what burns: the one that runs out first, with its share of the other
        order.InsertRange(firstRing, put);
    }

    /// <summary>
    /// Inside, once all else is built (each touches a wall or floor already there):
    /// <list type="bullet">
    /// <item>a ladder up each spoke, in a corner of its inside against the wall toward the spine (o = 3; the corner round the ring, the same on every spoke), from the hall's floor up
    /// through the ceiling's opening and the spoke to its first cell by the hub (Riding: climbing it holds the body against the spin's pull;
    /// let go, it falls back down the spoke);</item>
    /// <item>with power, the trunk: a cable round the back of the hub (o = 1, its middle left open), down each spoke along its back wall and
    /// on down through the opening to the hall's floor, where machines in the hall take power from it; with a bearing, a cable from each
    /// bearing to it (the bearings are the ring's half of the slip ring), and on the spine's side of the collar, across from them, two
    /// Slip Rings (whole blocks, so the joint stays closed), the spine's half, for its solar panels and generators.</item>
    /// </list>
    /// In the hall the ladder and the cable go down through the opening: in its cells nearest the spoke's middle (the ring's cells are
    /// narrower and don't line up with the spoke's).
    /// </summary>
    static void Fittings(Plan shape, Plan pl, int power)
    {
        BlockPos p = shape.P; int f = shape.F, sEnd = shape.SEnd, z0 = shape.Z0; var dirs = shape.Dirs; var open = shape.Open; bool bearing = shape.Bearing;
        int Zo(int o) => p.Z + f * o;
        var fit = new Dictionary<(int, int, int), (int id, int st)>(); var order = new List<(int, int, int)>();
        var b = pl.Band; int top = pl.T - 1; double cx = p.X + .5, cy = p.Y + .5;
        int ladder = GameAssets.BlockReg.Id("ladder"), cable = PowerCables[power] is string cn ? GameAssets.BlockReg.Id(cn) : 0, slip = GameAssets.BlockReg.Id("slip_ring");
        if (cable < 0) cable = 0; pl.Cable = cable;
        // a ladder's top toward the axis (up the spoke; in the band a cell's own up), its panel on the side toward the spine (+z f)
        var lf = ladder > 0 ? DEFS[ladder].State.Find("facing") : null;
        int Lst(int orient)
        {
            V3 d = BlockOrient.Back(orient, new V3(0, 0, f)); string n = Math.Abs(d.X) > .5 ? (d.X > 0 ? "east" : "west") : d.Z > 0 ? "south" : "north";
            return BlockOrient.With(lf == null ? 0 : (int)lf.With(0, Math.Max(0, Array.IndexOf(lf.Values, n))), orient);
        }
        int lst = Lst(0);
        void Add(int x, int y, int z, int id, int st) { if (shape.Map.TryGetValue((x, y, z), out var had) && had.id != 0 || fit.ContainsKey((x, y, z))) return; order.Add((x, y, z)); fit[(x, y, z)] = (id, st); }
        try { Put(); }
        finally { foreach (var c in order) { var bs = fit[c]; pl.Cells.Add((c.Item1, c.Item2, c.Item3, bs.id, bs.st)); } }
        void Put()
        {
        (int, int, int) C(int dx, int dy, int s, int u, int o) => dx != 0 ? (p.X + dx * s, p.Y + u, Zo(o)) : (p.X + u, p.Y + dy * s, Zo(o));
        // the opening cell (in column k) nearest the angle of a spoke's end: where the run goes down into the hall
        int Under(int dx, int dy, double u, int k)
        {
            var (ex, ey, _) = C(dx, dy, sEnd, 0, 1); double px = ex + .5 + (dx != 0 ? 0 : u), py = ey + .5 + (dx != 0 ? u : 0);
            double a = Math.Atan2(py - cy, px - cx); if (a < 0) a += 2 * Math.PI;
            int best = -1; double bd = 1e9;
            foreach (var (i, kk) in open) { if (kk != k) continue; double d = Math.Abs(Math.IEEERemainder((i + .5) * b.Da - a, 2 * Math.PI)); if (d < bd) { bd = d; best = i; } }
            return best;
        }
        foreach (var (dx, dy) in dirs)
        {
            int su = dx != 0 ? dx : -dy; // the corner taken round the ring (counter-clockwise): every spoke's the same turned, the ring balanced
            if (ladder > 0)
            {
                int ls = Lst(BlockOrient.FromDir(-dx, -dy, 0)); // up the spoke: toward the hub
                for (int s = sEnd; s >= 2; s--) { var (x, y, z) = C(dx, dy, s, su, 3); Add(x, y, z, ladder, ls); pl.Ladders++; }
                int i = Under(dx, dy, .55 * su, Zo(3) - z0); // (a body under it clear of the opening's edge, and in reach of the spoke's ladder)
                if (i >= 0) for (int j = 1; j <= top; j++) { Add(Vessel.RX + i, j, Zo(3) - z0, ladder, lst); pl.Ladders++; }
            }
            if (cable > 0)
            {
                for (int s = 2; s <= sEnd; s++) { var (x, y, z) = C(dx, dy, s, 0, 1); Add(x, y, z, cable, 0); pl.Cables++; }
                int i = Under(dx, dy, 0, Zo(1) - z0); if (i >= 0) for (int j = top; j >= 1; j--) { Add(Vessel.RX + i, j, Zo(1) - z0, cable, 0); pl.Cables++; }
            }
        }
        if (cable <= 0) return;
        for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) if (a != 0 || c != 0) { Add(p.X + a, p.Y + c, Zo(1), cable, 0); pl.Cables++; } // round the hub's back
        if (!bearing) return;
        foreach (int sx in new[] { 1, -1 })
        {
            if (!dirs.Contains((sx, 0))) continue; // from the bearing at x = 2 sx down the spoke's first cell to the trunk
            Add(p.X + 2 * sx, p.Y, Zo(3), cable, 0); Add(p.X + 2 * sx, p.Y, Zo(2), cable, 0); pl.Cables += 2;
        }
        if (slip > 0) // in the spine's collar, across from the bearings: in place of those collar blocks
            foreach (int sx in new[] { 2, -2 })
            {
                int i = pl.Cells.FindIndex(c => c.x == p.X + sx && c.y == p.Y && c.z == Zo(5)); if (i < 0) continue;
                var c = pl.Cells[i]; pl.Cells[i] = (c.x, c.y, c.z, slip, 0); pl.SlipRings++;
            }
        }
    }

    /// <summary>The Docking Hatch (3 x 3) in the vestibule's end, put as a player inside would (a multiblock grows from the placed cell: each
    /// corner is tried). True when it is in (or was already).</summary>
    static bool HatchIn(Vessel v, Plan pl)
    {
        int id = GameAssets.BlockReg.Id("docking_hatch_3"); if (id <= 0) return false;
        var (cx, cy, cz) = pl.HatchCorners[0]; if (v.Get(cx + 1, cy + 1, cz) == id) return true;
        bool onWas = P.on; P.on = false; // (the player can't be in the way of a block the frame puts)
        try
        {
            foreach (var (x, y, z) in pl.HatchCorners)
            {
                if (!VesselEditing.Place(v, x, y, z, id, v.DirToWorld(pl.HatchLook), out _)) continue;
                if (VesselEditing.Parts(v, x, y, z).Count == DEFS[id].Parts.Length) return true;
                foreach (var (qx, qy, qz) in VesselEditing.Parts(v, x, y, z)) v.Set(qx, qy, qz, 0); // grew the wrong way: again
            }
            return false;
        }
        finally { P.on = onWas; }
    }

    // ---------- materials ----------
    static int ItemOf(int block) => GameAssets.ItemReg.Id(DEFS[block].IdName);
    /// <summary>Where it takes its blocks from: its own slots, then every chest on its vessel.</summary>
    static IEnumerable<ItemStack[]> Stores(BlockEntity e, Vessel v)
    {
        if (e.Inv("input") is { } own) yield return own;
        foreach (var be in v.Ents.Values) if (be != e && be.Inv("slots") is { } s) yield return s;
    }
    static int Count(BlockEntity e, Vessel v, int item) { int n = 0; foreach (var s in Stores(e, v)) foreach (var st in s) if (st != null && !st.IsEmpty && st.Item == item) n += st.Count; return n; }
    static bool Take(BlockEntity e, Vessel v, int item)
    {
        foreach (var s in Stores(e, v))
            for (int i = 0; i < s.Length; i++)
                if (s[i] is { IsEmpty: false } st && st.Item == item) { st.Count--; if (st.Count <= 0) s[i] = null; return true; }
        return false;
    }

    // ---------- other vessels in the way ----------
    /// <summary>A planned cell's middle in the vessel's frame (a ring cell's on the plan's band, which the vessel may not have yet).</summary>
    static V3 PlanPoint(Plan pl, int x, int y, int z)
    {
        if (x < Vessel.RX / 2) return new V3(x + .5, y + .5, z + .5);
        var b = pl.Band; double a = (x - Vessel.RX + .5) * b.Da, rho = b.Rout - (y + .5);
        return new V3(b.Cx + rho * Math.Cos(a), b.Cy + rho * Math.Sin(a), b.Z0 + z + .5);
    }
    /// <summary>The vessels near enough the plan's ring to be in its way (not its own).</summary>
    static List<Vessel> Near(Plan pl)
    {
        var v = pl.V; V3 mid = v.ToWorld(pl.Band.Cx, pl.Band.Cy, pl.Band.Z0 + pl.W * .5); double reach = pl.Band.Rout + pl.W + 8;
        return Vessels.All.Where(o => o != v && (o.BoundsCentre - mid).Len < o.BoundsRadius + reach).ToList();
    }
    /// <summary>Another vessel's block where planned cell c would go (its world point inside one of their cells).</summary>
    static Vessel InTheWay(Plan pl, List<Vessel> near, int x, int y, int z)
    {
        if (near.Count == 0) return null;
        V3 w = pl.V.ToWorld(PlanPoint(pl, x, y, z));
        foreach (var o in near)
        {
            V3 l = o.ToLocal(w);
            if (o.Get((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z)) != 0) return o;
            if (o.Ring != null && o.RingCellAt(l, out int rx, out int ry, out int rz, out _) && o.Get(rx, ry, rz) != 0) return o;
        }
        return null;
    }
    /// <summary>Would what is left of the plan (its cells still empty on its vessel) go where another vessel's blocks are? A frame broken and
    /// put back on a built station's spine, or on its ring once the bearing split off the spine, plans a station that is mostly there
    /// already in the other vessel: built, two blocks would share every cell. Null: nothing in the way.</summary>
    public static string Overlap(Plan pl)
    {
        if (pl.Why != null || pl.V == null) return null;
        var near = Near(pl); if (near.Count == 0) return null;
        int n = 0; Vessel first = null;
        foreach (var c in pl.Cells) { if (pl.V.Get(c.x, c.y, c.z) != 0) continue; var o = InTheWay(pl, near, c.x, c.y, c.z); if (o != null) { n++; first ??= o; } }
        return n == 0 ? null : $"{n:N0} of its blocks would go where {first.Name}'s are: it would build into that vessel (a station already here?). Put it somewhere clear";
    }

    /// <summary>Why it can't build where it is now (null: it can): its plan's reason, or the ground too near.</summary>
    static string Blocked(BlockEntity e, Plan pl)
    {
        if (pl.Why != null) return pl.Why;
        var v = pl.V; double alt = e.Pos.Center.Len - R;
        if (v.Asleep || v.Home || alt < pl.Band.Rout + 100) return $"Too near the ground: a ring of radius {pl.R} m is built in orbit (more than {pl.Band.Rout + 100:0} m up)";
        return null;
    }

    public override void OnTick(BlockEntity e, double dt)
    {
        if (e.Num("build") < .5) return;
        var pl = PlanOf(e); e.SetNum("total", pl.Cells.Count);
        string why = Blocked(e, pl); if (why != null) { e.SetNum("build", 0); UI.Note(why, 4); return; }
        var v = pl.V;
        // starting: nothing of another vessel where it would build (checked before its vessel takes the ring's band)
        if (v.Ring == null && Overlap(pl) is string over) { e.SetNum("build", 0); e.SetNum("overlap", 1); UI.Note(over, 5); return; }
        v.Ring ??= pl.Band; // the vessel becomes a ring vessel (its ring cells can be placed now)
        bool use = e.Num("use_materials") > .5; int done = (int)e.Num("done"), put = 0; var near = Near(pl);
        while (done < pl.Cells.Count && put < PerTick)
        {
            var c = pl.Cells[done];
            if (v.Get(c.x, c.y, c.z) == 0)
            {
                // another vessel's block there (one docked or come near since it started): it stops rather than put a block inside it
                if (InTheWay(pl, near, c.x, c.y, c.z) is { } o) { e.SetNum("build", 0); e.SetNum("done", done); UI.Note($"Ring Frame stopped: {o.Name} is in the way of its next block", 4); return; }
                if (use && !Take(e, v, ItemOf(c.id))) { e.SetNum("waiting", c.id); break; } // out of it: waits for more
                var d = DEFS[c.id]; v.Set(c.x, c.y, c.z, c.id, c.st, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? new BlockEntity(default, c.id, d.State) : null); put++; // its block entity as placing by hand gives it (a tank's propellant)
            }
            done++; e.SetNum("waiting", 0);
        }
        e.SetNum("done", done);
        if (put > 0) { v.Asleep = false; v.SleepT = 0; }
        if (done >= pl.Cells.Count)
        {
            e.SetNum("build", 0); string more = ""; VesselEditing.Reconnect(v); // its cables' and pipes' arms joined
            if (pl.Bearing && pl.HatchCorners != null && !HatchIn(v, pl)) more += "; the docking hatch didn't go in (the vestibule's end is open)";
            if (pl.Bearing && Bearings.Of(v) == null)
            {   // all built: the bearing engages (the spine stays still on its SAS)
                var b = Bearings.Engage(v, pl.BearingAt.x, pl.BearingAt.y, pl.BearingAt.z, out string whyB);
                if (b != null) { b.Spine.Sas = true; more = $"; on its bearing against {b.Spine.Name}"; } else more = "; the bearing didn't engage: " + whyB;
            }
            UI.Note($"Ring built: radius {pl.R} m, {pl.Cells.Count} blocks; {v.Name} is {Mass.Text(v.Mass)}{more}", 5);
        }
    }

    public override void UiSet(BlockEntity e, string key, double val)
    {
        if (key is "radius" or "width" or "layers" or "spokes" or "windows" or "bearing" or "rcs" or "power" && e.Num("done") > 0)
        { UI.Note("Its ring is started: the plan stays as it is (break the frame and put a new one for another)", 3); return; }
        if (key == "build" && val > .5 && Blocked(e, PlanOf(e)) is string why) { UI.Note(why, 4); return; }
        if (key == "build" && val > .5 && Overlap(PlanOf(e)) is string over) { UI.Note(over, 5); e.SetNum("overlap", 1); return; }
        if (key == "build") e.SetNum("overlap", 0);
        e.SetNum(key, val);
    }

    public override string UiText(BlockEntity e, string key)
    {
        var pl = PlanOf(e); e.SetNum("total", pl.Cells.Count);
        bool use = e.Num("use_materials") > .5; int done = (int)e.Num("done");
        switch (key)
        {
            case "spokes_text": return $"{pl.Spokes} SPOKE{(pl.Spokes > 1 ? "S" : "")}";
            case "windows_text": return pl.Windows ? "WINDOWS: ON" : "WINDOWS: OFF";
            case "bearing_text": return pl.Bearing ? "BEARING + SPINE: ON" : "BEARING + SPINE: OFF";
            case "rcs_text": return SpinNames[pl.Spin];
            case "power_text": return pl.Cable > 0 ? $"POWER: {DEFS[pl.Cable].Name.Replace(" Cable", "").ToUpperInvariant()}" : "POWER: OFF";
            case "materials_text": return use ? "USE MATERIALS (CHESTS)" : "FREE (CREATIVE RULES)";
            case "build_text": return e.Num("build") > .5 ? "STOP" : done >= pl.Cells.Count && done > 0 ? "BUILT" : done > 0 ? "GO ON" : "BUILD";
            case "plan":
                if (pl.Band == null) return "";
                double w = Math.Sqrt(PlanetBody.G0 / (pl.Band.Rout - 1));
                return $"Radius {pl.R} m: {pl.Band.N} cells round, {pl.T} layers ({pl.T - 2} m inside), {pl.W} wide, 1 g at {Pilot.Rpm(w):0.00} rpm";
            case "plan2":
                if (pl.Band == null) return "";
                return $"Hub 3x3x3, {pl.Spokes} spoke{(pl.Spokes > 1 ? "s" : "")} {pl.R - pl.T - 1} m, cells {pl.Band.CellWidth(pl.Band.Rout):0.00} m wide at the floor, {pl.Band.CellWidth(pl.Band.Rin):0.00} m at the ceiling";
            case "bom":
                if (pl.Band == null) return "";
                return $"Needs {pl.Plates:N0} plates, {pl.Glass:N0} glass, {pl.Ladders} ladders{(pl.Cable > 0 ? $", {pl.Cables} {DEFS[pl.Cable].Name.ToLowerInvariant().Replace(" cable", "")} cables" : "")} ({pl.Cells.Count:N0} blocks)";
            case "spin":
                if (pl.Band == null) return "";
                if (pl.Spin == 0) return "Spin-up: none built (SPIN: ENGINES puts engines and their tanks on, sized to the ring)";
                return $"Spin-up: {pl.Thrusters} {(pl.Spin == 2 ? "vacuum engines (110 kN)" : "RCS thrusters (450 N)")} at the spokes' ends: 1 g in about {Dur(pl.SpinTime)}";
            case "spin2":
                if (pl.Band == null || pl.Spin == 0) return "";
                return $"Fuel: {pl.TanksH:N0} hydrogen + {pl.TanksO:N0} oxygen tanks, {pl.Pipes} pipes: {Mass.Text(pl.PropHeld)} ({Mass.Text(pl.PropNeed / 1.2)} for 1 g)";
            case "bom2":
                if (pl.Band == null || !use || pl.V == null) return use ? "" : "Free: creative rules (USE MATERIALS takes them from its slots and chests)";
                int ip = ItemOf(Plate()), ig = ItemOf(Glass());
                return $"Has {Count(e, pl.V, ip):N0} plates and {Count(e, pl.V, ig):N0} glass in its slots and the vessel's chests";
            case "status":
                string why = Blocked(e, pl); if (why != null) return why;
                if (done >= pl.Cells.Count && done > 0) return $"Built ({pl.Cells.Count:N0} blocks): spin it up for gravity (seated: T, RCS at the rim)";
                if (e.Num("overlap") > .5 && e.Num("build") < .5) return "Can't build here: its plan runs into another vessel's blocks";
                if (e.Num("waiting") > 0) return $"Waiting for {DEFS[(int)e.Num("waiting")].Name.ToLowerInvariant()}: put more in its slots or a chest";
                if (e.Num("build") > .5) return $"Building: {done:N0} of {pl.Cells.Count:N0} blocks";
                return done > 0 ? $"Stopped at {done:N0} of {pl.Cells.Count:N0} blocks" : "Ready to build";
        }
        return null;
    }

    static string Dur(double s) => s < 120 ? $"{s:0} s" : s < 7200 ? $"{s / 60:0} min" : s < 172800 ? $"{s / 3600:0.0} h" : $"{s / 86400:0.0} days";
    public override string Describe(BlockEntity e) => !double.IsPositiveInfinity(VesselMesh.MeshBudgetMs) && PlanOf(e, false) == null ? "RING FRAME: WORKING OUT ITS PLAN" : UiText(e, "status") is string s ? "RING FRAME: " + s.ToUpperInvariant() : "";
}
