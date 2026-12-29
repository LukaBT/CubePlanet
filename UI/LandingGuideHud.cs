namespace CubePlanet;

/// <summary>
/// The landing by hand on the screen (LandingGuide, VESSELS.md section 95): a ring lying on the ground where the ship comes down as it falls now, with the time till then and how far off it is; over the ball one line that says what to do
/// next: brake in so many seconds, brake now, hold so much throttle, or what makes it impossible. On the throttle's arc a mark: the throttle that stops the ship just over the ground. With an autopilot at the controls only the ring.
/// </summary>
public static partial class UI
{
    /// <summary>The one line, and how bad it is (0 to know, 1 soon, 2 now, 3 it can't, 4 all is well).</summary>
    internal static (string text, int kind) GuideLine(Vessel v, LandingGuide.Look g)
    {
        if (g.Down) return ($"DOWN: ENGINES OFF ({Keybinds.Name("cut")})", 4); if (g.No != null) return (g.No, 3); if (!g.Engines) return ($"DOWN IN {FlightData.Time(g.In)}, AT {g.Speed:0} M/S", g.Speed > 12 ? 1 : 0);
        bool burns = g.Throttle > 0; if (burns && g.BrakeIn < 3) { double off = v.Throttle - g.Throttle; return ($"{(off < -.12 ? "THROTTLE UP TO" : off > .15 ? "THROTTLE DOWN TO" : "HOLD THROTTLE AT")} {Math.Clamp(Math.Ceiling(g.Throttle * 100), 1, 100):0} %", off < -.12 ? 2 : off > .15 ? 1 : 4); }
        string turn = g.Off > 12 && g.BrakeIn < 30 ? ", TURN TAIL FIRST" : ""; return g.BrakeIn <= .5 ? ("BRAKE NOW" + turn, 2) : ($"BRAKE IN {(g.BrakeIn < 100 ? $"{g.BrakeIn:0} S" : FlightData.Time(g.BrakeIn))}{turn}", g.BrakeIn < 12 ? 1 : 0);
    }

    /// <returns>Where the next thing above it may stand.</returns>
    static double DrawGuide(Vessel v, LandingGuide.Look g, double cx, double cy, double top, double rim0, double rim1)
    {
        double u = U; bool auto = EngineGroups.Auto(v); var (text, kind) = GuideLine(v, g); bool blink = Environment.TickCount64 % 700 < 420; Col c = kind switch { 1 => cWarn, 2 or 3 => cBad, 4 => cGood, _ => cWhite };
        // ---- the ring on the ground
        V3 at = v.ToWorld(v.CoM), up = M.Nrm(g.Spot), e = M.Cross(new V3(0, 1, 0), up); e = e.Len < 1e-3 ? new V3(1, 0, 0) : M.Nrm(e); V3 n = M.Cross(up, e), eye = new(Camera.C.x, Camera.C.y, Camera.C.z); double far = (g.Spot - eye).Len, wide = Math.Max(Math.Max(v.SMaxX - v.SMinX, v.SMaxZ - v.SMinZ) * .5 + 1, far * .03); Col rc = g.No != null ? cBad : cWhite;
        bool seen = false; V3 flat = g.Spot - at; flat -= up * M.Dot(flat, up); double m = flat.Len;
        if (!g.Down && !BehindPlanet(g.Spot + up * 2))
        {
            V3 mid = g.Spot + up * Math.Min(1, far * .01); bool Line(V3 a, V3 b) { if (!OnScreen(a, out double x0, out double y0) || !OnScreen(b, out double x1, out double y1)) return false; Stroke(x0, y0, x1, y1, 3.4 * u, new(0, 0, 0), .55); Stroke(x0, y0, x1, y1, 1.4 * u, rc, 1); return true; }
            const int N = 28; V3 At(int i, double r) => mid + e * (Math.Cos(i * 2 * Math.PI / N) * r) + n * (Math.Sin(i * 2 * Math.PI / N) * r); for (int i = 0; i < N; i++) Line(At(i, wide), At(i + 1, wide)); for (int i = 0; i < 4; i++) Line(At(i * 7, wide * .3), At(i * 7, wide * 1.3));
            if (OnScreen(mid, out double sx, out double sy)) { seen = sy < H - 40 * u && !(Math.Abs(sx - cx) < 175 * u && sy > cy - rim1); string t = $"DOWN HERE IN {FlightData.Time(g.In)}"; if (OnScreen(mid - Camera.C.up * (wide * 1.4), out _, out double ly)) sy = Math.Max(sy, ly); sy = Math.Min(sy + 3 * u, H - 30 * u); if (Math.Abs(sx - cx) > rim1 * 3 || sy < top - 24 * Ts) { double tw = TextW(t, Ts) + 8 * u; Rect(sx - tw / 2, sy - 1.5 * Ts, tw, 20 * Ts, .02f, .035f, .055f, .5f); Say(t, sx, sy, rc, Ts, 0); Say(g.Place ?? (m < 1000 ? $"{m:0} M AWAY" : HudKm(m) + " AWAY"), sx, sy + 9.5 * Ts, g.Place != null ? cWarn : cDim, Ts, 0); } }
        }
        if (auto) return top;
        // ---- the throttle that stops it, on its arc
        if (g.Throttle > 0 && g.No == null && g.BrakeIn < 3) { double a = (215 + 110 * Math.Min(1, g.Throttle)) * Math.PI / 180, sn = Math.Sin(a), cs = -Math.Cos(a); Stroke(cx + sn * (rim0 - 2 * u), cy + cs * (rim0 - 2 * u), cx + sn * (rim1 + 3 * u), cy + cs * (rim1 + 3 * u), 2 * u, cGood, 1); }
        // ---- what to do
        double big = text.Length > 34 ? Ts : S * 1.5, w = TextW(text, big) + 12 * u, h = 8 * big + 5 * S, y = top - h - 2 * S; Panel(cx - w / 2, y, w, h); Say(text, cx, y + 3 * S, c, big, 0, kind == 2 && !blink ? .45 : 1); top = y - 2 * S;
        if (!g.Down && !seen)
        {   // the ring is out of sight: where it is, in words
            double way = (Math.Atan2(M.Dot(flat, e), M.Dot(flat, n)) * 180 / Math.PI + 360) % 360; string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }; string where = m < wide ? "RIGHT UNDER YOU" : $"{(m < 1000 ? $"{m:0} M" : HudKm(m))} {names[(int)Math.Round(way / 45) % 8]} OF HERE"; string t = $"COMES DOWN {where}, {(g.Place != null ? "ON " + g.Place : "LOOK DOWN TO SEE IT")}"; double tw = TextW(t, Ts) + 10 * u; Rect(cx - tw / 2, top - 11 * Ts, tw, 10.5 * Ts, .02f, .035f, .055f, .5f); Say(t, cx, top - 9.3 * Ts, g.Place != null ? cWarn : cPro, Ts, 0); top -= 12.5 * Ts;
        }
        return top;
    }
}
