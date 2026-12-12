using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The landing autopilot (VESSELS.md section 28): P seated in a pod, in orbit or falling: flies the vessel down onto its home launch pad
/// (the pad the last launch left from) tail first, with nothing but a pilot's controls (throttle, steering, RCS). The planet doesn't turn
/// and its air stands still, so the pad is a fixed point. The program:
/// <list type="number">
/// <item>Separate: just undocked (another vessel within <see cref="Clear"/> m), RCS away from it.</item>
/// <item>Deorbit: tail first (its engines along its velocity), it waits until a retrograde burn of <see cref="DeorbitDv"/> would bring it
/// down on the pad (<see cref="Impact"/>: a point mass with the planet's gravity and the air's drag on the vessel's tail-first drag area),
/// then burns the change that does (solved for its along-track and cross-track parts).</item>
/// <item>Coast: tail first; above the air, and again high in it, the predicted touchdown is corrected with a small burn.</item>
/// <item>Descent: tail first through the air until its stopping distance at <see cref="BurnShare"/> of its thrust is its height over
/// the pad.</item>
/// <item>Landing burn: the push steered so its fall follows a speed profile that ends at <see cref="TouchSpeed"/> m/s on the pad, its
/// drift toward the pad closed meanwhile; engines off on touching down.</item>
/// </list>
/// </summary>
public static class LandingAutopilot
{
    public const int Separate = 0, Deorbit = 1, DeorbitBurn = 2, Coast = 3, Descent = 4, LandingBurn = 5, Landed = 6, Failed = 7;
    static readonly string[] names = { "SEPARATING", "WAITING FOR THE DEORBIT POINT", "DEORBIT BURN", "COASTING DOWN", "FALLING TAIL FIRST", "LANDING BURN", "LANDED", "FAILED" };
    public static Vessel V; public static int Phase; public static double Clock, PhaseClock; public static string State = "";
    public static readonly List<string> Log = new();
    /// <summary>The retrograde burn it plans to drop out of orbit with (m/s); the share of the thrust the landing burn plans on (the rest
    /// steers); the speed it touches down at (m/s); how far from another vessel it gets before turning (m).</summary>
    public static double DeorbitDv = 180; public const double IgniteShare = .85, BurnShare = .7, TouchSpeed = 1.5, Clear = 250;
    /// <summary>The home pad: the middle of its top (world) and its up.</summary>
    public static bool HasPad; public static V3 PadTop, PadUp;
    public static void SetPad(V3 top) { PadTop = top; PadUp = M.Nrm(top); HasPad = true; }
    public static JsonArray SavePad() => HasPad ? new JsonArray(PadTop.X, PadTop.Y, PadTop.Z) : null;
    public static void LoadPad(JsonNode n) { HasPad = false; if (n is JsonArray a && a.Count == 3) SetPad(new V3((double)a[0], (double)a[1], (double)a[2])); }

    static double Mu => VesselPhysics.RailMu;
    /// <summary>The air's density at radius r, as the physics sees it (tests set it).</summary>
    static double Rho(double r) => VesselPhysics.DensityOverride ?? Atmosphere.Outside(r).Density;
    static V3 burnDir; static double burnBias, missAt; static (double a, double b) plan; static V3 dvLeft, lastVel, sepFrom, fallVel; static int corrections; static double nextSolve, bottomY, still; static Vessel away; static V3 sepDir;
    /// <summary>The drag it really meets over what the tail-first drag area gives (a few degrees off its tail add the long sides' drag), learnt
    /// as it falls through the air; the predictions use it.</summary>
    static double lastK, dragK = 1, dragW, kPrior = 1;
    /// <summary>The drag factor at dynamic pressure q (Pa): the drag it really meets over its tail's. Low (under Q0) its wheels hold it
    /// within a degree or so of its tail; high (over Q1) the air turns it several degrees off and its long sides add their drag (the
    /// Starship's ship: 1.1 and 1.5). Each level starts there and is measured as it falls; in between they blend.</summary>
    static double K(double q)
    {
        double lo = wLo > .3 ? kLo / wLo : kPrior, hi = wHi > .3 ? kHi / wHi : holdN > 0 ? lo : Math.Max(lo, kPrior) + .4; // (held on its engines it stays tail first: no jump)
        double f = Math.Clamp((q - Q0) / (Q1 - Q0), 0, 1); return lo + (hi - lo) * f * f * (3 - 2 * f);
    }
    const double Q0 = 25000, Q1 = 40000; static double kLo, wLo, kHi, wHi;
    /// <summary>How far past the pad the burns above the air aim (m): the corrections in the air can only brake (it falls tail first),
    /// so each aims a little long and the next takes it back.</summary>
    public static double Overshoot = 1000;
    public static bool Debug = Environment.GetEnvironmentVariable("CP_LAND_DEBUG") == "1"; static double dbgAt;
    /// <summary>The longest game-time step it may be ticked with: a second while it waits or coasts above the air, 0.1 s otherwise.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : Phase == Deorbit && burnIn > TurnLead + 2 ? Math.Clamp((burnIn - TurnLead) / 2, 1, 60) : Phase is Deorbit or Coast && Height() > LaunchAutopilot.AirTop + 2000 ? 1 : .1;
    /// <summary>Waiting for the deorbit point, it coasts (no steering: on rails, time warp at no cost) till this long before the burn,
    /// then turns to it. Before, it held its attitude all the way round: half an hour of short steps.</summary>
    public const double TurnLead = 120;
    /// <summary>How fast it backs off a vessel it undocked from (m/s, its RCS).</summary>
    public const double SepSpeed = 1;
    /// <summary>Clear of it, pushed on this fast (m/s) back along the orbit: a push out of the orbit's plane alone (a ring station's axis) swings
    /// back through the station half a turn round the planet later (13 minutes: waiting for the deorbit point it came down on it).</summary>
    public const double AlongSpeed = 1.5; static bool leaving;
    static double burnIn = -1;

