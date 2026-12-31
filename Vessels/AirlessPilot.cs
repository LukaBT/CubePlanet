namespace CubePlanet;

/// <summary>
/// Landing on worlds without air, and leaving them (VESSELS.md section 63). The other autopilots count on air: the landing one falls tail first and lets it slow the ship, the launch
/// one climbs out of it. The flight computer's and the pod's same buttons come here instead where there is none.
/// <para><b>Down</b>: from a round orbit that passes over the place, a small burn half way round lowers the path to just over the mountains; a braking distance before the place the
/// engines take all the speed off, steered to a point over it (the push that brings place and speed there in the time left, anew every tick); then straight down.</para>
/// <para><b>Parachutes</b>, where there is some air (Mars): the ship opens them on its way in, so far before the place that what they leave of its speed brings it there; near the ground it cuts them loose
/// and takes off the rest with its engines, as above. They take most of the speed of an orbit; alone, in air so thin, they would set it down at 50 to 200 m/s.</para>
/// <para><b>Up</b>: straight up off the ground, then leaning over half way while the highest point climbs to the height wanted, a coast up to it, and there into a round orbit.</para>
/// </summary>
public static class AirlessPilot
{
    public const int Around = 0, Lowering = 1, In = 2, Brake = 3, Down = 4, Landed = 5, Rise = 6, Lean = 7, CoastUp = 8, Round = 9, Done = 10, Failed = 11, Under = 12;
    static readonly string[] names = { "WAITING TO GO DOWN", "LOWERING THE ORBIT", "COMING IN", "BRAKING", "STRAIGHT DOWN", "LANDED", "LIFTING OFF", "CLIMBING", "COASTING UP", "INTO ORBIT", "IN ORBIT", "FAILED", "UNDER PARACHUTES" };
    public static Vessel V; public static int Phase = Done; public static double Clock; public static string State = ""; public static readonly List<string> Log = new(); public static bool Loud;
    /// <summary>Where it lands (the top of the ground there).</summary>
    public static V3 Top; static OrbitPlan.Goal goal; static double began, left, least, gate, still, reachAt; static bool steady; static double slow; const double Hover = 60; static V3 way;

    /// <summary>Is this a world for it: no air, or so little (Mars's: a hundredth of Earth's) that it hardly slows a ship? The landing autopilot that counts on
    /// air came down over Mars at 700 m/s, 7 km up and 12 km off.</summary>
    public static bool Here => VesselPhysics.DensityOverride == null && (Atmosphere.Airless || Atmosphere.Own != null && Atmosphere.Outside(World.R).Density < ThinAir);
    const double ThinAir = .06;
    static double Mu => PlanetBody.Mu;
    static double Push(Vessel v) => LaunchAutopilot.MaxThrust(v) / v.Mass;
    /// <summary>The push its engines give it once lit (m/s^2).</summary>
    static double Full(Vessel v) { var es = VesselPhysics.Get(v).Main.Where(e => (v.Engines.Count == 0 || v.Engines.Contains(e.Key))); return es.Sum(e => e.D.ThrustVac) / v.Mass; }
    /// <summary>How high its lowest part is over a height (m from the middle).</summary>
    static double Feet(Vessel v, double over) { V3 c = v.ToWorld(v.CoM), b = v.ToWorld(new V3(v.CoM.X, v.SMinY, v.CoM.Z)); return Math.Min(c.Len, b.Len) - over; }
    /// <summary>About how long it takes to lean over a little (s), hovering: by its wheels, its engines' gimbals at that throttle and how heavy it is to turn. Everything it steers by
    /// leaning goes no faster than that allows (a Starship of 770 t swung 23 m to and fro over the place for ever).</summary>
    static double Slow(Vessel v, double g)
    {
        var inf = VesselPhysics.Get(v); double full = 0, turn = inf.WheelTorque; foreach (var e in inf.Engines) if (!e.D.Rcs && v.Engines.Contains(e.Key)) full += e.D.ThrustVac; double thr = Math.Min(1, v.Mass * g / Math.Max(1, full)); foreach (var e in inf.Engines) if (!e.D.Rcs && v.Engines.Contains(e.Key)) turn += e.D.ThrustVac * thr * Math.Sin(e.D.Gimbal * Math.PI / 180) * (e.At - v.CoM).Len;
        V3 ax = v.Ex; double alpha = turn / Math.Max(1, M.Dot(ax, VesselPhysics.Mul(VesselPhysics.WorldInertia(v), ax))); return 1.5 + 2.8 * Math.Sqrt(.15 / Math.Max(1e-6, alpha));
    }
    /// <summary>The lowest it flies before it brakes: over the highest mountains, and where thin air has no grip yet.</summary>
    static double LowPass { get { if (Atmosphere.Airless) return World.R + LaunchAutopilot.AirTop + 500; double h = World.HMAX + 1000; while (h < LaunchAutopilot.AirTop && Atmosphere.Outside(World.R + h).Density > .0015) h += 250; return World.R + h; } }
    static double BrakeWay(double speed, double push, double g) => speed * speed / (2 * Math.Max(.2, .55 * push - g * .3));

