namespace CubePlanet;

/// <summary>
/// Places to land (VESSELS.md section 37): the ground at a latitude and longitude read from the terrain itself (no chunk loaded), the nearest dry,
/// flat spot without trees or buildings of the world round it, and whether a vessel can land there: the burns that bring its orbit over the
/// place, the way down, the thrust it has at the touchdown.
/// </summary>
public static class LandingSite
{
    /// <summary>A place: the middle of the ground's top (world), what is there, how far it was moved from the place asked for (m), and why a ship
    /// can't stand there (null: it can).</summary>
    public sealed class Spot { public double Lat, Lon, Alt, Moved, Rough; public V3 Top, Asked; public string Biome = "", Why; public bool Water; public bool Ok => Why == null; }
    /// <summary>How far round the middle the ground has to be flat (m), how far it looks for such a place.</summary>
    public const double Foot = 8, Reach = 400;

    /// <summary>The ground's height over the sea's level under a direction, and whether there is water on it.</summary>
    public static (double h, bool water, int biome) Ground(V3 d)
    {
        TerrainGen.Terrain(d.X, d.Y, d.Z, 0); bool lake = !double.IsNaN(Lakes.gLS) && Lakes.gLS > TerrainGen.gH; return (TerrainGen.gH, TerrainGen.gH < 0 || lake, TerrainGen.gB);
    }
    /// <summary>The same from far (no small detail, no lakes): quick, for the map.</summary>
    public static (double h, int biome) Far(V3 d, double width) { TerrainGen.Terrain(d.X, d.Y, d.Z, width); return (TerrainGen.gH, TerrainGen.gB); }

    static (V3 e, V3 n) Axes(V3 d) { V3 e = M.Cross(new V3(0, 1, 0), d); e = e.Len > 1e-6 ? M.Nrm(e) : new V3(1, 0, 0); return (e, M.Cross(d, e)); }
    /// <summary>How uneven it is round d (highest less lowest, m), whether any of it is under water, and its highest.</summary>
    static (double rough, bool water, double top) Flat(V3 d, double most = 1e9)
    {
        var (e, n) = Axes(d); double lo = 1e9, hi = -1e9; bool wet = false;
        for (int i = 0; i < 17; i++)
        {
            double rr = i == 0 ? 0 : i < 9 ? Foot : Foot / 2, a = i * Math.PI / 4; var (h, w, _) = Ground(M.Nrm(d + (e * Math.Cos(a) + n * Math.Sin(a)) * (rr / R)));
            h = Math.Floor(h + .5); lo = Math.Min(lo, h); hi = Math.Max(hi, h); wet |= w; if (hi - lo > most) break;
        }
        return (hi - lo, wet, hi);
    }
    /// <summary>Is the ground right under a point level enough for a ship to stand on: no more than a step of one block within its legs' reach?</summary>
    /// <summary>What speaks against setting down there (null: nothing).</summary>
    public static string Against(V3 p) { var (rough, wet, _) = Flat(M.Nrm(p)); return wet ? "WATER" : rough > 4 ? "STEEP GROUND" : null; }
    public static bool LevelUnder(V3 p) { var (rough, wet, _) = Flat(M.Nrm(p)); return rough <= 1 && !wet; }
    /// <summary>A tree or a building of the world's within a ship's width of d.</summary>
    internal static bool Grown(V3 d, double h)
    {
        V3 p = d * (R + h + 2); int b = BlockAccess.P2b(p.X, p.Y, p.Z); if (b < 0) return false;
        int f = BlockAccess.PF, x = BlockAccess.PX, y = BlockAccess.PY, z = BlockAccess.PZ, w = (int)Foot + 1; return Features.FeatsR(bands[b], f, x - w, z - w, x + w, z + w, y - 2, y + 40).Any(q => q.h > y);
    }
    /// <summary>The top of the ground right under a point if it is dry, no more uneven than most (m; uneven: how much it is) and without trees; else null.</summary>
    public static V3? At(V3 p, int most, out int uneven)
    {
        V3 d = M.Nrm(p); uneven = 99; var (rough, wet, top) = Flat(d, most); uneven = (int)rough; return wet || rough > most || Grown(d, top) ? null : d * (R + top);
    }
    /// <summary>A built pad as the place (its top's middle, world): landed on as it is, not looked for a flat place round it.</summary>
    public static Spot AtPad(V3 top, string name) => new() { Lat = OrbitPlan.Lat(top), Lon = OrbitPlan.Lon(top), Alt = top.Len - R, Top = top, Biome = name };
    /// <summary>The nearest place to land round a latitude and longitude (rad).</summary>
    public static Spot Find(double lat, double lon)
    {
        V3 d0 = OrbitPlan.Dir(lat, lon); var (e, n) = Axes(d0); string why = null;
        for (double rr = 0; rr <= Reach; rr += rr < 60 ? 10 : 24)
        {
            int k = Math.Max(1, (int)(2 * Math.PI * rr / (rr < 60 ? 14 : 34)));
            for (int i = 0; i < k; i++)
            {
                double a = i * 2 * Math.PI / k; V3 d = M.Nrm(d0 + (e * Math.Cos(a) + n * Math.Sin(a)) * (rr / R)); var (_, w, bio) = Ground(d); if (w) { why ??= "WATER"; continue; }
                var (rough, wet, top) = Flat(d); if (wet) { why ??= "THE WATER'S EDGE"; continue; }
                if (rough > 1) { why ??= $"TOO STEEP: {rough:0} M OVER {Foot * 2:0} M"; continue; }
                if (Grown(d, top)) { why ??= "TREES"; continue; }
                return new Spot { Lat = OrbitPlan.Lat(d), Lon = OrbitPlan.Lon(d), Alt = top, Top = d * (R + top), Moved = rr, Rough = rough, Biome = TerrainGen.BNM[bio] };
            }
        }
        var g0 = Ground(d0); return new Spot { Lat = lat, Lon = lon, Alt = g0.h, Top = d0 * (R + Math.Max(0, g0.h)), Biome = TerrainGen.BNM[g0.biome], Water = g0.water, Why = $"NO DRY, FLAT PLACE WITHIN {Reach:0} M ({why})" };
    }
    /// <summary>The top of what is really there, built or grown, under a ship coming down on top (its middle and round it): what it stands on.</summary>
    public static V3 Loaded(V3 top)
    {
        V3 d = M.Nrm(top); var (e, n) = Axes(d); double best = -1e9;
        for (int i = 0; i < 9; i++)
        {
            double a = i * Math.PI / 4, rr = i == 0 ? 0 : 3.5; V3 q = M.Nrm(top + (e * Math.Cos(a) + n * Math.Sin(a)) * rr);
            for (double h = 30; h > -30; h -= .25) { V3 w = q * (top.Len + h); if (Collision.TerrainSolidAt(w.X, w.Y, w.Z)) { best = Math.Max(best, top.Len + h + .25); break; } }
        }
        return best < 0 ? top : d * best;
    }

