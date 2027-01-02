using System.Text.Json;

namespace CubePlanet;

/// <summary>
/// What the world is made with besides its ground: which kinds of trees, plants and buildings there are, where and how many (Assets/structure_definitions.txt), and what they look like (Assets/structures, the files a scanner writes). Read once at the
/// start; the chunk workers only look at it.
/// </summary>
public static class WorldStructures
{
    /// <summary>One file turned one way round: its blocks as (x, z, y, block | state shifted by 16) from the middle of its lowest layer. F..: how far that layer reaches.</summary>
    public sealed class Shape
    {
        public int[] L, Foot; public int X0, X1, Z0, Z1, Top, FX0, FX1, FZ0, FZ1; internal Shape[] Local;
        /// <summary>Out of what people of a place build with (see "local").</summary>
        internal Shape In(int way)
        {
            if (way < 0) return this; var all = Local ??= new Shape[Swaps.Count]; if (all[way] is { } s) return s; var n = (Shape)MemberwiseClone(); n.Local = null; n.L = (int[])L.Clone(); n.Foot = (int[])Foot.Clone();
            for (int i = 3; i < n.L.Length; i += 4) n.L[i] = Swap(way, n.L[i]); for (int i = 2; i < n.Foot.Length; i += 3) n.Foot[i] = Swap(way, n.Foot[i]); return all[way] = n; // (two workers at once make the same)
        }
    }
    /// <summary>A folder of them: one kind, each file a way it can look, each turned all four ways.</summary>
    public sealed class Kind
    {
        public string Name; public Shape[][] Shapes; /** <summary>The blocks it stands on (null: any).</summary> */ internal bool[] On; /** <summary>From far off: how many blocks of ground one covers, how high it is, and the block one sees from above.</summary> */ internal double Area, Tall; internal int Seen;
        internal Shape Pick(double which, double way) => Shapes[(int)(which * Shapes.Length)][(int)(way * 4)];
    }
    internal sealed class Plants { public double Cover, Lo, Hi; public (double upTo, Kind kind)[] Kinds; }
    internal sealed class Village { public Kind Middle; public Kind[] Buildings; public int Path, Least, Most; public double Near, Far; }
    internal sealed class Place { public Kind From; public Village Village; public double Lo, Hi; public int Level, Foundation; public bool Local; public bool Sea => Hi < 0; }

    /// <summary>By biome (null: nothing of it there).</summary>
    internal static Plants[][] PlantsIn = Array.Empty<Plants[]>(); internal static (double upTo, Place place)[][] PlacesIn = Array.Empty<(double, Place)[]>(); static int[] localIn = Array.Empty<int>();
    /// <summary>What goes for what, by block, one list for every way of building.</summary>
    static readonly List<Dictionary<int, int>> Swaps = new();
    /// <summary>How far a plant reaches from its foot, and how high the highest of all stands (blocks).</summary>
    public static int Reach { get; private set; } public static int Tallest { get; private set; }
    public static readonly List<Kind> Kinds = new();
    internal static int LocalIn(int biome) => localIn.Length > biome ? localIn[biome] : -1;
    internal static int Swap(int way, int v)
    {
        int id = v & 0xFFFF; if (way < 0 || !Swaps[way].TryGetValue(id, out int to)) return v; var a = DEFS[id].State.Packed; var b = DEFS[to].State.Packed; return a.Count == b.Count && a.Zip(b).All(q => q.First.Name == q.Second.Name) ? v - id + to : to; // (turned as the other was, if it can be)
    }
    static int Word(int id, int st) => id | st << 16;

