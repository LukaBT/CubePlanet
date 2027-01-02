using System.Globalization;

namespace CubePlanet;

/// <summary>
/// The flight computer (VESSELS.md section 35): Tab in a pod's seat opens it, Tab or Esc closes it. A strip along the top (how the ship flies,
/// its cabin, its power, what is wrong) over pages of boxes: the ship (its picture, its stages), engines, cabin, power: is it all right? (Where to fly it: the map, MapMission.cs.) The game runs on behind it and the flight
/// keys still fly. Its numbers are <see cref="FlightData"/>'s, taken again four times a second; a box is a list of rows, the boxes fill as
/// many columns as fit, and the mouse wheel scrolls.
/// </summary>
public static partial class UI
{
    public static bool fcOpen; static int fcPage; static double fcScroll, fcHeight; static bool fcWhole;
    public static readonly string[] FcPages = { "SHIP", "ENGINES", "CABIN", "POWER" };
    static FlightData fd; static List<FlightData.RoomInfo> fcRooms = new(); static List<FlightData.Grid> fcGrids = new(); static List<(string text, bool red)> fcAlarms = new(); static long fcAt; static Vessel fcV;
    static string fcAsk; static long fcAskT; // a button that asks to be clicked again
    static object fcTyping; static Action<string> fcKeep; static string fcName = "";
    /// <summary>A name is being typed (a room's, an engine group's): the keyboard is the box's.</summary>
    public static bool FcEditing => (fcOpen || mapOpen) && fcTyping != null;
    static void FcType(object what, Action<string> keep) { fcTyping = what; fcKeep = keep; fcName = ""; }
    public static void FcChar(char c) { c = char.ToUpperInvariant(c); if (fcTyping != null && fcName.Length < EngineGroup.MaxName && FONT.ContainsKey(c)) fcName += c; }
    public static void FcBackspace() { if (fcName.Length > 0) fcName = fcName[..^1]; }
    public static void FcCommit(bool keep) { if (keep && fcTyping != null) fcKeep(fcName); fcTyping = null; fcAt = 0; }

    public static void ToggleFlightComputer() { if (fcOpen) { CloseFlightComputer(); return; } if (!Pilot.Seated) return; CloseScreen(); settingsOpen = false; toastT = 0; fcOpen = true; fcAt = 0; }
    public static void CloseFlightComputer() { fcOpen = false; fcTyping = null; fcAsk = null; fcPaint = false; }
    public static void FcGo(int page) { fcPage = Math.Clamp(page, 0, FcPages.Length - 1); fcScroll = 0; fcTyping = null; }

    // ---------- text of numbers ----------
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    static string FcT(double kg) => kg < 1000 ? kg.ToString(kg < 10 ? "0.0" : "0", IC) + " KG" : kg < 1e8 ? (kg / 1000).ToString(kg < 1e5 ? "N1" : "N0", IC) + " T" : (kg / 1e6).ToString("N1", IC) + " KT";
    static string FcN(double n) => n >= 1e6 ? (n / 1e6).ToString("N1", IC) + " MN" : (n / 1000).ToString("N1", IC) + " KN";
    static string FcP(double f) => (f * 100).ToString(f is > 0 and < .0995 ? "0.0" : "0", IC) + "%";
    static string FcE(double e) => Units.P(e);
    static string N0(double v) => v.ToString("N0", IC);

