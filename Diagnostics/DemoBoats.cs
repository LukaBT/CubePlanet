namespace CubePlanet;

/// <summary>
/// --demoboats NAME: a motorboat on the sea (VESSELS.md section 48), built from blocks under the same rules as any vessel: a planks hull
/// 3 m wide, eight batteries, three propellers under its stern with a rudder in each one's wash; the player at its helm.
/// Shift / Ctrl the throttle (past zero: astern), A / D steer.
/// </summary>
public static partial class DemoWorld
{
    public static int RunBoatsWorld(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOBOATS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 4000 && !site; t++) site = SeaSite(M.Rot(up0, M.Rot(side, up0, t * .7), t * .0005));
        if (!site) { Console.WriteLine("DEMOBOATS no open sea near land"); return 1; }
        Vessels.Clear(); GasRooms.Reset(); P.on = false;
        int planks = Id("oak_planks"), prop = Id("propeller"), rudder = Id("rudder"), fin = Id("fin"), battery = Id("battery"), helm = Id("helm");
        var (ax, upg, az) = At(0, 0, 0).Axes();
        V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
        Vessel New(string nm, int x, int y, int z) { var v = new Vessel { Name = nm, Asleep = false, Sas = true }; v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = At(x, y, z).Center - (ex + ey + ez) * .5; return v; }
        int Facing(int id, string f) { var ff = DEFS[id].State.Find("facing"); int i = Array.IndexOf(ff.Values, f); return i < 0 ? 0 : (int)ff.With(0, i); }
        void Put(Vessel v, int x, int y, int z, int id, string facing = null) { v.Set(x, y, z, id, facing == null ? 0 : Facing(id, facing), DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); }
        void Charge(Vessel v) { foreach (var (x, y, z, id, _) in v.Cells().ToList()) if (id == battery) v.Entity(x, y, z)?.SetNum("energy", BatteryBehavior.Capacity); }
        // ---- the motorboat: 3 x 3 x 16 (its bow at z 0, along -z), sealed under its deck; three propellers under its stern (they touch each
        //      other and the batteries: one network), a rudder in each one's wash, a keel
        var mb = New("Motorboat", -10, -1, -10);
        for (int z = 0; z < 16; z++) for (int x = 0; x < 3; x++) for (int y = 0; y < 3; y++)
                {
                    if (z == 0 && x != 1) continue; // the bow narrows
                    bool wall = x == 0 || x == 2 || y == 0 || y == 2 || z <= 1 || z == 15;
                    if (wall) mb.Set(x, y, z, planks);
                }
        Put(mb, 1, 0, 15, battery); Put(mb, 1, 1, 15, battery); for (int z = 9; z <= 14; z++) Put(mb, 1, 1, z, battery);
        for (int x = 0; x < 3; x++) { Put(mb, x, 0, 16, prop, "south"); Put(mb, x, 0, 17, rudder, "east"); }
        Put(mb, 1, 3, 10, helm, "north"); Charge(mb); Vessels.Add(mb);
        Console.WriteLine($"DEMOBOATS motorboat {mb.Mass / 1000:0.0} t");
        for (int s = 0; s < 30; s++) for (int k = 0; k < 10; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        foreach (var v in new[] { mb }) Console.WriteLine($"DEMOBOATS {v.Name}: {(v.Hydro is { InLiquid: true } h ? $"held {h.Held * 100:0} %, " : "")}{v.Vel.Len:0.00} m/s{(v.Asleep ? ", asleep" : "")}");
        // a short run on each (not saved: the boats are put back), to print what they do
        foreach (var v in new[] { mb })
        {
            V3 pos = v.Pos, x0v = v.Ex, y0v = v.Ey, z0v = v.Ez; v.Asleep = false; v.Throttle = 1;
            for (int k = 0; k < 400; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
            double sp = -M.Dot(v.Vel, v.Ez); var pc = VesselPhysics.Get(v).Props;
            Console.WriteLine($"DEMOBOATS {v.Name} at full throttle for 40 s: {sp:0.0} m/s ({sp * 3.6:0} km/h), {pc.Sum(p => p.Thrust) / 1000:0.0} kN");
            double heel = 0, turn = 0; v.Roll = 1;
            for (int k = 0; k < 300; k++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); V3 u = M.Nrm(v.ToWorld(v.CoM)); heel = Math.Max(heel, Math.Acos(Math.Clamp(M.Dot(v.Ey, u), -1, 1)) * 180 / Math.PI); turn = M.Dot(v.AngVel, u) * 60 / (2 * Math.PI); }
            v.Roll = 0; Console.WriteLine($"DEMOBOATS {v.Name} turning (A held 30 s): {turn:0.00} rpm, heeling {heel:0.0} degrees at most, {-M.Dot(v.Vel, v.Ez):0.0} m/s");
            v.Throttle = 0; v.Pos = pos; v.Ex = x0v; v.Ey = y0v; v.Ez = z0v; v.Vel = new V3(); v.AngVel = new V3(); Charge(v);
        }
        P.on = true; P.fly = false; P.space = false; P.ride = null; C.f = -mb.Ez; C.u = mb.Ey; C.orbit = false; Camera.CamUpdate(0);
        Pilot.Sit(mb, 1, 3, 10);
        WorldSave.SaveTo(folder, name);
        Console.WriteLine($"DEMOBOATS saved '{name}' in {folder}");
        return 0;
    }
}