    // ---------- reading ----------
    public static void Load()
    {
        Kinds.Clear(); Swaps.Clear(); Reach = 6; Tallest = 32; int biomes = TerrainGen.BNM.Length; PlantsIn = new Plants[biomes][]; PlacesIn = new (double, Place)[biomes][]; localIn = Enumerable.Repeat(-1, biomes).ToArray(); string path = AssetPaths.Get(AssetPaths.StructureDefinitions);
        if (!File.Exists(path)) { Console.Error.WriteLine($"warning: no {AssetPaths.StructureDefinitions}: nothing grows or stands in the world"); return; }
        Exception Bad(string what) => new InvalidDataException($"{AssetPaths.StructureDefinitions}: {what}"); var root = DefinitionFile.Load(path, "-").Single(); int Block(string n) => GameAssets.BlockReg.Has(n) ? GameAssets.BlockReg.Id(n) : throw Bad($"unknown block '{n}'"); int Biome(string n) => Array.IndexOf(TerrainGen.BNM, n) is >= 0 and var b ? b : throw Bad($"unknown biome '{n}'");
        IEnumerable<JsonElement> List(JsonElement e, string key) => DefinitionFile.Get(e, key) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : Enumerable.Empty<JsonElement>(); IEnumerable<JsonProperty> Props(JsonElement e, string key) => DefinitionFile.Get(e, key) is { ValueKind: JsonValueKind.Object } o ? o.EnumerateObject() : Enumerable.Empty<JsonProperty>();
        (double, double) Height(JsonElement e, double lo, double hi) => List(e, "height").Select(q => q.GetDouble()).ToArray() is { Length: 2 } h ? (h[0], h[1]) : (lo, hi);

        // the folders named in it, all files of each
        var names = new HashSet<string>(); foreach (var p in List(root, "plants")) foreach (var k in Props(p, "kinds")) names.Add(k.Name); foreach (var p in List(root, "places")) { if (DefinitionFile.Str(p, "from") is { Length: > 0 } f) names.Add(f); if (DefinitionFile.Str(p, "village.middle") is { Length: > 0 } m) names.Add(m); foreach (var b in List(p, "village.buildings")) names.Add(b.GetString()); }
        var files = names.SelectMany(n => { string dir = Path.Combine(AssetPaths.Get(AssetPaths.Structures), n.Replace('/', Path.DirectorySeparatorChar)); var l = Directory.Exists(dir) ? Directory.GetFiles(dir, "*" + Blueprint.Ext) : Array.Empty<string>(); if (l.Length == 0) throw Bad($"nothing in {AssetPaths.Structures}/{n}"); return l.OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).Select(f => (n, f)); }).ToArray();
        var read = new Shape[files.Length][]; try { Parallel.For(0, files.Length, i => { try { read[i] = Turned(Blueprint.Read(files[i].f, true)); } catch (Exception e) when (e is IOException or InvalidDataException or JsonException or InvalidOperationException) { throw Bad($"{AssetPaths.Structures}/{files[i].n}/{Path.GetFileName(files[i].f)}: {e.Message}"); } }); } catch (AggregateException e) { throw e.InnerExceptions[0]; }
        var kinds = names.ToDictionary(n => n, n => new Kind { Name = n, Shapes = Enumerable.Range(0, files.Length).Where(i => files[i].n == n).Select(i => read[i]).ToArray() }); Kinds.AddRange(kinds.Values);

