namespace CubePlanet;

/// <summary>
/// What a planet, moon or star is made of: shares by weight, worked out from its values (<see cref="PlanetDef"/>) and nothing else, so it is the same wherever it is asked for and needs no saving.
/// <list type="bullet">
/// <item><b>All of it</b>: metal (its core's iron and nickel), rock, water and other ices, carbon, or a giant's gas. From its kind, its share of iron, its seas and how cold it is where it formed.</item>
/// <item><b>Its crust</b>, by elements: what ores and ground can be made from. Which kind of crust follows from what happened to it: <see cref="CrustKind"/>.</item>
/// <item><b>Its ices</b>: which ones stay frozen where it is coldest. Without air water ice lasts under 150 K, sulphur dioxide 110, carbon dioxide 80, ammonia 75, methane 45, nitrogen 42; under air
/// that holds the same gas it freezes out at more (carbon dioxide on Mars's poles: 148 K at 0.006 bar).</item>
/// <item><b>Its air</b>, by volume.</item>
/// </list>
/// </summary>
public sealed class Composition
{
    /// <summary>Granite: lands floated up by plates and water (Earth). Basalt: melted once and cooled (Mars, Venus). Highlands: bright rock that floated up on a sea of lava, dark lava plains in it (the
    /// Moon). Iron: little rock over a big core (Mercury). Sulphur: turned inside out by volcanoes (Io). Raw: never melted, as stony meteorites. Dark: raw, with water and carbon in it. Ice.
    /// Carbon: graphite, silicon carbide and tar, where there was no oxygen left to make rock of. Metal: a core without its rock. Comet: dirty ice under a black crust.</summary>
    public enum CrustKind { None, Granite, Basalt, Highlands, Iron, Sulphur, Raw, Dark, Ice, Carbon, Metal, Comet }
    /// <summary>Names and percent, most first.</summary>
    public readonly List<(string what, double pct)> All = new(), Crust = new(), Ices = new(), Air = new();
    public CrustKind Kind { get; private set; }
    /// <summary>Percent of an element in its crust (0: hardly any).</summary>
    public double Of(string element) => Crust.FirstOrDefault(c => c.what == element).pct;

