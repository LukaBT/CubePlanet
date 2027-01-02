using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A saved structure: a building out of the ground (<see cref="ScannerBehavior"/>) or a vessel (from its seat), block for block, to be built again by a <see cref="BuilderBehavior"/>. It keeps which block is where and how it is turned, and what is
/// set on machines ("keeps" in block_definitions.txt: a lamp's mode, an assembler's recipe); never what is in them: no items, liquids, gases, no charge. One file each, in the folder "structures" of the world it was saved in; the game's own are in Assets/structures. Blocks are written by
/// name, so a file goes on working when the game gets more of them.
/// </summary>
public sealed class Blueprint
{
    public readonly record struct Cell(int X, int Y, int Z, int Id, int St);
    /// <summary>The blocks put down at once: one, or all parts of a big one. Item: what that takes; More: what hangs on it besides (an elevator motor's car, which is no block; 0: nothing).</summary>
    public sealed record Piece(int[] Cells, int Item, double Mass, int More = 0);
    public string Name = "", File; /** <summary>One that came with the game: it can't be deleted, and one's own of the same name stands before it.</summary> */ public bool Ready; public bool Ship; /** <summary>A part taken out of a vessel by a scanner aboard (built again it is part of another, or stands on the ground).</summary> */ public bool Part; public DateTime Saved;
    /// <summary>How big: the cells it reaches over (of a vessel with a round hull: what it measures).</summary>
    public int W, H, L; public int X0, Y0, Z0; public int Blocks; public double Kg;
    public double M3 => (double)W * H * L;
    public Cell[] Cells = Array.Empty<Cell>();
    /// <summary>What is set on its machines, by cell ("#filter": an item, by its number in this game).</summary>
    public readonly Dictionary<int, (string key, double v)[]> Set = new();
    public readonly List<(int a, int b)> Wires = new();
    /// <summary>Of a vessel: its ring or hull, lit engines, groups, docked parts.</summary>
    public JsonObject Extra;
    public List<Piece> Pieces = new();

    // ---------- what it is made of ----------
    /// <summary>The item that is spent on a block (0: it can't be built: fire, a melted core).</summary>
    public static int ItemOf(int id)
    {
        if (id <= 0 || LIQ[id] || DEFS[id] is not { } d || id == Flames.Id || d.IdName is "melted_core" or "spent_fuel") return 0; if (VesselEditing.IsNose(id)) return GameAssets.ItemReg.Id(id == VesselEditing.NoseId ? "hull_skin" : "hull_skin_thick"); // (a nose is made of panels)
        int i = GameAssets.ItemReg.ItemForBlock(id); if (i > 0) return i; if (d.KindOf != null && GameAssets.ItemReg.Has(d.KindOf)) return GameAssets.ItemReg.Id(d.KindOf); return ItemsUtil.PlainDrops(id).FirstOrDefault()?.Item ?? 0;
    }
    /// <summary>All it takes: each item once, the most first.</summary>
    public List<(int item, int count)> Parts() => parts ??= Pieces.SelectMany(p => p.More > 0 ? new[] { p.Item, p.More } : new[] { p.Item }).GroupBy(i => i).Select(g => (g.Key, g.Count())).OrderByDescending(q => q.Item2).ThenBy(q => GameAssets.ItemReg.Get(q.Key).Name).ToList(); List<(int item, int count)> parts;

