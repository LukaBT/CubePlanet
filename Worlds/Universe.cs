namespace CubePlanet;

/// <summary>Where a body is: universe, star (<see cref="Universe.Sun"/>: the real Sun), planet (1 the innermost), moon (0: the planet itself).</summary>
public sealed record Place(int Universe, long Star, int Planet, int Moon = 0)
{
    public string Text => $"{Universe}:{(Star == CubePlanet.Universe.Sun ? "sun" : Star.ToString())}:{Planet}{(Moon > 0 ? $":{Moon}" : "")}";
    /// <summary>"414:0:2", "414:sun:3:1"; null when it is none.</summary>
    public static Place Parse(string s)
    {
        var p = s?.Split(':'); if (p == null || p.Length is < 3 or > 4 || !int.TryParse(p[0], out int u) || !CubePlanet.Universe.StarNumber(p[1], out long st) || !int.TryParse(p[2], out int n) || n < (p.Length == 3 ? 0 : 1)) return null; // (planet 0: the star itself)
        int m = 0; return p.Length == 4 && (!int.TryParse(p[3], out m) || m < 1) ? null : new(u, st, n, m);
    }
}

/// <summary>What a moon is in the game, by its radius there. Round: its own gravity pulled it into a ball (200 km life-size, as Mimas). Lumpy:
/// too small for that, still big enough for the planets' round chunks. Rock: smaller, a loose rock of plain cubes.</summary>
public enum MoonShape { Round, Lumpy, Rock }

/// <summary>A moon's way round its planet (life-size km, how oval, degrees to its planet's equator). It always turns the same side to its planet, the
/// one round latitude 0, longitude 0: its day is its month.</summary>
public sealed record Orbit(PlanetDef Planet, double Km, double Oval, double Tilt)
{
    /// <summary>Once round (s, life-size).</summary>
    public static double Month(double km, double planetMass) => 2 * Math.PI * Math.Sqrt(km * km * km / (398600.4 * planetMass));
    public double GameKm => Km / Planet.Scale;
    public double GameMonth => Month(Km, Planet.Mass) / Math.Sqrt(Planet.Scale);
    public System.Text.Json.Nodes.JsonObject Save() => new() { ["planet"] = Planet.Save(), ["km"] = Km, ["oval"] = Oval, ["tilt"] = Tilt };
    public static Orbit Load(System.Text.Json.Nodes.JsonNode j) => j is System.Text.Json.Nodes.JsonObject ? new(PlanetDef.Load(j["planet"]), (double)j["km"], (double)j["oval"], (double)j["tilt"]) : null;
}

/// <summary>
/// The universe from one number. Seeds come in a chain: the universe's gives each star its own, a star's each of its planets, a planet's each of its
/// moons, and every seed is asked for each thing apart (<see cref="Topic"/>), so that a later rule for moons, say, moves no planet.
/// <para><b>Stars</b> have numbers from 0 up and all of them exist. Space is cut into cubes of <see cref="Cube"/> light years with <see cref="PerCube"/>
/// stars each (as many as round the Sun: 0.14 in a cubic parsec); the cubes are numbered outward from the one in the middle, so a star's number tells
/// where it is and a place which stars are near it, with no list of them anywhere. Star 0 is home, in the middle: its seed is drawn again, always in
/// the same order, until it has a planet fit to begin on.</para>
/// <para><b>The Sun</b> with its planets and moons as they are is no star of these: it is asked for by name ("earth", "universe:sun:3").</para>
/// Masses, distances, water and air are drawn the way they are found: many small stars, few big; planets each some 1.4 to 2.1 times as far out
/// as the last; rock inside the snow line, ice and giants beyond it. Rules change with a new number (<see cref="PlanetDef.RulesNow"/>).
/// </summary>
public static class Universe
{
    public const long Sun = -1, MaxStar = 1_000_000_000_000_000; public const double Cube = 10; public const int PerCube = 4;

