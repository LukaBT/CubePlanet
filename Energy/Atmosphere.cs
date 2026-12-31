using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// What surrounds a block: pressure, temperature and which gas. Machines ask this instead of assuming 1 bar of air:
/// <list type="bullet">
/// <item>Inside a sealed room (behind a valve, see <see cref="GasRooms"/>) it is that room's gas: pump one empty and it is a vacuum
/// chamber, fill it with air and it is a habitat.</item>
/// <item>Outside it is the planet's atmosphere (a world setting: Earth-like air, thin Mars-like carbon dioxide, crushing hot Venus-like
/// carbon dioxide, or none). The preset's pressure is at the surface (r = R). Above it, two parts:
/// <list type="number">
/// <item>The real isothermal barometric formula in the planet's own gravity (<see cref="PlanetBody"/>: Earth's density times the
/// factor for 9.81 m/s^2, so GM = 9.81 R^2 and g falls as 1 / r^2): p = p0 exp(-(GM M / R T) (1 / R - 1 / r)); close to the ground the
/// usual p0 exp(-h / H), H = R T / (M g) = 8.6 km for air at 20 C (blocks are metres). Underground gravity falls linearly and the
/// pressure rises: p0 exp((g0 M / R T) (R^2 - r^2) / 2R).</item>
/// <item>A top: the air ends at a height and is exactly 0 above it (<see cref="Top"/>). The top is where the real formula falls to
/// <see cref="CutRatio"/> (a 100,000th) of the surface pressure: on an Earth-sized planet (radius 6,371 km) that is 100 km, where it
/// jumps from 0.00001 bar to nothing. A small planet with Earth's gravity never gets that thin (the real air levels off at
/// p0 exp(-R / 8.6 km): 0.88 bar at radius 1200), so there the top is a game height instead: 0.22 R, or above the clouds; whichever
/// is lower. Below 40% of the top the pressure is the real one; above it is also multiplied by (cut / real(top))^(s^2),
/// s = (x - 0.4) / 0.6, x = height / top, which brings it smoothly down to the same 0.00001 of the surface at the top. Where the real
/// air already reaches that at the top (radius over about 550 km) nothing is changed: the real air, cut at the top.</item>
/// </list></item>
/// </list>
/// </summary>
public static class Atmosphere
{
    /// <summary>One standard atmosphere (bar) and the standard sea-level air density (kg/m^3): units to measure by (where water boils at 1 atm,
    /// how thick air is against Earth's), never the air of the world being played: that is <see cref="Outside(double)"/>. With
    /// <see cref="PlanetBody.G0"/> the only places these numbers are written (EarthNumbersTest).</summary>
    public const double Atm = 1.01325, StdDensity = 1.225;
    /// <summary>A planet's atmosphere at sea level: pressure (bar), temperature (K), the gas, how strong its natural wind is.</summary>
    /// <summary>Comp: what it is made of (fractions by mol of hydrogen, oxygen, nitrogen, argon, carbon dioxide; null: the label's own).</summary>
    public sealed record Preset(string Key, string Name, double Bar, double T, int Gas, double Wind, double[] Comp = null)
    {
        public double[] Make => Comp ?? CubePlanet.Gas.CompOf(Gas) ?? new double[Substance.Count];
    }
    public static readonly Preset[] Presets =
    {
        new("earth", "Earth-like air (1 bar)", Atm, 293, CubePlanet.Gas.Air, 1),
        new("mars", "Mars-like (0.006 bar CO2)", .006, 210, CubePlanet.Gas.CarbonDioxide, 1, new[] { 0, .0013, .027, .02, .9517 }),
        new("venus", "Venus-like (92 bar CO2, 464 C)", 92, 737, CubePlanet.Gas.CarbonDioxide, .1, new[] { 0, 0, .035, .0001, .9649 }),
        new("none", "None (vacuum)", 0, 293, 0, 0),
    };
    public static int Index;
    public static Preset Planet => Own ?? Presets[Math.Clamp(Index, 0, Presets.Length - 1)];
    /// <summary>The air of a planet made from its values (World.Planet): it is what it is, not a setting. Null: the setting's.</summary>
    public static Preset Own;
    /// <summary>Is there any air to see (a planet made from its values without air has none: a black sky, no glow round it).</summary>
    public static bool Airless => Own != null && Own.Bar < Vacuum;
    /// <summary>Has it clouds (<see cref="Clouds"/>)?</summary>
    public static bool Cloudy => Clouds.Now != null;
    public static Preset Of(PlanetDef p) => p.Bar < 1e-4 ? new("own", "None (vacuum)", 0, p.Temp, 0, 0)
        : p.Life ? new("own", $"{p.Name}'s air ({p.Bar:0.00} bar)", p.Bar, p.Temp, CubePlanet.Gas.Air, 1) : p.Temp < 150 ? new("own", $"{p.Name}'s air ({p.Bar:0.###} bar of nitrogen)", p.Bar, p.Temp, CubePlanet.Gas.Nitrogen, 1) // (so cold that carbon dioxide is snow: as on Titan)
        : new("own", $"{p.Name}'s air ({p.Bar:0.###} bar of carbon dioxide)", p.Bar, p.Temp, CubePlanet.Gas.CarbonDioxide, p.Bar > 20 ? .1 : 1, new[] { 0, .0005, .03, .01, .9595 });
    /// <summary>Below this a place counts as vacuum (bar).</summary>
    public const double Vacuum = 1e-4;
    /// <summary>Oxygen partial pressure fire needs (bar): air at sea level has 0.21; fire dies out in thin air or without oxygen.</summary>
    public const double BurnO2 = .1;

