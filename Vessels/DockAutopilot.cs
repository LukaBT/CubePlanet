using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Flies a vessel from any orbit (or its pad) to another one and docks (VESSELS.md section 38). It leads the others: the launch autopilot up from a
/// pad, the orbit autopilot into a waiting orbit in the target's plane when that is cheaper, then itself the burn that meets the target three
/// kilometres behind it, corrections on the way, the target's speed matched there, and the launch autopilot's approach and docking for the
/// last stretch. <see cref="Look"/> says before whether it can, what it costs and why not. Flown from the flight computer's Docking page.
/// </summary>
public static class DockAutopilot
{
    public const int Leaving = 0, Orbiting = 1, Wait = 2, Burning = 3, Coast = 4, Fixing = 5, Matching = 6, Near = 7, Done = 8, Failed = 9;
    static readonly string[] names = { "LEAVING", "TO THE WAITING ORBIT", "WAITING TO LEAVE", "BURNING TOWARD IT", "ON THE WAY", "CORRECTING ITS WAY", "MATCHING ITS SPEED", "APPROACH AND DOCKING", "DOCKED", "FAILED" };
    public static Vessel V, Target; public static int Phase = Done; public static double Clock, PhaseClock; public static string State = ""; public static readonly List<string> Log = new();
    /// <summary>What it does now, in words.</summary>
    public static string Step0 => names[Phase];
    /// <summary>The target's port it docks at (its cell; null: the nearest free one).</summary>
    public static (int x, int y, int z)? Port;
    public static MeetPlan.Way Way; public static MeetPlan.Meet Meet; static double leaveAt, arriveAt, least, fixAt; static int orbits, fixes; static double lookAt; static Separation leave;
    /// <summary>It starts or hands over to another autopilot itself (which would else switch it off: one at the controls).</summary>
    internal static bool Calling; static bool climbing;
    static double Mu => VesselPhysics.RailMu;
    /// <summary>What the last stretch costs from three kilometres behind (m/s; measured 8 to 25); the least its thrusters must have (m/s).</summary>
    public const double ApproachDv = 30;
    /// <summary>The least its thrusters' propellant must give for the last stretch (m/s; measured 8.2 to 9.3 at a ring station, whose gate is 350 m
    /// off its port: the orbit's tide pulls there all the while; about half at others).</summary>
    public static double ThrustersNeeded(Vessel t) => Bearings.Of(t) != null ? 9.5 : 4.5;
    /// <summary>Nearer than this (m), and no faster past it than NearSpeed (m/s), it approaches straight away.</summary>
    const double NearBy = 9000, NearSpeed = 25;

