namespace CubePlanet;

/// <summary>
/// The Hull Frame (VESSELS.md section 19, step 4): a block under the middle of a rocket's bottom that builds a round hull up from it: the
/// thin skin (RingBand.HullSkin, its axis up through the frame), round end caps, and decks and bulkheads at the levels its screen marks
/// (level n: n m up the hull, on the floor of its layer n). Caps, decks and bulkheads are aluminium plates lying on their cells' floors,
/// those in the cells the skin cuts trimmed to it (Vessel.CutsToSkin), so they meet the skin all round: a bulkhead seals two tanks apart,
/// a deck is a floor without gaps at its edge.
/// <list type="bullet">
/// <item>Tanks: the spaces between bulkheads (and the caps) with no deck in them. Each gets a Tank Port in its floor on the axis
/// (alternately liquid oxygen and liquid methane from the bottom: the screen of each port changes it); liquid pipes join them up the axis
/// through the tanks below, down to the frame, which is the hull's fuel manifold (engines against it, or piped from it, draw from all).</item>
/// <item>Crew spaces: those with decks. A ladder runs up through them, through a hole in each deck.</item>
/// <item>The top (its screen's TOP button, "open_top"): 0 a cap (with a nose: its point), 1 open, 2 a 3 x 3 Docking Hatch on a nose cut
/// flat <see cref="HatchTip"/> m out from the axis, in a cap there, the crew space's ladder up to it (a nose is needed).</item>
/// <item>Crew walls (its screen's button, "thick"): light, 1.5 bar, or thick, 100 bar either way: titanium an inch or two thick (Thick Hull Skin and titanium plates, 320 and 280 kg a
/// block for 40 and 170) round the crew spaces only, so there is ordinary air in them under 92 bar of Venus's. A tank needs none: its port keeps the pressure in it at the outside's.
/// A hull that stands already gets them by BUILD, block for block.</item>
/// </list>
/// Free under creative rules, or taking its blocks from its slots and the vessel's chests, as the Ring Frame does. Built on the ground
/// (a rocket on its pad) or in orbit.
/// </summary>
public sealed class HullFrameBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public const int PerTick = 400, MaxLength = 150;
    public const double MinDiameter = 2, MaxDiameter = 18;
    /// <summary>A level's mark: nothing, a deck, a bulkhead.</summary>
    public const int None = 0, Deck = 1, Bulkhead = 2;
    public static int Mark(BlockEntity e, int level) => (int)e.Num("lv" + level);

    public sealed class Plan
    {
        public string Key, Why; public Vessel V; public RingBand Band; public double D; public int L, Nose; public bool Top, Hatch, Thick;
        /// <summary>With a docking hatch on top: its corner cells (put in once the rest is built, as a player inside looking out would).</summary>
        public (int x, int y, int z)[] HatchCorners;
        public int Panels, Plates, ThickPanels, ThickPlates, Ports, Pipes, Ladders, Whole, Inside;
        /// <summary>From the bottom: each space between sealed levels, its layers lo .. hi - 1, whether it has decks (crew), its volume (m3)
        /// and its propellant (a tank's: TankPortBehavior.Props index; -1 crew or open).</summary>
        public readonly List<(int lo, int hi, bool crew, double m3, int prop)> Spaces = new();
        public readonly List<(int x, int y, int z, int id, int st, int prop)> Cells = new();
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Plan> plans = new();
    static int Id(string n) => GameAssets.BlockReg.Id(n);

    public static double Diameter(BlockEntity e) => Math.Clamp(Math.Round(e.Num("diameter") * 2) / 2, MinDiameter, MaxDiameter);
    public static int Length(BlockEntity e) => (int)Math.Clamp(Math.Round(e.Num("length")), 3, MaxLength);
    /// <summary>The nose's length by the "nose" setting: none, or 1, 1.5 or 2 times the diameter (a tangent ogive: Starship's is about 2).</summary>
    public static readonly double[] NoseFineness = { 0, 1, 1.5, 2 };
    public static int NoseLength(BlockEntity e) => (int)Math.Round(NoseFineness[Math.Clamp((int)e.Num("nose"), 0, NoseFineness.Length - 1)] * Diameter(e));
    /// <summary>A docking hatch on top: the TOP setting's third state.</summary>
    public static bool HatchOn(BlockEntity e) => e.Num("open_top") > 1.5;
    /// <summary>The nose's radius at its flat top when a docking hatch goes there (m): the 3 x 3 hatch's corners are 2.12 m out.</summary>
    public const double HatchTip = 2.5;
    /// <summary>All of it along its axis: the hull and its nose (m).</summary>
    public static int Total(BlockEntity e) => Length(e) + NoseLength(e);
    /// <summary>Thick walls round its crew spaces.</summary>
    public static bool ThickOn(BlockEntity e) => e.Num("thick") > .5;

    public static Plan PlanOf(BlockEntity e)
    {
        var p = e.Pos; var v = p.Vessel; double D = Diameter(e); int L = Length(e), nose = NoseLength(e), W = L + nose; bool hatch = HatchOn(e), thick = ThickOn(e), top = e.Num("open_top") < .5 && nose == 0 || hatch;
        var marks = new int[W + 1]; for (int n = 1; n < W; n++) marks[n] = Mark(e, n);
        string key = $"{p.Key} {p.State} {v?.Id} {v?.Ring?.N} {v?.Ring?.W} {D} {L} {nose} {top} {hatch} {thick} {string.Join("", marks)}";
        if (plans.TryGetValue(e, out var old) && old.Key == key) return old;
        var pl = Make(p, v, D, L, nose, top, marks, hatch, thick); pl.Key = key; plans.AddOrUpdate(e, pl); return pl;
    }

    /// <param name="L">the hull's straight part (m)</param><param name="nose">its nose's length on top (m; 0 none)</param>
    static Plan Make(BlockPos p, Vessel v, double D, int Lc, int nose, bool top, int[] marks, bool hatch = false, bool thick = false)
    {
        int L = Lc + nose; // (from here L is all of it along the axis)
        var pl = new Plan { V = v, D = D, L = Lc, Nose = nose, Top = top, Hatch = hatch, Thick = thick };
        if (v == null) { pl.Why = "A hull frame builds on a vessel: put it under the middle of a rocket's bottom and assemble it"; return pl; }
        if (v.InRing(p.X)) { pl.Why = "It goes on a straight cell, not on a curved band"; return pl; }
        int cx = p.X, cz = p.Z, y0 = p.Y + 1;
        if (hatch && nose == 0) { pl.Why = "A docking hatch on top goes on a nose (NOSE: 1 X DIA or more): its top is cut flat for it"; return pl; }
        if (hatch && D / 2 < HatchTip + .5) { pl.Why = $"A docking hatch on top needs a hull at least {2 * HatchTip + 1:0} m across"; return pl; }
        try { pl.Band = RingBand.HullSkin(D / 2, L, cx + .5, cz + .5, y0, 0, nose, hatch && nose > 0 ? HatchTip : 0); } catch (ArgumentException ex) { pl.Why = ex.Message; return pl; }
        var band = pl.Band;
        if (v.Ring is { } vr && (!vr.Hull || !band.Holds(vr))) // (its own skin cut off lower, a nose broken off: built up again)
        { pl.Why = vr.Hull ? $"This vessel has a hull already ({2 * vr.Rout:0.#} m across): one a vessel (for now)" : "This vessel has a ring: one curved band a vessel (for now)"; return pl; }
        if (top && marks[L - 1] != None) { pl.Why = $"Level {L - 1} is the top cap's layer: mark it lower"; return pl; }

        // the cells of layer k inside the skin (its floor's: up the nose it narrows): whole ones, and those it cuts with room for a trimmed
        // plate; the cells a layer has whose middle is inside (its room)
        int n = (int)Math.Ceiling(D / 2) + 1; var disks = new Dictionary<int, List<(int x, int z)>>(); var inside = new int[L];
        List<(int x, int z)> Disk(int k)
        {
            if (disks.TryGetValue(k, out var d)) return d;
            d = new(); double ri = band.RinAt(k);
            for (int x = cx - n; x <= cx + n; x++) for (int z = cz - n; z <= cz + n; z++) { var (near, far) = Reach(band, x, z); if (far <= ri + .02 || near < ri - .05) d.Add((x, z)); }
            d.Sort((a, b) => (Sq(a.x - cx) + Sq(a.z - cz)).CompareTo(Sq(b.x - cx) + Sq(b.z - cz))); // from the middle out: each touches the last
            return disks[k] = d;
        }
        for (int k = 0; k < L; k++) for (int x = cx - n; x <= cx + n; x++) for (int z = cz - n; z <= cz + n; z++) if (band.Inside(new V3(x + .5, y0 + k + .5, z + .5))) inside[k]++;
        for (int x = cx - n; x <= cx + n; x++) for (int z = cz - n; z <= cz + n; z++) if (Reach(band, x, z).far <= band.Rin + .02) pl.Whole++;
        pl.Inside = inside[0];
        bool Whole(int x, int k, int z) => Reach(band, x, z).far <= band.RinAt(k + 1) + .02; // all its height (a ladder)

        // the spaces between sealed levels (the caps and the bulkheads), from the bottom; those with decks are crew spaces
        var seals = new List<int> { 0 }; for (int k = 1; k < L; k++) if (marks[k] == Bulkhead) seals.Add(k); seals.Add(L);
        int prop = 1, topTank = -1; // oxygen first, then methane, alternately
        for (int i = 0; i + 1 < seals.Count; i++)
        {
            int lo = seals[i], hi = seals[i + 1]; bool crew = false; for (int k = lo + 1; k < hi; k++) crew |= marks[k] == Deck;
            bool open = hi == L && !top && nose == 0; double m3 = -.5 * inside[lo] - 1; for (int k = lo; k < hi; k++) m3 += inside[k]; // (a cell with a plate in it is half room, as GasRooms counts it; less its port)
            int pr = crew || open ? -1 : prop; if (pr >= 0) { prop = prop == 1 ? 2 : 1; topTank = lo; }
            pl.Spaces.Add((lo, hi, crew, m3, pr));
        }
        if (hatch && !pl.Spaces[^1].crew) { pl.Why = "A docking hatch on top needs a crew space under it: mark a deck in the top space"; return pl; }
        var hatchHole = new HashSet<(int, int)>(); if (hatch) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) hatchHole.Add((cx + x, cz + z));
        // the fuel line up the axis: a port on each sealed level up to the top tank's floor (a pass-through where it crosses a crew space's
        // floor), pipes between, the frame under it all
        bool line = topTank >= 0; int ladderX = cx, ladderZ = cz;
        var map = new Dictionary<(int, int, int), (int id, int st, int prop)>(); var order = new List<(int, int, int)>();
        int noseB = VesselEditing.NoseId, plate = DemoWorld.Plate(), skin = Id("hull_skin"), port = Id("tank_port"), pipe = Id("liquid_pipe"), ladder = Id("ladder");
        int down = DemoWorld.PlateFacing(plate, "down"), up = DemoWorld.PlateFacing(plate, "up"), lst = LadderState(ladder);
        // thick walls: the skin of the crew spaces' layers, the sealed floors under and over them, the top's cap (the nose is one piece: all of it when a crew space reaches into it); not of one
        // too low to stand in (the ring of engines between two stages)
        static bool Lived((int lo, int hi, bool crew, double m3, int prop) s) => s.crew && s.hi - s.lo > 2;
        int skinT = Thicker(skin), noseT = Thicker(noseB), plateT = Thicker(plate); bool thickNose = thick && nose > 0 && pl.Spaces.Any(s => Lived(s) && s.hi > band.NoseAt);
        bool ThickSkin(int k) => k >= band.NoseAt && nose > 0 ? thickNose : thick && pl.Spaces.Any(s => Lived(s) && k >= s.lo && k < s.hi); bool ThickFloor(int k) => thick && pl.Spaces.Any(s => Lived(s) && (s.lo == k || s.hi == k));
        void Put(int x, int y, int z, int id, int st, int pr = -1) { var c = (x, y, z); if (map.ContainsKey(c)) return; map[c] = (id, st, pr); order.Add(c); }
        void Floor(int k, int st, (int x, int z)? hole)
        {
            int plate = ThickFloor(k) ? plateT : DemoWorld.Plate();
            foreach (var (x, z) in Disk(k)) if (hole is not { } h || (h.x, h.z) != (x, z)) Put(x, y0 + k, z, plate, st);
        }
        int Prop(int k) { foreach (var s in pl.Spaces) if (s.lo == k) return s.prop; return -1; }
        for (int k = 0; k < L; k++)
        {
            bool sealed_ = k == 0 || marks[k] == Bulkhead;
            if (sealed_ && line && k <= topTank) Put(cx, y0 + k, cz, port, 0, Math.Max(0, Prop(k)));
            else if (line && k < topTank) Put(cx, y0 + k, cz, pipe, 0);
            // a crew space's ladder: up the axis where the fuel line isn't, else beside it if that cell is whole
            var sp = pl.Spaces.First(s => k >= s.lo && k < s.hi); int dmax = -1; for (int j = sp.lo + 1; j < sp.hi; j++) if (marks[j] == Deck) dmax = j;
            (int x, int z)? lc = null;
            if (sp.crew)
            {
                if (!(line && sp.lo < topTank)) lc = (cx, cz); else if (Whole(cx + 1, sp.lo, cz)) lc = (cx + 1, cz);
                int lTop = hatch && sp.hi == L ? L - 2 : dmax; // (up to the hatch on top)
                if (lc is { } l && k > sp.lo && k <= lTop && Whole(l.x, k, l.z)) { Put(l.x, y0 + k, l.z, ladder, lst); (ladderX, ladderZ) = l; }
            }
            if (sealed_) Floor(k, down, null); else if (marks[k] == Deck) Floor(k, down, lc);
            for (int i = 0; i < band.N; i++) Put(Vessel.RX + i, 0, k, k >= band.NoseAt && nose > 0 && noseB > 0 ? ThickSkin(k) ? noseT : noseB : ThickSkin(k) ? skinT : skin, 0); // (the nose: one seamless piece)
        }
        if (top && (nose == 0 || hatch)) // (a pointed nose closes the top itself)
            foreach (var (x, z) in Disk(L - 1)) if (!hatchHole.Contains((x, z))) Put(x, y0 + L - 1, z, ThickFloor(L) ? plateT : plate, up);
        if (hatch) pl.HatchCorners = new[] { (cx - 1, y0 + L - 1, cz - 1), (cx + 1, y0 + L - 1, cz - 1), (cx - 1, y0 + L - 1, cz + 1), (cx + 1, y0 + L - 1, cz + 1) };
        foreach (var c in order)
        {
            var (id, st, pr) = map[c]; pl.Cells.Add((c.Item1, c.Item2, c.Item3, id, st, pr));
            if (id == plate) pl.Plates++; else if (id == plateT) pl.ThickPlates++; else if (id == skin || id == noseB) pl.Panels++; else if (id == skinT || id == noseT) pl.ThickPanels++; else if (id == port) pl.Ports++; else if (id == pipe) pl.Pipes++; else if (id == ladder) pl.Ladders++;
        }
        return pl;
    }
    static double Sq(double a) => a * a;
    /// <summary>The block thick crew walls have in place of a light one (0: none; a hull skin, its nose, a deck's plate).</summary>
    public static int Thicker(int id) => id <= 0 ? 0 : id == Id("hull_skin") ? Id("hull_skin_thick") : id == VesselEditing.NoseId ? VesselEditing.ThickNoseId : id == DemoWorld.Plate() ? Id("titanium_plate") : 0;
    /// <summary>What thick crew walls weigh more than light ones (kg).</summary>
    static double Thicker(Plan pl) { double Of(string n) => DEFS[Id(n)].Mass; return pl.ThickPanels * (Of("hull_skin_thick") - Of("hull_skin")) + pl.ThickPlates * (Of("titanium_plate") - DEFS[DemoWorld.Plate()].Mass); }
    /// <summary>A light block stands where the plan has its thick one.</summary>
    static bool Light(int now, int want) => now != 0 && now != want && Thicker(now) == want;
    /// <summary>How near and how far from a hull's axis straight column (x, z) reaches (m).</summary>
    public static (double near, double far) Reach(RingBand b, int x, int z)
    {
        double p0 = z - b.Cx, p1 = z + 1 - b.Cx, q0 = x - b.Cy, q1 = x + 1 - b.Cy;
        double np = p0 > 0 ? p0 : p1 < 0 ? -p1 : 0, nq = q0 > 0 ? q0 : q1 < 0 ? -q1 : 0;
        return (Math.Sqrt(np * np + nq * nq), Math.Sqrt(Sq(Math.Max(Math.Abs(p0), Math.Abs(p1))) + Sq(Math.Max(Math.Abs(q0), Math.Abs(q1)))));
    }
    static int LadderState(int ladder) { var ff = DEFS[ladder].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, "south"))); }

    /// <summary>Where the methane-oxygen bulkhead goes in tanks filling the hull's layers 0 .. span - 1 (oxygen below, 3.6 kg of it a kg of
    /// methane: the oxygen tank's room, its lowest layer half plates, to the methane's as their volumes for those masses).</summary>
    public static int BestSplit(int span)
    {
        double vO = 3.6 / Propellants.Density("liquid_oxygen"), vM = 1 / Propellants.Density("liquid_methane");
        return Math.Clamp((int)Math.Round(vO / (vO + vM) * (span - 1) + .5), 1, Math.Max(1, span - 1));
    }
    /// <summary>The layers the tanks may take: below the bulkhead under the lowest deck (the crew space on top), else the whole hull.</summary>
    public static int TankSpan(BlockEntity e)
    {
        int L = Total(e), deck = -1; for (int n = 1; n < L && deck < 0; n++) if (Mark(e, n) == Deck) deck = n;
        if (deck < 0) return L;
        int b = 0; for (int n = 1; n < deck; n++) if (Mark(e, n) == Bulkhead) b = n; return b;
    }

    // ---------- building ----------
    /// <summary>Light blocks of its crew walls still to be made thick.</summary>
    static int Thin(Plan pl) { if (pl.V == null || pl.Why != null || !pl.Thick) return 0; int n = 0; foreach (var c in pl.Cells) if (Light(pl.V.Get(c.x, c.y, c.z), c.id)) n++; return n; }
    /// <summary>Planned cells now empty on its vessel (broken since it was built).</summary>
    static int Missing(Plan pl) { if (pl.V == null || pl.Why != null) return 0; int n = 0; foreach (var c in pl.Cells) if (pl.V.Get(c.x, c.y, c.z) == 0) n++;
        if (pl.HatchCorners is { } hc && pl.V.Get(hc[0].x + 1, hc[0].y, hc[0].z + 1) != Id("docking_hatch_3")) n++; // (its docking hatch broken out)
        return n; }
    static int ItemOf(int block) => GameAssets.ItemReg.Id(block == VesselEditing.NoseId ? "hull_skin" : block == VesselEditing.ThickNoseId ? "hull_skin_thick" : DEFS[block].IdName); // (the nose is made of skin panels)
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

    /// <summary>What came out goes back where there is room for it (else it drops there).</summary>
    static void GiveBack(BlockEntity e, Vessel v, int item)
    {
        foreach (var s in Stores(e, v)) for (int i = 0; i < s.Length; i++) if (s[i] is { IsEmpty: false } st && st.Item == item && st.Count < 64) { st.Count++; return; }
        foreach (var s in Stores(e, v)) for (int i = 0; i < s.Length; i++) if (s[i] is null or { IsEmpty: true }) { s[i] = new ItemStack(item, 1); return; }
        if (Entities.DropsOn) EntityRiding.DropAt(v, e.Pos.X, e.Pos.Y, e.Pos.Z, new[] { new ItemStack(item, 1) });
    }

    public override void OnTick(BlockEntity e, double dt)
    {
        if (e.Num("build") < .5) return;
        var pl = PlanOf(e); e.SetNum("total", pl.Cells.Count);
        if (pl.Why != null) { e.SetNum("build", 0); UI.Note(pl.Why, 4); return; }
        var v = pl.V; if (v.Ring == null || v.Ring.W < pl.Band.W) { v.Ring = pl.Band; v.Ver++; v.MeshByChunk = null; } v.Home = false; // its skin's curved cells can be placed now (and can't go back into the ground)
        bool use = e.Num("use_materials") > .5, only = e.Num("only") > .5; int done = (int)e.Num("done"), put = 0; // (only: its crew walls made thick, nothing else put back)
        while (done < pl.Cells.Count && put < PerTick)
        {
            var c = pl.Cells[done]; int now = v.Get(c.x, c.y, c.z); bool light = Light(now, c.id);
            if (now == 0 && !only || light)
            {
                if (use && !Take(e, v, ItemOf(c.id))) { e.SetNum("waiting", c.id); break; }
                if (use && light) GiveBack(e, v, ItemOf(now));
                var d = DEFS[c.id]; v.Set(c.x, c.y, c.z, c.id, c.st, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? new BlockEntity(default, c.id, d.State) : null); put++;
                if (c.prop >= 0 && v.Entity(c.x, c.y, c.z) is { } pe) pe.SetNum("prop", c.prop);
            }
            done++; e.SetNum("waiting", 0);
        }
        e.SetNum("done", done);
        if (put > 0) { v.Asleep = false; v.SleepT = 0; }
        if (done >= pl.Cells.Count && only)
        {
            e.SetNum("only", 0); e.SetNum("build", 0); UI.Note($"Its crew walls hold 100 bar now; {v.Name} is {Mass.Text(v.Mass)}", 5);
        }
        else if (done >= pl.Cells.Count)
        {
            if (pl.HatchCorners != null && !HatchIn(v, pl.HatchCorners)) UI.Note("The docking hatch on top did not go in (something in its way?)", 4);
            e.SetNum("build", 0); VesselEditing.Reconnect(v); EnergyNet.Changed();
            int tanks = pl.Spaces.Count(s => s.prop >= 0);
            UI.Note($"Hull built: {pl.D:0.#} m across, {pl.L} m long, {tanks} tank{(tanks == 1 ? "" : "s")}; {v.Name} is {Mass.Text(v.Mass)} (fill the tanks at their ports on the axis)", 5);
        }
    }

    /// <summary>The Docking Hatch (3 x 3) in the top cap, put as a player inside looking up would (a multiblock grows from the placed cell:
    /// each corner is tried). True when it is in (or was already).</summary>
    public static bool HatchIn(Vessel v, (int x, int y, int z)[] corners)
    {
        int id = Id("docking_hatch_3"); if (id <= 0) return false;
        var (cx, cy, cz) = corners[0]; if (v.Get(cx + 1, cy, cz + 1) == id) return true;
        bool onWas = P.on; P.on = false; // (the player can't be in the way of a block the frame puts)
        try
        {
            foreach (var (x, y, z) in corners)
            {
                if (!VesselEditing.Place(v, x, y, z, id, v.DirToWorld(new V3(0, 1, 0)), out _)) continue;
                if (VesselEditing.Parts(v, x, y, z).Count == DEFS[id].Parts.Length) return true;
                foreach (var (qx, qy, qz) in VesselEditing.Parts(v, x, y, z)) v.Set(qx, qy, qz, 0); // grew the wrong way: again
            }
            return false;
        }
        finally { P.on = onWas; }
    }

    public override void UiSet(BlockEntity e, string key, double val)
    {
        bool started = e.Num("done") > 0;
        if (key is "diameter" or "length" or "open_top" or "mark" or "nose" && started) { UI.Note("Its hull is started: the plan stays as it is (break the frame and put a new one for another)", 3); return; }
        if (key == "thick" && started && val < .5) { UI.Note("Its hull is started: thick walls stay thick (break the frame and put a new one for another)", 3); return; }
        if (key == "thick" && val > .5)
        {
            e.SetNum("thick", 1); var np = PlanOf(e); bool built = started && e.Num("done") >= np.Cells.Count; UI.Note($"Titanium walls round its crew spaces: they hold 100 bar, {Mass.Text(Thicker(np))} more{(built ? ". Changing them block for block" : "")}", 4);
            if (built && Thin(np) > 0) { e.SetNum("only", 1); e.SetNum("done", 0); e.SetNum("build", 1); } return;
        }
        if (key == "mark")
        {
            int lv = (int)Math.Round(e.Num("level")), L = Total(e);
            if (lv < 1 || lv >= L) { UI.Note($"A level is 1 to {L - 1} (m up the hull{(NoseLength(e) > 0 ? " and its nose" : "")})", 2.5); return; }
            e.SetNum("lv" + lv, val); return;
        }
        if (key == "best")
        {   // one bulkhead between oxygen and methane in the tanks' part (below a crew space's bulkhead, which stays)
            int span = TankSpan(e); if (span < 3) { UI.Note("No room for two tanks below the decks", 2.5); return; }
            for (int n = 1; n < span; n++) if (Mark(e, n) == Bulkhead) e.SetNum("lv" + n, None);
            e.SetNum("lv" + BestSplit(span), Bulkhead); return;
        }
        if (key == "build" && val > .5 && PlanOf(e).Why is string why) { UI.Note(why, 4); return; }
        if (key == "build" && val > .5 && e.Num("done") >= PlanOf(e).Cells.Count) // built: again puts back what is missing (a broken-off nose)
        {
            int gone = Missing(PlanOf(e)), thin = Thin(PlanOf(e)); e.SetNum("only", gone == 0 && thin > 0 ? 1 : 0); if (gone + thin == 0) { UI.Note("Nothing missing: it is all there", 2); return; }
            e.SetNum("done", 0);
        }
        e.SetNum(key, val);
    }

    public override string UiText(BlockEntity e, string key)
    {
        var pl = PlanOf(e); e.SetNum("total", pl.Cells.Count);
        bool use = e.Num("use_materials") > .5; int done = (int)e.Num("done");
        switch (key)
        {
            case "top_text": return pl.Hatch ? "TOP: DOCK HATCH" : pl.Nose > 0 ? "TOP: POINTED" : pl.Top ? "TOP: CAPPED" : "TOP: OPEN";
            case "thick_text": return pl.Thick ? "CREW WALLS: THICK, 100 BAR" : "CREW WALLS: LIGHT, 1.5 BAR";
            case "nose_text": return pl.Nose > 0 ? $"NOSE: {NoseFineness[Math.Clamp((int)e.Num("nose"), 0, NoseFineness.Length - 1)]:0.#} X DIA" : "NOSE: NONE";
            case "materials_text": return use ? "USE MATERIALS (CHESTS)" : "FREE (CREATIVE RULES)";
            case "build_text": return e.Num("build") > .5 ? "STOP" : done >= pl.Cells.Count && done > 0 ? (Missing(pl) > 0 ? "REPAIR" : Thin(pl) > 0 ? "THICKEN WALLS" : "BUILT") : done > 0 ? "GO ON" : "BUILD";
            case "level_text":
                int lv = (int)Math.Round(e.Num("level")); int mk = lv >= 1 && lv < pl.L + pl.Nose ? Mark(e, lv) : 0;
                return $"Level {lv}: {(mk == Deck ? "a deck" : mk == Bulkhead ? "a bulkhead" : "nothing")}";
            case "plan":
                if (pl.Band == null) return "";
                return $"{pl.D:0.#} m across, {pl.L} m long{(pl.Nose > 0 ? $" + {pl.Nose} m nose" : "")}: {pl.Band.N} panels round, {pl.Inside} cells a layer ({pl.Whole} whole)";
            case "levels":
                var dk = new List<int>(); var bh = new List<int>(); for (int n = 1; n < pl.L + pl.Nose; n++) { int m = Mark(e, n); if (m == Deck) dk.Add(n); else if (m == Bulkhead) bh.Add(n); }
                return $"Bulkheads at {(bh.Count > 0 ? string.Join(", ", bh) : "none")}. Decks at {(dk.Count > 0 ? string.Join(", ", dk) : "none")}";
            case "tanks":
                if (pl.Band == null) return "";
                var parts = pl.Spaces.Select(s => s.prop >= 0 ? $"{(s.prop == 1 ? "LOX" : "CH4")} {s.m3:N0} m3 {Mass.Text(s.m3 * Propellants.Density(TankPortBehavior.Props[s.prop]))}" : s.crew ? $"crew {s.hi - s.lo} m" : $"open {s.hi - s.lo} m");
                return "From the bottom: " + string.Join(", ", parts);
            case "best": int sp = TankSpan(e); return sp < 3 ? "" : $"Methane-oxygen at 3.6: one bulkhead at level {BestSplit(sp)} below {(sp == pl.L + pl.Nose ? "the top" : $"level {sp}")} (BEST SPLIT)";
            case "bom":
                if (pl.Band == null) return "";
                if (pl.Thick) return $"Needs {pl.Panels:N0} skin panels, {pl.ThickPanels:N0} thick, {pl.Plates:N0} plates, {pl.ThickPlates:N0} titanium, {pl.Ports} ports, {pl.Pipes} pipes, {pl.Ladders} ladders";
                return $"Needs {pl.Panels:N0} skin panels, {pl.Plates:N0} plates, {pl.Ports} tank ports, {pl.Pipes} pipes, {pl.Ladders} ladders";
            case "bom2":
                if (pl.Band == null || !use || pl.V == null) return use ? "" : "Free: creative rules (USE MATERIALS takes them from its slots and chests)";
                return $"Has {Count(e, pl.V, ItemOf(Id("hull_skin"))):N0} panels and {Count(e, pl.V, ItemOf(DemoWorld.Plate())):N0} plates{(pl.Thick ? $", {Count(e, pl.V, ItemOf(Id("hull_skin_thick"))):N0} thick, {Count(e, pl.V, ItemOf(Id("titanium_plate"))):N0} titanium" : "")} in its slots and the vessel's chests";
            case "status":
                if (pl.Why != null) return pl.Why;
                if (done >= pl.Cells.Count && done > 0) return Missing(pl) is int miss && miss > 0 ? $"Built, {miss:N0} blocks missing since: REPAIR puts them back" : Thin(pl) is int thin && thin > 0 ? $"Built, {thin:N0} blocks of its crew walls still light: THICKEN WALLS changes them" : $"Built ({pl.Cells.Count:N0} blocks): fill its tanks at their ports, engines against the frame";
                if (e.Num("waiting") > 0) return $"Waiting for {DEFS[(int)e.Num("waiting")].Name.ToLowerInvariant()}: put more in its slots or a chest";
                if (e.Num("build") > .5) return $"Building: {done:N0} of {pl.Cells.Count:N0} blocks";
                return done > 0 ? $"Stopped at {done:N0} of {pl.Cells.Count:N0} blocks" : "Ready to build (the hull goes up from the frame's top)";
        }
        return null;
    }
    public override string Describe(BlockEntity e) => UiText(e, "status") is string s ? "HULL FRAME: " + s.ToUpperInvariant() : "";
}
