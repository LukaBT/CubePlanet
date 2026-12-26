namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --demoaddhall NAME [--demosecs S]: adds an assembly hall to a saved metal works world, south of the factory's east end ----------
    // Conveyor belts bring it the metal works' products: an extractor at the end of the iron line's product chests (steel plates and rods),
    // the copper line's (copper ingots, and the gold from its anode slime) and the gold line's onto a belt along the factory's north wall,
    // down its east side and through a hole in its south wall; the lead line's silver comes along the south side. In the hall the belt ends in
    // a chest at the head of a row of chests joined by extractors (flowing west, leaving 8 of each item in a chest that feeds a machine).
    // Machines stand north and south of the row in the order their parts are made: each takes from the chest in front of it and puts what
    // it makes into a chest that an extractor empties into the row further on, so later machines get it:
    //   rod mill (copper rods) | assembler: liquid tank walls
    //   assembler: copper coils | assembler: circuit boards
    //   assembler: extractors | assembler: ore concentrators
    //   assembler: smelters | assembler: gas tanks
    // Parts (copper rods, coils, circuit boards) go back into the row; finished things stay in their machine's own chest (when it is full only that
    // machine stops), and what no machine took ends in the last chests of the row. Coal generators under the floor.
    public static int RunAddHall(string name, double secs)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"DEMOWORLD no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        var (xa, xb, za, zb) = MetalsBox();
        if (!FindBigSite(xa, xb, za, zb)) { Console.WriteLine("DEMOWORLD could not find the metal works' site"); return 1; }
        const int HallChests = 2 * 4 + 1 + 12; // the row: a hub, 4 pairs of machine chests, 12 storage chests
        int hx1 = xb, hx0 = xb - 2 - 2 * (HallChests - 1) - 3, hz0 = zb + 1, hz1 = zb + 12; // the hall: east end, south of the factory, as long as its row
        LoadBox(hx0 - 4, hx1 + 4, -8, 30, hz0 - 2, hz1 + 4);
        WorldSave.ResetWorldState(); WorldSave.LoadInto(w.Folder);
        foreach (var ch in chunks.Values.ToArray()) ChunkGenerator.Ensure(ch);
        if (!BlockStates.entities.TryGetValue(At(1, 0, -2).Key, out var oreChest) || oreChest.Inv("slots") == null)
        { Console.WriteLine("DEMOWORLD this world has no metal works where --demometals builds it: not touching it"); return 1; }
        int HubX = xb - 2, Zb = hz0 + 3;
        if (BlockStates.entities.ContainsKey(At(HubX, 0, Zb).Key)) { Console.WriteLine("DEMOWORLD this world already has the assembly hall: not touching it"); return 1; }
        int stone = Id("stone_bricks"); int It(string n) => GameAssets.ItemReg.Id(n);
        // where the metal works' lines are (the same arithmetic as RunMetals)
        const int Gap = 3; var lineX = new Dictionary<string, (int lx, int zb, int d, int S, int n)>();
        { int cx = 0; foreach (var l in RowA) { lineX[l.Name] = (cx + 1, -2, -1, l.Stages.Length, l.Stages[^1].Sum(g => g.N)); cx += Span(l) + Gap; } }
        { int cx = 0; foreach (var l in RowB) { lineX[l.Name] = (cx + 1, 2, 1, l.Stages.Length, l.Stages[^1].Sum(g => g.N)); cx += Span(l) + Gap; } }
        (int x, int z) LastProduct(string line) { var L = lineX[line]; return (L.lx + 2 * (L.n - 1), L.zb + L.d * 4 * L.S); }

        // ----- the hall's ground (cleared, walled like the gas yard; the factory's south wall is its north side)
        for (int y = -6; y <= 24; y++) for (int z = hz0; z <= hz1; z++) for (int x = hx0; x <= hx1; x++)
                {
                    bool edge = x == hx0 || x == hx1 || z == hz1;
                    Cell(x, y, z, y <= -1 || (edge && y <= 1) ? stone : 0);
                }
        int belts = 0;
        void Belt(int x, int z, string facing) { Cell(x, 0, z, 0); Put(x, 0, z, "conveyor_belt", facing); belts++; }
        void Ex(int x, int y, int z, string facing, string filter = null, double keep = 0)
        { Put(x, y, z, "extractor", facing); if (filter != null) E(x, y, z).SetNum("filter", It(filter)); if (keep > 0) E(x, y, z).SetNum("keep", keep); }
        void Pickup(int x, int z, string facing, string filter = null)
        {   // an extractor at a line's product chests, with a coal generator under it (it stands outside the line's generator floor)
            Ex(x, 0, z, facing, filter); BlockStates.entities.Remove(At(x, -1, z).Key); Cell(x, -1, z, 0);
            Put(x, -1, z, "coal_generator", "north"); E(x, -1, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64);
        }
        // ----- belts from the metal works
        int beltX = xb - 2, northZ = za + 2; // along the north wall (z = za + 2), down the east side (x = xb - 2)
        var iron = LastProduct("IRON / STEEL"); var copper = LastProduct("COPPER"); var gold = LastProduct("GOLD"); var lead = LastProduct("LEAD / SILVER");
        for (int x = iron.x; x < beltX; x++) Belt(x, northZ, "east");
        for (int z = northZ; z < Zb; z++) Belt(beltX, z, "south");
        Pickup(iron.x, iron.z - 1, "north"); // steel plates and rods
        for (int z = iron.z - 2; z > northZ; z--) Belt(iron.x, z, "north");
        Pickup(copper.x, copper.z - 1, "north"); for (int z = copper.z - 2; z > northZ; z--) Belt(copper.x, z, "north"); // copper ingots (+ slime gold)
        Pickup(gold.x, gold.z - 1, "north"); for (int z = gold.z - 2; z > northZ; z--) Belt(gold.x, z, "north"); // gold
        int southZ = lead.z + 2;
        Pickup(lead.x, lead.z + 1, "south", "silver_ingot"); // the silver only (the lead stays)
        for (int x = lead.x; x < beltX; x++) Belt(x, southZ, "east");
        Cell(beltX, 1, zb, 0); // the belt runs through the factory's south wall (laying it cleared the bottom block)
        // ----- the hall: a row of chests flowing west from the hub (the belt's end)
        string[] north = { "copper_rod", "copper_coil", "extractor", "smelter" }, south = { "tank_wall", "circuit_board", "ore_concentrator", "tank" };
        var parts = new HashSet<string> { "copper_rod", "copper_coil", "circuit_board" }; // what goes back into the row for later machines; the rest stays in its own chest
        int machines = north.Length, chestsN = HallChests; // + 12 storage chests at the end (what no machine took)
        int X(int i) => HubX - 2 * i;
        for (int z = hz0 + 1; z <= hz0 + 5; z++) for (int x = X(chestsN - 1) - 1; x <= HubX + 1; x++)
            { Put(x, -1, z, "coal_generator", "north"); E(x, -1, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64); }
        for (int i = 0; i < chestsN; i++) Put(X(i), 0, Zb, "chest", "south");
        var feeds = new HashSet<int>(); var asmRecipes = IndustryBehavior.RecipesOf(Id("assembler")).ToList();
        var made = new List<(string what, BlockEntity e)>();
        void Machine(int k, int side, string what)
        {   // side -1: north of the row, +1: south; it takes from chest 2k+1 and gives into chest 2k+2 (one step further west)
            int x = X(2 * k + 1), zm = Zb + 2 * side, zx = Zb + side; string toward = side < 0 ? "north" : "south", back = side < 0 ? "south" : "north";
            feeds.Add(2 * k + 1);
            Ex(x, 0, zx, toward); // row -> machine
            string block = what.EndsWith("_rod") ? "plate_mill" : "assembler";
            Put(x, 0, zm, block, back); var m = E(x, 0, zm);
            if (block == "assembler") { int ri = asmRecipes.FindIndex(r => r.Out[0].item == It(what)); m.SetNum("recipe", ri); } else m.SetNum("rods", 1);
            Ex(x - 1, 0, zm, "west"); Put(x - 2, 0, zm, "chest", "south"); // machine -> its chest
            if (parts.Contains(what)) Ex(x - 2, 0, zx, back); // a part: the chest is emptied into the row further on
            made.Add((what, m));
        }
        for (int k = 0; k < machines; k++) { Machine(k, -1, north[k]); Machine(k, 1, south[k]); }
        for (int i = 0; i + 1 < chestsN; i++) Ex(X(i) - 1, 0, Zb, "west", keep: feeds.Contains(i) ? 8 : 0);
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();
        Console.WriteLine($"HALL built: {belts} conveyor belts, {made.Count} machines, {chestsN} chests in the row");
        var sw = System.Diagnostics.Stopwatch.StartNew(); int ticks = (int)(secs * 10);
        for (int i = 0; i < ticks; i++)
        {
            BlockActions.Tick(.1); WaterSim.WaterStep();
            if ((i + 1) % 3000 == 0) Console.WriteLine($"  {(i + 1) / 10} s ({sw.ElapsedMilliseconds / (double)(i + 1):0.0} ms a tick): " + string.Join(", ", made.Select(m => $"{m.what} {m.e.Num("batches"):0}")));
        }
        var stock = new Dictionary<string, int>();
        for (int i = 2 * machines + 1; i < chestsN; i++) foreach (var s in E(X(i), 0, Zb).Inv("slots")) if (s is { IsEmpty: false }) { string n = GameAssets.ItemReg.Get(s.Item)?.IdName ?? "?"; stock[n] = stock.GetValueOrDefault(n) + s.Count; }
        var products = made.Where(m => !parts.Contains(m.what)).Select(m => $"{E(m.e.Pos.X - x0 - 2, 0, m.e.Pos.Z - z0).Inv("slots").Where(s => s is { IsEmpty: false }).Sum(s => s.Count)} {m.what}");
        string report = $"HALL after {secs:0} s:\n  made: " + string.Join(", ", made.Select(m => $"{m.what} {m.e.Num("batches"):0} batches")) +
                        "\n  products in their chests: " + string.Join(", ", products) +
                        "\n  in the last chests: " + (stock.Count == 0 ? "nothing yet" : string.Join(", ", stock.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {kv.Key}"))) +
                        "\n  " + string.Join("\n  ", made.Where(m => m.e.Num("status") != 0).Select(m => $"{m.what}: {BEH[m.e.BlockId].Describe(m.e)}"));
        string Desc(int x, int z) => BlockStates.entities.TryGetValue(At(x, 0, z).Key, out var de) ? $"{DEFS[de.BlockId].IdName}: {BEH[de.BlockId].Describe(de)}" : $"nothing ({DEFS[At(x, 0, z).Id]?.IdName})";
        report += $"\n  iron pickup {Desc(iron.x, iron.z - 1)}\n  iron products chest: {Holds(E(iron.x, 0, iron.z).Inv("slots"))}\n  belt at the start {Desc(iron.x, northZ)}\n  belt at the corner {Desc(beltX, northZ)}" +
                  $"\n  belt before the hub {Desc(beltX, Zb - 1)}\n  hub: {Holds(E(HubX, 0, Zb).Inv("slots"))}\n  silver pickup {Desc(lead.x, lead.z + 1)}" +
                  $"\n  row chests (slots used of 27): {string.Join(" ", Enumerable.Range(0, chestsN).Select(i => E(X(i), 0, Zb).Inv("slots").Count(s => s is { IsEmpty: false })))}" +
                  "" +
                  "";
        { int CoalIn(ItemStack[] inv) => inv?.Where(s => s is { IsEmpty: false } && s.Item == It("coal")).Sum(s => s.Count) ?? 0; var L = lineX["IRON / STEEL"];
          int gens = 0, gensCoal = 0; for (int k = 0; k <= 4 * L.S; k++) for (int x = L.lx - 1; x <= L.lx + 20; x++) if (BlockStates.entities.TryGetValue(At(x, -1, L.zb + L.d * k).Key, out var g) && g.Inv("fuel") != null) { gens++; gensCoal += CoalIn(g.Inv("fuel")); }
          int topCoal = 0; for (int i = 0; i < 10; i++) if (BlockStates.entities.TryGetValue(At(L.lx + 2 * i, 2, -12).Key, out var tc)) topCoal += CoalIn(tc.Inv("slots"));
          var sm = E(L.lx, 0, -12); report += $"\n  IRON LINE: {gens} generators hold {gensCoal} coal; smelter top chests {topCoal} coal; first smelter: {BEH[sm.BlockId].Describe(sm)}; ore left: {Holds(E(L.lx, 0, -2).Inv("slots"))}"; }
        return Finish(w.Folder, name, report, X(3), hz0 + 7, X(3), 1, Zb, false);
    }
}
