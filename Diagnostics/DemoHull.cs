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
            Vessels.Add(v); v.Vel = Turning.Against(v.ToWorld(v.CoM), M.Nrm(M.Cross(up, along)) * Math.Sqrt(gm / (R + h))); v.AngVel = Turning.W * -1;
            GasRooms.Form(v.At(-1, -1, 0)); BEH[port].UiSet(v.Entity(-1, -1, 0), "fill", 1);
            made.Add((v, r)); return v;
        }
        V3 o = up * (R + h);
        var big = Stage("Hull 9 m", 4.5, 20, o, new[] { (-1, -1), (0, -1), (-1, 0), (0, 0), (-3, -1), (-3, 0), (2, -1), (2, 0), (-1, -3), (0, -3), (-1, 2), (0, 2) });
        var small = Stage("Hull 3.7 m", 1.85, 12, o + along * 12 + up * 2, new[] { (-1, -1), (0, -1), (-1, 0), (0, 0) });
        // floating in front of them
        V3 eye = big.ToWorld(6, 9, -22), look = M.Nrm(big.ToWorld(6, 9, 0) - eye), hu = up;
        P.on = true; P.fly = false; P.space = false; P.p = eye - hu * PlayerPhysics.EYE;
        C.f = look; C.u = M.Nrm(hu - look * M.Dot(hu, look)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; Riding.Board(big, Vessels.PointVel(big, P.p));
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

public static partial class DemoWorld
{
    /// <summary>--demohullframe NAME: on the ground, a 9 m rocket stage built by its Hull Frame (VESSELS.md section 19, steps 4 and 5)
    /// standing on a launch pad: 22 m of hull and an 18 m nose; liquid oxygen up to a bulkhead at 12 m, methane up to one at 22 m (both
    /// full), the crew space up in the nose with decks at 26 and 30 m and a ladder up through them, the command pod on the lower deck;
    /// 8 Methane Engines on pipes round the frame. Beside it a second pad with a Hull Frame not built yet (a 5 m hull 14 m long with a
    /// 10 m nose, a bulkhead marked), its pod and 4 engines: BUILD on its screen. The player stands on the apron in front.</summary>
    public static int RunHullFrame(string name)
    {
        string folder = WorldSave.FolderFor(name);
        if (Directory.Exists(folder)) { Console.WriteLine($"DEMOHULLFRAME a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, Math.Abs(up0.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
        bool site = false; for (int t = 0; t < 300 && !site; t++) site = LaunchSite(M.Rot(up0, side, t * .002));
        if (!site) { Console.WriteLine("DEMOHULLFRAME no dry flat place"); return 1; }
        Vessels.Clear(); GasRooms.Reset();
        int stone = Id("stone"), bricks = Id("stone_bricks"), gravel = Id("gravel"), pad = Id("launch_pad");
        for (int x = -24; x <= 24; x++) for (int z = -20; z <= 28; z++)
            {
                for (int y = -8; y <= -2; y++) { int b = Blk(bi, f, x0 + x, y0 + y, z0 + z); if (b == 0 || b == Water || LIQ[b]) Cell(x, y, z, stone); }
                Cell(x, -1, z, Math.Abs(x) <= 20 && Math.Abs(z) <= 16 ? bricks : gravel);
                for (int y = 0; y <= 44; y++) Cell(x, y, z, 0);
            }
        for (int x = -6; x <= 6; x++) for (int z = -6; z <= 6; z++) Cell(x, 0, z, pad);
        for (int x = 11; x <= 17; x++) for (int z = -3; z <= 3; z++) Cell(x, 0, z, pad);

        Vessel OnPad(string nm, int px)
        {
            var b = At(px, 1, 0); var v = new Vessel { Name = nm, Sas = true, Asleep = true };
            var (ax, upg, az) = b.Axes();
            V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
            v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = b.Center - (ex + ey + ez) * .5; return v;
        }
        void Pv(Vessel v, int x, int y, int z, string n, string facing = null)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing"); int i = ff == null || facing == null ? -1 : Array.IndexOf(ff.Values, facing);
            v.Set(x, y, z, id, i < 0 ? 0 : (int)ff.With(0, i), d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
        }
        var beh = (HullFrameBehavior)BEH[Id("hull_frame")];
        BlockEntity Frame(Vessel v, double dia, int len, int nose, (int lv, int mk)[] marks)
        {
            Pv(v, 0, 0, 0, "hull_frame"); var e = v.Entity(0, 0, 0); e.SetNum("diameter", dia); e.SetNum("length", len); e.SetNum("nose", nose);
            foreach (var (lv, mk) in marks) { e.SetNum("level", lv); beh.UiSet(e, "mark", mk); }
            return e;
        }
        // the big one: pipes out of the frame, engines on them; the pod on the lower deck (the frame leaves its cell as it is)
        var big = OnPad("Hull Stage 9 m", 0);
        foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Pv(big, x, 0, z, "liquid_pipe");
        foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1), (2, 0), (-2, 0), (0, 2), (0, -2) }) Pv(big, x, 0, z, "methane_engine", "down");
        Pv(big, 2, 27, 0, "command_pod");
        var fe = Frame(big, 9, 22, 3, new[] { (12, 2), (22, 2), (26, 1), (30, 1) });
        Vessels.Add(big);
        beh.UiSet(fe, "build", 1); for (int i = 0; i < 200 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1);
        var tp = BEH[Id("tank_port")]; var tanks = new List<GasRoom>();
        foreach (int y in new[] { 1, 13 }) { var r = GasRooms.Form(big.At(0, y, 0)); tanks.Add(r); tp.UiSet(big.Entity(0, y, 0), "fill", 1); }
        VesselPhysics.Burn(big, VesselPhysics.Get(big), big.ToWorld(big.CoM), 0, 0); big.Asleep = true; big.Vel = new V3(); big.AngVel = new V3();
        // the one to build: a 5 m hull 14 m long, a bulkhead marked at 8 m
        var small = OnPad("Hull Stage 5 m", 14);
        foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Pv(small, x, 0, z, "methane_engine", "down");
        Pv(small, 2, 0, 0, "command_pod");
        var se = Frame(small, 5, 14, 2, new[] { (8, 2) }); Vessels.Add(small);
        // the player on the apron in front, looking up at them
        V3 feet = At(5, 0, -19).Center, upv = M.Nrm(feet); feet -= upv * .5;
        P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = feet; var look = At(6, 16, 0).Center;
        C.x = feet.X + upv.X * 1.6; C.y = feet.Y + upv.Y * 1.6; C.z = feet.Z + upv.Z * 1.6; C.f = M.Nrm(look - new V3(C.x, C.y, C.z)); C.u = upv;
        Camera.CamUpdate(0); WorldSave.SaveTo(folder, name);
        var pl = HullFrameBehavior.PlanOf(fe); double thrust = 8 * DEFS[Id("methane_engine")].Vessel.Engine.Thrust(1.01325);
        Console.WriteLine($"DEMOHULLFRAME {big.Name}: {big.Count} blocks, {Mass.Text(big.Mass)} ({string.Join(" + ", tanks.Select(r => $"{r?.Free:0} m3 {Mass.Text(TankPortBehavior.Kg(r))}{(r?.Leaking == true ? " LEAKING" : "")}"))}), {beh.UiText(fe, "tanks")}; thrust to weight {thrust / (big.Mass * 9.81):0.00}");
        Console.WriteLine($"DEMOHULLFRAME saved '{name}' in {folder}");
        // then (not saved) the small one is built where it stands and both settle on their pads for 20 s
        V3 b0 = big.Ey, s0 = small.Ey; P.on = false;
        beh.UiSet(se, "build", 1); for (int i = 0; i < 100 && se.Num("build") > .5; i++) beh.OnTick(se, .1);
        for (int i = 0; i < 90; i++) { VesselPhysics.Tick(1); if (i % 15 == 14) Console.WriteLine($"DEMOHULLFRAME t {i + 1} s: 5 m tilt {Math.Acos(Math.Clamp(M.Dot(small.Ey, s0), -1, 1)) * 180 / Math.PI:0.000} deg, {small.Vel.Len:0.000} m/s, {(small.Asleep ? "asleep" : "awake")}"); }
        double Tilt(Vessel v, V3 was) => Math.Acos(Math.Clamp(M.Dot(v.Ey, was), -1, 1)) * 180 / Math.PI;
        // aboard the big one, woken (a block broken): what is felt, and the player standing on its lower deck for 10 s
        {
            big.Asleep = false; big.SleepT = 0; V3 feetL = new(2.5, 27 + .07, -1.5);
            P.on = true; P.fly = false; P.space = false; P.ride = null; P.p = big.ToWorld(feetL); C.f = big.Ex; C.u = big.Ey; Camera.CamUpdate(0);
            Riding.Board(big, Vessels.PointVel(big, P.p));
            for (int i = 0; i < 200; i++)
            {
                VesselPhysics.Tick(.05); Camera.CamUpdate(.05); Riding.Tick(.05, 0, 0, false, false, false);
                if (i % 20 == 19 && i < 60) { V3 f = VesselPhysics.FeltAt(big, big.ToWorld(feetL)); Console.WriteLine($"DEMOHULLFRAME aboard t {(i + 1) * .05:0.0} s: felt {f.Len:0.00} m/s2 ({M.Dot(f, -big.Ey) / Math.Max(1e-9, f.Len):0.000} down), rocket {(big.Asleep ? "asleep" : "awake")} v {big.Vel.Len:0.0000} w {big.AngVel.Len:0.00000}; player at {P.lp.X:0.00},{P.lp.Y:0.00},{P.lp.Z:0.00} ride {(P.ride == big)} floating {Riding.Floating} ground {Riding.Ground}"); }
            }
        }
        // walking into the hull's side, every way round, on the lower deck in the nose and in the methane tank's floor: never through it
        foreach (var (fy, label) in new[] { (27.07, "nose deck"), (13.07, "methane tank") })
        {
            double worst = 0; int lost = 0;
            for (int a = 0; a < 16; a++)
            {
                double ang = a * Math.PI / 8; V3 dir = big.DirToWorld(new V3(Math.Cos(ang), 0, Math.Sin(ang)));
                big.Asleep = false; big.SleepT = 0; // (woken: a block just broken)
                P.ride = null; P.p = big.ToWorld(.5 + Math.Cos(ang) * 1.5, fy, .5 + Math.Sin(ang) * 1.5); C.f = dir; C.u = big.Ey; Camera.CamUpdate(0); Riding.Board(big, Vessels.PointVel(big, P.p));
                for (int i = 0; i < 100; i++) { VesselPhysics.Tick(.05); Camera.CamUpdate(.05); Riding.Tick(.05, 1, 0, false, false, false); }
                double rr = Math.Sqrt(Math.Pow(P.lp.X - .5, 2) + Math.Pow(P.lp.Z - .5, 2)); worst = Math.Max(worst, rr);
                if (P.ride != big || rr > big.Ring.RinAt(P.lp.Y - 1) || P.lp.Y < fy - 1) lost++;
            }
            Console.WriteLine($"DEMOHULLFRAME walking into the side on the {label}: 16 ways, farthest out {worst:0.00} m (the skin's inner face {big.Ring.RinAt(fy - 1):0.00}), {lost} through it or fallen");
        }
        Console.WriteLine($"DEMOHULLFRAME built on its pad: {small.Count} blocks, {Mass.Text(small.Mass)}; after 90 s the 9 m one is tilted {Tilt(big, b0):0.000} deg moving {big.Vel.Len:0.000} m/s, the 5 m one {Tilt(small, s0):0.000} deg {small.Vel.Len:0.000} m/s ({(small.Asleep ? "asleep" : "awake")})");
        return 0;
    }
}
