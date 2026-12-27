namespace CubePlanet;

/// <summary>
/// Round gauges and the air panel at the top right (README, "The screen"): the pressure, the temperature and the radiation where the player is, each a dial with its number in the middle, what
/// the air is made of as a bar under them, and in a sealed room whether it holds. The drawing helpers here have soft edges (a line or an arc fades out over a pixel).
/// </summary>
public static partial class UI
{
    // ---------- drawing with soft edges
    static void Quad(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, Col c, double a01, double a23)
    {
        V(x0, y0, 0, 0, c.R, c.G, c.B, (float)a01, 0, 0); V(x1, y1, 0, 0, c.R, c.G, c.B, (float)a01, 0, 0); V(x2, y2, 0, 0, c.R, c.G, c.B, (float)a23, 0, 0); V(x0, y0, 0, 0, c.R, c.G, c.B, (float)a01, 0, 0); V(x2, y2, 0, 0, c.R, c.G, c.B, (float)a23, 0, 0); V(x3, y3, 0, 0, c.R, c.G, c.B, (float)a23, 0, 0);
    }
    static void Stroke(double x0, double y0, double x1, double y1, double w, Col c, double a)
    {
        double dx = x1 - x0, dy = y1 - y0, l = Math.Sqrt(dx * dx + dy * dy); if (l < 1e-6 || a <= 0) return; double nx = -dy / l, ny = dx / l, h = Math.Max(0, w / 2 - .5), o = h + 1;
        Quad(x0 + nx * h, y0 + ny * h, x1 + nx * h, y1 + ny * h, x1 - nx * h, y1 - ny * h, x0 - nx * h, y0 - ny * h, c, a, a); Quad(x0 + nx * h, y0 + ny * h, x1 + nx * h, y1 + ny * h, x1 + nx * o, y1 + ny * o, x0 + nx * o, y0 + ny * o, c, a, 0); Quad(x0 - nx * h, y0 - ny * h, x1 - nx * h, y1 - ny * h, x1 - nx * o, y1 - ny * o, x0 - nx * o, y0 - ny * o, c, a, 0);
    }
    /// <summary>A piece of a ring (r0 0: of a disc) from one angle to another: degrees clockwise from straight up.</summary>
    static void Arc(double cx, double cy, double r0, double r1, double from, double to, Col c, double a)
    {
        if (to <= from || a <= 0) return; int n = Math.Clamp((int)((to - from) / 360 * r1 * 1.6), 2, 120); double px = 0, py = 0;
        for (int i = 0; i <= n; i++)
        {
            double q = (from + (to - from) * i / n) * Math.PI / 180, x = Math.Sin(q), y = -Math.Cos(q);
            if (i > 0) { Quad(cx + px * r0, cy + py * r0, cx + x * r0, cy + y * r0, cx + x * r1, cy + y * r1, cx + px * r1, cy + py * r1, c, a, a); Quad(cx + px * r1, cy + py * r1, cx + x * r1, cy + y * r1, cx + x * (r1 + 1), cy + y * (r1 + 1), cx + px * (r1 + 1), cy + py * (r1 + 1), c, a, 0); if (r0 > 2) Quad(cx + px * r0, cy + py * r0, cx + x * r0, cy + y * r0, cx + x * (r0 - 1), cy + y * (r0 - 1), cx + px * (r0 - 1), cy + py * (r0 - 1), c, a, 0); }
            px = x; py = y;
        }
    }
    static void Disc(double cx, double cy, double r, Col c, double a) => Arc(cx, cy, 0, r, 0, 360, c, a);
    /// <summary>An arrow from a point, its tip at the end.</summary>
    static void Arrow(double x0, double y0, double x1, double y1, double w, Col c, double a)
    {
        double dx = x1 - x0, dy = y1 - y0, l = Math.Sqrt(dx * dx + dy * dy); if (l < 1) return; dx /= l; dy /= l; double hd = Math.Min(l, w * 3), bx = x1 - dx * hd, by = y1 - dy * hd; if (l > hd) Stroke(x0, y0, bx, by, w, c, a); double hw = hd * .62; Tri(x1, y1, bx - dy * hw, by + dx * hw, bx + dy * hw, by - dx * hw, c.R, c.G, c.B, (float)a);
    }
    /// <summary>The small text of the panels: sharp at any window size (a font of dots drawn under its own size loses some).</summary>
    static double Ts => Math.Max(1, S * .75);
    /// <summary>The panels' unit: their small text fits it whatever the window.</summary>
    static double U => Ts / .75;
    static void Say(string t, double x, double y, Col c, double sc = 0, int align = -1, double a = 1) { if (sc == 0) sc = Ts; double w = TextW(t, sc) - sc; Text(t, align < 0 ? x : align == 0 ? x - w / 2 : x - w, y, sc, c.R, c.G, c.B, (float)a); }
    static void Panel(double x, double y, double w, double h) { Rect(x, y, w, h, .02f, .035f, .055f, .5f); Rect(x, y, w, S * .5 + .5, cBlue.R, cBlue.G, cBlue.B, .35f); }

