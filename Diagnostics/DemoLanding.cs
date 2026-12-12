namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --landtest [--demosecs S]: the landing autopilot tried (no window, nothing saved): the launch pad as in the Earth launch world, the
    /// Starship's ship alone (its booster dropped) in the big station's orbit, in the pad's orbit plane, CP_LAND_BEHIND degrees round before
    /// the pad (220); CP_LAND_PROP t of propellant in its tanks (120) and CP_LAND_CARGO t of steel in its chests (0). P pressed in its pod:
    /// flown until it lands or fails (or S seconds); where it touched down, how fast, what is left.
    /// </summary>
    public static int RunLandTest(double secs) => RunLanding(null, secs);

    /// <summary>
    /// --demolanding NAME [--demosecs S]: the Starship Landing world (demo_worlds): the launch pad and tower as in the Earth launch world, the
    /// Starship's ship alone in the big station's orbit 200 degrees round before the pad (its booster dropped; 200 t of propellant, no
    /// cargo), the player sitting in its pod; that pad its home pad. P flies it down onto the pad. Saved; --demosecs S: then P pressed and
    /// the landing flown (not saved).
    /// </summary>
    public static int RunLandingWorld(string name, double secs) => RunLanding(name, secs);

    /// <summary>--landsaved NAME: a saved world loaded as the game loads it (no window), P pressed for the seated pilot, the landing flown.</summary>
    public static int RunLandSaved(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"LANDSAVED no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"]); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); World.Started = true;
        Console.WriteLine($"LANDSAVED seated {Pilot.Seated} in {Pilot.V?.Name}; home pad {LandingAutopilot.HasPad}; {(Pilot.V == null ? 0 : (Pilot.V.ToWorld(Pilot.V.CoM).Len - R) / 1000):0.0} km up");
        if (!Pilot.Seated) return 1;
        { int k0 = 0; while ((GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)) && k0 < 20000) { GasRooms.Work(50); GasRooms.Tick(.1); k0++; } } // (the tanks' rooms formed, as some seconds into the game: their propellant weighed)
        if (!LandingAutopilot.Start(Pilot.V, out string why)) { Console.WriteLine("LANDSAVED P: " + why); return 1; }
        Console.WriteLine("LANDSAVED P: " + why);
        int logged = 0; double tt = 0;
        while (tt < 9000 && LandingAutopilot.V != null)
        {
            double dt = Math.Min(60, LandingAutopilot.MaxDt); VesselPhysics.Tick(dt); tt += dt; if (Environment.GetEnvironmentVariable("CP_LAND_NEAR") != null && LandingAutopilot.V is { } nv && Bearings.All.FirstOrDefault() is { } nb && Math.Floor(tt / 10) != Math.Floor((tt - dt) / 10)) { V3 sc = nb.Spine.ToWorld(nb.Spine.CoM), rc = nb.Ring.ToWorld(nb.Ring.CoM), shc = nv.ToWorld(nv.CoM); Console.WriteLine($"LANDSAVED {tt:0} s near: {(shc - sc).Len:0.0} m from the still part's middle, {(shc - rc).Len:0.0} from the ring's; {(nv.Vel - nb.Spine.Vel).Len:0.00} m/s apart; contacts {VesselContacts.LastCount}, hardest {VesselContacts.LastImpact:0.00} m/s; near {VesselContacts.Near(nv)}; ring {nb.Ring.Count:#,0}, ship {nv.Count:#,0} blocks; {LandingAutopilot.State}"); } if (Environment.GetEnvironmentVariable("CP_LAND_TANKS") != null && LandingAutopilot.V is { } lv && Math.Floor(tt / 60) != Math.Floor((tt - dt) / 60)) Console.WriteLine($"LANDSAVED {tt:0} s tanks: mass {lv.Mass / 1000:0.0} t, liquid {lv.LumpMass / 1000:0.0} t, {LaunchAutopilot.DvLeft(lv):0} m/s; " + string.Join(", ", lv.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => { var r = TankPortBehavior.Tank(lv.At(q.x, q.y, q.z)); return $"port {q.y}: {(r == null ? "no room" : $"{TankPortBehavior.Kg(r) / 1000:0.0} t, {r.CellCount} cells{(r.Leaking ? " LEAKING" : "")}")}"; })));
            for (; logged < LandingAutopilot.Log.Count; logged++) Console.WriteLine($"LANDSAVED {LandingAutopilot.Log[logged]}");
        }
        for (; logged < LandingAutopilot.Log.Count; logged++) Console.WriteLine($"LANDSAVED {LandingAutopilot.Log[logged]}");
        bool ok = LandingAutopilot.Phase == LandingAutopilot.Landed;
        Console.WriteLine($"LANDSAVED {(ok ? "LANDED" : "NOT LANDED: " + LandingAutopilot.State)} after {tt:0} s");
        return ok ? 0 : 1;
    }

    static int RunLanding(string save, double secs)
    {
        string folder = save == null ? null : WorldSave.FolderFor(save);
        if (folder != null && Directory.Exists(folder)) { Console.WriteLine($"DEMOLANDING a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 300 && !site; t++) site = LaunchSite(M.Rot(up0, side, t * .002));
        if (!site) { Console.WriteLine("LANDTEST no dry flat place"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        for (int x = -24; x <= 24; x++) for (int z = -20; z <= 28; z++) { Cell(x, -1, z, Id("stone_bricks")); for (int y = 0; y <= 140; y++) Cell(x, y, z, 0); }
        for (int x = -7; x <= 7; x++) for (int z = -7; z <= 7; z++) Cell(x, 0, z, Id("launch_pad"));
        for (int y = 0; y <= 130; y++) for (int x = 10; x <= 12; x++) for (int z = -1; z <= 1; z++) if (x != 11 || z != 0 || y % 10 == 0) Cell(x, y, z, Id("tank_wall"));
        var pc = At(0, 0, 0); V3 padUp = M.Nrm(pc.Center); LandingAutopilot.SetPad(pc.Center + padUp * .5);
        // the ship in the station's orbit, behind the pad
        V3 nrm = M.Nrm(M.Cross(padUp, Math.Abs(padUp.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double r2 = R + h, behind = EnvNum("CP_LAND_BEHIND", save != null ? 200 : 220) * Math.PI / 180;
        V3 at = M.Rot(padUp, nrm, -behind), fwd = M.Nrm(M.Cross(nrm, at));
        double prop = EnvNum("CP_LAND_PROP", save != null ? 200 : 120) * 1000, cargo = EnvNum("CP_LAND_CARGO", 0) * 1000;
        V3 ey = fwd, ex = M.Nrm(at), ez = M.Cross(ex, ey);
        var probe = BuildStarship(at * r2, ex, ey, ez, 1000, prop, 0, out string rep); if (probe == null) { Console.WriteLine("LANDTEST " + rep); return 1; }
        double m0 = probe.Mass; Vessels.Clear(); GasRooms.Reset();
        var ss = BuildStarship(at * r2, ex, ey, ez, 1000, prop, cargo > 0 ? m0 + 80 + cargo : 0, out rep); if (ss == null) { Console.WriteLine("LANDTEST " + rep); return 1; }
        ss.Asleep = false; ss.Vel = fwd * Math.Sqrt(PlanetBody.Mu / ss.ToWorld(ss.CoM).Len);
        Console.WriteLine("LANDTEST built: " + rep);
        Console.WriteLine("LANDTEST " + VesselSplit.Stage(ss)); Console.WriteLine("LANDTEST " + VesselSplit.Stage(ss)); ss.Throttle = 0;
        var ship = Vessels.All.FirstOrDefault(o => VesselPhysics.Get(o).Pod != null);
        foreach (var o in Vessels.All.Where(o => o != ship).ToList()) Vessels.Remove(o); // (the booster: gone)
        if (ship == null) { Console.WriteLine("LANDTEST no ship after staging"); return 1; }
        var (px, py, pz) = StarshipPod; P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = ship.ToWorld(px + .5, py + .1, pz + 1.5);
        C.f = ship.Ex; C.u = ship.Ey; C.orbit = false; Camera.CamUpdate(0); Pilot.Sit(ship, px, py, pz);
        Console.WriteLine($"LANDTEST the ship: {ship.Count} blocks, {Mass.Text(ship.Mass)}, {LaunchAutopilot.DvLeft(ship):0} m/s; drag area tail first {VesselPhysics.Get(ship).CdA[3]:0} m2, nose first {VesselPhysics.Get(ship).CdA[2]:0} m2; " +
                          $"{(ship.ToWorld(ship.CoM).Len - R) / 1000:0.0} km up, {behind * 180 / Math.PI:0} deg before the pad; thrust {LaunchAutopilot.MaxThrust(ship) / 1e3:0} kN here");
        if (folder != null) { WorldSave.SaveTo(folder, save); Console.WriteLine($"DEMOLANDING saved '{save}' in {folder}"); if (secs <= 0) return 0; }
        LandingAutopilot.DeorbitDv = EnvNum("CP_LAND_DV", LandingAutopilot.DeorbitDv); LandingAutopilot.Overshoot = EnvNum("CP_LAND_OVER", LandingAutopilot.Overshoot);
        if (!LandingAutopilot.Start(ship, out string why)) { Console.WriteLine("LANDTEST P: " + why); return 1; }
        int logged = 0; double tt = 0, log = 0; if (secs <= 0) secs = 8000;
        while (tt < secs && LandingAutopilot.V != null)
        {
            double dt = Math.Min(60, LandingAutopilot.MaxDt); VesselPhysics.Tick(dt); tt += dt;
            for (; logged < LandingAutopilot.Log.Count; logged++) Console.WriteLine($"LANDTEST {LandingAutopilot.Log[logged]}");
            if (tt >= log && LandingAutopilot.V != null)
            {
                log += LandingAutopilot.Phase >= LandingAutopilot.Descent ? 2 : 60; var v = ship; V3 c = v.ToWorld(v.CoM);
                double tilt = Math.Acos(Math.Clamp(M.Dot(v.Ey, -M.Nrm(v.Vel)), -1, 1)) * 180 / Math.PI;
                Console.WriteLine($"LANDTEST {tt,7:0.0} s  {LandingAutopilot.State}  thr {v.Throttle:0.00} off-retro {tilt:0} deg spin {v.AngVel.Len:0.000} drag {VesselPhysics.Last.Drag / 1e3:0} kN");
            }
        }
        for (; logged < LandingAutopilot.Log.Count; logged++) Console.WriteLine($"LANDTEST {LandingAutopilot.Log[logged]}");
        bool ok = LandingAutopilot.Phase == LandingAutopilot.Landed;
        if (ok) // after: does it settle (asleep) or rock on its base?
            for (int i = 1; i <= 60; i++) { VesselPhysics.Tick(.5); if (i % 6 == 0) Console.WriteLine($"LANDTEST after {i * .5:0} s: asleep {ship.Asleep}, yaw {M.Dot(ship.AngVel, padUp):0.0000} rock {(ship.AngVel - padUp * M.Dot(ship.AngVel, padUp)).Len:0.0000} sas {ship.Sas} thr {ship.Throttle} ctl {ship.Pitch:0.00} {ship.Yaw:0.00} {ship.Roll:0.00} rcs {ship.RcsTurn.Len:0.00} trans {ship.Trans.Len:0.00} contacts {VesselPhysics.Last.Contacts} vel up {M.Dot(ship.Vel, padUp):0.000} side {(ship.Vel - padUp * M.Dot(ship.Vel, padUp)).Len:0.000}, tilt {Math.Acos(Math.Clamp(M.Dot(ship.Ey, padUp), -1, 1)) * 180 / Math.PI:0.00} deg, speed {ship.Vel.Len:0.000}"); }
        V3 bot = ship.ToWorld(new V3(ship.CoM.X, ship.SMinY, ship.CoM.Z)), rel = bot - LandingAutopilot.PadTop;
        Console.WriteLine($"LANDTEST {(ok ? "LANDED" : "NOT LANDED: " + LandingAutopilot.State)} after {tt:0} s; {M.Dot(rel, padUp):0.0} m over the pad, {(rel - padUp * M.Dot(rel, padUp)).Len:0.0} m from its middle; " +
                          $"tilt {Math.Acos(Math.Clamp(M.Dot(ship.Ey, padUp), -1, 1)) * 180 / Math.PI:0.0} deg; {LaunchAutopilot.DvLeft(ship):0} m/s left, {Mass.Text(ship.Mass)}");
        return ok ? 0 : 1;
    }
}
