using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The launch autopilot: flies an uncrewed rocket from its pad to a target vessel in a circular orbit and docks with it, with nothing but
/// the controls a pilot has (throttle, staging, steering torque, RCS translation). The planet does not turn, so a pad in the target's orbit
/// plane launches straight into that plane. The program:
/// <list type="number">
/// <item>Pad: waits for the launch window, the moment the target leads the pad by the angle that ends the ascent a little behind the
/// point a Hohmann transfer must start from (<see cref="LaunchLead"/>).</item>
/// <item>Ascent: straight up, then a gravity turn (the tilt from vertical grows with height) toward the orbit's direction, acceleration
/// held to 2.5 g; a stage whose engines have burnt out is dropped and the next one lit; engines off once the apoapsis is at the parking
/// height (<see cref="ParkAlt"/>).</item>
/// <item>Coast to the apoapsis, then circularise: burn along the velocity change to a circular orbit there.</item>
/// <item>Phasing: the lower parking orbit is faster, so the rocket catches up with the target until it trails it by the Hohmann angle;
/// then the transfer burn.</item>
/// <item>Rendezvous: from near the transfer's apoapsis, Clohessy-Wiltshire targeting: the velocity that reaches a point
/// <see cref="Standoff"/> m out from the target's free docking port in T seconds (T shrinking as it gets closer), burnt with the main
/// engine (large changes) or RCS (small ones), planned again every time T runs low; at the point the relative velocity is nulled.</item>
/// <item>Docking: <see cref="VesselDocking.StartAssist"/> flies the last metres; done when the two have joined.</item>
/// </list>
/// </summary>
public static class LaunchAutopilot
{
    public const int Pad = 0, Ascent = 1, ToApo = 2, Circularise = 3, Phasing = 4, Transfer = 5, Rendezvous = 6, Stop = 7, Docking = 8, Done = 9, Failed = 10;
    static readonly string[] names = { "WAITING FOR THE LAUNCH WINDOW", "ASCENT", "COASTING TO APOAPSIS", "CIRCULARISING", "PHASING", "TRANSFER", "RENDEZVOUS", "STOPPING AT THE STANDOFF POINT", "DOCKING", "DOCKED", "FAILED" };
    public static Vessel V, Target; public static int Phase; public static double Clock, PhaseClock;
    public static string State = ""; public static readonly List<string> Log = new();
    /// <summary>Parking orbit height (m); the rendezvous standoff from the port (m); where the transfer aims behind the target (m).</summary>
    public const double ParkAlt = 72000, Standoff = 150, ArriveBehind = 3000, MaxAccel = 25;
    /// <summary>Measured for the demo rocket: how much the target's lead grows from liftoff to the parking orbit (rad; the target flies
    /// on while the rocket climbs and turns); how much farther ahead than the transfer needs it should be in the parking orbit (rad): a
    /// rocket slowed by cargo reaches the orbit with the target about 0.05 rad less far ahead (3 t: 6.5 deg, empty 9.4), so the margin
    /// covers loads up to the payload limit (about 4 minutes of phasing empty).</summary>
    public const double Margin = .075; public static double AscentDrift = .637;
    /// <summary>The climb (tuned in headless missions, VESSELS.md section 17): straight up to TurnFrom, then the tilt from vertical grows
    /// as ((alt - TurnFrom) / (TurnTo - TurnFrom))^0.7 to TurnTilt at TurnTo; above, a closed loop. The demo rocket is short and wide
    /// (3 x 3 m for 21 t), so the air brakes it hard: climbing steeply out of it first and turning late saves about 900 m/s.</summary>
    public const double TurnFrom = 600;
    public static double TurnTo = 40000, TurnTilt = 40, MaxQ = 30000;
    /// <summary>The climb for a rocket by how hard the air brakes it: its mass over its drag area along its axis (kg/m^2). The small demo
    /// rocket (about 2,000) climbs steeply and turns late (above); a heavy one (the 9 m hull rocket: about 18,000) loses little to the air,
    /// so it turns early and flat and builds its speed along the orbit while it climbs (tuned in headless missions, VESSELS.md section 20).</summary>
    public static void ClimbFor(Vessel v)
    {
        var inf0 = VesselPhysics.Get(v); if (inf0.FuelPorts.Count > 0) TankPortBehavior.Lumps(v, inf0.FuelPorts.Select(p => (p.x, p.y, p.z))); // (a hull's tanks' liquid: asleep on the pad its mass isn't brought up to date)
        double cda = Math.Max(1e-3, VesselPhysics.Get(v).CdA[2]), beta = v.Mass / cda; // (along its up: the nose first)
        if (beta < 6000) { TurnTo = 40000; TurnTilt = 40; MaxQ = 30000; AscentDrift = .637; Direct = false; } else { TurnTo = HeavyTurnTo; TurnTilt = HeavyTurnTilt; MaxQ = HeavyMaxQ; AscentDrift = HeavyDrift; Direct = true; }
        if (Environment.GetEnvironmentVariable("CP_CLIMB") is string cl && cl.Split(',') is { Length: 3 } c)
        { var ci = System.Globalization.CultureInfo.InvariantCulture; TurnTo = double.Parse(c[0], ci); TurnTilt = double.Parse(c[1], ci); MaxQ = double.Parse(c[2], ci); }
        Beta = beta;
    }
    /// <summary>The heavy climb; how much the target's lead grows from liftoff to the parking orbit with it (rad, measured with the hull rocket).</summary>
    public const double HeavyTurnTo = 30000, HeavyTurnTilt = 55, HeavyMaxQ = 40000, HeavyDrift = .22; public static double Beta;
    /// <summary>Straight into orbit (the heavy climb): the engines burn on, steered by their gimbals, until the orbit's lowest point is out
    /// of the air, not only its highest at the parking height. A big rocket's reaction wheels turn it so slowly that a coast up from 40 km
    /// left it pointing up when the circularising burn was due: it fell back.</summary>
    public static bool Direct;
    static double airTop = -1;
    /// <summary>Where the air ends (m up): its density 0 from there.</summary>
    public static double AirTop { get { if (airTop < 0) { double h = 20000; while (h < 400000 && Atmosphere.Outside(R + h).Density > 0) h += 250; airTop = h; } return airTop; } }
    static int podX, podY, podZ, podId, dockCount; static double arriveAt = double.NaN;
    static double Mu => VesselPhysics.RailMu;
    static double calm; // seconds before the program next has to act (waiting, coasting), else 0
    /// <summary>The longest game-time step the autopilot may be ticked with: 0.1 s while it flies, up to a second (never more than half the
    /// wait) while it only waits.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : calm > 10 ? Math.Min(1, calm / 4) : .1;