    // ---------- boxes ----------
    readonly record struct Col(float R, float G, float B);
    static readonly Col cWhite = new(.93f, .95f, .97f), cDim = new(.6f, .7f, .78f), cGood = new(.5f, .93f, .58f), cBad = new(1, .47f, .42f), cWarn = new(1, .84f, .36f), cBlue = new(.47f, .77f, 1);
    static Col PropCol(string id) => id switch { "liquid_oxygen" => new(.4f, .66f, 1), "liquid_methane" => new(1, .6f, .28f), "liquid_hydrogen" => new(.8f, .86f, .95f), "liquid_argon" => new(.74f, .52f, 1), _ => new(.5f, .7f, .6f) };
    static readonly Col[] stageCol = { new(.36f, .5f, .64f), new(.62f, .68f, .74f), new(.45f, .62f, .5f), new(.66f, .56f, .42f), new(.56f, .48f, .66f) };
    /// <summary>A box: a title and rows, each with its height (in lines) and how it is drawn.</summary>
    sealed class FcBox
    {
        public string Title; public readonly List<(double h, Action<double, double, double> draw)> Rows = new(); public double Lines => Shut ? 1.25 : 1.7 + Rows.Sum(r => r.h);
        /// <summary>A part that folds away: a click on its title opens it (by this name) and closes it.</summary>
        public string Fold; /// <summary>One step back: a button at the end of its title.</summary>
        public Action Back; public bool Shut => Fold != null && !unfolded.Contains(Fold);
        /// <summary>The column it keeps (-1: under the shortest): boxes that change must not move the buttons of others under the mouse.</summary>
        public int Col = -1;
        public FcBox(string t) { Title = t; }
        /// <summary>Its big buttons (tests).</summary>
        public readonly List<string> Bigs = new(); internal FcBox Named(string big) { Bigs.Add(big); return this; }
        public FcBox Row(string label, string value, Col? c = null)
        { Rows.Add((1, (x, y, w) => { var k = c ?? cWhite; double room = w - TextW(value, fs) - 2 * GW * fs; int n = Math.Max(0, (int)(room / (GW * fs))); Text(label.Length > n ? label[..n] : label, x, y, fs, cDim.R, cDim.G, cDim.B); Text(value, x + w - TextW(value, fs) + fs, y, fs, k.R, k.G, k.B); })); return this; }
        public FcBox Note(string t, Col? c = null)
        {
            var k = c ?? cDim; Rows.Add((1, (x, y, w) => { int n = Math.Max(4, (int)(w / (GW * fs))); Text(t.Length > n ? t[..n] : t, x, y, fs, k.R, k.G, k.B); })); return this;
        }
        public FcBox Bar(double f, Col c) { Rows.Add((.75, (x, y, w) => { Rect(x, y, w, 4 * fs, 1, 1, 1, .12f); Rect(x, y, w * Math.Clamp(f, 0, 1), 4 * fs, c.R, c.G, c.B, 1); })); return this; }
        public FcBox Gap() { Rows.Add((.5, (_, _, _) => { })); return this; }
        public FcBox Draw(double lines, Action<double, double, double> d) { Rows.Add((lines, d)); return this; }
        /// <summary>Buttons in a line; ask: the first click only asks ("SURE?"), a second within 3 s does it.</summary>
        public FcBox Buttons(params (string text, bool ask, Action act)[] bs)
        {
            Rows.Add((1.8, (x, y, w) =>
            {
                double bx = x;
                foreach (var (text, ask, act) in bs)
                {
                    string key = Title + text; bool asking = fcAsk == key && Environment.TickCount64 < fcAskT; string t = asking ? "SURE? CLICK AGAIN" : text; double bw = TextW(t, fs) + 8 * fs;
                    if (bx > x && bx + bw > x + w) break;
                    if (FcButton(bx, y, bw, t, asking ? cWarn : ask ? cBad : cWhite)) { if (ask && !asking) { fcAsk = key; fcAskT = Environment.TickCount64 + 3000; } else { fcAsk = null; act(); fcAt = 0; } }
                    bx += bw + 5 * fs;
                }
            })); return this;
        }
    }
    static double fs = 1, lh = 12, fcTop, fcBottom;
    /// <summary>--fccheck: the mouse put on the button with this text and clicked when it is drawn next.</summary>
    public static string FcPress;
    static bool FcButton(double x, double y, double w, string t, Col c, bool on = false)
    {
        double h = 13 * fs; if (FcPress == t) { mx = x + w / 2; my = y + h / 2; clicked = true; FcPress = null; } bool hot = In(x, y, w, h); Rect(x, y, w, h, c.R, c.G, c.B, on ? .3f : hot ? .25f : .12f); Text(t, x + w / 2, y + 3 * fs, fs, c.R, c.G, c.B, 1, true);
        if (!hot || !clicked) return false; clicked = false; Sounds.Ui("click"); return true;
    }

