namespace CubePlanet;

/// <summary>
/// Orbits "on rails" (VESSELS.md section 6): the exact two-body motion under gravity mu / r^2, by universal variables (Stumpff functions),
/// so one formula covers circles, ellipses, the parabola and hyperbolas, and any time ahead in one step.
/// <para>A <see cref="Rail"/> keeps the state at its epoch and the time since then: every step the position and velocity are worked out
/// from the epoch (never from the last step), so a coasting body follows its orbit with no drift at all. Other forces (thrust, drag,
/// a suit push) are a velocity change: the orbit then starts again from where the body is, with the new velocity.</para>
/// </summary>
public static class Kepler
{
    /// <summary>The motion of one body on its orbit: the epoch state, the time since it, and the last state handed out (anything else
    /// moving the body, such as a contact, a docking or loading a world, shows up as a different state and starts a new epoch).</summary>
    public sealed class Rail
    {
        public V3 R0, V0, LastR, LastV; public double Age, Mu;
        /// <summary>The whole orbit turned at w for t s (the ground turning on under it: seen from there the orbit goes back).</summary>
        internal void Turn(V3 w, double t) { V3 a = w / w.Len; double an = w.Len * t; R0 = M.Rot(R0, a, an); V0 = M.Rot(V0, a, an); LastR = M.Rot(LastR, a, an); LastV = M.Rot(LastV, a, an); }
        public Rail(V3 r, V3 v, double mu) { R0 = LastR = r; V0 = LastV = v; Mu = mu; }
    }

    // Stumpff functions C(z) = (1 - cos sqrt z) / z and S(z) = (sqrt z - sin sqrt z) / sqrt z^3 (cosh / sinh for z < 0); series near 0
    internal static double StC(double z)
    {
        if (Math.Abs(z) < .1) return 1 / 2.0 - z / 24 + z * z / 720 - z * z * z / 40320 + z * z * z * z / 3628800;
        if (z > 0) { double s = Math.Sin(Math.Sqrt(z) / 2); return 2 * s * s / z; }
        double sh = Math.Sinh(Math.Sqrt(-z) / 2); return -2 * sh * sh / z;
    }
    internal static double StS(double z)
    {
        if (Math.Abs(z) < .1) return 1 / 6.0 - z / 120 + z * z / 5040 - z * z * z / 362880 + z * z * z * z / 39916800;
        if (z > 0) { double x = Math.Sqrt(z); return (x - Math.Sin(x)) / (z * x); }
        double y = Math.Sqrt(-z); return (Math.Sinh(y) - y) / (-z * y);
    }

    /// <summary>Gravity's pull alone for t seconds from (r0, v0): the position and velocity then.</summary>
    public static (V3 r, V3 v) Propagate(V3 r0, V3 v0, double mu, double t)
    {
        double r0l = r0.Len; if (t == 0 || r0l <= 0 || mu <= 0) return (r0 + v0 * t, v0);
        double sm = Math.Sqrt(mu), vr0 = M.Dot(r0, v0) / r0l, alpha = 2 / r0l - v0.Len2 / mu;
        if (alpha > 1e-15)
        {   // an ellipse comes back to the same place every period: only the part of t past whole turns matters
            double per = 2 * Math.PI / (sm * alpha * Math.Sqrt(alpha));
            if (Math.Abs(t) >= per) t -= Math.Floor(t / per) * per;
        }
        double chi = alpha > 1e-15 ? sm * alpha * t : Far(alpha, t, r0l, M.Dot(r0, v0), mu) ?? sm * t / r0l, a1 = r0l * vr0 / sm, a2 = 1 - alpha * r0l;
        double lo = t > 0 ? 0 : double.NegativeInfinity, hi = t < 0 ? 0 : double.PositiveInfinity; if (alpha < -1e-15) { double far = 300 / Math.Sqrt(-alpha); if (t > 0) hi = far; else lo = -far; } // (the time goes up with chi all the way: a step out of what is left is halved. Falling in from far out on a fast hyperbola it jumped past any number)
        for (int i = 0; i < 100; i++)
        {
            double z = alpha * chi * chi, c = StC(z), s = StS(z), x2 = chi * chi;
            double f = a1 * x2 * c + a2 * x2 * chi * s + r0l * chi - sm * t, df = a1 * chi * (1 - z * s) + a2 * x2 * c + r0l;
            if (f > 0) hi = Math.Min(hi, chi); else lo = Math.Max(lo, chi); double d = f / df, was = chi; chi -= d; if (!(chi > lo && chi < hi) && d != 0 && !double.IsInfinity(hi) && !double.IsInfinity(lo)) { chi = (lo + hi) / 2; d = was - chi; }
            if (Math.Abs(d) <= 1e-15 * Math.Max(1, Math.Abs(chi))) break;
        }
        {
            double z = alpha * chi * chi, c = StC(z), s = StS(z), x2 = chi * chi;
            double ff = 1 - x2 / r0l * c, gg = t - x2 * chi / sm * s;
            V3 r = r0 * ff + v0 * gg; double rl = r.Len;
            double fd = sm / (rl * r0l) * (alpha * x2 * chi * s - chi), gd = 1 - x2 / rl * c;
            return (r, r0 * fd + v0 * gd);
        }
    }

