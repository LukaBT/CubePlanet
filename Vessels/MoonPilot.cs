using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Flies a ship in an orbit to one of the planet's moons and into an orbit round it, or from a moon back round its planet (VESSELS.md section 63).
/// <para><b>Out</b>: the burn is looked for over every place of the orbit for half a month ahead and every reasonable time of flight (Lambert's problem: the path
/// between two places in a given time), the cheapest with the braking at the moon counted in. It aims beside the moon, by how much its pull bends the way in, so
/// as to pass over it at the height wanted. On the way it corrects twice.</para>
/// <para><b>Back</b>: out of the moon's orbit against its way round the planet, so that what is left of its speed lets the ship fall just past the planet.</para>
/// <para><b>Arriving</b> (its world changes on the way: <see cref="Travel"/>): the lowest point is set right far out, where it costs next to nothing, and there it
/// brakes into a round orbit. Between burns it coasts on rails, at any time warp.</para>
/// </summary>
public static class MoonPilot
{
    public const int Leaving = 0, Wait = 1, Burning = 2, Coast = 3, Arriving = 4, Braking = 5, Done = 6, Failed = 7;
    static readonly string[] names = { "LEAVING", "WAITING FOR THE BURN", "BURNING", "ON ITS WAY", "ARRIVING", "BRAKING INTO ORBIT", "ARRIVED", "FAILED" };
    public static Vessel V; static int id; public static int Phase = Done; public static double Clock; public static string State = ""; public static readonly List<string> Log = new();
    /// <summary>The body it flies to (its name) and the height of the orbit wanted there (m).</summary>
    public static string To = ""; public static double Height; public static Way Plan; static double planAt, least, fixAt, began, brake0; static int fixes; static Separation leave;

    /// <summary>A way there: how long from now till the burn and till it arrives (s), the change of speed there and at the braking, the velocity after the burn.</summary>
    public sealed class Way { public double T, Arrive, Dv, Brake; public V3 R1, V1, Aim, Out; public bool Back; public double All => Dv + Brake; }

    static double Mu => PlanetBody.Mu;
    static double MuOf(PlanetDef m) => m.Gravity * m.GameRadius * m.GameRadius;
    /// <summary>The height of the orbit it makes round a body unless told otherwise: well over its mountains or its air.</summary>
    public static double Usual(PlanetDef d) => d.Bar >= Atmosphere.Vacuum ? 90000 : Math.Max(d.GameRadius * .2, d.Mountains * d.High * 1.5 + 2500);