    // ---------- can it? ----------
    public sealed class Verdict
    {
        public bool Ok, FromPad, Direct, Close; public string Why = ""; public MeetPlan.Way Way; public double Dv, Have, Time, Thrusters, LongestBurn, Distance, Speed, Tilt; public double Left => Have - Dv;
    }
    /// <summary>A vessel's free ports of a size (0: any) another can get at: a turning ring station's only along its axis.</summary>
    public static List<VesselDocking.Port> Free(Vessel t, int size = 0)
    {
        var ax = Bearings.Of(t) is { } b ? M.Nrm(b.Axis) : (V3?)null;
        return VesselDocking.Ports(t).Where(q => (size == 0 || q.Size == size) && !VesselDocking.Docked(t, q.X, q.Y, q.Z, q.N) && (ax is not { } a || Math.Abs(M.Dot(q.NW, a)) > .95)).ToList();
    }
    /// <summary>The speed its thrusters' own propellant gives (m/s; endless when they drink from its main tanks, 0 when one way has none).</summary>
    /// <param name="mass">The mass they push (0: the vessel's; on the pad only the stage that docks).</param>
    public static double ThrusterSpeed(Vessel v, FlightData fd, double mass = 0)
    {
        if (mass <= 0) mass = v.Mass;         var inf = VesselPhysics.Get(v); if (inf.RcsForce.Min() <= 0) return 0; var e = inf.Engines.FirstOrDefault(q => q.D.Rcs); if (e == null) return 0; var own = fd.Props.Where(p => p.Thrusters).ToList(); if (own.Count == 0) return double.PositiveInfinity;
        double Kg(string id) => own.Where(p => p.Id == id).Sum(p => p.Kg); double f = Kg(e.D.Fuel), kg = e.D.Mix > 0 ? Math.Min(f * (1 + e.D.Mix), Kg(e.D.Oxidizer) * (1 + e.D.Mix) / e.D.Mix) : f; return e.D.IspVac * VesselPart.G0 * Math.Log(mass / Math.Max(1, mass - kg));
    }
    /// <summary>The first thing in the way that no flying changes (null: nothing).</summary>
    public static string Cant(Vessel v, Vessel t, FlightData fd) => Turning.Stars(() => CantNow(v, t, fd));
    static string CantNow(Vessel v, Vessel t, FlightData fd)
    {
        if (t == null || t == v || !Vessels.All.Contains(t)) return "PICK A VESSEL FIRST"; if (fd.CanSplit || Bearings.Of(v) != null) return "UNDOCK FIRST (ENGINES PAGE, OR KEY U)";
        var mine = VesselDocking.Ports(v).Where(q => !VesselDocking.Docked(v, q.X, q.Y, q.Z, q.N)).ToList(); if (VesselDocking.Ports(v).FirstOrDefault() is not { } first) return "THIS SHIP HAS NO DOCKING PORT"; if (mine.Count == 0) return "THIS SHIP'S DOCKING PORT IS TAKEN";
        if (VesselPhysics.Get(v).Pod == null) return "NO VESSEL CONTROL OR COMMAND POD"; if (VesselPhysics.Get(v).Main.Count == 0) return "THIS SHIP HAS NO ENGINES"; if (VesselPhysics.Get(v).RcsForce.Min() <= 0) return "THIS SHIP NEEDS THRUSTERS (RCS) PUSHING ALL SIX WAYS";
        if (!Free(t).Any()) return VesselDocking.Ports(t).Any() ? "IT HAS NO FREE DOCKING PORT" : "IT HAS NO DOCKING PORT";
        if (!Free(t, first.Size).Any()) return $"THE PORTS DIFFER: YOURS IS {first.Size} X {first.Size} M, ITS FREE ONES {string.Join(", ", Free(t).Select(q => $"{q.Size} X {q.Size}").Distinct())}";
        if (OrbitAutopilot.OnGround(t)) return "IT STANDS ON THE GROUND"; var el = OrbitPlan.Of(t.ToWorld(t.CoM), t.Vel); if (el.Ecc >= 1) return "IT IS LEAVING THE PLANET"; if (el.PeriAlt < LaunchAutopilot.AirTop) return "IT IS FALLING: ITS ORBIT GOES THROUGH THE AIR";
        if (el.Ecc > .05 && Bearings.Of(t) != null) return "ITS ORBIT IS TOO OVAL TO COME IN TO A RING STATION";
        if (el.PeriAlt < OrbitPlan.Floor + 500) return "ITS ORBIT IS TOO CLOSE TO THE AIR"; if (t.AngVel.Len > .02) return $"IT TURNS TOO FAST TO DOCK WITH: {t.AngVel.Len * 180 / Math.PI:0.0} DEG A SECOND"; return null;
    }
    static bool Close(Vessel v, Vessel t) { V3 d = t.ToWorld(t.CoM) - v.ToWorld(v.CoM); return d.Len < NearBy && (t.Vel - v.Vel).Len < NearSpeed; }
    /// <summary>Is the pad under the target's orbit, and that a round low one: then the launch autopilot's own mission, timed from the pad, is the cheapest.</summary>
    internal static bool StraightUp(Vessel v, Vessel t)
    {
        V3 r = v.ToWorld(v.CoM); var el = OrbitPlan.Of(t.ToWorld(t.CoM), t.Vel); if (Turning.InStars) { double turn = 2 * Math.PI / Turning.Rate.Len; for (int i = 1; i < 8; i++) if (Math.Abs(M.Dot(M.Nrm(Turning.Later(r, turn * i / 8)), el.Normal)) > .009) return false; } // (the ground turns the pad out from under it while it waits)
        return Math.Abs(M.Dot(M.Nrm(r), el.Normal)) < .009 && el.Ecc < .005 && el.PeriAlt > LaunchAutopilot.ParkAlt + 1000 && el.ApoAlt < 160000;
    }
    /// <summary>The state the search for a way needs, so that it can run beside the game.</summary>
    public readonly record struct Ask(V3 R, V3 V, V3 Rt, V3 Vt, double Lead);
    public static Ask AskOf(Vessel v, Vessel t) => Turning.Stars(() => AskNow(v, t));
    static Ask AskNow(Vessel v, Vessel t)
    {
        V3 rt = t.ToWorld(t.CoM), r = v.ToWorld(v.CoM), w = v.Vel; double lead = OrbitAutopilot.Lead(v) + 20; if (!OrbitAutopilot.OnGround(v)) return new(r, w, rt, t.Vel, lead);
        var up = new OrbitPlan.Goal { Peri = LaunchAutopilot.GhostAlt, Apo = LaunchAutopilot.GhostAlt, Normal = M.Nrm(M.Cross(rt, t.Vel)) }; double hold = LaunchAutopilot.PlaneWait(r, up); var (a, b) = LaunchAutopilot.AfterClimb(Turning.Later(r, hold), up); var (c, d) = Kepler.Propagate(rt, t.Vel, Mu, 700 + hold); return new(a, b, c, d, lead);
    }
    public static MeetPlan.Way Find(Ask a, bool direct = false) => MeetPlan.Solve(a.R, a.V, a.Rt, a.Vt, a.Lead, direct);
    /// <summary>Whether v can get to t and dock. way: what <see cref="Find"/> found (null: searched now; searched: there is none).</summary>
    public static Verdict Look(Vessel v, Vessel t, FlightData fd, MeetPlan.Way way = null, bool searched = false) => Turning.Stars(() => LookNow(v, t, fd, way, searched));
    static Verdict LookNow(Vessel v, Vessel t, FlightData fd, MeetPlan.Way way, bool searched)
    {
        double have = fd.Dv; var res = new Verdict { Have = have }; Verdict No(string why) { res.Ok = false; res.Why = why; return res; }
        if (Cant(v, t, fd) is { } no) return No(no); V3 r = v.ToWorld(v.CoM), rt = t.ToWorld(t.CoM); res.FromPad = OrbitAutopilot.OnGround(v); res.Thrusters = ThrusterSpeed(v, fd, res.FromPad && fd.Stages.Count > 1 ? fd.Stages.Last().Mass : 0); res.Distance = (rt - r).Len; res.Speed = (t.Vel - v.Vel).Len;
        if (res.FromPad && LaunchAutopilot.ThrustToWeight(v).full is var tw && tw < 1.05) return No($"TOO HEAVY TO LIFT OFF: THRUST TO WEIGHT {tw:0.00}");
        if (!res.FromPad) { var el = OrbitPlan.Of(r, v.Vel); if (el.Ecc >= 1) return No("THIS SHIP IS LEAVING THE PLANET"); if (el.PeriAlt < LaunchAutopilot.AirTop) return No("THIS SHIP IS FALLING: BRING IT INTO AN ORBIT FIRST (ORBIT PAGE)"); res.Tilt = Math.Acos(Math.Clamp(M.Dot(el.Normal, M.Nrm(M.Cross(rt, t.Vel))), -1, 1)); }
        if (res.Thrusters < ThrustersNeeded(t) + .5) return No($"THE THRUSTERS HAVE TOO LITTLE PROPELLANT: {res.Thrusters:0.0} M/S, IT NEEDS {ThrustersNeeded(t) + .5:0}");
        if (!res.FromPad && Close(v, t)) { res.Close = true; res.Dv = ApproachDv; res.Time = 2400; }
        else if (res.FromPad && StraightUp(v, t)) { res.Direct = true; res.Dv = 1.75 * Math.Sqrt(Mu / R) + ApproachDv; res.Time = 2900; }
        else
        {
            res.Way = way ?? (searched ? null : Find(AskOf(v, t))); if (res.Way == null) return No("NO WAY THERE THAT KEEPS OUT OF THE AIR"); res.Dv = res.Way.Dv + ApproachDv + (res.FromPad ? 1.7 * Math.Sqrt(Mu / R) : 0); res.Time = res.Way.Time + 2400 + (res.FromPad ? 700 : 0);
            if (!res.FromPad)
            {
                double per = OrbitPlan.Of(r, v.Vel).Period; foreach (double d in (res.Way.Orbit?.Burns.Select(b => b.Dv.Len) ?? Enumerable.Empty<double>()).Append(res.Way.Meet.Dv1).Append(res.Way.Meet.Dv2)) res.LongestBurn = Math.Max(res.LongestBurn, OrbitAutopilot.BurnTime(v, d));
                if (res.LongestBurn > per * .16) return No($"ITS ENGINES ARE TOO WEAK: A BURN WOULD TAKE {FlightData.Time(res.LongestBurn)}");
            }
        }
        if (res.Dv > have) return No($"{res.Dv - have:0} M/S SHORT"); res.Ok = true; return res;
    }