    /// <summary>The surroundings at one place.</summary>
    /// <summary>Comp: the gas's make-up (fractions by mol; null: its label's own).</summary>
    public readonly record struct Air(double Bar, double T, int Gas, bool Indoor, double[] Comp = null)
    {
        public bool IsVacuum => Bar < Vacuum;
        /// <summary>What it is made of (null: nothing).</summary>
        public double[] Make => Comp ?? CubePlanet.Gas.CompOf(Gas);
        /// <summary>Partial pressure of oxygen (bar).</summary>
        public double O2Bar => Gas > 0 && Make is { } c ? Bar * c[Substance.O2] / Math.Max(1e-12, c.Sum()) : 0;
        /// <summary>Density, kg/m^3 (pV = nRT).</summary>
        public double Density => Gas > 0 ? Bar * 1e5 * (Make is { } c ? Substance.MolarMass(c) : CubePlanet.Gas.MolarMass[Gas]) / (8.314 * T) : 0;
        /// <summary>Gas per m^3, mol.</summary>
        public double MolPerM3 => Bar * 1e5 / (8.314 * T);
        public string Text => IsVacuum ? "VACUUM" : $"{CubePlanet.Gas.Name(Gas).ToUpperInvariant()} {Bar:0.00} BAR {T - 273.15:0} C{(Indoor ? " (IN A ROOM)" : "")}";
    }

    /// <summary>Air density at sea level on Earth (20 C), kg/m^3: what wind turbines are rated for.</summary>
    public static double EarthDensity => Atm * 1e5 * CubePlanet.Gas.MolarMass[CubePlanet.Gas.Air] / (8.314 * 293);

    /// <summary>The surroundings of a block: a sealed gas room around it, else the planet's atmosphere there.</summary>
    public static Air At(BlockPos p)
    {
        var room = RoomAt(p);
        // (its temperature is the room's heat's, GasRoom.Temp: the gas law's own T stays 293 K. The HUD said 20 C over a frozen lake.)
        if (room != null) return new Air(room.Bar, room.Temp, room.Mol > 0 ? room.Gas : 0, true, room.Mol > 0 ? room.C.GasComp() : null);
        return Outside(p);
    }
    /// <summary>The sealed room whose gas surrounds a block (null: the planet's air).</summary>
    public static GasRoom RoomAt(BlockPos p)
    {
        var room = GasRooms.Around(p);
        // just loaded, a vessel's rooms know their cells again only once filled (a station's hall of millions of cells takes seconds): till
        // then a point on it breathes the biggest of its rooms not filled yet (the HUD said NO AIR in a station's hall for its first seconds)
        if (room == null && p.V != 0) foreach (var r in GasRooms.All.Values) if (r.Valve.V == p.V && r.Cells == null && (room == null || r.Free > room.Free)) room = r;
        return room;
    }

    /// <summary>The planet's atmosphere at a block (ignores rooms).</summary>
    public static Air Outside(BlockPos p) => p.InCore ? Outside(R * .5) : Outside(p.Center.Len);
    /// <summary>The planet's atmosphere at a distance r from the planet's centre.</summary>
    public static Air Outside(double r)
    {
        var pl = Planet; if (pl.Bar <= 0 || pl.Gas <= 0) return new Air(0, pl.T, 0, false);
        return new Air(pl.Bar * Ratio(r, R, Top, CubePlanet.Gas.MolarMass[pl.Gas], pl.T), pl.T, pl.Gas, false, pl.Make);
    }

    /// <summary>How much colder it is at r than at the ground (a share of the absolute temperature): air that rises spreads out and cools, by T ~ p^0.19 as it turns over (moist, or carbon dioxide),
    /// up to where it is thin enough to lose its heat to space, some 0.2 bar on every world with a thick atmosphere: Earth 0.74 of the ground's, Venus's clouds at 1 bar 0.42 (66 C over a ground of
    /// 464). (Pressure and density are still counted at the ground's temperature all the way up.)</summary>
    public static double Cooler(double r) { double p0 = Planet.Bar; return p0 <= .2 ? 1 : Math.Pow(Math.Max(Math.Min(Outside(r).Bar, p0), .2) / p0, .19); }

