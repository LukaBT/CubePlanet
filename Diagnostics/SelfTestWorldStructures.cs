namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>What the world is made with out of Assets/structures (WorldStructures, Features, Structures): every kind named in the rules found in the real world, block for block as in its file, turned and on its ground; villages with paths to their doors; woods out of
    /// all their files; nothing under water that comes out of it; what a player changes on them stays; a file of one's own put into a folder grows; a mistake in the rules is said plainly.</summary>
    static void WorldStructuresTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); BlockPos Up(BlockPos p, int k) => new(false, p.B, p.F, p.X, p.Y + k, p.Z); string assets = AssetPaths.Directory, temp = Path.Combine(Path.GetTempPath(), "cubeplanet_worldstructures_" + Environment.ProcessId); bool on = P.on;
        try
        {
            LeaveLand(); P.on = false; var root = AssetPaths.Get(AssetPaths.Structures); var used = WorldStructures.Kinds.Select(k => k.Name).ToHashSet(); var folders = Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Where(d => Directory.GetFiles(d).Length > 0).Select(d => Path.GetRelativePath(root, d).Replace('\\', '/')).ToList();
            var idle = folders.Where(f => !used.Contains(f) && !Blueprint.Offered.Contains(f)).ToList(); int files = WorldStructures.Kinds.Sum(k => k.Shapes.Length); Check(idle.Count == 0 && used.Count >= 30 && files >= 250 && WorldStructures.Kinds.All(k => k.Shapes.All(s => s.Length == 4 && s.All(t => t.L.Length == s[0].L.Length))), $"{files} files of {used.Count} kinds are what the world is made with{(idle.Count > 0 ? "; in no rule: " + string.Join(", ", idle) : "")}");

            // ---- one of every building, looked for where its biome is
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); var want = WorldStructures.PlacesIn.Where(l => l != null).SelectMany(l => l).Select(q => (q.place.From ?? q.place.Village.Middle).Name).ToHashSet(); int all = want.Count; var found = new List<(Feat f, int band, int face, V3 at, string biome, double away)>();
            for (int i = 0; i < 60000 && want.Count > 0; i++)
            {
                double y = 1 - 2 * (i * .7548776662 % 1), q = Math.Sqrt(1 - y * y), a = i * 3.5804122; V3 d = new(Math.Cos(a) * q, y, Math.Sin(a) * q); Terrain(d.X, d.Y, d.Z, 0); if (WorldStructures.PlacesIn[gB] is not { } here || !here.Any(p => want.Contains((p.place.From ?? p.place.Village.Middle).Name) && gH >= p.place.Lo && gH <= p.place.Hi)) continue;
                foreach (var one in WorldPlaces.Round(d, 3)) if (want.Remove(one.f.what)) found.Add(one);
            }
            Check(want.Count == 0, $"all {all} kinds of buildings are found on Earth{(want.Count > 0 ? "; not: " + string.Join(", ", want) : "")}: {string.Join(", ", found.Select(f => $"{f.f.what} ({f.biome})"))}");
            void Make(int band, int face, int x0, int x1, int y0, int y1, int z0, int z1) { var l = new List<Chunk>(); for (int cx = x0 >> 5; cx <= x1 >> 5; cx++) for (int cy = y0 >> 5; cy <= y1 >> 5; cy++) for (int cz = z0 >> 5; cz <= z1 >> 5; cz++) { long k = ck(band, face, cx, cy, cz); if (World.chunks.ContainsKey(k)) continue; var c = new Chunk { key = k, band = band, face = face, cx = cx, cy = cy, cz = cz }; AddChunk(c); landMade.Add(c); l.Add(c); } Parallel.ForEach(l, c => ChunkGenerator.Ensure(c)); foreach (var c in l) c.built = true; }
            var wrong = new List<string>(); int cells = 0, doors = 0, air = 0;
            foreach (var (f, band, face, _, _, _) in found)
            {
                Make(band, face, f.a - 2, f.b + 2, f.g - 2, f.h + 1, f.c - 2, f.e + 2); var last = new Dictionary<(int x, int y, int z), int>(); for (int i = 0; i < f.L.Length; i += 4) last[(f.x + f.L[i], f.y + f.L[i + 2], f.z + f.L[i + 1])] = f.L[i + 3]; bool sea = f.what is "ruins/shipwreck" or "ruins/sunken";
                foreach (var (c, v) in last)
                {
                    var p = new BlockPos(false, band, face, c.x, c.y, c.z); int id = p.Id; cells++; if (v == 0) { if (id != 0 && SPC[id] == 0 && ATT[id] == 0 && !SnowCover.Is(id)) wrong.Add($"{f.what}: {DEFS[id].IdName} where air should be"); continue; }
                    if (id != (v & 0xFFFF) || p.State != v >>> 16) wrong.Add($"{f.what}: {DEFS[id]?.IdName} {p.State} for {DEFS[v & 0xFFFF].IdName} {v >>> 16}"); if (id == Id("oak_door")) doors++;
                }
                foreach (var g in last.Where(q => q.Value != 0).GroupBy(q => (q.Key.x, q.Key.z))) { var low = new BlockPos(false, band, face, g.Key.x, g.Min(q => q.Key.y) - 1, g.Key.z); int lowest = last.Where(q => q.Value != 0).Min(q => q.Key.y); if (g.Min(q => q.Key.y) <= lowest + 1 && !sea && (low.Id == 0 || LIQ[low.Id])) air++; }
            }
            Check(wrong.Count == 0 && cells > 5000 && doors >= 4, $"{cells:N0} cells of them are as in their files, {doors} halves of doors among them{(wrong.Count > 0 ? $"; {wrong.Count} wrong: " + string.Join(", ", wrong.Distinct().Take(6)) : "")}"); Check(air < 12, $"they stand on the ground (columns with a cave under them: {air})");

            // ---- villages: a path to every door, no tree in them
            var v0 = found.First(f => f.f.what == "villages/well"); var towns = WorldPlaces.Round(v0.at, 8).Where(q => q.f.what == "villages/well").Take(8).ToList(); int buildings = 0, reached = 0, trees = 0; foreach (var (f, band, face, _, _, _) in towns)
            {
                var last = new Dictionary<(int x, int y, int z), int>(); for (int i = 0; i < f.L.Length; i += 4) last[(f.L[i], f.L[i + 2], f.L[i + 1])] = f.L[i + 3]; var ways = f.on.Select(k => (x: k.x - f.x, z: k.z - f.z)).ToHashSet();
                var go = new Queue<(int x, int z)>(); go.Enqueue((0, 0)); var seen = new HashSet<(int, int)> { (0, 0) }; while (go.Count > 0) { var (x, z) = go.Dequeue(); foreach (var (a, c) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (ways.Contains((x + a, z + c)) && seen.Add((x + a, z + c))) go.Enqueue((x + a, z + c)); }
                foreach (var d in last.Where(q => (q.Value & 0xFFFF) == Id("oak_door") && !last.TryGetValue((q.Key.x, q.Key.y - 1, q.Key.z), out int u) | (u & 0xFFFF) != Id("oak_door"))) { buildings++; if (seen.Contains((d.Key.x, d.Key.z))) reached++; } trees += Features.FeatsR(bands[band], face, f.a, f.c, f.b, f.e, 0, bands[band].rows).Count(t => !t.st && f.on.Contains((t.x, t.z)));
            }
            Check(towns.Count >= 3 && buildings >= 6 && reached == buildings && trees == 0, $"{towns.Count} villages: a way from the well to each of {buildings} doors ({reached}), {trees} trees in their buildings and paths");

            // ---- a wood: out of all its files, as thick as its rule says; a sea: nothing higher than its water
            (int n, int places, HashSet<int[]> shapes, int over) Wood(string biome, double lo, double hi)
            {
                int b = Array.IndexOf(TerrainGen.BNM, biome), n = 0, places = 0, over = 0; var shapes = new HashSet<int[]>(); for (int i = 0; i < 200000 && places < 3000; i++)
                {
                    double y = 1 - 2 * (i * .7548776662 % 1), q = Math.Sqrt(1 - y * y), a = i * 3.5804122; V3 d = new(Math.Cos(a) * q, y, Math.Sin(a) * q); Terrain(d.X, d.Y, d.Z, 0); if (gB != b || gH < lo || gH > hi) continue; V3 p = d * (R + 1); int bi = P2b(p.X, p.Y, p.Z), f = PF, qx = PX >> 2, qz = PZ >> 2; var B = bands[bi];
                    for (int s = -8; s < 8; s++) for (int t = -8; t < 8; t++) { int px = (qx + s) * 4 + 2, pz = (qz + t) * 4 + 2; if (px < 16 || pz < 16 || px >= B.cols - 16 || pz >= B.cols - 16) continue; ColT(B, f, px, pz); if (gB != b || gH < lo || gH > hi || gI != 0 || !double.IsNaN(Lakes.gLS)) continue; places++; if (Features.PlantAt(B, f, qx + s, qz + t) is { } F) { n++; shapes.Add(F.L); if (F.uw && B.inner + F.h + 1 > R) over++; } }
                }
                return (n, places, shapes, over);
            }
            var wood = Wood("Forest", 5, 200); int kinds = WorldStructures.Kinds.Where(k => k.Name is "trees/oak" or "trees/birch").Sum(k => k.Shapes.Length); Check(wood.places >= 3000 && Math.Abs(wood.n / (double)wood.places - .8) < .06 && wood.shapes.Count == kinds * 4, $"a wood: {wood.n} trees on {wood.places} places (0.8 of them by its rule), {wood.shapes.Count} looks (all {kinds} files, four ways round)");
            foreach (string s in new[] { "Coral Reef", "Kelp Forest" }) { var reef = Wood(s, -30, -3); Check(reef.n > 300 && reef.over == 0 && reef.shapes.Count > 20, $"{s}: {reef.n} plants on {reef.places} places, {reef.shapes.Count} looks, {reef.over} come out of the water"); }

            // ---- a village's door opened, another broken: so it stays when the land is made again
            var town = towns.First(t => t.f.L.Where((_, i) => i % 4 == 3).Count(v => (v & 0xFFFF) == Id("oak_door")) >= 4).f; var (tb, tf) = (towns.First(t => t.f == town).band, towns.First(t => t.f == town).face); Make(tb, tf, town.a, town.b, town.g, town.h, town.c, town.e); var mine = new List<BlockPos>(); for (int i = 0; i < town.L.Length; i += 4) { var p = new BlockPos(false, tb, tf, town.x + town.L[i], town.y + town.L[i + 2], town.z + town.L[i + 1]); if (p.Id == Id("oak_door") && Up(p, -1).Id != Id("oak_door") && !mine.Any(q => q.Key == p.Key)) mine.Add(p); }
            var state = DEFS[Id("oak_door")].State.Find("open"); bool Open(BlockPos p) => state.Index((uint)p.State) == 1; var (d0, d1) = (mine[0], mine[1]); int was = d0.State, other = d1.State; BEH[d0.Id].OnUse(d0, d0.Id, d0.State); bool opened = Open(d0) && d0.State != was; BlockActions.Break(d1); void Again() { foreach (var c in landMade) { c.d = null; c.st = null; c.gst = 0; } Parallel.ForEach(landMade, c => ChunkGenerator.Ensure(c)); }
            Again(); bool stays = Open(d0) && Up(d0, 1).Id == d0.Id && Open(Up(d0, 1)) && d1.Id == 0 && d1.State == 0; BEH[d0.Id].OnUse(d0, d0.Id, d0.State); Again(); Check(opened && stays && d0.State == was, $"a village's door opened is open when the land is made again, closed it is closed ({was}, {d0.State}), one broken is gone");

            // ---- one's own: a file out of a scanner in a folder of the assets, and mistakes said plainly
            LeaveLand(); string own = Path.Combine(temp, AssetPaths.Structures, "trees", "mine"); Directory.CreateDirectory(own); var post = Blueprint.Made("My Tree", new[] { new Blueprint.Cell(40, 7, -9, Id("stone_bricks"), 0), new Blueprint.Cell(40, 8, -9, Id("stone_bricks"), 0), new Blueprint.Cell(40, 9, -9, Id("sea_lantern"), 0), new Blueprint.Cell(41, 9, -9, Id("oak_stairs"), 0) }); post.Put(Path.Combine(own, "my tree.structure")); AssetPaths.Directory = temp;
            string Rules(string s) { File.WriteAllText(Path.Combine(temp, AssetPaths.StructureDefinitions), s); try { WorldStructures.Load(); return null; } catch (InvalidDataException e) { return e.Message; } } string none = Rules("// one's own\n{ \"soil\": [\"grass\"], \"plants\": [ { \"in\": [\"Plains\", \"Forest\", \"Birch Forest\"], \"cover\": 0.9, \"kinds\": { \"trees/mine\": 1 } } ] }"); ClearFeatCaches(); var grown = Wood("Plains", 5, 200);
            Check(none == null && grown.n > grown.places * .8 && grown.shapes.Count == 4 && grown.shapes.All(s => s.Length == 16 && s[0] == 0 && s[1] == 0 && s[2] == 0), $"a file of one's own in a folder grows: {grown.n} on {grown.places} places, on its own foot, four ways round"); var said = new[] { Rules("{ \"plants\": [ { \"in\": [\"Moor\"], \"cover\": 1, \"kinds\": { \"trees/mine\": 1 } } ] }"), Rules("{ \"plants\": [ { \"in\": [\"Plains\"], \"cover\": 1, \"kinds\": { \"trees/none\": 1 } } ] }"), Rules("{ \"soil\": [\"gras\"], \"plants\": [] }") };
            File.WriteAllText(Path.Combine(own, "broken.structure"), "x"); said = said.Append(Rules("{ \"plants\": [ { \"in\": [\"Plains\"], \"cover\": 1, \"kinds\": { \"trees/mine\": 1 } } ] }")).ToArray(); Check(said.All(s => s != null) && said[0].Contains("Moor") && said[1].Contains("trees/none") && said[2].Contains("gras") && said[3].Contains("broken.structure"), $"mistakes are named: {string.Join("; ", said.Select(s => s ?? "(nothing said)"))}");
        }
        finally { AssetPaths.Directory = assets; WorldStructures.Load(); if (Directory.Exists(temp)) Directory.Delete(temp, true); P.on = on; HomeAgain(); }
    }

    /// <summary>One's own structures are a world's: written into its folder, listed in it alone, kept when it is saved; a world that isn't saved has nowhere for them; the game's own are there in all.</summary>
    static void StructureFolderTest() => WithStructures(() =>
    {
        string temp = structDir + "_worlds", a = Path.Combine(temp, "A"), c = Path.Combine(temp, "B"), home = WorldSave.Home, body = WorldSave.HomeBody; try
        {
            Blueprint.Own = null; Blueprint.ReadyRoot = AssetPaths.Get(AssetPaths.Structures); Directory.CreateDirectory(a); Directory.CreateDirectory(c); int It(string n) => GameAssets.BlockReg.Id(n); Blueprint New(string n) => Blueprint.Made(n, new[] { new Blueprint.Cell(0, 0, 0, It("stone"), 0), new Blueprint.Cell(0, 1, 0, It("oak_planks"), 0) });
            WorldSave.Home = a; int ready = Blueprint.All.Count; New("Mine").Save(); bool file = File.Exists(Path.Combine(a, "structures", "Mine.structure")), here = Blueprint.Find("Mine") is { Ready: false } && Blueprint.All.Count == ready + 1; WorldSave.Home = c; bool notThere = Blueprint.Find("Mine") == null && Blueprint.All.Count == ready; New("Mine").Save(); WorldSave.Home = a; Blueprint.Find("Mine").Delete(); bool gone = Blueprint.Find("Mine") == null; WorldSave.Home = c; bool other = Blueprint.Find("Mine") != null && Blueprint.Whole("Mine").Cells.Length == 2;
            Check(ready == 16 && file && here && notThere && gone && other, $"a structure is written into its world's folder and is in that world alone; the game's own {ready} are in every one");
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); WorldSave.SaveTo(c, "B"); WorldSave.SaveTo(c, "B"); Blueprint.Forget(); Check(Blueprint.Whole("Mine") != null && File.Exists(Path.Combine(c, "world.json")), "it is still there when the world has been saved over itself");
            WorldSave.Home = null; string why = null; try { New("Lost").Save(); } catch (IOException e) { why = e.Message; } Check(Blueprint.All.Count == ready && why != null, $"a world that isn't saved has nowhere for them: {why}");
        }
        finally { WorldSave.Home = home; WorldSave.HomeBody = body; if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    });
}