    // ---------- flying ----------
    /// <summary>Flies v to t and docks it there (port: at that port of t's). way: the one found before, flown if it still starts late enough.</summary>
    public static bool Start(Vessel v, Vessel t, (int x, int y, int z)? port, out string why) { string w = null; bool ok = Turning.Stars(() => StartNow(v, t, port, out w)); why = w; return ok; }
    static bool StartNow(Vessel v, Vessel t, (int x, int y, int z)? port, out string why)
    {
        Stop(v); V = v; Target = t; Port = port; Clock = PhaseClock = 0; Log.Clear(); State = ""; Way = null; Meet = null; orbits = 0; climbing = false; v.HoldSpin = false;
        if (OrbitAutopilot.OnGround(v))
        {
            if (StraightUp(v, t)) { Calling = true; bool ok = LaunchAutopilot.Start(v, t); Calling = false; LaunchAutopilot.WantPort = port; if (!ok) { V = null; why = "this vessel has no vessel control or command pod"; return false; } Go(Near); why = $"Docking autopilot: the launch to {t.Name}, when it comes round"; return true; }
            V3 rt = t.ToWorld(t.CoM); var g = new OrbitPlan.Goal { Peri = LaunchAutopilot.GhostAlt, Apo = LaunchAutopilot.GhostAlt, Normal = M.Nrm(M.Cross(rt, t.Vel)), Near = 4000, PlaneNear = .02 };
            Calling = true; bool up = LaunchAutopilot.StartToOrbit(v, g, out why); Calling = false; if (!up) { V = null; return false; } Go(Orbiting); why = $"Docking autopilot: up into an orbit in {t.Name}'s plane first"; return true;
        }
        v.Sas = true; v.Throttle = 0; leave = Separation.For(v); if (leave != null) Go(Leaving); else Plan(); why = V == null ? State : $"Docking autopilot on, to {t.Name} (time warp: . and ,)"; return V != null;
    }
    /// <summary>Switches off whatever flies v.</summary>
    static void Stop(Vessel v)
    {
        if (V != null) Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (AirlessPilot.V == v) AirlessPilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (CapsuleReturn.V == v) CapsuleReturn.Abort(); if (VesselDocking.Assist == v) VesselDocking.StopAssist();
    }
    public static void Abort()
    {
        var v = V; V = null; if (v == null) return; if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (Phase == Orbiting && AirlessPilot.V == v) AirlessPilot.Abort(); Quiet(v); State = ""; Phase = Done; Way = null; Meet = null; LaunchAutopilot.WantPort = null;
    }
    /// <summary>Another autopilot takes v's controls: this one lets go (unless it called it itself).</summary>
    internal static void Yield(Vessel v) { if (!Calling && V == v && v != null) { V = null; State = ""; Phase = Done; Way = null; Meet = null; LaunchAutopilot.WantPort = null; } }
    static void Go(int p) { Phase = p; PhaseClock = Clock; Note(names[p]); }
    static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Program.PlayLaunch != null) Console.WriteLine("DOCK " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); if (V != null) Quiet(V); V = null; Way = null; Meet = null; Phase = Failed; State = "FAILED: " + why; LaunchAutopilot.WantPort = null; }
    static string Off => $"{(Target.ToWorld(Target.CoM) - V.ToWorld(V.CoM)).Len / 1000:0.0} KM FROM IT";

    /// <summary>The way on from here: near it the approach, else the meeting, by a waiting orbit first when that is cheaper.</summary>
    static void Plan()
    {
        var v = V; Quiet(v); if (Close(v, Target)) { Approach(); return; }
        var a = AskOf(v, Target); Way = (orbits > 0 ? Find(a, true) : null) ?? Find(a); if (Way == null) { Fail("no way there that keeps out of the air"); return; }
        if (Way.Wait != null)
        {
            if (orbits++ >= 4) { Fail("it can't get into an orbit to meet it from"); return; } Note($"first to {Way.Wait.Peri / 1000:0.0} x {Way.Wait.Apo / 1000:0.0} km in its plane, {Way.Orbit.Dv:0} m/s, then {Way.Meet.Dv:0} m/s to meet it, {FlightData.Time(Way.Time).ToLowerInvariant()} in all");
            Calling = true; bool ok = OrbitAutopilot.Start(v, Way.Wait, out string why); Calling = false; if (!ok) { Fail(why); return; } Go(Orbiting); return;
        }
        Meet = Way.Meet; leaveAt = Clock + Meet.T; arriveAt = leaveAt + Meet.Fly; fixes = 0; least = double.MaxValue; Note($"leaving in {Meet.T:0} s, {Meet.Dv1:0.0} m/s; there {Meet.Fly:0} s later, {Meet.Dv2:0.0} m/s to match its speed; {LaunchAutopilot.DvLeft(v):0} m/s left"); Go(Wait);
    }
    /// <summary>What its thrusters' propellant still gives (m/s).</summary>
    static double Thrusters(Vessel v) => ThrusterSpeed(v, FlightData.Make(v, VesselPhysics.Get(v).Pod, true));
    static void Approach()
    {
        var v = V; Quiet(v); lookAt = 0; double th = Thrusters(v); if (th < ThrustersNeeded(Target)) { Fail($"its thrusters have too little propellant left to dock ({th:0.0} m/s, it takes {ThrustersNeeded(Target):0.0}): it waits {Off.ToLowerInvariant()}"); return; }
        if (th < 1000) Note($"{th:0.0} m/s in its thrusters' tanks"); if (Vessels.All.Contains(Target) && !Free(Target).Any()) { Fail("its docking port is taken"); return; } Calling = true; bool ok = LaunchAutopilot.StartNear(v, Target, out string why); Calling = false; LaunchAutopilot.WantPort = Port; LaunchAutopilot.Lean = th < 25; if (!ok) { Fail(why); return; } Go(Near);
    }
    /// <summary>The longest tick (s): long while it only coasts.</summary>
    public static double MaxDt
    {
        get
        {
            if (V == null || Phase is Orbiting or Near or Done or Failed) return double.PositiveInfinity; double next = Phase == Wait ? leaveAt - BurnTime(Meet.Dv1) / 2 : Phase == Coast ? Math.Min(fixAt, arriveAt - BurnTime(Meet.Dv2) / 2) : Clock; return Math.Clamp((next - Clock - OrbitAutopilot.Lead(V)) / 2, .1, 60);
        }
    }
    static double BurnTime(double dv) => OrbitAutopilot.BurnTime(V, dv);
    /// <summary>The velocity that takes it from here to where it meets the target (null: no path any more).</summary>
    static V3? Toward(V3 r, V3 vel) { var (at, _) = MeetPlan.AimAt(Target.ToWorld(Target.CoM), Target.Vel, arriveAt - Clock); V3 n = M.Nrm(M.Cross(r, vel)); return MeetPlan.Between(r, MeetPlan.Into(at, n), arriveAt - Clock, n)?.v1; }

    public static void Step(double dt) { if (V != null) Turning.Stars(() => StepNow(dt)); }
    static void StepNow(double dt)
    {
        if (V == null) return; Clock += dt; var v = V;
        if (Phase == Near)
        {
            State = LaunchAutopilot.State; if (LaunchAutopilot.V != null)
            {
                V = v = LaunchAutopilot.V; if (LaunchAutopilot.Phase >= LaunchAutopilot.Rendezvous && Clock >= lookAt) { lookAt = Clock + 5; if (Thrusters(v) < (LaunchAutopilot.Phase == LaunchAutopilot.Docking ? .03 : .25)) { LaunchAutopilot.Abort(); V = v; Fail($"its thrusters are out of propellant, {Off.ToLowerInvariant()}"); } }
                return;
            }
            if (LaunchAutopilot.Phase == LaunchAutopilot.Done) { Note(VesselDocking.LastMessage ?? "docked"); Go(Done); V = null; State = "DOCKED TO " + (Target?.Name ?? "IT").ToUpperInvariant(); Way = null; Meet = null; LaunchAutopilot.WantPort = null; return; }
            if (LaunchAutopilot.Phase == LaunchAutopilot.Failed) Fail(LaunchAutopilot.Why); else Yield(v); return;
        }
        if (!Vessels.All.Contains(v)) { Fail("the vessel is gone"); return; }
        if (!Vessels.All.Contains(Target)) { Fail("the target is gone"); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); return; }
        LaunchAutopilot.Thrifty = true; V3 r = v.ToWorld(v.CoM), vel = v.Vel;
        switch (Phase)
        {
            case Leaving: if (leave.Step(dt, Note)) { leave = null; Plan(); } else State = "LEAVING: " + leave.State; return;
            case Orbiting:
                if (LaunchAutopilot.V == v) { State = LaunchAutopilot.State; return; }
                if (AirlessPilot.V == v) { State = AirlessPilot.State; climbing = true; return; } // (up from the ground of a world without air: that one flies it, and the orbit autopilot after it if there is still something to burn)
                if (OrbitAutopilot.V == v) { State = OrbitAutopilot.State; climbing = false; return; }
                if (climbing) { climbing = false; if (AirlessPilot.Phase == AirlessPilot.Failed) Fail(AirlessPilot.State.Replace("FAILED: ", "")); else Plan(); return; }
                if (OrbitAutopilot.Phase == OrbitAutopilot.Done && OrbitAutopilot.State.Length > 0) { Plan(); return; }
                if (LaunchAutopilot.Phase == LaunchAutopilot.Failed) Fail(LaunchAutopilot.Why); else if (OrbitAutopilot.Phase == OrbitAutopilot.Failed) Fail(OrbitAutopilot.State.Replace("FAILED: ", "")); else Yield(v); return;
        }
        // its stage empty: the next one
        var lit = VesselPhysics.Get(v).Main.Where(e => v.Engines.Contains(e.Key)).ToList();
        if (lit.Count == 0 || lit.All(e => e.Out))
        {
            string s = lit.Count > 0 && VesselPhysics.Get(v).Decouplers.Count == 0 ? "No more stages" : lit.Count == 0 ? VesselSplit.Light(v) : VesselSplit.Stage(v); v.Throttle = 0; if (s.StartsWith("No more")) { Fail($"out of propellant, {Off.ToLowerInvariant()}"); return; } Note(s); if (!VesselPhysics.Get(v).Engines.Any(e => !e.D.Rcs && v.Engines.Contains(e.Key))) { Fail("its engines won't light: " + s); return; }
        }
        double left = arriveAt - Clock, lead = OrbitAutopilot.Lead(v);
        switch (Phase)
        {
            case Wait:
            {
                double start = leaveAt - BurnTime(Meet.Dv1) / 2 - Clock; State = $"BURN TOWARD IT, {Meet.Dv1:0.0} M/S IN {FlightData.Time(Math.Max(0, start))}; {Off}"; v.Throttle = 0; if (start > lead) { Quiet(v); return; } v.Trans = new V3();
                LaunchAutopilot.Aim(v, Meet.VAfter - Meet.VBefore); if (start <= 0) { least = double.MaxValue; Go(Burning); } return;
            }
            case Burning: case Fixing:
            {
                if (Toward(r, vel) is not { } want) { Note("no path to it any more"); Plan(); return; } V3 dv = want - vel; least = Math.Min(least, dv.Len); State = $"{names[Phase]}: {dv.Len:0.0} M/S TO GO; {Off}"; double done = Phase == Fixing ? .04 : .12, most = Phase == Fixing ? 240 : BurnTime(Meet.Dv1) * 2 + 240;
                if (!(dv.Len < 2 && dv.Len > least + .15) && LaunchAutopilot.Burn(v, dv, done) && Clock - PhaseClock < most) return;
                Quiet(v); Note($"burnt ({dv.Len:0.00} m/s off); there in {left:0} s, {Off.ToLowerInvariant()}; {LaunchAutopilot.DvLeft(v):0} m/s left"); fixAt = fixes == 0 ? Clock + (arriveAt - Clock) * .45 : fixes == 1 ? Clock + (arriveAt - Clock) * .6 : double.MaxValue; Go(Coast); return;
            }
            case Coast:
            {
                double start = left - BurnTime(Meet.Dv2) / 2; State = $"ON THE WAY, THERE IN {FlightData.Time(Math.Max(0, left))}; {Off}"; if (start <= lead) { least = double.MaxValue; Go(Matching); return; } Quiet(v);
                if (Clock >= fixAt)
                {
                    fixes++; fixAt = fixes == 1 ? Clock + left * .55 : double.MaxValue; var (at, _) = MeetPlan.AimAt(Target.ToWorld(Target.CoM), Target.Vel, left); double miss = (Kepler.Propagate(r, vel, Mu, left).r - at).Len, dv = Toward(r, vel) is { } w ? (w - vel).Len : 0;
                    if (miss > 500 && dv > .05 && start > lead * 1.5 + 60) { Note($"on its way to {miss:0} m from the meeting place: {dv:0.00} m/s"); least = double.MaxValue; Go(Fixing); } else Note($"on its way to {miss:0} m from the meeting place: no correction");
                }
                return;
            }
            case Matching:
            {   // the speed the target had where this ship now is, not the one it has ahead (its way turned meanwhile)
                V3 dv = OrbitPlan.VelocityOver(Target.ToWorld(Target.CoM), Target.Vel, r) - vel; double start = left - BurnTime(Math.Max(.1, dv.Len)) / 2; State = $"{(start > 0 ? $"TO MATCH ITS SPEED IN {FlightData.Time(start)}" : "MATCHING ITS SPEED")}: {dv.Len:0.0} M/S; {Off}";
                if (start > 0 && least == double.MaxValue) { v.Throttle = 0; v.Trans = new V3(); LaunchAutopilot.Aim(v, dv); return; }
                least = Math.Min(least, dv.Len); if (!(dv.Len < 2 && dv.Len > least + .3) && LaunchAutopilot.Burn(v, dv, .4) && Clock - PhaseClock < lead + 600) return;
                Quiet(v); Note($"beside it at {dv.Len:0.0} m/s, {Off.ToLowerInvariant()}; {LaunchAutopilot.DvLeft(v):0} m/s left"); if ((Target.ToWorld(Target.CoM) - r).Len > 25000) { Note("too far off: the way planned again"); Plan(); return; } Approach(); return;
            }
        }
    }

    // ---------- saving ----------
    public static JsonObject Save() => V == null || Target == null ? null : new JsonObject { ["vessel"] = V.Id, ["target"] = Target.Id, ["port"] = Port is { } p ? new JsonArray(p.x, p.y, p.z) : null };
    /// <summary>After the other autopilots are loaded: one of them flying for this one is taken up again, else the way is planned from where the vessel is.</summary>
    public static void Load(JsonObject j)
    {
        V = null; Way = null; Meet = null; State = ""; Log.Clear(); Phase = Done; LaunchAutopilot.WantPort = null; if (j == null) return; var v = Vessels.All.FirstOrDefault(o => o.Id == (int)j["vessel"]); var t = Vessels.All.FirstOrDefault(o => o.Id == (int)j["target"]); if (v == null || t == null) return;
        (int, int, int)? p = j["port"] is JsonArray a ? ((int)a[0], (int)a[1], (int)a[2]) : null; bool near = LaunchAutopilot.V == v && !LaunchAutopilot.ToOrbit, up = LaunchAutopilot.V == v && LaunchAutopilot.ToOrbit || OrbitAutopilot.V == v;
        if (near || up) { V = v; Target = t; Port = p; Clock = 0; orbits = 1; if (near) { LaunchAutopilot.WantPort = p; double th = Thrusters(v); LaunchAutopilot.Lean = th < 25; } Go(near ? Near : Orbiting); } else Start(v, t, p, out _);
    }
    public static string HudLine() => V == null ? Phase == Failed && Log.Count > 0 ? "\nDOCKING AUTOPILOT " + State : null : $"\nDOCKING AUTOPILOT ({V.Name.ToUpperInvariant()} TO {Target.Name.ToUpperInvariant()}): {names[Phase]}{(Phase is Near or Orbiting or Leaving ? "" : "  " + State)}";
}
