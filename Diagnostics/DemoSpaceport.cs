namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --demospaceport NAME [--demosecs S]: a whole space programme in one saved world (VESSELS.md section 74). On Earth all the rockets on their pads beside works that make what they are built of and what they burn: mines, a line
    /// for every metal, a hall of assemblers, a fuel plant, fourteen nuclear reactors. In orbit a station like the ISS. Round the Moon a small one; near its pole a base with a farm, plants for water, oxygen, hydrogen and for metals out
    /// of the rock. The works run for a while first (S seconds, 1,800), so that their chests are not empty.
    /// </summary>
    public static int RunSpaceport(string name, double secs)
    {
        string home = WorldSave.FolderFor(name); if (Directory.Exists(home)) { Console.WriteLine($"SPACEPORT a world folder '{home}' already exists: not touching it"); return 1; }
        var sw = System.Diagnostics.Stopwatch.StartNew(); void Say(string s) => Console.WriteLine($"SPACEPORT {sw.Elapsed.TotalSeconds,4:0} s  {s}"); void Fresh() { Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); P.on = false; }
        void Init(string body) { Fresh(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(body, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Fresh(); EnergyRules.Mult = EnergyRules.Normal; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Reentry.LifeSize; LandingAutopilot.Pads.Clear(); }
        void Run(double s) { WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir; Kinetics.Clock = Math.Max(300, Kinetics.Clock); for (int i = 0; i < (int)(s * 10); i++) { BlockActions.Tick(.1); WaterSim.WaterStep(); } }
        void Stand(int x, int z, int tx, int ty, int tz) { V3 c = At(x, 0, z).Center, u = M.Nrm(c); P.on = true; P.fly = P.space = false; P.ride = null; P.p = c - u * .4; C.u = u; C.f = M.Nrm(At(tx, ty, tz).Center - c); Camera.CamUpdate(0); }
        Turning.On = Program.Turns ?? true; Travel.Headless = true;

        // ================= the Moon
        Init("moon"); var m = BuildMoonWorks(); if (m == null) return 1; FinishHabitatPower(); Posts(-70, 70, -50, 78, 16); Run(Math.Min(secs, 300)); V3 mu = M.Nrm(At(0, 0, 0).Center); LandingAutopilot.SetPad(m.PadTop);
        // (its orbit passes over the base: from there the poles are the way to land by)
        double low = MoonPilot.Usual(World.Planet); if (LunarStation(M.Rot(mu, M.Nrm(M.Cross(mu, new V3(1, 0, 0))), .5), M.Nrm(M.Cross(M.Nrm(M.Cross(mu, new V3(1, 0, 0))), M.Rot(mu, M.Nrm(M.Cross(mu, new V3(1, 0, 0))), .5))), low, out string why) == null) { Say("the Lunar Station: " + why); return 1; }
        Say($"the Moon base at {m.Spot.Lat * 180 / Math.PI:0.0}, {Math.IEEERemainder(m.Spot.Lon * 180 / Math.PI, 360):0.0}:\n{MoonWorksReport(m)}"); Eyes("moon", ("all", 74, 40, -48, 20, 0, 30), ("hab", -14, 12, -30, -44, 2, 0), ("farm", -46, 2, 7, -52, 0, -7), ("home", -34, 1, 2, -29, 0, -8), ("lamp", -40, 1, 2, -40, 3, 7), ("grow", -46, 1, 2, -48, 3, 0), ("common", -44, 2, 4, -36, 0, -6), ("ice", 20, 10, 12, 44, 0, 36), ("rock", 34, 9, 44, 56, 0, 62), ("power", 72, 22, -50, 110, 0, 0));
        WorldSave.Home = home; WorldSave.HomeBody = "Earth"; WorldSave.CurrentName = name; string moonFolder = Path.Combine(home, "worlds", "Moon"); WorldSave.Current = moonFolder; Stand(-20, 0, -30, 1, 0); Directory.CreateDirectory(moonFolder); WorldSave.SaveTo(moonFolder, name);

        // ================= Earth: the station first (it is put into an empty world), then the site
        Init("Earth"); if (!PortSite(out var spot)) { Say("no dry, level place for the space port"); return 1; } var place = (bi, f, x0, y0, z0); V3 up = M.Nrm(At(0, 0, 0).Center), east = M.Nrm(M.Cross(new V3(0, 1, 0), up)); double h = LaunchAutopilot.AirTop + 20000;
        V3 ahead = M.Rot(up, M.Nrm(M.Cross(up, east)), .25), along = M.Nrm(M.Cross(M.Nrm(M.Cross(up, east)), ahead)); var st = MakeStation(ahead, along, h, out why); if (st == null) { Say("the station: " + why); return 1; } st.V.Name = "Space Station"; foreach (var e in st.V.Ents.Values) if (BEH[e.BlockId] is BatteryBehavior) e.SetNum("energy", EnergyRules.Kwh(400) * .8);
        Say($"the Space Station: {st.V.Count} blocks, {st.V.Mass / 1000:0} t, {h / 1000:0} km up"); (bi, f, x0, y0, z0) = place;
        var (w, fuel, rs) = BuildEarthWorks(6, 2, 14); Posts(-104, 104, -52, 136, 20); Say($"the works at {spot.Lat * 180 / Math.PI:0.0}, {spot.Lon * 180 / Math.PI:0.0} ({spot.Biome}): {BlockStates.entities.Count} block entities"); Run(secs); Say($"the works after {secs / 60:0} minutes:\n{WorksReport(w, fuel, rs, secs)}");
        z0 += RocketsZ; if (RocketField(true) is not { } crewed) return 1; z0 -= RocketsZ; LayFuelLines(); Run(20);
        foreach (var (x, z, text) in new[] { (0, -47, "MINES AND METAL WORKS\nEACH ORE ITS LINE"), (-14, -8, "PARTS HALL\nWHAT IT MAKES STANDS\nON THE CHESTS"), (-30, 56, "FUEL PLANT\nHYDROGEN OXYGEN\nMETHANE"), (-4, 92, "POWER\n14 REACTORS\nKEEP OFF: RADIATION") }) Board(x, z, text);
        foreach (var v in Vessels.All) Say($"  {v.Name}: {v.Mass / 1000:0} t"); Eyes("earth", ("all", 0, 60, -150, 0, 0, 20), ("works", 80, 30, -50, 20, 0, 0), ("mine", 12, 8, -48, 1, -1, -34), ("hall", -8, 7, 14, -40, 0, 0), ("fuel", -50, 24, 40, 0, 2, 66), ("power", -30, 26, 90, 40, 0, 120), ("rockets", 0, 34, -160, -10, 14, -86), ("line", 58, 3, -2, 58, 0, -22), ("chests", -40, 3, -6, -40, 0, 0));
        Stand(4, -56, 4, 8, -86); Sky.SetSun(Math.PI / 2 - spot.Lon - .7); WorldSave.Current = home; WorldSave.SaveTo(home, name); Say($"saved '{name}'"); return 0;
    }
    /// <summary>
    /// From the fuel plant's three tanks to every pad (VESSELS.md section 80): a buried pipe each, 3, 5 and 7 m down so that they never touch, west round the works and along the field; before each pad they come up into a
    /// fuelling arm each, on a cable from the plant's own grid. From the site's (0, 0).
    /// </summary>
    static void LayFuelLines()
    {
        const int West = -108, Row = RocketsZ + 12, Arms = RocketsZ + 9; int arm = Id("fuelling_arm"); void Pipe(int xa, int xb, int ya, int yb, int za, int zb) { for (int x = Math.Min(xa, xb); x <= Math.Max(xa, xb); x++) for (int y = Math.Min(ya, yb); y <= Math.Max(ya, yb); y++) for (int z = Math.Min(za, zb); z <= Math.Max(za, zb); z++) PutAt(x, y, z, "liquid_pipe"); }
        LoadBox(West - 4, 80, -10, 6, Arms - 4, FuelZ + 34); // (its cells: the plant's own, BuildFuel's)
        foreach (var (k, fx, fz, side) in new[] { (0, 19, -3, 0), (1, 25, 4, 0), (2, 26, 18, 8) })
        {
            int y = -3 - 2 * k, x = FuelX + fx, z = FuelZ + fz; Pipe(x, x, y, -1, z, z); Pipe(x, x, y, y, z, z + side); Pipe(West, x, y, y, z + side, z + side); Pipe(West, West, y, y, Row, z + side); Pipe(West, BoosterPad - 2 + 2 * k, y, y, Row, Row);
            foreach (int px in RocketPads.Append(BoosterPad)) { int ax = px - 2 + 2 * k; Pipe(ax, ax, y, y, Arms, Row); Pipe(ax, ax, y, -1, Arms, Arms); PutAt(ax, 0, Arms, "fuelling_arm"); }
        }
        Superline(FuelX - 1, FuelX - 1, -1, FuelZ + 7, FuelZ + 9); Superline(West + 2, FuelX - 1, -1, FuelZ + 9, FuelZ + 9); Superline(West + 2, West + 2, -1, Arms + 1, FuelZ + 9); Superline(West + 2, BoosterPad + 2, -1, Arms + 1, Arms + 1); foreach (int px in RocketPads.Append(BoosterPad)) for (int x = px - 2; x <= px + 2; x++) PutAt(x, 0, Arms + 1, Super);
        foreach (int px in RocketPads.Append(BoosterPad)) Board(px + 5, Arms + 1, "FUELLING ARMS\nHYDROGEN OXYGEN\nMETHANE\nCLICK ONE: OFF");
    }
    /// <summary>--addfuelpipes WORLD NAME: a saved space port copied under another name, with the fuel lines laid in the copy.</summary>
    public static int RunAddFuelPipes(string from, string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == from); string to = WorldSave.FolderFor(name); if (w == null) { Console.WriteLine($"FUELPIPES no saved world '{from}'"); return 1; } if (Directory.Exists(to)) { Console.WriteLine($"FUELPIPES a world folder '{to}' already exists: not touching it"); return 1; }
        foreach (string d in Directory.GetDirectories(w.Folder, "*", SearchOption.AllDirectories).Prepend(w.Folder)) Directory.CreateDirectory(to + d[w.Folder.Length..]); foreach (string q in Directory.GetFiles(w.Folder, "*", SearchOption.AllDirectories)) File.Copy(q, to + q[w.Folder.Length..]);
        var j = WorldSave.ReadInfo(to); Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(to);
        // where its site is: by its first large electrolyzer, the fuel plant's corner
        int le = Id("large_electrolyzer"); var first = BlockStates.entities.Values.Where(e => e.BlockId == le && e.Pos.V == 0).OrderBy(e => e.Pos.X).FirstOrDefault(); if (first == null) { Console.WriteLine("FUELPIPES no fuel plant in that world"); return 1; } (bi, f, x0, y0, z0) = (first.Pos.B, first.Pos.F, first.Pos.X - FuelX, first.Pos.Y, first.Pos.Z - FuelZ);
        LayFuelLines(); for (int i = 0; i < 300; i++) { GasRooms.Work(1000); BlockActions.Tick(.1); } int arm = Id("fuelling_arm"); foreach (var e in BlockStates.entities.Values.Where(e => e.BlockId == arm).OrderBy(e => e.Pos.X)) Console.WriteLine($"FUELPIPES {e.Pos.X - x0}: {BEH[arm].Describe(e)}"); foreach (var v in Vessels.All) Console.WriteLine($"FUELPIPES {v.Name}: {v.Mass / 1000:0} t");
        Eyes("fuel", ("arms", RocketPads[0] + 10, 4, RocketsZ + 20, RocketPads[0], 3, RocketsZ + 6), ("far", RocketPads[1] - 30, 18, RocketsZ + 40, RocketPads[1], 4, RocketsZ + 4)); WorldSave.CurrentName = name; WorldSave.Current = to; WorldSave.SaveTo(to, name); Console.WriteLine($"FUELPIPES saved '{name}'"); return 0;
    }
    /// <summary>Places to look from, for pictures (CP_PLAY eye=...).</summary>
    static void Eyes(string where, params (string what, int x, int y, int z, int tx, int ty, int tz)[] all)
    { foreach (var q in all) { V3 a = At(q.x, q.y, q.z).Center, b = At(q.tx, q.ty, q.tz).Center; Console.WriteLine(System.FormattableString.Invariant($"EYE {where} {q.what} eye={a.X:0.0},{a.Y:0.0},{a.Z:0.0},{b.X:0.0},{b.Y:0.0},{b.Z:0.0}")); } }

    /// <summary>--checkport WORLD [--demosecs S]: a saved space port opened again: do its machines go on?</summary>
    public static int RunPortCheck(string name, double secs)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"CHECKPORT no saved world '{name}'"); return 1; }
        foreach (string dir in new[] { w.Folder, Path.Combine(w.Folder, "worlds", "Moon") })
        {
            var j = WorldSave.ReadInfo(dir); Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(dir); 
            // (the land round every machine: cables and pipes have nothing but their blocks)
            var near = new HashSet<(int b, int f, int x, int y, int z)>(); foreach (var e in BlockStates.entities.Values) if (e.Pos.V == 0 && !e.Pos.Core) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 0; dy++) for (int dz = -1; dz <= 1; dz++) near.Add((e.Pos.B, e.Pos.F, (e.Pos.X >> 5) + dx, (e.Pos.Y >> 5) + dy, (e.Pos.Z >> 5) + dz));
            foreach (var (b, fc, cx, cy, cz) in near) { long k = ck(b, fc, cx, cy, cz); if (!chunks.TryGetValue(k, out var ch)) { ch = new Chunk { key = k, band = b, face = fc, cx = cx, cy = cy, cz = cz }; AddChunk(ch); } } foreach (var ch in chunks.Values.ToArray()) ChunkGenerator.Ensure(ch); World.Started = true;
            var es = BlockStates.entities.Values.ToList(); double Sum(string n) => es.Sum(e => e.Num(n)); double b0 = Sum("batches"), m0 = Sum("mined"); for (int i = 0; i < 50; i++) { GasRooms.Work(1000); BlockActions.Tick(.1); } for (int i = 0; i < secs * 10; i++) { GasRooms.Work(5); BlockActions.Tick(.1); WaterSim.WaterStep(); }
            var off = es.Where(e => BEH[e.BlockId] is IndustryBehavior or DrillRigBehavior or ElectrolyzerBehavior or LiquefierBehavior or ExtractorBehavior && !(BEH[e.BlockId] is ExtractorBehavior)).Where(e => BEH[e.BlockId].Describe(e).Contains("NO POWER")).ToList(); double power = es.Where(e => BEH[e.BlockId] is SteamTurbineBehavior or SmallReactorBehavior).Sum(e => e.Num("power")) * WaterMachines.JoulesPerE / 1e6;
            Console.WriteLine($"CHECKPORT {World.Planet.Name}: {es.Count} block entities, {Vessels.All.Count} vessels ({string.Join(", ", Vessels.All.Select(v => v.Name))}); in {secs:0} s {Sum("batches") - b0:0} batches, {Sum("mined") - m0:0} blocks drilled, {power:0.0} MW made, reactors {string.Join(" | ", es.Where(e => BEH[e.BlockId] is ReactorBehavior or SmallReactorBehavior).Take(2).Select(e => BEH[e.BlockId].Describe(e)))}, batteries {es.Where(e => BEH[e.BlockId] is BatteryBehavior).Select(e => e.Num("energy")).DefaultIfEmpty(0).Average() / EnergyRules.Kwh(400):P0}, {off.Count} machines without power{(off.Count > 0 ? ": " + string.Join(", ", off.Take(6).Select(e => DEFS[e.BlockId].IdName)) : "")}");
        }
        return 0;
    }

    /// <summary>--bill WORLD: what every vessel of a saved world is made of (blocks by kind).</summary>
    public static int RunBill(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"BILL no saved world '{name}'"); return 1; } var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); WorldSave.LoadInto(w.Folder);
        foreach (var v in Vessels.All) Console.WriteLine($"BILL {v.Name}|{v.Mass:0}|" + string.Join(",", v.Made().GroupBy(c => c.id).OrderByDescending(g => g.Count()).Select(g => $"{DEFS[g.Key].IdName}:{g.Count()}"))); return 0;
    }
}