    // ---------- dials
    static Col Mix(Col a, Col b, double k) => new((float)(a.R + (b.R - a.R) * k), (float)(a.G + (b.G - a.G) * k), (float)(a.B + (b.B - a.B) * k));
    const double DialFrom = -130, DialTo = 130;
    /// <summary>A dial: the track with its good part marked, filled to f (0..1) in the colour, the number and its unit in the middle, its name under it.</summary>
    static void Dial(double cx, double cy, double r, double f, double good0, double good1, Col c, string name, string num, string unit)
    {
        double At(double q) => DialFrom + (DialTo - DialFrom) * Math.Clamp(q, 0, 1); double th = r * .13; Disc(cx, cy, r + 2 * S, new(.02f, .035f, .055f), .55); Arc(cx, cy, r - th, r, DialFrom, DialTo, cWhite, .13); if (good1 > good0) Arc(cx, cy, r - th * 1.7, r - th * 1.35, At(good0), At(good1), cGood, .55);
        Arc(cx, cy, r - th, r, DialFrom, At(f), c, .95); double q = At(f) * Math.PI / 180, sx = Math.Sin(q), sy = -Math.Cos(q); Stroke(cx + sx * (r - th * 2.1), cy + sy * (r - th * 2.1), cx + sx * (r + S), cy + sy * (r + S), 1.6 * S, cWhite, 1);
        double big = S > 1 && TextW(num, S * 1.25) < r * 1.35 ? S * 1.25 : S; Say(num, cx, cy - 4.5 * big, cWhite, big, 0); Say(unit, cx, cy + 5.5 * Math.Max(big, Ts), cDim, Ts, 0); Say(name, cx, cy + r * .74 + 1.5 * S, c, Ts, 0);
    }

    // ---------- what is measured (twice a second is plenty)
    static double envBar, envT, envFeel, envO2; static string envFeelOf, envWhere, envBreath, envRoom; static double[] envMix; static bool envLeak;
    static readonly Col[] gasCol = { new(.85f, .9f, 1), new(.38f, .72f, 1), new(.42f, .5f, .78f), new(.72f, .5f, .95f), new(.85f, .62f, .38f) }; static readonly string[] gasSign = { "H2", "O2", "N2", "AR", "CO2" };
    static readonly (double t, double f)[] warmth = { (-273.15, 0), (-150, .14), (-50, .3), (0, .42), (20, .5), (40, .58), (100, .72), (500, .88), (3000, 1) };
    static double WarmthAt(double c) { for (int i = 1; i < warmth.Length; i++) if (c < warmth[i].t) { var (a, b) = (warmth[i - 1], warmth[i]); return a.f + (b.f - a.f) * Math.Clamp((c - a.t) / (b.t - a.t), 0, 1); } return 1; }
    static Col WarmthCol(double c) => c < -50 ? new(.45f, .55f, 1) : c < 0 ? Mix(new(.45f, .55f, 1), new(.4f, .85f, 1), (c + 50) / 50) : c < 18 ? Mix(new(.4f, .85f, 1), cGood, c / 18) : c < 30 ? cGood : c < 50 ? Mix(cGood, cWarn, (c - 30) / 20) : c < 120 ? Mix(cWarn, cBad, (c - 50) / 70) : cBad;
    static double PressureAt(double bar) => bar <= 1e-6 ? 0 : Math.Clamp((Math.Log10(bar) + 6) / 9, 0, 1); // (a millionth of a bar to 1,000)
    static double RaysAt(double usv) => Math.Clamp((Math.Log10(Math.Max(usv, .01)) + 2) / 9, 0, 1); // (a hundredth of a uSv an hour to 10 Sv)