    /// <summary>Its pieces in the order they are built: layer by layer from the bottom, back and forth in each.</summary>
    void Order()
    {
        var at = new Dictionary<(int, int, int), int>(Cells.Length); for (int i = 0; i < Cells.Length; i++) at[(Cells[i].X, Cells[i].Y, Cells[i].Z)] = i; var done = new bool[Cells.Length]; var l = new List<(Piece p, int y, int z, int x)>(Cells.Length); double mass = 0;
        for (int i = 0; i < Cells.Length; i++)
        {
            if (done[i]) continue; var c = Cells[i]; var d = DEFS[c.Id]; int[] ix = { i }; if (d.Parts.Length > 0 && d.PartOf((uint)c.St) is >= 0 and var me)
            {
                var f = d.State.Find("facing"); string face = f == null ? "north" : f.Values[f.Index((uint)c.St)]; int o = ORIENT[c.Id] ? BlockOrient.Of(c.St) : 0; var (ox, oy, oz) = BlockActions.PartOffset(face, o, d.Parts[me]);
                ix = d.Parts.Select(q => { var (x, y, z) = BlockActions.PartOffset(face, o, q); return at.TryGetValue((c.X - ox + x, c.Y - oy + y, c.Z - oz + z), out int j) && Cells[j].Id == c.Id && !done[j] ? j : -1; }).Where(j => j >= 0).ToArray();
            }
            foreach (int j in ix) done[j] = true; int low = ix.Min(j => Cells[j].Y); mass += d.Mass; l.Add((new Piece(ix, ItemOf(c.Id), d.Mass, Set.TryGetValue(i, out var set) && set.FirstOrDefault(q => q.key == "car").v is > 0 and var car ? Elevator.CarItem((int)car)?.Id ?? 0 : 0), low, c.Z, c.X));
        }
        Pieces = l.OrderBy(q => q.y).ThenBy(q => q.z).ThenBy(q => (q.z & 1) == 0 ? q.x : -q.x).Select(q => q.p).ToList(); Kg = mass; Blocks = Pieces.Count; parts = null;
    }
    void Measure() { if (Cells.Length == 0) return; X0 = Cells.Min(c => c.X); Y0 = Cells.Min(c => c.Y); Z0 = Cells.Min(c => c.Z); W = Cells.Max(c => c.X) - X0 + 1; H = Cells.Max(c => c.Y) - Y0 + 1; L = Cells.Max(c => c.Z) - Z0 + 1; }

