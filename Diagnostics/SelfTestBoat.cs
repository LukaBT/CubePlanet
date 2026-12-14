namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 48: propellers, fins and rudders, the same parts in water or air. On a flat sea under 9.81 m/s^2 a boat of planks
    // (5 x 3 x 12, sealed) with a battery in its stern, a propeller under the waterline behind it, a rudder behind that and a keel of fins.
    static void BoatTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int planks = Id("oak_planks"), prop = Id("propeller"), rudder = Id("rudder"), fin = Id("fin"), battery = Id("battery"), helm = Id("helm");
        double gs = 9.81, Rw = R; V3 up0 = new(0, 1, 0), along = new(1, 0, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 1.2; VesselPhysics.BarOverride = 1; VesselPhysics.GravityOverride = p => p * (-gs / p.Len);
        Buoyancy.LevelOverride = Rw;
        int Facing(int id, string f) { var ff = DEFS[id].State.Find("facing"); int i = Array.IndexOf(ff.Values, f); return i < 0 ? 0 : (int)ff.With(0, i); }
        BlockEntity Ent(int id) => new(default, id, DEFS[id].State);
        try
        {
            // its bow at z 0, its stern at z 11: it goes along -z
            Vessel Boat(string name, bool keel, bool propUnder = true, bool charged = true)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = new Vessel { Name = name, Asleep = false, Sas = false };
                v.Ey = up0; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = up0 * (Rw - 1.8);
                for (int x = 0; x < 5; x++) for (int y = 0; y < 3; y++) for (int z = 0; z < 12; z++)
                            if (x == 0 || x == 4 || y == 0 || y == 2 || z == 0 || z == 11) v.Set(x, y, z, planks);
                int py = propUnder ? 0 : 3;
                if (!propUnder) v.Set(2, 3, 11, planks);
                var bat = Ent(battery); v.Set(2, py, 11, battery, 0, bat); bat.SetNum("energy", charged ? BatteryBehavior.Capacity : 0);
                v.Set(2, py, 12, prop, Facing(prop, "south"), Ent(prop)); // its north face astern: it pushes the boat ahead
                if (propUnder) v.Set(2, 0, 13, rudder, Facing(rudder, "east"), Ent(rudder)); // its plate fore and aft, its hinge upright
                if (keel) for (int z = 2; z <= 9; z++) v.Set(2, -1, z, fin, Facing(fin, "north")); // (the fin's plate across its x: fore and aft facing north)
                Vessels.Add(v); return v;
            }
            void Run(double secs) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } }
            double Ahead(Vessel v) => -M.Dot(v.Vel, v.Ez); // its speed along its bow
            double Heading(Vessel v) { V3 f = -v.Ez, u = M.Nrm(v.ToWorld(v.CoM)); f = M.Nrm(f - u * M.Dot(f, u)); return Math.Atan2(M.Dot(M.Cross(new V3(0, 0, -1), f), u), M.Dot(f, new V3(0, 0, -1))) * 180 / Math.PI; }
            var pd = DEFS[prop].Vessel.Prop; double P = pd.Power * WaterMachines.JoulesPerE * Propulsion.Eta;

            // ---- standing still at full throttle: the thrust momentum theory gives, in water
            var b = Boat("boat", true); Run(2); b.Throttle = 1; Run(.5);
            var pc = VesselPhysics.Get(b).Props[0]; double tw = pc.Thrust, want = Propulsion.Thrust(P, Math.Max(0, Ahead(b)), 1000, pd.Area), still = Propulsion.Thrust(P, 0, 1000, pd.Area);
            Check(Math.Abs(tw / want - 1) < .02 && tw > 20000, $"a {pd.Power:0} E/s ({pd.Power * WaterMachines.JoulesPerE / 1000:0} kW) propeller {pd.Diameter:0.0} m across under the water pushes {tw / 1000:0.0} kN (momentum theory {want / 1000:0.0} kN; standing still {still / 1000:0.0})");
            // ---- it speeds up until the water's drag takes all of it
            Run(60); double v1 = Ahead(b); Run(10); double v2 = Ahead(b);
            Check(v1 > 1.5 && Math.Abs(v2 - v1) < .05, $"at full throttle it settles at {v2:0.0} m/s ({v2 * 3.6:0} km/h, its blunt bow a 5 x 2 m plate pushing water): a minute in {v1:0.00}, ten seconds on {v2:0.00}");
            // ---- the rudder: left and right as asked, the SAS stops the turn
            double h0 = Heading(b); b.Roll = 1; Run(15); double left = Heading(b) - h0; double rud = b.Entity(2, 0, 13)?.Num("angle") ?? 0;
            b.Roll = -1; Run(30); double right = Heading(b) - h0 - left;
            b.Roll = 0; b.Sas = true; Run(15); double yaw = M.Dot(b.AngVel, up0) * 180 / Math.PI;
            Check(left > 20 && right < -20 && Math.Abs(rud) > .2 && Math.Abs(yaw) < .5,
                  $"the rudder turns it left {left:0} degrees in 15 s (turned {rud * 180 / Math.PI:+0;-0} degrees), then right {-right:0} in 30 s; with the SAS it stops turning ({yaw:0.00} deg/s)");
            // ---- astern
            b.Entity(2, 0, 11).SetNum("energy", BatteryBehavior.Capacity); // (2,000 E: 133 s at full throttle, used up by now)
            b.Sas = false; b.Throttle = 0; Run(30); b.Throttle = -1; Run(20); double back = Ahead(b);
            Check(back < -1, $"astern it goes backwards at {-back:0.0} m/s after 20 s");

            // ---- no power, no push
            var nb = Boat("flat", true, true, false); Run(1); nb.Throttle = 1; Run(5);
            Check(Math.Abs(VesselPhysics.Get(nb).Props[0].Thrust) < 1 && Math.Abs(Ahead(nb)) < .05, $"with its battery flat it doesn't push ({VesselPhysics.Get(nb).Props[0].Thrust:0} N)");

            // ---- the same propeller in the air (over the deck): the power gives (1000 / 1.2)^(1/3) times less thrust standing still
            var ab = Boat("air", true, false); Run(2); ab.Throttle = 1; Run(.3);
            double ta = VesselPhysics.Get(ab).Props[0].Thrust, ratio = still / Math.Max(ta, 1);
            Check(Math.Abs(ratio / Math.Pow(1000 / 1.2, 1 / 3.0) - 1) < .05, $"the same propeller in the air pushes {ta / 1000:0.00} kN: {ratio:0.0} times less ((1000 / 1.2)^(1/3) = {Math.Pow(1000 / 1.2, 1 / 3.0):0.0})");

            // ---- the keel: pushed sideways it slows much faster than without one
            double Drift(bool keel) { var k = Boat("drift", keel); Run(10); k.Vel += along * 2; k.Asleep = false; Run(3); return M.Dot(k.Vel, along); }
            double withK = Drift(true), without = Drift(false);
            Check(withK < without - .05, $"pushed sideways at 2 m/s, after 3 s it drifts at {withK:0.00} m/s with a keel, {without:0.00} without");

            // ---- the helm: its frame faces where it points (east here)
            var hv = Boat("helm", false); hv.Set(2, 2, 5, helm, Facing(helm, "east")); Pilot.Sit(hv, 2, 2, 5); var (hx, hy, hz) = Pilot.PodFrame(); bool helmOk = Pilot.Helm; Pilot.Leave();
            Check(helmOk && (hz - new V3(-1, 0, 0)).Len < 1e-9 && (hy - up0).Len < 1e-9 && (hx - new V3(0, 0, 1)).Len < 1e-9, $"a helm facing east: its front {-hz}, its up {hy}, its right {hx}");

            // ---- a fin's lift: 2 pi A / (A + 2) per radian up to the stall, then less; across the flow, its drag along it
            double a10 = 10 * Math.PI / 180; var (c10, d10) = Propulsion.Coeffs(a10, 1); var (c17, _) = Propulsion.Coeffs(Propulsion.Stall, 1); var (c30, d30) = Propulsion.Coeffs(30 * Math.PI / 180, 1);
            V3 fu = new(0, 0, -5), ff = Propulsion.FinForce(fu, M.Nrm(new V3(1, 0, Math.Tan(a10))), 1000, 1, 1); double q5 = .5 * 1000 * 25;
            double lift = Math.Abs(ff.X), drag = ff.Z; // (the flow along -z: lift along x, drag along +z)
            Check(Math.Abs(c10 - 2 * Math.PI / 3 * a10) < 1e-9 && c30 < c17 && d30 > d10 && Math.Abs(lift / (q5 * c10) - 1) < .01 && Math.Abs(drag / (q5 * d10) - 1) < .01,
                  $"a 1 m^2 fin at 10 degrees in water at 5 m/s: lift {lift / 1000:0.00} kN (CL {c10:0.00}; at the stall {c17:0.00}, at 30 degrees {c30:0.00}), drag {drag / 1000:0.00} kN (CD {d10:0.000}; at 30 degrees {d30:0.00})");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset(); Buoyancy.LevelOverride = null;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
