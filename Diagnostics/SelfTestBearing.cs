namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The Ring Bearing (VESSELS.md section 18, step 5): a 40 m ring built by a Ring Frame, a spine past a bearing in the hub's front wall
    /// (a column and a reaction wheel). Spinning for 1 g as one, engaged: two vessels joined, the angular momentum the same. FREE, the
    /// spine's SAS stops the spine and the ring spins on (its spin about the axis kept: 1 g at its floor still); an hour of time warp coasts
    /// on rails (the ring turned on at its rate). BRAKED, they end up turning together with the angular momentum kept. Saved and loaded the
    /// same. It refuses off the axis and with nothing past it.
    /// </summary>
    static void BearingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, flyWas = P.fly, coreWas = P.core; V3 pWas = P.p; double cx0 = C.x, cy0 = C.y, cz0 = C.z; V3 cf0 = C.f, cu0 = C.u; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.GravityOverride = q => q * (-gm / Math.Pow(q.Len, 3)); VesselPhysics.MuOverride = gm; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0;
        bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_bearingtest_" + Environment.ProcessId);
        try
        {
            int frame = Id("ring_frame"), bearing = Id("ring_bearing"), stone = Id("stone"), wheel = Id("reaction_wheel");
            if (bearing <= 0) { Check(false, "the Ring Bearing block exists"); return; }
            int F(int block, string fs) { var ff = DEFS[block].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Array.IndexOf(ff.Values, fs)); }
            Vessel Station(bool spine)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = new Vessel { Name = "Station", Asleep = false, Sas = false }; v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
                v.Set(0, 0, -1, stone); v.Set(0, 0, 0, frame, F(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / face.Len);
                var e = v.Entity(0, 0, 0); e.SetNum("radius", 40); e.SetNum("width", 9); e.SetNum("spokes", 2); e.SetNum("build", 1);
                for (int t = 0; t < 1000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
                v.Set(0, 0, 4, bearing, F(bearing, "south")); // in the hub's front wall, on the axis, facing along it
                if (spine) { for (int z = 5; z <= 10; z++) v.Set(0, 0, z, stone); v.Set(0, 0, 11, wheel); }
                return v;
            }
            var st = Station(true); double w = Math.Sqrt(9.81 / 39.5); st.AngVel = st.DirToWorld(new V3(0, 0, w)); // 1 g at the floor (39.5 m out)
            V3 L0 = VesselPhysics.SpinMomentum(st);
            var b = Bearings.Engage(st, 0, 0, 4, out string why);
            if (b == null) { Check(false, "engaged: " + why); return; }
            var ring = b.Ring; var spine = b.Spine; V3 L1 = Bearings.Momentum(b);
            Check(Vessels.All.Count == 2 && ring.RingCount > 0 && spine.Get(0, 0, 11) == wheel && ring.Get(0, 0, 4) == bearing && Math.Abs(b.Rate) < 1e-9 && (L1 - L0).Len < 1e-9 * L0.Len,
                  $"engaged, the bearing cuts the spinning station in two: the ring ({ring.Count} blocks) and the spine ({spine.Count}), turning together, the angular momentum the same ({(L1 - L0).Len / L0.Len:0e0} off)");

            // FREE: the spine's SAS stops the spine; the ring spins on
            spine.Sas = true; double hr0 = b.Hr;
            for (int t = 0; t < 300; t++) VesselPhysics.Tick(.1);
            V3 axis = b.Axis; double ringW = M.Dot(ring.AngVel, axis);
            V3 floor = ring.ToWorld(Vessel.RX + 50.5, 1, 4.5); double felt = VesselPhysics.FeltAt(ring, floor).Len;
            Check(spine.AngVel.Len < 1e-4 && Math.Abs(b.Hr - hr0) < 1e-9 * hr0 && Math.Abs(ringW - w) < 1e-3 * w && Math.Abs(felt - 9.81) < .1,
                  $"FREE, the spine's SAS stops the spine ({Pilot.Rpm(spine.AngVel.Len):0.0000} rpm) and the ring spins on ({Pilot.Rpm(b.Rate):0.00} rpm against it, its spin kept): {felt:0.00} m/s^2 at its floor");

            // an hour of time warp: on rails, the ring turning on at its rate
            spine.Sas = false; spine.AngVel = new V3(); double rate = b.Rate, a0 = b.Angle;
            double En() { var (_, c, vc) = Bearings.Body(b); return vc.Len2 / 2 - gm / c.Len; } // the orbit's energy (J/kg): kept on rails
            double e0 = En(); VesselPhysics.Tick(3600); double turned = Math.IEEERemainder(b.Angle - a0 - rate * 3600, 2 * Math.PI);
            Check(spine.Rail != null && Math.Abs(En() / e0 - 1) < 1e-9 && Math.Abs(turned) < 1e-6 && spine.AngVel.Len < 1e-12 && Math.Abs(b.Rate - rate) < 1e-12,
                  $"an hour of time warp coasts on rails (the orbit's energy kept to {Math.Abs(En() / e0 - 1):0e0}), the ring turned on at its rate ({turned:0e0} rad off), the spine still");

            // a lopsided ring (20 t on one side of its hall: its centre of mass off its axis), stepped as a fast game does (600 steps a second):
            // its orbit stays the same (the pair's velocity kept as it is, not made again from the ring's, which turns round with it)
            int kz = ring.Ring.W / 2; for (int i = 0; i < 20; i++) ring.Set(Vessel.RX + 30 + i, 1, kz, stone);
            double eL0 = En(); for (int t = 0; t < 6000; t++) VesselPhysics.Tick(1 / 600.0);
            Check(Math.Abs(En() / eL0 - 1) < 1e-9 && spine.AngVel.Len < 1e-12,
                  $"a lopsided ring (20 t on one side) stepped 600 times a second for 10 s keeps its orbit ({Math.Abs(En() / eL0 - 1):0e0} of its energy off; it was shaken out of orbit before)");
            for (int i = 0; i < 20; i++) ring.Set(Vessel.RX + 30 + i, 1, kz, 0);

            // BRAKED: they end up turning together, the angular momentum kept
            V3 Lb = Bearings.Momentum(b); b.Braked = true;
            for (int t = 0; t < 1200; t++) VesselPhysics.Tick(.1);
            V3 La = Bearings.Momentum(b); double together = (ring.AngVel - spine.AngVel).Len;
            Check(together < 1e-2 * w && (La - Lb).Len < 1e-6 * Lb.Len,
                  $"BRAKED, in 2 minutes ring and spine turn together ({Pilot.Rpm(spine.AngVel.Len):0.000} rpm, {together / w * 100:0.00} % apart: the brake eases in over {Bearings.BrakeTime:0} s), the angular momentum kept ({(La - Lb).Len / Lb.Len:0e0} off)");

            // a ship docks at the spine: it joins the spine (the spine keeps its grid and the bearing), the pair moves on as one
            b.Braked = false; int port = Id("docking_port");
            spine.Set(0, 0, 12, port, F(port, "south")); // on the spine's end, facing out along the axis
            var ship = new Vessel { Name = "Ship", Asleep = false, Sas = false }; ship.Ex = spine.Ex; ship.Ey = spine.Ey; ship.Ez = spine.Ez;
            ship.Set(0, 0, 0, port, F(port, "north")); ship.Set(0, 0, 1, stone); ship.Set(0, 0, 2, stone);
            ship.Pos = spine.ToWorld(0, 0, 13); Vessels.Add(ship); ship.Vel = spine.Vel;
            var pa = VesselDocking.Ports(spine).FirstOrDefault(); var pb = VesselDocking.Ports(ship).FirstOrDefault();
            int spineBefore = spine.Count; var joined = pa != null && pb != null ? VesselDocking.Dock(pa, pb, out string whyDock) : null;
            for (int t = 0; t < 10; t++) VesselPhysics.Tick(.1);
            Check(joined == spine && Bearings.Of(spine) == b && b.Spine == spine && !Vessels.All.Contains(ship) && spine.Count == spineBefore + 3 && double.IsFinite(b.Rate),
                  $"a ship docks at the spine's end: it joins the spine ({spine.Count} blocks), which keeps its grid and its bearing, and the pair moves on ({Pilot.Rpm(b.Rate):0.00} rpm against it)");

            // saved and loaded
            b.Braked = false; double ang = b.Angle, hr = b.Hr;
            var snap = VesselSave.Take((bw, e) => { }); VesselSave.Write(dir, snap, (p, bytes) => File.WriteAllBytes(p, bytes)); VesselSave.Load(dir, i => i, rr => null);
            var b2 = Bearings.All.FirstOrDefault();
            Check(b2 != null && b2.Ring.RingCount == ring.RingCount && b2.Spine.Count == spine.Count && Math.Abs(b2.Angle - ang) < 1e-12 && Math.Abs(b2.Hr - hr) < 1e-6 * Math.Abs(hr) && !b2.Braked,
                  $"saved and loaded, the bearing comes back the same (ring {b2?.Ring.Count}, spine {b2?.Spine.Count} blocks, {b2?.Angle:0.000} rad round)");

            // what it refuses
            var s2 = Station(false); string none = Bearings.Engage(s2, 0, 0, 4, out string w1) == null ? w1 : null;
            s2.Set(3, 3, 4, bearing, F(bearing, "south")); string off = Bearings.Engage(s2, 3, 3, 4, out string w2) == null ? w2 : null;
            Check(none != null && none.Contains("Nothing past it") && off != null && off.Contains("of the ring's axis"), $"it refuses with nothing past it (\"{none}\") and away from the axis (\"{off}\")");

            // ---- built by a Ring Frame with its bearing: the hub open into the spine's vestibule through the bearing's passage
            Vessels.Clear(); GasRooms.Reset();
            var fv = new Vessel { Name = "Station", Asleep = false, Sas = false }; fv.Ey = M.Nrm(face); fv.Ex = along; fv.Ez = M.Cross(fv.Ex, fv.Ey); fv.Pos = face;
            fv.Set(0, 0, -1, stone); fv.Set(0, 0, 0, frame, F(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(fv); fv.Vel = along * Math.Sqrt(gm / face.Len);
            var fe = fv.Entity(0, 0, 0); fe.SetNum("radius", 40); fe.SetNum("width", 9); fe.SetNum("spokes", 1); fe.SetNum("bearing", 1); fe.SetNum("build", 1);
            for (int t = 0; t < 1000 && fe.Num("build") > .5; t++) BEH[frame].OnTick(fe, .1);
            var fb = Bearings.All.FirstOrDefault(); var fr = fb?.Ring; var fs = fb?.Spine; int port2 = Id("docking_port");
            bool twoParts = fb != null && Vessels.All.Count == 2 && VesselDocking.Ports(fs).Any(q => q.Size == 3) && fs.Get(0, 0, 11) == Id("docking_hatch_3") && fs.Get(-3, 0, 6) == wheel && fr.Get(2, 0, 4) == bearing && fs.Sas;
            Check(twoParts, $"built with its bearing, the Ring Frame engages it: the ring ({fr?.Count} blocks) and the spine ({fs?.Count}: the vestibule, a 3 x 3 Docking Hatch in its end, a reaction wheel), the spine's SAS on");
            if (!twoParts) return;
            // the joint closed at any angle: across the seal plane, from the passage's edge (1.5 m) out to 2.45 m, every point is passage on both
            // sides or has a whole block on one of them, whichever way round the ring is (its square passage turns against the spine's)
            int gaps = 0, looked = 0; double angle0 = fb.Angle;
            foreach (double deg in new[] { 0.0, 15, 30, 45, 60, 75 })
            {
                fb.Angle = deg * Math.PI / 180; fb.Place(fb.Vcom, Bearings.Body(fb).com, 0, 0, new V3());
                V3 ax = fb.Axis, P0 = fb.Point, e1 = M.Nrm(M.Cross(ax, Math.Abs(ax.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0))), e2 = M.Cross(ax, e1);
                for (double rr = 1.55; rr <= 2.45; rr += .05)
                    for (int k = 0; k < 360; k++)
                    {
                        double t = k * Math.PI / 180; V3 at = P0 + (e1 * Math.Cos(t) + e2 * Math.Sin(t)) * rr; looked++;
                        V3 lr = fr.ToLocal(at - ax * (.03 * fb.SpineSide)), ls = fs.ToLocal(at + ax * (.03 * fb.SpineSide)), cr = fr.ToLocal(P0), cs = fs.ToLocal(P0);
                        bool inR = Math.Abs(lr.X - cr.X) < 1.5 && Math.Abs(lr.Y - cr.Y) < 1.5, inS = Math.Abs(ls.X - cs.X) < 1.5 && Math.Abs(ls.Y - cs.Y) < 1.5;
                        if (!fr.SolidLocal(lr) && !fs.SolidLocal(ls) && !(inR && inS)) gaps++; // open on both sides, and not passage into passage
                    }
            }
            fb.Angle = angle0; fb.Place(fb.Vcom, Bearings.Body(fb).com, 0, 0, new V3());
            Check(gaps == 0, $"the joint between ring and spine is closed whichever way round the ring is: across the seal plane from 1.5 m to 2.45 m out, at 0 to 75 degrees, {gaps} of {looked} points open to space (whole blocks on both sides of it: at 45 degrees plates left the corners open to space)");
            // one room through the passage: the hall, the hub and the spine's vestibule
            int valve2 = Id("valve"); fr.Set(Vessel.RX + 60, 0, 4, valve2); var room = GasRooms.Form(BlockPos.InVessel(fr.Id, Vessel.RX + 60, 0, 4));
            var vest = BlockPos.InVessel(fs.Id, 0, 0, 8); bool through = room != null && !room.Leaking && room.Contains(vest) && room.Contains(BlockPos.InVessel(fr.Id, 0, 0, 2));
            int cells0 = room?.CellCount ?? 0;
            // turned 0.7 rad round against the spine, the passage still joins them and the seal still holds (a fill done again then)
            fb.Hr = fb.Ia * .3; for (int t = 0; t < 400 && Math.Abs(Math.IEEERemainder(fb.Angle - .7, 2 * Math.PI)) > .05; t++) VesselPhysics.Tick(.02);
            var again = GasRooms.Flood(BlockPos.InVessel(fr.Id, Vessel.RX + 60, 2, 4));
            Check(through && again.State == 0 && again.List.Contains(vest) && again.List.Count == cells0,
                  $"a valve in the hall closes one room of hall, hub and the spine's vestibule through the bearing's passage ({cells0} cells); turned {fb.Angle:0.00} rad round, filled again it is still one closed room ({again.List.Count})");
            GasRooms.Reset();
            // walking through: riding the ring the spine's walls past the plane count; floating along the axis the player goes from the hub
            // into the vestibule (riding the spine then), stops at its end, and comes back
            fb.Hr = fb.Ia * M.Dot(fb.Axis, fs.AngVel); // not turning against it now
            bool wallSeen = Riding.Col(fr, new V3(2.1, -.2, 6.2)) && !fr.SolidLocal(new V3(2.5, .5, 6.5)); // the vestibule's wall, the ring has nothing there
            P.on = true; P.fly = false; P.space = false; Riding.InRing = false;
            P.p = fr.ToWorld(new V3(.5, -.4, 2.5)); Riding.Board(fr, Vessels.PointVel(fr, P.p));
            void Float(V3 dirL, int n) { for (int t = 0; t < n; t++) { C.f = fr.DirToWorld(dirL); C.u = fr.DirToWorld(new V3(0, 1, 0)); Camera.CamUpdate(.05); VesselPhysics.Tick(.05); Riding.Tick(.05, 1, 0, false, false, false); } }
            Float(new V3(0, 0, 1), 120); var rodeTo = P.ride; double endZ = fs.ToLocal(P.p).Z;
            Float(new V3(0, 0, -1), 120); var cameBack = P.ride;
            Check(wallSeen && rodeTo == fs && endZ < 11 && endZ > 8 && cameBack == fr,
                  $"riding the ring the spine's walls past the plane count; floating along the axis the player goes from the hub into the vestibule (riding the spine), stops at its end wall (feet at z {endZ:0.0}, the wall at 11) and comes back to the ring");
            P.ride = null; P.on = false;

            // ---- step 7: a ship docks at the vestibule's Docking Hatch (it comes into the spine's grid); both hatches opened, its cabin is one
            // room with the station through the hatches and the bearing's passage
            GasRooms.Reset(); var room7 = GasRooms.Form(BlockPos.InVessel(fr.Id, Vessel.RX + 60, 0, 4)); room7?.SetAir(1);
            var ferry = DemoWorld.BuildFerry(); ferry.Ex = fs.Ex; ferry.Ey = fs.Ey; ferry.Ez = fs.Ez; ferry.Pos = fs.Pos; Vessels.Add(ferry);
            bool hatchIn = DemoWorld.PlaceHatch(ferry, "docking_hatch_3", new[] { (-1, -1, 0), (1, -1, 0), (-1, 1, 0), (1, 1, 0) }, -ferry.Ez);
            var pa7 = VesselDocking.Ports(fs).FirstOrDefault(q => q.Size == 3); var pb7 = VesselDocking.Ports(ferry).FirstOrDefault(q => q.Size == 3);
            Vessel docked7 = null; if (hatchIn && pa7 != null && pb7 != null) { ferry.Pos += pa7.Face - pb7.Face; ferry.Vel = fs.Vel; docked7 = VesselDocking.Dock(pa7, pb7, out _); }
            int valveF = Id("valve"), hatch3 = Id("docking_hatch_3"); var fvc = fs.Cells().FirstOrDefault(q => q.id == valveF);
            var froom = fvc.id == valveF ? GasRooms.Form(fs.At(fvc.x, fvc.y, fvc.z)) : null; froom?.SetAir(1);
            foreach (var c in fs.Cells().Where(q => q.id == hatch3 && DEFS[hatch3].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.OpenNow(fs.At(c.x, c.y, c.z));
            for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
            var one7 = GasRooms.Of(BlockPos.InVessel(fr.Id, Vessel.RX + 60, 2, 4));
            Check(docked7 == fs && Bearings.Of(fs) == fb && one7 != null && fvc.id == valveF && one7.Contains(fs.At(fvc.x, fvc.y, fvc.z)) && !one7.Leaking && Math.Abs(one7.Bar - 1) < .01,
                  $"a ship docks at the vestibule's Docking Hatch (the spine takes it, keeping its bearing); its hatch and the station's opened, its cabin is one room with the hall through the bearing's passage ({one7?.CellCount} cells, {one7?.Bar:0.000} bar)");
            GasRooms.Reset();

            // ---- step 6: built with RCS and fuel, the spin-up autopilot spins the ring to its target with the ring's thrusters (the spine held
            // still by its SAS) and stops there; the balance readout shows a ring made lopsided, and where a counterweight goes
            Vessels.Clear(); GasRooms.Reset();
            var av = new Vessel { Name = "Station", Asleep = false, Sas = false }; av.Ey = M.Nrm(face); av.Ex = along; av.Ez = M.Cross(av.Ex, av.Ey); av.Pos = face;
            av.Set(0, 0, -1, stone); av.Set(0, 0, 0, frame, F(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(av); av.Vel = along * Math.Sqrt(gm / face.Len);
            var ae = av.Entity(0, 0, 0); ae.SetNum("radius", 40); ae.SetNum("width", 9); ae.SetNum("spokes", 2); ae.SetNum("bearing", 1); ae.SetNum("rcs", 1);
            var apl = RingFrameBehavior.PlanOf(ae); ae.SetNum("build", 1); for (int t = 0; t < 1000 && ae.Num("build") > .5; t++) BEH[frame].OnTick(ae, .1);
            var ab = Bearings.All.FirstOrDefault();
            Check(apl.Thrusters == 8 && apl.Tanks > 0 && apl.PropHeld >= apl.PropNeed && ab != null && Vessels.All.Count == 2 && ab.Balance().km < 100,
                  $"with RCS and fuel the frame puts 8 thrusters by the spokes' ends and {apl.Tanks} tanks along them ({Mass.Text(apl.PropHeld)} of propellant; 1 g takes {Mass.Text(apl.PropNeed)} with a fifth more), the ring balanced");
            if (ab == null) return;
            double fuel0 = ab.Ring.Mass; ab.TargetG = .1; ab.Auto = true; int ticks = 0; double stillMax = 0;
            while (ab.Auto && ticks < 200000) { VesselPhysics.Tick(.1); ticks++; stillMax = Math.Max(stillMax, ab.Spine.AngVel.Len); }
            double gotG = ab.RingSpin * ab.RingSpin * ab.FloorR / 9.81, burnt = fuel0 - ab.Ring.Mass;
            Check(!ab.Auto && Math.Abs(gotG - .1) < .001 && stillMax < 1e-3 && burnt > 0 && ab.Ring.RcsTurn.Len2 == 0,
                  $"the spin-up autopilot spins the ring to {gotG:0.000} g at its floor ({Pilot.Rpm(ab.RingSpin):0.00} rpm) in {ticks / 36000.0:0.0} h of game time with its RCS ({Mass.Text(burnt)} of propellant), the spine held still ({Pilot.Rpm(stillMax):0.0000} rpm at most), and stops");
            // its balance: 10 t of stone on one side of the hall, then the same opposite
            int kzb = ab.Ring.Ring.W / 2, n10 = (int)Math.Round(10000 / Vessel.CellMass(stone, null));
            for (int i = 0; i < n10; i++) ab.Ring.Set(Vessel.RX + 10 + i, 1, kzb, stone);
            var (offB, kmB, _) = ab.Balance(); int N = ab.Ring.Ring.N; double angB = Math.Atan2(offB.Y, offB.X); if (angB < 0) angB += 2 * Math.PI; int cellB = (int)(angB / ab.Ring.Ring.Da);
            var be = ab.Ring.Entity(ab.BX, ab.BY, ab.BZ) ?? BlockStates.EntityOrNew(ab.Ring.At(ab.BX, ab.BY, ab.BZ), bearing);
            UI.OpenBlockUi("ring_bearing", ab.Ring.At(ab.BX, ab.BY, ab.BZ), bearing); string bal = UI.TestLabel("balance") ?? "", bal2 = UI.TestLabel("balance2") ?? "", stt = UI.TestLabel("state") ?? ""; UI.CloseScreen();
            for (int i = 0; i < n10; i++) ab.Ring.Set(Vessel.RX + 10 + i + N / 2, 1, kzb, stone); double kmAfter = ab.Balance().km;
            Check(kmB > 9000 * 35 && Math.Abs(cellB - (10 + n10 / 2)) <= 2 && bal.StartsWith("Off balance") && bal2.Contains($"cell {(10 + n10 / 2 + N / 2) % N}".Substring(0, 6)) && kmAfter < 100 && stt.Contains("g at its floor"),
                  $"10 t on one side: \"{bal}\" / \"{bal2}\"; the same opposite and it is balanced again ({kmAfter / 1000:0.00} t m); its screen: \"{stt}\"");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            Vessels.Clear(); GasRooms.Reset(); Entities.DropsOn = dropsWas; P.ride = null; P.space = false; Riding.InRing = false;
            P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0; Camera.CamUpdate(0);
            VesselPhysics.NoContacts = false; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null;
        }
    }
}
