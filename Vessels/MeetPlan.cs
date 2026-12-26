namespace CubePlanet;

/// <summary>
/// The way to a vessel in another orbit (VESSELS.md section 38), only mathematics: <see cref="Between"/> is the path from one place to another
/// in a given time (Lambert's problem), <see cref="Find"/> the cheapest moment to leave and time to fly so that it arrives behind the target and
/// with the least to brake, <see cref="Solve"/> the whole way: first a waiting orbit in the target's plane when the one now is no good for it.
/// DockAutopilot flies it.
/// </summary>
public static class MeetPlan
{
    /// <summary>How far behind the target it arrives (m, along its orbit); what a second of waiting or flying counts (m/s); the plane's tilt it still flies
    /// across as it is (rad: the rest is taken out near the target).</summary>
    public const double Behind = 3000, PerSecond = .0015, PlaneNear = .0025;
    static double Mu => VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu;

    /// <summary>A meeting: when it leaves (s from now), how long it flies, the burn there and the one that takes the target's speed on arrival.</summary>
    public sealed class Meet { public double T, Fly, Dv1, Dv2; public V3 R, VBefore, VAfter, At, VArrive, VThere; public double Dv => Dv1 + Dv2; public double Time => T + Fly; public double Cost => Dv + Time * PerSecond; }
    /// <summary>The whole way: the waiting orbit and the burns to it (null: from the orbit it is in), then the meeting.</summary>
    public sealed class Way { public OrbitPlan.Goal Wait; public OrbitPlan.Plan Orbit; public Meet Meet; public double Dv => (Orbit?.Dv ?? 0) + Meet.Dv; public double Time => (Orbit?.Time ?? 0) + Meet.Time; }

    /// <summary>The velocities at both ends of the path from r1 to r2 in t seconds, less than once round, going round the way n points (null: none).</summary>
    public static (V3 v1, V3 v2)? Between(V3 r1, V3 r2, double t, V3 n, int steps = 46)
    {
        double a1 = r1.Len, a2 = r2.Len, c = M.Dot(r1, r2) / (a1 * a2), s = M.Dot(M.Cross(r1, r2), n) / (a1 * a2); if (t <= 0 || 1 - c < 1e-12) return null;
        double A = s * Math.Sqrt(a1 * a2 / (1 - c)); if (Math.Abs(A) < 1e-7 * Math.Sqrt(a1 * a2)) return null; double want = t * Math.Sqrt(Mu), lo = -60, hi = 4 * Math.PI * Math.PI, y = 0;
        // (the time grows with z all the way from a straight dash to once round)
        for (int i = 0; i < steps; i++)
        {
            double z = (lo + hi) / 2, C = Kepler.StC(z), S = Kepler.StS(z); y = a1 + a2 + A * (z * S - 1) / Math.Sqrt(C); if (y <= 0) { lo = z; continue; }
            double x = Math.Sqrt(y / C), tz = x * x * x * S + A * Math.Sqrt(y); if (tz < want) lo = z; else hi = z;
        }
        if (y <= 0 || hi - lo > 1 || hi > 39.4 && 4 * Math.PI * Math.PI - hi < 1e-6 || lo <= -59.9) return null;
        double f = 1 - y / a1, g = A * Math.Sqrt(y / Mu), gd = 1 - y / a2; if (Math.Abs(g) < 1e-9) return null; return ((r2 - r1 * f) / g, (r2 * gd - r1) / g);
    }
    /// <summary>Where the target was a moment ago, Behind m back along its orbit, t seconds from now.</summary>
    public static (V3 r, V3 v) AimAt(V3 rt, V3 vt, double t) => Kepler.Propagate(rt, vt, Mu, t - Behind / vt.Len);
    /// <summary>A place put into the plane with normal n, as far from the middle: a target a little off the plane flown in is met beside (a path
    /// half way round to the place itself would have to tilt wildly).</summary>
    public static V3 Into(V3 p, V3 n) => M.Nrm(p - n * M.Dot(p, n)) * p.Len;

