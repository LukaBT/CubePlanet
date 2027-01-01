namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The machines of worlds without life: water out of ice, oxygen and metal out of regolith, metal out of ore with hydrogen or oxygen instead of coal, and what is built of it all.</summary>
    static void RegolithTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ; var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -2; dx <= 1; dx++) { long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); } ChunkGenerator.Ensure(c); c.built = true; }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null) { int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing"); if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing)); p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key]; int CountIn(ItemStack[] inv, string item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == Item(item)).Sum(s => s.Count);
        void Clear() { Tanks.Reset(); GasRooms.Reset(); for (int y = -2; y <= 8; y++) for (int z = -3; z <= 3; z++) for (int x = -20; x <= 4; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); }
        BlockEntity Machine(string block, int gens, params (string item, int n)[] input)
        {
            Clear(); Put(0, 0, 0, block, "north"); for (int k = 0; k < gens; k++) { Put(-1 - k, 0, 0, "coal_generator", "north"); E(-1 - k, 0, 0).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } var m = E(0, 0, 0); for (int k = 0; k < input.Length; k++) m.Inv("input")[k] = new ItemStack(Item(input[k].item), input[k].n); return m;
        }
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        void Until(BlockEntity m, string item, int n) { for (int i = 0; i < 6000 && CountIn(m.Inv("output"), item) < n; i++) BlockActions.Tick(.1); } // (as long as its energy takes: at most ten minutes)
        BlockEntity Tank(int x, int y, int z, int gas, double mol) { Put(x, y, z, "tank"); var t = E(x, y, z); t.SetNum("gas", gas); t.SetNum("mol", mol); return t; }
        // a tank of 3 x 3 x 3 m over the machine, its valve on the machine
        GasRoom Over() { for (int y = 1; y <= 5; y++) for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Math.Abs(x) == 2 || Math.Abs(z) == 2 || y is 1 or 5 ? Id("tank_wall") : 0); Put(0, 1, 0, "valve"); var r = GasRooms.Form(At(0, 1, 0)); if (r != null) { r.Vent = false; r.Water = 0; r.SetAir(1); } return r; }
        string Say(BlockEntity e) => BEH[e.BlockId].Describe(e);
        try
        {
            // ---- no machine makes mass
            int n = 0; var bad = new List<string>(); foreach (var d in DEFS) if (d != null && BEH[d.Id] is IndustryBehavior) foreach (var r in IndustryBehavior.RecipesOf(d.Id)) { n++; if (r.MassOut > r.MassIn + 1e-6) bad.Add($"{d.IdName}: {r}"); } Check(n > 120 && bad.Count == 0, $"{n} recipes of all machines: none makes mass{(bad.Count == 0 ? "" : ": " + string.Join("; ", bad.Take(5)))}");

            // ---- water out of ice; without a tank it waits and keeps the ice
            var ov = Machine("volatile_oven", 6, ("packed_ice", 3)); Ticks(400); bool waits = CountIn(ov.Inv("input"), "packed_ice") == 3 && (int)ov.Num("status") == 6; string why = Say(ov); var pool = Over(); Ticks(1000);
            Check(waits && why.Contains("NOWHERE FOR ITS WATER") && pool != null && Math.Abs(pool.Water - 21) < 1e-6 && pool.Holds == Water && ov.Inv("input").All(s => s == null), $"volatile oven: 3 blocks of packed ice -> {pool?.Water:0} units of water in a tank on it ({pool?.Water * 125 / 1000:0.0} t); before it had one it waited");
            ov = Machine("volatile_oven", 6, ("carbon_stone", 1)); pool = Over(); Ticks(950); Check(CountIn(ov.Inv("output"), "coal") == 2 && CountIn(ov.Inv("output"), "tailings") == 6 && Math.Abs(pool.Water - 2) < 1e-6, $"carbon stone (2.2 t) -> {CountIn(ov.Inv("output"), "coal")} coal and {pool.Water * 125:0} kg of water");
            ov = Machine("volatile_oven", 6, ("methane_ice", 1)); pool = Over(); Ticks(350); Check(pool.Holds == LiquidMethane && Math.Abs(pool.Water - 9) < 1e-6, $"methane ice -> {pool.Water:0} units of liquid methane: rocket fuel"); ov = Machine("volatile_oven", 6, ("dry_ice", 1)); var tg = Tank(1, 0, 0, Gas.CarbonDioxide, 1); Ticks(300); Check(tg.Num("mol") > 900 && (int)ov.Num("status") == 7 && ov.Num("progress") < 30, $"dry ice -> carbon dioxide into a tank till it is full ({tg.Num("mol"):0} mol), then it waits");

            // ---- oxygen and metal out of regolith: the gas comes all the while; a full tank stops it, an emptied one lets it go on
            var rc = Machine("regolith_cell", 15, ("regolith", 2)); var o2 = Tank(0, 1, 0, Gas.Oxygen, 0); double total = 0, most = 0; int full = 0; bool said = false; for (int i = 0; i < 6000 && rc.Num("batches") < 1; i++) { Ticks(1); double m = o2.Num("mol"); most = Math.Max(most, m); if ((int)rc.Num("status") == 7) { full++; said |= Say(rc).Contains("TANKS ARE FULL"); if (full % 20 == 0) { total += m; o2.SetNum("mol", 0); } } } total += o2.Num("mol");
            Check(Math.Abs(total - 14000) < 60 && full > 100 && said && most < 1400 && CountIn(rc.Inv("output"), "aluminium_ingot") == 3 && CountIn(rc.Inv("output"), "silicon") == 5 && CountIn(rc.Inv("output"), "tailings") == 2 && CountIn(rc.Inv("input"), "regolith") is 0 or 1, $"regolith cell: a block (1.7 t) -> {total:0} mol ({total * .032:0} kg) of oxygen through a tank of {most:0} mol, 3 aluminium, 5 silicon, {CountIn(rc.Inv("output"), "iron_ingot")} iron ingot");
            rc = Machine("regolith_cell", 15, ("dark_regolith", 1)); Ticks(4100); Check(CountIn(rc.Inv("output"), "iron_ingot") == 2 && rc.Num("batches") == 1 && rc.Num("gas_out_kg") == 0, "without a tank its oxygen goes into the air and the metal is made all the same"); rc = Machine("regolith_cell", 15, ("regolith", 1)); Ticks(50); bool used = rc.Inv("input")[0] == null && rc.Num("loaded") == 1; Ticks(100); Check(used && rc.Num("progress") > 10, "what goes in is used up when it starts: nobody gets the oxygen and the regolith back");

            // ---- iron with hydrogen, the water back
            var hf = Machine("hydrogen_furnace", 8, ("iron_concentrate", 2)); pool = Over(); Ticks(50); bool dry = (int)hf.Num("status") == 2 && CountIn(hf.Inv("input"), "iron_concentrate") == 2; var h2 = Tank(1, 0, 0, Gas.Hydrogen, 1000); double fed = 1000; for (int i = 0; i < 1500 && hf.Num("batches") < 1; i++) { Ticks(1); if (h2.Num("mol") < 100) { h2.SetNum("gas", Gas.Hydrogen); h2.SetNum("mol", h2.Num("mol") + 900); fed += 900; } } double took = fed - h2.Num("mol");
            Check(dry && Math.Abs(took - 8600) < 20 && CountIn(hf.Inv("output"), "iron_ingot") == 3 && Math.Abs(pool.Water - 1) < 1e-6 && Math.Abs(hf.Num("liquid_out") - .2) < 1e-6, $"hydrogen furnace: 2 iron concentrate and {took:0} mol of hydrogen -> {CountIn(hf.Inv("output"), "iron_ingot")} iron ingots and {(pool.Water + hf.Num("liquid_out")) * 125:0} kg of water, {took * .002 * 9:0} in it all; no coal");
            hf = Machine("hydrogen_furnace", 8, ("titanium_concentrate", 3)); foreach (var (hx, hz) in new[] { (1, 0), (0, 1), (-1, 0) }) if (At(hx, 0, hz).Id == 0) Tank(hx, 0, hz, Gas.Hydrogen, 1200); for (int i = 0; i < 1500 && hf.Num("batches") < 1; i++) { Ticks(1); if (E(1, 0, 0).Num("mol") < 100) { E(1, 0, 0).SetNum("gas", Gas.Hydrogen); E(1, 0, 0).SetNum("mol", 1000); } } int oxide = CountIn(hf.Inv("output"), "titanium_oxide"); rc = Machine("regolith_cell", 15, ("titanium_oxide", 10)); Ticks(6100); Check(oxide == 3 && CountIn(rc.Inv("output"), "titanium_ingot") == 10, $"ilmenite with hydrogen -> titanium oxide; 10 of it in the cell -> {CountIn(rc.Inv("output"), "titanium_ingot")} titanium ingots, without carbon");

            // ---- copper with oxygen; coal first where there is some; what is built of regolith
            var sm = Machine("smelter", 4, ("copper_concentrate", 4)); Ticks(60); bool still = CountIn(sm.Inv("output"), "blister_copper") == 0 && (int)sm.Num("status") == 2; var ot = Tank(1, 0, 0, Gas.Oxygen, 1200); for (int i = 0; i < 700 && sm.Num("batches") < 1; i++) { Ticks(1); if (ot.Num("mol") < 200) { ot.SetNum("gas", Gas.Oxygen); ot.SetNum("mol", 1200); } } Check(still && CountIn(sm.Inv("output"), "blister_copper") == 3, "smelter: copper concentrate with oxygen, no coal: its own sulphur burns");
            sm = Machine("smelter", 15, ("regolith", 4), ("sulphur", 1)); Until(sm, "sulphur_concrete", 4); int conc = CountIn(sm.Inv("output"), "sulphur_concrete"); sm = Machine("smelter", 15, ("dark_regolith", 5)); Until(sm, "regolith_bricks", 4); int brick = CountIn(sm.Inv("output"), "regolith_bricks"); sm = Machine("smelter", 15, ("iron_regolith", 4)); Until(sm, "red_regolith_bricks", 3); int red = CountIn(sm.Inv("output"), "red_regolith_bricks"); sm = Machine("smelter", 15, ("anorthosite", 1)); Until(sm, "glass", 1); Check(conc == 4 && brick == 4 && red == 3 && CountIn(sm.Inv("output"), "glass") == 1 && AIRT[Id("sulphur_concrete")] && AIRT[Id("regolith_bricks")], "4 regolith + 1 sulphur -> 4 sulphur concrete, 5 dark regolith -> 4 bricks, 4 iron regolith -> 3 red ones, anorthosite -> glass; all airtight");
            var rf = Machine("refiner", 15, ("meteoric_iron", 1)); Until(rf, "nickel_steel_ingot", 58); Check(CountIn(rf.Inv("output"), "nickel_steel_ingot") == 58, "refiner: a block of meteoric iron -> 58 nickel steel ingots"); var asm = IndustryBehavior.RecipesOf(Id("assembler")); bool Makes(string a, string with = null) => asm.Any(r => r.Out[0].item == Item(a) && (with == null || r.Uses(Item(with)))); Check(Makes("regolith_cell") && Makes("hydrogen_furnace") && Makes("volatile_oven") && Makes("solar_panel_small", "silicon") && Makes("solar_panel_medium", "silicon") && Makes("solar_panel_large", "silicon"), "the assembler builds the three machines, and solar panels of silicon without a circuit board");

            // ---- their screens: four places for what comes out
            foreach (string b in new[] { "regolith_cell", "hydrogen_furnace", "volatile_oven" }) { var m = Machine(b, 0); UI.OpenBlockUi(b, At(0, 0, 0), Id(b)); bool ok = UI.TestLabel("title") == DEFS[Id(b)].Name && m.Inv("output").Length == 4; UI.CloseScreen(); if (!ok) Check(false, $"the screen of {b}"); }
        }
        finally { Clear(); foreach (var c in made) FreeChunk(c); }
    }
}