    static void DrawFlightComputer()
    {
        if (!fcOpen) return; if (!Pilot.Seated) { CloseFlightComputer(); return; }
        var v = Pilot.V; long now = Environment.TickCount64; var pod = (Pilot.PX, Pilot.PY, Pilot.PZ);
        if (fd == null || fcV != v || now >= fcAt)
        {
            fcV = v; fcAt = now + 250; fd = FlightData.Make(v, pod, !fcWhole); fcRooms = FlightData.Rooms(v, pod, fd); fcGrids = FlightData.Power(v, fd); fcAlarms = FlightData.Alarms(v, fd, fcRooms, fcGrids);
        }
        fs = S * (W >= 1180 * S ? 1.25 : 1); lh = 11.5 * fs;
        double m = 10 * S, x = m, y = m, w = W - 2 * m, h = H - 2 * m, pad = 8 * fs; Rect(x, y, w, h, .03f, .05f, .08f, .9f); Rect(x, y, w, 2 * S, cBlue.R, cBlue.G, cBlue.B, .8f);
        y += pad; FcStrip(v, x + pad, ref y, w - 2 * pad);
        // pages
        double tx = x + pad;
        for (int i = 0; i < FcPages.Length; i++) { double tw = TextW(FcPages[i], fs) + 12 * fs; if (FcButton(tx, y, tw, FcPages[i], i == fcPage ? cBlue : cDim, i == fcPage)) FcGo(i); tx += tw + 4 * fs; }
        if (fd.CanSplit) { string t = fcWhole ? "SHOWING: SHIP AND STATION" : "SHOWING: THE SHIP"; double tw = TextW(t, fs) + 12 * fs; if (FcButton(tx + 8 * fs, y, tw, t, cWhite)) { fcWhole = !fcWhole; fcAt = 0; } }
        { double tw = TextW("CLOSE (TAB)", fs) + 12 * fs; if (FcButton(x + w - pad - tw, y, tw, "CLOSE (TAB)", cDim)) { CloseFlightComputer(); return; } double mw = TextW("MAP AND MISSIONS (M)", fs) + 12 * fs; if (FcButton(x + w - pad - tw - mw - 5 * fs, y, mw, "MAP AND MISSIONS (M)", cWarn)) { ToggleMap(); return; } }
        y += 13 * fs + pad;
        fcTop = y; fcBottom = H - m - pad;
        FcBoxes(fcPage switch { 0 => FcOverview(v), 1 => FcEngines(v), 2 => FcRoomsPage(), _ => FcPower() }, x + pad, y, w - 2 * pad);
    }
    /// <summary>The boxes into as many columns as fit a width, from fcTop to fcBottom, each under the shortest one; scrolled by the wheel.</summary>
    static void FcBoxes(List<FcBox> boxes, double x, double y, double w)
    {
        double gap = 6 * fs, cw0 = 46 * GW * fs; int cols = Math.Clamp((int)((w + gap) / (cw0 + gap)), 1, 4); double cw = (w - gap * (cols - 1)) / cols;
        double view = fcBottom - fcTop; if (scroll != 0) { fcScroll -= scroll * 3 * lh; scroll = 0; } fcScroll = Math.Clamp(fcScroll, 0, Math.Max(0, fcHeight - view));
        var top = new double[cols];
        foreach (var b in boxes)
        {
            int c = b.Col >= 0 && cols > 1 ? Math.Min(b.Col, cols - 1) : Array.IndexOf(top, top.Min()); double bx = x + c * (cw + gap), by = top[c], bh = b.Lines * lh + 4 * fs; top[c] += bh + gap;
            double sy = fcTop + by - fcScroll, y0 = Math.Max(sy, fcTop), y1 = Math.Min(sy + bh, fcBottom); if (y1 <= y0) continue;
            Rect(bx, y0, cw, y1 - y0, 1, 1, 1, .055f); double ry = sy + 5 * fs, ix = bx + 7 * fs, iw = cw - 14 * fs;
            if (ry >= fcTop - 1 && ry + 8 * fs <= fcBottom)
            {
                if (b.Fold == null) { Text(b.Title, ix, ry, fs, cBlue.R, cBlue.G, cBlue.B); if (b.Back != null) { double bk = TextW("< BACK", fs) + 10 * fs; if (FcButton(ix + iw - bk + 4 * fs, ry - 3 * fs, bk, "< BACK", cWhite)) b.Back(); } }
                else { bool go = RowHit(b.Title, bx, sy, cw, 1.7 * lh, out bool hot); if (hot) Rect(bx, sy, cw, 1.7 * lh, 1, 1, 1, .08f); Text(b.Shut ? "+" : "-", ix, ry, fs, cWhite.R, cWhite.G, cWhite.B); Text(b.Title, ix + 10 * fs, ry, fs, cBlue.R, cBlue.G, cBlue.B); if (go && !unfolded.Remove(b.Fold)) unfolded.Add(b.Fold); }
            }
            if (b.Shut) continue;
            ry += 1.4 * lh;
            foreach (var (rh, draw) in b.Rows) { if (ry >= fcTop - 1 && ry + Math.Min(rh * lh, view) - 2 * fs <= fcBottom + 1) draw(ix, ry, iw); ry += rh * lh; }
        }
        fcHeight = top.Max(); if (fcHeight > view) { double sh = view * view / fcHeight; Rect(x + w + 2 * fs, fcTop + (view - sh) * (fcScroll / (fcHeight - view)), 2.5 * fs, sh, 1, 1, 1, .35f); }
    }

