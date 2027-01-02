namespace CubePlanet;

/// <summary>
/// Mending worn tools: where a tool is made (one that comes out of a machine: at the anvil), with the thing most of it is made of, piece by piece. One that takes two ingots to make gets half its uses back for each,
/// one that takes one all of them, so mending never costs more than a new one. In the list of what can be made (CraftPanel.cs) worn tools stand first.
/// </summary>
public static class Repair
{
    /// <summary>What a tool is mended with, where, and how many uses a piece gives back.</summary>
    public sealed record Way(CraftRecipe.Need With, string Station, int Uses);
    static readonly Dictionary<int, Way> ways = new(); static object of;
    public static Way Of(ItemDefinition d)
    {
        if (d == null || ItemState.Most(d) <= 0) return null; if (!ReferenceEquals(of, GameAssets.RecipeReg)) { of = GameAssets.RecipeReg; ways.Clear(); } if (ways.TryGetValue(d.Id, out var w)) return w;
        static double Heavy(CraftRecipe.Need n) => n.Any.Min(Mass.OfItem) * n.Count; CraftRecipe.Need part = null; string at = "anvil";
        if (GameAssets.RecipeReg.Crafts.FirstOrDefault(r => r.Out == d.Id) is { } made) { part = made.In.MaxBy(Heavy); at = made.Station == "hand" ? "workbench" : made.Station; }
        else for (int i = 1; i < DEFS.Length && part == null; i++) if (DEFS[i] != null && IndustryBehavior.RecipesOf(i).FirstOrDefault(r => r.Out.Any(o => o.item == d.Id)) is { } built) part = built.In.Select(n => new CraftRecipe.Need(new[] { n.item }, n.count, GameAssets.ItemReg.Get(n.item).Name)).MaxBy(Heavy);
        return ways[d.Id] = part == null ? null : new Way(part with { Count = 1 }, at, (int)Math.Ceiling(ItemState.Most(d) / (double)part.Count));
    }
    /// <summary>The worn tools in the pockets, each as something to make: one piece of what it is made of in, the tool with more uses out.</summary>
    public static IEnumerable<CraftRecipe> Worn()
    {
        foreach (var s in PlayerInventory.Hotbar.Concat(PlayerInventory.Main)) if (s is { IsEmpty: false } && Of(s.Def) is { } w && ItemState.Left(s) < ItemState.Most(s.Def)) yield return new CraftRecipe { IdName = "mend_" + s.Def.IdName, Station = w.Station, In = new[] { w.With }, Out = s.Item, Count = 1, Mends = s };
    }
    public static string Text(ItemDefinition d) => Of(d) is { } w ? $"1 {w.With.Name} at the {DEFS[GameAssets.BlockReg.Id(w.Station)].Name}: {(w.Uses >= ItemState.Most(d) ? "as good as new" : $"{w.Uses} more uses")}" : "";
}
