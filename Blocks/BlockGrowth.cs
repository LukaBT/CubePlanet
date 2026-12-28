using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// Plants grow back by world rules, not by remembering what was eaten: random block ticks (like Minecraft's) in the loaded land around the
/// player pick random cells, and blocks with a "growth" rule (properties.definition.growth) act on them. The same rules apply to blocks
/// the player placed and to generated ones.
/// <code>
/// "growth": {
///   "spreads_into": ["base:dirt"],  a random cell among the 26 around it turns into this block if it is one of these and its top is open
///                                    (grass spreads over bare dirt: grazed patches and dirt you placed grow over from the edges)
///   "dies_into": "base:dirt",        under an opaque block (not a log) it turns into this
///   "sprouts": [{"block": "base:tall_grass", "weight": 10}, ...], "sprout_chance": 0.1, "sprout_max": 7, "sprout_in": "air" | "water"
///                                    a plant appears on top (or in the water above) while fewer than sprout_max of every 25 places in the 5 x 5
///                                    around it hold a plant (places = cells above a block that sprouts; natural meadows are denser, so they do
///                                    not change; grazed land comes back to that density)
///   "leaves": "base:oak_leaves", "leaf_max": 45   (logs) leaves grow into air within 2 blocks that touches 3 leaf / log faces (1 a leaf):
///                                    holes in the crown fill, the crown does not grow outward; while fewer than leaf_max leaves are within 2 blocks
/// }
/// </code>
/// Only chunks something changed (edits, grazing, chunks loaded from the save) are ticked: generated land is already in balance, so it
/// never churns (no re-meshing, no saving, no water waking up) until a player or an animal changes it.
/// Speed: every such loaded chunk within <see cref="SimRadius"/> gets <see cref="TicksPerChunk"/> random cells a second, times the tick speed
/// setting: each cell is picked about every 2 minutes, so bare dirt touched by 3 grass blocks grows over in ~20 minutes (each grass tick
/// tries one of its 26 neighbours) and a grass block sprouts a plant in ~20 minutes (10 % of its ticks), about Minecraft's pace.
/// </summary>
public static class BlockGrowth
{
    public const double SimRadius = 64; public const int TicksPerChunk = 256;
    public sealed class Rule
    {
        public int[] SpreadsInto = Array.Empty<int>(); public int DiesInto = -1;
        public (int block, double weight)[] Sprouts = Array.Empty<(int, double)>(); public double SproutChance = .1; public int SproutMax = 7; public bool SproutInWater;
        public int Leaves; public int LeafMax = 45;
    }
    public static readonly Rule[] Rules = new Rule[65536];
    public static int RuleCount;

    /// <summary>Reads every block's growth rule (after the block tables are built); unknown block names throw.</summary>
    public static void Build(BlockRegistry reg, string file)
    {
        Array.Clear(Rules); RuleCount = 0;
        foreach (var b in reg.All)
        {
            if (Get(b.Json, "properties.definition.growth") is not { ValueKind: JsonValueKind.Object } g) continue;
            int Id(string n, string what) => n == "air" ? 0 : reg.Has(n) ? reg.Id(n) : throw new InvalidDataException($"{file}: block {b.FullName}: growth {what} '{n}' is not a block");
            var r = new Rule();
            if (Get(g, "spreads_into") is { ValueKind: JsonValueKind.Array } si) r.SpreadsInto = si.EnumerateArray().Select(x => Id(x.GetString() ?? "", "spreads_into")).ToArray();
            if (Str(g, "dies_into").Length > 0) r.DiesInto = Id(Str(g, "dies_into"), "dies_into");
            if (Get(g, "sprouts") is { ValueKind: JsonValueKind.Array } sp) r.Sprouts = sp.EnumerateArray().Select(x => (Id(Str(x, "block"), "sprout"), Num(x, "weight", 1))).ToArray();
            r.SproutChance = Num(g, "sprout_chance", .1); r.SproutMax = (int)Num(g, "sprout_max", 7); r.SproutInWater = Str(g, "sprout_in", "air") == "water";
            if (Str(g, "leaves").Length > 0) { r.Leaves = Id(Str(g, "leaves"), "leaves"); r.LeafMax = (int)Num(g, "leaf_max", 45); }
            if (r.Sprouts.Any(s => s.block == 0 || s.weight <= 0)) throw new InvalidDataException($"{file}: block {b.FullName}: a sprout needs a block and weight > 0");
            Rules[b.Id] = r; RuleCount++;
        }
    }

    static double acc; static Random rng = new(4242); static readonly List<Chunk> near = new();
    /// <summary>Changes made by random ticks so far (tests, HUD).</summary>
    public static long Changes;
    /// <summary>Changes by kind: 0 grass died, 1 spread, 2 sprouted, 3 leaf grew.</summary>
    public static readonly long[] ByKind = new long[4];

    /// <summary>Called every frame: random ticks for the loaded chunks near the camera, in quarter-second batches.</summary>
    public static void Tick(double dt)
    {
        if (RuleCount == 0 || !World.Started) return;
        acc += dt; if (acc < .25) return; double step = acc; acc = 0;
        int n = (int)Math.Round(TicksPerChunk * step * Math.Max(1, Settings.SET.tick));
        V3 cam = new(C.x, C.y, C.z);
        near.Clear();
        foreach (var ch in chunks.Values)
            if (ch.d != null && !ch.core && !ch.emp && (new V3(ch.mx, ch.my, ch.mz) - cam).Len <= SimRadius + 28) near.Add(ch);
        if (near.Count == 0) return;
        lock (EditLock) near.RemoveAll(ch => !(ecount.TryGetValue(ch.key, out int ec) && (ec > 0 || WorldSave.IsSaved(ch.key))));
        foreach (var ch in near) RandomTicks(ch, n);
    }

