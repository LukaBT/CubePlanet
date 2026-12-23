namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --demoring NAME [--ringsize R,W]: a ring hall in orbit on a radius-300,000 world, built on the ring's curved band (VESSELS.md section
    /// 18, step 1): radius R (default 60 m: 377 cells around), the band's 10 % of layers free to build in plus one each for the floor and the ceiling (8 at 60 m: cells 0.87 m wide at its inner face), W wide
    /// (default 11); a floor, two side walls and a
    /// ceiling of aluminium plates (each turned to lie on the hall's side of its cell) with a strip of glass along the ceiling's middle. It does not spin yet (walking on its curved floor is step 3). The
    /// player floats in the hall, looking along it. No window: the world is saved.
    /// </summary>
    public static int RunRing(string name, double ringR = 60, int Wd = 11)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); double Ms() { double t = sw.Elapsed.TotalMilliseconds; sw.Restart(); return t; }
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMORING a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000; // above the air, as --demoorbit
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear(); Ms();
        var v = BuildRing(ringR, Wd); var rb = v.Ring; int plate = Plate(); int Facing(string f) => PlateFacing(plate, f);
        v.Ez = up; v.Ex = along; v.Ey = M.Cross(v.Ez, v.Ex); v.Pos = up * (R + h); // its axis pointing up from the planet; right-handed
        double tSet = Ms(); Vessels.Add(v); double tAdd = Ms();
        // what an edit costs at this size: the mesh (and its sections) and the physics' analysis, built whole
        int quads = VesselMesh.Get(v).Count; double tMesh = Ms(); int secs = VesselMesh.Sections(v).Count; double tSec = Ms(); VesselPhysics.Get(v); double tInfo = Ms();
        // as a player's click does: placing a block on the floor, then breaking it (and a floor plate: the hole's neighbours still hold)
        bool onWas = P.on; P.on = false; V3 lk = v.DirToWorld(new V3(0, 0, 1));
        bool placed = VesselEditing.Place(v, Vessel.RX + 5, 1, Wd / 2, plate, lk, out string why); double tPlace = Ms(); VesselMesh.Sections(v); double tPlaceMesh = Ms(); VesselPhysics.Get(v); double tPlaceInfo = Ms();
        VesselEditing.Break(v, Vessel.RX + 5, 1, Wd / 2); double tBreak = Ms(); VesselMesh.Sections(v); double tBreakMesh = Ms(); VesselPhysics.Get(v); Ms();
        Entities.All.Clear(); int n0 = Vessels.All.Count;
        VesselEditing.Break(v, Vessel.RX + 9, 0, Wd / 2); double tHole = Ms(); VesselMesh.Sections(v); VesselPhysics.Get(v); double tHoleRest = Ms(); bool oneVessel = Vessels.All.Count == n0;
        v.Set(Vessel.RX + 9, 0, Wd / 2, plate, Facing("up")); Entities.All.Clear(); VesselMesh.Sections(v); VesselPhysics.Get(v); Ms();
        VesselEditing.Place(v, Vessel.RX + 20, 1, Wd / 2, plate, lk, out _); VesselMesh.Sections(v); VesselPhysics.Get(v); double tPlace2 = Ms();
        VesselEditing.Break(v, Vessel.RX + 20, 1, Wd / 2); VesselMesh.Sections(v); VesselPhysics.Get(v); double tBreak2 = Ms(); Entities.All.Clear(); P.on = onWas;
        Console.WriteLine($"DEMORING timings: placing {v.Count} blocks {tSet:0} ms, adding the vessel {tAdd:0} ms; whole mesh {quads} faces {tMesh:0} ms, {secs} sections {tSec:0} ms, " +
                          $"physics analysis {tInfo:0} ms; one block placed{(placed ? "" : " (REFUSED: " + why + ")")}: {tPlace:0.0} ms + mesh {tPlaceMesh:0.0} ms + analysis {tPlaceInfo:0.0} ms; " +
                          $"broken: {tBreak:0.0} ms + mesh {tBreakMesh:0.0} ms; a floor plate broken: {tHole:0.0} ms + {tHoleRest:0.0} ms, still one vessel {oneVessel}; again (warmed up): placing {tPlace2:0.0} ms, breaking {tBreak2:0.0} ms, all included");
        v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, v.Ex)) * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1;
        SpawnInRing(v); Camera.CamUpdate(0);
        Ms(); WorldSave.SaveTo(folder, name); double tSave = Ms();
        Console.WriteLine($"DEMORING saving the world {tSave:0} ms");
        Console.WriteLine($"DEMORING radius {R:0} m, orbit {h / 1000:0} km up; ring radius {rb.Rout:0} m, {rb.N} cells around ({rb.CellWidth(rb.Rout):0.000} m at the rim, " +
                          $"{rb.CellWidth(rb.Rin):0.000} m at its inner face {rb.T} layers in), {Wd} wide; {v.Count} blocks, {Mass.Text(v.Mass)}");
        Console.WriteLine($"DEMORING saved '{name}' in {folder}");
        return 0;
    }

    internal static int Plate() { int p = GameAssets.BlockReg.Id("aluminium_plate"); return p > 0 ? p : GameAssets.BlockReg.Id("steel_plate"); }
    internal static int PlateFacing(int plate, string f) { var ff = DEFS[plate].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, f))); }

    /// <summary>The demo's ring hall (not placed anywhere yet): radius ringR, the band's 10 % of layers free between its floor and ceiling (a
    /// plate fills its cell, so they take a layer each: 8 layers at 60 m, 6 of them free), Wd wide; a floor, two side walls and a
    /// ceiling of aluminium plates, each turned to lie on the hall's side of its cell, a strip of glass along the ceiling's middle.</summary>
    internal static Vessel BuildRing(double ringR, int Wd)
    {
        var rb = new RingBand(ringR, Math.Min(RingBand.MaxLayers(ringR) + 2, RingBand.MaxLayers(ringR, RingBand.MaxNarrowing)), Wd); int g0 = Wd / 2 - 1, g1 = Wd / 2 + 1;
        var v = new Vessel { Name = "Ring", Asleep = false, Sas = false, Ring = rb };
        int plate = Plate(), glass = GameAssets.BlockReg.Id("reinforced_glass"), top = rb.T - 1; // holds 3 bar: air at 1 bar against space (plain glass 0.3)
        int Facing(string f) => PlateFacing(plate, f);
        for (int i = 0; i < rb.N; i++)
            for (int k = 0; k < Wd; k++)
                for (int j = 0; j <= top; j++)
                {
                    bool floor = j == 0, ceiling = j == top, wall = k == 0 || k == Wd - 1;
                    // a plate is a 1/16 m panel on the side of its cell it faces, all on the hall's side: the walls in the edge columns, every
                    // layer; between them the floor on its cells' inner side (up) and the ceiling on its cells' outer side (down), so the
                    // panels meet edge to edge in the corners (a cell holds one block: a corner can't have both) and the hall's cells are
                    // whole and free to build in
                    if (wall) v.Set(Vessel.RX + i, j, k, plate, Facing(k == 0 ? "south" : "north"));
                    else if (floor) v.Set(Vessel.RX + i, j, k, plate, Facing("up"));
                    else if (ceiling) { if (k >= g0 && k <= g1) v.Set(Vessel.RX + i, j, k, glass); else v.Set(Vessel.RX + i, j, k, plate, Facing("down")); }
                }
        AddHubAndSpoke(v, glass);
        return v;
    }

    /// <summary>
    /// A hollow hub on the ring's axis and a hollow spoke from it down (-y, over where the player starts) to the band's inner face, opening
    /// into the hall through the glass strip in its ceiling (VESSELS.md section 18, step 2: straight cells meeting the curved band). Glass
    /// walls: whole cubes seal every face, so the spoke, the hub and the hall are one airtight space. Interior: the spoke 2 x 3 cells, the
    /// hub 4 x 4 x 5.
    /// </summary>
    internal static void AddHubAndSpoke(Vessel v, int wall)
    {
        var r = v.Ring; int cz = r.W / 2, rin = (int)Math.Round(r.Rin);
        bool SpokeIn(int x, int z) => x >= -1 && x <= 0 && z >= cz - 1 && z <= cz + 1;
        for (int x = -3; x <= 2; x++) for (int y = -3; y <= 2; y++) for (int z = cz - 3; z <= cz + 3; z++)
                {
                    bool shell = x == -3 || x == 2 || y == -3 || y == 2 || z == cz - 3 || z == cz + 3;
                    if (shell && !(y == -3 && SpokeIn(x, z))) v.Set(x, y, z, wall); // the hub's walls, open where the spoke comes in
                }
        for (int y = -rin; y <= -4; y++) for (int x = -2; x <= 1; x++) for (int z = cz - 2; z <= cz + 2; z++)
                    if (!SpokeIn(x, z)) v.Set(x, y, z, wall);
        // its outer end opens into the hall. The ring's cells there are 0.87 m wide and the spoke's 1 m, so they don't line up: every
        // ceiling cell whose inner face overlaps the spoke's inside goes (the opening is a little wider than the shaft, under the ends of
        // its walls, which close it), and the ceiling cells round the opening become glass: a plate fills only its hall side, and air in
        // the opening would get past the plates beside it, into the rest of their cells and out to space
        int top = r.T - 1; var open = new HashSet<(int i, int z)>();
        for (int i = 0; i < r.N; i++)
            for (int z = cz - 1; z <= cz + 1; z++)
                for (double u = .02; u < 1; u += .06)
                {
                    V3 p = v.Point(Vessel.RX + i + u, r.T + .01, z + .5); int sx = (int)Math.Floor(p.X), sy = (int)Math.Floor(p.Y);
                    if (sy == -rin && SpokeIn(sx, z)) { open.Add((i, z)); break; }
                }
        foreach (var (i, z) in open) v.Set(Vessel.RX + i, top, z, 0);
        foreach (var (i, z) in open)
            foreach (var (di, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int ni = ((i + di) % r.N + r.N) % r.N, nz = z + dz;
                if (!open.Contains((ni, nz)) && v.Get(Vessel.RX + ni, top, nz) is int id && id != 0 && id != wall) v.Set(Vessel.RX + ni, top, nz, wall);
            }
    }

    /// <summary>Puts the player aboard ring v (already placed and moving) standing in the middle of its hall, feet just over the floor
    /// plates (the top of the floor cells, layer 1), head toward the axis, looking along the ring a little up, toward the spoke.</summary>
    internal static void SpawnInRing(Vessel v)
    {
        var rb = v.Ring; int cx = Vessel.RX + (int)(rb.N * .75) - rb.T - 2, cz = rb.W / 2; // a little back along the ring from the spoke: its opening ahead, up in the ceiling
        int fy = 1; while (fy < rb.T - 3 && (v.Get(cx, fy, cz) != 0 || v.Get(cx, fy + 1, cz) != 0)) fy++; // on whatever ground is there
        V3 feetL = v.Point(cx + .5, fy + .02, cz + .5); var (ax, _, _) = v.CellAxes(cx, fy, cz);
        Riding.RingUp(v, feetL, out V3 upL);
        V3 feet = v.ToWorld(feetL), eye = feet + v.DirToWorld(upL) * PlayerPhysics.EYE;
        V3 look = M.Nrm(v.DirToWorld(ax + upL * .2)), headUp = M.Nrm(v.DirToWorld(upL - ax * .2));
        P.on = true; P.fly = false; P.space = false; P.p = feet;
        C.f = look; C.u = headUp; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
        Riding.Board(v, Vessels.PointVel(v, P.p));
    }

    /// <summary>--benchroom R,W: headless, the demo's ring hall (radius R, W wide, with its hub and spoke) in orbit, its air filled as one
    /// room at once: time, cells, memory.</summary>
    public static void BenchRingRoom(double ringR, int Wd)
    {
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        Vessels.Clear(); var v = BuildRing(ringR, Wd); v.Pos = new V3(0, R + 150000, 0); v.Ey = new V3(0, 1, 0); v.Ex = new V3(1, 0, 0); v.Ez = new V3(0, 0, 1); Vessels.Add(v);
        int was = GasRoom.MaxCells; GasRoom.MaxCells = int.MaxValue;
        var start = BlockPos.InVessel(v.Id, Vessel.RX + 50, 2, v.Ring.W / 2);
        GasRooms.Flood(BlockPos.InVessel(v.Id, 0, 0, v.Ring.W / 2)); // warm up (JIT): the hub alone is a few cells if the spoke is shut; it isn't, so this is the whole room too
        GC.Collect(); long m0 = GC.GetTotalMemory(true);
        var sw = System.Diagnostics.Stopwatch.StartNew(); var fl = GasRooms.Flood(start); double ms = sw.Elapsed.TotalMilliseconds;
        long m1 = GC.GetTotalMemory(true);
        Console.WriteLine($"BENCHROOM ring radius {ringR}, {Wd} wide: the hall's room {fl.List.Count} cells, {fl.Walls.Count} walls, state {(fl.State == 0 ? "closed" : "open")}, " +
                          $"{ms:0} ms ({fl.List.Count / Math.Max(ms, 1e-3) * 1000 / 1e6:0.00} M cells/s), {(m1 - m0) / 1048576.0:0} MB kept ({(m1 - m0) / (double)Math.Max(1, fl.List.Count):0} B a cell)");
        GC.KeepAlive(fl); fl = null; GasRoom.MaxCells = was;
        // as in the game: a valve in the floor forms the room a piece every frame (GasRooms.Work, 2 ms) and every machine tick (0.1 s)
        GasRooms.Reset(); v.Set(Vessel.RX + 100, 0, v.Ring.W / 2, GameAssets.BlockReg.Id("valve")); var valve = BlockPos.InVessel(v.Id, Vessel.RX + 100, 0, v.Ring.W / 2);
        GasRooms.Request(valve); int frames = 0; double worst = 0, tick = 0; sw.Restart();
        while (GasRooms.Of(valve) == null && frames < 100000)
        {
            long f0 = System.Diagnostics.Stopwatch.GetTimestamp(); GasRooms.Work(2); tick += 1 / 60.0; if (tick >= .1) { tick = 0; GasRooms.Tick(.1); }
            worst = Math.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - f0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); frames++;
        }
        var room = GasRooms.Of(valve);
        Console.WriteLine($"BENCHROOM formed from a valve a piece a frame: {room?.CellCount} cells, {frames} frames ({frames / 60.0:0.0} s at 60 FPS), worst frame {worst:0.0} ms, {sw.Elapsed.TotalMilliseconds:0} ms in all");
        // edits in the hall, as a player makes them: frames (GasRooms.Work, 2 ms, and the 0.1 s ticks) until the room has each
        room?.SetAir(.2); int cz = v.Ring.W / 2;
        foreach (var (what, x, y, z, id) in new[] { ("a block put in it", Vessel.RX + 400, 3, cz, GameAssets.BlockReg.Id("stone")), ("that block broken", Vessel.RX + 400, 3, cz, 0), ("again (warmed up): a block put in it", Vessel.RX + 410, 4, cz, GameAssets.BlockReg.Id("stone")), ("and broken", Vessel.RX + 410, 4, cz, 0),
                                                     ("a ceiling plate half way round broken", Vessel.RX + 700, v.Ring.T - 1, cz + 7, 0) })
        {
            int n0 = room.CellCount, fb = GasRooms.LocalFellBack; v.Set(x, y, z, id); frames = 0; worst = 0; tick = 0;
            do
            {
                long f0 = System.Diagnostics.Stopwatch.GetTimestamp(); GasRooms.Work(2); tick += 1 / 60.0; if (tick >= .1) { tick = 0; GasRooms.Tick(.1); }
                worst = Math.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - f0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); frames++;
            } while (room.CellCount == n0 && !room.Leaking && frames < 100000);
            Console.WriteLine($"BENCHROOM {what}: in the room after {frames} frame(s), worst {worst:0.00} ms; {room.CellCount} cells, leaking {room.Leaking}{(GasRooms.LocalFellBack > fb ? " (FELL BACK to the whole fill)" : "")}");
        }
        {   // the plate put back: frames until the room is closed again
            int fb = GasRooms.LocalFellBack, pl = Plate(); v.Set(Vessel.RX + 700, v.Ring.T - 1, cz + 7, pl, PlateFacing(pl, "down")); frames = 0; worst = 0; tick = 0;
            do
            {
                long f0 = System.Diagnostics.Stopwatch.GetTimestamp(); GasRooms.Work(2); tick += 1 / 60.0; if (tick >= .1) { tick = 0; GasRooms.Tick(.1); }
                worst = Math.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - f0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); frames++;
            } while (room.Leaking && frames < 100000);
            Console.WriteLine($"BENCHROOM the plate put back: closed after {frames} frame(s), worst {worst:0.00} ms; {room.CellCount} cells, {room.Bar:0.000} bar{(GasRooms.LocalFellBack > fb ? " (FELL BACK to the whole fill)" : "")}");
        }
        long lk0 = System.Diagnostics.Stopwatch.GetTimestamp(); int found = 0; for (int i = 0; i < 100000; i++) if (GasRooms.Of(BlockPos.InVessel(v.Id, Vessel.RX + i % 1257, 1 + i % 20, 1 + i % 98)) == room) found++;
        Console.WriteLine($"BENCHROOM looking up a cell's room {(System.Diagnostics.Stopwatch.GetTimestamp() - lk0) * 1e6 / System.Diagnostics.Stopwatch.Frequency / 100000:0.00} us");
    }

    /// <summary>
    /// --demoframe NAME [--built]: a small station core in orbit (a 5 x 5 deck of aluminium plates) with a Ring Frame on it facing south,
    /// the player floating in front of it looking at it: right click it, set the ring, BUILD. --built: built already (a 60 m ring, 11
    /// wide, 4 spokes, windows), the player in the hall.
    /// </summary>
    public static int RunFrame(string name, bool built, bool spin = false, bool inHub = false, bool spinUp = false)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOFRAME a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear();
        var v = new Vessel { Name = "Station Core", Asleep = false, Sas = false };
        v.Ez = up; v.Ex = along; v.Ey = M.Cross(v.Ez, v.Ex); v.Pos = up * (R + h);
        int plate = Plate(), frame = GameAssets.BlockReg.Id("ring_frame"); var ff = DEFS[frame].State.Find("facing");
        for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) v.Set(x, y, -1, plate, PlateFacing(plate, "south")); // the deck behind it
        v.Set(0, 0, 0, frame, (int)ff.With(0, Array.IndexOf(ff.Values, "south")), new BlockEntity(default, frame, DEFS[frame].State));
        Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, v.Ex)) * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1;
        var e = v.Entity(0, 0, 0);
        if (built)
        {
            if (spin || spinUp) { e.SetNum("bearing", 1); e.SetNum("rcs", 2); } // with its bearing (the spine's vestibule past the hub, a docking port, a reaction wheel) and spin engines with their fuel
            if (spinUp)
            {   // built and engaged, not spinning: the player floats in the hub by the bearing, looking at it (right click it: SPIN UP)
                e.SetNum("build", 1); for (int t = 0; t < 2000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
                var bs = Bearings.Of(v); if (bs == null) { Console.WriteLine("DEMOFRAME the bearing didn't engage"); return 1; }
                for (int t = 0; t < 50; t++) VesselPhysics.Tick(.1);
                var rv = bs.Ring; V3 hu = rv.DirToWorld(new V3(0, 1, 0)), feet = rv.ToWorld(1, -.95, 4.4), eye = feet + hu * PlayerPhysics.EYE, look = rv.DirToWorld(new V3(1, 0, 0)); // on the hub's floor, a metre from it, level with it
                P.on = true; P.fly = false; P.space = false; P.p = feet;
                C.f = look; C.u = M.Nrm(hu - look * M.Dot(hu, look)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Riding.Board(rv, Vessels.PointVel(rv, P.p));
                Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
                var spl = RingFrameBehavior.PlanOf(e); Console.WriteLine($"DEMOFRAME spin-up: {rv.Count} + {bs.Spine.Count} blocks, {Mass.Text(rv.Mass + bs.Spine.Mass)}, the ring still; {spl.Thrusters} spin engines, {spl.TanksH} hydrogen + {spl.TanksO} oxygen tanks ({Mass.Text(spl.PropHeld)}; 1 g takes {Mass.Text(spl.PropNeed / 1.2)}), 1 g in about {spl.SpinTime / 60:0.0} min at full thrust; saved '{name}' in {folder}"); return 0;
            }
            e.SetNum("build", 1); var beh = BEH[frame]; for (int t = 0; t < 2000 && e.Num("build") > .5; t++) beh.OnTick(e, .1);
            if (spin)
            {   // engaged by the frame once built; the ring spun up to 1 g at its floor, the spine held still by its SAS (a minute run first)
                var b = Bearings.Of(v); if (b == null) { Console.WriteLine("DEMOFRAME the bearing didn't engage"); return 1; }
                b.Hr = b.Ia * Math.Sqrt(9.81 / (b.Ring.Ring.Rout - 1)); for (int t = 0; t < 600; t++) VesselPhysics.Tick(.1);
                v = b.Ring;
                if (Environment.GetEnvironmentVariable("CP_SPOKE_VIEW") is string)
                {   // the free camera in the +x spoke, looking at its ladder on the wall toward the spine (a look at how it stands)
                    V3 feet = v.ToWorld(12, .75, 2.9), hu = M.Nrm(v.DirToWorld(new V3(-1, 0, 0))), eye = feet + hu * PlayerPhysics.EYE, look = M.Nrm(v.DirToWorld(new V3(-.45, .25, 1)));
                    P.on = true; P.fly = false; P.space = false; P.p = feet; Riding.Board(v, Vessels.PointVel(v, P.p)); // on its ladder, holding on
                    C.f = look; C.u = M.Nrm(hu - look * M.Dot(hu, look)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
                    Camera.CamUpdate(0); WorldSave.SaveTo(folder, name); Console.WriteLine($"DEMOFRAME in the spoke; saved '{name}' in {folder}"); return 0;
                }
                if (inHub)
                {   // floating in the hub, looking along the axis through the bearing's passage into the spine's vestibule (--angle DEG: the
                    // ring held still that far round against the spine, to look at the joint)
                    if (Environment.GetEnvironmentVariable("CP_RING_ANGLE") is string ang && double.TryParse(ang, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double deg))
                    { b.Hr = 0; b.Spine.AngVel = new V3(); b.Angle = deg * Math.PI / 180; VesselPhysics.Tick(.02); b.Hr = 0; }
                    V3 eye = v.ToWorld(.5, .5, 1.6), look = v.DirToWorld(new V3(0, 0, 1)), hu = v.DirToWorld(new V3(0, 1, 0));
                    P.on = true; P.fly = false; P.space = false; P.p = eye - hu * PlayerPhysics.EYE;
                    C.f = look; C.u = hu; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Riding.Board(v, Vessels.PointVel(v, P.p));
                    Camera.CamUpdate(0); WorldSave.SaveTo(folder, name); Console.WriteLine($"DEMOFRAME in the hub; saved '{name}' in {folder}"); return 0;
                }
            }
            SpawnInRing(v);
        }
        else
        {   // floating 6 m in front of its face, looking at it
            V3 eye = v.ToWorld(.5, .5, 6.5), look = v.DirToWorld(new V3(0, 0, -1)), hu = v.DirToWorld(new V3(0, 1, 0));
            P.on = true; P.fly = false; P.space = false; P.p = eye - hu * PlayerPhysics.EYE;
            C.f = look; C.u = hu; C.x = eye.X; C.y = eye.Y; C.z = eye.Z;
            Riding.Board(v, Vessels.PointVel(v, P.p));
        }
        Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOFRAME {(built ? $"built by the frame: {v.Count} blocks, {Mass.Text(v.Mass)}, ring {v.Ring?.N} cells round" : "a station core with a Ring Frame")}{(Bearings.Of(v) is { } bb ? $"; on its bearing: ring {Pilot.Rpm(bb.Rate):0.00} rpm against the spine, spine {Pilot.Rpm(bb.Spine.AngVel.Len):0.0000} rpm, {VesselPhysics.FeltAt(bb.Ring, P.p).Len:0.00} m/s^2 at the player's feet" : "")}; saved '{name}' in {folder}");
        return 0;
    }

    /// <summary>--benchspin [minutes] [hz]: headless, the 60 m ring built by its frame with its bearing, spun to 1 g, run at hz steps a second
    /// (a frame's step in the game) for minutes; each minute: the ring's spin about its axis and across it, the spine's, the felt gravity at
    /// a floor cell.</summary>
    public static void BenchSpin(double minutes, double hz, bool lopsided = false)
    {
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 90000; V3 up = new V3(0, 1, 0), along = new V3(1, 0, 0); double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear();
        var v = new Vessel { Name = "Station", Asleep = false, Sas = false }; v.Ez = up; v.Ex = along; v.Ey = M.Cross(v.Ez, v.Ex); v.Pos = up * (R + h);
        int frame = GameAssets.BlockReg.Id("ring_frame"); var ff = DEFS[frame].State.Find("facing");
        v.Set(0, 0, -1, Plate(), PlateFacing(Plate(), "south")); v.Set(0, 0, 0, frame, (int)ff.With(0, Array.IndexOf(ff.Values, "south")), new BlockEntity(default, frame, DEFS[frame].State));
        Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, v.Ex)) * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1;
        var e = v.Entity(0, 0, 0); e.SetNum("bearing", 1); e.SetNum("build", 1); for (int t = 0; t < 2000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
        var b = Bearings.Of(v); if (b == null) { Console.WriteLine("BENCHSPIN no bearing"); return; }
        var ring = b.Ring; int cx = Vessel.RX + 100, cz = ring.Ring.W / 2;
        if (lopsided) { int stone = GameAssets.BlockReg.Id("stone"); for (int i = 0; i < 20; i++) ring.Set(Vessel.RX + 30 + i, 1, cz, stone); } // 20 t on one side of the hall
        b.Hr = b.Ia * Math.Sqrt(9.81 / (b.Ring.Ring.Rout - 1));
        double En() { var (_, c, vc) = Bearings.Body(b); return vc.Len2 / 2 - gm / c.Len; } double e0 = En();
        for (int min = 0; min <= minutes; min++)
        {
            V3 a = b.Axis, w = ring.AngVel; double ax = M.Dot(w, a), across = (w - a * ax).Len;
            double felt = VesselPhysics.FeltAt(ring, ring.ToWorld(cx + .5, 1, cz + .5)).Len;
            var (_, cm, _) = Bearings.Body(b);
            Console.WriteLine($"BENCHSPIN {min,3} min: ring {Pilot.Rpm(ax):0.0000} rpm about its axis, {across:0.0e0} rad/s across it; spine {Pilot.Rpm(b.Spine.AngVel.Len):0.0000} rpm; felt at the floor {felt:0.000} m/s^2; height {(cm.Len - R) / 1000:0.000} km; the orbit's energy {(En() / e0 - 1):+0.0e0;-0.0e0} off");
            if (min < minutes) for (int t = 0; t < 60 * hz; t++) VesselPhysics.Tick(1 / hz);
        }
    }

    /// <summary>
    /// --demoringstation NAME (VESSELS.md section 18, step 7): the ring station whole. A 60 m ring 11 wide built by its Ring Frame with 4
    /// spokes, windows, its bearing and spine (the vestibule with a 3 x 3 Docking Hatch in its end) and RCS with fuel; the Ferry docked at the
    /// spine's hatch, both hatches open; air at sea level through hall, spokes, hub, vestibule and Ferry (one room through the bearing's
    /// passage and the hatches); beds and chests in the hall; the ring spun up to 1 g, the spine still. The player stands in the hall a
    /// little round from a spoke: up the spoke (floating as gravity fades toward the hub), through the bearing, down the vestibule into the
    /// Ferry.
    /// </summary>
    public static int RunRingStation(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMORINGSTATION a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear(); GasRooms.Reset(); bool onWas = P.on; P.on = false;
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int Fc(int blk, string f) { var fs = DEFS[blk].State.Find("facing"); return fs == null ? 0 : (int)fs.With(0, Math.Max(0, Array.IndexOf(fs.Values, f))); }
        var v = new Vessel { Name = "Ring Station", Asleep = false, Sas = false };
        v.Ez = up; v.Ex = along; v.Ey = M.Cross(v.Ez, v.Ex); v.Pos = up * (R + h);
        int plate = Plate(), frame = Id("ring_frame");
        for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) v.Set(x, y, -1, plate, PlateFacing(plate, "south")); // the core's deck behind the frame
        v.Set(0, 0, 0, frame, Fc(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State));
        Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, v.Ex)) * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1;
        var e = v.Entity(0, 0, 0); e.SetNum("radius", 60); e.SetNum("width", 11); e.SetNum("spokes", 2); e.SetNum("windows", 1); e.SetNum("bearing", 1); e.SetNum("rcs", 1);
        e.SetNum("build", 1); for (int t = 0; t < 4000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
        var b = Bearings.Of(v); if (b == null) { Console.WriteLine("DEMORINGSTATION the bearing didn't engage"); return 1; }
        var ring = b.Ring; var spine = b.Spine; var rb = ring.Ring; int cz = rb.W / 2;
        // the hall: beds and chests along its side walls, a little round from the spawn, placed as a player would (bent with the ring)
        int spawnI = (int)(rb.N * .75) - rb.T - 2, beds = 0, chests = 0, bed = Id("red_bed"), chest = Id("chest");
        for (int n = 0; n < 4; n++)
        {
            int i = Vessel.RX + spawnI - 4 - 3 * n;
            foreach (var look in new[] { ring.DirToWorld(ring.CellDir(i, 1, 1, new V3(0, 0, -1))), ring.DirToWorld(ring.CellDir(i, 1, 1, new V3(1, 0, 0))), ring.DirToWorld(ring.CellDir(i, 1, 1, new V3(-1, 0, 0))) })
            {
                if (!VesselEditing.Place(ring, i, 1, 1, bed, look, out _)) continue;
                if (VesselEditing.Parts(ring, i, 1, 1).Count == 2) { beds++; break; }
                foreach (var (qx, qy, qz) in VesselEditing.Parts(ring, i, 1, 1)) ring.Set(qx, qy, qz, 0);
            }
            if (VesselEditing.Place(ring, Vessel.RX + spawnI - 4 - 3 * n, 1, rb.W - 2, chest, ring.DirToWorld(ring.CellDir(Vessel.RX + spawnI, 1, rb.W - 2, new V3(0, 0, 1))), out _)) chests++;
        }
        // the Ferry docked at the spine's hatch (it comes into the spine's grid: the spine keeps its bearing)
        var ferry = BuildFerry(); ferry.Ex = spine.Ex; ferry.Ey = spine.Ey; ferry.Ez = spine.Ez; ferry.Pos = spine.Pos; Vessels.Add(ferry);
        if (!PlaceHatch(ferry, "docking_hatch_3", new[] { (-1, -1, 0), (1, -1, 0), (-1, 1, 0), (1, 1, 0) }, -ferry.Ez)) { Console.WriteLine("DEMORINGSTATION the Ferry's hatch didn't go in"); return 1; }
        var pa = VesselDocking.Ports(spine).FirstOrDefault(q => q.Size == 3); var pb = VesselDocking.Ports(ferry).FirstOrDefault(q => q.Size == 3);
        if (pa == null || pb == null) { Console.WriteLine("DEMORINGSTATION no 3 x 3 docking ports"); return 1; }
        ferry.Pos += pa.Face - pb.Face; ferry.Vel = spine.Vel; ferry.AngVel = spine.AngVel;
        if (VesselDocking.Dock(pa, pb, out string dockWhy) != spine) { Console.WriteLine("DEMORINGSTATION docking: " + dockWhy); return 1; }
        // air: the station (hall, spokes, hub, vestibule: one room through the bearing's passage) behind a valve in the hall's floor, the
        // Ferry's cabin behind its own; both at sea level, then the hatches between them opened (one room)
        int valve = Id("valve"); ring.Set(Vessel.RX + spawnI + 3, 0, cz + 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
        var room = GasRooms.Form(ring.At(Vessel.RX + spawnI + 3, 0, cz + 2)); room?.SetAir(Regulator.Bar);
        var fv = spine.Cells().FirstOrDefault(q => q.id == valve); var froom = fv.id == valve ? GasRooms.Form(spine.At(fv.x, fv.y, fv.z)) : null; froom?.SetAir(Regulator.Bar);
        int hatch = Id("docking_hatch_3"); int opened = 0;
        foreach (var c in spine.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) // each hatch's main part
        {
            var hp = spine.At(c.x, c.y, c.z); HatchBehavior.OpenNow(hp); if (HatchBehavior.IsOpen(spine.At(c.x, c.y, c.z))) opened++;
        }
        // spun up to 1 g (its RCS could do it: right click the bearing, SPIN UP); the spine still; a minute run (the hatches swing, the rooms join)
        b.Hr = b.Ia * Math.Sqrt(9.81 / (rb.Rout - 1)); spine.Sas = true;
        for (int t = 0; t < 600; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
        var joined = GasRooms.Of(ring.At(Vessel.RX + spawnI, 2, cz));
        P.on = onWas; SpawnInRing(ring); Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        double g = VesselPhysics.FeltAt(ring, P.p).Len;
        Console.WriteLine($"DEMORINGSTATION ring {ring.Count} blocks, spine with the Ferry {spine.Count}; {Mass.Text(ring.Mass + spine.Mass)}; {beds} beds, {chests} chests; ring {Pilot.Rpm(b.RingSpin):0.00} rpm ({g:0.00} m/s^2 at the player's feet), spine {Pilot.Rpm(spine.AngVel.Len):0.0000} rpm; " +
                          $"air: one room of {joined?.CellCount} cells at {joined?.Bar:0.000} bar (the Ferry's cabin in it: {joined != null && froom != null && (joined == froom || joined.Contains(spine.At(fv.x, fv.y, fv.z)))}), {opened} hatches opened; saved '{name}' in {folder}");
        return 0;
    }
}
