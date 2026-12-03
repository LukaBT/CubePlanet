using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// What surrounds a block: pressure, temperature and which gas. Machines ask this instead of assuming 1 bar of air:
/// <list type="bullet">
/// <item>Inside a sealed gas room (a big gas tank, see <see cref="GasRooms"/>) it is that room's gas: pump one empty and it is a vacuum
/// chamber, fill it with air and it is a habitat.</item>
/// <item>Outside it is the planet's atmosphere (a world setting: Earth-like air, thin Mars-like carbon dioxide, crushing hot Venus-like
/// carbon dioxide, or none), worked out from the world itself (<see cref="PlanetBody"/>): the planet has Earth's density times the
/// factor that makes surface gravity 9.81 m/s^2, so g(r) = GM / r^2 above the ground (GM = 9.81 R^2) and g0 r / R below it. The preset's
/// pressure is at the surface (r = R); everywhere else the isothermal barometric formula with that gravity (dp / dr = -rho g, rho = p M / R T):
/// above the ground p = p0 exp(-(GM M / R T) (1 / R - 1 / r)), below it p = p0 exp((g0 M / R T) (R^2 - r^2) / 2R). Close to the ground this is
/// the usual p0 exp(-h / H), H = R T / (M g) = 8.6 km for air at 20 C (blocks are metres). It never reaches a vacuum: far out it tends to
/// p0 exp(-R / 8.6 km) (0.87 bar on a radius 1200 planet, 0.0003 bar at radius 70,000): a small planet with Earth's gravity really does keep
/// thick air far above it.</item>
/// </list>
/// </summary>
public static class Atmosphere
{
    /// <summary>A planet's atmosphere at sea level: pressure (bar), temperature (K), the gas, how strong its natural wind is.</summary>
    public sealed record Preset(string Key, string Name, double Bar, double T, int Gas, double Wind);
    public static readonly Preset[] Presets =
    {
        new("earth", "Earth-like air (1 bar)", 1.01325, 293, CubePlanet.Gas.Air, 1),
        new("mars", "Mars-like (0.006 bar CO2)", .006, 210, CubePlanet.Gas.CarbonDioxide, 1),
        new("venus", "Venus-like (92 bar CO2, 464 C)", 92, 737, CubePlanet.Gas.CarbonDioxide, .1),
        new("none", "None (vacuum)", 0, 293, 0, 0),
    };
    public static int Index;
    public static Preset Planet => Presets[Math.Clamp(Index, 0, Presets.Length - 1)];
    /// <summary>Below this a place counts as vacuum (bar).</summary>
    public const double Vacuum = 1e-4;
    /// <summary>Oxygen partial pressure fire needs (bar): air at sea level has 0.21; fire dies out in thin air or without oxygen.</summary>
    public const double BurnO2 = .1;

    /// <summary>The surroundings at one place.</summary>
    public readonly record struct Air(double Bar, double T, int Gas, bool Indoor)
    {
        public bool IsVacuum => Bar < Vacuum;
        /// <summary>Partial pressure of oxygen (bar).</summary>
        public double O2Bar => Gas > 0 ? Bar * CubePlanet.Gas.O2Fraction[Gas] : 0;
        /// <summary>Density, kg/m^3 (pV = nRT).</summary>
        public double Density => Gas > 0 ? Bar * 1e5 * CubePlanet.Gas.MolarMass[Gas] / (8.314 * T) : 0;
        /// <summary>Gas per m^3, mol.</summary>
        public double MolPerM3 => Bar * 1e5 / (8.314 * T);
        public string Text => IsVacuum ? "VACUUM" : $"{CubePlanet.Gas.Name(Gas).ToUpperInvariant()} {Bar:0.00} BAR {T - 273.15:0} C{(Indoor ? " (SEALED ROOM)" : "")}";
    }

    /// <summary>Air density at sea level on Earth (20 C), kg/m^3: what wind turbines are rated for.</summary>
    public static double EarthDensity => 1.01325e5 * CubePlanet.Gas.MolarMass[CubePlanet.Gas.Air] / (8.314 * 293);

    /// <summary>The surroundings of a block: a sealed gas room around it, else the planet's atmosphere there.</summary>
    public static Air At(BlockPos p)
    {
        var room = GasRooms.Around(p);
        if (room != null) return new Air(room.Bar, room.T, room.Mol > 0 ? room.Gas : 0, true);
        return Outside(p);
    }

    /// <summary>The planet's atmosphere at a block (ignores rooms).</summary>
    public static Air Outside(BlockPos p) => p.Core ? Outside(R * .5) : Outside(p.Center.Len);
    /// <summary>The planet's atmosphere at a distance r from the planet's centre.</summary>
    public static Air Outside(double r)
    {
        var pl = Planet; if (pl.Bar <= 0 || pl.Gas <= 0) return new Air(0, pl.T, 0, false);
        return new Air(pl.Bar * PressureRatio(r, CubePlanet.Gas.MolarMass[pl.Gas], pl.T), pl.T, pl.Gas, false);
    }
    /// <summary>p(r) / p(R) for an isothermal gas of molar mass m (kg/mol) at temperature t (K) in the planet's gravity (see the class
    /// comment): inverse square above the ground, linear below it.</summary>
    public static double PressureRatio(double r, double m, double t)
    {
        double k = m / (8.314 * t), rr = Math.Max(R, 1);
        double e = r >= rr ? -k * PlanetBody.Mu * (1 / rr - 1 / r) : k * PlanetBody.G0 * (rr * rr - r * r) / (2 * rr);
        return Math.Exp(Math.Min(e, 700));
    }

    /// <summary>Can fire burn here (enough oxygen around)?</summary>
    public static bool CanBurn(BlockPos p) => At(p).O2Bar >= BurnO2;
    /// <summary>CanBurn for a machine, looked up again once a second (thousands of coal generators ask every tick).</summary>
    public static bool CanBurn(BlockEntity e)
    {
        double now = Kinetics.Clock; int stamp = Index * 1000000 + GasRooms.All.Count; // the planet's air or the sealed rooms changed: look again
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
        var a = Outside(p); double g = Math.Max(WaterMachines.G(p), .01), col = a.Bar * WaterMachines.G0 / g, col0 = 1.01325;
        return Math.Exp(-.3083 * (col - col0));
    }

    public static JsonNode Save() => Planet.Key;
    public static void Load(JsonNode n)
    {
        string k = n == null ? "earth" : (string)n; int i = Array.FindIndex(Presets, x => x.Key == k); Index = i < 0 ? 0 : i;
    }
}
