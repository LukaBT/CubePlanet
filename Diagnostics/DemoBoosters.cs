namespace CubePlanet;

/// <summary>
/// --demoboosters NAME: two rockets with boosters at their sides (VESSELS.md section 73) on a levelled field on Earth, one with two of them and one with four, the player in the first one's pod.
/// Space lights the boosters and the middle stage together; Space again lets the boosters go, the middle stage burns on; they fly home and land beside the field (section 82).
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The booster rocket: a middle stage 3 x 3 with three engines and 45 tanks, on it a second stage of one engine and 22 tanks, on that nine decouplers and the Command Pod with its parachutes. Round the middle stage 0, 1, 2 or 4
    /// boosters of three engines and 27 tanks, each on two side decouplers, one near its foot and one near its top; home: with four landing legs and a reaction wheel each, they fly home. Its cell (0, 0, 0) at pos, upright along ey. Asleep.</summary>
    internal static Vessel BuildBoosterRocket(string name, int boosters, V3 pos, V3 ex, V3 ey, V3 ez, bool home = false)
    {
        var v = new Vessel { Name = name, Sas = true, Asleep = true, Ex = ex, Ey = ey, Ez = ez, Pos = pos }; void P(int x, int y, int z, string n, string facing = null) => SelfTest.PutPart(v, x, y, z, Id(n), facing);
        // three by three tanks from y0 to y1: oxygen up the middle and at the sides' middles of every third layer (the engines burn 6 kg of it to 1 of hydrogen)
        void Tanks(int cx, int cz, int y0, int y1) { for (int y = y0; y <= y1; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) if (v.Get(cx + x, y, cz + z) == 0) P(cx + x, y, cz + z, x == 0 && z == 0 || (y - y0) % 3 == 1 && Math.Abs(x) + Math.Abs(z) == 1 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank"); }
        foreach (int z in new[] { -1, 0, 1 }) P(0, 0, z, "rocket_engine", "down"); foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }) P(x, 0, z, "fin", x > 0 ? "east" : "west"); Tanks(0, 0, 1, 5);
        P(0, 6, 0, "decoupler", "up"); P(0, 7, 0, "rocket_engine", "down"); Tanks(0, 0, 7, 9); foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }) { v.Set(x, 7, z, 0); P(x, 7, z, "reaction_wheel"); }
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) P(x, 10, z, "decoupler", "up"); SelfTest.PutCabin(v, 0, 11, 0, "crew_capsule"); P(0, 15, 0, "docking_hatch_1", "up"); P(0, 15, -1, "drogue_parachute", "up"); foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1) }) P(x, 15, z, "parachute", "up");
        foreach (var (dx, dz, to) in new[] { (1, 0, "east"), (-1, 0, "west"), (0, 1, "south"), (0, -1, "north") }.Take(boosters))
        {
            int cx = dx * 4, cz = dz * 4; for (int k = -1; k <= 1; k++) P(cx + dz * k, 0, cz + dx * k, "rocket_engine", "down"); Tanks(cx, cz, 1, 3); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) P(cx + x, 4, cz + z, "nose_cone");
            if (home) { v.Set(cx, 4, cz, 0); P(cx, 4, cz, "reaction_wheel"); foreach (int k in new[] { 1, -1 }) foreach (int o in new[] { 1, -1 }) P(cx + dz * 2 * k + dx * o, 1, cz + dx * 2 * k + dz * o, "landing_leg_light", "down"); }
            foreach (int y in new[] { 1, 3 }) P(dx * 2, y, dz * 2, "side_decoupler", to);
        }
        return v;
    }

    public static int RunBoostersWorld(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOBOOSTERS a world folder '{folder}' already exists: not touching it"); return 1; }
        const int hx = 30, hz = 16; Turning.On = Program.Turns ?? true; World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Reentry.LifeSize; Vessels.Clear(); LandingAutopilot.Pads.Clear(); P.on = false;
        LandingSite.Spot spot = null; bool site = false; for (int i = 0; i < 3000 && !site; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (spot.Ok && spot.Rough < 4 && spot.Alt > 3) site = FieldSite(M.Nrm(spot.Top), hx, hz, 8); } if (!site) { Console.WriteLine("DEMOBOOSTERS no dry flat place for the field"); return 1; }
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), pad = Id("launch_pad");
        for (int x = -hx; x <= hx; x++) for (int z = -hz; z <= hz; z++)
            {
                for (int y = -10; y <= -2; y++) { int bk = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (bk == 0 || bk == Water || LIQ[bk]) Cell(x, y, z, stone); } Cell(x, -1, z, Math.Abs(x) <= hx - 5 && Math.Abs(z) <= hz - 5 ? bricks : gravel); for (int y = 0; y <= 30; y++) Cell(x, y, z, 0);
            }
        var made = new List<Vessel>();
        foreach (var (px, n) in new[] { (-14, 2), (14, 4) })
        {
            for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) Cell(px + x, 0, z, pad);
            var b = At(px, 1, 0); var (ax, upg, az) = b.Axes(); V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
            var v = BuildBoosterRocket($"{(n == 2 ? "Two" : "Four")} Booster Rocket", n, b.Center - (ex + ey + ez) * .5 + ey * .02, ex, ey, ez, true); Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v); v.Asleep = false; made.Add(v);
            Board(px, -9, $"{n} SIDE BOOSTERS\nSPACE: ALL LIGHT\nSPACE AGAIN:\nTHEY FLY HOME");
        }
        for (int i = 0; i < 400; i++) VesselPhysics.Tick(.05); foreach (var v in made) GasRooms.Form(v.At(0, 11, 0))?.SetAir(Regulator.Bar);
        foreach (var v in made) { var fd = FlightData.Make(v, null, false); Console.WriteLine($"DEMOBOOSTERS   {v.Name}: {v.Mass / 1000:0.0} t, leaning {Mission.Lean(v):0.0} degrees; {string.Join("; ", fd.Stages.Select(s => $"{s.Name} {s.Mass / 1000:0.0} t, {s.Dv:0} m/s, thrust to weight {s.Twr:0.00}"))}; together {fd.Dv:0} m/s"); }
        var pod = VesselPhysics.Get(made[0]).Pod.Value; P.on = true; P.fly = P.space = false; P.ride = null; C.f = made[0].Ez * -1; C.u = made[0].Ey; Camera.CamUpdate(0); Pilot.Sit(made[0], pod.x, pod.y, pod.z); Sky.SetSun(Math.PI / 2 - spot.Lon - .7); WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOBOOSTERS saved '{name}': lat {spot.Lat * 180 / Math.PI:0.0}, lon {spot.Lon * 180 / Math.PI:0.0}, {spot.Alt:0} m, {spot.Biome}"); return 0;
    }
}
