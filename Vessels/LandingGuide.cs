namespace CubePlanet;

/// <summary>
/// For whoever brings a ship down by hand: where it comes down as it falls now, and when to brake (VESSELS.md section 95). Four times a second its fall is followed from where it is, turned to its way as it is now, through the air and
/// the wind to come, with the parachutes that are open; then the last moment is looked for at which its engines, all of them flat out against its way, still stop it over the ground. While it brakes: the throttle that stops it just there.
/// What the engines can't do (too weak here, too late, too little propellant) is said before it is too late to do something else. It never touches the controls.
/// </summary>
public static class LandingGuide
{
    /// <summary>Where, in how many seconds, how fast if nothing is done; whether it has engines to stop with; the brake: in so many seconds (below 0: too late), for how long, what it takes of what there is (m/s); the throttle that stops it at
    /// the ground, once it brakes; why it can't.</summary>
    public sealed record Look(V3 Spot, double In, double Speed, bool Engines, double BrakeIn, double BrakeFor, double Need, double Have, double Throttle, string No)
    {
        /// <summary>How far its engines point from straight against its way (degrees): the brake counts on 0.</summary>
        public double Off;
        /// <summary>What speaks against the place (water, a steep slope), from near enough to say (null: nothing).</summary>
        public string Place;
        /// <summary>It is down, or as good as: so low and so slow that the engines may go out.</summary>
        public bool Down;
    }
    public static Look Now { get; private set; }
    static Vessel of, came; /* (came down, faster than a step: what stands at its launch has not) */ static object body; static double wait, ground = double.NaN; static bool stopped;
    /// <summary>It brakes at so much of its thrust at most: the rest is for turning and for being late.</summary>
    public const double Share = .9; const double Slow = 2;

    /// <summary>Each frame.</summary>
    public static void Step(double dt)
    {
        var v = Pilot.Seated ? Pilot.V : null; if (v == null || v.Asleep || Pilot.Helm || World.Void || World.Rock || v.Hydro is { InLiquid: true } || VesselPhysics.Get(v).Rotors.Count > 0 || VesselPhysics.Get(v).Balloons.Count > 0) { Now = null; of = null; stopped = false; return; }
        if (of != v) { of = v; ground = double.NaN; wait = 0; stopped = false; } wait -= dt; if (wait > 0) return; wait = .25; Now = Work(v);
        // (time goes back to 1x by itself for the brake, as for a planned burn)
        if (Now is { Engines: true, No: null } n && !EngineGroups.Auto(v) && n.BrakeIn < 12) { if (!stopped && TimeWarp.Level > 0) { TimeWarp.Stop(); UI.Note("Time is back to 1x: it is nearly time to brake", 4); } stopped = true; } else if (Now == null || Now.BrakeIn > 20) stopped = false;
    }

    /// <summary>What the ship is, for the fall: mass, drag area as it is turned to its way, its open parachutes; its engines' push without air and at the ground, what they burn.</summary>
    readonly record struct Ship(double M, double Cda, List<(VesselPart.ParachuteDef d, double g, bool open)> Chutes, double Vac, double Sea, double Flow, double Bar0);
    static V3 Fall(in Ship s, double m, V3 r, V3 v, V3 wind)
    {
        V3 a = VesselPhysics.FallAt(r, v), w = v - wind; double rho = VesselPhysics.DensityAt(r), q = w.Len; if (rho <= 0 || q < 1e-3) return a;
        double pull = .5 * rho * q * q * s.Cda; if (s.Chutes.Count > 0) pull += Parachutes.PullOf(s.Chutes, m, rho, q); return a - w * (Math.Min(pull / m, 60) / q);
    }
    static double Push(in Ship s, V3 r) => s.Vac + (s.Sea - s.Vac) * Math.Clamp((VesselPhysics.BarOverride ?? Atmosphere.Outside(r.Len).Bar) / Math.Max(s.Bar0, 1e-9), 0, 1.5);

    /// <summary>How high its lowest corner is over the ground (m).</summary>
    static double Low(Vessel v, V3 com) { double low = double.MaxValue; for (int i = 0; i < 8; i++) low = Math.Min(low, v.ToWorld((i & 1) == 0 ? v.SMinX : v.SMaxX + 1, (i & 2) == 0 ? v.SMinY : v.SMaxY + 1, (i & 4) == 0 ? v.SMinZ : v.SMaxZ + 1).Len); double under = UI.GroundUnder(com); return low - (low - under < 60 ? Math.Max(under, LandingSite.Loaded(M.Nrm(com) * under).Len) : under); } // (on a slope the ground up it is met first)