    // ---------- taking one ----------
    public const int Most = 60000, MostWide = 128;
    static (string, double)[] Keeps(BlockEntity e) => e == null ? null : DEFS[e.BlockId].Keeps is var k && (k.Length > 0 || e.Text.Length > 0) ? e.Numbers.Where(n => n.Key.StartsWith("#txt:") || k.Any(q => q.TrimStart('#') is var w && (w.EndsWith('*') ? n.Key.StartsWith(w[..^1]) : n.Key == w))).Select(n => (k.Contains("#" + n.Key) ? "#" + n.Key : n.Key, n.Value)).ToArray() : null;
    /// <summary>Its look and setting alone: what grows is young again, doors and lids are as they are, nothing is lit.</summary>
    static int Plain(int id, int st) { var s = DEFS[id].State; foreach (string n in new[] { "age", "lit", "moisture" }) if (s.Find(n) is { Packed: true } f) st = (int)f.With((uint)st, f.DefIndex); return st; }
    void Take(List<(Cell c, BlockEntity e)> l)
    {
        // (a big block only whole)
        Cells = l.Select(q => q.c with { St = Plain(q.c.Id, q.c.St) }).ToArray(); for (int i = 0; i < l.Count; i++) if (Keeps(l[i].e) is { Length: > 0 } k) Set[i] = k; Measure(); Order();
    }
    /// <summary>What stands in a box of the ground round a cell. all: the ground in it too, else only what was built.</summary>
    public static Blueprint Of(string name, BlockPos mid, int x0, int x1, int y0, int y1, int z0, int z1, bool all, out string why)
    {
        why = null; var l = new List<(Cell, BlockEntity)>(); var at = new Dictionary<long, int>(); var whole = new List<(BlockPos pos, int part)>(); bool In(BlockPos q) => q.V == mid.V && q.B == mid.B && q.F == mid.F && q.X - mid.X >= x0 && q.X - mid.X <= x1 && q.Y - mid.Y >= y0 && q.Y - mid.Y <= y1 && q.Z - mid.Z >= z0 && q.Z - mid.Z <= z1;
        foreach (var (p, id) in Inside(mid, x0, x1, y0, y1, z0, z1, all))
        {
            if (DEFS[id].Parts.Length > 0) { BlockActions.Parts(p, id, p.State, whole); if (whole.Any(q => !In(q.pos) || q.pos.Id != id)) continue; } if (l.Count >= Most) { why = $"Too big: more than {Most:N0} blocks"; return null; }
            at[p.Key] = l.Count; l.Add((new Cell(p.X - mid.X, p.Y - mid.Y, p.Z - mid.Z, id, p.State), BlockStates.Entity(p)));
        }
        if (l.Count == 0) { why = all ? "There is nothing in the box" : "Nothing in the box was built by anybody"; return null; }
        var b = new Blueprint { Name = name, Part = mid.V != 0 }; b.Take(l); foreach (var w in CubePlanet.Wires.Links) if (at.TryGetValue(w.A.Key, out int i) && at.TryGetValue(w.B.Key, out int j)) b.Wires.Add((i, j)); return b;
    }
    /// <summary>The cells of a box with something in them that can be saved.</summary>
    public static IEnumerable<(BlockPos p, int id)> Inside(BlockPos mid, int x0, int x1, int y0, int y1, int z0, int z1, bool all)
    {
        for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                {
                    if (!mid.TryOffset(x, y, z, out var p) || p.V != mid.V || p.B != mid.B || p.F != mid.F || !p.Loaded) continue; int id = p.Id; if (id <= 0 || LIQ[id] || SnowCover.Is(id) || BEH[id] is ScannerBehavior or BuilderBehavior || ItemOf(id) <= 0) continue; if (all || CubePlanet.Built.Is(p)) yield return (p, id);
                }
    }
    /// <summary>A vessel as it is now.</summary>
    public static Blueprint Of(string name, Vessel v, out string why)
    {
        why = null; if (v.Rock != null) { why = "This is a moon"; return null; } if (v.Count > Most) { why = $"Too big: {v.Count:N0} blocks, at most {Most:N0} can be saved"; return null; } if (v.Build != null) { why = "It is still being built"; return null; }
        var l = new List<(Cell, BlockEntity)>(); var at = new Dictionary<long, int>(); foreach (var (x, y, z, id, st) in v.Made()) if (ItemOf(id) > 0 && !SnowCover.Is(id)) { at[v.At(x, y, z).Key] = l.Count; l.Add((new Cell(x, y, z, id, st), v.Entity(x, y, z))); } if (l.Count == 0) { why = "There is nothing to save"; return null; }
        var b = new Blueprint { Name = name, Ship = true, Extra = VesselSave.Shape(v) }; b.Take(l); foreach (var w in CubePlanet.Wires.Links) if (at.TryGetValue(w.A.Key, out int i) && at.TryGetValue(w.B.Key, out int j)) b.Wires.Add((i, j));
        (b.X0, b.Y0, b.Z0) = (v.MinX, v.MinY, v.MinZ); (b.W, b.H, b.L) = (v.MaxX - v.MinX + 1, v.MaxY - v.MinY + 1, v.MaxZ - v.MinZ + 1); return b;
    }

    /// <summary>One out of blocks given one by one.</summary>
    internal static Blueprint Made(string name, Cell[] cells) { var b = new Blueprint { Name = name, Cells = cells, Saved = DateTime.Now }; b.Measure(); b.Order(); return b; }

