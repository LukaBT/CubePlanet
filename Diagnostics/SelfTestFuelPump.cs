namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: refuelling. On a vessel a full liquid oxygen tank's port, a fuel line, a Propellant Pump, two docking ports
    // face to face (a docked pair: they pass fuel lines on) and a line on to an empty tank's port: the pump moves 500 kg/s into it for 4 E/s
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
            Put(2, 2, 7, "docking_port"); Put(2, 2, 8, "docking_port"); Put(2, 2, 9, "liquid_pipe"); Put(2, 2, 10, "tank_port");
            Vessels.Add(v);
            BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z));
            var pa = E(2, 2, 4); var pb = E(2, 2, 10); var pump = E(2, 2, 6); var bat = E(3, 2, 6);
            pa.SetNum("prop", 1); pb.SetNum("prop", 1); // liquid oxygen
            var ta = GasRooms.Form(v.At(2, 2, 4)); var tb = GasRooms.Form(v.At(2, 2, 10));
            if (ta == null || tb == null) { Check(false, "the depot's two tanks are sealed rooms"); return; }
            BEH[pa.BlockId].UiSet(pa, "fill", 1); bat.SetNum("energy", BatteryBehavior.Capacity); pump.SetNum("prop", 1);
            double a0 = TankPortBehavior.Kg(ta), b0 = TankPortBehavior.Kg(tb), e0 = bat.Num("energy");
            var behind = PropellantPumpBehavior.TanksOn(pump, false); var ahead = PropellantPumpBehavior.TanksOn(pump, true);
            Ticks(100);
            double a1 = TankPortBehavior.Kg(ta), b1 = TankPortBehavior.Kg(tb), used = e0 - bat.Num("energy");
            Check(behind.Count == 1 && ahead.Count == 1 && Math.Abs(b1 - 5000) < 100 && Math.Abs(a0 - a1 - (b1 - b0)) < 1e-6 && used > 30 && used < 50,
                  $"a Propellant Pump between a full liquid oxygen tank ({Mass.Text(a0)}) and an empty one, its line through two docking ports face to face, moves {Mass.Text(b1 - b0)} in 10 s for {used:0.0} E; the first tank lost as much");
            v.Set(2, 2, 8, 0); Ticks(30);
            double b2 = TankPortBehavior.Kg(tb);
            Check(Math.Abs(b2 - b1) < 1e-6 && PropellantPumpBehavior.TanksOn(pump, true).Count == 0, $"undocked (a docking port gone) the line ends and it stops: {Mass.Text(b2)} still");
            Put(2, 2, 8, "docking_port"); Ticks(800);
            double a3 = TankPortBehavior.Kg(ta), b3 = TankPortBehavior.Kg(tb);
            Check(a3 < 1 && Math.Abs(a3 + b3 - a0) < 1e-3 && pump.Num("flow") == 0,
                  $"docked again it runs until the tank behind it is empty: {Mass.Text(b3)} moved in all, {Mass.Text(a3)} left, nothing lost; then idle");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); }
    }
}
