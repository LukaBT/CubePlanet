namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 28: docking hatches are couplings for fuel lines and gas pipes. Two ships, each a box with a 2 x 2 Docking Hatch and
    // a liquid oxygen tank behind it (a tank port, a fuel line to the hatch); the tanker also has a Propellant Pump on that line, a gas tank
    // of oxygen and a Gas Compressor piped to its hatch, the other a gas tank piped to its hatch. Undocked nothing goes across; docked the
    // pump moves liquid oxygen (an amount asked for, then back the other way, reversed) and the compressor oxygen gas, each line also
    // through a Pipe Feedthrough; undocked it stops.
    static void CouplingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        if (!GameAssets.BlockReg.Has("docking_hatch_2")) { Check(false, "the Docking Hatch blocks exist"); return; }
        int hatch = Id("docking_hatch_2"), wall = Id("tank_wall");
        bool onWas = P.on;
        void Ticks(int n) { for (int i = 0; i < n; i++) { BlockActions.Tick(.1); GasRooms.Tick(.1); } }
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), ax = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), az = M.Cross(ax, up);
        int Facing(string n, V3 north)
        {
            var d = DEFS[Id(n)]; var ff = d.State.Find("facing"); if (ff == null) return 0;
            for (int i = 0; i < ff.Values.Length; i++) { int st = (int)ff.With(0, i); if ((VesselPhysics.NorthDir(d, st) - north).Len < .1) return st; }
            return 0;
        }
        void Put(Vessel v, int x, int y, int z, string n, int st = 0) { int id = Id(n); v.Set(x, y, z, id, st, DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); }
        // a 5 x 5 x 5 box (x 0..4) with the hatch in its x = 4 wall (y, z 1..2) and a 5 x 5 x 5 tank box behind it (x -4..0, sharing the x = 0
        // wall) whose port is at (0, 2, 2); a fuel line from the port to the hatch's cell (4, 2, 2) along y = z = 2
        Vessel Ship(string name, V3 ex, V3 ey, V3 ez, out bool placed)
        {
            var v = new Vessel { Name = name, Asleep = false, Sas = false, Ex = ex, Ey = ey, Ez = ez, Pos = up * (R * 3) };
            for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++)
                        if (x is -4 or 0 or 4 || y is 0 or 4 || z is 0 or 4)
                            if (!(x == 4 && y is 1 or 2 && z is 1 or 2)) v.Set(x, y, z, wall);
            Put(v, 0, 2, 2, "tank_port");
            for (int x = 1; x <= 3; x++) Put(v, x, 2, 2, "liquid_pipe");
            Vessels.Add(v);
            placed = VesselEditing.Place(v, 4, 1, 1, hatch, v.Ex, out _);
            return v;
        }
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            var a = Ship("Tanker", ax, up, az, out bool pa);
            var b = Ship("Depot", -ax, az, up, out bool pb); // turned round and rolled a quarter turn, as in DockingHatchTest
            b.Pos += a.ToWorld(new V3(5, 2, 2)) - b.ToWorld(new V3(5, 2, 2));
            // the tanker: the pump on its line (front toward the hatch), a battery under it, a gas tank, a compressor and a gas pipe to the hatch
            Put(a, 2, 2, 2, "propellant_pump", Facing("propellant_pump", new V3(1, 0, 0)));
            Put(a, 2, 1, 2, "battery"); Put(a, 1, 1, 1, "tank"); Put(a, 2, 1, 1, "gas_compressor", Facing("gas_compressor", new V3(1, 0, 0))); Put(a, 3, 1, 1, "gas_pipe");
            Put(b, 1, 1, 1, "tank"); Put(b, 2, 1, 1, "pipe_feedthrough"); Put(b, 3, 1, 1, "gas_pipe");
            Put(a, 1, 2, 2, "pipe_feedthrough"); // (a feedthrough on each line: fuel and gas both go through it)
            BlockEntity E(Vessel v, int x, int y, int z) => BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z));
            var portA = E(a, 0, 2, 2); var portB = E(b, 0, 2, 2); portA.SetNum("prop", 1); portB.SetNum("prop", 1);
            var ta = GasRooms.Form(a.At(0, 2, 2)); var tb = GasRooms.Form(b.At(0, 2, 2));
            if (!pa || !pb || ta == null || tb == null || ta.Leaking || tb.Leaking) { Check(false, $"two ships with a Docking Hatch and a liquid oxygen tank each (hatches {pa} {pb}, tanks {ta != null} {tb != null})"); return; }
            BEH[portA.BlockId].UiSet(portA, "fill", 1);
            // (a propellant tank is no room for the light: its inside is lit as outside, and its filling after a load doesn't light it again)
            bool tankLitInside = VesselLight.Inside(a, -2, 2, 2);
            Check(ta.CellCount > 0 && GasRooms.Around(a.At(-2, 2, 2)) == ta && !tankLitInside, $"inside a liquid oxygen tank (a room of {ta.CellCount} cells) the light is outside's, not a room's ({(tankLitInside ? "INSIDE" : "outside")})");
            var pump = E(a, 2, 2, 2); var bat = E(a, 2, 1, 2); bat.SetNum("energy", BatteryBehavior.Capacity);
            var gasA = new TankStore(E(a, 1, 1, 1)); gasA.Set(Gas.Oxygen, gasA.MolAt(20), Gas.CompOf(Gas.Oxygen));
            var comp = E(a, 2, 1, 1); CompressorBehavior.Target(comp); comp.SetNum("target", 20); comp.SetNum("on", 1);
            var gasBe = E(b, 1, 1, 1);
            BEH[pump.BlockId].UiSet(pump, "prop", 1);
            double a0 = TankPortBehavior.Kg(ta);
            Ticks(20);
            bool apart = pump.Num("flow") == 0 && PropellantPumpBehavior.Side(pump, true).Count == 0 && PropellantPumpBehavior.Side(pump, false).Count == 1 && new TankStore(gasBe).Mol == 0
                         && TankPortBehavior.Kg(ta) == a0;
            Check(apart && a0 > 20000, $"undocked the tanker's pump has its own tank at its intake ({Mass.Text(a0)} of liquid oxygen) and nothing at its outlet, its compressor nowhere to put gas: nothing moves");

            // docked: the pump moves 500 kg/s through the two hatches into the depot's tank, the compressor oxygen into its gas tank
            for (int i = 0; i < 8 && Vessels.All.Count > 1; i++) VesselDocking.Tick(.1);
            var v = Vessels.All.Count == 1 ? Vessels.All[0] : null;
            if (v == null) { Check(false, $"the two ships dock ({Vessels.All.Count} vessels)"); return; }
            // (the depot's tank is a new room in the joined grid: looked up again each time)
            double KgOn(bool outlet) => TankPortBehavior.Kg(PropellantPumpBehavior.Side(pump, outlet).Select(TankPortBehavior.Tank).FirstOrDefault(r => r != null));
            bool rev() => pump.Num("reverse") > .5;
            double KgB() => KgOn(!rev());
            double KgA() => KgOn(rev());
            Ticks(100);
            double b1 = KgB(), a1 = KgA();
            var depotGas = GasNet.Reach(v.At(4, 1, 1), comp.Pos, Gas.Oxygen).Select(r => r.store).OfType<TankStore>().FirstOrDefault(t => t.Key != gasA.Key);
            double gas1 = depotGas?.Mol ?? 0;
            Check(b1 > 4500 && b1 <= 5000 + 1e-6 && Math.Abs(a0 - a1 - b1) < 1e-3 && depotGas != null && gas1 > 1 && depotGas.Gas == Gas.Oxygen,
                  $"docked hatch to hatch: the pump moves {Mass.Text(b1)} of liquid oxygen into the depot's tank in 10 s at 500 kg/s (the tanker lost as much), the compressor {gas1:0} mol of oxygen gas into its gas tank ({depotGas?.Bar ?? 0:0.00} bar), both through the hatches (and a Pipe Feedthrough on each line)");

            // an amount: 2 t asked for, it stops at 2 t (DONE); reversed, it takes it back out of the depot
            BEH[pump.BlockId].UiSet(pump, "amount_t", 2); Ticks(100);
            double b2 = KgB(); string done = BEH[pump.BlockId].UiText(pump, "status") ?? "";
            BEH[pump.BlockId].UiSet(pump, "amount_t", 0); BEH[pump.BlockId].UiSet(pump, "reverse", 1); Ticks(200);
            double b3 = KgB(), a3 = KgA();
            Check(Math.Abs(b2 - b1 - 2000) < 1e-3 && done.StartsWith("DONE") && b3 < 1e-6 && Math.Abs(a3 - a0) < 1e-3,
                  $"asked for 2 t it moves {Mass.Text(b2 - b1)} and says '{done}'; reversed it pumps the depot's {Mass.Text(b2)} back ({Mass.Text(b3)} left there), the tanker full again");

            // undocked: both lines end at their hatches; nothing moves
            BEH[pump.BlockId].UiSet(pump, "reverse", 0); double gasHeld = gasA.Mol;
            int off = VesselDocking.Undock(v); Ticks(30);
            var tanks = PropellantPumpBehavior.Side(pump, true).Count; double a4 = KgA();
            Check(off > 0 && Vessels.All.Count == 2 && tanks == 0 && Math.Abs(a4 - a0) < 1e-3 && Math.Abs(gasA.Mol - gasHeld) < 1e-6,
                  $"undocked ({Vessels.All.Count} ships again) the pump's outlet reaches no tank and the compressor no gas tank: the tanker keeps its {Mass.Text(a4)} and its {gasA.Mol:0} mol of gas");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); P.on = onWas; }
    }
}
