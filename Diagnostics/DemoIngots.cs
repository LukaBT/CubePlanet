namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demoingots NAME: ore of any kind into one chest, ingots out of its line's last chests ----------
    // The start chest is the first of a row of chests along the walkway (z 0): an extractor set to its ore takes each kind out of the row onto a belt to its line; what no line
    // takes ends in the row's last chest. The lines (RowA north, RowB south, without the rolling mills) run away from the walkway, each with as many machines as its pace takes, at x4; coal and limestone for them come from a station at the walkway's east
    // end, power from reactors south of it all. Beside the lines small stations: plain iron, and the alloys out of ingots. One stack of every ore goes through before the world is saved, then a second one that is timed: what it
    // gave and how long it took is on the lines' signs.

    /// <summary>The lines: whose, ore blocks a second. Aluminium and titanium go slower: an ore of theirs takes some 50 times an iron ore's energy.</summary>
    static readonly (string name, double ore)[] IngotsA = { ("IRON / STEEL", .1), ("COPPER", .1), ("GOLD", .1), ("TIN", .1) }, IngotsB = { ("LEAD / SILVER", .1), ("ZINC", .1), ("NICKEL", .1), ("LITHIUM", .1), ("ALUMINIUM", .05), ("TITANIUM", .05) };
    /// <summary>Stations of one machine: what it makes, out of what.</summary>
    static readonly (string title, string block, string puts)[] SideWorks = { ("PLAIN IRON", "electric_furnace", "IRON ORE"), ("BRONZE", "smelter", "7 COPPER + 1 TIN"), ("BRASS", "smelter", "2 COPPER + 1 ZINC"), ("NICKEL STEEL", "smelter", "10 STEEL + 1 NICKEL") };

    public static int RunIngots(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"INGOTS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; P.on = false; var sw = System.Diagnostics.Stopwatch.StartNew();
        const int North = -5, South = 5, First = 7, SidePitch = 8; int It(string n) => GameAssets.ItemReg.Id(n); string Title(string item) => GameAssets.ItemReg.Get(It(item)).Name.ToUpperInvariant();

        // ----- how many machines, and so how large
        var plan = new List<(Line l, Flow f, int lx, int d)>(); double watts = 0; int sideX = 0, last = 0;
        // (copper's refiners give two things: the copper goes straight on, the anode slime to a smelter beside the line)
        Line Ends(Line l) => l.Name != "COPPER" ? l : l with { Stages = l.Stages[..^1].Append(G(new Group("chest", 1, In: "copper_ingot"))).ToArray() };
        foreach (var (row, d) in new[] { (IngotsA, -1), (IngotsB, 1) })
        {
            int lx = First; foreach (var (n, ore) in row)
            {
                var l = RowA.Concat(RowB).First(q => q.Name == n); if (l.Stages[^1].All(g => g.Block == "plate_mill")) l = l with { Stages = l.Stages[..^1] };
                l = Sized(Ends(l), ore, null, out var fl); if (n == "COPPER") { var r = IndustryBehavior.RecipesOf(Id("smelter")).First(q => q.In.Length == 1 && q.In[0].item == It("anode_slime")); fl.Out["gold_ingot"] = fl.Out["copper_ingot"] * r.Out[0].count / r.In[0].count; } // (a copper ingot leaves one anode slime)
                plan.Add((l, fl, lx, d)); watts += fl.Watts; last = Math.Max(last, lx); lx += 2 * Width(l) + 4;
            }
            if (d > 0) sideX = lx;
        }
        const double ReactorW = 33e6; int reactors = (int)Math.Ceiling(watts * 1.1 / ReactorW), deepA = 4 * plan.Where(q => q.d < 0).Max(q => q.l.Stages.Length), deepB = 4 * plan.Where(q => q.d > 0).Max(q => q.l.Stages.Length), powerZ = South + deepB + 22, powerX = 20, head = last + 6;
        int xa = -12, xb = Math.Max(Math.Max(head + 10, sideX + SidePitch * SideWorks.Length + 2), powerX + 12 * reactors), za = North - deepA - 8, zb = powerZ + 16;
        if (!LevelSite(xa, xb, za, zb, out var spot)) { Console.WriteLine("INGOTS no dry, level place"); return 1; }

        // ----- the row of chests
        Superline(1, last + 2, -1, 0, 0); int east = Math.Max(head + 6, sideX + SidePitch * SideWorks.Length); // (the cables to all of it a block under the floor)
        Superline(0, east, -2, North + 1, North + 1); Superline(0, east, -2, South - 2, South - 1); Superline(0, 0, -2, North + 1, South - 1); Superline(0, 1, -2, 0, 0); Superline(head + 6, head + 6, -2, North + 1, South - 1);
        for (int x = 1; x <= last + 2; x += 2) { PutAt(x, 0, 0, "chest", "south"); if (x <= last) Extract(x + 1, 0, 0, "east"); }
        var start = E(1, 0, 0).Inv("slots");

        // ----- the lines
        var built = new List<Built>(); var branches = new List<CoalBranch>();
        foreach (var (l, _, lx, d) in plan)
        {
            int zb0 = d < 0 ? North : South; string dir = d < 0 ? "north" : "south"; BuildMetalLine(l, lx, zb0, d, built, true); Superline(lx, lx, -2, zb0 - d, zb0); for (int x = lx - 1; x < lx + 2 * Width(l); x++) if (x != lx) { PutAt(x, -1, zb0, "concrete_grey"); PutAt(x, -1, zb0 + d, "concrete_grey"); }
            Array.Clear(E(lx, 0, zb0).Inv("slots"));
            Extract(lx, 0, d, dir, l.Ore); if (d < 0) Superline(lx, lx, -1, -1, -1); else PutAt(lx + 1, 0, 1, Super); // (south of the row the coal's chests are under it)
            for (int z = 2 * d; z != zb0; z += d) PutAt(lx, 0, z, "conveyor_belt", dir);
            if (l.Name == "COPPER")
            {
                int S = l.Stages.Length, zs = zb0 + d * 4 * (S - 1), xs = lx - 2; Superline(xs, lx - 1, -1, zs, zs); Superline(xs, xs, -1, zs + d, zs + d); Extract(lx - 1, 0, zs, "west", "anode_slime"); PutAt(xs, 0, zs, "smelter", "west"); E(xs, 0, zs).SetNum("boost", 2); Extract(xs, 0, zs + d, dir);
                for (int z = zs + 2 * d; z != zs + 4 * d; z += d) PutAt(xs, 0, z, "conveyor_belt", dir); PutAt(xs, 0, zs + 4 * d, "chest", "south"); built[^1].Products.Add((xs, zs + 4 * d));
            }
            int col = lx - 2; for (int k = 0; k < l.Stages.Length; k++) { var tops = l.Stages[k].Where(g => g.Top != null).ToList(); if (tops.Count == 0) continue; var items = tops.SelectMany(g => g.Top.Select(t => t.item)).Distinct().ToList(); branches.Add(new CoalBranch { Line = l.Name, Filter = items.Count == 1 ? items[0] : null, Lx = lx, Zm = zb0 + d * (4 * k + 2), D = d, Col = col, N = tops.Sum(g => g.N) }); col -= 2; }
        }
        // (on cable: under its row and every branch of it)
        Superline(branches.Min(b => b.Col) - 1, head + 6, -2, 1, 1); foreach (var b in branches) Superline(b.Col, b.Col, -2, b.D < 0 ? 0 : 1, b.D < 0 ? 1 : 2); Superline(head + 6, head + 6, -2, 0, 2); BuildSupply(branches, head, 27);
        // (iron takes four times the coal of all the others together, more than the row under the walkway brings meanwhile: its chests begin with enough for two stacks, and fill up again after)
        foreach (var b in branches.Where(b => b.Line == "IRON / STEEL"))
        {
            foreach (var e in BlockStates.entities.Values.Where(e => BEH[e.BlockId] is ExtractorBehavior && e.Pos.Y == y0 + 2 && e.Pos.Z == z0 + b.Zm && e.Pos.X > x0 + b.Col && e.Pos.X < x0 + b.Lx + 2 * b.N)) { e.SetNum("limit", 1024); if (e.Pos.X >= x0 + b.Lx) e.SetNum("keep", 128); } // (each leaves its own smelter some limestone)
            E(b.Col, 1, b.Zm).SetNum("limit", 256); for (int i = 0; i < b.N; i++) { var top = E(b.Lx + 2 * i, 2, b.Zm).Inv("slots"); Array.Clear(top); for (int k = 0; k < 20; k++) top[k] = new ItemStack(It(k < 16 ? "coal" : "crushed_limestone"), 64); }
        }

        // ----- the stations: a chest, its machine, a chest
        // (letters of half a block, a sign for each line, on boards behind them as wide as they are; the lowest at y)
        void Sign(int x, int y, int z, string facing, params string[] lines)
        {
            var (nx, nz) = facing switch { "north" => (0, -1), "south" => (0, 1), "west" => (-1, 0), _ => (1, 0) }; double size = Math.Min(.5, 7 / (lines.Max(l => l.Length) * .75)); int half = (int)Math.Ceiling(lines.Max(l => l.Length) * size * .75 / 2 - .5);
            for (int k = 0; k < lines.Length; k++)
            {
                string l = lines[k]; int yk = y + lines.Length - 1 - k; if (l.Length > SignBehavior.MaxChars) throw new InvalidOperationException("a sign too long: " + l);
                for (int a = -half; a <= half; a++) Cell(x - nx + (nx == 0 ? a : 0), yk, z - nz + (nz == 0 ? a : 0), Id("concrete_white")); Put(x, yk, z, "sign", facing); var e = E(x, yk, z); e.Text = l; e.SetNum("size", Math.Max(size / .52, l.Length * size * .75 / .86));
            }
        }
        for (int i = 0; i < SideWorks.Length; i++)
        {
            var (title, block, puts) = SideWorks[i]; int x = sideX + SidePitch * i; Superline(x, x, -1, South, South + 3); Superline(x, x, -2, South - 1, South); PutAt(x, 0, South, "chest", "north"); Extract(x, 0, South + 1, "south", limit: 32); PutAt(x, 0, South + 2, block, "west"); if (block == "smelter") E(x, 0, South + 2).SetNum("boost", 2); Extract(x, 0, South + 3, "south"); PutAt(x, 0, South + 4, "chest", "south");
            Sign(x, 1, South - 1, "north", title, puts);
        }

        // ----- power
        int bx = x0, bz = z0; x0 += powerX; z0 += powerZ; var rs = PowerRow(reactors); x0 = bx; z0 = bz; Superline(0, powerX, -2, powerZ + 8, powerZ + 9); Superline(powerX - 6, powerX - 6, -2, powerZ + 8, powerZ + 9); Superline(0, 0, -2, South - 1, powerZ + 8);
        int far = powerX + 12 * (reactors - 1); Superline(far, east + 1, -2, powerZ + 8, powerZ + 9); Superline(east, east + 1, -2, South - 2, powerZ + 9); // (a cable takes 100 MW: round both ends, two wide)
        foreach (var e in BlockStates.entities.Values) if (BEH[e.BlockId] is BatteryBehavior) e.SetNum("energy", EnergyRules.Kwh(400) * .95);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir; Kinetics.Clock = 300;
        Console.WriteLine($"INGOTS built at {spot.Lat * 57.3:0.0}, {spot.Lon * 57.3:0.0} ({spot.Biome}): {built.Sum(b => b.Machines.Count(m => m.block != "chest"))} machines in {built.Count} lines, {reactors} reactors for {watts / 1e6:0} MW, {BlockStates.entities.Count} block entities, {xb - xa + 1} x {zb - za + 1} m, {sw.ElapsedMilliseconds} ms");

        // ----- a stack of these ores into the start chest: what comes out of each line, and when
        int tick = 0; void Tick() { BlockActions.Tick(.1); WaterSim.WaterStep(); tick++; }
        Dictionary<string, int> Made(Built b) { var m = new Dictionary<string, int>(); foreach (var (x, z) in b.Products) foreach (var s in E(x, 0, z).Inv("slots")) if (s is { IsEmpty: false }) { string n = GameAssets.ItemReg.Get(s.Item).IdName; m[n] = m.GetValueOrDefault(n) + s.Count; } return m; }
        Dictionary<Built, (double first, double all, Dictionary<string, int> made)> Through(IEnumerable<Built> lines)
        {
            var of = lines.ToList(); foreach (var b in of) foreach (var (x, z) in b.Products) Array.Clear(E(x, 0, z).Inv("slots")); int si = 0; foreach (var b in of) start[si++] = new ItemStack(It(b.L.Ore), 64); int t0 = tick, still = 0;
            var res = of.ToDictionary(b => b, b => (first: 0.0, all: 0.0, made: new Dictionary<string, int>())); var had = of.ToDictionary(b => b, b => 0);
            while (still < 6000 && tick - t0 < 72000)
            {
                Tick(); still++; if (tick % 10 == 0) foreach (var b in of) { var m = Made(b); int n = m.Values.Sum(); if (n == had[b]) continue; still = 0; had[b] = n; double t = (tick - t0) / 10.0; res[b] = (res[b].first > 0 ? res[b].first : t, t, m); }
                if ((tick - t0) % 6000 == 0) Console.WriteLine($"  {(tick - t0) / 600} min: {string.Join(", ", of.Select(b => $"{b.L.Ore} {had[b]}"))} ({sw.Elapsed.TotalSeconds:0} s)");
            }
            return res;
        }
        for (int i = 0; i < 600; i++) Tick(); // (the concentrators drink, the reactors warm up)
        string Time(double s) => $"{(int)Math.Round(s) / 60}:{(int)Math.Round(s) % 60:00}"; string All(Dictionary<string, int> m) => string.Join(", ", m.OrderByDescending(q => q.Value).Select(q => $"{q.Value} {Title(q.Key)}"));
        foreach (string q in (Environment.GetEnvironmentVariable("CP_NET") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {   // (what is at a cell after a minute with ore in the start chest)
            if (start[0] == null) { int k = 0; foreach (var b in built) start[k++] = new ItemStack(It(b.L.Ore), 64); for (int i = 0; i < 600; i++) Tick(); }
            var c = q.Split(',').Select(int.Parse).ToArray(); var p = At(c[0], c[1], c[2]); Console.WriteLine($"NET {q}: {DEFS[p.Id]?.IdName} {(EnergyNet.IsCable(p.Id) ? EnergyNet.DescribeCable(p) : BlockStates.entities.TryGetValue(p.Key, out var pe) ? BEH[pe.BlockId].Describe(pe) + " holds " + string.Join(" / ", pe.Inventories.Select(v => v.Key + ": " + Holds(v.Value))) : "")}");
        }
        // (the small stations meanwhile: three batches each, taken out again)
        string[][] feeds = { new[] { "3 iron_ore" }, new[] { "21 copper_ingot", "3 tin_ingot" }, new[] { "6 copper_ingot", "3 zinc_ingot" }, new[] { "30 steel_ingot", "3 nickel_ingot" } };
        for (int i = 0; i < SideWorks.Length; i++) for (int k = 0; k < feeds[i].Length; k++) { var c = feeds[i][k].Split(' '); E(sideX + SidePitch * i, 0, South).Inv("slots")[k] = new ItemStack(It(c[1]), int.Parse(c[0])); }
        var runs = Through(built); for (int i = 0; i < SideWorks.Length; i++) { var got = E(sideX + SidePitch * i, 0, South + 4).Inv("slots"); Console.WriteLine($"INGOTS station {SideWorks[i].title}: {string.Join(" + ", feeds[i])} -> {Holds(got)}"); Array.Clear(got); }
        foreach (var b in built) Console.WriteLine($"INGOTS first stack of {b.L.Ore}: {All(runs[b].made)}, all out after {Time(runs[b].all)}"); runs = Through(built);
        if (Environment.GetEnvironmentVariable("CP_ALONE") is { Length: > 0 } al) foreach (var b in built.Where(b => al.Split(',').Contains(b.L.Ore))) { var r = Through(new[] { b })[b]; Console.WriteLine($"INGOTS alone: {b.L.Ore}: {All(r.made)}, first after {Time(r.first)}, all after {Time(r.all)}"); }
        var rep = new System.Text.StringBuilder("INGOTS one stack (64) of each ore, all put in at once:\n");
        foreach (var (l, fl, _, _) in plan)
        {
            var b = built.First(q => q.L == l); var r = runs[b]; rep.Append($"  {l.Ore}: {All(r.made)}; the first after {Time(r.first)}, all after {Time(r.all)}; at the row's end {E(last + 2, 0, 0).Inv("slots").Where(s => s is { IsEmpty: false } && s.Item == It(l.Ore)).Sum(s => s.Count)}\n      planned {string.Join(", ", fl.Out.Select(o => $"{o.Value * 64 / Rate(l.Name):0} {o.Key}"))}, {fl.Watts / 1e6:0.0} MW; machines {string.Join(", ", l.Stages.SelectMany(s => s).Where(g => g.Block != "chest").Select(g => $"{g.N} {g.Block}"))}\n");
            // with one machine of each kind: its slowest step for all batches, the others' first ones before it
            foreach (int boost in new[] { 0, 2 }) { double Sec(string block, ProcRecipe q) { int id = Id(block); var e = new BlockEntity(default, id, DEFS[id].State); e.SetNum("boost", boost); return IndustryBehavior.Pace(e, q).time; } var st = fl.Steps.Select(s => (s.block, one: Sec(s.block, s.recipe), all: Sec(s.block, s.recipe) * s.batches * 64)).ToList(); var slow = st.MaxBy(s => s.all); rep.Append($"      one machine of each at x{IndustryBehavior.Boosts[boost]:0}: about {(slow.all + st.Where(s => s != slow).Sum(s => s.one)) / 60:0} min ({string.Join(", ", st.Select(s => $"{s.block} {s.all / 60:0.0}"))})\n"); }
        }
        if (Environment.GetEnvironmentVariable("CP_WHERE") is { Length: > 0 } wh) foreach (var b in built.Where(b => b.L.Ore == wh))
        {
            foreach (var (x, z, block, _) in b.Machines) rep.Append($"  WHERE {block} {x},{z}: {E(x, 0, z).Num("batches"):0} batches, in {Holds(E(x, 0, z).Inv("input"))}, out {Holds(E(x, 0, z).Inv("output"))}; over it {(BlockStates.entities.TryGetValue(At(x, 2, z).Key, out var top) && top.Inv("slots") != null ? Holds(top.Inv("slots").Where(s => s is { IsEmpty: false }).GroupBy(s => s.Item).Select(g => new ItemStack(g.Key, g.Sum(s => s.Count))).ToArray()) : "-")}\n");
            for (int k = 0; k <= b.L.Stages.Length; k++) { rep.Append($"  WHERE bus {k}:"); for (int x = b.X; BlockStates.entities.TryGetValue(At(x, 0, b.Zb + b.D * 4 * k).Key, out var c) && c.Inv("slots") != null; x += 2) rep.Append($" [{Holds(c.Inv("slots"))}]"); rep.Append('\n'); }
        }
        foreach (var e in BlockStates.entities.Values.Where(e => BEH[e.BlockId] is IndustryBehavior && e.Num("status") > 1)) rep.Append($"  NOT RUNNING {DEFS[e.BlockId].IdName} at {e.Pos.X - x0}, {e.Pos.Y - y0}, {e.Pos.Z - z0}: {BEH[e.BlockId].Describe(e)}\n");
        rep.Append($"  {BEH[rs[0].BlockId].Describe(rs[0])}");

        // ----- as the player finds it: nothing in the last chests, the signs
        foreach (var b in built)
        {
            foreach (var (x, z) in b.Products) Array.Clear(E(x, 0, z).Inv("slots")); foreach (var (x, z, block, _) in b.Machines) if (block == "ore_concentrator") Array.Clear(E(x, 2, z).Inv("slots"));
            int d = b.D; string to = d < 0 ? "south" : "north", away = d < 0 ? "north" : "south"; var r = runs[b]; var m = plan.First(q => q.l == b.L).f.Out.Select(q => new KeyValuePair<string, int>(q.Key, (int)Math.Round(q.Value * 64 / Rate(b.L.Name)))).OrderByDescending(q => q.Value).ToList(); // (what the recipes give for a stack: a few pieces always wait in the machines for the next one)
            string Short(string item) => Title(item).Replace(" INGOT", "").Replace(" BAR", ""); Sign(b.X + 4, 0, b.Zb - d, to, $"64 {Title(b.L.Ore).Split(" (")[0]}", string.Join(", ", m.Select(q => $"{q.Value} {Short(q.Key)}")), $"IN {Math.Round(r.all / 60):0} MIN");
            Sign((b.Products.Min(q => q.x) + b.Products.Max(q => q.x)) / 2, 1, b.Products[0].z + d, away, string.Join(" + ", m.Select(q => Short(q.Key))));
        }
        for (int i = 0; i < 27; i++) { E(head + 4, -1, -1).Inv("slots")[i] = new ItemStack(It("coal_ore"), 64); E(head + 4, -1, 1).Inv("slots")[i] = new ItemStack(It("coral_sand"), 64); }
        Sign(0, 1, 0, "west", "PUT ORE", "IN HERE"); Sign(last + 2, 1, 1, "south", "WHAT NO LINE TAKES");
        PutAt(-2, 0, -3, "chest", "south"); var more = E(-2, 0, -3).Inv("slots"); var ores = plan.Select(q => q.l.Ore).ToArray(); for (int i = 0; i < 27; i++) more[i] = new ItemStack(It(ores[i % ores.Length]), 64); Sign(-2, 1, -2, "south", "MORE ORE");
        foreach (var (x, z) in new[] { (powerX - 6, powerZ - 8), (powerX + 12 * (reactors - 1), powerZ - 8) }) Sign(x, 0, z, "north", "POWER: KEEP OFF", "RADIATION");
        for (int i = 0; i < ores.Length; i++) { var to = i < PlayerInventory.Hotbar.Length ? PlayerInventory.Hotbar : PlayerInventory.Main; to[i % PlayerInventory.Hotbar.Length] = new ItemStack(It(ores[i]), 64); } PlayerInventory.Selected = 0; Posts(xa + 2, xb - 2, za + 2, zb - 2, 12);
        Eyes("ingots", ("all", -20, 34, -46, 40, 0, 0), ("start", -6, 2, 3, 2, 1, 0), ("row", 24, 4, -3, 44, 0, 1), ("line", First + 3, 2, 2, First + 4, 1, -8), ("ends", First + 12, 4, North - deepA - 6, First + 10, 0, North - deepA + 4), ("side", sideX + 10, 3, -4, sideX + 10, 0, 6), ("power", 10, 20, powerZ - 24, 40, 0, powerZ));
        return Finish(folder, name, rep.ToString(), -4, 0, 6, 0, 0, false);
    }
    static double Rate(string line) => IngotsA.Concat(IngotsB).First(q => q.name == line).ore;
}
