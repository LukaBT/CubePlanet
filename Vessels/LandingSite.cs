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
    public sealed class Spot { public double Lat, Lon, Alt, Moved, Rough; public V3 Top; public string Biome = "", Why; public bool Water; public bool Ok => Why == null; }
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
    static (double rough, bool water, double top) Flat(V3 d)
    {
        var (e, n) = Axes(d); double lo = 1e9, hi = -1e9; bool wet = false;
        for (int i = 0; i < 17; i++)
        {
            double rr = i == 0 ? 0 : i < 9 ? Foot : Foot / 2, a = i * Math.PI / 4; var (h, w, _) = Ground(M.Nrm(d + (e * Math.Cos(a) + n * Math.Sin(a)) * (rr / R)));
            h = Math.Floor(h + .5); lo = Math.Min(lo, h); hi = Math.Max(hi, h); wet |= w;
        }
        return (hi - lo, wet, hi);
    }
    /// <summary>Is the ground right under a point level enough for a ship to stand on: no more than a step of one block within its legs' reach?</summary>
    public static bool LevelUnder(V3 p) { var (rough, wet, _) = Flat(M.Nrm(p)); return rough <= 1 && !wet; }
    /// <summary>A tree or a building of the world's within a ship's width of d.</summary>
    static bool Grown(V3 d, double h)
    {
        V3 p = d * (R + h + 2); int b = BlockAccess.P2b(p.X, p.Y, p.Z); if (b < 0) return false;
        int f = BlockAccess.PF, x = BlockAccess.PX, y = BlockAccess.PY, z = BlockAccess.PZ, w = (int)Foot + 1; return Features.FeatsR(bands[b], f, x - w, z - w, x + w, z + w, y - 2, y + 40).Any(q => q.h > y);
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
        var inf = VesselPhysics.Get(v); var sea = inf.Engines.Where(e => !e.D.Rcs && e.D.IspSea >= .8 * e.D.IspVac).ToList(); if (sea.Count == 0) sea = inf.Engines.Where(e => !e.D.Rcs).ToList();
        double cda = Math.Max(1, inf.CdA[3]), fall = Math.Min(700, Math.Sqrt(2 * mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM)) / (Math.Max(.1, Atmosphere.Outside(R + 1500).Density) * cda * 1.1))), hold = LandingAutopilot.HoldThrottle * sea.Sum(e => e.D.Thrust(.3)) * 85 / mass;
        return LandingAutopilot.DeorbitDv + 110 + Math.Min(hold, 400) + fall * 1.15 + 410; // (measured: the Starship's ship takes 1,060 from 90 km at 260 to 290 t; this says about 90 more)
    }
    public static Verdict Look(Vessel v, Spot s, double have)
    {
        if (AirlessPilot.Here) return AirlessPilot.Look(v, s, have);
        var res = new Verdict { Spot = s, Have = have }; Verdict No(string why) { res.Ok = false; res.Why = why; return res; }
        if (!s.Ok) return No(s.Why);
        var main = VesselPhysics.Get(v).Engines.Where(e => !e.D.Rcs).ToList(); if (main.Count == 0) return No("THIS VESSEL HAS NO ENGINES");
        if (OrbitAutopilot.OnGround(v)) return No("IT STANDS ON THE GROUND: FLY INTO AN ORBIT FIRST");
        if (Bearings.Of(v) != null) return No("UNDOCK FIRST");
        V3 r = v.ToWorld(v.CoM), n = M.Nrm(M.Cross(r, v.Vel)), to = OrbitPlan.Over(n, s.Top); res.Turn = Math.Acos(Math.Clamp(M.Dot(n, to), -1, 1)); var el = OrbitPlan.Of(r, v.Vel);
        if (el.Ecc >= 1 || el.PeriAlt < LaunchAutopilot.AirTop) return No("IT IS NOT IN AN ORBIT");
        bool asIs = el.PeriAlt > From && el.ApoAlt < To; res.Goal = new OrbitPlan.Goal { Peri = asIs ? el.PeriAlt : Best, Apo = asIs ? el.ApoAlt : Best, Normal = to, Near = asIs ? 8000 : 3000, PlaneNear = .006 };
        double ve = main.Sum(e => e.D.ThrustVac) / main.Sum(e => e.D.MassFlow), turnDv = 2 * v.Vel.Len * Math.Sin(res.Turn / 2); res.DownDv = DownCost(v, v.Mass * Math.Exp(-turnDv / ve) * .93);
        res.Orbit = OrbitAutopilot.Look(v, res.Goal, have, res.DownDv); res.Dv = res.Orbit.Dv; double mEnd = v.Mass * Math.Exp(-res.Dv / ve); res.LeftKg = mEnd - v.Mass * Math.Exp(-have / ve);
        res.Twr = main.Where(e => e.D.IspSea >= .5 * e.D.IspVac).Sum(e => e.D.Thrust(VesselPhysics.BarAt(s.Top))) / (mEnd * VesselPhysics.SurfaceG(s.Top)); // (under Venus's 92 bar an engine has no thrust at all)
        if (!res.Orbit.Ok) return No(res.Orbit.Why + (res.Turn > .1 ? $" (TURNING ITS ORBIT {res.Turn * 180 / Math.PI:0} DEG TAKES {turnDv:0})" : ""));
        if (res.Twr < 1.3) return No($"TOO HEAVY TO LAND: THRUST TO WEIGHT {res.Twr:0.00} AT THE TOUCHDOWN");
        res.Fall = LandingAutopilot.FallSpeed(s.Top, v.Mass * Math.Exp(-turnDv / ve), Math.Max(1, VesselPhysics.Get(v).CdA[3]) * 1.1, res.Goal.Peri);
        if (res.Fall > 650) return No($"TOO HEAVY TO LAND: THE AIR WOULD ONLY SLOW IT TO {res.Fall:0} M/S. BURN FUEL FIRST"); // (a Starship with all its fuel aboard, 980 t, came down at 1,100 m/s 12 km up and hit the ground at 170)
        res.Ok = true; return res;
    }
}
