namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 2: aboard a moving vessel. In a closed 5 x 5 x 5 cabin in orbit the player floats, pushes across it and
    // stops at the wall; under thrust they are pressed to the floor and walk on it; the view turns with the cabin; far out of it they fly
    // freely again
    static void RidingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); P.on = true; P.fly = false; P.core = false; P.space = false;
            // a hollow steel box: inside x, y, z = 1..5
            var v = new Vessel { Name = "Cabin", Asleep = false, Sas = false };
            V3 up = M.Nrm(face); v.Ey = up; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int steel = Id("stone");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++)
                        if (x == 0 || x == 6 || y == 0 || y == 6 || z == 0 || z == 6) v.Set(x, y, z, steel);
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            void Step(double dt, double fw = 0, double accel = 0, bool jump = false)
            {
                VesselPhysics.Tick(dt); if (accel != 0) v.Vel += v.Ey * (accel * dt);
                Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, jump, false, false);
            }
            // floating in the middle, looking along the cabin's x
            P.p = v.ToWorld(3.5, 2.5, 3.5); C.f = v.Ex; C.u = v.Ey; Camera.CamUpdate(0);
            Riding.Board(v, Vessels.PointVel(v, P.p));
            for (int i = 0; i < 40; i++) Step(.05);
            double drift = (P.lp - new V3(3.5, 2.5, 3.5)).Len; bool floating = Riding.Floating && P.ride == v;
            for (int i = 0; i < 80; i++) Step(.05, fw: 1);
            double reachX = P.lp.X, speedX = P.lv.X;
            Check(floating && drift < .01 && reachX > 5.6 && reachX < 5.8 && Math.Abs(speedX) < 1e-9 && !Riding.Col(v, P.lp),
                  $"in a closed cabin in orbit the player floats (drifted {drift:0.0000} m in 2 s), pushes along the view and stops at the wall (feet at x {reachX:0.00}, inside 1..6)");
            // a push up, then let go: they steady themselves within 2 s (not on into the ceiling); flying is refused aboard, and a flying
            // flag from before (a saved world) is dropped: it would leave them at a standstill over the ground while the cabin flies on
            P.lp = new V3(reachX, 2, 3.5); P.lv = new V3(0, 1.5, 0);
            for (int i = 0; i < 40; i++) Step(.05);
            double rose = P.lp.Y - 2, left = P.lv.Len;
            PlayerPhysics.ToggleFly(); bool refused = !P.fly; P.fly = true;
            for (int i = 0; i < 20; i++) Step(.05);
            Check(rose > .5 && rose < 1 && left < .05 && refused && !P.fly && P.ride == v && P.lv.Len < .05,
                  $"floating, a push up at 1.5 m/s carries the player {rose:0.00} m and they steady themselves ({left:0.000} m/s left after 2 s); flying is refused aboard and they stay in the cabin");
            // the engines push the cabin up at 3 m/s^2: the player lands on its floor, then walks
            for (int i = 0; i < 60; i++) Step(.05, accel: 3);
            bool landed = !Riding.Floating && Riding.Ground && Riding.UpAxis == 1 && Riding.UpSign == 1 && Math.Abs(P.lp.Y - 1) < .05;
            double felt = Riding.Felt.Len; C.f = -v.Ex; double x0 = P.lp.X;
            for (int i = 0; i < 20; i++) Step(.05, fw: 1, accel: 3);
            double walked = x0 - P.lp.X;
            Check(landed && Math.Abs(felt - 3) < .1 && walked > 2.5 && Riding.Ground,
                  $"under 3 m/s^2 of thrust the player is pressed to the floor (feels {felt:0.00} m/s^2, feet at y {P.lp.Y:0.00}) and walks {walked:0.0} m in 1 s");
            // the cabin turns 90 degrees (slowly: 1.5 rpm, so its spin presses the player outward by only 0.06 m/s^2 and they still
            // float; SpinTest has faster spins): the view turns with it
            V3 fl = new(M.Dot(C.f, v.Ex), M.Dot(C.f, v.Ey), M.Dot(C.f, v.Ez));
            v.AngVel = v.Ez * (Math.PI / 2 / 10); for (int i = 0; i < 200; i++) Step(.05); v.AngVel = new V3();
            V3 fl2 = new(M.Dot(C.f, v.Ex), M.Dot(C.f, v.Ey), M.Dot(C.f, v.Ez)); double turned = Math.Acos(Math.Clamp(M.Dot(v.Ey, up), -1, 1)) * 180 / Math.PI;
            Check((fl2 - fl).Len < .02 && turned > 80 && P.ride == v && !Riding.Col(v, P.lp),
                  $"the cabin turns {turned:0} degrees and the view turns with it (moved {(fl2 - fl).Len:0.000} in the cabin's frame)");
            // out through a hole and away: free flight again
            v.Set(6, 3, 3, 0); v.Set(6, 2, 3, 0); v.Set(6, 1, 3, 0); P.lp = new V3(3.5, 1, 3.5); P.lv = new V3(); C.f = v.Ex; Camera.CamUpdate(0);
            for (int i = 0; i < 200 && P.ride != null; i++) Step(.05, fw: 1);
            Check(P.ride == null && P.space && (P.vel - Vessels.PointVel(v, P.p)).Len > 1, $"out through a hole in its wall and {Riding.Reach} m away the player flies freely ({(P.vel - Vessels.PointVel(v, P.p)).Len:0.0} m/s away from it)");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); P.space = false; P.ride = null; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
