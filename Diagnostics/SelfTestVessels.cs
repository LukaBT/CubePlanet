namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md phase 0: every block has drag_cd and crash_speed; rocket part blocks read their keys, with real numbers
    static void VesselParts()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var miss = new List<string>();
        for (int i = 1; i < DEFS.Length; i++)
            if (DEFS[i] != null && (!DEFS[i].DragSet || !DEFS[i].CrashSet || DEFS[i].DragCd <= 0 || DEFS[i].DragCd > 2 || DEFS[i].CrashSpeed <= 0)) miss.Add(DEFS[i].IdName);
        Check(miss.Count == 0, $"every block has drag_cd (0..2) and crash_speed (> 0) ({(miss.Count == 0 ? "all" : "missing: " + string.Join(", ", miss.Take(12)))})");
        double Cs(string n) => DEFS[Id(n)].CrashSpeed;
        Check(Cs("glass") < Cs("oak_planks") && Cs("oak_planks") < Cs("stone") && Cs("stone") < Cs("steel_plate") && Cs("oak_leaves") <= Cs("sand"),
              $"crash speeds by material: glass {Cs("glass")}, leaves {Cs("oak_leaves")}, sand {Cs("sand")}, planks {Cs("oak_planks")}, stone {Cs("stone")}, steel {Cs("steel_plate")} m/s");

        var parts = new[] { "command_pod", "liquid_hydrogen_tank", "liquid_oxygen_tank", "rocket_engine", "vacuum_engine", "decoupler", "nose_cone",
                            "fin", "launch_pad", "launch_clamp", "docking_port", "reaction_wheel" };
        var bad = parts.Where(n => Id(n) <= 0 || Item(n) <= 0 || Mass.OfItem(Item(n)) != DEFS[Id(n)].Mass).ToList();
        Check(bad.Count == 0, $"{parts.Length} rocket part blocks, each with its item weighing the same ({(bad.Count == 0 ? "all" : "bad: " + string.Join(", ", bad))})");
        VesselPart P(string n) => DEFS[Id(n)].Vessel;
        Check(P("stone") == null && P("command_pod") is { Command: true, Crew: 1, Sas: true } && P("decoupler") is { Decoupler: true, DecouplerImpulse: > 0 }
              && P("docking_port") is { DockingPort: true } && P("reaction_wheel") is { WheelTorque: > 0 } && P("launch_pad") is { LaunchPad: true }
              && P("launch_clamp") is { LaunchPad: true } && P("rocket_engine") is { LaunchPad: false },
              "part keys: command pod (1 crew, SAS), decoupler, docking port, reaction wheel, launch pad and clamp (tag launch_pad); stone is no part");

        var lh2 = P("liquid_hydrogen_tank").Tank; var lox = P("liquid_oxygen_tank").Tank;
        Check(Math.Abs(lh2.Capacity - .95 * 70.85) < 1e-9 && Math.Abs(lox.Capacity - .95 * 1141) < 1e-9 && DEFS[Id("liquid_hydrogen_tank")].Mass < lh2.Capacity,
              $"tanks hold real liquids: hydrogen {lh2.Capacity:0.0} kg, oxygen {lox.Capacity:0} kg in 0.95 m^3 (empty {DEFS[Id("liquid_hydrogen_tank")].Mass} / {DEFS[Id("liquid_oxygen_tank")].Mass} kg)");
        var en = P("rocket_engine").Engine; var vac = P("vacuum_engine").Engine;
        double flow = 200000 / (452 * VesselPart.G0), sea = en.Thrust(VesselPart.SeaBar);
        Check(Math.Abs(en.MassFlow - flow) < 1e-9 && Math.Abs(en.Thrust(0) - 200000) < 1e-6 && Math.Abs(sea - 200000 * 366.0 / 452) < 1e-6
              && Math.Abs(en.FuelFlow * 6 - en.OxidizerFlow) < 1e-9 && Math.Abs(en.FuelFlow + en.OxidizerFlow - flow) < 1e-9
              && vac.Isp(0) > en.Isp(0) && vac.Thrust(VesselPart.SeaBar) < .5 * vac.Thrust(0) && en.Isp(10) == 0,
              $"engines: H2/O2 {en.Thrust(0) / 1000:0} kN vacuum / {sea / 1000:0} kN at sea level, {en.MassFlow:0.0} kg/s (O/F 6); vacuum engine Isp {vac.Isp(0)} s but {vac.Thrust(VesselPart.SeaBar) / 1000:0} kN at sea level");
        // a first stage of 1 engine, 3 hydrogen + 1 oxygen tanks (O/F 6 by mass: 202 kg + 1,084 kg... the oxygen runs out first)
        double fuel = 3 * lh2.Capacity, ox = lox.Capacity, burn = Math.Min(fuel / en.FuelFlow, ox / en.OxidizerFlow);
        double dry = DEFS[Id("rocket_engine")].Mass + 3 * DEFS[Id("liquid_hydrogen_tank")].Mass + DEFS[Id("liquid_oxygen_tank")].Mass + DEFS[Id("command_pod")].Mass;
        double used = burn * en.MassFlow, dv = en.IspVac * VesselPart.G0 * Math.Log((dry + fuel + ox) / (dry + fuel + ox - used));
        Check(burn > 10 && burn < 60 && dv > 1000 && dv < 4000, $"a pod on 1 engine, 3 hydrogen tanks and 1 oxygen tank: burns {burn:0.0} s, {dv:0} m/s in vacuum (Tsiolkovsky)");
        VesselGrid();
        VesselFlight();
        VesselEditingTest();
        VesselDockingTest();
        DockTurnTest();
        SpaceWalkTest();
        RailsTest();
        VesselMachinesTest();
        RidingTest();
        SpinTest();
        RingTest();
        SeamTest();
        RingFrameTest();
        BearingTest();
        TankRoomTest();
        HullTest();
        HullFrameTest();
        HullNoseTest();
        LandedFeltTest();
        LandedWalkTest();
        VesselContactTest();
        BreakOffTest();
        VesselLightTest();
        HullDockTest();
        SeatLeaveTest();
        HullTrimTest();
        StarshipStageTest();
        VesselRoomsTest();
        VesselGasTest();
        VesselWaterTest();
        VesselLakeTest();
        ThermostatTest();
        VesselElevatorTest();
        FuelPumpTest();
        CouplingTest();
        LandingTest();
        OrbitPlanTest();
        MeetPlanTest();
        SignTest();
        AnimalsAboardTest();
        ItemsAboardTest();
        VesselWaterLevelsTest();
        MachinesAboardTest();
        EnginesTest();
        FloatTest();
        BoatTest();
        PlaneTest();
        StationTest();
        VesselLifeTest();
        HatchTest();
        DockingHatchTest();
        AirlockTest();
        VesselFarmTest();
        VesselAboardTest();
        OrientVesselTest();
    }

    // docking: two ships in orbit (gravity of a radius-300,000 world, no air); the merge keeps momentum, turns the blocks; undocking; the autopilot
    static void VesselDockingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        (V3 p, V3 l) Mom(IEnumerable<Vessel> vs) { V3 p = new(), l = new(); foreach (var q in vs) { V3 c = q.ToWorld(q.CoM); p += q.Vel * q.Mass; l += M.Cross(c, q.Vel * q.Mass) + VesselPhysics.SpinMomentum(q); } return (p, l); }
        try
        {
            // ---- the join itself: ports 0.1 m apart, lined up, a little relative motion
            Vessels.Clear();
            var (st, sh) = DemoWorld.OrbitShips(face, along, gm, 0, new V3(), 0);
            sh.Vel += new V3(.05, .02, -.03); sh.AngVel = new V3(0, .001, 0); int n = st.Count + sh.Count;
            var pa = VesselDocking.Ports(st).First(); var pb = VesselDocking.Ports(sh).First();
            bool ready = VesselDocking.Ready(pa, pb, out string notWhy);
            var (p0, l0) = Mom(new[] { st, sh });
            sh.Groups.Add(new EngineGroup { Name = "MAIN", Limit = .6, Cells = VesselPhysics.Get(sh).Engines.Where(e => !e.D.Rcs).Select(e => e.Key).ToHashSet() }); int grouped = sh.Groups[0].Cells.Count; // (an engine group goes with its engine, turned into the station's grid and back out)
            var m = VesselDocking.Dock(pa, pb, out string why); bool groupIn = m != null && m.Groups.Count == 1 && m.Groups[0].Limit == .6 && grouped > 0 && EngineGroups.Engines(m, m.Groups[0]).Count == grouped && m.Groups[0].Cells.Contains(Vessel.CellKey(0, 10, 0));
            var (p1, l1) = Mom(Vessels.All);
            // the heavier one (the station, with its chest) keeps its grid; the shuttle's engine (nozzle down in its grid) is now nozzle up, 10 cells out
            var keep = m; int engine = m?.Get(0, 10, 0) ?? 0; V3 nozzle = engine != 0 ? VesselPhysics.NorthDir(DEFS[engine], m.StateAt(0, 10, 0)) : new V3();
            Check(ready && m == st && Vessels.All.Count == 1 && m.Count == n && engine == Id("vacuum_engine") && (nozzle - new V3(0, 1, 0)).Len < 1e-9
                  && (p1 - p0).Len < 1e-9 * p0.Len && (l1 - l0).Len < 1e-9 * l0.Len && VesselDocking.Docked(m, 0, 4, 0, new V3(0, 1, 0)),
                  $"docking joins the shuttle into the station's grid ({m?.Count} blocks, spin {m?.AngVel.Len * 180 / Math.PI:0.000} deg/s, its engine turned to nozzle up at (0, 10, 0)); momentum kept to {(p1 - p0).Len / p0.Len:0.0e0}, angular momentum to {(l1 - l0).Len / l0.Len:0.0e0} {why}{notWhy}");
            // ---- undocking: two vessels again, pushed apart along the ports, momentum kept
            int off = m == null ? 0 : VesselDocking.Undock(m); var (p2, l2) = Mom(Vessels.All);
            var other = Vessels.All.FirstOrDefault(v => v != m);
            var withEngine = Vessels.All.FirstOrDefault(v => VesselPhysics.Get(v).Engines.Any(e => !e.D.Rcs)); var without = Vessels.All.FirstOrDefault(v => v != withEngine); // (either side may keep the grid)
            Check(groupIn && withEngine != null && without != null && without.Groups.Count == 0 && withEngine.Groups.Count == 1 && withEngine.Groups[0].Name == "MAIN" && withEngine.Groups[0].Limit == .6 && EngineGroups.Engines(withEngine, withEngine.Groups[0]).Count == grouped,
                  $"its engine group ({grouped} engine) goes with it into the station's grid ({(groupIn ? "found" : "LOST")}) and out again (on {withEngine?.Name}, the one with the engine, {withEngine?.Count} blocks; the other has {without?.Groups.Count})");
            double sep = other == null ? 0 : M.Dot(other.Vel - m.Vel, M.Nrm(other.ToWorld(other.CoM) - m.ToWorld(m.CoM)));
            Check(off == 1 && Vessels.All.Count == 2 && Math.Min(other.Count, m.Count) == 6 && other.Count + m.Count == n && sep > 0 && (p2 - p1).Len < 1e-9 * p1.Len && (l2 - l1).Len < 1e-9 * l1.Len,
                  $"undocking splits them at the ports again ({other?.Count} blocks come off, {sep:0.000} m/s apart), momentum kept");
            // ---- refused: not lined up (a quarter of a quarter turn of roll)
            Vessels.Clear();
            (st, sh) = DemoWorld.OrbitShips(face, along, gm, .1, new V3(), 0);
            V3 c = sh.ToWorld(sh.CoM); double a = 22.5 * Math.PI / 180; sh.Ex = M.Rot(sh.Ex, sh.Ey, a); sh.Ez = M.Rot(sh.Ez, sh.Ey, a); sh.Pos = c - sh.DirToWorld(sh.CoM);
            bool rolled = VesselDocking.Ready(VesselDocking.Ports(st).First(), VesselDocking.Ports(sh).First(), out string rollWhy);
            Check(!rolled && rollWhy.Contains("roll"), $"ports rolled 22.5 degrees against each other don't dock ({rollWhy})");
            // ---- the autopilot: 25 m behind, 1.5 m up, 1 m to the side, turned 6 degrees; RCS and reaction wheel bring it in, in orbit
            Vessels.Clear();
            (st, sh) = DemoWorld.OrbitShips(face, along, gm, 25, new V3(0, 1.5, 0) + new V3(0, 0, 1), 6);
            double fuel0 = sh.Mass; n = st.Count + sh.Count; double took = 0;
            var dk = DemoWorld.FlyDocking(sh, 900, .1, t => took = t);
            V3 cc = dk?.ToWorld(dk.CoM) ?? new V3(); double vc = Math.Sqrt(gm / Math.Max(1, cc.Len));
            Check(dk != null && dk.Count == n && Vessels.All.Count == 1 && Math.Abs(dk.Vel.Len - vc) < 1 && dk.AngVel.Len < .01,
                  $"in orbit 150 km up, the docking autopilot flies the shuttle from 25 m onto the station's port in {took:0} s ({VesselDocking.LastMessage}); still in orbit ({dk?.Vel.Len:0.00} m/s, circular {vc:0.00}), {dk?.Count} of {n} blocks, {Vessels.All.Count} vessel, spin {dk?.AngVel.Len * 180 / Math.PI:0.000} deg/s");
        }
        finally { Vessels.Clear(); VesselDocking.StopAssist(); VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; }
    }

    // VESSELS.md phase 3, orbits on rails: the propagator against closed forms; ships coasting a whole orbit come back to the same place;
    // a burn changes the orbit by the rocket equation; two bodies on one orbit stay the same distance apart for an hour; crossing between
    // rails and the steps near the ground goes on without a jump
    static void RailsTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        double En(V3 a, V3 b) => b.Len2 / 2 - gm / a.Len;
        {
            double r = 450000, vc = Math.Sqrt(gm / r), per = 2 * Math.PI * Math.Sqrt(r * r * r / gm); V3 r0 = new(r, 0, 0), v0 = new(0, 0, vc);
            var (rq, vq) = Kepler.Propagate(r0, v0, gm, per / 4);
            double circ = (rq - new V3(0, 0, r)).Len + (vq - new V3(-vc, 0, 0)).Len;
            V3 ve = new(0, 30, vc * 1.25);
            var (ra, va) = Kepler.Propagate(r0, ve, gm, 777.7); var (rb, _) = Kepler.Propagate(ra, va, gm, 5555.5); var (rc, vcc) = Kepler.Propagate(r0, ve, gm, 777.7 + 5555.5);
            double comp = (rb - rc).Len, dE = Math.Abs(En(rc, vcc) / En(r0, ve) - 1), dH = (M.Cross(rc, vcc) - M.Cross(r0, ve)).Len / M.Cross(r0, ve).Len;
            V3 vh = new(0, 0, Math.Sqrt(2 * gm / r) * 1.3);
            var (rh1, vh1) = Kepler.Propagate(r0, vh, gm, 400); var (rh2, _) = Kepler.Propagate(rh1, vh1, gm, 900); var (rh3, vh3) = Kepler.Propagate(r0, vh, gm, 1300);
            double hyp = (rh2 - rh3).Len, dEh = Math.Abs(En(rh3, vh3) / En(r0, vh) - 1);
            double t = 1e-3; var (rs, _) = Kepler.Propagate(r0, ve, gm, t); double tay = (rs - (r0 + ve * t + r0 * (-gm / Math.Pow(r, 3)) * (t * t / 2))).Len;
            Check(circ < 1e-6 && comp < 1e-5 && dE < 1e-10 && dH < 1e-10 && hyp < 1e-5 && dEh < 1e-10 && tay < 1e-8,
                $"Kepler propagation: a quarter circle off by {circ:0.0e0} m, an ellipse in two steps vs one {comp:0.0e0} m (energy {dE:0.0e0}, angular momentum {dH:0.0e0}), " +
                $"a hyperbola {hyp:0.0e0} m (energy {dEh:0.0e0}), 1 ms ahead vs Taylor {tay:0.0e0} m");
        }
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0;
        VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            // a whole orbit: the station coasting, the shuttle turning slowly (stepped every 0.02 s, still on rails)
            Vessels.Clear(); var (st, sh) = DemoWorld.OrbitShips(face, along, gm, 25, new V3(), 0);
            sh.Sas = false; sh.AngVel = sh.DirToWorld(new V3(0, .02, 0));
            V3 c0s = st.ToWorld(st.CoM), v0s = st.Vel, c0h = sh.ToWorld(sh.CoM), v0h = sh.Vel; double per = Kepler.Shape(c0s, v0s, gm).period, rDev = 0;
            for (double t = 0; t < per - 1e-9;) { double dt = Math.Min(.05, per - t); VesselPhysics.Tick(dt); t += dt; rDev = Math.Max(rDev, Math.Abs(st.ToWorld(st.CoM).Len - c0s.Len)); }
            double backS = (st.ToWorld(st.CoM) - c0s).Len, backH = (sh.ToWorld(sh.CoM) - Kepler.Propagate(c0h, v0h, gm, per).r).Len;
            V3 er = c0s, ev = v0s; for (double t = 0; t < per; t += .02) { ev += er * (-gm / Math.Pow(er.Len, 3) * .02); er += ev * .02; }
            Check(backS < .01 && backH < .01 && rDev < .01,
                $"a whole orbit ({per / 60:0.0} min): the coasting station comes back {backS * 1000:0.000} mm from where it started (height kept to {rDev * 1000:0.000} mm), " +
                $"the turning shuttle is {backH * 1000:0.000} mm from its orbit (steps of 0.02 s alone end {(er - c0s).Len:0.0} m off)");
            // a 10 s burn prograde (the shuttle points along its velocity again after a whole orbit)
            V3 r1 = sh.ToWorld(sh.CoM), v1 = sh.Vel; double m0 = sh.Mass; var o0 = Kepler.Shape(r1, v1, gm);
            sh.AngVel = new V3(); sh.Sas = true; VesselSplit.Stage(sh); sh.Throttle = 1;
            VesselContacts.Off = true; // (the station is 25 m ahead along its orbit: burning prograde, the shuttle would really hit it)
            double tb = 0; for (; tb < 10 - 1e-9; tb += .05) VesselPhysics.Tick(.05);
            VesselContacts.Off = false;
            sh.Throttle = 0; double m1 = sh.Mass; var eng = VesselPhysics.Get(sh).Engines.First(e => !e.D.Rcs).D;
            double dvT = eng.IspVac * VesselPart.G0 * Math.Log(m0 / m1), dvM = (sh.Vel - Kepler.Propagate(r1, v1, gm, tb).v).Len;
            var o1 = Kepler.Shape(sh.ToWorld(sh.CoM), sh.Vel, gm);
            Check(dvT > 1 && Math.Abs(dvM / dvT - 1) < .01 && o1.apo > o0.apo + 1000 && Math.Abs(o1.peri - r1.Len) < 1000,
                $"a 10 s burn on rails: {dvM:0.00} m/s gained (rocket equation {dvT:0.00} m/s, burnt {m0 - m1:0.0} kg); apoapsis {(o0.apo - Rw) / 1000:0.0} -> {(o1.apo - Rw) / 1000:0.0} km, periapsis {(o1.peri - Rw) / 1000:0.0} km");
            // the same under time warp: one frame of 10 s of game time (600x at 60 frames a second) is split into short steps
            {
                V3 r2 = sh.ToWorld(sh.CoM), v2 = sh.Vel; double m2 = sh.Mass; sh.Throttle = 1; VesselContacts.Off = true;
                VesselPhysics.Tick(10); VesselContacts.Off = false; sh.Throttle = 0; double m3 = sh.Mass;
                double dvT2 = eng.IspVac * VesselPart.G0 * Math.Log(m2 / m3), dvM2 = (sh.Vel - Kepler.Propagate(r2, v2, gm, 10).v).Len;
                Check(dvT2 > 1 && Math.Abs(dvM2 / dvT2 - 1) < .01, $"a burn under time warp (10 s of game time in one frame): {dvM2:0.00} m/s gained, the rocket equation says {dvT2:0.00} m/s");
            }
            // an hour on one orbit: the station and the player 8 m ahead of it on the same circle
            Vessels.Clear(); (st, sh) = DemoWorld.OrbitShips(face, along, gm, 25, new V3(), 0); Vessels.Remove(sh);
            V3 cs = st.ToWorld(st.CoM), axis = M.Nrm(M.Cross(cs, st.Vel)); double ang = 8 / cs.Len;
            P.on = true; P.fly = false; P.core = false; P.space = true; P.rail = null; P.p = M.Rot(cs, axis, ang); P.vel = M.Rot(st.Vel, axis, ang);
            V3 pp0 = P.p, pv0 = P.vel, sp0 = cs, sv0 = st.Vel; double d0 = (P.p - cs).Len, dDev = 0;
            for (double t = 0; t < 3600 - 1e-9; t += .05)
            {
                VesselPhysics.Tick(.05); PlayerPhysics.SpaceTick(.05, 0, 0, false, false);
                dDev = Math.Max(dDev, Math.Abs((P.p - st.ToWorld(st.CoM)).Len - d0));
            }
            double offP = (P.p - Kepler.Propagate(pp0, pv0, gm, 3600).r).Len, offS = (st.ToWorld(st.CoM) - Kepler.Propagate(sp0, sv0, gm, 3600).r).Len;
            V3 er2 = sp0, ev2 = sv0, ep = pp0, epv = pv0;
            for (double t = 0; t < 3600; t += .02) { ev2 += er2 * (-gm / Math.Pow(er2.Len, 3) * .02); er2 += ev2 * .02; epv += ep * (-gm / Math.Pow(ep.Len, 3) * .02); ep += epv * .02; }
            Check(P.space && dDev < .001 && offP < .001 && offS < .001,
                $"an hour on one orbit ({3600 / per:0.0} turns): the player stays {d0:0.000} m ahead of the station (to {dDev * 1000:0.000} mm), each within {Math.Max(offP, offS) * 1000:0.000} mm of its orbit " +
                $"(steps of 0.02 s alone: {(er2 - sp0).Len - (Kepler.Propagate(sp0, sv0, gm, 3600).r - sp0).Len:+0.0;-0.0} m, apart {(ep - er2).Len:0.000} m)");
            // between rails and steps near the ground (this world's own gravity): no jump crossing down or up
            Vessels.Clear(); VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; P.space = false;
            var down = new Vessel { Name = "Down", Asleep = false }; down.Set(0, 0, 0, Id("command_pod")); Vessels.Add(down);
            var upv = new Vessel { Name = "Up", Asleep = false }; upv.Set(0, 0, 0, Id("command_pod")); Vessels.Add(upv);
            double edge = R + HMAX + 64 + down.BoundsRadius * 2; V3 u0 = new V3(0, 1, 0), s0 = new V3(1, 0, 0), u1 = M.Nrm(new V3(0, 1, 1));
            down.Pos = u0 * (edge + 20) - down.DirToWorld(down.CoM); down.Vel = u0 * -20 + s0 * 8;
            upv.Pos = u1 * (edge - 20) - upv.DirToWorld(upv.CoM); upv.Vel = u1 * 20 + s0 * 8;
            double jump = 0, dvErr = 0; int railsD = 0, railsU = 0;
            for (int i = 0; i < 100; i++)
            {
                var before = new[] { down, upv }.Select(v => (c: v.ToWorld(v.CoM), vel: v.Vel)).ToArray();
                VesselPhysics.Tick(.02); int k = 0;
                foreach (var v in new[] { down, upv })
                {
                    V3 c = v.ToWorld(v.CoM), g = VesselPhysics.GravityAt(before[k].c);
                    jump = Math.Max(jump, (c - before[k].c - (before[k].vel + v.Vel) * .01).Len); dvErr = Math.Max(dvErr, (v.Vel - before[k].vel - g * .02).Len);
                    if (v.Rail != null) { if (v == down) railsD |= i < 50 ? 1 : 2; else railsU |= i < 50 ? 1 : 2; }
                    k++;
                }
            }
            Check(railsD == 1 && railsU == 2 && jump < 3e-3 && dvErr < 1e-3,
                $"crossing between rails and steps at {edge - R:0} m up, going down and going up: each step moves by its mean velocity to {jump * 1000:0.000} mm, gains gravity's pull to {dvErr * 1000:0.000} mm/s");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); P.space = false; P.vel = new V3(); P.rail = null; P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }

    // leaving a ship in orbit: the player keeps the seat's velocity (spin included) and then orbits beside the ship on their own; drifting
    // into the ship they take on its velocity and ride along
    static void SpaceWalkTest()
    {
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); P.on = true; P.fly = false; P.core = false;
            var (st, sh) = DemoWorld.OrbitShips(face, along, gm, 25, new V3(), 0);
            // spinning ship: the spot beside the pod moves with the spin too
            Pilot.Sit(sh, 0, 4, 0); sh.AngVel = new V3(0, 0, .05); Pilot.Leave();
            V3 spot = P.p, want = sh.Vel + M.Cross(sh.AngVel, spot - sh.ToWorld(sh.CoM)); // (at rest in the ship where they are put)
            Check(P.ride == sh && (Riding.WorldVel() - want).Len < 1e-9 && (Riding.WorldVel() - sh.Vel).Len > .01 && !Pilot.Seated && Math.Abs(sh.RiderMass) < 1e-9,
                $"out of a spinning ship in orbit: aboard it at the seat spot's velocity ({Riding.WorldVel().Len:0.000} m/s, {(Riding.WorldVel() - sh.Vel).Len:0.000} m/s of it from the spin)");
            // still ship: the player floats beside it for a minute, falling around the planet with it
            Pilot.Sit(sh, 0, 4, 0); sh.AngVel = new V3(); Pilot.Leave();
            V3 Off() => P.p - sh.ToWorld(sh.CoM); V3 off0 = Off(); double r0 = P.p.Len, fall = 0;
            for (double t = 0; t < 60; t += .05) { VesselPhysics.Tick(.05); Riding.Tick(.05, 0, 0, false, false, false); }
            V3 sv = Vessels.PointVel(sh, P.p); fall = r0 - P.p.Len;
            Check(P.ride == sh && Riding.Floating && (Off() - off0).Len < .3 && (Riding.WorldVel() - sv).Len < .02 && Math.Abs(fall) < 2 && (P.p - face).Len > 50000,
                $"a minute later the player floats {off0.Len:0.00} m from the ship's centre (moved {(Off() - off0).Len:0.000} m relative to it, {(Riding.WorldVel() - sv).Len:0.0000} m/s), " +
                $"{(P.p - face).Len / 1000:0} km along the orbit and {fall:0.00} m lower (falling straight it would be {.5 * 9.81 * 3600 * Rw * Rw / (r0 * r0) / 1000:0.0} km)");
            // free flight 8 m out, drifting toward the ship at 1 m/s: boards it close by, stops against its side and rides along
            P.ride = null; V3 com = sh.ToWorld(sh.CoM); P.p = com + sh.Ez * 8 - M.Nrm(com) * .9; P.vel = sh.Vel - sh.Ez * 1; P.space = true; bool touched = false, flew = false;
            for (double t = 0; t < 12; t += .05)
            {
                VesselPhysics.Tick(.05);
                if (P.ride != null) Riding.Tick(.05, 0, 0, false, false, false); else { flew = true; PlayerPhysics.SpaceTick(.05, 0, 0, false, false); }
                if (P.ride == sh && (Riding.WorldVel() - Vessels.PointVel(sh, P.p)).Len < .01) touched = true;
            }
            double side = M.Dot(P.p - sh.ToWorld(sh.CoM), sh.Ez);
            Check(flew && touched && P.ride == sh && !Riding.Col(sh, P.lp) && side > .6 && side < 2.2 && (Riding.WorldVel() - Vessels.PointVel(sh, P.p)).Len < .01,
                $"drifting toward the ship at 1 m/s: aboard it near its side, stopped against it ({side:0.00} m from its middle), moving with it at {Riding.WorldVel().Len:0.0} m/s");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); P.space = false; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }

    // breaking, placing and using blocks on a vessel; its mass follows chests' contents and the seated player
    static void VesselEditingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var v = new Vessel { Pos = new V3(0, 9 * R, 0) }; Vessels.Add(v);
        for (int y = 0; y < 4; y++) v.Set(0, y, 0, Id("oak_planks"));
        v.Set(0, 4, 0, Id("command_pod"));
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        double Hand() { double m = v.RiderMass; foreach (var (x, y, z, id, _) in v.Cells()) m += Vessel.CellMass(id, v.Entity(x, y, z)); return m; }
        try
        {
            bool okChest = VesselEditing.Place(v, 1, 1, 0, Id("chest"), new V3(-1, 0, 0), out string w1);
            bool farOff = VesselEditing.Place(v, 3, 1, 0, Id("stone"), new V3(-1, 0, 0), out string w2);
            bool machine = VesselEditing.Place(v, -1, 1, 0, Id("furnace"), new V3(1, 0, 0), out string w3);
            Check(okChest && v.Get(1, 1, 0) == Id("chest") && v.Entity(1, 1, 0) != null && !farOff && machine && Math.Abs(v.Mass - Hand()) < 1e-6,
                  $"placing on a vessel: a chest goes on ({v.Count} blocks); a block not touching it is refused ({w2}); a machine (a coal furnace) goes on too: machines work aboard");
            VesselEditing.Break(v, -1, 1, 0); // (the furnace off again: the rest of the test's vessel as it was)
            double m0 = v.Mass; V3 c0 = v.CoM;
            v.Entity(1, 1, 0).Inv("slots")[0] = new ItemStack(Item("steel_ingot"), 10);
            double ingots = CubePlanet.Mass.OfItem(Item("steel_ingot")) * 10; bool changed = v.RefreshContents();
            Check(changed && Math.Abs(v.Mass - m0 - ingots) < 1e-6 && Math.Abs(v.Mass - Hand()) < 1e-6 && v.CoM.X > c0.X && !v.RefreshContents(),
                  $"10 steel ingots put into the vessel's chest add {ingots:0.#} kg to it ({CubePlanet.Mass.Text(m0)} -> {CubePlanet.Mass.Text(v.Mass)}), the centre of mass moves toward the chest");
            double before = v.Mass; Pilot.Sit(v, 0, 4, 0); double you = Pilot.Mass(), seated = v.Mass;
            PlayerInventory.Main[0] = new ItemStack(Item("steel_ingot"), 5); Pilot.UpdateMass(); double carried = v.Mass;
            PlayerInventory.Main[0] = null; Pilot.UpdateMass(); Pilot.Leave(); double after = v.Mass;
            Check(Math.Abs(seated - before - you) < 1e-6 && you >= 70 && Math.Abs(carried - seated - CubePlanet.Mass.OfItem(Item("steel_ingot")) * 5) < 1e-6 && Math.Abs(after - before) < 1e-6,
                  $"the seated player counts with the vessel: body and inventory {CubePlanet.Mass.Text(you)}, 5 more ingots in the inventory add their mass; leaving takes it all off again");
            VesselEditing.Break(v, 1, 1, 0);
            Check(v.Get(1, 1, 0) == 0 && Math.Abs(v.Mass - Hand()) < 1e-6 && Math.Abs(v.Mass - (m0 - Vessel.CellMass(Id("chest"), null))) < 1e-6,
                  $"breaking the chest takes it and its ingots off the vessel ({CubePlanet.Mass.Text(v.Mass)})");
            bool door = VesselEditing.Place(v, 1, 0, 0, Id("oak_door"), new V3(-1, 0, 0), out string wd);
            int dSt = v.StateAt(1, 0, 0); if (door) VesselEditing.Use(v, 1, 0, 0);
            Check(door && v.Get(1, 1, 0) == Id("oak_door") && v.StateAt(1, 0, 0) != dSt && VesselEditing.Parts(v, 1, 1, 0).Count == 2,
                  $"a door placed on a vessel takes 2 cells and opens with a click ({wd})");
            VesselEditing.Break(v, 0, 2, 0); var parts = Vessels.All.Where(q => q == v || q.Name.StartsWith(v.Name + " part")).ToList();
            Check(parts.Count == 2 && v.Get(0, 4, 0) == Id("command_pod") == (v.Get(0, 0, 0) == 0),
                  $"breaking the middle of a vessel's column splits it in 2 vessels ({parts.Count})");
            foreach (var q in parts) Vessels.Remove(q);
        }
        finally { Pilot.V = null; Vessels.Remove(v); P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu; Entities.DropsOn = dropsWas; }
    }

    // VESSELS.md phase 2: flight against closed formulas (overridden gravity / air, no ground), splitting, staging, landing, crashing
    static void VesselFlight()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int Facing(string block, string f) => (int)DEFS[Id(block)].State.Apply(0, System.Text.Json.JsonDocument.Parse($"{{\"facing\": \"{f}\"}}").RootElement);
        Vessel Make(V3 pos, params (int x, int y, int z, string block, string facing)[] cells)
        {
            var v = new Vessel { Pos = pos, Asleep = false, Sas = false };
            foreach (var c in cells)
            {
                int id = Id(c.block); var d = DEFS[id];
                var e = d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null;
                v.Set(c.x, c.y, c.z, id, c.facing == null ? 0 : Facing(c.block, c.facing), e);
            }
            Vessels.Add(v); return v;
        }
        void Free(double? rho = 0, double? bar = 0, V3? g = null) { VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = rho; VesselPhysics.BarOverride = bar; var gg = g ?? new V3(); VesselPhysics.GravityOverride = _ => gg; }
        void Normal() { VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; }
        V3 far = new(0, 8 * R, 0); const double h = VesselPhysics.Step;
        try
        {
            // ---- Tsiolkovsky: a pod on an engine, 3 hydrogen tanks and an oxygen tank burns in empty space; dv = Isp g0 ln(m0 / m1)
            Free();
            var rk = Make(far, (0, 0, 0, "rocket_engine", "down"), (0, 1, 0, "liquid_hydrogen_tank", null), (0, 2, 0, "liquid_hydrogen_tank", null),
                         (0, 3, 0, "liquid_hydrogen_tank", null), (0, 4, 0, "liquid_oxygen_tank", null), (0, 5, 0, "command_pod", null));
            double m0 = rk.Mass; string st1 = VesselSplit.Stage(rk); double t = 0, isp = DEFS[Id("rocket_engine")].Vessel.Engine.IspVac;
            while (t < 60 && !VesselPhysics.Get(rk).Engines[0].Out) { VesselPhysics.StepOnce(rk, h); t += h; }
            double m1 = rk.Mass, dv = rk.Vel.Len, want = isp * VesselPart.G0 * Math.Log(m0 / m1);
            Check(Math.Abs(dv - want) / want < .005 && Math.Abs(t - 28.0) < .2 && M.Dot(M.Nrm(rk.Vel), rk.Ey) > .9999 && rk.AngVel.Len < 1e-9,
                  $"Tsiolkovsky in empty space: {dv:0.0} m/s for {want:0.0} m/s (m {m0:0} -> {m1:0} kg, Isp {isp} s), burnt {t:0.00} s (the oxygen runs out at 28.0 s), straight along the rocket ({st1})");
            Vessels.Remove(rk);
            // ---- fuel lines: an engine burns only what reaches it. Tanks two cells from it (a stone between) feed it nothing; a liquid pipe round
            // the stone joins them (its arms turn to the tank and the engine), and it burns; the pipe broken, it stops again
            Free();
            var fl = Make(far, (0, 0, 0, "rocket_engine", "down"), (0, 1, 0, "stone", null), (0, 2, 0, "liquid_hydrogen_tank", null), (0, 3, 0, "liquid_oxygen_tank", null), (0, 4, 0, "command_pod", null));
            fl.Engines.Add(Vessel.CellKey(0, 0, 0)); fl.Throttle = 1;
            double Burn1() { double v0 = fl.Vel.Len; for (int i = 0; i < 20; i++) VesselPhysics.StepOnce(fl, h); return fl.Vel.Len - v0; }
            double cut = Burn1(); bool fedNot = VesselPhysics.Get(fl).Engines[0].Fuel.Length == 0;
            int pipeId = Id("liquid_pipe");
            foreach (var (x, y) in new[] { (1, 0), (1, 1), (1, 2) }) fl.Set(x, y, 0, pipeId);
            VesselEditing.Reconnect(fl);
            var pf = DEFS[pipeId].State; bool armWest = pf.Find("west").Value((uint)fl.StateAt(1, 0, 0)) == 1 && pf.Find("west").Value((uint)fl.StateAt(1, 2, 0)) == 1;
            double piped = Burn1(); bool fed = VesselPhysics.Get(fl).Engines[0].Fuel.Length == 1;
            fl.Set(1, 1, 0, 0); double broken = Burn1();
            Check(fedNot && cut < 1e-9 && fed && piped > .01 && armWest && broken < 1e-9,
                  $"fuel lines: an engine with its tanks two cells away (stone between) burns nothing (+{cut:0.000} m/s); a liquid pipe round the stone (its arms joined to the tank and the engine) feeds it (+{piped:0.00} m/s in {20 * h:0.00} s); the pipe broken, nothing again (+{broken:0.000} m/s)");
            Vessels.Remove(fl);
            // every engine and RCS thruster of the demo craft (the launch rocket, the ferry) reaches both its propellants
            string Unfed(Vessel cv) { var ci = VesselPhysics.Get(cv); var bad = ci.Engines.Where(e => VesselPhysics.Available(cv, ci, e, e.D.Fuel) <= 0 || e.D.Oxidizer != null && VesselPhysics.Available(cv, ci, e, e.D.Oxidizer) <= 0).ToList(); return $"{cv.Name}: {ci.Engines.Count - bad.Count} of {ci.Engines.Count} fed{(bad.Count > 0 ? " (not: " + string.Join(" ", bad.Select(e => $"{e.X},{e.Y},{e.Z}")) + ")" : "")}"; }
            var demoRocket = DemoWorld.BuildRocket(); string ur = Unfed(demoRocket); Vessels.Remove(demoRocket);
            string uf = Unfed(DemoWorld.BuildFerry());
            Check(!ur.Contains("(not") && !uf.Contains("(not"), $"the demo craft's engines and thrusters all reach their fuel: {ur}; {uf}");
            // ---- terminal velocity: a planks cube falling through air of 1.2 kg/m^3: v = sqrt(2 m g / (rho Cd A))
            Free(1.2, 1, new V3(0, -9.81, 0));
            var cube = Make(far, (0, 0, 0, "oak_planks", null)); double mc = cube.Mass, vt = Math.Sqrt(2 * mc * 9.81 / (1.2 * DEFS[Id("oak_planks")].DragCd));
            for (t = 0; t < 60; t += h) VesselPhysics.StepOnce(cube, h);
            Check(Math.Abs(cube.Vel.Len - vt) / vt < .005 && cube.AngVel.Len < 1e-9, $"terminal velocity of a falling planks block: {cube.Vel.Len:0.00} m/s for {vt:0.00} m/s ({mc} kg, Cd {DEFS[Id("oak_planks")].DragCd}, 1 m^2)");
            Vessels.Remove(cube);
            // ---- ballistic range in vacuum under even gravity: v0^2 sin(2a) / g
            Free(0, 0, new V3(0, -9.81, 0));
            var ball = Make(far, (0, 0, 0, "stone", null)); V3 s0 = ball.ToWorld(ball.CoM); double v0 = 50;
            ball.Vel = new V3(v0 * Math.Cos(Math.PI / 4), v0 * Math.Sin(Math.PI / 4), 0); double tf = 2 * v0 * Math.Sin(Math.PI / 4) / 9.81;
            int nst = (int)Math.Round(tf / h); for (int i = 0; i < nst; i++) VesselPhysics.StepOnce(ball, h);
            V3 dsp = ball.ToWorld(ball.CoM) - s0; double range = v0 * v0 / 9.81;
            Check(Math.Abs(dsp.X - range) < .05 * 1 + range * 1e-3 && Math.Abs(dsp.Y) < 1, $"ballistic shot at 45 degrees, 50 m/s: lands {dsp.X:0.00} m away for {range:0.00} m (height {dsp.Y:+0.00;-0.00} m at {tf:0.00} s)");
            Vessels.Remove(ball);
            // ---- a spinning, moving vessel split by a decoupler: momentum and angular momentum kept, the parts pushed apart by its impulse
            Free();
            var sp = Make(far + new V3(3, -2, 5), (0, 0, 0, "liquid_oxygen_tank", null), (0, 1, 0, "liquid_hydrogen_tank", null), (0, 2, 0, "decoupler", "down"),
                         (0, 3, 0, "liquid_hydrogen_tank", null), (0, 4, 0, "command_pod", null), (1, 4, 0, "oak_planks", null));
            sp.Vel = new V3(3, 1, -2); sp.AngVel = new V3(.3, .5, .1);
            (V3 p, V3 l) Mom(IEnumerable<Vessel> vs) { V3 p = new(), l = new(); foreach (var q in vs) { V3 c = q.ToWorld(q.CoM); p += q.Vel * q.Mass; l += M.Cross(c, q.Vel * q.Mass) + VesselPhysics.SpinMomentum(q); } return (p, l); }
            var (p0, l0) = Mom(new[] { sp }); double impulse = DEFS[Id("decoupler")].Vessel.DecouplerImpulse;
            V3 w0 = sp.AngVel; var dec = VesselPhysics.Get(sp).Decouplers; var parts = VesselSplit.Split(sp, dec);
            var (p1, l1) = Mom(parts);
            var lower = parts.First(q => q.Get(0, 0, 0) != 0); var upper = parts.First(q => q.Get(0, 4, 0) != 0);
            V3 axis = sp.DirToWorld(new V3(0, -1, 0)), rel = (lower.Vel - upper.Vel) - M.Cross(w0, lower.ToWorld(lower.CoM) - upper.ToWorld(upper.CoM));
            double sepWant = impulse / lower.Mass + impulse / upper.Mass;
            Check(parts.Count == 2 && upper.Get(0, 2, 0) == Id("decoupler") && lower.Get(0, 2, 0) == 0 && (p1 - p0).Len < 1e-6 * p0.Len && (l1 - l0).Len < 1e-6 * l0.Len
                  && Math.Abs(M.Dot(rel, axis) - sepWant) < 1e-6,
                  $"a decoupler splits a spinning vessel in 2 (it stays with the upper part): momentum kept to {(p1 - p0).Len:0.0e0}, angular momentum to {(l1 - l0).Len / l0.Len:0.0e0}; parts part at {M.Dot(rel, axis):0.000} m/s ({sepWant:0.000})");
            foreach (var q in parts) Vessels.Remove(q);
            // ---- staging: Space lights the lowest engines, then lets the lower stage go and lights the next
            var two = Make(far, (0, 0, 0, "rocket_engine", "down"), (0, 1, 0, "liquid_oxygen_tank", null), (0, 2, 0, "decoupler", "down"),
                          (0, 3, 0, "vacuum_engine", "down"), (0, 4, 0, "liquid_hydrogen_tank", null), (0, 5, 0, "command_pod", null));
            string a1 = VesselSplit.Stage(two); int lit1 = two.Engines.Count; string a2 = VesselSplit.Stage(two);
            var lowerStage = Vessels.All.FirstOrDefault(q => q != two && q.Get(0, 0, 0) == Id("rocket_engine"));
            Check(lit1 == 1 && two.Get(0, 0, 0) == 0 && two.Get(0, 3, 0) == Id("vacuum_engine") && two.Engines.Count == 1 && two.Engines.Contains(Vessel.CellKey(0, 3, 0)) && lowerStage != null && lowerStage.Engines.Count == 1,
                  $"staging: '{a1}', then '{a2}': the pod's vessel keeps the vacuum engine burning, the lower stage flies off on its own");
            Vessels.Remove(two); if (lowerStage != null) Vessels.Remove(lowerStage);
            // ---- fins behind the centre of mass: a beam of planks flying sideways through the air turns the end without fins into the flow
            Free(1.2, 1, new V3());
            Vessel Dart(int fy)
            {
                var cs = new List<(int, int, int, string, string)>(); for (int y = 0; y < 5; y++) cs.Add((0, y, 0, "oak_planks", null));
                cs.AddRange(new (int, int, int, string, string)[] { (1, fy, 0, "fin", "west"), (-1, fy, 0, "fin", "east"), (0, fy, 1, "fin", "north"), (0, fy, -1, "fin", "south") });
                return Make(far, cs.ToArray());
            }
            // in a wind tunnel: held at 60 m/s sideways, the swing dies down (the air at the ends moving with the turn damps it)
            double Fly(Vessel d) { for (t = 0; t < 60; t += h) { d.Vel = new V3(60, 0, 0); VesselPhysics.StepOnce(d, h); } Vessels.Remove(d); return M.Dot(d.Ey, M.Nrm(d.Vel)); }
            double tail = Fly(Dart(0)), nose = Fly(Dart(4));
            Check(tail > .99 && nose < -.99, $"a beam of 5 planks with 4 fins at one end, held broadside in a 60 m/s wind, turns the other end into it (top end into the wind: fins at the bottom {tail:+0.00;-0.00}, fins at the top {nose:+0.00;-0.00} after 60 s)");
            Normal();
            // ---- on the ground: a planks platform dropped from 2 m lands, stays upright and goes to sleep; a glass block from 25 m breaks
            var (up, _, ground) = SpotInFront(60); var gp = new BlockPos(); BlockPos.TryAt(ground.X + up.X * .5, ground.Y + up.Y * .5, ground.Z + up.Z * .5, out gp);
            for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) for (int y = -1; y <= 6; y++) if (gp.TryOffset(x, y, z, out var c)) c.Set(y < 0 ? Id("stone") : 0);
            var (gax, gup, gaz) = gp.Axes(); V3 ey = M.Nrm(gup), ex = M.Nrm(gax - ey * M.Dot(gax, ey)), ez = M.Cross(ex, ey);
            var plat = new List<(int, int, int, string, string)>(); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) plat.Add((x, 0, z, "oak_planks", null));
            plat.Add((0, 1, 0, "oak_planks", null)); plat.Add((0, 2, 0, "command_pod", null));
            var pl = Make(ground + up * 2 - ex * .5 - ez * .5, plat.ToArray()); pl.Ex = ex; pl.Ey = ey; pl.Ez = ez; pl.Pos = ground + up * 2 - ex * .5 - ez * .5;
            for (t = 0; t < 8 && !pl.Asleep; t += h) VesselPhysics.StepOnce(pl, h);
            V3 foot = pl.ToWorld(.5, 0, .5); double gapH = M.Dot(foot - ground, up);
            Check(pl.Asleep && M.Dot(pl.Ey, up) > .995 && Math.Abs(gapH) < .25 && pl.Count == 11, $"a vessel dropped 2 m lands upright and rests ({(pl.Asleep ? $"asleep after {t:0.0} s" : "still moving")}, base {gapH:+0.00;-0.00} m from the ground, tilt {Math.Acos(Math.Min(1, M.Dot(pl.Ey, up))) * 180 / Math.PI:0.0} deg)");
            Vessels.Remove(pl);
            var gl = Make(ground + up * 25, (0, 0, 0, "glass", null)); gl.Ex = ex; gl.Ey = ey; gl.Ez = ez; gl.Pos = ground + up * 25;
            for (t = 0; t < 5 && Vessels.All.Contains(gl); t += h) VesselPhysics.StepOnce(gl, h);
            Check(!Vessels.All.Contains(gl), $"a glass block falling 25 m breaks on the ground (crash speed {DEFS[Id("glass")].CrashSpeed} m/s)");
            Vessels.Remove(gl);
        }
        finally { Normal(); }
    }

    /// <summary>Bench --showrocket: two rockets on launch pads in front of the camera; the left one assembled into a vessel, the right one
    /// outlined as assembling would take it (the white marks).</summary>
    public static void ShowRocket()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var (up, fwd, ground) = SpotInFront(14); V3 side = M.Nrm(M.Cross(fwd, up));
        foreach (int s in new[] { -1, 1 })
        {
            V3 g = Ground(ground + side * (s * 4) + up * 6, up) + up * .5;
            if (!BlockPos.TryAt(g.X, g.Y, g.Z, out var b)) continue;
            BlockPos O(int x, int y, int z) => b.TryOffset(x, y, z, out var q) ? q : b;
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) { O(x, 0, z).Set(Id("launch_pad")); for (int y = 1; y <= 12; y++) O(x, y, z).Set(0); }
            O(2, 0, 0).Set(Id("launch_pad")); O(2, 1, 0).Set(0);
            BlockActions.Place(O(0, 1, 0), Id("rocket_engine"), -up, out _);
            string[] stack = { "liquid_hydrogen_tank", "liquid_hydrogen_tank", "liquid_hydrogen_tank", "liquid_oxygen_tank", "decoupler", "vacuum_engine", "liquid_hydrogen_tank", "liquid_oxygen_tank", "command_pod", "nose_cone" };
            for (int i = 0; i < stack.Length; i++) BlockActions.Place(O(0, 2 + i, 0), Id(stack[i]), stack[i].Contains("engine") || stack[i] == "decoupler" ? -up : fwd, out _);
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {   // fins on the lowest tank, standing out from it
                var fin = O(dx, 2, dz); var (ax, _, az) = fin.Axes();
                BlockActions.Place(fin, Id("fin"), M.Nrm(ax * -dx + az * -dz), out _);
            }
            BlockActions.Place(O(2, 1, 0), Id("launch_clamp"), M.Nrm(-fin0(b)), out _);
            var plan = VesselAssembly.Make(O(0, 10, 0));
            Console.WriteLine($"SHOWROCKET {(s < 0 ? "left" : "right")}: {(plan.Ok ? $"{plan.Cells.Count} blocks, {plan.Mass:0} kg, CoM {plan.CoMHeight:0.0} m above the pad" : plan.Why)}");
            if (!plan.Ok) continue;
            if (s < 0) VesselAssembly.Execute(plan);
            else foreach (var c in plan.Cells) Highlight.Mark(Highlight.CellCorners(c), 1f, 1f, 1f, 600);
        }
        // the camera on the ground 18 m back, looking at the middle of the two rockets
        V3 target = ground + side * -4 + up * 5, eye = Ground(ground - fwd * 9 + side * -4 + up * 20, up) + up * 2.5; eye = eye + up * Math.Max(0, M.Dot(ground - eye, up) + 2);
        C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.f = M.Nrm(target - eye); C.u = M.Nrm(up - C.f * M.Dot(up, C.f));
        static V3 fin0(BlockPos b) => b.Axes().x; // the clamp's arm reaches toward the rocket (-x)
    }

    // VESSELS.md phase 1: assembling from a launch pad, the vessel grid, mass sums, collision, drawing quads, saving, putting it back
    static void VesselGrid()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var (_, _, g0) = SpotInFront(40); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 40, z0 = PZ;
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        int W(string block, string json) => (int)DEFS[Id(block)].State.Apply(0, System.Text.Json.JsonDocument.Parse(json).RootElement);
        for (int y = -1; y <= 7; y++) for (int z = -3; z <= 3; z++) for (int x = -3; x <= 8; x++) At(x, y, z).Set(0);
        // pad 3 x 3, a stone under it, a rocket on it: engine (facing down), hydrogen tank, oxygen tank (500 kg in), pod, nose cone;
        // a chest on the side of the hydrogen tank, a planks "ladder" beside the engine; planks 3 blocks away (not touching)
        for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) At(x, 0, z).Set(Id("launch_pad"));
        At(0, -1, 0).Set(Id("stone"));
        At(0, 1, 0).Set(Id("rocket_engine"), W("rocket_engine", "{\"facing\": \"down\"}"));
        At(0, 2, 0).Set(Id("liquid_hydrogen_tank")); At(0, 3, 0).Set(Id("liquid_oxygen_tank")); At(0, 4, 0).Set(Id("command_pod")); At(0, 5, 0).Set(Id("nose_cone"));
        BlockStates.EntityOrNew(At(0, 3, 0), Id("liquid_oxygen_tank")).SetNum("fill", 500);
        At(1, 2, 0).Set(Id("chest")); BlockStates.EntityOrNew(At(1, 2, 0), Id("chest")).Inv("slots")[0] = new ItemStack(Item("steel_ingot"), 3);
        for (int y = 1; y <= 3; y++) At(-1, y, 0).Set(Id("oak_planks"));
        At(3, 1, 0).Set(Id("oak_planks"));
        var pod = At(0, 4, 0);
        // ---- refused: a ground block (not placed by a player) touching it; a machine; no pad under it
        var gp = At(2, 2, 0); var gch = chunks[ck(bi, f, gp.X >> 5, gp.Y >> 5, gp.Z >> 5)]; int gi = (gp.X & 31) + 32 * ((gp.Z & 31) + 32 * (gp.Y & 31));
        gch.d[gi] = (ushort)Id("stone"); // as if generated: in the chunk, not in the player's edits
        var bad = VesselAssembly.Make(pod);
        Check(!bad.Ok && bad.Bad is BlockPos bp && bp.Equals(gp) && bad.Why.Contains("ground"), $"assembling refused where it touches the ground beside the pad ({bad.Why})");
        gch.d[gi] = 0;
        At(1, 3, 0).Set(Id("furnace")); var badM = VesselAssembly.Make(pod); At(1, 3, 0).Set(0);
        Check(badM.Ok || !(badM.Why ?? "").Contains("can't be on a vessel"), $"assembling with a machine on it (a coal furnace) is not refused for it: machines go aboard ({(badM.Ok ? "assembled" : badM.Why)})");
        // no launch pad (VESSELS.md section 48): touching no ground it is a vessel where it is (in the air here: it falls); with the
        // ground under it, refused
        At(6, 0, 0).Set(Id("stone")); At(6, 1, 0).Set(Id("command_pod")); var airP = VesselAssembly.Make(At(6, 1, 0));
        var ug = At(6, -1, 0); var uch = chunks[ck(bi, f, ug.X >> 5, ug.Y >> 5, ug.Z >> 5)]; int ui = (ug.X & 31) + 32 * ((ug.Z & 31) + 32 * (ug.Y & 31));
        uch.d[ui] = (ushort)Id("stone"); var badP = VesselAssembly.Make(At(6, 1, 0)); uch.d[ui] = 0;
        Check(airP.Ok && airP.Cells.Count == 2 && double.IsNaN(airP.CoMHeight) && !badP.Ok && badP.Why.Contains("ground"),
              $"a pod on a stone on no launch pad: in the air it is a vessel ({(airP.Ok ? $"{airP.Cells.Count} blocks" : airP.Why)}); on the ground refused ({badP.Why})");
        // ---- the plan: 5 rocket blocks + chest + 3 planks; not the pad, the stone under it, nor the planks 3 blocks away
        var plan = VesselAssembly.Make(pod);
        var want = new[] { At(0, 1, 0), At(0, 2, 0), At(0, 3, 0), At(0, 4, 0), At(0, 5, 0), At(1, 2, 0), At(-1, 1, 0), At(-1, 2, 0), At(-1, 3, 0) };
        double handMass = 0; foreach (var p in want) handMass += Vessel.CellMass(p.Id, BlockStates.Entity(p));
        double expect = 450 + 35 + 60 + 500 + 900 + 60 + DEFS[Id("chest")].Mass + 3 * CubePlanet.Mass.OfItem(Item("steel_ingot")) + 3 * DEFS[Id("oak_planks")].Mass
                        + DEFS[Id("liquid_hydrogen_tank")].Vessel.Tank.Capacity; // tanks are placed full
        Check(plan.Ok && plan.Cells.Count == 9 && want.All(plan.Cells.Contains) && Math.Abs(plan.Mass - expect) < 1e-6 && Math.Abs(handMass - expect) < 1e-6,
              $"assembly takes the rocket, the chest and the ladder touching it, not the pad, the ground or the planks apart ({plan.Cells.Count} blocks, {plan.Mass:0} kg, expected {expect:0} kg{(plan.Ok ? "" : ": " + plan.Why)})");
        if (!plan.Ok) return;
        var worldWas = want.ToDictionary(p => p, p => (p.Id, p.State));
        var v = VesselAssembly.Execute(plan);
        Check(want.All(p => p.Id == 0) && At(0, 0, 0).Id == Id("launch_pad") && At(3, 1, 0).Id == Id("oak_planks") && Vessels.All.Contains(v) && v.Count == 9
              && v.Get(0, 0, 0) == Id("command_pod") && v.Get(0, -3, 0) == Id("rocket_engine") && v.StateAt(0, -3, 0) == worldWas[At(0, 1, 0)].State
              && v.Entity(1, -2, 0)?.Inv("slots")?[0]?.Count == 3 && BlockStates.Entity(At(1, 2, 0)) == null,
              $"assembled: the cells became air, the vessel holds 9 blocks with their states and the chest's items ({v.Count} blocks)");
        // ---- mass, centre of mass and inertia against sums over the cells by hand
        double m = 0; V3 s = new(); foreach (var (x, y, z, id, _) in v.Cells()) { double cm = Vessel.CellMass(id, v.Entity(x, y, z)); m += cm; s += new V3(x + .5, y + .5, z + .5) * cm; }
        V3 com = s * (1 / m); var I = new double[3, 3];
        foreach (var (x, y, z, id, _) in v.Cells())
        {
            double cm = Vessel.CellMass(id, v.Entity(x, y, z)); var r = new[] { x + .5 - com.X, y + .5 - com.Y, z + .5 - com.Z }; double r2 = r[0] * r[0] + r[1] * r[1] + r[2] * r[2];
            for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) I[a, b] += cm * ((a == b ? r2 : 0) - r[a] * r[b]) + (a == b ? cm / 6 : 0);
        }
        var vi = v.Inertia(); double err = 0; for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) err = Math.Max(err, Math.Abs(vi[a, b] - I[a, b]));
        Check(Math.Abs(v.Mass - m) < 1e-6 && (v.CoM - com).Len < 1e-9 && err < 1e-6 * (1 + I[0, 0]),
              $"vessel mass {v.Mass:0} kg, centre of mass ({v.CoM.X:0.000}, {v.CoM.Y:0.000}, {v.CoM.Z:0.000}), inertia ({vi[0, 0]:0}, {vi[1, 1]:0}, {vi[2, 2]:0}) kg m^2 match sums by hand (max diff {err:0.0e0})");
        // ---- frame: orthonormal, the pod where the pod was, neighbours within half a block of their planet cells
        double orth = Math.Abs(M.Dot(v.Ex, v.Ey)) + Math.Abs(M.Dot(v.Ex, v.Ez)) + Math.Abs(M.Dot(v.Ey, v.Ez)) + Math.Abs(v.Ex.Len - 1) + Math.Abs(v.Ey.Len - 1) + Math.Abs(v.Ez.Len - 1);
        double podErr = (v.ToWorld(.5, .5, .5) - pod.Center).Len, nbErr = Math.Max((v.ToWorld(1.5, -1.5, .5) - At(1, 2, 0).Center).Len, (v.ToWorld(-.5, -2.5, .5) - At(-1, 1, 0).Center).Len);
        Check(orth < 1e-9 && podErr < 1e-9 && nbErr < .5, $"vessel frame orthonormal; the pod stays put, its neighbours move {nbErr:0.00} m (true 1 m cubes on a {bands[bi].d * bands[bi].inner:0.00}..{bands[bi].d * (bands[bi].inner * 2):0.00} m grid)");
        // ---- collision and targeting
        V3 tank = v.ToWorld(.5, -1.5, .5), beside = v.ToWorld(1.5, -.5, .5), cone = v.ToWorld(.5, 1.2, .5), coneTip = v.ToWorld(.1, 1.95, .1);
        Check(Collision.SolidAt(tank.X, tank.Y, tank.Z) && !Collision.SolidAt(beside.X, beside.Y, beside.Z) && Collision.SolidAt(cone.X, cone.Y, cone.Z) && !Collision.SolidAt(coneTip.X, coneTip.Y, coneTip.Z),
              "vessel blocks are solid where their collision boxes are (tank, nose cone base), not beside them nor around the cone's tip");
        V3 eye = v.ToWorld(.5, 4, .5); var hit = Vessels.Raycast(eye, -v.Ey, 6);
        Check(hit != null && hit.V == v && hit.X == 0 && hit.Y == 1 && hit.Z == 0 && Math.Abs(hit.Dist - 2) < .06, $"a ray from above hits the nose cone's tip ({(hit == null ? "nothing" : $"{BN[hit.Id]} at {hit.Dist:0.00} m")})");
        // ---- drawing: faces between touching cubes are left out
        var mesh = VesselMesh.Build(v);
        Check(mesh.Count > 20 && mesh.Count < 9 * 6 + 20, $"vessel mesh: {mesh.Count} quads (hidden faces between touching cubes left out)");
        // ---- save, clear, load: the same vessel
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_vessels"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        string Dump(Vessel q) => string.Join(";", q.Cells().OrderBy(c => (c.x, c.y, c.z)).Select(c => $"{c.x},{c.y},{c.z}:{c.id}/{c.state}")) + $"|{q.Mass:0.###}|{q.Pos}|{q.Ex}{q.Ey}{q.Ez}|{q.Name}";
        string before = Dump(v); int vid = v.Id;
        WorldSave.SaveTo(dir, "vessels");
        bool files = File.Exists(Path.Combine(dir, "vessels", "vessels.json")) && File.Exists(Path.Combine(dir, "vessels", $"v.{vid}.bin"));
        Vessels.Clear(); WorldSave.LoadInto(dir, restorePlayer: false);
        var v2 = Vessels.All.FirstOrDefault(q => q.Id == vid);
        Check(files && v2 != null && Dump(v2) == before && v2.Entity(1, -2, 0)?.Inv("slots")?[0]?.Count == 3 && v2.Entity(0, -1, 0)?.Num("fill") == 500 && v2.Home,
              $"vessel saved to vessels/ and loaded back: same blocks, states, frame, mass, chest items and tank contents{(v2 == null ? " (missing)" : "")}");
        if (v2 == null) return;
        // ---- put back: block for block where it was, chest and tank with their contents
        Check(Vessels.PutBack(v2, out string why) && want.All(p => p.Id == worldWas[p].Id && p.State == worldWas[p].State) && !Vessels.All.Contains(v2)
              && BlockStates.Entity(At(1, 2, 0))?.Inv("slots")?[0]?.Count == 3 && BlockStates.Entity(At(0, 3, 0))?.Num("fill") == 500,
              $"a vessel that has not moved goes back into the ground block for block ({why ?? "ok"})");
        WorldSave.SaveTo(dir, "vessels");
        Check(!Directory.GetFiles(Path.Combine(dir, "vessels"), "v.*.bin").Any(), "saving again removes the file of the vessel that is gone");
        Directory.Delete(dir, true);
        for (int y = -1; y <= 7; y++) for (int z = -3; z <= 3; z++) for (int x = -3; x <= 8; x++) { BlockStates.entities.Remove(At(x, y, z).Key); At(x, y, z).Set(0); }
    }
}
