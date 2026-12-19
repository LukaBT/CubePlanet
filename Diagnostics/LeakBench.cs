namespace CubePlanet;

/// <summary>
/// --benchleak NAME I,Z (no window, nothing saved): loads a saved world with a ring station, waits for its rooms to fill, then digs
/// through the ring's floor at ring cell (I, Z) and widens the hole a cell at a time round it, as a player breaking floor plates does,
/// running the game's per-frame systems (vessels, water, machines and rooms, room fills) for a second of frames after each break and
/// timing each system: which one stalls, and how long. LEAK_ISLAND=1: the 8 cells round the middle one instead, leaving its floor plate
/// cut loose (the freeze of 2026-12-09: the whole ring split into 444 vessels, each counted as big as the ring). --benchleak NAME player:
/// the save with its player, the game's frame for 20 s.
/// </summary>
public static class LeakBench
{
    /// <summary>--benchleak NAME player: the saved world with its player as saved, the game's frame run (the player's step too) for 20 s,
    /// each system timed and printed before it runs (a hang shows where).</summary>
    public static int RunPlayer(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHLEAK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; var P = PlayerPhysics.P;
        Console.WriteLine($"BENCHLEAK player on {P.on} space {P.space} ride {P.ride?.Name} lp {P.lp}");
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; const double dt = 1 / 60.0;
        string[] names = { "VesselPhysics", "player", "Breathing", "WaterSim", "BlockActions", "GasRooms.Work", "Entities" };
        Action[] steps = { () => VesselPhysics.Tick(dt), () => { if (P.ride != null) Riding.Tick(dt, 0, 0, false, false, false); else PlayerPhysics.SpaceTick(dt, 0, 0, false, false); },
                           () => Breathing.Tick(dt), () => WaterSim.WaterTick(dt), () => BlockActions.Tick(dt), () => GasRooms.Work(2), () => Entities.Tick(dt) };
        var worst = new double[names.Length];
        for (int f = 0; f < 1200; f++)
        {
            for (int s = 0; s < steps.Length; s++)
            {
                if (f % 60 == 0) { Console.Write($"[{names[s]}"); Console.Out.Flush(); }
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); steps[s](); double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F;
                if (f % 60 == 0) Console.Write($" {ms:0.0}]");
                if (ms > 500) Console.WriteLine($" BENCHLEAK frame {f}: {names[s]} took {ms:0} ms");
                worst[s] = Math.Max(worst[s], ms);
            }
            if (f % 60 == 0) Console.WriteLine($" frame {f}: player space {P.space} ride {P.ride?.Name} lp {P.lp} rooms {GasRooms.All.Count} jobs {GasRooms.Jobs}");
        }
        Console.WriteLine("BENCHLEAK worst " + string.Join(", ", names.Select((s, k) => $"{s} {worst[k]:0.0} ms")));
        return 0;
    }

    /// <summary>--benchleak NAME walk: the saved world with its player as saved, W held toward the saved camera's forward (WALK_TURN=deg
    /// turns it first) for 10 s: each frame's Riding.Tick timed and where the body went (a frame over 4 ms printed).</summary>
    public static int RunWalk(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHLEAK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; var P = PlayerPhysics.P; var v = P.ride;
        if (v == null) { Console.WriteLine("BENCHLEAK the player rides no vessel"); return 1; }
        if (double.TryParse(Environment.GetEnvironmentVariable("WALK_TURN"), out double turn)) { double a = turn * Math.PI / 180; V3 u0 = M.Nrm(C.u), f0 = C.f; C.f = f0 * Math.Cos(a) + M.Cross(u0, f0) * Math.Sin(a); }
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; const double dt = 1 / 60.0;
        Console.WriteLine($"BENCHLEAK walk: {v.Name} lp {P.lp} ring {Riding.InRing}");
        double worst = 0, tot = 0; V3 start = P.lp;
        for (int f = 0; f < 600; f++)
        {
            C.rt = M.Nrm(M.Cross(C.f, C.u)); C.up = M.Cross(C.rt, C.f);
            VesselPhysics.Tick(dt);
            V3 lp0 = P.lp; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Riding.Tick(dt, 1, 0, false, false, false);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F; worst = Math.Max(worst, ms); tot += ms;
            V3 fwd = Riding.UpLocal; V3 lf = new(M.Dot(C.f, v.Ex), M.Dot(C.f, v.Ey), M.Dot(C.f, v.Ez)); lf = M.Nrm(lf - fwd * M.Dot(lf, fwd));
            double along = M.Dot(P.lp - lp0, lf) / dt;
            if (ms > 4 || f % 30 == 0) Console.WriteLine($"  frame {f}: Riding.Tick {ms:0.00} ms  lp {P.lp.X:0.000},{P.lp.Y:0.000},{P.lp.Z:0.000}  forward speed {along:0.00} m/s  ground {Riding.Ground} lv {P.lv.Len:0.00}");
        }
        Console.WriteLine($"BENCHLEAK walk: Riding.Tick average {tot / 600:0.00} ms, worst {worst:0.00} ms; moved {(P.lp - start).Len:0.00} m");
        return 0;
    }

    /// <summary>--benchleak NAME light: the save's vessels meshed before and after their rooms fill, timed, and their faces counted by their
    /// light (VesselLight): outside, inside (open to a ring's sky or not), its sky's glow, lit by lamps.</summary>
    public static int RunLight(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        void Count(string when)
        {
            foreach (var v in Vessels.All)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); var secs = VesselMesh.Sections(v); double ms = sw.Elapsed.TotalMilliseconds;
                int ext = 0, ins = 0, open = 0, glow = 0, lit = 0, n = 0;
                foreach (var s in secs) foreach (var q in s.Q)
                    {
                        n++; int sh = q.Sh & 4095; if ((q.Sh >> 12) > 0) lit++;
                        if (sh == VesselLight.Exterior) ext++; else if (sh == VesselLight.SkyGlow) glow++; else { ins++; if (sh > VesselLight.InteriorBase) open++; }
                    }
                Console.WriteLine($"LIGHT {when}: {v.Name}: {secs.Count} sections in {ms:0} ms (light dirty left {v.LightDirty.Count}); {n:#,0} faces: outside {ext:#,0}, inside {ins:#,0} ({open:#,0} open to its sky), sky glow {glow:#,0}, lamp-lit {lit:#,0}; emitters {v.Light?.Emit.Count}");
            }
        }
        Count("loaded");
        var t = System.Diagnostics.Stopwatch.StartNew(); int k = 0;
        while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k++; }
        Console.WriteLine($"LIGHT rooms filled in {t.Elapsed.TotalSeconds:0.0} s: {GasRooms.All.Count}");
        VesselMesh.LightBudgetMs = 1e9; Count("rooms filled");
        // the game's frames for 20 s: does the light settle (no sections made again for light, the rooms' signature still)?
        int relit = 0, sigChanges = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); double worst = 0;
        for (int f = 0; f < 1200; f++)
        {
            GasRooms.Work(2); GasRooms.Tick(1 / 60.0); BlockActions.Tick(1 / 60.0);
            foreach (var v in Vessels.All) { relit += v.LightDirty.Count; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int before = v.LightDirty.Count; VesselMesh.Sections(v); worst = Math.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); }
            if (VesselLight.RoomsChangedProbe) { sigChanges++; VesselLight.RoomsChangedProbe = false; }
        }
        Console.WriteLine($"LIGHT 20 s of frames: {relit} section-frames waiting for light, {sigChanges} room changes, Sections worst {worst:0.0} ms");
        return 0;
    }

    /// <summary>
    /// --benchleak NAME edit: the saved world with its player as saved, its rooms filled; then a block placed in front of the player and
    /// broken again, one edit every 6 frames (a player holding the mouse), for 10 s: each system of the frame timed (the vessel's meshes and
    /// light as the renderer asks for them), the frames of the edits against the frames between. EDIT_ID=block (default stone).
    /// </summary>
    public static int RunEdit(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHLEAK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; var P = PlayerPhysics.P; var v = P.ride;
        if (v == null) { Console.WriteLine("BENCHLEAK the player rides no vessel"); return 1; }
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        VesselMesh.LightBudgetMs = 1e9; foreach (var o in Vessels.All) VesselMesh.Sections(o); VesselMesh.LightBudgetMs = 4;
        int id = GameAssets.BlockReg.Id(Environment.GetEnvironmentVariable("EDIT_ID") ?? "stone");
        // the cell: 2 m ahead of the feet along the view, on the floor
        V3 lf = new(M.Dot(C.f, v.Ex), M.Dot(C.f, v.Ey), M.Dot(C.f, v.Ez)); V3 at = P.lp + lf * 2;
        if (!v.RingCellAt(at, out int cx, out int cy, out int cz, out _)) { Console.WriteLine("BENCHLEAK not over the ring"); return 1; }
        while (cy > 0 && v.Get(cx, cy - 1, cz) == 0) cy--;
        Console.WriteLine($"BENCHLEAK edit: {v.Name} ({v.Count:#,0} blocks), cell {cx},{cy},{cz} (below: {DEFS[v.Get(cx, cy - 1, cz)]?.IdName}), placing {DEFS[id].IdName}");
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; const double dt = 1 / 60.0;
        string[] names = { "VesselPhysics", "player", "Breathing", "WaterSim", "BlockActions", "GasRooms.Work", "Entities", "edit", "meshes" };
        var sumE = new double[names.Length]; var sumQ = new double[names.Length]; var worst = new double[names.Length]; int nE = 0, nQ = 0, placed = 0, failed = 0; string why = null;
        Action[] steps = { () => VesselPhysics.Tick(dt), () => Riding.Tick(dt, 0, 0, false, false, false), () => Breathing.Tick(dt), () => WaterSim.WaterTick(dt), () => BlockActions.Tick(dt),
                           () => GasRooms.Work(2), () => Entities.Tick(dt), null, () => { foreach (var o in Vessels.All) VesselMesh.Sections(o); } };
        var frameMs = new List<(int f, double ms, bool edit)>(); var last = new double[names.Length];
        if (Environment.GetEnvironmentVariable("EDIT_PROF") != null) EnergyNet.TypeProf = new();
        for (int f = 0; f < 600; f++)
        {
            bool edit = f % 6 == 0 && f > 0 && Environment.GetEnvironmentVariable("EDIT_OFF") == null; double tot = 0;
            steps[7] = () => { if (!edit) return; if (v.Get(cx, cy, cz) == 0) { if (VesselEditing.Place(v, cx, cy, cz, id, C.f, out why)) placed++; else failed++; } else VesselEditing.Break(v, cx, cy, cz); };
            var pr0 = (long[])BlockActions.Prof.Clone();  long cold0 = CableFlow.Solver.Cold, pp00 = EnergyNet.PP[0], pp10 = EnergyNet.PP[1], pp30 = EnergyNet.PP[3];
            for (int s = 0; s < steps.Length; s++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); steps[s](); double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F; tot += ms;
                if (edit) sumE[s] += ms; else sumQ[s] += ms; worst[s] = Math.Max(worst[s], ms); last[s] = ms;
            }
            if (edit) nE++; else nQ++; frameMs.Add((f, tot, edit));
            if (tot > 6 && f >= 60 && f < (Environment.GetEnvironmentVariable("EDIT_ALL") != null ? 600 : 120)) Console.WriteLine($"  frame {f}{(edit ? " (edit)" : "")}: {tot:0.0} ms: " + string.Join(", ", Enumerable.Range(0, names.Length).Where(q => last[q] > .5).Select(q => $"{names[q]} {last[q]:0.0}")) + "  [BA rooms+water " + string.Join(" ", Enumerable.Range(0, 4).Select(q => $"{(BlockActions.Prof[q] - pr0[q]) / F:0.0}")) + $"] cold routings {CableFlow.Solver.Cold - cold0}, energy plan {(EnergyNet.PP[0] - pp00) / F:0.0} solve {(EnergyNet.PP[1] - pp10) / F:0.0} settle {(EnergyNet.PP[3] - pp30) / F:0.0}");
        }
        Console.WriteLine($"  cable routings: {CableFlow.Solver.Cold} from nothing, {CableFlow.Solver.Warm} from the last step");
        if (EnergyNet.TypeProf != null) { Console.WriteLine("  energy by kind (ms in 10 s): " + string.Join(", ", EnergyNet.TypeProf.OrderByDescending(kv => kv.Value).Take(10).Select(kv => $"{kv.Key} {kv.Value / F:0}")) + $"; plan {EnergyNet.PP[0] / F:0} solve {EnergyNet.PP[1] / F:0} settle {EnergyNet.PP[3] / F:0}"); EnergyNet.TypeProf = null; }
        Console.WriteLine($"BENCHLEAK edit: {placed} placed, {failed} refused ({why}), {nE} edit frames");
        Console.WriteLine("  edit frames (ms): " + string.Join(", ", names.Select((s, k) => $"{s} {sumE[k] / Math.Max(1, nE):0.00}")));
        Console.WriteLine("  other frames (ms): " + string.Join(", ", names.Select((s, k) => $"{s} {sumQ[k] / Math.Max(1, nQ):0.00}")));
        Console.WriteLine("  worst (ms): " + string.Join(", ", names.Select((s, k) => $"{s} {worst[k]:0.0}")));
        Console.WriteLine($"  frame total: edit frames {frameMs.Where(q => q.edit).Average(q => q.ms):0.00} ms, others {frameMs.Where(q => !q.edit).Average(q => q.ms):0.00} ms, worst {frameMs.Max(q => q.ms):0.0} ms");
        return 0;
    }

    /// <summary>
    /// --benchleak NAME spill: the saved world (a ring station with a lake: Big Ring Station), its rooms filled; a gap 3 cells wide broken in
    /// the bank of its lake's deep middle (sand round the water on the walking layer), the frame run for 10 s at 60 fps: each system timed
    /// (the vessel's meshes and light as the renderer asks for them), the water cells moved, the frames over 16 ms.
    /// </summary>
    /// <summary>--benchleak NAME pier: the saved ring's water round its blocks over water (a pier): a map of the layers there (each cell's
    /// block, its water's level, its surface's height as drawn), to see what the water beside a pier is.</summary>
    public static int RunPier(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"PIER no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        var v = Vessels.All.FirstOrDefault(x => x.Ring is { Hull: false }); if (v == null) { Console.WriteLine("PIER no ring"); return 1; }
        int W = Blocks.Water; string want = Environment.GetEnvironmentVariable("PIER_BLOCK") ?? "acacia_planks"; int pb = GameAssets.BlockReg.Id(want);
        var over = v.Cells().Where(q => q.id == pb && v.Get(q.x, q.y - 1, q.z) == W).Select(q => (q.x, q.y, q.z)).ToList();
        Console.WriteLine($"PIER {over.Count} cells of {want} over water");
        if (over.Count == 0) return 0;
        var (x0, y0, z0) = over[over.Count / 2]; int R = 8;
        string Name(int id) => id == 0 ? "air" : Blocks.DEFS[id]?.IdName ?? "?";
        for (int y = y0 + 1; y >= y0 - 3; y--)
        {
            Console.WriteLine($"layer {y} (ring cell x {x0 - Vessel.RX - R}.., z {z0 - R}..; rows x, columns z): '.' air, '#' {want}, digits water level (9 = full, drawn to 1), other: first letter");
            for (int x = x0 - R; x <= x0 + R; x++)
            {
                var sb = new System.Text.StringBuilder();
                for (int z = z0 - R; z <= z0 + R; z++)
                {
                    int id = v.Get(v.Wrap(x), y, z);
                    sb.Append(id == 0 ? '.' : id == pb ? '#' : id == W ? (VesselMesh.WaterTop(v, v.Wrap(x), y, z) >= 1 ? '9' : (char)('0' + VesselWater.Level(v, v.Wrap(x), y, z))) : char.ToUpper(Name(id)[0]));
                }
                Console.WriteLine("  " + sb);
            }
        }
        var names = new HashSet<string>(); for (int x = x0 - R; x <= x0 + R; x++) for (int y = y0 - 3; y <= y0 + 1; y++) for (int z = z0 - R; z <= z0 + R; z++) names.Add(Name(v.Get(v.Wrap(x), y, z)));
        Console.WriteLine("PIER blocks there: " + string.Join(", ", names));
        // the water's quads as drawn: lit inside (the ring's day) or by the sun (shade 40)
        VesselMesh.LightBudgetMs = 1e9; VesselMesh.MeshBudgetMs = double.PositiveInfinity;
        for (int g = 0; g < 50 && (g == 0 || v.LightDirty.Count > 0 || v.MeshDirty.Count > 0); g++) { ChunkLoader.frameNo++; VesselMesh.Sections(v); }
        var ws = v.MeshByChunk.Values.SelectMany(q => q.W).Select(q => MovingParts.WaterSh(q.Sh) & 4095).ToList();
        Console.WriteLine($"PIER {ws.Count:#,0} water faces: {ws.Count(x => x != 40):#,0} lit inside (shade {(ws.Any(x => x != 40) ? ws.Where(x => x != 40).Min() : 0)}..{(ws.Any(x => x != 40) ? ws.Where(x => x != 40).Max() : 0)}), {ws.Count(x => x == 40):#,0} by the sun");
        return 0;
    }

    /// <summary>--benchleak NAME ports: each vessel's docking ports and which are docked (a port facing another), with its block and size.</summary>
    public static int RunPorts(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"PORTS no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        if (int.TryParse(Environment.GetEnvironmentVariable("PORTS_TICK"), out int ptk)) for (int t = 0; t < ptk; t++) VesselPhysics.Tick(.1); // (ticked first: docked again or not)
        foreach (var v in Vessels.All)
        {
            var ports = VesselPhysics.Get(v).Ports;
            V3 c = v.ToWorld(v.CoM); double r = c.Len, mu = PlanetBody.Mu, en = v.Vel.Len2 / 2 - mu / r, a = -mu / (2 * en);
            V3 hv = M.Cross(c, v.Vel); double e = Math.Sqrt(Math.Max(0, 1 + 2 * en * hv.Len2 / (mu * mu)));
            Console.WriteLine($"PORTS {v.Name} bounds radius {v.BoundsRadius:0.0} m, centre {(v.BoundsCentre - Vessels.All[0].BoundsCentre).Len:0.0} m from {Vessels.All[0].Name}'s; mass centre {(v.ToWorld(v.CoM) - v.BoundsCentre).Len:0.0} m from its bounds' centre{(v.Ring is { Hull: false } rr ? $"; ring band radius {rr.Rout:0}, width {rr.W}" : "")}");
            Console.WriteLine($"PORTS {v.Name} ({v.Count:#,0} blocks): {ports.Count} ports; {(r - R) / 1000:0.0} km up, {v.Vel.Len:0} m/s (circular {Math.Sqrt(mu / r):0}); orbit e {e:0.000}, periapsis {(a * (1 - e) - R) / 1000:0} km, apoapsis {(a * (1 + e) - R) / 1000:0} km");
            foreach (var p in ports)
                Console.WriteLine($"  {DEFS[v.Get(p.x, p.y, p.z)]?.IdName} at {p.x - (v.InRing(p.x) ? Vessel.RX : 0)},{p.y},{p.z} facing {p.n.X:0},{p.n.Y:0},{p.n.Z:0}{(VesselDocking.Docked(v, p.x, p.y, p.z, p.n) ? "  DOCKED to " + DEFS[v.Get(p.x + (int)Math.Round(p.n.X), p.y + (int)Math.Round(p.n.Y), p.z + (int)Math.Round(p.n.Z))]?.IdName : "")}");
        }
        return 0;
    }

    /// <summary>--benchleak NAME dock: the saved world's Starship put against the station's 3 x 3 docking hatch and docked, then undocked: the
    /// docked pairs, the seam, the cut and the pieces that come off (each with its block count).</summary>
    public static int RunDockUndock(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"DOCK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        // the tanks' liquid weighed now (in a world built in memory it is; loaded, it is a few seconds later, when its tank rooms form)
        foreach (var v in Vessels.All.ToList()) TankPortBehavior.Lumps(v, v.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => (q.x, q.y, q.z)).ToList());
        Console.WriteLine($"DOCK weighed: {string.Join(", ", Vessels.All.Select(v => $"{v.Name} {v.Mass / 1e6:0.0} kt ({v.LumpMass / 1e6:0.0} kt of it in its tanks)"))}");
        if (Environment.GetEnvironmentVariable("DOCK_ALREADY") != null && Bearings.All.FirstOrDefault()?.Spine is { Seams.Count: > 0 } jd)
        {   // a world saved docked: undocked, then each part of the step timed while the two drift apart
            P.on = true; if (!Pilot.Seated) Console.WriteLine("DOCK (no pilot seated)");
            foreach (var c in jd.Cells().Where(q => q.id == GameAssets.BlockReg.Id("docking_hatch_3") && DEFS[q.id].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(jd.At(c.x, c.y, c.z));
            for (int t = 0; t < 30; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); }
            int offA = VesselDocking.Undock(jd); Console.WriteLine($"DOCK undocked {offA}: {string.Join(", ", Vessels.All.Select(v => $"{v.Name} {v.Count:#,0}"))}; pilot in {Pilot.V?.Name}");
            if (Environment.GetEnvironmentVariable("DOCK_SAVEAS") is string sva) { WorldSave.SaveTo(WorldSave.FolderFor(sva), sva); Console.WriteLine($"DOCK saved as '{sva}'"); return 0; }
            double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; double[] tot = new double[3]; int n = 0; Dictionary<int, int> ringIds = null;
            for (int t = 0; t < (int.TryParse(Environment.GetEnvironmentVariable("DOCK_STEPS"), out int dsn) ? dsn : 3000); t++)
            {
                long a0 = System.Diagnostics.Stopwatch.GetTimestamp(); VesselPhysics.Tick(.1); long a1 = System.Diagnostics.Stopwatch.GetTimestamp(); BlockActions.Tick(.1); long a2 = System.Diagnostics.Stopwatch.GetTimestamp(); GasRooms.Work(2); long a3 = System.Diagnostics.Stopwatch.GetTimestamp();
                tot[0] += (a1 - a0) / F; tot[1] += (a2 - a1) / F; tot[2] += (a3 - a2) / F; n++;
                if (t % 100 == 99 && Environment.GetEnvironmentVariable("DOCK_DIFF") != null)
                {   // which of the ring's blocks went (or came): counted by block against the last count
                    var rg = Bearings.All[0].Ring; var now = new Dictionary<int, int>(); foreach (var c in rg.Cells()) now[c.id] = now.GetValueOrDefault(c.id) + 1;
                    if (ringIds != null) foreach (var id in now.Keys.Union(ringIds.Keys)) { int ca = ringIds.GetValueOrDefault(id), cb = now.GetValueOrDefault(id); if (ca != cb) Console.WriteLine($"DOCK ring {(t + 1) / 10} s: {DEFS[id]?.IdName ?? "air"} {ca} -> {cb}"); }
                    ringIds = now;
                }
                if (t % 500 == 499) { double FF = System.Diagnostics.Stopwatch.Frequency / 1000.0, st = Math.Max(1, VesselContacts.ProfSteps); Console.WriteLine($"DOCK contacts per vessel step ({VesselContacts.ProfSteps} steps): {VesselContacts.ProfCorners / st:0} corners tested, {VesselContacts.ProfHits / st:0} touching; finding {VesselContacts.ProfFind / FF / st:0.00} ms (of it the ways out {VesselContacts.ProfOut / FF / st:0.00}), solving {VesselContacts.ProfSolve / FF / st:0.00} ms; full passes {VesselContacts.FullPasses}; {VesselContacts.KeptText()}"); VesselContacts.FullPasses = 0; VesselContacts.ProfCorners = VesselContacts.ProfHits = VesselContacts.ProfFind = VesselContacts.ProfOut = VesselContacts.ProfSolve = VesselContacts.ProfSteps = 0; }
                if (t % 100 == 99) { var sv = Pilot.V; Console.WriteLine($"DOCK step {t + 1} ({(t + 1) / 10} s): per 0.1 s step: physics {tot[0] / n:0.0} ms, machines {tot[1] / n:0.0} ms, rooms {tot[2] / n:0.0} ms; ship {(sv == null ? 0 : (sv.ToWorld(sv.CoM) - jd.ToWorld(jd.CoM)).Len):0} m from the station, contacts near {(sv != null && VesselContacts.Near(sv))}, touching {VesselContacts.LastCount} (hardest {VesselContacts.LastImpact:0.00} m/s); ring {Bearings.All[0].Ring.Count:#,0} blocks, ship {sv?.Count:#,0}"); tot = new double[3]; n = 0; }
            }
            VesselPhysics.TickProf = true; VesselPhysics.Tick(.1); BlockActions.Tick(.1); VesselPhysics.TickProf = false;
            return 0;
        }
        var spine = Bearings.All.FirstOrDefault()?.Spine; var ship = Vessels.All.Where(v => v.Ring is not { Hull: false } && Bearings.Of(v) == null).OrderByDescending(v => v.Count).FirstOrDefault();
        if (spine == null || ship == null) { Console.WriteLine("DOCK no station or ship"); return 1; }
        var pa = VesselDocking.Ports(spine).Where(q => q.Size == 3).FirstOrDefault(); var pb = VesselDocking.Ports(ship).FirstOrDefault(q => q.Size == 3);
        if (pa == null || pb == null) { Console.WriteLine("DOCK no 3 x 3 ports"); return 1; }
        // the ship turned so its port faces the station's, its grid along the station's
        V3 want = -pa.NW, have = pb.NW, ax = M.Cross(have, want); double ang = Math.Acos(Math.Clamp(M.Dot(have, want), -1, 1));
        if (ax.Len < 1e-9) ax = Math.Abs(have.X) < .9 ? M.Cross(have, new V3(1, 0, 0)) : M.Cross(have, new V3(0, 1, 0));
        if (ang > 1e-9) { ax = M.Nrm(ax); ship.Ex = M.Rot(ship.Ex, ax, ang); ship.Ey = M.Rot(ship.Ey, ax, ang); ship.Ez = M.Rot(ship.Ez, ax, ang); }
        V3[] sa = { spine.Ex, spine.Ey, spine.Ez }; V3 Snap(V3 d) { V3 best = d; double bd = -2; foreach (var a in sa) foreach (var sg in new[] { 1.0, -1.0 }) { double dd = M.Dot(d, a * sg); if (dd > bd) { bd = dd; best = a * sg; } } return best; }
        ship.Ex = Snap(ship.Ex); ship.Ey = Snap(ship.Ey); ship.Ez = M.Cross(ship.Ex, ship.Ey);
        pb = VesselDocking.Ports(ship).First(q => q.Size == 3);
        ship.Pos += pa.Face - pb.Face; ship.Vel = spine.Vel; ship.AngVel = spine.AngVel;
        int sN = spine.Count, shN = ship.Count; Vessel joined; string why = null;
        string Orbit(Vessel v) { V3 c = v.ToWorld(v.CoM); double r = c.Len, mu = PlanetBody.Mu, en = v.Vel.Len2 / 2 - mu / r, a = -mu / (2 * en); V3 hv = M.Cross(c, v.Vel); double e = Math.Sqrt(Math.Max(0, 1 + 2 * en * hv.Len2 / (mu * mu))); return $"{(r - R) / 1000:0.0} km up, {v.Vel.Len:0.0} m/s, e {e:0.0000}, throttle {v.Throttle:0.00}, asleep {v.Asleep}"; }
        if (Environment.GetEnvironmentVariable("DOCK_SEAT") != null)
        {   // the pilot in the ship's command pod (as in the mission)
            int pod = GameAssets.BlockReg.Id("command_pod"); var pc = ship.Cells().FirstOrDefault(q => q.id == pod);
            if (pc.id == pod) { P.on = true; Pilot.Sit(ship, pc.x, pc.y, pc.z); }
            Console.WriteLine($"DOCK seated {Pilot.Seated} in {Pilot.V?.Name} at {pc.x},{pc.y},{pc.z}");
        }
        if (Environment.GetEnvironmentVariable("DOCK_APPROACH") != null)
        {   // docked by the game: the ship a metre off the hatch, closing at 0.1 m/s, ticked until its ports meet
            ship.Pos += pa.NW * 1.0; ship.Vel = spine.Vel - pa.NW * .1; ship.Asleep = false; ship.Home = false; ship.SleepT = 0; joined = null;
            for (int t = 0; t < 600 && joined == null; t++)
            {
                VesselPhysics.Tick(.1);
                if (!Vessels.All.Contains(ship) || !Vessels.All.Contains(spine)) joined = Vessels.All.Contains(ship) ? ship : spine;
                if (t % 10 == 0 || joined != null) Console.WriteLine($"DOCK approach {t * .1:0.0} s: station {Orbit(spine)}; ship {Orbit(ship)}");
            }
            if (joined == null) { Console.WriteLine("DOCK the approach didn't dock"); return 1; }
            for (int t = 0; t < 50; t++) { VesselPhysics.Tick(.1); if (t % 10 == 0) Console.WriteLine($"DOCK after docking {t * .1:0.0} s: {Orbit(joined)}; ring {Orbit(Bearings.All[0].Ring)}"); }
        }
        else joined = VesselDocking.Dock(pa, pb, out why);
        if (joined == null) { Console.WriteLine("DOCK refused: " + why); return 1; }
        Console.WriteLine($"DOCK joined {joined.Name}: {joined.Count:#,0} blocks (station {sN:#,0} + ship {shN:#,0}); seams {joined.Seams.Count} of {string.Join(", ", joined.Seams.Select(q => q.Cells.Count))} cells");
        foreach (var p in VesselPhysics.Get(joined).Ports)
            if (VesselDocking.Docked(joined, p.x, p.y, p.z, p.n)) Console.WriteLine($"DOCK docked pair: {DEFS[joined.Get(p.x, p.y, p.z)]?.IdName} at {p.x},{p.y},{p.z} facing {p.n.X:0},{p.n.Y:0},{p.n.Z:0}; in the seam {joined.Seams.Any(q => q.Cells.Contains(Vessel.CellKey(p.x, p.y, p.z)))}");
        double secs = double.TryParse(Environment.GetEnvironmentVariable("DOCK_SECS"), out double ds) ? ds : 0;
        if (Environment.GetEnvironmentVariable("DOCK_OPEN") != null)
        {   // both docking hatches opened, the rooms joined (as the harness)
            int hatch = GameAssets.BlockReg.Id("docking_hatch_3"), opened = 0;
            foreach (var c in joined.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) { HatchBehavior.OpenNow(joined.At(c.x, c.y, c.z)); opened++; }
            for (int t = 0; t < 300; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
            Console.WriteLine($"DOCK opened {opened} hatches: {Orbit(joined)}");
        }
        if (Environment.GetEnvironmentVariable("DOCK_PUMP") is string pmode)
        {   // as the mission harness: the ship's pump set to oxygen (or methane: DOCK_PUMP=2) for 300 t, its compressor on
            int pumpId = GameAssets.BlockReg.Id("propellant_pump"), compId = GameAssets.BlockReg.Id("gas_compressor");
            var pc = joined.Cells().FirstOrDefault(q => q.id == pumpId); var cc = joined.Cells().FirstOrDefault(q => q.id == compId);
            var pump = pc.id == pumpId ? joined.Entity(pc.x, pc.y, pc.z) : null; var comp = cc.id == compId ? joined.Entity(cc.x, cc.y, cc.z) : null;
            if (pmode.Contains('c')) comp?.SetNum("on", 1);
            if (pump != null && !pmode.Contains('n')) { BEH[pumpId].UiSet(pump, "prop", pmode.Contains('2') ? 2 : 1); BEH[pumpId].UiSet(pump, "amount_t", 300); }
            Console.WriteLine($"DOCK pump {(pump == null ? "none" : BEH[pumpId].UiText(pump, "status"))}, compressor {(comp == null ? "none" : comp.Num("on").ToString())}");
        }
        for (double t = 0; t < secs; t += .1)
        {
            if (t % 30 < .1) { var pe = joined.Cells().Where(q => BEH[q.id] is PropellantPumpBehavior).Select(q => joined.Entity(q.x, q.y, q.z)).FirstOrDefault(); Console.WriteLine($"DOCK docked {t:0} s: {joined.Name}: {Orbit(joined)}; mass {joined.Mass / 1000:0.0} t; pump {(pe == null ? "-" : BEH[joined.Get(joined.Cells().First(q => BEH[q.id] is PropellantPumpBehavior).x, joined.Cells().First(q => BEH[q.id] is PropellantPumpBehavior).y, joined.Cells().First(q => BEH[q.id] is PropellantPumpBehavior).z)].UiText(pe, "moved_text"))}"); }
            VesselPhysics.Tick(.1); if (Environment.GetEnvironmentVariable("DOCK_MACHINES") != null) BlockActions.Tick(.1);
        }
        string ShipTanks(Vessel v) => v == null ? "-" : $"{v.Name} {v.Mass / 1000:0.0} t, liquid {v.LumpMass / 1000:0.0} t, {LaunchAutopilot.DvLeft(v):0} m/s; " + string.Join(", ", v.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => { var r = TankPortBehavior.Tank(v.At(q.x, q.y, q.z)); return $"port {q.y}: {(r == null ? (GasRooms.Carrying(v.At(q.x, q.y, q.z)) ? "carried" : "no room") : $"{TankPortBehavior.Kg(r) / 1000:0.0} t{(r.Leaking ? " LEAKING" : "")}")}"; }));
        if (Environment.GetEnvironmentVariable("DOCK_OPEN") != null)
        {
            int hatch = GameAssets.BlockReg.Id("docking_hatch_3");
            foreach (var c in joined.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(joined.At(c.x, c.y, c.z));
            for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); }
        }
        var shipSide = joined.Cells().Where(q => BEH[q.id] is TankPortBehavior && joined.Seams.Any(sm => sm.Cells.Contains(Vessel.CellKey(q.x, q.y, q.z)))).Select(q => { var r = TankPortBehavior.Tank(joined.At(q.x, q.y, q.z)); return $"port {q.y}: {(r == null ? "no room" : $"{TankPortBehavior.Kg(r) / 1000:0.0} t{(r.Leaking ? " LEAKING" : "")}")}"; });
        Console.WriteLine("DOCK the ship's tanks before undocking: " + string.Join(", ", shipSide));
        var before = Vessels.All.ToHashSet();
        int off = VesselDocking.Undock(joined);
        Console.WriteLine($"DOCK undocked {off} ({VesselDocking.UndockRefused ?? "ok"}): {string.Join(", ", Vessels.All.Select(v => $"{v.Name} {v.Count:#,0}{(before.Contains(v) ? "" : " NEW")}"))}");
        foreach (var v in Vessels.All) Console.WriteLine($"DOCK after: {v.Name}: {Orbit(v)}");
        Console.WriteLine($"DOCK pilot after undocking: {(Pilot.Seated ? $"{Pilot.V.Name} ({Pilot.V.Count:#,0} blocks)" : "not seated")}; the bearing's spine: {Bearings.All.FirstOrDefault()?.Spine.Name} ({Bearings.All.FirstOrDefault()?.Spine.Count:#,0} blocks)");
        var shipV = Vessels.All.FirstOrDefault(q => !before.Contains(q));
        for (int t = 0; t <= 600; t++) { if (t % 100 == 0) Console.WriteLine($"DOCK ship after {t / 10} s: {ShipTanks(shipV)}"); VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
        return 0;
    }

    /// <summary>--benchleak NAME lake: the saved ring's water left to itself for LAKE_SECS (60) s: its cells counted by block before and after
    /// (water spreading into what it washes away shows as those blocks gone).</summary>
    public static int RunLakeIdle(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"LAKE no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        var v = Vessels.All.FirstOrDefault(x => x.Ring is { Hull: false }); if (v == null) { Console.WriteLine("LAKE no ring"); return 1; }
        Dictionary<int, int> Count() { var d = new Dictionary<int, int>(); foreach (var c in v.Cells()) d[c.id] = d.GetValueOrDefault(c.id) + 1; return d; }
        var before = Count(); long moved0 = VesselWater.Moved; double secs = double.TryParse(Environment.GetEnvironmentVariable("LAKE_SECS"), out double ls) ? ls : 60;
        for (double t = 0; t < secs; t += .1) BlockActions.Tick(.1);
        var after = Count();
        Console.WriteLine($"LAKE {v.Name}: {v.Count:#,0} blocks after {secs:0} s, water moves {VesselWater.Moved - moved0:#,0}");
        foreach (var id in before.Keys.Union(after.Keys)) { int a = before.GetValueOrDefault(id), b = after.GetValueOrDefault(id); if (a != b) Console.WriteLine($"  {DEFS[id]?.IdName ?? id.ToString()}: {a:#,0} -> {b:#,0} ({b - a:+#,0;-#,0})"); }
        return 0;
    }

    /// <summary>--benchleak NAME machines: the saved world's machine step (BlockActions: rooms, vessels' water, rotation, energy networks,
    /// block entities) run for MACH_SECS (60) s at 10 a second, each part timed and the block types that take the most.</summary>
    public static int RunMachines(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"MACH no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        for (int t = 0; t < 50; t++) { GasRooms.Work(1000); BlockActions.Tick(.1); } // (warm up: rooms formed, networks built)
        double secs = double.TryParse(Environment.GetEnvironmentVariable("MACH_SECS"), out double ms) ? ms : 60;
        Array.Clear(BlockActions.Prof); EnergyNet.TypeProf = new(); double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; double worst = 0;
        int steps = (int)(secs * 10); long a = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int t = 0; t < steps; t++) { long s0 = System.Diagnostics.Stopwatch.GetTimestamp(); BlockActions.Tick(.1); worst = Math.Max(worst, (System.Diagnostics.Stopwatch.GetTimestamp() - s0) / F); }
        double all = (System.Diagnostics.Stopwatch.GetTimestamp() - a) / F;
        var ents = EntityLists.Get("tick", e => BEH[e.BlockId] is { } bb && bb.GetType().GetMethod(nameof(BlockBehavior.OnTick))?.DeclaringType != typeof(BlockBehavior));
        Console.WriteLine($"MACH {name}: {steps} steps, {all / steps:0.00} ms a step (worst {worst:0.0}); rooms + vessels' water {BlockActions.Prof[0] / F / steps:0.00}, rotation {BlockActions.Prof[1] / F / steps:0.00}, energy networks {BlockActions.Prof[2] / F / steps:0.00}, block entities {BlockActions.Prof[3] / F / steps:0.00} ms a step");
        Console.WriteLine($"MACH {ents.Count:#,0} ticking block entities ({string.Join(", ", ents.GroupBy(e => DEFS[e.BlockId].IdName).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} {g.Count()}"))}); {EnergyNet.LastNetworks:#,0} energy networks; {GasRooms.All.Count:#,0} rooms");
        foreach (var (k, v) in EnergyNet.TypeProf.OrderByDescending(q => q.Value).Take(12)) Console.WriteLine($"  {k}: {v / F / steps * 1000:0.0} us a step");
        EnergyNet.TypeProf = null; return 0;
    }

    /// <summary>--benchleak NAME rooms: each vessel's mass (its lumps: tanks' liquid), its tank ports' contents, and every room aboard:
    /// size, pressure, leaking and where its holes are.</summary>
    public static int RunRooms(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"ROOMS no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        foreach (var v in Vessels.All) v.RefreshContents(100000);
        for (int t = 0; t < 3; t++) VesselPhysics.Tick(.1); // (a few steps: what the game weighs as it runs)
        Console.WriteLine($"ROOMS pilot in {(Pilot.Seated ? Pilot.V.Name : "-")}");
        foreach (var v in Vessels.All)
        {
            Console.WriteLine($"ROOMS {v.Name}: {v.Count:#,0} blocks, {Mass.Text(v.Mass)} (tanks' liquid {Mass.Text(v.LumpMass)}){(Bearings.Of(v) is { } br ? $"; with its bearing's other half {Mass.Text(br.Ring.Mass + br.Spine.Mass)}" : "")}");
            foreach (var c in v.Cells().Where(q => BEH[q.id] is TankPortBehavior)) { var r = TankPortBehavior.Tank(v.At(c.x, c.y, c.z)); Console.WriteLine($"  tank port at {c.x - (v.InRing(c.x) ? Vessel.RX : 0)},{c.y},{c.z}: {(r == null ? "no room" : $"{Mass.Text(TankPortBehavior.Kg(r))}, {r.CellCount:#,0} cells, {r.Bar:0.000} bar{(r.Leaking ? " LEAKING" : "")}")}"); }
        }
        foreach (var r in GasRooms.All.Values.Distinct().Where(r => r.Valve.V != 0))
            Console.WriteLine($"ROOMS room by {DEFS[r.Valve.Id]?.IdName} on {r.Valve.Vessel?.Name} at {r.Valve.X},{r.Valve.Y},{r.Valve.Z}: {r.CellCount:#,0} cells, {r.Bar:0.000} bar{(r.Leaking ? $", LEAKING {r.Holes} holes: {string.Join(" ", (r.HoleCells ?? new()).Take(12))}" : "")}");
        return 0;
    }

    public static int RunSpill(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHLEAK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        var v = Vessels.All.FirstOrDefault(x => x.Ring is { Hull: false }); if (v == null) { Console.WriteLine("BENCHLEAK no ring"); return 1; }
        int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; }
        VesselMesh.LightBudgetMs = 1e9; foreach (var o in Vessels.All) VesselMesh.Sections(o); VesselMesh.LightBudgetMs = 4; VesselMesh.Rebuilds = VesselMesh.LightRebuilds = VesselMesh.RebuildTicks = VesselMesh.RebuildMax = 0; VesselMesh.MeshBudgetMs = Environment.GetEnvironmentVariable("MESH_ALL") != null ? double.PositiveInfinity : 4; // (as the renderer has it)
        { // (the light the rooms filling at load left to make again, done first: it is a few seconds after any load, not the spill's)
            double lb = VesselMesh.LightBudgetMs; VesselMesh.LightBudgetMs = 1e9; int guard = 0;
            while (Vessels.All.Any(o => o.LightDirty.Count > 0 || o.MeshDirty.Count > 0) && guard++ < 50) { ChunkLoader.frameNo++; foreach (var o in Vessels.All) VesselMesh.Sections(o); }
            VesselMesh.LightBudgetMs = lb;
            Console.WriteLine($"BENCHLEAK after the load's light: {guard} passes, light left {string.Join(", ", Vessels.All.Select(o => o.LightDirty.Count))}, meshes left {string.Join(", ", Vessels.All.Select(o => o.MeshDirty.Count))}");
        }
        foreach (var o in Vessels.All)
        {
            int ring = o.Chunks.Keys.Count(k => o.InRing(Vessel.Unkey(k).x * 16)), faces = o.MeshByChunk?.Values.Sum(q => q.Q.Length + q.W.Length) ?? 0;
            Console.WriteLine($"BENCHLEAK {o.Name}: {o.Count:#,0} blocks in {o.Chunks.Count:#,0} chunks of 16^3 ({ring:#,0} of the ring's band, {o.Chunks.Count - ring:#,0} straight), {o.MeshByChunk?.Count ?? 0:#,0} sections drawn, {faces:#,0} faces; blocks a chunk {o.Count / Math.Max(1.0, o.Chunks.Count):0}, chunks with states {o.Chunks.Values.Count(c => c.St != null):#,0}");
        }
        if (Environment.GetEnvironmentVariable("COUNT_ONLY") != null) return 0;
        int W = Blocks.Water, sand = GameAssets.BlockReg.Id("sand");
        // the bank: sand on layer 2 with the lake's water beside it (layer 2) and open ground (empty layer 2 over the ground) beyond
        // (a channel through it: from the water's edge out through the sand to the first empty cell, 3 wide)
        (int x, int z, int dx, int dz, int len)? bank = null;
        foreach (var (x, y, z, id, _) in v.Cells())
        {
            if (y != 2 || id != W) continue;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int n = 1; while (n <= 8 && v.Get(v.Wrap(x + dx * n), 2, z + dz * n) == sand) n++;
                if (n > 1 && n <= 8 && v.Get(v.Wrap(x + dx * n), 2, z + dz * n) == 0) { bank = (x, z, dx, dz, n - 1); break; }
            }
            if (bank != null) break;
        }
        if (bank is not { } b) { Console.WriteLine("BENCHLEAK no lake bank found"); return 1; }
        int lake = v.Cells().Count(q => q.id == W);
        Console.WriteLine($"BENCHLEAK spill: {v.Name} ({v.Count:#,0} blocks), {lake:#,0} water cells; a channel {b.len} cells long, 3 wide, through its bank at ring cell {b.x - Vessel.RX},2,{b.z}");
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; const double dt = 1 / 60.0;
        string[] names = { "VesselPhysics", "WaterSim", "BlockActions(+VesselWater)", "GasRooms.Work", "Entities", "meshes+light" };
        Action[] steps = { () => VesselPhysics.Tick(dt), () => WaterSim.WaterTick(dt), () => BlockActions.Tick(dt), () => GasRooms.Work(2), () => Entities.Tick(dt), () => { foreach (var o in Vessels.All) VesselMesh.Sections(o); } };
        var sum = new double[names.Length]; var worst = new double[names.Length]; int slow = 0; double worstFrame = 0; long moved0 = VesselWater.Moved;
        int warm = 0;
        for (int f = 0; f < 660; f++)
        {
            ChunkLoader.frameNo++;
            if (f == 59 && warm++ < 3000 && Vessels.All.Any(o => o.LightDirty.Count > 0 || o.MeshDirty.Count > 0 || GasRooms.Jobs > 0)) f--; // (the load's own light and rooms first)
            if (f == 60) Console.WriteLine($"BENCHLEAK after loading: {60 + warm - 1} frames till its light and rooms were done; {VesselMesh.Rebuilds:#,0} sections made again ({VesselMesh.LightRebuilds:#,0} for light) taking {VesselMesh.RebuildTicks / F:0} ms, the worst {VesselMesh.RebuildMax / F:0.0} ms; rooms marked whole {VesselLight.MarkRooms}: ring chunks skipped {VesselLight.DbgSkipped}, ring marked {VesselLight.DbgRing}, straight marked {VesselLight.DbgStraight}");
            if (f == 60) { VesselMesh.Rebuilds = VesselMesh.RebuildTicks = VesselMesh.RebuildMax = VesselMesh.LightRebuilds = 0; VesselLight.Relights = VesselLight.RelightTicks = VesselLight.MarkSky = VesselLight.MarkSpread = VesselLight.MarkRooms = VesselLight.MarkByEdits = 0; }
            if (f == 60) { VesselWater.ProfFlowMax = VesselWater.ProfFlow = LiquidStep.ProfLower = LiquidStep.LowerCalls = LiquidStep.ProfDrop = LiquidStep.DropCalls = LiquidStep.ProfPress = LiquidStep.PressCalls = 0; }
            if (f == 60 && Environment.GetEnvironmentVariable("SPILL_OFF") == null) { int ax = b.dz != 0 ? 1 : 0, az = b.dx != 0 ? 1 : 0; for (int n = 1; n <= b.len; n++) for (int o = -1; o <= 1; o++) { int cx = v.Wrap(b.x + b.dx * n + ax * o), cz = b.z + b.dz * n + az * o; if (v.Get(cx, 2, cz) == sand) VesselEditing.Break(v, cx, 2, cz); } }
            double tot = 0; var last = new double[names.Length];
            for (int s = 0; s < steps.Length; s++)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); steps[s](); double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F; last[s] = ms;
                if (f >= 60) { sum[s] += ms; worst[s] = Math.Max(worst[s], ms); } tot += ms;
            }
            if (f >= 60) { worstFrame = Math.Max(worstFrame, tot); if (tot > 16.7) slow++; }
            if (f >= 60 && (f - 60) % 60 == 0) Console.WriteLine($"  {(f - 60) / 60.0:0} s: {tot:0.0} ms (" + string.Join(", ", names.Select((n, k) => $"{n} {last[k]:0.0}")) + $"); light dirty {v.LightDirty.Count}, water moved so far {VesselWater.Moved - moved0:#,0}, active {v.Wet?.Active.Count ?? 0:#,0}, waiting {v.Wet?.Waiting.Count ?? 0:#,0}");
        }
        Console.WriteLine($"BENCHLEAK spill: {VesselWater.Moved - moved0:#,0} water moves in 10 s; frames over 16.7 ms: {slow} of 600, worst {worstFrame:0.0} ms");
        Console.WriteLine("  average (ms): " + string.Join(", ", names.Select((n, k) => $"{n} {sum[k] / 600:0.00}")));
        Console.WriteLine($"  vessel water: flowing {VesselWater.ProfFlow / F:0} ms in all (worst step {VesselWater.ProfFlowMax / F:0.0}), phase changes {VesselWater.ProfPhase / F:0} ms (worst {VesselWater.ProfPhaseMax / F:0.0}); level searches {LiquidStep.LowerCalls:#,0} taking {LiquidStep.ProfLower / F:0} ms, drop searches {LiquidStep.DropCalls:#,0} taking {LiquidStep.ProfDrop / F:0} ms, pressure {LiquidStep.PressCalls:#,0} taking {LiquidStep.ProfPress / F:0} ms");
        Console.WriteLine($"  sections made again: {VesselMesh.Rebuilds:#,0} ({VesselMesh.LightRebuilds:#,0} for light) taking {VesselMesh.RebuildTicks / F:0} ms, worst {VesselMesh.RebuildMax / F:0.0} ms; light spread again {VesselLight.Relights:#,0} times taking {VesselLight.RelightTicks / F:0} ms; marked by sky columns {VesselLight.MarkSky}, light cells changed {VesselLight.MarkSpread}, rooms whole {VesselLight.MarkRooms}, round edits {VesselLight.MarkByEdits}");
        Console.WriteLine("  worst (ms): " + string.Join(", ", names.Select((n, k) => $"{n} {worst[k]:0.0}")));
        return 0;
    }

    public static int Run(string name, int ci, int cz)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"BENCHLEAK no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true; var P = PlayerPhysics.P;
        var v = Vessels.All.FirstOrDefault(x => x.Ring is { Hull: false });
        if (v == null) { Console.WriteLine("BENCHLEAK no ring station in it"); return 1; }
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; const double dt = 1 / 60.0;
        var names = new[] { "VesselPhysics", "player", "Breathing", "WaterSim", "BlockActions(+GasRooms.Tick)", "GasRooms.Work", "Entities", "HUD line" };
        var tot = new double[names.Length]; var worst = new double[names.Length];
        bool verbose = false;
        void Frame()
        {
            Action[] steps = { () => VesselPhysics.Tick(dt), () => { if (!P.on) return; if (P.ride != null) Riding.Tick(dt, 0, 0, false, false, false); else PlayerPhysics.SpaceTick(dt, 0, 0, false, false); }, () => Breathing.Tick(dt), () => WaterSim.WaterTick(dt), () => BlockActions.Tick(dt), () => GasRooms.Work(2), () => Entities.Tick(dt),
                               () => { var r = Atmosphere.RoomAt(v.At(Vessel.RX + ci, 3, cz)); if (r != null) UI.RoomLine(r, v.At(Vessel.RX + ci, 3, cz).Center); } };
            for (int s = 0; s < steps.Length; s++)
            {
                if (verbose) { Console.Write($"[{names[s]}"); Console.Out.Flush(); }
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); steps[s](); double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F;
                if (verbose) Console.Write($" {ms:0.0}]");
                tot[s] += ms; worst[s] = Math.Max(worst[s], ms);
            }
            if (verbose) Console.WriteLine();
        }
        // the rooms fill again after loading
        Console.WriteLine($"BENCHLEAK rooms saved: {string.Join(", ", GasRooms.All.Values.Select(r => $"{r.Free:#,0} m3"))}");
        var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
        while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && n < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); n++; }
        Console.WriteLine($"BENCHLEAK rooms at load: {GasRooms.All.Count}");
        foreach (var r in GasRooms.All.Values) Console.WriteLine($"  {r.Valve.V} {(r.Valve.Loaded ? "" : "NOT LOADED ")}{r.Free:#,0} m3 cells {(r.Cells == null ? "none" : r.CellCount.ToString("#,0"))} leaking {r.Leaking}");
        var hall = GasRooms.All.Values.OrderByDescending(r => r.Free).First();
        Console.WriteLine($"BENCHLEAK '{name}': rooms filled in {sw.Elapsed.TotalSeconds:0.0} s; the hall {hall.CellCount:#,0} cells {hall.Bar:0.000} bar, leaking {hall.Leaking}");
        for (int i = 0; i < 60; i++) Frame(); Array.Clear(tot); Array.Clear(worst);
        // the column at (ci, cz): what is there
        var col = new List<string>(); for (int y = 0; y <= 4; y++) col.Add($"{y} {DEFS[v.Get(Vessel.RX + ci, y, cz)]?.Name ?? "empty"}");
        Console.WriteLine($"BENCHLEAK column at ring cell ({ci}, {cz}): {string.Join(", ", col)}");
        // dig: the floor's blocks (layers 1 and 0) at the centre, then the cells round it, ring by ring out to 2
        bool island = Environment.GetEnvironmentVariable("LEAK_ISLAND") == "1"; // leave the middle plate alone, cut off from the rest
        var order = new List<(int di, int dz)> { (0, 0) };
        if (island) { order.Clear(); for (int di = -1; di <= 1; di++) for (int dz = -1; dz <= 1; dz++) if (di != 0 || dz != 0) order.Add((di, dz)); }
        else
        for (int rr = 1; rr <= 2; rr++) for (int di = -rr; di <= rr; di++) for (int dz = -rr; dz <= rr; dz++) if (Math.Max(Math.Abs(di), Math.Abs(dz)) == rr) order.Add((di, dz));
        int step = 0;
        foreach (var (di, dz) in order)
            foreach (int y in new[] { 1, 0 })
            {
                if (island && (di, dz) == (-1, -1) && y == 1) { int ux = Vessel.RX + ci, uz = cz; long u0 = System.Diagnostics.Stopwatch.GetTimestamp(); VesselEditing.Break(v, ux, 1, uz); Console.WriteLine($"BENCHLEAK the road over the middle plate broken: {(System.Diagnostics.Stopwatch.GetTimestamp() - u0) / F:0.0} ms"); }
                int x = Vessel.RX + ci + di, z = cz + dz; if (v.Get(x, y, z) == 0) continue;
                string what = DEFS[v.Get(x, y, z)]?.Name; step++; int vesselsBefore = Vessels.All.Count;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); VesselEditing.Break(v, x, y, z); double bms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F;
                if (Vessels.All.Count > vesselsBefore + 1)
                {
                    var parts = Vessels.All.Skip(vesselsBefore).ToList();
                    Console.WriteLine($"BENCHLEAK {parts.Count} new vessels; sizes {string.Join(",", parts.GroupBy(p => p.Count).OrderBy(g => g.Key).Select(g => $"{g.Key}x{g.Count()}"))}");
                    foreach (var g in parts.GroupBy(p => string.Join("+", p.Cells().Select(c => DEFS[c.id]?.Name).Distinct().OrderBy(n => n))).OrderByDescending(g => g.Count()).Take(15))
                    { var c0 = g.First().Cells().First(); Console.WriteLine($"  {g.Count()} x [{g.Key}] e.g. cell ({c0.x - Vessel.RX},{c0.y},{c0.z})"); }
                }
                Array.Clear(tot); Array.Clear(worst); verbose = true;
                long f0 = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < 60; i++) { Frame(); verbose = false; }
                double all = (System.Diagnostics.Stopwatch.GetTimestamp() - f0) / F;
                Console.WriteLine($"BENCHLEAK break {step} ({di},{dz}) layer {y} {what}: Break {bms:0.0} ms; vessels {vesselsBefore} -> {Vessels.All.Count}; 60 frames {all:0} ms; worst " +
                                  string.Join(", ", names.Select((s, k) => $"{s} {worst[k]:0.0}")) + $"; hall {hall.Bar:0.0000} bar leaking {hall.Leaking} holes {hall.Holes} in All {GasRooms.All.ContainsKey(hall.Key)}; player space {P.space} ride {P.ride?.Name}, jobs {GasRooms.Jobs}, fell back {GasRooms.LocalFellBack}");
            }
        return 0;
    }
}
