namespace CubePlanet;

/// <summary>
/// The way back into an orbit (VESSELS.md section 81), for a ship no autopilot can plan from: one that leaves the body it is at, whose orbit goes out of its pull, or whose path comes down through the air.
/// One burn that makes its orbit round somewhere on its way ahead, over the air: where that costs least, not long from now rather than in days, early enough to turn and burn. Flown as a planned burn
/// (<see cref="BurnPlan"/>) by the orbit autopilot.
/// </summary>
public static class OrbitRescue
{
    public enum Trouble { None, Leaving, Falling }
    /// <summary>What it costs (m/s), what the ship has, in how many seconds it burns, how high the round orbit is (m); or why there is none.</summary>
    public sealed class Verdict { public Trouble What; public bool Ok; public string Why = ""; public double Dv, Have, In, High; }
    static double Mu => VesselPhysics.RailMu > 0 ? VesselPhysics.RailMu : PlanetBody.Mu;
    /// <summary>A second of waiting counts like so much speed (m/s): an hour like 180.</summary>
    const double Wait = .05;
    public static Trouble Of(Vessel v)
    {
        if (!BurnPlan.Can(v)) return Trouble.None; var (r, w) = BurnPlan.Now(v); var s = Kepler.Shape(r, w, Mu); return s.e >= 1 || s.apo > Travel.Reach(World.Planet) * .9 ? Trouble.Leaving : s.peri < World.R + LaunchAutopilot.AirTop ? Trouble.Falling : Trouble.None;
    }
    public static Verdict Look(Vessel v, double have)
    {
        var res = new Verdict { What = Of(v), Have = have }; Verdict No(string why) { res.Why = why; return res; } if (res.What == Trouble.None) return No("it is in an orbit"); if (VesselPhysics.Get(v).Main.Count == 0) return No("this vessel has no engines"); if (Bearings.Of(v) != null) return No("undock first");
        var (r, w) = BurnPlan.Now(v); double low = World.R + OrbitPlan.Floor, far = Travel.Reach(World.Planet) * .8, lead = OrbitAutopilot.Lead(v) + 20, t = 0, best = double.MaxValue; var shape = Kepler.Shape(r, w, Mu); (double dv, double t, double high) take = default, cheap = (double.MaxValue, 0, 0); bool weak = false;
        for (int i = 0; i < 600; i++)
        {
            var (p, u) = Kepler.Propagate(r, w, Mu, t); double pl = p.Len; bool down = M.Dot(p, u) < 0; if (pl > far && !down || pl < low && down || shape.e < 1 && t > shape.period) break; t += Math.Max(1, pl / Math.Max(1, u.Len) * .03); if (pl < low || pl > far) continue; double at = t - Math.Max(1, pl / Math.Max(1, u.Len) * .03), dv = (OrbitPlan.Level(p, u, pl) - u).Len, burn = OrbitAutopilot.BurnTime(v, dv);
            if (!double.IsFinite(burn) || at < lead + burn / 2) continue; if (burn > .3 * 2 * Math.PI * Math.Sqrt(pl * pl * pl / Mu)) { weak = true; continue; } if (dv < cheap.dv) cheap = (dv, at, pl - World.R); if (dv <= have * .98 && dv + at * Wait < best) { best = dv + at * Wait; take = (dv, at, pl - World.R); }
        }
        if (take.dv <= 0) return cheap.dv == double.MaxValue ? No(weak ? "its engines are too weak to do it in time" : res.What == Trouble.Falling ? "it comes down before it could turn and burn" : "it is too far out already") : No($"it takes {cheap.dv:0} m/s, and it has {have:0}"); res.Ok = true; (res.Dv, res.In, res.High) = take; return res;
    }
    /// <summary>The burn planned (others of the player's go) and the autopilot told to fly it.</summary>
    public static bool Start(Vessel v, double have, out string why)
    {
        if (EngineGroups.Auto(v)) { why = "an autopilot is flying: stop it first"; return false; } var q = Look(v, have); if (!q.Ok) { why = q.Why; return false; } BurnPlan.Clear(v); var b = BurnPlan.Add(v, q.In); var l = BurnPlan.Legs(v)[0]; BurnPlan.Set(b, l, OrbitPlan.Level(l.R, l.Before, l.R.Len)); BurnPlan.Changed(v, b);
        if (OrbitAutopilot.StartOwn(v, out why)) { why = $"Back into an orbit: burns in {FlightData.Time(Math.Max(0, BurnPlan.Start(v, b))).ToLowerInvariant()}"; return true; } BurnPlan.Clear(v); return false;
    }
}
