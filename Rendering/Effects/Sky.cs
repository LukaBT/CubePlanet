using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Sun position, time of day, atmosphere / cloud layer heights and the ambient wind drift.</summary>
public static class Sky
{
    /// <summary>The way to the sun; how far round it is (radians: the time of day, see Orrery.SunAt); the days since the world began (the time of year).</summary>
    public static V3 SUN = new(1, 0, 0); public static double SUNA, Day;
    /// <summary>The universe's clock when Day was 0 (life-size hours); how far round the rings' own day is, which goes by the settings'.</summary>
    public static double Epoch, Lost;
    /// <summary>A world that turns and keeps one side to its sun: which side (radians its ground lies ahead of its clock). 0 for all others.</summary>
    public static double Ahead;
    public static void SetTilt(double v) => Orrery.Tilt = v * PI / 180;
    /// <summary>The rings' own day goes on by so much of one (the world's goes by the ships' clock: Coast).</summary>
    public static void Pass(double days) => Lost += days * 2 * Math.PI;
    /// <summary>The ships' clock goes on, and the world turns on with it.</summary>
    public static void Coast(double seconds) { if (seconds > 0) Orrery.Coast(seconds); }
    /// <summary>Is the sun seen from world point p, the planet not in the way (its shadow is the cylinder behind it)?</summary>
    public static bool Sunlit(V3 p) { if (Orrery.AtStar || World.Rock) return true; /* (a loose moon's own blocks throw its shadow) */ double b = M.Dot(p, SUN); return b > 0 || (p - SUN * b).Len > World.R; }
    public static void SunVec() => Orrery.Season();
    /// <summary>The clock to when the sun stands at an angle (where the world keeps one side to its sun, that side turned to it instead).</summary>
    /// <param name="on">Only by the clock going on (one slept), never back.</param>
    public static void SetSun(double a, bool on = false)
    {
        if (Orrery.AtStar) return; SunVec(); double day = Turning.SunDay(World.Planet) / World.Planet.GameDay * World.Planet.TurnHours / World.Planet.Day; if (double.IsInfinity(day)) { Ahead += a - SUNA; SunVec(); return; } double back = Math.Cos((World.Planet.Round?.Planet ?? World.Planet).Tilt * PI / 180) > 0 && World.Planet.TurnHours > (World.Planet.Round?.Planet ?? World.Planet).YearHours ? -1 : 1;
        for (int i = 0; i < 40; i++) { double off = Math.IEEERemainder(a - SUNA, 2 * Math.PI) * back; if (on && i == 0 && off < 0) off += 2 * Math.PI; Day += off / (2 * Math.PI) * day; SunVec(); if (Math.Abs(off) < 1e-9) break; }
    }
    /// <summary>Which day of the planet's year it is (from 1), and how many there are to go to; 0, 0 where a year has too few days to count in them (the clock
    /// goes to a part of the year there: <see cref="SetYear"/>).</summary>
    public static (int day, int of) YearDay() { double n = Orrery.YearDays; int of = (int)Math.Floor(n + 1e-6); return n < 4 ? (0, 0) : ((int)Math.Floor(Orrery.YearPart * n + .05) % of + 1, of); }
    /// <summary>The clock to another day of this year, forward or back: by whole days, so that the hour stays what it is.</summary>
    public static void SetYearDay(int day)
    {
        var (now, of) = YearDay(); if (of == 0 || day == now) return; double sun = SUNA; Day += (Math.Clamp(day, 1, of) - now) * Orrery.NoonHours / World.Planet.Day; SunVec(); SetSun(sun);
    }
    /// <summary>The clock to another part (0 to 1) of this year; the hour comes out as it may.</summary>
    public static void SetYear(double part) { if (Orrery.AtStar) return; Day += (part - Orrery.YearPart) * Orrery.Planet.YearHours / World.Planet.Day; SunVec(); }
    internal static double NoonAng() { double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); if (r == 0) r = 1; V3 g = new(C.x / r, C.y / r, C.z / r); return Math.Atan2(g.Z, g.X); }
    /// <summary>What the clock shows at a place: how far on its day is and how long that day lasts, both in real hours and minutes (Earth's day is 5:13 long; it was cut into 24 "hours" of 13 minutes each). Where the sun never moves: whether it is up.</summary>
    public static string Clock(V3 at) => double.IsInfinity(Turning.DaySeconds) ? M.Dot(at, SUN) > 0 ? "ALWAYS DAY" : "ALWAYS NIGHT" : Clock(LocalHour() / 24, Turning.DaySeconds);
    /// <summary>The same for a part of a day of so many seconds.</summary>
    public static string Clock(double part, double day) { bool big = day >= 3600; string T(double s) { int n = (int)(big ? s / 60 : s); return $"{n / 60}:{n % 60:00}"; } return $"{T(part * day)} OF {T(big ? Math.Round(day / 60) * 60 : day)}{(big ? "" : " MIN")}"; }
    /// <summary>How far on the day is where the camera is, in 24ths of it (12: noon), whatever its length; what the clock shows: <see cref="Clock(V3)"/>.</summary>
    public static double LocalHour() { double h = 12 + ((SUNA - NoonAng()) / (2 * PI)) * 24; return ((h % 24) + 24) % 24; }
    public static void SetHour(double h, bool on = false) { SetSun(NoonAng() + (h - 12) / 24 * 2 * PI, on); }

    // by the weather round the camera (WeatherLook); a fair day with a light breeze where there is none
    /// <summary>How grey the sky is, how high the waves are, how far leaves sway (0..1).</summary>
    internal static double Overcast => .1 + .5 * M.Sm(.1, .9, WeatherLook.Cover) + .3 * WeatherLook.Rain; internal static double Sea { get; private set; } = .12; internal static double Leaves { get; private set; } = .15;
    const double WIND_DIR_DEG = 60;
    /// <summary>How far round the planet's axis the clouds have gone (rad); how far their large shapes and their edges have changed by themselves (shares of the noise's period).</summary>
    internal static double Gone, Grown, Frayed; static double turns, turnsAt, turnsIn; internal static V3 windDir = new(1, 0, 0);
    internal static double wvT, wvLast;

    /// <summary>Called once the planet radius is known.</summary>

    public static void MakeAtmosphereResources()
    {
        var h = Clouds.Now?.Heaps ?? default; RC0 = R + (h.To > 0 ? h.From : 2000); RC1 = R + (h.To > 0 ? h.To : 3000);
    }

    /// <summary>Ambient drift of clouds and the wind direction vector in the camera's local frame (fixed light breeze).</summary>
    public static void AtmosphereStep(double dt)
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); if (r == 0) r = 1; V3 g = new(C.x / r, C.y / r, C.z / r); double d = g.Y;
        V3 n = new(-g.X * d, 1 - g.Y * d, -g.Z * d); double nl = n.Len; n = nl < .02 ? new V3(1, 0, 0) : n / nl;
        V3 e = M.Cross(n, g); double a = WIND_DIR_DEG * PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
        windDir = n * ca + e * sa;
        if (Weather.Any) { var w = WeatherLook.Here; double blows = w.Wind.Len; double k = 1 - Math.Exp(-dt / 4); Sea += (Math.Min(.55, .02 + .62 * Math.Pow(blows / 25, 1.5)) - Sea) * k; Leaves += (Math.Min(1, .03 + blows / 32) - Leaves) * k; if (blows > .1) windDir = w.Wind / blows; } else { Sea = .12; Leaves = .15; }
        // the clouds go round the planet's axis with the weather they are drawn by (Weather.Turns, by the latitude one is at), on the sky's clock. (They went by the wind on the ground, the weather by its belts:
        // the two went apart, and clouds came and went where they stood instead of passing over)
        double s = Orrery.Hours / Orrery.HoursPerSecond, ds = Math.Abs(s - turnsAt) < 3600 ? s - turnsAt : 0; turnsAt = s; if ((turnsIn -= dt) <= 0) { turnsIn = .5; turns = World.Void || World.Rock ? 0 : Weather.Turns(Math.Asin(Math.Clamp(g.Y, -1, 1))); }
        Gone += turns * ds; Grown = (Grown + ds * 2e-5) % 1000; Frayed = (Frayed + ds * .0012) % 1;
    }
}
