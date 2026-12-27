namespace CubePlanet;

/// <summary>
/// Brings a crew down from an orbit in a pod that has only parachutes (VESSELS.md section 71): looks over the next orbits for the first way down that ends on dry, level ground, burns against the orbit there, lets go everything
/// but the pod and has its parachutes open by height. The pod is not steered on the way: it comes down within a few kilometres of the place.
/// </summary>
public static class CapsuleReturn
{
    public const int Leaving = 0, Wait = 1, Burning = 2, Falling = 3, Done = 4, Failed = 5;
    static readonly string[] names = { "LEAVING", "WAITING FOR THE BURN", "BRAKING OUT OF ORBIT", "FALLING", "DOWN", "FAILED" };
    public static Vessel V; public static int Phase = Done; public static double Clock; public static string State = ""; public static readonly List<string> Log = new();
    /// <summary>Where it should come down (the ground's top there), the burn's change of speed.</summary>
    public static V3 Place; public static double Dv;
    /// <summary>How far from there it came down (m), and how fast (m/s).</summary>
    public static double Off, Touch; static double burnAt, least, began; static Separation leave;

    public sealed class Verdict { public bool Ok; public string Why; public double Dv, Speed, In; public V3 Place; public string Ground; }
    /// <summary>The part of a ship with the pilot, once all its decouplers have let go: its blocks' mass, its parachutes.</summary>
    static (double mass, List<Parachutes.Cell> chutes, HashSet<long> cells) PodPart(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var at = Pilot.Seated && Pilot.V == v ? (Pilot.PX, Pilot.PY, Pilot.PZ) : inf.Pod; if (at is not { } p) return (0, new(), new()); var cells = VesselSplit.PartOf(v, p); double m = Pilot.Seated && Pilot.V == v ? v.RiderMass : 0;
        foreach (long k in cells) { var (x, y, z) = Vessel.Unkey(k); m += Vessel.CellMass(v.Get(x, y, z), v.Entity(x, y, z), v.StateAt(x, y, z)); } return (m, inf.Chutes.Where(c => cells.Contains(Vessel.CellKey(c.X, c.Y, c.Z)) && Parachutes.State(v, c) == Parachutes.Packed).ToList(), cells);
    }
    /// <summary>The lowest point it brakes to: a third of the air's height: steep enough to come down within half an orbit, flat enough to lose its speed high up.</summary>
    static double Peri => World.R + LaunchAutopilot.AirTop * .3;
    static V3 Braked(V3 r, V3 vel) { double a = (r.Len + Peri) / 2; V3 u = M.Nrm(r), along = M.Nrm(vel - u * M.Dot(vel, u)); return along * Math.Sqrt(PlanetBody.Mu * (2 / r.Len - 1 / a)); }