    // ---------- can it? ----------
    public sealed class Verdict
    {
        public bool Ok; public string Why = ""; public Spot Spot; public OrbitAutopilot.Verdict Orbit; public OrbitPlan.Goal Goal;
        /// <summary>What the way down costs, all of it, what there is (m/s); thrust to weight at the touchdown; how far the orbit turns (rad); kg of
        /// propellant left.</summary>
        public double DownDv, Dv, Have, Twr, Turn, LeftKg, Fall; public double Left => Have - Dv;
    }
    /// <summary>The orbits the way down is flown from: the lowest and highest point between these heights (m), else it goes to Best first.</summary>
    public static double From => 72000 * Size; public static double To => 115000 * Size; public static double Best => 90000 * Size;
    /// <summary>(On another planet: as much higher as it is bigger, as its air reaches up.)</summary>
    static double Size => Atmosphere.Own == null ? 1 : Math.Max(R / 300000, (LaunchAutopilot.AirTop + 4000) / 72000);
    /// <summary>The speed the way down costs from an orbit about Best high (m/s): out of orbit, its corrections, holding itself tail first through the
    /// air, the landing burn from how fast it falls then.</summary>
    public static double DownCost(Vessel v, double mass)
    {
        var inf = VesselPhysics.Get(v); var sea = inf.Main.Where(e => e.D.IspSea >= .8 * e.D.IspVac).ToList(); if (sea.Count == 0) sea = inf.Main;
        double cda = Math.Max(1, inf.CdA[3]), fall = Math.Min(700, Math.Sqrt(2 * mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM)) / (Math.Max(.1, Atmosphere.Outside(R + 1500).Density) * cda * 1.1))), hold = LandingAutopilot.HoldThrottle * sea.Sum(e => e.D.Thrust(.3)) * 85 / mass;
        return LandingAutopilot.DeorbitDv + 110 + Math.Min(hold, 400) + fall * 1.15 + 410; // (measured: the Starship's ship takes 1,060 from 90 km at 260 to 290 t; this says about 90 more)
    }
    /// <summary>The plane (its normal) of the orbit wanted that is over a place of the ground at the time the ship comes down there. The ground turns: how long it takes to get
    /// into that orbit, round to where the way down begins, and down, decides where the place is then, and that again the orbit; a few rounds of it settle. angle: how far
    /// before the place (rad) the way down has begun at the latest (0: worked out here), and what of a turn the first burn waits for.</summary>
    public static V3 PlaneOver(Vessel v, V3 top, OrbitPlan.Goal g, double before) => PlaneAt(v, top, g, before, 0).to;
    /// <summary>The burns take a while themselves: so long (s) the way down begins after them at the earliest, or it comes to the place too late and has to go round again, the place 30 degrees on.</summary>
    const double Spare = 240;
    static (V3 to, double when) PlaneAt(Vessel v, V3 top, OrbitPlan.Goal g, double before, double spare) => Turning.Stars(() =>
    {
        V3 r = v.ToWorld(v.CoM), vel = v.Vel, n = M.Nrm(M.Cross(r, vel)), at = Turning.FromGround(top); if (!Turning.InStars) return (OrbitPlan.Over(n, at), 0.0);
        double lead = OrbitAutopilot.Lead(v), fall = 0, mean = Math.Pow(World.R + (g.Peri + g.Apo) / 2, 1.5) / Math.Sqrt(PlanetBody.Mu); if (AirlessPilot.Here) before = Math.PI + AirlessPilot.BrakeAngle(v); else (fall, before) = LandingAutopilot.FallFrom(v, top, v.Mass, Math.Max(1, VesselPhysics.Get(v).CdA[3]) * 1.1, g.Peri);
        (V3 to, double when, double turn) best = (n, 0, 9); foreach (V3 guess in new[] { n, OrbitPlan.Over(n, at) }) // (there may be two answers, one turn quickly made and one long: the cheaper one)
        {
        double when = 0; V3 to = guess; for (int i = 0; i < 12; i++)
        {
            var p = OrbitPlan.Make(r, vel, new OrbitPlan.Goal { Peri = g.Peri, Apo = g.Apo, Normal = to, Near = g.Near, PlaneNear = g.PlaneNear }, lead + 5); V3 r1 = r, v1 = vel; double t1 = 0; if (p is { Burns.Count: > 0 }) { r1 = p.REnd; v1 = p.VEnd; t1 = p.Time; }
            V3 n1 = M.Nrm(M.Cross(r1, v1)); double t = t1; for (int k = 0; k < 6; k++) { double a = LaunchAutopilot.Ahead(r1, Turning.Later(at, t), n1) - before; while (a < (lead + 10 + spare) / mean) a += 2 * Math.PI; t = t1 + a * mean + (fall > 0 ? fall : before * mean); }
            to = OrbitPlan.Over(n, Turning.Later(at, t)); if (Math.Abs(t - when) < 1) break; when = t;
        }
        double turn = Math.Acos(Math.Clamp(M.Dot(n, to), -1, 1)); if (turn < best.turn) best = (to, when, turn);
        }
        return (best.to, best.when);
    });
    /// <summary>What an hour of waiting in orbit is worth (m/s): so much dearer a turn of the orbit is flown at once. And the longest it waits (s).</summary>
    const double HourWorth = 5, LongestHold = 48 * 3600;
    /// <summary>Sets the goal's plane over a place, and how long to wait before setting off (Hold). Turning an orbit is dear (36 degrees round Earth: 940 m/s), and the ground
    /// turns every place whose latitude the orbit reaches under it twice a day for nothing: of all the times the ship comes round while it does, the one is taken that costs the
    /// least, the wait counted too.</summary>
    public static void Aim(Vessel v, V3 top, OrbitPlan.Goal g) => Turning.Stars(() =>
    {
        g.Hold = 0; var (to, first) = PlaneAt(v, top, g, 0, Spare); g.Normal = to; if (!Turning.InStars) return; V3 r = v.ToWorld(v.CoM), n = M.Nrm(M.Cross(r, v.Vel)), at = Turning.FromGround(top); double per = Kepler.Shape(r, v.Vel, PlanetBody.Mu).period; if (double.IsInfinity(per)) return;
        double Price(V3 plane, double wait) => 2 * v.Vel.Len * Math.Sin(Math.Acos(Math.Clamp(M.Dot(n, plane), -1, 1)) / 2) + wait / 3600 * HourWorth; double best = Price(to, 0), most = Math.Min(LongestHold, 4 * Math.PI / Turning.Rate.Len);
        double phase = LaunchAutopilot.Ahead(r, Turning.Later(at, first), n), t = first; for (int k = 1; k < 2000; k++)
        {   // (it comes over the place again after once round, more or less what the place has gone on meanwhile)
            t += per; for (int i = 0; i < 4; i++) t += Math.IEEERemainder(LaunchAutopilot.Ahead(r, Turning.Later(at, t), n) - phase - (t - first) / per * 2 * Math.PI, 2 * Math.PI) / (2 * Math.PI) * per;
            if (t - first > most) break; V3 plane = OrbitPlan.Over(n, Turning.Later(at, t)); double c = Price(plane, t - first); if (c < best - 5) { best = c; g.Normal = plane; g.Hold = t - first; }
        }
    });
    public static Verdict Look(Vessel v, Spot s, double have) => Turning.Stars(() => LookNow(v, s, have));
    static Verdict LookNow(Vessel v, Spot s, double have)
    {
        if (AirlessPilot.Here) return AirlessPilot.Look(v, s, have);
        var res = new Verdict { Spot = s, Have = have }; Verdict No(string why) { res.Ok = false; res.Why = why; return res; }
        if (!s.Ok) return No(s.Why);
        var main = VesselPhysics.Get(v).Main; if (main.Count == 0) return No("THIS VESSEL HAS NO ENGINES");
        if (OrbitAutopilot.OnGround(v)) return No("IT STANDS ON THE GROUND: FLY INTO AN ORBIT FIRST");
        if (Bearings.Of(v) != null) return No("UNDOCK FIRST");
        V3 r = v.ToWorld(v.CoM), n = M.Nrm(M.Cross(r, v.Vel)); var el = OrbitPlan.Of(r, v.Vel);
        if (el.Ecc >= 1 || el.PeriAlt < LaunchAutopilot.AirTop) return No("IT IS NOT IN AN ORBIT");
        bool asIs = el.PeriAlt > From && el.ApoAlt < To; res.Goal = new OrbitPlan.Goal { Peri = asIs ? el.PeriAlt : Best, Apo = asIs ? el.ApoAlt : Best, Near = asIs ? 8000 : 3000, PlaneNear = .006 };
        Aim(v, s.Top, res.Goal); V3 to = res.Goal.Normal.Value; res.Turn = Math.Acos(Math.Clamp(M.Dot(n, to), -1, 1));
        double ve = main.Sum(e => e.D.ThrustVac) / main.Sum(e => e.D.MassFlow), turnDv = 2 * v.Vel.Len * Math.Sin(res.Turn / 2); res.DownDv = DownCost(v, v.Mass * Math.Exp(-turnDv / ve) * .93);
        res.Orbit = OrbitAutopilot.Look(v, res.Goal, have, res.DownDv); res.Dv = res.Orbit.Dv; double mEnd = v.Mass * Math.Exp(-res.Dv / ve); res.LeftKg = mEnd - v.Mass * Math.Exp(-have / ve);
        res.Twr = main.Where(e => e.D.IspSea >= .5 * e.D.IspVac).Sum(e => e.D.Thrust(VesselPhysics.BarAt(s.Top))) / (mEnd * VesselPhysics.SurfaceG(s.Top)); // (under Venus's 92 bar an engine has no thrust at all)
        if (!res.Orbit.Ok) return No(res.Orbit.Why + (res.Turn > .1 ? $" (TURNING ITS ORBIT {res.Turn * 180 / Math.PI:0} DEG TAKES {turnDv:0})" : ""));
        if (res.Twr < 1.3) return No($"TOO HEAVY TO LAND: THRUST TO WEIGHT {res.Twr:0.00} AT THE TOUCHDOWN");
        res.Fall = LandingAutopilot.FallSpeed(v, s.Top, v.Mass * Math.Exp(-turnDv / ve), Math.Max(1, VesselPhysics.Get(v).CdA[3]) * 1.1, res.Goal.Peri);
        if (res.Fall > 650) return No($"TOO HEAVY TO LAND: THE AIR WOULD ONLY SLOW IT TO {res.Fall:0} M/S. BURN FUEL FIRST"); // (a Starship with all its fuel aboard, 980 t, came down at 1,100 m/s 12 km up and hit the ground at 170)
        res.Ok = true; return res;
    }
}
