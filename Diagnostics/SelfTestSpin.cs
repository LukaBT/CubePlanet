namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Spinning vessels (step 0 of the ring station): a dumbbell in orbit, two cabins on a 100 m truss turning about the middle so their
    /// floors feel 1 g. The spin's part of the felt gravity (outward w^2 r, Coriolis, none near the axis, nothing without spin); the player
    /// standing on a cabin floor and walking with and against the spin; an item dropped there landing behind (antispinward) where a straight
    /// line in the non-turning frame puts it; the SAS holding a spin or braking it; RCS thrusters at the ends spinning it up; coasting on
    /// rails while spinning cleanly (time warp keeps the spin exactly), stepping while wobbling.
    /// </summary>
    static void SpinTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int F(string block, string f) { var ff = DEFS[Id(block)].State.Find("facing"); return (int)ff.With(0, Array.IndexOf(ff.Values, f)); }
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        Entity drop = null;
        try
        {
            Vessels.Clear(); P.on = true; P.fly = false; P.core = false; P.space = false;
            // ---- the dumbbell: hollow cabins x 44..50 and -51..-45 (inside 45..49), y 0..6, z -10..10; a truss along x at y 3, z 0; mirror
            //      symmetric about x = 0 (cell x <-> -1 - x), so the centre of mass is on the truss's middle. Floors: the cabins' outer walls
            //      (inner faces at x = 50 and -50, 50 m from the spin axis)
            var v = new Vessel { Name = "Dumbbell", Asleep = false, Sas = false };
            V3 up = M.Nrm(face); v.Ey = up; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face; // right-handed
            int stone = Id("stone");
            for (int x = 44; x <= 50; x++) for (int y = 0; y <= 6; y++) for (int z = -10; z <= 10; z++)
                        if (x == 44 || x == 50 || y == 0 || y == 6 || z == -10 || z == 10) { v.Set(x, y, z, stone); v.Set(-1 - x, y, z, stone); }
            for (int x = -44; x <= 43; x++) if (x != 0 && x != -1) v.Set(x, 3, 0, stone);
            foreach (int x in new[] { 0, -1 }) v.Set(x, 3, 0, Id("reaction_wheel"));
            // RCS at the far ends, pushing opposite ways along z: together a pure turn about +y (the spin's way, below)
            v.Set(51, 3, 0, Id("rcs_thruster"), F("rcs_thruster", "south")); v.Set(-52, 3, 0, Id("rcs_thruster"), F("rcs_thruster", "north"));
            // their fuel against each (an engine burns only what reaches it): oxygen above, hydrogen below, the same both ends (mirror symmetric)
            foreach (int x in new[] { 51, -52 }) foreach (var (y, b) in new[] { (4, "liquid_oxygen_tank"), (2, "liquid_hydrogen_tank") }) { int id = Id(b); v.Set(x, y, 0, id, 0, new BlockEntity(default, id, DEFS[id].State)); }
            Vessels.Add(v); V3 comW = v.ToWorld(v.CoM); double w = Math.Sqrt(9.81 / 50); Go(v, along * Math.Sqrt(gm / comW.Len), v.Ey * w); // 1 g at the floors (4.2 rpm)
            V3 com = v.CoM;
            V3 Loc(V3 x) => new(M.Dot(x, v.Ex), M.Dot(x, v.Ey), M.Dot(x, v.Ez));

            // ---- the felt gravity's spin part
            V3 at50 = Loc(VesselPhysics.FeltAt(v, v.ToWorld(com.X + 50, com.Y, com.Z))), at1 = Loc(VesselPhysics.FeltAt(v, v.ToWorld(com.X + 1, com.Y, com.Z)));
            V3 run = v.DirToWorld(new V3(0, 0, -4)); // 4 m/s along the spin at the +x floor (w x r there points -z)
            double heavy = M.Dot(Loc(VesselPhysics.FeltAt(v, v.ToWorld(com.X + 50, com.Y, com.Z), run)), new V3(1, 0, 0)), light = M.Dot(Loc(VesselPhysics.FeltAt(v, v.ToWorld(com.X + 50, com.Y, com.Z), -run)), new V3(1, 0, 0));
            V3 wSave = v.AngVel, aSave = v.AngAcc; v.AngVel = Turning.W * -1; v.AngAcc = new V3();
            V3 pt = v.ToWorld(com.X + 50, com.Y, com.Z); double still = (VesselPhysics.FeltAt(v, pt, run) - (VesselPhysics.GravityAt(pt) - VesselPhysics.GravityAt(v.ToWorld(com)) - v.Accel)).Len;
            v.AngVel = wSave; v.AngAcc = aSave;
            Check(Math.Abs(at50.X - 9.81) < .02 && Math.Abs(at50.Y) < .02 && Math.Abs(at50.Z) < .02 && at1.Len < Riding.Weightless && Math.Abs(heavy - light - 4 * 4 * w) < .02 && heavy > light && still < 1e-12,
                  $"spinning at {Pilot.Rpm(w):0.00} rpm: {at50.X:0.000} m/s^2 outward 50 m from the axis, {at1.Len:0.000} at 1 m (weightless), {heavy:0.00} running 4 m/s along the spin and {light:0.00} against it (Coriolis 2 w v = {2 * w * 4:0.00}); not spinning: the spin adds nothing ({still:0e0})");

            // ---- the player on the +x cabin's floor
            void Step(double dt, double fw = 0) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, false, false, false); }
            P.p = v.ToWorld(49.97, 3.5, 6.5); C.f = v.DirToWorld(new V3(0, 0, -1)); C.u = v.DirToWorld(new V3(-1, 0, 0)); Camera.CamUpdate(0);
            Riding.Board(v, Vessels.PointVel(v, P.p)); Riding.TryUp(new V3(-1, 0, 0));
            for (int i = 0; i < 20; i++) Step(.05); // (down onto the floor: boarding moved the body out of it, sideways)
            V3 lp0 = P.lp;
            for (int i = 0; i < 60; i++) Step(.05);
            // 6 m from the cabin's middle the flat floor is off the spin's radius by 7 degrees: a gentle slope, which the floor's grip holds
            double drift = new V3(0, P.lp.Y - lp0.Y, P.lp.Z - lp0.Z).Len, settle = 50 - P.lp.X, felt = Riding.Felt.Len, want = w * w * new V3(lp0.X - Riding.H / 2 - com.X, 0, lp0.Z - com.Z).Len;
            Check(P.ride == v && !Riding.Floating && Riding.Ground && Riding.UpAxis == 0 && Riding.UpSign == -1 && drift < .01 && Math.Abs(settle) < .02 && Math.Abs(felt - want) < .01 * want,
                  $"standing in the spinning cabin 6 m from its middle the player feels {felt:0.00} m/s^2 (w^2 r at the body's middle: {want:0.00}), stands on the outer wall (up toward the axis), and the floor's grip holds them on its 7 degree slope (slid {drift:0.000} m in 3 s; feet {settle:0.000} m above the floor)");
            // walking with the spin (-z here), then against it: heavier, then lighter, by 2 w v each
            double gWith = 0, sWith = 0, gAgainst = 0, sAgainst = 0; int k1 = 0, k2 = 0;
            for (int i = 0; i < 40; i++) { Step(.05, 1); if (i >= 10) { gWith += -M.Dot(Riding.FeltMove, new V3(-1, 0, 0)); sWith += -P.lv.Z; k1++; } }
            C.f = v.DirToWorld(new V3(0, 0, 1)); Camera.CamUpdate(0);
            for (int i = 0; i < 40; i++) { Step(.05, 1); if (i >= 10) { gAgainst += -M.Dot(Riding.FeltMove, new V3(-1, 0, 0)); sAgainst += P.lv.Z; k2++; } }
            gWith /= k1; sWith /= k1; gAgainst /= k2; sAgainst /= k2;
            double predicted = 2 * w * (sWith + sAgainst);
            Check(P.ride == v && Riding.Ground && sWith > 3 && sAgainst > 3 && Math.Abs((gWith - gAgainst) - predicted) < .1 * predicted,
                  $"walking along the spin at {sWith:0.0} m/s the player weighs {gWith:0.00} m/s^2, against it at {sAgainst:0.0} m/s {gAgainst:0.00} (difference {gWith - gAgainst:0.00}, 2 w (v1 + v2) = {predicted:0.00})");

            // ---- an item let go 3 m above the floor: in the non-turning frame it goes on in a straight line at the speed it had, while the
            //      floor turns under it; it lands behind the spot below it
            V3 dropL = new(47, 3.5, .5);
            drop = Entities.DropItem(new ItemStack(GameAssets.ItemReg.Id("stone"), 1), v.ToWorld(dropL), Vessels.PointVel(v, v.ToWorld(dropL)), 10);
            EntityRiding.Board(drop, v); drop.LPos = dropL; drop.PrevL = dropL; drop.LVel = new V3(); EntityRiding.Sync(drop);
            // where the straight line meets the turning floor (local x = 50), from the vessel's frame now
            V3 c0 = v.ToWorld(v.CoM), r0 = v.ToWorld(dropL) - c0, v0 = M.Cross(StarSpin(v), r0), ax = M.Nrm(StarSpin(v)); double zHit = double.NaN, tHit = 0;
            for (double t = 0; t < 6; t += 1e-4)
            {
                V3 p = r0 + v0 * t, ex = M.Rot(v.Ex, ax, w * t), ez = M.Rot(v.Ez, ax, w * t);
                if (M.Dot(p, ex) + com.X >= 50) { zHit = M.Dot(p, ez) + com.Z; tHit = t; break; }
            }
            double tLand = 0;
            for (int i = 0; i < 1200 && !drop.OnGround; i++) { VesselPhysics.Tick(.005); EntityRiding.Step(drop, .005); tLand += .005; }
            double behind = drop.LPos.Z - dropL.Z;
            Check(drop.OnGround && drop.Ride == v && behind > .3 && Math.Abs(drop.LPos.Z - zHit) < .1 && Math.Abs(tLand - tHit) < .05,
                  $"an item let go 3 m up lands {behind:0.00} m behind the spot below it (antispinward) after {tLand:0.00} s; a straight line in the non-turning frame: {zHit - dropL.Z:0.00} m after {tHit:0.00} s");

            // ---- SAS: holding the attitude brakes the spin; holding the spin keeps it; it coasts on rails then, and time warp keeps it exactly
            P.ride = null; Riding.Unboard(); P.space = false;
            v.Sas = true; v.HoldSpin = false; bool brakeNoCoast = !VesselPhysics.CanCoast(v);
            double w0 = StarSpin(v).Len; for (int i = 0; i < 100; i++) VesselPhysics.Tick(.02); double braked = w0 - StarSpin(v).Len;
            Pilot.CycleSas(v); bool modeSpin = v.Sas && v.HoldSpin && (v.DirToWorld(v.SpinL) - StarSpin(v)).Len < 1e-12;
            bool coast = VesselPhysics.CanCoast(v); V3 ex0 = v.Ex, wv = StarSpin(v);
            VesselPhysics.Tick(3600);
            V3 exWant = M.Rot(ex0, M.Nrm(wv), wv.Len * 3600); double off = (Still(v.Ex, 3600) - exWant).Len, dw = (StarSpin(v, 3600) - wv).Len;
            Check(brakeNoCoast && braked > 0 && modeSpin && coast && off < 1e-6 && dw < 1e-12,
                  $"SAS holding the attitude brakes the spin ({braked:0.0e0} rad/s in 2 s with its wheels) and keeps it off rails; holding the spin it coasts: an hour of time warp turns it {wv.Len * 3600 / (2 * Math.PI):0.0} times, ending {off:0.0e0} from exact, spin changed {dw:0e0}");
            V3 wReal = v.AngVel; v.AngVel = M.Nrm(v.Ey + v.Ex * .3) * w - Turning.W; bool wobbleSteps = !VesselPhysics.CanCoast(v); v.AngVel = wReal;
            Check(wobbleSteps, "a spin about other than a principal axis (it would wobble) is stepped, not coasted");

            // ---- RCS spinning it up: the turning command fires the two end thrusters (a pure turn); let go, the SAS holds the new spin
            var inf = VesselPhysics.Get(v); V3 T = new(); V3 comNow = v.ToWorld(v.CoM);
            foreach (var e in inf.Engines.Where(e => e.D.Rcs)) T += M.Cross(v.ToWorld(e.At) - comNow, v.DirToWorld(e.Dir) * e.D.Thrust(0));
            V3 dwWant = VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(v)), T) * 10;
            V3 wBefore = StarSpin(v); double Ox() => v.Entity(51, 4, 0).Num("fill") + v.Entity(-52, 4, 0).Num("fill"); double ox0 = Ox();
            v.RcsTurn = new V3(0, 1, 0); for (int i = 0; i < 500; i++) VesselPhysics.Tick(.02); v.RcsTurn = new V3();
            V3 gained = StarSpin(v, 10) - wBefore; double used = ox0 - Ox();
            V3 wAfter = StarSpin(v); for (int i = 0; i < 500; i++) VesselPhysics.Tick(.02); double held = (StarSpin(v, 10) - wAfter).Len;
            Check(M.Dot(dwWant, v.Ey) > 0 && (gained - dwWant).Len < .05 * dwWant.Len && used > 0 && held < .02 * gained.Len && (Still(v.DirToWorld(v.SpinL), 10) - wAfter).Len < 1e-6,
                  $"RCS at the ends spin it up: {gained.Len:0.000e0} rad/s in 10 s (torque / inertia: {dwWant.Len:0.000e0}), {used:0.00} kg of oxygen; let go, the SAS holds the new spin (changed {held:0e0} rad/s in 10 s)");
            // ---- a tumbling wreck (a 2 x 4 x 12 slab knocked to 40 rpm about its middle axis) keeps its angular momentum and gains no spin
            {
                Vessels.Clear(); var tb = new Vessel { Name = "Wreck", Asleep = false, Sas = false, Ey = up, Ex = along }; tb.Ez = M.Cross(tb.Ex, tb.Ey); tb.Pos = face;
                for (int x = 0; x < 2; x++) for (int y = 0; y < 4; y++) for (int z = 0; z < 12; z++) tb.Set(x, y, z, stone);
                Vessels.Add(tb); Go(tb, along * Math.Sqrt(gm / tb.ToWorld(tb.CoM).Len), tb.Ey * 4.2 + tb.Ex * .3 + tb.Ez * .2);
                V3 L0 = VesselPhysics.Mul(VesselPhysics.WorldInertia(tb), StarSpin(tb)); double w0t = StarSpin(tb).Len, top = 0, E0 = M.Dot(L0, StarSpin(tb)), Emax = 0;
                for (int k = 0; k < 300 * 50; k++) { VesselPhysics.StepOnce(tb, .02); V3 wt = StarSpin(tb); top = Math.Max(top, wt.Len); Emax = Math.Max(Emax, M.Dot(VesselPhysics.Mul(VesselPhysics.WorldInertia(tb), wt), wt)); }
                V3 L1 = Still(VesselPhysics.Mul(VesselPhysics.WorldInertia(tb), StarSpin(tb)), 300); double offL = (L1 - L0).Len / L0.Len;
                Check(offL < 1e-6 && Emax < E0 * 1.05, $"a slab tumbling at {Pilot.Rpm(w0t):0} rpm for 300 s: its angular momentum {offL * 100:0.0000} % off, {Pilot.Rpm(top):0} rpm at most, {Emax / E0:0.00} x its turning energy at most");
            }
        }
        finally
        {
            if (drop != null) { drop.Removed = true; drop.Ride = null; Entities.All.Remove(drop); }
            Pilot.V = null; Vessels.Clear(); P.space = false; P.ride = null; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
