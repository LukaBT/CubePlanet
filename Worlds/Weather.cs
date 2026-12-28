using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// The weather: what it is at a place and an hour follows from the planet, the place and the hour alone. Nothing is drawn by lot while one plays, nothing is saved, and any hour to come can be asked for.
/// <list type="bullet">
/// <item><b>Latitude</b>: rising, wet air at the equator and round 60 degrees, dry air coming down round 30 and at the poles (the climate the land was made by: <see cref="PlanetTerrain"/>); easterly winds
/// near the equator and the poles, westerly ones between, which carry the weather along.</item>
/// <item><b>The time of year</b>: the belts follow the sun north and south; the lows of the middle latitudes are strongest in winter, thunderstorms in summer; near its star a dry planet's dust rises.</item>
/// <item><b>The hour</b>: over land clouds swell to a storm in the afternoon and are gone by night; over the sea a little more at night; fog in calm, damp mornings.</item>
/// <item><b>The clock</b>: large lows (a hundred km) and storms (some 20 km) that drift, grow and fade; each a field of noise turned with the wind and moved through slowly.</item>
/// </list>
/// What falls is what the sea is of (water, methane); under a closed deck it dries up on the way down; a dry world has dust. The clouds are drawn from the same <see cref="Map"/>: what one sees is what falls.
/// </summary>
public static class Weather
{
    public enum Fall { None, Rain, Snow, Methane, Acid }
    /// <summary>How the world was set: no weather, calm, normal, wild.</summary>
    public static int Level; internal static int Tried = int.TryParse(Environment.GetEnvironmentVariable("CP_WEATHER"), out int w) ? w : 0; /* (the tests in wind) */ public static readonly string[] Levels = { "NONE", "CALM", "NORMAL", "WILD" };
    static double Force => Level switch { 0 => 0, 1 => .55, 3 => 1.5, _ => 1 };

    /// <summary>The weather at a place. Cover: how much cloud there is against the planet's mean (-1 clear .. 1 closed); Rain: how hard it falls (0..1; what: Falls; mm an hour: Mm); Storm: thunder; Fog and
    /// Dust: how thick; Wind: 10 m over the ground, over the ground (m/s); Gust: how many times as strong the gusts are.</summary>
    public readonly record struct Now(double Cover, double Rain, double Storm, double Fog, double Dust, V3 Wind, double Gust, double T, Fall Falls)
    {
        public double Mm => 38 * Rain * Rain;
        /// <summary>The share of the sun's light that comes through.</summary>
        public double Light => (1 - .72 * M.Sm(.25, 1, Cover)) * (1 - .55 * Rain) * (1 - .3 * Fog) * (1 - .8 * Dust);
    }

    // ---------- the hour: where the sun stands then, how far on the year is
    readonly record struct Hour(double S, double Sun, double Decl, double Late, double Near, double Year);
    static Hour When(double hours) { var (sun, decl, late, km) = Orrery.SunThen(hours); double near = World.Planet.Distance * 149.598e6 / Math.Max(km, 1); return new(hours / Orrery.HoursPerSecond, sun, decl, late, near * near - 1, hours / Orrery.Planet.YearHours); }

