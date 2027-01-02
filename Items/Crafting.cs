using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>A thing made by hand, or at a station (a block with "station": workbench, anvil). recipe_definitions.txt: {"type": "crafting", "id_name", "station": "hand", "in": [["#planks", 1], ["stick", 4]], "out": ["workbench", 1]};
/// "#" and a word: any item with that group tag.</summary>
public sealed class CraftRecipe
{
    /// <summary>One of the things it takes: any of these items, so many.</summary>
    public sealed record Need(int[] Any, int Count, string Name);
    public string IdName, Station; public Need[] In; public int Out, Count;
    /// <summary>A worn tool this mends instead of making one (<see cref="Repair"/>; null: it makes something).</summary>
    public ItemStack Mends;
    public static CraftRecipe Parse(JsonElement e, ItemRegistry items, string who)
    {
        int Id(string n) => items.Has(n) ? items.Id(n) : throw new InvalidDataException($"{who}: unknown item '{n}'");
        var r = new CraftRecipe { IdName = Str(e, "id_name", "?"), Station = Str(e, "station", "hand") }; if (Array.IndexOf(Crafting.Stations, r.Station) < 0) throw new InvalidDataException($"{who}: unknown station '{r.Station}' ({string.Join(", ", Crafting.Stations)})");
        if (Get(e, "in") is not { ValueKind: JsonValueKind.Array } ins || ins.GetArrayLength() == 0) throw new InvalidDataException($"{who} has no \"in\""); if (Get(e, "out") is not { ValueKind: JsonValueKind.Array } o || o.GetArrayLength() < 1) throw new InvalidDataException($"{who} has no \"out\"");
        r.In = ins.EnumerateArray().Select(x =>
        {
            string n = x[0].GetString() ?? ""; int c = x.GetArrayLength() > 1 ? x[1].GetInt32() : 1; if (!n.StartsWith('#')) { int id = Id(n); return new Need(new[] { id }, c, items.Get(id).Name); }
            var any = items.All.Where(i => i.HasTag(n[1..])).Select(i => i.Id).ToArray(); if (any.Length == 0) throw new InvalidDataException($"{who}: no item has the group tag '{n[1..]}'"); return new Need(any, c, $"any {n[1..]}");
        }).ToArray(); r.Out = Id(o[0].GetString() ?? ""); r.Count = o.GetArrayLength() > 1 ? o[1].GetInt32() : 1; return r;
    }
    public double MassIn => In.Sum(n => n.Any.Min(Mass.OfItem) * n.Count);
    public double MassOut => Mass.OfItem(Out) * Count;
}

/// <summary>Making things out of the pockets into the pockets (<see cref="GameMode"/> worlds): at once, wherever one is, or within a few steps of the station it takes.</summary>
public static class Crafting
{
    public static readonly string[] Stations = { "hand", "workbench", "anvil" };
    /// <summary>How near a station has to be (blocks).</summary>
    public const int Reach = 4;
    static ItemStack[][] Pockets => new[] { PlayerInventory.Main, PlayerInventory.Hotbar };
    public static int Have(CraftRecipe.Need n) { int c = 0; foreach (var l in Pockets) foreach (var s in l) if (s is { IsEmpty: false } && Array.IndexOf(n.Any, s.Item) >= 0) c += s.Count; return c; }
    public static bool Can(CraftRecipe r) => (r.Mends == null || r.Mends is { IsEmpty: false } t && ItemState.Left(t) < ItemState.Most(t.Def) && Pockets.Any(l => Array.IndexOf(l, t) >= 0)) && r.In.All(n => Have(n) >= n.Count);