    /// <summary>The panel at the top right: three dials, the air's make-up, the room.</summary>
    static void DrawAir()
    {
        AirLine(); if (raysText == null || (uint)(ChunkLoader.frameNo - raysFrame) >= 12) { raysFrame = ChunkLoader.frameNo; raysText = Radiation.Line(new V3(Camera.C.x, Camera.C.y, Camera.C.z)); envBreath = Breathing.Hud()?.Trim(); }
        double u = U, r = 21 * u, gap = 7 * u, w = 6 * r + 4 * gap, x = W - w - 6 * S, y = 6 * S, cy = y + gap + r; if (w > W * .45) return; bool gasHere = envBar > 0 && envMix != null; double line = 9.5 * Ts; var rows = new List<(string t, Col c)>();
        if (envFeelOf != null) rows.Add(($"FEELS LIKE {envFeel:0} C ({envFeelOf})", WarmthCol(envFeel))); if (Radiation.Now >= 100) rows.Add(($"RADIATION FROM {Radiation.From}{(5e6 / Radiation.Now is < 24 and var hours ? $": DEADLY IN {(hours >= 1 ? $"{hours:0} H" : hours * 60 >= 1 ? $"{hours * 60:0} MIN" : $"{Math.Max(1, hours * 3600):0} S")}" : "")}", Radiation.Now < 5e6 / 24 ? cWarn : cBad));
        if (Weather.Any && envRoom == null && WeatherLook.Here.T != 0 && new V3(Camera.C.x, Camera.C.y, Camera.C.z) is var cw && cw.Len < RC1) { var wn = WeatherLook.Here; rows.Add(($"{Weather.Name(wn)}, {Weather.WindText(wn, cw)}", wn.Storm > .3 || wn.Dust > .6 || wn.Wind.Len > 15 ? cWarn : cDim)); }
        if (envRoom != null) rows.Add((envRoom, envLeak ? cBad : cDim)); if (envBreath != null) foreach (string q in envBreath.Split("  ")) rows.Add((q, q.StartsWith("NO AIR") || q.StartsWith("DANG") ? cBad : cWarn));
        int fit = (int)((w - 2 * gap) / (GW * Ts)); var cut = new List<(string t, Col c)>(); foreach (var (t, c) in rows) foreach (string p in Wrap(t, fit)) cut.Add((p, c)); double h = 2 * gap + 2 * r + (gasHere ? 5 * u + line + 4 * u : 0) + cut.Count * line; Panel(x, y, w, h);
        bool fine = envO2 >= Breathing.LowO2 && envBar < 4; Dial(x + gap + r, cy, r, PressureAt(envBar), PressureAt(.5), PressureAt(2), envBar <= 0 ? cBad : fine ? cGood : envO2 >= Breathing.NoO2 ? cWarn : cBad, "AIR", envBar <= 0 ? "NONE" : envBar >= 100 ? envBar.ToString("0", IC) : envBar >= 1 ? envBar.ToString("0.00", IC) : envBar >= .001 ? envBar.ToString("0.000", IC) : envBar.ToString("0E0", IC), envBar <= 0 ? "VACUUM" : "BAR");
        double tc = envT - 273.15; Dial(x + 2 * gap + 3 * r, cy, r, WarmthAt(tc), WarmthAt(10), WarmthAt(30), WarmthCol(tc), "TEMP", tc.ToString(Math.Abs(tc) < 100 ? "0.0" : "0", IC), "\u00B0C");
        var (num, unit) = Radiation.Parts(Radiation.Now); Dial(x + 3 * gap + 5 * r, cy, r, RaysAt(Radiation.Now), 0, RaysAt(1), Radiation.Now < 100 ? cGood : Radiation.Now < 5e6 / 24 ? cWarn : cBad, "RADIATION", num, unit);
        double ty = cy + r + 5 * u;
        if (gasHere)
        {   // what the air is made of: a bar in colours, the names of the biggest shares under it
            double bx = x + gap, bw = w - 2 * gap, at = bx, all = envMix.Sum(); var order = Enumerable.Range(0, Math.Min(envMix.Length, Substance.Count)).Where(i => all > 0 && envMix[i] / all >= 1e-5).OrderByDescending(i => envMix[i]).ToList();
            foreach (int i in order) { double q = envMix[i] / all * bw; Rect(at, ty, q, 4 * u, gasCol[i].R, gasCol[i].G, gasCol[i].B, .9f); at += q; } double lx = bx; foreach (int i in order) { string t = $"{gasSign[i]} {Composition.Percent(envMix[i] / all * 100).Replace(" ", "")}"; double tw = TextW(t, Ts) + 5 * u; if (lx + tw > x + w) break; Rect(lx, ty + 6.5 * u + 1.5 * Ts, 3 * u, 3 * u, gasCol[i].R, gasCol[i].G, gasCol[i].B, 1); Say(t, lx + 4.5 * u, ty + 6.5 * u, cWhite); lx += tw + 4 * u; }
            if (!Captive && In(x, y, w, h) && mixText != null) { var tips = mixText.Split("   "); double hh = tips.Length * line + 4 * u, hw = tips.Max(q => TextW(q, Ts)) + 8 * u, hx = Math.Max(4, x - hw - 4 * u); Panel(hx, y, hw, hh); for (int i = 0; i < tips.Length; i++) Say(tips[i], hx + 4 * u, y + 3 * u + i * line, cWhite); }
            ty += 9 * u + line;
        }
        foreach (var (t, c) in cut) { Say(t, x + gap, ty, c); ty += line; }
    }
    /// <summary>The mouse turns the view (there is no pointer on the screen).</summary>
    public static bool Captive;
    static List<string> Wrap(string t, int n) { var l = new List<string>(); string line = ""; foreach (string word in t.Split(' ')) { if (line.Length > 0 && line.Length + 1 + word.Length > n) { l.Add(line); line = ""; } line += (line.Length > 0 ? " " : "") + word; } if (line.Length > 0) l.Add(line); return l; }
}