    /// <summary>The strip: how it flies, its cabin and power, and what is wrong (always seen, whatever the page).</summary>
    static void FcStrip(Vessel v, double x, ref double y, double w)
    {
        V3 c = v.ToWorld(v.CoM); double r = c.Len, alt = r - R; var (_, _, peri, apo, _) = Kepler.Shape(c, Turning.Seen(v), PlanetBody.Mu); double top = LaunchAutopilot.AirTop;
        string how = v.Asleep ? "LANDED" : fd.CanSplit ? "DOCKED" : peri > R + top ? "IN ORBIT" : alt < top ? "IN THE AIR" : "SUBORBITAL";
        var cabin = fcRooms.FirstOrDefault(i => i.Mine); double made = fcGrids.Sum(g => g.Made), used = fcGrids.Sum(g => g.Used);
        var items = new (string l, string v, Col c)[]
        {
            (fd.Name.ToUpperInvariant(), how, cGood), ("MASS", FcT(fd.Mass), cWhite),
            ("T/W", $"{fd.TwrNow.ToString("0.00", IC)} OF {fd.TwrFull.ToString("0.00", IC)}", cWhite), ("DELTA-V", N0(fd.Dv) + " M/S", cWhite), ("PROPELLANT", fd.PropCap > 0 ? FcP(fd.PropKg / fd.PropCap) : "-", cWhite),
            ("CABIN", cabin == null ? "NO AIR ROOM" : $"{cabin.Bar.ToString("0.00", IC)} BAR {cabin.TempC.ToString("0", IC)} C", cabin is { Breathable: true } ? cGood : cWarn), ("POWER", fcGrids.Count == 0 ? "NONE" : $"+{Units.P(made)} -{Units.P(used)}", cWhite),
        };
        double tx = x;
        foreach (var (l, val, k) in items)
        {
            double iw = TextW(l + " " + val, fs) + 3 * GW * fs; if (tx > x && tx + iw - 3 * GW * fs > x + w) { tx = x; y += lh; }
            Text(l, tx, y, fs, cDim.R, cDim.G, cDim.B); Text(val, tx + TextW(l + " ", fs), y, fs, k.R, k.G, k.B); tx += iw;
        }
        y += lh * 1.15; tx = x;
        if (fcAlarms.Count == 0) Text("NO ALARMS", x, y, fs, cGood.R, cGood.G, cGood.B);
        else foreach (var (t, red) in fcAlarms)
            {
                var k = red ? cBad : cWarn; double tw = TextW(t, fs) + 8 * fs; if (tx + tw > x + w) break; bool blink = red && Environment.TickCount64 / 500 % 2 == 0;
                Rect(tx, y - 2 * fs, tw, 12 * fs, k.R, k.G, k.B, blink ? .38f : .18f); Text(t, tx + 4 * fs, y, fs, k.R, k.G, k.B); tx += tw + 4 * fs;
            }
        y += lh * 1.45;
    }

