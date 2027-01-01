namespace CubePlanet;

/// <summary>Hotbar (the player inventory's 9 hotbar slots) and item icons.</summary>
public static partial class UI
{
    /// <summary>Selects hotbar slot i (1..9).</summary>
    public static void Pick(int i) => PlayerInventory.Selected = Math.Clamp(i - 1, 0, PlayerInventory.Hotbar.Length - 1);
    public static void Note(string msg, double secs = 5) { toast = msg; toastT = secs; }
    /// <summary>The note on the screen (the play script).</summary>
    public static string NoteText => toast;

    static bool OverHotbar() { double tot = PlayerInventory.Hotbar.Length * 37.0 * S - 3 * S; return In((W - tot) / 2, H - 40 * S, tot, 40 * S); }
    static void DrawHotbar()
    {
        int n = PlayerInventory.Hotbar.Length, s = S, isz = 30 * s, gap = 3 * s, bd = 2 * s, tot = n * (isz + 2 * bd) + (n - 1) * gap; ItemStack over = null; double x0 = (W - tot) / 2.0, y0 = H - 6 * s - isz - 2 * bd;
        for (int i = 0; i < n; i++)
        {
            double x = x0 + i * (isz + 2 * bd + gap); bool sel = i == PlayerInventory.Selected;
            Rect(x, y0, isz + 2 * bd, isz + 2 * bd, 1, 1, 1, sel ? 1 : .27f);
            Rect(x + bd, y0 + bd, isz, isz, 0, 0, 0, .55f);
            var st = PlayerInventory.Hotbar[i];
            if (st != null && !st.IsEmpty)
            {
                ItemIcon(st, x + bd, y0 + bd, isz);
                if (screen == null && In(x, y0, isz + 2 * bd, isz + 2 * bd)) over = st;
            }
            if (screen == null && clicked && In(x, y0, isz + 2 * bd, isz + 2 * bd)) { Pick(i + 1); clicked = false; }
        }
        if (screen?.Palette != true)
        {   // how heavy one is with all of it (in the inventory window: under that)
            string kg = CubePlanet.Mass.Text(Pilot.Mass()); double tx = x0 + tot + 6 * s, ty = y0 + (isz + 2 * bd) / 2.0; Rect(tx - 2 * s, y0, Math.Max(TextW("YOU + ITEMS", s * .75), TextW(kg, s)) + 6 * s, isz + 2 * bd, 0, 0, 0, .45f); Text("YOU + ITEMS", tx + s, ty - 9 * s, s * .75, .75f, .78f, .84f); Text(kg, tx + s, ty + 1 * s, s, 1, 1, 1);
        }
        var held = PlayerInventory.Held;
        if (screen == null && held != null && !held.IsEmpty) Text(StackName(held), W / 2.0, y0 - 12 * s, s, 1, 1, 1, .85f, true);
        if (over != null) StackTip(over);
    }

    /// <summary>Green for a new tool, by yellow to red for one that is nearly gone.</summary>
    static Col WearCol(double q) => new((float)Math.Min(1, 2 - 2 * q), (float)Math.Min(1, .25 + 1.5 * q), .2f);
    /// <summary>Under the mouse: a stack's name and weight, and a line for each thing it remembers (<see cref="ItemState"/>).</summary>
    static void StackTip(ItemStack st)
    {
        var l = ItemState.Tell(st); string name = StackName(st, false); double ts = Math.Max(1, S), lh = 10 * ts, tw = Math.Max(TextW(name, ts), l.Count > 0 ? l.Max(q => TextW(q.text, ts)) : 0) + 8 * ts, th = (l.Count + 1) * lh + 4 * ts, tx = Math.Max(2, Math.Min(mx + 12, W - tw - 4)), ty = Math.Max(2, my - th - 4); Rect(tx, ty, tw, th, 0, 0, 0, .88f); Text(name, tx + 4 * ts, ty + 3 * ts, ts, 1, 1, 1);
        for (int i = 0; i < l.Count; i++) { var c = l[i].share < 0 ? new Col(.75f, .85f, 1) : WearCol(l[i].share); Text(l[i].text, tx + 4 * ts, ty + 3 * ts + (i + 1) * lh, ts, c.R, c.G, c.B); }
    }

