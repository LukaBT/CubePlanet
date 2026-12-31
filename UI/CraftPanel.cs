namespace CubePlanet;

/// <summary>
/// What a <see cref="Progress"/> world shows: beside the inventory a list of what can be made (one row each: the thing, and what it takes, green when one has it), over it what to do next; and on the screen the bar of the block
/// one is breaking.
/// </summary>
public static partial class UI
{
    static BlockPos? craftAt; static double craftLook, craftTop, craftDrag = double.NaN; static HashSet<string> craftNear = new(); static string craftFor; static List<CraftRecipe> craftList = new(); static bool craftAll = true;
    static string StationName(string s) => s == "hand" ? "BY HAND" : GameAssets.BlockReg.Has(s) ? DEFS[GameAssets.BlockReg.Id(s)].Name.ToUpperInvariant() : s.ToUpperInvariant();
    static void DrawCraft(double x0, double y0, double pw, double ph, double k)
    {
        Rect(x0 - 2, y0 - 2, pw + 4, ph + 4, .55f, .55f, .6f, 1); Rect(x0, y0, pw, ph, .12f, .12f, .14f, .97f); double y = y0 + 4 * k, x = x0 + 4 * k, w = pw - 8 * k;
        if (NowMs - craftLook > 500) { craftLook = NowMs; var n = Crafting.Near(craftAt); if (!n.SetEquals(craftNear)) { craftNear = n; craftFor = null; } }
        // what to do next
        if (Progress.Next is { } next) { var ls = Wrap("NEXT: " + next, (int)((w - 6 * k) / (GW * k * .62))); double h = ls.Count * 8 * k * .75 + 6 * k; Rect(x, y, w, h, .3f, .24f, .06f, 1); for (int i = 0; i < ls.Count; i++) Text(ls[i], x + 3 * k, y + 3 * k + i * 8 * k * .75, k * .62, cWarn.R, cWarn.G, cWarn.B); y += h + 3 * k; }
        // looking for something; only what can be made now, or all
        double bw = 58 * k, sw = w - bw - 3 * k; bool over = In(x, y, sw, 10 * k); if (clicked && In(x0, y0, pw, ph)) { searchFocus = over; if (over) clicked = false; }
        Rect(x, y, sw, 10 * k, 1, 1, 1, searchFocus ? .22f : over ? .14f : .08f); bool typed = search.Length > 0 || searchFocus; Text(typed ? search + (searchFocus ? "_" : "") : "WHAT DO YOU WANT TO MAKE?", x + 3 * k, y + 2.4 * k, k * .65, typed ? 1f : .6f, typed ? 1f : .6f, typed ? 1f : .65f);
        if (PalButton(craftAll ? "SHOWING ALL" : "WHAT I CAN MAKE", x + sw + 3 * k, y, bw, 10 * k, k, !craftAll, cBlue)) { craftAll = !craftAll; craftFor = null; } y += 13 * k;
        string at = craftNear.Count <= 1 ? "" : string.Join(" + ", Crafting.Stations.Where(s => s != "hand" && craftNear.Contains(s)).Select(StationName)); Text(at.Length > 0 ? "BY HAND AND AT THE " + at : "BY HAND (MORE AT A WORKBENCH)", x, y, k * .6, .7f, .75f, .8f); y += 8 * k;
        // the list: put in order when it is opened or looked through, not at each click (it would jump under the mouse)
        string key = search + "|" + craftAll; if (craftFor != key) { craftFor = key; craftTop = 0; craftList = Crafting.Find(search, craftNear); if (!craftAll) craftList = craftList.Where(r => craftNear.Contains(r.Station) && Crafting.Can(r)).ToList(); }
        double rh = 19 * k, view = y0 + ph - 4 * k - y, all = craftList.Count * rh, most = Math.Max(0, all - view); if (craftList.Count == 0) { var ls = Wrap(search.Length > 0 ? "NOTHING IS CALLED THAT" : "NOTHING YET WITH WHAT IS IN YOUR POCKETS", (int)(w / (GW * k * .65))); for (int i = 0; i < ls.Count; i++) Text(ls[i], x, y + (4 + i * 8) * k, k * .65, .7f, .7f, .75f); }
        if (In(x0, y0, pw, ph) && scroll != 0) { craftTop -= scroll * rh; scroll = 0; }
        if (most > 0)
        {
            double bh = Math.Max(10 * k, view * view / all), bx = x0 + pw - 4 * k, by = y + (view - bh) * craftTop / most; if (clicked && In(bx - k, y, 5 * k, view)) { craftDrag = my >= by && my <= by + bh ? my - by : bh / 2; clicked = false; }
            if (!double.IsNaN(craftDrag)) { if (!down) craftDrag = double.NaN; else craftTop = (my - craftDrag - y) / (view - bh) * most; } craftTop = Math.Clamp(craftTop, 0, most); by = y + (view - bh) * craftTop / most; Rect(bx, y, 3 * k, view, 1, 1, 1, .1f); Rect(bx, by, 3 * k, bh, 1, 1, 1, .55f); w -= 3 * k;
        }
        else craftTop = 0;
        int shown = (int)(view / rh), first = (int)Math.Round(craftTop / rh); CraftRecipe tip = null; for (int i = first; i < Math.Min(craftList.Count, first + shown); i++)
        {
            var r = craftList[i]; double ry = y + (i - first) * rh, h = rh - 1.5 * k; bool here = craftNear.Contains(r.Station), can = here && Crafting.Can(r), hov = In(x, ry, w, h); if (hov) tip = r; float a = can ? 1 : .5f;
            Rect(x, ry, w, h, can ? .16f : .14f, can ? (hov ? .34f : .24f) : hov ? .19f : .15f, can ? .2f : .17f, 1); Rect(x, ry, 1.2 * k, h, can ? .4f : .35f, can ? .85f : .35f, can ? .5f : .4f, 1); ItemIcon(new ItemStack(r.Out, r.Count), x + 3 * k, ry + .75 * k, 16 * k); if (!can) Rect(x + 3 * k, ry + .75 * k, 16 * k, 16 * k, .14f, .15f, .17f, .45f);
            string name = GameAssets.ItemReg.Get(r.Out).Name.ToUpperInvariant() + (r.Count > 1 ? $" X{r.Count}" : ""); Text(name, x + 22 * k, ry + 2.5 * k, k * .68, a, a, a);
            // what it takes: how many of how many
            double px = x + 22 * k; foreach (var n in r.In) { int have = Crafting.Have(n); bool ok = have >= n.Count; string t = $"{n.Count} {n.Name.ToUpperInvariant()}"; var c = ok ? cGood : cBad; double tw = TextW(t, k * .55); if (px + tw > x + w - 2 * k) break; Text(t, px, ry + 10.5 * k, k * .55, c.R, c.G, c.B, here ? 1 : .75f); px += tw + 6 * k; }
            if (!here) { string s = "AT THE " + StationName(r.Station); Text(s, x + w - TextW(s, k * .55) - 3 * k, ry + 3 * k, k * .55, cWarn.R, cWarn.G, cWarn.B); }
            if (hov && clicked)
            {
                clicked = false; if (!here) { Note($"Stand at {(r.Station == "anvil" ? "an" : "a")} {DEFS[GameAssets.BlockReg.Id(r.Station)].Name.ToLowerInvariant()} to make this", 3); continue; }
                int most1 = shift ? Math.Max(1, GameAssets.ItemReg.Get(r.Out).StackSize / r.Count) : 1; Crafting.Make(r, most1, out string why); if (why != null) Note(why, 2);
            }
        }
        if (tip != null && (cursor == null || cursor.IsEmpty)) CraftTip(tip);
    }
    /// <summary>Under the mouse: how many of each one has, and how to make many.</summary>
    static void CraftTip(CraftRecipe r)
    {
        var l = r.In.Select(n => { int h = Crafting.Have(n); return ($"{n.Name}: {n.Count}, you have {h}", h >= n.Count); }).ToList(); l.Add(("Click: make it. Shift and click: a whole stack", true)); double ts = Math.Max(1, S * .8), lh = 9 * ts, tw = l.Max(q => TextW(q.Item1, ts)) + 8 * ts, th = l.Count * lh + 4 * ts, tx = Math.Min(mx + 14, W - tw - 4), ty = Math.Max(4, my - th - 6); Rect(tx, ty, tw, th, 0, 0, 0, .88f);
        for (int i = 0; i < l.Count; i++) { bool last = i == l.Count - 1; var c = last ? cDim : l[i].Item2 ? cGood : cBad; Text(l[i].Item1, tx + 4 * ts, ty + 3 * ts + i * lh, ts, c.R, c.G, c.B); }
    }

