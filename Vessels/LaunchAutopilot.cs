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
    public const double Standoff = 150, ArriveBehind = 3000, MaxAccel = 25;
    /// <summary>The parking orbit: this far over the top of the air (m; Earth's air ends at 66 km, so 72 km there).</summary>
    public const double ParkAbove = 6000; public static double ParkAlt => AirTop + ParkAbove;
    /// <summary>The climb's heights (TurnFrom, TurnTo, KickAlt, InsertAlt, TopAt, the reference tilts) were tuned on Earth, whose air ends 66 km up
    /// (<see cref="AirTop"/>): on any world they are taken as that share of its air's depth (Titan's ends at 29 km: 0.44), Earth's unchanged.</summary>
    public const double TunedAirTop = 66000; public static double AirScale => AirTop / TunedAirTop; static double Ins => InsertAlt * AirScale;
    /// <summary>The climb's heights in the air (TurnFrom, TurnTo, KickAlt, the reference tilts) were tuned on Earth: here they are where the air
    /// has thinned to the same share of the ground's pressure as there (Earth's own heights on Earth; in Titan's deep air higher up). The
    /// Earth they were tuned on: a 300 km planet, air of 293 K ending 66 km up (<see cref="TunedAirTop"/>), 9.81 m/s^2.</summary>
    public static double SameAir(double hEarth)
    {
        if (sameR != R || sameKind != Atmosphere.Index || !ReferenceEquals(samePlanet, World.Planet)) { sameAt.Clear(); sameR = R; sameKind = Atmosphere.Index; samePlanet = World.Planet; }
        if (sameAt.TryGetValue(hEarth, out double h0)) return h0;
        double f = EarthRatio(hEarth), p0 = Atmosphere.Outside(R).Bar, top = AirTop, h = hEarth * AirScale;
        if (f > 1e-9 && p0 > 0 && hEarth < TunedAirTop)
        {   // (the share falls with height: halved till it is found)
            double lo = 0, hi = top; for (int i = 0; i < 60; i++) { double mid = (lo + hi) / 2; if (Atmosphere.Outside(R + mid).Bar / p0 > f) lo = mid; else hi = mid; }
            h = (lo + hi) / 2; if (Math.Abs(h - hEarth) < .5) h = hEarth;
        }
        return sameAt[hEarth] = h;
    }
    /// <summary>The height on the Earth the climb was tuned on where the air is as thin (a share of the ground's) as here at h.</summary>
    public static double EarthAltOf(double h)
    {
        double p0 = Atmosphere.Outside(R).Bar; if (p0 <= 0) return h / Math.Max(AirScale, 1e-6); double f = Atmosphere.Outside(R + h).Bar / p0; if (f <= 0) return TunedAirTop;
        double lo = 0, hi = TunedAirTop; for (int i = 0; i < 60; i++) { double mid = (lo + hi) / 2; if (EarthRatio(mid) > f) lo = mid; else hi = mid; }
        double e = (lo + hi) / 2; return Math.Abs(e - h) < .5 ? h : e;
    }
    static double EarthRatio(double h) => Atmosphere.Ratio(TunedR + h, TunedR, TunedAirTop, CubePlanet.Gas.MolarMass[CubePlanet.Gas.Air], 293, PlanetBody.G0);
    const double TunedR = 300000; static readonly Dictionary<double, double> sameAt = new(); static double sameR = -1; static int sameKind = -1; static PlanetDef samePlanet;
    /// <summary>The dynamic pressures it climbs under (MaxQ, GuidedMaxQ) were tuned in Earth's gravity: elsewhere in that share of it (Titan: 0.12).</summary>
    public static double GScale => VesselPhysics.SurfaceG(V?.ToWorld(V.CoM) ?? new V3(0, R, 0)) / PlanetBody.G0;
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
        Guided = beta >= GuidedBeta && VesselPhysics.Get(v).Decouplers.Count > 0; 
        if (Guided)
        {   // how light it is for its booster: 0 the 5,000 t Starship (thrust to weight 1.26), 1 the tanker (1.7 and up)
            Direct = false; MaxQ = GuidedMaxQ; var low = SideBoosters.First(v);
            V3 at = v.ToWorld(v.CoM); double tw = low.Sum(e => e.D.Thrust(VesselPhysics.BarAt(at))) / (v.Mass * VesselPhysics.SurfaceG(at)); Light = Math.Clamp((tw - 1.3) / .4, 0, 1);
            GuidedDrift = .34 - .15 * Light; KickTilt = 3 + 5 * Light; KickAlt = 600 - 250 * Light; AoaMax = 3 + 2 * Light;
        }
        if (Environment.GetEnvironmentVariable("CP_KICK") is string kk && kk.Split(',') is { Length: >= 2 } k2) // (tuning: kick height, angle[, insertion height])
        { var ci = System.Globalization.CultureInfo.InvariantCulture; KickAlt = double.Parse(k2[0], ci); KickTilt = double.Parse(k2[1], ci); if (k2.Length > 2) InsertAlt = double.Parse(k2[2], ci); }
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
    /// <summary>
    /// The guided climb, for a very heavy, slender rocket (mass over drag area over <see cref="GuidedBeta"/>: the 5,000 t Starship, about
    /// 85,000 kg/m^2), which the air hardly brakes but whose low thrust to weight makes every second of climbing cost (VESSELS.md section 26):
    /// <list type="bullet">
    /// <item>first stage: straight up to <see cref="KickAlt"/>, tipped <see cref="KickTilt"/> toward the orbit, then along its velocity
    /// (a gravity turn: no thrust spent turning), full throttle held under <see cref="GuidedMaxQ"/> of dynamic pressure and 2.5 g;</item>
    /// <item>after staging: closed-loop guidance straight into the transfer orbit (its lowest point <see cref="InsertAlt"/> up, out of the
    /// air, its highest at the target's height): each step the climb rate wanted is planned so the height and a zero climb rate are
    /// reached together when the speed is (the radial acceleration linear in the time left), the rest of the thrust along the orbit;</item>
    /// <item>no parking orbit, no phasing, no transfer burn: the launch window puts the target a little ahead of where the rocket's
    /// apoapsis will be, and the rendezvous closes it at the cheapest time (<see cref="PlanTime"/>).</item>
    /// </list>
    /// Searched with a model of the climb before (kick height and angle, propellant split, insertion height): inserting into the 67 x
    /// 90 km transfer orbit leaves about 47 m/s more than a 72 km parking orbit and a transfer, and 15 more than a 67 km one.
    /// </summary>
    public static bool Guided;
    public const double GuidedBeta = 40000, GuidedMaxQ = 35000; public static double InsertAlt = 67000, KickAlt = 600, KickTilt = 3;
    /// <summary>How much the target's lead changes from liftoff to the rocket's first apoapsis on the guided climb (rad, measured with the
    /// Starship); how far ahead of the apoapsis the target should then be (m).</summary>
    public static double GuidedDrift = .34; public const double GuidedAhead = 1500;
    /// <summary>
    /// The first stage's climb (the velocity's tilt from vertical, degrees, by height, km), from the best of the kicks tried in the game
    /// (600 m, 3 degrees; staging climbing about 510 m/s). A plain gravity turn was touchy: a kick of 2.0, 2.25 or 2.5 degrees staged
    /// climbing 470, 360 or 30 m/s (the 35 kPa limit throttles it down and the turn feeds on itself), and the second stage only makes orbit
    /// from about 450 to 650. So above 1.5 km the booster steers back onto this profile, at most <see cref="AoaMax"/> off its velocity.
    /// </summary>
    static readonly double[] RefAlt = { 0, .6, 1.4, 2.7, 4.4, 6.6, 9.4, 12.6, 16.4, 20.6, 25.3, 30, 40 }, RefTilt = { 0, 2.0, 4.3, 9.9, 16.9, 24.8, 32.6, 39.7, 45.9, 50.9, 54.8, 58.0, 63.0 },
        RefTiltLight = { 0, 8.0, 14.0, 20.0, 27.0, 33.0, 40.5, 49.0, 58.5, 68.0, 76.0, 82.0, 87.0 };
    public static double AoaMax = 3;
    /// <summary>The guided climb's first stage goes no further than this (m up, m/s): the 5,000 t Starship's stages at 26.8 km, 910 m/s.</summary>
        public const double ShipShare = 60, TopAt = 76000; static double Light;
    static double RefTiltAt(double altKm)
    {
        int i = 1; while (i < RefAlt.Length - 1 && RefAlt[i] < altKm) i++;
        double t = Math.Clamp((altKm - RefAlt[i - 1]) / (RefAlt[i] - RefAlt[i - 1]), 0, 1); double T(double[] a) => a[i - 1] + (a[i] - a[i - 1]) * t; return T(RefTilt) + (T(RefTiltLight) - T(RefTilt)) * Light;
    }
    /// <summary>Stages dropped on this climb (the guided climb's second stage is guided into orbit).</summary>
    static int staged; static bool topBurn; static int wayUp; // (how the second stage goes up: 1 along its path and a burn at the top, 2 steered all the way)
    static double airTop = -1, airR; static PlanetDef airPlanet; static int airKind;
    /// <summary>Where the air ends (m up): its density 0 from there.</summary>
    public static double AirTop { get { if (airTop < 0 || airR != R || airKind != Atmosphere.Index || !ReferenceEquals(airPlanet, World.Planet)) { airR = R; airKind = Atmosphere.Index; airPlanet = World.Planet; if (Atmosphere.Airless) return airTop = HMAX + 500; double h = 20000; // (no air: what the mountains leave)
             while (h < 400000 && Atmosphere.Outside(R + h).Density > 0) h += 250; airTop = h; } return airTop; } }
    /// <summary>How far out from a ring station's port (m, on its turning axis) the approach stops: the docking autopilot flies it in along the
    /// axis from there. From the side, the way to the standoff point leads through the ring (its rim at 44 m/s threw a Starship off at 36 m/s).</summary>
    public const double GateOut = 350;
    /// <summary>Before the gate, a corner: this far (m) ahead of or behind it along the orbit, as high over the ring already. Height and distance
    /// one after the other (straight across, in under a third of an orbit: a longer way loops back through the ring's height): a ship gaining its height as it closed in, slow to turn, was late with a burn and coasted into the ring. Along the
    /// orbit nothing drifts, an overshoot passes over the ring, and the way across from there to the gate never comes lower.</summary>
    public const double CornerOut = 1500;
    static int leg; static double cornerSide; // the point it flies to: 2 the corner, 1 the gate, 0 the standoff point (a target without a ring)
    static string LegName => leg == 2 ? "corner" : leg == 1 ? "gate" : "standoff point";
    static int podX, podY, podZ, podId, dockCount; static double arriveAt = double.NaN;
    static double Mu => VesselPhysics.RailMu;
    static double calm; // seconds before the program next has to act (waiting, coasting), else 0
    /// <summary>The longest game-time step the autopilot may be ticked with: 0.1 s while it flies, up to a second (never more than half the
    /// wait) while it only waits.</summary>
    public static double MaxDt => V == null ? double.PositiveInfinity : calm > 10 ? Math.Min(1, calm / 4) : .1;

    /// <summary>G seated in a pod: the mission to the nearest vessel in orbit with a free docking port like the rocket's, from the pad (on
    /// the ground, at rest). why: what it does now, or why it can't.</summary>
    public static bool StartFromPod(Vessel rocket, out string why) { string w = null; bool ok = Turning.Stars(() => FromPod(rocket, out w)); why = w; return ok; }
    static bool FromPod(Vessel rocket, out string why)
    {
        why = null;
        var mine = VesselDocking.Ports(rocket).FirstOrDefault(); if (mine == null) { why = "this vessel has no docking port or docking hatch"; return false; }
        V3 r = rocket.ToWorld(rocket.CoM); double alt = r.Len - R;
        if (!rocket.Asleep && Turning.OverGround(rocket).Len > 1 || alt > 5000) { why = "it starts on the launch pad, standing still"; return false; }
        Vessel best = null; double bd = double.MaxValue;
        foreach (var o in Vessels.All)
        {
            if (o == rocket || Bearings.IsRing(o)) continue;
            double oa = o.ToWorld(o.CoM).Len - R; if (oa < ParkAlt + 1000) continue; // (in orbit above the parking orbit)
            if (!VesselDocking.Ports(o).Any(q => q.Size == mine.Size && !VesselDocking.Docked(o, q.X, q.Y, q.Z, q.N))) continue;
            double d = (o.ToWorld(o.CoM) - r).Len; if (d < bd) { bd = d; best = o; }
        }
        if (best == null) { why = $"no vessel in orbit with a free {mine.Size} x {mine.Size} docking port"; return false; }
        if (Turning.InStars && !DockAutopilot.StraightUp(rocket, best)) return DockAutopilot.Start(rocket, best, null, out why); // (its pad turns out from under that orbit: up when it is under it, and then to the vessel)
        if (!Start(rocket, best)) { why = "this vessel has no vessel control or command pod"; return false; }
        why = $"Launch autopilot to {best.Name}: it waits on the pad for the launch window, flies up and docks (time warp: . and , ; G: off)"; return true;
    }

    /// <summary>A launch into an orbit, not to a vessel: a point going round in the wanted plane stands for the target (no vessel of the world's); once in
    /// orbit the orbit autopilot goes on from there.</summary>
    static Vessel ghost; static OrbitPlan.Goal goal; public static bool ToOrbit => V != null && Target == ghost && ghost != null;
    /// <summary>The height of the orbit the climb leads to (m), whatever the one wanted.</summary>
    public const double GhostAlt = 90000;
    /// <summary>The plane a launch from r flies in for the orbit wanted: through the pad, tilted as asked (as near as the pad's latitude lets it), northward
    /// or southward, whichever is nearer to the plane asked.</summary>
    static V3 LaunchPlane(V3 r, OrbitPlan.Goal g)
    {
        V3 p = M.Nrm(r), e = M.Cross(new V3(0, 1, 0), p); e = e.Len > 1e-6 ? M.Nrm(e) : new V3(1, 0, 0); V3 n = M.Cross(p, e); double lat = Math.Abs(OrbitPlan.Lat(p)), inc = g.Normal is { } gn ? Math.Acos(Math.Clamp(gn.Y, -1, 1)) : g.Inc ?? lat;
        inc = Math.Clamp(inc, lat + 1e-4, Math.PI - lat - 1e-4); double az = Math.Asin(Math.Clamp(Math.Cos(inc) / Math.Max(1e-6, Math.Cos(lat)), -1, 1));
        V3 N(double a) => M.Nrm(M.Cross(p, e * Math.Sin(a) + n * Math.Cos(a))); V3 north = N(az), south = N(Math.PI - az);
        V3? want = g.Normal ?? (g.Node is { } nd ? OrbitPlan.NormalOf(inc, nd) : null); return want is { } w && M.Dot(south, w) > M.Dot(north, w) ? south : north;
    }
    /// <summary>Where a launch from r ends (about): in its first orbit, a tenth of the way round.</summary>
    public static (V3 r, V3 v) AfterClimb(V3 r, OrbitPlan.Goal g) { V3 n = LaunchPlane(r, g), q = M.Rot(M.Nrm(r), n, .6) * (R + 78000); return (q, M.Nrm(M.Cross(n, q)) * Math.Sqrt(Mu * (2 / q.Len - 2 / (q.Len + R + GhostAlt)))); }
    /// <summary>How long till the ground has turned the pad under the plane of the orbit wanted (s; 0: any time, or never: it goes up as near to it as it can).</summary>
    public static double PlaneWait(V3 r, OrbitPlan.Goal g)
    {
        if (!Turning.InStars) return 0; V3? want = g.Normal ?? (g.Node is { } nd ? OrbitPlan.NormalOf(g.Inc ?? Math.Abs(OrbitPlan.Lat(r)), nd) : null); if (want is not { } n) return 0;
        double turn = 2 * Math.PI / Turning.Rate.Len, was = M.Dot(M.Nrm(r), n), step = turn / 720; if (Math.Abs(was) < PlaneNow) return 0;
        for (double t = step; t <= turn; t += step) { double now = M.Dot(M.Nrm(Turning.Later(r, t)), n); if (now * was <= 0) return t - step * Math.Abs(now) / Math.Max(1e-12, Math.Abs(now - was)); was = now; }
        double best = 0, least = 9; for (double t = 0; t < turn; t += step) { double off = Math.Abs(M.Dot(M.Nrm(Turning.Later(r, t)), n)); if (off < least - 1e-6) { least = off; best = t; } } return best; // (never under it: when it is nearest)
    }
    /// <summary>So near under the orbit's plane it goes up at once (rad).</summary>
    const double PlaneNow = .004;
    static double planeAt = -1;
    public static bool StartToOrbit(Vessel rocket, OrbitPlan.Goal g, out string why) { string w = null; bool ok = Turning.Stars(() => ToOrbitNow(rocket, g, out w)); why = w; return ok; }
    static bool ToOrbitNow(Vessel rocket, OrbitPlan.Goal g, out string why)
    {
        if (AirlessPilot.Here) return AirlessPilot.Launch(rocket, g, out why);
        if (VesselPhysics.Get(rocket).Pod == null) { why = "this vessel has no vessel control or command pod"; return false; }
        V3 r = rocket.ToWorld(rocket.CoM); ClimbFor(rocket); double hold = PlaneWait(r, g); GhostFor(r, g); if (!Start(rocket, ghost)) { why = "it can't start"; return false; }
        goal = g; planeAt = hold > 0 ? hold : -1; if (hold > 0) Note($"waits {hold:0} s for the ground to turn the pad under that orbit");
        why = hold > 0 ? $"Launch autopilot: it goes up in {FlightData.Time(hold).ToLowerInvariant()}, when the ground has turned under that orbit (time warp: . and , ; G: off)" : "Launch autopilot: up into orbit, then to the one asked for (time warp: . and , ; G: off)"; return true;
    }
    /// <summary>The point that stands for the target, ten seconds before the pad has to go up after it.</summary>
    static void GhostFor(V3 r, OrbitPlan.Goal g) { V3 n = LaunchPlane(r, g); double r2 = R + GhostAlt; MakeGhost(M.Rot(M.Nrm(r), n, Lead(r2, n) - Nearing(r2, n) * 10) * r2, n); }
    /// <summary>How much faster the target goes round (about h) than the pad under it (rad/s).</summary>
    static double Nearing(double r2, V3 h) => Math.Sqrt(Mu / (r2 * r2 * r2)) - PadRate(h);
    static double PadRate(V3 h) => Turning.InStars ? M.Dot(Orrery.ToStars(Turning.Rate), h) : 0;
    /// <summary>How far the target must lead the pad at liftoff: as on a planet that stands still, less what the rocket gains by the speed the ground gives it.</summary>
    static double Lead(double r2, V3 h) => (Guided ? GuidedLead(r2) : LaunchLead(r2)) + PadRate(h) * ClimbTime;
    /// <summary>About how long a climb keeps gaining on one from ground that stands still (s, on Earth; elsewhere as long as a fall from the air's top is longer).</summary>
    const double ClimbTime = 380;
    static void MakeGhost(V3 at, V3 n)
    {
        ghost = new Vessel { Name = "The orbit", Asleep = false, Ey = M.Nrm(at), Ex = M.Nrm(M.Cross(n, at)) }; ghost.Ez = M.Cross(ghost.Ex, ghost.Ey); ghost.Set(0, 0, 0, Blocks.Stone); ghost.Pos = at - ghost.DirToWorld(ghost.CoM);
        ghost.Vel = M.Nrm(M.Cross(n, at)) * Math.Sqrt(Mu / at.Len);
    }
    static void GhostStep(double dt) { var (p, w) = Kepler.Propagate(ghost.ToWorld(ghost.CoM), ghost.Vel, Mu, dt); ghost.Pos = p - ghost.DirToWorld(ghost.CoM); ghost.Vel = w; }
    /// <summary>In orbit: the orbit autopilot takes it on to the one wanted.</summary>
    static void HandOver()
    {
        var v = V; var g = goal; Quiet(v); Note("in orbit: the orbit autopilot takes over"); V = null; Target = null; ghost = null; Phase = Pad; State = "";
        bool led = DockAutopilot.V == v; DockAutopilot.Calling = led; bool on = OrbitAutopilot.Start(v, g, out string why); DockAutopilot.Calling = false; if (!on && !led) UI.Note("Orbit autopilot: " + why, 6);
    }

    /// <summary>The port of the target's it docks at (its cell; null: the nearest free one).</summary>
    public static (int x, int y, int z)? WantPort;
    /// <summary>Only the last stretch, for a vessel already near the target and about as fast (the docking autopilot's): the approach and the docking.</summary>
    public static bool StartNear(Vessel v, Vessel target, out string why) { string w = null; bool ok = Turning.Stars(() => NearNow(v, target, out w)); why = w; return ok; }
    static bool NearNow(Vessel v, Vessel target, out string why)
    {
        why = null; var pod = VesselPhysics.Get(v).Pod; if (pod == null) { why = "this vessel has no vessel control or command pod"; return false; }
        (podX, podY, podZ) = pod.Value; podId = v.Get(podX, podY, podZ); V = v; Target = target; ghost = null; goal = null; Clock = 0; Log.Clear(); State = ""; staged = 0; topBurn = false; liftLead = double.NaN; dockCount = Vessels.All.Count; v.Sas = true; v.HoldSpin = false; v.RcsTurn = new V3();
        if (PortOf(target) is not { } port) { V = null; why = "no free docking port like its own there"; return false; }
        V3 r = v.ToWorld(v.CoM), rt = target.ToWorld(target.CoM), h = M.Nrm(M.Cross(rt, target.Vel)), ahead = M.Cross(h, M.Nrm(rt)); double na = M.Dot(port.n, ahead); leg = Bearings.Of(target) != null ? 2 : 0; cornerSide = Math.Abs(na) > .5 ? Math.Sign(na) : M.Dot(r - rt, ahead) >= 0 ? 1 : -1;
        arriveAt = double.NaN; Go(Rendezvous); return true;
    }
    public static string Why => FailReason();
    public static bool Start(Vessel rocket, Vessel target) => Turning.Stars(() => StartNow(rocket, target));
    static bool StartNow(Vessel rocket, Vessel target)
    {
        DockAutopilot.Yield(rocket); planeAt = -1; WantPort = null; Lean = false; var pod = VesselPhysics.Get(rocket).Pod; if (pod == null || target == null) return false;
        (podX, podY, podZ) = pod.Value; podId = rocket.Get(podX, podY, podZ);
        if (rocket.Asleep || Turning.OverGround(rocket).Len < 1 || Carriers.ShipUnder(rocket.ToWorld(new V3(rocket.CoM.X, rocket.SMinY, rocket.CoM.Z)), out _) is { } on && (rocket.Vel - on.Vel).Len < 1) { V3 foot = Turning.ToGround(rocket.ToWorld(new V3(rocket.CoM.X, rocket.SMinY, rocket.CoM.Z))); Turning.Ground(() => LandingAutopilot.SetPad(foot)); } // (its home pad: where it stands)
        V = rocket; Target = target; Clock = 0; Log.Clear(); Go(Pad); arriveAt = double.NaN; ClimbFor(rocket); staged = 0; topBurn = false; wayUp = 0; liftLead = double.NaN;
        Note(Guided ? $"climb: guided (up to {KickAlt:0} m, tipped {KickTilt:0.##} deg, a gravity turn under {GuidedMaxQ / 1000:0} kPa; after staging guided into a {InsertAlt / 1000:0} km x target orbit; mass over drag area {Beta:0} kg/m2)"
                    : $"climb: tilt {TurnTilt:0} deg by {TurnTo / 1000:0} km, at most {MaxQ / 1000:0} kPa (mass over drag area {Beta:0} kg/m2)");
        if (LandingAutopilot.V == rocket) LandingAutopilot.Abort(); if (OrbitAutopilot.V == rocket) OrbitAutopilot.Abort(); // (one autopilot at the controls)
        rocket.Sas = true; rocket.HoldSpin = false; rocket.RcsTurn = new V3(); return true;
    }
    static JsonArray Vec(V3 a) => new(a.X, a.Y, a.Z); static V3 Vec(JsonNode n) => n is JsonArray a ? new V3((double)a[0], (double)a[1], (double)a[2]) : new V3();
    /// <summary>The mission for the world save (null when none is flying): the two vessels' ids, the phase, the clocks, the pod's cell.</summary>
    public static JsonObject Save() => V == null || Target == null ? null : new JsonObject
    {
        ["vessel"] = V.Id, ["target"] = Target.Id, ["phase"] = Phase, ["clock"] = Clock, ["phase_clock"] = PhaseClock, ["leg"] = leg, ["corner_side"] = cornerSide,
        ["plane_at"] = planeAt > 0 ? planeAt : null, ["orbit"] = ToOrbit ? new JsonObject { ["goal"] = OrbitAutopilot.GoalJson(goal), ["at"] = Vec(ghost.ToWorld(ghost.CoM)), ["normal"] = Vec(M.Nrm(M.Cross(ghost.ToWorld(ghost.CoM), ghost.Vel))) } : null,
        ["arrive_at"] = double.IsNaN(arriveAt) ? null : arriveAt, ["pod"] = new JsonArray(podX, podY, podZ), ["climb"] = new JsonArray(TurnTo, TurnTilt, MaxQ, AscentDrift, Direct ? 1 : 0, Guided ? 1 : 0, staged),
    };
    /// <summary>After the vessels are loaded: the saved mission flies on (a docking phase starts its docking autopilot again).</summary>
    public static void Load(JsonObject j)
    {
        V = null; Target = null; State = ""; Log.Clear(); Phase = Pad; planeAt = -1;
        if (j == null) return; planeAt = (double?)j["plane_at"] ?? -1;
        var v = Vessels.All.FirstOrDefault(o => o.Id == (int)j["vessel"]); var t = Vessels.All.FirstOrDefault(o => o.Id == (int)j["target"]); ghost = null;
        if (j["orbit"] is JsonObject jo) { MakeGhost(Vec(jo["at"]), Vec(jo["normal"])); goal = OrbitAutopilot.GoalFrom(jo["goal"]); t = ghost; }
        if (v == null || t == null || j["pod"] is not JsonArray pa) return;
        (podX, podY, podZ) = ((int)pa[0], (int)pa[1], (int)pa[2]); podId = v.Get(podX, podY, podZ); if (podId == 0) return;
        V = v; Target = t; Phase = (int)j["phase"]; Clock = (double)j["clock"]; PhaseClock = (double)j["phase_clock"];
        leg = j["leg"] is JsonNode lj ? (int)lj : 0; cornerSide = j["corner_side"] is JsonNode cs ? (double)cs : 0;
        arriveAt = j["arrive_at"] is JsonNode aa ? (double)aa : double.NaN; dockCount = Vessels.All.Count;
        if (j["climb"] is JsonArray cj && cj.Count >= 4) { TurnTo = (double)cj[0]; TurnTilt = (double)cj[1]; MaxQ = (double)cj[2]; AscentDrift = (double)cj[3]; Direct = cj.Count > 4 && (double)cj[4] > .5; Guided = cj.Count > 5 && (double)cj[5] > .5; staged = cj.Count > 6 ? (int)(double)cj[6] : 0; } else { TurnTo = 40000; TurnTilt = 40; MaxQ = 30000; AscentDrift = .637; Direct = false; Guided = false; staged = 0; topBurn = false; wayUp = 0; }
        if (Phase is Done or Failed) V = null;
    }
    public static void Abort() { if (V != null) { foreach (var e in VesselPhysics.Get(V).Engines) if (offVac.Contains(e.Key)) { V.Engines.Add(e.Key); e.Out = false; } Quiet(V); } offVac.Clear(); /* (its vacuum engines, kept off in the air: whoever takes over has all of them) */ if (VesselDocking.Assist == V) VesselDocking.StopAssist(); V = null; State = ""; }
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
    /// <summary>The guided climb's: the target that far ahead of the rocket's first apoapsis.</summary>
    public static double GuidedLead(double r2) => GuidedAhead / r2 - GuidedDrift;
    static double liftLead = double.NaN;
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
    internal static double GimbalTorque(Vessel v, VesselPhysics.Info inf)
    {
        double bar = Atmosphere.Outside(v.ToWorld(v.CoM).Len).Bar, s = 0;
        foreach (var e in inf.Engines) if (!e.D.Rcs && e.Fire > 0) s += e.D.Thrust(bar) * e.Fire * Math.Sin(e.D.Gimbal * Math.PI / 180) * (e.At - v.CoM).Len;
        return s;
    }
    /// <summary>Turns the nose (local +y) toward dir: a wanted spin that brakes in time (from the torque there is), the torque to reach it.
    /// Returns the angle still to go (rad).</summary>
    /// <summary>Turns on the reaction wheels alone: with minutes to turn in, the thrusters helping took up to 1 m/s of their propellant a burn, and a
    /// ship came to its station without any left to stop and dock.</summary>
    internal static bool Thrifty;
    /// <summary>A ship with little in its thrusters' tanks: its engines make the corrections on its way in, its thrusters only the last of them.</summary>
    internal static bool Lean;
    static readonly bool AimDbg = Environment.GetEnvironmentVariable("CP_AIMDBG") != null; static int aimN;
    internal static double Aim(Vessel v, V3 dir, double fastest = .5)
    {
        if (dir.Len2 < 1e-18) { v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); return 0; }
        dir = M.Nrm(dir); V3 f = v.Ey; double ang = Math.Acos(Math.Clamp(M.Dot(f, dir), -1, 1));
        V3 ax = M.Cross(f, dir); ax = ax.Len > 1e-9 ? ax / ax.Len : M.Nrm(M.Cross(f, Math.Abs(f.X) < .9 ? new V3(1, 0, 0) : new V3(0, 1, 0)));
        var inf = VesselPhysics.Get(v); var Iw = VesselPhysics.WorldInertia(v);
        double tq = inf.WheelTorque + GimbalTorque(v, inf); if (tq <= 0) return ang;
        if (ang < .01 && v.AngVel.Len < .003) { v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); return ang; } // there: SAS holds it (and it may coast on rails)
        double alpha = tq / Math.Max(M.Dot(ax, VesselPhysics.Mul(Iw, ax)), 1), strong = Thrifty || v.Trans.Len2 > 0 ? 0 : Thrusters.Torque(v, new V3(M.Dot(ax, v.Ex), M.Dot(ax, v.Ey), M.Dot(ax, v.Ez))); if (strong <= Thrusters.Strong * inf.WheelTorque) strong = 0; // (against its wheels: with its engines swinging as well they are needed the less, and only for what those can't)
        if (AimDbg && staged > 0 && (aimN++ % 20) == 0) Console.WriteLine($"AIM {Clock:0.0} ang {ang * 57.3:0.0} w {v.AngVel.Len * 57.3:0.00} deg/s along {M.Dot(v.AngVel, ax) * 57.3:0.00} nose-roll {M.Dot(v.AngVel, f) * 57.3:0.00} alpha {alpha * 57.3:0.0000} tq {tq:0} wheel {inf.WheelTorque:0} thr {v.Throttle:0.00} com {v.CoM.X:0.00},{v.CoM.Z:0.00} rcs {v.RcsTurn.Len:0.00}");
        V3 want = ax * Math.Min(Math.Sqrt(2 * alpha * ang) * .5, fastest);
        bool engines = strong > 0 && tq > strong * .5; // (its engines swing hard enough: they turn it, the thrusters stay out of it)
        if (strong > 0 && !engines && ang > .03) want = ax * Math.Max(want.Len, Math.Min(Math.Sqrt(strong / tq * alpha * (ang - .03)) * .5, fastest)); // (on strong thrusters faster, from nothing at the last two degrees on: those are the wheels')
        V3 need = VesselPhysics.Mul(Iw, (want - v.AngVel) * (1 / .3)) * (1 / tq);
        v.Pitch = Math.Clamp(M.Dot(need, v.Ex), -1, 1); v.Roll = Math.Clamp(M.Dot(need, v.Ey), -1, 1); v.Yaw = Math.Clamp(M.Dot(need, v.Ez), -1, 1);
        // a big rocket's reaction wheels turn it slowly: its RCS thrusters help (those whose push is mostly the turn wanted fire), only for a
        // real turn (not the last few hundredths), so they don't fire for ever holding it; and only where the wheels alone would take more than some seconds to turn it, or a second to stop it.
        // (A light ship's wheels do either at once. Its thrusters fired along all the same, a little every tenth of a second: each puff moved its orbit, that the way it had to point, and that made
        // them fire again. A Moon lander waiting ten hours to meet its ship burnt 1,000 of its 1,080 m/s so, and came to it with dry tanks.)
        if (strong > 0) { v.RcsTurn = !engines && (ang > .03 || v.AngVel.Len > .01) ? Thrusters.Rest(v, VesselPhysics.Mul(Iw, want - v.AngVel), tq, strong) : new V3(); return ang; }
        double wheels = inf.WheelTorque / Math.Max(M.Dot(ax, VesselPhysics.Mul(Iw, ax)), 1);
        v.RcsTurn = !Thrifty && (ang > Math.Max(.03, 4 * wheels) || v.AngVel.Len > Math.Max(.01, wheels)) && v.Trans.Len2 == 0 ? new V3(v.Pitch, v.Roll, v.Yaw) : new V3(); // (not while they translate it: the two would fight)
        return ang;
    }
    /// <summary>About how long the vessel takes to turn round (s) with its reaction wheels: a slow turner (a big rocket) plans its approach
    /// gently and keeps its engines pointed for the next braking burn.</summary>
    internal static double FlipTime(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var Iw = VesselPhysics.WorldInertia(v); V3 a = M.Nrm(M.Cross(v.Ey, Math.Abs(v.Ey.X) < .9 ? new V3(1, 0, 0) : new V3(0, 0, 1)));
        double alpha = Math.Max(1e-6, inf.WheelTorque / Math.Max(1, M.Dot(a, VesselPhysics.Mul(Iw, a)))); return 4 * Math.Sqrt(Math.PI / alpha); // (Aim turns at about half the fastest)
    }
    /// <summary>Thrust to weight here: now (the lit engines at their throttle), and at full throttle (none lit: the stage lit next).</summary>
    public static (double now, double full) ThrustToWeight(Vessel v)
    {
        var inf = VesselPhysics.Get(v); double rr = v.ToWorld(v.CoM).Len, bar = Atmosphere.Outside(rr).Bar, w = v.Mass * PlanetBody.Gravity(rr); if (w <= 0) return (0, 0);
        double lit = MaxThrust(v); if (lit > 0) return (lit * Math.Clamp(v.Throttle, 0, 1) / w, lit / w);
        var main = inf.Main.Where(e => !v.Engines.Contains(e.Key)).ToList(); if (main.Count == 0) return (0, 0);
        return (0, SideBoosters.First(v, main).Sum(e => e.D.Thrust(bar)) / w);
    }
    /// <summary>What the stage burning (or lit next) has in the tanks its fuel lines reach: kg of propellant, and how full they are (0..1).</summary>
    public static (double kg, double full) StagePropellant(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var main = inf.Main; if (main.Count == 0) return (0, 0);
        var e0 = main.FirstOrDefault(e => v.Engines.Contains(e.Key)) ?? main.OrderBy(e => inf.SegMinY[e.Seg]).First(); double kg = 0, cap = 0;
        foreach (var (px, py, pz, g) in inf.FuelPorts)
            if (Array.IndexOf(e0.Fuel, g) >= 0 && TankPortBehavior.Tank(v.At(px, py, pz)) is { Holds: > 0 } room) { kg += TankPortBehavior.Kg(room); cap += room.Free * LiquidDensity[room.Holds]; }
        return (kg, cap > 0 ? kg / cap : 0);
    }
    /// <summary>The velocity change (m/s) the burning engines still have in their tanks (vacuum Isp).</summary>
    /// <param name="all">Every engine lit (or of the stage lit next) counted by its flow, for what is shown; the autopilots plan with the first's alone.</param>
    public static double DvLeft(Vessel v, bool all = false)
    {
        var inf = VesselPhysics.Get(v); var e = inf.Main.FirstOrDefault(q => v.Engines.Contains(q.Key)) ?? inf.Main.OrderBy(q => inf.SegMinY[q.Seg]).FirstOrDefault(); // (none lit: the stage lit next)
        if (e == null) return 0;
        if (SideBoosters.Of(v) is { } sides) { var c = SideBoosters.Burn(v, sides, v.Mass); return c.With + c.After; } // (its boosters let go when dry, the stage between them burnt on)
        double f = inf.Tanks.Where(t => t.Seg == e.Seg && t.Prop == e.D.Fuel).Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0), o = inf.Tanks.Where(t => t.Seg == e.Seg && t.Prop == e.D.Oxidizer).Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0);
        foreach (var (px, py, pz, g) in inf.FuelPorts) // (a hull's tanks: sealed spaces filled at their ports; only those its fuel lines reach)
        {
            if (Array.IndexOf(e.Fuel, g) < 0) continue;
            var room = TankPortBehavior.Tank(v.At(px, py, pz)); if (room == null || room.Holds == 0) continue; 
            if (room.Holds == TankPortBehavior.LiquidOf(e.D.Fuel)) f += TankPortBehavior.Kg(room); else if (room.Holds == TankPortBehavior.LiquidOf(e.D.Oxidizer)) o += TankPortBehavior.Kg(room);
        }
        double burnable = Math.Min(f * (1 + e.D.Mix), e.D.Mix > 0 ? o * (1 + e.D.Mix) / e.D.Mix : f);
        double ve = e.D.IspVac * VesselPart.G0;
        if (all) { var es = inf.Main.Where(q => q.Seg == e.Seg && (v.Engines.Count == 0 || !v.Engines.Contains(e.Key) || v.Engines.Contains(q.Key))).ToList(); double fl = es.Sum(q => q.D.MassFlow); if (fl > 0) ve = es.Sum(q => q.D.ThrustVac) / fl; }
        return ve * Math.Log(v.Mass / (v.Mass - burnable));
    }
    internal static double MaxThrust(Vessel v)
    {
        var inf = VesselPhysics.Get(v); double bar = VesselPhysics.BarOverride ?? Atmosphere.Outside(v.ToWorld(v.CoM).Len).Bar; // (as the physics sees it)
        return inf.Main.Where(e => v.Engines.Contains(e.Key) && !e.Out).Sum(e => e.D.Thrust(bar) * EngineGroups.LimitNow(v, e.Key));
    }
    /// <summary>One tick of a burn of the velocity change dv (world): the nose onto it, then the throttle for about 0.4 s of it (never
    /// more than MaxAccel); RCS for what is too small for the engine. Returns true while there is still something to burn.</summary>
    internal static bool Burn(Vessel v, V3 dv, double done = .3)
    {
        double d = dv.Len, m = v.Mass;
        if (d < done) { v.Throttle = 0; v.Trans = new V3(); return false; }
        double F = MaxThrust(v), rcs = VesselPhysics.Get(v).Engines.Where(e => e.D.Rcs).Sum(e => e.D.ThrustVac) / 6 / m; // (about what pushes one way)
        if ((d > 1.5 || Lean && d > .4 || rcs < .02 && d > Math.Max(done, rcs < .008 ? .08 : .5)) && F > 0) // (a heavy ship: its RCS would take minutes over a metre a second; one whose RCS
            // is weaker than the tide 150 m from a station (a 2,000 t ship's: 4 mm/s^2) never stopped there: what it left to the RCS grew)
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
        var mine = VesselDocking.Ports(V).FirstOrDefault(q => !VesselDocking.Docked(V, q.X, q.Y, q.Z, q.N)); if (mine == null) return null;
        var p = DockAutopilot.Free(t, mine.Size).OrderBy(q => WantPort is { } w && w == (q.X, q.Y, q.Z) ? 0 : 1).ThenBy(q => (q.Face - V.ToWorld(V.CoM)).Len).FirstOrDefault();
        return p == null ? null : (p.Face, t.DirToWorld(p.N));
    }

    // ---------- each tick (before the vessels move) ----------
    /// <summary>After a stage went: the vessel with the pod it is flown from (a part split off as a new vessel: its engines lit, its tanks formed again, their mass).</summary>
    static Vessel Upper(Vessel v, ref string s)
    {
        var upper = Vessels.All.FirstOrDefault(o => o.Get(podX, podY, podZ) == podId); if (upper != null && upper != v) { V = v = upper; s += "; " + VesselSplit.Stage(v); }
        TankPortBehavior.Lumps(v, VesselPhysics.Get(v).FuelPorts.Select(p => (p.x, p.y, p.z))); return v;
    }
    /// <summary>Lets boosters at its sides go once they have burnt out (<see cref="SideBoosters"/>); false: none have.</summary>
    static bool BoostersOff(Vessel v, V3 r, V3 vel)
    {
        if (SideBoosters.DropSpent(v, out var rest) is not { } gone) return false; if (rest != v) V = v = rest; TankPortBehavior.Lumps(v, VesselPhysics.Get(v).FuelPorts.Select(p => (p.x, p.y, p.z)));
        Note($"{gone} at {(r.Len - R) / 1000:0.0} km, {vel.Len:0} m/s: {Mass.Text(v.Mass)} flies on, thrust to weight {MaxThrust(v) / (v.Mass * PlanetBody.Gravity(r.Len)):0.00} here, {DvLeft(v):0} m/s in this stage"); return true;
    }
    /// <summary>Vacuum engines kept off at liftoff (<see cref="AirEnginesOnly"/>), lit again once they push more for what they burn.</summary>
    static readonly List<long> offVac = new();
    /// <summary>In thick air an engine made for a vacuum gives a fraction of its push for the same propellant (under Titan's 1.45 bar a third less
    /// than one made for the air): those are kept off while the ones made for the air lift it at least twice its weight on this world's ground.</summary>
    static string AirEnginesOnly(Vessel v, V3 r)
    {
        offVac.Clear(); var inf = VesselPhysics.Get(v); double bar = VesselPhysics.BarAt(r); if (bar <= 0) return "";
        var lit = inf.Main.Where(e => v.Engines.Contains(e.Key)).ToList(); var vac = lit.Where(e => e.D.IspSea < .8 * e.D.IspVac).ToList();
        if (vac.Count == 0 || vac.Count == lit.Count || lit.Except(vac).Sum(e => e.D.Thrust(bar)) < 2 * v.Mass * VesselPhysics.SurfaceG(r)) return "";
        foreach (var e in vac) { v.Engines.Remove(e.Key); offVac.Add(e.Key); }
        return $"; its {vac.Count} vacuum engines off in the air";
    }
    /// <summary>The vacuum engines back on where the air has thinned so far that they push more for each kilogram they burn.</summary>
    static void VacuumBack(Vessel v)
    {
        var inf = VesselPhysics.Get(v); double bar = VesselPhysics.BarAt(v.ToWorld(v.CoM));
        var off = inf.Engines.Where(e => offVac.Contains(e.Key)).ToList(); var on = inf.Main.Where(e => v.Engines.Contains(e.Key)).ToList();
        if (off.Count == 0) { offVac.Clear(); return; }
        if (on.Count > 0 && off.Average(e => e.D.Thrust(bar) / e.D.MassFlow) < on.Average(e => e.D.Thrust(bar) / e.D.MassFlow)) return;
        foreach (var e in off) { v.Engines.Add(e.Key); e.Out = false; } offVac.Clear(); Note($"its {off.Count} vacuum engines lit at {(v.ToWorld(v.CoM).Len - R) / 1000:0.0} km ({bar * 1000:0} mbar)");
    }
    public static void Step(double dt) { if (V == null) Thrifty = false; else Turning.Stars(() => StepNow(dt)); }
    static void StepNow(double dt)
    {
        Thrifty = false; if (V == null) return; if (offVac.Count > 0 && Phase == Ascent) VacuumBack(V);
        Clock += dt; calm = 0;
        if (!Vessels.All.Contains(V))
        {
            if (Phase == Docking) { Go(Done); Note(VesselDocking.LastMessage ?? "docked"); V = null; State = "DOCKED"; return; }
            var found = Vessels.All.FirstOrDefault(o => o.Get(podX, podY, podZ) == podId); if (found == null) { Go(Failed); Note("what the rocket is flown from is gone (broken off or crashed)"); V = null; return; }
            V = found;
        }
        if (ToOrbit) { GhostStep(dt); if (Phase is Phasing or Transfer) { HandOver(); return; } }
        else if (!Vessels.All.Contains(Target))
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
                if (planeAt > 0)
                {   // the ground turns the pad under the orbit's plane first
                    double left = planeAt - Clock; State = $"T-{left:0} S  (THE GROUND TURNS THE PAD UNDER THE ORBIT)"; calm = left; v.Throttle = 0; if (left > 0) return; planeAt = -1; GhostFor(r, goal); Target = ghost; return;
                }
                double lead = Lead(r2, h), wait = (lead - phi) / Nearing(r2, h); // the target's lead grows as it flies on
                if (wait < 0) wait += 2 * Math.PI / Nearing(r2, h);
                calm = wait; v.Throttle = 0; // (it stands there till then, engines lit or not)
                State = $"T-{wait:0} S  (LIFTOFF WHEN THE TARGET LEADS BY {lead * 180 / Math.PI:0.00} DEG, NOW {phi * 180 / Math.PI:0.00})";
                if (phi >= lead && phi < lead + .05)
                {
                    liftLead = phi; string lit0 = VesselSplit.Light(v) + AirEnginesOnly(v, r); double tw = MaxThrust(v) / (v.Mass * PlanetBody.Gravity(r.Len));
                    if (tw < 1.02) { Quiet(v); Note($"too heavy to lift off: thrust to weight {tw:0.00} ({Mass.Text(v.Mass)})"); Go(Failed); Abort(); return; }
                    Note($"liftoff: {lit0} (thrust to weight {tw:0.00}, {Mass.Text(v.Mass)}, mass over drag area {Beta:0} kg/m2: {(Guided ? "the guided climb" : Direct ? "the heavy climb" : "the light climb")}; {DvLeft(v):0} m/s in this stage)"); v.Throttle = 1; v.Asleep = false; Go(Ascent);
                }
                return;
            }
            case Ascent:
            {
                var inf = VesselPhysics.Get(v); if (BoostersOff(v, r, vel)) return;
                var lit = inf.Main.Where(e => v.Engines.Contains(e.Key)).ToList();
                // (the guided climb also drops its first stage past where the 5,000 t Starship's burns out, propellant left or not: a lighter
                // one, a tanker without cargo, would climb on near vertically and its ship leave orbit; real boosters keep some back too)
                bool early = Guided && staged == 0 && M.Dot(vel, east) * r.Len / (R + Ins) > Math.Sqrt(Mu * (2 / (R + Ins) - 2 / (R + Ins + r2))) - ShipShare;
                early |= Guided && staged == 0 && apo > R + TopAt * AirScale; // (a booster loaded with more than that: it would throw the ship far over the target)
                if (lit.Count > 0 && (lit.All(e => e.Out) || early))
                {
                    if (early) v.Throttle = 0;
                    string s = VesselSplit.Stage(v);
                    if (s.StartsWith("No more") && early && !lit.All(e => e.Out)) { staged++; Note($"no lower stage to drop at {alt / 1000:0.0} km, {vel.Len:0} m/s: it climbs on as the last stage"); return; } // (a ship alone, its decouplers left over from its booster)
                    if (s.StartsWith("No more")) { Quiet(v); Note($"out of propellant at {alt / 1000:0.0} km, {vel.Len:0} m/s"); Go(Failed); Abort(); return; }
                    v = Upper(v, ref s);
                    double twr = MaxThrust(v) / (v.Mass * PlanetBody.Gravity(r.Len)); staged++;
                    Note($"staging at {alt / 1000:0.0} km, {vel.Len:0} m/s (climbing {M.Dot(vel, up):0}): {s}; the next stage {Mass.Text(v.Mass)}, thrust to weight {twr:0.00} here, {DvLeft(v):0} m/s in it"); return;
                }
                if (Guided) { GuidedAscent(v, r, vel, up, east, alt, apo, peri, r2, orbit); return; }
                // steeply out of the thick air, a late turn (TurnTilt from vertical by TurnTo), the throttle held to MaxQ of dynamic pressure; above,
                // a climb toward the parking height (the vertical speed wanted falls as it nears it) while the rest of the thrust goes
                // into the orbit's direction; engines off once the apoapsis is at the parking height
                double vs = M.Dot(vel, up), vh = (vel - up * vs).Len, g = PlanetBody.Gravity(r.Len), F = MaxThrust(v), aT = F > 0 ? F / v.Mass : 0;
                // (the limits tuned on Earth, in this world's gravity: where it is weak a climb goes slower through the air, which then costs less than its drag)
                // (nor faster than the air holds back as much as its weight is: past that a light, wide ship spends its fuel on the air. In thin air that is soon behind it; from the clouds of Venus 3,400 of 4,800 m/s went so)
                double gs = GScale, qMax = Math.Min(MaxQ * gs, 1.3 * Beta * g), q = .5 * Atmosphere.Outside(r.Len).Density * (vel - Turning.GroundVel(r)).Len2, maxA = q > qMax ? Math.Max(1.3 * g, MaxAccel * gs * qMax / q) : MaxAccel;
                double tilt;
                double tFrom = SameAir(TurnFrom), tTo = SameAir(TurnTo);
                if (alt < tTo) tilt = alt < tFrom ? 0 : Math.Pow((alt - tFrom) / (tTo - tFrom), .7) * TurnTilt * Math.PI / 180;
                else
                {
                    double vsWant = Math.Clamp((ParkAlt - alt) / 25, 0, 500), aUp = (vsWant - vs) / 8 + g - vh * vh / r.Len;
                    tilt = Math.Acos(Math.Clamp(aT > 0 ? aUp / Math.Min(aT, maxA) : 1, -.4, 1));
                }
                if (Direct && alt >= tTo)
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
                var lit = VesselPhysics.Get(v).Main.Where(e => v.Engines.Contains(e.Key)).ToList();
                if (BoostersOff(v, r, vel)) return;
                if (dv.Len > 1.5 && lit.Count > 0 && lit.All(e => e.Out) && VesselPhysics.Get(v).Decouplers.Count > 0 && VesselPhysics.Get(v).Main.Any(e => !v.Engines.Contains(e.Key)))
                {   // this stage is empty and another has engines still: it goes on with that one
                    string s = VesselSplit.Stage(v); v = Upper(v, ref s); staged++; Note($"staging {dv.Len:0} m/s short of the parking orbit: {s}; {DvLeft(v):0} m/s in the next stage"); return;
                }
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
                if (t < 120 || (rt - r).Len < 8000)
                {
                    var (ra, _) = Kepler.Propagate(r, vel, Mu, t); var (ta, va) = Kepler.Propagate(rt, vt, Mu, t); double phiA = Ahead(ra, ta, M.Nrm(M.Cross(ta, va)));
                    Note($"rendezvous from {(rt - r).Len / 1000:0.00} km, {DvLeft(v):0} m/s left; at the apoapsis the target {phiA * r2:0} m ahead" +
                         (double.IsNaN(liftLead) ? "" : $" (its lead {liftLead * 180 / Math.PI:0.000} deg at liftoff, {phiA * 180 / Math.PI:0.000} there: drift {(phiA - liftLead):0.0000} rad)"));
                    arriveAt = double.NaN; leg = Bearings.Of(Target) != null ? 2 : 0; Go(Rendezvous);
                    if (port != null) { V3 ahead = M.Cross(h, rt / r2); double na = M.Dot(port.Value.n, ahead); cornerSide = Math.Abs(na) > .5 ? Math.Sign(na) : M.Dot(r - rt, ahead) >= 0 ? 1 : -1; } // (a port facing along the orbit: out on its side)
                }
                return;
            }
            case Rendezvous: case Stop:
            {
                var port = PortOf(Target); if (port == null) { Go(Failed); Note("no free docking port on the target"); Abort(); return; }
                V3 P = port.Value.at + port.Value.n * (leg > 0 ? GateOut : Standoff) + (leg == 2 ? M.Cross(h, rt / r2) * (cornerSide * CornerOut) : new V3()), rho = r - P, vrel = vel - vt;
                var lit = VesselPhysics.Get(v).Main.Where(e => v.Engines.Contains(e.Key)).ToList();
                if (vrel.Len > 3 && lit.Count > 0 && lit.All(e => e.Out)) // dry with more to cancel than the RCS thrusters can: it would drift on for ever
                { Quiet(v); Note($"out of propellant {rho.Len / 1000:0.0} km from the target, still {vrel.Len:0} m/s off its speed: too heavy for this rocket"); Go(Failed); Abort(); return; }
                bool slow = FlipTime(v) > 30; Thrifty = Lean;
                if (leg == 1 && rho.Len > 1.4 * CornerOut) { leg = 2; arriveAt = double.NaN; if (Phase == Stop) Go(Rendezvous); Note($"{rho.Len:0} m from the gate: back to the corner"); return; }
                if (Phase == Stop && rho.Len > (leg > 0 ? 150 : 300) && vrel.Len < (leg > 0 ? .35 : 1)) { Note($"stopped {rho.Len:0} m from the {LegName}: back to it"); arriveAt = double.NaN; Go(Rendezvous); return; } // (overshot)
                if (leg == 2 && rho.Len < 150 && (vrel - M.Cross(h * Math.Sqrt(Mu / (r2 * r2 * r2)), r - rt)).Len < 3) { leg = 1; arriveAt = double.NaN; Note($"at the corner, {rho.Len:0} m off: over to the gate on the station's axis"); return; }
                if (Phase == Stop || leg < 2 && rho.Len < 40)
                {
                    if (Phase != Stop) Go(Stop);
                    State = $"STOPPING: {vrel.Len:0.00} M/S, {rho.Len:0} M FROM THE {LegName.ToUpperInvariant()}";
                    if (Burn(v, -vrel, leg > 0 ? .3 : .05)) { if (v.Throttle == 0 && v.Trans.Len2 > 0) Aim(v, -port.Value.n); return; }
                    Quiet(v); dockCount = Vessels.All.Count;
                    if (!VesselDocking.StartAssist(v, Target, WantPort)) { Go(Failed); Note("the docking autopilot found no port"); Abort(); return; }
                    Note($"at the {(leg > 0 ? "gate on the station's axis" : "standoff point")} ({(r - port.Value.at).Len:0} m from the port, {DvLeft(v):0} m/s left): the docking autopilot takes over"); Go(Docking); return;
                }
                // the plan: arrive at the standoff point at arriveAt (planned again when it runs low)
                double tl = arriveAt - Clock; bool oval = leg == 0 && Kepler.Shape(rt, vt, Mu).e > .02; // (a target in an oval orbit: the turning frame's formulas below are for round ones, and brought it 600 m/s past)
                double flip = slow ? FlipTime(v) : 0;
                V3 x = rt / r2, z = h, y = M.Cross(z, x); double n = M.Cross(rt, vt).Len / (r2 * r2); // (how fast the target goes round now: in an oval orbit it changes)
                V3 w = z * n, q = P - rt, rr = r - rt; V3 vv = vrel - M.Cross(w, rr); // relative position and velocity in the target's turning frame (q: the point to reach)
                if (double.IsNaN(arriveAt) || tl < (slow && vv.Len > 4 ? Math.Max(12, flip) : 12))
                {   // (a slow turner plans its braking a whole turn before it arrives: at half of one a Starship coming at 24 m/s was still
                    // turning as it flew past the standoff point and into the station; under 4 m/s its thrusters stop it without a turn, and a
                    // plan made again and again a turn ahead would never arrive)
                    // the cheapest arrival (it was d / (2 + d / 150) s, or d / (1 + d / 300) for a slow turner: fast and dear from far)
                    double d = rho.Len, cost = 2 * d / (d / (1 + d / 300)); if (oval) tl = Math.Max(40, d / (1 + d / 300)); else tl = PlanTime(rr, vv, q, x, y, z, n, slow ? Math.Max(60, 1.2 * flip) : 40, leg > 0 ? RingRoom(v, Target) : null, leg == 1 ? 1.9 / n : double.MaxValue, out cost); arriveAt = Clock + tl;
                    Note($"plan: {d:0} m to the {LegName} in {tl:0} s, about {cost:0.0} m/s; {DvLeft(v):0} m/s left");
                }
                double x0 = M.Dot(rr, x), y0 = M.Dot(rr, y), z0 = M.Dot(rr, z), c = Math.Cos(n * tl), s = Math.Sin(n * tl), nt = n * tl;
                // Clohessy-Wiltshire: r(t) = Frr r0 + Frv v0 = q  ->  v0 (a point off the target's orbit: the tide pulls on the way there)
                double a11 = s / n, a12 = 2 * (1 - c) / n, a21 = -2 * (1 - c) / n, a22 = (4 * s - 3 * nt) / n;
                double b1 = M.Dot(q, x) - (4 - 3 * c) * x0, b2 = M.Dot(q, y) - (6 * (s - nt) * x0 + y0), det = a11 * a22 - a12 * a21;
                double vx = (b1 * a22 - a12 * b2) / det, vy = (a11 * b2 - a21 * b1) / det, vz = Math.Abs(s) > 1e-6 ? (M.Dot(q, z) - c * z0) * n / s : 0;
                V3 want = x * vx + y * vy + z * vz, dvw = want - (x * M.Dot(vv, x) + y * M.Dot(vv, y) + z * M.Dot(vv, z));
                if (oval && MeetPlan.Between(r, Kepler.Propagate(rt, vt, Mu, tl).r + (P - rt), tl, M.Nrm(M.Cross(r, vel)), 60) is { } exact) dvw = exact.v1 - vel;
                State = $"RENDEZVOUS: {rho.Len:0} M TO THE {LegName.ToUpperInvariant()}, ARRIVING IN {tl:0} S, CLOSING {vrel.Len:0.0} M/S, BURN {dvw.Len:0.00} M/S";
                V3 face = slow && vrel.Len > 1 ? -vrel : -port.Value.n; // (a slow turner keeps its engines toward where it goes: ready to brake)
                if (!Burn(v, dvw, Lean && rho.Len > 250 ? .25 : .1)) { Quiet(v); Thrifty = true; Aim(v, face); }
                else if (v.Throttle == 0 && v.Trans.Len2 > 0) Aim(v, face);
                return;
            }
            case Docking:
                State = VesselDocking.AssistState; if (VesselDocking.Assist == v && PortOf(Target) is { } pp && (r - pp.at).Len > 1500) { Go(Failed); Note("it drifted away from the port"); Abort(); return; }
                if (VesselDocking.Assist == null && Vessels.All.Contains(v) && Vessels.All.Count >= dockCount)
                {
                    if (Clock - PhaseClock > 5 && !VesselDocking.StartAssist(v, Target, WantPort)) { Go(Failed); Note("the docking autopilot gave up"); Abort(); }
                }
                return;
        }
    }

    /// <summary>The guided climb (see <see cref="Guided"/>), one step: the first stage a gravity turn, the second guided into the transfer
    /// orbit; engines off once its apoapsis is at the target's height, then the transfer phase coasts up to it.</summary>
    static void GuidedAscent(Vessel v, V3 r, V3 vel, V3 up, V3 east, double alt, double apo, double peri, double r2, string orbit)
    {
        double vs = M.Dot(vel, up), vh = M.Dot(vel, east), g = PlanetBody.Gravity(r.Len), F = MaxThrust(v), m = v.Mass;
        V3 wind = vel - Turning.GroundVel(r); double q = .5 * Atmosphere.Outside(r.Len).Density * wind.Len2; // (against the air, which goes round with the ground)
        if (staged == 0)
        {   // up, the kick, then along the velocity; full throttle under 2.5 g, eased off past 90 % of the dynamic pressure allowed (never
            // under the weight)
            double velTilt = wind.Len > 1 ? Math.Acos(Math.Clamp(vs / wind.Len, -1, 1)) : 0, kick = KickTilt * Math.PI / 180;
            V3 dir = alt < SameAir(KickAlt) ? up : velTilt < kick ? up * Math.Cos(kick) + east * Math.Sin(kick) : wind / wind.Len;
            if (alt >= 1500 && velTilt >= kick)
            {   // back onto the reference climb, never more than AoaMax off the velocity (the thrust lost to it: 0.1 %)
                double want = velTilt + Math.Clamp(RefTiltAt(EarthAltOf(alt) / 1000) * Math.PI / 180 - velTilt, -AoaMax * Math.PI / 180, AoaMax * Math.PI / 180);
                dir = up * Math.Cos(want) + east * Math.Sin(want);
            }
            Aim(v, dir);
            double thr = F > 0 ? Math.Min(1, MaxAccel * m / F) : 1;
            double gq = GuidedMaxQ * GScale; if (F > 0 && q > .9 * gq) thr = Math.Min(thr, Math.Max(g * m / F, thr * (1 - (q - .9 * gq) / (.1 * gq))));
            v.Throttle = thr;
            State = $"ASCENT (GRAVITY TURN): TILT {Math.Acos(Math.Clamp(M.Dot(v.Ey, up), -1, 1)) * 180 / Math.PI:0.0} DEG  Q {q / 1000:0.0} KPA  {orbit}";
            return;
        }
        // the second stage: into the orbit from InsertAlt up to the target's height, its lowest point here
        // (where its path tops out already, when that is higher: no thrust spent on height it has)
        double rT = wayUp == 2 ? R + Ins : Math.Clamp(apo, R + Ins, Math.Max(R + Ins, r2 - 5000)), vT = Math.Sqrt(Mu * (2 / rT - 2 / (rT + r2)));
        var inf = VesselPhysics.Get(v); double bar = Atmosphere.Outside(r.Len).Bar, flow = 0;
        foreach (var e in inf.Engines) if (!e.D.Rcs && v.Engines.Contains(e.Key) && !e.Out) flow += e.D.MassFlow;
        double a = F > 0 ? F / m : 0, ve = flow > 0 ? F / flow : 3000;
        if (!topBurn && (apo >= r2 && peri >= R + AirTop + 300 || vh >= vT && Math.Abs(vs) < 3 && peri >= R + AirTop + 300 || apo > r2 + 20000 && vh > .95 * vT && Light < .5))
        {
            v.Throttle = 0; arriveAt = double.NaN;
            Note($"engines off at {alt / 1000:0.0} km, {vel.Len:0} m/s: orbit {(peri - R) / 1000:0.0} x {(apo - R) / 1000:0.0} km, {DvLeft(v):0} m/s left; the target {Ahead(r, Target.ToWorld(Target.CoM), M.Nrm(M.Cross(Target.ToWorld(Target.CoM), Target.Vel))) * 180 / Math.PI:0.00} deg ahead");
            Go(Transfer); return;
        }
        if (a <= 0) { v.Throttle = 1; return; }
        // a ship let go nearly in orbit (decided as it is let go): up along its velocity and one burn at the top for what is missing. In the
        // air still (30 kPa at 35 km, 1,500 m/s) its nose stays into the wind: turned out of it the air tumbled it at 80 degrees a second,
        // and with its engines off nothing held it, so they burn a little till it is out of the air
        double need = Math.Max(1, vT - vh * r.Len / rT), tDv = ve / a * (1 - Math.Exp(-need / ve)), tTop = vs > 0 ? TimeToApo(r, vel) : 0;
        if (wayUp == 0) { wayUp = tTop > 2.5 * tDv && apo > R + .7 * Ins ? 1 : 2; if (wayUp == 1) Note($"nearly in orbit ({need:0} m/s short): up along its path, then a burn at the top"); }
        if (wayUp == 1 && !topBurn)
        {
            V3 along = q > 60 ? wind / wind.Len : vel / vel.Len; bool low = apo < R + Ins + 300; double angV = Aim(v, along);
            v.Throttle = q > 500 && angV > .05 ? .6 : low ? .4 : q > 60 && need > 15 ? (apo > R + 78000 ? .03 : .08) : 0; // (off it: more thrust, its engines steer it)
            State = $"ASCENT ({(low ? "RAISING ITS PATH" : q > 60 ? "OUT OF THE AIR" : "COASTING UP")}): TOP IN {tTop:0} S, {need:0} M/S TO BURN THERE  {orbit}";
            if (!low && tTop < tDv * .5 + 15) { topBurn = true; Note($"insertion burn at {alt / 1000:0.0} km: {need:0} m/s"); } return;
        }
        if (topBurn)
        {
            // along the orbit only, half before the top and half after (the little climb rate left is not chased: the ship turned after it for minutes)
            double left = Math.Sqrt(Mu * (2 / r.Len - 2 / (r.Len + Math.Max(r2, r.Len + 1000)))) - vh;
            if (left > .3) { double angI = Aim(v, east); v.Throttle = angI < .1 ? Math.Clamp(left / (a * .8), .02, 1) : 0; State = $"INSERTION BURN: {left:0.0} M/S TO GO  {orbit}"; return; }
            Quiet(v); arriveAt = double.NaN; Note($"engines off at {alt / 1000:0.0} km, {vel.Len:0} m/s: orbit {(peri - R) / 1000:0.0} x {(apo - R) / 1000:0.0} km, {DvLeft(v):0} m/s left; the target {Ahead(r, Target.ToWorld(Target.CoM), M.Nrm(M.Cross(Target.ToWorld(Target.CoM), Target.Vel))) * 180 / Math.PI:0.00} deg ahead");
            Go(Transfer); return;
        }
        var (sinP, tgo) = Steer(r.Len, vs, vh, a, ve, rT, vT);
        V3 dir2 = up * sinP + east * Math.Sqrt(Math.Max(0, 1 - sinP * sinP));
        double ang = Aim(v, dir2);
        // the last of it gently, so it stops where it should (about half a second of thrust at the end)
        double dvLeft = Math.Max(vT - vh, (r2 - apo) / 1000);
        v.Throttle = Math.Clamp(dvLeft / (a * .5), .05, 1) * (ang < .3 ? 1 : .5);
        State = $"ASCENT (GUIDED): PITCH {Math.Asin(sinP) * 180 / Math.PI:0.0} DEG, {tgo:0} S TO GO, {vT - vh:0} M/S  {orbit}";
    }
    /// <summary>Closed-loop guidance into an orbit whose lowest point is at rT with speed vT there: the sine of the pitch above the horizon
    /// and the time to go. The net radial acceleration is planned as A + B t so that both the height and a zero climb rate arrive in the time
    /// to go (from the rocket equation for the speed still to gain); the thrust's radial part is A plus gravity less the centrifugal part.</summary>
    public static (double sinPitch, double tgo) Steer(double r, double vr, double vh, double a, double ve, double rT, double vT)
    {
        double g = Mu / (r * r), cen = vh * vh / r;
        double dv = Math.Sqrt((vT - vh) * (vT - vh) + vr * vr) + Math.Max(0, g - cen) * 30;
        double tau = ve / a, tgo = Math.Max(3, tau * (1 - Math.Exp(-Math.Min(dv / ve, 5))));
        double S(double T) { double dr = rT - r - vr * T; return ((vr * T * T * T / 6 + T * T / 2 * dr) * 12 / (T * T * T * T) + g - cen) / a; } // (A from the two conditions, solved)
        // a plan it can't fly (more climb than its thrust gives: thrust under weight, the climb rate falling) is planned longer: pointed
        // straight up it gains no speed along the orbit, which is what would relieve it, and the falling climb rate asked for more still
        double s = S(tgo), T = tgo;
        while (s > SteerMax && T < 4 * tgo) { T *= 1.05; s = S(T); }
        return (Math.Clamp(s, -1, SteerMax), tgo);
    }
    /// <summary>The steepest the guided second stage points (sine of the pitch above the horizon).</summary>
    public const double SteerMax = .8;
    /// <summary>
    /// The rendezvous' arrival time: of the Clohessy-Wiltshire transfers from here to the standoff point, the one that costs least (the burn
    /// now plus the one stopping there), with a light weight on time (2 m/s a 1,000 s), no sooner than tMin and within one target orbit.
    /// A fast approach is dear: 16 km in 300 s took about 110 m/s; in about a third of an orbit it takes a few.
    /// </summary>
    static double PlanTime(V3 rho, V3 vv, V3 q, V3 x, V3 y, V3 z, double n, double tMin, (V3 a, double r, double z)? ring, double tMax, out double cost)
    {
        double x0 = M.Dot(rho, x), y0 = M.Dot(rho, y), z0 = M.Dot(rho, z), vx0 = M.Dot(vv, x), vy0 = M.Dot(vv, y), vz0 = M.Dot(vv, z);
        double best = tMin, bc = double.MaxValue, period = 2 * Math.PI / n;
        for (double t = tMin; t <= Math.Min(period, Math.Max(tMax, tMin)); t += 5)
        {
            double c = Math.Cos(n * t), s = Math.Sin(n * t), nt = n * t;
            double a11 = s / n, a12 = 2 * (1 - c) / n, a21 = -2 * (1 - c) / n, a22 = (4 * s - 3 * nt) / n, det = a11 * a22 - a12 * a21;
            if (Math.Abs(det) < 1e-6 / n || Math.Abs(s) < .02) continue; // (near whole orbits the solution blows up)
            double b1 = M.Dot(q, x) - (4 - 3 * c) * x0, b2 = M.Dot(q, y) - (6 * (s - nt) * x0 + y0);
            double vx = (b1 * a22 - a12 * b2) / det, vy = (a11 * b2 - a21 * b1) / det, vz = (M.Dot(q, z) - c * z0) * n / s;
            double d1 = Math.Sqrt((vx - vx0) * (vx - vx0) + (vy - vy0) * (vy - vy0) + (vz - vz0) * (vz - vz0));
            double ex = 3 * n * s * x0 + c * vx + 2 * s * vy, ey = 6 * n * (c - 1) * x0 - 2 * s * vx + (4 * c - 3) * vy, ez = -n * s * z0 + c * vz;
            double cc = d1 + Math.Sqrt(ex * ex + ey * ey + ez * ez) + .002 * t;
            if (ring != null && Through(x0, y0, z0, vx, vy, vz, n, t, new V3(M.Dot(ring.Value.a, x), M.Dot(ring.Value.a, y), M.Dot(ring.Value.a, z)), ring.Value.r, ring.Value.z)) cc += 1000; // (only when there is no other way)
            if (cc < bc) { bc = cc; best = t; }
        }
        cost = (bc >= 1000 ? bc - 1000 : bc) - .002 * best; return best;
    }
    /// <summary>The room a ring station's ring takes up, with the vessel's own size round it: its axis (world), how far out from it, how far
    /// along it either way from the target's centre; null for a target without one.</summary>
    static (V3 a, double r, double z)? RingRoom(Vessel v, Vessel t)
    {
        if (Bearings.Of(t) is not { } br || br.Ring.Ring is not { } rb) return null;
        V3 a = M.Nrm(br.Axis); double off = Math.Abs(M.Dot(br.Ring.ToWorld(br.Ring.CoM) - t.ToWorld(t.CoM), a)), own = v.BoundsRadius + 15;
        return (a, rb.Rout + own, rb.W / 2.0 + off + own);
    }
    /// <summary>Whether the coasting path from here (target's turning frame) comes into the ring's room on its way (out of it at first).</summary>
    static bool Through(double x0, double y0, double z0, double vx, double vy, double vz, double n, double tEnd, V3 a, double rr, double zz)
    {
        bool was = true;
        for (int k = 0; k <= 60; k++)
        {
            double t = tEnd * k / 60, c = Math.Cos(n * t), s = Math.Sin(n * t), nt = n * t;
            V3 p = new((4 - 3 * c) * x0 + s / n * vx + 2 * (1 - c) / n * vy, 6 * (s - nt) * x0 + y0 - 2 * (1 - c) / n * vx + (4 * s - 3 * nt) / n * vy, c * z0 + s / n * vz);
            double h = M.Dot(p, a); bool inside = Math.Abs(h) < zz && (p - a * h).Len < rr;
            if (inside && !was) return true; was = inside;
        }
        return false;
    }

    public static string HudLine() => DockAutopilot.V != null && DockAutopilot.V == V ? $"\n{names[Phase]}  {State}  (O: {(Watching ? "BACK" : "WATCH")})" : V == null && Phase == Failed && DockAutopilot.Phase == DockAutopilot.Failed ? null : V == null && Phase == Failed && Log.Count > 0 ? "\nLAUNCH AUTOPILOT FAILED: " + FailReason() : V == null && Phase != Done ? null : $"\nLAUNCH AUTOPILOT ({V?.Name.ToUpperInvariant() ?? "DONE"}): {names[Phase]}  {State}  (O: {(Watching ? "BACK" : "WATCH")})";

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
        if (Watching) { camBack = new V3(C.x, C.y, C.z); hadCam = true; UI.Note("Watching the rocket (the mouse turns the view, O: back)", 3); }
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