        var soil = List(root, "soil").Select(b => Block(b.GetString())).ToArray(); bool[] On(IEnumerable<string> l) { var on = new bool[DEFS.Length]; foreach (string n in l) { if (n == "any") return null; foreach (int b in n == "soil" ? soil : new[] { Block(n) }) on[b] = true; } return on; }
        foreach (var k in kinds.Values) { k.On = On(new[] { "soil" }); Look(k); } foreach (var p in Props(root, "kinds")) { if (!kinds.TryGetValue(p.Name, out var k)) throw Bad($"'{p.Name}' has rules, but grows nowhere"); k.On = On(List(p.Value, "on").Select(b => b.GetString())); }
        foreach (var p in List(root, "plants"))
        {
            var (lo, hi) = Height(p, 1.2, 10000); double sum = 0, all = Props(p, "kinds").Sum(k => k.Value.GetDouble()); var l = new List<(double, Kind)>(); foreach (var k in Props(p, "kinds")) { l.Add((sum += k.Value.GetDouble() / all, kinds[k.Name])); foreach (var s in kinds[k.Name].Shapes) { Reach = Math.Max(Reach, new[] { -s[0].X0, s[0].X1, -s[0].Z0, s[0].Z1 }.Max()); Tallest = Math.Max(Tallest, s[0].Top + 1); } } if (l.Count == 0) throw Bad("plants without kinds"); l[^1] = (2, l[^1].Item2);
            var one = new Plants { Cover = DefinitionFile.Num(p, "cover"), Lo = lo, Hi = hi, Kinds = l.ToArray() }; foreach (var b in List(p, "in")) { int i = Biome(b.GetString()); PlantsIn[i] = (PlantsIn[i] ?? Array.Empty<Plants>()).Append(one).ToArray(); }
        }
        foreach (var p in List(root, "places"))
        {
            var (lo, hi) = Height(p, 1, 10000); string f = DefinitionFile.Str(p, "foundation", "same"); var one = new Place { Lo = lo, Hi = hi, Level = (int)DefinitionFile.Num(p, "level", 1000), Foundation = f == "same" ? 0 : Block(f), Local = DefinitionFile.Bool(p, "local") };
            if (DefinitionFile.Str(p, "from") is { Length: > 0 } from) one.From = kinds[from];
            else { var v = one.Village = new Village { Middle = kinds[DefinitionFile.Str(p, "village.middle")], Buildings = List(p, "village.buildings").Select(b => kinds[b.GetString()]).ToArray(), Path = Block(DefinitionFile.Str(p, "village.path", "gravel")), Least = (int)DefinitionFile.Num(p, "village.least", 3), Most = (int)DefinitionFile.Num(p, "village.most", 6), Near = DefinitionFile.Num(p, "village.near", 11), Far = DefinitionFile.Num(p, "village.far", 20) }; if (v.Buildings.Length == 0) throw Bad("a village without buildings"); }
            foreach (var k in one.From != null ? new[] { one.From } : one.Village.Buildings.Append(one.Village.Middle)) foreach (var s in k.Shapes) Tallest = Math.Max(Tallest, s[0].Top + 1); foreach (var b in Props(p, "in")) { int i = Biome(b.Name); var was = PlacesIn[i] ?? Array.Empty<(double, Place)>(); PlacesIn[i] = was.Append(((was.Length > 0 ? was[^1].Item1 : 0) + b.Value.GetDouble(), one)).ToArray(); }
        }
        foreach (var w in List(root, "local")) { Swaps.Add(Props(w, "swap").ToDictionary(s => Block(s.Name), s => Block(s.Value.GetString()))); foreach (var b in List(w, "in")) localIn[Biome(b.GetString())] = Swaps.Count - 1; }
    }

    /// <summary>A file as the world stands it up, all four ways round.</summary>
    static Shape[] Turned(Blueprint b)
    {
        if (b.Cells.Length == 0) throw new InvalidDataException("nothing in it"); int low = b.Cells.Min(c => c.Y); var foot = b.Cells.Where(c => c.Y == low).ToList(); int mx = (foot.Min(c => c.X) + foot.Max(c => c.X)) >> 1, mz = (foot.Min(c => c.Z) + foot.Max(c => c.Z)) >> 1;
        return Enumerable.Range(0, 4).Select(q =>
        {
            var at = b.Cells.Select(c => { var (x, z) = Blueprint.Turned(q, c.X - mx, c.Z - mz); return (x, y: c.Y - low, z); }).ToArray(); var st = b.Cells.Select(c => Blueprint.TurnedState(q, c.Id, c.St)).ToArray();
            if (q > 0) foreach (var p in b.Pieces) if (DEFS[b.Cells[p.Cells[0]].Id].Parts.Length > 0 && Blueprint.PartStates(b.Cells[p.Cells[0]].Id, st[p.Cells[0]], p.Cells.Select(i => at[i]).ToList()) is { } own) for (int i = 0; i < own.Length; i++) st[p.Cells[i]] = own[i];
            var s = new Shape { L = at.SelectMany((a, i) => new[] { a.x, a.z, a.y, Word(b.Cells[i].Id, st[i]) }).ToArray(), X0 = at.Min(a => a.x), X1 = at.Max(a => a.x), Z0 = at.Min(a => a.z), Z1 = at.Max(a => a.z), Top = at.Max(a => a.y) };
            s.Foot = at.Select((a, i) => (a, i)).Where(k => k.a.y == 0).SelectMany(k => new[] { k.a.x, k.a.z, Word(b.Cells[k.i].Id, st[k.i]) }).ToArray(); (s.FX0, s.FX1, s.FZ0, s.FZ1) = (at.Where(a => a.y == 0).Min(a => a.x), at.Where(a => a.y == 0).Max(a => a.x), at.Where(a => a.y == 0).Min(a => a.z), at.Where(a => a.y == 0).Max(a => a.z)); return s;
        }).ToArray();
    }
    /// <summary>What one sees of a kind from above, the mean of its files.</summary>
    static void Look(Kind k)
    {
        var top = new Dictionary<int, int>(); foreach (var s in k.Shapes) { var col = new Dictionary<(int, int), (int y, int id)>(); var l = s[0].L; for (int i = 0; i < l.Length; i += 4) if (!col.TryGetValue((l[i], l[i + 1]), out var c) || c.y < l[i + 2]) col[(l[i], l[i + 1])] = (l[i + 2], l[i + 3] & 0xFFFF); foreach (var (_, c) in col) top[c.id] = top.GetValueOrDefault(c.id) + 1; k.Area += col.Count / (double)k.Shapes.Length; k.Tall += (s[0].Top + 1.0) / k.Shapes.Length; } k.Seen = top.OrderByDescending(q => q.Value).ThenBy(q => q.Key).First().Key;
    }

    /// <summary>The plants' rules for ground so high in a biome (null: nothing grows).</summary>
    internal static Plants PlantsAt(int biome, double h) { var l = biome < PlantsIn.Length ? PlantsIn[biome] : null; if (l != null) foreach (var p in l) if (h >= p.Lo && h <= p.Hi) return p; return null; }
    /// <summary>Seen from far off: how much of the ground plants cover there, how high their tops stand, what one sees of them.</summary>
    internal static (double cover, double tall, int leaf) Canopy(int biome, int top, double h)
    {
        if (h < 0 || PlantsAt(biome, h) is not { } p) return (0, 0, 0); double cover = 0, tall = 0, most = 0, was = 0; int leaf = 0; foreach (var (upTo, k) in p.Kinds) { double share = Math.Min(upTo, 1) - was; was = upTo; if (k.On != null && !k.On[top]) continue; double c = p.Cover * share * k.Area / 16; cover += c; tall += c * k.Tall; if (c > most) { most = c; leaf = k.Seen; } }
        return cover <= 0 ? (0, 0, 0) : (Math.Min(1, cover), tall / cover * .8, leaf);
    }
}
