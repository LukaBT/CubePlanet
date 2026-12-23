namespace CubePlanet;

/// <summary>
/// FIND STARS on the universe map: the stars of the kinds switched on and of a width between the slider's two ends, the nearest, the biggest or the smallest first, in a list one can click; on the map
/// they shine and the others fade. Looked for on other threads whenever something is changed (<see cref="Universe.Search"/>).
/// </summary>
public static partial class UI
{
    static readonly (string name, Func<Star, bool> of)[] SfKinds =
    {
        ("RED DWARF", s => s.Kind == StarKind.Main && s.Heat < 3900), ("SUN-LIKE", s => s.Kind == StarKind.Main && s.Heat is >= 3900 and < 7500), ("BLUE STAR", s => s.Kind == StarKind.Main && s.Heat >= 7500),
        ("GIANT", s => s.Kind == StarKind.Giant), ("SUPERGIANT", s => s.Kind == StarKind.Super), ("BROWN DWARF", s => s.Kind == StarKind.Brown), ("WHITE DWARF", s => s.Kind == StarKind.White),
        ("NEUTRON STAR", s => s.Kind == StarKind.Neutron), ("BLACK HOLE", s => s.Kind == StarKind.Hole),
    };
    const double SfLeast = -5, SfMost = 3.4; const int SfList = 14, SfKeep = 300;
    static bool sfOpen; static readonly bool[] sfOn = new bool[9]; static double sfLo = SfLeast, sfHi = SfMost; static int sfSort, sfGrab; static double sfAsk = -1;
    static Task sfTask; static CancellationTokenSource sfStop; static List<Universe.Found> sfFound = new(); static HashSet<long> sfSet = new(); static double sfOut; static bool sfDone = true, sfShow; static (int uni, int rules, long from) sfFor;

    static bool SfFits(Star s) { double r = Math.Log10(Math.Max(s.Radius, 1e-9)); if (sfLo > SfLeast && r < sfLo || sfHi < SfMost && r > sfHi) return false; bool any = false; for (int i = 0; i < sfOn.Length; i++) if (sfOn[i]) { any = true; if (SfKinds[i].of(s)) return true; } return !any; }
    static bool SfAny => sfLo <= SfLeast && sfHi >= SfMost && !sfOn.Contains(true);
    /// <summary>The panel opened (with one kind switched on, if that is asked for).</summary>
    static void SfOpen(string kind = null) { sfOpen = true; fcScroll = 0; mTyping = false; if (Universe.Rules < 2) { kind = null; for (int i = 3; i < sfOn.Length; i++) sfOn[i] = false; } /* (a world of before has none of those) */ if (kind != null) { for (int i = 0; i < sfOn.Length; i++) sfOn[i] = SfKinds[i].name == kind; (sfLo, sfHi) = (SfLeast, SfMost); SfLook(0); } else if (sfFor != (mUni, Universe.Rules, mHome)) SfLook(0); }
    static void SfLook(double wait = .25) => sfAsk = Environment.TickCount64 / 1000.0 + wait;
    static void SfStart()
    {
        sfStop?.Cancel(); var c = sfStop = new(); sfAsk = -1; sfFor = (mUni, Universe.Rules, mHome); sfFound = new(); sfSet = new(); sfOut = 0; sfDone = false; sfShow = true; int u = mUni, sort = sfSort; V3 at = Universe.Where(mUni, mHome); var on = (bool[])sfOn.Clone(); double lo = sfLo, hi = sfHi;
        bool Fits(Star s) { double r = Math.Log10(Math.Max(s.Radius, 1e-9)); if (lo > SfLeast && r < lo || hi < SfMost && r > hi) return false; bool any = false; for (int i = 0; i < on.Length; i++) if (on[i]) { any = true; if (SfKinds[i].of(s)) return true; } return !any; }
        sfTask = Task.Run(() => { Universe.Search(u, at, Fits, sort, SfKeep, (l, ly) => { if (c.IsCancellationRequested) return; sfFound = l; sfSet = l.Select(q => q.Star).ToHashSet(); sfOut = ly; }, c.Token); if (!c.IsCancellationRequested) sfDone = true; });
    }
    static string SfSize(double suns) => suns < 8e-3 ? $"{N0(suns * 695700)} KM" : suns < .1 ? $"{MNum(suns, "0.000")} SUNS" : suns < 10 ? $"{MNum(suns, "0.00")} SUNS" : $"{N0(suns)} SUNS";
    static string SfEnd(double e, bool low) => low && e <= SfLeast ? "THE SMALLEST" : !low && e >= SfMost ? "THE BIGGEST" : SfSize(Math.Pow(10, e));

