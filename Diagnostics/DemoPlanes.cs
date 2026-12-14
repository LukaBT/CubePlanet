namespace CubePlanet;

/// <summary>
/// --demoplanes NAME: a small jet (VESSELS.md section 49) flying 600 m over the sea near land, built from blocks under the same rules as
/// any vessel (SelfTest.BuildJet): a hull-skin fuselage, two jet engines either side of a methane tank, wings with ailerons, a tailplane
/// with elevators, a fin with a rudder; the player at its helm, its engines lit at 70% throttle, the SAS holding its nose 2 degrees up
/// (where its wings hold it level at that speed).
/// W / S pitch, Q / E roll, A / D yaw, Shift / Ctrl the throttle.
/// </summary>
public static partial class DemoWorld
{
    public static int RunPlanesWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOPLANES a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 4000 && !site; t++) site = SeaSite(M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005));
        if (!site) { Console.WriteLine("DEMOPLANES no open sea near land"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        var (ax, upg, az) = At(0, 0, 0).Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        var jet = SelfTest.BuildJet("Jet"); double nose = 2 * Math.PI / 180; jet.Ex = ex; jet.Ey = M.Rot(ey, ex, nose); jet.Ez = M.Rot(ez, ex, nose);
        jet.Pos = At(0, 600, 0).Center - (ex + ey + ez) * .5; jet.Vel = -ez * 110; jet.Throttle = .7; jet.Sas = true;
        Vessels.Add(jet); BlockActions.Tick(.1); VesselPhysics.Tick(.1);
        Console.WriteLine($"DEMOPLANES jet {jet.Mass / 1000:0.00} t, {jet.MaxX - jet.MinX + 1} x {jet.MaxY - jet.MinY + 1} x {jet.MaxZ - jet.MinZ + 1} m (radius {jet.BoundsRadius:0.0}), {VesselPhysics.Get(jet).Fins.Count} fins, {VesselPhysics.Get(jet).Engines.Count} jet engines");
        // a short flight (not saved: it is put back), to print what it does
        V3 pos = jet.Pos, vel = jet.Vel, x0v = jet.Ex, y0v = jet.Ey, z0v = jet.Ez;
        double Alt() => jet.ToWorld(jet.CoM).Len - R;
        double Bank() { V3 u = M.Nrm(jet.ToWorld(jet.CoM)); return Math.Atan2(M.Dot(jet.Ex, u), M.Dot(jet.Ey, u)) * -180 / Math.PI; }
        V3 Fwd() { V3 u = M.Nrm(jet.ToWorld(jet.CoM)), f = -jet.Ez; return M.Nrm(f - u * M.Dot(f, u)); }
        for (int k = 0; k < 300; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        Console.WriteLine($"DEMOPLANES at 70% throttle for 30 s, hands off: {jet.Vel.Len:0} m/s ({jet.Vel.Len * 3.6:0} km/h) at {Alt():0} m");
        // a turn: rolled gently to about 40 degrees and let go (the SAS holds the bank)
        V3 h0 = Fwd(); jet.Throttle = 1; jet.Yaw = -.4; int roll = 0; while (Math.Abs(Bank()) < 40 && roll++ < 50) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        jet.Yaw = 0; double a0 = Alt(), b = 0;
        for (int k = 0; k < 300; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); b += Math.Abs(Bank()) / 300; }
        double turned = Math.Acos(Math.Clamp(M.Dot(h0, Fwd()), -1, 1)) * 180 / Math.PI;
        Console.WriteLine($"DEMOPLANES banked {b:0} degrees on average for 30 s at full throttle: turned {turned:0} degrees ({turned / 30 * 360 / 360:0.0} deg/s), {jet.Vel.Len:0} m/s, {Alt() - a0:+0;-0} m");
        jet.Pos = pos; jet.Vel = vel; jet.Ex = x0v; jet.Ey = y0v; jet.Ez = z0v; jet.AngVel = new V3(); jet.FinHold = null; jet.Throttle = .7;
        foreach (var f in VesselPhysics.Get(jet).Fins) { f.Trim = 0; jet.Entity(f.X, f.Y, f.Z)?.SetNum("angle", 0); }
        var tank = VesselPhysics.Get(jet).Tanks[0]; jet.Entity(tank.X, tank.Y, tank.Z)?.SetNum("fill", DEFS[jet.Get(tank.X, tank.Y, tank.Z)].Vessel.Tank.Capacity);
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -jet.Ez; C.u = jet.Ey; C.orbit = false; Camera.CamUpdate(0);
        Pilot.Sit(jet, 0, 1, 2);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOPLANES saved '{name}' in {folder}");
        return 0;
    }
}
