namespace CubePlanet;

/// <summary>--demopod NAME: a command pod and a lander's cabin standing on open ground, to look at them and walk in (VESSELS.md section 70).</summary>
public static partial class DemoWorld
{
    public static int RunPodWorld(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOPOD a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false;
        LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.1 + .013 * (i % 50), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3) break; }
        V3 top = spot.Top, ey = M.Nrm(top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))), ez = M.Cross(ex, ey); int n = 0;
        foreach (string pod in new[] { "crew_capsule", "lander_cabin" })
        {
            var v = new Vessel { Name = DEFS[Id(pod)].Name, Sas = true, Asleep = false, Ex = ex, Ey = ey, Ez = ez, Pos = top + ey * .02 + ex * (n++ * 8) - (ex + ez) * .5 }; SelfTest.PutCabin(v, 0, 0, 0, pod); Vessels.Add(v); v.RefreshContents(); GasRooms.Form(v.At(0, 0, 0))?.SetAir(Regulator.Bar);
        }
        for (int i = 0; i < 400; i++) VesselPhysics.Tick(.05);
        P.on = true; P.fly = P.space = false; P.ride = null; P.p = top + ey * 1.2 - ez * 9 + ex * 3; C.f = ez; C.u = ey; Camera.CamUpdate(0); Sky.SetSun(Math.PI / 2 - spot.Lon - .7); WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOPOD saved '{name}'"); foreach (var v in Vessels.All) { string E(double x, double y, double z) { V3 q = v.ToWorld(new V3(x + .5, y, z + .5)); return System.FormattableString.Invariant($"{q.X:0.00},{q.Y:0.00},{q.Z:0.00}"); } Console.WriteLine($"EYES {v.Id} front eye={E(3, 3, -8)},{E(0, 2, 0)} back eye={E(-4, 4.5, 7)},{E(0, 2, 0)} in eye={E(0, 2.6, -1.3)},{E(0, 1.6, 1.4)} indoor eye={E(.8, 2.6, 1)},{E(-.2, 1.6, -2)}"); }
        return 0;
    }

    /// <summary>--demoreentry NAME: in a Command Pod at the top of the Earth's air, coming back from as far as the Moon, a nearly empty aluminium tank and a steel plate beside it (VESSELS.md section 72): the tank burns up, the plate glows.</summary>
    public static int RunReentryWorld(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOREENTRY a world folder '{folder}' already exists: not touching it"); return 1; }
        Turning.On = Program.Turns ?? true; World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Reentry.LifeSize; Vessels.Clear(); P.on = false;
        if (Turning.On) Orrery.Season(false); double air = LaunchAutopilot.AirTop, r = World.R + air - 10, rp = World.R + air * .3, a = (rp + World.R * 30) / 2, s = Math.Sqrt(PlanetBody.Mu * (2 / r - 1 / a)), across = Math.Sqrt(PlanetBody.Mu * (2 / rp - 1 / a)) * rp / r;
        for (int i = 0; i < 400; i++)
        {
            Vessels.Clear(); double lon = i * .41, lat = .25 * Math.Sin(i * 1.7); V3 up = new(Math.Cos(lat) * Math.Cos(lon), Math.Sin(lat), Math.Cos(lat) * Math.Sin(lon)), side = M.Nrm(new V3(0, 1, 0) - up * up.Y); V3 vel = side * across - up * Math.Sqrt(Math.Max(0, s * s - across * across)) - M.Cross(Turning.W, up * r), ey = M.Nrm(vel) * -1, ex = M.Nrm(M.Cross(ey, up)), ez = M.Cross(ex, ey);
            Vessel New(string n, double off) => new() { Name = n, Sas = true, Asleep = false, Ex = ex, Ey = ey, Ez = ez, Pos = up * r + ex * off, Vel = vel };
            var pod = New("Command Pod", 0); SelfTest.PutCabin(pod, 0, 0, 0, "crew_capsule"); SelfTest.PutPart(pod, 0, 4, 0, Id("docking_hatch_1"), "up"); SelfTest.PutPart(pod, 0, 4, -1, Id("drogue_parachute"), "up"); foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1) }) SelfTest.PutPart(pod, x, 4, z, Id("parachute"), "up"); Vessels.Add(pod); pod.RefreshContents();
            if (CapsuleReturn.Lands(pod, out double main, out double first) is not { } at) continue;
            foreach (var c in VesselPhysics.Get(pod).Chutes) { var e = Parachutes.Ent(pod, c); e.SetNum("auto", 1); e.SetNum("auto_h", c.D.Diameter < 20 ? first : main); } GasRooms.Form(pod.At(0, 0, 0))?.SetAir(Regulator.Bar);
            foreach (var (n, block, off) in new[] { ("Aluminium Tank", "liquid_oxygen_tank", 12), ("Steel Plate", "steel_plate", -10) }) { var o = New(n, off); for (int x = -1; x <= 1; x++) for (int y = 0; y < (off > 0 ? 6 : 1); y++) for (int z = -1; z <= 1; z++) { SelfTest.PutPart(o, x, y, z, Id(block)); o.Entity(x, y, z)?.SetNum("fill", 120); } Vessels.Add(o); o.RefreshContents(); } // (about as heavy for their drag as the pod: they stay near it)
            var seat = Cabin.Seat(pod.At(0, 0, 0)); P.on = true; P.fly = false; Pilot.Sit(pod, seat.X, seat.Y, seat.Z); C.u = up; C.f = M.Nrm(ex + ey * -.45 - up * .1); Sky.SetSun(Math.PI / 2 + Math.Atan2(M.Nrm(at).Z, M.Nrm(at).X) - .9); WorldSave.SaveTo(folder, name);
            Console.WriteLine($"DEMOREENTRY saved '{name}': {vel.Len:0} m/s, {(r - World.R) / 1000:0} km up, down at lat {Math.Asin(at.Y) * 180 / Math.PI:0.0}, lon {Math.Atan2(at.Z, at.X) * 180 / Math.PI:0.0}; parachutes at {first:0} and {main:0} m");
            var had = Vessels.All.Select(v => (v, v.Name, n: v.Count, hot: 0.0, burnt: 0)).ToArray(); double t = 0; for (; t < 600 && !pod.Asleep && Vessels.All.Contains(pod); t += .05) { VesselPhysics.Tick(.05); for (int k = 0; k < had.Length; k++) if (had[k].v.Hot is { } hs) { had[k].hot = Math.Max(had[k].hot, hs.Hot); had[k].burnt = hs.Burnt; } } // (how it goes from there)
            foreach (var h in had) Console.WriteLine($"DEMOREENTRY   {h.Name}: {(Vessels.All.Contains(h.v) ? h.v.Count : 0)} of {h.n} blocks left after {t:0} s, hottest {h.hot - 273:0} C, {h.burnt} burnt, {h.v.Vel.Len:0.0} m/s"); return 0;
        }
        Console.WriteLine("DEMOREENTRY no dry place to come down on"); return 1;
    }

    /// <summary>Half the rockets' field (cells) along x and z; the middles of its pads along x: Starship, Moon Rocket, Crew Rocket, Capsule Rocket.</summary>
    const int RocketsHx = 76, RocketsHz = 28; static readonly int[] RocketPads = { -52, -10, 20, 46 };

    /// <summary>--demorockets NAME: four rockets on their pads on a levelled field on Earth (VESSELS.md section 71): the Starship, the Moon Rocket (with its lander), the Crew Rocket and the small Capsule Rocket; beside the
    /// two with a Command Pod a tower with a lift up to its hatch. The player on the ground before them.</summary>
    public static int RunRocketsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOROCKETS a world folder '{folder}' already exists: not touching it"); return 1; }
        Turning.On = Program.Turns ?? true; World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Reentry.LifeSize; Vessels.Clear(); LandingAutopilot.Pads.Clear(); P.on = false;
        // a dry, level field near the equator (what the ground's turning gives, it gives most there)
        LandingSite.Spot spot = null; bool site = false; for (int i = 0; i < 3000 && !site; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 4 && spot.Alt > 3) site = FieldSite(M.Nrm(spot.Top), RocketsHx, RocketsHz, 8); } if (!site) { Console.WriteLine("DEMOROCKETS no dry flat place for the field"); return 1; }
        if (RocketField(false) is not { } crewed) return 1;
        var here = At(4, 0, -26); V3 up = M.Nrm(here.Center), to = At(4, 0, 0).Center - here.Center; P.on = true; P.fly = P.space = false; P.ride = null; P.p = here.Center - up * .4; C.f = M.Nrm(to + up * to.Len * .5); C.u = up; Camera.CamUpdate(0); Sky.SetSun(Math.PI / 2 - spot.Lon - .7); WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOROCKETS saved '{name}': lat {spot.Lat * 180 / Math.PI:0.0}, lon {spot.Lon * 180 / Math.PI:0.0}, {spot.Alt:0} m, {spot.Biome}, {Vessels.All.Sum(v => v.Count)} blocks in {Vessels.All.Count} rockets");
        string Eye(double x, double y, double z) { var p = At((int)x, (int)y, (int)z).Center; return System.FormattableString.Invariant($"{p.X:0.0},{p.Y:0.0},{p.Z:0.0}"); } int hm = crewed[0].r.Pod.y;
        Console.WriteLine($"EYES all eye={Eye(4, 26, -62)},{Eye(-8, 16, 0)} moon eye={Eye(4, 38, -26)},{Eye(-10, 24, 0)} gang eye={Eye(-10, hm + 5, -9)},{Eye(-10, hm + 3, 0)} lift eye={Eye(-4, 3, -16)},{Eye(-10, 2, -9)}"); return 0;
    }
    const int BoosterPad = 68;
    /// <summary>The rockets on their pads on the field round the site's (0, 0), their towers, the pads the landing autopilot knows; booster: one more with two boosters at its sides. Null: one of them could not be built.</summary>
    static List<(int px, CrewRocket r)> RocketField(bool booster)
    {
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), pad = Id("launch_pad");
        for (int x = -RocketsHx; x <= RocketsHx; x++) for (int z = -RocketsHz; z <= RocketsHz; z++)
            {
                for (int y = -10; y <= -2; y++) { int bk = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (bk == 0 || bk == Water || LIQ[bk]) Cell(x, y, z, stone); } Cell(x, -1, z, Math.Abs(x) <= RocketsHx - 5 && Math.Abs(z) <= RocketsHz - 5 ? bricks : gravel); for (int y = 0; y <= 42; y++) Cell(x, y, z, 0);
            }
        foreach (int px in booster ? RocketPads.Append(BoosterPad) : RocketPads) for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) Cell(px + x, 0, z, pad);
        // the rockets, each on its pad's middle, upright, its sides along the grid's
        (V3 pos, V3 ex, V3 ey, V3 ez) On(int px) { var b = At(px, 1, 0); var (ax, upg, az) = b.Axes(); V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex)); return (b.Center - (ex + ey + ez) * .5, ex, ey, ez); }
        var s = On(RocketPads[0]); StarshipTanker = false; var star = BuildStarship(s.pos, s.ex, s.ey, s.ez, FleetBoosterProp * 1000, FleetShipProp * 1000, 0, out string rep); Console.WriteLine("DEMOROCKETS " + rep); if (star == null) return null;
        var crewed = new List<(int px, CrewRocket r)>(); for (int k = 1; k <= 2; k++) { var q = On(RocketPads[k]); var b = BuildCrewRocket(k == 1, q.pos + q.ey * .02, q.ex, q.ey, q.ez, out rep); Console.WriteLine("DEMOROCKETS " + rep); if (b is not { } r) return null; crewed.Add((RocketPads[k], r)); }
        var c = On(RocketPads[3]); var small = BuildCapsuleRocket("Capsule Rocket", c.pos + c.ey * .02, c.ex, c.ey, c.ez, false); Vessels.Add(small); small.RefreshContents(); VesselPhysics.WeighTanks(small);
        if (booster) { var q = On(BoosterPad); var tb = BuildBoosterRocket("Booster Rocket", 2, q.pos + q.ey * .02, q.ex, q.ey, q.ez); Vessels.Add(tb); tb.RefreshContents(); VesselPhysics.WeighTanks(tb); Board(BoosterPad, -9, "BOOSTER ROCKET\nSPACE: ALL LIGHT\nSPACE AGAIN:\nBOOSTERS GO"); }
        foreach (var (px, r) in crewed) LaunchTower(px, r.Pod.y + 2, r.V.Name);
        foreach (var (px, z, text) in new[] { (RocketPads[0], -12, "STARSHIP\nBOTH STAGES LAND\nTHEMSELVES"), (RocketPads[3], -9, "CAPSULE ROCKET\nUP AND BACK DOWN\nUNDER PARACHUTES") }) Board(px, z, text);
        foreach (var v in Vessels.All.Where(v => v != star)) v.Asleep = false; for (int i = 0; i < 400; i++) VesselPhysics.Tick(.05); for (int i = 0; i < 60; i++) BlockActions.Tick(.1); foreach (var (px, r) in crewed) { var m = E(px, r.Pod.y + 4, -12); Elevator.Call(m, -2); for (int i = 0; i < 200; i++) { BlockActions.Tick(.1); Elevator.Update(.1, false, false); } double top = m.Num("fy"); Elevator.Call(m, Elevator.Bottom(m)); for (int i = 0; i < 200; i++) { BlockActions.Tick(.1); Elevator.Update(.1, false, false); } Console.WriteLine($"DEMOROCKETS   the lift at {r.V.Name} went to {top + r.Pod.y + 4:0.0} and is back at {m.Num("fy") + r.Pod.y + 4:0.0}, {m.Num("energy"):0.0} E in its motor"); }
        foreach (var v in Vessels.All) Console.WriteLine($"DEMOROCKETS   {v.Name}: {v.Mass / 1000:0} t, leaning {Mission.Lean(v):0.0} degrees");
        var at = At(RocketPads[0], 0, 0); LandingAutopilot.SetPad(at.Center + M.Nrm(at.Center) * .5); foreach (int px in RocketPads.Skip(1)) { var o = At(px, 0, 0); LandingAutopilot.Pads.Add((px == RocketPads[1] ? "Moon pad" : px == RocketPads[2] ? "Crew pad" : "Capsule pad", o.Center + M.Nrm(o.Center) * .5)); }
        return crewed;
    }
    /// <summary>A sign on a post before a rocket.</summary>
    static void Board(int px, int z, string text) { Cell(px, 0, z, Id("concrete_grey")); Cell(px, 1, z, Id("concrete_grey")); Put(px, 1, z - 1, "sign", "north"); E(px, 1, z - 1).Text = text; }
    /// <summary>A tower on the -z side of the rocket whose middle is at px: a lift from the ground up to a landing whose top is at y (the pod's floor), a metre and a half from the pod's hatch; its battery on top.</summary>
    static void LaunchTower(int px, int y, string name)
    {
        int wall = Id("concrete_grey"), near = -5, back = -8, zr = -12; // (the landing from near to back, the shaft's three cells behind it, the rails behind those)
        foreach (int x in new[] { -2, 2 }) foreach (int z in new[] { back, zr }) for (int k = 0; k <= (z == back ? y - 1 : y + 2); k++) Cell(px + x, k, z, wall);
        for (int k = 4; k < y - 3; k += 6) { foreach (int x in new[] { -2, 2 }) for (int z = back - 1; z > zr; z--) Cell(px + x, k, z, wall); for (int x = -1; x <= 1; x++) Cell(px + x, k, zr - 1, wall); }
        for (int x = -2; x <= 2; x++) { for (int z = back; z <= near; z++) Cell(px + x, y - 1, z, wall); for (int z = zr; z <= back; z++) if (Math.Abs(x) == 2 || z == back) { Cell(px + x, y - 1, z, wall); } if (Math.Abs(x) <= 1) Put(px + x, y - 1, near + 1, "stone_vertical_slab", "north"); }
        for (int z = back + 1; z <= near; z++) foreach (int x in new[] { -2, 2 }) Put(px + x, y, z, "railing", x < 0 ? "west" : "east");
        for (int k = 0; k <= y + 1; k++) Put(px, k, zr, "guide_rail"); Put(px, y + 2, zr, "elevator"); Put(px, 0, zr + 1, "elevator_car_3x3");
        Put(px + 2, y, back, "elevator_stop", "west"); Put(px + 2, 0, zr + 2, "elevator_stop", "east"); // (a stop a floor)
        Put(px + 1, y + 2, zr, "copper_cable"); Put(px + 2, y + 3, zr, "battery"); Put(px + 1, y + 3, zr, "copper_cable"); E(px + 2, y + 3, zr).SetNum("energy", BatteryBehavior.Capacity);
        var lift = E(px, y + 2, zr); Console.WriteLine($"DEMOROCKETS   the lift at {name}: floors {string.Join(", ", Elevator.Floors(lift).Select(q => q + y + 2))} (the landing {y}), car {lift.Num("car"):0}");
        Board(px + 4, back - 1, $"{name}\nLIFT TO THE POD\nIN IT: SPACE UP\nSHIFT DOWN");
    }

    /// <summary>--demorocketcheck: the crew rockets' stages, let go one after the other in empty space: what each weighs and can do.</summary>
    public static int RunRocketCheck()
    {
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false; Travel.Headless = true; V3 up = new(0, 1, 0);
        foreach (bool lander in new[] { true, false })
        {
            Vessels.Clear(); GasRooms.Reset(); var b = BuildCrewRocket(lander, up * (World.R + 150000), new V3(1, 0, 0), up, new V3(0, 0, 1), out string rep); Console.WriteLine("ROCKET " + rep); if (b is not { } r) return 1; var v = r.V; v.Asleep = false; Pilot.Sit(v, r.Pod.x, r.Pod.y + 1, r.Pod.z);
            void Say(string what) { foreach (var o in Vessels.All.ToList()) { VesselPhysics.WeighTanks(o); var (now, full) = LaunchAutopilot.ThrustToWeight(o); Console.WriteLine($"ROCKET   {what}: {o.Name}, {o.Count} blocks, y {o.MinY}..{o.MaxY}, {o.Mass / 1000:0.00} t, {LaunchAutopilot.DvLeft(o, true):0} m/s, thrust to weight {full:0.00}, ring {o.Ring?.W}, pod {VesselPhysics.Get(o).Pod}{(o == Pilot.V ? " (the pilot's)" : "")}"); } }
            Say("whole"); for (int i = 0; i < 4 && VesselPhysics.Get(Pilot.V).Decouplers.Count > 0; i++) { string s = VesselSplit.Drop(Pilot.V); for (int j = 0; j < 20; j++) VesselPhysics.Tick(.05); Say($"after {i + 1} ({s})"); }
            if (Vessels.All.FirstOrDefault(o => o.Cells().Any(c => DEFS[c.id].IdName == "lander_cabin")) is { } l) for (int i = 0; i < 2; i++) { Console.WriteLine("ROCKET   the lander's: " + VesselSplit.Drop(l)); for (int j = 0; j < 20; j++) VesselPhysics.Tick(.05); l = Vessels.All.First(o => o.Cells().Any(c => DEFS[c.id].IdName == "lander_cabin")); Say("lander " + i); }
            Pilot.Leave();
        }
        return 0;
    }
}