    /// <summary>Buttons that stay on, in lines as wide as there is room.</summary>
    static void SfSwitches(FcBox b, string[] names, Func<int, bool> on, Action<int> act)
    {
        int per = 3; for (int i0 = 0; i0 < names.Length; i0 += per) { int from = i0; b.Draw(1.8, (x, y, w) => { double each = (w - (per - 1) * 4 * fs) / per; for (int i = from; i < Math.Min(names.Length, from + per); i++) if (FcButton(x + (i - from) * (each + 4 * fs), y, each, names[i], on(i) ? cGood : cWhite, on(i))) { act(i); fcAt = 0; } }); }
    }
    static List<FcBox> SfBoxes()
    {
        double now = Environment.TickCount64 / 1000.0; if (sfAsk >= 0 && now >= sfAsk && sfGrab == 0) SfStart();
        var l = new List<FcBox>(); var a = new FcBox("FIND STARS"); l.Add(a); bool old = Universe.Rules < 2;
        if (old) { FcWrap(a, "THIS WORLD IS FROM BEFORE THE NEW STARS: ALL OF ITS STARS BURN, 0.18 TO 2.2 SUNS WIDE. IT HAS NO BLACK HOLES, GIANTS OR DWARFS OF THE OTHER KINDS. A NEW WORLD HAS THEM.", cWarn); a.Gap(); }
        a.Note("KINDS (NONE ON: ALL OF THEM)"); SfSwitches(a, SfKinds.Take(old ? 3 : 9).Select(k => k.name).ToArray(), i => sfOn[i], i => { sfOn[i] = !sfOn[i]; SfLook(0); });
        a.Gap().Row("WIDTH", $"{SfEnd(sfLo, true)} TO {SfEnd(sfHi, false)}").Draw(1.9, (x, y, w) =>
        {   // a slider with two ends, by the logarithm: a black hole is a hundred million times narrower than a supergiant
            double X(double e) => x + 5 * fs + (e - SfLeast) / (SfMost - SfLeast) * (w - 10 * fs); double h = 5 * fs, my0 = y + 5 * fs; Rect(x, my0 - fs, w, 2 * fs, 1, 1, 1, .15f); Rect(X(sfLo), my0 - fs, X(sfHi) - X(sfLo), 2 * fs, cGood.R, cGood.G, cGood.B, .8f);
            foreach (double e in new[] { -5.0, -4, -3, -2, -1, 0, 1, 2, 3 }) Rect(X(e) - S * .5, my0 - 3 * fs, S, 6 * fs, 1, 1, 1, e == 0 ? .5f : .18f); Text("THE SUN", X(0), my0 + 6 * fs, fs * .85, cDim.R, cDim.G, cDim.B, 1, true);
            bool over = my > y - 3 * fs && my < y + 14 * fs && mx > x - 6 * fs && mx < x + w + 6 * fs; if (clicked && over) { clicked = false; sfGrab = Math.Abs(mx - X(sfLo)) < Math.Abs(mx - X(sfHi)) || mx < X(sfLo) ? 1 : 2; if (Math.Abs(X(sfHi) - X(sfLo)) < fs && mx > X(sfHi)) sfGrab = 2; }
            if (sfGrab != 0) { if (!down) { sfGrab = 0; SfLook(0); } else { double e = Math.Clamp(Math.Round((SfLeast + (mx - x - 5 * fs) / (w - 10 * fs) * (SfMost - SfLeast)) * 20) / 20, SfLeast, SfMost); if (sfGrab == 1) sfLo = Math.Min(e, sfHi - .05); else sfHi = Math.Max(e, sfLo + .05); } }
            for (int k = 0; k < 2; k++) { double hx = X(k == 0 ? sfLo : sfHi); var c = sfGrab == k + 1 ? cWarn : cWhite; Rect(hx - 2.5 * fs, my0 - h, 5 * fs, 2 * h, c.R, c.G, c.B, 1); }
        });
        a.Row("7 KM", "2,500 SUNS"); a.Buttons(("ANY SIZE", false, () => { (sfLo, sfHi) = (SfLeast, SfMost); SfLook(0); }), ("SMALLER THAN THE SUN", false, () => { (sfLo, sfHi) = (SfLeast, 0); SfLook(0); }), ("BIGGER", false, () => { (sfLo, sfHi) = (0, SfMost); SfLook(0); }));
        a.Gap(); SfSwitches(a, new[] { "NEAREST", "BIGGEST", "SMALLEST" }, i => sfSort == i, i => { sfSort = i; SfLook(0); });
        if (!old) a.Buttons(("THE BLACK HOLE IN THE MIDDLE", false, () => SfGo(Universe.Middle)));
        var found = sfFound; var b = new FcBox(found.Count == 0 ? "FOUND" : $"FOUND ({(found.Count >= SfKeep ? $"THE FIRST {SfKeep}" : N0(found.Count))})"); l.Add(b);
        if (!sfDone) b.Note($"LOOKING: {N0(sfOut)} LIGHT YEARS OUT SO FAR ...", cWarn); else if (found.Count == 0) FcWrap(b, sfOn.Contains(true) && (sfLo > SfLeast || sfHi < SfMost) ? "NOTHING IS BOTH OF THESE KINDS AND OF THIS WIDTH. TRY ANY SIZE." : "NOTHING NEAR HERE", cBad); else b.Note(sfSort == 0 ? "FROM WHERE YOU ARE, THE NEAREST FIRST" : $"OF ALL WITHIN {N0(sfOut)} LIGHT YEARS OF YOU");
        foreach (var f in found.Take(SfList))
            b.Draw(2.5, (x, y, w) =>
            {
                bool over = mx > x && mx < x + w && my > y && my < y + 2.35 * lh && my < fcBottom && my > fcTop, here = f.Star == mStar; Rect(x, y, w, 2.35 * lh, 1, 1, 1, here ? .16f : over ? .11f : .04f); var (r, g, bl) = StarCol(f.What); double q = 3 * fs; Rect(x + 4 * fs, y + 5 * fs, 2 * q, 2 * q, r, g, bl, 1);
                string size = SfSize(f.What.Radius), far = $"{MNum(f.Ly, f.Ly < 100 ? "0.0" : "N0")} LIGHT YEARS"; Text(f.What.What.ToUpperInvariant() + (f.What.Fed > 0 ? ", WITH A DISC" : ""), x + 16 * fs, y + 2 * fs, fs, cWhite.R, cWhite.G, cWhite.B); Text(size, x + w - TextW(size, fs) - 4 * fs, y + 2 * fs, fs, cWhite.R, cWhite.G, cWhite.B);
                Text($"{MNum(f.What.Mass, "0.00")} SUNS HEAVY", x + 16 * fs, y + 2 * fs + lh, fs, cDim.R, cDim.G, cDim.B); Text(far, x + w - TextW(far, fs) - 4 * fs, y + 2 * fs + lh, fs, cDim.R, cDim.G, cDim.B); if (over && clicked) { clicked = false; SfGo(f.Star); }
            });
        if (sfDone && sfShow && found.Count > 0) { sfShow = false; if (mStar != mHome) GoStar(mHome); GoBody(null, false); mWantDist = Math.Max(8, found.Take(SfList).Max(q => q.Ly)) * 2.9 * LightYear; } // (so that those of the list are in view)
        return l;
    }
    /// <summary>To a star of the list: what it is and its planets, and a way back to the list.</summary>
    static void SfGo(long n) { sfOpen = false; mPick = null; mPickStar = n; fcScroll = 0; GoStar(n); mWantDist = n == Universe.Middle ? mStarIs.Radius * 695700 * 12 : Math.Clamp(SystemKm() * 3.2, mStarIs.Radius * 695700 * 8, 1e12); }
}