    // ---------- parachutes, in what air there is
    /// <summary>Those it has, if they slow it to well under its speed in orbit.</summary>
    static List<(VesselPart.ParachuteDef d, double g, bool open)> Chutes(Vessel v) { var l = Parachutes.Left(v); return l.Count > 0 && Settled(v, l) < .5 * Math.Sqrt(Mu / World.R) ? l : new(); }
    static double Tail(Vessel v) => VesselPhysics.Get(v).CdA[3];
    /// <summary>What it falls at under them near the ground (m/s).</summary>
    static double Settled(Vessel v, List<(VesselPart.ParachuteDef d, double g, bool open)> l) => Math.Sqrt(2 * v.Mass * PlanetBody.Gravity(World.R) / (Math.Max(1e-6, Atmosphere.Outside(World.R).Density) * (l.Sum(c => c.d.CdA) + Tail(v))));
    /// <summary>How much height its engines need to take all its speed off, at half their push (m): what it sinks and falls through meanwhile; and how far it goes on along the ground.</summary>
    static (double high, double along) Need(V3 vel, V3 up, double push, double g) { double s = vel.Len, t = s / Math.Max(.3, .5 * push - g * .5), sink = Math.Max(0, -M.Dot(vel, up)); return (.7 * sink * t + .35 * g * t * t + 60, .5 * (vel + up * sink).Len * t); }
    /// <summary>Opened here and now: how far along the ground they and then its engines bring it (m), and how fast it is when those start.</summary>
    static (double along, double speed) Way(Vessel v, V3 r, V3 vel, List<(VesselPart.ParachuteDef d, double g, bool open)> l)
    {
        double m = v.Mass, cda = Tail(v), push = Full(v), end = Top.Len + 150; V3 from = M.Nrm(r); const double h = .5; for (double t = 0; t < 900; t += h)
        {
            V3 up = M.Nrm(r); double s = Math.Max(1, vel.Len), g = PlanetBody.Gravity(r.Len), rho = Atmosphere.Outside(r.Len).Density; var (need, on) = Need(vel, up, push, g); V3 flat = vel - up * M.Dot(vel, up);
            if (r.Len - end <= need || r.Len < end) return (Math.Acos(Math.Clamp(M.Dot(from, up), -1, 1)) * World.R + on, s);
            V3 a = up * (flat.Len2 / r.Len - g) - vel * ((Parachutes.PullOf(l, m, rho, s) * Math.Min(1, t / 4) + .5 * rho * s * s * cda) / (m * s)); vel += a * h; r += vel * h;
        }
        return (0, vel.Len);
    }
    /// <summary>The height over the place it brakes to: over anything round it on the way.</summary>
    static void SetGate(V3 vel, V3 up) { double high = 120; V3 u = M.Nrm(Top), back = M.Nrm(vel - up * M.Dot(vel, up)) * -1; for (int i = 0; i <= 12; i++) { V3 q = M.Nrm(u * World.R + back * (i * 150)); high = Math.Max(high, LandingSite.Ground(q).h + World.R - Top.Len + 120 - i * 15); } gate = high; }