    // ---------- overview ----------
    static List<FcBox> FcOverview(Vessel v)
    {
        var res = new List<FcBox>();
        if (fd.Pic is { } pic) res.Add(new FcBox("ITS STAGES AND TANKS").Draw(FcPicLines(pic), (x, y, w) => FcPicture(pic, x, y, w)));
        if (fd.PairMass > 0) res.Add(new FcBox("A RING STATION").Row("BOTH ITS HALVES", FcT(fd.PairMass)));
        res.AddRange(FcStages(v)); var fill = new FcBox("FILL IT UP"); if (!GameMode.Survival) res.Add(fill); res.Add(new FcBox("KEEP IT").Buttons(("SAVE THIS VESSEL", false, () => OpenStructures(v))).Note("A BUILDER MAKES ANOTHER ONE OF IT")); fill.Buttons(("FILL TANKS AND BATTERIES", false, () => Note(WhyNot.Fill(v), 5))).Note("CREATIVE RULES: OUT OF NOTHING"); return res;
    }
    /// <summary>How many lines high the side view is: the page, less for a wide flat vessel.</summary>
    static double FcPicLines(FlightData.Picture pic) => Math.Min(Math.Clamp((fcBottom > fcTop ? fcBottom - fcTop : H * .6) / lh - 3.2, 12, 46), 48 * GW * fs * pic.H / pic.W / lh + 1);
    static void FcPicture(FlightData.Picture pic, double x, double y, double w)
    {
        double hh = (FcPicLines(pic) - .4) * lh, u = Math.Min(w / pic.W, hh / pic.H), ox = x + (w - pic.W * u) / 2, oy = y + hh;
        for (int j = 0; j < pic.H; j++)
            for (int i = 0; i < pic.W;)
            {
                int s = pic.Seg[i, j]; int i0 = i; while (i < pic.W && pic.Seg[i, j] == s) i++; if (s == 0) continue;
                int no = Math.Max(0, fd.Stages.FindIndex(q => q.Segs.Contains(s - 1))); var c = stageCol[no % stageCol.Length]; Rect(ox + i0 * u, oy - (j + 1) * u, (i - i0) * u + .3, u + .3, c.R, c.G, c.B, .55f);
            }
        foreach (var t in pic.Tanks)
        {
            double tx = ox + t.X0 * u, tw = (t.X1 - t.X0) * u, th = (t.Y1 - t.Y0) * u, ty = oy - t.Y1 * u; var r = t.Room; double f = r.Free > 0 ? Math.Clamp(r.PoolVolume / r.Free, 0, 1) : 0; var c = PropCol(t.Prop);
            Rect(tx, ty, tw, th, 0, 0, 0, .65f); Rect(tx, ty + th * (1 - f), tw, th * f, c.R, c.G, c.B, .9f);
            if (th > 10 * fs && tw > 4 * GW * fs) { double k = f > .5 && c.R + c.G + c.B > 2.3 ? .1 : 1; Text(FcP(f), tx + tw / 2, ty + th / 2 - 4 * fs, fs, (float)k, (float)k, (float)k, 1, true); }
        }
    }