    /// <summary>In the middle of the screen how far one is with the block one breaks; over the hotbar what to do next, as long as there is something.</summary>
    static void DrawDigging()
    {
        if (!Progress.On || screen != null || settingsOpen || Pilot.Seated) return; if (Digging.Share is >= 0 and var q) { double w = 44 * S, h = 4 * S, x = (W - w) / 2, y = H / 2.0 + 14 * S; Rect(x - S, y - S, w + 2 * S, h + 2 * S, 0, 0, 0, .65f); Rect(x, y, w * q, h, 1, 1, 1, .95f); }
        if (toastT <= 0 && Progress.Next is { } next) { double sc = Math.Max(1, S * .8); var ls = Wrap("NEXT: " + next, (int)(W * .5 / (GW * sc))); for (int i = 0; i < ls.Count; i++) { double tw = TextW(ls[i], sc), y = H - 66 * S + (i - ls.Count) * 10 * sc; Rect((W - tw) / 2 - 4 * sc, y - 2 * sc, tw + 8 * sc, 10 * sc, 0, 0, 0, .5f); Text(ls[i], W / 2.0, y, sc, cWarn.R, cWarn.G, cWarn.B, 1, true); } }
    }
    /// <summary>Self-test hook: a click on what makes this (shift: a whole stack).</summary>
    public static bool TestCraft(string item, bool many = false) { craftNear = Crafting.Near(craftAt); var r = GameAssets.RecipeReg.Crafts.FirstOrDefault(c => GameAssets.ItemReg.Get(c.Out).IdName == item && craftNear.Contains(c.Station) && Crafting.Can(c)); return r != null && Crafting.Make(r, many ? 64 : 1, out _) > 0; }
}
