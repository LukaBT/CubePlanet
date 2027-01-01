using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// How one gets from bare hands to everything there is, worked out from the recipes themselves (made by hand and at stations, the furnace, every machine) and from where nature has a thing ("found" in item_definitions.txt), so that
/// a new recipe finds its own place. The steps (recipe_definitions.txt, "steps": {"name", "about", "opens": [stations, machines, tools that count from this step on]}) go in order; a thing belongs to the first step that has all it takes:
/// <list type="bullet">
/// <item>what nature has, once there is a pickaxe that breaks it ("needs"), and what "with" names (a bucket for water); what only other worlds have ("away") in the last step;</item>
/// <item>what is made, once all of it is there, and the station and power it takes come from a step before.</item>
/// </list>
/// The pages: UI/GuidePages.cs.
/// </summary>
public static class TechTree
{
    public sealed record Step(string Name, string About, int[] Opens);
    /// <summary>One way to get things. Station: the item it is made at (0: by hand). More: what else goes in, More2: what else comes out (gases, liquids), in words.</summary>
    public sealed record Way(int Station, CraftRecipe.Need[] In, (int item, double count)[] Out, double Time, string More, string More2, bool Power)
    {
        /// <summary>What it is better with but can do without: the item (0: a gas) and what it is good for, in words.</summary>
        public (int item, string text)[] Extras = Array.Empty<(int, string)>();
    }

    public static List<Step> Steps { get; private set; } = new();
    public static List<Way> Ways { get; private set; } = new();
    static Dictionary<int, int> at; static Dictionary<int, Way> by; static Dictionary<int, List<Way>> makes, uses; static RecipeRegistry of;
    static List<int>[] members; static readonly Dictionary<int, List<int>> takes = new(); static Dictionary<int, HashSet<int>> leads; static Dictionary<int, int> order;

    static void Ready()
    {
        if (of == GameAssets.RecipeReg) return; var reg = GameAssets.RecipeReg; var items = GameAssets.ItemReg; string file = AssetPaths.RecipeDefinitions;
        Steps = Load(AssetPaths.Get(file), "steps").Where(e => Get(e, "opens") != null).Select(e => new Step(Str(e, "name", "?"), Str(e, "about"), (Get(e, "opens")?.EnumerateArray().Select(o => o.GetString()) ?? Array.Empty<string>()).Select(n => items.Has(n) ? items.Id(n) : throw new InvalidDataException($"{file}: a step opens the unknown item '{n}'")).ToArray())).ToList();
        if (Steps.Count == 0) Steps.Add(new("Everything", "", Array.Empty<int>()));
        Ways = Read(reg, items); makes = new(); uses = new(); foreach (var w in Ways) { foreach (var (o, _) in w.Out) Put(makes, o, w); foreach (int i in w.In.SelectMany(n => n.Any).Concat(w.Extras.Select(x => x.item).Where(x => x > 0)).Distinct()) Put(uses, i, w); } Climb(items);
        members = Steps.Select(_ => new List<int>()).ToArray(); foreach (var d in items.All) if (at.TryGetValue(d.Id, out int s)) members[s].Add(d.Id); of = reg; takes.Clear(); leads = new(); foreach (int i in at.Keys) foreach (int j in Takes(i)) { if (!leads.TryGetValue(j, out var q)) leads[j] = q = new(); q.Add(i); }
        static void Put(Dictionary<int, List<Way>> l, int k, Way w) { if (!l.TryGetValue(k, out var q)) l[k] = q = new(); q.Add(w); }
    }
    static List<Way> Read(RecipeRegistry reg, ItemRegistry items)
    {
        var l = new List<Way>(); int Block(string n) => items.Has(n) ? items.Id(n) : 0; CraftRecipe.Need One(int i, int n) => new(new[] { i }, n, items.Get(i)?.Name ?? "?");
        foreach (var r in reg.Crafts) l.Add(new(r.Station == "hand" ? 0 : Block(r.Station), r.In, new[] { (r.Out, (double)r.Count) }, 0, "", "", false));
        // (what the furnace does the electric one does as well: the plain one stands for both)
        int fire = items.All.FirstOrDefault(d => d.PlacesBlockId > 0 && DEFS[d.PlacesBlockId].Behavior == "smelting")?.Id ?? 0; foreach (var s in reg.SmeltingRecipes) l.Add(new(fire, new[] { One(s.Input, s.Take) }, new[] { (s.Output, (double)s.Count) }, s.Time, "", "", false));
        for (int id = 1; id < DEFS.Length; id++)
        {
            int m = items.ItemForBlock(id); if (m == 0 || DEFS[id] == null) continue; bool hand = ProcessorBehavior.RecipesOf(id).Count > 0; // (those can be turned by hand; their "time" is work, not seconds)
            foreach (var r in ProcessorBehavior.RecipesOf(id).Concat(IndustryBehavior.RecipesOf(id)))
            {
                if (r.Plain != null) continue; // (said with the recipe it is an extra to)
                var with = new List<string>(); var gives = new List<string>(); if (r.GasIn > 0) with.Add(Gas.Names[r.GasIn]); if (r.Water > 0) with.Add("water"); if (r.GasOut > 0) gives.Add(Gas.Names[r.GasOut]); if (r.LiquidOut > 0) gives.Add(DEFS[r.LiquidOut].Name.ToLowerInvariant());
                l.Add(new(m, r.In.Select(i => One(i.item, i.count)).ToArray(), r.Out.Select(o => (o.item, (double)o.count)).ToArray(), hand ? 0 : r.Time, string.Join(" and ", with), string.Join(" and ", gives), !hand && DefinitionFile.Num(DEFS[id].Json, "properties.definition.industry.power") > 0) { Extras = r.Better.Select(b => (b.ExtraItem, b.Extra)).ToArray() });
            }
        }
        return l;
    }
    /// <summary>Does it make power for others (a generator on a shaft needs something that turns it)?</summary>
    static bool Gives(ItemDefinition d) => d.PlacesBlockId > 0 && DEFS[d.PlacesBlockId].Behavior is "coal_generator" or "solar_panel" or "fuel_cell" or "small_reactor";
    static void Climb(ItemRegistry items)
    {
        at = new(); by = new(); order = new(); var opens = new Dictionary<int, int>(); for (int i = 0; i < Steps.Count; i++) foreach (int o in Steps[i].Opens) opens.TryAdd(o, i); var power = items.All.Where(Gives).Select(d => d.Id).ToArray();
        for (int s = 0; s < Steps.Count; s++)
        {
            bool Before(int item) => at.TryGetValue(item, out int k) && k < s && opens.GetValueOrDefault(item) <= s; int grade = items.All.Where(d => d.ToolKind == "pickaxe" && Before(d.Id)).Select(d => d.ToolGrade).DefaultIfEmpty(0).Max(); bool lit = power.Any(Before), more = true;
            while (more)
            {
                more = false;
                foreach (var d in items.All) if (!at.ContainsKey(d.Id) && d.Found.Length > 0 && (!d.Away || s == Steps.Count - 1) && (d.PlacesBlockId <= 0 || DEFS[d.PlacesBlockId].Needs <= grade) && d.With.All(n => at.ContainsKey(items.Id(n)))) { at[d.Id] = s; order[d.Id] = order.Count; more = true; }
                foreach (var w in Ways) if ((w.Station == 0 || Before(w.Station)) && (!w.Power || lit) && w.Out.Any(o => !at.ContainsKey(o.item)) && w.In.All(n => n.Any.Any(at.ContainsKey))) foreach (var (o, _) in w.Out) if (at.TryAdd(o, s)) { by[o] = w; order[o] = order.Count; more = true; }
            }
        }
    }

