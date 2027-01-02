using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace CubePlanet;

/// <summary>
/// The tech tree and the guide (a key of its own, a button in the inventory and in the menu; with the mouse on a thing in any window the key opens that thing's page). TECH TREE: every thing there is, in the steps in which one gets to it
/// (<see cref="TechTree"/>); under the mouse, all it takes and what it leads to. ALL THINGS: a page for each: what it is for, how to get it, what is made of it; every thing on it is a way to its own page. In survival both show what one
/// has had. They only tell when they are opened: nothing of them is ever on the screen while one plays.
/// </summary>
public static partial class UI
{
    public static bool guideOpen; static bool gdTree = true, gdTyping, gdDrag, gdSeek; static int gdItem, gdPin, gdGroup, gdHot; static string gdFind = "", gdListFor; static double gdTop, gdListTop; static readonly List<int> gdBack = new(); static List<ItemDefinition> gdList = new();
    static double GL => -mox / mk; static double GT => -moy / mk; static double GW2 => W / mk; static double GH2 => H / mk;
    static string gdTip;

    /// <summary>Opens it: the page of a thing, or where one was last.</summary>
    public static void OpenGuide(int item = 0) { guideOpen = true; gdTyping = false; dragged = false; searchFocus = recipeSearchFocus = false; if (item > 0) { gdTree = false; GuideGo(item); } }
    public static void CloseGuide() { guideOpen = false; gdTyping = false; }
    /// <summary>The key: open, with the thing under the mouse, or shut.</summary>
    public static void ToggleGuide() { if (guideOpen) CloseGuide(); else OpenGuide(invOpen ? hotItem : 0); }
    /// <summary>The thing under the mouse in the open window (0: none).</summary>
    static int hotItem;
    static void GuideGo(int item) { if (item <= 0 || GameAssets.ItemReg.Get(item) == null) return; if (gdItem > 0 && gdItem != item) { gdBack.Add(gdItem); if (gdBack.Count > 60) gdBack.RemoveAt(0); } gdItem = item; gdTop = 0; gdSeek = true; }
    static void GuideBack() { if (gdBack.Count == 0) return; gdItem = gdBack[^1]; gdBack.RemoveAt(gdBack.Count - 1); gdTop = 0; gdSeek = true; }
    public static void GuideChar(char c) { if (!gdTyping || gdFind.Length >= 24 || !(char.IsLetterOrDigit(c) || c is ' ' or '-' or '/')) return; gdFind += c; gdPin = 0; }
    /// <summary>The keys while it is open. True: it was for the guide.</summary>
    public static bool GuideKey(Keys raw, Keys key)
    {
        if (!guideOpen) return false; if (raw == Keys.Backspace) { if (gdTyping) { if (gdFind.Length > 0) gdFind = gdFind[..^1]; } else if (!gdTree) GuideBack(); return true; }
        if (raw is Keys.Enter or Keys.KeyPadEnter) { if (gdFind.Trim().Length > 0) { GuideList(); if (gdList.Count > 0) { gdTree = false; GuideGo(gdList[0].Id); } } gdTyping = false; return true; }
        if (raw == Keys.Escape) { if (gdTyping) gdTyping = false; else if (gdTree && gdPin > 0) gdPin = 0; else CloseGuide(); return true; }
        if (!gdTyping && key == Keys.H) CloseGuide(); return key != Keys.F11;
    }

