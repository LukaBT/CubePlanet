using System.Globalization;

namespace CubePlanet;

/// <summary>
/// The creative window's second page (E, VESSELS; VESSELS.md section 78): the ready-made vessels (Vessels/Hangar.cs), each a card with its picture, what it is and how big; a click builds it into the
/// world. Under them the last one built: into its seat wherever it is, or taken away again. The search box looks through them too.
/// </summary>
public static partial class UI
{
    static bool vesselTab, effectTab; static double vesselScroll;
    static string HomeText(Hangar.Demo d) => d.Fast > 0 || d.Home == Hangar.Home.Air ? "IN THE AIR" : d.Home switch { Hangar.Home.Water => "ON WATER", Hangar.Home.Space => "IN SPACE", Hangar.Home.Rocket => "LAND OR SPACE", _ => "ON LAND" };
    /// <summary>A button of the creative window (a bench's press too).</summary>
    static bool PalButton(string t, double x, double y, double w, double h, double k, bool on, Col c, bool can = true)
    {
        if (FcPress == t) { FcPress = null; if (can) return true; } bool hot = can && In(x, y, w, h); Rect(x, y, w, h, c.R, c.G, c.B, on ? .38f : hot ? .28f : .12f); Text(t, x + w / 2, y + h / 2 - 3.5 * k * .6, k * .6, on ? 1 : c.R, on ? 1 : c.G, on ? 1 : c.B, can ? 1 : .4f, true); if (!hot || !clicked) return false; clicked = false; Sounds.Ui("click"); return true;
    }
    /// <summary>The two pages' buttons, over the search box.</summary>
    static int palGroup;
    /// <summary>What things are for, two rows of buttons under the search box.</summary>
    static void PaletteGroups(double x, double y, double w, double k)
    {
        int n = ItemGroups.Names.Length, per = (n + 1) / 2; double gap = 1.2 * k, bw = (w - gap * (per - 1)) / per; for (int i = 0; i < n; i++) if (PalButton(ItemGroups.Names[i], x + i % per * (bw + gap), y + i / per * 9.6 * k, bw, 8.8 * k, k, palGroup == i, cBlue)) { palGroup = i; paletteScroll = 0; clicked = false; }
    }
    static void PaletteTabs(double x0, double y0, double pw, double k)
    {
        double w = 44 * k, h = 9.5 * k; if (PalButton("BLOCKS", x0 + 4 * k, y0 + 2 * k, w, h, k, !vesselTab && !effectTab, cBlue)) vesselTab = effectTab = false; if (PalButton("VESSELS", x0 + 4 * k + w + 2 * k, y0 + 2 * k, w, h, k, vesselTab, cBlue)) (vesselTab, effectTab) = (true, false); if (PalButton("EFFECTS", x0 + 4 * k + 2 * (w + 2 * k), y0 + 2 * k, w, h, k, effectTab, cBlue)) (vesselTab, effectTab) = (false, true);
        string t = effectTab ? "CLICK: SUMMON IT" : vesselTab ? "CLICK: BUILD IT HERE" : "CLICK: TAKE A STACK"; Text(t, x0 + pw - TextW(t, k * .5) - 6 * k, y0 + 5 * k, k * .5, .6f, .7f, .8f);
    }
    /// <summary>A vessel's picture, w wide: its tiles of the item textures, what lies between two heights of the screen.</summary>
    static void VesselPicture(Hangar.Demo d, double x, double y, double w, float bright, double from, double to)
    {
        int tw = Hangar.PicW / GameAssets.ItemTexW, th = Hangar.PicH / GameAssets.ItemTexH, first = GameAssets.VesselLayer(d.Picture); if (first <= 0) return; double s = w / tw; float b = bright;
        for (int j = 0; j < th; j++) for (int i = 0; i < tw; i++) { int t = first + j * tw + i; double a = x + i * s, c0 = y + j * s, c = Math.Max(c0, from), e = Math.Min(c0 + s, to); if (e <= c) continue; double v0 = 1 - (c - c0) / s, v1 = 1 - (e - c0) / s; V(a, c, 0, v0, b, b, b, 1, 3, t); V(a + s, c, 1, v0, b, b, b, 1, 3, t); V(a + s, e, 1, v1, b, b, b, 1, 3, t); V(a, c, 0, v0, b, b, b, 1, 3, t); V(a + s, e, 1, v1, b, b, b, 1, 3, t); V(a, e, 0, v1, b, b, b, 1, 3, t); }
    }
    static string Metres(Hangar.Demo d) { double a = Math.Max(d.Long, Math.Max(d.Wide, d.Tall)); return $"{a:0} M {(a >= 300 ? "ACROSS" : d.Tall >= a ? "TALL" : "LONG")}"; }
    static void DrawVesselPage(double x0, double y0, double pw, double ph, double k, string q)
    {
        var l = Hangar.All.Where(d => d.Box != null && (q.Length == 0 || (d.Name + " " + d.About + " " + HomeText(d)).ToLowerInvariant().Replace(' ', '_').Contains(q))).ToList(); double foot = Hangar.LastDemo != null ? 24 * k : 0, top = y0 + 24 * k, view = ph - 28 * k - foot, gap = 3 * k, cw = (pw - 8 * k - 3 * k - gap) / 2, pic = cw * .5, ch = pic * Hangar.PicH / Hangar.PicW + 4 * k; int rows = (l.Count + 1) / 2; double most = Math.Max(0, rows * (ch + gap) - gap - view);
        if (l.Count == 0) Text(Hangar.All.Any(d => d.Box != null) ? "NOTHING MATCHES" : "NO VESSELS: ASSETS/VESSEL_CATALOGUE.TXT IS MISSING", x0 + 4 * k, top + 4 * k, k * .6, .7f, .7f, .75f); if (In(x0, y0, pw, ph)) { vesselScroll = Math.Clamp(vesselScroll - scroll * (ch + gap) * .5, 0, most); scroll = 0; } vesselScroll = Math.Clamp(vesselScroll, 0, most);
        if (most > 0) { double bh = view * view / (view + most), by = top + (view - bh) * vesselScroll / most; Rect(x0 + pw - 3 * k, top, 2 * k, view, 1, 1, 1, .12f); Rect(x0 + pw - 3 * k, by, 2 * k, bh, 1, 1, 1, .6f); }
        for (int i = 0; i < l.Count; i++)
        {
            var d = l[i]; double x = x0 + 4 * k + i % 2 * (cw + gap), y = top + i / 2 * (ch + gap) - vesselScroll; bool press = FcPress == "BUILD " + d.Name.ToUpperInvariant(); if (press) { FcPress = null; clicked = true; } if (!press && (y + ch < top || y > top + view)) continue;
            bool hot = press || In(x, y, cw, ch) && my >= top && my <= top + view; double c0 = Math.Max(y, top), c1 = Math.Min(y + ch, top + view); Rect(x, c0, cw, c1 - c0, 1, 1, 1, hot ? .17f : .06f); VesselPicture(d, x + 1 * k, y + 2 * k, pic, hot ? 1.15f : 1, top, top + view); double tx = x + pic + 3 * k, ty = y + 3 * k, room = cw - pic - 5 * k, ts = k * .55; int n = Math.Max(6, (int)(room / (GW * ts)));
            void Line(string t, float r, float g, float b) { foreach (string s in Wrap(t, n)) { if (ty + 8 * ts > y + ch) return; if (ty >= top && ty + 7 * ts <= top + view) Text(s, tx, ty, ts, r, g, b); ty += 9 * ts; } } Line(d.Name.ToUpperInvariant(), 1, 1, 1); Line(d.About.ToUpperInvariant(), .72f, .76f, .8f); Line($"{Metres(d)}, {CubePlanet.Mass.Text(d.Mass).ToUpperInvariant()}", .55f, .8f, 1); Line(HomeText(d), .6f, .9f, .62f);
            if (hot && clicked) { clicked = false; if (!Hangar.Busy) { CloseScreen(); Hangar.Want(d); return; } }
        }
        if (Hangar.LastDemo == null) return; double fy = y0 + ph - foot; Rect(x0, fy, pw, foot, .16f, .17f, .2f, 1); var v = Hangar.Last; Text(v == null ? $"THE LAST ONE IS GONE" : "LAST BUILT: " + v.Name.ToUpperInvariant(), x0 + 4 * k, fy + 3 * k, k * .6, 1, 1, 1); double bw = 62 * k;
        if (PalButton("SIT IN IT", x0 + 4 * k, fy + 11 * k, bw, 10 * k, k, false, cGood, v != null)) { string no = Hangar.Sit(); CloseScreen(); if (no != null) Note(no, 4); return; }
        if (PalButton("TAKE IT AWAY", x0 + 4 * k + bw + gap, fy + 11 * k, bw, 10 * k, k, false, cBad, v != null)) Note(Hangar.Remove(), 4);
    }
}
