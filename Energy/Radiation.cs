using System.Globalization;

namespace CubePlanet;

/// <summary>A block that gives off radiation.</summary>
public interface IRadiant
{
    /// <summary>How strong (uSv/h a metre from it, with nothing between), where it comes from, and the cells that belong to it and don't count as shield (null: only its own).</summary>
    (double at1m, V3 from, HashSet<long> own) Strength(BlockEntity e);
    string RadiantName { get; }
}

/// <summary>
/// How much radiation there is at a place (uSv/h), shown beside pressure and temperature. It only shows: nobody is harmed. On Earth's ground 0.11, more than half of it from the rock.
/// <list type="bullet">
/// <item><b>Cosmic rays</b>: 77 between the planets. The ground under one's feet hides half of them (the Moon: 57), air takes them by its weight overhead: Mars's thin air half, Earth's all but a
/// thousandth. A magnetic field turns most away, at the equator more than at the poles. A metre of rock overhead leaves a fifth.</item>
/// <item><b>Belts</b>: a field also keeps what it catches. Round Jupiter that is 1.5 Sv an hour at Io, a seventh of it at Europa, next to nothing at Callisto; round Earth two thin belts. A
/// metre of anything solid stops it.</item>
/// <item><b>The star's own particles</b>, with the square of the distance; the <b>rock</b>, by what it is made of; uranium ore close by.</item>
/// <item><b>Reactors, fuel, plutonium</b> (<see cref="IRadiant"/>): with the square of the distance, through all that lies between: 40 g/cm^2 take it down to a third, so that two metres of concrete
/// leave a hundred-thousandth.</item>
/// </list>
/// </summary>
public static class Radiation
{
    /// <summary>g/cm^2 that take it down to a third (1/e): what comes out of reactors, cosmic rays, the belts' and the star's particles.</summary>
    public const double Hard = 40, Cosmic = 157, Soft = 10;
    /// <summary>The blocks that give it off (EnergyNet finds them when it looks through all machines).</summary>
    internal static readonly List<BlockEntity> Known = new();
    /// <summary>The last reading (uSv/h) and what most of it comes from.</summary>
    public static double Now { get; private set; }
    public static string From { get; private set; } = "";
    static readonly V3[] Ways = Enumerable.Range(0, 14).Select(i => i < 6 ? new V3(i == 0 ? 1 : i == 1 ? -1 : 0, i == 2 ? 1 : i == 3 ? -1 : 0, i == 4 ? 1 : i == 5 ? -1 : 0) : M.Nrm(new V3((i - 6 & 1) * 2 - 1, (i - 6 >> 1 & 1) * 2 - 1, (i - 6 >> 2) * 2 - 1))).ToArray();

    /// <summary>A magnetic field (1: Earth's): a molten core of iron that is stirred, so a body big enough that turns in some days; all giants have one.</summary>
    public static double Field(PlanetDef d) => d.Kind == PlanetKind.Gas ? 1 : d.Kind == PlanetKind.Star || d.Mass < .3 || d.Day > 200 || d.Iron < .05 ? 0 : Math.Min(1.5, Math.Pow(d.Mass, .6) * Math.Min(1, Math.Sqrt(48 / d.Day)));
    static readonly (double l, double v)[] Giant = { (1, 1e4), (1.5, 1e7), (2.5, 1e7), (5.9, 1.5e6), (9.4, 2.25e5), (15, 3300), (26.3, 4), (50, .01) }, Small = { (1.03, .01), (1.1, 20), (1.3, 3000), (1.6, 2e4), (2.4, 1500), (3, 2000), (4.5, 1e4), (7, 100), (10, .1) };
    static double Read((double l, double v)[] t, double l)
    {
        if (l <= t[0].l) return t[0].v; for (int i = 1; i < t.Length; i++) if (l < t[i].l) { double k = Math.Log(l / t[i - 1].l) / Math.Log(t[i].l / t[i - 1].l); return Math.Exp(Math.Log(t[i - 1].v) + k * Math.Log(t[i].v / t[i - 1].v)); } return 0;
    }
    /// <summary>What a planet's belts give l of its radii from its middle. Jupiter's are fed by Io's volcanoes; a lighter giant's field holds far less (Saturn: a four-hundredth).</summary>
    public static double Belt(PlanetDef d, double l) => d.Kind == PlanetKind.Gas ? Read(Giant, l) * Math.Min(3, Math.Pow(d.Mass / 318, 5)) : Field(d) is > 0 and var f ? Read(Small, l) * f : 0;
    /// <summary>Of the rock (uSv/h): granite has gathered uranium and thorium, what came up from deeper has not, ice has none.</summary>
    public static double Rock(PlanetDef d) => d.NoGround ? 0 : Composition.Of(d).Kind switch { Composition.CrustKind.Granite => .07, Composition.CrustKind.Basalt => .03, Composition.CrustKind.Ice or Composition.CrustKind.Comet or Composition.CrustKind.Metal => .001, Composition.CrustKind.Raw or Composition.CrustKind.Dark => .01, _ => .02 };

