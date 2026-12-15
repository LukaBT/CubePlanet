namespace CubePlanet;

/// <summary>
/// --demotrains NAME: trains (VESSELS.md section 52) on a planet of the game's own size: the self-test's track (two rails three blocks
/// apart, a block over the open sea, designed in true metres whatever the planet's grid is like there: a loop of two 460 m straights and
/// two half turns, each eased in and out over 46 m round arcs of about 180 m: a train goes round for ever) and its train on it, coupled: the
/// locomotive (the player at its helm), a wagon and a carriage on two bogies, all built from blocks under the same rules as any vessel
/// (SelfTest.BuildLoco, BuildWagon, BuildBogieCar).
/// Shift / Ctrl: the throttle (its four drive wheels, from its two gas turbines; past zero: astern); B: the brakes, the whole train's;
/// right click a coupler: uncouple (again: it couples once more when it meets another).
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The self-test's train on the track laid from the site's origin (its rails on the row y 1), coupled, facing along it: the
    /// locomotive at block 40, a wagon and a carriage behind it. Returns the locomotive (its helm at (1, 2, 0)).</summary>
    static Vessel PlaceTrain()
    {
        // (the grid's cells here are not 1 m, nor square: places along the track from its cells' middles)
        V3 Mid(double x) { int xi = (int)Math.Floor(x); double fx = x - xi; V3 a = (At(xi, 2, 0).Center + At(xi, 2, 1).Center) * .5, b = (At(xi + 1, 2, 0).Center + At(xi + 1, 2, 1).Center) * .5; V3 m = a * (1 - fx) + b * fx; return m - M.Nrm(m) * .5; }
        V3 u0 = M.Nrm(Mid(40)), fw = M.Nrm(Mid(41) - Mid(39)); fw = M.Nrm(fw - u0 * M.Dot(fw, u0));
        void Orient(Vessel v) { v.Ey = u0; v.Ez = -fw; v.Ex = M.Cross(v.Ey, v.Ez); }
        // the locomotive at block 40 of the track; the wagon behind it, coupler to coupler; the carriage behind that
        var loco = SelfTest.BuildLoco("Locomotive"); Orient(loco); loco.Pos = Mid(40) + u0 * .02 - loco.DirToWorld(new V3(1, 0, 3.5)); Vessels.Add(loco);
        V3 Face(Vessel v, double z) => v.ToWorld(new V3(.5, 1.5, z));
        var wag = SelfTest.BuildWagon("Wagon"); Orient(wag); wag.Pos = loco.Pos + (Face(loco, 8) - wag.DirToWorld(new V3(.5, 1.5, -1)) - loco.Pos); Vessels.Add(wag);
        var car = SelfTest.BuildBogieCar("Carriage"); Orient(car); car.Pos = wag.Pos + (Face(wag, 7) - car.DirToWorld(new V3(.5, 1.5, -1)) - wag.Pos); Vessels.Add(car);
        return loco;
    }

    public static int RunTrainsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOTRAINS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        // ---- open sea over the whole track, near where the game starts
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        if (!SelfTest.TrackSite(up0, side, 0, 6000, out bi, out f, out x0, out z0, out y0, out var cellsT)) { Console.WriteLine("DEMOTRAINS no open sea"); return 1; }
        LoadSite(cellsT.Min(c => c.x) - 4, cellsT.Max(c => c.x) + 4, -2, 34, cellsT.Min(c => c.z) - 4, cellsT.Max(c => c.z) + 4);
        int rail = GameAssets.BlockReg.Id("rail"), n = 0;
        foreach (var (x, z) in cellsT) { SetCell(bi, f, x0 + x, y0 + 1, z0 + z, rail); n++; }
        var gs = SelfTest.GridShape(At(0, 2, 0));
        Console.WriteLine($"DEMOTRAINS site: band {bi} face {f} x {x0} z {z0} y {y0}; its grid {gs.axU:0.000} m along x, {Math.Sqrt(gs.azU * gs.azU + gs.azV * gs.azV):0.000} along z, {Math.Atan2(gs.azV, gs.azU) * 180 / Math.PI:0.0} degrees between; the loop's arcs {SelfTest.TrackR:0} m");
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        var loco = PlaceTrain();
        for (int k = 0; k < 80 && !Vessels.All.All(v => v.Asleep); k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        var train = Joints.Group(loco);
        Console.WriteLine($"DEMOTRAINS track: {n} rail blocks; train: {train.Count} vessels ({Joints.All.Count(j => j.Kind == Joint.Kinds.Ball)} couplings, {Joints.All.Count(j => j.Kind == Joint.Kinds.Hinge)} pivots), {train.Sum(v => v.Mass) / 1000:0.0} t, {(Vessels.All.All(v => v.Asleep) ? "standing" : "not settled")}");
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -loco.Ez; C.u = loco.Ey; C.orbit = false; Camera.CamUpdate(0);
        Pilot.Sit(loco, 1, 2, 0);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOTRAINS saved '{name}' in {folder}");
        return 0;
    }
}