    /// <summary>What a seed is asked for. Never renumber; a new use gets a new number.</summary>
    enum Topic : ulong { Star = 11, Planet, Moon, Again, What, Orbits, Where, Ground, Family }
    struct Rng
    {
        ulong s;
        public Rng(ulong a, ulong b, ulong c) { s = a * 0x9E3779B97F4A7C15UL ^ (b + 0x632BE59BD9B4E019UL) * 0xC2B2AE3D27D4EB4FUL ^ (c + 0x8CB92BA72F3D8DD7UL) * 0x165667B19E3779F9UL; Next(); Next(); }
        public Rng(ulong seed, Topic t) : this(seed, (ulong)t, 0) { }
        public ulong Next() { s += 0x9E3779B97F4A7C15UL; ulong z = s; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9UL; z = (z ^ z >> 27) * 0x94D049BB133111EBUL; return z ^ z >> 31; }
        public double U() => (Next() >> 11) * (1.0 / (1UL << 53)); public double In(double a, double b) => a + (b - a) * U(); public double N() => Math.Sqrt(-2 * Math.Log(1 - U())) * Math.Cos(2 * Math.PI * U());
        /// <summary>Between a and b, as often in each doubling.</summary>
        public double Log(double a, double b) => Math.Exp(In(Math.Log(a), Math.Log(b)));
    }

    static ulong Child(ulong seed, Topic t, long n) => new Rng(seed, (ulong)t, unchecked((ulong)n)).Next();
    static int Ground(ulong seed) { int s = (int)(new Rng(seed, Topic.Ground).Next() >> 33); return s == 0 ? 1 : s; }
    static ulong Number(int universe, long star) => Child((uint)universe, Topic.Star, star);
    static ulong StarSeed(int universe, long star)
    {
        ulong s = Number(universe, star); if (star != 0) return s;
        for (int again = 0; again < 100000; again++) { ulong t = again == 0 ? s : Child(s, Topic.Again, again); if (Best(Family(t, universe, 0)) > 0) return t; }
        return s;
    }