    // ---------- turned (buildings; a vessel is turned as a whole) ----------
    /// <summary>A cell turned so many quarters to the right, seen from above (north to east).</summary>
    public static (int x, int z) Turned(int q, int x, int z) => (q & 3) switch { 1 => (-z, x), 2 => (-x, -z), 3 => (z, -x), _ => (x, z) };
    static readonly string[] Ways = { "north", "east", "south", "west" };
    /// <summary>The state of a block turned with its building: where it faces, which way up it is, which sides it joins.</summary>
    public static int TurnedState(int q, int id, int st)
    {
        q &= 3; if (q == 0 || st == 0 && DEFS[id].State.Packed.Count == 0 && !ORIENT[id]) return st; var s = DEFS[id].State; uint w = (uint)st; int o = ORIENT[id] ? BlockOrient.Of(st) : 0, o2 = o; V3 R(V3 v) { var (x, z) = (v.X, v.Z); for (int i = 0; i < q; i++) (x, z) = (-z, x); return new V3(x, v.Y, z); }
        static V3 Way(string n) => n switch { "north" => new V3(0, 0, -1), "south" => new V3(0, 0, 1), "east" => new V3(1, 0, 0), "west" => new V3(-1, 0, 0), "up" => new V3(0, 1, 0), _ => new V3(0, -1, 0) }; static string Name(V3 v) => Math.Abs(v.Y) > .5 ? v.Y > 0 ? "up" : "down" : Math.Abs(v.X) > .5 ? v.X > 0 ? "east" : "west" : v.Z > 0 ? "south" : "north";
        if (o != 0) { var (dx, dy, dz) = BlockOrient.Dir[o]; V3 t = R(new V3(dx, dy, dz)); o2 = BlockOrient.FromDir(t.X, t.Y, t.Z); } if (s.Find("facing") is { Packed: true, Values: { } vals } f) { int k = Array.IndexOf(vals, Name(BlockOrient.Back(o2, R(BlockOrient.Turn(o, Way(vals[f.Index(w)])))))); if (k >= 0) w = f.With(w, k); }
        if (o == 0 && s.Find("north") is { Type: "boolean" }) { var on = Ways.Select(n => s.Find(n) is { } g ? g.Index(w) : 0).ToArray(); for (int i = 0; i < 4; i++) if (s.Find(Ways[(i + q) & 3]) is { } g) w = g.With(w, on[i]); }
        return o2 != o ? BlockOrient.With((int)w, o2) : (int)w;
    }

    /// <summary>Which part of a big block goes in which of its cells, once they are turned: some (a tracker of two by two) have parts that look no way, so another one comes to lie in front. Null: they don't fit those cells.</summary>
    public static int[] PartStates(int id, int word, IReadOnlyList<(int x, int y, int z)> cells)
    {
        var d = DEFS[id]; var f = d.State.Find("facing"); string face = f == null ? "north" : f.Values[f.Index((uint)word)]; int o = ORIENT[id] ? BlockOrient.Of(word) : 0; var off = d.Parts.Select(p => BlockActions.PartOffset(face, o, p)).ToArray(); var at = new Dictionary<(int, int, int), int>(); for (int i = 0; i < cells.Count; i++) at[cells[i]] = i; if (at.Count != off.Length) return null;
        foreach (var c in cells) { var st = new int[cells.Count]; bool all = true; for (int k = 0; k < off.Length && all; k++) { var (x, y, z) = (c.x - off[0].x + off[k].x, c.y - off[0].y + off[k].y, c.z - off[0].z + off[k].z); all = at.TryGetValue((x, y, z), out int i); if (all) st[i] = (int)d.State.Apply((uint)word, d.Parts[k].State); } if (all) return st; } return null;
    }