    /// <summary>How much air is above a point r from the centre, as a share of the planet's own surface (0..1, more underground): the
    /// pressure ratio (pressure is the weight of the air above). The sky's brightness, haze, sunset colour and the glow seen from space
    /// follow it. A planet without air is drawn with an air-like sky (its pressure ratio as if it had air).</summary>
    public static double SkyAir(double r)
    {
        var pl = Planet; int gas = pl.Gas > 0 ? pl.Gas : CubePlanet.Gas.Air; if (Own != null && pl.Bar < Vacuum) return 0; // (a planet that is what it is: a black sky without air, a dim one in thin air)
        double k = Ratio(r, R, Top, CubePlanet.Gas.MolarMass[gas], pl.T); return Own == null ? k : pl.Bar > Atm ? Math.Min(1, k * pl.Bar / Atm) : k * Math.Min(1, Math.Pow(pl.Bar, .16)); // (one bar of air over one makes a sky as bright as Earth's, however much more there is under it: over Venus's clouds it was as dark as in space)
    }
    /// <summary>Above the top the air is 0; just under it, this share of the surface pressure. The fade starts at FadeFrom of the top.</summary>
    public const double CutRatio = 1e-5, FadeFrom = .4;
    /// <summary>Height of the top of the air above the surface (m) for this planet and its air.</summary>
    public static double Top => TopFor(R, HMAX, MolarMassOf(Planet), Planet.T);
    static double MolarMassOf(Preset pl) => CubePlanet.Gas.MolarMass[pl.Gas > 0 ? pl.Gas : CubePlanet.Gas.Air];
    /// <summary>Where the real formula falls to CutRatio of the surface (radius rad, gas of molar mass m at t K), but never above the game
    /// height (0.22 rad, or above the clouds for terrain up to hmax).</summary>
    public static double TopFor(double rad, double hmax, double m, double t)
    {
        double cloudBase = hmax * 1.05 + 12, cloudThick = Math.Max(90, hmax * .9);
        double game = Math.Max(rad * .22, cloudBase + cloudThick + 90);
        double k = m * PlanetBody.Surface * rad / (8.314 * t), need = Math.Log(1 / CutRatio); // the real ratio far out is exp(-k)
        return k > need ? Math.Min(game, rad / (1 - need / k) - rad) : game;
    }
    /// <summary>p(r) / p(R) on a planet of radius rad whose air ends at top (m above the surface), for a gas of molar mass m (kg/mol) at
    /// temperature t (K): the real formula, brought down above 40% of the top to CutRatio at the top where it does not get there by itself,
    /// and 0 from the top up (see the class comment).</summary>
    public static double Ratio(double r, double rad, double top, double m, double t, double g = -1)
    {
        if (r >= rad + top) return 0; // (not r - rad >= top: that rounds below top at r = rad + top)
        double h = r - rad;
        double real = RealRatio(r, rad, m, t, g), x = h / Math.Max(top, 1);
        if (x <= FadeFrom) return real;
        double atTop = RealRatio(rad + top, rad, m, t, g);
        if (atTop <= CutRatio) return real;
        double sq = (x - FadeFrom) / (1 - FadeFrom); sq *= sq;
        return real * Math.Pow(CutRatio / atTop, sq);
    }
    /// <summary>The real isothermal barometric formula with GM = g rad^2 (g: the surface gravity, this planet's when below 0; 1 / r^2 above the ground, linear below).</summary>
    public static double RealRatio(double r, double rad, double m, double t, double g = -1)
    {
        double k = m / (8.314 * t); rad = Math.Max(rad, 1); if (g < 0) g = PlanetBody.Surface;
        double e = r >= rad ? -k * g * rad * rad * (1 / rad - 1 / r) : k * g * (rad * rad - r * r) / (2 * rad);
        return Math.Exp(Math.Min(e, 700));
    }

    /// <summary>Can fire burn here (enough oxygen around)?</summary>
    public static bool CanBurn(BlockPos p) => At(p).O2Bar >= BurnO2;
    /// <summary>CanBurn for a machine, looked up again once a second (thousands of coal generators ask every tick).</summary>
    public static bool CanBurn(BlockEntity e)
    {
        double now = Kinetics.Clock; int stamp = Index * 1000000 + GasRooms.Ver % 1000000; // the planet's air or the sealed rooms changed: look again
        lock (burnCache)
        {
            if (burnCache.TryGetValue(e.Pos.Key, out var c) && now >= c.t && now - c.t < 1 && c.stamp == stamp) return c.ok;
            bool ok = CanBurn(e.Pos); burnCache[e.Pos.Key] = (now, stamp, ok); return ok;
        }
    }
    static readonly Dictionary<long, (double t, int stamp, bool ok)> burnCache = new(); // not saved: only spares the lookups

    /// <summary>Share of sunlight that gets through the air to the ground, relative to Earth's sea level (1): more in a vacuum (1.36:
    /// the full 1361 W/m^2 instead of ~1000), almost none under 92 bar of carbon dioxide. Beer-Lambert on the air column (p / g).</summary>
    public static double SunThrough(BlockPos p)
    {
        var a = Outside(p); double g = Math.Max(WaterMachines.G(p), .01), col = a.Bar * WaterMachines.G0 / g, col0 = Atm;
        return Math.Exp(-.3083 * (col - col0));
    }

    public static JsonNode Save() => Planet.Key;
    public static void Load(JsonNode n)
    {
        string k = n == null ? "earth" : (string)n; int i = Array.FindIndex(Presets, x => x.Key == k); Index = i < 0 ? 0 : i;
    }
}