    /// <summary>The station block one opened, and those near enough: planet blocks round the feet, and that one wherever it is.</summary>
    public static HashSet<string> Near(BlockPos? opened)
    {
        var l = new HashSet<string> { "hand" }; void At(BlockPos p) { if (p.Loaded && p.Id is > 0 and var id && DEFS[id]?.Station is { Length: > 0 } s) l.Add(s); }
        if (opened is { } o && (o.Center - new V3(C.x, C.y, C.z)).Len < Reach + 4) At(o); var P = PlayerPhysics.P;
        if (P.ride is { } v) { v.CellAtLocal(v.ToLocal(P.p), out int x, out int y, out int z); for (int dx = -Reach; dx <= Reach; dx++) for (int dy = -2; dy <= 2; dy++) for (int dz = -Reach; dz <= Reach; dz++) if (v.Get(x + dx, y + dy, z + dz) is > 0 and var id && DEFS[id]?.Station is { Length: > 0 }) At(v.At(x + dx, y + dy, z + dz)); }
        else if (BlockPos.TryAt(P.p.X, P.p.Y, P.p.Z, out var f)) for (int dx = -Reach; dx <= Reach; dx++) for (int dy = -2; dy <= 2; dy++) for (int dz = -Reach; dz <= Reach; dz++) if (f.TryOffset(dx, dy, dz, out var q)) At(q);
        return l;
    }

    /// <summary>Makes it, up to so many times. Returns how many times; why: what stopped it.</summary>
    public static int Make(CraftRecipe r, int times, out string why)
    {
        why = null; int made = 0; for (; made < times; made++)
        {
            if (!Can(r)) { if (made == 0) why = r.Mends is { } t && ItemState.Left(t) >= ItemState.Most(t.Def) ? "It is as good as new" : "You don't have what it takes"; break; }
            if (r.Mends != null) { foreach (var n in r.In) Take(n); ItemState.Mend(r.Mends, Repair.Of(r.Mends.Def).Uses); continue; }
            var before = Pockets.Select(l => l.Select(s => s?.Clone()).ToArray()).ToArray(); foreach (var n in r.In) Take(n);
            if (!PlayerInventory.Add(new ItemStack(r.Out, r.Count))) { var now = Pockets; for (int i = 0; i < now.Length; i++) Array.Copy(before[i], now[i], now[i].Length); why = "Your pockets are full"; break; }
        }
        if (made > 0) Sounds.Ui("craft"); return made;
    }
    static void Take(CraftRecipe.Need n)
    {
        int left = n.Count; foreach (var l in Pockets) for (int i = 0; i < l.Length && left > 0; i++) if (l[i] is { IsEmpty: false } s && Array.IndexOf(n.Any, s.Item) >= 0) { int m = Math.Min(left, s.Count); s.Count -= m; left -= m; if (s.Count <= 0) l[i] = null; }
    }
    /// <summary>Those whose name (or what they are made of) holds the words typed, what can be made now first, then what one has a part of, then the rest and what takes a station.</summary>
    public static List<CraftRecipe> Find(string typed, HashSet<string> near)
    {
        string q = (typed ?? "").Trim(); bool Hit(string t) => t.Contains(q, StringComparison.OrdinalIgnoreCase);
        return Repair.Worn().Concat(GameAssets.RecipeReg.Crafts).Where(r => q.Length == 0 || Hit(GameAssets.ItemReg.Get(r.Out).Name) || r.In.Any(n => Hit(n.Name))).Select((r, i) => (r, i)).OrderBy(x => near.Contains(x.r.Station) ? Can(x.r) ? 0 : x.r.In.Any(n => Have(n) > 0) ? 1 : 2 : 3).ThenBy(x => Array.IndexOf(Stations, x.r.Station)).ThenBy(x => x.i).Select(x => x.r).ToList();
    }
}

/// <summary>A workbench, an anvil: a right click opens the inventory with what can be made there.</summary>
public sealed class StationBehavior : BlockBehavior
{
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        if (!GameMode.Survival) { UI.Note($"{DEFS[id].Name}: in creative everything is in the inventory already ({Keybinds.Name("blocks")})", 4); return true; }
        UI.OpenInventory(p); return true;
    }
    public override string Describe(BlockEntity e) => "";
}

/// <summary>A torch: burns where a fire can, so it is only put down where there is oxygen.</summary>
public sealed class TorchBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => FuelFire.Spark(p);
    public override bool CanPlaceAt(BlockPos p, int id, out string why) { why = null; if (Atmosphere.CanBurn(p)) return true; why = "A torch does not burn here: there is no oxygen"; return false; }
}
