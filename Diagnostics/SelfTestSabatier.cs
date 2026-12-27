namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The Sabatier reactor: carbon dioxide and hydrogen into liquid methane and water, no gram lost; what stops it; and on Mars, out of its air and its ice, both propellants for a rocket.</summary>
    static void SabatierTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n); int bi = 0, f = 0, x0 = 0, y0 = 0, z0 = 0; var made = new List<Chunk>(); bool wasOn = PlayerPhysics.P.on, loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") == "1";
        void Site()
        {
            var (_, _, g0) = SpotInFront(16); bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); f = PF; x0 = PX; y0 = PY + 24; z0 = PZ;
            for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -2; dx <= 1; dx++) { long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); } ChunkGenerator.Ensure(c); c.built = true; }
        }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null) { int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing"); if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing)); p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p); }
        BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(At(x, y, z), At(x, y, z).Id); void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); } string Say(BlockEntity e) => BEH[e.BlockId].Describe(e);
        void Clear() { Tanks.Reset(); GasRooms.Reset(); for (int y = -6; y <= 8; y++) for (int z = -7; z <= 3; z++) for (int x = -20; x <= 4; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); }
        BlockEntity Tank(int x, int y, int z, int gas, double mol) { Put(x, y, z, "tank"); var t = E(x, y, z); t.SetNum("gas", gas); t.SetNum("mol", mol); return t; }
        BlockEntity Empty(int x, int y, int z, string block) { Put(x, y, z, block); var t = E(x, y, z); t.SetNum("fill", 0); return t; }
        void Battery(params (int x, int y, int z)[] at) { foreach (var (x, y, z) in at) { Put(x, y, z, "battery"); E(x, y, z).SetNum("energy", 20000); } }
        // a tank of 3 x 3 x 3 m inside, its valve where it is asked for
        GasRoom Box(int vx, int vy, int vz) { for (int y = 1; y <= 5; y++) for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Math.Abs(x) == 2 || Math.Abs(z) == 2 || y is 1 or 5 ? Id("tank_wall") : 0); Put(vx, vy, vz, "valve"); var r = GasRooms.Form(At(vx, vy, vz)); r.Vent = false; r.Water = 0; r.SetAir(1); return r; }
        double H2 = SabatierBehavior.H2, Co2 = SabatierBehavior.Co2, Ch4 = SabatierBehavior.Ch4, H2O = SabatierBehavior.H2O;
        try
        {
            Site(); Check(Math.Abs(H2O * 1000 - 36.03) < .05 && SabatierBehavior.ECool is > 2 and < 3, $"a mol of carbon dioxide and 4 of hydrogen make {Ch4 * 1000:0.00} g of methane and {H2O * 1000:0.00} g of water");
            // ---- from tanks: methane into a rocket tank, the water into a tank by its valve
            Clear(); Put(0, 0, 0, "sabatier_reactor", "north"); var m = E(0, 0, 0); Battery((-1, 0, 0), (-2, 0, 0), (-1, -1, 0), (-2, -1, 0), (-1, 0, 1), (-2, 0, 1)); var h = Tank(0, 0, 1, Gas.Hydrogen, 1200); var c = Tank(1, 0, 0, Gas.CarbonDioxide, 1200); Ticks(10); bool nowhere = (int)m.Num("status") == 3 && h.Num("mol") == 1200 && c.Num("mol") == 1200 && Say(m).Contains("NO ROOM FOR LIQUID METHANE"); var ch = Empty(0, -1, 0, "liquid_methane_tank"); Ticks(40); bool steam = m.Num("steam") > .5 && ch.Num("fill") > 0 && Say(m).Contains("WATER IS LOST"); var pool = Box(0, 1, 0); double h0 = h.Num("mol"), c0 = c.Num("mol"), ch0 = ch.Num("fill"), w0 = m.Num("water_made"); Ticks(15);
            double dh = (h0 - h.Num("mol")) * H2, dc = (c0 - c.Num("mol")) * Co2, dm = ch.Num("fill") - ch0, dw = m.Num("water_made") - w0; Check(nowhere && steam && dm > .3 && Math.Abs(dh + dc - dm - dw) < 1e-6 && Math.Abs(dh / H2 / (dc / Co2) - 4) < 1e-6 && m.Num("steam") < .5, $"{dc:0.000} kg of carbon dioxide and {dh:0.000} of hydrogen -> {dm:0.000} kg of liquid methane in a rocket tank and {dw:0.000} of water; without a place for the methane it stops, without one for the water that leaves as steam");
            // ---- at full power, until the hydrogen is gone; then it says so
            c.SetNum("mol", 1200); double got0 = ch.Num("fill"), fed = 0; for (int i = 0; i < 100; i++) { if (h.Num("mol") < 400) { h.SetNum("gas", Gas.Hydrogen); h.SetNum("mol", h.Num("mol") + 800); fed += 800; } Ticks(1); } double rate = (ch.Num("fill") - got0) / 10, want = SabatierBehavior.Power / SabatierBehavior.ECool * Ch4; h.SetNum("mol", 0); Ticks(5); Check(Math.Abs(rate - want) < want * .05 && Say(m).Contains("NO HYDROGEN"), $"at 100 E/s {rate * 1000:0} g of methane a second ({want * 1000:0} expected); without hydrogen it says so");
            // ---- one tank by its valve: the methane has it, the water does not get mixed in; and no carbon dioxide out of Earth's air
            Clear(); Put(0, 0, 0, "sabatier_reactor", "north"); m = E(0, 0, 0); Battery((-1, 0, 0), (-2, 0, 0), (-1, -1, 0), (-2, -1, 0), (-1, 0, 1), (-2, 0, 1)); pool = Box(0, 1, 0); h = Tank(0, 0, 1, Gas.Hydrogen, 1200); c = Tank(1, 0, 0, Gas.CarbonDioxide, 1200); for (int i = 0; i < 1500 && pool.Water < 1; i++) { Ticks(1); if (h.Num("mol") < 400) h.SetNum("mol", 1200); if (c.Num("mol") < 400) c.SetNum("mol", 1200); }
            bool clean = pool.Holds == LiquidMethane && pool.Water >= 1 && m.Num("water_made") == 0 && m.Num("steam") > .5; double all = pool.Water * GasRoom.Unit * LiquidDensity[LiquidMethane] + m.Num("carry"); c.SetNum("mol", 0); Ticks(5); Check(clean && Math.Abs(all - m.Num("made")) < 1e-6 && Say(m).Contains("NO CARBON DIOXIDE"), $"into a tank by its valve: {pool.Water:0} unit and {m.Num("carry"):0.0} kg waiting, {all:0.0} kg made, its water kept out of it; Earth's air has too little carbon dioxide for it");
            UI.OpenBlockUi("sabatier_reactor", At(0, 0, 0), Id("sabatier_reactor")); bool screen = UI.TestLabel("title")?.StartsWith("SABATIER") == true; UI.CloseScreen(); bool short1 = new[] { "status", "gas_text", "power_text", "room_text", "water_text" }.All(k => (BEH[m.BlockId].UiText(m, k)?.Length ?? 99) < 86); Check(screen && short1 && IndustryBehavior.RecipesOf(Id("assembler")).Any(r => r.Out.Any(o => o.item == Item("sabatier_reactor")) && r.MassIn >= r.MassOut), "its screen opens and fits its window, the assembler builds it");
            Clear(); foreach (var q in made) FreeChunk(q); made.Clear();

            // ---- on Mars: water (ice melted before) in a tank; an electrolyzer on it; the reactor with the air's carbon dioxide; a liquefier
            World.InitWorldData(0, 0, Universe.Find("mars", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Site(); Clear(); var (airMol, airE) = SabatierBehavior.Air(At(0, 0, 0)); pool = Box(0, 3, -2); pool.PutLiquid(60, Water); foreach (var (x, y) in new[] { (0, 3), (0, 2), (0, 1), (0, 0), (1, 0), (1, -1), (1, -2), (1, -3) }) Put(x, y, -3, "liquid_pipe");
            Battery((-1, -1, -3), (-1, -2, -3), (-1, -2, -4), (-1, -1, -4), (-1, -1, -5), (0, -3, -4), (0, -2, -4), (-1, -3, -4), (-2, -1, -3), (-2, -2, -3), (-2, -3, -3), (-2, -1, -4), (-2, -2, -4), (-2, -3, -4), (-2, -1, -5), (-2, -2, -5));
            Put(0, -1, -3, "electrolyzer", "down"); var ht = Tank(0, -2, -3, 0, 0); var ot = Tank(0, -1, -4, 0, 0); Put(0, -3, -3, "sabatier_reactor", "north"); var rm = Empty(-1, -3, -3, "liquid_methane_tank"); Put(0, -1, -5, "liquefier", "north"); var rl = Empty(0, -2, -5, "liquid_oxygen_tank"); m = E(0, -3, -3); var el = E(0, -1, -3); Ticks(600);
            double hMade = el.Num("made_kg"), hLeft = ht.Num("mol") * H2, ch4 = rm.Num("fill"), lox = rl.Num("fill") + ot.Num("mol") * .031998, back = m.Num("water_made"), waterIn = hMade * 9, expect = (hMade - hLeft) / (4 * H2) * Ch4; if (loud) Console.WriteLine($"     electrolyzer: {Say(el)}; reactor: {Say(m)}; liquefier: {Say(E(0, -1, -5))}");
            Check(airMol is > 8 and < 25 && airE < 2 && hMade > .3 && Math.Abs(ch4 - expect) < 1e-6 && Math.Abs(back - ch4 / Ch4 * H2O) < 1e-6 && Math.Abs(lox / ch4 - 4) < .1 && m.Num("air") > .5 && rl.Num("fill") > 2, $"on Mars in a minute, out of its air and {waterIn:0.0} kg of water: {ch4 * 1000:0} g of liquid methane and {lox:0.00} kg of oxygen ({lox / ch4:0.0} to 1, an engine burns 3.6), {back:0.00} kg of the water back");
            // ---- how fast its air lets it go, with hydrogen enough
            ht.SetNum("gas", Gas.Hydrogen); ch0 = rm.Num("fill"); for (int i = 0; i < 100; i++) { ht.SetNum("gas", Gas.Hydrogen); ht.SetNum("mol", 1200); Ticks(1); } rate = (rm.Num("fill") - ch0) / 10; Check(Math.Abs(rate - airMol * Ch4) < airMol * Ch4 * .06, $"its air ({Atmosphere.Outside(World.R + 100).Bar:0.0000} bar) gives {rate * 1000:0} g of methane a second to one reactor ({airMol * Co2:0.00} kg of carbon dioxide)");
            // ---- aboard a ship landed there: its own tanks, the planet's air
            {
                var v = new Vessel { Name = "Refinery", Asleep = true, Sas = false }; V3 g = At(0, 0, 0).Center, up = M.Nrm(g), ex = M.Nrm(M.Cross(new V3(0, 1, 0), up)); v.Ex = ex; v.Ey = up; v.Ez = M.Cross(ex, up); v.Pos = g + up * 20;
                void Pv(int x, int y, int z, string n, string key = null, double val = 0, string key2 = null, double val2 = 0) { int id = Id(n); var e = DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null; v.Set(x, y, z, id, 0, e); if (key != null) v.Entity(x, y, z).SetNum(key, val); if (key2 != null) v.Entity(x, y, z).SetNum(key2, val2); }
                Pv(0, 0, 0, "sabatier_reactor"); Pv(1, 0, 0, "liquid_pipe"); Pv(2, 0, 0, "liquid_methane_tank", "fill", 0); Pv(0, 0, 1, "tank", "gas", Gas.Hydrogen, "mol", 1200); foreach (var (x, y, z) in new[] { (-1, 0, 0), (-2, 0, 0), (-1, -1, 0), (-2, -1, 0), (-1, 1, 0) }) Pv(x, y, z, "battery", "energy", 20000); Vessels.Add(v); v.RefreshContents(); double mass0 = v.Mass; Ticks(50); v.RefreshContents();
                double fuel = v.Entity(2, 0, 0).Num("fill"), gone = (1200 - v.Entity(0, 0, 1).Num("mol")) / 4 * Ch4; Check(fuel > .5 && Math.Abs(fuel - gone) < 1e-6 && Math.Abs(v.Mass - mass0 - fuel) < .01 && VesselAssembly.CanBeOnVessel(DEFS[Id("sabatier_reactor")]), $"aboard a ship landed on Mars: {fuel * 1000:0} g of methane into its own tank in 5 s, out of the planet's air"); Vessels.Clear();
            }
        }
        finally { Vessels.Clear(); Clear(); foreach (var c in made) FreeChunk(c); PlayerPhysics.P.on = wasOn; WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
