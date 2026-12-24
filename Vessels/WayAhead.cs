namespace CubePlanet;

/// <summary>
/// The way a ship goes from some moment on if nothing pushes it (VESSELS.md section 77): its points, for drawing and for the mouse, and what it comes near: moons (round a star: planets) and how it
/// passes them, and a target ship.
/// </summary>
public static class WayAhead
{
    /// <summary>A place of it: how many seconds from now, where (m, the axes it was asked in).</summary>
    public readonly record struct Spot(double T, V3 P);
    /// <summary>One it comes near: when, how far from its middle then, where both are; whether it comes into its pull, and then when and how high over its ground it passes (less than 0: it hits it).</summary>
    public sealed class Pass { public string Name; public double In, Far, Speed, Reach, EnterIn, Over; public bool Enters, Ship; public V3 At, There; }

    static double Mu => VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu;
    /// <summary>The way from (r, v), had after s from now: once round, or till it leaves this body's pull.</summary>
    public static List<Spot> Points(V3 r, V3 v, double after, int n = 240)
    {
        var l = new List<Spot>(); double mu = Mu, reach = Travel.Reach(World.Planet) * 1.01; var s = Kepler.Shape(r, v, mu); if (mu <= 0) return l;
        if (s.e < 1 && s.apo < reach)
        {   // by equal steps of the angle seen from the ellipse's middle: as smooth at its ends as between them
            V3 h = M.Cross(r, v), nn = M.Nrm(h), ev = M.Cross(v, h) / mu - r / r.Len, p = s.e > 1e-7 ? M.Nrm(ev) : M.Nrm(r), q = M.Cross(nn, p); double e = s.e, b = s.a * Math.Sqrt(1 - e * e), E0 = Math.Atan2(M.Dot(r, q) / b, M.Dot(r, p) / s.a + e), m0 = E0 - e * Math.Sin(E0);
            for (int i = 0; i <= n; i++) { double E = E0 + 2 * Math.PI * i / n; l.Add(new(after + (E - e * Math.Sin(E) - m0) / (2 * Math.PI) * s.period, p * (s.a * (Math.Cos(E) - e)) + q * (b * Math.Sin(E)))); } return l;
        }
        double t = 0; for (int i = 0; i < 4 * n; i++) { var (p, w) = Kepler.Propagate(r, v, mu, t); l.Add(new(after + t, p)); if (p.Len > reach || p.Len < World.R * .98 && M.Dot(p, w) < 0) break; t += p.Len / Math.Max(1, w.Len) * .04; } return l;
    }
    /// <summary>The nearest of a way to something that moves: when (the best of its few nearest spots, looked at closely).</summary>
    static (double t, double d) Nearest(List<Spot> way, Func<double, V3> mine, Func<double, V3> other, bool later = false)
    {
        var d = way.Select(q => (q.P - other(q.T)).Len).ToArray(); var low = Enumerable.Range(0, d.Length).Where(i => !(later && i == 0) && (i == 0 || d[i] <= d[i - 1]) && (i == d.Length - 1 || d[i] <= d[i + 1])).OrderBy(i => d[i]).Take(3); (double t, double d) best = (0, double.MaxValue);
        if (later && !low.Any()) return (way[0].T, d[0]); // (away from it all the way)
        foreach (int i in low)
        {
            double a = way[Math.Max(0, i - 1)].T, b = way[Math.Min(d.Length - 1, i + 1)].T; const double G = .6180339887; double F(double t) => (mine(t) - other(t)).Len; double x = b - G * (b - a), y = a + G * (b - a), fx = F(x), fy = F(y); for (int k = 0; k < 40 && b - a > .05; k++) if (fx < fy) { b = y; y = x; fy = fx; x = b - G * (b - a); fx = F(x); } else { a = x; x = y; fx = fy; y = a + G * (b - a); fy = F(y); }
            double m = (a + b) / 2, f = F(m); if (f < best.d) best = (m, f); if (d[i] < best.d) best = (way[i].T, d[i]);
        }
        return best;
    }
    /// <summary>Out of this body's pull: when, and the orbit it then has round what this one goes round (a moon's planet; null: not worked out for a star). Null: it stays.</summary>
    public static (double t, string round, double low, double high)? Out(V3 r, V3 v, double after)
    {
        if (Kepler.Shape(r, v, Mu) is { e: < 1 } s && s.apo < Travel.Reach(World.Planet) || MoonPilot.Leaves(r, v, after) is not { } o) return null; if (!World.Planet.IsMoon) return (o.t, null, 0, 0);
        var pl = World.Planet.Round.Planet; var q = Kepler.Shape(o.r, o.v, MoonPilot.MuOf(pl)); return (o.t, pl.Name, q.peri - pl.GameRadius, q.e < 1 ? q.apo - pl.GameRadius : double.PositiveInfinity);
    }
    /// <summary>What the way from (r, v), had after s from now, comes near on its first round: bodies whose pull it reaches or nearly does, the nearest first; and the target.</summary>
    public static List<Pass> Passes(V3 r, V3 v, double after, Vessel target)
    {
        var res = new List<Pass>(); double mu = Mu; var way = Points(r, v, after, 180); if (way.Count < 3) return res; double lo = way.Min(q => q.P.Len), hi = way.Max(q => q.P.Len); (V3 r, V3 v) Mine(double t) => Kepler.Propagate(r, v, mu, t - after); var here = Orrery.Here();
        foreach (var m in Travel.Moons)
        {
            double reach = Travel.Reach(m.Def); V3 There(double t) => here.In(Orrery.Of(m, t).At); double far0 = There(after).Len, half = There(way[way.Count / 2].T).Len; if (Math.Min(far0, half) * .8 - 3 * reach > hi || Math.Max(far0, half) * 1.25 + 3 * reach < lo) continue;
            var (t, d) = Nearest(way, q => Mine(q).r, There); if (d > reach * 4) continue; var (p, w) = Mine(t); var f = Orrery.Of(m, t); var pass = new Pass { Name = m.Def.Name, In = t, Far = d, Reach = reach, At = p, There = here.In(f.At), Speed = (w - here.In(f.Vel)).Len }; res.Add(pass);
            if (d < reach && MoonPilot.Meets(m, r, v, after, t + 60) is { } meet) { pass.Enters = true; pass.EnterIn = meet.t; pass.Over = Kepler.Shape(meet.r, meet.v, MoonPilot.MuOf(m.Def)).peri - m.Def.GameRadius; pass.At = Mine(meet.t).r; pass.There = here.In(Orrery.Of(m, meet.t).At); }
        }
        res.Sort((a, b) => (a.Enters ? a.EnterIn : 1e18 + a.Far).CompareTo(b.Enters ? b.EnterIn : 1e18 + b.Far)); if (res.Count > 3) res.RemoveRange(3, res.Count - 3);
        if (target is { Asleep: false, Count: > 0 }) { var (tr, tv) = BurnPlan.Now(target); var (t, d) = Nearest(way, q => Mine(q).r, q => Kepler.Propagate(tr, tv, mu, q).r, true); var (p, w) = Mine(t); var (tp, tw) = Kepler.Propagate(tr, tv, mu, t); res.Insert(0, new Pass { Name = target.Name, Ship = true, In = t, Far = d, At = p, There = tp, Speed = (w - tw).Len }); }
        return res;
    }
}