    /// <summary>n random cells of one chunk get a tick.</summary>
    /// <summary>Restarts the growth dice (self-tests: a check's result then does not depend on the checks run before it).</summary>
    internal static void Reseed(int seed) => rng = new Random(seed);
    public static void RandomTicks(Chunk ch, int n)
    {
        var d = ch.d; if (d == null) return;
        for (int k = 0; k < n; k++)
        {
            int i = rng.Next(32768), id = d[i]; if (SnowCover.Is(id)) SnowCover.Found(new BlockPos(false, ch.band, ch.face, ch.cx * 32 + (i & 31), ch.cy * 32 + (i >> 10), ch.cz * 32 + ((i >> 5) & 31))); if (Frost.Is[id]) Frost.Found(new BlockPos(false, ch.band, ch.face, ch.cx * 32 + (i & 31), ch.cy * 32 + (i >> 10), ch.cz * 32 + ((i >> 5) & 31))); var r = Rules[id]; if (r == null) continue;
            var p = new BlockPos(false, ch.band, ch.face, ch.cx * 32 + (i & 31), ch.cy * 32 + (i >> 10), ch.cz * 32 + ((i >> 5) & 31));
            TickCell(p, id, r);
        }
    }

    static bool Open(int id) => OPQ[id] == 0 && !LIQ[id];
    public static void TickCell(BlockPos p, int id, Rule r)
    {
        if (!p.TryOffset(0, 1, 0, out var up) || !up.Loaded) return;
        int above = up.Id; if ((r.SpreadsInto.Length > 0 || r.Sprouts.Length > 0 || r.Leaves != 0) && Plants.Why(up, true) != null) return; // (nothing alive grows without air or warmth)
        if (r.DiesInto >= 0 && OPQ[above] != 0 && !LOGID[above]) { p.Set(r.DiesInto); Changes++; ByKind[0]++; return; } // grass under a block
        if (r.SpreadsInto.Length > 0)
        {
            int dx = rng.Next(-1, 2), dy = rng.Next(-1, 2), dz = rng.Next(-1, 2);
            if ((dx | dy | dz) != 0 && p.TryOffset(dx, dy, dz, out var q) && q.Loaded && Array.IndexOf(r.SpreadsInto, q.Id) >= 0
                && q.TryOffset(0, 1, 0, out var qa) && qa.Loaded && Open(qa.Id)) { q.Set(id); Changes++; ByKind[1]++; }
        }
        if (r.Sprouts.Length > 0 && rng.NextDouble() < r.SproutChance)
        {
            bool room = r.SproutInWater ? above == Water && WaterSim.LevelOf(up.State) == 8 : above == 0;
            var (plants, spots) = PlantsAround(up);
            if (room && plants * 25 < r.SproutMax * spots)
            {
                double tot = r.Sprouts.Sum(s => s.weight), pick = rng.NextDouble() * tot; int plant = r.Sprouts[^1].block;
                foreach (var s in r.Sprouts) { pick -= s.weight; if (pick <= 0) { plant = s.block; break; } }
                if (r.SproutInWater) WaterSim.Reservoir += 8; // the plant takes the cell's water (kept in the water cycle)
                up.Set(plant); Changes++; ByKind[2]++;
            }
        }
        if (r.Leaves != 0) for (int t = 0; t < 3; t++) GrowLeaf(p, r);
    }
    /// <summary>Plants (special-shaped blocks, underwater plants) in the 5 x 5 cells around and including c, and how many of those cells
    /// could hold one (the block below them sprouts plants).</summary>
    static (int plants, int spots) PlantsAround(BlockPos c)
    {
        int n = 0, spots = 0;
        for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
                if (c.TryOffset(dx, 0, dz, out var q) && q.Loaded && q.TryOffset(0, -1, 0, out var below) && Rules[below.Id] is { Sprouts.Length: > 0 })
                {
                    spots++; int id = q.Id; if (id != 0 && (SPC[id] != 0 || UWP[id]) && !LIQ[id]) n++;
                }
        return (n, Math.Max(1, spots));
    }
    static readonly int[][] N6 = { new[] { 1, 0, 0 }, new[] { -1, 0, 0 }, new[] { 0, 1, 0 }, new[] { 0, -1, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, -1 } };
    static void GrowLeaf(BlockPos log, Rule r)
    {
        int dx = rng.Next(-2, 3), dy = rng.Next(-1, 3), dz = rng.Next(-2, 3);
        if (!log.TryOffset(dx, dy, dz, out var c) || !c.Loaded || c.Id != 0) return;
        int leaves = 0, wood = 0;
        foreach (var o in N6) if (c.TryOffset(o[0], o[1], o[2], out var q) && q.Loaded) { int id = q.Id; if (LEAFS[id]) leaves++; else if (LOGID[id]) wood++; }
        if (leaves < 1 || leaves + wood < 3) return;
        int near = 0;
        for (int y = -2; y <= 2; y++) for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) if (log.TryOffset(x, y, z, out var q) && q.Loaded && LEAFS[q.Id]) near++;
        if (near >= r.LeafMax) return;
        c.Set(r.Leaves); Changes++; ByKind[3]++;
    }
}