    /// <summary>P in a pod: starts it (why: what it does, or why it can't).</summary>
    public static bool Start(Vessel v, out string why)
    {
        why = null;
        if (!HasPad) { why = "no home pad: it lands on the pad the last launch left from"; return false; }
        var inf = VesselPhysics.Get(v);
        if (!inf.Engines.Any(e => !e.D.Rcs)) { why = "this vessel has no engines"; return false; }
        if (v.Asleep) { why = "it stands on the ground already"; return false; } // (on the pad it lit the booster's engines)
        if (inf.FuelPorts.Count > 0) TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z))); // (its tanks' liquid weighed now: just loaded, it isn't till its first burn)
        if (LaunchAutopilot.V == v) LaunchAutopilot.Abort();
        V = v; Clock = 0; Log.Clear(); corrections = 0; nextSolve = 0; burnIn = -1; plan = (DeorbitDv, 0); away = null; kPrior = dragK = PriorK(v); dragW = 0; kLo = wLo = kHi = wHi = 0; holding = false; SetHold(v, SeaThrust(v) >= v.Mass * 9.81 * 2); still = 0; fallVel = v.Vel;
        bottomY = v.SMinY;
        double h = Height(); bool orbit = OrbitLow() > LaunchAutopilot.AirTop; away = Near(v);
        if (away != null)
        {   // which way to back off: along a ring station's turning axis, away from the ring's plane (anywhere else its band, 200 m out,
            // or a spoke sweeps through); else straight away from the other's middle
            sepFrom = v.ToWorld(v.CoM) - away.ToWorld(away.CoM); sepDir = M.Nrm(sepFrom);
            if (Bearings.Of(away) is { } br)
            {
                V3 ax = M.Nrm(br.Axis); double side = M.Dot(v.ToWorld(v.CoM) - br.Ring.ToWorld(br.Ring.CoM), ax);
                sepDir = side >= 0 ? ax : -ax;
            }
        }
        leaving = false;
        Go(away != null ? Separate : orbit ? Deorbit : h > 3000 ? Coast : Descent);
        Note($"to the pad {Ground(v.ToWorld(v.CoM)) / 1000:0.0} km away round the planet, {h / 1000:0.0} km up; {LaunchAutopilot.DvLeft(v):0} m/s in its tanks, {Mass.Text(v.Mass)}");
        v.Sas = true; v.HoldSpin = false; why = "Landing autopilot: down onto the launch pad (time warp: . and , ; P: off)"; return true;
    }
    public static void Abort() { if (V != null) Quiet(V); V = null; State = ""; }
    static void Go(int p) { Phase = p; PhaseClock = Clock; Note(names[p]); }
    static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Program.PlayLaunch != null) Console.WriteLine("LANDING " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); Phase = Failed; if (V != null) Quiet(V); V = null; State = "FAILED: " + why; }

    // ---------- where things are ----------
    /// <summary>The lowest point of the vessel's straight cells along its axis (its engines' ends), world.</summary>
    static V3 Bottom(Vessel v) => v.ToWorld(new V3(v.CoM.X, bottomY, v.CoM.Z));
    /// <summary>Height of its bottom over the pad's top (along the pad's up near the pad, the radius past the pad's elsewhere).</summary>
    static readonly bool BurnDbg = Environment.GetEnvironmentVariable("CP_LAND_DBG") != null; static int dbgN;
    static double Height() { if (V == null) return 0; V3 b = Bottom(V); return b.Len - PadTop.Len; }
    /// <summary>Distance round the planet from a point to the pad (m, along the pad's sphere).</summary>
    static double Ground(V3 p) => Math.Acos(Math.Clamp(M.Dot(M.Nrm(p), PadUp), -1, 1)) * PadTop.Len;
    /// <summary>Height of the lowest point of its path (m; a hyperbola's too: falling fast onto a small planet is no orbit).</summary>
    static double OrbitLow()
    {
        if (Mu <= 0) return double.NegativeInfinity;
        V3 r = V.ToWorld(V.CoM), vv = V.Vel; double rl = r.Len, en = vv.Len2 / 2 - Mu / rl; V3 hv = M.Cross(r, vv);
        double e = (M.Cross(vv, hv) / Mu - r / rl).Len, p = hv.Len2 / Mu; return p / (1 + e) - R;
    }
    /// <summary>Another vessel its bounds touch (it has just undocked from it), or null.</summary>
    static Vessel Near(Vessel v)
    {
        foreach (var o in Vessels.All) if (o != v && (o.BoundsCentre - v.BoundsCentre).Len < o.BoundsRadius + v.BoundsRadius + 20) return o;
        return null;
    }
    static double CdaTail(Vessel v) => Math.Max(1, VesselPhysics.Get(v).CdA[3]);
    /// <summary>The drag it expects before it has met any air: its tail's, and its long sides' a few degrees off it (3: what holding it
    /// tail first leaves above the air; measured 1.1 x the tail's for the Starship's ship).</summary>
    static double PriorK(Vessel v)
    {
        var c = VesselPhysics.Get(v).CdA; double side = Math.Max(Math.Max(c[0], c[1]), Math.Max(c[4], c[5]));
        return 1 + Math.Sin(1 * Math.PI / 180) * side / Math.Max(1, c[3]);
    }

    // ---------- the touchdown predicted ----------
    static V3 Acc(V3 r, V3 v, double m, double cda)
    {
        double rho = Rho(r.Len), q = .5 * rho * v.Len2, s = v.Len;
        return VesselPhysics.GravityAt(r) - v * (.5 * rho * s * cda * K(q) / m) - (q > QHold && s > 1 ? v * (HoldN(r.Len) / (m * s)) : new V3());
    }
    /// <summary>Through the thick air (dynamic pressure over QHold, Pa) it holds itself tail first on its sea-level engines at HoldThrottle:
    /// their gimbals turn it twenty times harder than its reaction wheels, which the air overpowers there (it trimmed 4 to 7 degrees off
    /// its tail and its drag jumped by a third, where it would come down with it). The predictions count that push (holdN, N).</summary>
    public const double QHold = 12000, HoldThrottle = .08; static double holdN, holdVac; static bool holding;
    /// <summary>The hold's push at radius r (its engines push harder in thinner air: Isp from sea level to vacuum).</summary>
    static double HoldN(double r) => holdN + (holdVac - holdN) * Math.Clamp(1 - (VesselPhysics.BarOverride ?? Atmosphere.Outside(r).Bar) / 1.01325, 0, 1);
    /// <summary>Where a point mass from (r, v) of mass m and drag area cda (tail first) reaches the pad's radius, and when; hit false when it
    /// doesn't within a few hours (still in orbit).</summary>
    public static (V3 at, double t, bool hit) Impact(V3 r, V3 v, double m, double cda) { var (a, t, h, _) = ImpactV(r, v, m, cda); return (a, t, h); }
    /// <summary><see cref="Impact"/> with the velocity there.</summary>
    public static (V3 at, double t, bool hit, V3 vel) ImpactV(V3 r, V3 v, double m, double cda)
    {
        double rPad = PadTop.Len, t = 0, top = R + LaunchAutopilot.AirTop;
        for (int i = 0; i < 40000 && t < 12000; i++)
        {
            double rl = r.Len, h = rl - rPad; if (h <= 0) return (r, t, true, v);
            double dt = rl > top + 5000 ? Math.Clamp((rl - top) / Math.Max(1, -M.Dot(v, r) / rl) * .2, 1, 10) : Math.Clamp(h / Math.Max(1, v.Len) * .05, .02, 1);
            V3 a1 = Acc(r, v, m, cda), rm = r + v * (dt / 2), vm = v + a1 * (dt / 2), a2 = Acc(rm, vm, m, cda);
            V3 rn = r + vm * dt, vn = v + a2 * dt;
            if (rn.Len < rPad) { double f = (rl - rPad) / Math.Max(1e-9, rl - rn.Len); return (r + (rn - r) * f, t + dt * f, true, v + (vn - v) * f); }
            r = rn; v = vn; t += dt;
        }
        return (r, t, false, v);
    }
    /// <summary>The miss of a touchdown point: along the track (positive: short of the pad) and across it (m on the ground).</summary>
    static (double along, double cross) Miss(V3 at, V3 n, double bias = 0)
    {
        V3 a = M.Nrm(at); V3 tr = M.Nrm(M.Cross(n, PadUp)); // (the way the orbit goes, at the pad)
        double ang = LaunchAutopilot.Ahead(a, PadUp, n); // (the pad ahead of the touchdown: positive)
        double cross = M.Dot(a - PadUp, n) * PadTop.Len;
        _ = tr; return (ang * PadTop.Len + bias, cross);
    }
    /// <summary>The velocity change (retrograde part a, along the orbit's normal b, m/s) that puts the touchdown on the pad, by Newton's
    /// method from a guess; its miss (m) after.</summary>
    static (double a, double b, double miss) Solve(V3 r, V3 v, double m, double cda, double a0, double b0, double bias = 0)
    {
        V3 n = M.Nrm(M.Cross(r, v)), back = -M.Nrm(v); double a = a0, b = b0, miss = double.MaxValue;
        (double al, double cr, bool hit) F(double da, double db) { var (at, _, hit) = Impact(r, v + back * da + n * db, m, cda); var (al, cr) = Miss(at, n, bias); return (al, cr, hit); }
        for (int it = 0; it < 8; it++)
        {
            var f0 = F(a, b); if (!f0.hit) { a += 20; continue; }
            miss = Math.Sqrt(f0.al * f0.al + f0.cr * f0.cr); if (miss < 20) break;
            var fa = F(a + 1, b); var fb = F(a, b + 1);
            double j11 = fa.al - f0.al, j21 = fa.cr - f0.cr, j12 = fb.al - f0.al, j22 = fb.cr - f0.cr, det = j11 * j22 - j12 * j21;
            if (Math.Abs(det) < 1e-9) break;
            double da = (-f0.al * j22 + f0.cr * j12) / det, db = (-f0.cr * j11 + f0.al * j21) / det;
            double k = Math.Min(1, 60 / Math.Max(1e-9, Math.Sqrt(da * da + db * db))); a += da * k; b += db * k;
        }
        return (a, b, miss);
    }

    // ---------- each tick ----------
    public static void Step(double dt)
    {
        if (V == null) return;
        if (!Vessels.All.Contains(V)) { Fail("the vessel is gone"); return; }
        var v = V; Clock += dt; var inf = VesselPhysics.Get(v);
        V3 com = v.ToWorld(v.CoM), vel = v.Vel; double h = Height(), m = v.Mass, cda = CdaTail(v);
        V3 up = M.Nrm(com); double g = VesselPhysics.GravityAt(com).Len;
        State = $"{names[Phase]}  {h / 1000:0.00} KM UP, {vel.Len:0} M/S, THE PAD {Ground(com) / 1000:0.0} KM AWAY";
        {   // the drag learnt: the velocity's change less gravity, over what the model gives, while nothing else pushes (engines and RCS off)
            double rho = Rho(com.Len), model = .5 * rho * vel.Len2 * Math.Max(1, VesselPhysics.Get(v).CdA[3]) / m;
            V3 aNow = (vel - fallVel) * (1 / Math.Max(dt, 1e-6)) - VesselPhysics.GravityAt(com) - v.Ey * (v.Throttle * LaunchAutopilot.MaxThrust(v) / m); // (less its engines' push)
            double offTail = Math.Acos(Math.Clamp(M.Dot(v.Ey, -M.Nrm(vel)), -1, 1));
            if (v.Throttle <= HoldThrottle + .01 && Phase != DeorbitBurn && Phase != LandingBurn && v.Trans.Len2 == 0 && model > .05 && dt > 0 && offTail < 10 * Math.PI / 180) // (only near tail first: what the predictions assume)
            {
                double k = Math.Clamp(M.Dot(aNow, -M.Nrm(vel)) / model, .3, 5), w = Math.Min(1, model * dt * .2); lastK = k;
                double q = .5 * rho * vel.Len2; if (q < Q0 * .8) { kLo += k * w; wLo += w; } else if (q > Q1) { kHi += k * w; wHi += w; } dragW += w; dragK = K(q);
            }
            fallVel = vel; if (dragW > 0) State += $"  DRAG X{dragK:0.00}";
        }
        switch (Phase)
        {
            case Separate:
                {
                    // its RCS alone pushing it off at up to SepSpeed, its attitude held (it went through LaunchAutopilot.Burn, which turned the
                    // ship to fire its main engines and pushed nothing while it turned: it drifted on the undocking's push, a ship docked on a
                    // ring station's axis sideways into the turning band), till it is clear of every vessel's reach round it
                    var o = away; bool there = o != null && Vessels.All.Contains(o); double moved = there ? (com - o.ToWorld(o.CoM) - sepFrom).Len : 0;
                    bool clear = Vessels.All.All(q => q == v || q.Count == 0 || (com - q.BoundsCentre).Len > q.BoundsRadius + v.BoundsRadius + 20 || VesselContacts.OutsideRingOf(q, v));
                    if (there && !leaving && moved > Clear && clear) { leaving = true; Note($"{moved:0} m out: on along the orbit, or it would swing back to it"); }
                    V3 back = -M.Nrm(there ? o.Vel : vel); bool off = leaving && (!there || M.Dot(vel - o.Vel, back) > AlongSpeed - .1);
                    if (!there || off || Clock - PhaseClock > 1200) { Quiet(v); Note($"{moved:0} m from where it undocked, {(clear ? "clear of" : "STILL NEAR")} {o?.Name ?? "it"}"); Go(OrbitLow() > LaunchAutopilot.AirTop ? Deorbit : Coast); return; }
                    v.Throttle = 0; v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3();
                    V3 dv = o.Vel + sepDir * SepSpeed - vel; dv -= sepDir * Math.Min(0, M.Dot(dv, sepDir)); // (never back toward it)
                    if (leaving) dv = back * (AlongSpeed - M.Dot(vel - o.Vel, back));
                    if (dv.Len < .05) v.Trans = new V3(); else { V3 loc = new(M.Dot(dv, v.Ex), M.Dot(dv, v.Ey), M.Dot(dv, v.Ez)); v.Trans = loc / Math.Max(Math.Abs(loc.X), Math.Max(Math.Abs(loc.Y), Math.Abs(loc.Z))); }
                    State = $"{names[Phase]}  {moved:0} M FROM WHERE IT UNDOCKED{(clear ? "" : ", NOT CLEAR YET")}";
                    return;
                }
            case Deorbit:
                {
                    double aimErr = burnIn < 0 || burnIn <= TurnLead + 2 ? LaunchAutopilot.Aim(v, -vel) : 9; if (aimErr == 9) Quiet(v); // (far from the burn: coasting)
                    v.Throttle = 0; v.Trans = new V3();
                    if (Clock < nextSolve) return; nextSolve = Clock + 2;
                    // the touchdown with the planned retrograde burn now: when it has come round to the pad, the burn solved and started
                    var (at, _, hit) = Impact(com, vel - M.Nrm(vel) * DeorbitDv, m, cda);
                    V3 n = M.Nrm(M.Cross(com, vel)); double ahead = hit ? Miss(at, n).along : double.MaxValue;
                    State += $"  BURN IN ABOUT {(hit ? ahead / vel.Len : 0):0} S";
                    burnIn = hit && ahead > 0 ? ahead / vel.Len : hit && ahead < -30000 ? (2 * Math.PI * com.Len + ahead) / vel.Len : -1; // (past it: round again)
                    if (!hit || ahead > 0 || ahead < -30000) return; // (just past it: once round)
                    if (aimErr > .1) { State += "  TURNING TO IT"; return; } // (not turned to it yet: it burns once it is, later in this pass, or the next time round)
                    var s = Solve(com, vel, m, cda, DeorbitDv, 0, Overshoot);
                    if (s.miss > 2000 || s.a < 0) { if (Clock - PhaseClock > 7200) Fail($"no deorbit burn found ({s.miss:0} m off)"); return; }
                    plan = (s.a, s.b); dvLeft = -M.Nrm(vel) * s.a + n * s.b; lastVel = vel; nextSolve = Clock + 1; burnBias = Overshoot; burnDir = M.Nrm(dvLeft);
                    Note($"deorbit: {s.a:0.0} m/s back, {s.b:0.0} m/s across, the touchdown {s.miss:0} m from the pad; {LaunchAutopilot.DvLeft(v):0} m/s in its tanks");
                    burnIn = -1; Go(DeorbitBurn); return;
                }
            case DeorbitBurn:
                {
                    // what the engines gave since the last tick taken off what is left; solved again each second from there (the burn takes a
                    // while: a slow turner, and gravity bends its path meanwhile)
                    dvLeft -= vel - lastVel - VesselPhysics.GravityAt(com) * dt; lastVel = vel;
                    { V3 n0 = M.Nrm(M.Cross(com, vel)), b0 = -M.Nrm(vel); dvLeft = b0 * M.Dot(dvLeft, b0) + n0 * M.Dot(dvLeft, n0); } // (along the track and across it only)
                    if (Clock >= nextSolve && h > LaunchAutopilot.AirTop) // (in the air it burns what it planned: there the solution moves with the drag it meets)
                    {
                        nextSolve = Clock + 1; V3 n = M.Nrm(M.Cross(com, vel)), back = -M.Nrm(vel);
                        bool air = h < LaunchAutopilot.AirTop;
                        var s = Solve(com, vel, m, cda, M.Dot(dvLeft, back), M.Dot(dvLeft, n), burnBias);
                        if (s.miss < 5000) dvLeft = back * (air ? Math.Max(0, s.a) : s.a) + n * s.b;
                    }
                }
                if (M.Dot(dvLeft, burnDir) < .2 || !LaunchAutopilot.Burn(v, dvLeft, .2) || Clock - PhaseClock > 600) // (done once the way it planned is used up: drag in the air can take it past)
                {
                    Quiet(v); var (at, t, _) = Impact(com, vel, m, cda); var (al, cr) = Miss(at, M.Nrm(M.Cross(com, vel)));
                    Note($"burnt: the touchdown in {t:0} s, {al:0} m short and {cr:0} m across; {LaunchAutopilot.DvLeft(v):0} m/s left"); Go(Coast);
                }
                return;
            case Coast:
                {
                    if (h > LaunchAutopilot.AirTop + 2000 && Clock >= nextSolve && OrbitLow() > LaunchAutopilot.AirTop)
                    {   // a burn that left it in orbit (it came round too late to it): the deorbit point again
                        Note("still in orbit: waiting for the deorbit point again"); burnIn = -1; Go(Deorbit); return;
                    }
                    // corrections: above the air and high in it, each a burn to what puts the touchdown on the pad
                    double[] at = { LaunchAutopilot.AirTop + 1000, 40000, 25000, 15000 }, aim = { Overshoot, 600, 400, 250 }; // (each aims a little long: the next brakes)
                    if (corrections < at.Length && h < at[corrections] && Clock >= nextSolve)
                    {
                        nextSolve = Clock + 1;
                        bool air = h < LaunchAutopilot.AirTop; double bias = aim[corrections]; var s = Solve(com, vel, m, cda, 0, 0, bias); corrections++;
                        if (s.miss >= 3000) { Note($"correction {corrections} at {h / 1000:0.0} km: none found ({s.miss / 1000:0.0} km off)"); return; }
                        if (air && s.a < 0) { Note($"correction {corrections} at {h / 1000:0.0} km: it would come down {-s.a:0} m/s short (no burning forward in the air: the landing burn flies it over)"); return; }
                        if (air && Math.Sqrt(s.a * s.a + s.b * s.b) > 250) { Note($"correction {corrections} at {h / 1000:0.0} km: {s.a:0} m/s is too much in the air"); return; }
                        var (pa0, _, _) = Impact(com, vel, m, cda); var (al0, cr0) = Miss(pa0, M.Nrm(M.Cross(com, vel)), bias);
                        if (Math.Sqrt(al0 * al0 + cr0 * cr0) > 300 && Math.Sqrt(s.a * s.a + s.b * s.b) > .3)
                        {
                            V3 n = M.Nrm(M.Cross(com, vel)); dvLeft = -M.Nrm(vel) * s.a + n * s.b; lastVel = vel; burnBias = bias; burnDir = M.Nrm(dvLeft);
                            Note($"correction {corrections} at {h / 1000:0.0} km: {s.a:0.0} m/s back, {s.b:0.0} m/s across (touchdown {s.miss:0} m off after)");
                            plan = (s.a, s.b); Go(DeorbitBurn); return;
                        }
                        Note($"correction {corrections} at {h / 1000:0.0} km: none needed");
                    }
                    if (Debug && Clock >= dbgAt) { dbgAt = Clock + 5; var (pa, pt, _) = Impact(com, vel, m, cda); var (al, cr) = Miss(pa, M.Nrm(M.Cross(com, vel)));
                        double qd = .5 * Rho(com.Len) * vel.Len2;
                        Note($"debug {h / 1000:0.0} km {vel.Len:0} m/s q {qd:0} Pa k(q) {K(qd):0.00} kNow {lastK:0.00}: touchdown {al:0} m short in {pt:0} s, off its tail {Math.Acos(Math.Clamp(M.Dot(v.Ey, -M.Nrm(vel)), -1, 1)) * 180 / Math.PI:0.0} deg, spin {v.AngVel.Len:0.000}"); }
                    if (h < 12000 && corrections >= at.Length) { Go(Descent); SetHold(v, SeaLevelOnly(v)); return; } // (the engines it lands on, from here)
                    Hold(v, vel, com); v.Trans = new V3(); return;
                }
            case Descent:
            case LandingBurn:
                {
                    double F = LaunchAutopilot.MaxThrust(v); if (F <= 0 && v.Engines.Count == 0) { VesselSplit.Stage(v); F = LaunchAutopilot.MaxThrust(v); }
                    double A = F / m;
                    V3 b = Bottom(v), rel = b - PadTop; double hh = M.Dot(rel, PadUp); V3 off = rel - PadUp * hh;
                    if (off.Len > 1000) hh = b.Len - PadTop.Len; // (far from the pad: over the planet's round)
                    double vz = M.Dot(vel, PadUp); V3 vh = vel - PadUp * vz;
                    still = vel.Len < .3 ? still + dt : 0;
                    if (hh < .35 || still > 3 && Clock - PhaseClock > 5)
                    {
                        Quiet(v); Note($"touched down {off.Len:0.0} m from the pad's middle at {vel.Len:0.0} m/s; {LaunchAutopilot.DvLeft(v):0} m/s left, {Mass.Text(m)}");
                        double tilt = Math.Acos(Math.Clamp(M.Dot(v.Ey, PadUp), -1, 1)) * 180 / Math.PI;
                        if (tilt > 30) { Fail($"came down and tipped over ({tilt:0} degrees), {off.Len:0} m from the pad"); return; }
                        if (off.Len > 100 || vel.Len > 6) { Fail(off.Len > 100 ? $"came down {off.Len / 1000:0.0} km from the pad" : $"hit the ground at {vel.Len:0} m/s"); return; }
                        Go(Landed); V = null; State = names[Landed]; return;
                    }
                    // zero-effort-miss guidance: the push (over gravity) that brings its bottom onto the pad's top at the touchdown speed in the
                    // time left (tgo: as if braking evenly from its fall to that speed), planned again every step (the drag it leaves out helps)
                    V3 gv = VesselPhysics.GravityAt(com); double tgo = Math.Clamp(2 * Math.Max(0, hh) / Math.Max(1, -vz + TouchSpeed), .5, 120);
                    double reach = .25 * A * Math.Sin((hh > 600 ? 40 : 25) * Math.PI / 180) * tgo * tgo; // (how far it can still move sideways and stop)
                    V3 goal = off.Len < reach || hh > 2000 ? PadTop : PadTop + off; // (out of reach this low: it stops its drift and comes down where it is)
                    V3 zem = goal - (b + vel * tgo + gv * (tgo * tgo / 2)), zev = PadUp * -TouchSpeed - (vel + gv * tgo);
                    V3 aCmd = zem * (6 / (tgo * tgo)) - zev * (2 / tgo);
                    if (hh < 12 && vh.Len < 3) { V3 vhh = vh; aCmd = PadUp * ((-(TouchSpeed + Math.Max(0, hh) * .15) - vz) / .8 + g) - vhh * .5 - off * (off.Len < 30 ? .05 : 0); } // (the last metres: straight down, slowly)
                    if (Phase == Descent)
                    {
                        Hold(v, vel, com);
                        State += $"  BRAKING NOW WOULD STOP IT {StopHeight(com, vel, m, cda, A * IgniteShare, hh):0} M UP";
                        if (A < g * 1.05) { if (hh < 3000) Fail($"too heavy to land: thrust {A / g:0.00} g"); return; }
                        double stopAt = StopHeight(com, vel, m, cda, A * IgniteShare, hh); // (lit when braking at the planned share, the air helping, stops it just over the pad)
                        // (coming down far off: lit earlier, time to fly over)
                        if (Clock >= nextSolve) { nextSolve = Clock + .5; var (pa, _, phit) = Impact(com, vel, m, cda); V3 po = pa - PadTop; missAt = phit ? (po - PadUp * M.Dot(po, PadUp)).Len : 0; }
                        // the sideways flight to the pad takes 2 sqrt(miss / a) at a sideways push a (tipped 27 degrees); the burn lasts about its
                        // speed over its braking: lit that much earlier, with propellant to spare (DvLeft counts vacuum Isp: a margin)
                        double tNeed = 2 * Math.Sqrt(missAt / Math.Max(.5, .45 * A)), tBurn = vel.Len / Math.Max(1, A * IgniteShare - g);
                        double early = LaunchAutopilot.DvLeft(v) > 900 ? Math.Max(0, tNeed - tBurn) * -vz : 0;
                        if (stopAt < 40 + vel.Len * .3 + early || hh < 300) { Note($"landing burn at {hh:0} m, {vel.Len:0} m/s ({-vz:0} down, {vh.Len:0} across), {off.Len:0} m off, {tgo:0} s to go; thrust {A / g:0.00} g"); Go(LandingBurn); int legs = LandingLegBehavior.SetAll(v, true); if (legs > 0) { bottomY = v.SMinY; Note($"{legs} landing legs out"); } }
                        return;
                    }
                    // never pushing down (it falls instead), tipped at most 40 degrees from the pad's up high up, 15 near the ground
                    double tipMax = hh > 600 ? 40 : hh > 60 ? 25 : 10;
                    double tan = Math.Tan(tipMax * Math.PI / 180), av = Math.Max(.05, M.Dot(aCmd, PadUp)); V3 ah = aCmd - PadUp * M.Dot(aCmd, PadUp);
                    if (ah.Len > av * tan) ah = ah * (av * tan / ah.Len); aCmd = PadUp * av + ah;
                    if (aCmd.Len > A) aCmd = aCmd * (A / aCmd.Len);
                    double ang = LaunchAutopilot.Aim(v, aCmd);
                    // (never quite off while it falls: only lit engines' gimbals can turn a big ship; its reaction wheels are far too weak)
                    double thr = aCmd.Len / Math.Max(A, 1e-6), floor = hh > 20 && vz < -3 ? .12 : 0;
                    v.Throttle = Math.Clamp(Math.Max(floor, ang < .35 ? thr : ang < .8 ? thr * .5 : 0), 0, 1);
                    if (v.Throttle > 0 && v.Engines.Count == 0) VesselSplit.Stage(v);
                    if (BurnDbg && (dbgN++ % 5) == 0) Console.WriteLine($"LANDBURN {Clock:0.0} h {hh:0} down {-vz:0.0} across {vh.Len:0.0} off {off.Len:0} tgo {tgo:0.0} want {aCmd.Len:0.0} A {A:0.0} tip {Math.Acos(Math.Clamp(M.Dot(M.Nrm(aCmd), PadUp), -1, 1)) * 57.3:0} ang {ang * 57.3:0.0} spin {v.AngVel.Len * 57.3:0.0} thr {v.Throttle:0.00} goal {(goal - PadTop).Len:0}");
                    State += $"  {hh:0} M OVER THE PAD, {-vz:0.0} M/S DOWN, {off.Len:0.0} M OFF, {tgo:0} S TO GO";
                    if (LaunchAutopilot.DvLeft(v) < 1 && still == 0) Fail($"out of propellant {hh:0} m up");
                    return;
                }
        }
    }

    /// <summary>How high over the pad it would stop falling if it braked now at accel a (m/s^2, against its velocity) with the air's drag.</summary>
    static double StopHeight(V3 r, V3 v, double m, double cda, double a, double hh)
    {
        double t = 0; V3 r0 = r;
        while (t < 200)
        {
            double s = v.Len; if (s < 3 || M.Dot(v, M.Nrm(r)) > 0) break;
            double qq = .5 * Rho(r.Len) * s * s;
            V3 acc = Acc(r, v, m, cda) - v * (a / s) + (qq > QHold ? v * (HoldN(r.Len) / (m * s)) : new V3()); // (the hold's push is in Acc: braking replaces it)
            double dt = Math.Clamp(s / Math.Max(1, acc.Len) * .02, .01, .5); v += acc * dt; r += v * dt; t += dt;
        }
        return hh + (r.Len - r0.Len);
    }
    /// <summary>Tail first; in the thick air on its sea-level engines at HoldThrottle (see QHold).</summary>
    static void Hold(Vessel v, V3 vel, V3 com)
    {
        LaunchAutopilot.Aim(v, -vel); double q = .5 * Rho(com.Len) * vel.Len2;
        if (q > QHold && holdN > 0) { if (!holding) { holding = true; SetHold(v, SeaLevelOnly(v)); Note($"holding itself tail first on its engines at {HoldThrottle * 100:0} % ({q / 1000:0.0} kPa)"); } v.Throttle = HoldThrottle; }
        else v.Throttle = 0;
    }
    /// <summary>The hold's push (holdN at sea level, holdVac in a vacuum): its sea-level engines' alone, or all its lit engines'.</summary>
    static void SetHold(Vessel v, bool seaOnly)
    {
        var inf = VesselPhysics.Get(v); var lit = inf.Engines.Where(e => !e.D.Rcs && (v.Engines.Contains(e.Key) || v.Engines.Count == 0) && (!seaOnly || e.D.IspSea >= .8 * e.D.IspVac)).ToList();
        holdN = HoldThrottle * lit.Sum(e => e.D.Thrust(1.01325)); holdVac = HoldThrottle * lit.Sum(e => e.D.Thrust(0));
    }
    /// <summary>The push of its sea-level engines (those made for the air) at sea level, N.</summary>
    static double SeaThrust(Vessel v, double bar = 1.01325)
    {
        var inf = VesselPhysics.Get(v); return inf.Engines.Where(e => !e.D.Rcs && e.D.IspSea >= .8 * e.D.IspVac).Sum(e => e.D.Thrust(bar));
    }
    /// <summary>For the landing burn: only its engines made for the air stay lit (a vacuum engine's Isp at sea level is far below theirs:
    /// the Raptor Vacuum-like one's 220 s against 327), if they can hold it up.</summary>
    static bool SeaLevelOnly(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var vac = inf.Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key) && e.D.IspSea < .8 * e.D.IspVac).Select(e => e.Key).ToList();
        double seaThrust = inf.Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key) && !vac.Contains(e.Key)).Sum(e => e.D.Thrust(1.01325));
        if (vac.Count == 0) return true;
        if (seaThrust < v.Mass * 9.81 * 2) return false;
        foreach (long k in vac) v.Engines.Remove(k);
        Note($"on its {inf.Engines.Count(e => v.Engines.Contains(e.Key) && !e.D.Rcs)} sea-level engines from here ({seaThrust / (v.Mass * 9.81):0.00} g; {vac.Count} vacuum engines off)");
        return true;
    }
    /// <summary>HUD line while it flies.</summary>
    public static string HudLine() => V == null && Phase == Failed && Log.Count > 0 ? "\nLANDING AUTOPILOT " + State : V == null ? null : $"\nLANDING AUTOPILOT ({V.Name.ToUpperInvariant()}): {State}";
}