    /// <summary>G seated in a pod: the mission to the nearest vessel in orbit with a free docking port like the rocket's, from the pad (on
    /// the ground, at rest). why: what it does now, or why it can't.</summary>
    public static bool StartFromPod(Vessel rocket, out string why)
    {
        why = null;
        var mine = VesselDocking.Ports(rocket).FirstOrDefault(); if (mine == null) { why = "this vessel has no docking port or docking hatch"; return false; }
        V3 r = rocket.ToWorld(rocket.CoM); double alt = r.Len - R;
        if (!rocket.Asleep && rocket.Vel.Len > 1 || alt > 5000) { why = "it starts on the launch pad, standing still"; return false; }
        Vessel best = null; double bd = double.MaxValue;
        foreach (var o in Vessels.All)
        {
            if (o == rocket || Bearings.IsRing(o)) continue;
            double oa = o.ToWorld(o.CoM).Len - R; if (oa < ParkAlt + 1000) continue; // (in orbit above the parking orbit)
            if (!VesselDocking.Ports(o).Any(q => q.Size == mine.Size && !VesselDocking.Docked(o, q.X, q.Y, q.Z, q.N))) continue;
            double d = (o.ToWorld(o.CoM) - r).Len; if (d < bd) { bd = d; best = o; }
        }
        if (best == null) { why = $"no vessel in orbit with a free {mine.Size} x {mine.Size} docking port"; return false; }
        if (!Start(rocket, best)) { why = "this vessel has no command pod"; return false; }
        why = $"Launch autopilot to {best.Name}: it waits on the pad for the launch window, flies up and docks (time warp: . and , ; G: off)"; return true;
    }

