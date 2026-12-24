namespace CubePlanet;

/// <summary>
/// Burns planned on the universe map (VESSELS.md section 77), for the ship one sits in: its way round, a click on it plans a burn there. The burn picked has six grips, each a direction of the ball:
/// pulled, it adds speed that way, the farther the faster (the wheel over it: 1 m/s at a time); its middle is pulled along the way to another moment. The way after it is drawn in blue at once, with its lowest
/// and highest point, and what it passes; beside the map stand the numbers, to type or step.
/// </summary>
public static partial class UI
{
    static BurnPlan.Burn bSel; static int bDrag = -1; static double bFromX, bFromY, bDirX, bDirY; static bool bMoved;
    /// <summary>What the mouse can take hold of, as drawn last: 0 a burn itself, 1 to 6 a grip (as Pointing's directions).</summary>
    static readonly List<(int kind, BurnPlan.Burn b, double x, double y, double dx, double dy)> bGrips = new();
    /// <summary>The way flown, piece by piece: from now to the first burn, from there on, as drawn last; the place on it under the mouse.</summary>
    static readonly List<(List<WayAhead.Spot> l, double until)> bWay = new(); static (double t, double x, double y, double up)? bHover;
    static List<WayAhead.Pass> bPass = new(); static (double t, string round, double low, double high)? bOut; static long bPassAt; static double bPassFor;
    /// <summary>The ship whose burns are planned here: the one one sits in, at the star shown, flying.</summary>
    static Vessel BurnShip => !startScreen && mStar == mHome && Pilot.Seated && BurnPlan.Can(Pilot.V) ? Pilot.V : null;
    /// <summary>Nothing may be changed while an autopilot flies its own way, or while a planned burn burns.</summary>
    static bool BurnsFree(Vessel v) => !EngineGroups.Auto(v) || OrbitAutopilot.Flies(v) && OrbitAutopilot.Phase != OrbitAutopilot.Burning;
    static double Push(BurnPlan.Burn b, int kind) => kind switch { 1 => b.Along, 2 => -b.Along, 3 => b.Normal, 4 => -b.Normal, 5 => b.Out, _ => -b.Out };
    static void Push(Vessel v, BurnPlan.Burn b, int kind, double by) { double s = kind % 2 == 1 ? by : -by; if (kind <= 2) b.Along += s; else if (kind <= 4) b.Normal += s; else b.Out += s; BurnPlan.Changed(v, b); }
    static void BurnPick(BurnPlan.Burn b) { bSel = b; fcScroll = 0; sfOpen = false; fcTyping = null; }

