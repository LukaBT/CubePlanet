using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Flies a vessel into the orbit asked for (VESSELS.md section 37): leaves a vessel it undocked from, then one burn of the plan (OrbitPlan)
/// after another, each planned again from where the last left it, until the orbit is there. Between burns it coasts on rails (time warp at no
/// cost) and turns to the next one in time. With a landing place it then hands over to the landing autopilot. <see cref="Look"/> says before
/// whether the vessel can do it, what it costs and why not. Flown from the flight computer's Orbit and Landing pages.
/// </summary>
public static class OrbitAutopilot
{
    public const int Leaving = 0, Wait = 1, Burning = 2, Done = 3, Failed = 4, Holding = 5, Steady = 6;
    static readonly string[] names = { "LEAVING", "COASTING TO THE BURN", "BURNING", "IN THE ORBIT ASKED FOR", "FAILED", "WAITING FOR THE GROUND TO TURN", "STOPPING ITS TURN" };
    public static Vessel V; public static int Phase = Done; public static double Clock, PhaseClock; public static string State = ""; public static readonly List<string> Log = new();
    public static OrbitPlan.Goal Goal; public static OrbitPlan.Plan Plan; static double planAt; static int burnsDone, rescues, overs; static double holdTill; static int holds; static double least; static Separation leave;
    /// <summary>Where it lands after (null: it stays in the orbit).</summary>
    public static V3? ThenLand;
    /// <summary>The vessel whose pad it lands on after (ThenLand: where that pad was when it was picked), or null.</summary>
    public static Vessel ThenShip;
    static double Mu => VesselPhysics.RailMu;
    /// <summary>It flies the burns the player planned (BurnPlan), not to an orbit asked for.</summary>
    static bool own; public static bool Flies(Vessel v) => V == v && own && v != null;
    public static bool StartOwn(Vessel v, out string why) { string w = null; bool ok = Turning.Stars(() => StartNow(v, null, out w, null, false, null)); why = w; return ok; }
    /// <summary>The planned burns were changed: from the start again (one begun and changed is planned like any other).</summary>
    internal static void Again() => Turning.Stars(() => { if (V == null || !own || Phase == Leaving) return; Quiet(V); if (V.Burns == null) Abort(); else Replan(); });
    /// <summary>The burns still planned, the next one made in time to turn to it.</summary>
    static bool Planned()
    {
        var v = V; while (v.Burns is { Count: > 0 } bs && bs[0].Dv < .05) BurnPlan.Drop(v); if (v.Burns == null) { Finish(); return true; }
        if (BurnPlan.Start(v, v.Burns[0]) < Math.Min(30, Lead(v) * .5) && !BurnPlan.Later(v, Lead(v) + 5) && BurnPlan.Start(v, v.Burns[0]) < -30) { Fail("the next burn is past, and the ship does not come by there again"); return false; }
        var p = new OrbitPlan.Plan(); foreach (var l in BurnPlan.Legs(v)) { var d = l.After - l.Before; p.Burns.Add(new() { Kind = OrbitPlan.Kind.Own, T = l.Burn.In, R = l.R, VBefore = l.Before, VAfter = l.After, Dv = d, What = $"PLANNED BURN {burnsDone + p.Burns.Count + 1}" }); p.Dv += d.Len; }
        Plan = p; planAt = Clock; Note($"{p.Burns.Count} planned burn{(p.Burns.Count == 1 ? "" : "s")} to go, {p.Dv:0.0} m/s: {p.Burns[0].Dv.Len:0.0} m/s in {p.Burns[0].T:0} s; now {Shape(v)}"); Go(Wait); return true;
    }

