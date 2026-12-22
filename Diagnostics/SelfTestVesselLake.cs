namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: loose water on vessels and rooms' heat. A small spinning ring (radius 40, 1 g at its floor), its band a sealed
    // tube of air with a stone floor and a pit in it: water poured above the pit falls, runs off the shelf into the pit and lies level in
    // its bottom layer. Cooled under 0 C the room's lake freezes only until its heat (334 MJ a cell) has warmed the room back to 0 C; warmed,
    // the ice melts back. In a vacuum it freezes, all of it. Weightless (the ring stopped), water stays
    // where it is. A heater on a battery warms its room by what it uses.
    static void VesselLakeTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            const int T = 8, Wd = 9; var rb = new RingBand(40, T, Wd); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Lake Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall"), stone = Id("stone"), water = Blocks.Water, ice = Blocks.Ice;
            // the tube: floor (layer 0), ceiling (T-1), side walls; a stone ground 2 layers deep with a pit 12 around x 5 across, 2 deep
            const int P0 = 20, PL = 12, PZ0 = 2, PW = 5;
            bool InPit(int i, int k) => i >= P0 && i < P0 + PL && k >= PZ0 && k < PZ0 + PW;
            for (int i = 0; i < N; i++)
                for (int k = 0; k < Wd; k++)
                    for (int y = 0; y < T; y++)
                    {
                        if (y == 0 || y == T - 1 || k == 0 || k == Wd - 1) v.Set(RX + i, y, k, wall);
                        else if (y <= 2 && !InPit(i, k)) v.Set(RX + i, y, k, stone);
                    }
            int valve = Id("valve"); v.Set(RX + 100, T - 1, 4, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 39.5); // 1 g at the floor of the room (its first free layer)
            var room = GasRooms.Form(v.At(RX + 100, T - 1, 4)); room?.SetAir(1.013);
            if (room == null || room.Leaking) { Check(false, "the lake ring's tube is a sealed room"); return; }

            // ---- pour: 50 cells in a block 5 around x 5 across x 2 high above the pit's first cells, 10 more as a puddle on the shelf
            //      beside it (two cells from its edge)
            for (int i = 0; i < 5; i++) for (int k = 0; k < PW; k++) for (int y = 4; y <= 5; y++) v.Set(RX + P0 + i, y, PZ0 + k, water);
            for (int i = 0; i < 2; i++) for (int k = 0; k < PW; k++) v.Set(RX + P0 - 3 + i, 3, PZ0 + k, water);
            int Count(int id) { int n = 0; foreach (var c in v.Cells()) if (c.id == id) n++; return n; }
            long moved0 = VesselWater.Moved; Ticks(400);
            int inBottom = 0, elsewhere = 0;
            foreach (var (x, y, z, id, _) in v.Cells()) if (id == water) { if (y == 1 && InPit(x - RX, z)) inBottom++; else elsewhere++; }
            V3 felt = v.DirToCell(RX + P0, 1, 4, VesselPhysics.FeltAt(v, v.ToWorld(v.Point(RX + P0 + .5, 1.5, 4.5))));
            Check(inBottom == 60 && elsewhere == 0 && v.Wet != null && v.Wet.Active.Count + v.Wet.Waiting.Count == 0 && !room.Leaking,
                  $"on a ring spinning at 1 g (felt {felt.Len:0.00} m/s^2 along the cells' {(felt.Y < 0 ? "-y: outward" : "?")}) 50 cells of water poured above a pit and a 10 cell puddle 2 cells from its edge settle level in its bottom layer: {inBottom} of 60 there, {elsewhere} elsewhere, {VesselWater.Moved - moved0} moves, then still; the room did not change ({room.CellCount} cells, sealed)");
            double mass0 = v.Mass;

            // ---- cooled to -5 C: freezes until the room is back at 0 C
            room.Temp = 268.15; double cap = room.HeatCap;
            Ticks(30);
            int iceN = Count(ice), waterN = Count(water); double want = Math.Floor(5 * cap / VesselWater.Fusion);
            Check(iceN > 0 && waterN > 0 && iceN + waterN == 60 && Math.Abs(room.Temp - 273.15) < .3 && Math.Abs(iceN - want) <= 2,
                  $"cooled to -5 C the lake freezes only as far as its heat warms the room ({cap / 1e9:0.00} GJ/K) back to 0 C: {iceN} cells of ice (the heat says {want:0}), {waterN} still water, the room at {room.Temp - 273.15:0.00} C");
            // ---- warmed to 10 C: the ice melts again, taking its heat back
            room.Temp = 283.15; Ticks(30);
            Check(Count(ice) == 0 && Count(water) == 60 && room.Temp < 283.15 - iceN * VesselWater.Fusion / cap + .3,
                  $"warmed to 10 C it melts again: {Count(water)} cells of water, the room down to {room.Temp - 273.15:0.00} C (melting took its heat)");
            Check(Math.Abs(v.Mass - mass0) < 1e-6, "freezing and melting keep the vessel's mass (ice and water cells weigh the same a cell here: whole cells)");

            // ---- weightless: water poured in mid air stays
            V3 spin = v.AngVel; v.AngVel = new V3();
            v.Set(RX + 60, 5, 4, water); long m1 = VesselWater.Moved; Ticks(30);
            bool stays = v.Get(RX + 60, 5, 4) == water && VesselWater.Moved == m1;
            v.AngVel = spin; Ticks(20); bool fell = v.Get(RX + 60, 5, 4) == 0 && v.Get(RX + 60, 3, 4) == water;
            Check(stays && fell, $"with the ring stopped a cell of water in mid air stays put ({(stays ? "stayed" : "MOVED")}); spun up again it falls onto the ground ({(fell ? "fell" : "did not")})");
            v.Set(RX + 60, 3, 4, 0);

            // ---- a heater on a battery warms its room by the energy it uses
            int heater = Id("heater"), battery = Id("battery");
            v.Set(RX + 80, 3, 4, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
            v.Set(RX + 81, 3, 4, heater, 0, new BlockEntity(default, heater, DEFS[heater].State));
            var bat = BlockStates.EntityOrNew(v.At(RX + 80, 3, 4), battery); var he = BlockStates.EntityOrNew(v.At(RX + 81, 3, 4), heater);
            bat.SetNum("energy", BatteryBehavior.Capacity);
            Ticks(20); // (the room takes the two blocks)
            room = GasRooms.Of(v.At(RX + 100, T - 1, 4)); cap = room.HeatCap;
            double u0 = GasRooms.HullU; GasRooms.HullU = 0; // no loss through the hull while measuring
            he.SetNum("target", 293.15); room.Temp = 290; room.HeatIn = 0; double e0 = bat.Num("energy"), h0 = GasRooms.HeatAdded; Ticks(100);
            double used = e0 - bat.Num("energy"), heat = GasRooms.HeatAdded - h0, rise = room.Temp + room.HeatIn / cap - 290;
            GasRooms.HullU = u0;
            double wantH = HeaterBehavior.Power(heater) * 10 * WaterMachines.JoulesPerE;
            Check(he.Num("on") > 0 && Math.Abs(heat - wantH) < .02 * wantH && Math.Abs(rise * cap - heat) < .01 * heat,
                  $"a heater on a battery (thermostat 20 C, the room at 17 C) runs at its {HeaterBehavior.Power(heater):0} E/s: in 10 s it put {heat / 1e3:0} kJ into its room ({used:0} E out of the battery) and warmed it {rise * 1000:0.000} mK ({rise * cap / 1e3:0} kJ at {cap / 1e9:0.00} GJ/K)");
            he.SetNum("target", 283.15); Ticks(10); double e1 = bat.Num("energy"); Ticks(20);
            Check(he.Num("on") == 0 && Math.Abs(bat.Num("energy") - e1) < 1e-9, $"set to 10 C with the room at {room.Temp - 273.15:0.0} C it stays off");
            v.Set(RX + 80, 3, 4, 0); v.Set(RX + 81, 3, 4, 0);

            // ---- the room's air pumped out (a vacuum): the lake freezes, none of it lost
            Ticks(20); int wetL = 0, wetV = 0; foreach (var (x, y, z, id, _) in v.Cells()) if (id == water) { wetV++; wetL += VesselWater.Level(v, x, y, z); }
            room = GasRooms.Of(v.At(RX + 100, T - 1, 4)); room.Set(0, 0); room.Vapour = 0; room.Temp = 288.15;
            Ticks(30);
            int IceLevels() { int n = 0; foreach (var (x, y, z, id, _) in v.Cells()) if (id == ice) n += VesselWater.IceLevel(v, x, y, z); return n; }
            int iceV = Count(ice), waterV = Count(water), iceL = IceLevels();
            Check(waterV == 0 && wetV >= 60 && iceV == wetV && iceL == wetL && room.Vapour < 1e-9,
                  $"in a vacuum ({room.Bar:0.000} bar) the lake freezes: no water left, nothing boiled off ({room.Vapour:0} units of vapour): {iceV} cells of ice, {iceL / 8.0:0.0} cells' worth, of {wetV} and {wetL / 8.0:0.0} of water");
            room.SetAir(1.013); room.Temp = 288.15; Ticks(30);
            int Levels() { int n = 0; foreach (var (x, y, z, id, _) in v.Cells()) if (id == water) n += VesselWater.Level(v, x, y, z); return n; }
            Check(Count(ice) == 0 && Levels() == iceL, $"air let back in at 15 C, the ice melts into as many levels of water: {Levels() / 8.0:0.0} cells' worth ({iceL / 8.0:0.0} of ice), in {Count(water)} cells");

            // ---- saved with the room
            var saved = GasRooms.Save(); bool hasTemp = saved.Any(n => n?["temp"] != null);
            Check(hasTemp, "a room's temperature is saved with it");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset();
            VesselPhysics.NoContacts = false; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