    // ---------- noise of its own: the land's belongs to the threads that make land
    static int seed;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double G(int x, int y, int z, int k, double fx, double fy, double fz)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + k * 974711 + seed * 69069); h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16;
        double u = (h & 1) == 0 ? fx : -fx, v = (h & 2) == 0 ? fy : -fy, w = (h & 4) == 0 ? fz : -fz; return ((h >> 3) % 3) switch { 0 => u + v, 1 => v + w, _ => u + w };
    }
    /// <summary>Gradient noise, some -1..1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static double N(double x, double y, double z, int k)
    {
        double X = Math.Floor(x), Y = Math.Floor(y), Z = Math.Floor(z), a = x - X, b = y - Y, c = z - Z; int i = (int)(long)X, j = (int)(long)Y, l = (int)(long)Z; static double F(double t) => t * t * t * (t * (t * 6 - 15) + 10); double u = F(a), v = F(b), w = F(c);
        double x00 = G(i, j, l, k, a, b, c), x10 = G(i, j + 1, l, k, a, b - 1, c), x01 = G(i, j, l + 1, k, a, b, c - 1), x11 = G(i, j + 1, l + 1, k, a, b - 1, c - 1);
        x00 += u * (G(i + 1, j, l, k, a - 1, b, c) - x00); x10 += u * (G(i + 1, j + 1, l, k, a - 1, b - 1, c) - x10); x01 += u * (G(i + 1, j, l + 1, k, a - 1, b, c - 1) - x01); x11 += u * (G(i + 1, j + 1, l + 1, k, a - 1, b - 1, c - 1) - x11);
        x00 += v * (x10 - x00); x01 += v * (x11 - x01); return x00 + w * (x01 - x00);
    }

    // ---------- what of a place does not change: how moist it is, how high, how warm over the year, sea or land
    const int SW = 256, SH = 128; readonly record struct Site(float M, float H, float Y, float Sea);
    static Site[] sites; static (PlanetDef p, double r, int air) made; static readonly object gate = new(); static bool wet, methane, dusty, shut; static double belts, light, brisk, goW, goE;
    static bool Ready()
    {
        if (World.Void || World.Rock || Atmosphere.Planet.Bar < .002 || World.Planet.Kind == PlanetKind.Star) return false;
        var key = (World.Planet, World.R, Atmosphere.Index); if (sites != null && ReferenceEquals(made.p, key.Planet) && made.r == key.R && made.air == key.Index) return true;
        lock (gate)
        {
            if (sites != null && ReferenceEquals(made.p, key.Planet) && made.r == key.R && made.air == key.Index) return true;
            var d = World.Planet; var s = new Site[SW * SH]; double bar = Atmosphere.Planet.Bar; seed = d.Seed; methane = SeaId != Blocks.Water; wet = !methane && d.Sea > 0 && bar > .05; shut = Clouds.Now?.Closed ?? false; dusty = !wet && !methane && !shut && d.Look == PlanetLook.Desert;
            belts = Math.Clamp(Math.Pow(23.934 / d.TurnHours, .35), .5, 1.3); light = d.Sunlight / PlanetDef.EarthSun; brisk = Atmosphere.Planet.Wind * (Atmosphere.Own == null ? 1 : Math.Clamp(Math.Pow(light, .3) / Math.Pow(bar, .2), .15, 1.5));
            goW = Drift * brisk + (shut ? 15 / World.R : 0); goE = shut ? goW * .9 : -.6 * goW; // (how fast what blows west and east carries the weather along, rad/s; over a planet that hardly turns the high air goes round it one way)
            Parallel.For(0, SH, y => { double la = Math.PI / 2 - (y + .5) * Math.PI / SH; for (int x = 0; x < SW; x++) { double lo = (x + .5) * 2 * Math.PI / SW - Math.PI; V3 u = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); PlanetTerrain.Land(u.X, u.Y, u.Z, World.R * Math.PI / SH); double h = TerrainGen.gH; s[y * SW + x] = new((float)(wet ? PlanetTerrain.Moist(u, h) : methane ? .3 + .55 * Math.Abs(u.Y * u.Y * u.Y) : .1), (float)h, (float)PlanetTerrain.YearMean(u, Math.Max(0, h)), h < 0 && (wet || methane) ? 1 : 0); } });
            sites = s; made = key; return true;
        }
    }
    static Site At(double lat, double lon)
    {
        double x = (lon / (2 * Math.PI) + .5) * SW - .5, y = Math.Clamp((.5 - lat / Math.PI) * SH - .5, 0, SH - 1.001); int i = (int)Math.Floor(x), j = (int)y; float a = (float)(x - i), b = (float)(y - j); var s = sites; Site P(int q, int r) => s[r * SW + (q % SW + SW) % SW]; Site p = P(i, j), q2 = P(i + 1, j), p2 = P(i, j + 1), q3 = P(i + 1, j + 1);
        float L(float A, float B, float C, float D) => (A + (B - A) * a) * (1 - b) + (C + (D - C) * a) * b; return new(L(p.M, q2.M, p2.M, q3.M), L(p.H, q2.H, p2.H, q3.H), L(p.Y, q2.Y, p2.Y, q3.Y), L(p.Sea, q2.Sea, p2.Sea, q3.Sea));
    }

    // ---------- a latitude at an hour
    /// <summary>A: how far from the belts' middle (radians, as Earth's belts lie); West: how much of what blows is westerly; Lows: how strong they are; Warm: how much warmer than the year's mean the season
    /// makes it, a dry place (K); Shift: how much wetter, the belts having moved.</summary>
    readonly record struct Row(double Lat, double Sin, double Cos, double A, double West, double Lows, double Warm, double Shift);
    static Row Of(double lat, in Hour h)
    {
        lat = Math.Clamp(lat, -1.5706, 1.5706); double sl = Math.Sin(lat), tilt = Math.Sin(Orrery.Tilt), move = .5 * Math.Asin(Math.Clamp(h.Late, -1, 1)), a = Math.Abs(lat - move) * belts, west = M.Sm(.42, .62, a) * (1 - M.Sm(1.1, 1.3, a)), winter = tilt < .05 ? 0 : Math.Clamp(-Math.Sign(lat) * h.Late / tilt, -1, 1) * M.Sm(.2, .6, Math.Abs(lat));
        double warm = 150 * light * (Climate.Daily(sl, h.Late) - Climate.Yearly(sl, tilt)); return new(lat, sl, Math.Cos(lat), a, west, .55 + .3 * west + .3 * winter * west, warm, .3 * (Math.Cos(6 * (lat - move)) - Math.Cos(6 * lat)));
    }
    const double Drift = 1e-4, Big = 1 / .42, Cell = 1 / .065; // (as shares of the planet's radius: 30 m/s, 126 km and 20 km on a world of 300 km)
    /// <summary>The large lows (over 0) and highs (under 0) there: two fields, one carried west and one east, as the belts lie.</summary>
    static double Lows(in Row r, double lon, double s)
    {
        double W = r.West, C = r.Cos, e = 1 - W, sum = 0, y = r.Sin * 1.25;
        double F(double a, int k, double up) { double x = C * Math.Sin(a), z = C * Math.Cos(a), v = s * up; return N(x * Big, y * Big + v, z * Big, k) + .5 * N(x * Big * 2.1, y * Big * 2.1 - v * 1.7, z * Big * 2.1, k + 1) + .22 * N(x * Big * 4.7, y * Big * 4.7 + v * 2.6, z * Big * 4.7, k + 2); }
        if (W > .01) sum += W * F(lon - s * goW, 10, 2.6e-5); if (e > .01) sum += e * F(lon - s * goE, 20, 2.1e-5); return sum / Math.Sqrt(W * W + e * e) * 1.95;
    }
    /// <summary>The single storms: -1..1.</summary>
    static double Cells(in Row r, double lon, double s)
    {
        // (two fields as well, each turned as a whole: were every latitude turned at its own speed, they would be drawn out into threads in time)
        double W = r.West, C = r.Cos, S = r.Sin, e = 1 - W, v = s * 1.2e-4, sum = 0; double F(double a, int k) { double x = C * Math.Sin(a), z = C * Math.Cos(a); return N(x * Cell, S * Cell + v, z * Cell, k) + .45 * N(x * Cell * 2.3, S * Cell * 2.3 - v * 1.6, z * Cell * 2.3, k + 1); }
        if (W > .01) sum += W * F(lon - s * goW, 30); if (e > .01) sum += e * F(lon - s * goE, 34); return sum / Math.Sqrt(W * W + e * e) * 1.85;
    }
    /// <summary>How fast the weather, and the clouds with it, goes round the planet's axis at a latitude now (rad/s, + to the east).</summary>
    public static double Turns(double lat) { if (!Ready()) return 0; double W = Of(lat, When(Orrery.Hours)).West, e = 1 - W; return (W * W * goW + e * e * goE) / (W * W + e * e); }
    readonly record struct Core(double Cover, double Rain, double Storm, double Fog, double Dust, double T, double Low);
    static double SolarHour(double lon, double sun) { double h = 12 + (sun - Math.Atan2(Math.Cos(lon), Math.Sin(lon))) / (2 * Math.PI) * 24; return h - 24 * Math.Floor(h / 24); }
    static Core Work(in Row r, double lon, in Hour h, in Site p, bool all = true)
    {
        double moist = Math.Clamp(p.M + r.Shift, 0, 1), low = Lows(r, lon, h.S) * r.Lows, hour = SolarHour(lon, h.Sun), day = Math.Cos((hour - 14.5) / 12 * Math.PI), land = 1 - p.Sea, dry = 1 - .68 * (p.Sea > .5 ? 1 : moist);
        double T = p.Y + r.Warm * dry * (Atmosphere.Planet.Bar < .1 ? 2 : 1) + day * (p.Sea > .5 ? .8 : 2 + 5 * (1 - moist)) * Math.Min(1.5, light); if (Level == 0) return new((moist - .5) * .8 + low * .35, 0, 0, 0, 0, T, low);
        double f = Level == 1 ? -.16 : Level == 3 ? .13 : 0;
        if (wet || methane)
        {
            double heat = methane ? .5 : M.Sm(4, 27, T), swell = heat * (.3 + .7 * moist) * (land * (.35 + .75 * Math.Max(0, day)) + p.Sea * (.55 - .12 * day)), cell = Cells(r, lon, h.S), wetness = (moist - .5) * .95 + low + f;
            double rain = M.Sm(.7, 1.32, wetness + swell * cell * 1.3) * M.Sm(.12, .4, moist + .25 * Math.Max(0, low)); if (methane) rain *= M.Sm(.55, .9, moist + low * .5);
            double storm = M.Sm(.2, .55, swell * Math.Max(0, cell + .25 * low) + f * .5) * rain, cover = Math.Clamp((moist - .5) * .8 + low * .55 + (.45 * swell + .55 * heat * (.3 + .7 * moist) * (land * .7 + p.Sea * .55)) * cell * .55 + rain * .75 - .04, -1, 1);
            double fog = !all ? 0 : M.Sm(.32, .65, moist) * M.Sm(.35, -.1, low) * Math.Pow(Math.Max(0, Math.Cos((hour - 5.5) / 12 * Math.PI)), 2) * M.Sm(-.25, .25, N(r.Cos * Math.Sin(lon) * 12, r.Sin * 12 + h.S * 2e-4, r.Cos * Math.Cos(lon) * 12, 40)) * M.Sm(-12, 0, T) * (1 - rain) * (1 - .6 * p.Sea);
            double sand = !all || p.Sea > .4 ? 0 : M.Sm(.4, .2, moist) * M.Sm(14, 26, T) * M.Sm(.35, .8, low + .3 * cell + f) * .8; return new(cover, rain, storm, fog, sand, T, low);
        }
        if (dusty)
        {   // its storms: small ones in the warm afternoons, large ones along the lows, and in some years, near its star, one round the whole planet
            double year = N(h.Year * 1.7, 3.3, 7.7, 50), round = M.Sm(.2, .46, year * .8 + h.Near * .9 + f), cell = Cells(r, lon, h.S), dust = Math.Max(M.Sm(.75, 1.2, low + .25 * cell + .5 * Math.Max(0, h.Near) + f), .75 * M.Sm(.66, 1, cell * Math.Max(0, day) + f)); return new(low * .35, 0, 0, 0, Math.Max(dust, round * (.75 + .25 * M.Sm(-.6, .6, low))), T, low);
        }
        // a closed deck: showers under it that never reach the ground, lightning in it
        double c = Cells(r, lon, h.S); return new(low * .3, shut ? M.Sm(.25, .8, low + .5 * c + f) : 0, shut ? .4 * M.Sm(.6, 1, low + c * .5) : 0, 0, 0, T, low);
    }

    /// <summary>The wind (m/s, over the ground) 10 m up: the belts', round the lows (against the clock in the north, with it in the south), out of storms, less at night.</summary>
    static V3 Blows(V3 u, in Row r, double lon, in Hour h, in Core c, double sea, out double gust)
    {
        double a = r.A; double B(double m, double w) => Math.Exp(-(a - m) * (a - m) / (2 * w * w)); double east = -1.5 - 5 * B(.3, .16) + 11 * B(.88, .22) - 2.5 * B(1.35, .15); const double e = .02;
        double la2 = Math.Min(Math.PI / 2, r.Lat + e); var up = Of(la2, h); double k = c.Low / Math.Max(.2, r.Lows), dx = (Lows(r, lon + e / Math.Max(.1, r.Cos), h.S) - k) / e, dy = (Lows(up, lon, h.S) - k) / e, turn = Math.Tanh(r.Lat * 5) * 1.15 * r.Lows;
        V3 E = new(Math.Cos(lon), 0, -Math.Sin(lon)), n = M.Cross(u, E); // (east, north)
        double s = h.S, lull = .75 + .25 * sea + .2 * (1 - sea) * Math.Cos((SolarHour(lon, h.Sun) - 14) / 12 * Math.PI), tw = N(s / 95, lon * 9, r.Lat * 9, 60) * 1.8, tv = N(s / 120, lon * 9, r.Lat * 9, 61) * 1.8; // (a low: the pressure is least where it is greatest)
        V3 w = (E * (east + dy * turn + tw) + n * (-dx * turn + tv)) * lull; double much = 1 + 1.1 * c.Storm + .9 * c.Dust; w = w * (much * brisk * Force); double top = 38 * brisk * Math.Max(1, Force); w = w / Math.Sqrt(1 + w.Len2 / (top * top)); /* (it does not grow without end) */ if (Test > 0) w = w * (Test / (Usual * brisk)); gust = 1.12 + .5 * c.Storm + .3 * c.Dust + .15 * Math.Max(0, k); return w;
    }

    /// <summary>Tests: how strong the wind is on the ground on average (m/s; 0: as it is): all of it is so many times stronger, calm places stay calm. (Each place was told the same speed: in the middle of a low, where there is
    /// none, it blew at full strength from one side and a few metres on from the other.) Usual: what it is on Earth.</summary>
    const double Usual = 6.5;
    internal static double Test = double.TryParse(Environment.GetEnvironmentVariable("CP_WIND"), System.Globalization.CultureInfo.InvariantCulture, out double tw) ? tw : 0;
    /// <summary>Has this world any weather?</summary>
    public static bool Any => Level > 0 && Ready();
    /// <summary>The weather at p (the world's frame) now, or at an hour of the universe's clock (<see cref="Orrery.Hours"/>).</summary>
    public static Now At(V3 p, double? hours = null)
    {
        if (!Ready() || p.Len < 1) return default; V3 u = M.Nrm(p); double lat = Math.Asin(Math.Clamp(u.Y, -1, 1)), lon = Math.Atan2(u.X, u.Z); var h = When(hours ?? Orrery.Hours); var r = Of(lat, h); var s = At(lat, lon); var c = Work(r, lon, h, s);
        V3 w = Blows(u, r, lon, h, c, s.Sea, out double gust); double T = hours == null && wet ? Ground(u) - 273.15 : c.T; return new(c.Cover, c.Rain, c.Storm, c.Fog, c.Dust, w, gust, T, c.Rain < .02 ? Fall.None : methane ? Fall.Methane : shut ? Fall.Acid : T < .8 ? Fall.Snow : Fall.Rain);
    }
    /// <summary>How warm it is on the ground there now (K). (The real ground: by the coarse land's height a mountain was asked about its inside, 55 C, and had rain on its snow.)</summary>
    static double Ground(V3 u) { double was = TerrainGen.gH; PlanetTerrain.Land(u.X, u.Y, u.Z, 0); double t = Climate.At(u * (World.R + Math.Max(0, TerrainGen.gH) + 2), water: false).T; TerrainGen.gH = was; return t; }
    /// <summary>What came down at a place at an hour, as rain or as snow (mm an hour).</summary>
    internal static double Fell(double lat, double lon, double hours) { if (!Ready()) return 0; var h = When(hours); double rain = Work(Of(lat, h), lon, h, At(lat, lon), false).Rain; return rain < .02 ? 0 : 38 * rain * rain; }
    /// <summary>The same all over the land; where a mean year is far too warm for snow nothing is said to have fallen.</summary>
    internal static float[] FellAll(double hours, int W, int H)
    {
        var mm = new float[W * H]; if (!Ready()) return mm; var h = When(hours); Parallel.For(0, H, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, y =>
        {
            double lat = Math.PI / 2 - (y + .5) * Math.PI / H; Row r = Of(lat, h); for (int x = 0; x < W; x++) { double lon = (x + .5) * 2 * Math.PI / W - Math.PI; var s = At(lat, lon); if (s.Sea >= .6 || s.Y > 16) continue; double rain = Work(r, lon, h, s, false).Rain; mm[y * W + x] = rain < .02 ? 0 : (float)(38 * rain * rain); }
        }); return mm;
    }
    /// <summary>How high the coarse land there is that the weather is made with (m).</summary>
    internal static double Height(double lat, double lon) => Ready() ? Math.Max(0, At(lat, lon).H) : 0;
    /// <summary>The wind at p at its height over the ground: stronger higher up, to nearly three times where the air stops cooling; in the deep air over a planet that hardly turns the high air goes round it by
    /// itself, as over Venus.</summary>
    public static V3 WindAt(V3 p, in Now n, double over, bool gusts = true)
    {
        double s = Orrery.Hours / Orrery.HoursPerSecond, blows = 1 + (n.Gust - 1) * (gusts ? Math.Clamp(.5 + .9 * N(s / 6.5, p.X / 900, p.Z / 900 + p.Y / 700, 62), 0, 1) : .5);
        double k = (1 + .16 * Math.Log(1 + Math.Clamp(over, 0, 200) / 12)) * (1 + .9 * M.Sm(500, 9000, over)); V3 w = n.Wind * (k * blows); if (shut) { V3 u = M.Nrm(p); double c = Math.Sqrt(u.X * u.X + u.Z * u.Z); if (c > .01) w += new V3(u.Z / c, 0, -u.X / c) * (15 * c * Force * M.Sm(12000, 42000, over)); } if (over < 8) w = w * (.45 + .55 * Math.Clamp(over / 8, 0, 1));
        return Atmosphere.Outside(World.R + Math.Max(0, over)).IsVacuum ? default : w;
    }

    // ---------- in words
    /// <summary>What one would call it.</summary>
    public static string Name(in Now n) => n.Storm > .3 && n.Falls != Fall.Acid ? "THUNDERSTORM" : n.Falls switch
    {
        Fall.Rain => n.Rain > .6 ? "HEAVY RAIN" : n.Rain > .25 ? "RAIN" : "DRIZZLE", Fall.Snow => n.Rain > .6 ? "HEAVY SNOW" : n.Rain > .25 ? "SNOW" : "LIGHT SNOW", Fall.Methane => "METHANE RAIN", Fall.Acid when n.Rain > .25 => "ACID RAIN HIGH UP",
        _ => n.Dust > .6 ? "DUST STORM" : n.Dust > .2 ? "DUSTY" : n.Fog > .3 ? "FOG" : shut ? "OVERCAST" : dusty ? "CLEAR" : n.Cover > .45 ? "OVERCAST" : n.Cover > .12 ? "CLOUDY" : n.Cover > -.25 ? "A FEW CLOUDS" : "CLEAR"
    };
    /// <summary>The wind, as strong as it blows on average, and where from.</summary>
    public static string WindText(in Now n, V3 p) => n.Wind.Len < .8 ? "NO WIND" : $"WIND {n.Wind.Len * (1 + n.Gust) / 2:0} M/S FROM {Kinetics.From(n.Wind, p)}{(n.Gust > 1.3 ? $", GUSTS OF {n.Wind.Len * n.Gust:0}" : "")}";
    /// <summary>What comes at p: each change of it within so many hours of the universe's clock, when it begins (seconds from now, as one plays) and what it is then.</summary>
    public static List<(double s, Now n)> Coming(V3 p, double hours = 36, int most = 6)
    {
        var l = new List<(double, Now)>(); if (!Any) return l; string was = Name(At(p, Orrery.Hours)); for (double h = .2; h < hours && l.Count < most; h += .2) { var n = At(p, Orrery.Hours + h); string s = Name(n); if (s != was && Name(At(p, Orrery.Hours + h + .35)) == s) { l.Add((h / Orrery.HoursPerSecond, n)); was = s; } } return l; // (what is over in a minute is no news)
    }

    // ---------- the whole planet at an hour, for the clouds and the ground (Orrery.MapW x MapH, longitude -180 to 180, north at the top)
    /// <summary>Red: the cover (0..255: -1..1); green: how hard it rains there; blue: dust or fog; alpha: what lies on the ground (128 dry; over it snow, as deep as it lies there: <see cref="SnowCover.Far"/>; under it wet, from the hours before).</summary>
    public static byte[] Map(double hours)
    {
        const int W = Orrery.MapW, H = Orrery.MapH; var px = new byte[W * H * 4]; if (!Ready()) { for (int i = 0; i < W * H; i++) { px[i * 4] = 128; px[i * 4 + 3] = 128; } return px; }
        var h = When(hours); Hour b1 = When(hours - .9), b2 = When(hours - 2.2); var snow = wet && Level > 0 ? SnowCover.Far(hours) : null;
        double Snow(int x, int y)
        {
            const int w = SnowCover.FarW, n = SnowCover.FarH; double a = (x + .5) * w / W - .5, b = Math.Clamp((y + .5) * n / H - .5, 0, n - 1.001); int i = (int)Math.Floor(a), j = (int)b; a -= i; b -= j; double P(int q, int r) => snow[r * w + (q + w) % w]; return (P(i, j) * (1 - a) + P(i + 1, j) * a) * (1 - b) + (P(i, j + 1) * (1 - a) + P(i + 1, j + 1) * a) * b;
        }
        void Line(int y)
        {
            double lat = Math.PI / 2 - (y + .5) * Math.PI / H; Row r = Of(lat, h), r1 = Of(lat, b1), r2 = Of(lat, b2); for (int x = 0; x < W; x++)
            {
                double lon = (x + .5) * 2 * Math.PI / W - Math.PI; var s = At(lat, lon); var c = Work(r, lon, h, s); int k = (y * W + x) * 4; double lies = 0; if (wet && Level > 0 && s.Sea < .6) { lies = Math.Max(c.Rain, Math.Max(Work(r1, lon, b1, s, false).Rain * .85, Work(r2, lon, b2, s, false).Rain * .55)); lies = -M.Sm(.05, .45, lies); double deep = Snow(x, y); if (deep > .01) lies = M.Sm(0, .9, deep); else if (c.T < .5) lies = 0; }
                px[k] = (byte)Math.Clamp(127.5 + 127.5 * c.Cover, 0, 255); px[k + 1] = (byte)(255 * Math.Clamp(c.Rain, 0, 1)); px[k + 2] = (byte)(255 * Math.Clamp(Math.Max(c.Dust, c.Fog), 0, 1)); px[k + 3] = (byte)Math.Clamp(128 + 127 * lies, 0, 255);
            }
        }
        Parallel.For(0, H, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, Line); return px;
    }
}
