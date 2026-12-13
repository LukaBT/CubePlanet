namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Orbits by their numbers and back; plans between random orbits: they end in the orbit asked, never dip into the air, and cost no
    /// more than the plain way; the known costs (a Hohmann change, a turned plane).</summary>
    static void OrbitPlanTest()
    {
        double mu = VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu, R0 = R, floor = R + OrbitPlan.Floor, unit = Math.Max(1, R / 3000);
        (V3 r, V3 v) St(double peri, double apo, double inc, double node, double arg, double an)
        {
            V3 n = OrbitPlan.NormalOf(inc, node), nd = OrbitPlan.Dir(0, node), p = M.Rot(nd, n, arg), q = M.Cross(n, p); double a = (peri + apo) / 2, e = (apo - peri) / (apo + peri), sl = a * (1 - e * e), rr = sl / (1 + e * Math.Cos(an)), k = Math.Sqrt(mu / sl);
            return ((p * Math.Cos(an) + q * Math.Sin(an)) * rr, (p * -Math.Sin(an) + q * (e + Math.Cos(an))) * k);
        }
        static double D(double a, double b) { double d = Math.Abs(a - b) % (2 * Math.PI); return Math.Min(d, 2 * Math.PI - d); }
        var rnd = new Random(5); int bad = 0, n0 = 400; double worst = 0;
        for (int i = 0; i < n0; i++)
        {
            double p = floor * (1 + rnd.NextDouble() * .3), a = p * (1.01 + rnd.NextDouble()), inc = .05 + rnd.NextDouble() * 3, nd = rnd.NextDouble() * 6.2 - 3.1, ar = rnd.NextDouble() * 6.28, an = rnd.NextDouble() * 6.28; var (r, v) = St(p, a, inc, nd, ar, an); var el = OrbitPlan.Of(r, v);
            double err = Math.Max(Math.Max(Math.Abs(el.Peri / p - 1), Math.Abs(el.Apo / a - 1)), Math.Max(Math.Max(D(el.Inc, inc), D(el.Node, nd)), Math.Max(D(el.ArgPeri, ar), D(el.Anomaly, an)))); worst = Math.Max(worst, err); if (err > 1e-6) bad++;
        }
        Check(bad == 0, $"{n0} random orbits made from their numbers and read back: the worst {worst:0.0e0} off");
        {   // what a turning burn steers by: the orbit's velocity over another place of it, the climb of there
            double off = 0; for (int i = 0; i < 200; i++) { double p = floor * (1 + rnd.NextDouble() * .3), ar = rnd.NextDouble() * 6; var (r, v) = St(p, p * 1.4, 1, 2, ar, rnd.NextDouble() * 6); var (r2, v2) = St(p, p * 1.4, 1, 2, ar, rnd.NextDouble() * 6); off = Math.Max(off, (OrbitPlan.VelocityOver(r, v, r2 * 1.02) - v2).Len); }
            Check(off < .001, $"the velocity an orbit has over 200 other places of it: at most {off:0.0e0} m/s off");
        }
        // plans between random orbits
        int none = 0, wrong = 0, low = 0, dear = 0, burns = 0; double ok = OrbitPlan.HeightOk; string first = null; int N = 400;
        for (int i = 0; i < N; i++)
        {
            double p = floor + 1000 + rnd.NextDouble() * R * .2, a = i % 5 == 0 ? p + 1 : p + rnd.NextDouble() * R * .3, p2 = OrbitPlan.Floor + 1000 + rnd.NextDouble() * R * .2, a2 = i % 4 == 0 ? p2 : p2 + rnd.NextDouble() * R * .3, inc = .3 + rnd.NextDouble() * 1.2, inc2 = .3 + rnd.NextDouble() * 1.2;
            var (r, v) = St(p, a, inc, rnd.NextDouble() * 6 - 3, rnd.NextDouble() * 6, rnd.NextDouble() * 6); var g = new OrbitPlan.Goal { Peri = p2, Apo = a2, Inc = i % 3 == 0 ? null : inc2 }; var pl = OrbitPlan.Make(r, v, g, 60);
            if (pl == null) { none++; first ??= $"none from {p - R0:0} x {a - R0:0} to {p2:0} x {a2:0}"; continue; }
            burns += pl.Burns.Count; var el = pl.Burns.Count > 0 ? OrbitPlan.Of(pl.REnd, pl.VEnd) : OrbitPlan.Of(r, v); V3 want = g.NormalFrom(M.Nrm(M.Cross(r, v)));
            if (Math.Abs(el.PeriAlt - p2) > ok * 3 || Math.Abs(el.ApoAlt - a2) > ok * 3 || Math.Acos(Math.Clamp(M.Dot(el.Normal, want), -1, 1)) > .003) { wrong++; first ??= $"{p - R0:0} x {a - R0:0} to {p2:0} x {a2:0}: got {el.PeriAlt:0} x {el.ApoAlt:0}, inc {el.Inc:0.000} of {inc2:0.000}"; }
            if (pl.Burns.Count > 0 && pl.Low < R + OrbitPlan.Floor - 1500) low++;
            // flown as planned, burn by burn, from the start
            V3 rr = r, vv = v; double t = 0; foreach (var b in pl.Burns) { (rr, vv) = Kepler.Propagate(rr, vv, mu, b.T - t); t = b.T; if ((rr - b.R).Len > 5 || (vv - b.VBefore).Len > .05) { wrong++; first ??= $"a burn not where it said ({(rr - b.R).Len:0.0} m, {(vv - b.VBefore).Len:0.000} m/s)"; break; } vv += b.Dv; }
            double vmax = Math.Sqrt(mu / R0) * 2; if (pl.Dv > vmax) dear++;
        }
        Check(none == 0 && wrong == 0 && low == 0 && dear == 0, $"{N} changes between random orbits planned ({burns} burns): {none} without a plan, {wrong} ending elsewhere, {low} through the air{(first != null ? "; first: " + first : "")}");
        // the known ones: a circle to a higher circle (Hohmann), a circle's plane turned by 10 degrees
        {
            double r1 = floor + 2000, r2 = r1 * 1.3; var (r, v) = St(r1, r1 + .01, .6, .3, 0, 1); var h = OrbitPlan.Make(r, v, new OrbitPlan.Goal { Peri = r2 - R0, Apo = r2 - R0 }, 30);
            double hoh = Math.Sqrt(mu / r1) * (Math.Sqrt(2 * r2 / (r1 + r2)) - 1) + Math.Sqrt(mu / r2) * (1 - Math.Sqrt(2 * r1 / (r1 + r2))), v1 = Math.Sqrt(mu / r1), tn = 10 * Math.PI / 180;
            var t = OrbitPlan.Make(r, v, new OrbitPlan.Goal { Peri = r1 - R0, Apo = r1 - R0, Inc = .6 + tn }, 30); double turn = 2 * v1 * Math.Sin(tn / 2);
            Check(h != null && h.Burns.Count == 2 && Math.Abs(h.Dv / hoh - 1) < .01 && t != null && t.Burns.Count == 1 && Math.Abs(t.Dv / turn - 1) < .01 && Math.Abs(OrbitPlan.Lat(t.Burns[0].R)) < .01,
                  $"a circle raised to 1.3 x its radius: {h?.Dv:0.00} m/s in {h?.Burns.Count} burns (Hohmann {hoh:0.00}); its plane turned 10 degrees: {t?.Dv:0.00} m/s in one over the equator ({turn:0.00})");
            V3 place = OrbitPlan.Dir(.5, -2), over = OrbitPlan.Over(M.Nrm(M.Cross(r, v)), place); Check(Math.Abs(M.Dot(over, place)) < 1e-12 && Math.Abs(over.Len - 1) < 1e-12, "the nearest plane over a place passes over it");
        }
        _ = unit;
    }
}
