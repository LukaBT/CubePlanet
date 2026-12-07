namespace CubePlanet;

/// <summary>
/// --demolaunch NAME [--demosecs S]: the space station of --demostation in its orbit 90 km up, and on the ground below its orbit a ground
/// station with a two-stage rocket on its launch pad, the player standing in the control building looking at it. The rocket (about 22 t,
/// 8 m tall, 3 x 3): stage 1 has 5 sea-level engines under 27 hydrogen / oxygen tanks; a decoupler; stage 2 one more of those engines, 14 tanks,
/// the command pod with two reaction wheels, 12 RCS thrusters, nose cones and a docking port on its nose. It is uncrewed: the launch autopilot
/// (<see cref="LaunchAutopilot"/>) flies it to the station and docks it at the lab's docking port. The pad lies in the station's orbit plane
/// so the launch window opens about a minute after the world starts (later when the first spot there is wet or steep). The autopilot is started before saving (the save keeps its mission,
/// so the world opens with the countdown running); then it flies the mission once here (not saved) and reports each step.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>Seconds from the world's start to the launch window.</summary>
    public const double Countdown = 60;
    /// <summary>--payload KG: cargo for the payload test, aluminium plates (168.75 kg each) in 3 x 3 layers between the pod and the nose,
    /// placed in opposite pairs (the centre when the count is odd) so the centre of mass stays on the axis. 0: the rocket as it was.</summary>
    public static double Payload;

    static void LoadSite(int xa, int xb, int ya, int yb, int za, int zb)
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

    /// <summary>A dry, nearly flat spot under the world direction dir (sets bi, f, x0, y0, z0 and loads it).</summary>
    static bool LaunchSite(V3 dir)
    {
        V3 g = dir * (R + HMAX + 20);
        bi = BlockAccess.P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; z0 = PZ; var B = bands[bi];
        if (x0 < 64 || z0 < 64 || x0 > B.fc * 32 - 64 || z0 > B.fc * 32 - 64) return false;
        double H(int x, int z) { var col = ColsOf(B, f, x >> 5, z >> 5); return col.h[(x & 31) + 32 * (z & 31)]; }
        double lo = 1e9, hi = -1e9;
        for (int x = -24; x <= 24; x += 4) for (int z = -20; z <= 28; z += 4) { double h = H(x0 + x, z0 + z); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
        if (hi - lo > 6) return false;
        y0 = (int)Math.Floor(R + H(x0, z0) - B.inner + .5);
        LoadSite(-28, 28, -10, 44, -24, 32);
        for (int y = -6; y <= 4; y++) for (int z = -20; z <= 28; z++) for (int x = -24; x <= 24; x++) if (Blk(bi, f, x0 + x, y0 + y, z0 + z) == Water) return false;
        return true;
    }

    /// <summary>The ground station: a levelled apron, the launch pad (5 x 5 at y 0), a service tower, propellant tanks and the control
    /// building (glass front toward the pad).</summary>
    static void BuildGround()
    {
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), glass = Id("glass"), wall = Id("tank_wall"), pad = Id("launch_pad");
        for (int x = -24; x <= 24; x++) for (int z = -20; z <= 28; z++)
            {
                for (int y = -8; y <= -2; y++) { int b = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (b == 0 || b == Water || LIQ[b]) Cell(x, y, z, stone); }
                bool apron = Math.Abs(x) <= 12 && z >= -12 && z <= 12, road = Math.Abs(x) <= 1 && z > 12;
                Cell(x, -1, z, apron || road ? bricks : gravel);
                for (int y = 0; y <= 40; y++) Cell(x, y, z, 0);
            }
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) Cell(x, 0, z, pad);
        // the service tower beside the pad (a 2 x 2 column of tank walls, 13 m), clear of the rocket
        for (int y = 0; y <= 12; y++) for (int x = 4; x <= 5; x++) for (int z = -1; z <= 0; z++) Cell(x, y, z, wall);
        // propellant tanks west of the pad
        for (int z = -4; z <= 4; z += 2) for (int y = 0; y <= 3; y++) { Put(-10, y, z, "liquid_hydrogen_tank"); Put(-12, y, z, "liquid_oxygen_tank"); }
        // the control building: x -7..7, z 14..22, 4 m inside, a glass front toward the pad, a door at the back
        for (int x = -7; x <= 7; x++) for (int z = 14; z <= 22; z++) for (int y = 0; y <= 5; y++)
                {
                    bool shell = x is -7 or 7 || z is 14 or 22 || y == 5;
                    if (!shell) continue;
                    bool window = z == 14 && Math.Abs(x) <= 5 && y is >= 1 and <= 3, sky = y == 5 && Math.Abs(x) <= 4 && z is >= 16 and <= 20 && (x + z) % 3 == 0, door = z == 22 && x == 0 && y <= 1;
                    Cell(x, y, z, door ? 0 : window || sky ? glass : bricks);
                }
        for (int x = -4; x <= 4; x++) Cell(x, 0, 15, bricks); // the console desk under the window
        Put(5, 0, 21, "chest");
    }

    /// <summary>The rocket as a vessel standing on the pad (its cell (0, 0, 0) on pad cell (0, 1, 0)), in the planet grid's frame there as
    /// assembling would give it.</summary>
    internal static Vessel BuildRocket()
    {
        var b = At(0, 1, 0); var v = new Vessel { Name = "Rocket", Sas = true, Asleep = true };
        var (ax, upg, az) = b.Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = b.Center - (ex + ey + ez) * .5;
        void P(int x, int y, int z, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        // stage 1: 5 engines, fins at the corners, 27 tanks (oxygen in the middle column and the middle layer's edges)
        foreach (var (x, z) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }) P(x, 0, z, "rocket_engine", "down");
        foreach (var (x, z, fc) in new[] { (1, 1, "east"), (-1, 1, "west"), (1, -1, "east"), (-1, -1, "west") }) P(x, 0, z, "fin", fc);
        for (int y = 1; y <= 3; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                    P(x, y, z, (x == 0 && z == 0) || (y == 2 && Math.Abs(x) + Math.Abs(z) == 1) ? "liquid_oxygen_tank" : "liquid_hydrogen_tank");
        P(0, 4, 0, "decoupler", "up");
        // stage 2: a sea-level engine (a vacuum engine has too little thrust lit low in the air: thrust to weight 0.6 at sea level, 1.5 at
        // 21 km; this one 2.0 and 2.4 for 3 % less Isp in vacuum) in the middle of its lowest layer, 14 tanks (4 oxygen) round it and the pod; the pod with two
        // reaction wheels; 12 RCS thrusters; the nose: nose cones round the docking port
        P(0, 5, 0, "rocket_engine", "down");
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
            {
                if (x != 0 || z != 0) P(x, 5, z, x != 0 && z == 0 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank");
                if (Math.Abs(x) == 1 && Math.Abs(z) == 1) P(x, 6, z, "liquid_hydrogen_tank");
            }
        // the cargo (the payload test), then the nose: nose cones round the docking port
        int plates = (int)Math.Round(Payload / DEFS[Id("aluminium_plate")].Mass), layers = (plates + 8) / 9;
        for (int l = 0; l < layers; l++)
        {
            int n = Math.Min(9, plates - l * 9);
            if (n % 2 == 1) P(0, 7 + l, 0, "aluminium_plate");
            var pairs = new[] { (1, 0), (0, 1), (1, 1), (1, -1) };
            for (int k = 0; k < n / 2; k++) { var (x, z) = pairs[k]; P(x, 7 + l, z, "aluminium_plate"); P(-x, 7 + l, -z, "aluminium_plate"); }
        }
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) P(x, 7 + layers, z, x == 0 && z == 0 ? "docking_port" : "nose_cone", x == 0 && z == 0 ? "up" : null);
        P(0, 6, 0, "command_pod"); P(1, 6, 0, "reaction_wheel"); P(-1, 6, 0, "reaction_wheel"); P(0, 6, 1, "liquid_oxygen_tank"); P(0, 6, -1, "liquid_oxygen_tank");
        foreach (int y in new[] { 5, 7 }) { P(2, y, 0, "rcs_thruster", "east"); P(-2, y, 0, "rcs_thruster", "west"); P(0, y, 2, "rcs_thruster", "south"); P(0, y, -2, "rcs_thruster", "north"); }
        P(2, 6, 0, "rcs_thruster", "down"); P(-2, 6, 0, "rcs_thruster", "down"); P(0, 6, 2, "rcs_thruster", "up"); P(0, 6, -2, "rcs_thruster", "up");
        // fuel lines: the RCS beside the pod and by the nose touch no tank: pipes from the corner hydrogen tanks (y 6) out to them
        foreach (var (x, z) in new[] { (2, 1), (-2, -1), (-1, 2), (1, -2) }) { P(x, 6, z, "liquid_pipe"); P(x, 7, z, "liquid_pipe"); }
        Vessels.Add(v); return v;
    }

    public static int RunLaunch(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOLAUNCH a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        var sp = MakeStation(up, along, h, out string why);
        if (sp == null) { Console.WriteLine($"DEMOLAUNCH {why}"); return 1; }
        var st = sp.V; st.Name = "Station";
        // the pad: in the orbit plane, behind the station by the launch lead plus a minute (the countdown), or further back where it is dry and flat
        V3 rt = st.ToWorld(st.CoM), nrm = M.Nrm(M.Cross(rt, st.Vel)); double r2 = rt.Len, n2 = Math.Sqrt(PlanetBody.Mu / (r2 * r2 * r2));
        double ang = LaunchAutopilot.LaunchLead(r2) - n2 * Countdown; bool site = false; int tries = 0; // the station leads the pad by ang now
        for (; tries < 200 && !site; tries++) site = LaunchSite(M.Rot(M.Nrm(rt), nrm, -(ang - tries * .004)));
        if (!site) { Console.WriteLine("DEMOLAUNCH no dry flat place under the orbit"); return 1; }
        BuildGround();
        bool onWas = P.on; P.on = false; var rocket = BuildRocket(); P.on = onWas;
        // the player in the control building, looking out at the rocket
        V3 feet = At(0, 0, 18).Center, upv = M.Nrm(feet); feet -= upv * .5;
        P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = feet; var look = At(0, 5, 0).Center;
        C.x = feet.X + upv.X * 1.6; C.y = feet.Y + upv.Y * 1.6; C.z = feet.Z + upv.Z * 1.6; C.f = M.Nrm(look - new V3(C.x, C.y, C.z)); C.u = upv; C.orbit = false;
        Camera.CamUpdate(0);
        double tanks = VesselPhysics.Get(rocket).Tanks.Sum(t => rocket.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0);
        string report = $"DEMOLAUNCH radius {R:0} m; Station {st.Count} blocks, {Mass.Text(st.Mass)}, {(r2 - R) / 1000:0} km up; ground station {tries - 1} tries on " +
                        $"({(ang - (tries - 1) * .004) * 180 / Math.PI:0.0} deg behind it, ground {(At(0, 0, 0).Center.Len - R):0} m); Rocket {rocket.Count} blocks, {Mass.Text(rocket.Mass)} ({Mass.Text(tanks)} propellant), " +
                        $"{rocket.MaxY - rocket.MinY + 1} m tall; payload {Mass.Text(rocket.Cells().Count(c => c.id == Id("aluminium_plate")) * DEFS[Id("aluminium_plate")].Mass)}; launch window in about {Countdown + (tries - 1) * .004 / n2:0} s";
        // the launch autopilot is started before saving: the world opens with its countdown running
        if (!LaunchAutopilot.Start(rocket, st)) { Console.WriteLine("DEMOLAUNCH the rocket has no pod"); return 1; }
        WorldSave.SaveTo(folder, name);
        Console.WriteLine(report); Console.WriteLine($"DEMOLAUNCH saved '{name}' in {folder}");
        var saved = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "vessels", "vessels.json")))?["launch_autopilot"] as System.Text.Json.Nodes.JsonObject;
        LaunchAutopilot.V = null; LaunchAutopilot.Load(saved);
        if (LaunchAutopilot.V != rocket || LaunchAutopilot.Target != st || LaunchAutopilot.Phase != LaunchAutopilot.Pad) { Console.WriteLine("DEMOLAUNCH the saved mission does not load back"); return 1; }
        Console.WriteLine($"DEMOLAUNCH the mission is in the save: {saved.ToJsonString()}");

        // then it flies the mission (not saved)
        int logged = 0; double log = 0, t = 0;
        while (t < secs && LaunchAutopilot.Phase < LaunchAutopilot.Done)
        {
            double dt = 1; // VesselPhysics.Tick steps the autopilot in tenths of a second when it flies
            VesselPhysics.Tick(dt); t += dt;
            for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"DEMOLAUNCH {LaunchAutopilot.Log[logged]}");
            if (t >= log) { log += 30; Console.WriteLine($"DEMOLAUNCH {t,7:0} s  {LaunchAutopilot.State}"); }
        }
        for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"DEMOLAUNCH {LaunchAutopilot.Log[logged]}");
        var all = Vessels.All.Select(o => $"{o.Name} {o.Count} blocks {(o.ToWorld(o.CoM).Len - R) / 1000:0.0} km").ToList();
        Console.WriteLine($"DEMOLAUNCH {(LaunchAutopilot.Phase == LaunchAutopilot.Done ? "DOCKED" : "NOT DOCKED: " + LaunchAutopilot.State)} after {t:0} s; vessels: {string.Join(", ", all)}");
        return LaunchAutopilot.Phase == LaunchAutopilot.Done ? 0 : 1;
    }
}
