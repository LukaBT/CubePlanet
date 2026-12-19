using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>What a planet is mostly made of. Gas: a giant, with no ground to stand on.</summary>
public enum PlanetKind { Rock, Water, Ice, Gas }
/// <summary>What a planet looks like: follows from its values (<see cref="PlanetDef.Look"/>), never chosen.</summary>
public enum PlanetLook { Temperate, Frozen, Desert, Hothouse, Lava, Barren, Gas }

/// <summary>A star on the main sequence, from its mass (Suns) and age (billions of years).</summary>
public sealed record Star(double Mass, double Age)
{
    /// <summary>Light given off by a star of mass m in the middle of its life (Suns): about m^4.</summary>
    static double Main(double m) => m < .43 ? .23 * Math.Pow(m, 2.3) : m < 2 ? Math.Pow(m, 4) : 1.4 * Math.Pow(m, 3.5);
    /// <summary>How long it lives (billions of years): its fuel over how fast it burns it.</summary>
    public double Life => 10 * Mass / Main(Mass);
    /// <summary>Light (Suns): it grows by some 60 % over its life (the Sun, 4.6 of 10 billion years old: 1).</summary>
    public double Light => Main(Mass) * (.72 + .28 / .46 * Math.Min(1, Age / Life));
    public double Radius => Math.Pow(Mass, Mass < 1 ? .8 : .57);
    /// <summary>Its surface's temperature (K): what its colour follows.</summary>
    public double Heat => 5772 * Math.Pow(Light / (Radius * Radius), .25);
}

/// <summary>
/// A planet: the values that decide everything about it, in life-size units (Earths, AU, bar, hours), and what follows from them. The inputs:
/// its star (mass, age), its orbit (distance, how oval), what it is made of (kind, iron share), its mass, how much water and air it came to
/// have, its day, its tilt, and a seed for where things are on it. Everything else is worked out: radius, gravity, sunlight, temperature,
/// pressure, sea, whether its crust moves in plates, how high its mountains get, its craters, its look.
/// <para><b>Scale.</b> The game's universe is <see cref="Scale"/> times smaller (21.2367: Earth's 6,371 km are 300 km), with gravity, temperature and
/// sunlight as they are. For that a length is 1 / s, a mass 1 / s^2, a time 1 / sqrt(s) and a star's power 1 / s^2 of the real one: orbits, years
/// and flights stay in step with each other.</para>
/// <para><b>Heights</b> are 1 / sqrt(s), not 1 / s. Mountains are crust pushed together: their cross-section (height x width, as steep as rock
/// stands whatever the size) is how far the plates moved x how thick the crust is. The way moved goes with the planet's radius; the crust's
/// thickness doesn't (it ends where pressure and heat are the same: at the same depth under the same gravity). So the height goes with
/// sqrt(radius / gravity), and never over what rock bears (1 / gravity). Earth's 8,849 m give 1,920 m on 300 km; unscaled the rule gives
/// Venus 9.1 km (Maxwell Montes: 11), the Moon 11.4 (10.8).</para>
/// </summary>
public sealed record PlanetDef
{
    public const double EarthKm = 6371, EarthSun = 1361, Everest = 8849, Game = 6371.0 / 300;
    // ---------- what decides it
    public string Name { get; init; } = "Earth";
    public Star Star { get; init; } = new(1, 4.6);
    public double Distance { get; init; } = 1;
    public double Oval { get; init; } = .0167;
    public PlanetKind Kind { get; init; } = PlanetKind.Rock;
    /// <summary>Earths; the share of iron (its core); Earth's oceans; bar, if it can keep it; hours; degrees.</summary>
    public double Mass { get; init; } = 1;
    public double Iron { get; init; } = .33;
    public double Water { get; init; } = 1;
    public double Air { get; init; } = 1.01325;
    public double Day { get; init; } = 23.934;
    public double Tilt { get; init; } = 23.44;
    public int Seed { get; init; } = 1337;
    public double Scale { get; init; } = Game;

