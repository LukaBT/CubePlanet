namespace CubePlanet;

/// <summary>
/// --demovehicles [NAME] [--rebuild] (NAME: "Vehicles"): every kind of vehicle in one world (VESSELS.md section 58), on a planet of the
/// game's own size, each with a sign that says its keys: a base of asphalt a block over the open sea with a car, a helicopter and a tandem,
/// a runway 1 km long with the jet at its start, a Starship on its launch pad, a train on its loop beside it, and at its dock a motorboat, a
/// submarine and the aircraft carrier with a jet on its catapult and a lander on its pad; beside the runway a blast range (section 61). The
/// player stands on the apron.
/// --rebuild: a world of that name made by this command before is made anew: the new one is built first, then the old one moved to
/// world_backups (nothing is deleted) and the new one put in its place. Any other world is left alone.
/// </summary>
public static partial class DemoWorld
{
    const string VehiclesMark = "demovehicles.txt"; // (in the world's folder: this command made it, it may make it anew)
    public static int RunVehiclesWorld(string name, bool rebuild)
    {
        string folder = WorldSave.FolderFor(name); bool there = Directory.Exists(folder);
        if (there && !rebuild) { Console.WriteLine($"DEMOVEHICLES a world folder '{folder}' already exists: not touching it (--rebuild makes it anew and keeps the old one in world_backups)"); return 1; }
        if (there && !File.Exists(Path.Combine(folder, VehiclesMark))) { Console.WriteLine($"DEMOVEHICLES '{folder}' was not made by --demovehicles: not touching it"); return 1; }
        if (there && System.Diagnostics.Process.GetProcessesByName("CubePlanet").Any(p => p.Id != Environment.ProcessId)) { Console.WriteLine("DEMOVEHICLES the game is running: close it first (it would save its copy over the new one)"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;

        // ---- the site: the train's loop over open sea, and beside it (its z under 0) sea under the runway and the base, deep off the dock
        const int RunEnd = 900, DockZ = -104, RunZ = -40;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool Sea(Func<int, int, double> h)
        {
            for (int x = -80; x <= RunEnd + 20; x += 20) for (int z = RunZ - 16; z <= RunZ + 16; z += 16) if (h(x, z) > -3) return false;
            for (int x = -80; x <= 140; x += 10) for (int z = DockZ - 6; z <= 0; z += 10) if (h(x, z) > -3) return false;
            for (int x = -120; x <= 300; x += 15) for (int z = DockZ - 160; z <= DockZ - 4; z += 12) if (h(x, z) > (x <= 60 ? -40 : -15)) return false;
            return true;
        }
        if (!SelfTest.TrackSite(up0, side, 0, 40000, out bi, out f, out x0, out z0, out y0, out var track, Sea)) { Console.WriteLine("DEMOVEHICLES no open sea for it"); return 1; }
        LoadSite(Math.Min(track.Min(c => c.x), -80) - 4, Math.Max(track.Max(c => c.x), RunEnd) + 4, -4, 34, DockZ - 30, track.Max(c => c.z) + 4);
        LoadSite(-60, 200, -100, 34, DockZ - 80, DockZ + 4); LoadSite(-80, -40, -2, 140, -96, -60);

        // ---- the ground: the apron, the runway, the launch pad, the rails
        int asphalt = Id("asphalt"), rail = Id("rail"), pad = Id("launch_pad"), stone = Id("stone_bricks"); const int PadX = -60, PadZ = -78;
        for (int x = -30; x <= 130; x++) for (int z = DockZ; z <= -4; z++) Cell(x, 1, z, asphalt);
        for (int x = 131; x <= RunEnd; x++) for (int z = RunZ - 12; z <= RunZ + 12; z++) Cell(x, 1, z, asphalt);
        for (int x = PadX - 12; x < -30; x++) for (int z = PadZ - 12; z <= PadZ + 12; z++) Cell(x, 1, z, Math.Abs(x - PadX) <= 7 && Math.Abs(z - PadZ) <= 7 ? pad : asphalt);
        // (quay walls round the base, four blocks down into the sea: it stands in the water, not a slab over it)
        bool Ground(int x, int z) => x >= -30 && x <= 130 && z >= DockZ && z <= -4 || x > 130 && x <= RunEnd && Math.Abs(z - RunZ) <= 12 || x >= PadX - 12 && x < -30 && Math.Abs(z - PadZ) <= 12;
        for (int x = PadX - 12; x <= RunEnd; x++) for (int z = DockZ; z <= -4; z++)
                if (Ground(x, z) && !(Ground(x - 1, z) && Ground(x + 1, z) && Ground(x, z - 1) && Ground(x, z + 1))) for (int y = -3; y <= 0; y++) Cell(x, y, z, stone);
        foreach (var (x, z) in track) Cell(x, 1, z, rail);
        // ---- the blast range beside the runway: earth four blocks deep (it craters; a hundred metres to the nearest vehicle), a hut with glass
        //      windows, a concrete wall to stand behind, and a charge of each kind
        const int RX = 210, RZ = -27; int dirt = Id("dirt"), grass = Id("grass"), wallB = Id("concrete_white"), planks = Id("oak_planks"), glass = Id("glass");
        for (int x = RX; x <= RX + 70; x++) for (int z = RZ; z <= -6; z++) for (int y = -3; y <= 1; y++) Cell(x, y, z, x == RX || x == RX + 70 || z == -6 ? stone : y == 1 ? grass : dirt);
        for (int x = 0; x < 6; x++) for (int z = 0; z < 6; z++) for (int y = 0; y <= 4; y++)
                { bool edge = x is 0 or 5 || z is 0 or 5, window = y is 1 or 2 && (x is 2 or 3 || z is 2 or 3), door = z == 0 && x == 1 && y < 2; if (y == 4 || edge && !door) Cell(RX + 44 + x, 2 + y, -18 + z, y < 4 && window ? glass : planks); }
        for (int z = -20; z <= -14; z++) for (int y = 2; y <= 4; y++) for (int x = 0; x < 2; x++) Cell(RX + 12 + x, y, z, wallB);
        Vessels.Clear(); GasRooms.Reset(); P.on = false; LandingAutopilot.Pads.Clear(); LandingAutopilot.HasPad = false;
        V3 Top(int x, int z) { V3 c = At(x, 2, z).Center; return c - M.Nrm(c) * .5; }
        var (axg, _, _) = At(50, 2, RunZ).Axes(); V3 uMid = M.Nrm(Top(50, RunZ)), along = M.Nrm(axg - uMid * M.Dot(axg, uMid));
        void Facing(Vessel v, V3 u, V3 ahead) { v.Ey = u; v.Ez = -M.Nrm(ahead - u * M.Dot(ahead, u)); v.Ex = M.Cross(v.Ey, v.Ez); }
        Vessel Park(Vessel v, int x, int z, V3 refL) { V3 s = Top(x, z), u = M.Nrm(s); Facing(v, u, along); v.Pos = s + u * .02 - v.DirToWorld(refL); Vessels.Add(v); return v; }

        // ---- on land
        var car = Park(SelfTest.BuildCar("Car"), 20, -15, new V3(.5, 0, 2.5));
        var heli = Park(SelfTest.BuildHeli("Helicopter"), 55, -15, new V3(.5, 0, 3));
        var tandem = Park(SelfTest.BuildTandem("Tandem"), 95, -15, new V3(.5, 0, 6));
        var jet = Park(SelfTest.BuildJetOnWheels("Jet"), -10, RunZ, new V3(.5, -2, .5)); jet.Sas = true;
        var loco = PlaceTrain();
        V3 pt = Top(PadX, PadZ), pu = M.Nrm(pt); var sv = new Vessel(); Facing(sv, pu, along); StarshipTanker = false;
        var starship = BuildStarship(pt - sv.DirToWorld(new V3(.5, 0, .5)), sv.Ex, sv.Ey, sv.Ez, FleetBoosterProp * 1000, FleetShipProp * 1000, 0, out string rep);
        if (starship == null) { Console.WriteLine("DEMOVEHICLES the Starship: " + rep); return 1; }

        // ---- at the dock (its edge along the grid's x): the motorboat and the submarine, their bows away from a pier at their sterns; past it
        //      the carrier, its side to the dock
        V3 sea0 = At(20, 0, DockZ - 8).Center; if (!Buoyancy.Probe(sea0, sea0.Len + 20, sea0.Len - 20, out double surf, out int liq)) { Console.WriteLine("DEMOVEHICLES no sea at the dock"); return 1; }
        V3 Off(double x, double dist)
        {   // a point of the sea's surface dist m straight out from the dock's edge at the block x
            int xi = (int)Math.Floor(x); V3 a = (At(xi, 1, DockZ).Center + At(xi, 1, DockZ - 1).Center) * .5, b = (At(xi + 1, 1, DockZ).Center + At(xi + 1, 1, DockZ - 1).Center) * .5, m = a + (b - a) * (x - xi), u = M.Nrm(m);
            V3 o = M.Cross(along, u); V3 outw = At(xi, 1, DockZ - 1).Center - At(xi, 1, DockZ).Center; if (M.Dot(o, outw) < 0) o = -o;
            return M.Nrm(m + M.Nrm(o - u * M.Dot(o, u)) * dist) * surf;
        }
        Vessel Moor(Vessel v, double x, double dist, V3 ahead, V3 refL, double under) { V3 s = Off(x, dist), u = M.Nrm(s); Facing(v, u, ahead); v.Pos = s - u * under - v.DirToWorld(refL); Vessels.Add(v); return v; }
        var gs = SelfTest.GridShape(At(32, 1, DockZ));
        for (int k = 1; k <= 18; k++) for (int w = 0; w <= 2; w++) for (int y = -3; y <= 1; y++) Cell(32 + w + (int)Math.Round(k * gs.azU / gs.axU), y, DockZ - k, y == 1 ? asphalt : stone); // (the pier: straight out, on a grid at a slant)
        var boat = Moor(BuildMotorboat("Motorboat"), 22, 3, -along, new V3(1.5, 0, 9), .8);
        var sub = Moor(SelfTest.BuildSub("Submarine", LiquidDensity[liq]), 24, 12, -along, new V3(.5, 0, 6.5), 3.5);
        var ship = SelfTest.BuildCarrier("Carrier"); Moor(ship, 90, 11.5, along, new V3(0, 0, 50), ship.Mass / (LiquidDensity[liq] * 20 * 100) - .1);
        for (int s = 0; s < 3; s++) for (int x = 100 + s; x <= 105; x++) for (int z = DockZ; z <= DockZ + 1; z++) Cell(x, 2 + s, z, stone); // (steps up to its deck)
        void Step() { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        for (int k = 0; k < 600 && !Vessels.All.All(v => v.Asleep); k++) Step();
        var cjet = SelfTest.BuildJetOnWheels("Carrier Jet"); SelfTest.PutPart(cjet, 0, -1, 11, Id("tail_hook"), "down"); cjet.Sas = true;
        cjet.Ex = ship.Ex; cjet.Ey = ship.Ey; cjet.Ez = ship.Ez; cjet.Pos = ship.ToWorld(new V3(-5.5, 8.03, 80.5)) - cjet.DirToWorld(new V3(.5, -2, .5)); Vessels.Add(cjet);
        V3 padL = LandingAutopilot.PadOn(ship) ?? new V3(6, 8, 60);
        var lander = SelfTest.BuildHopper("Lander", ship.ToWorld(padL) + ship.Ey * .02 - ship.DirToWorld(new V3(.5, 0, .5)), ship.Ex, ship.Ey, ship.Ez);
        for (int k = 0; k < 100; k++) Step(); for (int k = 0; k < 900 && !Vessels.All.All(v => v.Asleep); k++) Step();
        LandingAutopilot.SetPad(ship.ToWorld(padL)); // (P lands the lander back on the carrier; a Starship launched by its autopilot makes its own pad its home)

        // ---- the signs: each beside its vehicle, read from the runway's side (or facing the apron at the dock)
        void Sign(int x, int z, string facing, params string[] lines)
        {
            if (lines.Length > SignBehavior.MaxLines || lines.Any(l => l.Length > SignBehavior.MaxChars)) throw new InvalidOperationException("a sign too long: " + string.Join(" / ", lines));
            // (a white wall 7 wide, a row for each line, and before its middle a sign a row whose text runs along it, its letters up to half
            // a metre tall)
            bool across = facing is "east" or "west"; int n = lines.Length, back = facing is "north" or "west" ? 1 : -1;
            for (int l = 0; l < n; l++)
            {
                int y = 1 + n - l; for (int k = -3; k <= 3; k++) Cell(across ? x + back : x + k, y, across ? z + k : z + back, Id("concrete_white"));
                Put(x, y, z, "sign", facing); var e = E(x, y, z); e.Text = lines[l]; e.SetNum("size", Math.Min(5, .5 * .75 * lines[l].Length / .86));
            }
        }
        Sign(7, -24, "north", "CAR", "SHIFT CTRL THROTTLE", "A D STEER  B BRAKE");
        Sign(43, -24, "north", "HELICOPTER", "SHIFT UP  CTRL DOWN", "W S FLY  A D TURN", "LET GO TO HOVER");
        Sign(80, -24, "north", "TANDEM HELICOPTER", "SHIFT UP  CTRL DOWN", "W S FLY  A D TURN", "LET GO TO HOVER");
        Sign(40, -6, "north", "TRAIN", "SHIFT CTRL THROTTLE", "B BRAKE", "BENDS UNDER 30 M/S");
        Sign(-4, RunZ + 14, "north", "JET", "Z FULL THROTTLE", "HOLD S AT 60 M/S");
        Sign(-28, PadZ, "east", "STARSHIP", "SPACE LIGHTS ENGINES", "Z FULL THROTTLE", "TAB FLIGHT COMPUTER");
        Sign(20, DockZ + 1, "south", "MOTORBOAT", "SHIFT CTRL THROTTLE", "A D STEER");
        Sign(28, DockZ + 1, "south", "SUBMARINE BY THE PIER", "N DIVE  H RISE", "SHIFT CTRL THROTTLE");
        Sign(95, DockZ + 1, "south", "CARRIER  UP THE STEPS", "JET  Z CATAPULT  S UP", "LANDER  SPACE Z", "P LANDS IT BACK");

        Sign(RX + 5, -10, "north", "BLAST RANGE", "RIGHT CLICK A CHARGE", "TO LIGHT ITS FUSE", "STAND BEHIND THE WALL");
        for (int k = 0; k < 5; k++) Put(RX + 24 + k * 2, 2, -22, "dynamite");
        Put(RX + 40, 2, -15, "demolition_charge"); Put(RX + 60, 2, -15, "tnt");
        // (more of them in a chest there, not in hand: what the player carries has its weight, and 64 TNT are 100 t no helicopter lifts)
        Put(RX + 8, 2, -18, "chest", "north"); var kit = new (string item, int n)[] { ("detonator", 1), ("dynamite", 64), ("demolition_charge", 32), ("tnt", 16), ("tnt_25", 32), ("tnt_250", 16), ("tnt_800", 8), ("tnt_stack_2", 4), ("tnt_stack_3", 2) };
        for (int i = 0; i < kit.Length; i++) E(RX + 8, 2, -18).Inv("slots")[i] = new ItemStack(GameAssets.ItemReg.Id(kit[i].item), kit[i].n);

        Console.WriteLine($"DEMOVEHICLES site: band {bi} face {f} x {x0} z {z0} y {y0}; {Vessels.All.Count} vessels:");
        foreach (var v in Vessels.All) Console.WriteLine($"DEMOVEHICLES   {v.Name}: {v.Mass / 1000:0.0} t, {v.Count} blocks, {(v.Asleep ? "at rest" : $"NOT SETTLED ({v.Vel.Len:0.00} m/s)")}");
        Console.WriteLine($"DEMOVEHICLES the lander's home pad: {LandingAutopilot.HomeShip?.Name ?? "THE GROUND"}; the train: {Joints.Group(loco).Count} vessels coupled");
        // ---- the player on the apron, looking at the car and its sign
        V3 feet = Top(11, -33), look = car.ToWorld(car.CoM) - feet, uu = M.Nrm(feet); P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = feet + uu * .05; P.vh = new V3(); P.vu = 0;
        C.f = M.Nrm(look - uu * M.Dot(look, uu)); C.u = uu; C.orbit = false; V3 eye = P.p + uu * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Camera.CamUpdate(0);

        // ---- saved beside the old one first, then put in its place
        string fresh = folder + " (being built)"; if (Directory.Exists(fresh)) Directory.Delete(fresh, true); // (a build cut short left it)
        WorldSave.SaveTo(fresh, name); File.WriteAllText(Path.Combine(fresh, VehiclesMark), "Made by CubePlanet --demovehicles. While this file is here, --demovehicles --rebuild may make this world anew (the old one goes to world_backups).\n");
        if (there)
        {
            string backups = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(WorldSave.Root).TrimEnd('\\', '/')), "world_backups"); Directory.CreateDirectory(backups);
            string old = Path.Combine(backups, $"{Path.GetFileName(folder)} (before rebuild {DateTime.Now:yyyy-MM-dd HHmmss})"); Directory.Move(folder, old); Console.WriteLine($"DEMOVEHICLES the old world is kept in {old}");
        }
        Directory.Move(fresh, folder);
        Console.WriteLine($"DEMOVEHICLES saved '{name}' in {folder}");
        return 0;
    }
}
