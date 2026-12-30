using System.Text.Json.Nodes;
namespace CubePlanet;

/// <summary>
/// The autopilot to a place on the body one is on (VESSELS.md section 90), for any vessel: it looks at what the vessel can do, not at what it is. What holds it up (rotors, an envelope, wings, water,
/// wheels, engines under it) and what pushes it along say how it can go there; of the ways it can, it takes the quickest. Rotors lift it over everything and set it down there; an envelope floats it there;
/// wings need level ground to come down on (without any it circles over the place); on water it goes round the land, on wheels round what is too steep, and a rocket goes up into an orbit and comes down there.
/// </summary>
public static class PlacePilot
{
    public enum How { None, Hover, Float, Wings, Sail, Drive, Rocket }
    /// <summary>What is known of a way there, worked out a little at a time (Working: not yet).</summary>
    public sealed class Plan
    {
        public Vessel V, Ship; public V3 From, Asked, End; public How Way; public bool Ok, Working = true; public string Why = "", Ends = ""; public double Far, Seconds, Uses, Has; internal Route Route; internal Strip Strip; internal List<How> Left; internal readonly List<string> No = new(); internal readonly List<Plan> Can = new();
        /// <summary>What it would use of what it has (0..1; NaN: nothing that runs out, or not known).</summary>
        public double Share => Has > 0 && Uses > 0 ? Uses / Has : double.NaN;
    }
    public static Vessel V; public static string State = ""; public static readonly List<string> Log = new(); public static bool Failed { get; private set; } public static Plan Now { get; private set; }
    public static How Way => V == null ? How.None : Now.Way;
    const int Up = 0, Go = 1, Final = 2, Down = 3, Stop = 4, Circle = 5; static int phase; static double clock, since, checkAt, ground, stuckAt, stuckLeft, backTill, pitch, still; static int at, tries; static readonly HashSet<V3> bad = new(); static string low = "";
    /// <summary>How high over the highest ground on its way it goes on rotors and afloat (m), and on wings.</summary>
    const double Clear = 60, WingClear = 220;