    /// <summary>From the sky over a body, with nothing built overhead: cosmic rays and particles (belts, the star), for air of x g/cm^2 above, r radii from its middle, at a sine of latitude, au from the star. belt: how far out it is for the belts, if not r.</summary>
    public static (double cosmic, double belts, double star) Sky(PlanetDef d, double x, double r, double sinLat, double au, double? belt = null)
    {
        r = Math.Max(r, 1); double seen = d.Kind == PlanetKind.Star ? 1 : .5 * (1 + Math.Sqrt(Math.Max(0, 1 - 1 / (r * r)))), f = Math.Min(1, Field(d)) / (r * r), turn = 1 - .75 * f * (1 - sinLat * sinLat);
        double c = 77 * (1 - .52 * (1 - seen)) * (.5 * Math.Exp(-x / Cosmic) + .5 * Math.Exp(-x / 6)) * (1 - (1 - turn) * Math.Exp(-x / 400));
        double b = d.Kind == PlanetKind.Star ? 0 : Belt(d, belt ?? r); if (d.IsMoon) b += Belt(d.Round.Planet, d.Round.Km / (d.Round.Planet.RadiusE * PlanetDef.EarthKm)); return (c, b * Math.Exp(-x / 5), 3 / Math.Max(1e-6, au * au) * Math.Exp(-x / 5) * (1 - .9 * f));
    }
    /// <summary>On a body's bare ground (the map).</summary>
    public static double Ground(PlanetDef d) { double x = d.NoGround ? 0 : d.Bar * 1e4 / Math.Max(d.Gravity, 1e-3); var (c, b, s) = Sky(d, x, 1, .5, d.Distance); return c + b + s + Rock(d); }

    static readonly List<Vessel> near = new();
    /// <summary>What a block holds back (g/cm^2 a metre) where w is; planet: it is the planet's, not a vessel's.</summary>
    static double MassAt(V3 w, HashSet<long> own, long self, out bool planet)
    {
        planet = false; if (!World.Void && BlockPos.TryAt(w.X, w.Y, w.Z, out var p) && p.Loaded) { int id = p.Id; if (id != 0) { long k = p.Key; if (k == self || own != null && own.Contains(k)) return 0; planet = true; return (DEFS[id]?.Mass ?? 0) / 10; } }
        foreach (var v in near) { v.CellAtLocal(v.ToLocal(w), out int x, out int y, out int z); int id = v.Get(x, y, z); if (id == 0) continue; long k = v.At(x, y, z).Key; return k == self || own != null && own.Contains(k) ? 0 : (DEFS[id]?.Mass ?? 0) / 10; }
        return 0;
    }
    /// <summary>g/cm^2 between two places.</summary>
    static double Between(V3 a, V3 b, HashSet<long> own, long self, double air) { V3 d = b - a; double l = d.Len, g = 0; int n = Math.Max(1, (int)(l / (l > 120 ? 1 : .25))); d = d / n; for (int i = 0; i < n && g < 1600; i++) g += Math.Max(air, MassAt(a + d * (i + .5), own, self, out _)) * l / n; return g; }