    // ---------- stars: what they are, where they are
    public static Star StarOf(int universe, long star) => star == Sun ? new(1, 4.6) : MakeStar(StarSeed(universe, star));
    static Star MakeStar(ulong seed)
    {
        var r = new Rng(seed, Topic.What); double m = Math.Clamp(Math.Exp(-.55 + .62 * r.N()), .12, 4); var one = new Star(m, 1); return one with { Age = r.In(.1, .92) * Math.Min(one.Life, 12) };
    }
    /// <summary>"0", "17", "sun".</summary>
    public static bool StarNumber(string s, out long star) { if (s.Equals("sun", StringComparison.OrdinalIgnoreCase)) { star = Sun; return true; } return long.TryParse(s, out star) && star is >= 0 and <= MaxStar; }
    /// <summary>Where a star is, in light years from star 0 (life-size). By its number, not by what it is.</summary>
    public static V3 Where(int universe, long star)
    {
        if (star <= 0) return new(); var (x, y, z) = CubeOf(star / PerCube); var r = new Rng(Number(universe, star), Topic.Where); return new((x - .5 + r.U()) * Cube, (y - .5 + r.U()) * Cube, (z - .5 + r.U()) * Cube);
    }
    /// <summary>The stars within so many light years of a place, the nearest first.</summary>
    public static List<(long star, double ly)> Near(int universe, V3 at, double ly)
    {
        static int C(double v) => (int)Math.Floor(v / Cube + .5); var l = new List<(long star, double ly)>();
        for (int x = C(at.X - ly); x <= C(at.X + ly); x++) for (int y = C(at.Y - ly); y <= C(at.Y + ly); y++) for (int z = C(at.Z - ly); z <= C(at.Z + ly); z++)
                    for (int k = 0; k < PerCube; k++) { long n = CubeNumber(x, y, z) * PerCube + k; double d = (Where(universe, n) - at).Len; if (d <= ly) l.Add((n, d)); }
        l.Sort((a, b) => a.ly.CompareTo(b.ly)); return l;
    }
    /// <summary>The cubes of space in order: the one in the middle, then shell after shell round it. In the shell h cubes out (n = 2h + 1 wide): its two
    /// sides across x, then for each x between them the ring round it.</summary>
    internal static long CubeNumber(int x, int y, int z)
    {
        long h = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))); if (h == 0) return 0; long n = 2 * h + 1, m = 2 * h, first = (n - 2) * (n - 2) * (n - 2);
        if (x == -h) return first + (y + h) * n + z + h; if (x == h) return first + n * n + (y + h) * n + z + h;
        return first + 2 * n * n + (x + h - 1) * 4 * m + (y == -h && z < h ? z + h : z == h && y < h ? m + y + h : y == h && z > -h ? 2 * m + h - z : 3 * m + h - y);
    }
    internal static (int x, int y, int z) CubeOf(long c)
    {
        if (c == 0) return (0, 0, 0); long h = Math.Max(1, (long)((Math.Cbrt(c) + 1) / 2) - 1); while ((2 * h + 1) * (2 * h + 1) * (2 * h + 1) <= c) h++;
        long n = 2 * h + 1, m = 2 * h; c -= (n - 2) * (n - 2) * (n - 2);
        if (c < n * n) return ((int)-h, (int)(c / n - h), (int)(c % n - h)); c -= n * n; if (c < n * n) return ((int)h, (int)(c / n - h), (int)(c % n - h)); c -= n * n;
        int x = (int)(c / (4 * m) - h + 1); c %= 4 * m; long i = c % m;
        return (c / m) switch { 0 => (x, (int)-h, (int)(i - h)), 1 => (x, (int)(i - h), (int)h), 2 => (x, (int)h, (int)(h - i)), _ => (x, (int)(h - i), (int)-h) };
    }

    // ---------- planets
    /// <summary>The planets of a star (1 is the innermost).</summary>
    public static List<PlanetDef> Planets(int universe, long star) => star == Sun ? SunPlanets.Select((p, i) => p with { At = new(universe, Sun, i + 1), Seed = SunSeed(universe, i + 1) }).ToList() : Family(StarSeed(universe, star), universe, star);
    static List<PlanetDef> Family(ulong seed, int universe, long star)
    {
        var l = new List<PlanetDef>(); var st = MakeStar(seed); var r = new Rng(seed, Topic.Orbits); int n = 2 + (int)(r.U() * r.U() * 10) + (r.U() < .5 ? 1 : 0); double lit = Math.Sqrt(st.Light), a = r.In(.18, .55) * Math.Pow(st.Mass, .5);
        for (int i = 1; i <= n; i++) { l.Add(MakePlanet(Child(seed, Topic.Planet, i), new(universe, star, i), st, a, lit)); a *= r.In(1.4, 2.1); }
        return l;
    }
    /// <summary>Beyond this (x the distance at which sunlight is Earth's) water is ice, and worlds are made of it. Within Locked a body keeps one side to its star.</summary>
    const double Snow = 2.7, Locked = .3;
    static PlanetDef MakePlanet(ulong seed, Place at, Star st, double a, double lit)
    {
        var r = new Rng(seed, Topic.What); double u = r.U(), mass, iron = Math.Clamp(.33 + .1 * r.N(), .05, .75), water, air; PlanetKind k;
        if (a > Snow * lit) { k = u < .45 ? PlanetKind.Gas : u < .85 ? PlanetKind.Ice : PlanetKind.Rock; mass = k == PlanetKind.Gas ? r.Log(12, 900) : Math.Clamp(Math.Exp(-2.6 + 1.3 * r.N()), .004, 5); }
        else { k = u < .05 ? PlanetKind.Gas : u < .15 && a > .7 * lit ? PlanetKind.Water : PlanetKind.Rock; mass = k == PlanetKind.Gas ? r.Log(12, 400) : Math.Clamp(Math.Exp(-.35 + .9 * r.N()), .02, 8); }
        // water comes from beyond the snow line: the nearer to it the more
        water = k == PlanetKind.Gas ? 0 : k == PlanetKind.Water ? r.In(4, 12) : k == PlanetKind.Ice ? r.In(0, .5) * mass : mass * Math.Exp(1.1 * r.N() + 1.4 * Math.Log(Math.Max(.05, a / lit)));
        if (water < .02) water = 0; air = k == PlanetKind.Gas ? 0 : mass * Math.Exp(.05 + 1.2 * r.N()) * (mass < .25 ? .06 : 1);
        double day = Math.Clamp(Math.Exp(3.1 + .7 * r.N()), 4, 900); if (a < Locked * lit) day = 24 * 365.256 * Math.Sqrt(a * a * a / st.Mass); // (turned once an orbit)
        return new PlanetDef { At = at, Name = at.Text.Replace(':', '-'), Star = st, Distance = a, Oval = Math.Min(.35, Math.Abs(.06 * r.N())), Kind = k, Mass = mass, Iron = iron, Water = water, Air = air, Day = day, Tilt = Math.Min(175, Math.Abs(26 * r.N())), Seed = Ground(seed) };
    }
    /// <summary>A planet to begin on: alive, with land and sea, warm, no heavier or lighter than legs can take, and air to breathe (also some way up its hills).</summary>
    static bool Fit(PlanetDef p) => p.Life && p.Sea is > .3 and < .9 && p.Gravity is > 6 and < 13 && p.Temp is > 278 and < 298 && p.Bar * .21 > Breathing.LowO2 * 1.15 && p.Bar < 2.5;
    /// <summary>The planet of these most like Earth that is fit to begin on (0: none is).</summary>
    static int Best(List<PlanetDef> l) { int b = 0; for (int i = 0; i < l.Count; i++) if (Fit(l[i]) && (b == 0 || l[i].Unlike < l[b - 1].Unlike)) b = i + 1; return b; }
    /// <summary>Where a universe begins: the planet of star 0 most like Earth.</summary>
    public static PlanetDef Home(int universe) => MostHabitable(universe, 0);
    /// <summary>The planet of a star that is best to live on: the one most like Earth of those fit to begin on; where none is, the one most like Earth with ground (null: giants only).</summary>
    public static PlanetDef MostHabitable(int universe, long star) { var l = Planets(universe, star); int b = Best(l); return b > 0 ? l[b - 1] : l.Where(p => !p.NoGround).MinBy(p => p.Unlike); }
    /// <summary>Is it fit to begin on?</summary>
    public static bool Habitable(PlanetDef p) => !p.IsMoon && Fit(p);

    // ---------- moons
    /// <summary>A planet's moons, the nearest first. They stay between where its tides would tear them apart and where its star's pull would take them
    /// (a third of the way to the edge of its own). Giants made theirs from the disc round them: up to five big ones, each 3 to 200 millionths of
    /// their planet. A rock planet has a big one only if something hit it hard. Small ones were caught, or are crumbs close in.</summary>
    public static List<PlanetDef> Moons(PlanetDef p)
    {
        var l = new List<PlanetDef>(); if (p.At == null || p.IsMoon) return l; if (p.At.Star == Sun) return SunMoons(p);
        double lit = Math.Sqrt(p.Star.Light), rp = p.RadiusE * PlanetDef.EarthKm, hill = p.Distance * 149.598e6 * (1 - p.Oval) * Math.Cbrt(p.Mass / (3 * p.Star.Mass * 332946)), far = .33 * hill;
        bool gas = p.Kind == PlanetKind.Gas, icy = p.Distance > Snow * lit; double near = (gas ? 2.3 : 2.9) * rp;
        if (p.Distance < Locked * lit || far < near * 1.3) return l; // (one that keeps a side to its star has lost its moons to the tides)
        ulong seed = Child(StarSeed(p.At.Universe, p.At.Star), Topic.Planet, p.At.Planet); var r = new Rng(seed, Topic.Family); var f = new List<(double km, double mass, PlanetKind kind, double oval, double tilt)>();
        void Small(double lo, double hi, double km, double oval, double tilt) { var k = icy ? PlanetKind.Ice : PlanetKind.Rock; double mass = PlanetDef.MassOf(r.Log(lo, hi), k, .3); if (km * (1 - oval) > near * .97) f.Add((km, mass, k, oval, tilt)); } // (one whose orbit dips too near is torn apart)
        if (gas)
        {
            int n = 1 + (int)(r.U() * 5); double km = near * r.In(1.7, 3.4);
            for (int i = 0; i < n && km < far; i++) { f.Add((km, Math.Min(.15, p.Mass * r.Log(3e-6, 2e-4)), icy && r.U() < .7 ? PlanetKind.Ice : PlanetKind.Rock, Math.Abs(.01 * r.N()), Math.Abs(.6 * r.N()))); km *= r.In(1.45, 2.2); }
            n = (int)(r.U() * 4); for (int i = 0; i < n; i++) Small(8, 110, near * r.In(1, 1.5), Math.Abs(.005 * r.N()), Math.Abs(.4 * r.N()));
            n = (int)(r.U() * 4); for (int i = 0; i < n; i++) Small(1.5, 100, hill * r.In(.08, .25), r.In(.05, .45), r.In(5, 175));
        }
        else
        {
            if (p.Mass > .05 && r.U() < .3) { double km = rp * r.Log(12, 70), m = p.Mass * r.Log(.001, .03); if (km < far) f.Add((km, m, p.Kind == PlanetKind.Ice ? PlanetKind.Ice : PlanetKind.Rock, Math.Abs(.04 * r.N()), Math.Abs(5 * r.N()))); }
            for (int i = 0; i < 2 && r.U() < .35; i++) { double km = rp * r.Log(2.95, 11); if (km < far) Small(1.5, 25, km, Math.Abs(.01 * r.N()), Math.Abs(2 * r.N())); }
        }
        // too near each other: the lighter one was thrown out
        f.Sort((a, b) => a.km.CompareTo(b.km));
        for (int i = 1; i < f.Count;) if (f[i].km * (1 - f[i].oval) < f[i - 1].km * (1 + f[i - 1].oval) * 1.12) { f.RemoveAt(f[i].mass > f[i - 1].mass ? i - 1 : i); i = Math.Max(1, i - 1); } else i++;
        for (int i = 0; i < f.Count; i++)
        {
            var (km, mass, kind, oval, tilt) = f[i]; var at = p.At with { Moon = i + 1 }; ulong own = Child(seed, Topic.Moon, i + 1); var q = new Rng(own, Topic.What); bool big = mass > .004;
            double iron = kind == PlanetKind.Ice || !big ? .3 : q.In(.04, .33), water = !big ? 0 : kind == PlanetKind.Ice ? q.In(0, .5) * mass : mass * Math.Exp(1.1 * q.N() + 1.4 * Math.Log(Math.Max(.05, p.Distance / lit))), air = big && q.U() < .4 ? mass / .0225 * Math.Exp(.3 + .8 * q.N()) : 0; if (water < .02) water = 0;
            l.Add(p with { At = at, Round = new(p, km, oval, tilt), Name = at.Text.Replace(':', '-'), Kind = kind, Mass = mass, Iron = iron, Water = water, Air = air, Day = Orbit.Month(km, p.Mass) / 3600, Tilt = tilt, Seed = Ground(own) });
        }
        return l;
    }

    // ---------- the Sun's, as they are
    static readonly PlanetDef[] SunPlanets =
    {
        new() { Name = "Mercury", Distance = .387, Oval = .2056, Mass = .0553, Iron = .7, Water = 0, Air = 0, Day = 4222.6, Tilt = .03 },
        new() { Name = "Venus", Distance = .723, Oval = .0068, Mass = .815, Iron = .31, Water = 0, Air = 92, Day = 2802, Tilt = 177.4 },
        new(),
        new() { Name = "Mars", Distance = 1.524, Oval = .0934, Mass = .1074, Iron = .24, Water = .001, Air = .006, Day = 24.66, Tilt = 25.19 },
        new() { Name = "Jupiter", Distance = 5.203, Oval = .0489, Kind = PlanetKind.Gas, Mass = 317.8, Water = 0, Air = 0, Day = 9.93, Tilt = 3.13 },
        new() { Name = "Saturn", Distance = 9.537, Oval = .0565, Kind = PlanetKind.Gas, Mass = 95.2, Water = 0, Air = 0, Day = 10.66, Tilt = 26.73 },
        new() { Name = "Uranus", Distance = 19.19, Oval = .0457, Kind = PlanetKind.Gas, Mass = 14.5, Water = 0, Air = 0, Day = 17.24, Tilt = 97.77 },
        new() { Name = "Neptune", Distance = 30.07, Oval = .0113, Kind = PlanetKind.Gas, Mass = 17.1, Water = 0, Air = 0, Day = 16.11, Tilt = 28.32 },
    };
    /// <summary>The bigger moons and Mars's two: mass in Earths or, for the small ones (0), the radius in km (as heavy as that much rock or ice).</summary>
    static readonly (int planet, string name, double mass, double radius, PlanetKind kind, double iron, double air, double km, double oval, double tilt)[] SunMoonList =
    {
        (3, "Moon", .0123, 0, PlanetKind.Rock, .05, 0, 384400, .0549, 5.1),
        (4, "Phobos", 0, 11.3, PlanetKind.Rock, .2, 0, 9376, .0151, 1.1),
        (4, "Deimos", 0, 6.2, PlanetKind.Rock, .2, 0, 23463, .0002, 1.8),
        (5, "Io", .015, 0, PlanetKind.Rock, .33, 0, 421800, .0041, .04),
        (5, "Europa", .008, 0, PlanetKind.Rock, .1, 0, 671100, .009, .47),
        (5, "Ganymede", .0248, 0, PlanetKind.Ice, .3, 0, 1070400, .0013, .2),
        (5, "Callisto", .018, 0, PlanetKind.Ice, .3, 0, 1882700, .0074, .19),
        (6, "Mimas", 0, 198, PlanetKind.Ice, .3, 0, 185500, .0196, 1.6),
        (6, "Enceladus", 0, 252, PlanetKind.Ice, .3, 0, 238000, .0047, .01),
        (6, "Tethys", 0, 531, PlanetKind.Ice, .3, 0, 294700, .0001, 1.1),
        (6, "Dione", 0, 561, PlanetKind.Ice, .3, 0, 377400, .0022, .02),
        (6, "Rhea", 0, 764, PlanetKind.Ice, .3, 0, 527100, .001, .35),
        (6, "Titan", .0225, 0, PlanetKind.Ice, .3, 1.45, 1221900, .0288, .33),
        (6, "Iapetus", 0, 734, PlanetKind.Ice, .3, 0, 3560800, .0283, 15.5),
        (7, "Miranda", 0, 236, PlanetKind.Ice, .3, 0, 129900, .0013, 4.2),
        (7, "Ariel", 0, 579, PlanetKind.Ice, .3, 0, 190900, .0012, .04),
        (7, "Umbriel", 0, 585, PlanetKind.Ice, .3, 0, 266000, .0039, .13),
        (7, "Titania", 0, 789, PlanetKind.Ice, .3, 0, 436300, .0011, .08),
        (7, "Oberon", 0, 761, PlanetKind.Ice, .3, 0, 583500, .0014, .07),
        (8, "Proteus", 0, 210, PlanetKind.Ice, .3, 0, 117600, .0005, .08),
        (8, "Triton", .00358, 0, PlanetKind.Ice, .3, 0, 354800, 0, 157),
        (8, "Nereid", 0, 170, PlanetKind.Ice, .3, 0, 5513800, .751, 7),
    };
    static List<PlanetDef> SunMoons(PlanetDef p) => SunMoonList.Where(m => m.planet == p.At.Planet).Select((m, i) => p with { At = p.At with { Moon = i + 1 }, Round = new(p, m.km, m.oval, m.tilt), Name = m.name, Kind = m.kind, Mass = m.mass > 0 ? m.mass : PlanetDef.MassOf(m.radius, m.kind, m.iron), Iron = m.iron, Water = 0, Air = m.air,
        Day = Orbit.Month(m.km, p.Mass) / 3600, Tilt = m.tilt, Seed = Ground(Child((uint)p.At.Universe, Topic.Moon, p.At.Planet * 100 + i)) }).ToList();
    /// <summary>Where one of the Sun's planets is, by its name (null: none of them).</summary>
    public static Place RealPlace(string name) { int i = Array.FindIndex(SunPlanets, q => q.Name == name); return i < 0 ? null : new(1, Sun, i + 1); }
    /// <summary>The seed of the ground of one of the Sun's planets.</summary>
    static int SunSeed(int universe, int planet) { var r = new Rng((uint)universe, 0, (uint)planet + 1000u); int s = (int)(r.Next() >> 33); return s == 0 ? 1 : s; }
    /// <summary>A universe whose Earth has this ground seed (0: none has).</summary>
    public static int WithEarthSeed(int seed)
    {
        long best = long.MaxValue; Parallel.For(1L, 1L << 31, (u, st) => { if (u >= Volatile.Read(ref best)) { st.Break(); return; } if (SunSeed((int)u, 3) != seed) return; long was; do { was = Volatile.Read(ref best); if (u >= was) return; } while (Interlocked.CompareExchange(ref best, u, was) != was); st.Break(); }); return best == long.MaxValue ? 0 : (int)best;
    }

    // ---------- by what is typed
    const string How = "a name (earth, mars, moon), a universe's number (its home) or universe:star:planet(:moon)";
    /// <summary>"earth", "mars" ...; "414": that universe's home; "414:1:2" or "414:1:2:1": universe, star ("sun": the real one), planet, moon. Null when there is none (why).</summary>
    public static PlanetDef Find(string what, out string why)
    {
        why = null; what = what.Trim(); var p = what.Split(':'); bool Is(string name) => name.Equals(what, StringComparison.OrdinalIgnoreCase); if (p.Length == 1 && int.TryParse(what, out int home)) return Home(home);
        if (p.Length == 1)
        {   // (by its name, with whatever seed is typed for it: in no universe)
            var s = Planets(1, Sun).SelectMany(q => Moons(q).Prepend(q)).FirstOrDefault(q => Is(q.Name)); if (s != null) return s with { At = null }; why = $"no planet or moon '{what}': give {How}"; return null;
        }
        if (!int.TryParse(p[0], out int u) || !StarNumber(p[1], out long st)) { why = $"give {How}"; return null; }
        var l = Planets(u, st); if (p.Length == 2 || p.Length == 3 && p[2] == "") { why = $"star {p[1]} of universe {u} has {l.Count} planets: add :1 to :{l.Count}"; return null; }
        if (Place.Parse(what) is not { Planet: > 0 } at) { why = $"give {How}"; return null; } if (at.Planet > l.Count) { why = $"star {p[1]} of universe {u} has {l.Count} planets"; return null; }
        var pl = l[at.Planet - 1]; if (at.Moon == 0) return pl; var moons = Moons(pl); if (at.Moon <= moons.Count && moons[at.Moon - 1].Shape != MoonShape.Rock) return moons[at.Moon - 1]; why = at.Moon > moons.Count ? $"that planet has {(moons.Count == 0 ? "no moons" : $"{moons.Count} moon{(moons.Count == 1 ? "" : "s")}")}" : "too small for a world yet. " + moons[at.Moon - 1].Text; return null;
    }
}