    /// <summary>The longest tick (s): long while it only coasts, short while it turns and burns.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : Phase == Holding ? Math.Clamp((holdTill - Clock) / 2, .1, 60) : Phase == Wait && Next is { } b ? Math.Clamp((b - Clock - Lead(V)) / 2, .1, 60) : .1;
    /// <summary>The clock when the next burn starts (null: none).</summary>
    public static double? Next => Plan is { Burns.Count: > 0 } && Phase == Wait ? planAt + Plan.Burns[0].T - BurnTime(V, Plan.Burns[0].Dv.Len) / 2 : null;
    static V3 wants;
    /// <summary>The burn it makes now or next, for the ball: which way it pushes (the stars' view), how much, in how many seconds it starts.</summary>
    internal static (V3 dir, double dv, double inS)? Coming() => V == null || Plan is not { Burns.Count: > 0 } ? null : Phase == Wait ? (Plan.Burns[0].Dv, Plan.Burns[0].Dv.Len, Math.Max(0, Next.Value - Clock)) : Phase == Burning && wants.Len > .05 ? (wants, wants.Len, 0) : null;
    /// <summary>How long before a burn it starts turning to it (s).</summary>
    internal static double Lead(Vessel v) => Math.Clamp(LaunchAutopilot.FlipTime(v), 30, 900);
    static double Flow(Vessel v) { var inf = VesselPhysics.Get(v); return inf.Main.Where(e => v.Engines.Contains(e.Key) && !e.Out).Sum(e => e.D.MassFlow); }
    /// <summary>How long its lit engines (the stage lit next when none is) burn for a change of speed.</summary>
    public static double BurnTime(Vessel v, double dv)
    {
        var inf = VesselPhysics.Get(v); var es = inf.Main.Where(e => v.Engines.Contains(e.Key)).ToList();
        if (es.Count == 0) { es = SideBoosters.First(v); if (es.Count == 0) return double.PositiveInfinity; }
        double f = es.Sum(e => e.D.ThrustVac), fl = es.Sum(e => e.D.MassFlow); return fl <= 0 ? double.PositiveInfinity : v.Mass / fl * (1 - Math.Exp(-dv * fl / f));
    }

