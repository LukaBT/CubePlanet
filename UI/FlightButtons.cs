namespace CubePlanet;

/// <summary>
/// The buttons beside the ball (VESSELS.md section 76): each turns the ship to a direction and holds it (<see cref="Pointing"/>), and the target: ships near and far are marked on the screen, close by
/// their free ports too, and a click on a mark makes it the target. In a seat Alt brings the mouse pointer out for them (Alt again: back to looking round; the right button held looks round too).
/// </summary>
public static partial class UI
{
    /// <summary>The mouse pointer is out while one flies.</summary>
    public static bool Pointer;
    static readonly Col cTarget = new(1, .5f, .66f);
    static Col MarkCol(int mode) => mode switch { Pointing.Along or Pointing.Back => cPro, Pointing.Normal or Pointing.Anti => cNorm, Pointing.Out or Pointing.In => cRad, Pointing.Burn => cBurn, _ => cTarget };
    static readonly string[] pointName = { "HOLD", "PRO", "RETRO", "NORMAL", "ANTI", "OUT", "IN", "TARGET", "AWAY", "PORT", "BURN" };

    /// <summary>A mark: the ball's, and on the buttons. kind: as in Pointing, 10 a burn.</summary>
    static void Symbol(int kind, double x, double y, double k, double lw, Col c, double a = 1)
    {
        double u = U; void S0(double ax, double ay, double bx, double by) { Stroke(x + ax * k, y + ay * k, x + bx * k, y + by * k, lw + 1.4 * u, new(0, 0, 0), .35 * a); Stroke(x + ax * k, y + ay * k, x + bx * k, y + by * k, lw, c, a); }
        void Ring() { Arc(x, y, k * .72 - .9 * u, k * .72 + .9 * u, 0, 360, new(0, 0, 0), .35 * a); Arc(x, y, k * .72 - lw / 2, k * .72 + lw / 2, 0, 360, c, a); }
        switch (kind)
        {
            case Pointing.Along: Ring(); Disc(x, y, .9 * u, c, a); S0(0, -.8, 0, -1.6); S0(-.8, 0, -1.6, 0); S0(.8, 0, 1.6, 0); break;
            case Pointing.Back: Ring(); S0(-.5, -.5, .5, .5); S0(-.5, .5, .5, -.5); S0(0, -.8, 0, -1.6); S0(-.7, .45, -1.35, .9); S0(.7, .45, 1.35, .9); break;
            case Pointing.Normal: S0(0, -1.1, .95, .7); S0(.95, .7, -.95, .7); S0(-.95, .7, 0, -1.1); Disc(x, y, .8 * u, c, a); break;
            case Pointing.Anti: S0(0, 1.1, .95, -.7); S0(.95, -.7, -.95, -.7); S0(-.95, -.7, 0, 1.1); Disc(x, y, .8 * u, c, a); break;
            case Pointing.Out: Ring(); Disc(x, y, .8 * u, c, a); foreach (var (ax, ay) in Four) S0(ax * .72, ay * .72, ax * 1.25, ay * 1.25); break;
            case Pointing.In: Ring(); foreach (var (ax, ay) in Four) S0(ax * .62, ay * .62, ax * .2, ay * .2); break;
            case Pointing.At: Arc(x, y, k * .85 - lw / 2, k * .85 + lw / 2, 20, 160, c, a); Arc(x, y, k * .85 - lw / 2, k * .85 + lw / 2, 200, 340, c, a); Disc(x, y, 1.2 * u, c, a); break;
            case Pointing.Away: for (int i = 0; i < 3; i++) { double q = (60 + i * 120) * Math.PI / 180; S0(Math.Sin(q) * .35, -Math.Cos(q) * .35, Math.Sin(q) * 1.15, -Math.Cos(q) * 1.15); } break;
            case Pointing.Port: S0(-.85, -.85, .85, -.85); S0(.85, -.85, .85, .85); S0(.85, .85, -.85, .85); S0(-.85, .85, -.85, -.85); Disc(x, y, 1.1 * u, c, a); break;
            case Pointing.None: S0(-.8, 0, .8, 0); S0(0, -.8, 0, .8); break;
            default: Disc(x, y, 1.1 * u, c, a); for (int i = 0; i < 3; i++) { double q = i * 120 * Math.PI / 180; S0(Math.Sin(q) * .5, -Math.Cos(q) * .5, Math.Sin(q) * 1.5, -Math.Cos(q) * 1.5); } break;
        }
    }