    const double Ocean = 1.4e21 / 5.972e24; // (Earth's oceans: their share of its mass)
    static readonly Dictionary<CrustKind, (string, double)[]> Rocks = new()
    {
        [CrustKind.Granite] = new[] { ("Oxygen", 46.1), ("Silicon", 28.2), ("Aluminium", 8.23), ("Iron", 5.63), ("Calcium", 4.15), ("Sodium", 2.36), ("Magnesium", 2.33), ("Potassium", 2.09), ("Titanium", .57), ("Hydrogen", .14), ("Sulphur", .035), ("Carbon", .02) },
        [CrustKind.Basalt] = new[] { ("Oxygen", 44.5), ("Silicon", 23.3), ("Iron", 8.6), ("Aluminium", 8.2), ("Calcium", 7.6), ("Magnesium", 4.6), ("Sodium", 1.9), ("Titanium", .9), ("Potassium", .4), ("Sulphur", .1) },
        [CrustKind.Highlands] = new[] { ("Oxygen", 43.9), ("Silicon", 21.1), ("Aluminium", 12.0), ("Calcium", 10.2), ("Iron", 6.5), ("Magnesium", 4.8), ("Titanium", .8), ("Sodium", .3), ("Sulphur", .08), ("Potassium", .07) },
        [CrustKind.Iron] = new[] { ("Oxygen", 42.5), ("Silicon", 25.5), ("Magnesium", 13.0), ("Aluminium", 7.2), ("Calcium", 4.8), ("Sodium", 2.9), ("Sulphur", 2.0), ("Iron", 1.6), ("Titanium", .25), ("Carbon", .9) },
        [CrustKind.Sulphur] = new[] { ("Oxygen", 43.0), ("Silicon", 19.0), ("Magnesium", 13.0), ("Iron", 11.0), ("Sulphur", 7.0), ("Calcium", 4.0), ("Aluminium", 2.2), ("Sodium", .5), ("Titanium", .2) },
        [CrustKind.Raw] = new[] { ("Oxygen", 37.0), ("Iron", 23.0), ("Silicon", 18.5), ("Magnesium", 14.9), ("Sulphur", 2.1), ("Nickel", 1.4), ("Calcium", 1.3), ("Aluminium", 1.1), ("Sodium", .6), ("Carbon", .1), ("Titanium", .06) },
        [CrustKind.Dark] = new[] { ("Oxygen", 43.2), ("Iron", 21.3), ("Silicon", 12.7), ("Magnesium", 11.5), ("Sulphur", 2.7), ("Carbon", 2.2), ("Hydrogen", 1.4), ("Calcium", 1.3), ("Nickel", 1.2), ("Aluminium", 1.1), ("Sodium", .4), ("Nitrogen", .15), ("Titanium", .05) },
        [CrustKind.Carbon] = new[] { ("Carbon", 52.0), ("Silicon", 24.0), ("Iron", 8.0), ("Oxygen", 4.0), ("Magnesium", 3.0), ("Aluminium", 3.0), ("Sulphur", 2.0), ("Hydrogen", 1.6), ("Calcium", 1.2), ("Titanium", .8), ("Nitrogen", .4) },
        [CrustKind.Metal] = new[] { ("Iron", 84.0), ("Nickel", 8.0), ("Oxygen", 3.0), ("Silicon", 2.0), ("Sulphur", 1.2), ("Magnesium", 1.0), ("Carbon", .3) },
        [CrustKind.Comet] = new[] { ("Oxygen", 46.0), ("Carbon", 18.0), ("Hydrogen", 8.0), ("Silicon", 9.0), ("Iron", 8.0), ("Magnesium", 5.5), ("Nitrogen", 2.0), ("Sulphur", 2.0), ("Calcium", .6), ("Aluminium", .6) },
    };

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanetDef, Composition> made = new();
    /// <summary>Earth's: what others' ores are measured against.</summary>
    public static readonly Composition Earth = new(new PlanetDef());
    public static Composition Of(PlanetDef d) => made.GetValue(d, p => new Composition(p));

