namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The liquefier: gas into liquid, no kg lost, at the power real plants need; into a tank by its valve, into rocket tanks on the ground and aboard, into a Tank Port's room; which gas; what stops it.</summary>
    static void LiquefierTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ; var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -2; dx <= 1; dx++) { long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); } ChunkGenerator.Ensure(c); c.built = true; }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null) { int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing"); if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing)); p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p); }
        BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(At(x, y, z), At(x, y, z).Id); void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        void Clear() { Tanks.Reset(); GasRooms.Reset(); for (int y = -2; y <= 8; y++) for (int z = -3; z <= 3; z++) for (int x = -20; x <= 4; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); }
        BlockEntity Machine(int gens, int gas = 0) { Clear(); Put(0, 0, 0, "liquefier", "north"); for (int k = 0; k < gens; k++) { Put(-1 - k, 0, 0, "coal_generator", "north"); E(-1 - k, 0, 0).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } var m = E(0, 0, 0); m.SetNum("gas", gas); return m; }
        BlockEntity Tank(int x, int y, int z, int gas, double mol) { Put(x, y, z, "tank"); var t = E(x, y, z); t.SetNum("gas", gas); t.SetNum("mol", mol); return t; } string Say(BlockEntity e) => BEH[e.BlockId].Describe(e);
        double Lox = DEFS[Id("liquid_oxygen_tank")].Vessel.Tank.Capacity, o2 = Gas.MolarMass[Gas.Oxygen], h2 = Gas.MolarMass[Gas.Hydrogen]; bool wasOn = PlayerPhysics.P.on;
        try
        {
            // ---- into a rocket tank over a liquid pipe, at the speed its power allows; the hydrogen tank beside it stays empty
            var m = Machine(12); var gas = Tank(0, 0, 1, Gas.Oxygen, 1200); Put(1, 0, 0, "liquid_pipe"); Put(2, 0, 0, "liquid_oxygen_tank"); Put(1, 1, 0, "liquid_hydrogen_tank"); E(2, 0, 0).SetNum("fill", 0); E(1, 1, 0).SetNum("fill", 0); Ticks(100);
            double got = E(2, 0, 0).Num("fill"), went = (1200 - gas.Num("mol")) * o2, want = LiquefierBehavior.Power * 10 / LiquefierBehavior.EPerMol(0) * o2; string says = Say(m); Check(Math.Abs(got - went) < 1e-6 && Math.Abs(got - want) < want * .04 && E(1, 1, 0).Num("fill") == 0 && says.Contains("LIQUID OXYGEN"), $"200 E/s make {got / 10:0.00} kg of liquid oxygen a second ({want / 10:0.00} expected) in a rocket tank, all {went:0.0} kg of the gas that went; none in the hydrogen tank");
            gas.SetNum("mol", 1200); E(2, 0, 0).SetNum("fill", Lox - 5); Ticks(100); double kept = gas.Num("mol"); Check(Math.Abs(E(2, 0, 0).Num("fill") - Lox) < 1e-6 && Math.Abs((1200 - kept) * o2 - 5) < 1e-6 && (int)m.Num("status") == 2 && m.Num("power") < 1 && BEH[m.BlockId].UiText(m, "status").Length < 86 /* (what its window is wide) */, $"a full tank stops it and the gas stays ({Say(m)[..70]}...)");
            // ---- AUTO goes on to the other gas; a gas chosen on its screen and not there
            var hy = Tank(0, 1, 0, Gas.Hydrogen, 1000); Ticks(100); double hGot = E(1, 1, 0).Num("fill"), hWant = LiquefierBehavior.Power * 10 / LiquefierBehavior.EPerMol(1) * h2; Check(Math.Abs(hGot - (1000 - hy.Num("mol")) * h2) < 1e-6 && Math.Abs(hGot - hWant) < hWant * .04 && gas.Num("mol") == kept, $"then by itself the hydrogen: {hGot * 100:0} g a second, as much power a mol and sixteen times less mass");
            BEH[m.BlockId].UiSet(m, "gas", 3); double before = hy.Num("mol"); Ticks(20); Check(hy.Num("mol") == before && Say(m).Contains("NO ARGON"), "set to argon it leaves the hydrogen alone and says that there is none");
            // ---- no power, no gas lost
            m = Machine(0); gas = Tank(0, 0, 1, Gas.Oxygen, 1200); Put(1, 0, 0, "liquid_oxygen_tank"); E(1, 0, 0).SetNum("fill", 0); Ticks(30); Check(gas.Num("mol") == 1200 && E(1, 0, 0).Num("fill") == 0 && Say(m).Contains("NO POWER"), "without power nothing goes");
            // ---- into a tank by its valve: whole units, the rest waits in the machine
            m = Machine(12); for (int y = 1; y <= 5; y++) for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Math.Abs(x) == 2 || Math.Abs(z) == 2 || y is 1 or 5 ? Id("tank_wall") : 0); Put(0, 1, 0, "valve"); var room = GasRooms.Form(At(0, 1, 0)); room.Vent = false; room.Water = 0; room.SetAir(1);
            gas = Tank(0, 0, 1, Gas.Oxygen, 1200); double fed = 1200; for (int i = 0; i < 2200; i++) { Ticks(1); if (gas.Num("mol") < 200) { gas.SetNum("mol", gas.Num("mol") + 1000); fed += 1000; } } double inRoom = room.Water * GasRoom.Unit * LiquidDensity[Id("liquid_oxygen")], inside = m.Num("carry0"), used = (fed - gas.Num("mol")) * o2;
            Check(room.Holds == Id("liquid_oxygen") && room.Water >= 2 && Math.Abs(inRoom + inside - used) < 1e-6 && inside < 143, $"into a tank by its valve: {room.Water:0} units ({inRoom:0} kg) and {inside:0} kg waiting in the machine, {used:0} kg of gas");
            // ---- from the air to rocket fuel
            m = Machine(12); Put(0, 0, 1, "tank"); Put(0, 0, 2, "air_separator"); for (int k = 0; k < 6; k++) { Put(-1 - k, 0, 2, "coal_generator", "north"); E(-1 - k, 0, 2).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } Put(1, 0, 0, "liquid_oxygen_tank"); E(1, 0, 0).SetNum("fill", 0); Ticks(400); double air = E(1, 0, 0).Num("fill"); Check(air is > 40 and < 55, $"an air separation unit beside it: {air:0} kg of liquid oxygen out of the air in 40 s");
            // ---- its screen, its recipe
            UI.OpenBlockUi("liquefier", At(0, 0, 0), Id("liquefier")); bool screen = UI.TestLabel("title")?.StartsWith("LIQUEFIER") == true; UI.CloseScreen(); bool built = IndustryBehavior.RecipesOf(Id("assembler")).Any(r => r.Out.Any(o => o.item == Item("liquefier")) && r.MassIn >= r.MassOut); Check(screen && built, "its screen opens, the assembler builds it and makes no mass");
            Clear();

            // ---- aboard: tank blocks and a Tank Port's room filled from gas tanks, the ship no lighter and no heavier
            {
                var v = new Vessel { Name = "Tanker", Asleep = true, Sas = false }; V3 up = M.Nrm(g0), ex = M.Nrm(M.Cross(new V3(0, 1, 0), up)); v.Ex = ex; v.Ey = up; v.Ez = M.Cross(ex, up); v.Pos = g0 + up * 60;
                void Pv(int x, int y, int z, string n, string key = null, double val = 0, string key2 = null, double val2 = 0) { int id = Id(n); var e = DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null; v.Set(x, y, z, id, 0, e); if (key != null) v.Entity(x, y, z).SetNum(key, val); if (key2 != null) v.Entity(x, y, z).SetNum(key2, val2); }
                (int, int, int)[] power = { (5, 2, 1), (5, 0, 1), (6, 1, 1), (6, 0, 1), (6, 2, 1), (7, 0, 1), (7, 1, 1), (7, 2, 1) };
                for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) for (int z = 0; z < 4; z++) if (x is 0 or 3 || y is 0 or 3 || z is 0 or 3) Pv(x, y, z, x == 3 && y == 1 && z == 1 ? "tank_port" : "tank_wall");
                Pv(4, 1, 1, "liquid_pipe"); Pv(5, 1, 1, "liquefier"); foreach (var (bx, by, bz) in power) Pv(bx, by, bz, "battery", "energy", 20000); Pv(5, 1, 2, "tank", "gas", Gas.Oxygen, "mol", 1200); Pv(5, 1, 0, "tank", "gas", Gas.Oxygen, "mol", 1200); Pv(4, 0, 1, "liquid_oxygen_tank", "fill", 0); Pv(4, 2, 1, "liquid_methane_tank", "fill", 0);
                Vessels.Add(v); var pe = v.Entity(3, 1, 1); pe.SetNum("prop", 1); var tank = GasRooms.Form(v.At(3, 1, 1)); tank?.Write(new Contents()); v.RefreshContents(); VesselPhysics.WeighTanks(v); double mass0 = v.Mass;
                v.Entity(4, 0, 1).SetNum("fill", Lox - 20); v.AdjustMass(4, 0, 1, Lox - 20); mass0 += Lox - 20; Ticks(350); v.RefreshContents(); VesselPhysics.WeighTanks(v); double block = v.Entity(4, 0, 1).Num("fill"), port = TankPortBehavior.Kg(tank), left = (v.Entity(5, 1, 2).Num("mol") + v.Entity(5, 1, 0).Num("mol")) * o2, drop = 2400 * o2 - left;
                Check(tank != null && Math.Abs(block - Lox) < 1e-6 && port > 10 && Math.Abs(port + 20 - drop) < 1e-6 && Math.Abs(v.Mass - mass0 - drop) < .01 && v.Entity(4, 2, 1).Num("fill") == 0, $"aboard a ship: a tank block filled up and {port:0.0} kg in the tank behind a Tank Port, {drop:0.0} kg of gas gone, the ship heavier by just that ({v.Mass - mass0:0.0} kg: gas aboard is not weighed); its methane tank left alone"); Vessels.Clear();
            }
        }
        finally { Vessels.Clear(); Clear(); foreach (var c in made) FreeChunk(c); PlayerPhysics.P.on = wasOn; }
    }
}
