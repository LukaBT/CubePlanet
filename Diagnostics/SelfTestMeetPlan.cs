namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The way to a vessel in another orbit: the path between two places in a given time is the orbit they came from; a meeting from a low
    /// circle to a higher one costs about what the cheapest change of height does; whole ways between random orbits end beside the target, at its speed.</summary>
    static void MeetPlanTest()
    {
        double was = R; R = 300000; try { MeetPlans(); } finally { R = was; } // (on a big planet: three kilometres behind a target means nothing on this one's 1.2)
    }
    static void MeetPlans()
    {
        double mu = PlanetBody.Mu, floor = R + OrbitPlan.Floor; var rnd = new Random(8);
        (V3 r, V3 v) St(double peri, double apo, double inc, double node, double arg, double an)
        {
            V3 n = OrbitPlan.NormalOf(inc, node), p = M.Rot(OrbitPlan.Dir(0, node), n, arg), q = M.Cross(n, p); double e = (apo - peri) / (apo + peri), sl = (peri + apo) / 2 * (1 - e * e), k = Math.Sqrt(mu / sl);
            return ((p * Math.Cos(an) + q * Math.Sin(an)) * (sl / (1 + e * Math.Cos(an))), (p * -Math.Sin(an) + q * (e + Math.Cos(an))) * k);
        }
        double worst = 0; int none = 0;
        for (int i = 0; i < 500; i++)
        {
            double p = floor * (1 + rnd.NextDouble()), a = p * (1.001 + rnd.NextDouble()); var (r, v) = St(p, a, .1 + rnd.NextDouble() * 2.9, rnd.NextDouble() * 6, rnd.NextDouble() * 6, rnd.NextDouble() * 6); double per = Kepler.Shape(r, v, mu).period, t = per * (.04 + rnd.NextDouble() * .92);
            var (r2, v2) = Kepler.Propagate(r, v, mu, t); if (Math.Abs(M.Dot(M.Nrm(r), M.Nrm(r2))) > .9999) continue; if (MeetPlan.Between(r, r2, t, M.Nrm(M.Cross(r, v))) is not { } b) { none++; continue; }
            worst = Math.Max(worst, Math.Max((b.v1 - v).Len, (b.v2 - v2).Len));
        }
        Check(none == 0 && worst < .01, $"500 paths between two places of an orbit found again from the time between them: {none} not found, at most {worst:0.0e0} m/s off");
        {
            double r1 = floor + 2000, r2 = r1 + R * .1; var (r, v) = St(r1, r1 + .01, .8, 1, 0, 0); var (rt, vt) = St(r2, r2 + .01, .8, 1, 0, 2); var m = MeetPlan.Find(r, v, rt, vt, 30);
            double hoh = Math.Sqrt(mu / r1) * (Math.Sqrt(2 * r2 / (r1 + r2)) - 1) + Math.Sqrt(mu / r2) * (1 - Math.Sqrt(2 * r1 / (r1 + r2))); Check(m != null && m.Dv < hoh * 1.12 && m.Dv > hoh * .97, $"a target {(r2 - r1) / 1000:0} km higher met for {m?.Dv:0.0} m/s in {m?.Time:0} s (the cheapest change of height: {hoh:0.0})");
        }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); int no = 0, off = 0, N = 40, waits = 0; double far = 0, slow = 0, dv = 0, longest = 0, ms = 0; string first = null;
        for (int i = 0; i < N; i++)
        {
            double pt = floor + 5000 + rnd.NextDouble() * R * .4, at = i % 3 == 0 ? pt * (1 + rnd.NextDouble() * .4) : pt + 1, pm = floor + 3000 + rnd.NextDouble() * R * .4, am = i % 4 == 0 ? pm * 1.2 : pm + 1, inc = .3 + rnd.NextDouble() * 2, nd = rnd.NextDouble() * 6;
            var (r, v) = St(pm, am, inc, nd, rnd.NextDouble() * 6, rnd.NextDouble() * 6); var (rt, vt) = St(pt, at, i % 2 == 0 ? inc : inc + rnd.NextDouble() * .5, i % 2 == 0 ? nd : nd + rnd.NextDouble() * .3, rnd.NextDouble() * 6, rnd.NextDouble() * 6);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); var w = MeetPlan.Solve(r, v, rt, vt, 60); ms = Math.Max(ms, System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds); if (w == null) { no++; first ??= $"none from {(pm - R) / 1000:0} x {(am - R) / 1000:0} to {(pt - R) / 1000:0} x {(at - R) / 1000:0} km"; continue; }
            if (w.Wait != null) waits++; dv += w.Dv; longest = Math.Max(longest, w.Time);
            // flown as planned, from the start
            V3 q = r, u = v; double t = 0; if (w.Orbit != null) { foreach (var b in w.Orbit.Burns) { (q, u) = Kepler.Propagate(q, u, mu, b.T - t); t = b.T; u += b.Dv; } (q, u) = Kepler.Propagate(q, u, mu, w.Orbit.Time - t); t = w.Orbit.Time; }
            (q, u) = Kepler.Propagate(q, u, mu, w.Meet.T); u = w.Meet.VAfter; (q, u) = Kepler.Propagate(q, u, mu, w.Meet.Fly); t += w.Meet.Time; u += w.Meet.VThere - w.Meet.VArrive; var (re, ve) = Kepler.Propagate(rt, vt, mu, t);
            double d = (q - re).Len, sp = (u - ve).Len; far = Math.Max(far, d); slow = Math.Max(slow, sp); if (d > MeetPlan.Behind * 1.6 || d < MeetPlan.Behind * .6 || sp > 20) { off++; first ??= $"{d:0} m away at {sp:0.0} m/s from {(pm - R) / 1000:0} x {(am - R) / 1000:0} to {(pt - R) / 1000:0} x {(at - R) / 1000:0} km"; }
        }
        Check(no == 0 && off == 0, $"{N} ways between random orbits ({waits} by a waiting orbit first, {dv / Math.Max(1, N - no):0} m/s on average, the longest {longest / 3600:0.0} h): {no} without one, {off} ending elsewhere, at most {far:0} m from the target; {ms:0} ms at most to find{(first != null ? "; first: " + first : "")}");
    }
}
