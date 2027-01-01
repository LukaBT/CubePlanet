namespace CubePlanet;

/// <summary>
/// Breaking a block in a <see cref="GameMode"/> world: it takes as long as the block is hard ("hardness": stone is 1) and the tool is slow. Each block says which tool is quick with it ("tool": pickaxe, axe, shovel; none: all the
/// same) and, if bare hands are not enough, the least grade that breaks it at all ("needs": stone, iron, steel). Items that are tools say "tool": {"kind", "grade", "speed" (how many times as fast as a hand)}.
/// All of it stands in block_definitions.txt and item_definitions.txt; the asset editor's Breaking tab shows it as a table. What breaks falls to the ground (Entities.DropAt), and the tool wears down (<see cref="ItemState"/>).
/// </summary>
public static class Digging
{
    /// <summary>Seconds a bare hand takes for a block of hardness 1.</summary>
    public const double HandSeconds = 4;
    public static readonly string[] Kinds = { "", "pickaxe", "axe", "shovel" }, Grades = { "", "stone", "iron", "steel" };

    static ItemDefinition Tool(ItemStack held) => held is { IsEmpty: false } && held.Def is { ToolKind.Length: > 0 } d ? d : null;
    /// <summary>Is it the tool for this block?</summary>
    public static bool Fits(BlockDefinition b, ItemStack held) => b.Tool.Length > 0 && Tool(held)?.ToolKind == b.Tool;
    /// <summary>Seconds it takes, or infinity with why it can't be done.</summary>
    public static double Seconds(int id, ItemStack held, out string why)
    {
        why = null; if (id <= 0 || DEFS[id] is not { } b) return 0; if (b.Hardness < 0) { why = "This can't be broken"; return double.PositiveInfinity; } bool fits = Fits(b, held);
        if (b.Needs > 0 && !(fits && Tool(held).ToolGrade >= b.Needs)) { why = $"{b.Name}: too hard for this. It needs {(Grades[b.Needs] == "iron" ? "an" : "a")} {Grades[b.Needs]} {b.Tool}"; return double.PositiveInfinity; }
        return b.Hardness * HandSeconds / (fits ? Math.Max(1, Tool(held).ToolSpeed) : 1);
    }

    /// <summary>A block was broken with this in the hand: a tool wears down by it, whether it was the right one or not (flowers and the like, softer than <see cref="Soft"/>, take nothing).</summary>
    public const double Soft = .05;
    public static void Worn(int id, ItemStack held) { if (Tool(held) != null && id > 0 && (DEFS[id]?.Hardness ?? 1) >= Soft) ItemState.Use(held); }

    static long at; static int block; static double done, need, seen, hit; internal static Func<double> Test; /* (tests: a clock of their own) */ static double Clock => Test?.Invoke() ?? Renderer.NowMs / 1000;
    /// <summary>How far one is with the block being broken (0..1; under 0: none), for the bar on the screen.</summary>
    public static double Share => need > 0 && Clock - seen < .3 ? Math.Clamp((done + Clock - seen) / need, 0, 1) : -1;
    public static void Stop() { need = 0; done = 0; at = 0; }
    /// <summary>The left button is held on a block (asked some times a second): true once it breaks. In creative at once.</summary>
    public static bool Through(BlockPos p)
    {
        if (!GameMode.Survival) return true; int id = p.Id; if (id <= 0) return false; double now = Clock, gone = now - seen; var held = PlayerInventory.Held; double s = Seconds(id, held, out string why);
        if (why != null) { Stop(); UI.Note(why, 2); return false; }
        if (p.Key != at || id != block || gone > .4 || gone < 0) { at = p.Key; block = id; done = 0; gone = 0; hit = 0; } seen = now; need = s; done += gone; if (s < .05) { Stop(); return true; }
        if (done >= s) { Stop(); return true; }
        if (now - hit > .28) { hit = now; Sounds.Of(id, "hit", p, -9); V3 eye = new(C.x, C.y, C.z), c = p.Center, w = eye - c; Particles.Summon("digging", c + w * (.55 / Math.Max(.6, w.Len)), 1, M.Nrm(w), block: id, ship: p.Vessel); }
        return false;
    }
}