    /// <summary>The mouse on the burns, before the map takes it. True: it is theirs.</summary>
    static bool BurnMouse(bool over, double dt)
    {
        var v = BurnShip; if (v == null) { bSel = null; bDrag = -1; bGrips.Clear(); bWay.Clear(); bHover = null; return false; } if (bSel != null && v.Burns?.Contains(bSel) != true) { bSel = v.Burns?.FirstOrDefault(); bDrag = -1; } if (!BurnsFree(v)) bDrag = -1;
        if (bDrag >= 0)
        {
            if (!down || bSel == null) { bDrag = -1; return true; } double dx = mx - bFromX, dy = my - bFromY; bMoved |= Math.Abs(dx) + Math.Abs(dy) > 4 * S; if (!bMoved) return true;
            if (bDrag == 0) { int i = v.Burns.IndexOf(bSel); if (i < bWay.Count && BurnNear(bWay[i].l, 1e9, 1e18, out var at)) { double lo = i > 0 ? v.Burns[i - 1].In + 1 : 1, hi = i + 1 < v.Burns.Count ? v.Burns[i + 1].In - 1 : 1e18; bSel.In = Math.Clamp(at.t, lo, Math.Max(lo, hi)); BurnPlan.Changed(v, bSel); } }
            else { double pull = (dx * bDirX + dy * bDirY) / fs; if (Math.Abs(pull) > 3) Push(v, bSel, bDrag, Math.Sign(pull) * Math.Pow((Math.Abs(pull) - 3) / 10, 2.4) * dt); }
            return true;
        }
        if (!over || !BurnsFree(v)) return false; int hit = -1; double best = 8 * fs; for (int i = 0; i < bGrips.Count; i++) { var g = bGrips[i]; double d = Math.Sqrt((g.x - mx) * (g.x - mx) + (g.y - my) * (g.y - my)); if (d < best) { best = d; hit = i; } }
        if (hit < 0) return false; var h = bGrips[hit]; if (h.kind > 0 && scroll != 0) { Push(v, h.b, h.kind, Math.Round(scroll)); scroll = 0; } if (!clicked) return false; clicked = false; if (h.b != bSel) BurnPick(h.b); bDrag = h.kind; bFromX = mx; bFromY = my; bDirX = h.dx; bDirY = h.dy; bMoved = false; return true;
    }
    /// <summary>The place of a way nearest to the mouse on the screen, no farther off than so many pixels; seen from here (not behind the body), till a moment.</summary>
    static bool BurnNear(List<WayAhead.Spot> l, double most, double until, out (double t, double x, double y, double up) at)
    {
        at = default; double best = most; bool had = false; double px = 0, py = 0; var was = default(WayAhead.Spot);
        foreach (var q in l) { if (was.T > until) break; V3 p = Orrery.ToStar(q.P); bool ok = MapAt(p, out double x, out double y, out _) && !MapBehind(p); if (ok && had) { double dx = x - px, dy = y - py, k = Math.Clamp(((mx - px) * dx + (my - py) * dy) / Math.Max(1e-9, dx * dx + dy * dy), 0, 1), d = Math.Sqrt(Math.Pow(px + dx * k - mx, 2) + Math.Pow(py + dy * k - my, 2)), t = was.T + (q.T - was.T) * k; if (d < best && t < until && q.P.Len > R) { best = d; at = (t, px + dx * k, py + dy * k, (was.P + (q.P - was.P) * k).Len - R); } } had = ok; px = x; py = y; was = q; }
        return best < most;
    }
    static MapBody mHere;
    /// <summary>Is a place behind the body one is at?</summary>
    static bool MapBehind(V3 p)
    {
        if (mHere is not { } b) return false; V3 eye = mMid + mToCam * mDist, d = p - eye, m = b.At - eye; double l = d.Len, along = M.Dot(m, d) / Math.Max(1e-9, l); return along > 0 && along < l && (m - d * (along / l)).Len < b.RadiusKm;
    }
    static void MapPathOver(IEnumerable<V3> ps, double w, Col c, double a) { double px = 0, py = 0; bool had = false; foreach (V3 p in ps) { bool ok = MapAt(p, out double x, out double y, out _) && Math.Abs(x) < 1e7 && Math.Abs(y) < 1e7 && !MapBehind(p); if (ok && had) GLine(px, py, x, y, w, c, a); had = ok; px = x; py = y; } }

