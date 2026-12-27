namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 4c / FLUIDS.md step 3: life support. A cabin on a vessel in free fall with its Valve set to REGULATED
    // fills from an oxygen and a nitrogen tank on a dual gas pipe to sea-level air (1.013 bar, 0.21 of oxygen); the player aboard breathes
    // its oxygen into carbon dioxide and the regulator puts the oxygen back; thin air shows a HUD warning; a fuel cell's water goes into a
    // water tank on the vessel
    static void VesselLifeTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; bool onWas = P.on, flyWas = P.fly, spaceWas = P.space;
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Habitat", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            void Put(int x, int y, int z, string n, string facing = null)
            {
                int id = Id(n); var d = DEFS[id]; int st = 0;
                if (facing != null && d.State.Find("facing") is { } f) st = (int)f.With(0, Array.IndexOf(f.Values, facing));
                v.Set(x, y, z, id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            }
            BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z));
            int stone = Id("stone"), wall = Id("tank_wall");
            for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++)
                        if (x == 0 || x == 4 || y == 0 || y == 4 || z == 0 || z == 4) v.Set(x, y, z, stone);
            Put(4, 2, 2, "valve"); Put(5, 2, 2, "gas_pipe"); Put(6, 2, 2, "tank"); Put(5, 3, 2, "tank");
            // under it: a one-cell water tank with a fuel cell at its valve, run by a lamp
            for (int x = 0; x <= 2; x++) for (int y = -6; y <= -4; y++) for (int z = 0; z <= 2; z++) if (x != 1 || y != -5 || z != 1) v.Set(x, y, z, wall);
            Put(2, -5, 1, "valve"); Put(3, -5, 1, "fuel_cell"); Put(4, -5, 1, "tank"); Put(3, -4, 1, "tank"); Put(3, -6, 1, "electric_lamp");
            Vessels.Add(v);
            var o2 = E(6, 2, 2); o2.SetNum("gas", Gas.Oxygen); o2.SetNum("mol", 500);
            var n2 = E(5, 3, 2); n2.SetNum("gas", Gas.Nitrogen); n2.SetNum("mol", 1000);
            var r = GasRooms.Form(v.At(4, 2, 2));
            if (r == null) { Check(false, "a cabin on a vessel forms a room"); return; }
            bool onWas2 = P.on; P.on = false; VesselEditing.Use(v, 4, 2, 2); VesselEditing.Use(v, 4, 2, 2); P.on = onWas2; // SEALED -> VENTED -> REGULATED
            bool reg = r.Regulate && !r.Vent;
            Ticks(800);
            double pO2 = r.C.PartialBar(Substance.O2, r.Volume), out1 = 500 - new TankStore(o2).Mol + 1000 - new TankStore(n2).Mol;
            Check(reg && Math.Abs(r.Bar - Regulator.Bar) < .003 && Math.Abs(pO2 - Regulator.O2) < 1e-6 && Math.Abs(out1 - r.Mol) < 1e-6,
                  $"a cabin in orbit with its valve set to REGULATED (right click twice) fills from an oxygen and a nitrogen tank on a dual gas pipe: {r.Bar:0.000} bar, " +
                  $"{pO2:0.000} of it oxygen ({out1:0} mol out of the tanks, {r.Mol:0} in the room)");

            // the player aboard breathes: 2 hours with the regulator off, then on
            P.on = true; P.fly = false; P.p = v.ToWorld(2.5, 1, 2.5); Riding.Board(v, Vessels.PointVel(v, P.p));
            bool here = Breathing.Room() == r; r.Regulate = false;
            double o0 = r.C.G[Substance.O2], c0 = r.C.G[Substance.CO2]; Breathing.Tick(7200);
            double usedO2 = o0 - r.C.G[Substance.O2], madeCO2 = r.C.G[Substance.CO2] - c0, dropped = pO2 - r.C.PartialBar(Substance.O2, r.Volume);
            r.Regulate = true; Ticks(5); double back = r.C.PartialBar(Substance.O2, r.Volume);
            Check(here && Math.Abs(usedO2 - Breathing.O2PerS * 7200) < 1e-9 && Math.Abs(madeCO2 - Breathing.CO2PerS * 7200) < 1e-9 && Math.Abs(back - Regulator.O2) < 1e-6
                  && Math.Abs(r.C.G[Substance.CO2] - madeCO2) < 1e-9,
                  $"aboard, the player breathes the cabin's air: 2 hours use {usedO2 * 32:0} g of oxygen ({dropped:0.0000} bar) and make {madeCO2 * 44:0} g of carbon dioxide; " +
                  $"the regulator puts the oxygen back ({back:0.0000} bar), the carbon dioxide stays (nothing takes it out yet)");
            r.Regulate = false; r.SetAir(.5); string thin = Breathing.Hud() ?? "";
            r.Regulate = true; Ticks(300); string fine = Breathing.Hud(), status = BEH[Id("valve")].Describe(E(4, 2, 2));
            Check(thin.Contains("SHORT OF BREATH") && fine == null && Math.Abs(r.C.PartialBar(Substance.O2, r.Volume) - Regulator.O2) < 1e-6 && status.Contains("SHORT OF GAS"),
                  $"in 0.5 bar of air the HUD warns ('{thin.Trim()}'); the regulator brings the oxygen back and the warning goes, but its nitrogen runs out at {r.Bar:0.000} bar ('...{status[^60..]}')");

            // a fuel cell on the vessel: its water goes into the water tank at its side, not into the planet's water cycle
            var fc = E(3, -5, 1); E(4, -5, 1).SetNum("gas", Gas.Hydrogen); E(4, -5, 1).SetNum("mol", 100); E(3, -4, 1).SetNum("gas", Gas.Oxygen); E(3, -4, 1).SetNum("mol", 100);
            E(3, -6, 1).SetNum("mode", 1); var wt = GasRooms.Form(v.At(2, -5, 1));
            fc.SetNum("water_out", .9999999); /* (a lamp of 100 W asks for little) */ double res0 = WaterSim.Reservoir; Ticks(40);
            Check(wt != null && wt.Water == 1 && fc.Num("water_kept") == 1 && WaterSim.Reservoir == res0,
                  $"a fuel cell on a vessel puts the water it makes into the water tank at its side ({wt?.Water:0} unit, {fc.Num("power"):0.00} E/s)");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.ride = null; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.space = spaceWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz;
        }
    }
}