    /// <summary>Where to begin looking on a path that leaves, long after (Vallado): the plain guess ran past what a number holds.</summary>
    static double? Far(double alpha, double t, double r0, double rv, double mu) { if (alpha > -1e-15 || t <= 0) return null; double a = 1 / alpha, g = -2 * mu * alpha * t / (rv + Math.Sqrt(-mu * a) * (1 - r0 * alpha)); return g > 2 ? Math.Sqrt(-a) * Math.Log(g) : null; }

    /// <summary>
    /// One step of h seconds on the rail: a body at r moving at v gets the velocity change dv (all forces but gravity, over this step) and
    /// then coasts (v is against the ground: over a world that turns the orbit is followed with its speed among the stars, then turned back by as much
    /// as the ground has gone on). A state other than the last one handed out (or a new mu) starts a new epoch there; so does any dv.
    /// </summary>
    public static void Advance(ref Rail o, ref V3 r, ref V3 v, V3 dv, double h, double mu)
    {
        V3 w = Turning.W; if (w.Len2 > 0) v += M.Cross(w, r);
        if (o == null || o.Mu != mu || (r - o.LastR).Len2 > 1e-12 || (v - o.LastV).Len2 > 1e-12) o = new Rail(r, v, mu);
        else { r = o.LastR; v = o.LastV; } // the exact state, not one rounded through the vessel's frame
        if (dv.Len2 > 0) { o.R0 = r; o.V0 = v + dv; o.Age = 0; }
        o.Age += h; (r, v) = Propagate(o.R0, o.V0, mu, o.Age); o.LastR = r; o.LastV = v;
        if (w.Len2 > 0) { o.Turn(w, -h); r = o.LastR; v = o.LastV - M.Cross(w, r); }
    }

    /// <summary>Orbit shape from a state: semi-major axis (negative: hyperbola), eccentricity, periapsis and apoapsis radius (infinite
    /// when it escapes), period (infinite likewise).</summary>
    public static (double a, double e, double peri, double apo, double period) Shape(V3 r, V3 v, double mu)
    {
        double rl = r.Len, en = v.Len2 / 2 - mu / rl; V3 hv = M.Cross(r, v);
        V3 ev = M.Cross(v, hv) / mu - r / rl; double e = ev.Len, a = -mu / (2 * en);
        double peri = hv.Len2 / mu / (1 + e), apo = e < 1 ? a * (1 + e) : double.PositiveInfinity;
        double per = e < 1 && a > 0 ? 2 * Math.PI * Math.Sqrt(a * a * a / mu) : double.PositiveInfinity;
        return (a, e, peri, apo, per);
    }
}
