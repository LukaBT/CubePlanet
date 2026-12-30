using System.Globalization;

namespace CubePlanet;

/// <summary>
/// What the panels of the map and of the ship's screen are made of besides <see cref="FcBox"/>'s own rows: numbers to type, long texts, rows and wide buttons to click, an answer in green or red, parts
/// that fold away. The same everywhere, so that one learns them once.
/// </summary>
public static partial class UI
{
    const double Deg = Math.PI / 180;
    /// <summary>A number to type: a click on it (or on another one, or Enter) sets it, an empty one goes back to none.</summary>
    static void FcField(FcBox b, string label, string key, string shown, Action<string> set)
    {
        b.Draw(1.5, (x, y, w) =>
        {
            bool typing = fcTyping as string == key; double bw = w * .44, bx = x + w - bw, h = 13 * fs; Text(label, x, y + 3 * fs, fs, cDim.R, cDim.G, cDim.B); if (FcPress == key) { mx = bx + 4; my = y + 4; clicked = true; FcPress = null; }
            bool hot = In(bx, y, bw, h); Rect(bx, y, bw, h, 1, 1, 1, typing ? .26f : hot ? .18f : .1f); string t = typing ? fcName + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : "") : shown; var c = typing ? cWarn : cWhite; Text(t, bx + 4 * fs, y + 3 * fs, fs, c.R, c.G, c.B);
            if (hot && clicked) { clicked = false; if (!typing) { if (fcTyping is string && fcName.Length > 0) FcCommit(true); FcType(key, set); } }
        });
    }
    static bool FcNumber(string s, out double v) => double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    static void FcBadNumber(string s) => Note($"\"{s}\" is not a number", 3);
    static string FcKm(double m) => (m / 1000).ToString(Math.Abs(m) < 1e6 ? "0.00" : "N1", IC) + " KM";
    static string FcDeg(double rad) => (rad / Deg).ToString("0.00", IC) + " DEG";
    /// <summary>A long text in lines of a box.</summary>
    static void FcWrap(FcBox b, string t, Col? c = null)
    {
        const int N = 42; foreach (string part in t.ToUpperInvariant().Split('\n')) { string line = ""; foreach (string word in part.Split(' ')) { if (line.Length > 0 && line.Length + 1 + word.Length > N) { b.Note(line, c); line = " "; } line += (line.Length > 0 && line != " " ? " " : "") + word; } if (line.Trim().Length > 0) b.Note(line, c); }
    }

    /// <summary>One press of a thing drawn here: hovered, clicked (or named by a bench).</summary>
    static bool RowHit(string name, double x, double y, double w, double h, out bool hot)
    {
        hot = In(x, y, w, h) && my > fcTop - 2 && my < fcBottom + 2; if (FcPress == name) { FcPress = null; mx = x + w / 2; my = y + h / 2; hot = true; clicked = false; Sounds.Ui("click"); return true; } if (!hot || !clicked) return false; clicked = false; Sounds.Ui("click"); return true;
    }
    /// <summary>A row that can be clicked: a place, a ship, a pad.</summary>
    static FcBox Pick(this FcBox b, string left, string right, Action act, bool on = false, Col? c = null) => b.Draw(1.35, (x, y, w) =>
    {
        bool go = RowHit(left, x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 13 * fs, out bool hot); var k = c ?? cWhite; Rect(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 13 * fs, cBlue.R, cBlue.G, cBlue.B, on ? .32f : hot ? .24f : .08f); double room = w - TextW(right, fs) - 10 * fs; int n = Math.Max(3, (int)(room / (GW * fs)));
        Text(left.Length > n ? left[..n] : left, x + 3 * fs, y + 1.5 * fs, fs, k.R, k.G, k.B); Text(right, x + w - TextW(right, fs) - 2 * fs, y + 1.5 * fs, fs, cDim.R, cDim.G, cDim.B); if (go) act();
    });
    /// <summary>One of a few things to do: what, and in a line what that means.</summary>
    static FcBox Big(this FcBox b, string what, string about, Action act, Col? c = null) => b.Named(what).Draw(2.95, (x, y, w) =>
    {
        bool go = RowHit(what, x - 2 * fs, y - 1 * fs, w + 4 * fs, 28 * fs, out bool hot); var k = c ?? cBlue; Rect(x - 2 * fs, y - 1 * fs, w + 4 * fs, 28 * fs, k.R, k.G, k.B, hot ? .3f : .13f); Rect(x - 2 * fs, y - 1 * fs, 2 * fs, 28 * fs, k.R, k.G, k.B, 1);
        Text(what, x + 6 * fs, y + 4 * fs, fs * 1.15, cWhite.R, cWhite.G, cWhite.B); Text(about, x + 6 * fs, y + 16 * fs, fs, cDim.R, cDim.G, cDim.B); Text(">", x + w - 8 * fs, y + 10 * fs, fs * 1.15, k.R, k.G, k.B); if (go) act();
    });
    /// <summary>The one button that does it. ask: a first click only asks.</summary>
    static FcBox Go(this FcBox b, string what, Action act, bool ask = false, Col? c = null) => b.Draw(2.15, (x, y, w) =>
    {
        string key = "GO " + what; bool asking = ask && fcAsk == key && Environment.TickCount64 < fcAskT; var k = asking ? cWarn : c ?? cGood; string t = asking ? "SURE? CLICK AGAIN" : what; bool go = RowHit(what, x, y, w, 19 * fs, out bool hot); Rect(x, y, w, 19 * fs, k.R, k.G, k.B, hot ? .5f : .3f); Text(t, x + w / 2, y + 5.5 * fs, fs * 1.15, 1, 1, 1, 1, true);
        if (go) { if (ask && !asking) { fcAsk = key; fcAskT = Environment.TickCount64 + 3000; } else { fcAsk = null; act(); fcAt = 0; } }
    });
    /// <summary>Yes or no, and why: on a green or a red ground.</summary>
    static FcBox Say(this FcBox b, bool ok, string text)
    {
        var l = Wrap(text.ToUpperInvariant(), 41); var k = ok ? cGood : cBad; return b.Draw(l.Count + .9, (x, y, w) => { Rect(x - 2 * fs, y - 2 * fs, w + 4 * fs, l.Count * lh + 5 * fs, k.R, k.G, k.B, .16f); for (int i = 0; i < l.Count; i++) Text(l[i], x + 3 * fs, y + 1.5 * fs + i * lh, fs, k.R, k.G, k.B); });
    }
    /// <summary>What is folded out now; a box whose title opens and closes it.</summary>
    static readonly HashSet<string> unfolded = new();
    static FcBox Fold(string title, string key = null) => new(title) { Fold = key ?? title };
}
