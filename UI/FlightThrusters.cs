namespace CubePlanet;

/// <summary>
/// The six ways the thrusters push a ship (<see cref="Thrusters"/>), as arrows at the ship itself, or before the eyes of whoever sits inside: each points where the ship goes and carries the key that does it. One that goes straight away from
/// the eye or towards it is drawn slantwise, as on a drawing of a box. Bright: it is pushing; pale: no thruster pushes that way.
/// </summary>
public static partial class UI
{
    static readonly string[] pushKey = { "noseright", "noseleft", "more", "less", "nosedown", "noseup" }, pushName = { "", "", "", "", "AWAY", "BACK" }; static long pushAt; static (double full, double secs) pushLeft; static readonly double[] pushN = new double[6];
    static void DrawThrusters()
    {
        if (!Thrusters.On || Pilot.V is not { } v || screen != null) return; double u = U, cx = W / 2.0, cy = H * .36, len = 62 * u; var C = Camera.C;
        if (Pilot.Chase && OnScreen(v.BoundsCentre, out double sx, out double sy)) { cx = sx; cy = sy; double far = (v.BoundsCentre - new V3(C.x, C.y, C.z)).Len; len = Math.Clamp(v.BoundsRadius / Math.Max(far, 1) / Math.Tan(C.fov / 2) * H / 2 * .8, 55 * u, 120 * u); }
        cx = Math.Clamp(cx, len * 1.2 + 20 * u, W - len * 1.2 - 20 * u); double high = 74 * S + 24 * Ts + 26 * u + len; cy = Math.Clamp(cy, high, Math.Max(high, H - 125 * u - len)); // (under the line that says what they give, over the ball)
        long now = Environment.TickCount64; if (now > pushAt || now < pushAt - 1000) { pushAt = now + 250; pushLeft = Thrusters.Left(v); for (int k = 0; k < 6; k++) pushN[k] = Thrusters.Force(v, Thrusters.Way(k)); }
        for (int pass = 0; pass < 2; pass++) for (int k = 0; k < 6; k++)
            {
                V3 way = Thrusters.Way(k), d = v.DirToWorld(way); double dx = M.Dot(d, C.rt), dy = -M.Dot(d, C.up), z = M.Dot(d, C.f); if ((z > 0) != (pass == 0)) continue; /* (those that go away first: behind) */ dx += z * .5; dy -= z * .42; bool can = pushN[k] > 1, fires = can && M.Dot(v.Trans, way) > .3; Col c = !can ? cDim : fires ? new(1, .75f, .3f) : k >> 1 == 0 ? new(1, .55f, .5f) : k >> 1 == 1 ? cGood : new(.5f, .7f, 1); double a = can ? 1 : .35, l = Math.Sqrt(dx * dx + dy * dy); if (l < .05) continue;
                double x0 = cx + dx * len * .3, y0 = cy + dy * len * .3, x1 = cx + dx * len, y1 = cy + dy * len; Arrow(x0, y0, x1, y1, (fires ? 4.4 : 3.2) * u + 1.4 * u, new(0, 0, 0), .4 * a); Arrow(x0, y0, x1, y1, (fires ? 4.4 : 3.2) * u, c, a);
                string key = Keybinds.Name(pushKey[k]); double kw = Math.Max(TextW(key, S * 1.25), 9 * S) + 5 * u, kh = 13 * S, tx = x1 + dx / l * (kw / 2 + 7 * u), ty = y1 + dy / l * (kh / 2 + 7 * u); Rect(tx - kw / 2, ty - kh / 2, kw, kh, .02f, .035f, .055f, .8f * (float)a); Rect(tx - kw / 2, ty + kh / 2 - 1.2 * u, kw, 1.2 * u, c.R, c.G, c.B, (float)a); Say(key, tx, ty - 5 * S, fires ? c : cWhite, S * 1.25, 0, a);
                if (pushName[k] != "") Say(pushName[k], tx, ty + kh / 2 + 2 * u, cDim, Ts, 0, a);
            }
        double most = pushN.Max() / Math.Max(v.Mass, 1); string gives = pushLeft.full <= 1e-6 ? "THEIR TANKS ARE EMPTY (HYDROGEN AND OXYGEN)" : $"{(most < .1 ? (most * 60).ToString("0.0", IC) + " M/S A MINUTE" : most.ToString("0.0", IC) + " M/S A SECOND")}, PROPELLANT {pushLeft.full * 100:0}%{(pushLeft.secs < 6000 ? $" ({FlightData.Time(pushLeft.secs)})" : "")}", head = "MOVING BY THRUSTERS", off = $"{Keybinds.Name("hook")}: STEER AGAIN";
        double w = Math.Max(TextW(gives, Ts), TextW(head + "   " + off, Ts)) + 10 * u, py = 74 * S; Panel(cx = W / 2.0 - w / 2, py, w, 21 * Ts); Say(head, cx + 5 * u, py + 3 * Ts, cWarn); Say(off, cx + w - 5 * u, py + 3 * Ts, cDim, Ts, 1); Say(gives, W / 2.0, py + 12.5 * Ts, pushLeft.full < .1 ? cBad : cWhite, Ts, 0);
    }
}