    /// <summary>The whole of it for a ship as it is now (null: it does not fall to the ground, or climbs).</summary>
    public static Look Work(Vessel v)
    {
        var inf = VesselPhysics.Get(v); V3 com = v.ToWorld(v.CoM), up = M.Nrm(com), vel = v.Vel; double climbs = M.Dot(vel, up); if (climbs < -3) came = v; else if (climbs > 8) came = null; bool landing = came == v && v.Throttle > .02 && vel.Len < 8 && (v.ContactAcc.Len > .3 || Low(v, com) < 3.5); if (landing && (vel.Len < 4 || climbs > 0)) return new(com, 0, vel.Len, true, 0, 0, 0, 0, 0, null) { Down = true }; if (climbs > -.5) return null; double top = World.R + LaunchAutopilot.AirTop; V3 flow = vel - (com.Len < top ? WeatherWork.Mean(com) : default), h = M.Nrm(flow);
        double cda = 0; V3[] dirs = VesselPhysics.Dirs; for (int k = 0; k < 6; k++) cda += Math.Max(0, M.Dot(v.DirToWorld(dirs[k]), h)) * inf.CdA[k];
        var es = FlightData.Burning(v).Where(e => !e.D.AirBreathing && !(e.D.Power > 0)).ToList(); double bar0 = Math.Max(1e-6, VesselPhysics.SurfaceBar); double Sum(double bar) => es.Sum(e => Math.Max(0, e.D.Thrust(bar)) * EngineGroups.LimitNow(v, e.Key)); var s = new Ship(v.Mass, Math.Max(cda, .5), Parachutes.Left(v).Where(c => c.open).ToList(), Sum(0), Sum(bar0), es.Sum(e => e.D.MassFlow * EngineGroups.LimitNow(v, e.Key)), bar0);
        double wings = inf.Fins.Where(f => f.D.Deflect <= 0).Sum(f => f.D.Area) * .5 * VesselPhysics.DensityAt(com) * flow.Len2, heavy = s.M * VesselPhysics.GravityAt(com).Len; if (Pilot.V == v && wings > heavy * .5 && M.Dot(v.DirToWorld(Pilot.PodFrame().y), h) > .8) return null; // (it flies on its wings: it comes down where its pilot wants)
        // its lowest point under its middle once it stands on its tail
        V3 nose = es.Count > 0 ? M.Nrm(es.Aggregate(new V3(), (a, e) => a + e.Dir * e.D.ThrustVac)) : Pilot.V == v ? Pilot.PodFrame().y : new V3(0, 1, 0); double foot = 0; for (int i = 0; i < 8; i++) foot = Math.Max(foot, -M.Dot(new V3((i & 1) == 0 ? v.SMinX : v.SMaxX + 1, (i & 2) == 0 ? v.SMinY : v.SMaxY + 1, (i & 4) == 0 ? v.SMinZ : v.SMaxZ + 1) - v.CoM, nose));

        double off = es.Count == 0 ? 0 : Math.Acos(Math.Clamp(-M.Dot(v.DirToWorld(nose), M.Nrm(vel)), -1, 1)) * 57.29578;

        // ---- the fall, step by step (kept: the brake is looked for along it)
        if (double.IsNaN(ground) || body != (object)World.Planet) ground = World.R + Math.Max(0, LandingSite.Far(up, 200).h); body = World.Planet; var way = new List<(double t, V3 r, V3 v)>(); V3 r = com, w = vel; double t = 0, floor = ground + foot; bool hit = false;
        for (int i = 0; i < 6000 && t < 3600; i++)
        {
            way.Add((t, r, w)); double rl = r.Len, over = rl - floor; if (over <= 0) { hit = true; break; } double dt = rl > top + 5000 ? Math.Clamp((rl - top) / Math.Max(1, -M.Dot(w, r) / rl) * .2, 1, 10) : Math.Clamp(over / Math.Max(1, w.Len) * .06, .04, 1);
            V3 blows = rl < top ? WeatherWork.Mean(r, t) : default, a = Fall(s, s.M, r, w, blows), rm = r + w * (dt / 2), vm = w + a * (dt / 2), b = Fall(s, s.M, rm, vm, blows); V3 rn = r + vm * dt, vn = w + b * dt;
            if (rn.Len < floor) { double f = over / Math.Max(1e-9, rl - rn.Len); r += (rn - r) * f; w += (vn - w) * f; t += dt * f; way.Add((t, r, w)); hit = true; break; } r = rn; w = vn; t += dt;
        }
        if (!hit) { ground = double.NaN; return null; }
        V3 dir = M.Nrm(r); double was = ground, near = com.Len - ground; ground = World.R + Math.Max(0, LandingSite.Far(dir, Math.Clamp(near / 40, 1, 200)).h); V3 spot = dir * ground; if (near < 600) { V3 real = LandingSite.Loaded(spot); if (Math.Abs(real.Len - ground) < 60) { ground = real.Len; spot = real; } }

        // ---- the brake: from a place on that way, flat out against it; how high over the ground it has stopped (below 0: not in time), how long it took, what it burnt
        double grav = VesselPhysics.SurfaceG(spot), have = LaunchAutopilot.DvLeft(v); if (es.Count == 0 || s.Vac <= 0) return new(spot, t, w.Len, false, 0, 0, 0, 0, 0, null) { Place = near < 5000 ? LandingSite.Against(spot) : null };
        (double over, double secs, double kg) Stop(int from, double part, double share)
        {
            var (t0, r0, v0) = way[from]; if (part > 0 && from + 1 < way.Count) { var n = way[from + 1]; r0 += (n.r - r0) * part; v0 += (n.v - v0) * part; t0 += (n.t - t0) * part; } double m = s.M, tt = 0; for (int i = 0; i < 1500; i++)
            {
                double sp = v0.Len, sink = -M.Dot(v0, r0) / r0.Len; if (sp < Slow || sink < Slow * .5) break; double a = Push(s, r0) * share / m, dt = Math.Clamp(sp / Math.Max(a, 1) * .04, .03, .6); V3 acc = Fall(s, m, r0, v0, default) - v0 * (a / sp), vm = v0 + acc * (dt / 2); r0 += vm * dt; v0 += (Fall(s, m, r0, vm, default) - vm * (a / vm.Len)) * dt; m = Math.Max(s.M * .1, m - s.Flow * share * dt); tt += dt; if (r0.Len < floor - 2000 || tt > 900) return (-1e6, tt, s.M - m);
            }
            return (r0.Len - floor, tt, s.M - m);
        }
        double weight = Push(s, spot) / s.M; if (weight < grav * 1.02) return new(spot, t, w.Len, true, 0, 0, 0, have, 0, $"ITS ENGINES ARE TOO WEAK TO STOP IT HERE ({weight / grav * 100:0} % OF ITS WEIGHT)") { Off = off };
        const double Spare = 3; var first = Stop(0, 0, Share); double need = 0, secs = 0, brakeIn; if (first.over < Spare) { brakeIn = -1; (_, secs, _) = first; need = Dv(first.kg); }
        else
        {
            int lo = 0, hi = way.Count - 1; while (hi - lo > 1) { int mid = (lo + hi) / 2; if (Stop(mid, 0, Share).over >= Spare) lo = mid; else hi = mid; } double a = 0, b = 1; for (int i = 0; i < 5; i++) { double c = (a + b) / 2; if (Stop(lo, c, Share).over >= Spare) a = c; else b = c; } var last = Stop(lo, a, Share); brakeIn = way[lo].t + (lo + 1 < way.Count ? (way[lo + 1].t - way[lo].t) * a : 0); secs = last.secs; need = Dv(last.kg);
        }
        double Dv(double kg) => s.Vac / Math.Max(1e-9, s.Flow) * Math.Log(s.M / Math.Max(1, s.M - kg));
        // braking already: the throttle that stops it just over the ground
        double thr = 0; if (v.Throttle > .02 && es.Any(e => e.Fire > 0)) { double a = 0, b = 1; if (Stop(0, 0, 1).over < 0) thr = 1; else { for (int i = 0; i < 8; i++) { double c = (a + b) / 2; if (Stop(0, 0, c).over >= Spare) b = c; else a = c; } thr = b; } }
        string no = need > have ? $"NOT ENOUGH PROPELLANT TO STOP: {need:0} M/S NEEDED, {have:0} LEFT" : brakeIn < 0 && Stop(0, 0, 1).over < 0 ? "TOO LATE TO STOP" : null; return new(spot, t, w.Len, true, brakeIn, secs, need, have, thr, no) { Off = off, Place = near < 5000 ? LandingSite.Against(spot) : null };
    }
}
