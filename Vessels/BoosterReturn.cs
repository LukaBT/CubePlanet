using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Side boosters that fly home (VESSELS.md section 82). One with landing legs and something to turn itself with (reaction wheels or thrusters) is let go while it still has the propellant for it: it gets clear, turns round,
/// burns until its fall ends at a place beside the launch pad, and comes down there as any ship does (<see cref="LandingAutopilot"/>, a flight of its own for each: several at once). What that takes is worked out from where the rocket
/// is and how fast it goes, for the world it is on, again and again as it climbs (<see cref="Due"/>).
/// </summary>
public static class BoosterReturn
{
    /// <summary>One booster on its way: where it comes down, what it was called, how it goes (0: getting clear and turning, 1: burning back, 2: landing).</summary>
    public sealed class Trip { public LandingAutopilot.Flight Flight; public Vessel V; public V3 Top; public int Phase; public double Clock, SolveAt; public V3 Left, LastVel; public double Until, Least = double.MaxValue; public string Name = ""; }
    public static readonly List<Trip> Trips = new();
    /// <summary>What happened to those let go last (for the tests and the log): name, landed, how far from the middle (m) and what was left (m/s), or why not.</summary>
    public static readonly List<(string name, bool landed, double off, string note)> Done = new();
    /// <summary>A share of all it takes kept over (the turn, burns that take a while, the wind of its own steering), and so much besides (m/s).</summary>
    const double Spare = 1.12, Extra = 60;
    /// <summary>How hard it burns back at the most (m/s^2), how far off its way it may point while it burns (rad): its engines are its strongest steering, and shut off each time it was 3 degrees off, the air at 18 km turned it 25 degrees round.</summary>
    const double Hard = 30, Lean = .35;
    /// <summary>The way home's burns aim so far past the place (m): the corrections in the air can only brake.</summary>
    internal const double Past = 40;
    // ---------- watched ----------
    static Vessel watch; static long watchTill;
    /// <summary>The booster the camera is at (C goes round: the ship, its pod, each booster on its way home); null: the player's own ship. A few seconds after it has landed the camera goes back.</summary>
    public static Vessel Watched { get { if (watch == null) return null; if (!Vessels.All.Contains(watch) || !Pilot.Seated) return watch = null; if (Flies(watch)) watchTill = Environment.TickCount64 + 12000; else if (Environment.TickCount64 > watchTill) watch = null; return watch; } }
    /// <summary>C: the next view.</summary>
    public static void NextView()
    {
        if (Pilot.Chase && watch == null) { Pilot.Chase = false; return; } var l = Trips.Select(t => t.V).ToList(); int i = watch == null ? 0 : l.IndexOf(watch) + 1; if (watch != null && i == 0) i = l.Count; Pilot.Chase = true; watch = i < l.Count ? l[i] : null; if (watch != null) UI.Note($"{watch.Name}. {Keybinds.Name("view")}: the next one, then your ship", 4);
    }
    public static bool Flies(Vessel v) { foreach (var t in Trips) if (t.V == v) return true; return false; }

