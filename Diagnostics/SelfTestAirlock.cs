namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 16 step 3: a vessel in orbit, a 5 x 3 x 3 room and a 3 x 3 x 3 airlock chamber beside it: a 2 x 2 Pressure Hatch in
    // the bulkhead between them (inner), another in the chamber's outer wall (outer), an Airlock Panel in the bulkhead facing into the
    // chamber, a cable behind it (so it is a wall of the room too) to a charged battery. Clicking the outer hatch cycles out: the air is pumped back into the room, the rest vented,
    // the outer hatch opens; clicking the inner one cycles in; without power the pump waits
    static void AirlockTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        if (!GameAssets.BlockReg.Has("airlock_panel")) { Check(false, "the Airlock Panel block exists"); return; }
        int hatch = Id("pressure_hatch_2"), panel = Id("airlock_panel"), wall = Id("tank_wall"), valve = Id("valve"), battery = Id("battery"), cable = Id("copper_cable");
        bool onWas = P.on;
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)), ax = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
            var v = new Vessel { Name = "Airlock", Asleep = false, Sas = false, Ex = ax, Ey = up, Ez = M.Cross(ax, up), Pos = up * (R * 3) };
            // walls: x 0..10, y and z 0..4; the bulkhead at x = 6; openings for the hatches (y, z 1..2) at x = 6 and x = 10
            for (int x = 0; x <= 10; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++)
                        if (x is 0 or 6 or 10 || y is 0 or 4 || z is 0 or 4) if (!(x is 6 or 10 && y is 1 or 2 && z is 1 or 2)) v.Set(x, y, z, wall);
            v.Set(0, 2, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            v.Set(6, 3, 2, 0); // the panel's place
            Vessels.Add(v);
            bool placed = VesselEditing.Place(v, 6, 1, 1, hatch, v.Ex, out string w1) & VesselEditing.Place(v, 10, 1, 1, hatch, v.Ex, out string w2)
                        & VesselEditing.Place(v, 6, 3, 2, panel, -v.Ex, out string w3) & VesselEditing.Place(v, 5, 3, 1, battery, v.Ex, out string w4)
                        & VesselEditing.Place(v, 5, 3, 2, cable, v.Ex, out string w5);
            var bat = v.Entity(5, 3, 1) ?? BlockStates.EntityOrNew(v.At(5, 3, 1), battery); bat?.SetNum("energy", 2000);
            var room = GasRooms.Form(v.At(0, 2, 2)); var lockRoom = GasRooms.Form(v.At(6, 3, 2));
            if (!placed || room == null || lockRoom == null || room == lockRoom) { Check(false, $"a room, an airlock chamber, two hatches and a panel ({w1} {w2} {w3} {w4} {w5}; rooms {room != null} {lockRoom != null})"); return; }
            room.SetAir(1.013); lockRoom.SetAir(1.013);
            var pe = BlockStates.EntityOrNew(v.At(6, 3, 2), panel); var ch = AirlockBehavior.Find(v.At(6, 3, 2));
            Check(ch != null && ch.Inner.Count == 1 && ch.Outer.Count == 1 && ch.Inner[0].X == 6 && ch.Outer[0].X == 10 && ch.InnerRoom == room && ch.Room == lockRoom && ch.Cells.Count == 27,
                  $"the panel finds its chamber ({ch?.Cells.Count} cells), the inner hatch (a {room.Volume:0} m^3 room behind it) and the outer one (space)");

            // the inner hatch opened by hand (the same pressure on both sides): the chamber is part of the room
            VesselEditing.Use(v, 6, 2, 2); Ticks(30); bool joinedUp = GasRooms.Around(v.At(8, 2, 2)) == room;
            // out: clicked, the outer hatch (1 bar against space) asks the panel to cycle
            double n0 = room.Mol * (room.Volume - 27) / room.Volume, c0 = room.Mol - n0, e0 = bat?.Num("energy") ?? 0;
            VesselEditing.Use(v, 10, 2, 2);
            int t = 0, pumpT = 0; double atPumpEnd = -1;
            while (t < 3000 && (pe.Num("step") != 0 || !HatchBehavior.IsOpen(ch.Outer[0])))
            {
                Ticks(1); t++;
                if (pe.Num("step") == 2) pumpT++; else if (pumpT > 0 && atPumpEnd < 0) atPumpEnd = GasRooms.All.GetValueOrDefault(v.At(6, 3, 2).Key)?.Bar ?? -1; // the chamber's room (formed again)
            }
            var mainI = CubePlanet.Electric.MainPart(v.At(6, 1, 1)); var mainO = CubePlanet.Electric.MainPart(v.At(10, 1, 1));
            double back = (room.Mol - n0) / c0, used = e0 - (bat?.Num("energy") ?? 0), kwh = used * WaterMachines.JoulesPerE / 3.6e6;
            Check(joinedUp && HatchBehavior.IsOpen(mainO) && !HatchBehavior.IsOpen(mainI) && back > .85 && back < .91 && Math.Abs(atPumpEnd - .1) < .01 && pumpT > 300 && pumpT < 1200 && used > 0,
                  $"cycling out from the inner hatch open (joined {joinedUp}): it shuts, {pumpT / 10.0:0} s pumping the chamber down to {atPumpEnd:0.000} bar puts {back * 100:0.0} % of its air back in the room ({room.Bar:0.000} bar now) for {used:0} E ({kwh:0.00} kWh), the rest vented, the outer hatch open ({t / 10.0:0} s in all)");

            // in: the inner hatch (1.1 bar against the open chamber) asks to cycle in; outer shuts, air comes in, inner opens
            Ticks(30); double nIn = room.Mol;
            VesselEditing.Use(v, 6, 2, 2); t = 0;
            while (t < 3000 && (pe.Num("step") != 0 || !HatchBehavior.IsOpen(mainI))) { Ticks(1); t++; }
            Ticks(30); var one = GasRooms.Around(v.At(3, 2, 2));
            Check(HatchBehavior.IsOpen(mainI) && !HatchBehavior.IsOpen(mainO) && one != null && one == GasRooms.Around(v.At(8, 2, 2)) && Math.Abs(one.Mol - nIn) < 1e-6 * nIn,
                  $"cycling in: the outer hatch shuts, air comes in from the room, the inner hatch opens in {t / 10.0:0} s: one room again ({one?.Bar:0.000} bar, no air lost)");

            // no power: cycling out it shuts the inner hatch and then waits
            bat?.SetNum("energy", 0); BEH[panel].OnUse(v.At(6, 3, 2), panel, v.StateAt(6, 3, 2)); Ticks(150);
            string hud = BEH[panel].Describe(pe);
            Check(pe.Num("step") == 2 && hud.Contains("NO POWER") && !HatchBehavior.IsOpen(mainI) && !HatchBehavior.IsOpen(mainO), $"without power the pump waits: '{hud}'");
        }
        finally { P.on = onWas; Vessels.Clear(); GasRooms.Reset(); }
    }
}
