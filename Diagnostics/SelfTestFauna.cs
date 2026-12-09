namespace CubePlanet;

public static partial class SelfTest
{
    // animal needs (grazing turns grass to dirt, it grows back; drinking takes real water units; starving), hunting, fish, natural spawning
    // by biome
    static void FaunaTest()
    {
        Entities.Reseed(); // (the animals' wandering: the same whichever tests ran before)
        var reg = GameAssets.EntityReg;
        var animals = reg.All.Where(d => d.Behavior == "animal").ToList();
        Check(animals.Count >= 30 && animals.All(d => d.Spawn != null && d.Spawn.Biomes.Length > 0) && animals.Count(d => d.Needs != null) >= 30,
              $"{animals.Count} animals, every one spawns in some biome; {animals.Count(d => d.Needs != null)} have food and water needs");
        var biomesWithAnimals = TerrainGen.BNM.Where(b => animals.Any(d => d.Spawn.Biomes.Contains(b))).ToList();
        Check(biomesWithAnimals.Count >= 26, $"{biomesWithAnimals.Count} of {TerrainGen.BNM.Length} biomes have animals (none: {string.Join(", ", TerrainGen.BNM.Except(biomesWithAnimals))})");

        var (_, _, g0) = SpotInFront(24); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX - 40, y0 = PY + 40, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Room() { for (int y = -2; y <= 6; y++) for (int z = -12; z <= 12; z++) for (int x = -12; x <= 12; x++) { BlockStates.entities.Remove(At(x, y, z).Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, y <= -1 || ((Math.Abs(x) == 12 || Math.Abs(z) == 12) && y <= 4) ? Stone : 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); }
        Room();
        V3 floor0 = At(0, 0, 0).Center - At(0, 0, 0).Center.Nrm() * .5;
        void Run(double secs) { for (double t = 0; t < secs; t += .05) Entities.Tick(.05); }
        bool keepOn = P.on; P.on = false; double keepDay = Settings.SET.day; Entities.Clear();
        int grass = GameAssets.BlockReg.Id("grass"), dirt = GameAssets.BlockReg.Id("dirt");

        // ---- a hungry deer finds grass 8 blocks away, grazes it to dirt and gets fed
        for (int z = -2; z <= 2; z++) for (int x = 6; x <= 9; x++) SetCell(bi, f, x0 + x, y0 - 1, z0 + z, grass);
        var deer = Entities.Spawn("deer", At(-2, 0, 0).Center - At(-2, 0, 0).Center.Nrm() * .5); var dn = deer.Def.Needs;
        deer.SetNum("food", dn.FoodCap * .1); deer.SetNum("water", dn.WaterCap);
        double food0 = deer.Num("food"); Run(30);
        int grazed = 0; for (int z = -2; z <= 2; z++) for (int x = 6; x <= 9; x++) if (At(x, -1, z).Id == dirt) grazed++;
        Check(grazed >= 2 && deer.Num("food") > food0 + .5, $"a hungry deer walks to grass and grazes it: {grazed} grass -> dirt, food {food0:0.00} -> {deer.Num("food"):0.00} kg of {dn.FoodCap:0.00}");
        Entities.Clear();
        // ---- grass grows back by spreading (random block ticks): into the grazed dirt and into dirt the player placed beside it, not under a
        // block; a block built on grass kills it; tall grass and flowers sprout on it up to a meadow's density
        foreach (var x in new[] { 10, 11 }) SetCell(bi, f, x0 + x, y0 - 1, z0, dirt);     // placed dirt next to the patch
        SetCell(bi, f, x0 + 8, y0 - 1, z0 + 2, grass); At(8, 0, 2).Set(Stone); bool wasGrass = At(8, -1, 2).Id == grass; // a block on the grass (grass there: the deer may have grazed it)
        SetCell(bi, f, x0 + 5, y0 - 1, z0 - 4, dirt); At(5, 0, -4).Set(Stone);             // dirt under a block, next to nothing green
        var rr = new Random(9);
        void Grow(int n, int xa, int xb, int za, int zb, int ya, int yb)
        {
            for (int i = 0; i < n; i++)
            {
                var p = At(rr.Next(xa, xb + 1), rr.Next(ya, yb + 1), rr.Next(za, zb + 1)); int id = p.Id;
                if (BlockGrowth.Rules[id] is { } rule) BlockGrowth.TickCell(p, id, rule);
            }
        }
        Grow(60000, 4, 12, -4, 4, -1, -1);
        int green = 0, plants = 0; for (int z = -2; z <= 2; z++) for (int x = 6; x <= 9; x++) { if (At(x, -1, z).Id == grass) green++; int a = At(x, 0, z).Id; if (a != 0 && SPC[a] != 0) plants++; }
        Check(green == 19 && At(8, -1, 2).Id == dirt && wasGrass && At(10, -1, 0).Id == grass && At(11, -1, 0).Id == grass && At(5, -1, -4).Id == dirt,
              $"grass spreads back over the grazed dirt ({green} of 19 open cells) and over placed dirt, dies under a block and does not spread under one");
        Check(plants >= 2, $"tall grass and flowers sprout on the regrown grass ({plants} plants on 19 grass)");
        At(8, 0, 2).Set(0); At(5, 0, -4).Set(0);
        // ---- leaves grow back on a tree: the leaves an animal browsed come back around the logs, up to the tree's fullness
        int log = GameAssets.BlockReg.Id("oak_log"), leaf = GameAssets.BlockReg.Id("oak_leaves");
        for (int y = 0; y <= 4; y++) At(-6, y, -6).Set(log);
        for (int y = 3; y <= 5; y++) for (int z = -8; z <= -4; z++) for (int x = -8; x <= -4; x++) if (At(x, y, z).Id == 0) At(x, y, z).Set(leaf);
        int Leaves() { int n = 0; for (int y = 0; y <= 7; y++) for (int z = -9; z <= -3; z++) for (int x = -9; x <= -3; x++) if (At(x, y, z).Id == leaf) n++; return n; }
        int full = Leaves(); int bare = 0;
        for (int y = 3; y <= 5; y++) for (int z = -8; z <= -4; z++) for (int x = -8; x <= -4; x++) if (At(x, y, z).Id == leaf && (x + z + y) % 2 == 0) { At(x, y, z).Set(0); bare++; }
        int browsed = Leaves(); Grow(30000, -6, -6, -6, -6, 0, 4);
        int regrown = Leaves(); bool ground = At(-7, 0, -6).Id == 0 && At(-5, 0, -7).Id == 0;
        Check(regrown > browsed + bare / 2 && regrown <= full && ground, $"leaves grow back around the logs ({full} -> {browsed} browsed -> {regrown}), not beside the bare trunk below");
        for (int y = 0; y <= 7; y++) for (int z = -9; z <= -3; z++) for (int x = -9; x <= -3; x++) At(x, y, z).Set(0);
        // a bare 11 x 11 field of grass fills with plants up to about a meadow's density (grass: 7 of 25), not over it
        for (int z = -11; z <= -1; z++) for (int x = -11; x <= -1; x++) SetCell(bi, f, x0 + x, y0 - 1, z0 + z, grass);
        Grow(150000, -11, -1, -11, -1, -1, -1);
        int field = 0; for (int z = -11; z <= -1; z++) for (int x = -11; x <= -1; x++) { int a = At(x, 0, z).Id; if (a != 0 && SPC[a] != 0) { field++; At(x, 0, z).Set(0); } }
        Check(field > 121 * .15 && field < 121 * .42, $"a bare field of grass grows plants up to about a meadow's density ({field} of 121 = {field * 100 / 121}%, rule 28%)");
        // ---- seagrass sprouts on a sand floor under water; the water it takes stays in the water cycle
        int sand = GameAssets.BlockReg.Id("sand");
        for (int z = -9; z <= -5; z++) for (int x = 5; x <= 9; x++) { SetCell(bi, f, x0 + x, y0 - 2, z0 + z, sand); SetCell(bi, f, x0 + x, y0 - 1, z0 + z, Water, 8); SetCell(bi, f, x0 + x, y0, z0 + z, Water, 8); }
        BlockGrowth.Reseed(4242); double res1 = WaterSim.Reservoir; Grow(40000, 5, 9, -9, -5, -2, -2);
        int sea = 0; for (int z = -9; z <= -5; z++) for (int x = 5; x <= 9; x++) if (UWP[At(x, -1, z).Id]) sea++;
        Check(sea >= 1 && sea <= 8 && Math.Abs(WaterSim.Reservoir - res1 - 8 * sea) < 1e-9, $"seagrass sprouts under water ({sea} on 25 sand), its cells' water goes to the reservoir (+{WaterSim.Reservoir - res1:0})");
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); Room();

        // ---- drinking: a thirsty deer drinks from a pond; what it drank is owed and taken a whole unit (125 L) at a time into the water cycle
        for (int z = -1; z <= 1; z++) for (int x = 4; x <= 6; x++) { SetCell(bi, f, x0 + x, y0 - 1, z0 + z, Water, 8); SetCell(bi, f, x0 + x, y0 - 2, z0 + z, Water, 8); }
        int Units() { int n = 0; for (int z = -1; z <= 1; z++) for (int x = 4; x <= 6; x++) for (int y = -2; y <= -1; y++) { var c = Wcell(bi, f, x0 + x, y0 + y, z0 + z); if (c.id == Water) n += Wl(c); } return n; }
        deer = Entities.Spawn("deer", floor0 - At(0, 0, 0).Center.Nrm() * 0); deer.SetNum("food", dn.FoodCap); deer.SetNum("water", dn.WaterCap * .1); deer.SetNum("owed", .995);
        int u0 = Units(); double res0 = WaterSim.Reservoir; Run(20);
        Check(deer.Num("water") > dn.WaterCap * .9 && Units() == u0 - 1 && Math.Abs(WaterSim.Reservoir - res0 - 1) < 1e-9 && deer.Num("owed") < 1 && deer.Num("wmem") > 0,
              $"a thirsty deer drinks from a pond: water {deer.Num("water") / dn.WaterCap * 100:0}%, 1 unit taken ({u0} -> {Units()}), reservoir +{WaterSim.Reservoir - res0:0}, {deer.Num("owed"):0.000} units still owed, the pond remembered");
        Check(dn.WaterUnitsDay < .05 && dn.FoodKgDay > 2 && dn.FoodKgDay < 2.5, $"a 70 kg deer needs {dn.FoodKgDay:0.00} kg of food and {dn.WaterUnitsDay:0.0000} units ({dn.WaterUnitsDay * 125:0.0} L) of water a game day");
        Entities.Clear(); Room();

        // ---- starving: no food anywhere, it loses its health over one game day and dies (dropping its drops)
        Settings.SET.day = 12; // a 12 s game day
        deer = Entities.Spawn("deer", floor0); deer.SetNum("food", 0); deer.SetNum("water", dn.WaterCap);
        void Days(double n) { for (double t = 0; t < n * 12; t += .05) { deer.SetNum("water", dn.WaterCap); Entities.Tick(.05); } } // water kept full: hunger only
        Days(1); double hp = deer.Num("health");
        Check(hp < 8.2 && hp > 7.8, $"a starving deer loses a fifth of its health a game day ({hp:0.0} of 10 after a day)");
        Days(3.8); bool alive = !deer.Removed; Days(.4);
        Check(alive && deer.Removed && Entities.All.Any(e => e.Item?.Item == GameAssets.ItemReg.Id("raw_meat")), "after 5 game days without food it dies and leaves its meat");
        Entities.Clear();
        deer = Entities.Spawn("deer", floor0); deer.SetNum("food", dn.FoodCap); deer.SetNum("water", 0);
        for (double t = 0; t < 1.9 * 12; t += .05) { deer.SetNum("food", dn.FoodCap); Entities.Tick(.05); } bool alive2 = !deer.Removed;
        for (double t = 0; t < .2 * 12; t += .05) { deer.SetNum("food", dn.FoodCap); Entities.Tick(.05); }
        Check(alive2 && deer.Removed, "without water (none in reach) it dies in 2 game days");
        Settings.SET.day = keepDay; Entities.Clear();

        // ---- hunting: a hungry wolf catches a sheep, kills it and eats its meat
        var wolf = Entities.Spawn("wolf", At(-8, 0, -8).Center - At(-8, 0, -8).Center.Nrm() * .5); var wn = wolf.Def.Needs;
        wolf.SetNum("food", wn.FoodCap * .05); wolf.SetNum("water", wn.WaterCap);
        var sheep = Entities.Spawn("sheep", At(6, 0, 6).Center - At(6, 0, 6).Center.Nrm() * .5);
        double wf0 = wolf.Num("food"); bool fled = false;
        for (int i = 0; i < 1200 && !(sheep.Removed && !Entities.All.Any(e => !e.Removed && e.Item?.Item == GameAssets.ItemReg.Id("raw_meat"))); i++) { Entities.Tick(.05); fled |= sheep.Num("flee") > 0; }
        Check(sheep.Removed && wolf.Num("food") > wf0 + .4 && fled, $"a hungry wolf hunts a sheep (which runs), kills it and eats its meat (food {wf0:0.00} -> {wolf.Num("food"):0.00} kg)");
        Entities.Clear(); Room();

        // ---- fish stay in the water; a fish on land suffocates
        for (int y = -2; y <= 1; y++) for (int z = -3; z <= 3; z++) for (int x = -3; x <= 3; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Water, 8);
        var fish = Entities.Spawn("fish", At(0, -1, 0).Center); bool alwaysWet = true;
        for (int i = 0; i < 200; i++) { Entities.Tick(.05); if (i > 5) alwaysWet &= fish.InLiquid; }
        var landed = Entities.Spawn("fish", At(8, 0, 8).Center - At(8, 0, 8).Center.Nrm() * .5); Run(10);
        Check(alwaysWet && !fish.Removed && landed.Num("health") < 1.5, $"a fish swims around without leaving the water; one on land suffocates (health {landed.Num("health"):0.0})");
        Entities.Clear();
        for (int y = -2; y <= 6; y++) for (int z = -12; z <= 12; z++) for (int x = -12; x <= 12; x++) { BlockStates.entities.Remove(At(x, y, z).Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); }
        WaterSim.WAct.Clear(); WaterSim.wactQ.Clear();
        foreach (var c in made) FreeChunk(c);

        // ---- natural spawning: in a desert only desert animals, on snowy land only cold animals, in the sea fish under water
        SpawnIn("Desert", 2, 30, true); SpawnIn("Snowy Plains", 2, 30, true); SpawnIn("Ocean", -12, -5, false);
        P.on = keepOn; Entities.Clear();
    }