    public static Verdict Look(Vessel v) => Turning.Stars(() => LookNow(v));
    static Verdict LookNow(Vessel v)
    {
        var q = new Verdict(); Verdict No(string why) { q.Why = why; return q; } if (World.Void || Atmosphere.Airless) return No("THERE IS NO AIR FOR PARACHUTES HERE"); if (OrbitAutopilot.OnGround(v)) return No("IT STANDS ON THE GROUND");
        var (mass, chutes, cells) = PodPart(v); if (mass <= 0) return No("NO VESSEL CONTROL OR COMMAND POD"); if (VesselPhysics.Get(v).Ports.Any(q0 => VesselDocking.Docked(v, q0.x, q0.y, q0.z, q0.n))) return No("UNDOCK FIRST (KEY U)"); if (chutes.Count == 0) return No("NO PACKED PARACHUTE ON THE POD'S OWN PART");
        V3 r = v.ToWorld(v.CoM), vel = v.Vel; q.Speed = Parachutes.LandingSpeed(mass, chutes.Sum(c => c.D.CdA), r); if (q.Speed > 14) return No($"ITS PARACHUTES ARE TOO SMALL HERE: IT WOULD COME DOWN AT {q.Speed:0} M/S");
        var el = OrbitPlan.Of(r, vel); if (el.Ecc >= 1) return No("IT IS LEAVING THE PLANET: NOT IN AN ORBIT"); if (el.PeriAlt < LaunchAutopilot.AirTop) return No("IT IS FALLING ALREADY: LET THE STAGES GO AND OPEN THE PARACHUTES (SPACE, O)");
        double have = LaunchAutopilot.DvLeft(v, true), per = Kepler.Shape(r, vel, PlanetBody.Mu).period, first = OrbitAutopilot.Lead(v) * 1.6 + 40, cda = Floor(v, cells); string over = null; double kick = VesselSplit.Round(v, cells).Sum(d => d.Impulse) / mass; // (the decouplers push the pod on, backwards)
        for (int i = 0; i < 160; i++)
        {
            double t = first + per * i / 40; var (p, w) = Kepler.Propagate(r, vel, PlanetBody.Mu, t); V3 to = Braked(p, w); double dv = (to - w).Len; if (dv > 0) to += (to - w) * (kick / dv); if (i == 0) q.Dv = dv; if (dv > have) { over ??= $"ABOUT {dv - have:0} M/S SHORT"; continue; }
            if (Fall(p, to, mass, cda, chutes, out double fall) is not { } g) continue; V3 d = M.Nrm(Turning.ToGround(Turning.Later(g, -(t + fall)))); if (!Dry(d)) continue;
            var (h, _, bio) = LandingSite.Ground(d); q.Ok = true; q.Dv = dv; q.In = t; q.Place = d * (World.R + h); q.Ground = TerrainGen.BNM[bio]; q.Why = null; return q;
        }
        return No(over ?? "THE NEXT FOUR ORBITS PASS OVER NO DRY LAND TO COME DOWN ON");
    }
    /// <summary>Where a pod falling now comes down, when that is dry land (the way there from the planet's middle; null: water, too steep, or it leaves the air again), and how high its parachutes should open.</summary>
    internal static V3? Lands(Vessel v, out double main, out double first)
    {
        double a = 0, b = 0; V3? at = Turning.Stars<V3?>(() => { var (mass, chutes, cells) = PodPart(v); double cda = Floor(v, cells); (a, b) = Heights(mass, cda, chutes, v.ToWorld(v.CoM)); if (Fall(v.ToWorld(v.CoM), v.Vel, mass, cda, chutes, out double t) is not { } g) return null; V3 d = M.Nrm(Turning.ToGround(Turning.Later(g, -t))); return Dry(d) ? d : null; }); main = a; first = b; return at;
    }
    /// <summary>Dry, fairly level land, and nothing else for a kilometre and a half round it.</summary>
    static bool Dry(V3 d)
    {
        V3 e = M.Nrm(M.Cross(Math.Abs(d.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), d)), n = M.Cross(d, e); double lo = 1e9, hi = -1e9;
        for (int k = 0; k < 13; k++) { double a = k * Math.PI / 3, w = k == 0 ? 0 : k < 7 ? 1500 : 500; var (h, wet, _) = LandingSite.Ground(M.Nrm(d + (e * Math.Cos(a) + n * Math.Sin(a)) * (w / World.R))); if (wet) return false; lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
        return hi - lo < 120;
    }
    /// <summary>The pod's fall from there: where it reaches the ground (in the stars' view, then), and after how long; null: it leaves the air again.</summary>
    static V3? Fall(V3 r, V3 v, double m, double cda, List<Parachutes.Cell> chutes, out double t)
    {
        t = 0; double h, top = World.R + LaunchAutopilot.AirTop; var s0 = Kepler.Shape(r, v, PlanetBody.Mu); if (s0.peri > top) return null;
        if (r.Len > top) { double lo = 0, hi = s0.period; if (!(s0.e < 1)) return null; for (int i = 0; i < 200; i++) { double q = s0.period * i / 200; if (Kepler.Propagate(r, v, PlanetBody.Mu, q).Item1.Len <= top) { hi = q; break; } lo = q; } for (int i = 0; i < 40; i++) { double q = (lo + hi) / 2; if (Kepler.Propagate(r, v, PlanetBody.Mu, q).Item1.Len > top) lo = q; else hi = q; } (r, v) = Kepler.Propagate(r, v, PlanetBody.Mu, hi); t = hi; }
        var (hMain, hFirst) = Heights(m, cda, chutes, r); double strong = chutes.Max(c => c.D.Bears), first = chutes.Where(c => c.D.Bears >= strong * .999).Sum(c => c.D.CdA), all = chutes.Sum(c => c.D.CdA), low = double.MaxValue;
        while (t < 6000)
        {
            double l = r.Len, alt = l - World.R; low = Math.Min(low, alt); if (alt <= 0) return r; if (alt > low + 2000) return null; double rho = VesselPhysics.DensityAt(r); h = alt > hFirst + 3000 ? .25 : .1;
            V3 blows = Weather.Any ? Turning.FromGround(WeatherWork.Mean(Turning.ToGround(r), t)) : default, air = v - Turning.GroundVel(r) - blows; double area = cda + (alt < hMain ? all : alt < hFirst ? first : 0), s = air.Len, k = .5 * rho * area * s / m; V3 g = r * (-PlanetBody.Mu / (l * l * l)); v += g * h; V3 wind = Turning.GroundVel(r) + blows; V3 was = v - g * h; v = wind + (v - wind) * (1 / (1 + k * h)); r += (v + was) * (h / 2); t += h;
        }
        return null;
    }
    /// <summary>How high over the ground its big parachutes open, and before them the one that bears the most speed: so that each has the time to fill twice over.</summary>
    static (double main, double first) Heights(double m, double cda, List<Parachutes.Cell> chutes, V3 at)
    {
        double strong = chutes.Max(c => c.D.Bears); var a = chutes.Where(c => c.D.Bears >= strong * .999).ToList(); bool two = a.Count < chutes.Count; double free = Parachutes.LandingSpeed(m, cda, at), slow = two ? Parachutes.LandingSpeed(m, cda + a.Sum(c => c.D.CdA), at) : free;
        double main = 300 + 2 * slow * chutes.Max(c => c.D.Fill); return (main, two ? main + 300 + 8 * free * a.Max(c => c.D.Fill) : main);
    }

    public static bool Start(Vessel v, out string why) { string w = null; bool ok = Turning.Stars(() => StartNow(v, out w)); why = w; return ok; }
    static bool StartNow(Vessel v, out string why)
    {
        DockAutopilot.Yield(v); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort(); if (MoonPilot.V == v) MoonPilot.Abort(); if (LandingAutopilot.V == v) LandingAutopilot.Abort(); if (VesselDocking.Assist == v) VesselDocking.StopAssist(); if (V != null) Abort();
        var q = LookNow(v); if (!q.Ok) { why = q.Why; return false; } V = v; Clock = 0; Log.Clear(); v.Sas = true; v.HoldSpin = false; v.Asleep = false; if (OrbitAutopilot.BurnTime(v, 1) == double.PositiveInfinity || v.Engines.Count == 0) VesselSplit.Light(v); v.Throttle = 0;
        leave = Separation.For(v); if (leave != null) Go(Leaving); else Plan(); why = V == null ? State : "Home under parachutes: the autopilot has it (time warp: . and ,)"; return V != null;
    }
    static void Plan()
    {
        var q = LookNow(V); if (!q.Ok) { Fail(q.Why); return; } Place = q.Place; Dv = q.Dv; burnAt = Clock + q.In; Note($"down on {q.Ground} at {Math.Asin(M.Nrm(Place).Y) * 180 / Math.PI:0.0} N, {OrbitPlan.Lon(Place) * 180 / Math.PI:0.0} E, {Dv:0} m/s in {q.In:0} s; {q.Speed:0.0} m/s at the ground"); Go(Wait);
    }
    public static void Abort() { if (V != null) Quiet(V); V = null; Phase = Done; State = ""; }
    static void Go(int p) { Phase = p; began = Clock; least = double.MaxValue; Note(names[p].ToLowerInvariant()); }
    static void Note(string s) => Log.Add($"{Clock,7:0.0} s  {s}");
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    static void Fail(string why) { Note("FAILED: " + why); if (V != null) Quiet(V); V = null; Phase = Failed; State = "FAILED: " + why; }
    public static double MaxDt => V == null ? double.PositiveInfinity : Phase == Wait ? Math.Clamp((burnAt - Clock - OrbitAutopilot.BurnTime(V, Dv) / 2 - OrbitAutopilot.Lead(V) * 1.6 - 40) / 2, .1, 60) : Phase == Falling && V.ToWorld(V.CoM).Len - World.R > LaunchAutopilot.AirTop + 2000 ? 1 : .1;
    public static void Step(double dt) { if (V != null) Turning.Stars(() => StepNow(dt)); }
    static void StepNow(double dt)
    {
        var v = V; if (!Vessels.All.Contains(v) || v.Count == 0) { V = null; Phase = Failed; State = "FAILED: THE SHIP IS GONE"; return; } Clock += dt; V3 r = v.ToWorld(v.CoM), vel = v.Vel;
        switch (Phase)
        {
            case Leaving: if (leave == null || leave.Step(dt, Note)) { leave = null; Quiet(v); Plan(); } else State = "HOME: " + leave.State; return;
            case Wait:
                {
                    double left = burnAt - Clock - OrbitAutopilot.BurnTime(v, Dv) / 2; State = $"HOME: BRAKES IN {FlightData.Time(Math.Max(0, left))}, {Dv:0} M/S"; if (left > OrbitAutopilot.Lead(v) * 1.6 + 40) return; LaunchAutopilot.Aim(v, Braked(r, vel) - vel); if (left <= 0) { fine = false; Go(Burning); } return;
                }
            case Burning:
                {
                    // most of it as planned, the last of it till the pod would fall onto the place: a second later along the orbit is a kilometre and a half further on
                    V3 dv = Braked(r, vel) - vel; if (dv.Len < Fine || fine) { fine = true; V3 back = -M.Nrm(vel); dv = back * Short(v, r, vel, back); } if (M.Dot(dv, vel) < 0) { State = $"HOME: BRAKING OUT OF ORBIT, {dv.Len:0.0} M/S TO GO"; if (LaunchAutopilot.Burn(v, dv, .06) && Clock - began < 600) { if (fine) LaunchAutopilot.Aim(v, -vel); /* (its small thrusters turn it as they push) */ return; } }
                    // (the decouplers push the pod the way it points: straight back, and not turning any more)
                    v.Trans = new V3(); v.Throttle = 0; if (LaunchAutopilot.Aim(v, -vel) > .03 && Clock - began < 700) { State = "HOME: TURNING STRAIGHT BACK"; return; }
                    Quiet(v); if (OrbitPlan.Of(r, v.Vel).PeriAlt > LaunchAutopilot.AirTop * .6) { Fail("THE BURN DID NOT BRING IT DOWN"); return; } var (mass, chutes, cells) = PodPart(v); var (main, first) = Heights(mass, Floor(v, cells), chutes, r); double strong = chutes.Max(c => c.D.Bears);
                    foreach (var c in chutes) if (Parachutes.Ent(v, c) is { } e) { e.SetNum("auto", 1); e.SetNum("auto_h", c.D.Bears >= strong * .999 ? first : main); }
                    int n = VesselPhysics.Get(v).Decouplers.Count == 0 ? 0 : VesselSplit.LetAllGo(v, cells, out V) - 1; Note($"{n} part(s) let go: the pod alone, {mass / 1000:0.0} t; parachutes at {first:0} and {main:0} m"); Touch = 0; Go(Falling); return;
                }
            case Falling:
                {
                    double alt = Parachutes.Alt(Turning.ToGround(r)), s = Turning.OverGround(v).Len;
                    State = $"HOME: FALLING, {(alt > 20000 ? $"{alt / 1000:0} KM" : $"{alt:0} M")} UP, {s:0} M/S"; if (alt > 30 || VesselPhysics.Last.Contacts == 0) fell = s; else if (Touch == 0) Touch = fell; if (!(v.Asleep || alt < 12 && s < .5)) { still = 0; return; } if ((still += dt) < 2) return;
                    Off = Math.Acos(Math.Clamp(M.Dot(M.Nrm(Turning.ToGround(r)), M.Nrm(Place)), -1, 1)) * World.R; Note($"down, {Off / 1000:0.0} km from the place"); V = null; Go(Done); State = "DOWN"; return;
                }
        }
    }
    static double still, fell; static bool fine; const double Fine = 12;
    /// <summary>How much more it has to brake (m/s, along dir) for the pod to come down at the place; less than nothing: too much already.</summary>
    static double Short(Vessel v, V3 r, V3 vel, V3 dir)
    {
        var (mass, chutes, cells) = PodPart(v); double cda = Floor(v, cells), kick = VesselSplit.Round(v, cells).Sum(d => d.Impulse) / mass; V3 n = M.Nrm(M.Cross(r, vel)); const double Step = 1;
        double? Past(double more) { if (Fall(r, vel + dir * (more + kick), mass, cda, chutes, out double t) is not { } g) return null; return LaunchAutopilot.Ahead(Turning.Later(Turning.FromGround(Place), t), g, n) * World.R; } // (how far past the place, along the orbit)
        if (Past(0) is not { } a || Past(Step) is not { } b) return Step * 3; return a - b < 100 ? Step : Math.Clamp(a / (a - b) * Step, -Fine, Fine);
    }
    /// <summary>The pod's drag area as it falls: its own blocks alone, underside first (its dished shield keeps it so).</summary>
    static double Floor(Vessel v, HashSet<long> cells)
    {
        if (floorOf.v == v && floorOf.ver == v.Ver && floorOf.n == cells.Count) return floorOf.cda;
        var pod = new Vessel { Ring = v.Ring }; foreach (long k in cells) { var (x, y, z) = Vessel.Unkey(k); pod.Set(x, y, z, v.Get(x, y, z), v.StateAt(x, y, z)); }
        double a = VesselPhysics.DragArea(pod, 3); floorOf = (v, v.Ver, cells.Count, a); return a;
    }
    static (Vessel v, int ver, int n, double cda) floorOf;
    public static string HudLine() => V == null ? Phase == Failed && Log.Count > 0 ? "\nAUTOPILOT " + State : null : "\n" + State;
}