    // ---------- stages ----------
    static List<FcBox> FcStages(Vessel v)
    {
        var res = new List<FcBox>(); bool first = true;
        foreach (var st in fd.Stages)
        {
            var b = new FcBox(fd.Stages.Count > 1 ? $"{st.Name}{(st.HasEngines ? "" : " (NO ENGINES)")}: {st.MinY - fd.Foot} TO {st.MaxY + 1 - fd.Foot} M UP" : st.Name); res.Add(b);
            b.Row("MASS, EMPTY", $"{FcT(st.Mass)}, {FcT(st.Dry)}");
            foreach (var q in st.Props) b.Row("  " + q.Name + (q.Thrusters ? " (THRUSTERS)" : ""), $"{FcT(q.Kg)}  {FcP(q.Full)}").Bar(q.Full, PropCol(q.Id));
            if (st.Engines.Count > 0) b.Gap();
            foreach (var e in st.Engines) b.Row($"{e.Count} X {e.Name.ToUpperInvariant()}", e.Rcs ? FcN(e.ThrustVac / e.Count) + " EACH" : e.Out > 0 ? $"{e.Out} OUT OF PROPELLANT" : e.Lit > 0 ? $"{e.Lit} LIT" : "OFF", e.Rcs ? cDim : e.Out > 0 ? cBad : e.Lit > 0 ? cGood : cDim);
            if (st.HasEngines)
            {
                b.Gap().Row("THRUST TO WEIGHT", $"{st.Twr.ToString("0.00", IC)} HERE, {st.TwrVac.ToString("0.00", IC)} IN SPACE", st.Twr >= 1 ? cGood : cWarn);
                b.Row("BURNS FOR (FULL THROTTLE)", FlightData.Time(st.BurnTime)).Row("DELTA-V", N0(st.Dv) + " M/S"); if (st.PropKg - st.Burnable > st.PropKg * .02 && st.PropKg > 1) b.Row("SPARE (TOO MUCH OF ONE KIND)", FcT(st.PropKg - st.Burnable), cWarn);
            }
            if (st.Side && SideBoosters.Of(v) is { } sides && sides.Boosters.Count > 0)
            {   // do they feed the stage between them, and what that gives
                bool line = sides.Boosters.Any(q => SideBoosters.Line(v, sides, q) > 0); if (!line) b.Row("FEED THE MAIN ROCKET", "THEY CAN'T", cDim).Note(sides.Core.Count == 0 ? "IT HAS NO ENGINES BETWEEN THEM" : sides.Boosters.All(q => q.Holds.Sum(d => d.Feed) <= 0) ? "THEY NEED SIDE DECOUPLERS: THOSE HAVE A PUMP LINE" : "THEY CARRY OTHER PROPELLANTS", cDim);
                else { bool on = v.BoostersFeed; v.BoostersFeed = !on; var o = SideBoosters.Burn(v, sides, v.Mass); v.BoostersFeed = on; var n = SideBoosters.Burn(v, sides, v.Mass); double more = Math.Abs(o.With + o.After - n.With - n.After); b.Row("FEED THE MAIN ROCKET", on ? "YES" : "NO", on ? cGood : cDim).Row(on ? "THAT GIVES" : "IT WOULD GIVE", $"{N0(more)} M/S MORE"); b.Buttons((on ? "STOP FEEDING IT" : "LET THEM FEED IT", false, () => v.BoostersFeed = !v.BoostersFeed)); }
                // do they come back? (what stands in the way of it, if they can't)
                var bf = BoosterReturn.Of(v, sides, sides.Boosters[0]); if (!bf.Can) b.Row("WHEN LET GO", "THEY FALL", cDim).Note(bf.Why.Replace("it needs", "to fly home each needs").ToUpperInvariant(), cDim);
                else { double keep = v.BoostersFall ? 0 : sides.Boosters.Sum(q => BoosterReturn.Keeps(v, sides, q)); b.Row("WHEN LET GO", v.BoostersFall ? "THEY FALL" : "THEY FLY HOME AND LAND", v.BoostersFall ? cDim : cGood); if (keep > 0) b.Row("KEPT FOR THAT", FcT(keep)); b.Buttons((v.BoostersFall ? "LET THEM FLY HOME" : "LET THEM FALL INSTEAD", true, () => v.BoostersFall = !v.BoostersFall)); }
            }
            if (first && st.HasEngines && !fd.CanSplit)
                if (fd.Stages.Count > 1) b.Buttons(("LIGHT ENGINES", st.Lit == 0, () => FcDo(v, FcLight)), (st.Side ? "LET THEM GO" : "DROP THIS STAGE", true, () => FcDo(v, VesselSplit.Drop)));
                else b.Buttons(("LIGHT ENGINES", st.Lit == 0, () => FcDo(v, FcLight)));
            first = false;
        }
        return res;
    }
    /// <summary>Lights the bottom stage and leaves the throttle where it is (Space opens it: from a screen of numbers that would be a launch by surprise).</summary>
    static string FcLight(Vessel v) { double t = v.Throttle; string s = VesselSplit.Light(v); v.Throttle = t; return s + (t <= 0 ? ": throttle up with Shift or Z" : ""); }
    static void FcDo(Vessel v, Func<Vessel, string> what)
    {
        if (EngineGroups.Auto(v)) { Note("An autopilot is flying: switch it off first", 3); return; }
        Note(what(v), 3);
    }

