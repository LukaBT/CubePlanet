namespace CubePlanet;

/// <summary>
/// What a single item remembers in its packed state ("instance_state" in item_definitions.txt, see <see cref="StateSchema"/>): how far a tool is worn ("durability"), how full an electric one is ("charge"), what is in a bucket.
/// "durability" counts down from its greatest value, which is also its default: a new tool is state 0, like every item just made. In survival each use takes one (<see cref="Use"/>); at 0 the tool is gone.
/// </summary>
public static class ItemState
{
    /// <summary>The field that wears down (null: this lasts for ever).</summary>
    static StateSchema.Field Wear(ItemDefinition d) => d?.State.Find("durability") is { Packed: true, Type: "integer" } f ? f : null;
    /// <summary>How many uses a new one has (0: it does not wear out).</summary>
    public static int Most(ItemDefinition d) => Wear(d) is { } f ? f.Min + f.Count - 1 : 0;
    /// <summary>How many uses are left.</summary>
    public static int Left(ItemStack s) => Wear(s?.Def) is { } f ? f.Value(s.State) : 0;

    /// <summary>A tool in the hand was used (n: for so many blocks at once). Nothing wears out in creative.</summary>
    public static void Use(ItemStack s, int n = 1)
    {
        if (!GameMode.Survival || n <= 0 || s == null || s.IsEmpty || Wear(s.Def) is not { } f) return; int left = f.Value(s.State) - n; if (left > 0) { s.State = f.With(s.State, left - f.Min); return; }
        int at = Array.FindIndex(PlayerInventory.Hotbar, h => ReferenceEquals(h, s)); if (at >= 0) PlayerInventory.Hotbar[at] = null; s.Count = 0; Sounds.Play("tool_break", new V3(C.x, C.y, C.z)); UI.Note($"Your {s.Def.Name.ToLowerInvariant()} is worn out", 3);
    }

    /// <summary>So many uses back (<see cref="Repair"/>), at most as many as a new one has.</summary>
    public static void Mend(ItemStack s, int uses) { if (Wear(s?.Def) is { } f) s.State = f.With(s.State, Math.Min(f.Count - 1, f.Value(s.State) - f.Min + uses)); }

    /// <summary>All of it in plain words, a line each, with how full that is (0..1; under 0: nothing to measure). Empty: this item remembers nothing.</summary>
    public static List<(string text, double share)> Tell(ItemStack s)
    {
        var l = new List<(string, double)>(); if (s?.Def is not { } d || d.State.Packed.Count == 0) return l;
        if (d.Behavior == "bucket" && d.State.Find("fill") is { } fill) { int v = fill.Value(s.State), most = Math.Max(1, d.Capacity); l.Add((v <= 0 ? "EMPTY" : $"HOLDS {v} OF {most} {d.State.Find("liquid")?.Text(s.State).Replace('_', ' ').ToUpperInvariant()}".TrimEnd(), -1)); return l; }
        foreach (var f in d.State.Packed)
        {
            string name = f.Name.Replace('_', ' ').ToUpperInvariant(); if (f.Type != "integer") { l.Add(($"{name}: {(f.Type == "boolean" ? f.Index(s.State) != 0 ? "YES" : "NO" : f.Text(s.State).Replace('_', ' ').ToUpperInvariant())}", -1)); continue; }
            int v = f.Value(s.State), most = f.Min + f.Count - 1; bool power = f == Tools.ChargeField(s); l.Add((power ? $"{name} {Units.E(v)} OF {Units.E(most)}" : $"{name} {v} OF {most}", (double)(v - f.Min) / Math.Max(1, f.Count - 1)));
        }
        return l;
    }
}
