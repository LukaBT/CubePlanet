namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 52: trains from blocks. Each vehicle 4 blocks wide (x -1 to 2: its middle line at x = 1), x to the right, y up, z back
    // (its front is -z); its rail wheels on its outer columns (x -1 and 2: rails 3 m apart), its couplers a block up at x = 0, facing out of
    // each end (every vehicle's the same way: they meet).

    /// <summary>A locomotive: a 4 x 7 floor on four rail drive wheels, two gas turbines between two methane tanks (their motors' power,
    /// through copper cables in the floor), four blocks of stone for weight on its rails (over its wheels: its weight even on them), a helm at
    /// the front, a coupler at each end.</summary>
    internal static Vessel BuildLoco(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), drive = Id("rail_drive_wheel"), turbine = Id("gas_turbine"), tank = Id("liquid_methane_tank"), cable = Id("copper_cable"), helm = Id("helm"), stone = Id("stone"), coupler = Id("coupler");
        var v = new Vessel { Name = name, Asleep = false, Sas = false };
        for (int x = -1; x <= 2; x++) for (int z = 0; z <= 6; z++) PutPart(v, x, 1, z, x == 0 && z >= 1 && z <= 5 || (z == 1 || z == 5) ? cable : skin);
        foreach (int x in new[] { -1, 2 }) foreach (int z in new[] { 1, 5 }) PutPart(v, x, 0, z, drive, "north");
        PutPart(v, 1, 2, 0, helm, "north"); PutPart(v, 0, 2, 3, turbine, "north"); PutPart(v, 1, 2, 3, turbine, "north");
        foreach (int x in new[] { -1, 2 }) { PutPart(v, x, 2, 3, tank); v.Entity(x, 2, 3)?.SetNum("fill", DEFS[tank].Vessel.Tank.Capacity); }
        foreach (int x in new[] { -1, 2 }) foreach (int z in new[] { 1, 5 }) PutPart(v, x, 2, z, stone);
        PutPart(v, 0, 1, -1, coupler, "north"); PutPart(v, 0, 1, 7, coupler, "south");
        return v;
    }
    /// <summary>A wagon: a 4 x 6 floor on four rail wheels, two blocks of stone on it, a coupler at each end.</summary>
    internal static Vessel BuildWagon(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), wheel = Id("rail_wheel"), stone = Id("stone"), coupler = Id("coupler");
        var v = new Vessel { Name = name, Asleep = false, Sas = false };
        for (int x = -1; x <= 2; x++) for (int z = 0; z <= 5; z++) PutPart(v, x, 1, z, skin);
        foreach (int x in new[] { -1, 2 }) foreach (int z in new[] { 1, 4 }) PutPart(v, x, 0, z, wheel, "north");
        PutPart(v, 0, 2, 2, stone); PutPart(v, 1, 2, 3, stone);
        PutPart(v, 0, 1, -1, coupler, "north"); PutPart(v, 0, 1, 6, coupler, "south");
        return v;
    }
    /// <summary>A carriage on two bogies: a 4 x 13 floor three blocks up (z -1 to 11) with two blocks of stone, resting on a pivot over the middle
    /// of each bogie (z 2 and 8: each bogie four rail wheels 2 m apart under a 4 x 3 frame touching nothing else), its couplers hanging under
    /// its ends.</summary>
    internal static Vessel BuildBogieCar(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), wheel = Id("rail_wheel"), stone = Id("stone"), coupler = Id("coupler"), pivot = Id("pivot");
        var v = new Vessel { Name = name, Asleep = false, Sas = false };
        for (int x = -1; x <= 2; x++) for (int z = -1; z <= 11; z++) PutPart(v, x, 3, z, skin);
        foreach (int z0 in new[] { 1, 7 })
        {
            foreach (int x in new[] { -1, 2 }) { PutPart(v, x, 0, z0, wheel, "north"); PutPart(v, x, 0, z0 + 2, wheel, "north"); }
            for (int x = -1; x <= 2; x++) for (int z = z0; z <= z0 + 2; z++) PutPart(v, x, 1, z, skin);
            PutPart(v, 0, 2, z0 + 1, pivot, "up");
        }
        PutPart(v, 0, 4, 4, stone); PutPart(v, 1, 4, 6, stone);
        PutPart(v, 0, 2, -1, skin); PutPart(v, 0, 1, -1, coupler, "north"); PutPart(v, 0, 2, 11, skin); PutPart(v, 0, 1, 11, coupler, "south");
        return v;
    }

    /// <summary>The track of the train test (and its demo): the middle line of two rails 3 m apart (cells z -1 and 2 on the straight), in a
    /// face's grid (x along, z across, a cell's middle at its number): along x from -60 to 400, a quarter circle of radius 100.5 to +z, along
    /// z to 300 (its rails in cells x 499 and 502: both straights' rails on whole cells). Yields the rails' cells.</summary>
    internal static HashSet<(int x, int z)> TrackCells(double rBend = 100.5, double straight = 400, double after = 200)
    {
        var cells = new HashSet<(int, int)>();
        (double x, double z, double hx, double hz) Mid(double s)
        {
            double arc = Math.PI / 2 * rBend;
            if (s < straight + 60) return (s - 60, .5, 1, 0);
            s -= straight + 60; if (s < arc) { double th = s / rBend; return (straight + rBend * Math.Sin(th), .5 + rBend - rBend * Math.Cos(th), Math.Cos(th), Math.Sin(th)); }
            s -= arc; return (straight + rBend, .5 + rBend + s, 0, 1);
        }
        double len = straight + 60 + Math.PI / 2 * rBend + after;
        foreach (int side in new[] { -1, 1 })
        {
            (int, int)? prev = null;
            for (double s = 0; s <= len; s += .05)
            {
                var (x, z, hx, hz) = Mid(s); double px = x - hz * side * 1.5, pz = z + hx * side * 1.5; var c = ((int)Math.Round(px), (int)Math.Round(pz));
                if (prev is { } p && p != c && Math.Abs(p.Item1 - c.Item1) == 1 && Math.Abs(p.Item2 - c.Item2) == 1)
                {   // (a step corner to corner: the cell between them nearer the line, so the rail's blocks join face to face)
                    var a = (c.Item1, p.Item2); var b = (p.Item1, c.Item2);
                    double da = Math.Pow(a.Item1 - px, 2) + Math.Pow(a.Item2 - pz, 2), db = Math.Pow(b.Item1 - px, 2) + Math.Pow(b.Item2 - pz, 2);
                    cells.Add(da < db ? a : b);
                }
                cells.Add(c); prev = c;
            }
        }
        return cells;
    }

    static void TrainTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool dbg = Environment.GetEnvironmentVariable("TRAIN_DEBUG") != null;
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            // ---- a site: open sea over the whole track, rails laid in the layer a block over it
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0;
            V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 3000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0005 + .04), g = d * (R + HMAX + 20);
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 200 || zz < 100 || xx > B.fc * 32 - 700 || zz > B.fc * 32 - 450) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true;
                for (int x = -100; x <= 560 && sea; x += 10) for (int z = -40; z <= 340 && sea; z += 10) sea = H(xx + x, zz + z) < -3;
                if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
            }
            if (bi < 0) { Check(false, "trains: an open sea for the test track"); return; }
            int rail = Id("rail"); var track = TrackCells();
            foreach (var (x, z) in track)
            {
                if (!Norm(bi, f, x0 + x, y0 + 1, z0 + z)) continue;
                long k = ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5); int ci = (NX & 31) + 32 * ((NZ & 31) + 32 * (NY & 31));
                if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = NB, face = NF, cx = NX >> 5, cy = NY >> 5, cz = NZ >> 5 }; AddChunk(c); }
                ChunkGenerator.Ensure(c); c.built = true; c.d[ci] = (ushort)rail; c.solid = c.empty = c.emp = false; c.ver++;
            }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            // (the grid's lines are not quite square to each other here, nor straight: directions and places from its cells' middles)
            V3 Mid(double x, double z) { int xi = (int)Math.Floor(x), zi = (int)Math.Floor(z); double fx = x - xi, fz = z - zi; return At(xi, 2, zi).Center * ((1 - fx) * (1 - fz)) + At(xi + 1, 2, zi).Center * (fx * (1 - fz)) + At(xi, 2, zi + 1).Center * ((1 - fx) * fz) + At(xi + 1, 2, zi + 1).Center * (fx * fz); }
            V3 Flat(V3 d, V3 u) => M.Nrm(d - u * M.Dot(d, u));
            V3 ax0 = Flat(At(1, 2, 0).Center - At(-1, 2, 0).Center, M.Nrm(At(0, 2, 0).Center)); double top = At(0, 2, 0).Center.Len - .5;
            V3 Top(double x) { V3 m = Mid(x, .5); return m - M.Nrm(m) * .5; } // (on the rails' top, on the track's middle line along x)
            Vessel Place(Vessel v, double x, V3 refL)
            {   // its front along +x, refL (local) on the track's middle line at x, on the rails' top
                V3 s = Top(x), u = M.Nrm(s); v.Ey = u; v.Ez = -Flat(Top(x + 1) - Top(x - 1), u); v.Ex = M.Cross(v.Ey, v.Ez);
                v.Pos = s + u * .02 - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v;
            }
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            (double x, double z) XZ(V3 w) { V3 u = M.Nrm(w); return BlockPos.TryAt(w.X - u.X * 3, w.Y - u.Y * 3, w.Z - u.Z * 3, out var p) && p.B == bi && p.F == f ? (p.X - x0, p.Z - z0) : (double.NaN, double.NaN); } // (its cell in the grid)
            V3 U(Vessel v) => M.Nrm(v.ToWorld(v.CoM));
            V3 Fwd(Vessel v) { V3 u = U(v), fw = -v.Ez; return M.Nrm(fw - u * M.Dot(fw, u)); }
            double Weight(Vessel v) => v.Mass * PlanetBody.Gravity(v.ToWorld(v.CoM).Len);
            VesselPhysics.Info Inf(Vessel v) => VesselPhysics.Get(v);
            IEnumerable<WheelPhysics.WheelCell> Flanged(IEnumerable<Vessel> vs) => vs.SelectMany(v => Inf(v).Wheels.Where(w => w.D.Flange > 0));
            V3 Face(Vessel v, int x, int y, int z, V3 n) => v.ToWorld(new V3(x + .5, y + .5, z + .5) + n * .5);

            // ---- a wagon set down on the rails: its four wheels take its weight, each on its rail's line; it settles and sleeps
            Vessels.Clear(); GasRooms.Reset();
            var wag = Place(BuildWagon("wagon"), 40, new V3(1, 0, 3)); double offMax = 0;
            Run(2, () => offMax = Math.Max(offMax, Flanged(new[] { wag }).Max(w => Math.Abs(w.RailOff))));
            var ww = Inf(wag).Wheels; double ld = ww.Sum(w => w.Load) / Weight(wag); bool allOn = ww.All(w => w.OnRail);
            double ts = 0; while (!wag.Asleep && ts < 10) { Run(.1); ts += .1; }
            double gauge = (At(0, 2, 2).Center - At(0, 2, -1).Center).Len; // (the grid's blocks here are not 1 m: nor are its rails 3 m apart)
            V3 wm = wag.ToWorld(new V3(1, 0, 3)); double mid = M.Dot(wm - (At(40, 2, -1).Center + At(40, 2, 2).Center) * .5, M.Cross(M.Nrm(wm), Fwd(wag)));
            Check(allOn && Math.Abs(ld - 1) < .03 && offMax < (gauge - 3) / 2 + .03 && Math.Abs(mid) < .03 && wag.Asleep,
                  $"a {wag.Mass / 1000:0.0} t wagon set down on rails {gauge:0.00} m apart (the grid's blocks here are {gauge / 3:0.00} m): its four rail wheels (3 m apart) carry {ld * 100:0.0}% of its weight, each {offMax * 100:0.0} cm off its rail's line at most, the wagon {mid * 100:0.0} cm off the track's middle; it sleeps after {ts + 2:0.0} s");

            // ---- a carriage on two bogies: its pivots cut it in three (the carriage and its bogies, joined by hinges); it stands on them and sleeps
            var car = Place(BuildBogieCar("carriage"), 25, new V3(1, 0, 5.5)); int carCells = car.Count; Run(.1);
            var hinges = Joints.All.Where(j => j.Kind == Joint.Kinds.Hinge).ToList(); var body = hinges.Count == 2 && hinges[0].B == hinges[1].B ? hinges[0].B : null;
            if (dbg)
            {
                Console.WriteLine($"  grid here: cells {(At(1, 2, 0).Center - At(0, 2, 0).Center).Len:0.000} m along x, {(At(0, 2, 1).Center - At(0, 2, 0).Center).Len:0.000} along z, {Math.Acos(M.Dot(M.Nrm(At(1, 2, 0).Center - At(0, 2, 0).Center), M.Nrm(At(0, 2, 1).Center - At(0, 2, 0).Center))) * 180 / Math.PI:0.00} degrees between");
                foreach (var j in hinges) Console.WriteLine($"  hinge {j.A.Name} ({j.A.Count}, {j.A.Mass:0} kg) - {j.B.Name} ({j.B.Count}, {j.B.Mass:0} kg)");
                for (int i = 0; i < 30; i++) { Run(.1); Console.WriteLine($"  carriage {i / 10.0:0.0}: errs {string.Join(" ", hinges.Select(j => { V3 e = j.B.ToWorld(j.Lb) - j.A.ToWorld(j.La); V3 l = new(M.Dot(e, j.A.Ex), M.Dot(e, j.A.Ey), M.Dot(e, j.A.Ez)); return $"({l.X * 100:0.0},{l.Y * 100:0.0},{l.Z * 100:0.0} axes {Math.Acos(Math.Clamp(M.Dot(j.A.DirToWorld(j.Aa), j.B.DirToWorld(j.Ab)), -1, 1)) * 180 / Math.PI:0.00})"; }))} cm, body v {(body?.Vel.Len ?? 0):0.000} asleep {body?.Asleep} felt {(body != null ? M.Dot(body.ContactAcc, U(body)) : 0):0.00}, bogies {string.Join(" ", hinges.Select(j => $"{(j.A.Asleep ? "z" : "a")} load {Inf(j.A).Wheels.Sum(w => w.Load) / 1000:0.0} kN"))}"); }
            }
            ts = 0; while (!(Vessels.All.All(v => v.Asleep)) && ts < 15) { Run(.1); ts += .1; }
            double bogLoad = hinges.Sum(j => Inf(j.A).Wheels.Sum(w => w.Load)), carW = hinges.Sum(j => Weight(j.A)) + (body != null ? Weight(body) : 0);
            Check(body != null && Vessels.All.Count == 4 && body.Count + hinges.Sum(j => j.A.Count) == carCells && Math.Abs(bogLoad / carW - 1) < .03 && Vessels.All.All(v => v.Asleep),
                  $"a carriage on two bogies: its pivots part it into the carriage ({(body?.Count ?? 0)} blocks) and two bogies ({string.Join(", ", hinges.Select(j => j.A.Count))}) joined by hinges; the bogies' wheels carry {bogLoad / carW * 100:0.0}% of its {carW / 9.81 / 1000:0.0} t; all of it asleep after {ts + .1:0.0} s");

            // ---- the locomotive backs onto the wagon: their couplers couple; the momentum is the same just after as before
            var loco = Place(BuildLoco("locomotive"), 60, new V3(1, 0, 3.5));
            V3 Back(Vessel v) => Face(v, 0, 1, 7, new V3(0, 0, 1));
            bool coupled = false; double pBefore = 0; Vessel withA = null, withB = null;
            Joints.Coupled = (a, b) => { coupled = true; withA = a; withB = b; pBefore = M.Dot(a.Vel * a.Mass + b.Vel * b.Mass, ax0); };
            double tb = 0; bool coast = false;
            while (!coupled && tb < 40)
            {   // (astern to 1.5 m/s, then rolling on with the throttle off for the last 2.5 m)
                double gap = (Back(loco) - Face(wag, 0, 1, -1, new V3(0, 0, -1))).Len; coast |= gap < 2.5;
                loco.Throttle = coast ? 0 : M.Dot(loco.Vel, ax0) > -1.5 ? -.3 : 0; Run(.1); tb += .1;
                if (dbg && Math.Abs(tb * 10 % 10) < 1e-6)
                {
                    string Sit(Vessel v, double zf, double zb) { V3 a = v.ToWorld(new V3(1, 0, zf)), b = v.ToWorld(new V3(1, 0, zb)); var (xa, _) = XZ(a); var (xb, _) = XZ(b);
                        double Lat(V3 w, double x) { int xi = (int)Math.Round(x); V3 m = (At(xi, 2, -1).Center + At(xi, 2, 2).Center) * .5; return M.Dot(w - m, M.Nrm(At(xi, 2, 2).Center - At(xi, 2, -1).Center)); }
                        return $"front {Lat(a, xa) * 100:0.0} back {Lat(b, xb) * 100:0.0} cm"; }
                    Console.WriteLine($"  backing {tb:0.0} s: {M.Dot(loco.Vel, ax0):0.00} m/s, gap {gap:0.00}; loco {Sit(loco, 0, 7)}, wagon {Sit(wag, 0, 6)}; loco wheels off {string.Join(" ", Inf(loco).Wheels.Select(w => $"{w.RailOff * 100:0}"))}, load {string.Join(" ", Inf(loco).Wheels.Select(w => $"{w.Load / 1000:0.0}"))} flange {string.Join(" ", Inf(loco).Wheels.Select(w => $"{w.FlangeForce / 1000:0.0}"))}");
                }
            }
            double vIn = M.Dot(loco.Vel, ax0);
            if (dbg) for (int i = 0; i < 6; i++)
                {
                    var cj = Joints.All.First(j => j.Kind == Joint.Kinds.Ball); V3 e = cj.B.ToWorld(cj.Lb) - cj.A.ToWorld(cj.La); V3 l = new(M.Dot(e, loco.Ex), M.Dot(e, loco.Ey), M.Dot(e, loco.Ez));
                    Console.WriteLine($"  coupling +{i * .02:0.00}: gap ({l.X * 100:0.0},{l.Y * 100:0.0},{l.Z * 100:0.0}) cm, loco {M.Dot(loco.Vel, ax0):0.000} wagon {M.Dot(wag.Vel, ax0):0.000} asleep {loco.Asleep}/{wag.Asleep} force {cj.Force / 1000:0.0} kN");
                    BlockActions.Tick(.02); VesselPhysics.Tick(.02);
                }
            Run(.4);
            double pAfter = M.Dot(loco.Vel * loco.Mass + wag.Vel * wag.Mass, ax0), vTogether = M.Dot(wag.Vel, ax0);
            if (dbg) Console.WriteLine($"  coupled: loco {M.Dot(loco.Vel, ax0):0.000} wagon {vTogether:0.000} m/s, joint {Joints.All.Where(j => j.Kind == Joint.Kinds.Ball).Select(j => j.Error * 100).FirstOrDefault():0.0} cm");
            Check(coupled && Joints.Joined(loco, wag) && Math.Abs(pAfter / pBefore - 1) < .03 && Math.Abs(M.Dot(loco.Vel, ax0) - vTogether) < .05,
                  $"the {loco.Mass / 1000:0.0} t locomotive backs onto the wagon and their couplers couple: {pBefore / 1000:0.0} t m/s before, {pAfter / 1000:0.0} 0.4 s after (both at {vTogether:0.00} m/s)");

            // ---- on to the carriage: coupled too; then braked to a stop
            coupled = false; tb = 0;
            while (!coupled && tb < 40)
            {
                loco.Throttle = M.Dot(loco.Vel, ax0) > -1.5 ? -.3 : 0; Run(.1); tb += .1;
                if (dbg && Math.Abs(tb * 10 % 10) < 1e-6) Console.WriteLine($"  pushing {tb:0.0} s: {M.Dot(loco.Vel, ax0):0.00} m/s, gap {(Face(wag, 0, 1, 6, new V3(0, 0, 1)) - Face(body, 0, 1, -1, new V3(0, 0, -1))).Len:0.00}");
            }
            loco.Throttle = 0; loco.Brake = 1; Run(4); loco.Brake = 0;
            var train = Joints.Group(loco); int cplJ = Joints.All.Count(j => j.Kind == Joint.Kinds.Ball);
            Check(coupled && train.Count == 5 && cplJ == 2 && body != null && Joints.Joined(wag, body),
                  $"pushed on, the wagon couples to the carriage: a train of {train.Count} vessels ({cplJ} couplings, 2 pivots), {train.Sum(v => v.Mass) / 1000:0.0} t");

            // ---- full throttle to 12 m/s, along 340 m of straight track and round the bend (radius 100 m): every wheel on its rail; the couplings
            //      and pivots hold; the bogies turn under the carriage as the track bends
            double errMax = 0, fMax = 0, railMax = 0, feltMin = 99, feltMax = 0, t0 = 0; V3 fw0 = Fwd(loco); int off = 0, offTicks = 0; var angles = new List<(double a, double b)>();
            double e0 = loco.Entity(0, 2, 3).Num("burned"), vMax = 0;
            while (t0 < 150)
            {
                loco.Throttle = M.Dot(loco.Vel, Fwd(loco)) < 12 ? 1 : 0; Run(.1); t0 += .1;
                foreach (var v in train) foreach (var w in Inf(v).Wheels) { if (w.Touch && !w.OnRail) off++; if (w.OnRail && Math.Abs(w.RailOff) > railMax) { railMax = Math.Abs(w.RailOff); if (dbg && railMax > .45) Console.WriteLine($"  {v.Name} wheel {w.X},{w.Z} {railMax * 100:0} cm off at {XZ(v.ToWorld(w.At))}"); } }
                if (Flanged(train).Any(w => !w.Touch))
                {
                    offTicks++;
                    if (dbg && offTicks % 10 == 1) foreach (var v in train) foreach (var w in Inf(v).Wheels.Where(w => !w.Touch)) Console.WriteLine($"  lifted: {v.Name} wheel {w.X},{w.Z} at {XZ(v.ToWorld(w.At))}; its vessel's wheels off {string.Join(" ", Inf(v).Wheels.Select(u => $"{u.X},{u.Z}:{(u.Touch ? $"{u.RailOff * 100:0}" : "-")}"))}");
                }
                foreach (var j in Joints.All) { errMax = Math.Max(errMax, j.Error); fMax = Math.Max(fMax, j.Force); }
                vMax = Math.Max(vMax, loco.Vel.Len);
                if (t0 > 20 && t0 < 25) { double felt = M.Dot(body.ContactAcc, U(body)) / PlanetBody.Gravity(body.ToWorld(body.CoM).Len); feltMin = Math.Min(feltMin, felt); feltMax = Math.Max(feltMax, felt); }
                var (bx, bz) = XZ(body.ToWorld(body.CoM)); double th = Math.Atan2(bx - 400, 101 - bz) * 180 / Math.PI;
                if (bx > 400 && th > 25 && th < 65) angles.Add((hinges[0].Angle * 180 / Math.PI, hinges[1].Angle * 180 / Math.PI));
                if (dbg && Math.Abs(t0 * 10 % 50) < 1e-6) Console.WriteLine($"  run {t0:0.0} s: {loco.Vel.Len:0.0} m/s at {XZ(loco.ToWorld(loco.CoM))}, turned {Math.Acos(Math.Clamp(M.Dot(Fwd(loco), fw0), -1, 1)) * 180 / Math.PI:0}, err {errMax * 100:0.0} cm, off {off}, rail {railMax * 100:0.0} cm, bogies {hinges[0].Angle * 180 / Math.PI:0.0} {hinges[1].Angle * 180 / Math.PI:0.0}");
                if (XZ(loco.ToWorld(loco.CoM)).z > 180) break;
            }
            // (the track's way along its last straight, against its first: the grid's lines are not square)
            V3 s2 = M.Nrm(Mid(500.5, 201) - Mid(500.5, 199)), s1 = M.Nrm(Mid(1, .5) - Mid(-1, .5)); double expect = Math.Acos(Math.Clamp(M.Dot(s1, s2), -1, 1)) * 180 / Math.PI;
            double turned = Math.Acos(Math.Clamp(M.Dot(Fwd(loco), fw0), -1, 1)) * 180 / Math.PI;
            if (dbg) Console.WriteLine($"  run: t {t0:0.0}, turned {turned:0.0}/{expect:0.0}, off {off}, lifted {offTicks}, err {errMax:0.000}, force {fMax:0}, vmax {vMax:0.00}, all {train.All(v => Vessels.All.Contains(v))}, group {Joints.Group(loco).Count}");
            double angA = angles.Count > 0 ? angles.Average(a => a.a) : 0, angB = angles.Count > 0 ? angles.Average(a => a.b) : 0, want = Math.Asin(3.0 / (100.5 * 1.16)) * 180 / Math.PI; // (the bend's radius in metres: the grid's blocks here)
            Check(t0 < 150 && Math.Abs(turned - expect) < 3 && off == 0 && offTicks == 0 && errMax < .02 && fMax < 400e3 && vMax < 13.5 && train.All(v => Vessels.All.Contains(v)) && Joints.Group(loco).Count == 5,
                  $"full throttle to 12 m/s: the train runs {t0:0} s along the straight and round the 100 m bend ({turned:0} degrees: the track {expect:0}), every wheel on its rail all the way ({railMax * 100:0} cm off a rail's middle line at most: rails three blocks apart are 3.4 to 3.6 m apart here, the wheels 3), the couplings and pivots {errMax * 1000:0.0} mm apart at most, {fMax / 1000:0.0} kN through them at most");
            Check(angles.Count > 10 && Math.Abs(Math.Abs(angA - angB) / 2 - want) < .3 && angA * angB < 0,
                  $"in the bend the carriage's bogies turn under it {angA:+0.0;-0.0} and {angB:+0.0;-0.0} degrees: {Math.Abs(angA - angB):0.0} between them (the track there: {2 * want:0.0}; the carriage itself turned {(angA + angB) / 2:+0.0;-0.0} from its middle line, pulled by its couplers half a block off it)");
            Check(feltMin > .95 && feltMax < 1.05, $"aboard the carriage (held only by its pivots) its weight is felt: {feltMin:0.00} to {feltMax:0.00} g");

            // ---- brakes through the control line: B in the locomotive brakes every vehicle's wheels; the train stops and sleeps
            loco.Throttle = 0; loco.Brake = 1; double vb = loco.Vel.Len; V3 pb = loco.ToWorld(loco.CoM); tb = 0; bool wagBrakes = false; double can = 0, canLoco = 0; int nc = 0;
            double Holds(WheelPhysics.WheelCell w) => Math.Min(w.D.Brake / w.D.Radius, w.D.Grip * w.Load) + w.D.Roll * w.Load; // (each wheel's brake, or its grip if less)
            while (loco.Vel.Len > .05 && tb < 30)
            {
                Run(.1); tb += .1; wagBrakes |= wag.Brake > 0;
                if (loco.Vel.Len > 1) { can += train.Sum(v => Inf(v).Wheels.Sum(Holds)); canLoco += Inf(loco).Wheels.Sum(Holds); nc++; }
            }
            double mTrain = train.Sum(v => v.Mass), db = (loco.ToWorld(loco.CoM) - pb).Len, decel = vb * vb / (2 * Math.Max(db, .01)), gg = PlanetBody.Gravity(loco.ToWorld(loco.CoM).Len);
            can /= Math.Max(1, nc) * mTrain; canLoco /= Math.Max(1, nc) * mTrain;
            loco.Brake = 0; ts = 0; while (!train.All(v => v.Asleep) && ts < 15) { Run(.1); ts += .1; }
            Check(wagBrakes && Math.Abs(decel / can - 1) < .1 && decel > 1.5 * canLoco && train.All(v => v.Asleep),
                  $"B in the locomotive at {vb:0.0} m/s: the wagon and carriage brake with it (the control line): it stops in {db:0} m ({decel / gg:0.00} g; all its wheels' brakes, or their grip where less, give {can / gg:0.00}; the locomotive's alone {canLoco / gg:0.00}), and the train sleeps ({ts:0.0} s)");

            // ---- uncoupled (right click on the wagon's back coupler): the locomotive and wagon go; the carriage stays
            int cp = Id("coupler"); BEH[cp].OnUse(wag.At(0, 1, 6), cp, wag.StateAt(0, 1, 6));
            V3 cb0 = body.ToWorld(body.CoM); double gap0 = (wag.ToWorld(wag.CoM) - cb0).Len; loco.Throttle = .5; Run(6); loco.Throttle = 0;
            double gap1 = (wag.ToWorld(wag.CoM) - body.ToWorld(body.CoM)).Len, carMoved = (body.ToWorld(body.CoM) - cb0).Len;
            Check(!Joints.Joined(wag, body) && Joints.Joined(loco, wag) && gap1 - gap0 > 5 && carMoved < .1 && Joints.Open(wag, 0, 1, 6),
                  $"uncoupled: the locomotive and wagon pull away {gap1 - gap0:0.0} m in 6 s; the carriage stays ({carMoved * 100:0} cm)");

            // ---- saved and loaded: the joints as they were
            int nj = Joints.All.Count; var saved = Joints.Save(); Joints.Clear(); Joints.Load(System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString()));
            Check(Joints.All.Count == nj && Joints.Joined(loco, wag) && Joints.All.Count(j => j.Kind == Joint.Kinds.Hinge && j.B == body) == 2,
                  $"saved and loaded: its {nj} joints as they were (a coupling and two pivots)");

            // ---- too fast for the bend: a wagon at 35 m/s (1.25 g across in it) comes off the rails
            Vessels.Clear(); GasRooms.Reset();
            var fast = Place(BuildWagon("fast wagon"), 250, new V3(1, 0, 3)); Run(.5); fast.Vel = ax0 * 35; double tf = 0; int offF = 0; double tilt = 0;
            while (tf < 12) { Run(.1); tf += .1; if (Flanged(new[] { fast }).Any(w => w.Touch && !w.OnRail)) offF++; tilt = Math.Max(tilt, Math.Acos(Math.Clamp(M.Dot(fast.Ey, U(fast)), -1, 1)) * 180 / Math.PI); }
            double fall = top - fast.ToWorld(fast.CoM).Len;
            Check(fall > 1 || tilt > 45 || offF > 0, $"too fast: a wagon at 35 m/s into the bend (over 1 g across) comes off the rails ({(tilt > 45 ? $"tipped {tilt:0} degrees" : offF > 0 ? "its flanges off the rails" : "")}{(fall > 1 ? $", {fall:0} m below them" : "")})");

            // ---- the player on a wagon rolling at 10 m/s (frames as the game takes them: walking, the vessels, aboard or flying freely)
            Vessels.Clear(); GasRooms.Reset();
            var rw = Place(BuildWagon("rolling wagon"), 100, new V3(1, 0, 3)); Run(1); V3 fwd = Fwd(rw); rw.Asleep = false; rw.Vel = fwd * 10;
            bool onWas = P.on, flyWas = P.fly; var cfWas = C.f; P.on = true; P.fly = false; P.space = false; P.ride = null; P.core = false; P.rail = null;
            try
            {
                V3 spot = new(-.5, 2.02, 4.5); P.p = rw.ToWorld(spot); P.vh = rw.Vel; P.vu = 0; P.gnd = false; C.f = fwd; C.u = U(rw); Camera.CamUpdate(0);
                void Frame(double dt, double fw = 0, double sd = 0, bool jump = false)
                {
                    if (P.ride == null && !P.space) PlayerPhysics.PlayerUpdate(dt, fw, sd, jump, false, false);
                    BlockActions.Tick(dt); VesselPhysics.Tick(dt);
                    if (P.ride != null) Riding.Tick(dt, fw, sd, jump, false, false); else PlayerPhysics.SpaceTick(dt, fw, sd, jump, false);
                    Camera.CamUpdate(dt);
                }
                V3 Rel() => rw.ToLocal(P.p);
                for (int i = 0; i < 60; i++) Frame(1 / 60.0);
                V3 r0 = Rel(); bool aboard = P.ride == rw; for (int i = 0; i < 60; i++) Frame(1 / 60.0); double slid = (Rel() - r0).Len;
                Check(aboard && P.ride == rw && slid < .05 && rw.Vel.Len > 9,
                      $"standing on a wagon rolling at {rw.Vel.Len:0.0} m/s the player is aboard it: carried along ({slid * 100:0.0} cm off where they stood after a second)");
                // a jump straight up: in the wagon's frame all the way (the same gravity as walking), back down on the same spot
                V3 j0 = Rel(); double peak = 0; bool stayed = true, spaced = false; int air = 0;
                Frame(1 / 60.0, jump: true);
                for (int i = 0; i < 120; i++) { Frame(1 / 60.0); stayed &= P.ride == rw; spaced |= P.space; peak = Math.Max(peak, Rel().Y - j0.Y); if (!Riding.Ground) air++; }
                double back = (Rel() - j0).Len, jh = PlayerPhysics.JumpSpeed * PlayerPhysics.JumpSpeed / (2 * PlayerPhysics.Gravity);
                Check(stayed && !spaced && Math.Abs(peak - jh) < .15 && back < .1 && Riding.Ground,
                      $"jumping on it the player stays in its frame ({air / 60.0:0.00} s in the air, {peak:0.00} m up: {jh:0.00} as on the ground) and lands back {back * 100:0.0} cm from where they jumped");
                // off its side: out of its frame near the ground, not flying freely (no free camera, no space), on at its speed, into the sea
                double vLeave = 0, vAfter = 0, tAir = 0; bool left = false, freeFlight = false, weightless = false; double tt = 0;
                Frame(1 / 60.0, sd: 1, jump: true);
                for (int i = 0; i < 300 && !(left && (P.gnd || P.wet)); i++)
                {
                    Frame(1 / 60.0, sd: 1); tt += 1 / 60.0;
                    freeFlight |= P.space; weightless |= Camera.Weightless();
                    if (!left && P.ride == null) { left = true; vLeave = M.Dot(P.vh + PlayerPhysics.UpVec(P.p) * P.vu, fwd); }
                    if (left && !P.gnd && !P.wet) { vAfter = M.Dot(P.vh, fwd); tAir += 1 / 60.0; } // (its last speed in the air)
                }
                V3 below = P.p - PlayerPhysics.UpVec(P.p) * .1; string landedOn = BN[GetAt(below.X, below.Y, below.Z)];
                Check(left && !freeFlight && !weightless && vLeave > 9 && vAfter > 8.5 && (P.gnd || P.wet),
                      $"jumping off its side the player leaves it falling as anywhere on the planet (not flying freely, the view level), going on at {vLeave:0.0} m/s along the track ({vAfter:0.0} after {tAir:0.00} s in the air), and lands {(P.wet ? "in the water" : $"on {landedOn}")} 2 m below");
            }
            finally { P.on = onWas; P.fly = flyWas; P.ride = null; P.space = false; C.f = cfWas; }
        }
        finally
        {
            Joints.Coupled = null; Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            World.InitWorldData(1200, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; // (the self-test's world back)
        }
    }
}