    // ---------- mathematics
    /// <summary>The velocities at two places between which a body falls in a given time (Lambert's problem, less than once round), going round the way n turns;
    /// null where they lie opposite each other (any plane would do) or no path fits.</summary>
    internal static (V3 v1, V3 v2)? Lambert(V3 a, V3 b, double time, double mu, V3 n)
    {
        double r1 = a.Len, r2 = b.Len, cos = M.Dot(a, b) / (r1 * r2), way = M.Dot(M.Cross(a, b), n) >= 0 ? 1 : -1, A = way * Math.Sqrt(Math.Max(0, r1 * r2 * (1 + cos))); if (Math.Abs(A) < 1e-6 * Math.Sqrt(r1 * r2) || time <= 0) return null;
        double lo = -4 * Math.PI * Math.PI * 4, hi = 4 * Math.PI * Math.PI - 1e-9, psi = 0, y = 0, root = Math.Sqrt(mu);
        for (int i = 0; i < 80; i++)
        {
            double c2 = Kepler.StC(psi), c3 = Kepler.StS(psi); y = r1 + r2 + A * (psi * c3 - 1) / Math.Sqrt(c2); if (y < 0) { lo = psi; psi = (lo + hi) / 2; continue; }
            double chi = Math.Sqrt(y / c2), t = (chi * chi * chi * c3 + A * Math.Sqrt(y)) / root; if (Math.Abs(t - time) < 1e-9 * time) break; if (t < time) lo = psi; else hi = psi; psi = (lo + hi) / 2;
        }
        if (y <= 0) return null; double f = 1 - y / r1, g = A * Math.Sqrt(y / mu), gd = 1 - y / r2; return ((b - a * f) / g, (b * gd - a) / g);
    }
    /// <summary>The velocity at r on the hyperbola that leaves with velocity u far out.</summary>
    internal static V3 Leave(V3 r, V3 u, double mu) { double s = u.Len, rl = r.Len; V3 us = u / s, ur = r / rl; double c = 1 + M.Dot(us, ur); if (c < .02) return new V3(1e9, 0, 0); double D = Math.Sqrt(1 + 4 * mu / (rl * s * s * c)); return (us * (D + 1) + ur * (D - 1)) * (s / 2); }
    /// <summary>The velocity at r with the same climb or fall as v, but whose path's lowest point is at radius low (side: which way round when it falls nearly straight).</summary>
    internal static V3 Low(V3 r, V3 v, double low, double mu, V3 side)
    {
        double rl = r.Len, vr = M.Dot(v, r) / rl; V3 u = r / rl, across = v - u * vr; V3 t = across.Len > 1 ? across / across.Len : M.Nrm(M.Cross(side, u)); double k = rl * rl / (low * low) - 1; if (k <= 0) return v; return u * vr + t * Math.Sqrt(Math.Max(0, vr * vr + 2 * mu * (1 / low - 1 / rl)) / k);
    }
    /// <summary>Seconds till a body's lowest point (0: it is past it).</summary>
    internal static double ToLow(V3 r, V3 v, double mu)
    {
        if (M.Dot(r, v) >= 0) return 0; double hi = 10; while (hi < 1e8) { var (p, w) = Kepler.Propagate(r, v, mu, hi); if (M.Dot(p, w) >= 0) break; hi *= 1.5; } double lo = 0; for (int i = 0; i < 60; i++) { double m = (lo + hi) / 2; var (p, w) = Kepler.Propagate(r, v, mu, m); if (M.Dot(p, w) >= 0) hi = m; else lo = m; } return hi;
    }
    /// <summary>When (s from now) and how a path round this planet comes into a moon's reach: its place and speed in the moon's frame. after: s from now at which it has r, v.</summary>
    internal static (double t, V3 r, V3 v)? Meets(SkyBody moon, V3 r, V3 v, double after, double till)
    {
        double reach = Travel.Reach(moon.Def), step = Math.Max(20, (till - after) / 400); var here = Orrery.Here();
        (V3 p, V3 w) Rel(double t) { var (p, w) = Kepler.Propagate(r, v, Mu, t - after); var f = Orrery.Of(moon, t); return (f.In(here.Out(p) - f.At), f.In(here.Out(w) - f.Vel)); }
        for (double t = after; t < till; t += step) if (Rel(t + step).p.Len < reach) { double lo = t, hi = t + step; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Rel(m).p.Len < reach) hi = m; else lo = m; } var (p, w) = Rel(hi); return (hi, p, w); }
        return null;
    }
    /// <summary>The same from a moon: when it leaves its reach, and its place and speed in the planet's frame.</summary>
    internal static (double t, V3 r, V3 v)? Leaves(V3 r, V3 v, double after)
    {
        double reach = Travel.Reach(World.Planet), hi = 60; if (Kepler.Shape(r, v, Mu) is { e: < 1 } s && s.apo < reach) return null; while (hi < 1e8 && Kepler.Propagate(r, v, Mu, hi).r.Len < reach) hi *= 1.5; double lo = 0;
        for (int i = 0; i < 60; i++) { double m = (lo + hi) / 2; if (Kepler.Propagate(r, v, Mu, m).r.Len < reach) lo = m; else hi = m; } var (p, w) = Kepler.Propagate(r, v, Mu, hi); var f = Orrery.Here(after + hi); return (after + hi, f.Out(p) + f.At, f.Out(w) + f.Vel);
    }

    // ---------- the way there
    /// <summary>What braking from a speed far out into a round orbit at radius r costs.</summary>
    static double BrakeFrom(double far, double r, double mu) => Math.Sqrt(far * far + 2 * mu / r) - Math.Sqrt(mu / r);
    /// <summary>The cheapest way from an orbit (r, v) to a moon and into an orbit at radius low round it, the burn no sooner than lead s from now.</summary>
    public static Way ToMoon(SkyBody moon, V3 r, V3 v, double low, double lead)
    {
        double per = Kepler.Shape(r, v, Mu).period, mm = MuOf(moon.Def); if (double.IsInfinity(per)) return null; var here = Orrery.Here(); V3 n = M.Nrm(M.Cross(r, v)); double far = here.In(Orrery.Of(moon).At).Len, hoh = Math.PI * Math.Sqrt(Math.Pow((r.Len + far) / 2, 3) / Mu), month = moon.Def.Round.GameMonth, ahead = Math.Max(per * 1.2, month * .55);
        V3 MoonAt(double t, out V3 w) { var f = Orrery.Of(moon, t); w = here.In(f.Vel); return here.In(f.At); }
        double Cost(double t1, double fly) { var (p, w) = Kepler.Propagate(r, v, Mu, t1); V3 m = MoonAt(t1 + fly, out V3 mv); if (Lambert(p, m, fly, Mu, n) is not { } l) return 1e9; double low1 = Kepler.Shape(p, l.v1, Mu).peri; if (low1 < World.R + OrbitPlan.Floor - 2000 && M.Dot(p, l.v1) < 0) return 1e9; return (l.v1 - w).Len + BrakeFrom((l.v2 - mv).Len, low, mm) + t1 / 86400 * 4; }
        const int Places = 40; double[] share = { .5, .62, .75, .88, 1, 1.15 }; int N = (int)Math.Min(40000, ahead / (per / Places)); var best = new (double c, double t, double f)[N]; double stepT = ahead / N;
        Parallel.For(0, N, i => { double t = lead + i * stepT; best[i] = (1e9, t, 0); foreach (double s in share) { double c = Cost(t, hoh * s); if (c < best[i].c) best[i] = (c, t, hoh * s); } }); var (c0, t0, f0) = best.MinBy(q => q.c); if (c0 > 1e8) return null;
        for (double dt = stepT / 2, df = hoh * .06; dt > .2; dt *= .6, df *= .6) foreach (var (a, b) in new[] { (dt, 0.0), (-dt, 0), (0, df), (0, -df), (dt, df), (-dt, -df), (dt, -df), (-dt, df) }) if (t0 + a >= lead && Cost(t0 + a, f0 + b) is var c && c < c0) { c0 = c; t0 += a; f0 += b; }
        var (p0, w0) = Kepler.Propagate(r, v, Mu, t0); return Aimed(moon, p0, w0, t0, t0 + f0, low, n);
    }
    /// <summary>The way from r (there at from s from now, moving with v) that passes a moon at radius low about arrive s from now: aimed so far beside it that its pull
    /// takes it there.</summary>
    static Way Aimed(SkyBody moon, V3 r, V3 v, double from, double arrive, double low, V3 n)
    {
        double mm = MuOf(moon.Def); var here = Orrery.Here(); var f = Orrery.Of(moon, arrive); V3 at = here.In(f.At), mv = here.In(f.Vel), north = here.In(f.Y); if (Lambert(r, at, arrive - from, Mu, n) is not { } l) return null; V3 u = l.v2 - mv; double far = u.Len, side = low * Math.Sqrt(1 + 2 * mm / (low * far * far)); V3 d = M.Nrm(M.Cross(u, north)); Way best = null; double off = 1e18;
        double k0 = 0, e0 = 0, k = 1; for (int i = 0; i < 14; i++)
        {   // (how far beside is found by flying it: the pull of the planet goes on beside the moon's)
            if (Lambert(r, at + d * (side * k), arrive - from, Mu, n) is not { } q) return best; if (Meets(moon, r, q.v1, from, arrive * 1.5 + 5000) is not { } in1) { k *= .7; continue; }
            var s = Kepler.Shape(in1.r, in1.v, mm); double turned = M.Dot(M.Cross(in1.r, in1.v), new V3(0, 1, 0)) >= 0 ? 1 : -1, err = turned * s.peri - low; if (Math.Abs(err) < off) { off = Math.Abs(err); double vInf = Math.Sqrt(Math.Max(0, in1.v.Len2 - 2 * mm / in1.r.Len)); best = new Way { T = from, Arrive = arrive, R1 = r, V1 = q.v1, Aim = at + d * (side * k), Dv = (q.v1 - v).Len, Brake = BrakeFrom(vInf, low, mm) }; }
            if (off < Math.Max(200, low * .003)) break; double next = i == 0 || Math.Abs(err - e0) < 1e-6 ? k + (err < 0 ? .25 : -.2) : k - err * (k - k0) / (err - e0); k0 = k; e0 = err; k = Math.Clamp(next, k - .8, k + .8);
        }
        return best;
    }
    /// <summary>The cheapest way out of an orbit round a moon that falls past its planet at radius low.</summary>
    public static Way ToPlanet(V3 r, V3 v, double low, double lead)
    {
        double per = Kepler.Shape(r, v, Mu).period; if (double.IsInfinity(per)) return null; var f = Orrery.Here(); var planet = World.Planet.Round.Planet; double mu = MuOf(planet), far = f.At.Len, speed = f.Vel.Len; V3 against = f.In(f.Vel) / -speed; double left = Math.Sqrt(2 * mu * (1 / far - 1 / (far + low)));
        (double peri, double t)? Past(double t1, double k, out V3 v1) { var (p, _) = Kepler.Propagate(r, v, Mu, t1); v1 = Leave(p, against * k, Mu); if (v1.Len > 1e8) return null; var s = Kepler.Shape(p, v1, Mu); if (M.Dot(p, v1) < 0 && s.peri < World.R + OrbitPlan.Floor - 2000) return null; if (Leaves(p, v1, t1) is not { } o) return null; V3 h = M.Cross(o.r, o.v); return (Math.Sign(h.Y) * Kepler.Shape(o.r, o.v, mu).peri, o.t); }
        Way best = null; const int Places = 90; double guess = speed - left; for (int pass = 0; pass < 2; pass++) for (int i = 0; i < Places; i++)
            {
                double t1 = pass == 0 ? lead + per * i / Places : best == null ? -1 : best.T + per / Places * (i / (double)Places - .5) * 2; if (t1 < lead) continue; var (p, w) = Kepler.Propagate(r, v, Mu, t1); V3 u0 = Leave(p, against * guess, Mu); double dv = (u0 - w).Len; if (best != null && dv >= best.Dv - .001) continue;
                // the speed far out that makes it fall past the planet at the height wanted: the less of the moon's own speed is left, the lower
                double lo = speed * .3, hi = speed * 1.6; V3 v1 = default; double t = 0; bool ok = false; for (int q = 0; q < 46; q++) { double k = (lo + hi) / 2; if (Past(t1, k, out v1) is not { } o) { lo = k; ok = false; continue; } ok = true; t = o.t; if (o.peri > low) lo = k; else hi = k; }
                if (!ok || Past(t1, lo, out v1) is not { } end || Math.Abs(end.peri - low) > low * .05) continue; dv = (v1 - w).Len; if (best != null && dv >= best.Dv) continue; best = new Way { Back = true, T = t1, R1 = p, Arrive = t + Math.PI * Math.Sqrt(Math.Pow((far + low) / 2, 3) / mu), V1 = v1, Out = against * lo, Dv = dv, Brake = Math.Sqrt(2 * mu * (1 / low - 1 / (far + low))) - Math.Sqrt(mu / low) };
            }
        return best;
    }

    // ---------- can it?
    public sealed class Verdict { public bool Ok; public string Why = ""; public Way Way; public double Have; }
    /// <summary>Whether a ship can fly to a moon (null: back to the planet) and orbit at a height there; have: the speed its tanks give.</summary>
    public static Verdict Look(Vessel v, SkyBody moon, double height, double have)
    {
        var res = new Verdict { Have = have }; Verdict No(string why) { res.Why = why; return res; } var body = moon?.Def ?? World.Planet.Round?.Planet; if (body == null) return No("NOWHERE TO GO FROM HERE"); if (body.Kind == PlanetKind.Gas) return No($"{body.Name.ToUpperInvariant()} HAS NO GROUND: ITS WORLD IS NOT MADE");
        if (OrbitAutopilot.OnGround(v)) return No("FLY INTO AN ORBIT FIRST"); if (!VesselPhysics.Get(v).Engines.Any(e => !e.D.Rcs)) return No("THIS VESSEL HAS NO ENGINES"); if (Bearings.Of(v) != null) return No("UNDOCK FIRST");
        V3 r = v.ToWorld(v.CoM); var s = Kepler.Shape(r, v.Vel, Mu); if (s.e >= 1) return No("IT IS NOT IN AN ORBIT"); if (s.peri < World.R + LaunchAutopilot.AirTop) return No("ITS ORBIT COMES DOWN: MAKE IT HIGHER FIRST"); if (s.apo > (World.Planet.IsMoon ? Travel.Reach(World.Planet) : 1e18) * .9) return No("ITS ORBIT IS TOO WIDE: MAKE IT SMALLER FIRST");
        double low = body.GameRadius + height, lead = OrbitAutopilot.Lead(v) + 30; res.Way = moon != null ? ToMoon(moon, r, v.Vel, low, lead) : ToPlanet(r, v.Vel, low, lead); if (res.Way == null) return No("NO WAY THERE FOUND");
        // a long weak burn costs more than a short strong one: it goes on while the ship is already past the best place (measured: 14 % more over a seventh of the way round)
        double Weak(double dv, double r0, double mu) { double turn = OrbitAutopilot.BurnTime(v, dv) / Math.Sqrt(r0 * r0 * r0 / mu); return dv * (1 + .18 * turn * turn); } double need = Weak(res.Way.Dv, r.Len, Mu) + Weak(res.Way.Brake, low, MuOf(body)) + res.Way.All * .03 + 15; if (need > have) return No($"{need - have:0} M/S SHORT"); // (a burn that takes a while costs a little more than one made at once; the course put right on the way)
         double burn = OrbitAutopilot.BurnTime(v, Math.Max(res.Way.Dv, res.Way.Brake)); if (burn > s.period * .2) return No($"ITS ENGINES ARE TOO WEAK: A BURN WOULD TAKE {FlightData.Time(burn)}"); res.Ok = true; return res;
    }

    // ---------- flying
    /// <summary>The longest tick (s): long while it only coasts.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : Phase switch { Wait => Math.Clamp((planAt + Plan.T - Clock - OrbitAutopilot.BurnTime(V, Plan.Dv) / 2 - OrbitAutopilot.Lead(V)) / 2, .1, 600), Coast or Arriving => Math.Clamp((fixAt - Clock - OrbitAutopilot.Lead(V)) / 2, .1, 600), _ => .1 };
    public static bool Start(Vessel v, SkyBody moon, double height, out string why)
    {
        var look = Look(v, moon, height, LaunchAutopilot.DvLeft(v, true)); if (!look.Ok) { why = look.Why; return false; } DockAutopilot.Yield(v); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (VesselDocking.Assist == v) VesselDocking.StopAssist();
        V = v; id = v.Id; To = (moon?.Def ?? World.Planet.Round.Planet).Name; Height = height; Plan = look.Way; planAt = Clock = began = 0; fixes = 0; Log.Clear(); v.Sas = true; v.HoldSpin = false; v.Throttle = 0; if (v.Engines.Count == 0) VesselSplit.Light(v); leave = Separation.For(v);
        Note($"to {To}: {Plan.Dv:0} m/s in {FlightData.Time(Plan.T)}, there in {FlightData.Time(Plan.Arrive)}, {Plan.Brake:0} m/s to stay"); Go(leave != null ? Leaving : Wait); why = $"Flying to {To}: arrives in {FlightData.Time(Plan.Arrive)} (time warp: . and ,)"; return true;
    }
    public static void Abort() { if (V != null) Quiet(V); V = null; id = 0; Plan = null; Phase = Done; State = ""; }
    static void Go(int p) { Phase = p; began = Clock; Note(names[p].ToLowerInvariant()); }
    static void Note(string s) { Log.Add($"{Clock,7:0} s  {s}"); if (Loud) Console.WriteLine("MOONPILOT " + Log[^1]); }
    public static bool Loud;
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); if (V != null) Quiet(V); V = null; id = 0; Plan = null; Phase = Failed; State = "FAILED: " + why; }
    static SkyBody Goal => Orrery.Bodies.FirstOrDefault(b => b.IsMoon && b.Def.Name == To);
    /// <summary>The world has changed round it (Travel): it is there, or somewhere it did not mean to go.</summary>
    internal static void Arrived() { if (id == 0) return; V = Vessels.ById(id); if (V == null) { id = 0; return; } if (World.Planet.Name != To) { Fail("came to " + World.Planet.Name); return; } Plan = null; fixes = 0; fixAt = Clock + 60; Go(Arriving); }

    /// <summary>One step of a burn to a velocity wanted. False: done.</summary>
    static bool Burn(Vessel v, V3 want, double most, double done = .12)
    {
        V3 dv = want - v.Vel; least = Math.Min(least, dv.Len); State = $"{names[Phase]}: {dv.Len:0.0} M/S TO GO"; if (dv.Len < 2 && dv.Len > least + .15 || Clock - began >= most || !LaunchAutopilot.Burn(v, dv, done)) return false;
        // (round a small moon the way to push turns as fast as a ship follows, a few degrees behind: its engines went on and off all the while)
        if (v.Throttle == 0 && dv.Len > 2 && v.Trans.Len2 == 0) { double off = Math.Acos(Math.Clamp(M.Dot(v.Ey, dv / dv.Len), -1, 1)), f = LaunchAutopilot.MaxThrust(v); if (off < .15 && f > 0) v.Throttle = Math.Min(1, dv.Len * v.Mass / (f * .6)); } return true;
    }
    public static void Step(double dt)
    {
        if (V == null) return; if (!Vessels.All.Contains(V)) { Fail("the vessel is gone"); return; } LaunchAutopilot.Thrifty = true; var v = V; Clock += dt; V3 r = v.ToWorld(v.CoM), vel = v.Vel; double low = World.R + Height;
        if (Phase == Leaving) { if (leave.Step(dt, Note)) { leave = null; var way = Goal is { } g0 ? ToMoon(g0, r, vel, g0.Def.GameRadius + Height, OrbitAutopilot.Lead(v) + 30) : World.Planet.IsMoon ? ToPlanet(r, vel, World.Planet.Round.Planet.GameRadius + Height, OrbitAutopilot.Lead(v) + 30) : null; if (way == null) { Fail("no way there from here"); return; } Plan = way; planAt = Clock; Go(Wait); } else State = "LEAVING: " + leave.State; return; }
        var lit = VesselPhysics.Get(v).Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key)).ToList(); if (lit.Count == 0 || lit.All(e => e.Out)) { string s = lit.Count > 0 && VesselPhysics.Get(v).Decouplers.Count == 0 ? "No more stages" : VesselSplit.Stage(v); v.Throttle = 0; if (s.StartsWith("No more")) { Fail("out of propellant"); return; } Note(s); return; }
        switch (Phase)
        {
            case Wait:
                {
                    double start = planAt + Plan.T - OrbitAutopilot.BurnTime(v, Plan.Dv) / 2 - Clock; State = $"TO {To.ToUpperInvariant()}: {Plan.Dv:0} M/S IN {FlightData.Time(Math.Max(0, start))}"; v.Throttle = 0; if (start > OrbitAutopilot.Lead(v)) { Quiet(v); return; }
                    v.Trans = new V3(); var (p1, w1) = Kepler.Propagate(r, vel, Mu, Math.Max(0, planAt + Plan.T - Clock)); LaunchAutopilot.Aim(v, Plan.V1 - w1); if (start <= 0) { least = double.MaxValue; Go(Burning); } return;
                }
            case Burning:
                {   // the speed the way planned has over the place it is at now (a burn takes a while; aimed at the moon itself, nearly opposite, a little off turned the whole
                    // path's plane, and the ship with it, back and forth: 120 m/s lost). What is left to mend the course does, on the way
                    double left = planAt + Plan.Arrive - Clock; V3 want = Plan.Back ? Leave(r, Plan.Out, Mu) : OrbitPlan.VelocityOver(Plan.R1, Plan.V1, r); if (Burn(v, want, OrbitAutopilot.BurnTime(v, Plan.Dv) * 2 + 240)) return;
                    Quiet(v); Note($"burnt ({(want - v.Vel).Len:0.00} m/s off); {LaunchAutopilot.DvLeft(v):0} m/s left"); fixes = 0; fixAt = Clock + (Plan.Back ? 1e12 : 400); Go(Coast); return;
                }
            case Coast:
                {
                    double left = (Plan != null ? planAt + Plan.Arrive : Clock) - Clock; State = $"ON ITS WAY TO {To.ToUpperInvariant()}: THERE IN {FlightData.Time(Math.Max(0, left))}"; if (left < -40000) { Fail($"went past {To}"); return; } if (Clock < fixAt - OrbitAutopilot.Lead(v)) { Quiet(v); return; }
                    if (Goal is not { } g) { Quiet(v); return; } if (least == double.MinValue) { if (Aimed(g, r, vel, 0, left, g.Def.GameRadius + Height, M.Nrm(M.Cross(r, vel))) is { } w) Plan.Aim = w.Aim; least = double.MaxValue; began = Clock; }
                    V3 want = Lambert(r, Plan.Aim, left, Mu, M.Nrm(M.Cross(r, vel)))?.v1 ?? vel; if ((want - vel).Len > .15 && (want - vel).Len < 60) { if (Clock < fixAt) { LaunchAutopilot.Aim(v, want - vel); least = double.MaxValue; began = Clock; return; } if (Burn(v, want, 900, .04)) return; }
                    Quiet(v); Note($"course right to {(want - v.Vel).Len:0.00} m/s; {LaunchAutopilot.DvLeft(v):0} m/s left"); fixAt = ++fixes < 3 ? Clock + left * .4 : 1e12; least = double.MinValue; return;
                }
            case Arriving:
                {
                    double t = ToLow(r, vel, Mu); var s = Kepler.Shape(r, vel, Mu); State = $"{To.ToUpperInvariant()}: LOWEST POINT {(s.peri - World.R) / 1000:0.0} KM UP IN {FlightData.Time(t)}"; V3 round = OrbitPlan.Level(r, vel, low); double speed = Math.Sqrt(Math.Max(0, vel.Len2 + 2 * Mu * (1 / Math.Max(s.peri, World.R * .2) - 1 / r.Len))), brake = speed - Math.Sqrt(Mu / Math.Max(s.peri, World.R * .2)), start = t - OrbitAutopilot.BurnTime(v, brake) / 2, lead = OrbitAutopilot.Lead(v);
                    if (start < lead * 2 + 300) fixes = 3; // (near the lowest point nothing moves it any more: there a correction threw 100 m/s away)
                    if (fixes < 3 && Clock >= fixAt - lead)
                    {   // the lowest point where it is wanted
                        V3 want = Low(r, vel, low, Mu, new V3(0, 1, 0)); if ((want - vel).Len > .1 && Math.Abs(s.peri - low) > Math.Max(150, low * .002)) { if (Clock < fixAt) { LaunchAutopilot.Aim(v, want - vel); least = double.MaxValue; began = Clock; return; } if (Burn(v, want, 900, .04)) return; }
                        Quiet(v); fixes++; Note($"lowest point {(Kepler.Shape(r, v.Vel, Mu).peri - World.R) / 1000:0.0} km up in {FlightData.Time(t)}"); fixAt = Clock + Math.Max(0, start - lead) * .6 + lead; least = double.MaxValue; return;
                    }
                    fixAt = Math.Max(fixAt, Clock + Math.Max(0, start)); if (fixes >= 3) fixAt = Clock + start; if (start > lead) { Quiet(v); return; } var (p, w) = Kepler.Propagate(r, vel, Mu, t); LaunchAutopilot.Aim(v, OrbitPlan.Level(p, w, p.Len) - w); if (start <= 0) { least = double.MaxValue; brake0 = 0; Go(Braking); } return;
                }
            case Braking:
                {
                    // against its way at first, and level at the end: its climb or fall goes with what is left to brake. (Level from the start, it also took away its fall before the lowest
                    // point and its climb after it: a tenth of a weak ship's fuel. Only against its way, a burn of four minutes left an orbit that came down.)
                    V3 ur = r / r.Len; double speed = Math.Sqrt(Mu / r.Len), over = Math.Max(0, vel.Len - speed), climb = M.Dot(vel, ur); brake0 = Math.Max(brake0, over); climb *= Math.Clamp(over / Math.Max(1, brake0), 0, 1); V3 flat = M.Nrm(vel - ur * M.Dot(vel, ur)), want = ur * climb + flat * Math.Sqrt(Math.Max(0, speed * speed - climb * climb)); if (Burn(v, want, 1800)) return; Quiet(v); var e = OrbitPlan.Of(r, v.Vel); Note($"in orbit round {To}: {e.PeriAlt / 1000:0.0} x {e.ApoAlt / 1000:0.0} km; {LaunchAutopilot.DvLeft(v):0} m/s left"); string to = To; double h = Height; V = null; id = 0; Plan = null; Go(Done); State = "IN ORBIT ROUND " + to.ToUpperInvariant();
                    if (e.Ecc < 1 && (Math.Abs(e.PeriAlt - h) > 2000 || Math.Abs(e.ApoAlt - h) > 2000)) { var g = new OrbitPlan.Goal { Peri = Math.Max(h, OrbitPlan.Floor), Apo = Math.Max(h, OrbitPlan.Floor), Near = 1500 }; if (OrbitAutopilot.Look(v, g, LaunchAutopilot.DvLeft(v)).Ok && OrbitAutopilot.Start(v, g, out _)) Note("the orbit autopilot makes it round"); } return;
                }
        }
    }

    // ---------- saving
    static JsonArray Arr(V3 a) => new(a.X, a.Y, a.Z); static V3 Vec(JsonNode n) => n is JsonArray a ? new V3((double)a[0], (double)a[1], (double)a[2]) : new V3();
    public static JsonObject Save() => V == null ? null : new JsonObject { ["vessel"] = V.Id, ["to"] = To, ["height"] = Height, ["phase"] = Phase, ["fixes"] = fixes, ["fix_in"] = Math.Min(1e9, fixAt - Clock), ["plan"] = Plan == null ? null : new JsonObject { ["t"] = planAt + Plan.T - Clock, ["arrive"] = planAt + Plan.Arrive - Clock, ["dv"] = Plan.Dv, ["brake"] = Plan.Brake, ["r1"] = Arr(Plan.R1), ["v1"] = Arr(Plan.V1), ["aim"] = Arr(Plan.Aim), ["out"] = Arr(Plan.Out), ["back"] = Plan.Back } };
    public static void Load(JsonObject j)
    {
        Abort(); Log.Clear(); if (j == null || Vessels.ById((int)j["vessel"]) is not { } v) return; V = v; id = v.Id; To = (string)j["to"]; Height = (double)j["height"]; Clock = planAt = began = 0; fixes = (int)j["fixes"]; fixAt = (double)j["fix_in"]; least = double.MaxValue; leave = null; Phase = (int)j["phase"] == Leaving ? Wait : (int)j["phase"];
        if (j["plan"] is JsonObject p) Plan = new Way { T = (double)p["t"], Arrive = (double)p["arrive"], Dv = (double)p["dv"], Brake = (double)p["brake"], R1 = Vec(p["r1"]), V1 = Vec(p["v1"]), Aim = Vec(p["aim"]), Out = Vec(p["out"]), Back = (bool)p["back"] }; else if (Phase <= Coast) Abort();
    }
    public static string HudLine() => V == null ? Phase == Failed && Log.Count > 0 ? "\nFLIGHT TO " + To.ToUpperInvariant() + " " + State : null : "\n" + State;
}
