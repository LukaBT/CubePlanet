using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The two ways to play a world, picked when it is made: CREATIVE (everything is free, blocks break at once) or PROGRESS: one starts with bare hands. There blocks take time to break (<see cref="Digging"/>), go into the
/// pockets and are used up when placed, and things are made of others (<see cref="Crafting"/>). No hunger, no health. What to do next is said in one line (<see cref="Next"/>), by what one has had so far.
/// </summary>
public static class Progress
{
    public static bool On;
    /// <summary>Every item one has had, and "@workbench" ... for the stations one has stood at.</summary>
    static readonly HashSet<string> had = new();
    public static bool Had(string what) => had.Contains(what);
    public static void Note(string what) { if (On) had.Add(what); }
    /// <summary>A new world, or leaving one.</summary>
    public static void Begin(bool on) { On = on; had.Clear(); look = 0; if (!on) return; PlayerInventory.Clear(); P.fly = false; if (Program.Bench <= 0) P.on = true; } // (on one's feet, whatever one did in the world before)

    // ---------- what to do next: the first of these one has not had yet, when all before it are done
    /// <summary>One step: done once one has had any of these (an item, "#" and a tag, or "@" and a station).</summary>
    public sealed record Step(string Text, params string[] Done);
    public static readonly Step[] Steps =
    {
        new("BREAK A TREE: HOLD THE LEFT MOUSE BUTTON ON ITS TRUNK", "#log"),
        new("PRESS {blocks} AND MAKE PLANKS, STICKS AND A WORKBENCH", "workbench"),
        new("PUT THE WORKBENCH DOWN WITH THE RIGHT MOUSE BUTTON, THEN RIGHT CLICK IT", "@workbench"),
        new("DIG DOWN TO STONE: IT BREAKS BY HAND TOO, SLOWLY", "#rock"),
        new("MAKE A STONE PICKAXE AT THE WORKBENCH", "stone_pickaxe", "iron_pickaxe"),
        new("MAKE A FURNACE OUT OF STONE", "furnace"),
        new("FIND COAL ORE UNDER THE GROUND (WOOD BURNS IN THE FURNACE TOO)", "coal_ore", "coal"),
        new("FIND IRON ORE. TORCHES LIGHT THE WAY", "iron_ore", "deepslate_iron_ore", "iron_ingot"),
        new("MELT THE IRON ORE IN THE FURNACE", "iron_ingot"),
        new("MAKE AN ANVIL AT THE WORKBENCH AND PUT IT DOWN", "@anvil"),
        new("MAKE AN IRON PICKAXE AT THE ANVIL: IT BREAKS GOLD AND OTHER HARD ORES", "iron_pickaxe", "steel_pickaxe"),
        new("FORGE STEEL OUT OF IRON AND COAL AT THE ANVIL", "steel_ingot"),
        new("FIND COPPER, TIN, GOLD AND LEAD ORE. LEAD MELTED TWICE GIVES SILVER", "circuit_board"),
        new("MAKE AN ASSEMBLER AT THE ANVIL: IT BUILDS ALL OTHER MACHINES", "assembler"),
    };
    /// <summary>The number of that step. One left out long ago (three or more after it are done) is not asked for any more.</summary>
    public static int At { get { bool Done(int i) => Steps[i].Done.Any(had.Contains); int last = -1; for (int i = 0; i < Steps.Length; i++) if (Done(i)) last = i; for (int i = 0; i < Steps.Length; i++) if (!Done(i) && i >= last - 3) return i; return Steps.Length; } }
    /// <summary>The line that says what to do next, or null when there is nothing left to say.</summary>
    public static string Next { get { if (!On) return null; int i = At; return i >= Steps.Length ? null : Steps[i].Text.Replace("{blocks}", Keybinds.Name("blocks")); } }

    static double look;
    /// <summary>Each frame: what is in the pockets counts as had.</summary>
    public static void Tick(double dt)
    {
        if (!On || (look -= dt) > 0) return; look = .4;
        foreach (var l in new[] { PlayerInventory.Hotbar, PlayerInventory.Main }) foreach (var s in l) if (s is { IsEmpty: false } && s.Def is { } d) Got(d);
        if (UI.cursor is { IsEmpty: false } c && c.Def is { } cd) Got(cd);
    }
    public static void Got(ItemDefinition d) { if (On && had.Add(d.IdName)) foreach (string t in d.Tags) had.Add("#" + t); }

    /// <summary>What was just placed out of the pockets: a tank or a battery comes empty here (in creative worlds they come full).</summary>
    public static void Placed(BlockPos p)
    {
        if (!On) return; PlayerInventory.UseOne(); int id = p.Id; if (id <= 0) return;
        if (DEFS[id]?.Vessel?.Tank != null && BlockStates.EntityOrNew(p, id) is { } e && e.Num("fill") is > 0 and var was) { e.SetNum("fill", 0); if (p.Vessel is { } v) v.AdjustMass(p.X, p.Y, p.Z, -was); }
    }
    /// <summary>Said, and true, when something that is only for creative worlds was asked for.</summary>
    public static bool Not(string what) { if (On) UI.Note(what, 4); return On; }

    public static JsonNode Save() => On ? new JsonObject { ["had"] = new JsonArray(had.OrderBy(h => h, StringComparer.Ordinal).Select(h => (JsonNode)h).ToArray()) } : null;
    public static void Load(JsonNode j) { had.Clear(); look = 0; On = j != null; if (j?["had"] is JsonArray a) foreach (var h in a) had.Add((string)h); }
}