    // ---------- what follows
    /// <summary>Radius (Earths): rock and iron by how much of each (Zeng 2016), water and ice are lighter.</summary>
    public double RadiusE => Kind == PlanetKind.Gas ? Mass < 120 ? 1.1 * Math.Pow(Mass, .48) : 11.2 * Math.Pow(Mass / 318, -.02) : (1.0693 - .21 * Iron) * Math.Pow(Mass, .27) * (Kind == PlanetKind.Water ? 1.2 : Kind == PlanetKind.Ice ? 1.32 : 1);
    public double Gravity => PlanetBody.G0 * Mass / (RadiusE * RadiusE);
    /// <summary>The escape speed, life-size (km/s).</summary>
    public double Escape => 11.186 * Math.Sqrt(Mass / RadiusE);
    /// <summary>Sunlight over its orbit (W/m^2 straight on).</summary>
    public double Sunlight => EarthSun * Star.Light / (Distance * Distance) / Math.Sqrt(1 - Oval * Oval);
    /// <summary>Does it keep its air? Sunlight and the star's wind strip it unless its gravity holds it: light over escape speed^4 (the "cosmic
    /// shoreline": Mercury 13 and the Moon 19 lost theirs, Mars 0.4, Venus 0.1 and Titan 0.1 did not).</summary>
    public bool Holds => Kind != PlanetKind.Gas && Sunlight / EarthSun / Math.Pow(Escape / 5, 4) < 3;
    static double Bare(double sun, double albedo) => Math.Pow(sun * (1 - albedo) / (4 * 5.670374e-8), .25);
    double Warm(double albedo, double bar, double k) => Bare(Sunlight, albedo) + 34 * k * Math.Sqrt(bar);
    bool Wet => Holds && Water > .02 && Air > .02;
    /// <summary>Water and sunlight enough that the seas boil off, and with them in the air ever more: what became of Venus.</summary>
    bool Runaway => Wet && Warm(.306, Air, 1) > 273 + 55;
    /// <summary>Pressure at the surface (bar). With its seas boiled off, the carbon its rocks held is in the air too.</summary>
    public double Bar => !Holds ? 0 : Runaway ? Air + 90 * Math.Min(1, Water) : Air;
    public PlanetLook Look
    {
        get
        {
            if (Kind == PlanetKind.Gas) return PlanetLook.Gas; if (Bare(Sunlight, .12) > 1000) return PlanetLook.Lava; if (Bar < 1e-4) return PlanetLook.Barren;
            if (Runaway || Bar > 20) return PlanetLook.Hothouse; if (!Wet) return Kind == PlanetKind.Ice ? PlanetLook.Frozen : PlanetLook.Desert; return Warm(.306, Air, 1) < 273 - 8 ? PlanetLook.Frozen : PlanetLook.Temperate;
        }
    }
    /// <summary>The mean temperature at its sea's level (K): sunlight less what it throws back, and what its air holds in (Earth 288, Venus 737, Mars 210).</summary>
    public double Temp => Look switch { PlanetLook.Temperate => Warm(.306, Bar, 1), PlanetLook.Frozen => Warm(.45, Bar, .8), PlanetLook.Desert => Warm(.25, Bar, 1.6), PlanetLook.Hothouse => Warm(.76, Bar, 1.555), PlanetLook.Gas => Bare(Sunlight, .34), _ => Bare(Sunlight, .12) };
    /// <summary>How much of it is sea (frozen over or not): its water over its area.</summary>
    public double Sea => Look is PlanetLook.Temperate or PlanetLook.Frozen && Wet ? Math.Min(.985, 1 - Math.Exp(-1.2379 * Water / (RadiusE * RadiusE))) : 0;
    /// <summary>Plants and animals, and the oxygen they make: a mild planet with seas that had two billion years.</summary>
    public bool Life => Look == PlanetLook.Temperate && Star.Age > 2 && Bar is > .15 and < 8;
    /// <summary>Does its crust move in plates? It takes water to weaken it and inner heat to drive it: big enough, and not too old for its size.</summary>
    public bool Plates => Kind != PlanetKind.Gas && Water > .05 && Mass is > .25 and < 7 && Star.Age < 11 * Math.Pow(Mass, .6);
    /// <summary>Still hot enough inside for volcanoes (one that lost its heat has none).</summary>
    public bool Volcanic => Kind is PlanetKind.Rock or PlanetKind.Water && (Mass > .06 || Look == PlanetLook.Lava);
    /// <summary>The most that rock bears, life-size (m).</summary>
    public double Bears => 1.2 * Everest * PlanetBody.G0 / Gravity;
    /// <summary>The highest mountains pushed up, life-size (m): see the class. Without plates only the old highlands.</summary>
    public double Mountains => Math.Min(Bears, Everest * Math.Sqrt(RadiusE * PlanetBody.G0 / Gravity)) * (Plates ? 1 : .55);
    /// <summary>The highest volcanoes, life-size (m). With plates a volcano is carried off its source; without, it grows on over it to three quarters
    /// of what rock bears (Olympus Mons: 21.9 km).</summary>
    public double Volcanoes => !Volcanic ? 0 : Plates ? Mountains * .62 : Bears * .78;
    /// <summary>How cratered (0..1): nothing wears craters down without air, and plates and seas leave none.</summary>
    public double Craters => Plates || Look == PlanetLook.Lava ? 0 : Bar <= 0 ? 1 : Math.Clamp(.5 - Math.Log10(Math.Max(Bar, 1e-4) / .006) * .2, 0, .8);
    /// <summary>How much warmer the equator is than the poles (K): thick air evens it out, a quick spin keeps it apart, a big tilt warms the poles.</summary>
    public double Spread => 46 * Math.Clamp(Math.Pow(Math.Max(Bar, .003), -.28), .12, 1.9) * Math.Clamp(Math.Pow(23.934 / Day, .15), .5, 1.3) * Math.Max(.25, 1 - Math.Pow(Math.Min(Tilt, 180 - Tilt) / 54, 2) * .6) / .887;