    /// <summary>A click of the pointer on a place of the flight display (a bench's FcPress too).</summary>
    static bool HudClick(string name, double x, double y, double w, double h, out bool hot)
    {
        hot = !Captive && Pointer && screen == null && !settingsOpen && In(x, y, w, h); if (FcPress == name) { FcPress = null; return hot = true; } if (!hot || !clicked) return false; clicked = false; return true;
    }
    static double ButtonsW => 84 * U;
    /// <summary>The buttons, two in a row.</summary>
    static void DrawButtons(Vessel v, double x, double y, double h)
    {
        double u = U, gap = 2 * u, bw = (ButtonsW - gap) / 2, burn = v.Burns != null ? 1 : 0, rcs = Thrusters.Has(v) ? 1 : 0, bh = (h - (5 + burn + rcs) * gap - 9.5 * Ts) / (6 + burn + rcs); bool auto = EngineGroups.Auto(v);
        void B(int row, int col, string name, int icon, Col c, bool on, bool can, Action act, int wide = 1)
        {
            double bx = x + col * (bw + gap), by = y + row * (bh + gap), w = wide * bw + (wide - 1) * gap; bool press = HudClick("BALL " + name, bx, by, w, bh, out bool hot); Rect(bx, by, w, bh, .02f, .035f, .055f, .72f); if (on) Rect(bx, by, w, bh, c.R, c.G, c.B, .42f); else if (hot) Rect(bx, by, w, bh, c.R, c.G, c.B, .22f); if (on) Rect(bx, by, 1.2 * u, bh, c.R, c.G, c.B, 1);
            double a = on || can ? 1 : .35, tx = bx + 4 * u; if (icon >= 0) { Symbol(icon, bx + 7 * u, by + bh / 2, 3.1 * u, .9 * u, c, a); tx = bx + 13.5 * u; } Say(name, tx, by + bh / 2 - 3.5 * Ts, on ? cWhite : c, Ts, -1, a); if (press) act();
        }
        void P(int row, int col, int mode) { bool on = v.HoldTo == mode; B(row, col, pointName[mode], mode, MarkCol(mode), on, !auto && !v.Asleep && Pointing.Can(v, mode), () => Note(Pointing.Press(v, mode), 3)); }
        B(0, 0, "HOLD", Pointing.None, cGood, v.Sas && !v.HoldSpin && v.HoldTo == 0 && !auto, !auto, () => { if (auto) Note("An autopilot is flying: switch it off first", 3); else if (v.HoldTo != 0) { Pointing.Stop(v); Note("Holds the attitude it has", 3); } else { v.Sas = !v.Sas || v.HoldSpin; v.HoldSpin = false; Note(v.Sas ? "SAS on: holds the attitude" : "SAS off", 3); } });
        bool turns = Settings.SET.camship > .5; B(0, 1, turns ? "CAM SHIP" : "CAM DOWN", -1, cDim, false, true, () => { Settings.SET.camship = turns ? 0 : 1; Note(turns ? "Camera: the planet stays down" : "Camera: turns with the ship", 3); });
        P(1, 0, Pointing.Along); P(1, 1, Pointing.Back); P(2, 0, Pointing.Normal); P(2, 1, Pointing.Anti); P(3, 0, Pointing.Out); P(3, 1, Pointing.In); P(4, 0, Pointing.At); P(4, 1, Pointing.Away); P(5, 0, Pointing.Port);
        bool have = Pointing.Now(v) != null; B(5, 1, have ? "CLEAR" : "NEAREST", -1, cTarget, false, have || Pickable(v).Any(), () => { if (have) { Pointing.Clear(); Note("No target", 2); } else PickNearest(v); });
        if (burn > 0) { bool on = v.HoldTo == Pointing.Burn; B(6, 0, "BURN", Pointing.Burn, cBurn, on, !auto && Pointing.Can(v, Pointing.Burn), () => Note(Pointing.Press(v, Pointing.Burn), 3), 2); }
        if (rcs > 0) B(6 + (int)burn, 0, $"THRUSTERS ({Keybinds.Name("hook")})", -1, cWarn, Thrusters.On, !auto && !v.Asleep, () => Note(Thrusters.Toggle(v), 6), 2);
        Rect(x, y + h - 9 * Ts, ButtonsW, 9 * Ts, .02f, .035f, .055f, .6f); Say(Pointer ? "ALT: LOOK ROUND" : "ALT: MOUSE POINTER", x + ButtonsW / 2, y + h - 7.5 * Ts, Pointer ? cWarn : cDim, Ts, 0);
    }