    Composition(PlanetDef d)
    {
        // (bodies differ a little from each other, always in the same way)
        var rnd = new Random(d.Seed ^ 0x5EED); bool known = d.IsEarth; double Vary(double v, double by) => known ? v : v * (1 + by * (rnd.NextDouble() * 2 - 1)); /* (Earth's is known) */ void Put(List<(string what, double pct)> l, string what, double pct) { if (pct > 0) l.Add((what, pct)); }
        double cold = d.Distance / Math.Max(d.Star.Hearth, 3e-5); // (how far out, in distances where sunlight is as on Earth)
        if (d.Kind == PlanetKind.Star && d.Star.Kind >= StarKind.White) { if (d.Star.Kind == StarKind.Neutron) { Put(All, "Neutrons", 95); Put(All, "Protons and electrons", 5); } else if (d.Star.Kind == StarKind.White) { bool heavy = d.Star.Mass > 1.1; Put(All, heavy ? "Oxygen" : "Carbon", heavy ? 60 : 45); Put(All, heavy ? "Neon" : "Oxygen", heavy ? 39 : 54); Put(All, "Helium and hydrogen", 1); } Done(All); return; } // (what is in a black hole nobody can know)
        if (d.Kind == PlanetKind.Star) { Put(All, "Hydrogen", 73.5 - 35 * Math.Clamp(d.Star.Age / d.Star.Life, 0, 1) * .5); Put(All, "Oxygen", .77); Put(All, "Carbon", .29); Put(All, "Iron", .16); Put(All, "Neon", .12); Put(All, "Nitrogen", .09); Put(All, "Helium", 100 - All.Sum(a => a.pct)); Done(All); return; }
        if (d.Kind == PlanetKind.Gas)
        {
            double heavy = Math.Min(.92, 12 * Math.Pow(Math.Max(d.Mass, 1) / 15, .25) / d.Mass), gas = 1 - heavy, ice = cold > 2 ? .64 : .2; Put(All, "Hydrogen", gas * 74); Put(All, "Helium", gas * 26); Put(All, "Water, ammonia and methane", heavy * ice * 100); Put(All, "Rock", heavy * (1 - ice) * 68); Put(All, "Iron and nickel", heavy * (1 - ice) * 32); Done(All);
            double h2 = d.Mass < 40 ? 82 : 88, ch4 = d.Temp < 110 ? d.Mass < 40 ? 2 : .4 : .2; Put(Air, "Hydrogen", h2); Put(Air, "Methane", ch4); Put(Air, "Helium", 100 - h2 - ch4); Done(Air); return;
        }

        // ---------- all of it
        double km = d.RadiusE * PlanetDef.EarthKm, share = d.Kind == PlanetKind.Ice ? Math.Clamp(Vary(.48, .2), .2, .8) : d.Kind == PlanetKind.Water ? Vary(.32, .15) : d.Rules >= 8 && d.Kind == PlanetKind.Rock && d.Kneaded is > .02 and <= .3 && d.Temp < 180 ? Vary(.08, .25) /* (rock under a skin of ice and a sea: Europa) */ : 0, seas = Math.Min(.3, d.Water * Ocean / d.Mass); bool small = km < 250, metalled = d.Iron > .8, dark = cold > 1.4 && d.Kind == PlanetKind.Rock && !metalled && (d.Little ? d.Water > 0 || small : small);
        double ices = Math.Max(share, dark ? d.Little && d.Water > 0 ? seas : Vary(.08, .4) : seas), dry = 1 - ices, carbon = d.Carbon > 0 ? dry * d.Carbon : dry * (dark ? .025 : cold > 2.7 ? Vary(.02, .5) : .0007), metal = small && !metalled ? dry * Math.Max(.05, d.Iron * .4) : dry * d.Iron; double n2 = cold > 25 && d.Kind == PlanetKind.Ice ? ices * .03 : 0, other = cold > 9 ? ices * .06 : 0;
        Put(All, "Rock", (dry - metal - carbon) * 100); Put(All, "Iron and nickel", metal * 100); Put(All, "Water", (ices - n2 - other) * 100); Put(All, "Ammonia and methane", other * 100); Put(All, "Nitrogen", n2 * 100); Put(All, "Carbon", carbon * 100); Done(All);

        // ---------- its crust
        Kind = d.Comet ? CrustKind.Comet : d.Kind == PlanetKind.Ice ? CrustKind.Ice : d.Carbon > 0 ? CrustKind.Carbon : metalled ? CrustKind.Metal : d.Little && !dark && !small ? CrustKind.Basalt : d.Kneaded > .3 ? CrustKind.Sulphur : d.Kneaded > .02 && d.Temp < 180 ? CrustKind.Ice : dark ? CrustKind.Dark : small ? CrustKind.Raw : d.Iron > .55 ? CrustKind.Iron : d.Plates ? CrustKind.Granite : d.Bar < 1e-4 && (d.IsMoon || d.Mass < .05) ? CrustKind.Highlands : CrustKind.Basalt;
        if (Kind == CrustKind.Ice)
        {   // ice as hard as rock; salt from a sea under it, dust that fell on it
            bool young = d.Kneaded > .02 || d.Cracked; double dust = young ? 2 : Vary(14, .6), salt = young ? 4 : 1; Put(Crust, "Rock dust", dust); Put(Crust, "Salts", salt); if (cold > 9) Put(Crust, "Ammonia", Vary(4, .4)); bool far = cold > 20 && Coldest(d) < 45; if (!far && d.Temp < 130) Put(Crust, "Carbon dioxide", Vary(2, .4)); if (far) { Put(Crust, "Nitrogen", Vary(22, .3)); Put(Crust, "Methane", 1); Put(Crust, "Carbon dioxide", 6); } Put(Crust, "Water ice", 100 - Crust.Sum(c => c.pct));
        }
        else
        {
            double more = Kind == CrustKind.Basalt ? Math.Clamp((.33 - d.Iron) * 60, -6, 12) : 0; // (what iron did not sink to the core is still in the rock: Mars's is red with it)
            foreach (var (what, pct) in Rocks[Kind]) Put(Crust, what, what == "Oxygen" ? pct : what == "Iron" ? Math.Max(1, Vary(pct, .08) + more) : Vary(pct, what == "Titanium" ? .5 : .08)); double o = Of("Oxygen"), rest = Crust.Sum(c => c.pct) - o, want = 100 - o - .5; for (int i = 0; i < Crust.Count; i++) if (Crust[i].what != "Oxygen") Crust[i] = (Crust[i].what, Crust[i].pct * want / rest);
        }
        Done(Crust);

        // ---------- what lies frozen on it, where it is coldest
        double pole = Coldest(d); var air = Atmosphere.Of(d); double[] make = air.Make; double sum = Math.Max(1e-12, make.Sum()); double Part(int s) => air.Bar * make[s] / sum; bool any = d.Water > 0 || ices > 0 || d.Kind == PlanetKind.Ice || d.IsMoon || cold > 1.2 || d.Mass < .06;
        if (any && (d.Bar > 1e-4 ? pole < 273 : pole < 150)) Put(Ices, "Water ice", pole); if (d.Kneaded > .3 && pole < 125) Put(Ices, "Sulphur dioxide frost", pole);
        if (d.Bar > 1e-4 ? pole < Frost(Part(Substance.CO2)) : cold > 2.7 && pole < 80 && d.Kneaded <= .02 && !d.Cracked) Put(Ices, "Dry ice (carbon dioxide)", pole); if (d.Bar < 1e-4 && cold > 9 && pole < 75) Put(Ices, "Ammonia ice", pole); if (d.Bar < 1e-4 && cold > 20 && pole < 45) { Put(Ices, "Methane ice", pole); if (pole < 42) Put(Ices, "Nitrogen ice", pole); }

        // ---------- its air
        if (d.Bar >= 1e-4) { string[] n = { "Hydrogen", "Oxygen", "Nitrogen", "Argon", "Carbon dioxide" }; for (int i = 0; i < n.Length; i++) Put(Air, n[i], 100 * make[i] / sum); Done(Air); }
    }
    /// <summary>How cold it gets (K, a year's mean): its poles under air; without any its poles and the bottoms of their craters.</summary>
    public static double Coldest(PlanetDef d) => d.Bar >= 1e-4 ? Math.Max(d.Temp * .3, d.Temp - d.Spread * .75 - (d.Bar < .1 ? 20 : 0)) : d.Temp * (d.Distance / Math.Sqrt(d.Star.Light) < 2 ? .4 : .78);
    /// <summary>At what temperature carbon dioxide freezes out under this much of it (bar): 195 K at 1, 148 at Mars's 0.006.</summary>
    static double Frost(double bar) => bar < 1e-9 ? 0 : CubePlanet.Frost.DryIceAt(bar);
    static void Done(List<(string what, double pct)> l)
    {
        double s = l.Sum(q => q.pct); for (int i = 0; i < l.Count; i++) l[i] = (l[i].what, l[i].pct * (s > 100 || s < 98 ? 100 / s : 1)); l.RemoveAll(q => q.pct < .005); l.Sort((a, b) => b.pct.CompareTo(a.pct));
    }
    public static string Percent(double p) => p >= 10 ? $"{p.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} %" : p >= 1 ? $"{p.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} %" : $"{p.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} %";
    /// <summary>Its crust in a few words.</summary>
    public string About => Kind switch
    {
        CrustKind.Granite => "Granite lands, basalt under the seas", CrustKind.Basalt => "Basalt: lava that cooled", CrustKind.Highlands => "Bright highlands, dark lava plains", CrustKind.Iron => "Thin rock over a big iron core", CrustKind.Sulphur => "Lava and sulphur from its volcanoes",
        CrustKind.Raw => "Raw stone with bits of metal, never melted", CrustKind.Dark => "Dark raw stone with water and carbon", CrustKind.Ice => "Ice as hard as rock", CrustKind.Carbon => "Graphite, silicon carbide and tar", CrustKind.Metal => "Bare metal: a core without its rock", CrustKind.Comet => "A black crust over dirty ice", _ => "No crust",
    };
}
