namespace CubePlanet;

public static partial class SelfTest
{
    // mass on every block and item, no recipe makes mass; metals: crusher, concentrator (water from a pipe), smelter, air separation unit,
    // refiner (oxygen: fast; without: arc furnace), plate mill, copper through smelter and refiner; plates placed against the surface you look at
    static void Industry()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        // ----- the mass rule
        var noMass = new List<string>();
        for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] != null && DEFS[i].Mass <= 0) noMass.Add(DEFS[i].IdName);
        foreach (var it in GameAssets.ItemReg.All) if (Mass.OfItem(it.Id) <= 0) noMass.Add("item " + it.IdName);
        Check(noMass.Count == 0, $"every block and item has a mass ({(noMass.Count == 0 ? "all" : "missing: " + string.Join(", ", noMass.Take(12)))})");
        // ----- airtight: every block says; which faces seal follows the collision boxes in each state
        var noAir = new List<string>();
        for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] != null && !DEFS[i].AirtightSet) noAir.Add(DEFS[i].IdName);
        Check(noAir.Count == 0, $"every block says whether it is airtight ({(noAir.Count == 0 ? "all" : "missing: " + string.Join(", ", noAir.Take(12)))})");
        int W(string block, string json) => (int)DEFS[Id(block)].State.Apply(0, System.Text.Json.JsonDocument.Parse(json).RootElement);
        int Seal(string block, string json = "{}") => Blocks.SealedFaces(Id(block), W(block, json));
        const int SealNX = 2, SealPY = 4, SealNY = 8, SealNZ = 32; // (not PX / PY / PZ: those are BlockAccess's)
        var seals = new (string block, string state, int want)[]
        {
            ("stone", "{}", 63), ("glass", "{}", 63), ("oak_planks", "{}", 63), ("sand", "{}", 0), ("oak_leaves", "{}", 0), ("chest", "{}", 0),
            ("water", "{}", 0), ("oak_fence", "{}", 0), ("steel_rod", "{}", 0), ("furnace", "{}", 0),
            ("oak_slab", "{\"half\": \"bottom\"}", SealNY), ("oak_slab", "{\"half\": \"top\"}", SealPY),
            ("steel_plate", "{\"facing\": \"north\"}", SealNZ), ("oak_vertical_slab", "{}", SealNZ),
            ("oak_stairs", "{}", SealNY | SealNZ), ("oak_door", "{}", SealNZ), ("oak_door", "{\"open\": true}", SealNX),
        };
        var badSeal = seals.Where(t => Seal(t.block, t.state) != t.want).Select(t => $"{t.block} {t.state}: {Seal(t.block, t.state)} not {t.want}").ToList();
        // a plate turned to every facing seals exactly one face, a different one each time
        var plateFaces = new[] { "north", "east", "south", "west", "up", "down" }.Select(f => Seal("steel_plate", $"{{\"facing\": \"{f}\"}}")).ToList();
        Check(badSeal.Count == 0 && plateFaces.All(m => m != 0 && (m & (m - 1)) == 0) && plateFaces.Aggregate(0, (x, m) => x | m) == 63,
              $"sealed faces follow the collision boxes ({(badSeal.Count == 0 ? "stone all, slab its flat side, plate its own face in all 6 facings, door closed / open, chest none" : string.Join("; ", badSeal))}; plate {string.Join(",", plateFaces)})");
        var made = new List<string>(); int nr = 0;
        bool Bad(double inKg, double outKg) => outKg > inKg * (1 + 1e-9) + 1e-6;
        foreach (var r in GameAssets.RecipeReg.SmeltingRecipes) { nr++; if (Bad(r.Batch.MassIn, r.Batch.MassOut)) made.Add(r.IdName); }
        for (int i = 1; i < DEFS.Length; i++)
            foreach (var r in ProcessorBehavior.RecipesOf(i).Concat(IndustryBehavior.RecipesOf(i))) { nr++; if (Bad(r.MassIn, r.MassOut)) made.Add($"{DEFS[i].IdName}: {r} ({r.MassIn:0.###} kg -> {r.MassOut:0.###} kg)"); }
        Check(made.Count == 0 && nr > 40, $"no recipe makes mass ({nr} recipes{(made.Count == 0 ? "" : "; makes mass: " + string.Join("; ", made.Take(6)))})");
        double plate = Mass.OfItem(Item("steel_plate")), ingot = Mass.OfItem(Item("steel_ingot"));
        Check(Math.Abs(plate - 4 * ingot) < 1e-6 && Math.Abs(16 * plate - 7850) < 1e-6 && Mass.OfItem(Item("stone")) == 2700 && Math.Abs(Mass.OfItem(Item("steel_rod")) * 4 - ingot) < 1e-6,
              $"a steel plate (1/16 of a block of steel, drawn 1/8 thick) is 4 ingots, 16 plates are a block of steel ({Mass.Text(plate)}, {Mass.Text(16 * plate)}); a rod is 1/4 ingot");
        var sawR = ProcessorBehavior.RecipesOf(Id("sawmill")).First(r => r.Uses(Item("oak_log")));
        Check(sawR.Out.Any(o => o.item == Item("oak_planks") && o.count < sawR.In[0].count), $"the sawmill makes less than one block of planks from a log ({sawR.Out.First().count} of {sawR.In[0].count} logs, and wood chips)");

        // ----- a test site in the air
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        var chunksMade = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); chunksMade.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null)
        {
            int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing");
            if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
            p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p);
        }
        void Clear() { for (int y = 3; y <= 14; y++) for (int z = -4; z <= 6; z++) for (int x = -18; x <= 6; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); PipeContents.Reset(); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key];
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        void Until(BlockEntity m, string item, int n) { for (int i = 0; i < 6000 && CountIn(m.Inv("output"), item) < n; i++) BlockActions.Tick(.1); } // (as long as its energy takes: at most ten minutes)
        void Coal(int x, int y, int z, int count) { for (int k = 0; k < count; k++) { Put(x - k, y, z, "coal_generator", "north"); E(x - k, y, z).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } }
        int CountIn(ItemStack[] inv, string item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == Item(item)).Sum(s => s.Count);
        BlockEntity Machine(string block, int gens, params (string item, int n)[] input)
        {
            Clear(); Put(0, 8, 0, block, "north"); if (gens > 0) Coal(-1, 8, 0, gens); var m = E(0, 8, 0);
            for (int k = 0; k < input.Length; k++) m.Inv("input")[k] = new ItemStack(Item(input[k].item), input[k].n);
            return m;
        }
        BlockEntity O2Tank(int x, int y, int z, double mol) { Put(x, y, z, "tank"); var t = E(x, y, z); t.SetNum("gas", Gas.Oxygen); t.SetNum("mol", mol); return t; }

        // crusher: an iron ore block (4 t) -> 16 crushed iron ore (250 kg each)
        var cr = Machine("jaw_crusher", 2, ("iron_ore", 1)); Ticks(140);
        Check(CountIn(cr.Inv("output"), "crushed_iron_ore") == 16 && cr.Inv("input")[0] == null, $"jaw crusher: an iron ore block -> {CountIn(cr.Inv("output"), "crushed_iron_ore")} crushed iron ore ({cr.Num("power"):0.0} E/s)");
        // concentrator: water from a pipe at its back (south), 1 unit a batch
        Clear(); SetCell(bi, f, x0, y0 + 5, z0 + 1, Stone); SetCell(bi, f, x0, y0 + 6, z0 + 1, Water, 8);
        foreach (var (wx, wz) in new[] { (1, 1), (-1, 1), (0, 2), (0, 0) }) SetCell(bi, f, x0 + wx, y0 + 6, z0 + wz, Stone);
        Put(0, 7, 1, "liquid_pipe"); Put(0, 8, 1, "liquid_pipe"); Put(0, 8, 0, "ore_concentrator", "north"); Coal(-1, 8, 0, 3);
        var oc = E(0, 8, 0); oc.Inv("input")[0] = new ItemStack(Item("crushed_iron_ore"), 3); Ticks(50); string three = BEH[oc.BlockId].UiText(oc, "batch"); bool still3 = oc.Num("progress") == 0; oc.Inv("input")[0].Count = 4; Ticks(700); int conc = CountIn(oc.Inv("output"), "iron_concentrate"), mud = CountIn(oc.Inv("output"), "tailings");
        int water = Wl(Wcell(bi, f, x0, y0 + 6, z0 + 1));
        Check(three == "3 OF 4 CRUSHED IRON ORE" && still3 && conc == 3 && mud == 1 && water + oc.Num("water") == 6 && water == 0 && oc.Inv("input")[0] == null,
              $"ore concentrator: 3 crushed iron ore wait ({three}), 4 + 2 units of water from a pipe -> {conc} concentrate and {mud} tailings; it filled its tank from the pipe: {oc.Num("water"):0} units left in it, {water} in the water block");
        // ... or from a bucket in its slot: it takes what fits and leaves the bucket there; without water it does not begin; lava stays in the bucket; broken, its water goes back
        {
            ItemStack Pail(int fill, string liquid = "water") { var b = new ItemStack(Item("bucket"), 1); var d = b.Def.State; b.State = d.Find("fill").With(b.State, fill); b.State = d.Find("liquid").With(b.State, Array.IndexOf(d.Find("liquid").Values, liquid)); return b; }
            var bo = Machine("ore_concentrator", 3, ("crushed_iron_ore", 8)); Ticks(30); bool dry = (int)bo.Num("status") == 3 && bo.Num("progress") == 0; string says = BEH[bo.BlockId].UiText(bo, "water_text");
            bo.Inv("bucket")[0] = Pail(8, "lava"); Ticks(10); bool lava = bo.Num("water") == 0 && WaterSim.InBucket(bo.Inv("bucket")[0]) == 8 && BEH[bo.BlockId].UiText(bo, "water_text").Contains("LAVA");
            bo.Inv("bucket")[0] = Pail(5); Ticks(2); double five = bo.Num("water"); bo.Inv("bucket")[0] = Pail(8); Ticks(2); double eight = bo.Num("water"); int kept = WaterSim.InBucket(bo.Inv("bucket")[0]); Until(bo, "iron_concentrate", 6); Ticks(2); double end = bo.Num("water") + WaterSim.InBucket(bo.Inv("bucket")[0]);
            bool stays = bo.Inv("bucket")[0] is { Count: 1 } pail && pail.Def.Behavior == "bucket"; double sea = WaterSim.Reservoir, left = bo.Num("water"); BEH[bo.BlockId].OnBreak(At(0, 8, 0), bo.BlockId, 0);
            Check(dry && says.StartsWith("WATER 0 / 8") && lava && five == 5 && eight == 8 && kept == 5 && stays && end == 9 && CountIn(bo.Inv("output"), "iron_concentrate") == 6 && left > 0 && WaterSim.Reservoir == sea + left,
                  $"its water tank: dry it waits ({says}); a bucket with 5 gives {five:0}, a full one {eight - five:0} more and keeps {kept}; two batches take 4, {end:0} left; the bucket stays in its slot, lava stays in the bucket");
        }
        // smelter: coal is the fuel and the carbon, limestone gives more iron; crushed gold ore works too
        var sm = Machine("smelter", 3, ("iron_concentrate", 3), ("coal", 8), ("crushed_limestone", 1)); Until(sm, "pig_iron", 5);
        int limed = CountIn(sm.Inv("output"), "pig_iron"); bool clean = sm.Inv("input").All(s => s == null); double smE = sm.Num("power"); sm = Machine("smelter", 3, ("crushed_iron_ore", 4), ("coal", 8)); Until(sm, "pig_iron", 3);
        Check(limed == 5 && clean && CountIn(sm.Inv("output"), "pig_iron") == 3, $"smelter: 3 iron concentrate + 8 coal + limestone -> {limed} pig iron ({smE:0.0} E/s); 4 crushed iron ore + 8 coal without limestone -> {CountIn(sm.Inv("output"), "pig_iron")}");
        var sg = Machine("smelter", 3, ("crushed_gold_ore", 10), ("coal", 2)); Until(sg, "gold_ingot", 3);
        Check(CountIn(sg.Inv("output"), "gold_ingot") == 3, $"smelter: 10 crushed gold ore + 2 coal -> {CountIn(sg.Inv("output"), "gold_ingot")} gold bars");
        // air separation unit: 100 E/s -> ~38 mol of oxygen a second into a tank
        Clear(); Put(0, 8, 0, "air_separator"); Coal(-1, 8, 0, 5); Put(0, 9, 0, "tank"); var at = E(0, 9, 0); Ticks(100);
        double expect = AirSeparatorBehavior.Power * 10 / AirSeparatorBehavior.EPerMol;
        Check((int)at.Num("gas") == Gas.Oxygen && Math.Abs(at.Num("mol") - expect) < expect * .05, $"air separation unit: {at.Num("mol"):0} mol of oxygen in 10 s at 100 E/s (expected {expect:0})");
        // with a tank set to take nitrogen beside it, it keeps the nitrogen too (3.7 mol for each of oxygen)
        Clear(); Put(0, 8, 0, "air_separator"); Coal(-1, 8, 0, 5); Put(0, 9, 0, "tank"); Put(1, 8, 0, "tank"); E(1, 8, 0).SetNum("filter", Gas.Nitrogen); Put(0, 8, 1, "tank"); E(0, 8, 1).SetNum("filter", Gas.Argon); var ar = E(0, 8, 1); var nt = E(1, 8, 0); var ot2 = E(0, 9, 0); Ticks(50);
        double nRatio = nt.Num("mol") / Math.Max(1e-9, ot2.Num("mol"));
        Check((int)nt.Num("gas") == Gas.Nitrogen && (int)ot2.Num("gas") == Gas.Oxygen && Math.Abs(nRatio - .78084 / .20946) < .01,
              $"air separation unit with a nitrogen tank: {ot2.Num("mol"):0} mol of oxygen and {nt.Num("mol"):0} mol of nitrogen ({nRatio:0.00} to 1, air has {.78084 / .20946:0.00})");
        Check((int)ar.Num("gas") == Gas.Argon && Math.Abs(ar.Num("mol") / Math.Max(1e-9, ot2.Num("mol")) - .00934 / .20946) < .001, $"and in a tank set to argon {ar.Num("mol"):0.0} mol of that: what an ion engine runs on");
        // refiner: with 1,100 mol of oxygen on its tanks it makes steel in 5 s; with too little it uses the arc furnace (15 s)
        var ro = Machine("refiner", 4, ("pig_iron", 4)); var t1 = O2Tank(1, 8, 0, 600); var t2 = O2Tank(0, 9, 0, 600); Ticks(65);
        Check(CountIn(ro.Inv("output"), "steel_ingot") == 3 && Math.Abs(t1.Num("mol") + t2.Num("mol") - 100) < 1e-6,
              $"refiner with oxygen: 4 pig iron -> {CountIn(ro.Inv("output"), "steel_ingot")} steel ingots in 6 s, {t1.Num("mol") + t2.Num("mol"):0} mol of oxygen left");
        var ra = Machine("refiner", 4, ("pig_iron", 4)); var t3 = O2Tank(1, 8, 0, 1000); Ticks(65);
        bool slow = CountIn(ra.Inv("output"), "steel_ingot") == 0 && ra.Num("progress") > 0; Until(ra, "steel_ingot", 3);
        Check(slow && CountIn(ra.Inv("output"), "steel_ingot") == 3 && t3.Num("mol") == 1000, $"refiner without enough oxygen uses the arc furnace instead of waiting ({(slow ? "slower" : "not slower")}, {CountIn(ra.Inv("output"), "steel_ingot")} steel, oxygen untouched)");
        // plate mill
        var pm = Machine("plate_mill", 4, ("steel_ingot", 8)); Ticks(320);
        Check(CountIn(pm.Inv("output"), "steel_plate") == 2 && pm.Inv("input")[0] == null, $"plate mill: 8 steel ingots -> {CountIn(pm.Inv("output"), "steel_plate")} steel plates");
        // copper: smelter -> blister copper -> refiner (electrolysis) -> copper + anode slime
        var cs = Machine("smelter", 3, ("copper_concentrate", 3), ("coal", 2)); Until(cs, "blister_copper", 3);
        Check(CountIn(cs.Inv("output"), "blister_copper") == 3, $"smelter: 3 copper concentrate + 2 coal -> {CountIn(cs.Inv("output"), "blister_copper")} blister copper");
        var er = Machine("refiner", 4, ("blister_copper", 2)); Until(er, "copper_ingot", 2);
        Check(CountIn(er.Inv("output"), "copper_ingot") == 2 && CountIn(er.Inv("output"), "anode_slime") == 2, $"refiner: 2 blister copper -> {CountIn(er.Inv("output"), "copper_ingot")} copper ingots + {CountIn(er.Inv("output"), "anode_slime")} anode slime");
        // aluminium: alumina + coal (carbon anodes) -> aluminium in the electrolysis cell (3.7 MW: 15 coal generators)
        var ec = Machine("electrolysis_cell", 15, ("alumina", 5), ("coal", 2)); Until(ec, "aluminium_ingot", 15);
        Check(CountIn(ec.Inv("output"), "aluminium_ingot") == 15, $"electrolysis cell: 5 alumina + 2 coal -> {CountIn(ec.Inv("output"), "aluminium_ingot")} aluminium ingots ({ec.Num("power"):0} E/s)");
        // alloys in the smelter, silver out of lead in the refiner
        var bz = Machine("smelter", 3, ("copper_ingot", 7), ("tin_ingot", 1)); Until(bz, "bronze_ingot", 8);
        Check(CountIn(bz.Inv("output"), "bronze_ingot") == 8 && bz.Inv("input").All(s => s == null), $"smelter: 7 copper + 1 tin -> {CountIn(bz.Inv("output"), "bronze_ingot")} bronze ingots");
        var pb = Machine("refiner", 4, ("lead_bullion", 2)); Until(pb, "lead_ingot", 2);
        Check(CountIn(pb.Inv("output"), "lead_ingot") == 2 && CountIn(pb.Inv("output"), "silver_ingot") == 2, $"refiner: 2 lead bullion -> {CountIn(pb.Inv("output"), "lead_ingot")} lead ingot + {CountIn(pb.Inv("output"), "silver_ingot")} silver bar");
        // every recipe there is: with one thing too few it waits and its window says for what; with enough it gives all it says, whole, and uses up all it takes
        {
            var wrong = new List<string>(); int tried = 0; void Try(string where, ProcRecipe r, IReadOnlyList<ProcRecipe> all, int slots, int outs)
            {
                tried++; ItemStack[] In(int less) { var l = new List<ItemStack>(); for (int i = 0; i < r.In.Length; i++) { int n = r.In[i].count - (i == 0 ? less : 0), most = GameAssets.ItemReg.Get(r.In[i].item).StackSize; for (; n > 0; n -= most) l.Add(new ItemStack(r.In[i].item, Math.Min(n, most))); } while (l.Count < slots) l.Add(null); return l.ToArray(); }
                var full = In(0); var output = new ItemStack[outs]; if (full.Length > slots) { wrong.Add($"{where} {r}: takes {full.Length} slots of {slots}"); return; } if (!Processing.Has(full, r) || !Processing.Fits(output, r)) { wrong.Add($"{where} {r}: does not fit"); return; }
                string says = Processing.Tell(full, output, new[] { r }); Processing.Consume(full, r); Processing.Give(output, r); if (full.Any(s => s != null) || r.Out.Any(o => output.Where(s => s?.Item == o.item).Sum(s => s.Count) != o.count) || r.Out.Length > 0 && !says.Contains(" -> ")) wrong.Add($"{where} {r}: {says}");
                var few = In(1); string wants = Processing.Tell(few, new ItemStack[outs], new[] { r }); if (Processing.Has(few, r) || few.Any(s => s != null) && !wants.Contains($"{r.In[0].count - 1} OF {r.In[0].count} ")) wrong.Add($"{where} {r}: one too few, and it says '{wants}'");
            }
            foreach (var s in GameAssets.RecipeReg.SmeltingRecipes) Try("furnace", s.Batch, new[] { s.Batch }, 1, 1); for (int i = 1; i < DEFS.Length; i++) foreach (var r in ProcessorBehavior.RecipesOf(i).Concat(IndustryBehavior.RecipesOf(i))) { var be = new BlockEntity(At(0, 8, 0), i, DEFS[i].State); Try(DEFS[i].IdName, r, null, be.Inv("input").Length, be.Inv("output").Length); }
            Check(wrong.Count == 0 && tried > 300, $"all {tried} recipes of furnaces and machines take and give whole things, and say what they wait for ({string.Join("; ", wrong.Take(6))})");
            // one iron ore block by every way there is: whole ingots of steel, nothing left over, more at each step up
            {
                IEnumerable<ProcRecipe> All(string at) => at == "furnace" ? GameAssets.RecipeReg.SmeltingRecipes.Select(s => s.Batch) : at == "anvil" ? GameAssets.RecipeReg.Crafts.Where(c => c.Station == "anvil").Select(c => new ProcRecipe { In = c.In.Select(n => (n.Any[0], n.Count)).ToArray(), Out = new[] { (c.Out, c.Count) } }) : IndustryBehavior.RecipesOf(Id(at));
                int Way(bool lime, params (string at, string from, string to)[] way) { int n = 1; foreach (var (at, from, to) in way) { var r = All(at).FirstOrDefault(r => r.Uses(Item(from)) && r.Out.Any(o => o.item == Item(to)) && r.GasIn != Gas.Oxygen && r.Uses(Item("crushed_limestone")) == (lime && at == "smelter")); int takes = r?.In.First(i => i.item == Item(from)).count ?? 1; if (r == null || n % takes != 0) return -1; n = n / takes * r.Out.First(o => o.item == Item(to)).count; } return n; }
                var crush = ("jaw_crusher", "iron_ore", "crushed_iron_ore"); var wash = ("ore_concentrator", "crushed_iron_ore", "iron_concentrate"); var steel = ("refiner", "pig_iron", "steel_ingot"); var c = ("smelter", "crushed_iron_ore", "pig_iron"); var w = ("smelter", "iron_concentrate", "pig_iron");
                int[] got = { Way(false, ("furnace", "iron_ore", "iron_ingot"), ("anvil", "iron_ingot", "steel_ingot")), Way(false, crush, c, steel), Way(true, crush, c, steel), Way(false, crush, wash, w, steel), Way(true, crush, wash, w, steel), Way(false, crush, wash, ("hydrogen_furnace", "iron_concentrate", "iron_ingot"), ("refiner", "iron_ingot", "steel_ingot")) };
                int kinds = new[] { "furnace", "smelter", "hydrogen_furnace", "refiner", "anvil" }.Sum(at => All(at).Count(r => r.Plain == null && r.Out.Any(o => o.item == Item("steel_ingot") || o.item == Item("pig_iron") || o.item == Item("iron_ingot")) && r.In[0].item != Item("deepslate_iron_ore") && r.In.Any(i => new[] { "iron_ore", "crushed_iron_ore", "iron_concentrate", "pig_iron", "iron_ingot" }.Any(x => Item(x) == i.item))));
                Check(got.SequenceEqual(new[] { 4, 9, 12, 12, 15, 16 }) && kinds == 7, $"steel out of one iron ore block, nothing left over: furnace and anvil {got[0]}; crusher, smelter, refiner {got[1]}, with limestone {got[2]}; concentrated too {got[3]}, with limestone {got[4]}; with hydrogen {got[5]}; {kinds} recipes from ore to steel");
            }
            // every other ore by the same steps: the furnace gives a little, crusher and smelter more, the concentrator the most; whole ingots out of one block, nothing left over
            {
                IReadOnlyList<ProcRecipe> At2(string at) => at == "furnace" ? GameAssets.RecipeReg.SmeltingRecipes.Select(s => s.Batch).ToList() : IndustryBehavior.RecipesOf(Id(at));
                string Ladder(string m, string raw, string conc, string rawTo, string metal, string last)
                {
                    int Go(params (string at, string from, string to)[] way) { int n = 1; foreach (var (at, from, to) in way) { var r = At2(at).FirstOrDefault(r => r.Uses(Item(from)) && r.Out.Any(o => o.item == Item(to)) && r.GasIn == 0); int takes = r?.In.First(i => i.item == Item(from)).count ?? 1; if (r == null || n % takes != 0) return -1; n = n / takes * r.Out.First(o => o.item == Item(to)).count; } return n; }
                    string ore = raw, fine = "crushed_" + m; var crush = ("jaw_crusher", ore, fine); var end = metal == rawTo ? Array.Empty<(string, string, string)>() : new[] { ("refiner", rawTo, metal) }; int f = At2("furnace").FirstOrDefault(r => r.Uses(Item(ore)))?.Out[0].count ?? 0;
                    int s = At2("smelter").Any(r => r.Uses(Item(fine))) ? Go(new[] { crush, ("smelter", fine, rawTo) }.Concat(end).ToArray()) : 0, c = Go(new[] { crush, ("ore_concentrator", fine, conc) }.Concat(last == "smelter" ? new[] { ("smelter", conc, rawTo) }.Concat(end) : last == "" ? Array.Empty<(string, string, string)>() : new[] { (last, conc, metal) }).ToArray()); return $"{f} {s} {c}";
                }
                var ways = new[] { ("copper", Ladder("copper_ore", "copper_ore", "copper_concentrate", "blister_copper", "copper_ingot", "smelter"), "1 2 3"), ("tin", Ladder("tin_ore", "tin_ore", "tin_concentrate", "tin_ingot", "tin_ingot", "smelter"), "1 2 3"), ("lead", Ladder("lead_ore", "lead_ore", "lead_concentrate", "lead_bullion", "lead_ingot", "smelter"), "1 2 3"),
                    ("gold", Ladder("gold_ore", "gold_ore", "gold_concentrate", "gold_ingot", "gold_ingot", "smelter"), "2 3 4"), ("zinc", Ladder("zinc_ore", "zinc_ore", "zinc_concentrate", "zinc_ingot", "zinc_ingot", "refiner"), "0 2 3"), ("nickel", Ladder("nickel_ore", "nickel_ore", "nickel_concentrate", "nickel_matte", "nickel_ingot", "smelter"), "0 1 2"),
                    ("aluminium", Ladder("bauxite", "bauxite", "alumina", "aluminium_ingot", "aluminium_ingot", "electrolysis_cell"), "0 0 15"), ("lithium", Ladder("lithium_ore", "lithium_ore", "lithium_concentrate", "lithium_ingot", "lithium_ingot", "electrolysis_cell"), "0 0 3"), ("titanium", Ladder("ilmenite", "ilmenite_ore", "titanium_concentrate", "titanium_ingot", "titanium_ingot", "refiner"), "0 0 4"), ("uranium", Ladder("uranium_ore", "uranium_ore", "uranium_concentrate", "uranium_concentrate", "uranium_concentrate", ""), "0 0 2") };
                string Named(int i) => GameAssets.ItemReg.Get(i).IdName; var odd = GameAssets.RecipeReg.SmeltingRecipes.Select(r => Named(r.Input)).Where(n => n.StartsWith("crushed_") || n.EndsWith("_concentrate")).ToList(); var raws = IndustryBehavior.RecipesOf(Id("smelter")).Select(r => Named(r.In[0].item)).Where(n => n.EndsWith("_ore") && !n.StartsWith("crushed_")).ToList();
                Check(ways.All(w => w.Item2 == w.Item3) && odd.Count == 0 && raws.Count == 0, $"ingots out of one ore block (furnace, crusher and smelter, concentrator too), nothing left over: {string.Join("; ", ways.Select(w => w.Item2 == w.Item3 ? $"{w.Item1} {w.Item2}" : $"{w.Item1} {w.Item2} NOT {w.Item3}"))}; the furnace takes whole ore only, the smelter none ({string.Join(", ", odd.Concat(raws))})");
            }
            // the list beside every machine's window: what it can do, a click puts a batch in
            {
                var bare = new List<string>(); int lists = 0; for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] != null && (BEH[i] is SmeltingBehavior or ElectricFurnaceBehavior or ProcessorBehavior || BEH[i] is IndustryBehavior && !IndustryBehavior.Chooses(i))) { Machine(DEFS[i].IdName, 0); UI.OpenBlockUi(DefinitionFile.Str(DEFS[i].Json, "ui_id.id_name"), At(0, 8, 0), i); if (UI.TestRows() == 0) bare.Add(DEFS[i].IdName); else lists++; foreach (var (ww, hh) in new[] { (1280, 720), (1920, 1080), (800, 600) }) UI.ScreenFrame(ww, hh); UI.CloseScreen(); }
                Check(bare.Count == 0 && lists >= 12, $"{lists} machines and furnaces have their recipes beside their window ({(bare.Count == 0 ? "all" : "none: " + string.Join(", ", bare))})");
                var hot = PlayerInventory.Hotbar.Select(x => x?.Clone()).ToArray(); var main = PlayerInventory.Main.Select(x => x?.Clone()).ToArray(); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
                PlayerInventory.Hotbar[0] = new ItemStack(Item("crushed_iron_ore"), 13); PlayerInventory.Hotbar[1] = new ItemStack(Item("coal"), 64); PlayerInventory.Hotbar[2] = new ItemStack(Item("crushed_limestone"), 2); PlayerInventory.Hotbar[3] = new ItemStack(Item("bucket"), 1);
                var se = Machine("smelter", 0); UI.OpenBlockUi("smelter", At(0, 8, 0), Id("smelter")); string text = UI.TestRowText("pig_iron", "crushed_iron_ore"), one = UI.TestRow("pig_iron", "crushed_iron_ore"); bool first = CountIn(se.Inv("input"), "crushed_iron_ore") == 4 && CountIn(se.Inv("input"), "coal") == 8 && CountIn(se.Inv("input"), "crushed_limestone") == 1; string two = UI.TestRow("pig_iron", "crushed_iron_ore"); bool second = CountIn(se.Inv("input"), "crushed_iron_ore") == 8; UI.TestRow("pig_iron", "crushed_iron_ore", true); int loadedAll = CountIn(se.Inv("input"), "crushed_iron_ore"), limeAll = CountIn(se.Inv("input"), "crushed_limestone"); string no = UI.TestRow("blister_copper", "copper_concentrate"); UI.CloseScreen();
                Machine("ore_concentrator", 0); UI.OpenBlockUi("ore_concentrator", At(0, 8, 0), Id("ore_concentrator")); var ce = E(0, 8, 0); UI.TestClick("hotbar", 1, true); UI.TestClick("bucket", 0, true); bool coalOut = ce.Inv("bucket")[0] == null && UI.cursor?.Item == Item("coal"); UI.TestClick("hotbar", 1, true); UI.TestClick("hotbar", 3, true, true); bool pailIn = ce.Inv("bucket")[0]?.Item == Item("bucket") && ce.Inv("input").All(x => x == null); UI.CloseScreen();
                Array.Copy(hot, PlayerInventory.Hotbar, hot.Length); Array.Copy(main, PlayerInventory.Main, main.Length);
                Check(first && second && loadedAll >= 12 && limeAll == 2 && CountIn(se.Inv("input"), "coal") >= 24 && one == "ONE BATCH IS IN" && two == one && no.StartsWith("MISSING: ") && text.Contains("WITH 1 CRUSHED LIMESTONE: +1 PIG IRON") && UI.cursor == null, $"a click on a line puts a batch in, one more the next, shift the rest, past the last limestone ({loadedAll} of 13 crushed ore, {limeAll} limestone); \"{no}\"; the line says \"{text}\"");
                Check(coalOut && pailIn, "the water slot takes a bucket and nothing else; shift + click puts a bucket there, not among the ore");
            }
            // an ore block never goes in for nothing: in the furnace each gives a whole ingot or more
            var none = new[] { "iron", "copper", "tin", "lead", "gold" }.Where(m => GameAssets.RecipeReg.SmeltingFor(Item(m + "_ore")) is not { Take: 1, Count: >= 1 }).ToList(); Check(none.Count == 0, $"each block of iron, copper, tin, lead and gold ore gives something in the furnace at once ({string.Join(", ", none)})");
        }
        // extractor filter: concentrate and tailings in a machine's output, the extractor set to tailings moves only those into a chest
        Clear(); Put(0, 8, 0, "ore_concentrator", "north"); Coal(-1, 8, 0, 1); Put(0, 8, 1, "extractor", "south"); Put(0, 8, 2, "chest", "north");
        var ocx = E(0, 8, 0); ocx.Inv("output")[0] = new ItemStack(Item("iron_concentrate"), 5); ocx.Inv("output")[1] = new ItemStack(Item("tailings"), 3);
        E(0, 8, 1).SetNum("filter", Item("tailings")); Ticks(30);
        Check(CountIn(E(0, 8, 2).Inv("slots"), "tailings") == 3 && CountIn(E(0, 8, 2).Inv("slots"), "iron_concentrate") == 0 && CountIn(ocx.Inv("output"), "iron_concentrate") == 5,
              $"an extractor set to tailings moves only the tailings ({CountIn(E(0, 8, 2).Inv("slots"), "tailings")} tailings, {CountIn(E(0, 8, 2).Inv("slots"), "iron_concentrate")} concentrate in the chest)");
        // assembler: pick "Extractor" on its screen; a chest holds its parts and some it does not need, an extractor loads only the right ones;
        // it builds an extractor block item; switching products clears the job
        Clear(); Put(0, 8, 0, "assembler", "north"); Coal(-1, 8, 0, 4); var asmE = E(0, 8, 0);
        var asmRecipes = IndustryBehavior.RecipesOf(Id("assembler")); int exI = asmRecipes.ToList().FindIndex(r => r.Out[0].item == Item("extractor"));
        // click "Extractor" in its screen's recipe grid holding 2 coils, 3 circuit boards and 9 steel rods: it picks that and loads one batch
        var savedHot = PlayerInventory.Hotbar.Select(x => x?.Clone()).ToArray(); var savedMain = PlayerInventory.Main.Select(x => x?.Clone()).ToArray();
        Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
        PlayerInventory.Hotbar[0] = new ItemStack(Item("copper_coil"), 2); PlayerInventory.Hotbar[1] = new ItemStack(Item("circuit_board"), 3); PlayerInventory.Main[0] = new ItemStack(Item("steel_rod"), 9);
        UI.OpenBlockUi("assembler", At(0, 8, 0), Id("assembler"));
        bool clickedGrid = UI.TestRecipe(exI);
        string making = UI.TestLabel("title") ?? "", needs = UI.TestLabel("needs1") ?? ""; UI.CloseScreen();
        var exNeeds = asmRecipes[exI].In.ToDictionary(i => i.item, i => i.count);
        bool loadedOne = exNeeds.All(kv => CountIn(asmE.Inv("input"), GameAssets.ItemReg.Get(kv.Key).IdName) == kv.Value) && PlayerInventory.Hotbar[0]?.Count == 2 - exNeeds[Item("copper_coil")];
        UI.OpenBlockUi("assembler", At(0, 8, 0), Id("assembler")); UI.TestRecipe(exI, true); UI.CloseScreen(); // shift: as many as there are parts for
        int coilsIn = CountIn(asmE.Inv("input"), "copper_coil");
        Array.Copy(savedHot, PlayerInventory.Hotbar, savedHot.Length); Array.Copy(savedMain, PlayerInventory.Main, savedMain.Length); Array.Clear(asmE.Inv("input"));
        int all = UI.RecipeMatches(Id("assembler"), "").Count, pipes = UI.RecipeMatches(Id("assembler"), "pipe").Count, wind = UI.RecipeMatches(Id("assembler"), "Wind Turbine").Count;
        Check(all == asmRecipes.Count && pipes >= 4 && pipes < 10 && wind == 3 && IndustryBehavior.PowerOf(Id("assembler")) == 0 && asmRecipes.All(r => r.Time == 0),
              $"assembler recipe search: {all} recipes, 'pipe' finds {pipes}, 'Wind Turbine' {wind}; it needs no power and no time");
        Check(clickedGrid && loadedOne && coilsIn == 2,$"assembler recipe grid: a click on the extractor chooses it and loads one batch of parts from the inventory ({loadedOne}); shift-click loads all there are ({coilsIn} coils)");
        Put(0, 8, 2, "chest", "north"); var pc = E(0, 8, 2).Inv("slots");
        pc[0] = new ItemStack(Item("copper_coil"), 2); pc[1] = new ItemStack(Item("circuit_board"), 2); pc[2] = new ItemStack(Item("steel_rod"), 4); pc[3] = new ItemStack(Item("bearing"), 5);
        Put(0, 8, 1, "extractor", "north"); Ticks(20);
        bool noBearing = CountIn(asmE.Inv("input"), "bearing") == 0;
        double tEx = asmRecipes[exI].Time; Ticks((int)(tEx * 10) + 40);
        int built = CountIn(asmE.Inv("output"), "extractor");
        Check(exI >= 0 && making.Contains("EXTRACTOR") && making.StartsWith("Makes") && needs.Contains("COPPER COIL") && noBearing && built == 2 && asmRecipes.All(r => r.MassOut <= r.MassIn + 1e-6),
              $"assembler: '{making}' ({needs}); the extractor loads only its parts (bearings left in the chest: {noBearing}); built {built} extractors at once (parts for 2, no time); {asmRecipes.Count} recipes, none makes mass");
        // ----- it stops at the number set on its screen, and goes on when some are taken out; machines ten and twenty times as big
        {
            var ae = new BlockEntity(default, Id("assembler"), DEFS[Id("assembler")].State); var am = (IndustryBehavior)BEH[Id("assembler")]; int ri = IndustryBehavior.RecipesOf(Id("assembler")).ToList().FindIndex(q => q.Out.Any(o => o.item == GameAssets.ItemReg.Id("decoupler"))); ae.SetNum("recipe", ri); ae.Inv("input")[0] = new ItemStack(GameAssets.ItemReg.Id("steel_rod"), 64);
            am.UiSet(ae, "do_most", 1); am.UiSet(ae, "do_most", 1); void Go(int n) { for (int k = 0; k < n; k++) { var ep = new EnergyPlan(); am.Plan(ae, .1, ref ep); am.Settle(ae, .1, 0, 0); } } Go(30); int first = ae.Inv("output").Where(x => x != null).Sum(x => x.Count); string says = am.Describe(ae); ae.Inv("output")[0] = null; Go(30); int then = ae.Inv("output").Where(x => x != null).Sum(x => x.Count);
            double big = CubePlanet.Electric.Key(BEH[Id("large_electrolyzer")], Id("large_electrolyzer"), "scale", "by", 1), small = CubePlanet.Electric.Key(BEH[Id("electrolyzer")], Id("electrolyzer"), "scale", "by", 1);
            Check(ae.Num("most") == 4 && first == 4 && then == 4 && says.Contains("HAS MADE 4") && big == 20 && small == 1, $"an assembler set to stop at 4 makes {first}, after they are taken out {then} more (\"{says}\"); a large electrolyzer is {big:0} ordinary ones");
        }
        // a plate placed while looking down lies on the floor of its cell; looking north it stands against the north side
        Clear(); int pid = Id("steel_plate"); var (_, ay, az) = At(0, 8, 0).Axes();
        BlockActions.Place(At(0, 8, 0), pid, -ay, out _); var down = Variant(pid, At(0, 8, 0).State).Collision[0];
        BlockActions.Place(At(1, 8, 0), pid, -az, out _); var north = Variant(pid, At(1, 8, 0).State).Collision[0];
        Check(Math.Abs(down.Y1 - .125) < 1e-6 && down.X1 - down.X0 > .99 && Math.Abs(north.Z1 - .125) < 1e-6 && north.Y1 - north.Y0 > .99, $"a steel plate lies against the surface you look at (looking down: y {down.Y0}..{down.Y1}; looking north: z {north.Z0}..{north.Z1})");
        Clear();
        var oreN = new Dictionary<int, int> { [TinOre] = 0, [LeadOre] = 0, [ZincOre] = 0, [NickelOre] = 0, [IlmeniteOre] = 0, [Bauxite] = 0 };
        var under = new List<Chunk>();
        for (int dy = -8; dy <= 0; dy++) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                {
                    long k = ck(bi, f, (PX >> 5) + dx, (PY >> 5) + dy, (PZ >> 5) + dz); if (chunks.ContainsKey(k)) continue;
                    var c = new Chunk { key = k, band = bi, face = f, cx = (PX >> 5) + dx, cy = (PY >> 5) + dy, cz = (PZ >> 5) + dz }; AddChunk(c); under.Add(c); ChunkGenerator.Ensure(c);
                    if (c.d != null) foreach (var id in c.d) if (oreN.ContainsKey(id)) oreN[id]++;
                }
        foreach (var c in under) FreeChunk(c);
        Check(oreN.Values.All(n => n > 0), $"the new ores are in the ground ({string.Join(", ", oreN.Select(kv => $"{DEFS[kv.Key].IdName} {kv.Value}"))} blocks in {under.Count} chunks)");
        foreach (var c in chunksMade) FreeChunk(c);
    }
}