    // ---------- can it?
    public static LandingSite.Verdict Look(Vessel v, LandingSite.Spot s, double have) => Turning.Stars(() => LookNow(v, s, have));
    static LandingSite.Verdict LookNow(Vessel v, LandingSite.Spot s, double have)
    {
        var res = new LandingSite.Verdict { Spot = s, Have = have }; LandingSite.Verdict No(string why) { res.Why = why; return res; } if (!s.Ok) return No(s.Why); if (VesselPhysics.Get(v).Main.Count == 0) return No("THIS VESSEL HAS NO ENGINES"); if (OrbitAutopilot.OnGround(v)) return No("IT STANDS ON THE GROUND: FLY INTO AN ORBIT FIRST"); if (Bearings.Of(v) != null) return No("UNDOCK FIRST");
        V3 r = v.ToWorld(v.CoM), n = M.Nrm(M.Cross(r, v.Vel)); var el = OrbitPlan.Of(r, v.Vel); if (el.Ecc >= 1 || el.PeriAlt < LaunchAutopilot.AirTop) return No("IT IS NOT IN AN ORBIT");
        double usual = Math.Max(OrbitPlan.Floor + 1000, MoonPilot.Usual(World.Planet)); bool asIs = el.PeriAlt > OrbitPlan.Floor && el.ApoAlt < usual * 2 && el.Ecc < .03; res.Goal = new OrbitPlan.Goal { Peri = asIs ? el.PeriAlt : usual, Apo = asIs ? el.ApoAlt : usual, Near = asIs ? 3000 : 1000, PlaneNear = .004 }; LandingSite.Aim(v, s.Top, res.Goal); V3 to = res.Goal.Normal.Value; res.Turn = Math.Acos(Math.Clamp(M.Dot(n, to), -1, 1));
        double low = LowPass, speed = Math.Sqrt(Mu / low), a = Full(v), g = PlanetBody.Gravity(World.R); res.DownDv = speed * (1.12 + .6 * g / Math.Max(g, a)) + Math.Sqrt(2 * g * 600) + 60 + g * 170; if (Chutes(v) is { Count: > 0 } ch) res.DownDv = speed * .06 + Settled(v, ch) * (1.6 + .8 * g / Math.Max(g, a)) + Math.Sqrt(2 * g * 600) + 60 + g * 80; // (and the hover till it stands still over the place)
        res.Orbit = OrbitAutopilot.Look(v, res.Goal, have, res.DownDv); res.Dv = res.Orbit.Dv; res.Twr = a / g; var main = VesselPhysics.Get(v).Main; double ve = main.Sum(e => e.D.ThrustVac) / main.Sum(e => e.D.MassFlow); res.LeftKg = v.Mass * (Math.Exp(-res.Dv / ve) - Math.Exp(-have / ve));
        if (!res.Orbit.Ok) return No(res.Orbit.Why); if (res.Twr < 1.6) return No($"TOO HEAVY TO LAND: THRUST TO WEIGHT {res.Twr:0.00}"); res.Ok = true; return res;
    }

