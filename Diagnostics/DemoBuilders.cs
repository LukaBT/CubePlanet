namespace CubePlanet;

public static partial class DemoWorld
{
    // ---------- --makestructures FOLDER: the structures a builder offers in every world (Assets/structures: its folders buildings and vessels), and --demobuilders NAME: the ready-made world where builders put them up ----------
    /// <summary>The buildings, each built once round (0, 0, 0) by a player's rules, its floor on y 0.</summary>
    static readonly (string name, Action build)[] Buildings = { ("Small House", () => House(Way)), ("Watchtower", Watchtower), ("Greenhouse", Greenhouse), ("Workshop", Workshop), ("Launch Pad", LaunchPad), ("Solar Field", SolarField), ("Stone Bridge", StoneBridge) };
    /// <summary>The vessels: ready-made ones of the creative window (Hangar).</summary>
    static readonly string[] SavedShips = { "Car", "Helicopter", "Jet", "Motorboat", "Lander", "Booster Rocket", "Crew Rocket", "Airship", "Starship" };

    /// <summary>A block put down as by a player who looks that way.</summary>
    internal delegate void Placer(int x, int y, int z, string block, string look = "north", bool upper = false);
    static void Way(int x, int y, int z, string b, string look = "north", bool upper = false)
    {
        var p = At(x, y, z); var (ax, up, az) = p.Axes(); V3 to = look switch { "south" => az, "east" => ax, "west" => ax * -1, "up" => up, "down" => up * -1, _ => az * -1 }; if (!BlockActions.Place(p, Id(b), to, out string why, upper)) throw new InvalidOperationException($"{b} at {x}, {y}, {z}: {why}");
    }
    /// <summary>A wooden house of 9 x 7 m on a stone floor, under a red roof.</summary>
    internal static void House(Placer put)
    {
        for (int x = 0; x < 9; x++) for (int z = 0; z < 7; z++) { put(x, 0, z, "stone_bricks"); if (x is 0 or 8 || z is 0 or 6) for (int y = 1; y < 4; y++) if (!(x == 4 && z == 6 && y < 3)) put(x, y, z, x is 0 or 8 && z is 0 or 6 ? "oak_log" : y == 2 && (x is 2 or 6 || z is 2 or 4) ? "glass" : "oak_planks"); }
        for (int k = 0; k < 4; k++) for (int x = -1; x <= 9; x++) { put(x, 4 + k, k - 1, "roof_red_stairs", "south"); put(x, 4 + k, 7 - k, "roof_red_stairs"); if (k == 3) put(x, 7, 3, "oak_planks"); } for (int k = 1; k < 4; k++) for (int z = k; z <= 6 - k; z++) { put(0, 3 + k, z, "oak_planks"); put(8, 3 + k, z, "oak_planks"); }
        put(4, 1, 6, "oak_door"); put(2, 1, 1, "chest", "south"); put(6, 1, 2, "red_bed"); put(3, 1, 1, "bookshelf", "south"); put(7, 1, 4, "table"); put(7, 1, 5, "chair", "south"); put(1, 1, 5, "furnace", "west"); put(4, 3, 3, "sea_lantern");
    }
    /// <summary>A tower of stone with a ladder in it, a platform on top under a roof.</summary>
    static void Watchtower()
    {
        const int T = 12; for (int y = 0; y <= T; y++) for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) { bool edge = x is 0 or 4 || z is 0 or 4, corner = x is 0 or 4 && z is 0 or 4; if (y == 0 || edge && !(x == 2 && z == 4 && y is 1 or 2)) Way(x, y, z, corner ? "cobblestone" : edge && y % 4 == 3 && (x == 2 || z == 2) ? "glass" : "stone_bricks"); }
        for (int x = -1; x < 6; x++) for (int z = -1; z < 6; z++) { if (!(x == 2 && z == 1)) { if (At(x, T, z).Id == 0) Way(x, T, z, "oak_planks"); } bool rim = x is -1 or 5 || z is -1 or 5; if (rim) Way(x, T + 1, z, "oak_fence"); if (x is -1 or 5 && z is -1 or 5) for (int y = 2; y < 4; y++) Way(x, T + y, z, "oak_fence"); }
        for (int y = 1; y <= T; y++) Way(2, y, 1, "ladder"); for (int k = 0; k < 4; k++) for (int x = k - 2; x < 7 - k; x++) for (int z = k - 2; z < 7 - k; z++) { bool n = z == k - 2, s = z == 6 - k, w = x == k - 2, e = x == 6 - k; if (n || s || w || e) Way(x, T + 4 + k, z, "roof_grey_stairs", n ? "south" : s ? "north" : w ? "east" : "west"); } Way(2, T + 8, 2, "sea_lantern"); Way(2, 1, 4, "oak_door");
    }
    /// <summary>Glass over four beds of wheat, a way between them.</summary>
    static void Greenhouse()
    {
        for (int x = 0; x < 11; x++) for (int z = 0; z < 8; z++)
        {
            bool edge = x is 0 or 10 || z is 0 or 7, post = x is 0 or 5 or 10 && z is 0 or 7; Way(x, 0, z, edge || z is 3 or 4 || x == 5 ? "stone_bricks" : "farmland"); if (edge) for (int y = 1; y < 4; y++) if (!(x == 10 && z is 3 or 4 && y < 3)) Way(x, y, z, post ? "oak_log" : "glass"); if (!edge && At(x, 0, z).Id == Id("farmland")) Way(x, 1, z, z < 3 ? "wheat" : "carrots"); Way(x, 4, z, x is 0 or 5 or 10 || z is 0 or 7 ? "oak_planks" : "glass");
        }
        Way(5, 3, 1, "sea_lantern"); Way(5, 3, 6, "sea_lantern"); Way(5, 1, 1, "chest", "south");
    }
    /// <summary>A hall of concrete with machines in it and a battery.</summary>
    static void Workshop()
    {
        for (int x = 0; x < 13; x++) for (int z = 0; z < 9; z++) { bool edge = x is 0 or 12 || z is 0 or 8; Way(x, 0, z, "concrete_dark"); if (edge) for (int y = 1; y < 5; y++) if (!(x is >= 5 and <= 7 && z == 8 && y < 4)) Way(x, y, z, y == 3 && x % 3 != 0 && z is 0 or 8 || y == 3 && z % 3 != 0 && x is 0 or 12 ? "glass" : "concrete_white"); Way(x, 5, z, "concrete_slab"); }
        foreach (var (m, x) in new[] { ("jaw_crusher", 2), ("smelter", 5), ("refiner", 8), ("assembler", 10) }) { Way(x, 1, 2, m, "north"); Way(x + 1, 1, 2, "chest", "south"); } for (int x = 2; x < 11; x++) Way(x, 1, 1, "copper_cable"); Way(1, 1, 1, "battery"); Way(1, 1, 7, "workbench"); Way(2, 1, 7, "anvil"); Way(11, 1, 7, "charger"); foreach (int x in new[] { 3, 9 }) Way(x, 4, 4, "sea_lantern");
    }
    /// <summary>Eleven metres of pad on a concrete foot, lamps at its corners: a rocket goes one block higher on it.</summary>
    static void LaunchPad() { for (int x = 0; x < 13; x++) for (int z = 0; z < 13; z++) { bool rim = x is 0 or 12 || z is 0 or 12; Way(x, 0, z, rim ? "concrete_grey" : "launch_pad"); if (x is 0 or 12 && z is 0 or 12) { for (int y = 1; y < 4; y++) Way(x, y, z, "lamp_post"); Way(x, 4, z, "sea_lantern"); } } }
    /// <summary>Four large solar panels on a battery, cables between them.</summary>
    static void SolarField() { for (int x = 0; x < 11; x++) for (int z = 0; z < 9; z++) Way(x, 0, z, "concrete_slab"); foreach (int x in new[] { 2, 8 }) foreach (int z in new[] { 1, 6 }) Way(x, 1, z, "solar_panel_large"); for (int z = 0; z < 9; z++) Way(5, 1, z, z == 4 ? "battery" : "copper_cable"); foreach (int z in new[] { 1, 6 }) foreach (int x in new[] { 4, 6 }) if (At(x, 1, z).Id == 0) Way(x, 1, z, "copper_cable"); }
    /// <summary>Seventeen metres of bridge, three arches, four wide.</summary>
    static void StoneBridge()
    {
        int High(int x) => x < 4 ? x / 2 + 1 : x > 12 ? (16 - x) / 2 + 1 : 3; for (int x = 0; x < 17; x++) for (int z = 0; z < 4; z++) { int h = High(x); for (int y = 0; y < h; y++) if (y == h - 1 || x is 0 or 1 or 5 or 11 or 15 or 16) Way(x, y, z, y == h - 1 ? "stone_bricks" : "cobblestone"); if (z is 0 or 3) Way(x, h, z, x is 0 or 5 or 11 or 16 ? "stone_bricks" : "oak_fence"); if (z is 0 or 3 && x is 5 or 11) Way(x, h + 1, z, "sea_lantern"); }
    }

    /// <summary>All of them built, saved into a folder and taken away again.</summary>
    public static int MakeStructures(string folder)
    {
        World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false; GameMode.Begin(false); if (!LevelSite(-16, 30, -30, 16, out _)) { Console.WriteLine("STRUCTURES no level place"); return 1; }
        void To(string kind) { Blueprint.Own = Path.Combine(folder, kind); Directory.CreateDirectory(Blueprint.Own); foreach (string f in Directory.GetFiles(Blueprint.Own, "*.structure")) File.Delete(f); Blueprint.Forget(); } Blueprint.ReadyRoot = null; To("buildings"); void Clear() { for (int x = -14; x <= 28; x++) for (int z = -28; z <= 14; z++) for (int y = 0; y <= 30; y++) if (At(x, y, z).Id != 0) { BlockStates.entities.Remove(At(x, y, z).Key); Cell(x, y, z, 0); } BlockStates.entities.Clear(); }
        foreach (var (name, build) in Buildings) { Clear(); build(); var b = Blueprint.Of(name, At(0, 0, 0), -6, 26, 0, 28, -6, 13, true, out string why); if (b == null) { Console.WriteLine($"STRUCTURES {name}: {why}"); return 1; } b.Save(); Console.WriteLine($"STRUCTURES {name}: {b.Blocks} blocks, {b.W} x {b.H} x {b.L} m, {Mass.Text(b.Kg)}, {new FileInfo(b.File).Length:N0} bytes"); } Clear();
        To("vessels"); V3 up = M.Nrm(At(0, 0, 0).Center); foreach (string name in SavedShips) { Vessels.Clear(); GasRooms.Reset(); var v = Hangar.Raw(Hangar.Find(name), up, M.Nrm(At(0, 0, 0).Axes().z) * -1)[0]; var b = Blueprint.Of(name, v, out string why); if (b == null) { Console.WriteLine($"STRUCTURES {name}: {why}"); return 1; } b.Save(); Console.WriteLine($"STRUCTURES {name}: {b.Blocks} blocks, {b.W} x {b.H} x {b.L} m, {Mass.Text(b.Kg)}, {new FileInfo(b.File).Length:N0} bytes"); }
        return 0;
    }

    // ---------- the world ----------
    /// <summary>The builders along the walk, from left to right: what each builds, by how many drones, and whether it is at it when one comes.</summary>
    static readonly (string what, int drones, bool on, string[] says)[] Plots =
    {
        ("Workshop", 8, false, new[] { "WORKSHOP" }), ("Watchtower", 4, false, new[] { "WATCHTOWER" }), ("Small House", 2, true, new[] { "A HOUSE" }), ("Crew Rocket", 4, true, new[] { "A ROCKET" }), ("Car", 2, false, new[] { "A CAR" }), ("Helicopter", 2, false, new[] { "HELICOPTER" }), ("Starship", 16, true, new[] { "A STARSHIP" }), ("Greenhouse", 4, false, new[] { "GREENHOUSE" }),
    };
    public static int RunBuilders(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"BUILDERS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; P.on = false; GameMode.Begin(true); int It(string n) => GameAssets.ItemReg.Id(n);
        // how wide each needs its place, and where the one that begins in the middle stands
        var l = Plots.Select(q => (q, b: Blueprint.Whole(q.what) ?? throw new InvalidOperationException("no structure " + q.what))).ToList(); const int Gap = 5, Line = -4; var mid = new List<int>(); int at = 0; foreach (var (_, b) in l) { int w = Math.Max(b.W, 13); mid.Add(at + w / 2); at += w + Gap; } int shift = (mid[2] + mid[3]) / 2; for (int i = 0; i < mid.Count; i++) mid[i] -= shift; int left = mid[0] - 46, right = mid[^1] + 26, back = Line - 6 - l.Max(q => q.b.L);
        if (!LevelSite(left, right, back - 4, 14, out var spot)) { Console.WriteLine("BUILDERS no level place"); return 1; } for (int x = left; x <= right; x++) for (int z = back - 4; z <= 14; z++) if (z < Line - 1 || z > 7) Cell(x, -1, z, Id("grass"));
        void Sign(int x, int y, int z, params string[] lines) { double size = Math.Min(.5, 6 / (lines.Max(q => q.Length) * .75)); int half = (int)Math.Ceiling(lines.Max(q => q.Length) * size * .75 / 2 - .5); for (int k = 0; k < lines.Length; k++) { int yk = y + lines.Length - 1 - k; if (lines[k].Length > SignBehavior.MaxChars) throw new InvalidOperationException("a sign too long: " + lines[k]); for (int a = -half; a <= half; a++) Cell(x + a, yk, z - 1, Id("concrete_white")); Put(x, yk, z, "sign", "south"); var e = E(x, yk, z); e.Text = lines[k]; e.SetNum("size", Math.Max(size / .52, lines[k].Length * size * .75 / .86)); } }
        BlockEntity Builder(int x) { Put(x, 0, Line, "structure_builder", "north"); for (int i = 1; i <= 2; i++) { Put(x - i, 0, Line, "battery"); E(x - i, 0, Line).SetNum("energy", BatteryBehavior.Capacity); } var e = E(x, 0, Line); e.SetNum("free", 0); return e; }
        // what it takes, in the chests beside it: whole stacks as they come, and as many chests as that is
        int Stock(BlockEntity e, int x, Blueprint b)
        {
            var stacks = b.Parts().SelectMany(q => { int most = GameAssets.ItemReg.Get(q.item).StackSize; return Enumerable.Range(0, (q.count + most - 1) / most).Select(k => new ItemStack(q.item, Math.Min(most, q.count - k * most))); }).ToList(); int chests = (stacks.Count + 26) / 27; for (int c = 0; c < chests; c++) { Put(x + 1 + c, 0, Line, "chest", "south"); var s = E(x + 1 + c, 0, Line).Inv("slots"); for (int k = 0; k < 27 && c * 27 + k < stacks.Count; k++) s[k] = stacks[c * 27 + k]; } return chests;
        }
        var told = new List<string>(); for (int i = 0; i < l.Count; i++)
        {
            var (q, b) = l[i]; int x = mid[i]; var e = Builder(x); int chests = Stock(e, x, b); BuilderBehavior.Choose(e, b.Name); e.SetNum("drones", q.drones); if (q.on && BuilderBehavior.Start(e) is { } no) throw new InvalidOperationException($"{q.what}: {no}"); double secs = BuilderBehavior.Left(e); Sign(x + 1, 1, Line + 1, q.on ? q.says : q.says.Append("CLICK THE BUILDER").ToArray()); told.Add($"{q.what}: {b.Blocks:N0} blocks out of {chests} chests, {secs / 60:0.0} min with {q.drones} drones{(q.on ? ", building" : "")}");
        }
        // on the left a house that stands, with a scanner against it, and a car to save; on the right an empty builder
        { int bx0 = x0, bz0 = z0; x0 += mid[0] - 24; z0 += Line - 13; House(Way); (x0, z0) = (bx0, bz0); int hx = mid[0] - 24; Put(hx + 9, 0, Line - 10, "structure_scanner", "west"); ScannerBehavior.Fit(E(hx + 9, 0, Line - 10)); Sign(hx + 4, 1, Line + 1, "THE SCANNER BESIDE IT", "SAVES THIS HOUSE"); }
        {   // (the car as a builder makes it, its battery full)
            int cx = mid[0] - 36; Put(cx, 0, Line - 2, "structure_builder", "north"); var e = E(cx, 0, Line - 2); var w = (BuilderBehavior)BEH[e.BlockId]; BuilderBehavior.Choose(e, "Car"); GameMode.Begin(false); e.SetNum("free", 1); if (BuilderBehavior.Start(e) is { } no) throw new InvalidOperationException("the car: " + no); for (int i = 0; i < 2000 && e.Num("build") > .5; i++) { var pl = new EnergyPlan(); w.Plan(e, .1, ref pl); w.Settle(e, .1, 0, pl.Demand); w.OnTick(e, .1); }
            GameMode.Begin(true); BlockStates.entities.Remove(At(cx, 0, Line - 2).Key); Cell(cx, 0, Line - 2, 0); var car = Vessels.All[^1]; WhyNot.Fill(car); car.Asleep = true; Sign(cx, 1, Line + 1, "A VESSEL: SIT IN IT,", "TAB, SAVE THIS VESSEL"); for (int i = -2; i <= 2; i++) if (At(cx + i, 0, Line).Id == 0) Cell(cx + i, 0, Line, Id("concrete_grey"));
        }
        { int ex = mid[^1] + 18; var e = Builder(ex); Sign(ex + 1, 1, Line + 1, "YOUR TURN", "CHOOSE ONE HERE"); Put(ex + 1, 0, Line, "chest", "south"); }
        for (int i = 0; i < 2; i++) PlayerInventory.Init(); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main); foreach (var (n, c) in new[] { ("structure_scanner", 2), ("structure_builder", 2), ("battery", 4), ("chest", 8), ("steel_pickaxe", 1), ("steel_axe", 1), ("steel_shovel", 1) }) PlayerInventory.Add(new ItemStack(It(n), c)); PlayerInventory.Selected = 0;
        Posts(left + 3, right - 3, 9, 11, 14); WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir; Kinetics.Clock = 300; Eyes("builders", ("start", 0, 3, 7, 0, 3, -12), ("left", mid[0] - 20, 6, 8, mid[0] - 10, 2, -12), ("right", mid[6], 12, 12, mid[6], 20, -12), ("turn", mid[^1] + 18, 2, 4, mid[^1] + 18, 1, -6));
        return Finish(folder, name, $"BUILDERS at {spot.Lat * 57.3:0.0}, {spot.Lon * 57.3:0.0} ({spot.Biome}), {right - left + 1} m long:\n  " + string.Join("\n  ", told), 0, 7, 0, 4, -12, false);
    }
}
