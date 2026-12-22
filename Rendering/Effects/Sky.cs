using System.Diagnostics;
using Silk.NET.Vulkan;

namespace CubePlanet;

/// <summary>Sun position, time of day, atmosphere / cloud layer heights and the ambient wind drift.</summary>
public static class Sky
{
    /// <summary>The way to the sun; how far round it is (radians: the time of day, see Orrery.SunAt); the days since the world began (the time of year).</summary>
    public static V3 SUN = new(1, 0, 0); public static double SUNA, Day;
    /// <summary>The universe's clock when Day was 0 (life-size hours); how far the sun would have gone round while the sky stood still over the air (the rings' days go on).</summary>
    public static double Epoch, Lost;
    /// <summary>A world that turns and keeps one side to its sun: which side (radians its ground lies ahead of its clock). 0 for all others.</summary>
    public static double Ahead;
    public static void SetTilt(double v) => Orrery.Tilt = v * PI / 180;
    /// <summary>How far out into space a place is (0: on the ground and in its air, 1: over it): there the sky stands still and the clock is the ships'.</summary>
    public static double Out(double r) { if (World.Void) return 1; double top = LaunchAutopilot.AirTop; return M.Sm(top * .5, top, r - World.R); }
    /// <summary>Time goes on: by so much of a day down here, by the ships' seconds (time warp included; Coast) out there. (A planet that keeps one side to its
    /// sun: the sun stands still, the stars and the year go on.)</summary>
    public static void Pass(double days, double space = 0) { Space = space; if (Turning.On) { Lost += days * 2 * Math.PI; return; } /* (one that turns goes by the ships' clock: Coast. Only the rings' own day goes on by the settings') */ double d = days * (1 - space); Day += d; if (!World.Planet.Locked) SUNA += d * 2 * Math.PI; Lost += days * space * 2 * Math.PI; }
    /// <summary>How far out the player is (Out), for the ships' steps: each takes the clock on with it.</summary>
    public static double Space;
    public static void Coast(double seconds) { if (Turning.On) { if (seconds > 0) Orrery.Coast(seconds); return; } if (Space > 0) Orrery.Coast(seconds * Space); }
    /// <summary>Is the sun seen from world point p, the planet not in the way (its shadow is the cylinder behind it)?</summary>
    public static bool Sunlit(V3 p) { if (Orrery.AtStar || World.Rock) return true; /* (a loose moon's own blocks throw its shadow) */ double b = M.Dot(p, SUN); return b > 0 || (p - SUN * b).Len > World.R; }
    public static void SunVec() => Orrery.Season();
    /// <summary>The sun turned to an angle (on a moon: by the clock going on, or back, to when it stands there).</summary>
    /// <param name="on">Only by the clock going on (one slept), never back.</param>
    public static void SetSun(double a, bool on = false)
    {
        if (Orrery.AtStar) return; if (Turning.On) { TurnTo(a, on); return; } if (!World.Planet.IsMoon) { SUNA = a; SunVec(); return; } SunVec(); for (int i = 0; i < 12; i++) { double off = Math.IEEERemainder(a - SUNA, 2 * Math.PI); Day += off / (2 * Math.PI); SunVec(); if (Math.Abs(off) < 1e-9) break; }
    }
    /// <summary>A world that turns: the clock to when the sun stands there (where it keeps one side to its sun, that side turned to it instead).</summary>
    static void TurnTo(double a, bool on)
    {
        SunVec(); double day = Turning.SunDay(World.Planet) / World.Planet.GameDay * World.Planet.TurnHours / World.Planet.Day; if (double.IsInfinity(day)) { Ahead += a - SUNA; SunVec(); return; } double back = Math.Cos((World.Planet.Round?.Planet ?? World.Planet).Tilt * PI / 180) > 0 && World.Planet.TurnHours > (World.Planet.Round?.Planet ?? World.Planet).YearHours ? -1 : 1;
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
    public static double LocalHour() { double h = 12 + ((SUNA - NoonAng()) / (2 * PI)) * 24; return ((h % 24) + 24) % 24; }
    public static void SetHour(double h, bool on = false) { SetSun(NoonAng() + (h - 12) / 24 * 2 * PI, on); }

    // ambient (non-interactive) atmosphere constants: a fixed clear day with a few clouds and a light breeze (weather system is not part of this port)
    internal const double CLOUD_COV = .28, OVERCAST = .1, WIND = .15, SEA = .12, WIND_DIR_DEG = 60;
    internal static double[] cloudDrift = new double[3], windW = new double[3], windD = new double[3]; internal static V3 windDir = new(1, 0, 0);
    internal static double wvT, wvLast;

    /// <summary>Called once the planet radius is known.</summary>

    public static void MakeAtmosphereResources()
    {
        double CH = HMAX * 1.05 + 12, CT = Math.Max(90, HMAX * .9); // cloud layer thick enough for towering cumulus
        if (TerrainV >= 3) { CH = Math.Max(60, 2000 * Planet.High); CT = Math.Max(90, 1300 * Planet.High); } // (two kilometres up, life-size: high mountains stand out of them)
        RC0 = R + CH; RC1 = RC0 + CT;
    }

    /// <summary>Ambient drift of clouds and the wind direction vector in the camera's local frame (fixed light breeze).</summary>
    public static void AtmosphereStep(double dt)
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); if (r == 0) r = 1; V3 g = new(C.x / r, C.y / r, C.z / r); double d = g.Y;
        V3 n = new(-g.X * d, 1 - g.Y * d, -g.Z * d); double nl = n.Len; n = nl < .02 ? new V3(1, 0, 0) : n / nl;
        V3 e = M.Cross(n, g); double a = WIND_DIR_DEG * PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
        windDir = n * ca + e * sa; double ws = (1.5 + WIND * 18) * 1.4 * dt; // wind speed in blocks per second
        // drift per noise scale in texture space (each wraps at 1, the texture period): shapes, weather, detail (detail drifts faster = evolving edges)
        void Drift(double[] a, double scale) { for (int k = 0; k < 3; k++) a[k] = (((a[k] - windDir[k] * ws / scale) % 1) + 1) % 1; }
        Drift(cloudDrift, 850); Drift(windW, 11000); Drift(windD, 150 / 1.8);
    }
}