    // ---------- what it can do
    static V3 UpOf(Vessel v) => M.Nrm(v.ToWorld(v.CoM));
    static V3 Local(Vessel v, V3 w) => new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez));
    /// <summary>What pushes it along the ground (its frame, N at full): its propellers and engines, or its driven wheels.</summary>
    static V3 Push(Vessel v, bool wheels)
    {
        var inf = VesselPhysics.Get(v); V3 up = Local(v, UpOf(v)), s = new(); if (wheels) { foreach (var w in inf.Wheels) if (w.D.Power > 0) s += w.Front * (w.D.Torque / w.D.Radius); return s - up * M.Dot(s, up); }
        var air = Atmosphere.Outside(v.ToWorld(v.CoM).Len); foreach (var p in inf.Props) s += p.Dir * Propulsion.Thrust(p.D.Power * WaterMachines.JoulesPerE * Propulsion.Eta, 0, Propulsion.Rho(v, p.At, air.Density), p.D.Area);
        foreach (var g in inf.Engines) if (!g.D.Rcs && Math.Abs(M.Dot(g.Dir, up)) < .4) s += g.Dir * (g.D.AirBreathing ? g.D.ThrustVac * Math.Min(1.2, air.O2Bar / (VesselPart.SeaBar * .2095)) : g.D.Thrust(air.Bar)); return s - up * M.Dot(s, up);
    }
    /// <summary>Its wings: their area lying flat (m^2) and how much they lift at most before they stall; the speed under which they don't carry it (m/s).</summary>
    static double StallSpeed(Vessel v)
    {
        var inf = VesselPhysics.Get(v); V3 up = Local(v, UpOf(v)), ahead = Push(v, false); if (ahead.Len < 1) return double.PositiveInfinity; ahead = M.Nrm(ahead); double s = 0; V3 at = v.ToWorld(v.CoM);
        foreach (var f in inf.Fins) if (f.D.Deflect == 0 && Math.Abs(M.Dot(f.N, up)) > .7) s += f.D.Area * Propulsion.Coeffs(Propulsion.Stall * .95, Math.Abs(M.Dot(f.A1, ahead)) < Math.Abs(M.Dot(f.A2, ahead)) ? f.Asp1 : f.Asp2).cl;
        double rho = Atmosphere.Outside(Math.Max(at.Len, R)).Density; return s <= 0 || rho <= 0 ? double.PositiveInfinity : Math.Sqrt(2 * v.Mass * VesselPhysics.GravityAt(at).Len / (rho * s));
    }
    /// <summary>What it stands or flies on now, and what it could go on: every way it has the parts for.</summary>
    public static List<How> Ways(Vessel v)
    {
        var l = new List<How>(); if (v == null || v.Count == 0 || v.Rock != null || World.Void || World.Rock || World.Planet.NoGround) return l; var inf = VesselPhysics.Get(v); double alt = v.ToWorld(v.CoM).Len - R; bool low = alt < Math.Max(HMAX + 3000, 12000);
        if (low && Bearings.Of(v) == null)
        {
            if (Rotors.Lifts(v)) l.Add(How.Hover); double push = Push(v, false).Len, g = VesselPhysics.GravityAt(v.ToWorld(v.CoM)).Len; bool wet = v.Hydro is { InLiquid: true };
            if (inf.Balloons.Count > 0 && push > 0 && Balloons.Load(v) is { n: > 0 } q && q.most > q.weighs * .98) l.Add(How.Float);
            if (!wet && !l.Contains(How.Float) && push > .08 * v.Mass * g && inf.Fins.Any(f => f.D.Deflect > 0) && StallSpeed(v) is var vs && vs < 140 && (!OnGround(v) || inf.Wheels.Count > 0)) l.Add(How.Wings);
            if (wet && push > 0) l.Add(How.Sail); if (inf.Wheels.Any(w => w.D.Power > 0 && w.D.Flange <= 0) && Push(v, true).Len > 0 && OnGround(v)) l.Add(How.Drive);
        }
        if (inf.Main.Count > 0 && inf.Pod != null && LaunchAutopilot.ThrustToWeight(v).full > 1.05 && OrbitAutopilot.OnGround(v)) l.Add(How.Rocket); return l;
    }
    /// <summary>It has rotors or an envelope, and is too heavy for them.</summary>
    static string Weak(Vessel v)
    {
        var inf = VesselPhysics.Get(v); if (v.ToWorld(v.CoM).Len - R > Math.Max(HMAX + 3000, 12000)) return "It is too high up: it has to come down into an orbit or to the ground first"; string you = v.RiderMass > 500 ? $", {Mass.Text(v.RiderMass)} of it what you carry" : "";
        if (inf.Rotors.Count > 0) return $"Its rotors don't lift it here: it weighs {Mass.Text(v.Mass)}{you}"; return inf.Balloons.Count > 0 ? $"Its envelope does not lift it here: it weighs {Mass.Text(v.Mass)}{you}" : null;
    }
    /// <summary>Something under it carries it (ground, a deck), or it sleeps there.</summary>
    static bool OnGround(Vessel v) => VesselPhysics.Get(v).Wheels.Any(w => w.Touch) || M.Dot(v.ContactAcc, UpOf(v)) > .5 || v.Asleep && VesselPhysics.Get(v).Balloons.Count == 0;
    /// <summary>What it has aboard to run on (E: its batteries, and what its turbines make of their fuel); endless: something aboard makes more as it goes.</summary>
    static (double E, bool endless) Energy(Vessel v)
    {
        double e = 0; bool more = false; var inf = VesselPhysics.Get(v); foreach (var c in v.Cells()) { if (BEH[c.id] is BatteryBehavior) e += v.Entity(c.x, c.y, c.z)?.Num("energy") ?? 0; else if (BEH[c.id] is SolarPanelBehavior or ReactorBehavior or SmallReactorBehavior or RtgBehavior or FuelCellBehavior or SteamTurbineBehavior) more = true; }
        foreach (var t in inf.Turbines.Select(t => DEFS[v.Get(t.X, t.Y, t.Z)].Vessel.Turbine).DistinctBy(d => d.Fuel)) e += inf.Tanks.Where(q => q.Prop == t.Fuel).Sum(q => v.Entity(q.X, q.Y, q.Z)?.Num("fill") ?? 0) * GasTurbineBehavior.EPerKg(t); return (e, more);
    }

    // ---------- can it get there?
    /// <summary>A way for v to a place (the ground's top there, the ground's axes); ship: onto that vessel's pad. Look at it with <see cref="Work"/> until it is no longer Working.</summary>
    public static Plan Look(Vessel v, V3 place, Vessel ship = null) => new() { V = v, From = v.ToWorld(v.CoM), Ship = ship, Asked = place, End = place, Left = Ways(v), Far = Surface.To(v.ToWorld(v.CoM), place).far };
    /// <summary>Works on for so many ms at most.</summary>
    public static void Work(Plan p, double ms) => Turning.Ground(() => { var sw = System.Diagnostics.Stopwatch.StartNew(); while (p.Working && sw.Elapsed.TotalMilliseconds < ms) Next(p, ms - sw.Elapsed.TotalMilliseconds); });
    static void Next(Plan p, double ms)
    {
        if (p.Left.Count == 0)
        {
            p.Working = false; if (p.Can.Count == 0) { p.Why = p.No.Count > 0 ? string.Join(". ", p.No) : Weak(p.V) ?? "Nothing on it moves it over the ground: it needs rotors, wings, driven wheels, or propellers and something to float it"; return; }
            var b = p.Can.OrderBy(q => q.Seconds).First(); p.Ok = true; p.Way = b.Way; p.End = b.End; p.Ends = b.Ends; p.Seconds = b.Seconds; p.Uses = b.Uses; p.Has = b.Has; p.Route = b.Route; p.Strip = b.Strip; return;
        }
        var v = p.V; var way = p.Left[0]; void No(string why) { p.No.Add(why); p.Left.RemoveAt(0); p.Route = null; p.Strip = null; } V3 here = v.ToWorld(v.CoM); var inf = VesselPhysics.Get(v); double g = VesselPhysics.GravityAt(here).Len, W = v.Mass * g; var air = Atmosphere.Outside(here.Len);
        void Yes(V3 end, double secs, string ends, double uses = 0, double has = 0)
        {
            if (has > 0 && uses > has * .95) { No($"What it runs on is not enough: it would get about {Km(p.Far * has / uses * .95)} of the {Km(p.Far)}"); return; }
            p.Can.Add(new Plan { Way = way, End = end, Seconds = secs, Ends = ends, Uses = uses, Has = has, Route = p.Route, Strip = p.Strip }); p.Left.RemoveAt(0); p.Route = null; p.Strip = null;
        }
        switch (way)
        {
            case How.Hover: case How.Float:
                {
                    var spot = p.Ship != null ? null : Landing(p.Asked); if (spot is { Ok: false }) { No($"It can't be set down there: {spot.Why.ToLowerInvariant()}"); return; } V3 end = spot?.Top ?? p.Asked; double far = Surface.To(here, end).far, moved = spot?.Moved ?? 0; string ends = p.Ship != null ? $"on {p.Ship.Name}" : moved >= 1 ? $"on the nearest flat place, {moved:0} m from there" : "right there"; var (e, more) = Energy(v);
                    if (way == How.Hover)
                    {
                        if (Blown(here, end, Rotors.GoFast * .8, Rotors.GoFast * .9) is { } much) { No(much); return; } double fast = Rotors.GoFast * .9, t = far / fast + 60, all = inf.Rotors.Sum(c => c.D.Area * Math.Max(0, M.Dot(v.DirToWorld(c.Dir), M.Nrm(here)))), pw = 0; foreach (var c in inf.Rotors) { double share = c.D.Area * Math.Max(0, M.Dot(v.DirToWorld(c.Dir), M.Nrm(here))) / Math.Max(all, 1e-9); pw += share > 0 ? Rotors.PowerFor(W * share, 0, fast * .7, air.Density, c.D.Area) : c.D.Power * WaterMachines.JoulesPerE * .3; }
                        Yes(end, t, ends, more ? 0 : pw / WaterMachines.JoulesPerE * t, e);
                    }
                    else { var (fast, pw) = Cruise(v, false); double t = far / Math.Max(fast * .2, fast + Math.Min(0, M.Dot(WeatherWork.Mean(here), Surface.To(here, end).way))) + 200; if (Blown(here, end, fast * .8, fast, t * 1.5) is { } much) { No(much); return; } Yes(end, t, ends, more ? 0 : pw * t, inf.Props.Count > 0 ? e : 0); }
                    return;
                }
            case How.Wings:
                {
                    double vs = StallSpeed(v), push = Push(v, false).Len, need = vs * vs * 1.21 / (2 * .8 * Brakes(v, g)) + 220, half = Half(v) + 1; bool on = OnGround(v);
                    if (on && p.Strip == null)
                    {   // off the ground first: straight on from where it stands
                        double run = Math.Pow(vs * 1.35, 2) / (2 * Math.Max(.2, push / v.Mass - .04 * g)) * 1.3 + 80; V3 d = M.Nrm(here), t = M.Nrm(Surface.Level(v.DirToWorld(M.Nrm(Push(v, false))), d)); double free = Strip.Run(d, t, half, run, 5); if (free < run) { No($"To take off it needs {run:0} m of level ground straight ahead: there are {free:0}"); return; }
                    }
                    p.Strip ??= new Strip(p.Asked, need, half); if (!p.Strip.Work(ms)) return; bool can = p.Strip.Found == 1; double fast = vs * 1.7, far = Surface.To(here, p.Asked).far + (can ? 6000 : 0), secs = far / fast + 60;
                    double flow = 0, kg = 0; foreach (var f in inf.Engines.Where(q => !q.D.Rcs).Select(q => q.D).GroupBy(q => q.Fuel)) { flow += f.Sum(q => q.MassFlow); kg += inf.Tanks.Where(q => q.Prop == f.Key).Sum(q => v.Entity(q.X, q.Y, q.Z)?.Num("fill") ?? 0); } var (e, more) = Energy(v);
                    double drag = Math.Min(1, W / 7 / Math.Max(push, 1)); Yes(can ? (p.Strip.A + p.Strip.B) * .5 : p.Asked, secs, can ? $"on {p.Strip.Length:0} m of level ground {(p.Strip.Off < 60 ? "there" : $"{Km(p.Strip.Off)} from there")}" : $"over the place, circling: there are no {need:0} m of level ground within {Km(Strip.Reach)} to land on", flow > 0 ? flow * drag * secs : more ? 0 : inf.Props.Sum(q => q.D.Power) * drag * secs, flow > 0 ? kg : e); return;
                }
            case How.Sail: case How.Drive:
                {
                    bool sail = way == How.Sail; double far = Surface.To(here, p.Asked).far, wide = 2 * Half(v), deep = v.Hydro is { InLiquid: true } hy ? Math.Max(1, hy.LevelR - LowOf(v).Len) + 1 : 1; if (far > (sail ? 150000 : 12000)) { No(sail ? $"Too far to find a way over the water: {Km(far)}" : $"Too far to find a way over the ground: {Km(far)}, at most 12 km at a time"); return; }
                    p.Route ??= new Route(here, p.Asked, sail, sail ? Math.Clamp(Math.Max(v.BoundsRadius * 1.2, far / 250), 6, 400) : Math.Max(4, wide * .8), sail ? deep : wide); if (!p.Route.Work(ms)) return;
                    if (p.Route.Found < 0) { No(sail ? "There is no way there over water deep enough for it" : "On its wheels it needs level ground or a road all the way there: there is none without a step of a block, or water"); return; }
                    var (fast, pw) = sail ? Cruise(v, true) : (8, 0); double t = p.Route.Length / fast + 20; var (e, more) = Energy(v); if (!sail) pw = (.03 * W * p.Route.Length) / WheelPhysics.MotorEta / WaterMachines.JoulesPerE / Math.Max(t, 1);
                    V3 end = p.Route.Way[^1]; Yes(end * Surface.At(end).Top, t, p.Route.Moved > p.Route.Cell ? $"{Km(p.Route.Moved)} from there, as near as it gets" : "right there", more ? 0 : pw * t, sail && inf.Props.Count == 0 ? 0 : e); return;
                }
            case How.Rocket:
                {
                    if (p.Ship != null) { No("Onto a deck it lands out of an orbit: fly into one first"); return; } var spot = Landing(p.Asked); if (!spot.Ok) { No($"It can't land there: {spot.Why.ToLowerInvariant()}"); return; } double have = LaunchAutopilot.DvLeft(v, true), high = Low(), down = AirlessPilot.Here ? Math.Sqrt(PlanetBody.Mu / R) * 1.5 + 200 : LandingSite.DownCost(v, v.Mass * .3);
                    var q = OrbitAutopilot.Look(v, Over(v, spot.Top, high), have, down); if (!q.Ok) { No($"Up into an orbit and down there: {q.Why.ToLowerInvariant()}"); return; } Yes(spot.Top, q.Time + 4000, spot.Moved >= 1 ? $"on the nearest flat place, {spot.Moved:0} m from there" : "right there", q.Dv, have); return;
                }
        }
        p.Left.RemoveAt(0);
    }
    static string Km(double m) => UI.Far(m);
    public static void Forget() { Failed = false; if (V == null) State = ""; }
    /// <summary>The corners of its way that are left.</summary>
    public static IEnumerable<V3> Path(Plan p) => p.Route?.Way is { } w ? w.Skip(V != null && p == Now ? at : 0) : new[] { p.End };
    static LandingSite.Spot Landing(V3 place)
    {   // built level ground is as good as grown
        V3 d = M.Nrm(place), e = M.Nrm(M.Cross(d, Math.Abs(d.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), n = M.Cross(d, e); var s = Surface.At(d); bool flat = !s.Wet && !s.Blocked; for (int i = 0; i < 12 && flat; i++) { double a = i * Math.PI / 4, r = i < 8 ? LandingSite.Foot : LandingSite.Foot / 2; var q = Surface.At(M.Nrm(d + (e * Math.Cos(a) + n * Math.Sin(a)) * (r / R))); flat = !q.Wet && !q.Blocked && Math.Abs(q.Top - s.Top) < 1.2; }
        return flat && !LandingSite.Grown(d, s.Top - R) ? LandingSite.AtPad(d * s.Top, "") : LandingSite.Find(OrbitPlan.Lat(d), OrbitPlan.Lon(d));
    }
    static double Low() => AirlessPilot.Here ? Math.Max(OrbitPlan.Floor + 1000, MoonPilot.Usual(World.Planet)) : LandingSite.Best;
    static OrbitPlan.Goal Over(Vessel v, V3 top, double high) => Turning.Stars(() => { V3 r = v.ToWorld(v.CoM), n = M.Cross(r, Turning.FromGround(top)); if (n.Len < 1) n = M.Cross(r, new V3(0, 1, 0)); if (M.Dot(n, Turning.InStars ? M.Cross(r, Turning.GroundVel(r)) : n) < 0) n = n * -1; return new OrbitPlan.Goal { Peri = high, Apo = high, Normal = M.Nrm(n), Near = 3000, PlaneNear = .02 }; });
    /// <summary>How far its body reaches to the sides (m), seen the way it goes.</summary>
    static double Half(Vessel v) { V3 a = Push(v, false); if (a.Len < 1) a = Push(v, true); if (a.Len < 1) return v.BoundsRadius; V3 s = M.Nrm(M.Cross(Local(v, UpOf(v)), M.Nrm(a))); double m = 1; foreach (var w in VesselPhysics.Get(v).Wheels) m = Math.Max(m, Math.Abs(M.Dot(w.At - v.CoM, s)) + .5); return VesselPhysics.Get(v).Wheels.Count > 0 ? m : Math.Max(Math.Abs(M.Dot(v.Point(v.MaxX + 1, 0, v.MaxZ + 1) - v.Point(v.MinX, 0, v.MinZ), s)) / 2, 1); }
    /// <summary>Its lowest point (world).</summary>
    static V3 LowOf(Vessel v) { V3 up = UpOf(v), best = v.ToWorld(v.CoM); double low = 0; V3 c = best; for (int i = 0; i < 8; i++) { V3 q = v.ToWorld(new V3((i & 1) == 0 ? v.MinX : v.MaxX + 1, (i & 2) == 0 ? v.MinY : v.MaxY + 1, (i & 4) == 0 ? v.MinZ : v.MaxZ + 1)); double h = M.Dot(q - c, up); if (h < low) { low = h; best = c + up * h; } } return best; }
    static double Brakes(Vessel v, double g) { double f = 0, grip = 0; int n = 0; foreach (var w in VesselPhysics.Get(v).Wheels) { f += w.D.Brake / w.D.Radius; grip += w.D.Grip; n++; } return Math.Clamp(Math.Min(f / v.Mass, n > 0 ? grip / n * g : 0), .3, 8); }
    /// <summary>About how fast its propellers take it, and what they use for that (E/s).</summary>
    static (double fast, double E) Cruise(Vessel v, bool water)
    {
        var inf = VesselPhysics.Get(v); V3 a = M.Nrm(Push(v, false)); double cda = 0; for (int i = 0; i < 6; i++) { double s = (i & 1) == 0 ? 1 : -1; V3 d = i < 2 ? new V3(s, 0, 0) : i < 4 ? new V3(0, s, 0) : new V3(0, 0, s); cda += inf.CdA[i] * Math.Max(0, M.Dot(d, a)); }
        double rho = water ? (v.Hydro?.Rho ?? 1000) * .7 : Atmosphere.Outside(v.ToWorld(v.CoM).Len).Density, pw = inf.Props.Sum(p => p.D.Power), jets = Push(v, false).Len, f = pw > 0 ? Math.Cbrt(2 * pw * WaterMachines.JoulesPerE * Propulsion.Eta / Math.Max(rho * cda, 1e-6)) : Math.Sqrt(2 * jets / Math.Max(rho * cda, 1e-6)); return (Math.Clamp(f * .8, .5, 60), pw);
    }

    /// <summary>Has it anything to move by on this body? (Quick: which way, and whether it is enough, is worked out when a place is asked for.)</summary>
    public static bool Moves(Vessel v) { if (World.Void || World.Rock || World.Planet.NoGround || v.Rock != null) return false; var inf = VesselPhysics.Get(v); return inf.Rotors.Count + inf.Props.Count + inf.Engines.Count > 0 || inf.Wheels.Any(w => w.D.Power > 0); }
    static long flewAt; static Vessel flew; static bool flies;
    /// <summary>Has it another way than its rockets now (rotors, wings, an envelope...)? Looked at twice a second.</summary>
    public static bool Flies(Vessel v) { long now = Environment.TickCount64; if (flew != v || now > flewAt) { flew = v; flewAt = now + 500; flies = Ways(v).Any(w => w != How.Rocket); } return flies; }
    static Plan want;
    /// <summary>Goes there as soon as a way is found (P: down where it is).</summary>
    public static void Soon(Vessel v, V3 place) => want = Look(v, place);

    // ---------- flying it
    public static bool Start(Plan p, out string why)
    {
        if (p.Ok && p.Route != null && Surface.To(p.V.ToWorld(p.V.CoM), p.From).far > 3 * p.Route.Cell) p = Look(p.V, p.Asked, p.Ship); // (it has gone on since)
        while (p.Working) Work(p, 1000); if (!p.Ok) { why = p.Why; return false; } var v = p.V; if (V != null) Abort(); UI.StopPilots(v); V = v; Now = p; Failed = false; Log.Clear(); clock = since = checkAt = backTill = still = wrongSince = outTill = 0; stuckAt = 0; stuckLeft = 1e18; at = 0; tries = 0; bad.Clear(); low = ""; pitch = .05;
        v.Asleep = false; v.SleepT = 0; v.Sas = true; v.HoldSpin = false; v.HoldTo = 0; v.Brake = 0; v.HookDown = false; var inf = VesselPhysics.Get(v); if (p.Way is How.Float or How.Sail or How.Wings) { V3 up = Local(v, UpOf(v)), a = M.Nrm(Push(v, false)); foreach (var g in inf.Engines) if (!g.D.Rcs && Math.Abs(M.Dot(g.Dir, up)) < .4 && M.Dot(g.Dir, a) > .5) v.Engines.Add(g.Key); }
        Enter(p.Way switch { How.Wings => OnGround(v) ? Up : Go, How.Hover or How.Float or How.Rocket => Up, _ => Go }); why = $"{Doing(p.Way)} there: {Km(p.Far)}, about {FlightData.Time(p.Seconds).ToLowerInvariant()}. It ends {p.Ends}"; if (p.Way != How.Rocket) return true;
        if (OrbitAutopilot.Start(v, Over(v, p.End, Low()), out string w)) return true; why = w; Stopped(w); return false;
    }
    public static string Doing(How h) => h switch { How.Hover => "It flies on its rotors", How.Float => "It floats", How.Wings => "It flies on its wings", How.Sail => "It goes by water", How.Drive => "It drives", How.Rocket => "It flies up into an orbit and lands", _ => "" };
    public static void Abort() { var v = V; V = null; State = ""; if (v == null) return; if (Now.Way == How.Rocket) { if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (AirlessPilot.V == v) AirlessPilot.Abort(); return; } Free(v); }
    static void Free(Vessel v) { v.Pitch = v.Yaw = v.Roll = v.Brake = v.RotorClimb = 0; if (Now.Way is How.Float or How.Sail or How.Drive || OnGround(v)) v.Throttle = 0; v.FinHold = null; v.FinTurn = 0; if (v.RotorHold) v.RotorAlt = double.NaN; }
    static void Enter(int p) { phase = p; since = clock; Note($"phase {p}"); }
    static void Note(string s) { Log.Add($"{clock,7:0.0} s  {s}"); }
    static void Done(string how) { var v = V; Note(how); V = null; State = ""; Free(v); v.Throttle = 0; UI.Note($"{v.Name}: {how}", 6); }
    static void Stopped(string why) { var v = V; Note("stopped: " + why); V = null; Failed = true; State = why; Free(v); UI.Note($"{v.Name} stopped: {why}", 8); }
    public static double MaxDt => V == null || Now.Way == How.Rocket ? double.PositiveInfinity : .1;
    /// <summary>The fastest time may go by itself while it goes there: near the ground, and as fast as the land round it can be made.</summary>
    public static double MostWarp => V == null || Now.Way == How.Rocket ? double.PositiveInfinity : phase is Up or Final or Down or Stop ? 1 : phase == Circle ? 1 : Math.Max(1, 250 / Math.Max(5, V.Vel.Len));
    public static string HudLine() => V == null ? null : "\n" + State.ToUpperInvariant();

    /// <summary>A turn about the vertical (its share of the most, + left), and a tilt (world), as the pilot's keys give it.</summary>
    static void Steer(Vessel v, V3 up, double turn, V3 tip = default) { V3 u = up * Math.Clamp(turn, -1, 1) + tip; v.Pitch = M.Dot(u, v.Ex); v.Roll = M.Dot(u, v.Ey); v.Yaw = M.Dot(u, v.Ez); }
    static double Side(V3 from, V3 to, V3 up) => Math.Atan2(M.Dot(M.Cross(from, to), up), M.Dot(from, to));

    public static void Step(double dt)
    {
        if (want is { } w) { if (!Vessels.All.Contains(w.V)) want = null; else { Work(w, 2); if (!w.Working) { want = null; UI.Note(Start(w, out string why) ? why : "It can't: " + why, 8); } } }
        if (V != null) Turning.Ground(() => { clock += dt; if (!Vessels.All.Contains(V)) { V = null; State = ""; return; } StepNow(dt); });
    }
    /// <summary>Does it blow harder than it can fly against, here or there? Says so, and when it will be calmer; null: no.</summary>
    static string Blown(V3 from, V3 to, double bears, double flies, double seconds = 0)
    {
        if (!Weather.Any) return null; double At(V3 p, double? hours) { var n = hours is { } h ? Weather.At(p, h) : WeatherWork.Near(p); return n.Wind.Len * 1.35 * (1 + n.Gust) / 2; } double now = Math.Max(At(from, null), At(to, null)), most = now, late = 0; for (double t = 100; t <= seconds; t += 100) { double h = t * Orrery.HoursPerSecond, w = Math.Max(At(from, Orrery.Hours + h), At(to, Orrery.Hours + h)); if (w > most) (most, late) = (w, h); } if (most < bears) return null; /* (all the way there: an airship set out in a breeze it could fly against, and was carried off when that freshened) */
        string when = ""; for (double h = late + .25; h < 60; h += .25) if (Math.Max(At(from, Orrery.Hours + h), At(to, Orrery.Hours + h)) < bears * .8) { when = $". It will be calmer in {FlightData.Time(h / Orrery.HoursPerSecond).ToLowerInvariant()}"; break; } return $"The wind {(now < bears ? "will be" : "is")} too strong for it: {most:0} m/s, and it flies {flies:0}{when}";
    }
    static void StepNow(double dt)
    {
        var v = V; var inf = VesselPhysics.Get(v); if (Now.Way == How.Rocket) { Rocket(v); return; } v.Asleep = false; v.SleepT = 0; if (v.Sas == false) v.Sas = true;
        if (Now.Ship is { } s) { if (!Vessels.All.Contains(s) || LandingAutopilot.PadOn(s) is not { } pl) { Stopped("the ship it was to land on is gone"); return; } Now.End = s.ToWorld(pl); }
        V3 com = v.ToWorld(v.CoM), up = M.Nrm(com), flat = Surface.Level(v.Vel, up); var (way, far) = Surface.To(com, Now.End); double alt = com.Len - R, vz = M.Dot(v.Vel, up), foot = M.Dot(com - LowOf(v), up);
        switch (Now.Way) { case How.Hover: Hover(v, com, up, flat, way, far, alt, vz, foot); break; case How.Float: Float(v, inf, com, up, flat, way, far, alt, vz, foot, dt); break; case How.Wings: Wings(v, inf, com, up, flat, alt, vz, foot, dt); break; default: Follow(v, inf, com, up, flat, dt); break; }
        if (V == v && clock > checkAt + 5) Fuel(v, far);
    }

    // ---- running out: seen from what it uses as it goes
    static double lastHas; 
    static void Fuel(Vessel v, double far)
    {
        double had = lastHas, t = clock - checkAt; checkAt = clock; double has = Now.Way == How.Wings && VesselPhysics.Get(v).Engines.Count > 0 ? VesselPhysics.Get(v).Tanks.Sum(q => v.Entity(q.X, q.Y, q.Z)?.Num("fill") ?? 0) : Energy(v).E; lastHas = has; if (clock < 30 || phase is Up or Down or Stop || had <= has) { if (had <= has) low = ""; return; }
        double left = has / ((had - has) / t), need = phase == Circle ? 180 : far / Math.Max(1, v.Vel.Len) + 45; low = left < need ? $"  only {FlightData.Time(left).ToLowerInvariant()} of {(Now.Way == How.Wings && VesselPhysics.Get(v).Engines.Count > 0 ? "fuel" : "power")} left" : "";
        if (Now.Way == How.Hover && left < need && left < 90 && phase == Go) { var s = Landing(v.ToWorld(v.CoM)); if (s.Ok) { Now.Ship = null; Now.End = s.Top; Note("runs out: lands here"); low = "  running out of power: it lands here"; } }
    }

    // ---- on rotors: up, over there, down
    static void Hover(Vessel v, V3 com, V3 up, V3 flat, V3 way, double far, double alt, double vz, double foot)
    {
        if (Rotors.Lifts(v) == false) { Stopped("its rotors no longer carry it"); return; } if (!v.RotorHold && phase != Down) Rotors.Engage(v); V3 moves = Now.Ship is { } s ? Surface.Level(Vessels.PointVel(s, Now.End), up) : new V3();
        if (phase < Down) { ground = Math.Max(0, Surface.Highest(up, way, Math.Min(far, 60 + flat.Len * 25), 40)); v.RotorClimb = 0; v.RotorAlt = R + Math.Max(ground, Now.End.Len - R) + Clear + foot; }
        double fast = Rotors.GoFast * .95; V3 want = moves + way * Math.Min(fast, Math.Min(Math.Sqrt(2 * 1.1 * far), far * .3)); if (phase == Up) want = moves; V3 ahead = M.Nrm(Surface.Level(-v.Ez, up)), side = M.Cross(up, ahead); double err = far > 25 ? Side(ahead, way, up) : 0; if (Math.Abs(err) > .5 && phase == Go) want = moves + (want - moves) * .15;
        V3 go = ahead * (M.Dot(want, ahead) / Rotors.GoFast) + side * (M.Dot(want, side) / Rotors.GoSide); if (go.Len > 1) go = M.Nrm(go); Steer(v, up, phase == Up || Math.Abs(err) < .02 ? 0 : err * 1.4, M.Cross(up, go));
        if (phase == Up) { State = "Going up"; if (alt - foot - Math.Max(0, LandingSite.Ground(up).h) > 30 && (v.RotorAlt - com.Len < 25 || vz < .3 && clock - since > 40)) Enter(Go); }
        else if (phase == Go) { State = $"Flying there, {Km(far)} to go{low}"; if (far < 1.5 && (flat - moves).Len < .8) Enter(Down); }
        else { State = $"Setting down, {Math.Max(0, com.Len - foot - Now.End.Len):0} m up"; v.RotorClimb = -1; if (far > 8 && com.Len - foot - Now.End.Len > 10) { Enter(Go); return; } if (!v.RotorHold && clock - since > 1) Done("down where it was to go"); }
    }

    // ---- afloat in the air: the height by its envelope, the way by what pushes it
    static void Float(Vessel v, VesselPhysics.Info inf, V3 com, V3 up, V3 flat, V3 way, double far, double alt, double vz, double foot, double dt)
    {
        if (inf.Balloons.Count == 0 || v.Entity(inf.Balloons[0].X, inf.Balloons[0].Y, inf.Balloons[0].Z) is not { } e) { Stopped("its envelope is gone"); return; }
        if (phase < Down) { ground = Math.Max(0, Surface.Highest(up, way, Math.Min(far, 200 + flat.Len * 60), 50)); double high = Math.Max(ground, Now.End.Len - R) + Clear + foot; if (alt > high && phase == Go && far > alt * 6) high = Math.Max(high, e.Num("hold")); e.SetNum("asked", 0); e.SetNum("holds", 1); e.SetNum("hold", high); }
        V3 push = Push(v, false); if (push.Len < 1) { Stopped("nothing pushes it any more"); return; } V3 ahead = M.Nrm(Surface.Level(v.DirToWorld(push), up)); double sp = M.Dot(flat, ahead), slow = Math.Max(.01, .3 * push.Len / v.Mass), turn = M.Dot(v.AngVel, up);
        if (phase == Up) { State = "Going up"; v.Throttle = 0; if (alt - foot - Math.Max(0, LandingSite.Ground(up).h) > 25) Enter(Go); return; }
// (hardly held by the air to the sides, it goes on where it was going however it points: it is flown by the speed it has to gain or lose, its nose, or its stern close by, turned that way)
        double near = Math.Max(30, v.BoundsRadius * 1.6); if (WeatherWork.Mean(com).Len > 2) near = Math.Min(near, Math.Max(20, v.BoundsRadius * .8) + (clock - since) * .04); /* (coming down the wind takes it on: from nearer, if it gets there) */ V3 there = way * (far < 12 ? 0 : Math.Min(60, Math.Min(Math.Sqrt(slow * far), far / 14))), dv = there - flat, aim = there + dv * 2; double err = aim.Len < .5 ? 0 : Side(ahead, aim, up); if (Math.Abs(err) > 1.9 && far < 150) err = Side(-ahead, aim, up);
        double give = Math.Clamp(M.Dot(dv, ahead) * 1.2, -1, 1), c = err * 2.5 - turn * 8; if (Math.Abs(err) > .6) { give = Math.Clamp(give, -.05, .05); if (M.Dot(flat - WeatherWork.Mean(com), ahead) < 1.5 && aim.Len > .7) give = .25; /* (its rudders need the wind of its propellers, or air that comes from ahead. Told to brake a little, it crept astern through the air, its rudders the wrong way round, and drifted for six minutes unable to turn) */ } if (far < near) { give = Math.Clamp(-sp * .8, -1, 1); c = 0; } /* (there: it only stops) */ else if (dv.Len < .15) give = 0; if (phase == Go && far > 30 && Math.Abs(give) < .05 && flat.Len < 1) give = .1; v.Throttle += Math.Clamp(give - v.Throttle, -.4 * dt, .4 * dt); Steer(v, up, Math.Abs(c) < .03 ? 0 : c);
        if (phase == Go) { State = $"Floating there, {Km(far)} to go{low}"; if (far < near && flat.Len < 1.5) Enter(Down); return; }
        double over = com.Len - foot - Now.End.Len; State = $"Coming down, {Math.Max(0, over):0} m up"; if (over < 6) { v.Throttle = 0; Steer(v, up, 0); } if (far > 90 && over > 20) { Enter(Go); return; } e.SetNum("holds", 1); e.SetNum("asked", 0); e.SetNum("hold", Math.Min(Now.End.Len, Surface.At(up).Top) - R + foot - 3); if (v.Vel.Len < .25 && over < 40) still += dt; else still = 0; if (still > 5) { e.SetNum("holds", 0); Done("down where it was to go"); }
    }
    /// <summary>The throttle for a speed along the way it is pushed (astern to brake, where propellers or wheels can).</summary>
    static void Speed(Vessel v, double want, double sp, double dt, double quick = .25) { var inf = VesselPhysics.Get(v); double lo = inf.Props.Count > 0 || inf.Wheels.Any(w => w.D.Power > 0) ? -1 : 0, t = Math.Clamp(v.Throttle + (Math.Clamp((want - sp) * 1.2, -1, 1) - v.Throttle) * Math.Min(1, dt / quick), lo, 1); if (Math.Abs(want) < .1 && Math.Abs(sp) < .1) t = 0; v.Throttle = t; }

    // ---- by water, on wheels: along the way found
    static void Follow(Vessel v, VesselPhysics.Info inf, V3 com, V3 up, V3 flat, double dt)
    {
        bool sail = Now.Way == How.Sail; var way = Now.Route.Way; if (Now.Route.Found == 0) { v.Throttle = 0; v.Brake = 1; State = "Looking for another way"; Now.Route.Work(3); if (Now.Route.Found < 0) Stopped("there is no other way there"); at = 0; stuckLeft = 1e18; stuckAt = clock; return; }
        V3 push = Push(v, !sail); if (push.Len < 1 || (sail && v.Hydro is not { InLiquid: true })) { if (clock - since > 3) Stopped(sail ? "it is out of the water, or nothing pushes it any more" : "none of its driven wheels is left"); return; } V3 ahead = M.Nrm(Surface.Level(v.DirToWorld(push), up)); double sp = M.Dot(flat, ahead), turn = M.Dot(v.AngVel, up);
        double near = sail ? Math.Max(v.BoundsRadius, sp * 3) : Math.Max(2.5, sp * .5); while (at < way.Count - 1 && Surface.To(com, way[at]).far < near) at++; var (dir, d) = Surface.To(com, way[at]); double left = d, after = 0; for (int i = at + 1; i < way.Count; i++) left += Surface.To(way[i - 1], way[i]).far; if (at < way.Count - 1) after = Math.Abs(Side(dir, Surface.To(way[at], way[at + 1]).way, up));
        double err = Side(ahead, dir, up), g = VesselPhysics.GravityAt(com).Len, slow = sail ? Math.Max(.01, .3 * push.Len / v.Mass) : Math.Min(1.5, .5 * Brakes(v, g)), most = sail ? 60 : 9;
        double stop = Math.Max(0, left - (sail ? 4 : 1)), want = Math.Min(most, Math.Sqrt(2 * slow * stop)); if (!sail && after > .3) want = Math.Min(want, Math.Sqrt(2.2 * 2.2 + 2 * slow * d)); if (Math.Abs(err) > .35) want = Math.Min(want, sail ? Math.Max(1.5, most * .1) : 2.5);
        State = $"{(sail ? "Under way" : "Driving there")}, {Km(left)} to go{low}"; if (left < (sail ? Math.Max(8, v.BoundsRadius * .8) : 2) || phase == Stop) { if (phase != Stop) Enter(Stop); Steer(v, up, 0); v.Brake = 1; Speed(v, 0, sp, dt); if (!sail) v.Throttle = 0; if (Math.Abs(sp) < .25 || clock - since > 90) Done("there"); return; }
        if (at < way.Count - 1) { wrongSince = clock; outTill = 0; } if (clock < outTill) { stuckAt = clock; stuckLeft = 1e18; } // (the last leg may begin with a sharp turn: it has time for that; and going round from farther off is not being stuck)
        // stuck: back a little, and round it another way
        if (backTill > clock) { v.Brake = 0; Steer(v, up, -err); Speed(v, sail ? -2 : -2.5, sp, dt); State = "Stuck: backing off"; if (clock + dt >= backTill && tries % 4 != 0 && !sail) { v.Throttle = 0; stuckAt = clock; } else if (clock + dt >= backTill) { bad.Add(M.Nrm(Surface.Go(up, dir, sail ? v.BoundsRadius * 1.5 : 5))); Now.Route = new Route(com, Now.Asked, sail, Now.Route.Cell, sail ? Math.Max(1, v.Hydro.LevelR - LowOf(v).Len) + 1 : 2 * Half(v), bad); at = 0; v.Throttle = 0; } return; }
        if (left < stuckLeft - 1.5) { if (left < freed - 25) tries = 0; stuckLeft = left; stuckAt = clock; } else if (clock - stuckAt > (sail ? 90 : Math.Abs(sp) < .5 ? 5 : 25)) { stuckAt = clock; stuckLeft = 1e18; if (tries % 4 == 0) freed = left; if (++tries > 12) { Stopped($"it is stuck, {Km(left)} from there"); return; } backTill = clock + (sail ? 15 : 7); Note("stuck"); return; }
        if (sail && at == way.Count - 1 && Outward(err, d, sp)) { Speed(v, Math.Min(most, 6), sp, dt); Steer(v, up, 0); return; } double c = err * (sail ? 2 : 1.8) - turn * (sail ? 4 : .4); Steer(v, up, Math.Abs(c) < .02 ? 0 : c); bool over = sp > want + 1; v.Brake = !sail && over ? Math.Min(1, (sp - want) / 3) : 0; Speed(v, over && !sail ? 0 : want, over && !sail ? 0 : sp, dt);
    }

    // ---- on wings
    static V3 nose, top; // (its frame)
    static double wrongSince, outTill, freed;
    /// <summary>What steers with rudders goes round in no smaller a circle however slowly it goes: a place inside of that it would go round for ever. So it goes straight on a while, and comes back from farther off.</summary>
    static bool Outward(double err, double far, double sp)
    {
        if (Math.Abs(err) < .6 || far > 600) wrongSince = clock; if (clock - wrongSince > 45) { outTill = clock + 400; wrongSince = clock; Note($"round from farther off: {far:0} m"); } if (far > 380) outTill = 0; return clock < outTill;
    }
    /// <summary>Holds its nose so far up and its wings so far banked (rad; + to the right), by what the SAS holds.</summary>
    /// <summary>Its nose along the ground it goes over, as for its wheels; else into the air as it comes, the wind aside.</summary>
    static bool straight;
    static void Hold(Vessel v, double p, double bank) { v.Pitch = v.Yaw = v.Roll = 0; V3 right = M.Cross(nose, top); V3 u = UpOf(v), go = Surface.Level(v.Vel - (straight ? new V3() : WeatherWork.Mean(v.ToWorld(v.CoM))), u); v.FinTurn = go.Len > 10 ? Math.Clamp(Side(Surface.Level(v.DirToWorld(nose), u), go, u) * .8, -.2, .2) : 0; v.FinHold = nose * Math.Sin(p) - right * (Math.Sin(bank) * Math.Cos(p)) + top * (Math.Cos(bank) * Math.Cos(p)); }
    static void Wings(Vessel v, VesselPhysics.Info inf, V3 com, V3 up, V3 flat, double alt, double vz, double foot, double dt)
    {
        if (clock <= dt * 1.5) { nose = M.Nrm(Push(v, false)); V3 u = Propulsion.Nose(v) != null && inf.Pod is var (x, y, z) ? Propulsion.Axes(v, x, y, z, v.Get(x, y, z), v.StateAt(x, y, z)).up : Local(v, up); top = M.Nrm(u - nose * M.Dot(u, nose)); }
        V3 blows = WeatherWork.Mean(com); double vs = StallSpeed(v), s = (v.Vel - blows).Len, gs = v.Vel.Len, g = VesselPhysics.GravityAt(com).Len; /* (s: through the air, which carries it; gs: over the ground) */ if (double.IsInfinity(vs)) { Stopped("its wings or its engines no longer carry it"); return; } V3 track = flat.Len > 3 ? M.Nrm(flat) : M.Nrm(Surface.Level(v.DirToWorld(nose), up));
        bool wheel = inf.Wheels.Any(w => w.Touch); straight = wheel; double aoa = 0; foreach (var f in inf.Fins) if (f.D.Deflect == 0 && Math.Abs(M.Dot(f.N, top)) > .7) aoa = Math.Max(aoa, f.Aoa);
        void Fly(double speed, double climb, double bank, double most = .3)
        {   // the climb by the nose, the speed by the engines; never slower than it can carry itself
            if (s < vs * 1.12) climb = Math.Min(climb, -1); double e = Math.Clamp((climb - vz) / Math.Max(s, 20), -.2, .2); pitch = Math.Clamp(pitch + e * .5 * dt, -.15, .28); double p = Math.Clamp(pitch + e * 1.2, -.25, most); if (aoa > Propulsion.Stall * .75) { p -= .08; pitch -= .05 * dt; } Hold(v, p, bank); Speed(v, s < vs * 1.12 ? 999 : speed, s, dt, 1.2);
        }
        double Bank(V3 to) => -Math.Clamp(Side(track, to, up) * 1.1, -.5, .5); double High(V3 t, double far) => Surface.Highest(up, t, Math.Min(far, 5000), 250); double Climb(double h) => Math.Clamp((h - alt) * .12, -7, Math.Max(2, Math.Min(12, s * .14)));
        double half = foot, tan = Math.Tan(3.2 * Math.PI / 180); var st = Now.Strip; bool strip = st is { Found: 1 };
        switch (phase)
        {
            case Up:
                State = wheel ? "Taking off" : "Climbing"; v.Brake = 0; v.Throttle = 1; if (wheel) { V3 ax = M.Nrm(Surface.Level(v.DirToWorld(nose), up)); if (s > vs * 1.25) Hold(v, .14, 0); else { v.Pitch = v.Yaw = v.Roll = 0; } pitch = .1; if (clock - since > 90) Stopped("it does not get fast enough to take off"); }
                else { Fly(999, Math.Min(6, s * .1), 0, .2); double g0 = LandingSite.Ground(up).h; if (alt - foot - Math.Max(0, g0) > 80 && s > vs * 1.3) Enter(Go); }
                return;
            case Go:
                {
                    V3 aim = Now.End; double high = WingClear, fast = vs * 1.7; if (strip)
                    {   // to where the way down to the strip begins: straight out from its end, that end which is nearer and lower
                        double Cost(V3 a, V3 b) { V3 back = -Surface.To(a, b).way; return Surface.To(com, Surface.Go(M.Nrm(a), back, 5000)).far + 40 * Math.Max(0, Surface.Highest(M.Nrm(a), back, 5000, 250) - (a.Len - R) - 60) - 400 * M.Dot(back, WeatherWork.Mean(a)); } /* (into the wind, if it can) */ if (Cost(st.B, st.A) < Cost(st.A, st.B) - 1500) (st.A, st.B) = (st.B, st.A); aim = Surface.Go(M.Nrm(st.A), -Surface.To(st.A, st.B).way, 5000) * st.A.Len;
                    }
                    var (to, far) = Surface.To(com, aim); double gate = strip ? st.A.Len - R + 5000 * tan : 0, h = Math.Max(High(to, far) + high, gate); if (strip && far < 4000) h = Math.Max(gate, High(to, far) + 60); Fly(fast * (strip && far < 3000 ? .85 : 1), Climb(h + foot), Bank(to)); State = $"Flying there, {Km(Surface.To(com, Now.End).far)} to go{low}"; if (far < (strip ? 700 : 900)) Enter(strip ? Final : Circle); return;
                }
            case Circle:
                {
                    var (to, far) = Surface.To(com, Now.End); double ring = Math.Max(400, 1.2 * s * s / (g * Math.Tan(.45))); V3 round = M.Cross(up, to) * -1; double k = Math.Clamp((far - ring) / ring * 1.5, -1.2, 1.2); Fly(vs * 1.6, Climb(High(track, 3000) + WingClear + foot), Bank(M.Nrm(round * Math.Cos(k) + to * Math.Sin(k)))); State = $"Circling over the place: nowhere level to land. Stop the autopilot to fly it yourself{low}"; return;
                }
            case Final:
                {
                    V3 line = Surface.To(st.A, st.B).way; var (toA, fa) = Surface.To(com, st.A); V3 here = Surface.Level(line, up); here = M.Nrm(here); double along = -M.Dot(toA, here) * fa, across = M.Dot(M.Cross(here, toA), up) * -fa, over = com.Len - foot - st.A.Len; // (along: past its near end; across: to the left of its line)
                    double wide = blows.Len; if (over < 5) straight = true; double k = Math.Clamp(-across / (350 - Math.Min(130, wide * 16)), -.9, .9); /* (closer to its line in a wind) */ V3 want = M.Rot(here, up, k); double wh = along < 60 ? (60 - along) * tan : 0; double app = vs * 1.3; State = $"Landing, {Math.Max(0, over):0} m up{low}";
                    if (along > -900 && (Math.Abs(across) > 12 + over * .3 + wide || over > wh + 60) && over > 15 || along > st.Length * .45 && !wheel) { if (++tries > 5) { Now.Strip = null; Enter(Circle); return; } Note($"round again: {across:0.0} m aside, {over:0} m up, {along:0} m along"); Enter(Go); return; }
                    if (wheel && over < 2) { Enter(Stop); return; } double sink = over < 9 ? -(.45 + Math.Max(0, over) * .2) : Math.Clamp((wh - over) * .35 - gs * tan, -7, 2); double b = Bank(want); if (over < 12) b = Math.Clamp(b, -.08, .08); Fly(over < 4 ? vs * 1.05 : app * (along < -2500 ? 1.15 : 1), sink, b); if (over < 2.5) v.Throttle = 0; return;
                }
            case Stop: State = "Rolling out"; v.Throttle = 0; pitch = Math.Max(0, pitch - .1 * dt); if (s > vs * .5) Hold(v, pitch, 0); else { v.Pitch = v.Yaw = v.Roll = 0; } v.Brake = clock - since > .8 ? 1 : 0; if (gs < .3) Done("landed"); else if (clock - since > 120) Stopped("it does not come to a stop"); return;
        }
    }

    // ---- a rocket: up into an orbit over the place, and down out of it
    static void Rocket(Vessel v)
    {
        bool flies = OrbitAutopilot.V == v || LaunchAutopilot.V == v || LandingAutopilot.V == v || AirlessPilot.V == v; State = phase == Up ? "Up into an orbit first" : "Down out of the orbit"; if (flies) { since = clock; return; } if (clock - since < 2) return;
        if (phase == Up)
        {
            if (OrbitAutopilot.OnGround(v)) { Stopped(LaunchAutopilot.State.Length > 0 ? LaunchAutopilot.State : "it did not take off"); return; } var spot = LandingSite.AtPad(Now.End, "THE PLACE"); var say = LandingSite.Look(v, spot, LaunchAutopilot.DvLeft(v, true)); if (!say.Ok) { Stopped("in orbit, but it can't come down there: " + say.Why.ToLowerInvariant()); return; }
            if (!OrbitAutopilot.Start(v, say.Goal, out string why, Now.End)) { Stopped(why); return; } Enter(Down); return;
        }
        double off = Surface.To(v.ToWorld(v.CoM), Now.End).far; if (!OrbitAutopilot.OnGround(v)) { Stopped("the landing stopped"); return; } V = null; State = ""; Note($"down {off:0} m from there");
    }

    // ---------- saved with the world
    public static JsonObject Save() => V == null ? null : new JsonObject { ["vessel"] = V.Id, ["to"] = new JsonArray(Now.Asked.X, Now.Asked.Y, Now.Asked.Z), ["ship"] = Now.Ship?.Id, ["down"] = Now.Way == How.Rocket && phase != Up };
    /// <summary>Looked for again from where the vessel is.</summary>
    public static void Load(JsonObject j)
    {
        V = null; State = ""; Failed = false; if (j == null || Vessels.ById((int)j["vessel"]) is not { } v || j["to"] is not JsonArray a) return; V3 to = new((double)a[0], (double)a[1], (double)a[2]); Vessel ship = j["ship"] is JsonNode sh ? Vessels.ById((int)sh) : null;
        if (OrbitAutopilot.V == v || LaunchAutopilot.V == v || LandingAutopilot.V == v || AirlessPilot.V == v) { V = v; Now = new Plan { V = v, Asked = to, End = to, Way = How.Rocket, Ok = true, Working = false }; phase = (bool?)j["down"] == true ? Down : Up; clock = since = 0; return; } Start(Look(v, to, ship), out _);
    }
}
