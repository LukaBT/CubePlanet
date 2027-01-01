using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// Windows built from ui_definitions.txt: "window" {width, height} and "widgets" (label, slot, slot_grid, progress_bar, ui_panel, number_input,
/// button), positions in UI units (1 unit = 2 * UI scale pixels). Label and button texts may hold placeholders "{block.key}" or
/// "{block.key:0.00}": the block's behaviour text for that key (BlockBehavior.UiText) or else its entity number, formatted.
/// number_input: {"key": "block.target", "min", "max", "step", "decimals", "unit", "size": {"width", "height"}}: click it and type the exact
/// value (Enter: set, Esc: cancel), or use its - / + ends or the mouse wheel (one step). button: {"text", "action", "size"}: action
/// "toggle:key" (0 / 1), "set:key=value", "cycle:key:n" (0 .. n-1); the value goes through BlockBehavior.UiSet. Slot storage: {"scope": "block", "key": "fuel"} / "slots[3]" (the opened block's entity inventory) or
/// "scope": "player" with "hotbar[i]" / "main[i]"; "accepts": "bucket": a slot only for items of that behaviour. A furnace's or machine's window has its recipes beside it by itself (RecipeList.cs); slot_grid uses "key_pattern" with {index} (plus optional "start_index"). Progress bars:
/// "current_from": "block.progress" and "max" or "max_from": "block.cook_time". Mouse: left click picks up / puts down / swaps a stack, right click
/// takes half / puts one, shift + left click moves a stack between the block and the player inventory. E opens the player inventory with the
/// creative item palette next to it.
/// </summary>
public static partial class UI
{
    sealed class Widget
    {
        public string Type; public double X, Y, W, H; public string Text;
        public ItemStack[] Store; public int Index; public bool OutputOnly, PlayerSlot;
        public string Current, MaxFrom; public double Max = 1; public bool Vertical; public float R = .95f, G = .55f, B = .15f;
        public string Id = "", Key = "", Action = "", Unit = ""; public double Min, Hi = 1e9, Step = 1; public int Decimals = 2;
        public int Cols = 1, Rows = 1, Scroll; public double Size = 18; /// <summary>A slot only for items of this behaviour ("bucket").</summary>
        public string Accepts = "";
    }
    sealed class Screen { public string Title; public double W, H; public readonly List<Widget> Widgets = new(); public BlockPos Pos; public int BlockId; public BlockEntity Entity; public bool Palette; public Func<bool> Alive; public int ListTop; }

    static Screen screen;
    /// <summary>The stack held by the mouse while a window is open.</summary>
    public static ItemStack cursor; /// <summary>It was picked up by the button that is still down: let go beside the window it is thrown away.</summary>
    static bool dragged;
    public static bool shift;
    public static bool invOpen => screen != null;
    static double paletteScroll;
    /// <summary>Text of the palette's search box and whether it takes the keyboard.</summary>
    public static string search = ""; public static bool searchFocus; static string lastSearch = "";
    /// <summary>Text of a recipe grid's search box and whether it takes the keyboard.</summary>
    public static string recipeSearch = ""; public static bool recipeSearchFocus; static bool gridDrag;

    /// <summary>The player's inventory; in a <see cref="GameMode"/> world with what can be made (CraftPanel.cs). station: the workbench or anvil one clicked.</summary>
    public static void OpenInventory(BlockPos? station = null)
    {
        settingsOpen = false; craftAt = station; craftLook = 0; craftFor = null; craftTop = 0; search = ""; searchFocus = false;
        screen = Build(GameAssets.UiReg.Get("player_inventory"), null, default, 0); screen.Palette = true;
    }
    public static void OpenBlockUi(string ui, BlockPos p, int id)
    {
        settingsOpen = false;
        var e = BlockStates.EntityOrNew(p, id);
        screen = Build(GameAssets.UiReg.Get(ui), e, p, id); recipeSearch = ""; recipeSearchFocus = false;
    }
    /// <summary>A block window for a block entity that is not in a planet cell (a chest on a vessel); alive: is the block still there.</summary>
    public static void OpenEntityUi(string ui, BlockEntity e, int id, Func<bool> alive)
    {
        settingsOpen = false;
        screen = Build(GameAssets.UiReg.Get(ui), e, default, id); screen.Alive = alive; recipeSearch = ""; recipeSearchFocus = false;
    }
    public static void CloseScreen()
    {
        if (cursor != null && !cursor.IsEmpty) { PlayerInventory.Add(cursor); if (GameMode.Survival && !cursor.IsEmpty) Entities.DropAt(new V3(C.x, C.y, C.z), new[] { cursor.Clone() }); } // (what does not fit: lost in creative, else on the ground)
        cursor = null; dragged = false; screen = null; searchFocus = false; numEdit = null; recipeSearchFocus = false; gridDrag = false; signEdit = null;
    }
    // ---------- writing on a sign: typing goes onto it (Enter: a new line, Backspace, Esc or E-less: Esc closes) ----------
    static BlockEntity signEdit;
    public static bool SignEditing => signEdit != null && screen != null;
    public static void OpenSign(BlockEntity e, int id)
    {
        settingsOpen = false; var at = e.Pos;
        screen = new Screen { Title = DEFS[id]?.Name ?? "Sign", W = 230, H = 112, Entity = e, Pos = at, BlockId = id, Alive = () => at.Id == id }; signEdit = e;
    }
    public static void SignChar(char c)
    {
        if (signEdit == null) return; c = char.ToUpperInvariant(c); if (!FONT.ContainsKey(c)) return;
        var t = signEdit.Text; int lineLen = t.Length - (t.LastIndexOf('\n') + 1); if (lineLen >= SignBehavior.MaxChars) return;
        signEdit.Text = t + c; SignBehavior.Changed(signEdit);
    }
    public static void SignBackspace() { if (signEdit is { } e && e.Text.Length > 0) { e.Text = e.Text[..^1]; SignBehavior.Changed(e); } }
    public static void SignNewLine() { if (signEdit is { } e && e.Text.Count(ch => ch == '\n') < SignBehavior.MaxLines - 1) { e.Text += "\n"; SignBehavior.Changed(e); } }
    public static void ToggleInventory() { if (screen != null) CloseScreen(); else OpenInventory(); }