    // ---------- in the game's units
    public double GameRadius => RadiusE * EarthKm * 1000 / Scale;
    /// <summary>A life-size height in the game's blocks: x 1 / sqrt(s).</summary>
    public double High => 1 / Math.Sqrt(Scale);
    public double GameDistanceKm => Distance * 149.598e6 / Scale;
    public double GameStarKm => Star.Radius * 695700 / Scale;
    /// <summary>Year and day (s of the game's clock running at life speed).</summary>
    public double GameYear => 365.256 * 86400 * Math.Sqrt(Math.Pow(Distance, 3) / Star.Mass) / Math.Sqrt(Scale);
    public double GameDay => Day * 3600 / Math.Sqrt(Scale);

    public bool IsEarth => this == new PlanetDef { Seed = Seed, Scale = Scale };
    /// <summary>Earth in a universe so many times smaller that its radius is this (blocks): 300,000 is the game's own.</summary>
    public static PlanetDef Earth(double radius, int seed) => new() { Seed = seed, Scale = EarthKm * 1000 / radius };

    public string Text => Kind == PlanetKind.Gas ? $"{Name}: gas giant, radius {GameRadius / 1000:N0} km, {Gravity:0.00} m/s2, no ground to stand on" : $"{Name}: {Look.ToString().ToLowerInvariant()} {Kind.ToString().ToLowerInvariant()} planet{(Life ? " with life" : "")}, radius {GameRadius / 1000:N0} km, {Gravity:0.00} m/s2, {Temp - 273.15:0} C, {(Bar < 1e-4 ? "no air" : Bar < .1 ? $"{Bar:0.000} bar" : $"{Bar:0.0} bar")}, {Sea * 100:0} % sea, mountains to {Mountains * High:N0} m";

    public JsonObject Save() => new()
    {
        ["name"] = Name, ["star_mass"] = Star.Mass, ["star_age"] = Star.Age, ["distance"] = Distance, ["oval"] = Oval, ["kind"] = Kind.ToString(), ["mass"] = Mass, ["iron"] = Iron, ["water"] = Water, ["air"] = Air,
        ["day"] = Day, ["tilt"] = Tilt, ["seed"] = Seed, ["scale"] = Scale,
    };
    public static PlanetDef Load(JsonNode j)
    {
        if (j is not JsonObject) return null; double D(string k) => (double)j[k];
        return new() { Name = (string)j["name"], Star = new(D("star_mass"), D("star_age")), Distance = D("distance"), Oval = D("oval"), Kind = Enum.Parse<PlanetKind>((string)j["kind"]), Mass = D("mass"), Iron = D("iron"), Water = D("water"), Air = D("air"),
                       Day = D("day"), Tilt = D("tilt"), Seed = (int)j["seed"], Scale = D("scale") };
    }
}

/// <summary>
/// The universe: from one seed, star n and its planets, each always the same. Star 0 is the Sun with its planets as they are: Earth is star 0,
/// planet 3 of every universe. Masses, distances, water and air are drawn the way they are found: many small stars, few big; planets each
/// some 1.4 to 2.1 times as far out as the last; rock inside the snow line, ice and giants beyond it.
/// </summary>
public static class Universe
{
    struct Rng { ulong s; public Rng(ulong a, ulong b, ulong c) { s = a * 0x9E3779B97F4A7C15UL ^ (b + 0x632BE59BD9B4E019UL) * 0xC2B2AE3D27D4EB4FUL ^ (c + 0x8CB92BA72F3D8DD7UL) * 0x165667B19E3779F9UL; Next(); Next(); }
        public ulong Next() { s += 0x9E3779B97F4A7C15UL; ulong z = s; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9UL; z = (z ^ z >> 27) * 0x94D049BB133111EBUL; return z ^ z >> 31; }
        public double U() => (Next() >> 11) * (1.0 / (1UL << 53)); public double In(double a, double b) => a + (b - a) * U(); public double N() => Math.Sqrt(-2 * Math.Log(1 - U())) * Math.Cos(2 * Math.PI * U()); }

    static readonly PlanetDef[] Sun =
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

