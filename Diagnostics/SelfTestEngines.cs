namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: the nuclear and ion engines. In orbit a Nuclear Engine on a liquid hydrogen tank's port burns 10 s: the speed it
    // gains is the rocket equation's at Isp 900 s, it burns hydrogen alone at 37.7 kg/s, and its reactor charges a battery beside it. An Ion
    // Engine on a liquid argon tank pushes 20 N at Isp 3,000 s while a battery powers it, and not at all once the battery is flat.
    static void EnginesTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessel Ship(string engine, int prop, out BlockEntity bat)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = new Vessel { Name = engine, Asleep = false, Sas = true };
                v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
                int wall = Id("tank_wall"), eng = Id(engine), port = Id("tank_port"), battery = Id("battery");
                for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++) if (x == 0 || x == 4 || y == 0 || y == 4 || z == 0 || z == 4) v.Set(x, y, z, wall);
                v.Set(2, 2, 0, port, 0, new BlockEntity(default, port, DEFS[port].State));
                int st = 0; var ff = DEFS[eng].State.Find("facing");
                for (int i = 0; ff != null && i < ff.Values.Length; i++) { int s = (int)ff.With(0, i); if (VesselPhysics.NorthDir(DEFS[eng], s).Z < -.9) st = s; }
                v.Set(2, 2, -1, eng, st, new BlockEntity(default, eng, DEFS[eng].State)); // its nozzle out along -z: it pushes along +z
                v.Set(3, 2, -1, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
                Vessels.Add(v); Go(v, along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len));
                var pe = BlockStates.EntityOrNew(v.At(2, 2, 0), port); pe.SetNum("prop", prop); GasRooms.Form(v.At(2, 2, 0)); BEH[port].UiSet(pe, "fill", 1);
                bat = BlockStates.EntityOrNew(v.At(3, 2, -1), battery);
                VesselPhysics.Tick(.01); return v;
            }
            void Run(Vessel v, double secs) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } }
            double Kg(Vessel v) => TankPortBehavior.Kg(TankPortBehavior.Tank(v.At(2, 2, 0)));

            // ---- nuclear: 10 s
            var nv = Ship("nuclear_engine", 0, out var nbat); var nd = DEFS[Id("nuclear_engine")].Vessel.Engine;
            Run(nv, 1); double e0 = nbat.Num("energy"); TankPortBehavior.Lumps(nv, new[] { (2, 2, 0) }); // (coasting on rails its tank's liquid isn't counted in its mass yet)
            V3 r0 = StarPos(nv), v0 = StarVel(nv); double m0 = nv.Mass, h0 = Kg(nv);
            VesselSplit.Stage(nv); nv.Throttle = 1; Run(nv, 10); nv.Throttle = 0;
            double m1 = nv.Mass, used = h0 - Kg(nv), dvT = nd.IspVac * VesselPart.G0 * Math.Log(m0 / m1), dvM = (StarVel(nv, 10) - Kepler.Propagate(r0, v0, gm, 10).v).Len;
            Check(dvT > 1 && Math.Abs(dvM / dvT - 1) < .02 && Math.Abs(used - nd.MassFlow * 10) < .03 * nd.MassFlow * 10 && Math.Abs(m0 - m1 - used) < 1,
                  $"a Nuclear Engine burns 10 s on liquid hydrogen alone: {used:0} kg ({nd.MassFlow:0.0} kg/s), {dvM:0.00} m/s gained (rocket equation at Isp {nd.IspVac:0} s: {dvT:0.00})");
            double charged = nbat.Num("energy") - e0;
            Check(charged > 50, $"its reactor charges the battery beside it: {charged:0} E in 10 s ({NuclearEngineBehavior.Power:0} E/s at most)");

            // ---- ion: powered, then not
            var iv = Ship("ion_engine", 3, out var ibat); var idf = DEFS[Id("ion_engine")].Vessel.Engine; ibat.SetNum("energy", BatteryBehavior.Capacity);
            TankPortBehavior.Lumps(iv, new[] { (2, 2, 0) }); VesselSplit.Stage(iv); iv.Throttle = 1; Run(iv, 1);
            V3 ri = StarPos(iv), vi = StarVel(iv); double mi = iv.Mass, a0 = Kg(iv), b0 = ibat.Num("energy");
            Run(iv, 10);
            double dvI = (StarVel(iv, 10) - Kepler.Propagate(ri, vi, gm, 10).v).Len, want = idf.ThrustVac * 10 / mi, argon = a0 - Kg(iv), powered = BlockStates.EntityOrNew(iv.At(2, 2, -1), Id("ion_engine")).Num("powered");
            Check(powered > .99 && Math.Abs(dvI / want - 1) < .03 && Math.Abs(argon - idf.MassFlow * 10) < .05 * idf.MassFlow * 10 && b0 - ibat.Num("energy") > idf.Power * 9,
                  $"an Ion Engine on a battery: powered {powered * 100:0} %, {dvI * 1000:0.000} mm/s in 10 s ({idf.ThrustVac:0} N on {mi / 1000:0.0} t: {want * 1000:0.000}), {argon * 1000:0.0} g of argon, {b0 - ibat.Num("energy"):0} E");
            ibat.SetNum("energy", 0); Run(iv, 1); V3 ri2 = StarPos(iv), vi2 = StarVel(iv); Run(iv, 5);
            double dvOff = (StarVel(iv, 5) - Kepler.Propagate(ri2, vi2, gm, 5).v).Len;
            Check(dvOff < 1e-6, $"with the battery flat it doesn't push ({dvOff * 1000:0.000000} mm/s in 5 s)");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset();
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
