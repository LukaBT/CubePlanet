namespace CubePlanet;

/// <summary>What a star is now. Main: it burns hydrogen, as the Sun does and nine of ten others. Brown: too light ever to burn. Giant: its hydrogen gone, swollen (Super: a heavy one). What is left when
/// the fire is out: White, a dwarf the size of Earth; Neutron, 12 km of radius; Hole, a black hole.</summary>
public enum StarKind { Main, Brown, Giant, Super, White, Neutron, Hole }

/// <summary>
/// A star: its mass now (Suns), its age (billions of years), what it is, the mass it was born with (0: the same), how much falls into it (a black hole's disc: its light, Suns).
/// Everything else follows. A star's life goes by the mass it is born with: it burns ten billion years times its fuel over how fast it burns it, a tenth of that again as a giant; then under 8 Suns it is
/// a white dwarf, under 22 a neutron star, else a black hole (<see cref="Universe"/> draws the mass and the age, so that there are as many of each as there really are).
/// </summary>
public sealed record Star(double Mass, double Age, StarKind Kind = StarKind.Main, double Born = 0, double Fed = 0)
{
    public const double SunKm = 695700, GiantShare = .1, WhiteTo = 8, NeutronTo = 22;
    /// <summary>Light given off by a star of mass m in the middle of its life (Suns): about m^4; the heaviest can't shine brighter than their own light lets them stay whole.</summary>
    static double Main(double m) => m < .43 ? .23 * Math.Pow(m, 2.3) : m < 2 ? Math.Pow(m, 4) : m < 55 ? 1.4 * Math.Pow(m, 3.5) : 31800 * m;
    double First => Born > 0 ? Born : Mass;
    /// <summary>How long one born with so much burns hydrogen (billions of years); no star lives shorter than some three million years.</summary>
    static double Lives(double m) => 10 * m / Main(m) + (m > 4 ? .003 : 0);
    public double Life => Lives(First);
    /// <summary>How long it has been what it is now (billions of years), and for a giant how far on it is (0 to 1).</summary>
    double Since => Math.Max(1e-6, Age - Life * (1 + GiantShare)); double Swollen => Math.Clamp((Age - Life) / (Life * GiantShare), 0, .9995);
    /// <summary>Light (Suns): in the Main it grows by some 60 % over its life (the Sun, 4.6 of 10 billion years old: 1).</summary>
    public double Light => Kind switch
    {
        StarKind.Brown => 3e-5 * Math.Pow(Mass / .05, 2.5) * Math.Pow(Math.Max(.01, Age), -1.25), // (it only cools)
        StarKind.Giant => Math.Min(6000 * Math.Sqrt(Born), 1.6 * Main(Born) * Math.Pow(1 - Swollen, -1.6)), // (slowly at first, then ever faster: most are not very big)
        StarKind.Super => Math.Min(2e6, Main(Born) * (2 + 9 * Math.Pow(10 / Born, 2))),
        StarKind.White or StarKind.Neutron => Math.Pow(Radius, 2) * Math.Pow(Heat / 5772, 4),
        StarKind.Hole => Math.Max(1e-12, Fed),
        _ => Main(Mass) * (.72 + .28 / .46 * Math.Min(1, Age / Life)),
    };
    /// <summary>Radius (Suns). A black hole's: where nothing comes out any more, 2.95 km a Sun.</summary>
    public double Radius => Kind switch
    {
        StarKind.Brown => .1, StarKind.Giant or StarKind.Super => Math.Sqrt(Light) * Math.Pow(5772 / Heat, 2),
        StarKind.White => .0114 * Math.Sqrt(Math.Max(.02, Math.Pow(Mass / 1.44, -2 / 3.0) - Math.Pow(Mass / 1.44, 2 / 3.0))), // (the heavier the smaller)
        StarKind.Neutron => 12 / SunKm, StarKind.Hole => 2.9532 * Mass / SunKm, _ => Math.Pow(Mass, Mass < 1 ? .8 : .57),
    };
    /// <summary>Its surface's temperature (K): what its colour follows. (A black hole's: its disc's.)</summary>
    public double Heat => Kind switch
    {
        StarKind.Giant => Math.Clamp(5000 * Math.Pow(Light / 3, -.06) * Math.Pow(Born, .1), 2900, 5400),
        StarKind.Super => Born > 40 || Swollen < .35 ? 26000 - 16000 * Math.Min(1, Swollen / .35) * (Born > 40 ? .5 : 1) : Math.Max(3500, 5772 * Math.Pow(Main(Born) * (2 + 9 * Math.Pow(10 / Born, 2)) / (1700.0 * 1700), .25)), // (blue, then red; none is wider than some 1,700 Suns)
        StarKind.White => Math.Clamp(5772 * Math.Pow(2e-3 * Mass * Math.Pow(Math.Max(1e-3, Since), -1.4) / Math.Pow(Radius, 2), .25), 3000, 150000),
        StarKind.Neutron => Math.Clamp(1e6 * Math.Pow(Since / 1e-4, -.25), 3e4, 3e6), StarKind.Hole => 9000,
        _ => 5772 * Math.Pow(Light / (Radius * Radius), .25),
    };
    /// <summary>How far out sunlight was as on Earth when its planets were made (AU): their kinds and their water go by that.</summary>
    public double Hearth => Kind == StarKind.Main ? Math.Sqrt(Light) : Math.Sqrt(Main(First));
    /// <summary>How far out it has swallowed what went round it (AU).</summary>
    public double Swallowed => Kind is StarKind.Giant or StarKind.Super ? Radius * 1.15 / 215 : Kind == StarKind.White ? 1.1 * Math.Pow(Born, .3) : 0;
    /// <summary>A young neutron star that turns and sweeps its beams round: once in so many seconds (0: none).</summary>
    public double Pulse => Kind == StarKind.Neutron && Since < .03 ? .03 * Math.Sqrt(1 + Since / 1e-5) : 0;
    public string Colour => Heat < 3900 ? "red" : Heat < 5200 ? "orange" : Heat < 6000 ? "yellow" : Heat < 7500 ? "white" : Heat < 25000 ? "blue-white" : "blue";
    /// <summary>What it is, in words.</summary>
    public string What => Kind switch
    {
        StarKind.Brown => "brown dwarf", StarKind.Giant => Colour + " giant", StarKind.Super => Colour + " supergiant", StarKind.White => "white dwarf", StarKind.Neutron => Pulse > 0 ? "pulsar" : "neutron star",
        StarKind.Hole => Mass > 1e4 ? "giant black hole" : "black hole", _ => Mass > 1.1 || Colour == "white" ? Colour + " star" : Colour + " dwarf",
    };