    public static bool Start(Vessel rocket, Vessel target)
    {
        var pod = VesselPhysics.Get(rocket).Pod; if (pod == null || target == null) return false;
        (podX, podY, podZ) = pod.Value; podId = rocket.Get(podX, podY, podZ);
        V = rocket; Target = target; Clock = 0; Log.Clear(); Go(Pad); arriveAt = double.NaN; ClimbFor(rocket);
        Note($"climb: tilt {TurnTilt:0} deg by {TurnTo / 1000:0} km, at most {MaxQ / 1000:0} kPa (mass over drag area {Beta:0} kg/m2)");
        rocket.Sas = true; rocket.HoldSpin = false; rocket.RcsTurn = new V3(); return true;
    }
    /// <summary>The mission for the world save (null when none is flying): the two vessels' ids, the phase, the clocks, the pod's cell.</summary>
    public static JsonObject Save() => V == null || Target == null ? null : new JsonObject
    {
        ["vessel"] = V.Id, ["target"] = Target.Id, ["phase"] = Phase, ["clock"] = Clock, ["phase_clock"] = PhaseClock,
        ["arrive_at"] = double.IsNaN(arriveAt) ? null : arriveAt, ["pod"] = new JsonArray(podX, podY, podZ), ["climb"] = new JsonArray(TurnTo, TurnTilt, MaxQ, AscentDrift, Direct ? 1 : 0),
    };
    /// <summary>After the vessels are loaded: the saved mission flies on (a docking phase starts its docking autopilot again).</summary>
    public static void Load(JsonObject j)
    {
        V = null; Target = null; State = ""; Log.Clear(); Phase = Pad;
        if (j == null) return;
        var v = Vessels.All.FirstOrDefault(o => o.Id == (int)j["vessel"]); var t = Vessels.All.FirstOrDefault(o => o.Id == (int)j["target"]);
        if (v == null || t == null || j["pod"] is not JsonArray pa) return;
        (podX, podY, podZ) = ((int)pa[0], (int)pa[1], (int)pa[2]); podId = v.Get(podX, podY, podZ); if (podId == 0) return;
        V = v; Target = t; Phase = (int)j["phase"]; Clock = (double)j["clock"]; PhaseClock = (double)j["phase_clock"];
        arriveAt = j["arrive_at"] is JsonNode aa ? (double)aa : double.NaN; dockCount = Vessels.All.Count;
        if (j["climb"] is JsonArray cj && cj.Count >= 4) { TurnTo = (double)cj[0]; TurnTilt = (double)cj[1]; MaxQ = (double)cj[2]; AscentDrift = (double)cj[3]; Direct = cj.Count > 4 && (double)cj[4] > .5; } else { TurnTo = 40000; TurnTilt = 40; MaxQ = 30000; AscentDrift = .637; Direct = false; }
        if (Phase is Done or Failed) V = null;
    }
    public static void Abort() { if (V != null) Quiet(V); if (VesselDocking.Assist == V) VesselDocking.StopAssist(); V = null; State = ""; }
    static void Go(int p) { Phase = p; PhaseClock = Clock; Note(names[p]); }
    static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Program.PlayLaunch != null) Console.WriteLine("AUTOPILOT " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }

    // ---------- orbits ----------
    /// <summary>The angle (rad) from a to b about the axis h, -pi..pi: positive when b is ahead.</summary>
    public static double Ahead(V3 a, V3 b, V3 h) => Math.Atan2(M.Dot(M.Cross(a, b), h), M.Dot(a, b));
    static double HohmannTime(double r1, double r2) { double a = (r1 + r2) / 2; return Math.PI * Math.Sqrt(a * a * a / Mu); }
    /// <summary>How far the target must lead when a Hohmann transfer from radius r1 to its radius r2 starts (to arrive ArriveBehind m behind it).</summary>
    public static double HohmannLead(double r1, double r2) => Math.PI - Math.Sqrt(Mu / (r2 * r2 * r2)) * HohmannTime(r1, r2) + ArriveBehind / r2;
    /// <summary>How far the target must lead the pad at liftoff.</summary>
    public static double LaunchLead(double r2) => LaunchLead(r2, AscentDrift);
    public static double LaunchLead(double r2, double drift) => HohmannLead(R + ParkAlt, r2) - drift + Margin;
    /// <summary>Seconds until the next apoapsis (infinite on an escape path).</summary>
    static double TimeToApo(V3 r, V3 v)
    {
        var (_, e, _, _, per) = Kepler.Shape(r, v, Mu); if (e >= 1 || double.IsInfinity(per)) return double.PositiveInfinity;
        double Vr(double t) { var (rr, vv) = Kepler.Propagate(r, v, Mu, t); return M.Dot(rr, vv); }
        double lo = 0, step = per / 64, f0 = Vr(0);
        for (int i = 1; i <= 64; i++)
        {
            double f1 = Vr(i * step);
            if (f0 > 0 && f1 <= 0) { lo = (i - 1) * step; double hi = i * step; for (int k = 0; k < 30; k++) { double mid = (lo + hi) / 2; if (Vr(mid) > 0) lo = mid; else hi = mid; } return lo; }
            f0 = f1;
        }
        return 0;
    }

    // ---------- steering ----------
    static double GimbalTorque(Vessel v, VesselPhysics.Info inf)
    {
        double bar = Atmosphere.Outside(v.ToWorld(v.CoM).Len).Bar, s = 0;
        foreach (var e in inf.Engines) if (!e.D.Rcs && e.Fire > 0) s += e.D.Thrust(bar) * e.Fire * Math.Sin(e.D.Gimbal * Math.PI / 180) * (e.At - v.CoM).Len;
        return s;
    }
    /// <summary>Turns the nose (local +y) toward dir: a wanted spin that brakes in time (from the torque there is), the torque to reach it.
    /// Returns the angle still to go (rad).</summary>
    static double Aim(Vessel v, V3 dir)
    {
        if (dir.Len2 < 1e-18) { v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); return 0; }
        dir = M.Nrm(dir); V3 f = v.Ey; double ang = Math.Acos(Math.Clamp(M.Dot(f, dir), -1, 1));
        V3 ax = M.Cross(f, dir); ax = ax.Len > 1e-9 ? ax / ax.Len : M.Nrm(M.Cross(f, Math.Abs(f.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0)));
        var inf = VesselPhysics.Get(v); var Iw = VesselPhysics.WorldInertia(v);
        double tq = inf.WheelTorque + GimbalTorque(v, inf); if (tq <= 0) return ang;
        if (ang < .01 && v.AngVel.Len < .003) { v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); return ang; } // there: SAS holds it (and it may coast on rails)
        double alpha = tq / Math.Max(M.Dot(ax, VesselPhysics.Mul(Iw, ax)), 1);
        V3 want = ax * Math.Min(Math.Sqrt(2 * alpha * ang) * .5, .5);
        V3 need = VesselPhysics.Mul(Iw, (want - v.AngVel) * (1 / .3)) * (1 / tq);
        v.Pitch = Math.Clamp(M.Dot(need, v.Ex), -1, 1); v.Roll = Math.Clamp(M.Dot(need, v.Ey), -1, 1); v.Yaw = Math.Clamp(M.Dot(need, v.Ez), -1, 1);
        // a big rocket's reaction wheels turn it slowly: its RCS thrusters help (those whose push is mostly the turn wanted fire), only for a
        // real turn (not the last few hundredths), so they don't fire for ever holding it
        v.RcsTurn = (ang > .03 || v.AngVel.Len > .01) && v.Trans.Len2 == 0 ? new V3(v.Pitch, v.Roll, v.Yaw) : new V3(); // (not while they translate it: the two would fight)
        return ang;
    }
    /// <summary>About how long the vessel takes to turn round (s) with its reaction wheels: a slow turner (a big rocket) plans its approach
    /// gently and keeps its engines pointed for the next braking burn.</summary>
    static double FlipTime(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var Iw = VesselPhysics.WorldInertia(v); V3 a = M.Nrm(M.Cross(v.Ey, Math.Abs(v.Ey.X) < .9 ? new V3(1, 0, 0) : new V3(0, 0, 1)));
        double alpha = Math.Max(1e-6, inf.WheelTorque / Math.Max(1, M.Dot(a, VesselPhysics.Mul(Iw, a)))); return 4 * Math.Sqrt(Math.PI / alpha); // (Aim turns at about half the fastest)
    }
    /// <summary>The velocity change (m/s) the burning engines still have in their tanks (vacuum Isp).</summary>
    public static double DvLeft(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var e = inf.Engines.FirstOrDefault(q => !q.D.Rcs && v.Engines.Contains(q.Key)) ?? inf.Engines.FirstOrDefault(q => !q.D.Rcs);
        if (e == null) return 0;
        double f = inf.Tanks.Where(t => t.Seg == e.Seg && t.Prop == e.D.Fuel).Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0), o = inf.Tanks.Where(t => t.Seg == e.Seg && t.Prop == e.D.Oxidizer).Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0);
        foreach (var (px, py, pz, _) in inf.FuelPorts) // (a hull's tanks: sealed spaces filled at their ports)
        {
            var room = TankPortBehavior.Tank(v.At(px, py, pz)); if (room == null || room.Holds == 0) continue; 
            if (room.Holds == TankPortBehavior.LiquidOf(e.D.Fuel)) f += TankPortBehavior.Kg(room); else if (room.Holds == TankPortBehavior.LiquidOf(e.D.Oxidizer)) o += TankPortBehavior.Kg(room);
        }
        double burnable = Math.Min(f * (1 + e.D.Mix), e.D.Mix > 0 ? o * (1 + e.D.Mix) / e.D.Mix : f);
        return e.D.IspVac * VesselPart.G0 * Math.Log(v.Mass / (v.Mass - burnable));
    }
    static double MaxThrust(Vessel v)
    {
        var inf = VesselPhysics.Get(v); double bar = Atmosphere.Outside(v.ToWorld(v.CoM).Len).Bar;
        return inf.Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key) && !e.Out).Sum(e => e.D.Thrust(bar));
    }
    /// <summary>One tick of a burn of the velocity change dv (world): the nose onto it, then the throttle for about 0.4 s of it (never
    /// more than MaxAccel); RCS for what is too small for the engine. Returns true while there is still something to burn.</summary>
    static bool Burn(Vessel v, V3 dv, double done = .3)
    {
        double d = dv.Len, m = v.Mass;
        if (d < done) { v.Throttle = 0; v.Trans = new V3(); return false; }
        double F = MaxThrust(v), rcs = VesselPhysics.Get(v).Engines.Where(e => e.D.Rcs).Sum(e => e.D.ThrustVac) / 6 / m; // (about what pushes one way)
        if ((d > 1.5 || rcs < .02 && d > Math.Max(done, .5)) && F > 0) // (a heavy ship: its RCS would take minutes over a metre a second)
        {
            v.Trans = new V3(); double ang = Aim(v, dv);
            v.Throttle = ang < .05 ? Math.Min(Math.Min(1, d * m / (F * .4)), MaxAccel * m / F) : 0;
            if (v.Throttle > 0 && v.Engines.Count == 0) VesselSplit.Stage(v);
            return true;
        }
        v.Throttle = 0; V3 loc = new(M.Dot(dv, v.Ex), M.Dot(dv, v.Ey), M.Dot(dv, v.Ez)); loc /= Math.Max(Math.Abs(loc.X), Math.Max(Math.Abs(loc.Y), Math.Abs(loc.Z)));
        v.Trans = loc; return true;
    }

    /// <summary>The target's free docking port that matches the rocket's: its face middle (world) and its outward direction.</summary>
    static (V3 at, V3 n)? PortOf(Vessel t)
    {
        var mine = VesselDocking.Ports(V).FirstOrDefault(); if (mine == null) return null;
        var p = VesselDocking.Ports(t).Where(q => q.Size == mine.Size && !VesselDocking.Docked(t, q.X, q.Y, q.Z, q.N)).OrderBy(q => (q.Face - V.ToWorld(V.CoM)).Len).FirstOrDefault();
        return p == null ? null : (p.Face, t.DirToWorld(p.N));
    }

    // ---------- each tick (before the vessels move) ----------
    public static void Step(double dt)
    {
        if (V == null) return;
        Clock += dt; calm = 0;
        if (!Vessels.All.Contains(V))
        {
            if (Phase == Docking) { Go(Done); Note(VesselDocking.LastMessage ?? "docked"); V = null; State = "DOCKED"; return; }
            var found = Vessels.All.FirstOrDefault(o => o.Get(podX, podY, podZ) == podId); if (found == null) { Go(Failed); Note("the rocket's command pod is gone (broken off or crashed)"); V = null; return; }
            V = found;
        }
        if (!Vessels.All.Contains(Target))
        {
            if (Phase == Docking && VesselDocking.Assist == null) { Target = V; Go(Done); Note(VesselDocking.LastMessage ?? "docked"); V = null; State = "DOCKED"; return; } // (the target came into the rocket's grid: a hull skin keeps its grid)
            Go(Failed); Note("the target is gone"); Abort(); return;
        }
        var v = V; V3 r = v.ToWorld(v.CoM), vel = v.Vel, up = r / r.Len, rt = Target.ToWorld(Target.CoM), vt = Target.Vel;
        V3 h = M.Nrm(M.Cross(rt, vt)), east = M.Nrm(M.Cross(h, up));
        double alt = r.Len - R, r2 = rt.Len, phi = Ahead(r, rt, h);
        var (sa, _, peri, _, _) = Kepler.Shape(r, vel, Mu); double apo = sa > 0 ? 2 * sa - peri : double.PositiveInfinity; // (also on a path straight up)
        string orbit = $"ALT {alt / 1000:0.0} KM  APO {(apo - R) / 1000:0.0} PERI {(peri - R) / 1000:0.0} KM  TARGET {phi * 180 / Math.PI:+0.00;-0.00} DEG AHEAD, {(rt - r).Len / 1000:0.000} KM";
        switch (Phase)
        {
            case Pad:
            {
                ClimbFor(v); // (again each step: a hull's tanks are rooms, which form again a few seconds after loading: till then it weighs as if dry)
                double lead = LaunchLead(r2), wait = (lead - phi) / Math.Sqrt(Mu / (r2 * r2 * r2)); // the target's lead grows as it flies on
                if (wait < 0) wait += 2 * Math.PI / Math.Sqrt(Mu / (r2 * r2 * r2));
                calm = wait;
                State = $"T-{wait:0} S  (LIFTOFF WHEN THE TARGET LEADS BY {lead * 180 / Math.PI:0.00} DEG, NOW {phi * 180 / Math.PI:0.00})";
                if (phi >= lead && phi < lead + .05) { Note($"liftoff: {VesselSplit.Stage(v)} ({Mass.Text(v.Mass)}, mass over drag area {Beta:0} kg/m2: {(Direct ? "the heavy climb" : "the light climb")})"); v.Throttle = 1; v.Asleep = false; Go(Ascent); }
                return;
            }
            case Ascent:
            {
                var inf = VesselPhysics.Get(v);
                var lit = inf.Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key)).ToList();
                if (lit.Count > 0 && lit.All(e => e.Out))
                {
                    string s = VesselSplit.Stage(v); if (s.StartsWith("No more")) { Quiet(v); Note($"out of propellant at {alt / 1000:0.0} km, {vel.Len:0} m/s"); Go(Failed); Abort(); return; }
                    var upper = Vessels.All.FirstOrDefault(o => o.Get(podX, podY, podZ) == podId);
                    if (upper != null && upper != v) { V = v = upper; s += "; " + VesselSplit.Stage(v); }
                    double twr = MaxThrust(v) / (v.Mass * PlanetBody.Gravity(r.Len));
                    Note($"staging at {alt / 1000:0.0} km, {vel.Len:0} m/s: {s}; the next stage {Mass.Text(v.Mass)}, thrust to weight {twr:0.00} here"); return;
                }
                // steeply out of the thick air, a late turn (TurnTilt from vertical by TurnTo), the throttle held to MaxQ of dynamic pressure; above,
                // a climb toward the parking height (the vertical speed wanted falls as it nears it) while the rest of the thrust goes
                // into the orbit's direction; engines off once the apoapsis is at the parking height
                double vs = M.Dot(vel, up), vh = (vel - up * vs).Len, g = PlanetBody.Gravity(r.Len), F = MaxThrust(v), aT = F > 0 ? F / v.Mass : 0;
                double q = .5 * Atmosphere.Outside(r.Len).Density * vel.Len2, maxA = q > MaxQ ? Math.Max(1.3 * g, MaxAccel * MaxQ / q) : MaxAccel;
                double tilt;
                if (alt < TurnTo) tilt = alt < TurnFrom ? 0 : Math.Pow((alt - TurnFrom) / (TurnTo - TurnFrom), .7) * TurnTilt * Math.PI / 180;
                else
                {
                    double vsWant = Math.Clamp((ParkAlt - alt) / 25, 0, 500), aUp = (vsWant - vs) / 8 + g - vh * vh / r.Len;
                    tilt = Math.Acos(Math.Clamp(aT > 0 ? aUp / Math.Min(aT, maxA) : 1, -.4, 1));
                }
                if (Direct && alt >= TurnTo)
                {   // straight into orbit: the thrust that gives the climb wanted (less and less toward the parking height) and the orbit's
                    // speed along it, no more (at full throttle all the rest went along the orbit: it reached escape speed)
                    double vsWant = Math.Clamp((ParkAlt - alt) / 25, 0, 500), vc = Math.Sqrt(Mu / r.Len);
                    V3 acc = up * ((vsWant - vs) / 8 + g - vh * vh / r.Len) + east * ((vc - vh) / 8);
                    double ag = Aim(v, acc); tilt = Math.Acos(Math.Clamp(M.Dot(M.Nrm(acc), up), -1, 1));
                    v.Throttle = F > 0 ? Math.Min(1, Math.Min(acc.Len, maxA) * v.Mass / F) * (ag < .3 ? 1 : .2) : 1; // (a little while it turns: its gimbals steer)
                }
                else
                {
                    Aim(v, up * Math.Cos(tilt) + east * Math.Sin(tilt));
                    v.Throttle = F > 0 ? Math.Min(1, maxA * v.Mass / F) : 1;
                }
                State = $"ASCENT: TILT {tilt * 180 / Math.PI:0} DEG  Q {q / 1000:0.0} KPA  {orbit}";
                if (apo >= R + ParkAlt + 300 && (!Direct || peri >= R + AirTop + 500)) { v.Throttle = 0; Note($"engines off at {alt / 1000:0.0} km, {vel.Len:0} m/s, orbit {(peri - R) / 1000:0.0} x {(apo - R) / 1000:0.0} km"); Go(ToApo); }
                return;
            }
            case ToApo:
            {
                V3 dv = east * Math.Sqrt(Mu / r.Len) - vel; double t = TimeToApo(r, vel), F = MaxThrust(v), burn = F > 0 ? dv.Len * v.Mass / F : 0;
                double air = Atmosphere.Outside(r.Len).Density;
                if (air > 0 && apo < R + ParkAlt) { double ag = Aim(v, vel); v.Throttle = ag < .15 ? Math.Min(1, 2 * v.Mass / Math.Max(1, MaxThrust(v))) : 0; } // the air ate some: top it up (at 2 m/s^2, along the way it flies)
                else { v.Throttle = 0; Aim(v, dv); }
                State = $"COAST: APOAPSIS IN {t:0} S  {orbit}";
                if (air == 0 && t < burn / 2 + 1) Go(Circularise);
                return;
            }
            case Circularise:
            {
                V3 dv = east * Math.Sqrt(Mu / r.Len) - vel; State = $"CIRCULARISE: {dv.Len:0.0} M/S TO GO  {orbit}";
                var lit = VesselPhysics.Get(v).Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key)).ToList();
                if (dv.Len > 1.5 && lit.Count > 0 && lit.All(e => e.Out)) // the tanks ran dry short of the orbit (too much cargo): it falls back
                { Quiet(v); Note($"out of propellant {dv.Len:0} m/s short of the parking orbit ({(peri - R) / 1000:0.0} x {(apo - R) / 1000:0.0} km): too heavy for this rocket"); Go(Failed); Abort(); return; }
                if (!Burn(v, dv)) { Quiet(v); Note($"parking orbit {(peri - R) / 1000:0.0} x {(apo - R) / 1000:0.0} km, target {phi * 180 / Math.PI:0.00} deg ahead, {DvLeft(v):0} m/s left"); Go(Phasing); }
                return;
            }
            case Phasing:
            {
                double need = HohmannLead(r.Len, r2), n1 = Math.Sqrt(Mu / Math.Pow(r.Len, 3)), n2 = Math.Sqrt(Mu / (r2 * r2 * r2));
                double gap = phi - need; if (gap < -.01) gap += 2 * Math.PI;
                double a = (r.Len + r2) / 2; V3 dv = east * Math.Sqrt(Mu * (2 / r.Len - 1 / a)) - vel;
                State = $"PHASING: TRANSFER BURN IN {gap / Math.Max(n1 - n2, 1e-9):0} S (TARGET {phi * 180 / Math.PI:0.00} DEG AHEAD, NEEDS {need * 180 / Math.PI:0.00})  {orbit}";
                Quiet(v); if (Aim(v, dv) < .01 && v.AngVel.Len < .003) calm = gap / Math.Max(n1 - n2, 1e-9);
                if (gap <= 0) { Note($"transfer burn: {dv.Len:0.0} m/s, target {phi * 180 / Math.PI:0.00} deg ahead"); Go(Transfer); arriveAt = Clock + HohmannTime(r.Len, r2); }
                return;
            }
            case Transfer:
            {
                double a = (R + ParkAlt + r2) / 2;
                if (Clock - PhaseClock < 120 && apo < r2 - 20) { V3 dv = east * Math.Sqrt(Mu * (2 / r.Len - 1 / a)) - vel; if (Burn(v, dv)) { State = $"TRANSFER BURN: {dv.Len:0.0} M/S TO GO  {orbit}"; return; } }
                Quiet(v); var port = PortOf(Target); if (port != null) Aim(v, -port.Value.n);
                double t = TimeToApo(r, vel); if (Clock - PhaseClock > 30 && v.AngVel.Len < .003) calm = Math.Min(t - 120, ((rt - r).Len - 8000) / Math.Max((vel - vt).Len, 1));
                State = $"TRANSFER: APOAPSIS IN {t:0} S  {orbit}";
                if (t < 120 || (rt - r).Len < 8000) { Note($"rendezvous from {(rt - r).Len / 1000:0.00} km"); arriveAt = double.NaN; Go(Rendezvous); }
                return;
            }
            case Rendezvous: case Stop:
            {
                var port = PortOf(Target); if (port == null) { Go(Failed); Note("no free docking port on the target"); Abort(); return; }
                V3 P = port.Value.at + port.Value.n * Standoff, rho = r - P, vrel = vel - vt;
                var lit = VesselPhysics.Get(v).Engines.Where(e => !e.D.Rcs && v.Engines.Contains(e.Key)).ToList();
                if (vrel.Len > 3 && lit.Count > 0 && lit.All(e => e.Out)) // dry with more to cancel than the RCS thrusters can: it would drift on for ever
                { Quiet(v); Note($"out of propellant {rho.Len / 1000:0.0} km from the target, still {vrel.Len:0} m/s off its speed: too heavy for this rocket"); Go(Failed); Abort(); return; }
                bool slow = FlipTime(v) > 30;
                if (Phase == Stop && rho.Len > 300 && vrel.Len < 1) { Note($"stopped {rho.Len:0} m from the standoff point: back to it"); arriveAt = double.NaN; Go(Rendezvous); return; } // (overshot)
                if (Phase == Stop || rho.Len < 40)
                {
                    if (Phase != Stop) Go(Stop);
                    State = $"STOPPING: {vrel.Len:0.00} M/S, {rho.Len:0} M FROM THE STANDOFF POINT";
                    if (Burn(v, -vrel, .05)) { if (v.Throttle == 0 && v.Trans.Len2 > 0) Aim(v, -port.Value.n); return; }
                    Quiet(v); dockCount = Vessels.All.Count;
                    if (!VesselDocking.StartAssist(v)) { Go(Failed); Note("the docking autopilot found no port"); Abort(); return; }
                    Note($"at the standoff point ({(r - port.Value.at).Len:0} m from the port): the docking autopilot takes over"); Go(Docking); return;
                }
                // the plan: arrive at the standoff point at arriveAt (planned again when it runs low)
                double tl = arriveAt - Clock;
                double flip = slow ? FlipTime(v) : 0;
                if (double.IsNaN(arriveAt) || tl < (slow ? Math.Max(12, flip / 2) : 12))
                {
                    double d = rho.Len; tl = slow ? Math.Clamp(d / (1 + d / 300), Math.Max(60, 1.2 * flip), 1800) : Math.Clamp(d / (2 + d / 150), 40, 900); arriveAt = Clock + tl;
                    Note($"plan: {d:0} m to the standoff point in {tl:0} s");
                }
                V3 x = rt / r2, z = h, y = M.Cross(z, x); double n = Math.Sqrt(Mu / (r2 * r2 * r2));
                V3 w = z * n, rr = rho, vv = vrel - M.Cross(w, rho); // relative position and velocity in the target's turning frame
                double x0 = M.Dot(rr, x), y0 = M.Dot(rr, y), z0 = M.Dot(rr, z), c = Math.Cos(n * tl), s = Math.Sin(n * tl), nt = n * tl;
                // Clohessy-Wiltshire: r(t) = Frr r0 + Frv v0 = 0  ->  v0
                double a11 = s / n, a12 = 2 * (1 - c) / n, a21 = -2 * (1 - c) / n, a22 = (4 * s - 3 * nt) / n;
                double b1 = -(4 - 3 * c) * x0, b2 = -(6 * (s - nt) * x0 + y0), det = a11 * a22 - a12 * a21;
                double vx = (b1 * a22 - a12 * b2) / det, vy = (a11 * b2 - a21 * b1) / det, vz = Math.Abs(s) > 1e-6 ? -c * z0 * n / s : 0;
                V3 want = x * vx + y * vy + z * vz, dvw = want - (x * M.Dot(vv, x) + y * M.Dot(vv, y) + z * M.Dot(vv, z));
                State = $"RENDEZVOUS: {rho.Len:0} M TO THE STANDOFF POINT, ARRIVING IN {tl:0} S, CLOSING {vrel.Len:0.0} M/S, BURN {dvw.Len:0.00} M/S";
                V3 face = slow && vrel.Len > 1 ? -vrel : -port.Value.n; // (a slow turner keeps its engines toward where it goes: ready to brake)
                if (!Burn(v, dvw, .1)) { Quiet(v); Aim(v, face); }
                else if (v.Throttle == 0 && v.Trans.Len2 > 0) Aim(v, face);
                return;
            }
            case Docking:
                State = VesselDocking.AssistState;
                if (VesselDocking.Assist == null && Vessels.All.Contains(v) && Vessels.All.Count >= dockCount)
                {
                    if (Clock - PhaseClock > 5 && !VesselDocking.StartAssist(v)) { Go(Failed); Note("the docking autopilot gave up"); Abort(); }
                }
                return;
        }
    }

    public static string HudLine() => V == null && Phase == Failed && Log.Count > 0 ? "\nLAUNCH AUTOPILOT FAILED: " + FailReason() : V == null && Phase != Done ? null : $"\nLAUNCH AUTOPILOT ({V?.Name.ToUpperInvariant() ?? "DONE"}): {names[Phase]}  {State}  (M: {(Watching ? "BACK" : "WATCH")})";

    /// <summary>Why the mission stopped: the last notes after the FAILED one, upper case for the HUD.</summary>
    static string FailReason()
    {
        int i = Log.FindLastIndex(l => l.EndsWith(names[Failed], StringComparison.Ordinal));
        var after = Log.Skip(i + 1).Concat(i > 0 ? new[] { Log[i - 1] } : Array.Empty<string>()).Take(1).ToList();
        return after.Count == 0 ? "" : after[0][(after[0].IndexOf(" s  ", StringComparison.Ordinal) + 4)..].ToUpperInvariant();
    }

    // ---------- watching from the ground: M puts the camera behind the rocket (the mouse turns it round), M again back ----------
    public static bool Watching; static V3 camBack; static bool hadCam;
    /// <summary>What the watch camera follows: the rocket, after docking the vessel it joined.</summary>
    static Vessel Watched => V ?? (Phase == Done && Target != null && Vessels.All.Contains(Target) ? Target : null);
    public static void ToggleWatch()
    {
        if (!Watching && Watched == null) { UI.Note("No launch autopilot mission to watch", 2); return; }
        Watching = !Watching;
        if (Watching) { camBack = new V3(C.x, C.y, C.z); hadCam = true; UI.Note("Watching the rocket (the mouse turns the view, M: back)", 3); }
        else StopWatch();
    }
    static void StopWatch()
    {
        Watching = false;
        if (P.on && P.ready && !P.space && P.ride == null) PlayerPhysics.SyncCam(); else if (hadCam) { C.x = camBack.X; C.y = camBack.Y; C.z = camBack.Z; }
        hadCam = false;
    }
    /// <summary>Each frame after the vessels move: the camera behind the watched vessel along the view.</summary>
    public static void FollowCam()
    {
        if (!Watching) return;
        var w = Watched; if (w == null || Pilot.Seated) { StopWatch(); return; }
        V3 cam = w.BoundsCentre - C.f * (w.BoundsRadius * 2.2 + 6); C.x = cam.X; C.y = cam.Y; C.z = cam.Z;
    }
}
