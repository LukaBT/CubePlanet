namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 16 step 3: a vessel in orbit, a 5 x 3 x 3 room and a 3 x 3 x 3 airlock chamber beside it: a 2 x 2 Pressure Hatch in
    // the bulkhead between them (inner), another in the chamber's outer wall (outer), an Airlock Panel in the bulkhead facing into the
    // chamber; in the room behind it a Gas Compressor with its back on the panel, a 200 bar bottle at its front (150 bar of air in it) and two
    // charged batteries. Clicking the outer hatch cycles out: the compressor pumps the chamber's air into the bottle, the rest is vented, the
    // outer hatch opens; clicking the inner one cycles in: the bottle fills the chamber in about a second. Without power the airlock waits for
    // its compressor; with no compressor at all it vents the air
    static void AirlockTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        if (!GameAssets.BlockReg.Has("airlock_panel")) { Check(false, "the Airlock Panel block exists"); return; }
        int hatch = Id("pressure_hatch_2"), panel = Id("airlock_panel"), wall = Id("tank_wall"), valve = Id("valve"), battery = Id("battery"),
            comp = Id("gas_compressor"), bottle = Id("high_pressure_tank");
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
            // the compressor goes on before the bottle: the panel is the only gas block it touches, so its back (intake) turns to it
            bool placed = VesselEditing.Place(v, 6, 1, 1, hatch, v.Ex, out string w1) & VesselEditing.Place(v, 10, 1, 1, hatch, v.Ex, out string w2)
                        & VesselEditing.Place(v, 6, 3, 2, panel, -v.Ex, out string w3) & VesselEditing.Place(v, 5, 3, 2, comp, v.Ex, out string w4)
                        & VesselEditing.Place(v, 4, 3, 2, bottle, v.Ex, out string w5)
                        & VesselEditing.Place(v, 5, 3, 1, battery, v.Ex, out _) & VesselEditing.Place(v, 5, 3, 3, battery, v.Ex, out _);
            var bats = new[] { v.At(5, 3, 1), v.At(5, 3, 3) }.Select(q => v.Entity(q.X, q.Y, q.Z) ?? BlockStates.EntityOrNew(q, battery)).ToList();
            foreach (var b in bats) b?.SetNum("energy", 2000);
            var ce = v.Entity(5, 3, 2) ?? BlockStates.EntityOrNew(v.At(5, 3, 2), comp); ce?.SetNum("target", 200); ce?.SetNum("on", 1);
            var tank = new TankStore(v.Entity(4, 3, 2) ?? BlockStates.EntityOrNew(v.At(4, 3, 2), bottle)); tank.Set(3, tank.MolAt(150), Gas.AirComp);
            var room = GasRooms.Form(v.At(0, 2, 2)); var lockRoom = GasRooms.Form(v.At(6, 3, 2));
            if (!placed || ce == null || room == null || lockRoom == null || room == lockRoom) { Check(false, $"a room, an airlock chamber, two hatches, a panel, a compressor and a bottle ({w1} {w2} {w3} {w4} {w5}; rooms {room != null} {lockRoom != null})"); return; }
            room.SetAir(1.013); lockRoom.SetAir(1.013);
            var pe = BlockStates.EntityOrNew(v.At(6, 3, 2), panel); var ch = AirlockBehavior.Find(v.At(6, 3, 2));
            var dir = WaterMachines.Dir(ce); var tanks = AirlockBehavior.Tanks(v.At(6, 3, 2), 3);
            Check(ch != null && ch.Inner.Count == 1 && ch.Outer.Count == 1 && ch.Inner[0].X == 6 && ch.Outer[0].X == 10 && ch.InnerRoom == room && ch.Room == lockRoom && ch.Cells.Count == 27
                  && dir == (-1, 0, 0) && tanks.Count == 1 && tanks[0].Key == tank.Key && GasNet.StoreAt(v.At(6, 3, 2)) == lockRoom,
                  $"the panel finds its chamber ({ch?.Cells.Count} cells), the inner hatch (a {room.Volume:0} m^3 room behind it), the outer one (space) and the bottle at its compressor's outlet ({tanks.Count} tanks; the compressor faces {dir})");

            // the inner hatch opened by hand (the same pressure on both sides): the chamber is part of the room; the compressor waits
            VesselEditing.Use(v, 6, 2, 2); Ticks(30); bool joinedUp = GasRooms.Around(v.At(8, 2, 2)) == room;
            double b0 = tank.Mol; int idle = (int)ce.Num("status");
            // out: clicked, the outer hatch (1 bar against space) asks the panel to cycle
            double e0 = bats.Sum(b => b.Num("energy")), c0 = -1, n0 = -1; // the chamber's and the room's air once the inner hatch is shut

            VesselEditing.Use(v, 10, 2, 2);
            int t = 0, pumpT = 0; double atPumpEnd = -1;
            while (t < 4000 && (pe.Num("step") != 0 || !HatchBehavior.IsOpen(ch.Outer[0])))
            {
                Ticks(1); t++;
                if (pe.Num("step") == 2 && c0 < 0) { c0 = GasRooms.All[v.At(6, 3, 2).Key].Mol; n0 = room.Mol; }
                if (pe.Num("step") == 2) pumpT++; else if (pumpT > 0 && atPumpEnd < 0) atPumpEnd = GasRooms.All.GetValueOrDefault(v.At(6, 3, 2).Key)?.Bar ?? -1; // the chamber's room (formed again)
            }
            var mainI = CubePlanet.Electric.MainPart(v.At(6, 1, 1)); var mainO = CubePlanet.Electric.MainPart(v.At(10, 1, 1));
            double stored = (tank.Mol - b0) / c0, used = e0 - bats.Sum(b => b.Num("energy")), kwh = used * WaterMachines.JoulesPerE / 3.6e6;
            Check(joinedUp && idle is 5 or 12 && HatchBehavior.IsOpen(mainO) && !HatchBehavior.IsOpen(mainI) && Math.Abs(stored - (1 - .1 / 1.013)) < .01 && Math.Abs(atPumpEnd - .1) < .01
                  && pumpT > 1000 && pumpT < 1600 && used > 0 && Math.Abs(room.Mol - n0) < 1e-6 * n0,
                  $"cycling out (joined {joinedUp}, the compressor idle: status {idle}): the inner hatch shuts, {pumpT / 10.0:0} s of the compressor pumping the chamber down to {atPumpEnd:0.000} bar puts {stored * 100:0.0} % of its air in the bottle ({tank.Bar:0} bar now) for {used:0} E ({kwh:0.00} kWh), the rest vented, the outer hatch open ({t / 10.0:0} s in all)");

            // in: the inner hatch (1 bar against the open chamber) asks to cycle in; outer shuts, the bottle fills the chamber, inner opens
            Ticks(30); double nIn = room.Mol, b1 = tank.Mol; pe.SetNum("filled", 0);
            VesselEditing.Use(v, 6, 2, 2); t = 0; int fillT = 0;
            while (t < 3000 && (pe.Num("step") != 0 || !HatchBehavior.IsOpen(mainI))) { Ticks(1); t++; if (pe.Num("step") == 12) fillT++; }
            Ticks(30); var one = GasRooms.Around(v.At(3, 2, 2)); double fromTank = b1 - tank.Mol;
            Check(HatchBehavior.IsOpen(mainI) && !HatchBehavior.IsOpen(mainO) && one != null && one == GasRooms.Around(v.At(8, 2, 2)) && fillT <= 12
                  && Math.Abs(fromTank - pe.Num("filled")) < 1e-6 * fromTank && Math.Abs(fromTank - c0) < .03 * c0 && Math.Abs(room.Mol - nIn - fromTank) < 1e-6 * nIn,
                  $"cycling in: the outer hatch shuts, the bottle fills the chamber in {fillT / 10.0:0.0} s ({fromTank:0} mol, choked flow from {tank.Bar:0} bar), the inner hatch opens: {t / 10.0:0.0} s in all, one room again ({one?.Bar:0.000} bar; none of it from the room)");

            // no power: cycling out it shuts the inner hatch and then waits for its compressor
            foreach (var b in bats) b.SetNum("energy", 0);
            BEH[panel].OnUse(v.At(6, 3, 2), panel, v.StateAt(6, 3, 2)); Ticks(150);
            string hud = BEH[panel].Describe(pe); double bWait = tank.Mol;
            Check(pe.Num("step") == 2 && hud.Contains("WAITING FOR ITS COMPRESSORS") && (int)ce.Num("status") == 9 && !HatchBehavior.IsOpen(mainI) && !HatchBehavior.IsOpen(mainO),
                  $"without power it waits for its compressor: '{hud}'");

            // the compressor gone: the airlock vents the chamber's air and opens
            v.Set(5, 3, 2, 0); t = 0; int sawVent = 0;
            while (t < 600 && (pe.Num("step") != 0 || !HatchBehavior.IsOpen(mainO))) { Ticks(1); t++; if (pe.Num("step") == 3 && (int)pe.Num("status") == 3) sawVent++; }
            Check(HatchBehavior.IsOpen(mainO) && sawVent > 0 && Math.Abs(tank.Mol - bWait) < 1e-9 && t < 100,
                  $"with no compressor it vents the air ({sawVent / 10.0:0.0} s venting) and the outer hatch opens in {t / 10.0:0.0} s, the bottle untouched");
        }
        finally { P.on = onWas; Vessels.Clear(); GasRooms.Reset(); }
    }
}