    // ---------- as many of each as there are
    /// <summary>The mass a star is born with (Suns), for a number from 0 to 1 (P. Kroupa's count: of 0.08 to 0.5 Suns as M^-1.3, heavier as M^-2.3, up to 150; and one brown dwarf for every four or five stars).</summary>
    internal static double BornMass(double u)
    {
        const double A = .013, B = .08, C = .5, D = 150, Few = .4; double k0 = Few / B, k2 = C, p0 = .7, p1 = -.3, p2 = -1.3; // (m^-0.3 below B, joined there but for Few of them)
        double n0 = k0 * (Math.Pow(B, p0) - Math.Pow(A, p0)) / p0, n1 = (Math.Pow(C, p1) - Math.Pow(B, p1)) / p1, n2 = k2 * (Math.Pow(D, p2) - Math.Pow(C, p2)) / p2, x = u * (n0 + n1 + n2);
        if (x < n0) return Math.Pow(Math.Pow(A, p0) + x * p0 / k0, 1 / p0); x -= n0; if (x < n1) return Math.Pow(Math.Pow(B, p1) + x * p1, 1 / p1); return Math.Pow(Math.Pow(C, p2) + (x - n1) * p2 / k2, 1 / p2);
    }
    /// <summary>What a star born with so much is after so long; fed: how bright a black hole's disc is, if it has one.</summary>
    internal static Star After(double born, double age, double fed)
    {
        if (born < .08) return new(born, age, StarKind.Brown, born); double life = Lives(born); if (age < life) return new(born, age);
        if (age < life * (1 + GiantShare)) return new(born * (born < WhiteTo ? .92 : .8), age, born < WhiteTo ? StarKind.Giant : StarKind.Super, born);
        return born < WhiteTo ? new(.109 * born + .394, age, StarKind.White, born) : born < NeutronTo ? new(1.17 + (born - WhiteTo) * .06, age, StarKind.Neutron, born) : new(born * .35, age, StarKind.Hole, born, fed);
    }
}
