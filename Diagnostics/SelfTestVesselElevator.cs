namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: elevators aboard. On a spinning ring (radius 60, 1 g at the floor) a column of Guide Rails up the band's layers
    // with an Elevator Motor on top and a 1x1 car hung on them: the player standing in the car (aboard, Riding) is carried up to a landing
    // five layers up, toward the ring's axis, and stands on the car's floor there; the motor paid for the lift.
    static void VesselElevatorTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, flyWas = P.fly, coreWas = P.core; V3 pWas = P.p; double cx0 = C.x, cy0 = C.y, cz0 = C.z; V3 cf0 = C.f, cu0 = C.u;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); Elevator.Cars.Clear(); P.on = false;
            const int T = 14, Wd = 9; var rb = new RingBand(60, T, Wd); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Lift Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall"), stone = Id("stone"), rail = Id("guide_rail"), motorId = Id("elevator"), carId = Id("elevator_car"), stopId = Id("elevator_stop");
            for (int i = 0; i < N; i++) for (int k = 0; k < Wd; k++) v.Set(RX + i, 0, k, wall);
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 59.5);
            int X = RX + 50; const int Z = 4;
            for (int y = 1; y <= 10; y++) v.Set(X, y, Z, rail);
            v.Set(X, 11, Z, motorId, 0, new BlockEntity(default, motorId, DEFS[motorId].State)); var motor = BlockStates.EntityOrNew(v.At(X, 11, Z), motorId);
            BEH[motorId].OnPlace(v.At(X, 11, Z), motorId); motor.SetNum("energy", ElevatorBehavior.Buffer);
            v.Set(X, 5, Z - 1, stone); v.Set(X, 6, Z - 1, stopId); // a landing at layer 6: its stop on the block beside the rails
            bool can = BEH[carId].CanPlaceAt(v.At(X + 1, 1, Z), carId, out string why);
            v.Set(X + 1, 1, Z, carId); BEH[carId].OnPlace(v.At(X + 1, 1, Z), carId);
            var floors = Elevator.Floors(motor);
            Check(can && motor.Num("car") == 1 && Elevator.Rails(motor) == 10 && floors.Contains(-5) && floors.Contains(-10) && v.Get(X + 1, 1, Z) == 0 && Elevator.OnVessels == 1,
                  $"on a ring an Elevator Car hangs on its rails up the band ({(can ? "placed" : why)}): {Elevator.Rails(motor)} rails, floors {string.Join(" ", floors)} (the landing's stop at -5)");
            bool floorSolid = v.SolidLocal(v.Point(X + 1.5, .95, Z + .5)) && !v.SolidLocal(v.Point(X + 1.5, 1.2, Z + .5));
            Check(floorSolid, "the car's floor is solid aboard (where the player stands), the space over it free");
            // the player's hitbox skips the cells it finds empty (Riding.Clear): it must answer as the point-by-point test does, on the floor,
            // by the rails, the landing and the car (at the bottom here, at the landing after the ride below)
            (int n, int hits, int diff, string at, long used) SameHits()
            {
                int n = 0, hits = 0, diff = 0; string at = ""; long c0 = Riding.Cleared;
                for (double i = X - 14; i <= X + 15; i += .37)
                    for (double y = .9; y <= 12; y += .23)
                        for (double k = .2; k <= Wd - .2; k += .41)
                        {
                            V3 f = v.Point(i, y, k); Riding.NoFastClear = false; bool fast = Riding.TestHits(v, f);
                            Riding.NoFastClear = true; bool slow = Riding.TestHits(v, f); Riding.NoFastClear = false;
                            n++; if (slow) hits++; if (fast != slow) { diff++; if (at.Length == 0) at = $" (first at {i - RX:0.00},{y:0.00},{k:0.00}: fast {fast}, point by point {slow})"; }
                        }
                return (n, hits, diff, at, Riding.Cleared - c0);
            }
            var sh0 = SameHits();
            Check(sh0.diff == 0 && sh0.hits > 200 && sh0.hits < sh0.n && sh0.used > sh0.n / 3, $"the hitbox's empty-cell shortcut answers as the point-by-point test at {sh0.n} places by the lift ({sh0.hits} touch a block, the shortcut used {sh0.used} times): {sh0.diff} differ{sh0.at}");

            // the player stands in the car, aboard
            P.on = true; P.fly = false; P.core = false; P.space = false;
            V3 feet = v.ToWorld(v.Point(X + 1.5, 1.0, Z + .5)), inward = v.DirToWorld(v.CellDir(X + 1, 1, Z, new V3(0, 1, 0)));
            P.p = feet; C.f = v.DirToWorld(v.CellDir(X + 1, 1, Z, new V3(1, 0, 0))); C.u = inward; Camera.CamUpdate(0);
            Riding.Board(v, Vessels.PointVel(v, P.p));
            void Step(double dt) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, 0, 0, false, false, false); }
            for (int t = 0; t < 20; t++) Step(.05);
            double y0 = v.GridCoords(P.lp, true).Y, e0 = motor.Num("energy");
            Elevator.Call(motor, -5);
            for (int t = 0; t < 200 && Math.Abs(motor.Num("fy") - motor.Num("target")) > 1e-9; t++) Step(.05);
            for (int t = 0; t < 20; t++) Step(.05);
            double y1 = v.GridCoords(P.lp, true).Y;
            Check(P.ride == v && Math.Abs(motor.Num("fy") + 5) < 1e-9 && Math.Abs(y0 - 1) < .05 && Math.Abs(y1 - 6) < .05 && motor.Num("energy") < e0,
                  $"aboard, the car carries the player from layer {y0:0.00} up to the landing at {y1:0.00} (toward the ring's axis), still aboard ({(P.ride == v ? "yes" : "NO")}); the motor used {e0 - motor.Num("energy"):0.00} E");
            var sh1 = SameHits();
            Check(sh1.diff == 0 && sh1.used > sh1.n / 3, $"with the car up at the landing the hitbox's shortcut still answers as the point-by-point test at {sh1.n} places: {sh1.diff} differ{sh1.at}");
        }
        finally
        {
            Riding.NoFastClear = false; Vessels.Clear(); Elevator.Cars.Clear(); P.ride = null; P.space = false; Riding.InRing = false; P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