    // ---------- which can ----------
    /// <summary>What a booster is, still on the rocket: the numbers its way home is worked out from.</summary>
    public sealed class Facts { public int Legs; public bool Turns; public double Dry, Kg, Push, PushVac, Flow, LandFlow, CdA; public double Ve => Flow > 0 ? PushVac / Flow : 0; /** <summary>The same near the ground, of the engines it lands on.</summary> */ public double VeLow => LandFlow > 0 ? Push / LandFlow : 0; public bool Can => Legs >= 3 && Turns && Flow > 0; public string Why => Legs < 3 ? "it needs 3 landing legs or more" : !Turns ? "it needs reaction wheels or thrusters to turn itself" : Flow <= 0 ? "it has no engines" : null; }
    public static Facts Of(Vessel v, SideBoosters.Set set, SideBoosters.Booster b)
    {
        if (b.Facts == null)
        {
            var f = new Facts(); var under = new HashSet<(int, int)>(); foreach (var c in v.Cells()) if (set.Part.GetValueOrDefault(Vessel.CellKey(c.x, c.y, c.z), -1) == b.No) { under.Add((c.x, c.z)); if (BEH[c.id] is LandingLegBehavior) f.Legs++; if (DEFS[c.id].Vessel is { } p && p.WheelTorque > 0) f.Turns = true; }
            f.Turns |= VesselPhysics.Get(v).Engines.Any(e => e.D.Rcs && set.Part.GetValueOrDefault(e.Key, -1) == b.No); f.CdA = under.Count; f.PushVac = b.Engines.Sum(e => e.D.ThrustVac); f.Flow = b.Engines.Sum(e => e.D.MassFlow); b.Facts = f;
        }
        b.Facts.Kg = SideBoosters.Burnable(v, b.Engines); b.Facts.Dry = SideBoosters.Kg(v, set, b.No) - b.Facts.Kg; double x = 0, z = 0; foreach (var e in b.Engines) { x += e.At.X / b.Engines.Count; z += e.At.Z / b.Engines.Count; } var on = Middle(b.Engines, x, z, b.Facts.Dry * VesselPhysics.SurfaceG(v.ToWorld(v.CoM))); b.Facts.Push = on.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)); b.Facts.LandFlow = on.Sum(e => e.D.MassFlow); return b.Facts;
    }
    /// <summary>Do they fly home when they are let go (the player's word, on the ship's ENGINES page), those that can?</summary>
    public static bool Wanted(Vessel v, SideBoosters.Set set, SideBoosters.Booster b) => !v.BoostersFall && Here && Of(v, set, b).Can;
    static bool Here => !World.Void && !World.Rock && VesselPhysics.SurfaceDensity > 0;

    // ---------- where ----------
    static V3 fromWas; static int padsWas, numWas; static readonly List<V3> places = new(); static IEnumerator<int> search;
    /// <summary>Places round where it took off: the world's own pads there, then flat, dry, free ground; each well clear of the pad, of buildings and of the others. Looked for a little each tick (Step; whole: all of it now); null: not done yet.</summary>
    static List<V3> Places(V3 from, int n, bool whole = false, int looks = 0)
    {
        if ((from - fromWas).Len > 1 || padsWas != LandingAutopilot.Pads.Count || n > numWas) { fromWas = from; padsWas = LandingAutopilot.Pads.Count; numWas = n; places.Clear(); search = Search(from, n).GetEnumerator(); }
        if (search == null && places.RemoveAll(t => !Empty(t, 12)) > 0) search = Search(from, numWas).GetEnumerator(); // (something stands there now: one of the last flight's)
        for (int i = 0; search != null && (whole || i < looks); i++) if (!search.MoveNext()) search = null; return search == null ? places : null;
    }
    /// <summary>How far apart it looks (m): the flat places between hills are small.</summary>
    const double Apart = 14;
    /// <summary>Places it looks at in a second of the game's time (a quarter of a millisecond each): at 60 frames a second five a frame.</summary>
    const double LooksEach = 300;
    /// <summary>With a place found that has a step in it, it looks for a flat one no farther than this (m).</summary>
    const double Enough = 500;
    static bool Empty(V3 t, double room) => Vessels.All.All(o => o.Count == 0 || !o.Asleep || (o.BoundsCentre - t).Len > o.BoundsRadius + room);
    static bool Free(V3 t, double apart) => (t - fromWas).Len > 30 && places.All(p => (p - t).Len > apart) && Empty(t, 25);
    /// <summary>The search, a look at one place at a time: a sector of the ground round the pad for each booster (their ways part), quite flat ground before a step of one block (a booster is slim).</summary>
    static IEnumerable<int> Search(V3 from, int n)
    {
        foreach (var (_, t) in LandingAutopilot.Pads.OrderBy(p => (p.Top - from).Len).ToList()) if (places.Count < n && (t - from).Len < 3000 && Free(t, 25)) places.Add(t);
        V3 up = M.Nrm(from), e = M.Nrm(M.Cross(Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), up)), s = M.Cross(up, e); (V3? at, bool flat) Look(double a, double rr, int most) { var spot = LandingSite.At(from + (e * Math.Cos(a) + s * Math.Sin(a)) * rr, most, out int uneven); return spot is { } t && Free(t, 90) && !Built(t, e, s) ? (t, uneven == 0) : (null, false); }
        int parts = Math.Max(2, n); for (int k = 0; k < parts && places.Count < n; k++)
        {
            V3? step = null, flat = null; for (double rr = 200; rr <= (step == null ? 900 : Enough) && flat == null; rr += Apart)
            {
                double wide = 2 * Math.PI / parts; int m = Math.Max(1, (int)(rr * wide / Apart)); for (int j = 0; j < m && flat == null; j++) { double a = k * wide + ((j + 1) / 2 * (j % 2 == 0 ? 1 : -1)) * wide / m; yield return 0; var (at, even) = Look(a, rr, step == null ? 1 : 0); if (even) flat = at; else step ??= at; }
            }
            if ((flat ?? step) is { } take) places.Add(take);
        }
        for (double rr = 200; rr < 3000 && places.Count < n; rr += Apart * 2) for (int j = 0; j < 60 && places.Count < n; j++) { yield return 0; if (Look(j * Math.PI / 30, rr, 1).at is { } t) places.Add(t); }
    }
    /// <summary>Does anything stand over the ground there that the terrain does not know of, or is the ground dug away?</summary>
    static bool Built(V3 top, V3 e, V3 s) { V3 u = M.Nrm(top); bool Solid(V3 p) => Collision.TerrainSolidAt(p.X, p.Y, p.Z); foreach (var (a, b) in new[] { (0, 0), (7, 0), (-7, 0), (0, 7), (0, -7), (4, 4), (-4, 4), (4, -4), (-4, -4) }) { V3 p = top + e * a + s * b; if (!Solid(p - u * 2.5)) return true; for (double h = 2.5; h < 12; h += 1) if (Solid(p + u * h)) return true; } return false; }
    /// <summary>Where the rocket took off (its feet, on the ground).</summary>
    static V3? From(Vessel v) => v.LiftedFrom ?? (LandingAutopilot.HasPad && LandingAutopilot.HomeShip == null ? LandingAutopilot.Home : null);

    // ---------- the burn back ----------
    /// <summary>The change of speed that ends its fall at the top there (Past it by so much), from (r, v): along the ground solved for, the part upward the one of a few that makes it cheapest. hit: how fast it falls there; held: for how long the air is thick enough on the way that it holds itself on its engines (s).</summary>
    static (V3 dv, double miss, double hit, double held) Back(V3 r, V3 v, double m, double cda, V3 top, double past, double? up0 = null, V3? guess = null)
    {
        V3 u = M.Nrm(r), way = top - r; way -= u * M.Dot(way, u); way = way.Len > 1 ? M.Nrm(way) : M.Nrm(M.Cross(u, new V3(.3, .8, .5))); V3 side = M.Cross(u, way), aim = M.Nrm(top) * top.Len + way * Math.Min(past, (top - r).Len * .1), pu = M.Nrm(top); (V3 dv, double miss, double hit, double held) best = (default, 1e18, 0, 0); double cheap = double.MaxValue, round = Math.Sqrt(VesselPhysics.RailMu / r.Len), climb = M.Dot(v, u);
        foreach (double w in up0 is { } one ? new[] { one } : (climb > .3 * round ? new[] { 0, .04, .1, .2, -.3 * climb / round, -.6 * climb / round, -.9 * climb / round } : new[] { 0, .04, .08, .14, .2, .28 }).Select(k => k * round).ToArray())
        {
            double a, b, miss = 1e18; V3 gone; (double x, double y, double t, double s, bool hit) F(double p, double q) { V3 v1 = v + u * w + way * p + side * q; var (at, t, hit, ve) = LandingAutopilot.ImpactV(r, v1, m, cda); V3 d = aim - at; d -= pu * M.Dot(d, pu); return (M.Dot(d, way), M.Dot(d, side), t, ve.Len, hit); }
            if (guess is { } g) (a, b) = (M.Dot(g, way), M.Dot(g, side)); else { var f = F(-M.Dot(v, way), -M.Dot(v, side)); if (!f.hit) continue; (a, b) = (-M.Dot(v, way) + f.x / Math.Max(10, f.t), -M.Dot(v, side) + f.y / Math.Max(10, f.t)); } (double x, double y, double t, double s, bool hit) at0 = default;
            for (int it = 0; it < 7; it++)
            {
                at0 = F(a, b); if (!at0.hit) break; miss = Math.Sqrt(at0.x * at0.x + at0.y * at0.y); if (miss < 15) break; var fa = F(a + 1, b); var fb = F(a, b + 1); double j11 = fa.x - at0.x, j21 = fa.y - at0.y, j12 = fb.x - at0.x, j22 = fb.y - at0.y, det = j11 * j22 - j12 * j21; if (Math.Abs(det) < 1e-9) break;
                double da = (-at0.x * j22 + at0.y * j12) / det, db = (-at0.y * j11 + at0.x * j21) / det, k = Math.Min(1, .3 * round / Math.Max(1e-9, Math.Sqrt(da * da + db * db))); a += da * k; b += db * k;
            }
            if (!at0.hit || miss > 500) continue; gone = u * w + way * a + side * b; if (gone.Len < cheap) { cheap = gone.Len; F(a, b); best = (gone, miss, at0.s, LandingAutopilot.HeldFor); }
        }
        return best;
    }
    /// <summary>What the way home takes (kg, with the spare) for a booster of these facts let go at (r, v) now; NaN: there is none.</summary>
    static double Need(Facts f, V3 r, V3 v, V3 top)
    {
        var probe = new LandingAutopilot.Flight { PadTop = top, PadUp = M.Nrm(top) }; double m = f.Dry + f.Kg * .5; for (int i = 0; i < 10; i++) { v += VesselPhysics.FallAt(r, v); r += v; } // (it turns round first, coasting)
        var b = LandingAutopilot.With(probe, () => Back(r, v, m, f.CdA, top, Past)); if (b.miss > 500) return double.NaN; double g = VesselPhysics.SurfaceG(top), a = f.Push / f.Dry * LandingAutopilot.BurnShare; if (a < g * 1.5) return double.NaN;
        // (from the end: the landing burn, its weight held up as long as that takes (it is lit LitBy m up at the latest); its hold through the thick air; the burn back, up where the engines give more)
        double low = (b.hit + g * Math.Max(b.hit / (a - g), 2 * LandingAutopilot.LitBy / b.hit) + Extra + 14 * WeatherWork.Mean(top + M.Nrm(top) * 1500).Len) * Spare, /* (and against the wind) */ held = LandingAutopilot.HoldThrottle * f.LandFlow * b.held, landing = (f.Dry + held) * (Math.Exp(low / f.VeLow) - 1) + held; return (f.Dry + landing) * (Math.Exp(b.dv.Len * Spare / f.Ve) - 1) + landing;
    }

    /// <summary>Which of the places each booster is to come down at, by where it hangs on the rocket (o: from the rocket's middle to each): the one on its own side, so that their ways part. One rule for what they keep on the way up and
    /// for where they are sent: with two of them one kept enough for the near place and was sent to the far one. ok: a booster gets only a place it can reach, if there is one. -1: none left.</summary>
    static int[] Shares(V3 from, V3 at, List<V3> o, List<V3> tops, Func<int, V3, bool> ok = null)
    {
        V3 up = M.Nrm(at); var res = new int[o.Count]; Array.Fill(res, -1); var left = Enumerable.Range(0, tops.Count).ToHashSet(); var can = new bool[o.Count, tops.Count]; for (int i = 0; i < o.Count; i++) for (int k = 0; k < tops.Count; k++) can[i, k] = ok == null || ok(i, tops[k]);
        double Side(int i, int k) { V3 d = tops[k] - from; d -= up * M.Dot(d, up); return M.Dot(M.Nrm(d), M.Nrm(o[i])); } int Ways(int i) => left.Count(k => can[i, k]);
        // (who can reach the fewest of them first; of those the one a place lies most to the side of)
        for (int n = 0; n < o.Count && left.Count > 0; n++) { var free = Enumerable.Range(0, o.Count).Where(i => res[i] < 0 && Ways(i) > 0).ToList(); if (free.Count == 0) break; int few = free.Min(Ways); var (b, t) = free.Where(i => Ways(i) == few).SelectMany(i => left.Where(k => can[i, k]).Select(k => (i, k))).OrderByDescending(q => Side(q.i, q.k)).ThenBy(q => q.i).First(); res[b] = t; left.Remove(t); }
        return res;
    }
    /// <summary>The propellant this booster is let go with to fly home (kg; 0: it burns all it has): as last worked out, or on the pad from a guess at where it will be let go, by what its rocket's burn with them gives and
    /// how far up the air reaches (measured on climbs from Earth: a quarter of that burn is left as speed, half up and half along, at a third of the air's height).</summary>
    internal static double Keeps(Vessel v, SideBoosters.Set set, SideBoosters.Booster b)
    {
        if (!Wanted(v, set, b)) return 0; if (b.Keep > 0) return Math.Min(b.Keep, b.Facts.Kg); if (b.Guess >= 0) return Math.Min(b.Guess, b.Facts.Kg); b.Guess = 0; double w = SideBoosters.Burn(v, set, v.Mass).With * .23, h = LaunchAutopilot.AirTop * .35;
        b.Guess = Turning.Ground(() => { V3 p = v.ToWorld(v.CoM), u = M.Nrm(p), a = M.Nrm(M.Cross(new V3(.02, 1, .01), u)); double kg = Need(b.Facts, u * (World.R + h) + a * h * .6, (u + a) * (w * Math.Sqrt(.5)), u * World.R); return double.IsFinite(kg) && kg < b.Facts.Kg * .8 ? kg : 0; }); return b.Guess;
    }
    /// <summary>Is it time to let this booster go: it has no more than its way home takes? (Looked at again each time it has burnt a third of what it has over that.)</summary>
    public static bool Due(Vessel v, SideBoosters.Set set, SideBoosters.Booster b)
    {
        if (!b.Engines.Any(e => v.Engines.Contains(e.Key) && !e.Out) || !Wanted(v, set, b) || From(v) is not { } from) return false; var f = b.Facts; if (f.Kg > b.LookAt || Turning.OverGround(v).Len < 1) return false;
        return Turning.Ground(() =>
        {
            var tops = Places(from, set.Boosters.Count); if (tops == null) return false; if (tops.Count == 0) { b.LookAt = -1; return false; } V3 mid = v.ToWorld(v.CoM); int mine = Shares(from, mid, set.Boosters.Select(q => v.DirToWorld(q.Engines.Aggregate(new V3(), (s, e) => s + e.At) * (1.0 / Math.Max(1, q.Engines.Count)) - v.CoM)).ToList(), tops)[set.Boosters.IndexOf(b)]; double keep = Need(f, mid, v.Vel, tops[mine < 0 ? tops.Count - 1 : mine]);
            if (!double.IsFinite(keep)) { b.LookAt = f.Kg * .97; return b.Keep > 0 && b.Keep < f.Kg; } // (there was a way a moment ago: now)
            b.Keep = keep; if (keep >= f.Kg) { return true; } b.LookAt = f.Kg - Math.Clamp((f.Kg - keep) / 3, f.Kg * .004, f.Flow * 2); return false; // (every two seconds at the least: where the pull is weak a fast rocket is soon too fast to come back)
        });
    }

    // ---------- on its way ----------
    /// <summary>These were let go of (from): those that can fly home do. How many.</summary>
    public static int Send(List<Vessel> gone, Vessel rocket)
    {
        if (rocket.BoostersFall || !Here || From(rocket) is not { } from) return 0; int n = 0; Turning.Ground(() =>
        {
            var can = gone.Where(g => Able(g) && Loose(g) is { } f0 && f0.Kg > f0.Dry * .01).ToList(); if (can.Count == 0) return; Landing = 0; V3 at = rocket.ToWorld(rocket.CoM), up = M.Nrm(at); var tops = Places(from, can.Count, true).ToList();
            var share = Shares(from, at, can.Select(g => g.ToWorld(g.CoM) - at).ToList(), tops, (i, t) => Reaches(can[i], t)); for (int i = 0; i < can.Count; i++)
            {
                var v = can[i]; if (share[i] >= 0) { if (Begin(v, tops[share[i]])) n++; } else if (Under(v) is { } below && Begin(v, below)) { n++; Landing++; }
            }
        }); return n;
    }
    /// <summary>How many of those sent last land down range, short of the propellant to get home.</summary>
    public static int Landing;
    static Facts Loose(Vessel v)
    {
        var all = VesselPhysics.Get(v).Main; var f = new Facts { Kg = SideBoosters.Burnable(v, all), CdA = Math.Max(1, VesselPhysics.Get(v).CdA[3]), PushVac = all.Sum(e => e.D.ThrustVac), Flow = all.Sum(e => e.D.MassFlow) }; f.Dry = v.Mass - f.Kg; var on = Middle(all, all.Average(e => e.At.X), all.Average(e => e.At.Z), f.Dry * VesselPhysics.SurfaceG(v.ToWorld(v.CoM))); f.Push = on.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)); f.LandFlow = on.Sum(e => e.D.MassFlow); return f;
    }
    static bool Reaches(Vessel v, V3 top) { var f = Loose(v); if (f.Kg < f.Dry * .01) return false; /* (dry) */ double need = Need(f, v.ToWorld(v.CoM), v.Vel, top); return need <= f.Kg * 1.06; } // (it was let go with just that, on the rocket's own drag; the spare is over it)
    /// <summary>The flat, dry place nearest to where it comes down by itself, if it has enough to land there.</summary>
    static V3? Under(Vessel v)
    {
        V3 r = v.ToWorld(v.CoM); var probe = new LandingAutopilot.Flight { PadTop = M.Nrm(r) * World.R, PadUp = M.Nrm(r) }; var (at, _, hit) = LandingAutopilot.With(probe, () => LandingAutopilot.Impact(r, v.Vel, v.Mass, Math.Max(1, VesselPhysics.Get(v).CdA[3]))); if (!hit) return null;
        var s = LandingSite.Find(OrbitPlan.Lat(at), OrbitPlan.Lon(at)); return s.Ok && Trips.All(t => (t.Top - s.Top).Len > 60) && Reaches(v, s.Top) ? s.Top : null;
    }
    static bool Able(Vessel v) { var inf = VesselPhysics.Get(v); return inf.Main.Count > 0 && (inf.WheelTorque > 0 || inf.Engines.Any(e => e.D.Rcs)) && v.Made().Count(c => BEH[c.id] is LandingLegBehavior) >= 3; }
    static bool Begin(Vessel v, V3 top)
    {
        foreach (var e in VesselPhysics.Get(v).Main) { v.Engines.Add(e.Key); e.Out = false; } v.Throttle = 0; v.Sas = true; v.HoldSpin = false; v.Asleep = false; TankPortBehavior.Lumps(v, VesselPhysics.Get(v).FuelPorts.Select(p => (p.x, p.y, p.z)));
        var t = new Trip { V = v, Top = top, Name = v.Name, Flight = new LandingAutopilot.Flight() }; t.Flight.Trip = t; LandingAutopilot.With(t.Flight, () => { LandingAutopilot.Take(v, top); return 0; }); Trips.Add(t); return true;
    }
    /// <summary>One tick of all of them (in the ground's view).</summary>
    internal static void Step(double dt)
    {
        if (search != null) Places(fromWas, numWas, false, Math.Clamp((int)Math.Ceiling(dt * LooksEach), 1, 30)); Hand(dt);
        for (int i = Trips.Count - 1; i >= 0; i--)
        {
            var t = Trips[i]; if (!Vessels.All.Contains(t.V)) { Trips.RemoveAt(i); Done.Add((t.Name, false, 0, "gone")); continue; }
            LandingAutopilot.With(t.Flight, () => { if (t.Phase < 2) Fly(t, dt); else LandingAutopilot.StepNow(dt); return 0; });
            if (t.Phase < 2 || LandingAutopilot.With(t.Flight, () => LandingAutopilot.V) != null) continue;
            Trips.RemoveAt(i); bool ok = t.Flight.Phase == LandingAutopilot.Landed; V3 off = t.V.ToWorld(t.V.CoM) - t.Flight.PadTop; off -= t.Flight.PadUp * M.Dot(off, t.Flight.PadUp); Done.Add((t.Name, ok, off.Len, ok ? $"{LaunchAutopilot.DvLeft(t.V):0} m/s left" : t.Flight.State));
            UI.Note(ok ? $"{t.Name} has landed, {off.Len:0} m from the middle of its place" : $"{t.Name}: {t.Flight.State.ToLowerInvariant()}", 5);
        }
    }
    static void Fly(Trip t, double dt)
    {
        var v = t.V; t.Clock += dt; LandingAutopilot.Clock += dt; V3 com = v.ToWorld(v.CoM), vel = v.Vel, up = M.Nrm(com); double m = v.Mass, cda = Math.Max(1, VesselPhysics.Get(v).CdA[3]), h = com.Len - t.Top.Len; v.Trans = new V3();
        t.Left -= vel - t.LastVel - VesselPhysics.FallAt(com, vel) * dt; t.LastVel = vel;
        if (VesselPhysics.Get(v).Main.Count == 0) { LandingAutopilot.Fail("it has lost its engines"); t.Phase = 2; return; }
        if (t.Clock >= t.SolveAt || t.SolveAt == 0)
        {
            t.SolveAt = t.Clock + 1; var b = Back(com, vel, m, cda, t.Top, Past, t.Phase == 0 ? null : M.Dot(t.Left, up), t.Phase == 0 ? null : t.Left); if (b.miss < 500) t.Left = b.dv; else if (t.Phase == 0 && t.Clock > 60) { LandingAutopilot.Fail("no way home found"); t.Phase = 2; return; }
        }
        double togo = t.Left.Len, angle = LaunchAutopilot.Aim(v, t.Left), away = Vessels.All.Where(o => o != v && o.Count > 0).Select(o => (o.BoundsCentre - v.BoundsCentre).Len - o.BoundsRadius - v.BoundsRadius).DefaultIfEmpty(1e9).Min();
        LandingAutopilot.State = $"{(t.Phase == 0 ? "TURNING ROUND" : "BURNING BACK HOME")}  {h / 1000:0.0} KM UP, {t.Left.Len:0} M/S TO GO";
        if (t.Phase == 0) { v.Throttle = 0; if (away > 15 && angle < .1) { t.Phase = 1; t.Until = t.Clock + OrbitAutopilot.BurnTime(v, t.Left.Len) * 2 + 40; LandingAutopilot.Note($"burning back: {t.Left.Len:0} m/s of {LaunchAutopilot.DvLeft(v):0} at {h / 1000:0.0} km, {(com - t.Top).Len / 1000:0.0} km from its place"); } return; }
        t.Least = Math.Min(t.Least, togo); if (t.Least < 6 && togo > t.Least + 1) togo = 0; // (nearly done and growing again: done)
        double F = LaunchAutopilot.MaxThrust(v); v.Throttle = F <= 0 || angle > Lean ? 0 : Math.Clamp(Math.Min(togo * m / (F * .4), Hard * m / F), 0, 1);
        if (togo < 1 || t.Clock > t.Until || LaunchAutopilot.DvLeft(v) < 1) { v.Throttle = 0; t.Phase = 2; LandingAutopilot.Note($"burnt back in {t.Clock:0} s, {LaunchAutopilot.DvLeft(v):0} m/s left"); Middle(v); LandingAutopilot.ComeDown(v); }
    }
    static List<VesselPhysics.EngineCell> Middle(List<VesselPhysics.EngineCell> all, double x, double z, double weight) { var mid = all.Where(e => e.Dir.Y > .5 && Math.Abs(e.At.X - x) < .3 && Math.Abs(e.At.Z - z) < .3).ToList(); return mid.Count > 0 && mid.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)) >= weight * 2.5 ? mid : all; }
    /// <summary>It lands on the engine in its middle, if it has one that holds it up well: all of them would throw it back up, nearly empty as it is.</summary>
    static void Middle(Vessel v)
    {
        var inf = VesselPhysics.Get(v); double w = v.Mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM)); var mid = Middle(inf.Main, inf.Main.Average(e => e.At.X), inf.Main.Average(e => e.At.Z), w); if (mid.Count == inf.Main.Count) return;
        foreach (var e in inf.Main) if (!mid.Contains(e)) v.Engines.Remove(e.Key); LandingAutopilot.Note($"it lands on {mid.Count} of its {inf.Main.Count} engines, {mid.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)) / w:0.0} times its weight");
    }
    /// <summary>The longest step they may be ticked with (s).</summary>
    internal static double MaxDt { get { double d = double.PositiveInfinity; foreach (var t in Trips) d = Math.Min(d, t.Phase < 2 ? .1 : LandingAutopilot.With(t.Flight, () => LandingAutopilot.MaxDtNow)); return d; } }
    static string Doing(Trip t) => t.Phase == 0 ? "TURNING ROUND" : t.Phase == 1 ? "BURNING BACK" : t.Flight.Phase == LandingAutopilot.LandingBurn ? "LANDING" : M.Dot(t.V.Vel, t.V.Pos) > 0 ? "COASTING UP" : "COMING DOWN";
    static string High(Trip t) { double h = Math.Max(0, t.V.ToWorld(t.V.CoM).Len - t.Top.Len); return h < 1000 ? $"{h:0} M UP" : $"{h / 1000:0.0} KM UP"; }
    /// <summary>In one line what they do, the watched one in more words; or, on a rocket flown by hand, how long it may still burn them if they are to fly home.</summary>
    public static string HudLine()
    {
        if (Trips.Count == 0) return Pilot.Seated && LaunchAutopilot.V != Pilot.V && left is { } s ? s > 0 ? $"\nBOOSTERS CAN FLY HOME IF LET GO WITHIN {FlightData.Time(s)} ({Keybinds.Name("stage")})" : $"\nLET THE BOOSTERS GO NOW TO FLY HOME ({Keybinds.Name("stage")})" : null;
        if (watch != null) foreach (var t in Trips) if (t.V == watch) return $"\n{t.Name.ToUpperInvariant()}: {Doing(t)}, {High(t)}, {t.V.Vel.Len:0} M/S ({Keybinds.Name("view")}: NEXT)";
        return "\nBOOSTERS FLYING HOME: " + string.Join(", ", Trips.GroupBy(Doing).Select(g => $"{g.Count()} {g.Key} {High(g.First())}")) + (Pilot.Seated ? $" ({Keybinds.Name("view")}: WATCH)" : "");
    }
    /// <summary>On the player's rocket, flown by hand: for how long it may still burn its boosters before what is left is what they need to fly home (s; null: it has none that burn and could).</summary>
    static double? left; static double leftAt;
    static void Hand(double dt)
    {
        leftAt += dt; if (leftAt < .5) return; leftAt = 0; left = null; if (!Pilot.Seated || EngineGroups.Auto(Pilot.V) || Pilot.V.Asleep) return; var v = Pilot.V; if (SideBoosters.Of(v) is not { } set) return;
        foreach (var b in set.Boosters) if (b.Engines.Any(e => v.Engines.Contains(e.Key) && !e.Out) && Wanted(v, set, b) && From(v) != null) { if (Turning.OverGround(v).Len < 20) return; bool now = Due(v, set, b); double s = now ? 0 : (b.Facts.Kg - b.Keep) / (b.Facts.Flow + b.Gives); if (b.Keep > 0) left = Math.Min(left ?? 1e9, s); }
    }

    // ---------- the world's file ----------
    public static JsonArray Save() => Trips.Count == 0 ? null : new JsonArray(Trips.Select(t => (JsonNode)new JsonObject { ["vessel"] = t.V.Id, ["top"] = new JsonArray(t.Top.X, t.Top.Y, t.Top.Z), ["phase"] = t.Phase }).ToArray());
    public static void Load(JsonNode n)
    {
        Trips.Clear(); Done.Clear(); fromWas = new V3(); places.Clear(); search = null; watch = null; left = null; if (n is not JsonArray a) return; foreach (var o in a.OfType<JsonObject>()) if (Vessels.ById((int)o["vessel"]) is { } v && o["top"] is JsonArray p && Begin(v, new V3((double)p[0], (double)p[1], (double)p[2])) && (int)o["phase"] == 2) { var t = Trips[^1]; t.Phase = 2; LandingAutopilot.With(t.Flight, () => { Middle(v); LandingAutopilot.ComeDown(v); return 0; }); } // (planned again from where it is)
    }
}
