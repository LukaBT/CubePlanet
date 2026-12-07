namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>--demohull NAME: the thin hull skin (VESSELS.md section 19, step 3) in orbit: a 9 m stage (a 20 m tank of liquid methane
    /// inside its skin, capped at both ends, a Tank Port in the bottom cap, 12 Methane Engines under it, a strip of windows) and a 3.7 m
    /// one beside it (the same, 12 m, 4 engines). The caps are stepped disks of tank walls until the Hull Frame's round bulkheads (step
    /// 4). The player floats in front.</summary>
    public static int RunHull(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOHULL a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        double gm = PlanetBody.Gravity(R + h) * (R + h) * (R + h);
        Vessels.Clear(); GasRooms.Reset();
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int port = Id("tank_port");
        var made = new List<(Vessel v, double r)>();
        Vessel Stage(string nm, double r, int len, V3 at, (int x, int z)[] engines)
        {
            var v = new Vessel { Name = nm, Asleep = false, Sas = true };
            v.Ey = up; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = at;
            var hb = v.Ring = RingBand.HullSkin(r, len, 0, 0, 0);
            for (int i = 0; i < hb.N; i++) for (int k = 0; k < len; k++) v.Set(Vessel.RX + i, 0, k, Id(i == hb.N * 3 / 4 && k >= len - 6 && k < len - 1 ? "hull_window" : "hull_skin"));
            // the caps: every cell whose middle is inside the skin, just past each end
            int n = (int)Math.Ceiling(r) + 1;
            for (int x = -n; x < n; x++) for (int z = -n; z < n; z++)
                    if (hb.Inside(new V3(x + .5, 0, z + .5))) { v.Set(x, -1, z, Id("tank_wall")); v.Set(x, len, z, Id("tank_wall")); }
            var d = DEFS[Id("methane_engine")]; var ff = d.State.Find("facing"); int down = (int)ff.With(0, Array.IndexOf(ff.Values, "down"));
            foreach (var (x, z) in engines) v.Set(x, -2, z, Id("methane_engine"), down);
            v.Set(-1, -1, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); v.Entity(-1, -1, 0).SetNum("prop", 2);
            Vessels.Add(v); v.Vel = M.Nrm(M.Cross(up, along)) * Math.Sqrt(gm / (R + h));
            GasRooms.Form(v.At(-1, -1, 0)); BEH[port].UiSet(v.Entity(-1, -1, 0), "fill", 1);
            made.Add((v, r)); return v;
        }
        V3 o = up * (R + h);
        var big = Stage("Hull 9 m", 4.5, 20, o, new[] { (-1, -1), (0, -1), (-1, 0), (0, 0), (-3, -1), (-3, 0), (2, -1), (2, 0), (-1, -3), (0, -3), (-1, 2), (0, 2) });
        var small = Stage("Hull 3.7 m", 1.85, 12, o + along * 12 + up * 2, new[] { (-1, -1), (0, -1), (-1, 0), (0, 0) });
        // floating in front of them
        V3 eye = big.ToWorld(6, 9, -22), look = M.Nrm(big.ToWorld(6, 9, 0) - eye), hu = up;
        P.on = true; P.fly = false; P.space = false; P.p = eye - hu * PlayerPhysics.EYE;
        C.f = look; C.u = M.Nrm(hu - look * M.Dot(hu, look)); C.orbit = false; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Riding.Board(big, Vessels.PointVel(big, P.p));
        Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        foreach (var (v, r) in made)
        {
            var t = TankPortBehavior.Tank(v.At(-1, -1, 0));
            Console.WriteLine($"DEMOHULL {v.Name}: {v.Ring.N} panels round x {v.Ring.W}, skin {Mass.Text(v.Ring.N * v.Ring.W * DEFS[Id("hull_skin")].Mass)}, tank {t?.Free:0} m3 {Mass.Text(TankPortBehavior.Kg(t))}{(t?.Leaking == true ? " LEAKING" : "")}, {Mass.Text(v.Mass)} in all");
        }
        Console.WriteLine($"DEMOHULL saved '{name}' in {folder}");
        return 0;
    }
}