    // ---------- files ----------
    /// <summary>Where one's own are written: a folder of the world being played (null: nowhere, this world isn't saved). Own: another place (tests, --makestructures).</summary>
    public static string Root => Own ?? (WorldSave.Home is { } h ? Path.Combine(h, "structures") : null); public static string Own;
    /// <summary>Those that come with the game (null: none), and its folders a builder offers (the others are what the world is made with: <see cref="WorldStructures"/>).</summary>
    public static string ReadyRoot = AssetPaths.Get(AssetPaths.Structures); public static readonly string[] Offered = { "buildings", "vessels" }; const int Magic = 0x31535043; internal const string Ext = ".structure"; // "CPS1"
    static List<Blueprint> list; static string listed;
    /// <summary>All there are, by name; only what the list shows is read (<see cref="Whole"/> has the blocks).</summary>
    public static List<Blueprint> All
    {
        get
        {
            if (list != null && listed == Root) return list; listed = Root; list = new(); foreach (var (root, ready) in Offered.Select(o => (ReadyRoot == null ? null : Path.Combine(ReadyRoot, o), true)).Prepend((Root, false))) if (root != null && Directory.Exists(root)) foreach (string f in Directory.GetFiles(root, "*" + Ext)) try { var b = Read(f, false); b.Ready = ready; if (!b.Ready || !list.Any(o => o.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase))) list.Add(b); } catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException or UnauthorizedAccessException) { Console.WriteLine($"structure {f}: {e.Message}"); }
            Sort(); return list;
        }
    }
    static void Sort() => list = list.OrderBy(b => b.Ready ? 1 : 0).ThenBy(b => b.Ready && b.Ship ? 1 : 0).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    public static void Forget() { list = null; whole.Clear(); }
    public static Blueprint Find(string name) => All.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    static readonly Dictionary<string, Blueprint> whole = new();
    /// <summary>With its blocks; null: its file is gone or damaged.</summary>
    public static Blueprint Whole(string name)
    {
        if (Find(name) is not { } b) return null; if (b.Cells.Length > 0) return b; if (whole.TryGetValue(b.File, out var w)) return w; try { if (whole.Count > 6) whole.Clear(); var all = Read(b.File, true); all.Ready = b.Ready; return whole[b.File] = all; } catch (Exception e) { Console.WriteLine($"structure {b.File}: {e.Message}"); return null; }
    }
    /// <summary>What it is, in a word.</summary>
    public string Kind => Ship ? "VESSEL" : Part ? "PART OF A SHIP" : "BUILDING";
    public static string Clean(string name) { name = (name ?? "").Trim(); return name.Length > 32 ? name[..32] : name; }
    /// <summary>Written down under its name (over another of that name).</summary>
    public void Save()
    {
        if (Root == null) throw new IOException("this world is not saved"); _ = All; Directory.CreateDirectory(Root); Saved = DateTime.Now; Ready = false; if (Find(Name) is { } old) { if (!old.Ready) System.IO.File.Delete(old.File); whole.Remove(old.File); list.Remove(old); }
        string stem = new string(Name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_').ToArray()).Trim(); if (stem.Length == 0) stem = "structure"; File = Path.Combine(Root, stem + Ext); for (int i = 2; System.IO.File.Exists(File); i++) File = Path.Combine(Root, $"{stem} {i}{Ext}");
        Put(File); list.Add(this); Sort();
    }
    /// <summary>Written to a file of any place.</summary>
    internal void Put(string file) { string tmp = file + ".new"; using (var fs = System.IO.File.Create(tmp)) using (var z = new GZipStream(fs, CompressionLevel.Optimal)) using (var w = new BinaryWriter(z, Encoding.UTF8)) Write(w); System.IO.File.Move(tmp, file, true); }
    public void Delete() { if (Ready) return; if (File != null && System.IO.File.Exists(File)) System.IO.File.Delete(File); if (File != null) whole.Remove(File); Forget(); }
    void Write(BinaryWriter w)
    {
        w.Write(Magic); var ids = Cells.Select(c => c.Id).Distinct().ToList(); var no = ids.Select((id, i) => (id, i)).ToDictionary(q => q.id, q => q.i);
        w.Write(new JsonObject { ["name"] = Name, ["vessel"] = Ship, ["part"] = Part ? true : null, ["size"] = new JsonArray(W, H, L), ["from"] = new JsonArray(X0, Y0, Z0), ["blocks"] = Blocks, ["kg"] = Kg, ["saved"] = Saved.ToString("o") }.ToJsonString()); w.Write(new JsonObject { ["ids"] = new JsonArray(ids.Select(i => (JsonNode)DEFS[i].IdName).ToArray()), ["ship"] = Extra?.DeepClone() }.ToJsonString());
        w.Write(Cells.Length); foreach (var c in Cells) { w.Write(c.X); w.Write(c.Y); w.Write(c.Z); w.Write((ushort)no[c.Id]); w.Write((ushort)c.St); }
        w.Write(Set.Count); foreach (var (i, l) in Set) { w.Write(i); w.Write(l.Length); foreach (var (k, v) in l) if (k[0] == '#' && !k.StartsWith("#txt:")) { w.Write(k + "=" + (GameAssets.ItemReg.Get((int)v)?.IdName ?? "")); w.Write(1.0); } else { w.Write(k); w.Write(v); } } w.Write(Wires.Count); foreach (var (a, b) in Wires) { w.Write(a); w.Write(b); }
    }
    internal static Blueprint Read(string file, bool all)
    {
        using var fs = System.IO.File.OpenRead(file); using var z = new GZipStream(fs, CompressionMode.Decompress); using var r = new BinaryReader(new BufferedStream(z, 1 << 16), Encoding.UTF8); if (r.ReadInt32() != Magic) throw new InvalidDataException("not a structure"); var j = JsonNode.Parse(r.ReadString());
        var b = new Blueprint { File = file, Name = (string)j["name"], Ship = (bool)j["vessel"], Part = (bool?)j["part"] ?? false, W = (int)j["size"][0], H = (int)j["size"][1], L = (int)j["size"][2], Blocks = (int)j["blocks"], Kg = (double)j["kg"], Saved = DateTime.Parse((string)j["saved"], null, System.Globalization.DateTimeStyles.RoundtripKind) }; (int, int, int, int, int, int) box = (b.W, b.H, b.L, (int)j["from"][0], (int)j["from"][1], (int)j["from"][2]); if (!all) return b;
        var h = JsonNode.Parse(r.ReadString()); b.Extra = h["ship"]?.DeepClone() as JsonObject; var ids = h["ids"].AsArray().Select(n => GameAssets.BlockReg.Has((string)n) ? GameAssets.BlockReg.Id((string)n) : 0).ToArray(); int n = r.ReadInt32(); if (n is < 0 or > Most * 4) throw new InvalidDataException("damaged"); var cells = new List<Cell>(n); var to = new int[n];
        for (int i = 0; i < n; i++) { int x = r.ReadInt32(), y = r.ReadInt32(), q = r.ReadInt32(), id = ids[r.ReadUInt16()], st = r.ReadUInt16(); to[i] = id > 0 ? cells.Count : -1; if (id > 0) cells.Add(new Cell(x, y, q, id, st)); } b.Cells = cells.ToArray(); // (a block the game no longer has is left out)
        for (int i = r.ReadInt32(); i > 0; i--) { int at = r.ReadInt32(), m = r.ReadInt32(); var l = new (string, double)[m]; for (int k = 0; k < m; k++) { string key = r.ReadString(); double v = r.ReadDouble(); int eq = key.IndexOf('='); if (key[0] == '#' && !key.StartsWith("#txt:") && eq > 0) { v = GameAssets.ItemReg.Has(key[(eq + 1)..]) ? GameAssets.ItemReg.Id(key[(eq + 1)..]) : 0; key = key[..eq]; } l[k] = (key, v); } if (at >= 0 && at < n && to[at] >= 0) b.Set[to[at]] = l; }
        for (int i = r.ReadInt32(); i > 0; i--) { int p = r.ReadInt32(), q = r.ReadInt32(); if (p >= 0 && q >= 0 && p < n && q < n && to[p] >= 0 && to[q] >= 0) b.Wires.Add((to[p], to[q])); } b.Order(); (b.W, b.H, b.L, b.X0, b.Y0, b.Z0) = box; return b;
    }
    /// <summary>What is set on a machine given to the one built again.</summary>
    public static void Give(BlockEntity e, (string key, double v)[] set) { if (e != null && set != null) foreach (var (k, v) in set) e.SetNum(k[0] == '#' && !k.StartsWith("#txt:") ? k[1..] : k, v); }
}
