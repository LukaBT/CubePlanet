namespace CubePlanet;

/// <summary>
/// The list beside a furnace's or machine's window: everything it can do, as pictures of what goes in and what comes out, with the time, the water and the gas it takes, and what it is better with. Made from the
/// recipes themselves, so a new machine has one without a word in ui_definitions.txt (the assembler has its own grid instead). What one has all the parts for is bright, what the machine works on has a gold frame.
/// A click puts one batch out of the inventory into the machine (shift: as many as there are), like the assembler's grid.
/// </summary>
public static partial class UI
{
    /// <summary>A line of it: the recipe, and others that give the same of something else (ore and deep ore): one line, the pictures take turns.</summary>
    sealed record RecipeRow(ProcRecipe[] Same)
    {
        public ProcRecipe Now => Same[(int)(Environment.TickCount64 / 1200 % Same.Length)];
    }
    const double ListW = 150, ListGap = 6, RowH = 19, LineH = 6.6;
    static readonly Dictionary<int, List<RecipeRow>> recipeRows = new();
    static List<RecipeRow> RowsOf(int block)
    {
        if (block <= 0) return null; if (recipeRows.TryGetValue(block, out var l)) return l.Count > 0 ? l : null;
        IEnumerable<ProcRecipe> all = BEH[block] switch { SmeltingBehavior or ElectricFurnaceBehavior => GameAssets.RecipeReg.SmeltingRecipes.Select(r => r.Batch), IndustryBehavior when !IndustryBehavior.Chooses(block) => IndustryBehavior.RecipesOf(block), ProcessorBehavior => ProcessorBehavior.RecipesOf(block), _ => Array.Empty<ProcRecipe>() };
        static string Key(ProcRecipe r) => $"{string.Join(",", r.Out)}|{string.Join(",", r.In.Select((i, n) => n == 0 ? $"{i.count}" : $"{i}"))}|{r.GasIn} {r.GasInMol}|{r.GasOut} {r.GasOutMol}|{r.Water}|{r.LiquidOut} {r.LiquidUnits}|{r.Time}";
        l = all.Where(r => r.Plain == null).GroupBy(Key).Select(g => new RecipeRow(g.ToArray())).ToList(); recipeRows[block] = l; return l.Count > 0 ? l : null;
    }
    /// <summary>The lines beside this window (a rolling mill: plates, or rods).</summary>
    static List<RecipeRow> RowsOf(Screen s) => s.Entity == null || s.Widgets.Any(w => w.Type == "recipe_grid") ? null : RowsOf(s.BlockId) is not { } l ? null : BEH[s.BlockId] is IndustryBehavior ? l.Where(r => IndustryBehavior.Does(s.Entity, r.Same[0])).ToList() : l;
    /// <summary>Seconds a batch takes in this machine at full power (0: as long as one turns it).</summary>
    static double Seconds(Screen s, ProcRecipe r) => s.Entity == null ? r.Time : BEH[s.BlockId] switch { ProcessorBehavior => EnergyPerSecond(s.BlockId, r), ElectricFurnaceBehavior f when GameAssets.RecipeReg.SmeltingFor(r.Input) is { } m => f.Pace(s.Entity, m).time, IndustryBehavior => IndustryBehavior.Pace(s.Entity, r).time, _ => r.Time };
    static double EnergyPerSecond(int block, ProcRecipe r) => r.Time / Math.Max(1e-9, ProcessorBehavior.PowerOf(block));
    /// <summary>In words under the pictures: the time, and what is no thing one can hold.</summary>
    static string RowText(Screen s, ProcRecipe r)
    {
        double t = Seconds(s, r); string x = t <= 0 ? "AT ONCE" : t < 10 ? $"{t:0.#} S" : $"{t:0} S"; if (r.Water > 0) x += $", {r.Water} WATER"; if (r.GasIn > 0) x += $", {r.GasInMol:#,0} MOL OF {Gas.Name(r.GasIn).ToUpperInvariant()}";
        var g = new List<string>(); if (r.GasOut > 0) g.Add($"{r.GasOutMol:#,0} MOL OF {Gas.Name(r.GasOut).ToUpperInvariant()}"); if (r.LiquidOut > 0) g.Add($"{r.LiquidUnits:0.##} {DEFS[r.LiquidOut].Name.ToUpperInvariant()}"); return g.Count > 0 ? $"{x}; GIVES {string.Join(", ", g)}" : x;
    }
    static ProcRecipe Working(Screen s)
    {
        var e = s.Entity; if (BEH[s.BlockId] is IndustryBehavior) { int j = (int)e.Num("job"); var rs = IndustryBehavior.RecipesOf(s.BlockId); return j >= 0 && j < rs.Count ? rs[j].Plain ?? rs[j] : null; }
        return e.Inv("input") is { } inp ? RowsOf(s.BlockId)?.SelectMany(r => r.Same).FirstOrDefault(r => Processing.Has(inp, r)) : null;
    }
    static double RowTall(RecipeRow r) => RowH + LineH * (1 + r.Same[0].Better.Length) + 2;
    static string listSays = ""; static double listSaid = -1e9; static bool listSaysOk, listDrag;
    /// <summary>A click in the list, or a wrong thing for a slot: said at the list's foot for a few seconds.</summary>
    static void ListSay(string t, bool ok) { listSays = t.ToUpperInvariant(); listSaid = NowMs; listSaysOk = ok; }
    static void DrawRecipeList(Screen s, List<RecipeRow> rows, double x, double y, double h, double k)
    {
        Rect(x - 2, y - 2, ListW * k + 4, h + 4, .55f, .55f, .6f, 1); Rect(x, y, ListW * k, h, .13f, .13f, .16f, .97f); Text($"RECIPES ({rows.Count})", x + 5 * k, y + 4 * k, k * .7, .9f, .85f, .5f);
        double top = y + 13 * k, foot = 11 * k, view = h - 13 * k - foot; int n = rows.Count; var tall = rows.Select(r => RowTall(r) * k).ToArray();
        int most = n; for (double sum = 0; most > 0 && sum + tall[most - 1] <= view; most--) sum += tall[most - 1]; s.ListTop = Math.Clamp(s.ListTop, 0, most); // (the last ones fill it)
        if (In(x, y, ListW * k, h) && scroll != 0) { s.ListTop = Math.Clamp(s.ListTop - Math.Sign(scroll), 0, most); scroll = 0; }
        double right = ListW - 4;
        if (most > 0)
        {
            right -= 6; double bx = x + (ListW - 7) * k, bw = 4 * k; Rect(bx, top, bw, view, .08f, .08f, .1f, 1); if (clicked && In(bx - 2 * k, top, bw + 4 * k, view)) { listDrag = true; clicked = false; } if (!down) listDrag = false;
            if (listDrag) s.ListTop = Math.Clamp((int)Math.Round((my - top) / view * (most + 1) - .5), 0, most); double th = view / (most + 1); Rect(bx, top + s.ListTop * th, bw, th, .62f, .62f, .68f, 1);
        }
        var work = Working(s); double cy = top;
        for (int i = s.ListTop; i < n && cy + tall[i] <= top + view + .5; cy += tall[i], i++)
        {
            var row = rows[i]; var r = row.Same.FirstOrDefault(q => CanMake(s, q)) ?? row.Now; bool can = CanMake(s, r), hv = In(x + 3 * k, cy, (right - 3) * k, tall[i] - k), on = work != null && row.Same.Contains(work); double rw = (right - 3) * k, rh = tall[i] - 1.5 * k;
            if (on) Rect(x + 3 * k - 1, cy - 1, rw + 2, rh + 2, .9f, .7f, .2f, 1); float c = hv ? .3f : can ? .23f : .17f; Rect(x + 3 * k, cy, rw, rh, c, c, c + .03f, 1);
            // what goes in, an arrow, what comes out
            double cx = x + 5 * k, ic = 16 * k; void Thing(int item, int count, bool dim) { ItemIcon(new ItemStack(item, count), cx, cy + 1.5 * k, ic); if (dim) Rect(cx, cy + 1.5 * k, ic, ic, c, c, c + .03f, .55f); if (In(cx, cy, ic, ic + 2 * k)) hotItem = item; cx += ic + 2 * k; }
            foreach (var (item, count) in r.In) Thing(item, count, Have(s, item) < count); cx += k; Text(">", cx, cy + 6 * k, k * 1.1, .85f, .85f, .9f); cx += 9 * k; foreach (var (item, count) in r.Out) Thing(item, count, false);
            void Line(string t, int nr, float cr, float cg, float cb) { double ts = k * .55, wide = rw - 5 * k; if (TextW(t, ts) > wide) ts *= wide / TextW(t, ts); Text(t, x + 5 * k, cy + (RowH + nr * LineH) * k, ts, cr, cg, cb); }
            Line(RowText(s, r), 0, .72f, .75f, .8f); for (int b = 0; b < r.Better.Length; b++) Line("WITH " + r.Better[b].Extra, b + 1, .95f, .8f, .45f);
            if (hv) { recipeHover = (s, r); if (clicked) { clicked = false; Sounds.Ui("click"); LoadRow(s, row, shift); } }
        }
        bool say = NowMs - listSaid is >= 0 and < 3500 && listSays.Length > 0; string ft = say ? listSays : "CLICK: PUT ONE BATCH IN. SHIFT: ALL THERE IS"; double fs2 = k * .55, fw = (ListW - 8) * k; if (TextW(ft, fs2) > fw) fs2 *= fw / TextW(ft, fs2);
        Text(ft, x + 5 * k, y + h - 8 * k, fs2, say ? listSaysOk ? .5f : 1 : .6f, say ? listSaysOk ? .93f : .5f : .62f, say ? listSaysOk ? .58f : .45f : .68f);
    }
    /// <summary>A click on a line: the parts for a batch go in (with its extra, when one has that too), and it says what came of it.</summary>
    static void LoadRow(Screen s, RecipeRow row, bool many)
    {
        var input = s.Entity.Inv("input"); int In1(int item) => input.Where(x => x is { IsEmpty: false } && x.Item == item).Sum(x => x.Count); int Next(ProcRecipe q) => q.In.Min(i => In1(i.item) / i.count) + 1; bool More(ProcRecipe q) => q.In.All(i => Have(s, i.item) >= i.count * Next(q));
        var r = row.Same.FirstOrDefault(More) ?? row.Same.FirstOrDefault(q => q.In.Any(i => Have(s, i.item) > 0)) ?? row.Same[0];
        string Name(int i) => GameAssets.ItemReg.Get(i)?.Name ?? "?"; int next = Next(r);
        var lack = r.In.Where(i => Have(s, i.item) < i.count * next).Select(i => $"{i.count * next - Have(s, i.item)} {Name(i.item)}").ToList(); if (lack.Count > 0) { ListSay("Missing: " + string.Join(", ", lack), false); return; } // (nothing goes in for half a batch)
        int batches = LoadBatches(s, r, many); foreach (var b in r.Better) if (b.ExtraItem > 0 && batches > 0 && In1(b.ExtraItem) is var had) LoadItem(s, b.ExtraItem, b.In.First(i => i.item == b.ExtraItem).count * (Next(r) - 1) - had); // (its extra with it, as far as there is some)
        if (batches > 0) { ListSay(batches == 1 ? "One batch is in" : $"{batches} batches are in", true); return; }
        ListSay(next > 1 ? "It is full" : "No room: something else is in it", false);
    }
    /// <summary>Self-test hooks: how many lines are beside the open window; a click on the line that makes this (shift: as many as there are): what it says; what a line says under its pictures.</summary>
    public static int TestRows() => screen == null ? 0 : RowsOf(screen)?.Count ?? 0;
    public static string TestRow(string makes, string of, bool many = false)
    {
        if (screen == null || RowsOf(screen)?.FirstOrDefault(q => q.Same.Any(p => p.In.Any(i => GameAssets.ItemReg.Get(i.item)?.IdName == of) && p.Out.Any(o => GameAssets.ItemReg.Get(o.item)?.IdName == makes))) is not { } row) return null; LoadRow(screen, row, many); return listSays;
    }
    public static string TestRowText(string makes, string of) => screen == null ? null : RowsOf(screen)?.SelectMany(q => q.Same).FirstOrDefault(p => p.In.Any(i => GameAssets.ItemReg.Get(i.item)?.IdName == of) && p.Out.Any(o => GameAssets.ItemReg.Get(o.item)?.IdName == makes)) is { } r ? string.Join(" | ", r.Better.Select(b => "WITH " + b.Extra).Prepend(RowText(screen, r))) : null;
}