    static bool GuideHit(ItemDefinition d) { string q = gdFind.Trim(); return (q.Length == 0 || d.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) && (gdGroup == 0 || ItemGroups.Of(d) == ItemGroups.Names[gdGroup]); }
    /// <summary>What is looked for, by name; a name that begins with the words first.</summary>
    static void GuideList() { string k = gdFind.Trim() + "|" + gdGroup; if (k == gdListFor && gdList.Count > 0) return; gdListFor = k; gdListTop = 0; gdList = GameAssets.ItemReg.All.Where(GuideHit).OrderBy(d => gdFind.Trim().Length > 0 && d.Name.StartsWith(gdFind.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList(); }
    static void MIcon(int item, double x, double y, double s) => ItemIcon(new ItemStack(item, 1), X(x), Y(y), s * mk, false);
    static bool MClick(double x, double y, double w, double h) { if (!clicked || !MIn(x, y, w, h)) return false; clicked = false; Sounds.Ui("click"); return true; }
    static string NameOf(int item) => GameAssets.ItemReg.Get(item)?.Name.ToUpperInvariant() ?? "?";
    static string StepText(int item) { int s = TechTree.StepOf(item); return s < 0 ? "ONLY IN CREATIVE" : $"STEP {s + 1}: {TechTree.Of(s).Name.ToUpperInvariant()}"; }

    static void DrawGuide()
    {
        MenuScale(); mnAsking = false; gdTip = null; Rect(0, 0, W, H, .022f, .034f, .06f, 1); double l = GL + 20, y = GT + 14, w = GW2 - 40;
        if (MSmall("TECH TREE", l, y, 138, 34, mnGrey, gdTree)) gdTree = true; if (MSmall("ALL THINGS", l + 144, y, 138, 34, mnGrey, !gdTree)) gdTree = false;
        bool was = clicked; MField(null, gdFind, "look for a thing", gdTyping, l + 300, y, 300, () => gdTyping = true); if (was && clicked) gdTyping = false; if (gdFind.Length > 0 && MSmall("X", l + 604, y, 34, 34, mnGrey)) { gdFind = ""; gdPin = 0; }
        if (MSmall("CLOSE", l + w - 100, y, 100, 34, mnBlue)) { CloseGuide(); clicked = false; return; }
        // what things are for
        double gx = l, gap = 4, pad = Math.Max(8, (w - ItemGroups.Names.Sum(n => MWide(n)) - gap * (ItemGroups.Names.Length - 1)) / ItemGroups.Names.Length); for (int i = 0; i < ItemGroups.Names.Length; i++) { double bw = MWide(ItemGroups.Names[i]) + pad; if (MSmall(ItemGroups.Names[i], gx, y + 42, bw, 28, mnGrey, gdGroup == i)) { gdGroup = i; gdPin = 0; } gx += bw + gap; }
        if (gdTree) DrawTree(l, GT + 94, w, GH2 - 94 - 12); else DrawThings(l, GT + 94, w, GH2 - 94 - 12);
        if (gdTip != null) { double tw = TextW(gdTip, mF) + 12 * mk, th = GH * mF + 10 * mk, tx = Math.Clamp(mx + 14, 0, Math.Max(0, W - tw)), ty = my - th - 4 < 0 ? my + 20 : my - th - 4; Rect(tx - 1, ty - 1, tw + 2, th + 2, .4f, .6f, .8f, 1); Rect(tx, ty, tw, th, .03f, .05f, .09f, 1); Text(gdTip, tx + 6 * mk, ty + 5 * mk, mF); }
        clicked = false; rclicked = false; scroll = 0;
    }

    // ---------- the tree ----------
    const double TreeHead = 62, TreeFoot = 124;
    static (int w, int h, int n, double cell, double[] x, double[] wide, int[] cols, int[][] items) tl;
    /// <summary>The columns, a step each, as big as the window lets them be: the cells' size, where each column begins, what is in it (what opens a step first, then by what it is for).</summary>
    static void TreeLayout(double w, double h)
    {
        int n = TechTree.Count; if (tl.w == W && tl.h == H && tl.n == GameAssets.ItemReg.All.Count) return; const double Gap = 18; var keys = Enumerable.Range(0, n).SelectMany(s => TechTree.Of(s).Opens).ToHashSet();
        var items = Enumerable.Range(0, n).Select(s => TechTree.In(s).OrderBy(i => keys.Contains(i) ? 0 : 1).ThenBy(i => Array.IndexOf(ItemGroups.Names, ItemGroups.Of(GameAssets.ItemReg.Get(i)))).ThenBy(i => i).ToArray()).ToArray();
        var least = Enumerable.Range(0, n).Select(s => TechTree.Of(s).Name.ToUpperInvariant().Split(' ').Max(t => MWide(t)) + 10).ToArray(); double cell = 12; var cols = new int[n]; var wide = new double[n];
        for (double c = 64; c >= 12; c -= .5) { int rows = Math.Max(1, (int)((h - 6) / c)); for (int s = 0; s < n; s++) { cols[s] = Math.Max(1, Math.Max((items[s].Length + rows - 1) / rows, Math.Min(items[s].Length, (int)(least[s] / c)))); wide[s] = Math.Max(least[s], cols[s] * c + 6); } cell = c; if (wide.Sum() + Gap * (n - 1) <= w) break; }
        double more = Math.Max(0, w - wide.Sum() - Gap * (n - 1)) / n; var x = new double[n]; double at = 0; for (int s = 0; s < n; s++) { wide[s] += more; cols[s] = Math.Max(cols[s], Math.Min(items[s].Length, (int)((wide[s] - 6) / cell))); x[s] = at; at += wide[s] + Gap; } tl = (W, H, GameAssets.ItemReg.All.Count, cell, x, wide, cols, items);
    }
    static void DrawTree(double l, double t, double w, double h)
    {
        double foot = t + h - TreeFoot, top = t + TreeHead, tall = foot - top - 10; TreeLayout(w, tall); double c = tl.cell; int n = tl.x.Length; bool sur = GameMode.Survival; var place = new Dictionary<int, (double x, double y)>(); int over = 0, head = -1;
        for (int s = 0; s < n; s++) for (int i = 0; i < tl.items[s].Length; i++) { double x = l + tl.x[s] + (tl.wide[s] - tl.cols[s] * c) / 2 + i % tl.cols[s] * c, y = top + 3 + i / tl.cols[s] * c; place[tl.items[s][i]] = (x, y); if (MIn(x, y, c, c)) over = tl.items[s][i]; }
        if (over > 0 && clicked) { clicked = false; Sounds.Ui("click"); if (gdPin == over) { gdTree = false; GuideGo(over); return; } gdPin = over; } else if (clicked && MIn(l, t, w, foot - t)) { clicked = false; gdPin = 0; }
        gdHot = over; int focus = gdPin > 0 ? gdPin : over; if (!place.ContainsKey(focus)) focus = 0; var need = focus > 0 ? TechTree.TakesAll(focus) : null; var next = focus > 0 ? TechTree.LeadsTo(focus) : null; bool looking = gdFind.Trim().Length > 0 || gdGroup > 0;
        // the steps
        for (int s = 0; s < n; s++)
        {
            double x = l + tl.x[s], ww = tl.wide[s]; var st = TechTree.Of(s); bool hov = over == 0 && MIn(x, t, ww, TreeHead); if (hov) head = s; MRect(x, t, ww, foot - t - 6, .1f, .15f, .24f, hov ? .75f : .45f); MRect(x, t, ww, 2, mnGold.R, mnGold.G, mnGold.B, .7f);
            MText((s + 1).ToString(), x + ww / 2, t + 7, mnGold, 0, 0); var ls = Wrap(st.Name.ToUpperInvariant(), Math.Max(3, (int)(ww * mk / (GW * mF)))); for (int i = 0; i < Math.Min(2, ls.Count); i++) MText(ls[i], x + ww / 2, t + (ls.Count == 1 ? 32 : 25 + i * 17), cWhite, 0, 0); if (s < n - 1) MText(">", x + ww + 9, t + 26, mnGold, 0, 0);
            if (sur) { int had = tl.items[s].Count(GameMode.Had.Contains); MRect(x, t + TreeHead - 4, ww, 3, 1, 1, 1, .1f); MRect(x, t + TreeHead - 4, ww * had / Math.Max(1, tl.items[s].Length), 3, mnGreen.R, mnGreen.G, mnGreen.B, .9f); }
        }
        // what opens the next step: a line to it
        void Join(int a, double x1, double y1, Col k, float al, double wd) { if (!place.TryGetValue(a, out var p)) return; Line(X(p.x + c / 2), Y(p.y + c / 2), X(x1), Y(y1), Math.Max(1, wd * mk), k.R, k.G, k.B, al); }
        for (int s = 0; s < n; s++) foreach (int o in TechTree.Of(s).Opens) if (place.TryGetValue(o, out var p)) { if (focus == 0 && !looking) Join(o, l + tl.x[s] + 2, t + TreeHead - 8, mnGold, .4f, 1.5); }
        foreach (var (i, p) in place)
        {
            var d = GameAssets.ItemReg.Get(i); bool lit = focus > 0 ? i == focus || need.Contains(i) || next.Contains(i) : !looking || GuideHit(d), had = !sur || GameMode.Had.Contains(i); double q = c - 2;
            if (focus > 0 && lit) { var k = i == focus ? cWhite : need.Contains(i) ? mnBlue : mnGreen; MRect(p.x, p.y, c, c, k.R, k.G, k.B, i == focus ? .95f : .75f); MRect(p.x + 1.5, p.y + 1.5, c - 3, c - 3, .05f, .08f, .14f, 1); } else if (tl.items.Length > 0 && IsKey(i)) { MRect(p.x, p.y, c, c, mnGold.R, mnGold.G, mnGold.B, .85f); MRect(p.x + 1.5, p.y + 1.5, c - 3, c - 3, .07f, .1f, .16f, 1); }
            MIcon(i, p.x + 1.5, p.y + 1.5, c - 3); if (!lit) MRect(p.x, p.y, c, c, .055f, .08f, .13f, .82f); else if (!had && focus == 0) MRect(p.x + 1, p.y + 1, q, q, .055f, .08f, .13f, .4f); if (sur && had) MRect(p.x + 2, p.y + c - 4, c - 4, 2.5, mnGreen.R, mnGreen.G, mnGreen.B, 1);
        }
        // how it hangs together: from what it takes, and from what those take
        if (focus > 0) { foreach (int i in need.Append(focus)) foreach (int j in TechTree.Takes(i)) if (place.TryGetValue(i, out var p)) Join(j, p.x + c / 2, p.y + c / 2, mnBlue, i == focus ? .85f : .22f, i == focus ? 2 : 1); }
        if (over > 0 && over != focus) gdTip = NameOf(over); TreeText(l, foot, w, TreeFoot - 6, focus, head);
    }
    static HashSet<int> gdKeys; static int gdKeysOf; static bool IsKey(int item) { if (gdKeys == null || gdKeysOf != TechTree.Count) { gdKeysOf = TechTree.Count; gdKeys = Enumerable.Range(0, gdKeysOf).SelectMany(s => TechTree.Of(s).Opens).ToHashSet(); } return gdKeys.Contains(item); }
    /// <summary>Under the tree: what the mouse is on, or how to read it.</summary>
    static void TreeText(double l, double y, double w, double h, int focus, int head)
    {
        MRect(l, y, w, h, .05f, .08f, .14f, 1); MRect(l, y, w, 2, mnBlue.R, mnBlue.G, mnBlue.B, .7f); double x = l + 14; List<string> Lines(string t, double wide) => Wrap(t.ToUpperInvariant(), (int)(wide * mk / (GW * mF)));
        if (focus > 0)
        {
            var d = GameAssets.ItemReg.Get(focus); MIcon(focus, x, y + 14, 64); double half = w * .5; MText(NameOf(focus), x + 80, y + 12, cWhite, 0, -1, half - 90); MText(StepText(focus), x + 80, y + 32, mnGold, 0, -1, half - 90); var ls = Lines(d.About, half - 96); for (int i = 0; i < Math.Min(3, ls.Count); i++) MText(ls[i], x + 80, y + 54 + i * 18, mnGrey);
            double rx = l + half + 10, rw = w - half - 24; var ways = TechTree.Makes(focus); bool pinned = gdPin == focus;
            if (ways.Count > 0) { var way = ways[0]; MText(WayAt(way), rx, y + 12, mnBlue, 0, -1, rw - 150); double cx = rx, cy = y + 34; foreach (var (item, label) in Takes(way)) { double cw = ChipW(label); if (cx + cw > rx + rw) { cx = rx; cy += 28; if (cy > y + h - 24) break; } Chip(item, label, cx, cy, false); cx += cw + 4; } }
            else { var fs1 = Lines(d.Found.Length > 0 ? "Found: " + d.Found : "It can't be made", rw - (pinned ? 150 : 0)); for (int i = 0; i < Math.Min(4, fs1.Count); i++) MText(fs1[i], rx, y + 12 + i * 20, cWhite); }
            if (pinned && MSmall("ITS PAGE", l + w - 138, y + 8, 128, 26, mnBlue)) { gdTree = false; GuideGo(focus); } return;
        }
        if (head >= 0)
        {
            var s = TechTree.Of(head); var all = TechTree.In(head); MText($"STEP {head + 1}: {s.Name.ToUpperInvariant()}", x, y + 14, mnGold); var ls = Lines(s.About, w - 28); for (int i = 0; i < Math.Min(2, ls.Count); i++) MText(ls[i], x, y + 38 + i * 20, cWhite); string t = $"{all.Count} THINGS" + (GameMode.Survival ? $", YOU HAVE HAD {all.Count(GameMode.Had.Contains)}" : "");
            if (s.Opens.Length > 0) t += ". IT BEGINS WITH: " + string.Join(", ", s.Opens.Select(NameOf)); var tls = Lines(t, w - 28); for (int i = 0; i < Math.Min(2, tls.Count); i++) MText(tls[i], x, y + 80 + i * 18, mnGrey); return;
        }
        MText("EVERYTHING THERE IS, FROM BARE HANDS ON THE LEFT TO OTHER WORLDS ON THE RIGHT", x, y + 14, cWhite, 0, -1, w - 28); MRect(x, y + 40, 14, 14, mnGold.R, mnGold.G, mnGold.B, 1); MText("OPENS A NEW STEP", x + 22, y + 43, mnGrey); MRect(x + 240, y + 40, 14, 14, mnBlue.R, mnBlue.G, mnBlue.B, 1); MText("WHAT IT TAKES", x + 262, y + 43, mnGrey); MRect(x + 450, y + 40, 14, 14, mnGreen.R, mnGreen.G, mnGreen.B, 1); MText("WHAT IT LEADS TO", x + 472, y + 43, mnGrey);
        if (GameMode.Survival) { MRect(x + 700, y + 50, 18, 3, mnGreen.R, mnGreen.G, mnGreen.B, 1); MText("YOU HAVE HAD IT", x + 726, y + 43, mnGrey); } MText("POINT AT A THING TO SEE BOTH. CLICK: HOLD IT. CLICK AGAIN: ITS PAGE", x, y + 72, mnGrey, 0, -1, w - 28);
    }

    // ---------- a thing's page ----------
    static string WayAt(TechTree.Way w) => (w.Station == 0 ? "BY HAND" : "AT THE " + NameOf(w.Station)) + (w.Time > 0 ? $", {w.Time:0.#} S" : "") + (w.Power ? ", WITH POWER" : "");
    static string Many(double v) => v.ToString(v >= 10 ? "0.#" : "0.###", IC);
    static IEnumerable<(int item, string label)> Takes(TechTree.Way w) => w.In.Select(n => (TechTree.First(n), $"{n.Count} {n.Name.ToUpperInvariant()}")).Concat(w.More.Length > 0 ? new[] { (0, "+ " + w.More.ToUpperInvariant()) } : Array.Empty<(int, string)>());
    static double ChipW(string label) => 34 + MWide(label) + 10;
    /// <summary>A thing with its name, to click.</summary>
    static void Chip(int item, string label, double x, double y, bool goes = true)
    {
        double w = item > 0 ? ChipW(label) : MWide(label) + 14; bool hov = goes && item > 0 && MIn(x, y, w, 26); MRect(x, y, w, 26, .12f, .19f, .3f, hov ? 1 : .6f); bool lack = GameMode.Survival && item > 0 && !GameMode.Had.Contains(item); if (item > 0) MIcon(item, x + 4, y + 1, 24); MText(label, x + (item > 0 ? 32 : 7), y + 6, hov ? cWhite : lack ? new Col(.72f, .77f, .84f) : new Col(.9f, .94f, 1)); if (goes && item > 0 && MClick(x, y, w, 26)) GuideGo(item);
    }
    /// <summary>Where one gets it, in a word or two: the stations and machines that make it (the one the tree goes by first), by hand, or nature.</summary>
    static string MadeAt(ItemDefinition d) { var w = TechTree.Makes(d.Id); return string.Join(", ", (d.Found.Length > 0 ? new[] { "FOUND IN NATURE" } : Array.Empty<string>()).Concat(w.Select(q => q.Station == 0 ? "BY HAND" : NameOf(q.Station))).Distinct().DefaultIfEmpty("ONLY IN CREATIVE")); }
    static void DrawThings(double l, double t, double w, double h)
    {
        // all of them, by name
        GuideList(); const double LW = 340, Row = 46; double view = h, all = gdList.Count * Row, most = Math.Max(0, all - view); MRect(l, t, LW, h, .05f, .08f, .14f, 1); if (gdItem == 0 && gdList.Count > 0) gdItem = GameAssets.ItemReg.Has("workbench") ? GameAssets.ItemReg.Id("workbench") : gdList[0].Id;
        if (gdSeek) { gdSeek = false; int k = gdList.FindIndex(q => q.Id == gdItem); if (k >= 0 && (k * Row < gdListTop || (k + 1) * Row > gdListTop + view)) gdListTop = k * Row - view / 2; } // (the thing whose page it is, in sight)
        if (MIn(l, t, LW, h) && scroll != 0) { gdListTop -= scroll * Row * 3; scroll = 0; } if (most > 0) { double bh = Math.Max(30, view * view / all), bx = l + LW - 10; if (clicked && MIn(bx - 4, t, 14, view)) { gdDrag = true; clicked = false; } if (!down) gdDrag = false; if (gdDrag) gdListTop = ((my - moy) / mk - t - bh / 2) / (view - bh) * most; gdListTop = Math.Clamp(gdListTop, 0, most); MRect(bx, t, 6, view, 1, 1, 1, .07f); MRect(bx, t + (view - bh) * gdListTop / most, 6, bh, mnBlue.R, mnBlue.G, mnBlue.B, gdDrag ? 1 : .6f); } else gdListTop = 0;
        if (gdList.Count == 0) MText("NOTHING IS CALLED THAT", l + LW / 2, t + 30, mnGrey, 0, 0); int first = (int)Math.Round(gdListTop / Row); for (int i = first; i < gdList.Count && (i - first + 1) * Row <= view; i++)
        {
            var d = gdList[i]; double y = t + (i - first) * Row; bool on = d.Id == gdItem, hov = MIn(l, y, LW - 14, Row); if (on) MRect(l, y, LW - 14, Row - 1, .13f, .36f, .58f, .95f); else if (hov) MRect(l, y, LW - 14, Row - 1, .1f, .16f, .26f, 1); MIcon(d.Id, l + 8, y + 7, 30); MText(d.Name.ToUpperInvariant(), l + 46, y + 5, on || hov ? cWhite : new Col(.82f, .88f, .95f), 0, -1, LW - 66); MText(MadeAt(d), l + 46, y + 25, on ? new Col(.75f, .87f, 1) : mnGrey, 0, -1, LW - 66);
            if (GameMode.Survival && GameMode.Had.Contains(d.Id)) MRect(l, y + 3, 3, Row - 7, mnGreen.R, mnGreen.G, mnGreen.B, 1); if (hov && MClick(l, y, LW - 14, Row)) GuideGo(d.Id);
        }
        if (gdItem > 0) DrawThing(gdItem, l + LW + 20, t, w - LW - 20, h);
    }
    /// <summary>What there is to know about a thing in numbers.</summary>
    static List<(string k, string v)> Facts(ItemDefinition d)
    {
        var l = new List<(string, string)> { ("WEIGHS", CubePlanet.Mass.Text(CubePlanet.Mass.OfItem(d.Id))) }; int id = d.PlacesBlockId; if (d.FuelTime > 0) l.Add(("BURNS IN A FURNACE", $"{d.FuelTime:0.#} S")); if (d.ToolKind.Length > 0) l.Add(("AS FAST AS A HAND", $"{d.ToolSpeed:0.#} TIMES")); if (ItemState.Most(d) is > 0 and var uses) l.Add(("LASTS", d.ToolKind.Length > 0 ? $"{uses} BLOCKS" : $"{uses} USES")); if (Repair.Text(d) is { Length: > 0 } mend) l.Add(("MENDED WITH", mend.ToUpperInvariant())); if (id <= 0) return l; var b = DEFS[id];
        if (b.Hardness > 0 && !Blocks.LIQ[id]) { l.Add(("BREAKS BY HAND", b.Needs > 0 ? "NO" : $"IN {Many(Math.Round(b.Hardness * Digging.HandSeconds, 1))} S")); if (b.Tool.Length > 0) l.Add((b.Needs > 0 ? "IT NEEDS" : "QUICKER WITH", b.Needs > 0 ? $"{(b.Needs == 2 ? "AN" : "A")} {Digging.Grades[b.Needs]} {b.Tool}".ToUpperInvariant() : $"{(b.Tool == "axe" ? "AN" : "A")} {b.Tool}".ToUpperInvariant())); }
        bool wild = ItemGroups.Of(d) == "NATURE" || Blocks.LIQ[id]; if (!wild && b.Airtight && GasRooms.Rating(id) is > 0 and var bar) l.Add(("HOLDS", $"{bar:0.#} BAR")); if (DefinitionFile.Num(b.Json, "properties.definition.light_level") is > 0 and var lum) l.Add(("LIGHT", $"{lum:0} OF 15")); if (!wild && DefinitionFile.Num(b.Json, "properties.definition.heat.limit") is > 0 and var hot) l.Add(("STANDS HEAT UP TO", $"{hot - 273:0} C"));
        if (b.Vessel?.Engine != null) { double N(string k) => DefinitionFile.Num(b.Json, "properties.definition.engine." + k); string S1(string k) => DefinitionFile.Str(b.Json, "properties.definition.engine." + k).Replace('_', ' ').Replace("liquid ", "").ToUpperInvariant(); double f = Math.Max(N("thrust_vac"), N("thrust")); l.Add(("PUSHES", f >= 1000 ? $"{f / 1000:#,0.#} KN" : $"{f:0} N")); l.Add(("PROPELLANT", S1("fuel") + (S1("oxidizer").Length > 0 ? " AND " + S1("oxidizer") : ""))); }
        return l;
    }
    static void DrawThing(int item, double x, double t, double w, double h)
    {
        var d = GameAssets.ItemReg.Get(item); MRect(x, t, w, h, .05f, .08f, .14f, 1); double L = x + 18, ww = w - 48; var rows = new List<(double h, Action<double> draw)>(); void Add(double hh, Action<double> a) => rows.Add((hh, a)); void Say(string s, Col c) { foreach (string q in Wrap(s.ToUpperInvariant(), (int)(ww * mk / (GW * mF)))) Add(20, y => MText(q, L, y, c)); } void Head(string s) { Add(12, _ => { }); Add(26, y => { MText(s, L, y + 2, mnGold); MRect(L, y + 20, ww, 1, mnGold.R, mnGold.G, mnGold.B, .3f); }); }
        void Flow(IEnumerable<(int item, string label)> of, string before) { var line = new List<(int, string, double)>(); double at = before.Length > 0 ? MWide(before) + 10 : 0; string b0 = before; void Out() { if (line.Count == 0) return; var q = line.ToArray(); string b1 = b0; b0 = ""; Add(30, y => { if (b1.Length > 0) MText(b1, L, y + 7, mnGrey); foreach (var (i, s, cx) in q) Chip(i, s, L + cx, y); }); line.Clear(); } foreach (var (i, s) in of) { double cw = i > 0 ? ChipW(s) : MWide(s) + 14; if (at + cw > ww && line.Count > 0) { Out(); at = 0; } line.Add((i, s, at)); at += cw + 5; } Out(); }
        void Grid(IEnumerable<int> of) { const double C = 42; int per = Math.Max(1, (int)(ww / C)); var l = of.ToArray(); for (int i = 0; i < l.Length; i += per) { var q = l.Skip(i).Take(per).ToArray(); Add(C, y => { for (int k = 0; k < q.Length; k++) { double cx = L + k * C; bool hov = MIn(cx, y, C - 3, C - 3); MRect(cx, y, C - 3, C - 3, .12f, .19f, .3f, hov ? 1 : .5f); MIcon(q[k], cx + 3, y + 3, C - 9); if (hov) { gdTip = NameOf(q[k]); if (MClick(cx, y, C - 3, C - 3)) GuideGo(q[k]); } } }); } }
        Add(92, y => { MIcon(item, L, y + 6, 76); MText(d.Name.ToUpperInvariant(), L + 94, y + 6, cWhite, 1, -1, ww - 94 - 260); MText($"{ItemGroups.Of(d)}, {StepText(item)}", L + 94, y + 40, mnGold, 0, -1, ww - 94); if (GameMode.Survival) MText(GameMode.Had.Contains(item) ? "YOU HAVE HAD IT" : "YOU HAVE NOT HAD IT YET", L + 94, y + 62, GameMode.Had.Contains(item) ? mnGreen : mnGrey); });
        Say(d.About, cWhite); Add(8, _ => { }); var facts = Facts(d); for (int i = 0; i < facts.Count; i += 2) { var a = facts[i]; var b = i + 1 < facts.Count ? facts[i + 1] : default; double half = ww / 2; Add(20, y => { void One((string k, string v) f, double fx) { if (f.k == null) return; MText(f.k, fx, y, mnGrey); MText(f.v, fx + MWide(f.k) + 12, y, new Col(.85f, .92f, 1), 0, -1, half - MWide(f.k) - 24); } One(a, L); One(b, L + half); }); }
        Head("HOW TO GET IT"); if (d.Found.Length > 0) { Say(d.Found, cWhite); if (d.With.Length > 0) { Add(4, _ => { }); Flow(d.With.Select(GameAssets.ItemReg.Id).Select(i => (i, NameOf(i))), "YOU NEED"); } } var ways = TechTree.Makes(item); if (d.Found.Length == 0 && ways.Count == 0) Say("It is only in the creative window", mnGrey);
        foreach (var way in ways) { Add(6, _ => { }); Add(22, y => { double tx = L; if (way.Station > 0) { MIcon(way.Station, L, y - 3, 22); tx += 28; } bool hov = way.Station > 0 && MIn(L, y - 3, MWide(WayAt(way)) + 28, 22); MText(WayAt(way), tx, y + 2, hov ? cWhite : mnBlue, 0, -1, ww - 28); if (way.Station > 0 && MClick(L, y - 3, MWide(WayAt(way)) + 28, 22)) GuideGo(way.Station); }); Flow(Takes(way), "TAKES"); if (way.Out.Length > 1 || way.Out.Length == 1 && way.Out[0].count != 1 || way.More2.Length > 0) Flow(way.Out.Select(o => (o.item, $"{Many(o.count)} {NameOf(o.item)}")).Concat(way.More2.Length > 0 ? new[] { (0, "+ " + way.More2.ToUpperInvariant()) } : Array.Empty<(int, string)>()), "GIVES"); foreach (var (ei, et) in way.Extras) Flow(new[] { (ei, et) }, "BETTER WITH"); }
        var chain = TechTree.TakesAll(item); if (chain.Count > TechTree.Takes(item).Count) { Head($"ALL IT TAKES, FROM THE BEGINNING: {chain.Count} THINGS"); Grid(chain.OrderBy(TechTree.Rank)); }
        var at = TechTree.At(item).SelectMany(q => q.Out.Select(o => o.item)).Distinct().ToList(); if (at.Count > 0) { Head($"WHAT IT MAKES: {at.Count} THINGS"); Grid(at); } var uses = TechTree.Uses(item).SelectMany(q => q.Out.Select(o => o.item)).Distinct().Where(i => i != item).ToList(); if (uses.Count > 0) { Head($"WHAT IS MADE OF IT: {uses.Count} THINGS"); Grid(uses); }
        // as far down as one has rolled; a row that is cut by the edge waits
        double all = rows.Sum(r => r.h) + 16, most = Math.Max(0, all - h); if (MIn(x, t, w, h) && scroll != 0) { gdTop -= scroll * 60; scroll = 0; } gdTop = Math.Clamp(gdTop, 0, most); double at0 = t + 8 - gdTop; foreach (var (rh, draw) in rows) { if (at0 >= t - .5 && at0 + rh <= t + h + .5) draw(at0); at0 += rh; if (gdItem != item) return; }
        if (most > 0) { double bh = Math.Max(30, h * h / all); MRect(x + w - 10, t, 6, h, 1, 1, 1, .07f); MRect(x + w - 10, t + (h - bh) * gdTop / most, 6, bh, mnBlue.R, mnBlue.G, mnBlue.B, .6f); if (down && MIn(x + w - 14, t, 14, h)) { gdTop = ((my - moy) / mk - t - bh / 2) / (h - bh) * most; clicked = false; } }
        if (TechTree.StepOf(item) >= 0 && MSmall("IN THE TREE", x + w - 168, t + 10, 144, 28, mnBlue)) { gdTree = true; gdPin = item; gdFind = ""; gdGroup = 0; } if (gdBack.Count > 0 && MSmall("< BACK", x + w - 168 - 100, t + 10, 92, 28, mnGrey)) GuideBack();
    }
    /// <summary>For tests: how far what was drawn last reaches, and dots to a step of the page's measure; where a thing lies in the tree (after a frame of it); can the screen write this?</summary>
    public static (double x0, double y0, double x1, double y1, double k) GuideBox() { double a = 1e9, b = 1e9, c = -1e9, d = -1e9; for (int i = 0; i < vs.Count; i += 10) { a = Math.Min(a, vs[i]); c = Math.Max(c, vs[i]); b = Math.Min(b, vs[i + 1]); d = Math.Max(d, vs[i + 1]); } return (a, b, c, d, mk); }
    public static (double x, double y) GuideSpot(int item) { for (int s = 0; s < tl.x.Length; s++) { int i = Array.IndexOf(tl.items[s], item); if (i >= 0) return (X(GL + 20 + tl.x[s] + (tl.wide[s] - tl.cols[s] * tl.cell) / 2 + (i % tl.cols[s] + .5) * tl.cell), Y(GT + 94 + TreeHead + 3 + (i / tl.cols[s] + .5) * tl.cell)); } return (-1, -1); }
    public static bool CanWrite(char c) => FONT.ContainsKey(c);
    /// <summary>For tests: a frame of it in a window of w x h, the mouse at (x, y).</summary>
    public static (bool tree, int item, int pin, int hot, double cell, int found) GuideFrame(int w, int h, double x = -1, double y = -1, bool click = false) { W = w; H = h; S = Math.Max(1, (int)Math.Round(h / 600.0)); vs.Clear(); (mx, my) = (x, y); clicked = click; down = click; DrawGuide(); (mx, my) = (-1, -1); clicked = down = false; GuideList(); return (gdTree, gdItem, gdPin, gdHot, tl.cell, gdList.Count); }
}