    /// <summary>A click on the way: a burn there. (Benches: from the ship so many seconds on.)</summary>
    static BurnPlan.Burn BurnAt(Vessel v, double t) { var b = BurnPlan.Add(v, t); if (b == null) Note($"{BurnPlan.Most} burns are the most", 3); else { BurnPick(b); Note("Pull its grips to add speed", 4); } return b; }
    /// <summary>The button over the map: to the burns there are, or a first one; the view goes to the ship.</summary>
    static void BurnButton()
    {
        if (mStar != mHome) GoStar(mHome); var v = BurnShip; if (v == null) { Note("The ship has to fly for that", 3); return; } if (!BurnsFree(v)) { Note(OrbitAutopilot.Flies(v) ? "It burns: wait till this burn is done, or stop it (G)" : "An autopilot is flying: switch it off first", 4); return; }
        var h = HereBody(); mPick = h; mPickStar = h == null ? mHome : long.MinValue; GoBody(h, h != null); var (r, w) = BurnPlan.Now(v); var s = Kepler.Shape(r, w, PlanetBody.Mu); double k = World.Planet.Scale / 1000; mWantDist = Math.Max((h?.RadiusKm ?? 0) * 3.4, (s.e < 1 && s.apo < Travel.Reach(World.Planet) ? s.apo : r.Len * 1.5) * k * 3.4);
        if (v.Burns is { Count: > 0 } bs) { BurnPick(bs[0]); return; } var el = OrbitPlan.Of(r, w); BurnAt(v, el.Ecc is > .003 and < 1 ? BurnApsis(el, false, 60) : Math.Max(300, OrbitAutopilot.Lead(v) * 2));
    }
    /// <summary>On the flight computer's orbit page: the burns planned, and the way to the map.</summary>
    static void FcBurns(Vessel v, List<FcBox> res)
    {
        if (!BurnPlan.Can(v) || !BurnsFree(v)) return; var b = new FcBox("YOUR OWN BURNS"); res.Add(b); int n = 0; if (v.Burns != null) foreach (var q in v.Burns) b.Row($"BURN {++n}, IN {FlightData.Time(Math.Max(0, q.In))}", $"{q.Dv.ToString("0.0", IC)} M/S"); b.Buttons((n > 0 ? "SHOW THEM ON THE MAP" : "PLAN ONE ON THE MAP", false, () => { CloseFlightComputer(); ToggleMap(); BurnButton(); }));
    }
    /// <summary>Seconds till an orbit's lowest or highest point, at least so many.</summary>
    static double BurnApsis(OrbitPlan.Elements o, bool low, double least) { double e = o.Ecc, E = 2 * Math.Atan2(Math.Sqrt(1 - e) * Math.Sin(o.Anomaly / 2), Math.Sqrt(1 + e) * Math.Cos(o.Anomaly / 2)), t = -(E - e * Math.Sin(E)) / (2 * Math.PI) * o.Period + (low ? 0 : o.Period / 2); while (t < least) t += o.Period; while (t - o.Period >= least) t -= o.Period; return t; }

    /// <summary>Tests and benches: where grip n of the burn picked is on the screen, so many pixels pulled out; a place of the last way (0..1 of it) that can be seen; a whole frame of the map drawn with the pointer there.</summary>
    internal static (double x, double y)? MapGrip(int kind, double pull) { foreach (var g in bGrips) if (g.b == bSel && g.kind == kind) return (g.x + g.dx * pull, g.y + g.dy * pull); return null; }
    internal static (double x, double y, double t)? MapWayAt(double share) { if (bWay.Count == 0) return null; var l = bWay[^1].l; for (int k = 0; k < l.Count; k++) { var q = l[(int)(share * (l.Count - 1) + k) % l.Count]; V3 p = Orrery.ToStar(q.P); if (MapAt(p, out double x, out double y, out _) && !MapBehind(p) && x > 0 && y > 40 * S && x < W * .6 && y < H - 40 * S) return (x, y, q.T); } return null; }
    internal static BurnPlan.Burn MapBurn => bSel; internal static bool MapHover => bHover != null;
    internal static void MapFrame(double x, double y, bool held, bool click, double wheel = 0) { Begin(1600, 900); mLast = 0; mx = x; my = y; down = held; clicked = click; scroll = wheel; DrawMap(); clicked = false; vs.Clear(); }