    /// <summary>At p now (uSv/h); from: what most of it comes from.</summary>
    public static double At(V3 p, out string from)
    {
        var d = World.Planet; double r = Math.Max(p.Len, 1); V3 up = p / r; var air = Atmosphere.Outside(r); near.Clear(); foreach (var v in Vessels.All) if (v.Count > 0 && (v.ToWorld(v.CoM) - p).Len < 1500) near.Add(v);
        // ---------- what comes from the sky, through air and whatever is overhead (far from any ground: all round)
        var (cosmic, belt, star) = Sky(d, air.Bar * 1e4 / Math.Max(d.Gravity, 1e-3), r / Math.Max(World.R, 1), up.Y, Math.Max(Orrery.SunKm, 1) / 149.598e6, d.Kind == PlanetKind.Gas || World.Void ? null : Math.Max(1, (r - Atmosphere.Top) / World.R) /* (the game's air is as high as Earth's, the planet is not: the belts begin over it, and low orbits lie under them, as they really do) */);
        bool low = !World.Void && r < World.R * 1.2; double deep = 0, thin = 0, w = 0; int rock = 0; foreach (var way in Ways)
        {
            double up0 = M.Dot(way, up), g = 0; bool counts = !low || up0 > .2, hit = false; for (double s = .5; s < (counts ? 24 : 3); s += 1) { double m = MassAt(p + way * s, null, long.MinValue, out bool planet); if (m > 120 && planet && s < 3 && !hit) { hit = true; rock++; } g += m; if (g > 2000) break; }
            if (!counts) continue; double k = low ? up0 : 1; w += k; deep += k * Math.Exp(-g / Cosmic); thin += k * Math.Exp(-g / Soft);
        }
        cosmic *= deep / w; belt *= thin / w; star *= thin / w; double ground = Rock(d) * Math.Min(1.6, rock / 5.0);
        // ---------- what is near: ore, reactors
        double sum = 0, best = 0, ore = 0; string name = null; if (UraniumOre > 0 && !World.Void) for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) for (int z = -3; z <= 3; z++) if (BlockPos.TryAt(p.X + x, p.Y + y, p.Z + z, out var b) && b.Loaded && b.Id == UraniumOre) ore += 1.5 / Math.Max(1, x * x + y * y + z * z);
        double thick = air.Density / 10; foreach (var e in Known)
        {
            if (BEH[e.BlockId] is not IRadiant q || !BlockStates.entities.TryGetValue(e.Pos.Key, out var now) || now != e) continue; var (s, at, own) = q.Strength(e); if (s <= 0) continue; double far = Math.Max(1, (at - p).Len), bare = s / (far * far); if (far > 1200 || bare < 1e-3) continue;
            double v = bare * Math.Exp(-Between(at, p, own, own == null ? e.Pos.Key : long.MinValue, thick) / Hard); sum += v; if (v > best) { best = v; name = q.RadiantName; }
        }
        double all = cosmic + belt + star + ground + ore + sum, most = Math.Max(Math.Max(cosmic, belt), Math.Max(Math.Max(star, ground + ore), best));
        from = most == best ? name : most == cosmic ? "COSMIC RAYS" : most == belt ? "RADIATION BELT" : most == star ? "THE STAR" : ore > ground ? "URANIUM ORE" : "THE ROCK"; return all;
    }
    static string N(double v) => v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00", CultureInfo.InvariantCulture);
    /// <summary>A dose rate with its unit.</summary>
    public static string Text(double usv) => usv < 999.5 ? $"{N(usv)} \u00B5Sv/h" : usv < 999.5e3 ? $"{N(usv / 1e3)} milliSv/h" : $"{N(usv / 1e6)} Sv/h";
    /// <summary>A dose rate as a number and its unit apart (the dial).</summary>
    public static (string num, string unit) Parts(double usv) => usv < 999.5 ? (N(usv), "\u00B5SV/H") : usv < 999.5e3 ? (N(usv / 1e3), "MILLISV/H") : (N(usv / 1e6), "SV/H");
    /// <summary>For the line under the compass: the number; from 100 uSv/h on what it comes from; and how long it would take to kill (5 Sv), if that is less than a day.</summary>
    public static string Line(V3 p)
    {
        Now = At(p, out string f); From = f; double hours = 5e6 / Math.Max(Now, 1e-9); string t = hours >= 1 ? $"{hours:0} H" : hours * 60 >= 1 ? $"{hours * 60:0} MIN" : $"{Math.Max(1, hours * 3600):0} S";
        return $"RADIATION {Text(Now)}{(Now < 100 ? "" : hours < 24 ? $" ({f}: DEADLY IN {t})" : $" ({f})")}";
    }
}