    public static Star StarOf(int universe, int star) { if (star == 0) return new(1, 4.6); var r = new Rng((uint)universe, (uint)star, 0); return MakeStar(ref r); }
    static Star MakeStar(ref Rng r)
    {
        double m = Math.Clamp(Math.Exp(-.55 + .62 * r.N()), .12, 4); var one = new Star(m, 1); return one with { Age = r.In(.1, .92) * Math.Min(one.Life, 12) };
    }
    /// <summary>The planets of star n (1 is the innermost).</summary>
    public static List<PlanetDef> Planets(int universe, int star)
    {
        var l = new List<PlanetDef>(); if (star == 0) { for (int i = 0; i < Sun.Length; i++) l.Add(Sun[i] with { Seed = SeedOf(universe, 0, i + 1) }); return l; }
        var r = new Rng((uint)universe, (uint)star, 0); var st = MakeStar(ref r); int n = 2 + (int)(r.U() * r.U() * 10) + (r.U() < .5 ? 1 : 0); double lit = Math.Sqrt(st.Light), snow = 2.7 * lit, a = r.In(.18, .55) * Math.Pow(st.Mass, .5);
        for (int i = 1; i <= n; i++)
        {
            bool outer = a > snow; double u = r.U(), mass, iron = Math.Clamp(.33 + .1 * r.N(), .05, .75), water, air; PlanetKind k;
            if (outer) { k = u < .45 ? PlanetKind.Gas : u < .85 ? PlanetKind.Ice : PlanetKind.Rock; mass = k == PlanetKind.Gas ? Math.Exp(r.In(Math.Log(12), Math.Log(900))) : Math.Clamp(Math.Exp(-2.6 + 1.3 * r.N()), .004, 5); }
            else { k = u < .05 ? PlanetKind.Gas : u < .15 && a > .7 * lit ? PlanetKind.Water : PlanetKind.Rock; mass = k == PlanetKind.Gas ? Math.Exp(r.In(Math.Log(12), Math.Log(400))) : Math.Clamp(Math.Exp(-.35 + .9 * r.N()), .02, 8); }
            // water comes from beyond the snow line: the nearer to it the more
            water = k == PlanetKind.Gas ? 0 : k == PlanetKind.Water ? r.In(4, 12) : k == PlanetKind.Ice ? r.In(0, .5) * mass : mass * Math.Exp(1.1 * r.N() + 1.4 * Math.Log(Math.Max(.05, a / lit)));
            if (water < .02) water = 0; air = k == PlanetKind.Gas ? 0 : mass * Math.Exp(.05 + 1.2 * r.N()) * (mass < .25 ? .06 : 1);
            double day = Math.Clamp(Math.Exp(3.1 + .7 * r.N()), 4, 900); if (a < .3 * lit) day = 24 * 365.256 * Math.Sqrt(a * a * a / st.Mass); // (near its star: one side to it, turned once an orbit)
            l.Add(new PlanetDef { Name = $"{universe}-{star}-{i}", Star = st, Distance = a, Oval = Math.Min(.35, Math.Abs(.06 * r.N())), Kind = k, Mass = mass, Iron = iron, Water = water, Air = air, Day = day, Tilt = Math.Min(175, Math.Abs(26 * r.N())), Seed = SeedOf(universe, star, i) });
            a *= r.In(1.4, 2.1);
        }
        return l;
    }
    /// <summary>The seed of a planet's own ground, from the universe's and where it is.</summary>
    public static int SeedOf(int universe, int star, int planet) { var r = new Rng((uint)universe, (uint)star, (uint)planet + 1000u); int s = (int)(r.Next() >> 33); return s == 0 ? 1 : s; }
    /// <summary>A universe whose Earth has this ground seed (0: none has).</summary>
    public static int WithEarthSeed(int seed)
    {
        long best = long.MaxValue; Parallel.For(1L, 1L << 31, (u, st) => { if (u >= Volatile.Read(ref best)) { st.Break(); return; } if (SeedOf((int)u, 0, 3) != seed) return; long was; do { was = Volatile.Read(ref best); if (u >= was) return; } while (Interlocked.CompareExchange(ref best, u, was) != was); st.Break(); }); return best == long.MaxValue ? 0 : (int)best;
    }
    /// <summary>"earth", "mars" ... or "universe:star:planet"; null when there is none there.</summary>
    public static PlanetDef Find(string what, out string why)
    {
        why = null; var p = what.Split(':'); if (p.Length == 1) { var s = Planets(1, 0).FirstOrDefault(q => q.Name.Equals(what.Trim(), StringComparison.OrdinalIgnoreCase)); if (s == null) why = $"no planet '{what}' (or give universe:star:planet, three numbers)"; return s; }
        if (p.Length != 3 || !int.TryParse(p[0], out int u) || !int.TryParse(p[1], out int st) || !int.TryParse(p[2], out int n)) { why = "a planet is universe:star:planet, three numbers"; return null; }
        var l = Planets(u, st); if (n < 1 || n > l.Count) { why = $"star {st} of universe {u} has {l.Count} planets"; return null; } return l[n - 1];
    }
}
