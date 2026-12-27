namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A small helicopter (VESSELS.md section 51) built from blocks: a hull-skin floor 3 x 5, a helm at its front, a gas turbine
    /// between two methane tanks, the main rotor on top of the turbine (its mast: touching it, it is on its network) over the centre of
    /// mass, a tail boom of copper cable 7 m back to a tail rotor pushing to the right (against the main rotor's torque). Its x to the
    /// right, y up, z back (it flies along -z).</summary>
    internal static Vessel BuildHeli(string name, bool tail = true)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), rotor = Id("main_rotor"), trotor = Id("tail_rotor"), turbine = Id("gas_turbine"), tank = Id("liquid_methane_tank"), cable = Id("copper_cable"), helm = Id("helm");
        var v = new Vessel { Name = name, Asleep = false, Sas = true };
        for (int x = -1; x <= 1; x++) for (int z = 0; z <= 4; z++) PutPart(v, x, 0, z, skin);
        PutPart(v, 0, 1, 0, helm, "north");
        PutPart(v, 0, 1, 3, turbine, "north");
        foreach (int x in new[] { -1, 1 }) { PutPart(v, x, 1, 3, tank); v.Entity(x, 1, 3)?.SetNum("fill", DEFS[tank].Vessel.Tank.Capacity); }
        PutPart(v, 0, 2, 3, rotor, "down"); // (its north face down on the turbine: it pushes up)
        for (int z = 4; z <= 10; z++) PutPart(v, 0, 1, z, cable);
        if (tail) PutPart(v, 0, 1, 11, trotor, "west"); // (pushing to the right, +x)
        return v;
    }
    /// <summary>Two main rotors in tandem (a rotor at each end of a 3 x 12 floor, each over its own turbine and tank, turning opposite ways)
    /// and no tail rotor: it turns by tilting them opposite ways.</summary>
    internal static Vessel BuildTandem(string name)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), rotor = Id("main_rotor"), turbine = Id("gas_turbine"), tank = Id("liquid_methane_tank"), helm = Id("helm");
        var v = new Vessel { Name = name, Asleep = false, Sas = true };
        for (int x = -1; x <= 1; x++) for (int z = 0; z <= 11; z++) PutPart(v, x, 0, z, skin);
        PutPart(v, 0, 1, 1, helm, "north");
        foreach (int z in new[] { 0, 11 })
        {
            int zz = z == 0 ? 2 : z, tx = z == 0 ? -1 : 1; // (its tanks on opposite sides: it balances)
            PutPart(v, 0, 1, zz, turbine, "north"); PutPart(v, tx, 1, zz, tank);
            v.Entity(tx, 1, zz)?.SetNum("fill", DEFS[tank].Vessel.Tank.Capacity);
            PutPart(v, 0, 2, z == 0 ? 2 : z, rotor, "down");
        }
        v.Entity(0, 2, 11)?.SetNum("cw", 1); // (the back one turning the other way: their torques cancel)
        return v;
    }

    // VESSELS.md section 51: rotors, under the same rules as any vessel, on a planet of the game's own size (its gravity and air): a pad
    // of asphalt over the open sea. Run last (Run): the world changes under it.
    static void RotorTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool dbg = Environment.GetEnvironmentVariable("ROTOR_DEBUG") != null;
        // ---- a rotor's push for its power: momentum theory standing still; more going edgewise (translational lift); none in a vacuum
        {
            var d = DEFS[Id("main_rotor")].Vessel.Rotor; double P = d.Power * WaterMachines.JoulesPerE, cap = Rotors.Cap(d, 1.225, 0);
            double t0 = Rotors.ThrustFor(P, 0, 0, 1.225, d.Area, cap), mt = Math.Pow(2 * 1.225 * d.Area * Math.Pow(P * Rotors.Eta, 2), 1 / 3.0);
            double t30 = Rotors.ThrustFor(P * .5, 0, 30, 1.225, d.Area, Rotors.Cap(d, 1.225, 30)), t0h = Rotors.ThrustFor(P * .5, 0, 0, 1.225, d.Area, cap), tv = Rotors.ThrustFor(P, 0, 0, 0, d.Area, cap);
            Check(Math.Abs(t0 / Math.Min(mt, cap) - 1) < .01 && t30 > 1.3 * t0h && tv == 0,
                  $"a main rotor ({d.Diameter:0} m, {d.Power:0} E/s = {P / 1000:0} kW) standing still at sea level: {t0 / 1000:0.0} kN (momentum theory {mt / 1000:0.0}, its blades at most {cap / 1000:0.0}); at half power {t0h / 1000:0.0} kN standing, {t30 / 1000:0.0} going edgewise at 30 m/s; none in a vacuum");
        }
        World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            // ---- a site: open sea, a 60 x 60 m pad of asphalt a block over it
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; const int Half = 30;
            V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 3000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0005 + .02), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */
                int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 300 || zz < 300 || xx > B.fc * 32 - 300 || zz > B.fc * 32 - 300) continue;
                double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true;
                for (int x = -200; x <= 200 && sea; x += 10) for (int z = -200; z <= 200 && sea; z += 10) sea = H(xx + x, zz + z) < -3;
                if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); }
            }
            if (bi < 0) { Check(false, "rotors: an open sea for the test pad"); return; }
            int asphalt = Id("asphalt");
            for (int x = -Half; x <= Half; x++)
                for (int z = -Half; z <= Half; z++)
                {
                    if (!Norm(bi, f, x0 + x, y0 + 1, z0 + z)) continue;
                    long k = ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5); int ci = (NX & 31) + 32 * ((NZ & 31) + 32 * (NY & 31));
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = NB, face = NF, cx = NX >> 5, cy = NY >> 5, cz = NZ >> 5 }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true; c.d[ci] = (ushort)asphalt; c.solid = c.empty = c.emp = false; c.ver++;
                }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            var (axg, upg, _) = At(0, 2, 0).Axes(); V3 up0 = M.Nrm(upg), along = M.Nrm(axg - up0 * M.Dot(axg, up0));
            double top = At(0, 2, 0).Center.Len - .5;
            Vessel Place(Vessel v, V3 refL, double over = .02)
            {   // its front (-z) along the face's x, refL (local) on the pad's middle, over m up
                V3 s = At(0, 2, 0).Center - M.Nrm(At(0, 2, 0).Center) * .5, u = M.Nrm(s); v.Ey = u; v.Ez = -M.Nrm(along - u * M.Dot(along, u)); v.Ex = M.Cross(v.Ey, v.Ez);
                v.Pos = s + u * over - v.DirToWorld(refL); v.Vel = new V3(); v.AngVel = new V3(); Vessels.Add(v); return v;
            }
            void Run(double secs, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            V3 U(Vessel v) => M.Nrm(v.ToWorld(v.CoM));
            V3 Fwd(Vessel v) { V3 u = U(v), fw = -v.Ez; return M.Nrm(fw - u * M.Dot(fw, u)); }
            double Alt(Vessel v) => v.ToWorld(v.CoM).Len - top;
            double Climb(Vessel v) => M.Dot(v.Vel, U(v));
            double Tilt(Vessel v) => Math.Acos(Math.Clamp(M.Dot(v.Ey, U(v)), -1, 1)) * 180 / Math.PI;
            double YawRate(Vessel v) => M.Dot(v.AngVel, U(v)) * 180 / Math.PI;
            double Heading(Vessel v, V3 h0) { V3 h = Fwd(v); return Math.Atan2(M.Dot(M.Cross(h0, h), U(v)), M.Dot(h0, h)) * 180 / Math.PI; }
            V3 Across(Vessel v) { V3 u = U(v); return v.Vel - u * M.Dot(v.Vel, u); }
            double Flat(V3 d, Vessel v) { V3 u = U(v); return (d - u * M.Dot(d, u)).Len; }
            VesselPhysics.Info Inf(Vessel v) => VesselPhysics.Get(v);
            double Weight(Vessel v) => v.Mass * PlanetBody.Gravity(v.ToWorld(v.CoM).Len);
            // the test pilot's hand on the collective: climbing at the speed it wants (the throttle a step at a time, as a pilot does)
            double thrI = .5;
            void Hold(Vessel v, double climb) { thrI = Math.Clamp(thrI + (climb - Climb(v)) * .01, 0, 1); v.Throttle = Math.Clamp(thrI + (climb - Climb(v)) * .05, 0, 1); }
            void Log(Vessel v, string what) { if (dbg) Console.WriteLine($"  {what}: alt {Alt(v):0.0} climb {Climb(v):+0.00;-0.00} thr {v.Throttle:0.000} tilt {Tilt(v):0.0} yaw {YawRate(v):+0.0;-0.0} deg/s across {Across(v).Len:0.00} rotors {string.Join(" ", Inf(v).Rotors.Select(r => $"{r.Thrust:0}/{r.S1:0}/{r.S2:0}@{r.Power / 1000:0}kW s{v.Entity(r.X, r.Y, r.Z)?.Num("supply"):0.00}"))} turbines {string.Join(" ", Inf(v).Turbines.Select(t => $"{v.Entity(t.X, t.Y, t.Z)?.Num("power"):0.0}E/s f{v.Entity(t.X, t.Y, t.Z)?.Num("fuel"):0} a{v.Entity(t.X, t.Y, t.Z)?.Num("air"):0.00} "))}"); }

            // ---- on the pad, throttle at zero: nothing turns, the turbine burns nothing
            Vessels.Clear(); GasRooms.Reset();
            var heli = Place(BuildHeli("helicopter"), new V3(.5, 0, 3)); int cells = heli.Count;
            double Fuel() => heli.Entity(-1, 1, 3).Num("fill") + heli.Entity(1, 1, 3).Num("fill"); double fuel0 = Fuel(); Run(3);
            var turb = heli.Entity(0, 1, 3);
            Check(Alt(heli) < 2 && Fuel() == fuel0 && turb.Num("power") == 0 && Inf(heli).Rotors.Count == 2 && Inf(heli).Turbines.Count == 1,
                  $"a {heli.Mass / 1000:0.00} t helicopter (SelfTest.BuildHeli: a main rotor over a gas turbine, a tail rotor 8 m back) on the pad, throttle at zero: its rotors still, its turbine burns nothing ({turb.Num("fuel"):0} kg of methane in reach)");

            // ---- lift off: the throttle up, it climbs; the turbine makes the rotors' power from its methane
            double burned0 = turb.Num("burned"), made0 = turb.Num("made"), used = 0, tUp = -1;
            void Used() { foreach (var r in Inf(heli).Rotors) used += r.Power * .1 / WaterMachines.JoulesPerE; }
            heli.Throttle = .75; for (int i = 0; i < 100 && tUp < 0; i++) { Run(.1, Used); if (Alt(heli) > 3) tUp = (i + 1) * .1; Log(heli, "up"); }
            Run(5, () => { Used(); Log(heli, "climb"); });
            double burned = turb.Num("burned") - burned0, eMade = turb.Num("made") - made0, perKg = GasTurbineBehavior.EPerKg(DEFS[Id("gas_turbine")].Vessel.Turbine);
            Check(tUp > 0 && Alt(heli) > 10 && Climb(heli) > 2 && Math.Abs(burned * perKg / eMade - 1) < 1e-6 && Math.Abs(fuel0 - Fuel() - burned) < 1e-6 && used < eMade && used > .8 * eMade,
                  $"throttle at 75 %: it lifts off ({tUp:0.0} s to 3 m) and climbs at {Climb(heli):0.0} m/s, {Alt(heli):0} m up 5 s later; its turbine made {eMade:0} E ({used:0} E turned its rotors, the rest what they could have taken more) burning {burned:0.000} kg of methane ({perKg:0} E a kg: 30 % of its heat)");

            // ---- hover hands off: the SAS holds it level and its heading (the tail rotor against the main rotor's torque)
            thrI = heli.Throttle; for (int i = 0; i < 80; i++) { Run(.1, () => Hold(heli, 0)); }
            V3 h0 = Fwd(heli); double tiltMax = 0, yawMax = 0, a0 = Alt(heli); V3 p0 = heli.ToWorld(heli.CoM);
            Run(20, () => { Hold(heli, 0); tiltMax = Math.Max(tiltMax, Tilt(heli)); yawMax = Math.Max(yawMax, Math.Abs(YawRate(heli))); });
            Log(heli, "hover");
            var main = Inf(heli).Rotors.First(r => r.D.Diameter > 5); var tr = Inf(heli).Rotors.First(r => r.D.Diameter < 5);
            double q = main.Power / main.D.Omega, arm = Math.Abs((tr.At - heli.CoM).Z), drift = Across(heli).Len, moved = ((heli.ToWorld(heli.CoM) - p0) - U(heli) * M.Dot(heli.ToWorld(heli.CoM) - p0, U(heli))).Len;
            Check(tiltMax < 5 && yawMax < 2 && Math.Abs(Heading(heli, h0)) < 3 && drift < .5 && moved < 5 && Math.Abs(Alt(heli) - a0) < 2 && Math.Abs(tr.Thrust * arm / q - 1) < .15,
                  $"hovering hands off for 20 s (the throttle at {heli.Throttle * 100:0} %, main rotor {main.Thrust / Weight(heli) * 100:0} % of its weight at {main.Power / 1000:0} kW): tilted at most {tiltMax:0.0} degrees (leaning against its tail rotor's push), turning at most {yawMax:0.0} deg/s ({Heading(heli, h0):+0.0;-0.0} off its heading), drifting {moved:0.0} m; its tail rotor pushes {tr.Thrust:0} N x {arm:0.0} m against the main rotor's torque {q:0} N m");

            // ---- turning on the spot: D held, it turns right (the SAS still holding it level over the pad); let go, it stops turning
            V3 hy = Fwd(heli); V3 py = heli.ToWorld(heli.CoM);
            heli.Roll = -1; Run(3, () => Hold(heli, 0)); double turned = Heading(heli, hy); heli.Roll = 0;
            Run(3, () => Hold(heli, 0)); double after = YawRate(heli), movedT = Flat(heli.ToWorld(heli.CoM) - py, heli); Log(heli, "turned");
            Check(turned < -60 && Math.Abs(after) < 3 && movedT < 3 && Tilt(heli) < 8,
                  $"D held for 3 s it turns right {-turned:0} degrees on the spot (moving {movedT:0.0} m); let go it stops turning ({after:+0.0;-0.0} deg/s)");

            // ---- down: the collective lowered, it sinks and sets down on the pad; nothing broken; throttle at zero it settles and sleeps
            double sinkMax = 0, tDown = 0;
            while (tDown < 120) { Run(.1, () => Hold(heli, Alt(heli) > 8 ? -2 : -.5)); tDown += .1; sinkMax = Math.Max(sinkMax, -Climb(heli)); if (Alt(heli) < 1.6 && Math.Abs(Climb(heli)) < .2) break; }
            heli.Throttle = 0; double ts = 0; while (!heli.Asleep && ts < 15) { Run(.1); ts += .1; }
            Log(heli, "landed");
            Check(heli.Asleep && heli.Count == cells && Vessels.All.Count == 1 && Tilt(heli) < 3 && Alt(heli) < 2,
                  $"the collective lowered it sets down on the pad ({sinkMax:0.0} m/s at most), nothing broken ({heli.Count} of {cells} blocks); throttle at zero it settles and sleeps ({ts:0.0} s)");

            // ---- forward: up again; W for a moment tips its nose down; let go, the SAS holds the tilt and it speeds up; S brings it back
            thrI = .6; for (int i = 0; i < 100; i++) Run(.1, () => Hold(heli, Alt(heli) < 30 ? 4 : 0)); a0 = Alt(heli);
            heli.Pitch = -1; double tw = 0; while (tw < 3 && Tilt(heli) < 10) { Run(.1, () => Hold(heli, 0)); tw += .1; }
            heli.Pitch = 0; double tiltHeld = 0; int nHeld = 0;
            Run(15, () => { Hold(heli, 0); tiltHeld += Tilt(heli); nHeld++; });
            double fwd = M.Dot(Across(heli), Fwd(heli)); tiltHeld /= nHeld; Log(heli, "forward");
            heli.Pitch = 1; tw = 0; while (tw < 6 && M.Dot(-heli.Ez, U(heli)) < .05) { Run(.1, () => Hold(heli, 0)); tw += .1; }
            heli.Pitch = 0; Run(15, () => Hold(heli, 0)); double fwd2 = M.Dot(Across(heli), Fwd(heli)); Log(heli, "back");
            Check(fwd > 15 && tiltHeld > 6 && Math.Abs(Alt(heli) - a0) < 10 && Math.Abs(fwd2) < 2,
                  $"up again, W held {tw:0.0} s tips its nose down; let go, the SAS holds it tipped ({tiltHeld:0.0} degrees on average) and it flies forward: {fwd:0.0} m/s after 15 s, staying at its height ({Alt(heli) - a0:+0.0;-0.0} m); S held until it is level, the SAS hovers it: {fwd2:0.0} m/s 15 s later");

            // ---- helped (the SAS on, flown from the seat): Shift up and let go, it holds its height; W, it goes ahead as fast as asked and no
            //      further over; let go, it stops; sideways; Ctrl down onto the pad, its rotors idle and it sleeps. The helicopter and the tandem
            foreach (bool two in new[] { false, true })
            {
                Vessels.Clear(); GasRooms.Reset(); var ch = two ? Place(BuildTandem("tandem"), new V3(.5, 0, 6)) : Place(BuildHeli("helicopter"), new V3(.5, 0, 3)); int nc = ch.Count; Run(2);
                double lean = 0, off = 0; V3 pad0 = ch.ToWorld(ch.CoM); void Lean() => lean = Math.Max(lean, Tilt(ch)); V3 Flown() => (ch.ToWorld(ch.CoM) - pad0) - U(ch) * M.Dot(ch.ToWorld(ch.CoM) - pad0, U(ch));
                Rotors.Engage(ch); ch.RotorClimb = 1; V3 hUp = Fwd(ch); Run(8, () => { Lean(); Log(ch, "helped up"); }); double spun = Math.Abs(Heading(ch, hUp)); double vUp = Climb(ch); ch.RotorClimb = 0; Run(5, Lean); double hold = Alt(ch), drift0 = Flown().Len;
                Run(15, () => { Lean(); off = Math.Max(off, Math.Abs(Alt(ch) - hold)); }); double leanHover = lean, offHover = off, shifted = Flown().Len - drift0; lean = 0;
                ch.Pitch = -1; Run(10, () => { Lean(); off = Math.Max(off, Math.Abs(Alt(ch) - hold)); Log(ch, "helped ahead"); }); double go = M.Dot(Across(ch), Fwd(ch)); ch.Roll = 1; V3 hd = Fwd(ch); Run(3, Lean); double bend = Heading(ch, hd); ch.Pitch = ch.Roll = 0;
                double ts2 = 0; while (Across(ch).Len > .5 && ts2 < 20) { Run(.1, () => { Lean(); off = Math.Max(off, Math.Abs(Alt(ch) - hold)); }); ts2 += .1; } Log(ch, "helped stopped");
                ch.Yaw = -1; Run(5, Lean); double sideV = Across(ch).Len, ahead = Math.Abs(M.Dot(Across(ch), Fwd(ch))); ch.Yaw = 0; Run(6);
                Check(vUp > 5 && offHover < 1 && shifted < 1.5 && leanHover < 6 && go > 18 && lean < 32 && off < 3 && Math.Abs(bend) > 35 && spun < 8 && ts2 < 10 && sideV > 5 && ahead < 2,
                      $"flown with its SAS's help, the {(two ? "tandem" : "helicopter")}: Shift, up at {vUp:0.0} m/s, turning {spun:0} degrees meanwhile; let go it holds its height within {offHover:0.0} m, moving {shifted:0.0} m in 15 s; W held 10 s: {go:0} m/s ahead, leaning {lean:0} degrees at most, its height within {off:0.0} m; A with it turns it {Math.Abs(bend):0} degrees in 3 s; let go it stops in {ts2:0.0} s; sideways at {sideV:0.0} m/s");
                // back over the pad and down
                for (int i = 0; i < 900 && Flown().Len > 3; i++)
                {   // (a pilot flying back: the keys by where the pad is)
                    V3 to = -Flown(), fw2 = Fwd(ch), rt = M.Cross(fw2, U(ch)); double ff = M.Dot(to, fw2), rr = M.Dot(to, rt); ch.Pitch = -Math.Clamp(ff / 40, -1, 1); ch.Yaw = -Math.Clamp(rr / 20, -1, 1); Run(.1);
                }
                ch.Pitch = ch.Yaw = 0; Run(4); double away = Flown().Len, vDown = 0, hit = 0; ch.RotorClimb = -1; double td = 0; while (ch.RotorHold && td < 60) { double c0 = -Climb(ch), al0 = Alt(ch); Run(.1, () => Log(ch, "helped down")); td += .1; vDown = Math.Max(vDown, c0); if (al0 < 2.2) hit = Math.Max(hit, c0); }
                ch.RotorClimb = 0; double tz = 0; while (!ch.Asleep && tz < 10) { Run(.1); tz += .1; }
                Check(!ch.RotorHold && ch.Throttle == 0 && ch.Asleep && ch.Count == nc && vDown > 2 && hit < 1.2 && Tilt(ch) < 4,
                      $"flown back over the pad ({away:0.0} m from where it stood), Ctrl held: down at {vDown:0.0} m/s at most, the last metre at {hit:0.0}; set down after {td:0} s its rotors idle and it sleeps, nothing broken");
            }

            // ---- no tail rotor: the main rotor's torque turns it the other way and nothing holds it
            Vessels.Clear(); GasRooms.Reset();
            var bare = Place(BuildHeli("no tail rotor", false), new V3(.5, 0, 3)); thrI = .75; bare.Throttle = .75;
            Run(4, () => Log(bare, "bare up")); for (int i = 0; i < 60; i++) Run(.1, () => Hold(bare, 0));
            double spin = YawRate(bare); Log(bare, "bare");
            Check(spin < -15, $"without its tail rotor it spins the other way from its main rotor ({spin:+0;-0} deg/s after 10 s): its torque is real, and nothing in it cancels it");

            // ---- tandem: two main rotors and no tail rotor: their tilts against each other hold its heading; D held, it turns
            Vessels.Clear(); GasRooms.Reset();
            var tan = Place(BuildTandem("tandem"), new V3(.5, 0, 6)); int tanCells = tan.Count; if (dbg) Console.WriteLine($"  tandem built: {tan.Mass:0} kg, {tan.Count} cells"); thrI = .6; tan.Throttle = .6;
            Run(2, () => Log(tan, "tandem up")); for (int i = 0; i < 100; i++) Run(.1, () => { Hold(tan, Alt(tan) < 20 ? 3 : 0); Log(tan, "tandem climb"); });
            V3 ht = Fwd(tan); double tTilt = 0, tYaw = 0;
            Run(10, () => { Hold(tan, 0); tTilt = Math.Max(tTilt, Tilt(tan)); tYaw = Math.Max(tYaw, Math.Abs(YawRate(tan))); }); Log(tan, "tandem hover");
            tan.Roll = -1; Run(3, () => { Hold(tan, 0); Log(tan, "tandem turning"); }); double tTurn = Heading(tan, ht); tan.Roll = 0; Log(tan, "tandem turned");
            if (dbg) Console.WriteLine($"  tandem now: {tan.Mass:0} kg, {tan.Count} cells, vessels {Vessels.All.Count}");
            Check(Alt(tan) > 5 && tTilt < 5 && tYaw < 2 && tTurn < -30 && tan.Count == tanCells,
                  $"two main rotors in tandem turning opposite ways ({tan.Mass / 1000:0.00} t, no tail rotor) hover hands off level ({tTilt:0.0} degrees at most) holding their heading ({tYaw:0.0} deg/s at most); D held 3 s turns it right {-tTurn:0} degrees");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
            TestWorld(); // (the self-test's world back)
        }
    }
}
