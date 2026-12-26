namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: refuelling. On a vessel a full liquid oxygen tank's port, a fuel line, a Propellant Pump, two docking ports
    // face to face (a docked pair: they pass fuel lines on) and a line on to an empty tank's port: the pump moves 2 t/s into it for 12 E/s
    // from a battery; with a docking port gone (undocked) it stops; run on, it stops when the tank behind it is empty, nothing lost.
    static void FuelPumpTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            var v = new Vessel { Name = "Depot", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            int wall = Id("tank_wall");
            void Box(int z0) { for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = z0; z <= z0 + 4; z++) if (x == 0 || x == 4 || y == 0 || y == 4 || z == z0 || z == z0 + 4) v.Set(x, y, z, wall); }
            void Put(int x, int y, int z, string n) { int id = Id(n); v.Set(x, y, z, id, 0, DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); }
            // facing whose north face points along +z (the pump's front, the way it pushes)
            int pumpId = Id("propellant_pump"), pumpSt = 0; var ff = DEFS[pumpId].State.Find("facing");
            for (int i = 0; ff != null && i < ff.Values.Length; i++) { int st = (int)ff.With(0, i); if (VesselPhysics.NorthDir(DEFS[pumpId], st).Z > .9) pumpSt = st; }
            Box(0); Box(10);
            Put(2, 2, 4, "tank_port"); Put(2, 2, 5, "liquid_pipe");
            v.Set(2, 2, 6, pumpId, pumpSt, new BlockEntity(default, pumpId, DEFS[pumpId].State)); Put(3, 2, 6, "battery");
            Put(2, 2, 7, "docking_hatch_1"); Put(2, 2, 8, "docking_hatch_1"); Put(2, 2, 9, "liquid_pipe"); Put(2, 2, 10, "tank_port");
            Vessels.Add(v);
            BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z));
            var pa = E(2, 2, 4); var pb = E(2, 2, 10); var pump = E(2, 2, 6); var bat = E(3, 2, 6);
            pa.SetNum("prop", 1); pb.SetNum("prop", 1); // liquid oxygen
            var ta = GasRooms.Form(v.At(2, 2, 4)); var tb = GasRooms.Form(v.At(2, 2, 10));
            if (ta == null || tb == null) { Check(false, "the depot's two tanks are sealed rooms"); return; }
            BEH[pa.BlockId].UiSet(pa, "fill", 1); bat.SetNum("energy", BatteryBehavior.Capacity); pump.SetNum("prop", 1);
            double a0 = TankPortBehavior.Kg(ta), b0 = TankPortBehavior.Kg(tb), e0 = bat.Num("energy");
            var behind = PropellantPumpBehavior.TanksOn(pump, false); var ahead = PropellantPumpBehavior.TanksOn(pump, true);
            Ticks(25);
            double a1 = TankPortBehavior.Kg(ta), b1 = TankPortBehavior.Kg(tb), used = e0 - bat.Num("energy");
            Check(behind.Count == 1 && ahead.Count == 1 && Math.Abs(b1 - 5000) < 100 && Math.Abs(a0 - a1 - (b1 - b0)) < 1e-6 && used > 25 && used < 40,
                  $"a Propellant Pump between a full liquid oxygen tank ({Mass.Text(a0)}) and an empty one, its line through two docking ports face to face, moves {Mass.Text(b1 - b0)} in 2.5 s for {used:0.0} E; the first tank lost as much");
            v.Set(2, 2, 8, 0); Ticks(30);
            double b2 = TankPortBehavior.Kg(tb);
            Check(Math.Abs(b2 - b1) < 1e-6 && PropellantPumpBehavior.TanksOn(pump, true).Count == 0, $"undocked (a docking port gone) the line ends and it stops: {Mass.Text(b2)} still");
            Put(2, 2, 8, "docking_hatch_1");
            // ---- the flight computer's power and room pages: the pump's use, its battery emptying, switched off and on; the tanks' kg; a name
            {
                FlightData.Power(v); Ticks(5); var g1 = FlightData.Power(v); var k1 = g1.Count == 1 ? g1[0].Kinds.FirstOrDefault(k => k.Id == pumpId) : null; double usedW = k1?.Used ?? 0, fromB = g1.Count == 1 ? g1[0].FromBatteries : 0, empty = g1.Count == 1 ? g1[0].EmptyIn : 0;
                if (k1 != null) FlightData.Switch(k1, true); double bOff = TankPortBehavior.Kg(tb); Ticks(5); double moved = TankPortBehavior.Kg(tb) - bOff; var g2 = FlightData.Power(v); int off = g2.Sum(g => g.Kinds.Where(k => k.Id == pumpId).Sum(k => k.Off));
                if (k1 != null) FlightData.Switch(k1, false); Ticks(5); double again = TankPortBehavior.Kg(tb) - bOff;
                var rooms = FlightData.Rooms(v, null); FlightData.Rename(ta, "MAIN TANK"); bool named = FlightData.Rooms(v, null).Any(r => r.Name == "MAIN TANK" && r.Room == ta) && TankPortBehavior.Tank(ta.Valve) == ta; FlightData.Rename(ta, "");
                Check(Math.Abs(usedW - PropellantPumpBehavior.Power) < .5 && fromB > usedW - .01 && empty > 0 && empty <= BatteryBehavior.Capacity / usedW && moved == 0 && off == 1 && again > 500 && rooms.Count == 2 && rooms.All(r => r.Tank) && Math.Abs(rooms.Sum(r => r.LiquidKg) - TankPortBehavior.Kg(ta) - TankPortBehavior.Kg(tb)) < 1 && named,
                      $"the flight computer: the pump uses {usedW:0.0} E/s, the battery gives {fromB:0.0} and is empty in {empty:0} s; switched off it moves {moved:0} kg, on again {again:0}; 2 tanks with {rooms.Sum(r => r.LiquidKg) / 1000:0.0} t, one renamed");
            }
            Ticks(800);
            double a3 = TankPortBehavior.Kg(ta), b3 = TankPortBehavior.Kg(tb);
            Check(a3 < 1 && Math.Abs(a3 + b3 - a0) < 1e-3 && pump.Num("flow") == 0,
                  $"docked again it runs until the tank behind it is empty: {Mass.Text(b3)} moved in all, {Mass.Text(a3)} left, nothing lost; then idle");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); }
    }
}