    /// <summary>Item icon, drawn live (see ItemIcons; texture row 0 is the bottom, so v is flipped), bucket fill bar; count: one's own, so with how many there are, how worn a tool is (when it is not new) and how full an electric one.</summary>
    static readonly int[] QuadTris = { 0, 1, 2, 0, 2, 3 };
    public static void ItemIcon(ItemStack st, double x, double y, double s, bool count = true)
    {
        var d = st.Def;
        switch (d == null ? "texture" : ItemIcons.KindOf(d))
        {
            case "model": // the block's 3D model, face by face with the block textures (back to front)
                foreach (var q in ItemIcons.Quads(d))
                {
                    if (q.Tex <= 0) continue; double k = s / 32; float sh = q.Shade;
                    foreach (int c in QuadTris) V(x + q.X[c] * k, y + q.Y[c] * k, q.U[c], q.V[c], sh, sh, sh, 1, 2, q.Tex);
                }
                break;
            case "sprite": // the block's texture, flat
                { int bt = ItemIcons.SpriteTexture(d);
                  V(x, y, 0, 1, 1, 1, 1, 1, 2, bt); V(x + s, y, 1, 1, 1, 1, 1, 1, 2, bt); V(x + s, y + s, 1, 0, 1, 1, 1, 1, 2, bt);
                  V(x, y, 0, 1, 1, 1, 1, 1, 2, bt); V(x + s, y + s, 1, 0, 1, 1, 1, 1, 2, bt); V(x, y + s, 0, 0, 1, 1, 1, 1, 2, bt); }
                break;
            default: // the item's own picture from the item atlas
                { int t = d?.TexLayer ?? 0;
                  V(x, y, 0, 1, 1, 1, 1, 1, 3, t); V(x + s, y, 1, 1, 1, 1, 1, 1, 3, t); V(x + s, y + s, 1, 0, 1, 1, 1, 1, 3, t);
                  V(x, y, 0, 1, 1, 1, 1, 1, 3, t); V(x + s, y + s, 1, 0, 1, 1, 1, 1, 3, t); V(x, y + s, 0, 0, 1, 1, 1, 1, 3, t); }
                break;
        }
        if (d?.Behavior == "bucket" && d.State.Find("fill") is { } f)
        {
            double fill = f.Value(st.State) / (double)Math.Max(1, d.Capacity), k = s / 16;
            if (fill > 0) Rect(x + 5 * k, y + (13 - 6 * fill) * k, 6 * k, 6 * fill * k, .24f, .55f, 1f, 1);
        }
        if (count && d != null)
        {   // how much is left of it, along the foot of the slot
            double k = s / 16, by = y + 14 * k; void Bar(double q, float r, float g, float b) { Rect(x + k, by, 14 * k, 1.6 * k, 0, 0, 0, .9f); if (q > 0) Rect(x + k, by, 14 * k * Math.Max(.08, q), k, r, g, b, 1); by -= 2 * k; }
            if (ItemState.Most(d) is > 0 and var most && ItemState.Left(st) is var left && left < most) { double q = (double)left / most; var c = WearCol(q); Bar(q, c.R, c.G, c.B); }
            if (Tools.ChargeField(st) != null) Bar((double)Tools.Charge(st) / Math.Max(1, Tools.MaxCharge(st)), .3f, .65f, 1);
        }
        if (count && st.Count > 1) { string c = st.Count.ToString(); double sc = Math.Max(1, s / 18); Text(c, x + s - TextW(c, sc) - 1, y + s - GH * sc, sc, 1, 1, 1); }
    }
}
