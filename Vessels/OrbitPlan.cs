namespace CubePlanet;

/// <summary>
/// Orbits described and changed (VESSELS.md section 37). <see cref="Elements"/>: an orbit by its usual numbers. <see cref="Goal"/>: the orbit
/// wanted. <see cref="Make"/>: the burns that get there, each an instant change of velocity at a point of the orbit: the height changed at an
/// apsis (first one side of the orbit, then the other), the plane turned where the two planes cross. Every order and every choice of apsis is
/// tried and the cheapest kept that never dips into the air. Only mathematics: OrbitAutopilot flies it.
/// </summary>
public static class OrbitPlan
{
    /// <summary>An orbit: radii (m) of its lowest and highest point, its tilt to the equator (0..pi: over half pi it goes round westward), the
    /// longitude where it crosses the equator northward, the angle from there to the lowest point, where the body is from the lowest point
    /// (all rad), time once round (s), its plane's normal.</summary>
    public readonly record struct Elements(double Peri, double Apo, double Ecc, double Inc, double Node, double ArgPeri, double Anomaly, double Period, V3 Normal)
    {
        public double PeriAlt => Peri - R; public double ApoAlt => Apo - R;
    }
    static double Mu => VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu;
    static readonly V3 Pole = new(0, 1, 0);
    public static double Lat(V3 p) => Math.Asin(Math.Clamp(p.Y / p.Len, -1, 1));
    public static double Lon(V3 p) => Math.Atan2(p.X, p.Z);
    public static V3 Dir(double lat, double lon) => new(Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat), Math.Cos(lat) * Math.Cos(lon));
    /// <summary>The way to the crossing of the equator (northward) of an orbit with this normal; a fixed one for an orbit round the equator.</summary>
    static V3 NodeDir(V3 n) { V3 d = M.Cross(Pole, n); return d.Len > 1e-9 ? M.Nrm(d) : new V3(0, 0, 1); }
    public static V3 NormalOf(double inc, double node) { V3 nd = Dir(0, node); return M.Rot(Pole, nd, inc); }

    public static Elements Of(V3 r, V3 v)
    {
        var (_, e, peri, apo, per) = Kepler.Shape(r, v, Mu); V3 hv = M.Cross(r, v), n = M.Nrm(hv), nd = NodeDir(n), ev = M.Cross(v, hv) / Mu - r / r.Len;
        double arg = e > 1e-6 ? LaunchAutopilot.Ahead(nd, ev, n) : 0; V3 p = e > 1e-6 ? ev : nd; double an = LaunchAutopilot.Ahead(p, r, n);
        static double W(double a) => a < 0 ? a + 2 * Math.PI : a;
        return new Elements(peri, apo, e, Math.Acos(Math.Clamp(n.Y, -1, 1)), Lon(nd), W(arg), W(an), per, n);
    }

    /// <summary>The orbit wanted: heights (m over the ground's zero) of its lowest and highest point; its tilt (null: as it is); the longitude it
    /// crosses the equator northward at (null: as it is), or its plane outright.</summary>
    public sealed class Goal
    {
        public double Peri, Apo; public double? Inc, Node; public V3? Normal;
        /// <summary>How near its heights are near enough (m), and its plane (rad): an orbit only passed through on the way down need not be exact.</summary>
        public double Near = HeightOk, PlaneNear = PlaneOk;
        /// <summary>How long it stays in the orbit it is in before it sets off (s): till the ground has turned the place it is to land at under it.</summary>
        public double Hold;
        /// <summary>The plane's normal for a body now in an orbit with normal n: the one wanted nearest to what was asked.</summary>
        public V3 NormalFrom(V3 n)
        {
            if (Normal is { } g) return M.Nrm(g); if (Inc == null && Node == null) return n; double inc = Inc ?? Math.Acos(Math.Clamp(n.Y, -1, 1));
            return NormalOf(inc, Node ?? Lon(NodeDir(n)));
        }
    }
    public enum Kind { Height, Plane, Round, Own }
    /// <summary>One burn: when (s from the plan's start), where, the change of velocity, the velocity before and after. For a height burn the
    /// radius the other side of the orbit gets (Other); for a plane burn the plane's new normal. Round: a round orbit
    /// right where the body is, its fall stopped (the autopilot's way out of a fall). Own: one the player planned (BurnPlan).</summary>
    public sealed class Burn { public Kind Kind; public double T, Other; public V3 R, Dv, VBefore, VAfter, Normal; public string What; }
    public sealed class Plan { public readonly List<Burn> Burns = new(); public double Dv, Time, Low = double.MaxValue; public V3 REnd, VEnd; }

    /// <summary>Nearer than this is there: m on either side of the orbit, rad of its plane.</summary>
    public const double HeightOk = 400, PlaneOk = .001;
    /// <summary>Is a radius the one wanted, to near m (far out to a thousandth of it: an engine's last tenth of a metre a second is kilometres there)?</summary>
    static bool Is(double a, double want, double near) => Math.Abs(a - want) < Math.Max(near, want * 1e-3);
    /// <summary>The lowest an orbit may go (m): a little over the air.</summary>
    public static double Floor => LaunchAutopilot.AirTop + 1500;

    /// <summary>Seconds until the body is dir's way in its orbit (dir in the orbit's plane), at least from after now.</summary>
    internal static double TimeTo(V3 r, V3 v, V3 dir, double from)
    {
        var (a, e, _, _, per) = Kepler.Shape(r, v, Mu); if (e >= 1) return double.PositiveInfinity; V3 hv = M.Cross(r, v), n = M.Nrm(hv), ev = M.Cross(v, hv) / Mu - r / r.Len; V3 p = e > 1e-9 ? ev : r;
        double Mean(double nu) { double E = 2 * Math.Atan2(Math.Sqrt(1 - e) * Math.Sin(nu / 2), Math.Sqrt(1 + e) * Math.Cos(nu / 2)); return E - e * Math.Sin(E); }
        double m0 = Mean(LaunchAutopilot.Ahead(p, r, n)), m1 = Mean(LaunchAutopilot.Ahead(p, dir, n)), t = (m1 - m0) / (2 * Math.PI) * per; _ = a;
        while (t < from) t += per; while (t - per >= from) t -= per; return t;
    }
    static double Speed(double r, double other) => Math.Sqrt(Mu * (2 / r - 2 / (r + other)));
    /// <summary>The way along the orbit at r (level), going the way v does.</summary>
    static V3 Along(V3 r, V3 v) => M.Nrm(M.Cross(M.Cross(r, v), r));

    sealed class State { public V3 R, V; public double T; public Plan P = new(); public State Copy() { var s = new State { R = R, V = V, T = T }; s.P.Burns.AddRange(P.Burns); s.P.Dv = P.Dv; s.P.Low = P.Low; return s; } }
    /// <summary>The state carried on to the burn at time t (from now on it), the burn made.</summary>
    static void Do(State s, double wait, Func<V3, V3, V3> after, Kind k, double other, V3 normal, string what)
    {
        var (r, v) = Kepler.Propagate(s.R, s.V, Mu, wait); V3 v2 = after(r, v); s.T += wait; s.R = r; s.V = v2; double dv = (v2 - v).Len;
        s.P.Burns.Add(new Burn { Kind = k, T = s.T, R = r, VBefore = v, VAfter = v2, Dv = v2 - v, Other = other, Normal = normal, What = what }); s.P.Dv += dv; s.P.Low = Math.Min(s.P.Low, Kepler.Shape(r, v2, Mu).peri);
    }
    /// <summary>The most one burn turns the plane (rad): a longer one slows the body down on its way round, it falls meanwhile, and a ship that took two
    /// minutes over 60 degrees came out of it falling into the planet. A bigger turn is made in equal steps, one at each crossing (a few percent
    /// dearer).</summary>
    public const double TurnStep = 20 * Math.PI / 180;
    /// <summary>Turns s's plane to normal g where the planes cross: first at the crossing on side (0: the next one, 1: the one after).</summary>
    static void Turn(State s, V3 g, int side, double lead)
    {
        V3 n0 = M.Nrm(M.Cross(s.R, s.V)); double all = Math.Acos(Math.Clamp(M.Dot(n0, g), -1, 1)); int steps = (int)Math.Ceiling(all / TurnStep - 1e-9); if (steps <= 1) { TurnOnce(s, g, side, lead); return; }
        V3 ax = M.Cross(n0, g); ax = ax.Len > 1e-9 ? M.Nrm(ax) : M.Nrm(M.Cross(n0, s.R)); for (int i = 1; i <= steps && !double.IsInfinity(s.P.Dv); i++) TurnOnce(s, i == steps ? g : M.Rot(n0, ax, all * i / steps), i == 1 ? side : 0, i == 1 ? lead : 1);
    }
    static void TurnOnce(State s, V3 g, int side, double lead)
    {
        V3 n = M.Nrm(M.Cross(s.R, s.V)); if (Math.Acos(Math.Clamp(M.Dot(n, g), -1, 1)) < PlaneOk) return; V3 line = M.Cross(n, g); if (line.Len < 1e-9) line = M.Cross(n, s.R); line = M.Nrm(line);
        double t0 = TimeTo(s.R, s.V, line, lead), t1 = TimeTo(s.R, s.V, -line, lead), t = side == 0 == t0 <= t1 ? t0 : t1; if (double.IsInfinity(t)) { s.P.Dv = double.PositiveInfinity; return; }
        Do(s, t, (r, v) => InPlane(r, v, g), Kind.Plane, 0, g, $"TURN THE PLANE {Math.Acos(Math.Clamp(M.Dot(n, g), -1, 1)) * 180 / Math.PI:0.0} DEG");
    }
    /// <summary>v turned about the way up at r into the plane with normal g (its climb and its speed along the orbit stay).</summary>
    public static V3 InPlane(V3 r, V3 v, V3 g) { V3 u = M.Nrm(r); double vr = M.Dot(v, u); return u * vr + M.Nrm(M.Cross(g, u)) * (v - u * vr).Len; }
    /// <summary>The velocity an orbit (through r0 with v0) has over the place p is over.</summary>
    public static V3 VelocityOver(V3 r0, V3 v0, V3 p)
    {
        V3 hv = M.Cross(r0, v0), n = M.Nrm(hv), u = M.Nrm(p - n * M.Dot(p, n)), ev = M.Cross(v0, hv) / Mu - r0 / r0.Len; return M.Cross(n, ev + u) * (Mu / hv.Len);
    }
    /// <summary>The velocity at r for an orbit level there whose other side is at radius other (going the way v does).</summary>
    public static V3 Level(V3 r, V3 v, double other) => Along(r, v) * Speed(r.Len, other);
    /// <summary>The velocity at r that takes the other side of the orbit to radius other with the climb the body has now kept (a burn is never quite at the
    /// apsis: cancelling its climb too, it chased the way it turns for minutes). Where the orbit is to be round here, level.</summary>
    public static V3 Reach(V3 r, V3 v, double other)
    {
        double rl = r.Len; V3 u = r / rl; double vr = M.Dot(v, u), k = 1 - rl * rl / (other * other), q = 2 * Mu * (1 / rl - 1 / other) - vr * vr; if (Math.Abs(other / rl - 1) < .012 || q / k <= 0) return Level(r, v, other);
        return u * vr + Along(r, v) * Math.Sqrt(q / k);
    }
    /// <summary>The other side of the orbit set from the apsis the body passes next on side (0: the lowest point, 1: the highest), then that side.</summary>
    static void Heights(State s, double peri, double apo, int at, int first, double lead, double near)
    {
        for (int step = 0; step < 3; step++)
        {
            var (_, e, p, a, _) = Kepler.Shape(s.R, s.V, Mu); if (Is(p, peri, near) && Is(a, apo, near)) return; double wait, here;
            V3 hv = M.Cross(s.R, s.V), ev = M.Cross(s.V, hv) / Mu - s.R / s.R.Len;
            if (e < 1e-3) { wait = step == 0 ? lead : 0; here = s.R.Len; if (step > 0) { wait = Kepler.Shape(s.R, s.V, Mu).period / 2; } }
            else if (step == 0) { if (e >= 1) { s.P.Dv = double.PositiveInfinity; return; } wait = TimeTo(s.R, s.V, at == 0 ? ev : -ev, lead); here = at == 0 ? p : a; }
            else { V3 d = -s.R; wait = TimeTo(s.R, s.V, d, 1); here = Kepler.Propagate(s.R, s.V, Mu, wait).r.Len; }
            // which radius the other side gets: the first time the one tried first, then the one this side is not
            double want = step == 0 ? (first == 0 ? peri : apo) : Math.Abs(here - peri) <= Math.Abs(here - apo) ? apo : peri;
            double now = Math.Abs(here - p) < Math.Abs(here - a) ? a : p; if (step == 0 && Is(now, want, near)) { s.T += wait; (s.R, s.V) = Kepler.Propagate(s.R, s.V, Mu, wait); continue; }
            string what = want > now ? $"RAISE THE OTHER SIDE TO {(want - R) / 1000:0} KM" : $"LOWER THE OTHER SIDE TO {(want - R) / 1000:0} KM"; double w2 = want; Do(s, wait, (r, v) => Level(r, v, w2), Kind.Height, w2, default, what);
        }
    }

    /// <summary>The cheapest burns from (r, v) to the orbit wanted, the first no sooner than lead seconds from now; null when none keeps over the
    /// air (a path that falls back into it before its first burn, or no orbit at all).</summary>
    public static Plan Make(V3 r, V3 v, Goal g, double lead)
    {
        V3 n = M.Nrm(M.Cross(r, v)), to = g.NormalFrom(n); double peri = R + g.Peri, apo = R + g.Apo; Plan best = null; double cost = double.MaxValue; bool turn = Math.Acos(Math.Clamp(M.Dot(n, to), -1, 1)) >= g.PlaneNear;
        var (_, e0, p0, _, _) = Kepler.Shape(r, v, Mu); if (e0 >= 1) return null; bool falling = p0 < R + Floor - 1000; double fall = falling ? TimeToAir(r, v) : double.PositiveInfinity;
        for (int order = 0; order < (turn ? 3 : 1); order++)
            for (int side = 0; side < (turn ? 2 : 1); side++)
                for (int at = 0; at < 2; at++)
                    for (int first = 0; first < 2; first++)
                    {
                        var s = new State { R = r, V = v }; if (turn && order == 0) Turn(s, to, side, lead); Heights(s, peri, apo, at, first, s.P.Burns.Count == 0 ? lead : 1, g.Near);
                        if (turn && order == 1) Turn(s, to, side, s.P.Burns.Count == 0 ? lead : 1);
                        if (turn && order == 2)
                        {   // the plane between the two height burns, while the orbit is at its widest
                            if (s.P.Burns.Count < 2) continue; var b0 = s.P.Burns[0]; s = new State { R = r, V = v }; Do(s, b0.T, (q, w) => Level(q, w, b0.Other), Kind.Height, b0.Other, default, b0.What); Turn(s, to, side, 1); Heights(s, peri, apo, Kepler.Shape(s.R, s.V, Mu) is var sh && Math.Abs(sh.apo - b0.Other) < Math.Abs(sh.peri - b0.Other) ? 1 : 0, Math.Abs(b0.Other - peri) < Math.Abs(b0.Other - apo) ? 1 : 0, 1, g.Near);
                        }
                        if (double.IsNaN(s.P.Dv) || double.IsInfinity(s.P.Dv) || s.P.Burns.Count > 0 && (s.P.Low < R + Floor - 1000 || s.P.Burns[0].T > fall)) continue;
                        var (_, _, pe, ae, _) = Kepler.Shape(s.R, s.V, Mu); V3 ne = M.Nrm(M.Cross(s.R, s.V)); if (!Is(pe, peri, g.Near * 2.5) || !Is(ae, apo, g.Near * 2.5) || Math.Acos(Math.Clamp(M.Dot(ne, to), -1, 1)) > g.PlaneNear * 2) continue;
                        double c = s.P.Dv + s.T * 1e-3; if (c >= cost) continue; cost = c; best = s.P; best.Time = s.T; best.REnd = s.R; best.VEnd = s.V;
                    }
        return best;
    }
    /// <summary>Seconds until a path comes down into the air (now in it: 0).</summary>
    public static double TimeToAir(V3 r, V3 v)
    {
        double top = R + LaunchAutopilot.AirTop; if (r.Len < top) return M.Dot(r, v) > 0 ? 1e9 : 0; var (_, _, _, _, per) = Kepler.Shape(r, v, Mu); bool up = M.Dot(r, v) > 0;
        for (double t = 0; t < per; t += per / 400) { var (q, w) = Kepler.Propagate(r, v, Mu, t); if (q.Len < top && M.Dot(q, w) < 0) return t; } return up ? per : 0;
    }
    /// <summary>The plane nearest to an orbit's (normal n) that passes over a place.</summary>
    public static V3 Over(V3 n, V3 place) { V3 p = M.Nrm(place), g = n - p * M.Dot(n, p); return g.Len > 1e-9 ? M.Nrm(g) : M.Nrm(M.Cross(p, Pole)); }
}
