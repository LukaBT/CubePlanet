namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- the metal works' coal and limestone supply (built by --demometals, or added to a saved one by --demoaddcoal) ----------
    // A station at the east end of the walkway, flush with the floor (y -1): a chest of coal ore -> extractor -> jaw crusher (48 coal a block;
    // its tailings go up into a chest on top) -> extractor (coal only) -> chest -> extractor -> the head of the supply row; a chest of coral ->
    // extractor -> jaw crusher (crushed limestone) -> extractor -> the head too. The supply row runs west under the walkway (z 1): chests at odd
    // x joined by extractors, each with a coal generator under it. For every machine row that takes coal or limestone from chests on top,
    // a branch: an extractor out of the row (coal, limestone or both), a belt up out of the floor in the gap west of the line and along it to
    // the row, a chest, an extractor lifting into a chest at the top chests' height, extractors on to the first top chest, and extractors
    // between the top chests (leaving 16 in each for its machine). Copper cables bring those extractors power from the machines. When the
    // top chests are full, everything backs up and the crushers wait.
    sealed class CoalBranch { public string Line, Filter; public int Lx, Zm, D, Col, N; }
    static List<CoalBranch> CoalBranches()
    {
        var res = new List<CoalBranch>(); const int Gap = 3;
        void Row(Line[] row, int zb, int d)
        {
            int cx = 0;
            foreach (var l in row)
            {
                int lx = cx + 1, col = lx - 2;
                for (int k = 0; k < l.Stages.Length; k++)
                {
                    var tops = l.Stages[k].Where(g => g.Top != null).ToList(); if (tops.Count == 0) continue;
                    var items = tops.SelectMany(g => g.Top.Select(t => t.item)).Distinct().ToList();
                    res.Add(new CoalBranch { Line = l.Name, Filter = items.Count == 1 ? items[0] : null, Lx = lx, Zm = zb + d * (4 * k + 2), D = d, Col = col, N = tops.Sum(g => g.N) });
                    col -= 2; // a second branch for the same line uses the next gap column
                }
                cx += Span(l) + Gap;
            }
        }
        Row(RowA, -2, -1); Row(RowB, 2, 1);
        return res;
    }
    /// <summary>Builds the supply (site origin set, chunks loaded); fills its station chests; returns the station's entities for the report.</summary>
    static (BlockEntity coalOre, BlockEntity coral, BlockEntity coalCrusher, BlockEntity limeCrusher, List<CoalBranch> branches) BuildCoalLine()
    {
        int It(string n) => GameAssets.ItemReg.Id(n); var (xa, xb, za, zb) = MetalsBox();
        void Gen(int x, int y, int z) { BlockStates.entities.Remove(At(x, y, z).Key); Cell(x, y, z, 0); Put(x, y, z, "coal_generator", "north"); E(x, y, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64); }
        void PutAt(int x, int y, int z, string b, string facing = null) { BlockStates.entities.Remove(At(x, y, z).Key); Cell(x, y, z, 0); Put(x, y, z, b, facing); }
        void Ex(int x, int y, int z, string facing, string filter = null, double keep = 0)
        { PutAt(x, y, z, "extractor", facing); if (filter != null) E(x, y, z).SetNum("filter", It(filter)); if (keep > 0) E(x, y, z).SetNum("keep", keep); }
        // ----- the station (x 107..111, lanes z -1 and 1, y -1), a small generator floor under it (y -2)
        int head = 107; // the supply row's first chest (odd x, lane 1)
        for (int z = -1; z <= 1; z++) for (int x = head; x <= head + 4; x++) Gen(x, -2, z);
        PutAt(head + 4, -1, -1, "chest", "south"); var ore = E(head + 4, -1, -1); for (int i = 0; i < 27; i++) ore.Inv("slots")[i] = new ItemStack(It("coal_ore"), 64);
        Ex(head + 3, -1, -1, "west"); PutAt(head + 2, -1, -1, "jaw_crusher", "south"); var cc = E(head + 2, -1, -1);
        Ex(head + 2, 0, -1, "up", "tailings"); PutAt(head + 2, 1, -1, "chest", "south");
        Ex(head + 1, -1, -1, "west", "coal"); PutAt(head, -1, -1, "chest", "south"); Ex(head, -1, 0, "south"); // coal -> the row's head (lane 1)
        PutAt(head + 4, -1, 1, "chest", "south"); var coral = E(head + 4, -1, 1); for (int i = 0; i < 27; i++) coral.Inv("slots")[i] = new ItemStack(It("dead_coral_block"), 64);
        Ex(head + 3, -1, 1, "west"); PutAt(head + 2, -1, 1, "jaw_crusher", "south"); var lc = E(head + 2, -1, 1);
        Ex(head + 1, -1, 1, "west"); PutAt(head, -1, 1, "chest", "south");
        // ----- the supply row under the walkway, west to the last branch
        var branches = CoalBranches(); int west = branches.Min(b => b.Col);
        var feeds = branches.Select(b => b.Col).ToHashSet();
        for (int x = head - 2; x >= west; x -= 2) PutAt(x, -1, 1, "chest", "south");
        for (int x = head - 1; x > west; x -= 2) { Ex(x, -1, 1, "west", keep: feeds.Contains(x + 1) ? 16 : 0); Gen(x, -2, 1); }
        // ----- a branch to every row that takes coal / limestone
        foreach (var b in branches)
        {
            int d = b.D, c = b.Col;
            // out of the row: north (row A) from lane 0 onto lane -1, or south (row B) from z 2; then a belt up out of the floor
            int ez = d < 0 ? 0 : 2; Ex(c, -1, ez, d < 0 ? "north" : "south", b.Filter); E(c, -1, ez).SetNum("limit", 256); Gen(c, -2, ez); // stops at 256 waiting at the row
            string dir = d < 0 ? "north" : "south";
            int z0 = ez + d; PutAt(c, -1, z0, "conveyor_belt", dir); // under the floor
            if (d < 0) { z0 += d; PutAt(c, -1, z0, "conveyor_belt", dir); } // row A: lane -1, then z -2
            for (int z = z0 + d; z != b.Zm; z += d) PutAt(c, 0, z, "conveyor_belt", dir); // up onto the floor (the belt under climbs) and along the gap
            // chest -> up -> chest at the top chests' height -> on to the first top chest
            PutAt(c, 0, b.Zm, "chest", "south"); Ex(c, 1, b.Zm, "up"); E(c, 1, b.Zm).SetNum("limit", 64); PutAt(c, 2, b.Zm, "chest", "south");
            for (int x = c + 1; x < b.Lx; x += 2) { Ex(x, 2, b.Zm, "east"); E(x, 2, b.Zm).SetNum("limit", 64); if (x + 1 < b.Lx) PutAt(x + 1, 2, b.Zm, "chest", "south"); }
            // power for those extractors: cables down to the first machine
            for (int x = c + 1; x <= b.Lx - 1; x++) PutAt(x, 1, b.Zm, "copper_cable");
            PutAt(b.Lx - 1, 0, b.Zm, "copper_cable");
            // between the top chests: extractors filling each up to 64, cables under them to the machines
            for (int i = 0; i + 1 < b.N; i++) { int x = b.Lx + 2 * i + 1; Ex(x, 2, b.Zm, "east"); E(x, 2, b.Zm).SetNum("limit", 64); PutAt(x, 1, b.Zm, "copper_cable"); PutAt(x, 0, b.Zm, "copper_cable"); }
        }
        return (ore, coral, cc, lc, branches);
    }

    public static int RunAddCoal(string name, double secs)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"DEMOWORLD no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        var (xa, xb, za, zb) = MetalsBox();
        if (!FindBigSite(xa, xb, za, zb)) { Console.WriteLine("DEMOWORLD could not find the metal works' site"); return 1; }
        WorldSave.ResetWorldState(); WorldSave.LoadInto(w.Folder);
        foreach (var ch in chunks.Values.ToArray()) ChunkGenerator.Ensure(ch);
        if (!BlockStates.entities.TryGetValue(At(1, 0, -2).Key, out var oreChest) || oreChest.Inv("slots") == null)
        { Console.WriteLine("DEMOWORLD this world has no metal works where --demometals builds it: not touching it"); return 1; }
        if (BlockStates.entities.ContainsKey(At(107, -1, 1).Key)) { Console.WriteLine("DEMOWORLD this world already has the coal supply: not touching it"); return 1; }
        int It(string n) => GameAssets.ItemReg.Id(n);
        int Coal(ItemStack[] inv) => inv?.Where(s => s is { IsEmpty: false } && s.Item == It("coal")).Sum(s => s.Count) ?? 0;
        int Lime(ItemStack[] inv) => inv?.Where(s => s is { IsEmpty: false } && s.Item == It("crushed_limestone")).Sum(s => s.Count) ?? 0;
        string Tops(CoalBranch b) { int c = 0, l = 0; for (int i = 0; i < b.N; i++) if (BlockStates.entities.TryGetValue(At(b.Lx + 2 * i, 2, b.Zm).Key, out var t)) { c += Coal(t.Inv("slots")); l += Lime(t.Inv("slots")); } return $"{c} coal, {l} limestone"; }
        var branchesBefore = CoalBranches(); string before = string.Join("; ", branchesBefore.Select(b => $"{b.Line} (z {b.Zm}) {Tops(b)}"));
        // the generator floors burned their coal at the old 800 E a piece (some lines are out): top every coal generator up to 64 (with
        // 17,100 E a piece that lasts about a day of running); the supply line keeps the machines' own coal coming
        int gensTotal = 0, gensEmpty = 0; long coalAdded = 0;
        foreach (var g in BlockStates.entities.Values.ToArray())
        {
            if (BEH[g.BlockId] is not CoalGeneratorBehavior || g.Inv("fuel") is not { } fuel) continue;
            gensTotal++; int have = fuel[0] is { IsEmpty: false } fs && fs.Item == It("coal") ? fs.Count : 0; if (have == 0 && g.Num("burn") <= 0) gensEmpty++;
            if (fuel[0] is { IsEmpty: false } other && other.Item != It("coal")) continue;
            coalAdded += 64 - have; fuel[0] = new ItemStack(It("coal"), 64);
        }
        Console.WriteLine($"COAL generators: {gensTotal}, {gensEmpty} of them had run out; topped up with {coalAdded} coal");
        var (ore, coral, cc, lc, branches) = BuildCoalLine();
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();
        Console.WriteLine($"COAL built: {branches.Count} branches; top chests before: {before}");
        var sw = System.Diagnostics.Stopwatch.StartNew(); int ticks = (int)(secs * 10);
        for (int i = 0; i < ticks; i++)
        {
            BlockActions.Tick(.1); WaterSim.WaterStep();
            if ((i + 1) % 3000 == 0) Console.WriteLine($"  {(i + 1) / 10} s ({sw.ElapsedMilliseconds / (double)(i + 1):0.0} ms a tick): coal crusher {cc.Num("batches"):0}, limestone crusher {lc.Num("batches"):0}");
        }
        string report = $"COAL after {secs:0} s: coal crusher {cc.Num("batches"):0} batches, limestone crusher {lc.Num("batches"):0}; coal ore left {ore.Inv("slots").Where(s => s is { IsEmpty: false }).Sum(s => s.Count)}, coral left {coral.Inv("slots").Where(s => s is { IsEmpty: false }).Sum(s => s.Count)}\n" +
                        string.Join("\n", branches.Select(b => $"  {b.Line} (z {b.Zm}, {b.Filter ?? "coal + limestone"}): top chests {Tops(b)}; first machine: {BEH[E(b.Lx, 0, b.Zm).BlockId].Describe(E(b.Lx, 0, b.Zm))}"));
        return Finish(w.Folder, name, report, 104, 0, 109, -1, -1, false);
    }
}