    // ---------- rooms ----------
    static List<FcBox> FcRoomsPage()
    {
        var res = new List<FcBox>(); if (fcRooms.Count == 0) { res.Add(new FcBox("ROOMS").Note("NO SEALED ROOMS: A VALVE OR A TANK PORT IN THE").Note("WALL OF A CLOSED SPACE MAKES ONE")); return res; }
        foreach (var i in fcRooms.Where(i => !i.Tank).Concat(fcRooms.Where(i => i.Tank && i.Room.Leaking)))
        {
            var r = i.Room; var b = new FcBox(i.Name.ToUpperInvariant() + (i.Mine ? "  (YOU ARE HERE)" : "")); res.Add(b); bool air = i.O2Bar is >= .16 and <= .5 && i.Bar is > .5 and < 4;
            b.Say(air && !r.Leaking || i.Tank && !r.Leaking, r.Leaking ? $"It leaks: {r.Holes} m2 of holes" : i.Tank ? "Tight" : i.O2Bar < .16 ? "Too little oxygen to breathe" : i.O2Bar > .5 ? "Too much oxygen" : air ? "Good air" : "The pressure is not good for you"); b.Row("PRESSURE", $"{i.Bar.ToString("0.000", IC)} BAR").Row("OF THAT OXYGEN", $"{i.O2Bar.ToString("0.000", IC)} BAR").Row("TEMPERATURE", $"{i.TempC.ToString("0.0", IC)} C").Row("ROOM", $"{N0(i.Volume)} M3");
            if (i.Bar > r.WeakRating * .8 && !i.Tank) b.Row("ITS WALLS HOLD ONLY", $"{r.WeakRating.ToString("0.0", IC)} BAR", cBad); if (Math.Abs(r.HeatInW) + Math.Abs(r.HeatOutW) > 1) b.Row("HEAT IN / LOST", $"{(r.HeatInW / 1000).ToString("N1", IC)} / {(r.HeatOutW / 1000).ToString("N1", IC)} KW");
            if (fcTyping == r) b.Note("NAME: " + fcName + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : ""), cWarn).Note("ENTER: KEEP IT   ESC: CANCEL");
            else if (r.Leaking && r.HoleCells is { Count: > 0 }) b.Buttons(("SHOW THE LEAK", false, () => FcShowLeak(r)), ("RENAME", false, () => FcType(r, s => FlightData.Rename(r, s))));
            else b.Buttons(("RENAME", false, () => FcType(r, s => FlightData.Rename(r, s))));
        }
        var tanks = fcRooms.Where(i => i.Tank && !i.Room.Leaking).ToList(); if (tanks.Count > 0) { var t = new FcBox("TANKS IN THE HULL"); res.Add(t); foreach (var i in tanks) if (i.LiquidKg > 0) t.Row(i.Name.ToUpperInvariant(), $"{FcT(i.LiquidKg)}  {FcP(i.LiquidFull)}").Bar(i.LiquidFull, PropCol(DEFS[i.Room.Holds].IdName)); else t.Row(i.Name.ToUpperInvariant(), i.GasKg > 1e-3 ? $"{i.Bar.ToString("0.00", IC)} BAR OF GAS" : "EMPTY"); }
        return res;
    }
    static void FcShowLeak(GasRoom r)
    {
        Highlight.ClearMarks(); foreach (var p in r.HoleCells.Take(200)) Highlight.Mark(Highlight.CellCorners(p), 1, .25f, .2f, 60); var q = r.HoleCells[0];
        Note($"{r.HoleCells.Count} hole cell{(r.HoleCells.Count == 1 ? "" : "s")} marked red for a minute (block {q.X}, {q.Y}, {q.Z})", 6);
    }

    // ---------- power ----------
    static List<FcBox> FcPower()
    {
        var res = new List<FcBox>(); if (fcGrids.Count == 0) { res.Add(new FcBox("POWER").Note("NO ELECTRIC MACHINES ABOARD")); return res; }
        if (fcGrids.Count > 1)
        {
            var t = new FcBox($"ALL {fcGrids.Sum(g => Math.Max(1, g.Idle))} NETWORKS"); res.Add(t); double st = fcGrids.Sum(g => g.Stored), cp = fcGrids.Sum(g => g.Capacity);
            t.Row("PRODUCED", FcE(fcGrids.Sum(g => g.Made))).Row("USED", FcE(fcGrids.Sum(g => g.Used))).Row("STORED", cp > 0 ? $"{Units.E(st)} OF {Units.E(cp)}  {FcP(st / cp)}" : "NO BATTERIES");
        }
        int no = 0;
        foreach (var g in fcGrids.Take(30))
        {
            if (g.Idle > 0)
            {
                var ib = new FcBox($"{g.Idle} IDLE NETWORKS"); res.Add(ib); ib.Note("NOTHING ON THEM ASKS FOR POWER NOW").Gap().Note("MACHINES (CLICK: SWITCH ALL OF A KIND)");
                foreach (var k in g.Kinds.Take(14)) ib.Rows.Add((1.15, (x, y, w) => FcMachine(k, x, y, w))); continue;
            }
            var b = new FcBox($"NETWORK {++no}"); res.Add(b); double bal = g.ToBatteries - g.FromBatteries, met = g.Net.DemandMet;
            b.Row("PRODUCED", FcE(g.Made), g.Made > 0 ? cGood : null).Row("USED", FcE(g.Used)); if (met < .99) b.Row("GETS ONLY", $"{FcP(met)} OF THE {FcE(g.Wanted)} IT WANTS", cBad); if (g.Net.Loss > Math.Max(1e-9, g.Used * .02)) b.Row("LOST IN CABLES", FcE(g.Net.Loss));
            if (g.Batteries > 0)
                b.Gap().Row($"{g.Batteries} BATTER{(g.Batteries == 1 ? "Y" : "IES")}", $"{Units.E(g.Stored)} OF {Units.E(g.Capacity)}  {FcP(g.Capacity > 0 ? g.Stored / g.Capacity : 0)}").Bar(g.Capacity > 0 ? g.Stored / g.Capacity : 0, cGood)
                 .Row(bal < -1e-6 ? "EMPTYING" : bal > 1e-6 ? "CHARGING" : "BATTERIES", bal < -1e-6 ? $"{FcE(-bal)}, EMPTY IN {FlightData.Time(g.EmptyIn)}" : bal > 1e-6 ? $"{FcE(bal)}, FULL IN {FlightData.Time(g.FullIn)}" : "RESTING", bal < -1e-6 ? cWarn : bal > 1e-6 ? cGood : cDim);
            if (g.Net.CablesAtLimit + g.Net.WiresAtLimit > 0) b.Row("CABLES AT THEIR LIMIT", (g.Net.CablesAtLimit + g.Net.WiresAtLimit).ToString(), cWarn);
            b.Gap().Note("MACHINES (CLICK: SWITCH ALL OF A KIND)");
            foreach (var k in g.Kinds.Take(14)) b.Rows.Add((1.15, (x, y, w) => FcMachine(k, x, y, w)));
            if (g.Kinds.Count > 14) b.Note($"AND {g.Kinds.Count - 14} MORE KINDS");
        }
        if (fcGrids.Count > 30) res.Add(new FcBox("MORE").Note($"{fcGrids.Count - 30} SMALLER NETWORKS NOT LISTED"));
        return res;
    }
    static void FcMachine(FlightData.Machines k, double x, double y, double w)
    {
        bool off = k.Off == k.Count; var c = off ? cBad : k.Made > k.Used + 1e-9 ? cGood : k.Used > 1e-9 ? cWhite : cDim; string flow = off ? "SWITCHED OFF" : k.Made > 1e-9 && k.Used > 1e-9 ? $"+{Units.P(k.Made)} -{Units.P(k.Used)}" : k.Made > 1e-9 ? $"+{Units.P(k.Made)}" : k.Used > 1e-9 ? $"-{Units.P(k.Used)}" : "IDLE";
        double bw = TextW("OFF", fs) + 6 * fs; if (In(x, y - 1.5 * fs, w, 11 * fs)) Rect(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 11 * fs, 1, 1, 1, .07f);
        Rect(x, y - 1.5 * fs, bw, 11 * fs, c.R, c.G, c.B, .2f); Text(off ? "OFF" : "ON", x + bw / 2, y, fs, c.R, c.G, c.B, 1, true);
        Text($"{k.Count} X {k.Name.ToUpperInvariant()}", x + bw + 5 * fs, y, fs, cDim.R, cDim.G, cDim.B); Text(flow, x + w - TextW(flow, fs) + fs, y, fs, c.R, c.G, c.B);
        if (clicked && In(x, y - 1.5 * fs, w, 11 * fs)) { clicked = false; FlightData.Switch(k, !off); fcAt = 0; Note($"{k.Count} x {k.Name}: {(off ? "on" : "off")}", 2); }
    }
}