    // ---------- the target, on the screen
    static IEnumerable<Vessel> Pickable(Vessel v) { V3 c = v.ToWorld(v.CoM); return Vessels.All.Where(o => o != v && (o.Count >= 8 || VesselDocking.Ports(o).Any()) && o.Rock == null && !(Joints.Any && Joints.Group(v).Contains(o)) && (o.ToWorld(o.CoM) - c).Len < 2e6); }
    static void PickNearest(Vessel v)
    {
        V3 c = v.ToWorld(v.CoM); var near = Pickable(v).OrderBy(o => (o.ToWorld(o.CoM) - c).Len).ToList(); var t = near.FirstOrDefault(o => DockAutopilot.Free(o).Count > 0) ?? near.FirstOrDefault(); if (t == null) { Note("No other vessel near", 3); return; }
        var size = VesselDocking.Ports(v).Where(q => !VesselDocking.Docked(v, q.X, q.Y, q.Z, q.N)).Select(q => q.Size).ToHashSet(); var port = DockAutopilot.Free(t).Where(q => size.Contains(q.Size)).OrderBy(q => (q.Face - c).Len).FirstOrDefault(); PickTarget(t, port == null ? null : (port.X, port.Y, port.Z));
    }
    static void PickTarget(Vessel t, (int, int, int)? port) { Pointing.Aim(t, port); Note($"Target: {t.Name}{(port != null ? ", a docking port" : "")}", 3); }
    static bool OnScreen(V3 p, out double x, out double y)
    {
        var C = Camera.C; V3 d = p - new V3(C.x, C.y, C.z); double z = M.Dot(d, C.f), t = Math.Tan(C.fov / 2); x = y = 0; if (z < .05) return false; double px = M.Dot(d, C.rt) / (z * t * C.asp), py = M.Dot(d, C.up) / (z * t); x = W / 2.0 * (1 + px); y = H / 2.0 * (1 - py); return Math.Abs(px) < 1 && Math.Abs(py) < 1;
    }
    /// <summary>Is the planet between the eyes and a place?</summary>
    static bool BehindPlanet(V3 p) { if (World.Void) return false; V3 e = new(Camera.C.x, Camera.C.y, Camera.C.z), d = p - e; double l = d.Len, along = -M.Dot(e, d) / Math.Max(1e-9, l); return along > 0 && along < l && (e + d * (along / l)).Len < R * .999; }
    static void DrawTargets(Vessel v)
    {
        double u = U; V3 c = v.ToWorld(v.CoM); var target = Pointing.Now(v); var port = target == null ? null : Pointing.TargetPort(); bool pick = Pointer && !Captive || FcPress?.StartsWith("PICK ") == true; string far(double m) => m < 1000 ? $"{m:0} M" : HudKm(m);
        if (target != null)
        {   // the target: brackets, its name and how far; out of sight an arrow at the edge
            V3 s = Pointing.Spot; double d = (s - c).Len; if (OnScreen(s, out double x, out double y) && !BehindPlanet(s)) { double k = 7 * u; foreach (var (sx, sy) in Four) { double a = Math.Sign(sx), b = Math.Sign(sy); Stroke(x + a * k, y + b * k, x + a * k * .45, y + b * k, 1.2 * u, cTarget, 1); Stroke(x + a * k, y + b * k, x + a * k, y + b * k * .45, 1.2 * u, cTarget, 1); } Say($"{target.Name}{(port != null ? " PORT" : "")}  {far(d)}", x, y + k + 2 * u, cTarget, Ts, 0); }
        }
        if (!pick || screen != null) return; var taken = new List<(double x, double y)>(); int no = 0;
        foreach (var o in Pickable(v).OrderBy(o => (o.ToWorld(o.CoM) - c).Len).Take(24))
        {
            V3 oc = o.ToWorld(o.CoM); double d = (oc - c).Len; bool ship = o == target;
            if (d < 1500) foreach (var q in DockAutopilot.Free(o)) { bool on = port != null && o == target && (port.X, port.Y, port.Z) == (q.X, q.Y, q.Z); if (!OnScreen(q.Face, out double px, out double py) || on) continue; double k = 3.4 * u; if (HudClick($"PICK PORT {++no}", px - 2 * k, py - 2 * k, 4 * k, 4 * k, out bool hot)) PickTarget(o, (q.X, q.Y, q.Z)); Symbol(Pointing.Port, px, py, k, 1 * u, hot ? cWhite : cTarget, hot ? 1 : .8); if (hot) Say($"PORT, {q.Size} X {q.Size} M", px, py - k - 9 * Ts, cWhite, Ts, 0); taken.Add((px, py)); }
            if (ship || !OnScreen(oc, out double x, out double y) || BehindPlanet(oc) || taken.Any(q => Math.Abs(q.x - x) + Math.Abs(q.y - y) < 12 * u)) continue; taken.Add((x, y)); string t = $"{o.Name}  {far(d)}"; double w = Math.Max(14 * u, TextW(t, Ts)); if (HudClick("PICK " + o.Name.ToUpperInvariant(), x - w / 2, y - 6 * u, w, 13 * u + 8 * Ts, out bool h2)) PickTarget(o, null); Symbol(Pointing.At, x, y, 3.6 * u, 1 * u, h2 ? cWhite : cGood, h2 ? 1 : .8); Say(t, x, y + 5.5 * u, h2 ? cWhite : cGood, Ts, 0, .9);
        }
    }

