namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --demomoonbase NAME [--demosecs S]: two saved worlds of one Earth and its Moon (energy multiplier 25, the newest ground). On the Moon a landing pad, a nuclear power station that runs low
    /// enough for 49 radiator panels (no pumps needed: its hot water rises by itself), and a habitat it powers: insulated walls under regolith, two airlocks, a farm under grow lights, living quarters,
    /// a common room with the thermostat, heaters, radiators, batteries and the air's tanks. On Earth a Starship on its pad beside a nuclear power station.
    /// <para>"NAME (start on Earth)": the player in the Starship on the pad. "NAME": the same, then flown with no window by its autopilots: up into an orbit, to the Moon, down on the base's
    /// pad; the player in its seat there, a few steps from the habitat.</para>
    /// </summary>
    public static int RunMoonBase(string name, double secs)
    {
        string home = WorldSave.FolderFor(name), start = WorldSave.FolderFor(name + " (start on Earth)");
        if (Directory.Exists(home) || Directory.Exists(start)) { Console.WriteLine($"MOONBASE a world called '{name}' or '{name} (start on Earth)' is there already: not touching it"); return 1; }
        Travel.Headless = true; EnergyRules.Mult = EnergyRules.Normal; Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); P.on = false;

        // ================= the Moon
        var moonDef = Universe.Find("moon", out _); World.InitWorldData(0, 0, World.TerrainLatest, moonDef); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset();
        V3 c0 = new(C.x, C.y, C.z); Orrery.Step(c0); var spot = LandingSite.Find(OrbitPlan.Lat(c0), OrbitPlan.Lon(c0)); if (!spot.Ok) { Console.WriteLine("MOONBASE no flat place on the Moon: " + spot.Why); return 1; }
        V3 g = spot.Top + M.Nrm(spot.Top) * .5; bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; y0 = PY; z0 = PZ; LoadSite(-82, 82, -14, 36, -52, 52);
        Level(-78, 78, -48, 48, "regolith");
        for (int x = -12; x <= 12; x++) for (int z = -12; z <= 12; z++) Cell(x, -1, z, Id("launch_pad")); /* (25 m: landings come down within some 10 m of where they aim) */
        foreach (var (x, z) in new[] { (-14, -14), (14, -14), (-14, 14), (14, 14) }) for (int y = 0; y <= 2; y++) Cell(x, y, z, Id("lamp_post"));
        V3 padTop = At(0, -1, 0).Center + M.Nrm(At(0, -1, 0).Center) * .5;
        int mbi = bi, mf = f, mx = x0, my = y0, mz = z0; var reactor = MoonReactor(44); var (hall, locks, beds) = Habitat(-40);
        // the cable from the turbine under the ground to the habitat's south wall
        Put(44, 0, 3, "copper_cable"); for (int z = 3; z <= 13; z++) Put(44, -1, z, "copper_cable"); for (int x = 43; x >= -30; x--) Put(x, -1, 13, "copper_cable"); for (int z = 12; z >= 10; z--) Put(-30, -1, z, "copper_cable"); for (int y = 0; y <= 3; y++) Put(-30, y, 10, "copper_cable");
        BEH[reactor.BlockId].UiSet(reactor, "on", 1); Kinetics.Clock = 300; WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();
        for (int i = 0; i < 1800; i++) BlockActions.Tick(.1);
        string moonReport = MoonBaseReport(reactor, hall);
        if (hall.Leaking || hall.Bar < .5) { string holes = hall.HoleCells == null ? "unknown" : string.Join(" ", hall.HoleCells.Take(8).Select(h => $"x{h.X - x0} y{h.Y - y0} z{h.Z - z0} {DEFS[h.Id]?.IdName}")); Console.WriteLine($"MOONBASE the habitat leaks: {hall.Holes} holes at {holes}"); foreach (var e in BlockStates.entities.Values.Where(e => BEH[e.BlockId] is HatchBehavior or AirlockBehavior)) Console.WriteLine($"MOONBASE   {DEFS[e.BlockId].IdName} at x{e.Pos.X - x0} y{e.Pos.Y - y0} z{e.Pos.Z - z0}: {string.Join(", ", e.Numbers.Select(kv => kv.Key + "=" + kv.Value.ToString("0.##")))}"); }
        Console.WriteLine($"MOONBASE the Moon at {spot.Lat * 57.2958:0.00} {spot.Lon * 57.2958:0.00}: {moonReport}; airlocks {locks}, beds {beds}");
        WorldSave.Home = start; WorldSave.HomeBody = "Earth"; WorldSave.CurrentName = name + " (start on Earth)"; string moonFolder = Path.Combine(start, "worlds", "Moon"); WorldSave.Current = moonFolder;
        P.on = true; P.fly = false; P.ride = null; P.p = At(-20, 0, 0).Center - M.Nrm(At(-20, 0, 0).Center) * .5; C.f = M.Nrm(At(-30, 1, 0).Center - P.p); C.u = M.Nrm(P.p); Directory.CreateDirectory(moonFolder); WorldSave.SaveTo(moonFolder, WorldSave.CurrentName);

        // ================= Earth
        Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); P.on = false; World.InitWorldData(300000, 1337, World.TerrainLatest); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Vessels.NextId = 1;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); bool site = false; for (int t = 0; t < 300 && !site; t++) site = LaunchSite(M.Rot(up0, side, t * .002));
        if (!site) { Console.WriteLine("MOONBASE no dry flat place for the pad on Earth"); return 1; }
        LoadSite(-30, 80, -10, 140, -30, 40); for (int x = -10; x <= 10; x++) for (int z = -10; z <= 10; z++) { for (int y = -4; y <= -1; y++) Cell(x, y, z, Id("concrete_grey")); for (int y = 1; y <= 140; y++) Cell(x, y, z, 0); Cell(x, 0, z, Id("launch_pad")); }
        int sx = x0; x0 += 42; for (int y = -3; y <= 20; y++) for (int z = -16; z <= 16; z++) for (int x = -14; x <= 8; x++) Cell(x, y, z, y <= -1 ? Id("concrete_grey") : 0); NuclearPlant(); var earthReactor = E(0, 1, -1); BEH[earthReactor.BlockId].UiSet(earthReactor, "on", 1); x0 = sx;
        StarshipTanker = true; var rocket = BuildStarship(TankerBoosterProp, StarshipShipProp, out string rep); StarshipTanker = false; if (rocket == null) { Console.WriteLine("MOONBASE " + rep); return 1; } // (it adds itself to the world)
        for (int i = 0; i < 600; i++) BlockActions.Tick(.1);
        var (px, py, pz) = StarshipPod; P.on = true; P.fly = P.space = false; P.ride = null; P.p = rocket.ToWorld(px + .5, py + .1, pz + 1.5); C.f = rocket.Ez; C.u = rocket.Ey; Camera.CamUpdate(0); Pilot.Sit(rocket, px, py, pz);
        WorldSave.Current = start; WorldSave.SaveTo(start, WorldSave.CurrentName); Console.WriteLine($"MOONBASE Earth: the Starship on its pad ({rocket.Count} blocks, {Mass.Text(rocket.Mass)}); its power station: {BEH[earthReactor.BlockId].Describe(earthReactor)}; saved '{name} (start on Earth)'");

        // ================= the same, flown there
        Copy(start, home); foreach (var j in new[] { home, Path.Combine(home, "worlds", "Moon") }) { var info = WorldSave.ReadInfo(j); info["name"] = name; File.WriteAllText(Path.Combine(j, "world.json"), info.ToJsonString()); }
        WorldSave.Home = WorldSave.Current = home; WorldSave.CurrentName = name; MoonPilot.Loud = AirlessPilot.Loud = false;
        Vessel Ship() => Vessels.All.Where(o => VesselPhysics.Get(o).Pod != null).OrderByDescending(o => o.ToWorld(o.CoM).Len).FirstOrDefault();
        bool Busy() => MoonPilot.V != null && !MoonPilot.Holding || OrbitAutopilot.V != null || AirlessPilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null;
        var clock = System.Diagnostics.Stopwatch.StartNew(); double Fly(double frame, int most, Func<bool> done = null) { int n = 0; for (; n < most && Busy() && !(done?.Invoke() ?? false); n++) { var s = Ship(); if (s == null) break; bool low = AirlessPilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null; Sky.Pass(0, Sky.Out(s.ToWorld(s.CoM).Len)); VesselPhysics.Tick(low ? .5 : frame); Travel.Check(); if (n % 2000 == 0) Console.WriteLine($"MOONBASE   {clock.Elapsed.TotalSeconds:0} s: {World.Planet.Name}, {s.ToWorld(s.CoM).Len - World.R:0} m up, {s.Vel.Len:0} m/s; launch {LaunchAutopilot.State} | orbit {OrbitAutopilot.State} | moon {MoonPilot.State} | landing {AirlessPilot.State} {LandingAutopilot.State}"); } return n; }
        double dv0 = LaunchAutopilot.DvLeft(rocket, true); if (!LaunchAutopilot.StartToOrbit(rocket, new OrbitPlan.Goal { Peri = 100000, Apo = 100000 }, out string why)) { Console.WriteLine("MOONBASE launch: " + why); return 1; }
        Fly(1, 40000, () => LaunchAutopilot.V == null && OrbitAutopilot.V == null || LaunchAutopilot.Phase >= LaunchAutopilot.Rendezvous); LaunchAutopilot.Abort(); var ship = Ship(); if (ship == null || OrbitAutopilot.OnGround(ship)) { Console.WriteLine($"MOONBASE launch failed: {LaunchAutopilot.State} {OrbitAutopilot.State}"); return 1; }
        var el = OrbitPlan.Of(ship.ToWorld(ship.CoM), ship.Vel); Console.WriteLine($"MOONBASE in orbit round Earth: {el.PeriAlt / 1000:0} x {el.ApoAlt / 1000:0} km, {LaunchAutopilot.DvLeft(ship, true):0} m/s left");
        double dvOrbit = LaunchAutopilot.DvLeft(ship, true); var moon = Travel.Moons.First(b => b.Def.Name == "Moon"); if (!MoonPilot.Start(ship, moon, MoonPilot.Usual(moon.Def), out why)) { Console.WriteLine("MOONBASE to the Moon: " + why); return 1; }
        Fly(1666, 400000); ship = Ship(); if (ship == null || !World.Planet.IsMoon) { Console.WriteLine($"MOONBASE did not get to the Moon: {MoonPilot.State}"); return 1; } for (int i = 0; i < 60; i++) VesselPhysics.Tick(.1);
        var pad = new LandingSite.Spot { Lat = OrbitPlan.Lat(padTop), Lon = OrbitPlan.Lon(padTop), Alt = padTop.Len - World.R, Top = padTop, Biome = "LANDING PAD" }; var can = LandingSite.Look(ship, pad, LaunchAutopilot.DvLeft(ship, true));
        Console.WriteLine($"MOONBASE round the Moon, {LaunchAutopilot.DvLeft(ship, true):0} m/s left; the pad: {can.Ok} {can.Why}"); if (!can.Ok || !OrbitAutopilot.Start(ship, can.Goal, out why, pad.Top) && AirlessPilot.V == null && LandingAutopilot.V == null) { Console.WriteLine("MOONBASE landing: " + why); return 1; }
        Fly(1666, 400000); ship = Ship(); for (int i = 0; i < 300; i++) VesselPhysics.Tick(.1); if (ship == null) { Console.WriteLine("MOONBASE the ship is gone"); return 1; }
        V3 now = ship.ToWorld(ship.CoM); double off = (M.Nrm(now) - M.Nrm(padTop)).Len * World.R, lean = Math.Acos(Math.Clamp(M.Dot(ship.Ey, M.Nrm(now)), -1, 1)) * 57.2958;
        // (the base's land loaded, as it is round a player; what was built is found again in the world as it was loaded)
        (bi, f, x0, y0, z0) = (mbi, mf, mx, my, mz); LoadSite(-82, 82, -14, 36, -52, 52); for (int i = 0; i < 600; i++) BlockActions.Tick(.1);
        reactor = BlockStates.entities.Values.First(e => BEH[e.BlockId] is ReactorBehavior && e.Pos.V == 0); hall = GasRooms.Of(At(-40, 1, -9)) ?? hall; WorldSave.Save();
        Console.WriteLine($"MOONBASE down on the Moon {off:0.0} m from the pad's middle, leaning {lean:0.0} degrees, {ship.Vel.Len:0.00} m/s, {dvOrbit - LaunchAutopilot.DvLeft(ship, true):0} m/s used from the orbit round Earth, {LaunchAutopilot.DvLeft(ship, true):0} left; {AirlessPilot.State} {LandingAutopilot.State}");
        Console.WriteLine($"MOONBASE after landing: {MoonBaseReport(reactor, hall)}; saved '{name}'");
        string Eye(int ex, int ey, int ez, int tx, int ty, int tz) { V3 a = At(ex, ey, ez).Center, b = At(tx, ty, tz).Center; return string.Join(",", new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z }.Select(q => q.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))); }
        foreach (var (what, e) in new[] { ("over", Eye(75, 45, 70, -5, 0, 0)), ("habitat", Eye(-28, 2, -6, -52, 0, 6)), ("quarters", Eye(-36, 2, 2, -28, 0, -8)), ("farm", Eye(-44, 2, 6, -53, 0, -7)), ("reactor", Eye(64, 14, 38, 44, 0, 14)), ("pad", Eye(-16, 3, 24, 0, 10, 0)), ("airlock", Eye(-28, 2, 3, -24, 1, 0)) }) Console.WriteLine($"MOONBASE view {what} eye={e}"); return off < 12 && lean < 12 ? 0 : 1;
    }

    static string MoonBaseReport(BlockEntity reactor, GasRoom hall)
    {
        var turbine = BlockStates.entities.Values.FirstOrDefault(e => BEH[e.BlockId] is SteamTurbineBehavior && e.Pos.V == 0); var th = BlockStates.entities.Values.FirstOrDefault(e => BEH[e.BlockId] is ThermostatBehavior);
        return $"reactor {BEH[reactor.BlockId].Describe(reactor)}; turbine {(turbine != null ? BEH[turbine.BlockId].Describe(turbine) : "none")}; habitat {hall.Temp - 273.15:0.0} C, {hall.Bar:0.000} bar, losing {UI.Watts(hall.HeatOutW)}, heat in {UI.Watts(hall.HeatInW)}; thermostat: {(th != null ? BEH[th.BlockId].UiText(th, "status") : "none")}; radiation in it {Radiation.Text(Radiation.At(hall.Start.Center, out _))}";
    }
    static void Copy(string from, string to) { Directory.CreateDirectory(to); foreach (var f0 in Directory.GetFiles(from)) File.Copy(f0, Path.Combine(to, Path.GetFileName(f0))); foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d))); }

    /// <summary>Level ground: solid up to y -1 (what is there, or this), nothing over it.</summary>
    static void Level(int xa, int xb, int za, int zb, string fill, int deep = 10)
    {
        int id = Id(fill); for (int x = xa; x <= xb; x++) for (int z = za; z <= zb; z++) for (int y = -deep; y <= 34; y++) { int was = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (y < 0 ? was == 0 || LIQ[was] : was != 0) Cell(x, y, z, y < 0 ? id : 0); }
    }
    /// <summary>A multi-block part (a hatch, a bed) whose cells are to be exactly these: each way and corner tried until they are.</summary>
    static bool Fit(string block, (int x, int y, int z)[] cells, V3[] looks)
    {
        int id = Id(block); var parts = new List<(BlockPos pos, int part)>();
        foreach (var look in looks) foreach (var a in cells)
            {
                if (!BlockActions.Place(At(a.x, a.y, a.z), id, look, out _)) continue; var p = At(a.x, a.y, a.z); parts.Clear();
                if (BlockActions.Parts(p, id, p.State, parts) && parts.Count == cells.Length && cells.All(q => parts.Any(t => t.pos.Equals(At(q.x, q.y, q.z))))) return true;
                foreach (var (q, _) in parts) { BlockStates.entities.Remove(q.Key); q.Set(0); } BlockStates.entities.Remove(p.Key); if (p.Id == id) p.Set(0);
            }
        return false;
    }
    static V3 Axis(int dx, int dy, int dz) => M.Nrm(At(dx, dy, dz).Center - At(0, 0, 0).Center);

    /// <summary>The Moon's power station at x = ox: the core of one block of fuel behind two metres of concrete (a door to the east), one turbine, 49 radiator panels south of it, a tank of water.</summary>
    static BlockEntity MoonReactor(int ox)
    {
        string concrete = "concrete_grey";
        for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) for (int y = 0; y <= 6; y++) { bool wall = Math.Abs(x) >= 4 || Math.Abs(z) >= 4 || y >= 5; if (wall) Put(ox + x, y, z, concrete); }
        for (int y = 0; y <= 1; y++) for (int x = 4; x <= 5; x++) Cell(ox + x, y, -2, 0); // the way in
        for (int x = -1; x <= 1; x++) for (int y = 0; y <= 2; y++) for (int z = -1; z <= 1; z++) if (x != 0 || y != 1 || z != 0) Put(ox + x, y, z, "reactor_wall");
        Put(ox, 1, 0, "reactor_fuel"); Put(ox - 1, 1, 0, "reactor_controller", "west"); Put(ox + 1, 1, 0, "reactor_pump"); Put(ox, 1, 1, "steam_generator"); Put(ox, 2, 0, "control_rod");
        Put(ox, 1, 2, "steam_pipe"); Put(ox, 1, 3, "steam_turbine");
        // its water: a pipe from the pump out through the east wall to a tank
        for (int x = 2; x <= 7; x++) Put(ox + x, 1, 0, "liquid_pipe"); int tw = Id("tank_wall"); for (int x = 8; x <= 12; x++) for (int y = 0; y <= 4; y++) for (int z = -2; z <= 2; z++) Cell(ox + x, y, z, x is 8 or 12 || y is 0 or 4 || z is -2 or 2 ? tw : 0);
        Put(ox + 8, 1, 0, "valve"); var tank = GasRooms.Form(At(ox + 8, 1, 0)); tank.Vent = false; tank.SetAir(1); tank.PutLiquid(60, Water);
        // its cooling: radiator panels, 7 x 7 of them, on a liquid pipe from the turbine through the south wall
        for (int z = 4; z <= 6; z++) Put(ox, 1, z, "liquid_pipe"); Put(ox, 0, 6, "liquid_pipe"); int pid = Id("radiator_panel"); var part = DEFS[pid].State.Find("part");
        for (int a = 0; a < 7; a++) for (int b = 0; b < 7; b++) { int px = ox - 10 + a * 3, pz = 7 + b * 3; for (int i = 0; i < 9; i++) At(px + i % 3, 0, pz + i / 3).Set(pid, (int)part.With(0, i)); BEH[pid].OnPlace(At(px, 0, pz), pid); }
        var r = E(ox - 1, 1, 0); r.SetNum("set", 1.4); r.SetNum("temp", 560); r.SetNum("water", 500); return r; // (1.4 MW of heat: what rises by itself carries it, no pumps; 49 panels take its waste heat)
    }

    /// <summary>The habitat round x = hx: one sealed room 27 x 17 x 4 m inside of insulation, two metres of regolith on its roof; a farm (west), a common room (middle), living quarters (east),
    /// an airlock at each end, its air regulated from tanks, its warmth kept by a thermostat with heaters and radiators; power from outside through a battery in its south wall.</summary>
    static (GasRoom hall, int locks, int beds) Habitat(int hx)
    {
        int ins = Id("insulation"), xa = hx - 14, xb = hx + 14, za = -9, zb = 9; // (walls; inside xa+1..xb-1, za+1..zb-1, y 0..3)
        for (int x = xa; x <= xb; x++) for (int z = za; z <= zb; z++) for (int y = -1; y <= 6; y++) { bool shell = x == xa || x == xb || z == za || z == zb || y == -1 || y == 4; Cell(x, y, z, shell ? ins : y >= 5 ? Id("regolith") : 0); }
        // inside: two walls with doorways
        foreach (int wx in new[] { hx - 5, hx + 5 }) for (int z = za + 1; z < zb; z++) for (int y = 0; y <= 3; y++) if (!(z is 0 or 1 && y <= 1)) Cell(wx, y, z, ins);
        // the power: a battery in the south wall passes it in; a cable along the ceiling by the south wall
        Put(hx + 10, 3, zb, "battery"); E(hx + 10, 3, zb).SetNum("energy", EnergyRules.Kwh(400) * .6); for (int x = xa + 1; x < xb; x++) Put(x, 3, zb - 1, "copper_cable");
        foreach (int x in new[] { hx + 7, hx + 8, hx + 9 }) { Put(x, 2, zb - 1, "battery"); E(x, 2, zb - 1).SetNum("energy", EnergyRules.Kwh(400) * .6); }
        // the warmth: a thermostat at 21 C, two heaters, two radiators in the south wall
        Put(hx, 2, zb - 1, "thermostat"); var th = E(hx, 2, zb - 1); th.SetNum("on", 1); th.SetNum("target_c", 21); Put(hx - 3, 2, zb - 1, "heater"); Put(hx + 3, 2, zb - 1, "heater"); for (int x = xa + 2; x <= xb - 2; x++) for (int y = 0; y <= 3; y++) if (!(x == hx + 10 && y == 3)) Put(x, y, zb, "radiator"); /* (the south wall radiates: lights and machines give a habitat more heat than its insulation lets out) */
        // the farm: four rows of farmland, crops, grow lights over them on the cable
        string[] crops = { "wheat", "carrots", "potatoes", "wheat" }; int fl = Id("farmland");
        for (int r = 0; r < 4; r++) { int x = xa + 2 + r * 2; for (int z = za + 2; z <= zb - 2; z++) { Cell(x, 0, z, fl, 0); At(x, 0, z).Set(fl, FarmlandWet()); int cid = Id(crops[r]); At(x, 1, z).Set(cid, z % 3 == 0 ? 0 : Mature(cid)); BEH[cid]?.OnPlace(At(x, 1, z), cid); } for (int z = za + 1; z <= zb - 2; z += 2) { Put(x, 3, z, "grow_light"); E(x, 3, z).SetNum("mode", 1); Put(x, 3, z + 1, "copper_cable"); } /* (every other cell: a grow light gives off what it uses, and the habitat has to radiate it) */ }
        // the common room: the air's tanks on a pipe to the valve, a table, chests, lamps
        Put(hx, 1, za, "valve"); Put(hx, 1, za + 1, "gas_pipe"); foreach (int dx in new[] { -1, 1 }) { Put(hx + dx, 1, za + 1, "high_pressure_tank"); var tk = new TankStore(E(hx + dx, 1, za + 1)); tk.Set(Gas.Air, tk.MolAt(150), Gas.AirComp); }
        Put(hx - 2, 0, 2, "table"); Put(hx + 2, 0, 2, "table"); Put(hx - 3, 0, za + 1, "chest"); Put(hx + 3, 0, za + 1, "chest");
        foreach (int x in new[] { hx - 3, hx, hx + 3, hx + 7, hx + 11 }) { Put(x, 3, zb - 2, "electric_lamp"); E(x, 3, zb - 2).SetNum("mode", 1); }
        // living quarters: beds along the north wall, chests at their feet, windows
        int beds = 0; V3 n = Axis(0, 0, -1), s = -n; for (int i = 0; i < 4; i++) { int x = hx + 6 + i * 2; if (Fit("red_bed", new[] { (x, 0, za + 1), (x, 0, za + 2) }, new[] { n, s })) beds++; Put(x, 0, za + 3, "chest"); }
        for (int x = hx + 7; x <= hx + 11; x += 2) for (int y = 1; y <= 2; y++) Cell(x, y, za, Id("reinforced_glass")); // (a Window holds 0.3 bar: one blew out of the first habitat)
        for (int z = -4; z <= 4; z += 4) for (int y = 1; y <= 2; y++) Cell(xb, y, z == 0 ? 6 : z, Id("reinforced_glass"));
        // the airlocks, one at each end; then the rooms: the habitat's first, so that each panel takes its chamber
        bool east = Airlock(xb, +1), west = Airlock(xa, -1);
        var hall = GasRooms.Form(At(hx, 1, za)); if (hall == null) { var fq = GasRooms.Flood(At(hx, 1, za + 2)); var o = fq.OutFrom; throw new Exception($"the habitat's room did not form: {fq.List.Count} cells, open {fq.State}, out at x{o.X - x0} y{o.Y - y0} z{o.Z - z0} ({DEFS[o.Id]?.IdName}) to x{fq.OutTo.X - x0} y{fq.OutTo.Y - y0} z{fq.OutTo.Z - z0} ({DEFS[fq.OutTo.Id]?.IdName})"); } hall.Vent = false; hall.SetAir(Regulator.Bar); hall.Regulate = true; hall.Temp = 294.15;
        int locks = 0; foreach (var (wx, ok) in new[] { (xb, east), (xa, west) }) { var ch = ok ? GasRooms.Form(At(wx, 2, 0)) : null; if (ch != null && ch != hall) { ch.SetAir(0); locks++; } else Console.WriteLine($"MOONBASE the airlock at {wx} has no chamber of its own"); }
        return (hall, locks, beds);
    }

    /// <summary>An airlock in the habitat's end wall at x = wx, outward along +x (dir 1) or -x (-1): a chamber 3 x 3 x 3 between two pressure hatches, its panel over the inner one, a compressor and a
    /// bottle behind that inside, with two batteries; the chamber empty, the outer hatch can open.</summary>
    static bool Airlock(int wx, int dir)
    {
        int ins = Id("insulation"); V3 ex = Axis(1, 0, 0) * dir; int o = wx + 4 * dir;
        for (int k = 1; k <= 4; k++) { int x = wx + k * dir; for (int y = -1; y <= 3; y++) for (int z = -2; z <= 2; z++) { bool shell = k == 4 || y is -1 or 3 || z is -2 or 2; Cell(x, y, z, shell ? ins : 0); } }
        for (int y = 0; y <= 1; y++) for (int z = 0; z <= 1; z++) { Cell(wx, y, z, 0); Cell(o, y, z, 0); }
        var hatchCells = new Func<int, (int, int, int)[]>(x => new[] { (x, 0, 0), (x, 0, 1), (x, 1, 0), (x, 1, 1) });
        bool a = Fit("pressure_hatch_2", hatchCells(wx), new[] { ex, -ex }), b = Fit("pressure_hatch_2", hatchCells(o), new[] { ex, -ex });
        Cell(wx, 2, 0, 0); bool panel = BlockActions.Place(At(wx, 2, 0), Id("airlock_panel"), -ex, out _); int ix = wx - dir;
        bool comp = BlockActions.Place(At(ix, 2, 0), Id("gas_compressor"), ex, out _), bottle = BlockActions.Place(At(ix - dir, 2, 0), Id("high_pressure_tank"), ex, out _);
        foreach (int z in new[] { -1, 1 }) { Put(ix, 2, z, "battery"); E(ix, 2, z).SetNum("energy", EnergyRules.Kwh(400) * .8); }
        var ce = BlockStates.EntityOrNew(At(ix, 2, 0), Id("gas_compressor")); ce.SetNum("target", 200); ce.SetNum("on", 1); var tk = new TankStore(BlockStates.EntityOrNew(At(ix - dir, 2, 0), Id("high_pressure_tank"))); tk.Set(Gas.Air, tk.MolAt(20), Gas.AirComp);
        if (!(a && b && panel && comp && bottle)) Console.WriteLine($"MOONBASE airlock at {wx}: hatches {a} {b}, panel {panel}, compressor {comp}, bottle {bottle}");
        return a && b && panel && comp && bottle;
    }
}
