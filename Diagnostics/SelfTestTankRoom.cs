namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Tanks as sealed spaces (VESSELS.md section 19, step 1): a box of tank walls 3 x 3 inside, a bulkhead across it, liquid hydrogen below
    /// and liquid oxygen above behind two Tank Ports, a rocket engine under it piped to both. Filled, the tanks are their rooms' volumes of
    /// liquid and the vessel's mass (its centre of mass up in the tanks); burnt in empty space, Tsiolkovsky with the mixture the engine
    /// takes; a wall broken, the oxygen runs out into space.
    /// </summary>
    static void TankRoomTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int F(string block, string f) { var ff = DEFS[Id(block)].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Array.IndexOf(ff.Values, f)); }
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 far = new V3(0, 8 * R, 0);
        bool onWas = P.on; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = _ => new V3();
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            int wall = Id("tank_wall"), port = Id("tank_port"), pipe = Id("liquid_pipe"), eng = Id("rocket_engine");
            var v = new Vessel { Name = "Tanker", Asleep = false, Sas = false }; v.Ex = new V3(1, 0, 0); v.Ey = new V3(0, 1, 0); v.Ez = new V3(0, 0, 1); v.Pos = far;
            // the box: x, z -2..2, y 1..12 (inside 3 x 3, y 2..11); the bulkhead at y 8: hydrogen y 2..7 (54 m3), oxygen y 9..11 (27 m3)
            for (int x = -2; x <= 2; x++) for (int y = 1; y <= 12; y++) for (int z = -2; z <= 2; z++)
                        if (Math.Abs(x) == 2 || Math.Abs(z) == 2 || y == 1 || y == 12 || y == 8) v.Set(x, y, z, wall);
            foreach (var (y, prop) in new[] { (4, 0), (10, 1) }) { v.Set(2, y, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); v.Entity(2, y, 0).SetNum("prop", prop); }
            v.Set(0, 0, 0, eng, F("rocket_engine", "down"));
            for (int y = 0; y <= 10; y++) v.Set(3, y, 0, pipe); v.Set(2, 0, 0, pipe); v.Set(1, 0, 0, pipe); // from both ports down the side to the engine
            Vessels.Add(v);
            var rH = GasRooms.Form(BlockPos.InVessel(v.Id, 2, 4, 0)); var rO = GasRooms.Form(BlockPos.InVessel(v.Id, 2, 10, 0));
            var beh = (TankPortBehavior)BEH[port]; double dry = v.Mass, cy0 = v.CoM.Y;
            beh.UiSet(v.Entity(2, 4, 0), "fill", 1); beh.UiSet(v.Entity(2, 10, 0), "fill", 1);
            var inf = VesselPhysics.Get(v); VesselPhysics.Burn(v, inf, v.ToWorld(v.CoM), 0, 0); // (the tanks' liquid counted: its lumps)
            double kgH = TankPortBehavior.Kg(rH), kgO = TankPortBehavior.Kg(rO), wet = v.Mass;
            bool shape = rH != null && rO != null && Math.Abs(rH.Free - 54) < 1e-6 && Math.Abs(rO.Free - 27) < 1e-6 && Math.Abs(kgH - 54 * 70.85) < 1 && Math.Abs(kgO - 27 * 1141) < 1
                         && Math.Abs(wet - dry - kgH - kgO) < 1 && v.CoM.Y > cy0 + .5 && inf.Engines.Count == 1 && inf.Engines[0].Fuel.Length == 1;
            Check(shape, $"two sealed spaces behind Tank Ports are tanks: {rH?.Free:0} m3 of liquid hydrogen ({Mass.Text(kgH)}) and {rO?.Free:0} m3 of liquid oxygen ({Mass.Text(kgO)}), filled the vessel's mass ({Mass.Text(dry)} dry, {Mass.Text(wet)} full), its centre of mass up in them ({cy0:0.0} -> {v.CoM.Y:0.0}); the engine piped to both");
            // burnt: everything the engine takes comes out of the two rooms, at its mixture; Tsiolkovsky
            v.Engines.Add(Vessel.CellKey(0, 0, 0)); v.Throttle = 1; double m0 = v.Mass, t = 0, h = VesselPhysics.Step;
            while (t < 600 && !VesselPhysics.Get(v).Engines[0].Out) { VesselPhysics.StepOnce(v, h); v.AngVel = new V3(); t += h; } // (held straight: the ports and pipes on one side put its mass off the engine's line)
            VesselPhysics.Burn(v, VesselPhysics.Get(v), v.ToWorld(v.CoM), 0, 0);
            double m1 = v.Mass, usedH = kgH - TankPortBehavior.Kg(rH), usedO = kgO - TankPortBehavior.Kg(rO), ed = DEFS[eng].Vessel.Engine.IspVac;
            double dv = v.Vel.Len, want = ed * VesselPart.G0 * Math.Log(m0 / m1), mix = DEFS[eng].Vessel.Engine.Mix;
            Check(Math.Abs(dv - want) / want < .01 && Math.Abs(usedO / usedH - mix) < .01 * mix && Math.Abs(m0 - m1 - usedH - usedO) < 1,
                  $"burnt in empty space: {dv:0} m/s for Tsiolkovsky's {want:0} (m {Mass.Text(m0)} -> {Mass.Text(m1)}), {Mass.Text(usedO)} of oxygen to {Mass.Text(usedH)} of hydrogen ({usedO / usedH:0.00}: the engine's mixture {mix}); {t:0} s until the {(TankPortBehavior.Kg(rH) < 1 ? "hydrogen" : "oxygen")} ran out");
            // a hole in the oxygen tank's wall: it runs out into space
            v.Engines.Clear(); v.Throttle = 0; beh.UiSet(v.Entity(2, 10, 0), "fill", 1); double before = TankPortBehavior.Kg(rO = TankPortBehavior.Tank(BlockPos.InVessel(v.Id, 2, 10, 0)));
            v.Set(0, 12, 0, 0); for (int k = 0; k < 20; k++) GasRooms.Work(1000);
            var rO2 = TankPortBehavior.Tank(BlockPos.InVessel(v.Id, 2, 10, 0)); for (int k = 0; k < 30; k++) GasRooms.Tick(.1);
            double after = TankPortBehavior.Kg(rO2);
            Check(rO2 != null && rO2.Leaking && after < before * .7 && after > 0, $"a hole in the oxygen tank's top: it runs out into space (pushed by its own vapour) ({Mass.Text(before)} -> {Mass.Text(after)} in 3 s: at 13 m/s through a square metre, 8 of its 27 m3 a second at first)");

            // ---- methane (step 2): the same tanker with methane below and a Methane Engine: 54 m3 is 22.8 t (a sixth of hydrogen's volume
            // for its mass), burnt at its mix of 3.6
            Vessels.Clear(); GasRooms.Reset();
            var w = new Vessel { Name = "Methalox", Asleep = false, Sas = false }; w.Ex = new V3(1, 0, 0); w.Ey = new V3(0, 1, 0); w.Ez = new V3(0, 0, 1); w.Pos = far;
            for (int x = -2; x <= 2; x++) for (int y = 1; y <= 12; y++) for (int z = -2; z <= 2; z++)
                        if (Math.Abs(x) == 2 || Math.Abs(z) == 2 || y == 1 || y == 12 || y == 8) w.Set(x, y, z, wall);
            foreach (var (y, prop) in new[] { (4, 2), (10, 1) }) { w.Set(2, y, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); w.Entity(2, y, 0).SetNum("prop", prop); }
            int meng = Id("methane_engine"); w.Set(0, 0, 0, meng, F("methane_engine", "down"));
            for (int y = 0; y <= 10; y++) w.Set(3, y, 0, pipe); w.Set(2, 0, 0, pipe); w.Set(1, 0, 0, pipe);
            Vessels.Add(w);
            var rM = GasRooms.Form(BlockPos.InVessel(w.Id, 2, 4, 0)); var rX = GasRooms.Form(BlockPos.InVessel(w.Id, 2, 10, 0));
            beh.UiSet(w.Entity(2, 4, 0), "fill", 1); beh.UiSet(w.Entity(2, 10, 0), "fill", 1); VesselPhysics.Burn(w, VesselPhysics.Get(w), w.ToWorld(w.CoM), 0, 0);
            double kgM = TankPortBehavior.Kg(rM), kgX = TankPortBehavior.Kg(rX), mm0 = w.Mass, tm = 0;
            w.Engines.Add(Vessel.CellKey(0, 0, 0)); w.Throttle = 1;
            while (tm < 600 && !VesselPhysics.Get(w).Engines[0].Out) { VesselPhysics.StepOnce(w, h); w.AngVel = new V3(); tm += h; }
            VesselPhysics.Burn(w, VesselPhysics.Get(w), w.ToWorld(w.CoM), 0, 0);
            var med = DEFS[meng].Vessel.Engine; double mm1 = w.Mass, usedM = kgM - TankPortBehavior.Kg(rM), usedX = kgX - TankPortBehavior.Kg(rX);
            double dvM = w.Vel.Len, wantM = med.IspVac * VesselPart.G0 * Math.Log(mm0 / mm1);
            Check(Math.Abs(kgM - 54 * 422.6) < 1 && Math.Abs(dvM - wantM) / wantM < .01 && Math.Abs(usedX / usedM - med.Mix) < .01 * med.Mix,
                  $"methane: 54 m3 of it is {Mass.Text(kgM)} (hydrogen: 3.83 T); a Methane Engine ({med.Thrust(0) / 1000:0} kN, Isp {med.IspVac} s) burns it with oxygen at {usedX / usedM:0.00} (its mix {med.Mix}): {dvM:0} m/s for Tsiolkovsky's {wantM:0}, {tm:0} s");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
        }
    }
}
