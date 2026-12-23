namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>--demotanks NAME: a showcase of the big-rocket parts (VESSELS.md section 19) in orbit: a methane-oxygen tanker (a tank-wall
    /// box split by a bulkhead, a Tank Port to each tank, filled; pipes down its side to a Methane Engine), a row of the engines and tank
    /// blocks to compare on a deck beside it, and a Ring Frame (its spin engines on, its screen to look at). The player floats in front.</summary>
    public static int RunTanks(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOTANKS a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear(); GasRooms.Reset();
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var v = new Vessel { Name = "Tank Showcase", Asleep = false, Sas = true };
        v.Ey = up; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = up * (R + h);
        void Put(int x, int y, int z, string n, string facing = null, double prop = -1)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            if (prop >= 0) v.Entity(x, y, z).SetNum("prop", prop);
        }
        // the tanker: methane below the bulkhead (y 8), oxygen above; its ports on the side facing the deck, pipes down to the engine
        for (int x = -2; x <= 2; x++) for (int y = 1; y <= 12; y++) for (int z = -2; z <= 2; z++)
                    if (Math.Abs(x) == 2 || Math.Abs(z) == 2 || y == 1 || y == 12 || y == 8) Put(x, y, z, "tank_wall");
        Put(2, 4, 0, "tank_port", null, 2); Put(2, 10, 0, "tank_port", null, 1);
        Put(0, 0, 0, "methane_engine", "down");
        for (int y = 0; y <= 10; y++) Put(3, y, 0, "liquid_pipe"); Put(2, 0, 0, "liquid_pipe"); Put(1, 0, 0, "liquid_pipe");
        // the deck beside it with the parts to compare, left to right
        for (int x = 4; x <= 21; x++) for (int z = -2; z <= 2; z++) Put(x, 0, z, "aluminium_plate", "up");
        string[] row = { "liquid_hydrogen_tank", "liquid_oxygen_tank", "liquid_methane_tank", "tank_port", "rcs_thruster", "rocket_engine", "vacuum_engine", "methane_engine", "slip_ring" };
        for (int i = 0; i < row.Length; i++) Put(6 + 2 * i, 1, 0, row[i], row[i].Contains("engine") ? "down" : null);
        for (int y = 1; y <= 3; y++) Put(5, y, 2, "ladder", "south");
        Put(4, 1, -2, "ring_frame", "south");
        Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, v.Ex)) * Math.Sqrt(gm / v.ToWorld(v.CoM).Len)); v.AngVel = Turning.W * -1;
        var fe = v.Entity(4, 1, -2); fe.SetNum("bearing", 1); fe.SetNum("rcs", 2);
        foreach (var (x, y) in new[] { (2, 4), (2, 10) }) { GasRooms.Form(v.At(x, y, 0)); BEH[Id("tank_port")].UiSet(v.Entity(x, y, 0), "fill", 1); }
        // floating in front of it all
        V3 eye = v.ToWorld(9, 6, -16), look = M.Nrm(v.ToWorld(8, 4, 0) - eye), hu = v.DirToWorld(new V3(0, 1, 0));
        P.on = true; P.fly = false; P.space = false; P.p = eye - hu * PlayerPhysics.EYE;
        C.f = look; C.u = M.Nrm(hu - look * M.Dot(hu, look)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Riding.Board(v, Vessels.PointVel(v, P.p));
        Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        var rM = TankPortBehavior.Tank(v.At(2, 4, 0)); var rO = TankPortBehavior.Tank(v.At(2, 10, 0));
        Console.WriteLine($"DEMOTANKS methane {rM?.Free:0} m3 {Mass.Text(TankPortBehavior.Kg(rM))}, oxygen {rO?.Free:0} m3 {Mass.Text(TankPortBehavior.Kg(rO))}; {v.Count} blocks; saved '{name}' in {folder}");
        return 0;
    }
}
