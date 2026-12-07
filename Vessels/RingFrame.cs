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

    /// <summary>What a frame would build with its settings now: the vessel, the ring's band, the blocks in order, the bill of materials;
    /// Why: why it can't (null: it can).</summary>
    public sealed class Plan
    {
        public string Key, Why; public Vessel V; public RingBand Band; public int R, T, W, Spokes, Plates, Glass, Thrusters, Tanks; public bool Windows, Bearing, Rcs;
        /// <summary>With RCS: the propellant its spin-up to 1 g takes (kg, with a fifth more) and what fits in its tanks (kg).</summary>
        public double PropNeed, PropHeld;
        /// <summary>With a bearing: where its block goes (it engages once all is built); the vestibule's end, its 3 x 3 opening for a Docking
        /// Hatch (its corner cells) and the way out through it.</summary>
        public (int x, int y, int z) BearingAt; public (int x, int y, int z)[] HatchCorners; public V3 HatchLook;
        public readonly List<(int x, int y, int z, int id, int st)> Cells = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Plan> plans = new();

    static int Plate() => DemoWorld.Plate();
    static int Glass() => GameAssets.BlockReg.Id("reinforced_glass");

    /// <summary>The frame's plan (made again only when its settings, its place or its vessel's ring changed).</summary>
    public static Plan PlanOf(BlockEntity e)
    {
        var p = e.Pos; var v = p.Vessel;
        int R = (int)Math.Clamp(Math.Round(e.Num("radius")), RingBand.MinRadius, 2000), W = (int)Math.Clamp(Math.Round(e.Num("width")), 3, 400);
        int L = (int)Math.Max(0, Math.Round(e.Num("layers"))), sp = SpokeCounts[Math.Clamp((int)e.Num("spokes"), 0, 2)]; bool win = e.Num("windows") > .5, brg = e.Num("bearing") > .5, rcs = e.Num("rcs") > .5;
        string key = $"{p.Key} {p.State} {v?.Id} {v?.Ring?.N} {R} {W} {L} {sp} {win} {brg} {rcs}";
        if (plans.TryGetValue(e, out var old) && old.Key == key) return old;
        var pl = Make(p, v, R, W, L, sp, win, brg, rcs); pl.Key = key; plans.AddOrUpdate(e, pl); return pl;
    }

    /// <summary>The spine's vestibule with a bearing: its inside's length along the axis past the hub (m).</summary>
    public const int Vestibule = 6;
    static Plan Make(BlockPos p, Vessel v, int R, int W, int L, int spokes, bool windows, bool bearing, bool rcs)
    {
        var pl = new Plan { V = v, R = R, W = W, Spokes = spokes, Windows = windows, Bearing = bearing, Rcs = rcs };
        if (v == null) { pl.Why = "A ring frame builds on a vessel: put it on one in orbit (its hub)"; return pl; }
        if (v.InRing(p.X)) { pl.Why = "It goes on a straight cell (the hub), not on a ring's band"; return pl; }
        var nd = VesselPhysics.NorthDir(DEFS[p.Id], p.State); int f = (int)Math.Round(nd.Z);
        if (f == 0) { pl.Why = "Turn it so its face (the ring picture) points north or south"; return pl; }
        int T = L > 0 ? L : Math.Min(RingBand.MaxLayers(R) + 2, RingBand.MaxLayers(R, RingBand.MaxNarrowing)); pl.T = T;
        if (spokes > 0 && W < 7) { pl.Why = "Spokes need the ring at least 7 wide"; return pl; }
        // the axis through the frame's middle; the band's outer face R + 0.5 m out, so its inner face meets the grid's cell faces (a spoke's
        // square end meets it evenly); the band centred on the hub, 2 cells in front of the frame's face
        int hz = p.Z + 2 * f, z0 = hz - (W - 1) / 2; double cx = p.X + .5, cy = p.Y + .5;
        try { pl.Band = new RingBand(R + .5, T, W, cx, cy, z0); } catch (ArgumentException ex) { pl.Why = ex.Message; return pl; }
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
            int rb = GameAssets.BlockReg.Id("ring_bearing"), port = GameAssets.BlockReg.Id("docking_port"), wheel = GameAssets.BlockReg.Id("reaction_wheel");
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
        if (rcs) Thrusters(pl, p, f, dirs, sEnd, Zo, cells, order);
        foreach (var c in order) if (cells.TryGetValue(c, out var bs)) { pl.Cells.Add((c.Item1, c.Item2, c.Item3, bs.id, bs.st)); if (bs.id == plate) pl.Plates++; else if (bs.id == glass) pl.Glass++; }
        return pl;
    }

    /// <summary>
    /// RCS to spin the ring up (and down): two thrusters by each spoke's outer end, outside its walls, their nozzles pointing either way round
    /// (one pushes the ring round, the other back); liquid hydrogen and oxygen tanks along the spokes' sides from the hub out (the mass near
    /// the axis), the same on every spoke, as many as its spin-up to 1 g takes with a fifth more: L = Ia w over (the thrusters' arm x Isp g0),
    /// whatever the number of thrusters; or as many as fit (Plan.PropHeld less than PropNeed).
    /// </summary>
    static void Thrusters(Plan pl, BlockPos p, int f, List<(int dx, int dy)> dirs, int sEnd, Func<int, int> Zo, Dictionary<(int, int, int), (int id, int st)> cells, List<(int, int, int)> order)
    {
        int rcsId = GameAssets.BlockReg.Id("rcs_thruster"), h2 = GameAssets.BlockReg.Id("liquid_hydrogen_tank"), o2 = GameAssets.BlockReg.Id("liquid_oxygen_tank");
        var ed = DEFS[rcsId]?.Vessel?.Engine; if (ed == null || h2 <= 0 || o2 <= 0) return;
        int F(string fs) { var ff = DEFS[rcsId].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, fs))); }
        static string Name(int x, int y) => x > 0 ? "east" : x < 0 ? "west" : y > 0 ? "up" : "down";
        int firstRing = order.FindIndex(c => c.Item1 >= Vessel.RX / 2); if (firstRing < 0) firstRing = order.Count;
        void Add(int x, int y, int z, int id, int st) { if (cells.ContainsKey((x, y, z))) return; cells[(x, y, z)] = (id, st); order.Insert(firstRing++, (x, y, z)); }
        (int, int, int) C(int dx, int dy, int s, int u, int o) => dx != 0 ? (p.X + dx * s, p.Y + u, Zo(o)) : (p.X + u, p.Y + dy * s, Zo(o));
        int sT = sEnd - 1;
        foreach (var (dx, dy) in dirs)
        {
            int su = dx != 0 ? dx : -dy; // which way across the spoke is round the ring (counter-clockwise about +z)
            foreach (int side in new[] { 1, -1 })
            {   // at u = 3 su the nozzle points round (+t), away from the spoke: it pushes back round (-t); at u = -3 su the other way
                var (x, y, z) = C(dx, dy, sT, 3 * su * side, 2);
                V3 nozzle = dx != 0 ? new V3(0, su * side, 0) : new V3(su * side, 0, 0);
                Add(x, y, z, rcsId, F(Name((int)nozzle.X, (int)nozzle.Y))); pl.Thrusters++;
            }
        }
        // the propellant 1 g takes: the ring's inertia about its axis from the plan's blocks (band cells at their radius), w for 1 g at the floor
        double ia = 0, cx = p.X + .5, cy = p.Y + .5;
        foreach (var (c, bs) in cells)
        {
            double rho = c.Item1 >= Vessel.RX / 2 ? pl.Band.Rout - (c.Item2 + .5) : Math.Sqrt((c.Item1 + .5 - cx) * (c.Item1 + .5 - cx) + (c.Item2 + .5 - cy) * (c.Item2 + .5 - cy));
            ia += Vessel.CellMass(bs.id, null) * rho * rho;
        }
        double w = Math.Sqrt(9.81 / (pl.Band.Rout - 1)), arm = sT + .5;
        pl.PropNeed = 1.2 * ia * w / (arm * ed.IspVac * VesselPart.G0);
        double mh = Vessel.CellMass(h2, null) - DEFS[h2].Mass, mo = Vessel.CellMass(o2, null) - DEFS[o2].Mass; // what a full tank holds
        int nO = (int)Math.Ceiling(pl.PropNeed * ed.Mix / (1 + ed.Mix) / mo), nH = (int)Math.Ceiling(pl.PropNeed / (1 + ed.Mix) / mh);
        // the same on every spoke: round up to a multiple of their number; from the hub out, both sides, along the axis 1..3, H2 and O2 mixed
        int k = dirs.Count; nO = (nO + k - 1) / k * k; nH = (nH + k - 1) / k * k; int perO = nO / k, perH = nH / k, putO = 0, putH = 0;
        for (int s = 3; s < sT - 1 && (putO < perO || putH < perH); s++)
            foreach (int u in new[] { 3, -3 })
                for (int o = 1; o <= 3 && (putO < perO || putH < perH); o++)
                {
                    bool oxy = putH >= perH || putO < perO && (putO + 1) * perH <= (putH + 1) * perO; // keep them in proportion
                    foreach (var (dx, dy) in dirs) { int su = dx != 0 ? dx : -dy; var (x, y, z) = C(dx, dy, s, u * su, o); Add(x, y, z, oxy ? o2 : h2, 0); } // u taken round the ring (su): every spoke the same turned, the ring balanced
                    if (oxy) putO++; else putH++;
                }
        pl.Tanks = (putO + putH) * k; pl.PropHeld = (putO * mo + putH * mh) * k;
        pl.PropNeed = Math.Max(pl.PropNeed, 0);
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
        var v = pl.V; v.Ring ??= pl.Band; // the vessel becomes a ring vessel (its ring cells can be placed now)
        bool use = e.Num("use_materials") > .5; int done = (int)e.Num("done"), put = 0;
        while (done < pl.Cells.Count && put < PerTick)
        {
            var c = pl.Cells[done];
            if (v.Get(c.x, c.y, c.z) == 0)
            {
                if (use && !Take(e, v, ItemOf(c.id))) { e.SetNum("waiting", c.id); break; } // out of it: waits for more
                var d = DEFS[c.id]; v.Set(c.x, c.y, c.z, c.id, c.st, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? new BlockEntity(default, c.id, d.State) : null); put++; // its block entity as placing by hand gives it (a tank's propellant)
            }
            done++; e.SetNum("waiting", 0);
        }
        e.SetNum("done", done);
        if (put > 0) { v.Asleep = false; v.SleepT = 0; }
        if (done >= pl.Cells.Count)
        {
            e.SetNum("build", 0); string more = "";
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
        if (key is "radius" or "width" or "layers" or "spokes" or "windows" or "bearing" or "rcs" && e.Num("done") > 0)
        { UI.Note("Its ring is started: the plan stays as it is (break the frame and put a new one for another)", 3); return; }
        if (key == "build" && val > .5 && Blocked(e, PlanOf(e)) is string why) { UI.Note(why, 4); return; }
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
            case "rcs_text": return pl.Rcs ? "RCS + FUEL: ON" : "RCS + FUEL: OFF";
            case "materials_text": return use ? "USE MATERIALS (CHESTS)" : "FREE (CREATIVE RULES)";
            case "build_text": return e.Num("build") > .5 ? "STOP" : done >= pl.Cells.Count && done > 0 ? "BUILT" : done > 0 ? "GO ON" : "BUILD";
            case "plan":
                if (pl.Band == null) return "";
                double w = Math.Sqrt(9.81 / (pl.Band.Rout - 1));
                return $"Radius {pl.R} m: {pl.Band.N} cells round, {pl.T} layers ({pl.T - 2} m inside), {pl.W} wide; 1 g at {Pilot.Rpm(w):0.00} rpm";
            case "plan2":
                if (pl.Band == null) return "";
                return $"Hub 3x3x3; {pl.Spokes} spoke{(pl.Spokes > 1 ? "s" : "")} {pl.R - pl.T - 1} m; cells {pl.Band.CellWidth(pl.Band.Rout):0.00} m wide at the floor, {pl.Band.CellWidth(pl.Band.Rin):0.00} m at the ceiling";
            case "bom":
                if (pl.Band == null) return "";
                return $"Needs {pl.Plates:N0} aluminium plates, {pl.Glass:N0} reinforced glass{(pl.Bearing ? ", 2 bearings, a collar of tank walls, a docking hatch, a wheel" : "")}{(pl.Rcs ? $", {pl.Thrusters} RCS, {pl.Tanks} tanks ({Mass.Text(pl.PropHeld)} of the {Mass.Text(pl.PropNeed)} 1 g takes)" : "")} ({pl.Cells.Count:N0} blocks, {Mass.Text(pl.Plates * Vessel.CellMass(Plate(), null) + pl.Glass * Vessel.CellMass(Glass(), null))})";
            case "bom2":
                if (pl.Band == null || !use || pl.V == null) return use ? "" : "Free: creative rules (USE MATERIALS takes them from its slots and chests)";
                int ip = ItemOf(Plate()), ig = ItemOf(Glass());
                return $"Has {Count(e, pl.V, ip):N0} plates and {Count(e, pl.V, ig):N0} glass in its slots and the vessel's chests";
            case "status":
                string why = Blocked(e, pl); if (why != null) return why;
                if (done >= pl.Cells.Count && done > 0) return $"Built ({pl.Cells.Count:N0} blocks): spin it up for gravity (seated: T, RCS at the rim)";
                if (e.Num("waiting") > 0) return $"Waiting for {DEFS[(int)e.Num("waiting")].Name.ToLowerInvariant()}: put more in its slots or a chest";
                if (e.Num("build") > .5) return $"Building: {done:N0} of {pl.Cells.Count:N0} blocks";
                return done > 0 ? $"Stopped at {done:N0} of {pl.Cells.Count:N0} blocks" : "Ready to build";
        }
        return null;
    }

    public override string Describe(BlockEntity e) => UiText(e, "status") is string s ? "RING FRAME: " + s.ToUpperInvariant() : "";
}