    /// <summary>The step a thing belongs to; -1: it is only there in creative.</summary>
    public static int StepOf(int item) { Ready(); return at.TryGetValue(item, out int s) ? s : -1; }
    public static IReadOnlyList<int> In(int step) { Ready(); return members[step]; }
    public static int Count { get { Ready(); return Steps.Count; } }
    public static Step Of(int step) { Ready(); return Steps[step]; }
    static readonly List<Way> none = new();
    /// <summary>All ways to make it, the one the tree goes by first.</summary>
    public static IReadOnlyList<Way> Makes(int item) { Ready(); return makes.TryGetValue(item, out var l) ? by.TryGetValue(item, out var b) ? l.OrderBy(w => w == b ? 0 : 1).ToList() : l : none; }
    /// <summary>What it goes into.</summary>
    public static IReadOnlyList<Way> Uses(int item) { Ready(); return uses.TryGetValue(item, out var l) ? l : none; }
    /// <summary>What is made at it, when it is a station or a machine.</summary>
    public static IEnumerable<Way> At(int item) { Ready(); return Ways.Where(w => w.Station == item && item > 0); }

    /// <summary>Of a few that would do (any planks), the one that comes first.</summary>
    public static int First(CraftRecipe.Need n) => n.Any.Length == 1 ? n.Any[0] : n.Any.MinBy(i => order.GetValueOrDefault(i, int.MaxValue));
    /// <summary>Its place in the order in which things are got.</summary>
    public static int Rank(int item) { Ready(); return order.GetValueOrDefault(item, int.MaxValue); }
    /// <summary>What it takes directly, by the way the tree goes: the things in it, the station and what gives it power, the pickaxe that breaks it.</summary>
    public static List<int> Takes(int item)
    {
        Ready(); if (takes.TryGetValue(item, out var l)) return l; l = new(); if (by.TryGetValue(item, out var w)) { l.AddRange(w.In.Select(First)); if (w.Station > 0) l.Add(w.Station); if (w.Power && GameAssets.ItemReg.All.Where(d => Gives(d) && at.ContainsKey(d.Id)).MinBy(d => order[d.Id]) is { } gen) l.Add(gen.Id); }
        else if (GameAssets.ItemReg.Get(item) is { } d && at.ContainsKey(item)) { l.AddRange(d.With.Select(GameAssets.ItemReg.Id)); int need = d.PlacesBlockId > 0 ? DEFS[d.PlacesBlockId].Needs : 0; if (need > 0 && GameAssets.ItemReg.All.Where(t => t.ToolKind == "pickaxe" && t.ToolGrade >= need && at.ContainsKey(t.Id)).MinBy(t => (t.ToolGrade, t.ToolSpeed)) is { } pick) l.Add(pick.Id); }
        return takes[item] = l.Distinct().Where(i => i != item).ToList();
    }
    /// <summary>All of it, down to what lies on the ground.</summary>
    public static HashSet<int> TakesAll(int item) { var got = new HashSet<int>(); var next = new Stack<int>(Takes(item)); while (next.Count > 0) { int i = next.Pop(); if (i != item && got.Add(i)) foreach (int j in Takes(i)) next.Push(j); } return got; }
    /// <summary>What is made of it or at it, by the way the tree goes.</summary>
    public static HashSet<int> LeadsTo(int item) { Ready(); return leads.TryGetValue(item, out var l) ? l : nothing; } static readonly HashSet<int> nothing = new();
}
