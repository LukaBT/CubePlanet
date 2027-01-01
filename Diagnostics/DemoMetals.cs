namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demometals NAME [--demosecs S]: a metal works with one balanced production line for every metal ----------
    // Each line takes one ore chest and ends in a row of product chests; its stages are sized from the recipe times so that every stage keeps
    // up with the one before it (one jaw crusher per line sets the pace). Stages hand their products on through a "bus": a row of chests
    // joined by extractors (pushing east), with an extractor from every chest into the machine beside it and one from every machine into the
    // next bus. Concentrators share a water cell (kept full by a spring under it) at their backs and put their tailings into a chest on top;
    // smelters, refiners and electrolysis cells get their coal / limestone from a chest on top. A floor of coal generators under each line
    // powers it. Two rows of lines face a walkway: the ore chests are along it.
    sealed record Group(string Block, int N, string In = null, string Out = null, (string item, int stacks)[] Top = null, bool Rods = false);
    sealed record Line(string Name, string Ore, Group[][] Stages);
    static Group[] G(params Group[] g) => g;
    static readonly (string, int)[] CoalTop = { ("coal", 26) }, CoalLime = { ("coal", 20), ("crushed_limestone", 7) };
    static readonly Line[] RowA =
    {
        new("IRON / STEEL", "iron_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 11, Out: "iron_concentrate")), G(new Group("smelter", 10, Top: CoalLime)),
                                                 G(new Group("refiner", 7)), G(new Group("plate_mill", 4), new Group("plate_mill", 1, Rods: true)) }),
        new("COPPER", "copper_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "copper_concentrate")), G(new Group("smelter", 2, Top: CoalTop)),
                                             G(new Group("refiner", 8)), G(new Group("smelter", 1, In: "anode_slime"), new Group("chest", 1, In: "copper_ingot")) }),
        new("GOLD", "gold_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "gold_concentrate")), G(new Group("smelter", 4)) }),
        new("TIN", "tin_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "tin_concentrate")), G(new Group("smelter", 3, Top: CoalTop)) }),
        new("ALUMINIUM", "bauxite", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 10, Out: "alumina")), G(new Group("electrolysis_cell", 12, Top: CoalTop)) }),
    };
    static readonly Line[] RowB =
    {
        new("LEAD / SILVER", "lead_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "lead_concentrate")), G(new Group("smelter", 4, Top: CoalTop)), G(new Group("refiner", 5)) }),
        new("ZINC", "zinc_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "zinc_concentrate")), G(new Group("refiner", 4)) }),
        new("NICKEL", "nickel_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "nickel_concentrate")), G(new Group("smelter", 2, Top: CoalTop)), G(new Group("refiner", 5)) }),
        new("LITHIUM", "lithium_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 8, Out: "lithium_concentrate")), G(new Group("electrolysis_cell", 2)) }),
        new("TITANIUM", "ilmenite_ore", new[] { G(new Group("jaw_crusher", 1)), G(new Group("ore_concentrator", 10, Out: "titanium_concentrate")), G(new Group("refiner", 8, Top: CoalTop)) }),
    };
    static int Width(Line l) => l.Stages.Max(s => s.Sum(g => g.N));
    static int Span(Line l) => 2 * Width(l) + 1; // x cells: one free column each side of the machines (water cells / walls)

    /// <summary>The metal works' footprint (walls included), around the site origin: row A runs north of the walkway (z < 0), row B south.</summary>
    static (int xa, int xb, int za, int zb) MetalsBox()
    {
        const int Gap = 3;
        int wa = RowA.Sum(Span) + Gap * (RowA.Length - 1), wb = RowB.Sum(Span) + Gap * (RowB.Length - 1), width = Math.Max(wa, wb);
        int da = RowA.Max(l => 4 * l.Stages.Length) + 2, db = RowB.Max(l => 4 * l.Stages.Length) + 2;
        return (-4, width + 3, -da - 4, db + 4);
    }
    sealed class Built { public Line L; public int X, Zb, D; public List<(int x, int z, string block, Group g)> Machines = new(); public List<(int x, int z)> Products = new(); public int OreX, OreZ; }

    public static int RunMetals(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOWORLD a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        const int Gap = 3; var (xa, xb, za, zb) = MetalsBox();
        if (!FindBigSite(xa, xb, za, zb)) { Console.WriteLine("DEMOWORLD no building site near spawn"); return 1; }
        int stone = Id("stone_bricks"), glass = Id("glass"); int It(string n) => GameAssets.ItemReg.Id(n);
        for (int y = -6; y <= 40; y++) for (int z = za; z <= zb; z++) for (int x = xa; x <= xb; x++)
                {
                    bool edge = x == xa || x == xb || z == za || z == zb;
                    Cell(x, y, z, y <= -1 || (edge && y <= 1) ? stone : 0);
                }
        var built = new List<Built>();
        void BuildLine(Line l, int lx, int zb0, int d) => BuildMetalLine(l, lx, zb0, d, built, false);
        int cx = 0; foreach (var l in RowA) { BuildLine(l, cx + 1, -2, -1); cx += Span(l) + Gap; }
        cx = 0; foreach (var l in RowB) { BuildLine(l, cx + 1, 2, 1); cx += Span(l) + Gap; }
        BuildCoalLine(); // coal and limestone for the machines that burn / use them, from a station at the walkway's east end
        // hotbar
        string[] give = { "multimeter", "jaw_crusher", "ore_concentrator", "smelter", "refiner", "electrolysis_cell", "plate_mill", "extractor", "chest" };
        for (int i = 0; i < give.Length; i++) PlayerInventory.Hotbar[i] = new ItemStack(It(give[i]), give[i] == "multimeter" ? 1 : 64);
        PlayerInventory.Selected = 0; WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir;
        Console.WriteLine($"METALWORKS built: {built.Sum(b => b.Machines.Count(m => m.block != "chest"))} machines in {built.Count} lines, {BlockStates.entities.Count} block entities, footprint {xb - xa + 1} x {zb - za + 1}");
        var sw = System.Diagnostics.Stopwatch.StartNew(); int ticks = (int)(secs * 10);
        for (int i = 0; i < ticks; i++)
        {
            BlockActions.Tick(.1); WaterSim.WaterStep();
            if ((i + 1) % 600 == 0) Console.WriteLine($"  {(i + 1) / 10} s simulated ({sw.ElapsedMilliseconds / (double)(i + 1):0.0} ms a tick)");
        }
        // report: what each line made and how busy its stages are
        var rep = new System.Text.StringBuilder($"METALWORKS after {secs:0} s ({sw.Elapsed.TotalSeconds:0} s to simulate):\n");
        foreach (var b in built)
        {
            var made = new Dictionary<string, int>();
            foreach (var (x, z) in b.Products) foreach (var s in E(x, 0, z).Inv("slots")) if (s is { IsEmpty: false }) { string n = GameAssets.ItemReg.Get(s.Item)?.IdName ?? "?"; made[n] = made.GetValueOrDefault(n) + s.Count; }
            var stages = b.Machines.Where(m => m.block != "chest").GroupBy(m => m.block + (m.g.In != null ? "(" + m.g.In + ")" : "")).Select(gr =>
            {
                var es = gr.Select(m => E(m.x, 0, m.z)).ToList();
                return $"{gr.Key} x{es.Count}: {es.Sum(e => e.Num("batches")):0} batches, working {es.Count(e => e.Num("status") == 0)}, idle {es.Count(e => e.Num("status") == 1)}, other {es.Count(e => e.Num("status") > 1)}" +
                       (es.FirstOrDefault(e => e.Num("status") > 1) is { } st ? $" (e.g. {BEH[st.BlockId].Describe(st)})" : "") +
                       (es.FirstOrDefault(e => e.Num("status") == 1) is { } id ? $" (an idle one holds: {Holds(id.Inv("input"))}; out: {Holds(id.Inv("output"))})" : "");
            });
            rep.Append($"  {b.L.Name}: ore left {E(b.OreX, 0, b.OreZ).Inv("slots").Where(s => s is { IsEmpty: false }).Sum(s => s.Count)}; made {(made.Count == 0 ? "nothing yet" : string.Join(", ", made.Select(kv => $"{kv.Value} {kv.Key}")))}\n");
            foreach (var s in stages) rep.Append($"      {s}\n");
            for (int k = 1; k < b.L.Stages.Length; k++)
            {
                int z = b.Zb + b.D * 4 * k; var all = new List<ItemStack>();
                for (int n = 0; BlockStates.entities.TryGetValue(At(b.X + 2 * n, 0, z).Key, out var c) && c.Inv("slots") != null; n++) all.AddRange(c.Inv("slots").Where(s => s is { IsEmpty: false }));
                var per = new List<int>(); for (int n = 0; BlockStates.entities.TryGetValue(At(b.X + 2 * n, 0, z).Key, out var c) && c.Inv("slots") != null; n++) per.Add(c.Inv("slots").Where(s => s is { IsEmpty: false }).Sum(s => s.Count));
                rep.Append($"      bus {k}: {Holds(all.GroupBy(s => s.Item).Select(gr => new ItemStack(gr.Key, gr.Sum(s => s.Count))).ToArray())} (per chest {string.Join(" ", per)})\n");
            }
        }
        // the player stands on the walkway at the west end, looking east along it
        return Finish(folder, name, rep.ToString().TrimEnd(), 0, 0, 40, 0, 0, false);
    }

    /// <summary>A line of the metal works: its ore chest at (lx, 0, zb0), its stages one after the other along z (d). Its power: coal generators under it, or (grid) a floor of cable, its machines set to x4.</summary>
    static void BuildMetalLine(Line l, int lx, int zb0, int d, List<Built> built, bool grid)
    {
        int It(string n) => GameAssets.ItemReg.Id(n); string Facing(int s) => s < 0 ? "north" : "south";
        var b = new Built { L = l, X = lx, Zb = zb0, D = d }; built.Add(b);
        int S = l.Stages.Length, w = Width(l);
        // power: coal generators under the whole line
        for (int k = 0; k <= 4 * S; k++) for (int x = lx - 1; x <= lx + 2 * w - 1; x++)
            {
                int z = zb0 + d * k; Cell(x, -1, z, 0); if (grid) { if (x == lx || k % 4 <= 1 || k % 4 == 3 && l.Stages[k / 4].Any(g => g.Block == "chest")) Put(x, -1, z, "superconductor_cable"); else Cell(x, -1, z, Id("stone_bricks")); continue; } // (under the chests' extractors and the machines, one along the line; what touches a machine has its power)
                Put(x, -1, z, "coal_generator", "north"); E(x, -1, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64);
            }
        int Bus(int k) => zb0 + d * 4 * k;
        void Chest(int x, int z) { if (!BlockStates.entities.ContainsKey(At(x, 0, z).Key)) Put(x, 0, z, "chest", "south"); }
        void Ex(int x, int y, int z, string facing, string filter = null) { Put(x, y, z, "extractor", facing); if (filter != null) E(x, y, z).SetNum("filter", It(filter)); }
        // bus 0: the ore chest
        Chest(lx, Bus(0)); var ore = E(lx, 0, Bus(0)).Inv("slots"); for (int i = 0; i < (grid ? 3 : 20); i++) ore[i] = new ItemStack(It(l.Ore), 64);
        b.OreX = lx; b.OreZ = Bus(0);
        for (int k = 0; k < S; k++)
        {
            int zIn = Bus(k) + d, zM = Bus(k) + 2 * d, zOut = Bus(k) + 3 * d, zNext = Bus(k + 1);
            var slots = l.Stages[k].SelectMany(g => Enumerable.Repeat(g, g.N)).ToList();
            bool conc = slots.Any(g => g.Block == "ore_concentrator");
            for (int i = 0; i < slots.Count; i++)
            {
                var g = slots[i]; int x = lx + 2 * i;
                Chest(x, Bus(k)); Ex(x, 0, zIn, Facing(d), g.In);
                if (g.Block == "chest") Chest(x, zM);
                else if (g.Block == "ore_concentrator")
                {   // back to the shared water cell: even slots face west (water east of them), odd slots face east (water west)
                    Put(x, 0, zM, g.Block, i % 2 == 0 ? "west" : "east");
                    Ex(x, 1, zM, "up", "tailings"); Put(x, 2, zM, "chest", "south");
                }
                else { Put(x, 0, zM, g.Block, d < 0 ? "south" : "north"); if (g.Rods) E(x, 0, zM).SetNum("rods", 1); }
                if (g.Top != null)
                {
                    Ex(x, 1, zM, "down"); Put(x, 2, zM, "chest", "south"); var top = E(x, 2, zM).Inv("slots"); int s = 0;
                    foreach (var (item, n) in g.Top) for (int j = 0; j < (grid ? Math.Min(n, 4) : n); j++) top[s++] = new ItemStack(It(item), 64);
                }
                Ex(x, 0, zOut, Facing(d), g.Out); Chest(x, zNext);
                if (grid && g.Block != "chest") E(x, 0, zM).SetNum("boost", 2); b.Machines.Add((x, zM, g.Block, g));
            }
            if (conc) for (int i = 0; i < slots.Count; i += 2)
                {   // between slot i and i + 1: a water pipe both backs take from, down into a water cell in the floor that a spring under it keeps full
                    int x = lx + 2 * i + 1;
                    BlockStates.entities.Remove(At(x, -1, zM).Key); Cell(x, -1, zM, 0); Cell(x, -2, zM, Water, 8);
                    Cell(x, -3, zM, 0); Put(x, -3, zM, "spring", "up"); E(x, -3, zM).SetNum("rate", 1);
                    Put(x, -1, zM, "liquid_pipe"); Put(x, 0, zM, "liquid_pipe");
                }
        }
        // every bus: chests joined by extractors, pushing from the machines that fill it toward the ones it feeds (machines start at the
        // west end: east when the next stage is wider, west when it is narrower). Each link leaves 8 items in a chest that feeds a machine
        // and passes only the surplus on. The last bus (products) just fills up from its east end.
        int Count(int k) => k < 0 ? 1 : k >= S ? 0 : l.Stages[k].Sum(g => g.N);
        for (int k = 0; k <= S; k++)
        {
            int z = Bus(k), n = 0; while (BlockStates.entities.TryGetValue(At(lx + 2 * n, 0, z).Key, out var c) && c.Inv("slots") != null) n++;
            bool east = k == S || Count(k) >= Count(k - 1);
            for (int i = 0; i + 1 < n; i++)
            {
                int src = east ? i : i + 1; Ex(lx + 2 * i + 1, 0, z, east ? "east" : "west");
                if (k < S && src < Count(k)) E(lx + 2 * i + 1, 0, z).SetNum("keep", 8);
                if (k < S) E(lx + 2 * i + 1, 0, z).SetNum("limit", 64); // (what is waiting waits at the start of the row, not all of it at the last machine)
            }
            if (k == S) for (int i = 0; i < n; i++) b.Products.Add((lx + 2 * i, z));
        }
    }

    static string Holds(ItemStack[] inv) => inv == null ? "-" : string.Join(" ", inv.Where(s => s is { IsEmpty: false }).Select(s => $"{s.Count} {GameAssets.ItemReg.Get(s.Item)?.IdName}")) is { Length: > 0 } t ? t : "nothing";

    /// <summary>Like FindSite, for a bigger footprint (x xa..xb, z za..zb): a spot near spawn with no water in it, its chunks loaded.</summary>
    static bool FindBigSite(int xa, int xb, int za, int zb)
    {
        V3 c = new(C.x, C.y, C.z), up = M.Nrm(c); V3 g = c;
        for (int i = 0; i < 400 && GetAt(g.X - up.X * .5, g.Y - up.Y * .5, g.Z - up.Z * .5) == 0; i++) g -= up;
        bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; int sx = PX, sy = PY, sz = PZ; Band B = bands[bi];
        var offs = new List<(int, int)>(); for (int oz = -160; oz <= 160; oz += 32) for (int ox = -160; ox <= 160; ox += 32) offs.Add((ox, oz));
        offs.Sort((p, q) => (p.Item1 * p.Item1 + p.Item2 * p.Item2).CompareTo(q.Item1 * q.Item1 + q.Item2 * q.Item2));
        (int, int, int)? fallback = null;
        foreach (var (ox, oz) in offs)
        {
            x0 = sx + ox; z0 = sz + oz;
            if (x0 + xa - 8 < 0 || z0 + za - 8 < 0 || ((x0 + xb + 8) >> 5) >= B.fc || ((z0 + zb + 8) >> 5) >= B.fc) continue;
            var col = ColsOf(B, f, x0 >> 5, z0 >> 5); y0 = (int)Math.Floor(R + col.h[(x0 & 31) + 32 * (z0 & 31)] - B.inner + .5);
            LoadBox(xa - 2, xb + 2, -8, 42, za - 2, zb + 2);
            fallback ??= (x0, y0, z0);
            bool wet = false;
            for (int y = -4; y <= 30 && !wet; y++) for (int z = za - 2; z <= zb + 2 && !wet; z++) for (int x = xa - 2; x <= xb + 2; x++) if (Blk(bi, f, x0 + x, y0 + y, z0 + z) == Water) { wet = true; break; }
            if (!wet) { Console.WriteLine($"DEMOWORLD site {ox}, {oz} from spawn (dry)"); return true; }
        }
        if (fallback is not { } fb) return false;
        (x0, y0, z0) = fb; LoadBox(xa - 2, xb + 2, -8, 42, za - 2, zb + 2);
        Console.WriteLine("DEMOWORLD no dry site: building at spawn behind a wall"); return true;
    }
    static void LoadBox(int xa, int xb, int ya, int yb, int za, int zb)
    {
        Band B = bands[bi];
        for (int cy = (y0 + ya) >> 5; cy <= (y0 + yb) >> 5; cy++) for (int cz = (z0 + za) >> 5; cz <= (z0 + zb) >> 5; cz++) for (int cx = (x0 + xa) >> 5; cx <= (x0 + xb) >> 5; cx++)
                {
                    if (cx < 0 || cz < 0 || cy < 0 || cx >= B.fc || cz >= B.fc || cy >= B.rows / CS) continue;
                    long k = ck(bi, f, cx, cy, cz);
                    if (!chunks.TryGetValue(k, out var ch)) { ch = new Chunk { key = k, band = bi, face = f, cx = cx, cy = cy, cz = cz }; AddChunk(ch); }
                    ChunkGenerator.Ensure(ch);
                }
    }
}