    /// <summary>Beside the ball while the ways go by the target: how far, how fast nearer and past, and for a port how far off its axis and how crooked.</summary>
    static void TargetPanel(Vessel v, double x, double y, double w, double h)
    {
        double u = U, step = 11.4 * Ts, ix = x + 5 * u, iw = w - 10 * u, ry = y + 4 * u; Panel(x, y, w, h); var t = Pointing.Target; var p = Pointing.TargetPort(); var mine = p == null ? null : Pointing.Mine(v); V3 from = mine?.Face ?? v.ToWorld(v.CoM), d = Pointing.Spot - from, s = Pointing.SpeedTo(v); double far = d.Len; string nm = t.Name.ToUpperInvariant(); int n = Math.Max(4, (int)(iw / (GW * Ts))); Say(nm.Length > n ? nm[..n] : nm, ix, ry, cTarget); ry += step * 1.1;
        V3 to = far > .01 ? d / far : new V3(1, 0, 0); double near = M.Dot(s, to), side = (s - to * near).Len; string M2(double q) => q < 100 ? q.ToString("0.00", IC) : N0(q); HudRow("DISTANCE", far < 1000 ? $"{far.ToString("0.0", IC)} M" : HudKm(far), ix, ry, iw); ry += step; double stop = far / Math.Max(.01, near); HudRow(near >= 0 ? "COMES NEARER" : "MOVES AWAY", $"{M2(Math.Abs(near))} M/S", ix, ry, iw, near > .5 && stop < 15 ? cBad : near > 0 ? cGood : cWarn); ry += step; HudRow("SIDEWAYS", $"{M2(side)} M/S", ix, ry, iw, side > .3 && far < 200 ? cWarn : null); ry += step;
        if (p == null) { if (Vessels.All.Contains(t) && DockAutopilot.Free(t).Count > 0) { Say("PICK ONE OF ITS PORTS", ix, ry, cDim); ry += step; Say("TO LINE UP WITH IT", ix, ry, cDim); } return; }
        if (mine == null) { Say("NO PORT OF YOURS FITS", ix, ry, cBad); return; }
        V3 nT = p.NW, off = d * -1; double gap = M.Dot(off, nT); V3 lat = off - nT * gap; double crooked = Math.Acos(Math.Clamp(-M.Dot(mine.NW, nT), -1, 1)) * 180 / Math.PI; HudRow("OFF ITS AXIS", $"{(lat.Len < 1000 ? lat.Len.ToString("0.00", IC) + " M" : HudKm(lat.Len))}", ix, ry, iw, lat.Len < .3 ? cGood : cWarn); ry += step; HudRow("CROOKED", $"{crooked.ToString("0.0", IC)}\u00B0", ix, ry, iw, crooked < 3 ? cGood : cWarn); ry += step;
        // where the port is, seen along the axis from one's own port: bring the cross into the middle
        double r = Math.Min((y + h - ry - 3 * u) / 2, 15 * u); if (r < 8 * u) return; double cx = ix + iw - r, cy = ry + r + u; Disc(cx, cy, r, new(.05f, .08f, .11f), .9); Arc(cx, cy, r - .7 * u, r, 0, 360, cDim, .6); Stroke(cx - r, cy, cx + r, cy, .6 * S, cDim, .4); Stroke(cx, cy - r, cx, cy + r, .6 * S, cDim, .4);
        var (px, py, pz) = Pilot.PodFrame(); V3 rt = v.DirToWorld(px), bk = v.DirToWorld(pz); double lx = -M.Dot(lat, rt), ly = -M.Dot(lat, bk), ll = Math.Sqrt(lx * lx + ly * ly), k = ll < 1e-6 ? 0 : Math.Min(1, Math.Log10(1 + ll * 3) / 2.2) * r / ll; Symbol(Pointing.Port, cx + lx * k, cy - ly * k, 2.4 * u, .9 * u, lat.Len < .3 ? cGood : cTarget); V3 sl = s - nT * M.Dot(s, nT); double vx = M.Dot(sl, rt), vy = M.Dot(sl, bk), vl = Math.Sqrt(vx * vx + vy * vy); if (vl > .02) { double q = Math.Min(1, Math.Log10(1 + vl * 10) / 2) * r / vl; Arrow(cx, cy, cx + vx * q, cy - vy * q, 1.4 * u, cPro, .95); }
        double tx = ix; Say(gap < 0 ? "BEHIND THE PORT" : $"GAP {(gap < 1000 ? gap.ToString("0.0", IC) + " M" : HudKm(gap))}", tx, ry + 2 * u, gap < 0 ? cBad : cWhite); if (lat.Len > .1 && r > 0) { var keys = new List<(string k, double d)>(); V3 go = lat / -lat.Len; foreach (var (ax, plus, minus) in new[] { (px, "L", "J"), (py, "H", "N"), (pz, "K", "I") }) { double q = M.Dot(v.DirToWorld(ax), go); if (Math.Abs(q) > .35) keys.Add((q > 0 ? plus : minus, -Math.Abs(q))); } if (keys.Count > 0) Say("PUSH " + string.Join(" ", keys.OrderBy(q => q.d).Select(q => q.k)), tx, ry + 2 * u + step, cDim); }
    }
}