    /// <summary>Finds a column of the biome (height between hmin and hmax) and spawns there many times: only animals listing the biome appear.</summary>
    static void SpawnIn(string biome, double hmin, double hmax, bool land)
    {
        // a column of the biome far from the earlier tests whose real surface is land (or sea): lakes in a desert, a tree on the shore don't count
        int bix = Array.IndexOf(TerrainGen.BNM, biome); V3 dir = default; double h = 0; bool found = false; int N = 6000; double ga = Math.PI * (3 - Math.Sqrt(5));
        V3 home = M.Nrm(new V3(C.x, C.y, C.z)); var made = new List<Chunk>(); int tries = 0;
        for (int i = 0; i < N && !found && tries < 8; i++)
        {
            double y = 1 - 2 * (i + .5) / N, rr = Math.Sqrt(1 - y * y), th = ga * i; V3 d = new(Math.Cos(th) * rr, y, Math.Sin(th) * rr);
            if (M.Dot(d, home) > Math.Cos(300 / R)) continue;
            TerrainGen.Terrain(d.X, d.Y, d.Z, 0);
            if (TerrainGen.gB != bix || TerrainGen.gH <= hmin || TerrainGen.gH >= hmax) continue;
            tries++; double hh = TerrainGen.gH; V3 s0 = d * (R + hh); BlockPos.TryAt(s0.X, s0.Y, s0.Z, out var sp0);
            for (int dy = -3; dy <= 2; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        long k = ck(sp0.B, sp0.F, (sp0.X >> 5) + dx, (sp0.Y >> 5) + dy, (sp0.Z >> 5) + dz);
                        if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = sp0.B, face = sp0.F, cx = (sp0.X >> 5) + dx, cy = (sp0.Y >> 5) + dy, cz = (sp0.Z >> 5) + dz }; AddChunk(c); made.Add(c); }
                        ChunkGenerator.Ensure(c); c.built = true;
                    }
            if (NaturalSpawn.Surface(d, R + hh, out _, out string on) && (on == "ground") == land) { dir = d; h = hh; found = true; }
        }
        if (!found) { Check(false, $"a {biome} column on the planet"); foreach (var c in made) FreeChunk(c); return; }
        V3 s = dir * (R + h);
        var rng = new Random(5); var kinds = new HashSet<string>(); int count = 0; bool allFit = true, wetOk = true;
        for (int i = 0; i < 40; i++)
        {
            Entities.Clear(); // no caps from the last try
            foreach (var e in NaturalSpawn.SpawnAt(dir, R + h, rng, biome))
            {
                count++; kinds.Add(e.Def.IdName); allFit &= e.Def.Spawn.Biomes.Contains(biome);
                if (e.Def.Spawn.On == "underwater") wetOk &= Wet(GetAt(e.Center.X, e.Center.Y, e.Center.Z));
            }
        }
        Entities.Clear();
        Check(count > 0 && allFit && wetOk && (land || kinds.Any(k => reg(k).Aquatic || reg(k).Spawn.On != "ground")), $"natural spawning in {biome} (height {h:0}): {count} animals of {string.Join(", ", kinds.OrderBy(k => k))}, all listed for {biome}{(wetOk ? "" : "; one is not in water")}");
        // caps: 24 animals around already -> nothing more
        Entities.Clear();
        for (int i = 0; i < NaturalSpawn.MaxNear; i++) Entities.Spawn("rabbit", s);
        Check(NaturalSpawn.TrySpawnNear(s, rng).Count == 0, $"no natural spawning with {NaturalSpawn.MaxNear} animals already near");
        Entities.Clear();
        foreach (var c in made) FreeChunk(c);
        static EntityDefinition reg(string n) => GameAssets.EntityReg.Get(n);
    }
}