    // ---------- can it? ----------
    public sealed class Verdict { public bool Ok; public string Why = ""; public OrbitPlan.Plan Plan; public double Dv, Have, Time, LongestBurn; public bool FromPad; public double Left => Have - Dv; }
    /// <summary>Is it down on water (or another liquid), not on land?</summary>
    public static bool Afloat(Vessel v)
    {
        if (!OnGround(v)) return false; V3 c = v.ToWorld(v.CoM); if (v.Hydro is { InLiquid: true } h && h.WetN > 0) return true; if (v.Hydro != null && !v.Asleep || c.Len - R > HMAX) return false; V3 u = M.Nrm(c); var g = LandingSite.Ground(u); double level = !double.IsNaN(Lakes.gLS) && Lakes.gLS > g.h ? Lakes.gLS : 0; return g.water && level - g.h > 1 && Math.Abs(c.Len - R - level) < v.BoundsRadius + 2 && !(PlanetTerrain.IceOver(u, out _, out _, out _) > 0); // (one that sleeps far off has no water worked out for it)
    }
    /// <summary>Is it standing on the ground (or barely off it), or afloat?</summary>
    public static bool OnGround(Vessel v) => v.Asleep || v.ToWorld(v.CoM).Len - R < 5000 && Turning.OverGround(v).Len < Math.Min(50, .4 * Math.Sqrt(PlanetBody.Mu / R)); // (round a small moon an orbit itself goes slower than 50 m/s: Enceladus 37, Psyche 29)
    /// <summary>Whether v can reach an orbit, with the reason when not. have: the speed its tanks give (m/s); extra: more it needs after (a landing).</summary>
    public static Verdict Look(Vessel v, OrbitPlan.Goal g, double have, double extra = 0) => Turning.Stars(() => LookNow(v, g, have, extra));
    static Verdict LookNow(Vessel v, OrbitPlan.Goal g, double have, double extra)
    {
        var res = new Verdict { Have = have }; Verdict No(string why) { res.Ok = false; res.Why = why; return res; }
        if (g.Apo < g.Peri - 1) return No("THE HIGHEST POINT IS UNDER THE LOWEST");
        if (g.Peri < OrbitPlan.Floor) return No($"THE LOWEST POINT IS IN THE AIR: {Math.Ceiling(OrbitPlan.Floor / 1000):0} KM OR MORE");
        if (VesselPhysics.Get(v).Main.Count == 0) return No("THIS VESSEL HAS NO ENGINES");
        if (Bearings.Of(v) != null) return No("UNDOCK FIRST");
        V3 r = v.ToWorld(v.CoM), vel = v.Vel;
        if (OnGround(v))
        {   // from the ground: the climb costs about 1.7 times the speed round the planet at its surface (measured: the tanker's 2,800 and the cargo
            // Starship's 2,900 m/s)
            res.FromPad = true; double climb = (AirlessPilot.Here ? 1.35 : 1.7) * Math.Sqrt(Mu / R); /* (no air to climb out of) */ var (gr, gv) = LaunchAutopilot.AfterClimb(Turning.Later(r, LaunchAutopilot.PlaneWait(r, g)), g); var pl = OrbitPlan.Make(gr, gv, g, 60);
            if (pl == null) return No("NO WAY THERE THAT KEEPS OUT OF THE AIR");
            res.Plan = pl; res.Dv = climb + pl.Dv + extra; res.Time = 700 + pl.Time; double tw = LaunchAutopilot.ThrustToWeight(v).full;
            if (tw < 1.05) return No($"TOO HEAVY TO LIFT OFF: THRUST TO WEIGHT {tw:0.00}");
            if (VesselPhysics.Get(v).Pod == null) return No("NO VESSEL CONTROL OR COMMAND POD");
            if (res.Dv > have) return No($"ABOUT {res.Dv - have:0} M/S SHORT");
            res.Ok = true; return res;
        }
        var (_, ecc, peri, _, per) = Kepler.Shape(r, vel, Mu); if (ecc >= 1) return No("IT IS LEAVING THE PLANET: NOT IN AN ORBIT");
        var p = OrbitPlan.Make(r, vel, g, Lead(v) + 5);
        if (p == null && peri < R + OrbitPlan.Floor && r.Len > R + LaunchAutopilot.AirTop)
        {   // falling: a push to a round orbit first, if it can turn and burn before the air
            V3 up = OrbitPlan.Level(r, vel, r.Len); double dv = (up - vel).Len; if (OrbitPlan.TimeToAir(r, vel) < LaunchAutopilot.FlipTime(v) + BurnTime(v, dv)) return No("IT FALLS INTO THE AIR BEFORE IT COULD BURN");
            p = OrbitPlan.Make(r, up, g, Lead(v) + 5); if (p != null) { p.Burns.Insert(0, Out(r, vel, up)); p.Dv += dv; }
        }
        if (p == null) return No(peri < R + LaunchAutopilot.AirTop ? "IT FALLS INTO THE AIR BEFORE IT COULD BURN" : "NO WAY THERE THAT KEEPS OUT OF THE AIR");
        res.Plan = p; res.Dv = p.Dv + extra; res.Time = p.Time; foreach (var b in p.Burns) res.LongestBurn = Math.Max(res.LongestBurn, BurnTime(v, b.Dv.Len));
        if (res.Dv > have) return No($"{res.Dv - have:0} M/S SHORT");
        if (res.LongestBurn > per * .16) return No($"ITS ENGINES ARE TOO WEAK: A BURN WOULD TAKE {FlightData.Time(res.LongestBurn)}");
        res.Ok = true; return res;
    }

    static OrbitPlan.Burn Out(V3 r, V3 vel, V3 up) => new() { Kind = OrbitPlan.Kind.Round, Other = r.Len, R = r, VBefore = vel, VAfter = up, Dv = up - vel, What = "OUT OF THE FALL" };

