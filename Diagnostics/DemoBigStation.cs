namespace CubePlanet;

/// <summary>
/// The big ring station and the hull rocket that flies to it (VESSELS.md section 20).
/// <list type="bullet">
/// <item>--demobigstation NAME: the station alone in orbit 90 km up: a ring of radius 200 m, 200 m wide, 40 m high inside (20 % of the
/// radius; 42 layers with floor and ceiling) built by its Ring Frame with 4 spokes, windows, its bearing and still spine, RCS and fuel;
/// the spine carries a node (9 x 9 x 9 inside, windows, chests), an airlock on its side (two Pressure Hatches, an Airlock Panel: the way
/// out), a habitat (7 x 7 x 11 inside: beds, chests, windows) and at its end a 3 x 3 Docking Hatch facing along the axis. Air at sea level
/// through the hall, spokes, hub, bearing passage, node and habitat; the ring at 1 g (2.1 rpm). The player stands in the hall.</item>
/// <item>--demoearthlaunch NAME: the same station, its orbit over a launch pad on the planet, and on the pad the Starship (DemoStarship.cs):
/// a booster and a ship on one 9 m Hull Frame, 122 m tall, 5,000 t at liftoff with its cargo, a 3 x 3 Docking Hatch on the ship's nose. The
/// player sits in the ship's command pod: G starts the launch autopilot (it waits for the window, flies up, docks). (The earlier
/// single-stage hull rocket, <see cref="BuildHullRocket()"/>, stays for the self-tests.)</item>
/// </list>
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The station's still part, past the Ring Frame's vestibule (o: cells along the ring's axis from the frame, out past its
    /// face): the node's inside o 12..20, the habitat's 22..32, its end wall (the docking hatch) 33.</summary>
    const int NodeLo = 12, NodeHi = 20, HabLo = 22, HabHi = 32;

    /// <summary>Builds the big station in orbit h m up, at the world direction up, moving along fwd (unit, across up); listed, spun to 1 g,
    /// its air at sea level. Returns its bearing (null and why when something did not go in).</summary>
    internal static Bearing BuildBigStation(V3 up, V3 fwd, double h, out string why)
    {
        why = null;
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        int Fc(int blk, string fs) { var ff = DEFS[blk].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, fs))); }
        var v = new Vessel { Name = "Ring Station", Asleep = false, Sas = false };
        // the ring's axis (and the still part's, with the docking hatch at its end) across the orbit's plane: a ship holding still off the
        // hatch feels the least tide there (out of the plane it is n^2 z and pulls back, along the up 3 n^2 x and pushes away)
        v.Ez = M.Nrm(M.Cross(up, fwd)); v.Ex = up; v.Ey = M.Cross(v.Ez, v.Ex); v.Pos = up * (R + h);
        int plate = Plate(), frame = Id("ring_frame");
        for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) v.Set(x, y, -1, plate, PlateFacing(plate, "south")); // the core's deck behind the frame
        v.Set(0, 0, 0, frame, Fc(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State));
        Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), fwd * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1; // (still among the stars: still over the ground it tumbled once a day, its two halves at different speeds)
        var e = v.Entity(0, 0, 0);
        e.SetNum("radius", 200); e.SetNum("width", 200); e.SetNum("layers", 42); e.SetNum("spokes", 2); e.SetNum("windows", 1); e.SetNum("bearing", 1); e.SetNum("rcs", 1); e.SetNum("power", 3); // a diamond cable trunk down every spoke
        int f = (int)Math.Round(VesselPhysics.NorthDir(DEFS[frame], v.StateAt(0, 0, 0)).Z); int Zo(int o) => f * o;
        e.SetNum("build", 1); for (int t = 0; t < 40000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
        var b = Bearings.Of(v); if (b == null) { why = "the bearing didn't engage"; return null; }
        var ring = b.Ring; var sp = b.Spine; var rb = ring.Ring; int cz = rb.W / 2;

        // ---- the still part: the frame's docking hatch at the vestibule's end comes out (the node goes on there), then the node, the airlock on
        //      its +x side, the habitat past it and the docking hatch in the habitat's end
        void Put(int x, int y, int o, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            sp.Set(x, y, Zo(o), id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) sp.Set(a, c, Zo(11), 0);
        // walls: tank walls (20 bar), the node's back wall (o 11) over the vestibule's end, open in the middle into it
        for (int o = 11; o <= NodeHi + 1; o++)
            for (int a = -5; a <= 5; a++) for (int c = -5; c <= 5; c++)
                {
                    bool shell = Math.Max(Math.Abs(a), Math.Abs(c)) == 5 || o == 11 || o == NodeHi + 1, door = Math.Abs(a) <= 1 && Math.Abs(c) <= 1 && o is 11 or NodeHi + 1;
                    if (shell && !door) Put(a, c, o, "tank_wall");
                }
        for (int o = NodeHi + 1; o <= HabHi + 1; o++)
            for (int a = -4; a <= 4; a++) for (int c = -4; c <= 4; c++)
                {
                    bool shell = Math.Max(Math.Abs(a), Math.Abs(c)) == 4 || o == HabHi + 1, door = Math.Abs(a) <= 1 && Math.Abs(c) <= 1;
                    if (shell && !door && sp.Get(a, c, Zo(o)) == 0) Put(a, c, o, "tank_wall");
                }
        // windows
        for (int o = 14; o <= 18; o++) for (int k = -2; k <= 2; k++) { Put(-5, k, o, "tank_window"); Put(k, 5, o, "tank_window"); Put(k, -5, o, "tank_window"); }
        foreach (int o in new[] { 24, 27, 30 }) for (int k = -1; k <= 1; k++) { Put(4, k, o, "tank_window"); Put(-4, k, o, "tank_window"); Put(k, 4, o, "tank_window"); }
        // the airlock chamber on the node's +x side: inside x 6..8, y -1..1, o 15..17; walls round it; the hatches' openings and the panel's
        // place left for placing
        for (int a = 5; a <= 9; a++) for (int c = -2; c <= 2; c++) for (int o = 14; o <= 18; o++)
                    if ((a is 5 or 9 || Math.Abs(c) == 2 || o is 14 or 18) && sp.Get(a, c, Zo(o)) == 0) Put(a, c, o, "tank_wall");
        foreach (int a in new[] { 5, 9 }) for (int c = -1; c <= 0; c++) for (int o = 15; o <= 16; o++) sp.Set(a, c, Zo(o), 0);
        sp.Set(5, 1, Zo(17), 0);
        // the habitat's end: the docking hatch's opening
        for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) sp.Set(a, c, Zo(HabHi + 1), 0);
        // things in them: chests in the node and the habitat, the spine's reaction wheels outside the node
        foreach (var (a, o) in new[] { (-4, 13), (-3, 13), (-2, 13), (2, 13), (3, 13), (4, 13) }) Put(a, -4, o, "chest");
        foreach (var (a, o) in new[] { (3, 31), (2, 31), (-2, 31), (-3, 31) }) Put(a, -3, o, "chest");
        foreach (var (a, c) in new[] { (-6, 0), (0, 6), (0, -6) }) foreach (int o in new[] { 13, 19 }) Put(a, c, o, "reaction_wheel");
        V3 X = sp.DirToWorld(new V3(1, 0, 0)), Out = sp.DirToWorld(new V3(0, 0, f));
        bool ok = PlaceHatch(sp, "pressure_hatch_2", new[] { (5, -1, Zo(15)), (5, -1, Zo(16)), (5, 0, Zo(15)), (5, 0, Zo(16)) }, X) // from the node, looking out
               && PlaceHatch(sp, "pressure_hatch_2", new[] { (9, -1, Zo(15)), (9, -1, Zo(16)), (9, 0, Zo(15)), (9, 0, Zo(16)) }, X) // from the chamber, looking out
               && VesselEditing.Place(sp, 5, 1, Zo(17), Id("airlock_panel"), -X, out _) // from the chamber, looking at the node's wall
               && PlaceHatch(sp, "docking_hatch_3", new[] { (-1, -1, Zo(HabHi + 1)), (1, -1, Zo(HabHi + 1)), (-1, 1, Zo(HabHi + 1)), (1, 1, Zo(HabHi + 1)) }, Out); // from the habitat, looking out
        if (!ok) { why = "the airlock's or the docking hatch's blocks did not go in"; return null; }
        // beds in the habitat: on its floor (y -3) along the sides, as a player would
        int bed = Id("red_bed"), beds = 0;
        foreach (var (a, o) in new[] { (-3, 23), (-3, 26), (3, 23), (3, 26) })
        {
            if (!VesselEditing.Place(sp, a, -3, Zo(o), bed, Out, out _)) continue;
            if (VesselEditing.Parts(sp, a, -3, Zo(o)).Count == 2) beds++; else foreach (var (qx, qy, qz) in VesselEditing.Parts(sp, a, -3, Zo(o))) sp.Set(qx, qy, qz, 0);
        }

        // ---- the propellant depot beside the habitat, its lines to the docking hatch (VESSELS.md section 28)
        var depot = BuildStationDepot(sp, Zo, out string depWhy); if (depot == null) { why = depWhy; return null; }
        Console.WriteLine(depot);

        // ---- the hall made a place to live: ground, sky, the avenue, plazas and lifts at the spokes, the City, Farms, Village and Lake park
        int spawnI = (int)(rb.N * .75) - rb.T - 2;
        Console.WriteLine(BuildRingCity(ring));

        // ---- air: a valve in the hall's side wall high up (the hall, spokes, hub, the bearing's passage, node and habitat: one room), the
        //      airlock's chamber (its panel is its valve); both at sea level
        int valve = Id("valve"); ring.Set(Vessel.RX + spawnI + 3, 30, 0, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
        var room = GasRooms.Form(ring.At(Vessel.RX + spawnI + 3, 30, 0)); room?.SetAir(Regulator.Bar);
        var lockRoom = GasRooms.Form(sp.At(5, 1, Zo(17))); lockRoom?.SetAir(Regulator.Bar);
        if (room == null || room.Leaking) { why = $"the station's air room didn't close ({(room == null ? "none" : room.Holes + " holes")})"; return null; }
        // ---- the still part made a ship: its hydrogen tank, nuclear and ion engines, solar deck, landers' hatches and a pod to fly it from
        var drive = BuildStationDrive(b, f, out string dwhy); if (drive == null) { why = dwhy; return null; }
        Console.WriteLine(drive);
        // ---- spun up to 1 g at the floor (its RCS could do it: right click the bearing, SPIN UP), the still part held by its SAS
        b.Hr = b.Ia * Math.Sqrt(9.81 / (rb.Rout - 1)); sp.Sas = true; sp.Name = "Ring Station";
        ring.Name = "Ring Station (ring)";
        for (int t = 0; t < 300; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
        Console.WriteLine($"BIGSTATION ring {ring.Count} blocks, still part {sp.Count}; {Mass.Text(ring.Mass + sp.Mass)}; {beds} beds in the habitat; ring {Pilot.Rpm(b.RingSpin):0.00} rpm, " +
                          $"{(rb.Rout - 1) * b.RingSpin * b.RingSpin:0.00} m/s^2 at the floor; air: {room.CellCount} cells at {room.Bar:0.000} bar{(room.Leaking ? " LEAKING" : "")}, airlock {lockRoom?.CellCount} cells; {(sp.ToWorld(sp.CoM).Len - R) / 1000:0.0} km up");
        return b;
    }

    /// <summary>--demobigstation NAME: the big ring station alone, the player standing in its hall.</summary>
    public static int RunBigStation(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOBIGSTATION a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        Vessels.Clear(); GasRooms.Reset(); bool onWas = P.on; P.on = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var b = BuildBigStation(up, along, h, out string why); if (b == null) { Console.WriteLine("DEMOBIGSTATION " + why); return 1; }
        P.on = onWas; SpawnInRing(b.Ring); Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOBIGSTATION {VesselPhysics.FeltAt(b.Ring, P.p).Len:0.00} m/s^2 at the player's feet; built in {sw.Elapsed.TotalSeconds:0} s; saved '{name}' in {folder}");
        return 0;
    }

    /// <summary>The hull rocket on the pad (its frame on pad cell (0, 1, 0)): built by its Hull Frame and finished (engines, pod, reaction
    /// wheels, RCS pods), its tanks filled.</summary>
    internal static Vessel BuildHullRocket()
    {
        var b = At(0, 1, 0); var (ax, upg, az) = b.Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        return BuildHullRocket(b.Center - (ex + ey + ez) * .5, ex, ey, ez);
    }
    /// <summary>The hull rocket with its cell (0, 0, 0) at pos and its grid along ex, ey, ez (asleep, at rest).</summary>
    internal static Vessel BuildHullRocket(V3 pos, V3 ex, V3 ey, V3 ez)
    {
        var v = new Vessel { Name = "Hull Rocket", Sas = true, Asleep = true };
        v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = pos;
        void Pv(int x, int y, int z, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        // under the hull: pipes out of the frame, 8 engines on them, 16 reaction wheels in the rest of the layer
        foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Pv(x, 0, z, "liquid_pipe");
        foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1), (2, 0), (-2, 0), (0, 2), (0, -2) }) Pv(x, 0, z, "methane_engine", "down");
        foreach (var (x, z) in new[] { (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (-1, 2), (1, -2), (-1, -2), (3, 0), (-3, 0), (0, 3), (0, -3), (2, 2), (2, -2), (-2, 2), (-2, -2) }) Pv(x, 0, z, "reaction_wheel");
        // the frame: 9 m across, 22 m of hull and a 9 m nose with a docking hatch on its flat top; tanks (oxygen, then methane) up to the
        // bulkhead at 11, the crew space above it with decks at 14, 18, 22 and 26
        Pv(0, 0, 0, "hull_frame"); var fe = v.Entity(0, 0, 0); var beh = (HullFrameBehavior)BEH[Id("hull_frame")];
        fe.SetNum("diameter", 9); fe.SetNum("length", 22); fe.SetNum("nose", 1); fe.SetNum("open_top", 2);
        foreach (var (lv, mk) in new[] { (11, 2), (14, 1), (18, 1), (22, 1), (26, 1) }) { fe.SetNum("level", lv); beh.UiSet(fe, "mark", mk); }
        beh.UiSet(fe, "best", 1); // the oxygen-methane bulkhead below the crew space's
        Pv(2, 15, 0, "command_pod"); // on the lowest deck (the frame leaves a cell already taken as it is)
        foreach (var (x, z) in new[] { (-2, 2), (-2, -2) }) Pv(x, 15, z, "chest");
        Pv(2, 15, 2, "valve"); // the crew space's air (its room's valve, on the lowest deck)
        Vessels.Add(v);
        beh.UiSet(fe, "build", 1); for (int i = 0; i < 400 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1);
        // RCS pods outside the skin: 4 round the top of the hull's straight part, 4 round its bottom; each a hydrogen and an oxygen tank
        // (their fuel lines: the thrusters touch them) and 6 thrusters (out, up or down, and both ways round)
        foreach (var (y, end) in new[] { (20, "up"), (2, "down") })
            foreach (var (dx, dz, outF, side1, side2) in new[] { (1, 0, "east", "south", "north"), (-1, 0, "west", "south", "north"), (0, 1, "south", "east", "west"), (0, -1, "north", "east", "west") })
            {
                int px = dx * 5, pz = dz * 5; int sx = dz != 0 ? 1 : 0, sz = dx != 0 ? 1 : 0; // (round the hull: across the way out)
                Pv(px, y, pz, "liquid_hydrogen_tank"); Pv(px, y + 1, pz, "liquid_oxygen_tank");
                Pv(px + dx, y, pz + dz, "rcs_thruster", outF); Pv(px + dx, y + 1, pz + dz, "rcs_thruster", outF);
                if (end == "up") Pv(px, y + 2, pz, "rcs_thruster", "up"); else Pv(px, y - 1, pz, "rcs_thruster", "down");
                if (end == "up") Pv(px, y - 1, pz, "rcs_thruster", "down"); else Pv(px, y + 2, pz, "rcs_thruster", "up");
                Pv(px + sx, y, pz + sz, "rcs_thruster", side1); Pv(px - sx, y, pz - sz, "rcs_thruster", side2);
            }
        // air in the crew space at sea level; fill: the tanks at their ports (the pods' tanks come full)
        GasRooms.Form(v.At(2, 15, 2))?.SetAir(Regulator.Bar);
        var tp = BEH[Id("tank_port")];
        foreach (var c in v.Cells().Where(q => BEH[q.id] is TankPortBehavior).ToList()) { var room = GasRooms.Form(v.At(c.x, c.y, c.z)); tp.UiSet(v.Entity(c.x, c.y, c.z), "fill", 1); }
        v.RefreshContents(); VesselPhysics.Burn(v, VesselPhysics.Get(v), v.ToWorld(v.CoM), 0, 0); v.Asleep = true; v.Vel = new V3(); v.AngVel = new V3();
        return v;
    }

    /// <summary>--demoearthlaunch NAME: the big station in orbit over a launch pad, and the hull rocket on the pad, the player in its pod.</summary>
    public static int RunEarthLaunch(string name, double secs)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOEARTHLAUNCH a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        // the pad first (a dry flat place), then the station's orbit over it: the pad in its plane, the station leading it by the launch lead
        // plus Lead s (the window opens that long after the world starts)
        bool site = false; for (int t = 0; t < 300 && !site; t++) site = LaunchSite(M.Rot(up0, side, t * .002));
        if (!site) { Console.WriteLine("DEMOEARTHLAUNCH no dry flat place"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); bool onWas = P.on; P.on = false;
        V3 padUp = M.Nrm(At(0, 0, 0).Center), nrm = M.Nrm(M.Cross(padUp, Math.Abs(padUp.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double r2 = R + h, n2 = Math.Sqrt(PlanetBody.Mu / (r2 * r2 * r2)), ang = LaunchAutopilot.GuidedLead(r2) - n2 * EarthLead; // (the Starship climbs the guided way)
        V3 stUp = M.Rot(padUp, nrm, ang), fwd = M.Nrm(M.Cross(nrm, stUp)); // (moving away from the pad: it leads)
        var b = BuildBigStation(stUp, fwd, h, out string why); if (b == null) { Console.WriteLine("DEMOEARTHLAUNCH " + why); return 1; }
        // the ground: an apron, the pad, a tower
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), pad = Id("launch_pad"), wall = Id("tank_wall");
        for (int x = -24; x <= 24; x++) for (int z = -20; z <= 28; z++)
            {
                for (int y = -8; y <= -2; y++) { int bk = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (bk == 0 || bk == Water || LIQ[bk]) Cell(x, y, z, stone); }
                Cell(x, -1, z, Math.Abs(x) <= 20 && Math.Abs(z) <= 16 ? bricks : gravel);
                for (int y = 0; y <= 140; y++) Cell(x, y, z, 0);
            }
        for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) Cell(x, 0, z, pad);
        for (int y = 0; y <= 130; y++) for (int x = 21; x <= 23; x++) for (int z = -1; z <= 1; z++) if (x != 22 || z != 0 || y % 10 == 0) Cell(x, y, z, wall); // the tower, clear of the rocket going up and of the ship coming down (10 m off, the ship hit its top)
        StarshipTanker = EnvNum("CP_SSTANKER", 1) > .5;
        StarshipBoosterProp = EnvNum("CP_SSBOOST", StarshipTanker ? TankerBoosterProp : StarshipBoosterProp); StarshipShipProp = EnvNum("CP_SSSHIP", StarshipShipProp); // (a tanker: its tanks to the brim and no steel, for the depot)
        var rocket = BuildStarship(StarshipBoosterProp, StarshipShipProp, out string ssr); StarshipTanker = false;
        if (rocket == null) { Console.WriteLine("DEMOEARTHLAUNCH the Starship: " + ssr); return 1; }
        Console.WriteLine("DEMOEARTHLAUNCH Starship: " + ssr);
        LandingAutopilot.SetPad(At(0, 0, 0).Center + M.Nrm(At(0, 0, 0).Center) * .5); // (the landing autopilot's home pad)
        // the player in the ship's pod
        var (px, py, pz) = StarshipPod;
        P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = rocket.ToWorld(px + .5, py + .1, pz + 1.5); C.f = rocket.Ex; C.u = rocket.Ey;
        Camera.CamUpdate(0); Pilot.Sit(rocket, px, py, pz);
        var inf = VesselPhysics.Get(rocket); double thrust = inf.Engines.Where(q => !q.D.Rcs && inf.Seg.GetValueOrDefault(q.Key) == inf.Seg.GetValueOrDefault(inf.Engines.OrderBy(o => o.Y).First().Key)).Sum(q => q.D.Thrust(1.01325)); // (the first stage)
        double prop = rocket.Mass - DryMass(rocket);
        string tankText = string.Join(", ", rocket.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => { var tr = TankPortBehavior.Tank(rocket.At(q.x, q.y, q.z)); return $"port at {q.y}: {tr?.Free:0} m3 {Mass.Text(TankPortBehavior.Kg(tr))} prop {rocket.Entity(q.x, q.y, q.z)?.Num("prop")}"; }));
        Console.WriteLine("DEMOEARTHLAUNCH tanks: " + tankText);
        Console.WriteLine($"DEMOEARTHLAUNCH {rocket.Name}: {rocket.Count} blocks, {Mass.Text(rocket.Mass)} ({Mass.Text(prop)} propellant), {rocket.MaxY - rocket.MinY + 1} m tall; thrust to weight {thrust / (rocket.Mass * 9.81):0.00}; " +
                          $"{inf.Engines.Count(q => q.D.Rcs)} RCS thrusters, wheels {inf.WheelTorque / 1000:0} kN m; docking ports {string.Join(", ", VesselDocking.Ports(rocket).Select(q => q.Size + "x" + q.Size))}; delta-v {LaunchAutopilot.DvLeft(rocket):0} m/s; " +
                          $"station {(b.Spine.ToWorld(b.Spine.CoM) - rocket.ToWorld(rocket.CoM)).Len / 1000:0} km away");
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOEARTHLAUNCH saved '{name}' in {folder}");
        if (secs <= 0) return 0;
        // then (not saved) the mission flown: G pressed in the pod
        if (!LaunchAutopilot.StartFromPod(rocket, out string w2)) { Console.WriteLine("DEMOEARTHLAUNCH G: " + w2); return 1; }
        Console.WriteLine("DEMOEARTHLAUNCH G: " + w2);
        int logged = 0; double log = 0, tt = 0;
        string Orb(Vessel v) { if (v == null) return "-"; V3 c = v.ToWorld(v.CoM); double r = c.Len, mu = PlanetBody.Mu, en = v.Vel.Len2 / 2 - mu / r, a = -mu / (2 * en); V3 hv = M.Cross(c, v.Vel); double e = Math.Sqrt(Math.Max(0, 1 + 2 * en * hv.Len2 / (mu * mu))); return $"{v.Name} {(r - R) / 1000:0.00} km {v.Vel.Len:0.00} m/s e {e:0.0000} thr {v.Throttle:0.00} trans {v.Trans.Len:0.00} turn {v.RcsTurn.Len:0.00} sas {v.Sas}"; }
        while (tt < secs && LaunchAutopilot.Phase < LaunchAutopilot.Done)
        {
            VesselPhysics.Tick(1); tt += 1;
            if (LaunchAutopilot.Phase >= LaunchAutopilot.Docking) Console.WriteLine($"DEMOEARTHLAUNCH orbit {tt:0} s: station {Orb(Bearings.All.FirstOrDefault()?.Spine)}; ring {Orb(Bearings.All.FirstOrDefault()?.Ring)}");
            for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"DEMOEARTHLAUNCH {LaunchAutopilot.Log[logged]}");
            if (tt >= log) { log += tt < 1500 ? 10 : 60; var lv = LaunchAutopilot.V ?? rocket; Console.WriteLine($"DEMOEARTHLAUNCH {tt,7:0} s  {LaunchAutopilot.State}  mass {Mass.Text(lv.Mass)} v {lv.Vel.Len:0} thr {lv.Throttle:0.00} air {Atmosphere.Outside(lv.ToWorld(lv.CoM).Len).Density:0.0e0}"); }
        }
        for (; logged < LaunchAutopilot.Log.Count; logged++) Console.WriteLine($"DEMOEARTHLAUNCH {LaunchAutopilot.Log[logged]}");
        bool docked = LaunchAutopilot.Phase == LaunchAutopilot.Done;
        return AfterDocking(docked, tt);
    }
    /// <summary>--demoearthlaunch NAME with CP_FROM_DOCKED=SAVE (no flight up): the world saved just docked (CP_SAVE_DOCKED) loaded,
    /// its rooms formed and its tanks weighed, then the rest as the whole mission: hatches, the cargo handed over, undock, land.</summary>
    public static int RunFromDocked(string save)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == save);
        if (w == null) { Console.WriteLine($"DEMOEARTHLAUNCH no saved world '{save}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; P.on = true;
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        foreach (var v in Vessels.All) VesselPhysics.WeighTanks(v);
        Console.WriteLine($"DEMOEARTHLAUNCH from '{save}': {string.Join(", ", Vessels.All.Select(v => $"{v.Name} {Mass.Text(v.Mass)}"))}; pilot in {(Pilot.Seated ? Pilot.V.Name : "-")}");
        return AfterDocking(true, 0);
    }
    static int AfterDocking(bool docked, double tt)
    {
        string Orb(Vessel v) { if (v == null) return "-"; V3 c = v.ToWorld(v.CoM); double r = c.Len, mu = PlanetBody.Mu, en = v.Vel.Len2 / 2 - mu / r, a = -mu / (2 * en); V3 hv = M.Cross(c, v.Vel); double e = Math.Sqrt(Math.Max(0, 1 + 2 * en * hv.Len2 / (mu * mu))); return $"{v.Name} {(r - R) / 1000:0.00} km {v.Vel.Len:0.00} m/s e {e:0.0000} thr {v.Throttle:0.00} trans {v.Trans.Len:0.00} turn {v.RcsTurn.Len:0.00} sas {v.Sas}"; }
        if (docked)
        {   // the crew goes across: both docking hatches opened (as right clicks would), the rooms join
            var sp2 = Bearings.All.FirstOrDefault()?.Spine; int hatch = Id("docking_hatch_3"), opened = 0;
            var (cx0, cy0, cz0) = (1, StarshipPod.y + 1, 0); var crew0 = GasRooms.Of(sp2.At(cx0, cy0, cz0));
            Console.WriteLine($"DEMOEARTHLAUNCH docked: the rocket's crew room {crew0?.CellCount} cells {crew0?.Bar:0.000} bar{(crew0?.Leaking == true ? " LEAKING" : "")}");
            if (Environment.GetEnvironmentVariable("CP_SAVE_DOCKED") is string dn && dn.Length > 0)
            {   // (the world just docked: to try the rest again without the flight up, --demoearthlaunch is not needed: --benchleak NAME dock / --landsaved)
                WorldSave.SaveTo(WorldSave.FolderFor(dn), dn); Console.WriteLine($"DEMOEARTHLAUNCH saved the docked world as '{dn}'");
            }
            var hall0 = GasRooms.Of(Bearings.All[0].Ring.At(Vessel.RX + 100, 2, Bearings.All[0].Ring.Ring.W / 2));
            if (hall0?.HoleCells is { } hcs) Console.WriteLine($"DEMOEARTHLAUNCH hall holes ({hcs.Count}): " + string.Join(" ", hcs.Take(30).Select(q => q.ToString())));
            foreach (var c in sp2.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) { HatchBehavior.OpenNow(sp2.At(c.x, c.y, c.z)); if (HatchBehavior.IsOpen(sp2.At(c.x, c.y, c.z))) opened++; }
            for (int t = 0; t < 300; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); if (t % 10 == 0) Console.WriteLine($"DEMOEARTHLAUNCH orbit hatches {t / 10.0:0} s: station {Orb(Bearings.All.FirstOrDefault()?.Spine)}"); }
            var crew = GasRooms.Of(sp2.At(cx0, cy0, cz0)); var hall = GasRooms.Of(Bearings.All[0].Ring.At(Vessel.RX + 100, 2, Bearings.All[0].Ring.Ring.W / 2));
            Console.WriteLine($"DEMOEARTHLAUNCH {opened} docking hatches opened: crew room {crew?.CellCount} cells {crew?.Bar:0.000} bar, the same room as the ring's hall: {crew != null && crew == hall}{(crew?.Leaking == true ? " LEAKING" : "")}");
            // the cargo handed over (VESSELS.md section 28): the ship's pump set to oxygen, then methane, for all it holds but what it keeps to
            // land (CP_KEEP t, 130: 3.6 to 1); its compressor on. Then the hatches shut, undocked, and flown back down onto its pad (P)
            int pumpId = Id("propellant_pump"), compId = Id("gas_compressor");
            var pc = sp2.Cells().FirstOrDefault(q => q.id == pumpId); var cc = sp2.Cells().FirstOrDefault(q => q.id == compId);
            var pump = pc.id == pumpId ? sp2.Entity(pc.x, pc.y, pc.z) : null; var comp = cc.id == compId ? sp2.Entity(cc.x, cc.y, cc.z) : null;
            if (pump == null) { Console.WriteLine("DEMOEARTHLAUNCH no Propellant Pump aboard"); return 1; }
            string Tanks() => string.Join(", ", sp2.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => (q, r: TankPortBehavior.Tank(sp2.At(q.x, q.y, q.z))))
                .Where(t => t.r != null && t.r.Free < 5000).Select(t => $"{TankPortBehavior.Props[(int)(sp2.Entity(t.q.x, t.q.y, t.q.z)?.Num("prop") ?? 0)]} {Mass.Text(TankPortBehavior.Kg(t.r))} of {Mass.Text(t.r.Free * Propellants.Density(TankPortBehavior.Props[(int)(sp2.Entity(t.q.x, t.q.y, t.q.z)?.Num("prop") ?? 0)]))}"));
            double Aboard(int prop) => PropellantPumpBehavior.Side(pump, false).Select(TankPortBehavior.Tank).Where(r => r != null && r.Holds == TankPortBehavior.LiquidOf(TankPortBehavior.Props[prop])).Sum(TankPortBehavior.Kg);
            Console.WriteLine($"DEMOEARTHLAUNCH tanks before: {Tanks()}");
            double keep = EnvNum("CP_KEEP", 130) * 1000; var beh = BEH[pumpId]; comp?.SetNum("on", 1);
            foreach (var (pp, share) in new[] { (1, 3.6 / 4.6), (2, 1 / 4.6) })
            {
                double give = Math.Max(0, Aboard(pp) - keep * share);
                beh.UiSet(pump, "prop", pp); beh.UiSet(pump, "amount_t", give / 1000);
                Console.WriteLine($"DEMOEARTHLAUNCH orbit before pumping: station {Orb(Bearings.All.FirstOrDefault()?.Spine)}");
                for (int t = 0; t < 2000 && give > 0 && !(beh.UiText(pump, "status") ?? "").StartsWith("DONE") && !(beh.UiText(pump, "status") ?? "").StartsWith("NOWHERE"); t++) { VesselPhysics.Tick(1); BlockActions.Tick(1); } // (1 s steps: the pump moves its rate a second; docked, nothing else moves)
                Console.WriteLine($"DEMOEARTHLAUNCH {(pp == 1 ? "oxygen" : "methane")}: {beh.UiText(pump, "status")}; {beh.UiText(pump, "from")}; {beh.UiText(pump, "to")}");
            }
            beh.UiSet(pump, "prop", 4);
            Console.WriteLine($"DEMOEARTHLAUNCH tanks after: {Tanks()}; compressor: {(comp == null ? "none" : BEH[compId].Describe(comp))}");
            if (EnvNum("CP_LAND", 1) > .5)
            {
                foreach (var c in sp2.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(sp2.At(c.x, c.y, c.z));
                for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); }
                int off = VesselDocking.Undock(sp2); Console.WriteLine($"DEMOEARTHLAUNCH undocked: {off} {VesselDocking.UndockRefused}");
                var ship = Pilot.Seated ? Pilot.V : null; // (the ship: the pilot sits in its pod)
                if (ship == null || off == 0) { Console.WriteLine("DEMOEARTHLAUNCH no ship to land"); return 1; }
                if (Environment.GetEnvironmentVariable("CP_SAVE_UNDOCKED") is string sn && sn.Length > 0)
                {   // (the world just undocked, for landing it again on its own: --landsaved NAME)
                    WorldSave.SaveTo(WorldSave.FolderFor(sn), sn); Console.WriteLine($"DEMOEARTHLAUNCH saved the undocked world as '{sn}'");
                }
                if (!LandingAutopilot.Start(ship, out string lw)) { Console.WriteLine("DEMOEARTHLAUNCH P: " + lw); return 1; }
                int lg = 0; double lt = 0, llog = 0;
                while (lt < 9000 && LandingAutopilot.V != null)
                {
                    double d = Math.Min(60, LandingAutopilot.MaxDt); long tk = System.Diagnostics.Stopwatch.GetTimestamp(); VesselPhysics.Tick(d); lt += d;
                    double tms = (System.Diagnostics.Stopwatch.GetTimestamp() - tk) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (lt < 900 && Math.Floor(lt / 20) != Math.Floor((lt - d) / 20) && Bearings.All.FirstOrDefault() is { } nb2)
                    {
                        V3 shc = ship.ToWorld(ship.CoM);
                        Console.WriteLine($"DEMOEARTHLAUNCH near {lt:0} s: {(shc - nb2.Spine.ToWorld(nb2.Spine.CoM)).Len:0.0} m from the still part, {(shc - nb2.Ring.ToWorld(nb2.Ring.CoM)).Len:0.0} from the ring; {(ship.Vel - nb2.Spine.Vel).Len:0.00} m/s apart, spin {ship.AngVel.Len:0.000}; contacts {VesselContacts.LastCount} (hardest {VesselContacts.LastImpact:0.00}), near {VesselContacts.Near(ship)}; throttle {ship.Throttle:0.00}, trans {ship.Trans.Len:0.00}; {LandingAutopilot.State}");
                    }
                    if (lt < 3 || tms > 500) Console.WriteLine($"DEMOEARTHLAUNCH landing tick at {lt:0.0} s took {tms:0} ms; {LandingAutopilot.State}; vessels {Vessels.All.Count}");
                    for (; lg < LandingAutopilot.Log.Count; lg++) Console.WriteLine($"DEMOEARTHLAUNCH landing {LandingAutopilot.Log[lg]}");
                    if (lt >= llog) { llog += LandingAutopilot.Phase >= LandingAutopilot.Descent ? 5 : 120; Console.WriteLine($"DEMOEARTHLAUNCH landing {lt,7:0} s  {LandingAutopilot.State}"); }
                }
                for (; lg < LandingAutopilot.Log.Count; lg++) Console.WriteLine($"DEMOEARTHLAUNCH landing {LandingAutopilot.Log[lg]}");
                Console.WriteLine($"DEMOEARTHLAUNCH {(LandingAutopilot.Phase == LandingAutopilot.Landed ? "LANDED ON THE PAD" : "NOT LANDED: " + LandingAutopilot.State)}; the depot: {Tanks()}");
                if (LandingAutopilot.Phase != LandingAutopilot.Landed) return 1;
            }
        }
        var br = Bearings.All.FirstOrDefault();
        Console.WriteLine($"DEMOEARTHLAUNCH {(docked ? "DOCKED" : "NOT DOCKED: " + LaunchAutopilot.State)} after {tt:0} s; vessels: {string.Join(", ", Vessels.All.Select(o => $"{o.Name} {o.Count} blocks {(o.ToWorld(o.CoM).Len - R) / 1000:0.0} km"))}; " +
                          $"bearing {(br == null ? "gone" : $"spine {br.Spine.Name}, ring {Pilot.Rpm(br.RingSpin):0.00} rpm")}; pilot {(Pilot.Seated ? Pilot.V.Name : "not seated")}");
        return docked ? 0 : 1;
    }
    /// <summary>The world --demorocket makes when given no name, and the file that marks a world it made (only such a world is replaced).</summary>
    public const string RocketWorld = "Rocket Test", DemoMark = "made_by_demorocket.txt";
    /// <summary>
    /// --demorocket [NAME] [--play]: the Earth launch world (the hull rocket on its pad, the player in its pod, the ring station in orbit
    /// over it) made fresh, for testing: a world of that name made by --demorocket before is deleted and made again; any other world of
    /// that name is left alone (refused). --play: then the game opens in it.
    /// </summary>
    public static int RunRocketWorld(string name, bool play)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder))
        {
            if (!File.Exists(Path.Combine(folder, DemoMark))) { Console.WriteLine($"DEMOROCKET '{folder}' is a world --demorocket did not make: not touching it (give another name)"); return 1; }
            Directory.Delete(folder, true); Console.WriteLine($"DEMOROCKET the old '{name}' deleted");
        }
        int rc = RunEarthLaunch(name, 0); if (rc != 0) return rc;
        File.WriteAllText(Path.Combine(folder, DemoMark), "Made by CubePlanet --demorocket: running it again deletes this world and makes it fresh." + Environment.NewLine);
        if (play)
        {
            var si = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            si.ArgumentList.Add("--world"); si.ArgumentList.Add(name); si.ArgumentList.Add("--demoroot"); si.ArgumentList.Add(WorldSave.Root);
            System.Diagnostics.Process.Start(si); Console.WriteLine($"DEMOROCKET opening '{name}'");
        }
        return 0;
    }
    static double EnvNum(string name, double dflt) => Environment.GetEnvironmentVariable(name) is string sv && double.TryParse(sv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : dflt;
    /// <summary>Seconds from the world's start to the launch window in the Earth launch world.</summary>
    public const double EarthLead = 300;
    static double DryMass(Vessel v)
    {
        double m = v.Mass;
        foreach (var t in VesselPhysics.Get(v).Tanks) m -= v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0;
        foreach (var c in v.Cells().Where(q => BEH[q.id] is TankPortBehavior)) m -= TankPortBehavior.Kg(TankPortBehavior.Tank(v.At(c.x, c.y, c.z)));
        return m;
    }
}