    /// <summary>The meeting leaving at t1 and flying for fly seconds (null: no such path, or one through the air).</summary>
    static Meet At(V3 r, V3 v, V3 rt, V3 vt, V3 n, double t1, double fly, double below, int steps)
    {
        var (r1, v1) = Kepler.Propagate(r, v, Mu, t1); var (r2, v2) = AimAt(rt, vt, t1 + fly); if (Between(r1, Into(r2, n), fly, n, steps) is not { } p) return null;
        var m = new Meet { T = t1, Fly = fly, R = r1, VBefore = v1, VAfter = p.v1, At = r2, VArrive = p.v2, VThere = v2, Dv1 = (p.v1 - v1).Len, Dv2 = (v2 - p.v2).Len }; if (m.Cost >= below || double.IsNaN(m.Cost)) return null;
        double low = R + OrbitPlan.Floor - 1000; var (_, e, peri, _, _) = Kepler.Shape(r1, p.v1, Mu); if (peri < low || e >= 1) for (int i = 1; i < 24; i++) if (Kepler.Propagate(r1, p.v1, Mu, fly * i / 24).r.Len < low) return null;
        return m;
    }
    /// <summary>The cheapest meeting from the orbit (r, v) with a target (rt, vt) nearly in its plane, leaving no sooner than lead s from now.</summary>
    public static Meet Find(V3 r, V3 v, V3 rt, V3 vt, double lead, double below = double.MaxValue)
    {
        var (_, e1, _, _, p1) = Kepler.Shape(r, v, Mu); var (_, e2, _, _, p2) = Kepler.Shape(rt, vt, Mu); if (e1 >= 1 || e2 >= 1) return null; V3 n = M.Nrm(M.Cross(r, v));
        double beat = 1 / Math.Max(1e-9, Math.Abs(1 / p1 - 1 / p2)), span = Math.Min(Math.Max(2 * Math.Max(p1, p2), beat * 1.1), 90000), step = Math.Max(Math.Min(p1, p2) / 18, span / 900), half = Math.Pow((Math.Pow(p1, 2 / 3.0) + Math.Pow(p2, 2 / 3.0)) / 2, 1.5) / 2; Meet best = null;
        double[] part = { .35, .5, .65, .8, .9, .97, 1.04, 1.12, 1.25, 1.45, 1.7 };
        for (double t = lead; t < lead + span; t += step)
        {
            if (t * PerSecond >= (best?.Cost ?? below)) break; // (the waiting alone costs more by now)
            foreach (double k in part) if (At(r, v, rt, vt, n, t, half * k, best?.Cost ?? below, 26) is { } m) best = m;
        }
        if (best == null) return null;
        for (double dt = step / 2, df = half * .06; dt > .5; dt /= 1.6, df /= 1.6)
            for (int again = 0; again < 6; again++)
            {
                var was = best; foreach (var (a, b) in new[] { (dt, 0.0), (-dt, 0), (0, df), (0, -df), (dt, -df), (-dt, df), (dt, df), (-dt, -df) }) if (best.T + a >= lead && best.Fly + b > 60 && At(r, v, rt, vt, n, best.T + a, best.Fly + b, best.Cost, 46) is { } m) best = m;
                if (was == best) break;
            }
        return best;
    }

    /// <summary>The whole way from (r, v), the cheapest of: from the orbit now, from it turned into the target's plane, from a round one a little or a lot
    /// under or over the target's (the nearer, the cheaper and the longer the wait). burn: how long before the first burn it must know. direct: only from
    /// the orbit now; null when there is no way.</summary>
    public static Way Solve(V3 r, V3 v, V3 rt, V3 vt, double lead, bool direct = false)
    {
        V3 n = M.Nrm(M.Cross(r, v)), nt = M.Nrm(M.Cross(rt, vt)); double tilt = Math.Acos(Math.Clamp(M.Dot(n, nt), -1, 1)); Way best = null; double cost = double.MaxValue; var now = OrbitPlan.Of(r, v); var tg = OrbitPlan.Of(rt, vt);
        // (a tilt the orbit autopilot would not burn for is near enough, however slowly one goes round there: round a small moon 0.9 m/s is more than PlaneNear, and it was sent to the same orbit over and over)
        if (tilt < Math.Max(PlaneNear, OrbitAutopilot.Least * 1.2 / v.Len) && now.PeriAlt > OrbitPlan.Floor - 1500 && Find(r, v, rt, vt, lead) is { } m0) { best = new Way { Meet = m0 }; cost = m0.Cost; }
        if (direct) return best;
        var tried = new List<(double p, double a)>(); if (now.Ecc < 1 && now.PeriAlt >= OrbitPlan.Floor) tried.Add((now.PeriAlt, now.ApoAlt)); double mid = (tg.PeriAlt + tg.ApoAlt) / 2;
        foreach (double d in new[] { -12e3, 12e3, -25e3, 25e3, -50e3, 50e3, -100e3, 120e3, -250e3, 300e3, -700e3, 800e3 }) tried.Add((mid + d, mid + d));
        if (tg.Ecc > .01) { tried.Add((tg.PeriAlt, tg.PeriAlt)); tried.Add((tg.ApoAlt, tg.ApoAlt)); tried.Add((tg.PeriAlt, tg.ApoAlt)); }
        foreach (var (p, a) in tried)
        {
            if (p < OrbitPlan.Floor + 2000 && p != now.PeriAlt) continue; var g = new OrbitPlan.Goal { Peri = p, Apo = a, Normal = nt, PlaneNear = PlaneNear * .4 }; /* (well within what a meeting needs: an orbit a hair too tilted for that and good enough for the orbit autopilot was asked for again and again, and nothing burnt) */ var o = OrbitPlan.Make(r, v, g, lead); if (o == null) continue;
            double c = o.Dv + o.Time * PerSecond; if (c >= cost) continue; if (o.Burns.Count == 0) { if (best?.Wait == null && best != null) continue; o.REnd = r; o.VEnd = v; }
            var (r1, v1) = (rt, vt); (r1, v1) = Kepler.Propagate(rt, vt, Mu, o.Time); if (Find(o.REnd, o.VEnd, r1, v1, lead + 60, cost - c) is not { } m) continue;
            best = new Way { Wait = g, Orbit = o, Meet = m }; cost = c + m.Cost;
        }
        return best;
    }
}
