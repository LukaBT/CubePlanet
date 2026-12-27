namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A small submarine (VESSELS.md section 53): a box of Pressure Hull 5 x 4 x 12 (x -2 to 2, y 0 to 3, z 0 to 11; its front -z)
    /// round a room 3 x 2 x 10, a tower of it 1 x 2 x 2 on top, eight ballast tanks on its floor at its ends, a helm, copper cables over
    /// the floor to them, its battery in its stern wall with a propeller behind it and a rudder behind that, and stone and planks inside:
    /// as many as leave it 3 to 3.75 t lighter than the water it displaces with its tanks empty (rho: the water's density): afloat, its
    /// tower out of the water; its tanks full (7.2 t), it sinks.</summary>
    internal static Vessel BuildSub(string name, double rho = 1000)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int hull = Id("pressure_hull"), tank = Id("ballast_tank"), cable = Id("copper_cable"), helm = Id("helm"), battery = Id("battery"), prop = Id("propeller"), rudder = Id("rudder"), stone = Id("stone"), planks = Id("oak_planks");
        var v = new Vessel { Name = name, Asleep = false, Sas = true };
        for (int x = -2; x <= 2; x++) for (int y = 0; y <= 3; y++) for (int z = 0; z <= 11; z++)
                    if (x == -2 || x == 2 || y == 0 || y == 3 || z == 0 || z == 11) PutPart(v, x, y, z, hull);
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { 1, 2, 9, 10 }) { PutPart(v, x, 1, z, tank); PutPart(v, x, 2, z, cable); }
        foreach (int y in new[] { 4, 5 }) foreach (int z in new[] { 5, 6 }) PutPart(v, 0, y, z, hull);
        for (int z = 1; z <= 10; z++) PutPart(v, 0, 2, z, cable);
        PutPart(v, 0, 1, 10, cable); PutPart(v, 0, 1, 2, helm, "north");
        PutPart(v, 0, 1, 11, battery); v.Entity(0, 1, 11)?.SetNum("energy", BatteryBehavior.Capacity);
        PutPart(v, 0, 1, 12, prop, "south"); PutPart(v, 0, 1, 13, rudder, "east");
        // its fixed ballast: stone on the floor, then planks over it, till it is just lighter than its water, each where it best brings its
        // centre of mass under its middle (its battery and propeller are at its stern)
        double volume = 5 * 4 * 12 + 4; V3 mid = new(.5, 2, 6);
        foreach (int y in new[] { 1, 2 })
        {
            int id = y == 1 ? stone : planks; double m = DEFS[id].Mass;
            while (rho * volume - v.Mass >= 3000 + m)
            {
                (int x, int z)? best = null; double bd = double.MaxValue;
                for (int z = 1; z <= 10; z++) for (int x = -1; x <= 1; x++)
                    {
                        if (v.Get(x, y, z) != 0) continue;
                        V3 c = (v.CoM * v.Mass + new V3(x + .5, y + .5, z + .5) * m) / (v.Mass + m); double d = Math.Abs(c.Z - mid.Z) + Math.Abs(c.X - mid.X);
                        if (d < bd) { bd = d; best = (x, z); }
                    }
                if (best is not { } b) break; PutPart(v, b.x, y, b.z, id);
            }
        }
        return v;
    }
    /// <summary>A box of a block (Hull Skin) round one cell of air (its walls n blocks thick), on n + 1 layers of stone under it to sink it.</summary>
    internal static Vessel BuildSkinBox(string name, int thick, string block = "hull_skin")
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int skin = Id(block), stone = Id("stone");
        var v = new Vessel { Name = name, Asleep = false, Sas = false }; int s = 2 * thick + 1, under = thick + 1;
        for (int x = 0; x < s; x++) for (int y = 0; y < s; y++) for (int z = 0; z < s; z++) if (!(x == thick && y == thick && z == thick)) PutPart(v, x, y + under, z, skin);
        for (int x = 0; x < s; x++) for (int y = 0; y < under; y++) for (int z = 0; z < s; z++) PutPart(v, x, y, z, stone);
        return v;
    }

    // VESSELS.md section 53: submarines, on a planet of the game's own size in its deep sea (its gravity, its water).
    static void SubTest()
    {
        bool dbg = Environment.GetEnvironmentVariable("SUB_DEBUG") != null;
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            // ---- a site: deep open sea, its bed more than 75 m down for 60 m round (this planet's seas go down to about 90 m)
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; double deepest = 0;
            V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 20000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0007 + .06), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 300 || zz < 300 || xx > B.fc * 32 - 300 || zz > B.fc * 32 - 300) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                deepest = Math.Max(deepest, -H(xx, zz));
                bool deep = true;
                for (int x = -30; x <= 30 && deep; x += 6) for (int z = -30; z <= 30 && deep; z += 6) deep = H(xx + x, zz + z) < -75; if (Columns.ColsOf(B, ff, xx >> 5, zz >> 5).ice[(xx & 31) + 32 * (zz & 31)] != 0) deep = false; // (open water: at the pole, where it begins to look, the sea is frozen)
                if (deep) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
            }
            if (bi < 0) { Check(false, $"submarines: a sea over 75 m deep (the deepest seen: {deepest:0} m)"); return; }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            V3 c0 = At(0, 0, 0).Center, up0 = M.Nrm(c0);
            if (!Buoyancy.Probe(c0, c0.Len + 20, c0.Len - 20, out double surf, out int liq)) { Check(false, "submarines: the sea's surface"); return; }
            double rho = LiquidDensity[liq], gg = PlanetBody.Gravity(surf);
            var (axg, _, _) = At(0, 0, 0).Axes(); V3 along = M.Nrm(axg - up0 * M.Dot(axg, up0));
            Vessel Place(Vessel v, V3 refL, double under)
            {   // its front (-z) along the face's x, refL (local) under m under the surface
                v.Ey = up0; v.Ez = -along; v.Ex = M.Cross(v.Ey, v.Ez);
                v.Pos = up0 * (surf - under) - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v;
            }
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            double Depth(Vessel v) => surf - v.ToWorld(v.CoM).Len;
            double Tilt(Vessel v) => Math.Acos(Math.Clamp(M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))), -1, 1)) * 180 / Math.PI;
            double Water(Vessel v) => VesselPhysics.Get(v).Ballast.Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("water") ?? 0);
            double Energy(Vessel v) => v.Entity(0, 1, 11)?.Num("energy") ?? 0;
            void Log(Vessel v, string what) { if (dbg) Console.WriteLine($"  {what}: depth {Depth(v):0.0} m, vz {M.Dot(v.Vel, M.Nrm(v.ToWorld(v.CoM))):+0.00;-0.00}, tilt {Tilt(v):0.0}, water {Water(v):0} kg, mass {v.Mass:0}, held {v.Hydro?.Held:0.000}, {Ballast.Mode(v)}"); }
            if (dbg) Console.WriteLine($"  site: sea {rho:0} kg/m3, g {gg:0.00}, its bed {-Columns.ColsOf(bands[bi], f, x0 >> 5, z0 >> 5).h[(x0 & 31) + 32 * (z0 & 31)]:0} m down");

            // ---- afloat: tanks empty, it floats with its top out of the water and settles
            Vessels.Clear(); GasRooms.Reset();
            var sub = Place(BuildSub("submarine", rho), new V3(.5, 0, 6), 3.5); int cells = sub.Count; double reserve = rho * 244 - sub.Mass;
            Run(20, () => { }); Log(sub, "afloat");
            bool afloat = !Ballast.Submerged(sub) && Math.Abs(sub.Hydro.Held - 1) < .01;
            Check(afloat && reserve > 2900 && reserve < 3800 && Tilt(sub) < 2 && Ballast.Mode(sub) == "",
                  $"a {sub.Mass / 1000:0.0} t submarine of Pressure Hull (244 m^3, {reserve:0} kg lighter than its water with its eight ballast tanks empty) floats, its tower out of the water, level ({Tilt(sub):0.0} degrees)");

            // ---- N: its tanks flood; it goes under and down; let go at 20 m, the SAS holds it there, level
            sub.Asleep = false; sub.Trans = new V3(0, -1, 0); double tf = 0;
            while (Depth(sub) < 18 && tf < 300) { Run(.1); tf += .1; if (dbg && Math.Abs(tf % 5) < .05) Log(sub, "flooding"); }
            double wDive = Water(sub); sub.Trans = new V3();
            Run(40, () => Log(sub, "settling")); double hold = Ballast.Holding(sub), dMin = 1e9, dMax = -1e9, tMax = 0;
            Run(30, () => { dMin = Math.Min(dMin, Depth(sub)); dMax = Math.Max(dMax, Depth(sub)); tMax = Math.Max(tMax, Tilt(sub)); });
            Log(sub, "held");
            Check(tf < 300 && Ballast.Submerged(sub) && dMax - dMin < 1 && Math.Abs((dMin + dMax) / 2 - hold) < 1 && tMax < 3,
                  $"N held: its tanks flood ({wDive:0} kg in {tf:0} s) and it dives; let go at {hold:0} m the SAS brings it back there and holds it 30 s ({dMin:0.0} to {dMax:0.0} m), level ({tMax:0.0} degrees at most)");

            // ---- on down to 45 m (past what Hull Skin takes) and held there; its hull holds
            sub.Trans = new V3(0, -1, 0); tf = 0; while (Depth(sub) < 44 && tf < 400) { Run(.1); tf += .1; } sub.Trans = new V3();
            Run(30); dMin = 1e9; dMax = -1e9; Run(20, () => { dMin = Math.Min(dMin, Depth(sub)); dMax = Math.Max(dMax, Depth(sub)); }); Log(sub, "deep");
            Check(Vessels.All.Contains(sub) && sub.Count == cells && dMax - dMin < 1.5 && dMin > 40,
                  $"down to {Ballast.Holding(sub):0} m ({rho * gg * Ballast.Holding(sub) / 1e5:0.0} bar outside its 1 bar room) and held there ({dMin:0.0} to {dMax:0.0} m): its Pressure Hull (60 bar) holds, all {cells} blocks");

            // ---- its propeller at that depth: it goes ahead, holding its depth
            V3 p0 = sub.ToWorld(sub.CoM); sub.Throttle = .6; dMin = 1e9; dMax = -1e9; Run(40, () => { dMin = Math.Min(dMin, Depth(sub)); dMax = Math.Max(dMax, Depth(sub)); }); sub.Throttle = 0;
            V3 moved = sub.ToWorld(sub.CoM) - p0; moved -= M.Nrm(p0) * M.Dot(moved, M.Nrm(p0)); Log(sub, "ahead");
            Check(moved.Len > 20 && dMax - dMin < 2, $"its propeller ahead at {Ballast.Holding(sub):0} m: {moved.Len:0} m in 40 s, its depth held to {dMax - dMin:0.0} m");

            // ---- H: its pumps blow the tanks against the sea's pressure, from its battery; it rises and floats again
            Run(10); double e0 = Energy(sub), w0 = Water(sub), dStart = Depth(sub); sub.Trans = new V3(0, 1, 0); tf = 0; double work = 0, wPrev = w0;
            while (Ballast.Submerged(sub) && tf < 400) { Run(.1, () => { double w = Water(sub); work += Math.Max(0, wPrev - w) / rho * rho * gg * Math.Max(0, Depth(sub)); wPrev = w; }); tf += .1; if (dbg && Math.Abs(tf % 10) < .05) Log(sub, "blowing"); }
            sub.Trans = new V3(); Run(30); Log(sub, "surfaced");
            double used = (e0 - Energy(sub)) * WaterMachines.JoulesPerE, want = work / Ballast.PumpEta;
            Check(!Ballast.Submerged(sub) && Math.Abs(sub.Hydro.Held - 1) < .02 && Water(sub) < w0 && used > .8 * want && used < 1.3 * want + 2e5,
                  $"H from {dStart:0} m: it pumps out {w0 - Water(sub):0} kg against the water's pressure and comes up in {tf:0} s, floating again; its battery gave {used / 1e6:0.00} MJ (the water's pressure times what was pumped, over the pumps' 90 %: {want / 1e6:0.00})");

            // ---- the player on its deck, moving at 5 m/s: aboard; off its side into the sea, the water holds them as anywhere (not falling
            //      through it, flying freely)
            {
                bool onWas = P.on, flyWas = P.fly; var cfWas = C.f; P.on = true; P.fly = false; P.space = false; P.ride = null; P.core = false; P.rail = null;
                try
                {
                    V3 upS = M.Nrm(sub.ToWorld(sub.CoM)), fwdS = M.Nrm(-sub.Ez - upS * M.Dot(-sub.Ez, upS));
                    sub.Asleep = false; sub.Vel = fwdS * 5; P.p = sub.ToWorld(new V3(-1.5, 4.02, 2.5)); P.vh = sub.Vel; P.vu = 0; P.gnd = false; C.f = fwdS; C.u = upS; Camera.CamUpdate(0);
                    void Frame(double dt, double sd = 0, bool jump = false)
                    {
                        if (P.ride == null && !P.space) PlayerPhysics.PlayerUpdate(dt, 0, sd, jump, false, false);
                        BlockActions.Tick(dt); VesselPhysics.Tick(dt);
                        if (P.ride != null) Riding.Tick(dt, 0, sd, jump, false, false); else PlayerPhysics.SpaceTick(dt, 0, sd, jump, false);
                        Camera.CamUpdate(dt);
                    }
                    for (int i = 0; i < 30; i++) { sub.Vel = fwdS * 5; Frame(1 / 60.0); }
                    bool aboard = P.ride == sub; double vBoard = sub.Vel.Len;
                    Frame(1 / 60.0, sd: -1, jump: true); bool left = false, space = false; double tWet = -1, sink = 0, t = 0, vIn = 0;
                    for (int i = 0; i < 360; i++)
                    {
                        Frame(1 / 60.0, sd: -1); t += 1 / 60.0; space |= P.space || Camera.Weightless();
                        if (!left && P.ride == null) left = true;
                        if (left && P.wet && tWet < 0) { tWet = t; vIn = P.vh.Len; }
                        if (tWet >= 0 && t > tWet + 1) sink = Math.Max(sink, -P.vu);
                    }
                    double vNow = P.vh.Len;
                    Check(aboard && left && !space && tWet > 0 && sink <= 5.01 && vNow < vIn,
                          $"standing on its deck moving at {vBoard:0.0} m/s the player is aboard; off its side they are not flying freely but in the sea, which holds them as anywhere (sinking at most {sink:0.0} m/s, their {vIn:0.0} m/s slowed to {vNow:0.0})");
                }
                finally { P.on = onWas; P.fly = flyWas; P.ride = null; P.space = false; C.f = cfWas; }
            }

            // ---- a tank out of the water does not flood
            Vessels.Clear(); GasRooms.Reset();
            {
                int Id(string n) => GameAssets.BlockReg.Id(n); int planks = Id("oak_planks"), tank = Id("ballast_tank");
                var raft = new Vessel { Name = "raft", Asleep = false, Sas = true };
                for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++) PutPart(raft, x, 0, z, planks);
                PutPart(raft, 1, 1, 1, tank); Place(raft, new V3(2, 0, 2), .3); raft.Trans = new V3(0, -1, 0); Run(10);
                double wr = raft.Entity(1, 1, 1).Num("water");
                Check(wr == 0, $"a ballast tank on a raft's deck, out of the water: N floods nothing ({wr:0} kg)");
            }

            // ---- crushed: a box round a room of air, sunk by stone under it: its walls give in where the water's pressure passes what they
            //      take: Hull Skin (4 bar) a block thick; window glass (3 bar) two blocks thick, twice that
            foreach (var (th, blockName, bar) in new[] { (1, "hull_skin", 4.0), (2, "window_glass", 3.0) })
            {
                Vessels.Clear(); GasRooms.Reset(); Buoyancy.LastCrush = default;
                var box = Place(BuildSkinBox($"{blockName} box {th}", th, blockName), new V3(th + .5, th + 1, th + .5), 1); int n0 = box.Count; double tc = 0, crushedAt = double.NaN;
                while (tc < 400 && Vessels.All.Count > 0) { Run(.1); tc += .1; if (Buoyancy.LastCrush.v != null && double.IsNaN(crushedAt)) { crushedAt = Buoyancy.LastCrush.depth; break; } }
                double expect = th * bar * 1e5 / (rho * gg);
                if (dbg) Console.WriteLine($"  box {th}: crushed at {crushedAt:0.0} m ({Buoyancy.LastCrush.bar:0.00} bar, {Buoyancy.LastCrush.blocks} blocks) after {tc:0} s; expected {expect:0.0}");
                Run(5); bool flooded = Vessels.All.Any(v => v.Hydro is { } hy && hy.N > 0 && Enumerable.Range(0, hy.N).All(i => !hy.Open[i] || hy.Wet[i] || hy.Fill[i] > 0));
                Check(!double.IsNaN(crushedAt) && Math.Abs(crushedAt - expect) < 1 && Buoyancy.LastCrush.blocks >= th && Vessels.All.Sum(v => v.Count) < n0,
                      $"a box of {DEFS[GameAssets.BlockReg.Id(blockName)].Name} round a room of air, its walls {th} thick, sinking: the water crushes {Buoyancy.LastCrush.blocks} of its blocks {crushedAt:0.0} m down ({Buoyancy.LastCrush.bar:0.0} bar; {th} x {bar:0} bar: {expect:0.0} m), and floods it{(flooded ? "" : " (NOT FLOODED)")}");
            }
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset(); Buoyancy.LastCrush = default;
            TestWorld(); // (the self-test's world back)
        }
    }
}