    // ---------- drawing
    /// <summary>The ship's way and its burns, over the bodies.</summary>
    static void DrawBurns()
    {
        bGrips.Clear(); bWay.Clear(); bHover = null; var v = BurnShip; if (v == null) return; bool free = BurnsFree(v); var (r, w) = BurnPlan.Now(v); var legs = BurnPlan.Legs(v); double from = 0; V3 r0 = r, w0 = w;
        for (int i = 0; i <= legs.Count; i++) { bWay.Add((WayAhead.Points(r0, w0, from), i < legs.Count ? legs[i].Burn.In : 1e18)); if (i < legs.Count) (r0, w0, from) = (legs[i].R, legs[i].After, legs[i].Burn.In); }
        Vessel target = Pointing.Now(v); if (target is { Asleep: false }) { var (tr, tw) = BurnPlan.Now(target); MapPathOver(WayAhead.Points(tr, tw, 0).Select(q => Orrery.ToStar(q.P)), 1.2 * S, cTarget, .7); }
        BurnPasses(r0, w0, from, target); double meets = bPass.Where(q => q.Enters).Select(q => q.EnterIn).DefaultIfEmpty(1e18).Min();
        for (int i = bWay.Count - 1; i >= 0; i--) { var (l, until) = bWay[i]; if (i == bWay.Count - 1) until = meets; var c = i == 0 ? cGood : cBurn; bool last = i == bWay.Count - 1; MapPathOver(l.Where(q => q.T <= until).Select(q => Orrery.ToStar(q.P)), (last || i == 0 ? 1.7 : 1.3) * S, c, .95); if (until < 1e17) MapPathOver(l.Where(q => q.T >= until).Select(q => Orrery.ToStar(q.P)), S, c, .3); }
        // the last way's lowest and highest point
        { var el = OrbitPlan.Of(r0, w0); var c = legs.Count > 0 ? cBurn : cGood; if (el.Ecc > .002) { V3 nd = M.Cross(new V3(0, 1, 0), el.Normal); nd = nd.Len > 1e-9 ? M.Nrm(nd) : new V3(0, 0, 1); V3 p = M.Rot(nd, el.Normal, el.ArgPeri); void Mark(V3 at, string t, Col k) { V3 q = Orrery.ToStar(at); if (!MapAt(q, out double x, out double y, out _) || MapBehind(q)) return; MapDisc(x, y, 2 * S, k.R, k.G, k.B, 1); BurnText(t, x + 2 * fs, y - 9 * fs, k); } if (el.Peri > R) Mark(p * el.Peri, "LOWEST " + HudKm(el.PeriAlt), el.PeriAlt < LaunchAutopilot.AirTop ? cBad : c); if (el.Ecc < 1 && el.Apo < Travel.Reach(World.Planet)) Mark(p * -el.Apo, "HIGHEST " + HudKm(el.ApoAlt), c); } }
        foreach (var q in bPass) { if (!MapAt(Orrery.ToStar(q.At), out double x, out double y, out _) || MapBehind(Orrery.ToStar(q.At))) continue; var c = q.Ship ? cTarget : q.Enters ? cGood : cDim; if (MapAt(Orrery.ToStar(q.There), out double x2, out double y2, out _)) { GLine(x, y, x2, y2, S, c, .5); MapRing(x2, y2, 4 * fs, 1.2 * S, c, .9); } MapRing(x, y, 3 * fs, 1.4 * S, c, 1); BurnText(q.Enters ? $"REACHES {q.Name.ToUpperInvariant()}, {(q.Over < 0 ? "HITS IT" : $"PASSES {HudKm(q.Over)} OVER IT")}" : $"NEAREST TO {q.Name.ToUpperInvariant()}: {HudKm(q.Far)}", x + 3 * fs, y + 3 * fs, c); }
        // the burns, the one picked with its grips
        for (int i = 0; i < legs.Count; i++)
        {
            var l = legs[i]; V3 at = Orrery.ToStar(l.R); if (!MapAt(at, out double x, out double y, out _)) continue; bool on = l.Burn == bSel; if (!on && MapBehind(at)) continue; bGrips.Add((0, l.Burn, x, y, 0, 0)); MapDisc(x, y, (on ? 4 : 3) * fs, cBurn.R, cBurn.G, cBurn.B, 1); MapRing(x, y, (on ? 6 : 5) * fs, 1.4 * S, cWhite, on ? 1 : .6);
            string t = $"BURN {i + 1}"; if (!on || !free) { GText(t, x + 5 * fs, y - 9 * fs, cBurn); continue; } V3 zero = Orrery.ToStar(new V3());
            for (int k = Pointing.Along; k <= Pointing.In; k++)
            {
                if (Pointing.Of(k, l.R, l.Before, l.Before) is not { } d3) continue; V3 d = M.Nrm(Orrery.ToStar(d3 * R) - zero); double dx = M.Dot(d, mRight), dy = -M.Dot(d, mUp), n = Math.Sqrt(dx * dx + dy * dy); if (n < .02) continue; double len = (k >= Pointing.Out ? 13 + 15 * n : 18 + 30 * n) * fs, ux = dx / n, uy = dy / n; bool mine = bDrag == k; double pull = mine && bMoved ? Math.Clamp((mx - bFromX) * ux + (my - bFromY) * uy, -(len - 9 * fs), 200 * fs) : 0;
                double gx = x + ux * (len + pull), gy = y + uy * (len + pull); bool hot = mine || bDrag < 0 && In(gx - 7 * fs, gy - 7 * fs, 14 * fs, 14 * fs); var c = MarkCol(k); GLine(x + ux * 6 * fs, y + uy * 6 * fs, gx - ux * 5 * fs, gy - uy * 5 * fs, 1.6 * S, c, hot ? 1 : .75); MapDisc(gx, gy, 6.5 * fs, .02f, .035f, .055f, hot ? .95f : .7f); if (hot) MapRing(gx, gy, 6.5 * fs, 1.4 * S, cWhite, 1); Symbol(k, gx, gy, 3.6 * fs, 1.1 * fs, c);
                bGrips.Add((k, l.Burn, x + ux * len, y + uy * len, ux, uy)); if (hot) { double now = Push(l.Burn, k); GText($"{pointName[k]} {now.ToString("+0.0;-0.0;0.0", IC)} M/S", gx + 6 * fs, gy - 3 * fs, c); }
            }
        }
        // a place to plan one: under the mouse, on the way still flown (the last piece: once round)
        if (!free || bDrag >= 0 || mDown && mMoved || mx > W - Math.Min(W * .36, 47 * GW * fs) || bGrips.Any(g => Math.Abs(g.x - mx) + Math.Abs(g.y - my) < 11 * fs)) return; for (int i = bWay.Count - 1; i >= 0; i--) if (BurnNear(bWay[i].l, 7 * fs, bWay[i].until, out var h) && h.t > (i > 0 ? bWay[i - 1].until : 0) + 5) { bHover = h; break; }
        if (bHover is { } hv) { MapDisc(hv.x, hv.y, 3 * fs, cWhite.R, cWhite.G, cWhite.B, .9f); BurnText($"CLICK: PLAN A BURN HERE, IN {FlightData.Time(hv.t)}, {HudKm(hv.up)} UP", hv.x + 3 * fs, hv.y - 11 * fs, cWhite); }
    }
    /// <summary>A name beside a place; left of it where the panel begins.</summary>
    static void BurnText(string t, double x, double y, Col c) { double most = W - Math.Min(W * .36, 47 * GW * fs) - 8 * fs, w = TextW(t, fs) + 6 * fs; GText(t, x + w > most ? Math.Max(0, Math.Min(x, most) - w - 6 * fs) : x, y, c); }
    /// <summary>What the last way passes: worked out again when it is another, else now and then.</summary>
    static void BurnPasses(V3 r, V3 v, double after, Vessel target)
    {
        long now = Environment.TickCount64; var el = OrbitPlan.Of(r, v); double key = el.Peri + el.Inc * 1e7 + el.Node * 3e6 + el.Ecc * 1e8 + (target?.Id ?? 0) * 1e9; if (now < bPassAt && (now < bPassAt - 1800 || Math.Abs(key - bPassFor) < 1e-3 * Math.Abs(key))) return; bPassAt = now + 2000; bPassFor = key; bPass = WayAhead.Passes(r, v, after, target); bOut = WayAhead.Out(r, v, after);
    }