    // ---------- starting
    static void Take(Vessel v, int phase) { if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (MoonPilot.V == v) MoonPilot.Abort(); DockAutopilot.Yield(v); if (VesselDocking.Assist == v) VesselDocking.StopAssist(); V = v; Clock = still = 0; Log.Clear(); v.Sas = true; v.HoldSpin = false; v.Throttle = 0; if (v.Engines.Count == 0) VesselSplit.Light(v); Go(phase); }
    public static bool Land(Vessel v, V3 top, out string why) { string w = null; bool ok = Turning.Stars(() => LandNow(v, top, out w)); why = w; return ok; }
    static bool LandNow(Vessel v, V3 top, out string why)
    {
        if (OrbitAutopilot.OnGround(v)) { why = "it stands on the ground already"; return false; } V3 r = v.ToWorld(v.CoM); var el = OrbitPlan.Of(r, v.Vel); Top = top; double off = Math.Asin(Math.Clamp(M.Dot(el.Normal, M.Nrm(Then(r, v.Vel, BrakeAngle(v) + Math.PI))), -1, 1)) * World.R; if (el.Ecc >= .2 || el.PeriAlt < LaunchAutopilot.AirTop || Math.Abs(off) > 3000) { why = $"it has to be in an orbit that passes over the place (it passes {Math.Abs(off) / 1000:0.0} km beside it): land from the flight computer"; return false; }
        Top = Turning.Ground(() => LandingSite.Loaded(top)); Take(v, Around); gate = 0; why = "Landing autopilot: down without air (time warp: . and ,)"; Note($"to the place {Ahead(r, v.Vel) * World.R / 1000:0} km on, {(r.Len - World.R) / 1000:0.0} km up; {LaunchAutopilot.DvLeft(v, true):0} m/s in its tanks, {Full(v) / PlanetBody.Gravity(World.R):0.0} times its weight in thrust"); if (Parachutes.Left(v) is { Count: > 0 } packed && Chutes(v).Count == 0) Note(Atmosphere.Airless ? "its parachutes stay packed: there is no air here" : $"its parachutes stay packed: under them it would still fall at {Settled(v, packed):0} m/s here"); return true;
    }
    public static bool Launch(Vessel v, OrbitPlan.Goal g, out string why) { string w = null; bool ok = Turning.Stars(() => LaunchNow(v, g, out w)); why = w; return ok; }
    static bool LaunchNow(Vessel v, OrbitPlan.Goal g, out string why)
    {
        double tw = LaunchAutopilot.ThrustToWeight(v).full; if (VesselPhysics.Get(v).Pod == null) { why = "this vessel has no vessel control or command pod"; return false; } if (tw < 1.2) { why = $"too heavy to lift off: thrust to weight {tw:0.00}"; return false; }
        V3 r = v.ToWorld(v.CoM), u = M.Nrm(r), n = g.Normal ?? (g.Inc is { } inc && inc >= Math.Abs(Math.Asin(u.Y)) ? Plane(u, inc) : M.Nrm(new V3(0, 1, 0) - u * u.Y)); n = OrbitPlan.Over(n, r); way = M.Nrm(M.Cross(n, u)); goal = g; Take(v, Rise); why = "Launch autopilot: up into orbit without air (time warp: . and ,)"; return true;
    }
    /// <summary>The plane of an orbit tilted so much to the equator that passes over a place, going up to the north there.</summary>
    static V3 Plane(V3 u, double inc) { double lat = Math.Asin(u.Y), s = Math.Clamp(Math.Cos(inc) / Math.Max(1e-6, Math.Cos(lat)), -1, 1); V3 e = M.Nrm(M.Cross(new V3(0, 1, 0), u)), nn = M.Cross(u, e), d = e * s + nn * Math.Sqrt(1 - s * s); return M.Nrm(M.Cross(u, d)); }
    public static void Abort() { if (V != null) Quiet(V); V = null; Phase = Done; State = ""; }
    static void Go(int p) { Phase = p; began = Clock; least = double.MaxValue; Note(names[p].ToLowerInvariant()); }
    static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Loud) Console.WriteLine("AIRLESS " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); if (V != null) Quiet(V); V = null; Phase = Failed; State = "FAILED: " + why; }

    /// <summary>The angle along the orbit to the place.</summary>
    static double Ahead(V3 r, V3 vel, double least = 0) { double a = LaunchAutopilot.Ahead(r, Then(r, vel, least), M.Nrm(M.Cross(r, vel))); return a < 0 ? a + 2 * Math.PI : a; }
    /// <summary>The place as it will be when the ship comes over it (the ground turns on under the orbit), at least so far along the orbit from here (rad).</summary>
    static V3 Then(V3 r, V3 vel, double least)
    {
        V3 at = Turning.FromGround(Top); if (!Turning.InStars) return at; double per = Kepler.Shape(r, vel, Mu).period, t = 0; V3 n = M.Nrm(M.Cross(r, vel)); if (double.IsInfinity(per)) return at;
        for (int i = 0; i < 8; i++) { double a = LaunchAutopilot.Ahead(r, Turning.Later(at, t), n); while (a < least) a += 2 * Math.PI; t = a / (2 * Math.PI) * per; } return Turning.Later(at, t);
    }
    /// <summary>The angle before the place at which the braking begins; before which the orbit is lowered: half round before that.</summary>
    internal static double BrakeAngle(Vessel v) { double low = LowPass, g = PlanetBody.Gravity(low); return (BrakeWay(Math.Sqrt(Mu / low), Full(v), g) + 300) / low; }
    static double Till(V3 r, V3 vel, double angle) { var s = Kepler.Shape(r, vel, Mu); double d = Ahead(r, vel, angle) - angle; if (d < 0) d += 2 * Math.PI; return d / (2 * Math.PI) * s.period; }
    /// <summary>The longest tick (s).</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : Phase is Around or In or CoastUp ? Math.Clamp((left - OrbitAutopilot.Lead(V)) / 2, .1, 60) : .1;

    /// <summary>The push wanted (m/s^2, world) turned into attitude and throttle; tip: the most it leans from straight up (rad).</summary>
    static void Steer(Vessel v, V3 acc, double tip = 10)
    {
        double a = Push(v); V3 up = M.Nrm(v.ToWorld(v.CoM)); if (tip < 3) { double s = Math.Max(.05, M.Dot(acc, up)); V3 h = acc - up * M.Dot(acc, up); double most = s * Math.Tan(tip); if (h.Len > most) h = h * (most / h.Len); acc = up * s + h; }
        double off = LaunchAutopilot.Aim(v, acc); v.Trans = new V3(); v.Throttle = a <= 0 ? 0 : off < .35 ? Math.Clamp(acc.Len / a, 0, 1) : off < .9 ? Math.Clamp(acc.Len / a, 0, 1) * .4 : 0; if (v.Throttle > 0 && v.Engines.Count == 0) VesselSplit.Light(v);
    }
    /// <summary>Round the planet it flies by the stars; near the ground, by the ground.</summary>
    public static void Step(double dt) { if (V == null) return; if (Phase is In or Under or Brake or Down or Landed or Rise) Turning.Ground(() => StepNow(dt)); else Turning.Stars(() => StepNow(dt)); }
    static void StepNow(double dt)
    {
        if (V == null) return; if (!Vessels.All.Contains(V)) { Fail("the vessel is gone"); return; } LaunchAutopilot.Thrifty = Phase is Around or In or CoastUp; var v = V; Clock += dt; V3 r = v.ToWorld(v.CoM), vel = v.Vel, up = M.Nrm(r); V3 seen = Turning.Seen(r, vel), pull = Turning.Pull(r, vel); double g = PlanetBody.Gravity(r.Len) - (seen.Len2 - Math.Pow(M.Dot(seen, up), 2)) / r.Len;
        if (Phase is not (Around or Landed) && SideBoosters.DropSpent(v, out _) is { } off) { Note(off); return; } // (boosters at its sides, dry)
        if (Phase is not (Around or Landed) && LaunchAutopilot.DvLeft(v, true) < 1) { string s = VesselPhysics.Get(v).Decouplers.Count == 0 ? "No more" : VesselSplit.Stage(v); if (s.StartsWith("No more")) { Fail($"out of propellant {Feet(v, World.R) / 1000:0.0} km up"); return; } Note(s); }
        switch (Phase)
        {
            case Around:
                {
                    left = Till(r, vel, BrakeAngle(v) + Math.PI); State = $"LANDING: THE WAY DOWN BEGINS IN {FlightData.Time(left)}"; if (left > OrbitAutopilot.Lead(v)) { Quiet(v); return; } LaunchAutopilot.Aim(v, vel * -1); double dv = (vel - OrbitPlan.Level(r, vel, LowPass)).Len; if (left <= Math.Max(dt, OrbitAutopilot.BurnTime(v, dv) / 2)) Go(Lowering); return;
                }
            case Lowering:
                {
                    V3 want = OrbitPlan.Reach(r, vel, LowPass), dv = want - vel; least = Math.Min(least, dv.Len); State = $"LANDING: LOWERING THE ORBIT, {dv.Len:0.0} M/S TO GO"; if (!(dv.Len < 2 && dv.Len > least + .15) && LaunchAutopilot.Burn(v, dv, .1) && Clock - began < 400) return;
                    Quiet(v); Note($"its lowest point {OrbitPlan.Of(r, v.Vel).PeriAlt / 1000:0.0} km up, {LaunchAutopilot.DvLeft(v, true):0} m/s left"); Go(In); return;
                }
            case In:
                {
                    double a = Full(v), dist = Ahead(r, vel) * r.Len, brake = BrakeWay(vel.Len, a, PlanetBody.Gravity(r.Len)); var ch = Chutes(v); double rest = 0; if (ch.Count > 0) (brake, rest) = Way(v, r, vel, ch); if (dist > 1.7 * Math.PI * r.Len) dist -= 2 * Math.PI * r.Len; /* (past it. It begins more than half way round before the place: not that) */ left = Math.Max(0, (dist - brake) / vel.Len); State = $"LANDING: {Math.Abs(dist) / 1000:0.0} KM TO THE PLACE, {(ch.Count > 0 ? "PARACHUTES" : "BRAKES")} IN {FlightData.Time(left)}"; if (left > OrbitAutopilot.Lead(v)) { Quiet(v); return; }
                    LaunchAutopilot.Aim(v, vel * -1); if (left > dt) return;
                    // the point over the place it steers to: higher than anything round it
                    SetGate(vel, up); if (ch.Count > 0) { int n = Parachutes.OpenReady(v); Note($"{n} parachute{(n == 1 ? "" : "s")} opening {dist / 1000:0.0} km before the place, {Feet(v, Top.Len) / 1000:0.0} km over it, {vel.Len:0} m/s; its engines take the last {rest:0}"); Go(Under); return; } Note($"braking {dist / 1000:0.0} km before the place, {vel.Len:0} m/s, to {gate:0} m over it"); Go(Brake); left = 3 * dist / Math.Max(1, vel.Len) * .98; slow = Slow(v, PlanetBody.Gravity(r.Len)); Note($"it takes {slow:0.0} s to lean over"); return;
                }
            case Under:
                {   // tail first, till its engines just have room enough for what is left; then loose of them
                    if (Parachutes.AnyReady(v)) Parachutes.OpenReady(v); LaunchAutopilot.Aim(v, vel * -1); v.Throttle = 0; double s = vel.Len, h = Feet(v, Top.Len) - gate, gr = PlanetBody.Gravity(r.Len), a = Full(v); V3 over = M.Nrm(Top) * (Top.Len + gate + (r.Len - Feet(v, 0))), d = over - r; State = $"LANDING: UNDER PARACHUTES, {s:0} M/S, {Feet(v, Top.Len):0} M UP";
                    if (h > Need(vel, up, a, gr).high * 1.1 && (Parachutes.Areas(v).open > 0 || Clock - began < 5)) return; // (they take a moment to come out)
                    string cut = Parachutes.Areas(v).open > 0 ? Parachutes.Cut(v) : "no parachute left"; Note($"{cut}: {s:0} m/s, {Feet(v, Top.Len):0} m up, {d.Len:0} m from the point over the place"); Go(Brake); left = 3 * d.Len / Math.Max(1, s) * .98; slow = Slow(v, gr); return;
                }
            case Brake:
                {   // place and speed at the point over it in the time left, and nothing but its own weight to carry then: the push fades as it comes there, and it is upright (Apollo's way)
                    left -= dt; V3 over = M.Nrm(Top) * (Top.Len + gate + (r.Len - Feet(v, 0))), end = M.Nrm(Top) * -4, d = over - r; double T = Math.Max(left, slow * 1.2); V3 acc = d * (12 / (T * T)) - (vel + end) * (6 / T) + up * PlanetBody.Gravity(r.Len) - pull; double most = Push(v); if (acc.Len > most && most > 0) { left += dt * .6; acc = acc * (most / acc.Len); }
                    // (never below the line down to it: the ground rises towards it)
                    double feet = Feet(v, Top.Len); if (feet < 60 && d.Len > 60) acc += up * Math.Min(g * 2, (60 - feet) * .2); Steer(v, acc); State = $"LANDING: BRAKING, {vel.Len:0} M/S, {d.Len:0} M FROM THE POINT OVER THE PLACE";
                    V3 flat = vel - up * M.Dot(vel, up), aside = d - up * M.Dot(d, up); if (left < slow * 1.2 && vel.Len < 25 || feet < gate + 25 && flat.Len < 3 && aside.Len < 60) { Note($"over the place: {feet:0} m up, {aside.Len:0.0} m beside it, {vel.Len:0.0} m/s"); int legs = LandingLegBehavior.SetAll(v, true); if (legs > 0) Note($"{legs} landing legs out"); steady = false; reachAt = 0; Go(Down); } if (Clock - began > 900) Fail("could not brake to the place"); return;
                }
            case Down:
                {
                    double h = Feet(v, Top.Len), a = Math.Max(.1, Push(v)), gr = PlanetBody.Gravity(r.Len), down = -M.Dot(vel, up); V3 pl = M.Nrm(Top), aside = Top - r; aside -= pl * M.Dot(aside, pl); V3 flat = vel - up * M.Dot(vel, up);
                    // first it stops over the place, Hover up: sideways only as fast as it can stop again leaning no more than Lean0 (under little gravity that is little: asked for
                    // more it swung across the place and back till it fell over); then down, upright, only holding still
                    double wide = aside.Len, fast = flat.Len; if (!steady && h < Hover + 30 && wide < LandingSite.Foot && fast < .35 && (wide < 2.5 || Clock - began > 150 && LandingSite.LevelUnder(r + flat * (slow / .42)) || Clock - began > 300)) { steady = true; /* (beside the flat place the ground may step: there a leg hung over a hole and it fell over) */ Note($"still over the place, {h:0} m up, {wide:0.0} m from its middle"); int lv = LandingLegBehavior.Level(v); if (lv > 0) Note($"{lv} landing legs reach farther down to the ground under them"); } if (steady && h > 12 && (wide > LandingSite.Foot * 1.6 || fast > 1.2)) steady = false;
                    double tip = steady ? .1 : .3, want = steady ? Math.Max(1, Math.Min(12, Math.Sqrt(2 * .3 * Math.Max(.1, a - gr) * Math.Max(0, h - 4)) * .6)) : Math.Clamp((h - Hover) * .2, -2, 18); if (steady && h < 15) want = Math.Min(want, 1.2);
                    // (over the place it only holds still; else towards it, never so slowly that the lean it takes is too small for its steering)
                    double pace = steady || wide < 1.5 ? 0 : Math.Max(.6, Math.Min(6, wide * .13 / slow)); V3 go = wide < .1 ? new V3() : aside * (pace / wide), acc = up * (gr + (down - want) * .9) + (go - flat) * (.42 / slow) - pull; /* (what the turning ground would carry it aside with) */ double side = LandingAutopilot.SidePush(v); if (side > 0 && h < 60 && wide < 40) { V3 ask = LandingAutopilot.Over(aside * -1, flat) - pull; double s = Math.Min(ask.Len, side); acc = up * (gr + (down - want) * .9) + (ask.Len > s ? ask * ((ask.Len - s) / ask.Len) : new V3()); Steer(v, acc, tip); V3 way = M.Nrm(ask), own = new(M.Dot(way, v.Ex), M.Dot(way, v.Ey), M.Dot(way, v.Ez)); if (ask.Len > .02) v.Trans = own * (s / Math.Max(side, Thrusters.Force(v, own) / v.Mass)); } /* (strong thrusters move it over the place, upright) */ else Steer(v, acc, tip); if (Loud && (int)(Clock / 4) != (int)((Clock - dt) / 4)) Console.WriteLine($"AIRLESS   {h:0.0} m up, {down:0.0} down (wants {want:0.0}), {wide:0.0} beside, {flat.Len:0.00} sideways, leans {Math.Acos(Math.Clamp(M.Dot(v.Ey, up), -1, 1)) * 57.3:0.0}, throttle {v.Throttle:0.00}, contacts {VesselPhysics.Last.Contacts}"); State = $"LANDING: {Math.Max(0, h):0.0} M UP, {down:0.0} M/S DOWN, {wide:0.0} M BESIDE THE PLACE";
                    still = VesselPhysics.Last.Contacts > 0 && vel.Len < 1 || v.Asleep || h < 1 && vel.Len < .3 ? still + dt : 0; if (VesselPhysics.Last.Contacts > 0 && h < 4) { Quiet(v); if (Clock >= reachAt) { reachAt = Clock + .4; if (LandingLegBehavior.Level(v, null, true) is > 0 and var lower) { still = 0; Note($"a foot is on the ground: {lower} landing legs reach down to it"); } } } /* (one that hung beside a step in the ground: the ship stood upright, was called landed, and tipped over onto it in the next seconds) */ if (still > 1.5 || v.Asleep) { Quiet(v); Note($"landed {wide:0.0} m from the place, leaning {Math.Acos(Math.Clamp(M.Dot(v.Ey, up), -1, 1)) * 180 / Math.PI:0.0} degrees; {LaunchAutopilot.DvLeft(v, true):0} m/s left"); if (M.Dot(v.Ey, up) < .9) { Fail("it fell over"); return; } Go(Landed); State = "LANDED"; V = null; return; } if (Clock - began > 600) Fail("could not settle"); return;
                }
            case Rise:
                {   // straight up till it is clear of what stands round it
                    double h = Feet(v, 0) - (World.R + Math.Max(0, LandingSite.Ground(up).h)); v.Asleep = false; Steer(v, up * Math.Min(Push(v), Math.Max(PlanetBody.Gravity(r.Len) * 2.2, 12)), .2); if (Push(v) <= 0) { VesselSplit.Light(v); v.Throttle = 1; } State = $"LAUNCH: {h:0} M UP"; if (h > 150) { LandingLegBehavior.SetAll(v, false); Go(Lean); } if (Clock - began > 120) Fail("it does not lift off"); return;
                }
            case Lean:
                {   // half over, till it would coast up to the height wanted
                    double to = World.R + Math.Max(goal.Peri, OrbitPlan.Floor); var s = Kepler.Shape(r, vel, Mu); V3 flat = M.Nrm(M.Cross(M.Cross(up, way), up)); double rise = M.Dot(vel, up); V3 dir = M.Nrm(up * (rise < 25 ? 1.6 : 1) + flat); State = $"LAUNCH: CLIMBING, {(r.Len - World.R) / 1000:0.0} KM, COASTS TO {(Math.Min(s.apo, 9e9) - World.R) / 1000:0.0} KM";
                    if (s.apo >= to || s.e >= 1) { Quiet(v); Note($"engines off {(r.Len - World.R) / 1000:0.0} km up at {vel.Len:0} m/s, coasting to {(s.apo - World.R) / 1000:0.0} km"); Go(CoastUp); return; } double near = (to - s.apo) / Math.Max(50, vel.Len); Steer(v, dir * Math.Min(Push(v), Math.Max(PlanetBody.Gravity(r.Len) * 1.6, Math.Min(25, 3 + near * 2))), 1.2); if (Clock - began > 900) Fail("too weak to climb"); return;
                }
            case CoastUp:
                {
                    var s = Kepler.Shape(r, vel, Mu); double t = M.Dot(r, vel) <= 0 ? 0 : Top0(r, vel), dv = Math.Sqrt(Mu / s.apo) - (M.Cross(r, vel).Len / s.apo); left = Math.Max(0, t - OrbitAutopilot.BurnTime(v, dv) / 2); State = $"LAUNCH: COASTING UP, INTO ORBIT IN {FlightData.Time(left)}"; if (left > OrbitAutopilot.Lead(v)) { Quiet(v); return; } var (p, w) = Kepler.Propagate(r, vel, Mu, t); LaunchAutopilot.Aim(v, OrbitPlan.Level(p, w, p.Len) - w); if (left <= dt) Go(Round); return;
                }
            case Round:
                {
                    V3 want = OrbitPlan.Level(r, vel, r.Len), dv = want - vel; least = Math.Min(least, dv.Len); State = $"LAUNCH: INTO ORBIT, {dv.Len:0.0} M/S TO GO"; if (!(dv.Len < 2 && dv.Len > least + .15) && LaunchAutopilot.Burn(v, dv, .12) && Clock - began < 900) return;
                    Quiet(v); var e = OrbitPlan.Of(r, v.Vel); Note($"in orbit: {e.PeriAlt / 1000:0.0} x {e.ApoAlt / 1000:0.0} km; {LaunchAutopilot.DvLeft(v, true):0} m/s left"); var gl = goal; V = null; Go(Done); State = "IN ORBIT"; if (OrbitAutopilot.Look(v, gl, LaunchAutopilot.DvLeft(v, true)) is { Ok: true, Plan: { Dv: > 2 } }) { DockAutopilot.Calling = DockAutopilot.V == v; OrbitAutopilot.Start(v, gl, out _); DockAutopilot.Calling = false; } return;
                }
        }
    }
    /// <summary>Seconds till a rising body's highest point.</summary>
    static double Top0(V3 r, V3 v) { double lo = 0, hi = 10; while (hi < 1e7 && Kepler.Propagate(r, v, Mu, hi) is var (p, w) && M.Dot(p, w) > 0) hi *= 1.5; for (int i = 0; i < 50; i++) { double m = (lo + hi) / 2; var (p, w) = Kepler.Propagate(r, v, Mu, m); if (M.Dot(p, w) > 0) lo = m; else hi = m; } return hi; }
    public static string HudLine() => V == null ? Phase == Failed && Log.Count > 0 ? "\nAUTOPILOT " + State : null : "\n" + State;
}