    // ---------- flying ----------
    /// <summary>Flies v to the orbit (from the ground: the launch autopilot first). land: where it comes down after.</summary>
    /// <param name="left">It has left the vessel it undocked from already (loaded again: leaving twice took 4 m/s of its thrusters' propellant).</param>
    public static bool Start(Vessel v, OrbitPlan.Goal g, out string why, V3? land = null, bool left = false, Vessel ship = null) { string w = null; bool ok = Turning.Stars(() => StartNow(v, g, out w, land, left, ship)); why = w; return ok; }
    static bool StartNow(Vessel v, OrbitPlan.Goal g, out string why, V3? land, bool left, Vessel ship)
    {
        if (g == null && BurnPlan.No(v) is { } no) { why = no; return false; }
        DockAutopilot.Yield(v); if (OnGround(v)) return LaunchAutopilot.StartToOrbit(v, g, out why);
        if (LaunchAutopilot.V == v) LaunchAutopilot.Abort();
        if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (CapsuleReturn.V == v) CapsuleReturn.Abort();
        if (VesselDocking.Assist == v) VesselDocking.StopAssist();
        V = v; Goal = g; own = g == null; ThenLand = land; ThenShip = land != null ? ship : null; Clock = 0; burnsDone = rescues = overs = holds = 0; holdTill = land != null ? g.Hold : 0; if (g != null) g.Hold = 0; Log.Clear(); Plan = null; v.Sas = true; v.HoldSpin = false; if (Flow(v) <= 0) VesselSplit.Light(v); v.Throttle = 0;
        leave = left ? null : Separation.For(v); if (leave != null) { Go(Leaving); why = "Orbit autopilot: first away from " + leave.Away.Name; return true; }
        if (holdTill > 0) { Go(Holding); why = $"Orbit autopilot: down in {FlightData.Time(holdTill).ToLowerInvariant()}, when the ground has turned the place under its orbit (time warp: . and ,)"; return true; }
        if (!Replan()) { why = State; return false; }
        why = V == null ? land != null ? LandingAutopilot.V == v || AirlessPilot.V == v ? "Landing autopilot on (time warp: . and ,)" : State : "It is in that orbit already" : "Orbit autopilot on (time warp: . and ,)"; return true;
    }
    public static void Abort() { if (V != null) Quiet(V); V = null; State = ""; Plan = null; ThenLand = null; ThenShip = null; Phase = Done; }
    static void Go(int p) { Phase = p; PhaseClock = Clock; Note(names[p]); }
    static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Program.PlayLaunch != null) Console.WriteLine("ORBIT " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); if (V != null) Quiet(V); V = null; Plan = null; Phase = Failed; State = "FAILED: " + why; }
    static string Shape(Vessel v) { var e = OrbitPlan.Of(v.ToWorld(v.CoM), v.Vel); return $"{e.PeriAlt / 1000:0.0} X {e.ApoAlt / 1000:0.0} KM, TILT {e.Inc * 180 / Math.PI:0.00} DEG"; }

    /// <summary>Less than this is not worth a burn: it is as good as there (m/s).</summary>
    public const double Least = .9;
    /// <summary>Turning slower than this it stands still (rad/s).</summary>
    const double Still = .003;
    /// <summary>The way on from here: the next burn, or done.</summary>
    static bool Replan()
    {
        if (own) return Planned(); var v = V; V3 r = v.ToWorld(v.CoM), vel = v.Vel; var p = OrbitPlan.Make(r, vel, Goal, Lead(v) + 5); if (p == null)
        {   // falling into the air (a burn cut short): first a push along the way it goes, to the speed of a round orbit right here
            if (r.Len > R + LaunchAutopilot.AirTop && OrbitPlan.Of(r, vel) is { Ecc: < 1 } el && el.PeriAlt < OrbitPlan.Floor && rescues++ < 3)
            {
                V3 up = OrbitPlan.Level(r, vel, r.Len); Plan = new OrbitPlan.Plan { Dv = (up - vel).Len }; Plan.Burns.Add(Out(r, vel, up));
                planAt = Clock; least = double.MaxValue; Note($"falling ({Shape(v)}): {Plan.Dv:0} m/s to stay up, now"); Go(Burning); return true;
            }
            Fail("no way to that orbit from here that keeps out of the air"); return false;
        }
        if (Goal.Normal == null && (Goal.Inc != null || Goal.Node != null)) Goal = new OrbitPlan.Goal { Peri = Goal.Peri, Apo = Goal.Apo, Inc = Goal.Inc, Node = Goal.Node, Near = Goal.Near, PlaneNear = Goal.PlaneNear, Normal = Goal.NormalFrom(M.Nrm(M.Cross(r, vel))) }; // (one plane from the first plan on)
        Plan = p; planAt = Clock;
        if (p.Burns.Count == 0 || p.Dv < Least || burnsDone >= 30) { Finish(); return true; }
        Note($"{p.Burns.Count} burn{(p.Burns.Count == 1 ? "" : "s")} to go, {p.Dv:0.0} m/s: {p.Burns[0].What.ToLowerInvariant()} in {p.Burns[0].T:0} s, {p.Burns[0].Dv.Len:0.0} m/s; now {Shape(v)}"); Go(Wait); return true;
    }
    /// <summary>On to the orbit over the place, now or when the ground has turned it nearer.</summary>
    static void Over(V3 place) { LandingSite.Aim(V, place, Goal); double hold = Goal.Hold; Goal.Hold = 0; if (hold > 0 && holds++ < 3) { holdTill = Clock + hold; Go(Holding); } else Replan(); }
    static void Finish()
    {
        // (its nose still swings from the end of the burn, that it followed to the last tenth of a metre a second: first still. A stage let go of right after it tumbled on at 17 degrees a second, and nothing could dock with it)
        if (Phase != Steady && V.AngVel.Len > Still) { Quiet(V); Go(Steady); State = names[Steady]; return; }
        var v = V; Quiet(v); Note($"there: {Shape(v)}; {LaunchAutopilot.DvLeft(v):0} m/s left"); Go(Done); State = (own ? "THE PLANNED BURNS ARE DONE" : names[Done]) + ": " + Shape(v); V = null; Plan = null;
        if (ThenLand is not { } at) return;
        // (the place goes on round with the ground: is it still under this orbit when the ship comes down?)
        if (Turning.InStars && overs++ < 3 && LandingSite.PlaneOver(v, at, Goal, 0) is var under && Math.Acos(Math.Clamp(M.Dot(M.Nrm(M.Cross(v.ToWorld(v.CoM), v.Vel)), under), -1, 1)) > Goal.PlaneNear * 1.5)
        { V = v; Note($"the ground has turned on: the orbit over the place again ({Math.Acos(Math.Clamp(M.Dot(M.Nrm(M.Cross(v.ToWorld(v.CoM), v.Vel)), under), -1, 1)) * 180 / Math.PI:0.0} degrees off)"); Over(at); return; }
        ThenLand = null; var ship = ThenShip; ThenShip = null;
        if (ship != null && Vessels.All.Contains(ship) ? LandingAutopilot.StartOnShip(v, ship, out string why) : LandingAutopilot.StartAt(v, at, out why)) Note("the landing autopilot takes over"); else { Note("no landing: " + why); State = "NO LANDING: " + why; Phase = Failed; }
    }
    public static void Step(double dt) { if (V != null) Turning.Stars(() => StepNow(dt)); }
    static void StepNow(double dt)
    {
        if (V == null) return; if (!Vessels.All.Contains(V)) { Fail("the vessel is gone"); return; } LaunchAutopilot.Thrifty = true;
        var v = V; Clock += dt; V3 r = v.ToWorld(v.CoM), vel = v.Vel;
        if (Phase == Leaving) { if (leave.Step(dt, Note)) { leave = null; if (Clock < holdTill) Go(Holding); else Replan(); } else State = "LEAVING: " + leave.State; return; }
        if (Phase == Holding)
        {
            Quiet(v); State = $"THE GROUND TURNS THE PLACE UNDER ITS ORBIT: {FlightData.Time(Math.Max(0, holdTill - Clock))}"; if (Clock < holdTill) return; holdTill = 0;
            if (ThenLand is { } spot) Over(spot); else Replan(); return;
        }
        if (Phase == Steady) { Quiet(v); if (v.AngVel.Len < Still || Clock - PhaseClock > 60) Finish(); return; }
        if (SideBoosters.DropSpent(v, out _) is { } off) { Note(off); return; } // (boosters it still has at its sides, dry)
        // its stage empty: the next one
        var lit = VesselPhysics.Get(v).Main.Where(e => v.Engines.Contains(e.Key)).ToList();
        if (lit.Count == 0 || lit.All(e => e.Out))
        {
            string s = lit.Count > 0 && VesselPhysics.Get(v).Decouplers.Count == 0 ? "No more stages" : VesselSplit.Stage(v); v.Throttle = 0;
            if (s.StartsWith("No more")) { Fail("out of propellant: " + Shape(v)); return; } Note(s); return;
        }
        if (Phase == Wait)
        {
            var b = Plan.Burns[0]; double start = Next.Value - Clock; State = $"{b.What}, {b.Dv.Len:0.0} M/S IN {FlightData.Time(Math.Max(0, start))}; {Plan.Burns.Count} BURN{(Plan.Burns.Count == 1 ? "" : "S")} TO GO, NOW {Shape(v)}";
            v.Throttle = 0; if (start > Lead(v)) { Quiet(v); return; } // (far from it: coasting)
            v.Trans = new V3(); LaunchAutopilot.Aim(v, b.Dv); if (start <= 0) { least = double.MaxValue; if (own) BurnPlan.Hold(v); Go(Burning); } return;
        }
        {   // the change still to make from where it is now: the same end wanted, not the same push (the burn takes a while, the way along the orbit
            // turns under it)
            var b = Plan.Burns[0]; V3 want = own ? vel + BurnPlan.Left(v) : b.Kind == OrbitPlan.Kind.Plane ? Turned(b, r) : b.Kind == OrbitPlan.Kind.Round ? OrbitPlan.Level(r, vel, r.Len) : OrbitPlan.Reach(r, vel, b.Other), dv = wants = want - vel; least = Math.Min(least, dv.Len);
            State = $"{b.What}: {dv.Len:0.0} M/S TO GO, NOW {Shape(v)}"; double most = BurnTime(v, b.Dv.Len) * 2 + 240;
            if (!(dv.Len < 2 && dv.Len > least + .15) && LaunchAutopilot.Burn(v, dv, own ? .04 : .12) && Clock - PhaseClock < most) return; // (growing again near the end: it is past it, the next plan mends the rest)
            Quiet(v); burnsDone++; Note($"burnt ({dv.Len:0.00} m/s off): {Shape(v)}; {LaunchAutopilot.DvLeft(v):0} m/s left"); if (own) BurnPlan.Drop(v); Replan();
        }
    }

    /// <summary>The velocity wanted during a plane burn: the one the orbit after it has over the place the body is at now. (Not the body's own speed
    /// turned: halfway through it is slower and sinks, and that left its orbit 15 km lower. Nor the plan's at the burn's middle: between its
    /// lowest and highest point the climb changes all the while, and it chased an old one till it fell.)</summary>
    static V3 Turned(OrbitPlan.Burn b, V3 r) => OrbitPlan.VelocityOver(b.R, b.VAfter, r);

    // ---------- saving ----------
    static JsonArray Vec(V3 a) => new(a.X, a.Y, a.Z);
    static V3 Vec(JsonNode n) => n is JsonArray a ? new V3((double)a[0], (double)a[1], (double)a[2]) : new V3();
    public static JsonObject GoalJson(OrbitPlan.Goal g) => new() { ["peri"] = g.Peri, ["apo"] = g.Apo, ["inc"] = g.Inc, ["node"] = g.Node, ["near"] = g.Near, ["plane_near"] = g.PlaneNear, ["normal"] = g.Normal is { } n ? Vec(n) : null };
    public static OrbitPlan.Goal GoalFrom(JsonNode j) => j is not JsonObject o ? null : new OrbitPlan.Goal { Peri = (double)o["peri"], Apo = (double)o["apo"], Inc = (double?)o["inc"], Node = (double?)o["node"], Near = (double?)o["near"] ?? OrbitPlan.HeightOk, PlaneNear = (double?)o["plane_near"] ?? OrbitPlan.PlaneOk, Normal = o["normal"] is JsonArray ? Vec(o["normal"]) : null };
    public static JsonObject Save() => V == null ? null : own ? new JsonObject { ["vessel"] = V.Id, ["own"] = true } : new JsonObject { ["vessel"] = V.Id, ["goal"] = GoalJson(Goal), ["land"] = ThenLand is { } l ? Vec(l) : null, ["ship"] = ThenShip?.Id, ["left"] = leave == null, ["hold"] = holdTill > Clock ? holdTill - Clock : null };
    /// <summary>Planned again from where the vessel is.</summary>
    public static void Load(JsonObject j)
    {
        Abort(); Log.Clear(); if (j == null || Vessels.All.FirstOrDefault(o => o.Id == (int)j["vessel"]) is not { } v) return; if ((bool?)j["own"] == true) { StartOwn(v, out _); return; } if (GoalFrom(j["goal"]) is not { } g) return;
        g.Hold = (double?)j["hold"] ?? 0; Start(v, g, out _, j["land"] is JsonArray ? Vec(j["land"]) : null, (bool?)j["left"] ?? false, j["ship"] is JsonNode sh ? Vessels.ById((int)sh) : null);
    }
    public static string HudLine() => V == null ? Phase == Failed && Log.Count > 0 ? "\nORBIT AUTOPILOT " + State : null : $"\nORBIT AUTOPILOT ({V.Name.ToUpperInvariant()}): {(Phase == Leaving ? "" : names[Phase] + "  ")}{State}";
}