    static Screen Build(UiRegistry.UiDefinition def, BlockEntity e, BlockPos p, int id)
    {
        var s = new Screen { Entity = e, Pos = p, BlockId = id, W = Num(def.Json, "window.width", 196), H = Num(def.Json, "window.height", 166) };
        s.Title = DEFS[id]?.Name ?? "Inventory";
        AddWidgets(s, def, 0, 0, 0);
        return s;
    }
    static void AddWidgets(Screen s, UiRegistry.UiDefinition def, double ox, double oy, int depth)
    {
        if (Get(def.Json, "widgets") is not { ValueKind: JsonValueKind.Array } ws) return;
        foreach (var w in ws.EnumerateArray())
        {
            string type = Str(w, "type"); double x = ox + Num(w, "position.x"), y = oy + Num(w, "position.y");
            switch (type)
            {
                case "label": s.Widgets.Add(new Widget { Type = type, Id = Str(w, "id_name"), X = x, Y = y, W = Num(w, "size.width"), Text = Str(w, "text") }); break;
                case "number_input":
                    s.Widgets.Add(new Widget { Type = type, Id = Str(w, "id_name"), X = x, Y = y, W = Num(w, "size.width", 70), H = Num(w, "size.height", 12), Key = KeyOf(Str(w, "key")), Min = Num(w, "min", 0), Hi = Num(w, "max", 1e9), Step = Num(w, "step", 1), Decimals = (int)Num(w, "decimals", 2), Unit = Str(w, "unit"), Text = Str(w, "name") });
                    break;
                case "button":
                    s.Widgets.Add(new Widget { Type = type, Id = Str(w, "id_name"), X = x, Y = y, W = Num(w, "size.width", 40), H = Num(w, "size.height", 12), Text = Str(w, "text"), Action = Str(w, "action") });
                    break;
                case "slot":
                    {
                        var (store, idx, pl) = Storage(s, Str(w, "storage.scope", "block"), Str(w, "storage.key"), 0);
                        s.Widgets.Add(new Widget { Type = "slot", X = x, Y = y, W = 18, H = 18, Store = store, Index = idx, PlayerSlot = pl, OutputOnly = Str(w, "mode") == "output_only", Text = Str(w, "name"), Accepts = Str(w, "accepts") });
                        break;
                    }
                case "slot_grid":
                    {
                        int rows = (int)Num(w, "rows", 1), cols = (int)Num(w, "columns", 1), start = (int)Num(w, "start_index"); double size = Num(w, "slot_size", 18);
                        string scope = Str(w, "storage.scope", "block"), pat = Str(w, "storage.key_pattern");
                        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                            {
                                var (store, idx, pl) = Storage(s, scope, pat, start + r * cols + c);
                                s.Widgets.Add(new Widget { Type = "slot", X = x + c * size, Y = y + r * size, W = 18, H = 18, Store = store, Index = idx, PlayerSlot = pl });
                            }
                        break;
                    }
                case "progress_bar":
                    s.Widgets.Add(new Widget { Type = type, X = x, Y = y, W = Num(w, "size.width", 24), H = Num(w, "size.height", 8), Current = Str(w, "current_from"), MaxFrom = Str(w, "max_from"), Max = Num(w, "max", 1), Vertical = Str(w, "orientation") == "vertical", Text = Str(w, "label") });
                    if (Get(w, "color") is { ValueKind: JsonValueKind.Array } col && col.GetArrayLength() >= 3) { var cw = s.Widgets[^1]; var cv = col.EnumerateArray().Select(v => (float)(v.GetDouble() / 255)).ToArray(); cw.R = cv[0]; cw.G = cv[1]; cw.B = cv[2]; }
                    break;
                case "recipe_grid":
                    {
                        int cols = Math.Max(1, (int)Num(w, "columns", 9)), rows = Math.Max(1, (int)Num(w, "rows", 4)); double size = Num(w, "slot_size", 18);
                        // a search box (GridSearchH) above the cells, a scrollbar (GridBarW) right of them
                        s.Widgets.Add(new Widget { Type = type, Id = Str(w, "id_name"), X = x, Y = y, W = cols * size + GridBarW, H = rows * size + GridSearchH, Cols = cols, Rows = rows, Size = size, Key = KeyOf(Str(w, "key", "block.recipe")) });
                        break;
                    }
                case "ui_panel":
                    if (depth < 4) AddWidgets(s, GameAssets.UiReg.Get(Str(w, "ui_id.namespace", "base") + ":" + Str(w, "ui_id.id_name")), x, y, depth + 1);
                    break;
            }
        }
    }
    /// <summary>Resolves a storage key ("fuel", "slots[{index}]", "hotbar[3]") to an inventory array + index.</summary>
    static (ItemStack[] store, int idx, bool player) Storage(Screen s, string scope, string key, int index)
    {
        key = key.Replace("{index}", index.ToString());
        if (key.StartsWith("inventory.")) key = key[10..]; // the editor's default "inventory.slot" form
        string name = key; int idx = 0; int b = key.IndexOf('[');
        if (b >= 0) { name = key[..b]; int.TryParse(key[(b + 1)..].TrimEnd(']'), out idx); }
        if (scope == "player") { var a = PlayerInventory.Slots(name); return (a, a != null && idx < a.Length ? idx : -1, true); }
        var inv = s.Entity?.Inv(name); return (inv, inv != null && idx < inv.Length ? idx : -1, false);
    }

    static double EntNum(BlockEntity e, string from) => from.StartsWith("block.") && e != null ? e.Num(from[6..]) : 0;
    static string KeyOf(string k) => k.StartsWith("block.") ? k[6..] : k;

