using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>What a planet is mostly made of. Gas: a giant, with no ground to stand on. Star: no planet: the world of the space between them, round their star.</summary>
public enum PlanetKind { Rock, Water, Ice, Gas, Star }
/// <summary>What a planet looks like: follows from its values (<see cref="PlanetDef.Look"/>), never chosen.</summary>
public enum PlanetLook { Temperate, Frozen, Desert, Hothouse, Lava, Barren, Gas }
/// <summary>What blows out of a body's geysers (<see cref="PlanetDef.Vents"/>): water from a sea under the ice (Enceladus), nitrogen the weak sun warms under clear ice (Triton), sulphur dioxide
/// (Io), or a comet's ices while the sun is near.</summary>
public enum GeyserKind { None, Water, Nitrogen, Sulphur, Comet }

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
    public string Colour => Heat < 3900 ? "red" : Heat < 5200 ? "orange" : Heat < 6000 ? "yellow" : Heat < 7500 ? "white" : "blue-white";
}

/// <summary>
/// A planet: the values that decide everything about it, in life-size units (Earths, AU, bar, hours), and what follows from them. The inputs:
/// its star (mass, age), its orbit (distance, how oval), what it is made of (kind, iron share), its mass, how much water and air it came to
/// have, its day, its tilt, and a seed for where things are on it. Everything else is worked out: radius, gravity, sunlight, temperature,
/// pressure, sea, whether its crust moves in plates, how high its mountains get, its craters, its look.
/// <para><b>Scale.</b> The game's universe is <see cref="Scale"/> times smaller (21.2367: Earth's 6,371 km are 300 km), with gravity, temperature and
/// sunlight as they are. For that a length is 1 / s, a mass 1 / s^3 (as dense as it really is), the gravitational constant s times, a time 1 / sqrt(s) and a star's power 1 / s^2 of the real one: orbits, years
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
    /// <summary>One of a belt, or a comet: not one of its star's planets.</summary>
    public bool Minor { get; init; }
    /// <summary>The share of carbon (0: no more than any): a carbon planet, born where there was more carbon than oxygen to bind it.</summary>
    public double Carbon { get; init; }
    public double Water { get; init; } = 1;
    public double Air { get; init; } = Atmosphere.Atm;
    public double Day { get; init; } = 23.934;
    public double Tilt { get; init; } = 23.44;
    public int Seed { get; init; } = 1337;
    public double Scale { get; init; } = Game;
    /// <summary>Where it is in its universe; null: nowhere (Earth, or a planet by its name with a seed typed for it).</summary>
    public Place At { get; init; }
    /// <summary>A moon: round which planet, and how; null: a planet. Its star, distance and sunlight are its planet's.</summary>
    public Orbit Round { get; init; }
    public bool IsMoon => Round != null;
    /// <summary>The rules it was made by, kept with its world: 1 at first, 2 since the universe has moons (small bodies as dense as big ones, see
    /// <see cref="RadiusE"/>), 3 since ground follows what a body is made of (terrain version 4): bright ice throws sunlight back, cold worlds are as warm at their poles as their
    /// equators, methane lies in lakes; 4 since its ores follow too (terrain version 5, OreRules); 5 since there are carbon and iron planets, dwarf planets, asteroids and comets, and geysers
    /// (terrain version 6); 6 since there is uranium ore (terrain version 7).</summary>
    public const int RulesNow = 8;
    public int Rules { get; init; } = RulesNow;

    // ---------- what follows
    /// <summary>A dwarf planet, an asteroid or a comet: goes round its star among others like it.</summary>
    public bool Little => Minor && !IsMoon;
    /// <summary>A lump of dirty ice on a very oval orbit.</summary>
    public bool Comet => Little && Kind == PlanetKind.Ice && Oval > .5 && RadiusE * EarthKm < 60;
    /// <summary>A moon or a dwarf planet: lumpy if it is too small to pull itself round, its mountains low for its size.</summary>
    public bool Small => IsMoon || Little;
    /// <summary>What a person would call it.</summary>
    public string What => Kind == PlanetKind.Star ? "star" : IsMoon ? "moon" : Comet ? "comet" : Little ? Shape == MoonShape.Round ? "dwarf planet" : "asteroid" : Carbon > 0 ? "carbon planet" : Iron > .8 ? "iron planet" : "planet";
    /// <summary>The rings of a giant: from where to where (its radii), and how dense (1: as Saturn's; 0: none). What a moon that came too near left behind; bright ice far out, dark stones near.</summary>
    public (double In, double Out, double Thick) Ring
    {
        get
        {
            if (Kind != PlanetKind.Gas) return default; if (At is { Star: Universe.Sun } || At == null) return Name switch { "Saturn" => (1.24, 2.27, 1), "Uranus" => (1.64, 2.0, .16), "Jupiter" or "Neptune" => default, _ => default };
            var r = new Random(Seed ^ 0x21A6); if (r.NextDouble() > (Cold > 2.7 ? .4 : .12)) return default; double a = 1.2 + .5 * r.NextDouble(); return (a, Math.Min(2.6, a + .25 + 1.1 * r.NextDouble()), .12 + .88 * r.NextDouble());
        }
    }
    /// <summary>Is its skin of ice ever new, its sea under it breaking through in cracks? One of ice alone bends more easily than one with a rock's weight in it: Enceladus (.013) does.</summary>
    public bool Cracked => Kneaded <= .3 && (Kneaded > .02 || Rules >= 5 && Kind == PlanetKind.Ice && Kneaded > .008);
    public GeyserKind Vents => Rules < 5 || NoGround || Bar >= 1e-4 ? GeyserKind.None : Kneaded > .3 ? GeyserKind.Sulphur : Comet ? GeyserKind.Comet : Cracked && Temp < 180 ? GeyserKind.Water : Kind == PlanetKind.Ice && Shape == MoonShape.Round && Cold is > 20 and < 45 && Mass > .0015 ? GeyserKind.Nitrogen : GeyserKind.None;
    /// <summary>Radius (Earths): rock and iron by how much of each (Zeng 2016), water and ice are lighter. Below a tenth of
    /// Earth's mass nothing presses it together any more: as dense whatever the size (the Moon 1,803 km: really 1,737).</summary>
    public double RadiusE => Kind == PlanetKind.Star ? Star.Radius * 695700 / EarthKm : Kind == PlanetKind.Gas ? Mass < 120 ? 1.1 * Math.Pow(Mass, .48) : 11.2 * Math.Pow(Mass / 318, -.02) : Loose(Kind, Iron) * (Rules >= 2 && Mass < .1 ? Math.Pow(.1, .27) * Math.Cbrt(Mass / .1) : Math.Pow(Mass, .27));
    static double Loose(PlanetKind k, double iron) => (1.0693 - .21 * iron) * (k == PlanetKind.Water ? 1.2 : k == PlanetKind.Ice ? 1.32 : 1);
    /// <summary>The mass (Earths) of a small body (under a tenth of Earth's) of this radius (km, life-size).</summary>
    public static double MassOf(double km, PlanetKind k, double iron) => .1 * Math.Pow(km / EarthKm / Loose(k, iron) / Math.Pow(.1, .27), 3);
    public double Gravity => Kind == PlanetKind.Star ? SunPull * Star.Mass / Math.Pow(RadiusE * EarthKm * 1000, 2) : PlanetBody.G0 * Mass / (RadiusE * RadiusE);
    /// <summary>How dense it is (kg/m^3), in the game as life-size (<see cref="PlanetBody.G"/>).</summary>
    public double Density => Gravity / (4.0 / 3 * Math.PI * PlanetBody.RealG * RadiusE * EarthKm * 1000);
    /// <summary>The Sun's pull, GM (m^3/s^2): what makes Earth's year 365.256 days. Its mass in Earths.</summary>
    const double SunPull = 4 * Math.PI * Math.PI * 149.598e9 * 149.598e9 * 149.598e9 / (365.256 * 86400 * 365.256 * 86400); public const double SunMass = 332946;
    /// <summary>No ground and no blocks: a giant, or the space round a star.</summary>
    public bool NoGround => Kind is PlanetKind.Gas or PlanetKind.Star;
    /// <summary>The star of a planet as a body of its own: the world one is in between the planets.</summary>
    public static PlanetDef OfStar(PlanetDef p, Place at) => new() { Name = at.Star == Universe.Sun ? "Sun" : $"Star {at.Universe}-{at.Star}", Star = p.Star, Kind = PlanetKind.Star, Mass = p.Star.Mass * SunMass, Iron = 0, Water = 0, Air = 0, Day = 609, Tilt = 0, Oval = 0, Scale = p.Scale, At = new(at.Universe, at.Star, 0) };
    /// <summary>The escape speed, life-size (km/s).</summary>
    public double Escape => 11.186 * Math.Sqrt(Mass / RadiusE);
    /// <summary>Sunlight over its orbit (W/m^2 straight on).</summary>
    public double Sunlight => EarthSun * Star.Light / (Distance * Distance) / Math.Sqrt(1 - Oval * Oval);
    /// <summary>Does it keep its air? Sunlight and the star's wind strip it unless its gravity holds it: light over escape speed^4 (the "cosmic
    /// shoreline": Mercury 13 and the Moon 19 lost theirs, Mars 0.4, Venus 0.1 and Titan 0.1 did not).</summary>
    public bool Holds => !NoGround && Sunlight / EarthSun / Math.Pow(Escape / 5, 4) < 3;
    static double Bare(double sun, double albedo) => Math.Pow(sun * (1 - albedo) / (4 * 5.670374e-8), .25);
    /// <summary>Heat that comes up out of its ground (W/m^2): what its planet's tides knead into a moon (Io's 2.24 is measured), and, of rock as old as Earth's (.087), by how much of it lies under
    /// each square metre. The first warms its surface where the sun is weak (since rules 7: a moon of a dim star at -236 C had a sea kept liquid by it).</summary>
    public double Tides => Rules >= 7 ? 2.24 * Kneaded : 0;
    public double Within => Tides + .087 * Mass / (RadiusE * RadiusE) * (Kind == PlanetKind.Ice ? .5 : 1);
    /// <summary>A sea shut in under the ice of a body without one on top: how thick the ice over it is on average, how deep the water under that (m in the game, heights scaled as all are; 0, 0:
    /// none). The ice is as thick as lets the heat from within through (567 W/m ln(T under / T over), as on a frozen sea); below it, down to the rock, all the water it is made of. Where the
    /// ice would reach the rock there is no sea. (Rules 8; before, Europa was ice all through.)</summary>
    public (double ice, double water) Buried
    {
        get
        {
            if (Rules < 8 || NoGround || Comet || Shape != MoonShape.Round || Sea > 0 || Lakes > 0) return (0, 0); var c = Composition.Of(this); if (c.Kind != Composition.CrustKind.Ice) return (0, 0);
            double share = c.All.Where(q => q.what == "Water").Sum(q => q.pct) / 100, layer = Math.Min(.6 * GameRadius, RadiusE * EarthKm * 1000 * (1 - Math.Cbrt(Math.Max(0, 1 - share * Density / 1000))) * High), ice = 567 * Math.Log(273.15 / Math.Min(Temp, 270)) / Within * High;
            return ice > layer * .95 ? (0, 0) : (ice, layer - ice);
        }
    }
    /// <summary>How warm sunlight and that heat keep bare ground which throws back so much of the light (K).</summary>
    double Lit(double albedo) => Tides > 0 ? Math.Pow(Math.Pow(Bare(Sunlight, albedo), 4) + Tides / 5.670374e-8, .25) : Bare(Sunlight, albedo);
    double Warm(double albedo, double bar, double k) => Lit(albedo) + 34 * k * Math.Sqrt(bar);
    bool Wet => Holds && Water > .02 && Air > .02;
    /// <summary>Water and sunlight enough that the seas boil off, and with them in the air ever more: what became of Venus.</summary>
    bool Runaway => Wet && Warm(.306, Air, 1) > 273 + 55;
    /// <summary>Pressure at the surface (bar). With its seas boiled off, the carbon its rocks held is in the air too.</summary>
    public double Bar => !Holds ? 0 : Runaway ? Air + 90 * Math.Min(1, Water) : Air;
    public PlanetLook Look
    {
        get
        {
            if (NoGround) return PlanetLook.Gas; if (Lit(.12) > 1000) return PlanetLook.Lava; if (Bar < 1e-4) return PlanetLook.Barren;
            if (Runaway || Bar > 20) return PlanetLook.Hothouse; if (!Wet) return Kind == PlanetKind.Ice ? PlanetLook.Frozen : PlanetLook.Desert; return Warm(.306, Air, 1) < 273 - 8 ? PlanetLook.Frozen : PlanetLook.Temperate;
        }
    }
    /// <summary>The version of the ground a new world on it gets: 3 (Generation/PlanetTerrain) before the ground followed what a body is made of, 4 then, 5 since its ores do (OreRules), 6 since there are geysers and small bodies that are no moons.</summary>
    public int Terrain => Rules >= 8 ? 9 : Rules == 7 ? 8 : Rules == 6 ? 7 : Rules == 5 ? 6 : Rules == 4 ? 5 : Rules == 3 ? 4 : 3;
    double Cold => Distance / Math.Sqrt(Math.Max(Star.Light, 1e-9));
    /// <summary>A skin of ice: how much sunlight it throws back (0: no such skin). Ever new ice is bright (Europa), fresh frost brighter (Triton), old ice dark with dust (Callisto).</summary>
    double Bright => Rules < 3 || !(Kind == PlanetKind.Ice || IsMoon && Kneaded is > .02 and <= .3 && Bare(Sunlight, .12) < 180) || Comet ? 0 : Kneaded > .02 || Cracked ? .6 : Cold > 20 ? .7 : .35;
    /// <summary>How much of it lies under liquid methane (0: none): where the air is thick and cold enough for it, as on Titan.</summary>
    public double Lakes { get { if (Rules < 3 || NoGround || Bar is < .12 or > 8 || Sea > 0 || !IsMoon && Kind != PlanetKind.Ice) return 0; double t = Temp; if (t < 88 || t > Frost.BoilsAt("liquid_methane", Bar) - 2) return 0; uint h = (uint)Seed * 2654435761u; h ^= h >> 15; return .06 + .3 * Math.Pow(1 - (h % 1000) / 1000.0, 2); } }
    /// <summary>The mean temperature at its sea's level (K): sunlight less what it throws back, and what its air holds in (Earth 288, Venus 737, Mars 210).</summary>
    public double Temp => Kind == PlanetKind.Star ? Star.Heat : Look switch { PlanetLook.Temperate => Warm(.306, Bar, 1), PlanetLook.Frozen => Rules >= 3 && !Wet && Bare(Sunlight, .12) < 150 ? Warm(.45, Bar, .35) : Warm(.45, Bar, .8), PlanetLook.Desert => Warm(.25, Bar, 1.6), PlanetLook.Hothouse => Warm(.76, Bar, 1.555), PlanetLook.Gas => Bare(Sunlight, .34), _ => Lit(Math.Max(.12, Bright)) };
    /// <summary>How much of it is sea (frozen over or not): its water over its area.</summary>
    public double Sea => Look is PlanetLook.Temperate or PlanetLook.Frozen && Wet ? Math.Min(.985, 1 - Math.Exp(-1.2379 * Water / (RadiusE * RadiusE))) : 0;
    /// <summary>Plants and animals, and the oxygen they make: a mild planet with seas that had two billion years.</summary>
    public bool Life => Look == PlanetLook.Temperate && Star.Age > 2 && Bar is > .15 and < 8;
    /// <summary>Does its crust move in plates? It takes water to weaken it and inner heat to drive it: big enough, and not too old for its size.</summary>
    public bool Plates => !NoGround && Water > .05 && Mass is > .25 and < 7 && Star.Age < 11 * Math.Pow(Mass, .6);
    /// <summary>Still hot enough inside for volcanoes (one that lost its heat has none).</summary>
    public bool Volcanic => Kind is PlanetKind.Rock or PlanetKind.Water && (Mass > .06 || Look == PlanetLook.Lava || Kneaded > .3);
    /// <summary>How hard its planet's tides knead a moon, heating it (1: Io, all volcanoes; Europa .06, its ice ever new; the Moon 0): by its planet's mass, its
    /// own size, how oval its orbit is and, most of all, how near it is. (Those too small to be round are too stiff: Mimas has only craters.)</summary>
    public double Kneaded => !IsMoon || Shape != MoonShape.Round ? 0 : Math.Pow(Round.Planet.Mass / 317.8, 2.5) * Math.Pow(RadiusE / .2853, 3) * Math.Pow(Round.Oval / .0041, 2) * Math.Pow(Round.Km / 421800, -7.5);
    /// <summary>The most that rock bears, life-size (m).</summary>
    public double Bears => 1.2 * Everest * PlanetBody.G0 / Gravity;
    /// <summary>The highest mountains pushed up, life-size (m): see the class. Without plates only the old highlands; on a moon no more
    /// than a sixteenth of its radius in the game.</summary>
    public double Mountains => Math.Min(GameRadius * (Small ? .06 : .25) / High, Math.Min(Bears, Everest * Math.Sqrt(RadiusE * PlanetBody.G0 / Gravity)) * (Plates ? 1 : .55));
    /// <summary>The highest volcanoes, life-size (m). With plates a volcano is carried off its source; without, it grows on over it to three quarters
    /// of what rock bears (Olympus Mons: 21.9 km).</summary>
    public double Volcanoes => !Volcanic ? 0 : IsMoon ? Math.Min(Bears * .78, 5000) : Plates ? Mountains * .62 : Bears * .78;
    /// <summary>How cratered (0..1): nothing wears craters down without air, and plates and seas leave none.</summary>
    public double Craters => Plates || Look == PlanetLook.Lava || Kneaded > .02 || Cracked ? 0 : Comet ? .35 : Bar <= 0 ? 1 : Math.Clamp(.5 - Math.Log10(Math.Max(Bar, 1e-4) / .006) * .2, 0, .8);
    /// <summary>How much warmer the equator is than the poles (K): thick air evens it out, a quick spin keeps it apart, a big tilt warms the poles.</summary>
    public double Spread { get { double s = Spread1; return Rules < 3 ? s : Math.Min(s, Temp * .5) * (Bar > .05 ? Math.Clamp(Math.Pow(Temp / 288, 2.5), .02, 1) : 1); } } // (cold air carries what little warmth there is everywhere: Titan's poles are 3 K colder)
    double Spread1 => 46 * Math.Clamp(Math.Pow(Math.Max(Bar, .003), -.28), .12, 1.9) * Math.Clamp(Math.Pow(23.934 / Day, .15), .5, 1.3) * Math.Max(.25, 1 - Math.Pow(Math.Min(Tilt, 180 - Tilt) / 54, 2) * .6) / .887;

    // ---------- in the game's units
    public double GameRadius => RadiusE * EarthKm * 1000 / Scale;
    public MoonShape Shape => GameRadius >= RoundFrom ? MoonShape.Round : GameRadius >= GridFrom ? MoonShape.Lumpy : MoonShape.Rock;
    public const double RoundFrom = 10000, GridFrom = 200;
    /// <summary>How lumpy (0: a ball; 1: as Phobos): a small body from 10 km down to 1.5 km in radius more and more.</summary>
    public double Lump => Small ? Math.Clamp(Math.Log(RoundFrom / GameRadius) / Math.Log(RoundFrom / 1500), 0, 1) : 0;
    /// <summary>The radius its heights are counted from (World.R): its own, or for a lumpy one that of its deepest hollows, so that no ground is under it.</summary>
    public double Base => GameRadius * (1 - .34 * Lump);
    /// <summary>The radius of its sphere of influence (km in the game): nearer to it than this, its own gravity counts more than that of what it goes round, and a ship's
    /// orbit is one round it. From the two masses and how far apart they are: distance x (mass / the other's mass)^(2/5) (Laplace). Earth's 43,540 km (life-size
    /// 924,600), the Moon's 3,116 (66,200). A star's has no end.</summary>
    public double GameReachKm => Kind == PlanetKind.Star ? double.PositiveInfinity : IsMoon ? Round.GameKm * Math.Pow(Mass / Round.Planet.Mass, .4) : GameDistanceKm * Math.Pow(Mass / (Star.Mass * SunMass), .4);
    /// <summary>A life-size height in the game's blocks: x 1 / sqrt(s).</summary>
    public double High => 1 / Math.Sqrt(Scale);
    public double GameDistanceKm => Distance * 149.598e6 / Scale;
    public double GameStarKm => Star.Radius * 695700 / Scale;
    /// <summary>Year and day (s of the game's clock running at life speed).</summary>
    public double GameYear => 365.256 * 86400 * Math.Sqrt(Math.Pow(Distance, 3) / Star.Mass) / Math.Sqrt(Scale);
    public double GameDay => TurnHours * 3600 / Math.Sqrt(Scale);
    /// <summary>Once round its axis among the stars (life-size hours): its day, but for the few whose Day is counted from noon to noon.</summary>
    public double TurnHours => Spin > 0 ? Spin : Day; public double Spin { get; init; }

    /// <summary>Its year, life-size (hours). One so near its star that it turns once a year keeps one side to it: its sun never moves.</summary>
    public double YearHours => 365.256 * 24 * Math.Sqrt(Math.Pow(Distance, 3) / Star.Mass);
    public bool Locked => !IsMoon && Math.Abs(Day / YearHours - 1) < .02;
    public bool IsEarth => this with { At = null, Rules = RulesNow } == new PlanetDef { Seed = Seed, Scale = Scale };
    /// <summary>Earth in a universe so many times smaller that its radius is this (blocks): 300,000 is the game's own.</summary>
    public static PlanetDef Earth(double radius, int seed) => new() { Seed = seed, Scale = EarthKm * 1000 / radius };

    /// <summary>How unlike Earth it is: 0 the same; its star, orbit, size, sea, air, warmth, day and tilt, each by how far off it is.</summary>
    public double Unlike { get { static double L(double a, double b) => Math.Pow(Math.Log(Math.Max(a, 1e-6) / b), 2); return L(Star.Mass, 1) + L(Distance, 1) + L(RadiusE, 1) * 4 + L(Gravity, PlanetBody.G0) + Math.Pow((Sea - .71) * 3, 2) + L(Bar, Atmosphere.Atm) * .5 + Math.Pow((Temp - 288) / 12, 2) + L(Day, 23.934) * .5 + Math.Pow((Tilt - 23.44) / 25, 2) + L(Star.Age, 4.6) * .1; } }

    public static string Length(double m) => m >= 10000 ? $"{m / 1000:N0} km" : m >= 1000 ? $"{m / 1000:0.0} km" : $"{m:0} m";
    public string AirText => Bar < 1e-4 ? "no air" : Bar < .1 ? $"{Bar:0.000} bar" : $"{Bar:0.0} bar";
    public string Text => IsMoon ? $"{Name}: {(Shape == MoonShape.Round ? "" : Shape == MoonShape.Lumpy ? "lumpy " : "loose ")}{Look.ToString().ToLowerInvariant()} {Kind.ToString().ToLowerInvariant()} moon{(Life ? " with life" : "")}, radius {Length(GameRadius)}, {(Gravity < .1 ? $"{Gravity:0.0000}" : $"{Gravity:0.00}")} m/s2, {Temp - 273.15:0} C, {AirText}, {Round.GameKm:N0} km from {Round.Planet.Name}, round in {(Round.GameMonth < 86400 ? $"{Round.GameMonth / 3600:0.0} hours" : $"{Round.GameMonth / 86400:0.0} days")}" :
        Kind == PlanetKind.Star ? $"{Name}: {Star.Colour} star, {Star.Mass:0.00} Suns, {Star.Heat:0} K" : Kind == PlanetKind.Gas ? $"{Name}: gas giant, radius {GameRadius / 1000:N0} km, {Gravity:0.00} m/s2, no ground to stand on" : $"{Name}: {(Shape != MoonShape.Round ? "lumpy " : "")}{Look.ToString().ToLowerInvariant()} {(What == "planet" ? Kind.ToString().ToLowerInvariant() + " planet" : What)}{(Life ? " with life" : "")}, radius {(Little ? Length(GameRadius) : $"{GameRadius / 1000:N0} km")}, {(Gravity < .1 ? $"{Gravity:0.0000}" : $"{Gravity:0.00}")} m/s2, {Temp - 273.15:0} C, {AirText}, {Sea * 100:0} % sea, mountains to {Mountains * High:N0} m";

    public JsonObject Save() { var j = Saved(); if (Carbon > 0) j["carbon"] = Carbon; if (Minor) j["minor"] = true; return j; }
    JsonObject Saved() => new()
    {
        ["name"] = Name, ["star_mass"] = Star.Mass, ["star_age"] = Star.Age, ["distance"] = Distance, ["oval"] = Oval, ["kind"] = Kind.ToString(), ["mass"] = Mass, ["iron"] = Iron, ["water"] = Water, ["air"] = Air,
        ["day"] = Day, ["spin"] = Spin > 0 ? Spin : null, ["tilt"] = Tilt, ["seed"] = Seed, ["scale"] = Scale, ["rules"] = Rules, ["at"] = At?.Text, ["round"] = Round?.Save(),
    };
    public static PlanetDef Load(JsonNode j)
    {
        if (j is not JsonObject) return null; double D(string k) => (double)j[k];
        return new() { Name = (string)j["name"], Star = new(D("star_mass"), D("star_age")), Distance = D("distance"), Oval = D("oval"), Kind = Enum.Parse<PlanetKind>((string)j["kind"]), Mass = D("mass"), Iron = D("iron"), Carbon = j["carbon"] is { } c ? (double)c : 0, Minor = (bool?)j["minor"] ?? false, Water = D("water"), Air = D("air"),
                       Day = D("day"), Spin = (double?)j["spin"] ?? 0, Tilt = D("tilt"), Seed = (int)j["seed"], Scale = D("scale"), Rules = j["rules"] is { } r ? (int)r : 1, At = Place.Parse((string)j["at"]), Round = Orbit.Load(j["round"]) };
    }
}