    // ---------- beside the map
    static void BurnSteps(FcBox b, Vessel v, string label, string key, double value, Action<double> set) => b.Draw(1.7, (x, y, w) =>
    {   // [-10][-1] the number, typed when clicked [+1][+10]
        bool typing = fcTyping as string == key; double h = 13 * fs, lx = 11.7 * GW * fs, bx = x + lx, small = 2 * GW * fs + 6 * fs, big = 3 * GW * fs + 6 * fs, g = 2 * fs, fw = w - lx - 2 * (small + big) - 4 * g; Text(label, x, y + 3 * fs, fs, cDim.R, cDim.G, cDim.B);
        bool B(double at, double bw, string t) { string name = key + " " + t; if (FcPress == name) { mx = at + 2; my = y + 2; clicked = true; FcPress = null; } bool hot = In(at, y, bw, h); Rect(at, y, bw, h, 1, 1, 1, hot ? .25f : .12f); Text(t, at + bw / 2, y + 3 * fs, fs, 1, 1, 1, 1, true); if (!hot || !clicked) return false; clicked = false; return true; }
        double q = bx; if (B(q, big, "-10")) set(value - 10); q += big + g; if (B(q, small, "-1")) set(value - 1); q += small + g; double fx = q; q += fw + g; if (B(q, small, "+1")) set(value + 1); q += small + g; if (B(q, big, "+10")) set(value + 10);
        if (FcPress == key) { mx = fx + 4; my = y + 4; clicked = true; FcPress = null; } bool on = In(fx, y, fw, h); Rect(fx, y, fw, h, 1, 1, 1, typing ? .26f : on ? .18f : .07f); string s = typing ? fcName + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : "") : value.ToString("0.0", IC); var c = typing ? cWarn : Math.Abs(value) < .05 ? cDim : cWhite; Text(s, fx + fw / 2, y + 3 * fs, fs, c.R, c.G, c.B, 1, true);
        if (on && clicked) { clicked = false; if (!typing) { if (fcTyping is string && fcName.Length > 0) FcCommit(true); FcType(key, t => { if (FcNumber(t, out double n)) set(n); else if (t.Length > 0) FcBadNumber(t); }); } }
    });
    static long bHaveAt; static double bHave; static Vessel bHaveFor;
    static List<FcBox> BurnBoxes(Vessel v)
    {
        var res = new List<FcBox>(); var bs = v.Burns; int i = bs.IndexOf(bSel); var legs = BurnPlan.Legs(v); var l = legs[i]; var b = bSel; bool free = BurnsFree(v), flies = OrbitAutopilot.Flies(v); long now = Environment.TickCount64; if (now >= bHaveAt || bHaveFor != v) { bHaveAt = now + 1000; bHaveFor = v; bHave = FlightData.Make(v, (Pilot.PX, Pilot.PY, Pilot.PZ), true).Dv; }
        var a = new FcBox(bs.Count > 1 ? $"PLANNED BURN {i + 1} OF {bs.Count}" : "PLANNED BURN"); res.Add(a); double len = BurnPlan.Length(v, b), all = bs.Sum(q => q.Dv); double start = BurnPlan.Start(v, b);
        a.Row(b.Goal != null ? "IT BURNS, STILL" : "ENGINES ON IN", b.Goal != null ? $"{BurnPlan.Left(v).Len.ToString("0.0", IC)} M/S" : FlightData.Time(Math.Max(0, start)), cBurn).Row("SPEED IT ADDS", $"{b.Dv.ToString("N1", IC)} M/S").Row("BURNS FOR", len > 0 ? FlightData.Time(len) : b.Dv < .05 ? "-" : "NO ENGINE LIT").Row(bs.Count > 1 ? "ALL BURNS / THE SHIP HAS" : "THE SHIP HAS", (bs.Count > 1 ? $"{N0(all)} / " : "") + $"{N0(bHave)} M/S", all > bHave ? cBad : null); if (bs.Count > 1) a.Buttons(bs.Select((q, k) => ($"BURN {k + 1}", false, (Action)(() => BurnPick(q)))).ToArray());
        if (free)
        {
            void Set(Action f) { f(); BurnPlan.Changed(v, b); } a.Gap(); BurnSteps(a, v, "PRO/RETRO", "PRO", b.Along, n => Set(() => b.Along = n)); BurnSteps(a, v, "NORMAL/ANTI", "NORMAL", b.Normal, n => Set(() => b.Normal = n)); BurnSteps(a, v, "OUT/IN", "OUT", b.Out, n => Set(() => b.Out = n));
            a.Buttons(("MAKE IT ROUND HERE", false, () => Set(() => BurnPlan.Set(b, l, OrbitPlan.Level(l.R, l.Before, l.R.Len)))), ("NO SPEED", false, () => Set(() => b.Along = b.Normal = b.Out = 0)));
            var ends = new List<(string, bool, Action)> { ("DELETE IT", false, () => { BurnPlan.Remove(v, b); bSel = v.Burns?.FirstOrDefault(); }) }; if (bs.Count > 1) ends.Add(("DELETE ALL", true, () => { BurnPlan.Clear(v); bSel = null; })); ends.Add(("ABOUT " + (mPick?.Label ?? StarName(mStar)), false, () => { bSel = null; fcTyping = null; fcScroll = 0; })); a.Buttons(ends.ToArray());
            var w = new FcBox($"WHEN ({HudKm(l.R.Len - R)} UP)"); res.Add(w); var (r0, v0, t0) = BurnPlan.Before(v, i); var el = OrbitPlan.Of(r0, v0); double soon = Math.Max(20, Math.Min(OrbitAutopilot.Lead(v), 120)); void To(double t) => Set(() => b.In = Math.Max(t0 + 1, t)); double least = Math.Max(i == 0 ? soon : 5, 1);
            BurnSteps(w, v, "IN SECONDS", "IN", b.In, n => To(n));
            if (el.Ecc < 1 && double.IsFinite(el.Period))
            {
                var turn = new List<(string, bool, Action)> { ("LOWEST", false, () => To(t0 + BurnApsis(el, true, least))), ("HIGHEST", false, () => To(t0 + BurnApsis(el, false, least))), ("EQUATOR", false, () => { V3 nd = M.Cross(new V3(0, 1, 0), el.Normal); if (nd.Len < 1e-3) { Note("It goes round over the equator all the time", 3); return; } nd = M.Nrm(nd); To(t0 + Math.Min(OrbitPlan.TimeTo(r0, v0, nd, least), OrbitPlan.TimeTo(r0, v0, nd * -1, least))); }), ("NEXT ROUND", false, () => To(b.In + el.Period)) }; w.Buttons(turn.ToArray()); if (b.In - el.Period > t0 + least) w.Buttons(("A ROUND SOONER", false, () => To(b.In - el.Period)));
                if (Pointing.Now(v) is { Asleep: false } tg) { var (tr, tv) = BurnPlan.Now(tg); V3 tn = M.Nrm(M.Cross(tr, tv)), nd = M.Cross(el.Normal, tn); double off = Math.Acos(Math.Clamp(M.Dot(el.Normal, tn), -1, 1)) * 180 / Math.PI; w.Row("TILTED TO THE TARGET'S WAY", $"{off.ToString("0.00", IC)}\u00B0", off < .1 ? cGood : null); if (off > .02 && nd.Len > 1e-9) w.Buttons(("WHERE THE WAYS CROSS", false, () => { V3 u = M.Nrm(nd); To(t0 + Math.Min(OrbitPlan.TimeTo(r0, v0, u, least), OrbitPlan.TimeTo(r0, v0, u * -1, least))); }), ("INTO ITS PLANE", false, () => Set(() => BurnPlan.Set(b, l, OrbitPlan.InPlane(l.R, l.Before, tn))))); }
            }
        }
        var o = new FcBox(i + 1 < legs.Count ? $"THE ORBIT AFTER BURN {i + 1}" : "THE ORBIT AFTER IT"); res.Add(o); var af = OrbitPlan.Of(l.R, l.After); bool low = af.PeriAlt < LaunchAutopilot.AirTop; o.Row("LOWEST", HudKm(af.PeriAlt), low ? cBad : null); if (low) o.Note(af.PeriAlt < 0 || LaunchAutopilot.AirTop <= 0 ? "IT COMES DOWN ON THE GROUND" : "IT GOES THROUGH THE AIR", cBad); if (af.Ecc < 1) o.Row("HIGHEST", HudKm(af.ApoAlt)).Row("ONCE ROUND", FlightData.Time(af.Period)); else o.Note($"IT LEAVES {World.Planet.Name.ToUpperInvariant()}", cWarn); if (i == legs.Count - 1 && bOut is { } ou) { o.Row("OUT OF ITS PULL IN", FlightData.Time(ou.t), cWarn); if (ou.round != null) { string rn = ou.round.ToUpperInvariant(); o.Row($"THEN ROUND {rn}, LOWEST", HudKm(ou.low), ou.low < 0 ? cBad : null).Row("   HIGHEST", double.IsFinite(ou.high) ? HudKm(ou.high) : "NONE: AWAY"); } } o.Row("TILT", $"{(af.Inc * 180 / Math.PI).ToString("0.00", IC)}\u00B0");
        if (bPass.Count > 0) { var p = new FcBox(legs.Count > 1 ? "WHAT THE LAST WAY PASSES" : "WHAT IT PASSES"); res.Add(p); foreach (var q in bPass) { string nm = q.Name.ToUpperInvariant(); if (q.Enters) { p.Row($"REACHES {nm} IN", FlightData.Time(q.EnterIn), cGood); if (q.Over < 0) p.Note($"IT HITS {nm}", cBad); else p.Row("PASSES OVER ITS GROUND AT", HudKm(q.Over)); } else p.Row($"NEAREST TO {nm}", HudKm(q.Far), q.Ship ? cTarget : null).Row("   IN", FlightData.Time(q.In)); if (q.Ship) p.Row("   MOVING PAST IT AT", $"{q.Speed.ToString("0.0", IC)} M/S"); else if (!q.Enters) p.Row("   ITS PULL REACHES", HudKm(q.Reach)); } }
        var f = new FcBox("FLY IT"); res.Insert(1, f); if (flies) { FcWrap(f, OrbitAutopilot.State, cWhite); f.Buttons(("STOP THE AUTOPILOT", true, () => { OrbitAutopilot.Abort(); Note("Autopilot off", 3); })); }
        else if (EngineGroups.Auto(v)) FcWrap(f, "An autopilot is flying its own way", cWarn);
        else
        {
            string no = BurnPlan.No(v); if (no == null && all > bHave) no = $"it has {N0(all - bHave)} m/s too little"; if (all < .05) { FcWrap(f, "Pull a grip of the burn, or give it speed above", cWarn); return res; } if (no != null) FcWrap(f, "The autopilot can't: " + no, cWarn); else f.Buttons(("AUTOPILOT", false, () => { double at = bs[0].In; if (OrbitAutopilot.StartOwn(v, out string why)) Note(v.Burns is { Count: > 0 } fb && fb[0].In > at + 60 ? "The burn is too near to turn to it in time: the autopilot flies it the next time round" : "The autopilot flies the planned burns", 5); else Note("Autopilot: " + why, 5); }), (BurnPlan.Warp ? "STOP THE WARP" : "WARP TO IT", false, () => { BurnPlan.Warp = !BurnPlan.Warp; if (!BurnPlan.Warp) TimeWarp.Reset(); else { b.Told = false; if (start < OrbitAutopilot.Lead(v) + 15) { BurnPlan.Warp = false; Note("It is near already", 3); } } })); f.Note("OR BY HAND: PRESS BURN BESIDE THE BALL");
        }
        return res;
    }
}