    // ---------- placeholders, number boxes, buttons ----------
    static readonly System.Text.RegularExpressions.Regex Ph = new(@"\{block\.([A-Za-z0-9_:]+?)(?::([^}]+))?\}");
    /// <summary>Fills "{block.key}" / "{block.key:format}" with the behaviour's text or the entity's number.</summary>
    static string Fill(Screen s, string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0 || s.Entity == null) return text;
        return Ph.Replace(text, m =>
        {
            string key = m.Groups[1].Value, fmt = m.Groups[2].Success ? m.Groups[2].Value : null;
            if (fmt == null && BEH[s.BlockId]?.UiText(s.Entity, key) is string t) return t;
            return s.Entity.Num(key).ToString(fmt ?? "0.##", System.Globalization.CultureInfo.InvariantCulture);
        });
    }
    static Widget numEdit; static string numText = "";
    /// <summary>A number box has the keyboard (typing goes into it).</summary>
    public static bool NumEditing => numEdit != null && screen != null;
    public static void NumChar(char c) { if (numText.Length < 12 && (char.IsDigit(c) || c == '.' || c == ',' || (c == '-' && numText.Length == 0))) numText += c == ',' ? '.' : c; }
    public static void NumBackspace() { if (numText.Length > 0) numText = numText[..^1]; }
    public static void NumCancel() => numEdit = null;
    public static void NumCommit()
    {
        var w = numEdit; numEdit = null; if (w == null || screen?.Entity == null) return;
        if (double.TryParse(numText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)) SetValue(screen, w, v);
    }
    static void SetValue(Screen s, Widget w, double v)
    {
        v = Math.Clamp(Math.Round(v, Math.Clamp(w.Decimals, 0, 6)), w.Min, w.Hi);
        var b = BEH[s.BlockId]; if (b != null) b.UiSet(s.Entity, w.Key, v); else s.Entity.SetNum(w.Key, v);
    }
    static void DoAction(Screen s, string action)
    {
        if (s.Entity == null || string.IsNullOrEmpty(action)) return; Sounds.Ui("click");
        var b = BEH[s.BlockId]; void Set(string k, double v) { if (b != null) b.UiSet(s.Entity, k, v); else s.Entity.SetNum(k, v); }
        var a = action.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (a[0] == "toggle" && a.Length > 1) Set(a[1], s.Entity.Num(a[1]) > .5 ? 0 : 1);
        else if (a[0] == "set" && a.Length > 1 && a[1].Split('=') is { Length: 2 } kv && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, ci, out double v)) Set(kv[0], v);
        else if (a[0] == "cycle" && a.Length > 2 && int.TryParse(a[2], out int n) && n > 0) Set(a[1], ((int)s.Entity.Num(a[1]) + 1) % n);
    }
    /// <summary>Self-test hooks: type a value into a number box / press a button / read a label of the open window (by id_name).</summary>
    public static bool TestNumber(string id, string typed)
    {
        var w = screen?.Widgets.FirstOrDefault(o => o.Type == "number_input" && o.Id == id); if (w == null) return false;
        numEdit = w; numText = ""; foreach (char c in typed) NumChar(c); NumCommit(); return true;
    }
    public static bool TestButton(string id) { var w = screen?.Widgets.FirstOrDefault(o => o.Type == "button" && o.Id == id); if (w == null) return false; DoAction(screen, w.Action); return true; }
    public static string TestLabel(string id) { var w = screen?.Widgets.FirstOrDefault(o => o.Id == id); return w == null ? null : Fill(screen, w.Text); }

    // ---------- drawing + mouse ----------
    static void DrawScreen()
    {
        var s = screen; if (s == null) return;
        if (s.Entity != null && (s.Alive != null ? !s.Alive() : s.Pos.Id != s.BlockId)) { CloseScreen(); return; } // the block was removed
        Rect(0, 0, W, H, 0, 0, 0, .45f); hotItem = 0; var had = cursor; bool pressed = clicked || rclicked;
        var rows = signEdit == null ? RowsOf(s) : null; double k = Math.Max(1, Math.Min(2 * S, Math.Min(W * .9 / (s.W + (s.Palette ? 230 : 0) + (rows != null ? ListGap + ListW : 0)), H * .9 / s.H)));
        double pw = s.Palette ? 220 * k : 0, lw = rows != null ? (ListGap + ListW) * k : 0, wx = (W - s.W * k - pw - lw) / 2 + pw, wy = (H - s.H * k) / 2; drawnAt = (wx, wy, k);
        Rect(wx - 2, wy - 2, s.W * k + 4, s.H * k + 4, .55f, .55f, .6f, 1); Rect(wx, wy, s.W * k, s.H * k, .16f, .16f, .19f, .97f);
        if (signEdit != null)
        {   // the sign's lines as they will read, a cursor at the end
            Text("WRITE ON THE SIGN", wx + s.W * k / 2, wy + 6 * k, k * .7, .7f, .7f, .75f, 1, true);
            Rect(wx + 10 * k, wy + 20 * k, (s.W - 20) * k, 68 * k, .92f, .9f, .82f, 1);
            var lines = (signEdit.Text + (Environment.TickCount64 / 500 % 2 == 0 ? "_" : " ")).Split('\n');
            for (int i = 0; i < lines.Length; i++) Text(lines[i], wx + s.W * k / 2, wy + (26 + i * 15) * k, k * 1.1, .1f, .1f, .12f, 1, true);
            Text("ENTER: NEW LINE   BACKSPACE   ESC: DONE", wx + s.W * k / 2, wy + 94 * k, k * .6, .7f, .7f, .75f, 1, true);
            return;
        }
        if (rows != null) DrawRecipeList(s, rows, wx + (s.W + ListGap) * k, wy, s.H * k, k);
        Widget hover = null;
        foreach (var w in s.Widgets)
        {
            double x = wx + w.X * k, y = wy + w.Y * k;
            switch (w.Type)
            {
                case "label": if (w.W > 0) { var ls = Wrap(Fill(s, w.Text), (int)(w.W * k / (GW * k * .6))); for (int i = 0; i < ls.Count; i++) Text(ls[i], x, y + i * 7 * k, k * .6, .95f, .85f, .5f); } else Text(Fill(s, w.Text), x, y, k * .75, .9f, .9f, .9f); break; // (one with a width: small, in as many lines as it takes)
                case "number_input":
                    {
                        double bw = w.W * k, bh = w.H * k, ew = Math.Min(10 * k, bw / 4); bool editing = numEdit == w;
                        bool hvMinus = In(x, y, ew, bh), hvPlus = In(x + bw - ew, y, ew, bh), hvBox = In(x + ew, y, bw - 2 * ew, bh);
                        Rect(x - k * .5, y - k * .5, bw + k, bh + k, .5f, .5f, .55f, 1); Rect(x, y, bw, bh, .08f, .08f, .1f, 1);
                        Rect(x, y, ew, bh, hvMinus ? .4f : .25f, hvMinus ? .4f : .25f, hvMinus ? .45f : .3f, 1); Rect(x + bw - ew, y, ew, bh, hvPlus ? .4f : .25f, hvPlus ? .4f : .25f, hvPlus ? .45f : .3f, 1);
                        Text("-", x + ew * .3, y + bh * .2, k * .7, 1, 1, 1); Text("+", x + bw - ew * .75, y + bh * .2, k * .7, 1, 1, 1);
                        if (hvBox && !editing) Rect(x + ew, y, bw - 2 * ew, bh, 1, 1, 1, .08f);
                        double val = s.Entity?.Num(w.Key) ?? 0;
                        string shown = editing ? numText + "_" : val.ToString("0." + new string('#', Math.Max(0, w.Decimals)), System.Globalization.CultureInfo.InvariantCulture) + (w.Unit.Length > 0 ? " " + w.Unit : "");
                        Text(shown, x + ew + 3 * k, y + bh * .2, k * .7, editing ? 1f : .7f, editing ? 1f : .9f, 1f);
                        if (!string.IsNullOrEmpty(w.Text)) Text(Fill(s, w.Text), x, y - 7 * k, k * .55, .7f, .7f, .75f);
                        if (clicked && s.Entity != null)
                        {
                            if (hvMinus || hvPlus) { if (editing) NumCommit(); SetValue(s, w, val + (hvPlus ? w.Step : -w.Step)); clicked = false; }
                            else if (hvBox) { if (!editing) { numEdit = w; numText = ""; } clicked = false; }
                        }
                        if ((hvBox || hvMinus || hvPlus) && scroll != 0 && s.Entity != null) { SetValue(s, w, val + Math.Sign(scroll) * w.Step); scroll = 0; }
                        break;
                    }
                case "button":
                    {
                        double bw = w.W * k, bh = w.H * k; bool hv = In(x, y, bw, bh); string label = Fill(s, w.Text);
                        Rect(x, y, bw, bh, hv ? .42f : .28f, hv ? .42f : .28f, hv ? .48f : .33f, 1); Rect(x, y + bh - k * .5, bw, k * .5, 0, 0, 0, .35f);
                        double ts = k * .65; while (ts > k * .35 && TextW(label, ts) > bw - 4 * k) ts *= .9;
                        Text(label, x + (bw - TextW(label, ts)) / 2, y + (bh - 6 * ts) / 2, ts, 1, 1, 1);
                        if (hv && clicked) { if (numEdit != null) NumCommit(); DoAction(s, w.Action); clicked = false; }
                        break;
                    }
                case "slot":
                    {
                        bool hv = In(x, y, 18 * k, 18 * k); if (hv) hover = w;
                        Rect(x, y, 18 * k, 18 * k, .32f, .32f, .36f, 1); Rect(x + k, y + k, 16 * k, 16 * k, hv ? .3f : .1f, hv ? .3f : .1f, hv ? .34f : .12f, 1);
                        var st = w.Index >= 0 ? w.Store[w.Index] : null;
                        if (st != null && !st.IsEmpty) ItemIcon(st, x + k, y + k, 16 * k); else if (w.Accepts.Length > 0 && GameAssets.ItemReg.All.FirstOrDefault(d => d.Behavior == w.Accepts) is { } ghost) { ItemIcon(new ItemStack(ghost.Id, 1), x + k, y + k, 16 * k, false); Rect(x + k, y + k, 16 * k, 16 * k, .1f, .1f, .12f, .45f); }
                        if (w.Store != null && w.Store == PlayerInventory.Hotbar && w.Index == PlayerInventory.Selected) Rect(x, y + 17 * k, 18 * k, k, 1, 1, 1, .8f);
                        break;
                    }
                case "recipe_grid":
                    {   // every recipe of a choosing machine as its product's icon: click = make that (and load one batch of parts from the
                        // player's inventory; shift: as many as fit), dimmed = the parts are neither loaded nor in the inventory
                        var rs = IndustryBehavior.RecipesOf(s.BlockId); double cs = w.Size * k; int sel = (int)(s.Entity?.Num(w.Key) ?? 0);
                        double gw = w.Cols * cs, gh = w.Rows * cs;
                        // the search box: click to type, it matches the product's name
                        bool hvSearch = In(x, y, gw, (GridSearchH - 2) * k);
                        if (clicked && hvSearch) { recipeSearchFocus = true; clicked = false; } else if (clicked) recipeSearchFocus = false;
                        Rect(x - k * .5, y - k * .5, gw + k, (GridSearchH - 2) * k + k, .5f, .5f, .55f, 1); Rect(x, y, gw, (GridSearchH - 2) * k, recipeSearchFocus ? .2f : hvSearch ? .14f : .08f, recipeSearchFocus ? .2f : hvSearch ? .14f : .08f, recipeSearchFocus ? .23f : hvSearch ? .16f : .1f, 1);
                        bool typed = recipeSearch.Length > 0 || recipeSearchFocus;
                        var list = RecipeMatches(s.BlockId, recipeSearch);
                        Text((typed ? recipeSearch + (recipeSearchFocus ? "_" : "") : "SEARCH...") + $"   {list.Count} / {rs.Count}", x + 3 * k, y + 2 * k, k * .65, typed ? 1f : .55f, typed ? 1f : .55f, typed ? 1f : .6f);
                        y += GridSearchH * k;
                        int n = list.Count, maxRow = Math.Max(0, (n + w.Cols - 1) / w.Cols - w.Rows); w.Scroll = Math.Clamp(w.Scroll, 0, maxRow);
                        if (In(x, y, gw + GridBarW * k, gh) && scroll != 0) { w.Scroll = Math.Clamp(w.Scroll - Math.Sign(scroll), 0, maxRow); scroll = 0; }
                        // the scrollbar: click or drag anywhere on it
                        double bx = x + gw + 2 * k, bw = (GridBarW - 3) * k;
                        Rect(bx, y, bw, gh, .1f, .1f, .12f, 1);
                        if (maxRow > 0)
                        {
                            if (clicked && In(bx - k, y, bw + 2 * k, gh)) { gridDrag = true; clicked = false; }
                            if (gridDrag && down) w.Scroll = Math.Clamp((int)Math.Round((my - y) / gh * (maxRow + 1) - .5), 0, maxRow);
                            double th = gh / (maxRow + 1); Rect(bx, y + w.Scroll * th, bw, th, gridDrag ? .9f : .62f, gridDrag ? .9f : .62f, gridDrag ? .95f : .68f, 1);
                        }
                        if (!down) gridDrag = false;
                        Rect(x - k, y - k, gw + 2 * k, gh + 2 * k, .32f, .32f, .36f, 1);
                        for (int c = 0; c < w.Cols * w.Rows; c++)
                        {
                            int li = w.Scroll * w.Cols + c; double cx = x + c % w.Cols * cs, cy = y + c / w.Cols * cs;
                            Rect(cx + k * .5, cy + k * .5, cs - k, cs - k, .1f, .1f, .12f, 1); if (li >= n) continue; int i = list[li];
                            var r = rs[i]; bool hv = In(cx, cy, cs, cs), can = CanMake(s, r);
                            if (i == sel) Rect(cx + k * .5, cy + k * .5, cs - k, cs - k, .9f, .7f, .2f, 1);
                            Rect(cx + k * 1.5, cy + k * 1.5, cs - 3 * k, cs - 3 * k, hv ? .34f : i == sel ? .22f : .14f, hv ? .34f : i == sel ? .2f : .14f, hv ? .38f : i == sel ? .14f : .16f, 1);
                            ItemIcon(new ItemStack(r.Out[0].item, r.Out[0].count), cx + k * 1.5, cy + k * 1.5, cs - 3 * k);
                            if (!can) Rect(cx + k * 1.5, cy + k * 1.5, cs - 3 * k, cs - 3 * k, 0, 0, 0, .55f);
                            if (hv) { recipeHover = (s, r); hotItem = r.Out[0].item; if (clicked && s.Entity != null) { ChooseRecipe(s, w, i, shift); clicked = false; } }
                        }
                        if (maxRow > 0) { double th = w.H * k / (maxRow + 1); Rect(x + w.W * k + k, y + w.Scroll * th, k, th, .7f, .7f, .75f, 1); }
                        break;
                    }
                case "progress_bar":
                    {
                        double max = w.MaxFrom.Length > 0 ? EntNum(s.Entity, w.MaxFrom) : w.Max, t = max > 0 ? Math.Clamp(EntNum(s.Entity, w.Current) / max, 0, 1) : 0;
                        Rect(x, y, w.W * k, w.H * k, .08f, .08f, .1f, 1);
                        if (w.Vertical) Rect(x, y + w.H * k * (1 - t), w.W * k, w.H * k * t, w.R, w.G, w.B, 1); else Rect(x, y, w.W * k * t, w.H * k, w.R, w.G, w.B, 1);
                        if (!string.IsNullOrEmpty(w.Text)) Text(w.Text, x, y - 7 * k, k * .55, .7f, .7f, .75f);
                        break;
                    }
            }
        }
        if (clicked && numEdit != null) NumCommit(); // a click anywhere else sets what was typed
        Text(s.Title.ToUpperInvariant() + (numEdit != null ? "   (TYPE A NUMBER, ENTER: SET, ESC: CANCEL)" : "   (E / ESC: CLOSE)"), wx, wy - 10 * k, k * .7, .9f, .85f, .5f);
        if (s.Palette) { double ph = Math.Min(H * .85, Math.Max(s.H, 200) * k); DrawCarried(wx, wy + s.H * k + 5 * k, s.W * k, k); if (GameMode.Survival) DrawCraft(wx - pw, (H - ph) / 2, 210 * k, ph, k); else DrawPalette(wx - pw, (H - ph) / 2, 210 * k, ph, k); } // (last: what it says under the mouse lies over the rest)
        if (hover != null && (clicked || rclicked)) { SlotClick(s, hover, clicked); clicked = rclicked = false; }
        {   // beside all of it: a click throws what the mouse holds away (right: one of them), and so does letting go what was dragged there
            double ph = s.Palette ? Math.Min(H * .85, Math.Max(s.H, 200) * k) : 0, top = Math.Min(wy, (H - ph) / 2) - 14 * k, foot = Math.Max(wy + (s.H + (s.Palette ? 18 : 2)) * k, (H + ph) / 2 + 2 * k); bool beside = !In(wx - pw - 2 * k, top, pw + s.W * k + lw + 4 * k, foot - top) && !OverHotbar();
            if (pressed) dragged = (down || rdown) && cursor is { IsEmpty: false } && cursor != had; bool letGo = dragged && !down && !rdown; if (letGo) dragged = false;
            if (beside && cursor is { IsEmpty: false } && (clicked || rclicked || letGo)) { int n = clicked || letGo ? cursor.Count : 1; if (Entities.Throw(new ItemStack(cursor.Item, n, cursor.State)) && (cursor.Count -= n) <= 0) cursor = null; clicked = rclicked = false; }
        }
        // tooltip and the stack on the mouse
        var hs = hover != null && hover.Index >= 0 ? hover.Store[hover.Index] : null; if (hs is { IsEmpty: false }) hotItem = hs.Item;
        if (s.Palette && PalButton($"GUIDE ({Keybinds.Name("guide")})", wx + s.W * k - 50 * k, wy - 12.5 * k, 50 * k, 10.5 * k, k, false, cBlue)) { OpenGuide(); return; }
        if (cursor != null && !cursor.IsEmpty) ItemIcon(cursor, mx - 8 * k, my - 8 * k, 16 * k);
        else if (hs != null && !hs.IsEmpty) StackTip(hs);
        else if (recipeHover is var (rsScreen, rh) && rsScreen == s) RecipeTip(s, rh);
        recipeHover = null;
        if (clicked && !In(wx, wy, s.W * k, s.H * k)) clicked = false; // clicks beside the window do nothing
    }

    static (Screen s, ProcRecipe r)? recipeHover;
    const double GridSearchH = 13, GridBarW = 7;
    /// <summary>The recipes (their indices) of a choosing machine whose product's name or id_name holds the search text.</summary>
    public static List<int> RecipeMatches(int blockId, string q)
    {
        var rs = IndustryBehavior.RecipesOf(blockId); q = (q ?? "").Trim().ToLowerInvariant(); var res = new List<int>();
        for (int i = 0; i < rs.Count; i++)
        {
            var d = GameAssets.ItemReg.Get(rs[i].Out[0].item);
            if (q.Length == 0 || (d != null && (d.Name.ToLowerInvariant().Contains(q) || d.IdName.Contains(q.Replace(' ', '_'))))) res.Add(i);
        }
        return res;
    }
    /// <summary>How many of an item the machine's input slots and the player's inventory hold together.</summary>
    static int Have(Screen s, int item)
    {
        int n = 0;
        foreach (var inv in new[] { s.Entity?.Inv("input"), PlayerInventory.Hotbar, PlayerInventory.Main })
            if (inv != null) foreach (var x in inv) if (x is { IsEmpty: false } && x.Item == item) n += x.Count;
        return n;
    }
    static bool CanMake(Screen s, ProcRecipe r) => r.In.All(i => Have(s, i.item) >= i.count);
    /// <summary>A click on a recipe: the machine makes that now; one batch of its parts moves from the player's inventory into the machine's
    /// input slots (shift: as many batches as fit), like a crafting table's recipe book.</summary>
    static void ChooseRecipe(Screen s, Widget w, int i, bool many)
    {
        var b = BEH[s.BlockId]; if (b != null) b.UiSet(s.Entity, w.Key, i); else s.Entity.SetNum(w.Key, i); LoadBatches(s, IndustryBehavior.RecipesOf(s.BlockId)[i], many);
    }
    /// <summary>Parts for one batch (or for as many as there are) out of the inventory into the input slots: how many batches more than before lie in it now.</summary>
    static int LoadBatches(Screen s, ProcRecipe r, bool many)
    {
        var input = s.Entity.Inv("input"); if (input == null) return 0; int Whole() => r.In.Min(n => input.Where(x => x is { IsEmpty: false } && x.Item == n.item).Sum(x => x.Count) / n.count); int was = Whole();
        for (int batch = was + 1; batch <= was + (many ? 64 : 1); batch++)
        {
            bool all = true;
            foreach (var (item, count) in r.In)
            {
                int want = count * batch - input.Where(x => x is { IsEmpty: false } && x.Item == item).Sum(x => x.Count);
                foreach (var inv in new[] { PlayerInventory.Hotbar, PlayerInventory.Main })
                    for (int j = 0; j < inv.Length && want > 0; j++)
                    {
                        if (inv[j] is not { IsEmpty: false } st || st.Item != item) continue;
                        int m = Math.Min(want, st.Count), put = ItemsUtil.Insert(input, new ItemStack(item, m, st.State));
                        st.Count -= put; want -= put; if (st.Count <= 0) inv[j] = null;
                        if (put < m) { j = inv.Length; } // the machine's slots are full
                    }
                if (want > 0) all = false;
            }
            if (!all) break;
        }
        return Whole() - was;
    }
    /// <summary>Up to n of an item out of the inventory into the input slots.</summary>
    static void LoadItem(Screen s, int item, int n)
    {
        foreach (var inv in new[] { PlayerInventory.Hotbar, PlayerInventory.Main }) for (int j = 0; j < inv.Length && n > 0; j++) if (inv[j] is { IsEmpty: false } st && st.Item == item) { int put = ItemsUtil.Insert(s.Entity.Inv("input"), new ItemStack(item, Math.Min(n, st.Count), st.State)); if (put == 0) return; st.Count -= put; n -= put; if (st.Count <= 0) inv[j] = null; }
    }
    /// <summary>The recipe under the mouse: what it makes and what it needs (how many of each the machine and the player have).</summary>
    static void RecipeTip(Screen s, ProcRecipe r)
    {
        string Name(int item) => GameAssets.ItemReg.Get(item)?.Name ?? "?";
        var lines = new List<(string t, bool ok)> { ($"{string.Join(" + ", r.Out.Select(o => (o.count != 1 ? $"{o.count} " : "") + Name(o.item)))}{(Seconds(s, r) is > 0 and var t ? $"  ({t:0.#} S)" : "")}", true) };
        foreach (var (item, count) in r.In) { int h = Have(s, item); lines.Add(($"  {count} {Name(item)}  (HAVE {h})", h >= count)); }
        foreach (var b in r.Better) lines.Add(("  Better with " + b.Extra.ToLowerInvariant(), true));
        double ts = S, lh = 9 * ts, tw = lines.Max(l => TextW(l.t, ts)) + 8 * ts, th = lines.Count * lh + 4 * ts;
        double tx = Math.Min(mx + 14, W - tw - 4), ty = Math.Max(4, my - th - 6);
        Rect(tx, ty, tw, th, 0, 0, 0, .85f);
        for (int i = 0; i < lines.Count; i++) Text(lines[i].t, tx + 4 * ts, ty + 3 * ts + i * lh, ts, 1f, lines[i].ok ? 1f : .45f, lines[i].ok ? 1f : .4f);
    }
    /// <summary>Self-test hook: click recipe i of the open window's recipe grid (shift: as many batches as fit).</summary>
    public static bool TestRecipe(int i, bool many = false)
    {
        var w = screen?.Widgets.FirstOrDefault(o => o.Type == "recipe_grid"); if (w == null || screen.Entity == null) return false;
        ChooseRecipe(screen, w, i, many); return true;
    }

    static bool Takes(Widget w, ItemStack s) => w.Accepts.Length == 0 || s.Def?.Behavior == w.Accepts;
    static void SlotClick(Screen s, Widget w, bool left)
    {
        if (w.Index < 0) return;
        ref ItemStack slot = ref w.Store[w.Index];
        bool empty = slot == null || slot.IsEmpty, hand = cursor != null && !cursor.IsEmpty; if (hand && !Takes(w, cursor)) { ListSay($"Only a {w.Accepts} goes there", false); return; }
        if (left && shift && !empty && !hand)
        {   // quick move between the block inventory and the player inventory
            if (w.PlayerSlot && s.Entity != null) { var mine = slot; var target = s.Widgets.Where(o => o.Type == "slot" && !o.PlayerSlot && !o.OutputOnly && o.Index >= 0 && Takes(o, mine)).OrderBy(o => o.Accepts.Length > 0 ? 0 : 1).ToList(); MoveInto(ref slot, target); }
            else if (!w.PlayerSlot) { var mv = slot.Clone(); PlayerInventory.Add(mv); slot = mv.Count > 0 ? mv : null; }
            return;
        }
        if (left)
        {
            if (!hand) { cursor = slot; slot = null; }
            else if (w.OutputOnly) { if (!empty && slot.Stacks(cursor) && cursor.Count + slot.Count <= cursor.MaxStack) { cursor.Count += slot.Count; slot = null; } }
            else if (empty) { slot = cursor; cursor = null; }
            else if (slot.Stacks(cursor)) { int n = Math.Min(cursor.Count, slot.MaxStack - slot.Count); slot.Count += n; cursor.Count -= n; if (cursor.Count <= 0) cursor = null; }
            else (slot, cursor) = (cursor, slot);
        }
        else
        {
            if (!hand && !empty) { int half = (slot.Count + 1) / 2; cursor = new ItemStack(slot.Item, half, slot.State); slot.Count -= half; if (slot.Count <= 0) slot = null; }
            else if (hand && !w.OutputOnly && (empty || (slot.Stacks(cursor) && slot.Count < slot.MaxStack)))
            {
                if (empty) slot = new ItemStack(cursor.Item, 1, cursor.State); else slot.Count++;
                if (--cursor.Count <= 0) cursor = null;
            }
        }
    }
    static void MoveInto(ref ItemStack src, List<Widget> targets)
    {
        foreach (var t in targets) { var d = t.Store[t.Index]; if (d != null && d.Stacks(src)) { int n = Math.Min(src.Count, d.MaxStack - d.Count); d.Count += n; src.Count -= n; if (src.Count == 0) { src = null; return; } } }
        foreach (var t in targets) if (t.Store[t.Index] == null || t.Store[t.Index].IsEmpty) { t.Store[t.Index] = src; src = null; return; }
    }

    static double clearAsked = -1e9;
    /// <summary>Under the inventory: everything thrown away (asked once more: it does not come back), and how heavy one is.</summary>
    static void DrawCarried(double x, double y, double w, double k)
    {
        Rect(x, y, 74 * k, 11 * k, .12f, .12f, .14f, .97f); bool none = PlayerInventory.Empty && (cursor == null || cursor.IsEmpty), sure = !none && NowMs - clearAsked is >= 0 and < 4000;
        if (PalButton(sure ? "SURE? CLICK AGAIN" : "CLEAR INVENTORY", x, y, 74 * k, 11 * k, k, sure, cBad, !none)) { if (sure) { PlayerInventory.Clear(); cursor = null; clearAsked = -1e9; } else clearAsked = NowMs; }
        string t = $"YOU {CubePlanet.Mass.Text(Pilot.Body)}, ITEMS {(none ? "0 KG" : CubePlanet.Mass.Text(Pilot.Carried))}"; double tw = TextW(t, k * .6); Rect(x + w - tw - 6 * k, y, tw + 6 * k, 11 * k, .12f, .12f, .14f, .97f); Text(t, x + w - tw - 3 * k, y + 3.4 * k, k * .6, .85f, .88f, .92f);
    }

    /// <summary>Creative palette: every item; click = a full stack on the mouse (right click: one), click with a stack on the mouse = delete it.</summary>
    static void DrawPalette(double x0, double y0, double pw, double ph, double k)
    {
        Rect(x0 - 2, y0 - 2, pw + 4, ph + 4, .55f, .55f, .6f, 1); Rect(x0, y0, pw, ph, .12f, .12f, .14f, .97f);
        PaletteTabs(x0, y0, pw, k);
        // search box: click to type, matches names and id_names of blocks and items
        double sx = x0 + 4 * k, sy = y0 + 12.5 * k, sw = pw - 8 * k, sh = 10 * k;
        bool overSearch = In(sx, sy, sw, sh);
        if (clicked && In(x0, y0, pw, ph)) { searchFocus = overSearch; if (overSearch) clicked = false; }
        Rect(sx, sy, sw, sh, 1, 1, 1, searchFocus ? .22f : overSearch ? .14f : .08f);
        string shown = search.Length > 0 || searchFocus ? search + (searchFocus ? "_" : "") : "SEARCH...";
        Text(shown, sx + 3 * k, sy + 2 * k, k * .7, search.Length > 0 || searchFocus ? 1f : .55f, search.Length > 0 || searchFocus ? 1f : .55f, search.Length > 0 || searchFocus ? 1f : .6f);
        string q = search.Trim().ToLowerInvariant().Replace(' ', '_'); if (effectTab) { if (q != lastSearch) { effectScroll = 0; lastSearch = q; } DrawEffectPage(x0, y0, pw, ph, k, q); return; } if (vesselTab) { if (q != lastSearch) { vesselScroll = 0; lastSearch = q; } DrawVesselPage(x0, y0, pw, ph, k, q); return; }
        var stock = ItemGroups.Offered(palGroup); var items = q.Length == 0 ? stock : stock.Where(i => i.IdName.Contains(q) || i.Name.ToLowerInvariant().Replace(' ', '_').Contains(q)).ToList();
        if (q != lastSearch) { paletteScroll = 0; lastSearch = q; }
        PaletteGroups(x0 + 4 * k, y0 + 24.5 * k, pw - 8 * k, k); int cols = 11; double cs = (pw - 8 * k) / cols; int rows = (items.Count + cols - 1) / cols;
        double top = y0 + 45 * k, view = ph - 49 * k, maxScroll = Math.Max(0, rows * cs - view);
        if (items.Count == 0) Text("NOTHING MATCHES", x0 + 4 * k, top + 4 * k, k * .6, .7f, .7f, .75f);
        if (In(x0, y0, pw, ph)) { paletteScroll = Math.Clamp(paletteScroll - scroll * cs, 0, maxScroll); scroll = 0; }
        if (maxScroll > 0)
        {   // scrollbar: the whole list does not fit (mouse wheel scrolls)
            double bh = view * view / (rows * cs), by = top + (view - bh) * paletteScroll / maxScroll;
            Rect(x0 + pw - 3 * k, top, 2 * k, view, 1, 1, 1, .12f); Rect(x0 + pw - 3 * k, by, 2 * k, bh, 1, 1, 1, .6f);
        }
        bool inside = In(x0, top, pw, view);
        if (inside && (clicked || rclicked) && cursor != null && !cursor.IsEmpty) { cursor = null; clicked = rclicked = false; } // trash
        for (int i = 0; i < items.Count; i++)
        {
            double x = x0 + 4 * k + (i % cols) * cs, y = top + (i / cols) * cs - paletteScroll;
            if (y < top - 1 || y + cs > top + view + 1) continue;
            bool hv = In(x, y, cs, cs); if (hv) Rect(x, y, cs, cs, 1, 1, 1, .25f);
            ItemIcon(new ItemStack(items[i].Id, 1), x + 1, y + 1, cs - 2, false);
            if (hv) { hotItem = items[i].Id; Text(items[i].Name, mx + 12, my - 12 * S, S, 1, 1, 1); if (clicked || rclicked) { cursor = new ItemStack(items[i].Id, clicked ? items[i].StackSize : 1); clicked = rclicked = false; } }
        }
    }

    /// <summary>Self-test hook: a frame of the open window with the mouse there, its buttons down or not.</summary>
    internal static void MouseFrame(double x, double y, bool left, bool right = false) { Begin(1280, 720); clicked = left && !down; rclicked = right && !rdown; down = left; rdown = right; mx = x; my = y; DrawScreen(); clicked = rclicked = false; vs.Clear(); }
    /// <summary>Self-test hook: the middle of a slot of the open window on the screen (after a frame).</summary>
    internal static (double x, double y) SlotAt(string store, int index) { var arr = PlayerInventory.Slots(store) ?? screen.Entity?.Inv(store); var w = screen.Widgets.First(o => o.Type == "slot" && o.Store == arr && o.Index == index); return (drawnAt.x + (w.X + 9) * drawnAt.k, drawnAt.y + (w.Y + 9) * drawnAt.k); }
    static (double x, double y, double k) drawnAt;
    /// <summary>Self-test hook: a frame of the open window.</summary>
    internal static void ScreenFrame(int w = 1280, int h = 720) { Begin(w, h); mx = my = -1; clicked = rclicked = false; DrawHotbar(); DrawScreen(); vs.Clear(); }
    /// <summary>Self-test hook: clicks the n-th slot of the open window that shows inventory 'store' ("hotbar", "main" or a block inventory name).</summary>
    public static bool TestClick(string store, int index, bool left, bool shiftKey = false)
    {
        if (screen == null) return false;
        var arr = PlayerInventory.Slots(store) ?? screen.Entity?.Inv(store);
        var w = screen.Widgets.FirstOrDefault(o => o.Type == "slot" && o.Store == arr && o.Index == index); if (w == null) return false;
        bool old = shift; shift = shiftKey; SlotClick(screen, w, left); shift = old; return true;
    }
    /// <summary>What, how many, how heavy. fill: with how full a bucket is.</summary>
    static string StackName(ItemStack s, bool fill = true)
    {
        var d = s.Def; string n = d?.Name ?? "?";
        if (fill && d?.Behavior == "bucket" && d.State.Find("fill") is { } f) n += $" ({f.Value(s.State)}/{Math.Max(1, d.Capacity)})";
        double kg = CubePlanet.Mass.OfItem(s.Item); string m = kg <= 0 ? "" : s.Count > 1 ? $"  {CubePlanet.Mass.Text(kg)} EACH, {CubePlanet.Mass.Text(kg * s.Count)}" : $"  {CubePlanet.Mass.Text(kg)}";
        return (s.Count > 1 ? $"{n} x{s.Count}" : n) + m;
    }
}
