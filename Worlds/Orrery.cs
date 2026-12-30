using System.Runtime.InteropServices;

namespace CubePlanet;

/// <summary>A planet or moon as it stands in the sky now (<see cref="Orrery"/>).</summary>
public sealed class SkyBody
{
    public PlanetDef Def; public bool Host, IsMoon; internal double Start, Node, Lean;
    /// <summary>Where it is on its orbit at hour 0 of the universe's clock and how that orbit lies, from its seed: the same seen from every world.</summary>
    internal SkyBody(PlanetDef d, bool moon) { Def = d; IsMoon = moon; var r = new Random(d.Seed ^ 0x0BB17); Start = r.NextDouble() * 2 * Math.PI; Node = r.NextDouble() * 2 * Math.PI; Lean = moon ? d.Round.Tilt * Math.PI / 180 : 0; } // (the planets all go round in one plane: a ship finds each where every world's sky shows it)
    /// <summary>Its picture's layer in the sky maps (-1: none, one colour), its mean colour and how bright that is (0..1).</summary>
    public int Map = -1; public V3 Colour = new(.5, .5, .5); public double Grey => Math.Max(.02, Colour.X * .3 + Colour.Y * .59 + Colour.Z * .11);
    /// <summary>From the camera to it; from it to its sun; its own longitude 0 (all in the world's frame, length 1).</summary>
    public V3 Dir, Light, Face;
    /// <summary>How far it is (life-size km); its radius as an angle, as it is and as it is drawn (<see cref="Orrery.Shown"/>); how much of its disc is lit; 0..1 how
    /// much sun it gets (in its planet's shadow: nearly none); how bright it is as a point (astronomers' magnitudes: less is brighter, the full Moon -12.7).</summary>
    public double Km, Angle, Shown, Phase, Lit, Magnitude;
    /// <summary>A giant's ring's axis (length 1); a comet: how far from its star (AU), its way along its orbit (both in the world's frame).</summary>
    public V3 Axis, Going; public double Au;
    /// <summary>How much light it throws on the ground here (the full Moon on Earth: 1).</summary>
    public double Shine;
}

/// <summary>
/// The sky of the world one is on: where its sun, planets and moons stand at any time, from their orbits. The world itself stands still in its own frame and the
/// sky turns round it once a day (<see cref="Sky.SUNA"/>), as it would be seen. Days since the world began (<see cref="Sky.Day"/>) move everything along its
/// orbit: one day here is one of the planet's own, so a year has as many as it should, and a moon's month.
/// <para><b>Frames.</b> Q: the planet's middle, its axis up (Y), not turning; the year's path of the sun leans over in it by the planet's tilt, which makes the
/// seasons. A planet's world turns in Q by the sun's own longitude plus the time of day, so that the sun is always where the hour says. A moon's world has its
/// planet over latitude 0, longitude 0 for ever: how it lies in Q, and so the hour there, follows from where the moon is on its orbit.</para>
/// <para><b>Time.</b> One clock for all (<see cref="Hours"/>, life-size hours): every body is where that says, whichever world looks at it, so that a ship that flies
/// from one to another finds it where it was. On the ground a day takes as long as the settings say, about thirty times too fast for orbits; over the air the
/// sky stands still and the clock goes with the vessels' (time warp too), so that moons move as fast as their planet's pull on the ships says (<see cref="Sky.Pass"/>).</para>
/// <para><b>Sizes.</b> Small discs are drawn up to 3.5 times as wide as they are (an eye sees the Moon bigger than a screen shows it), big ones as they are; the sun
/// by the same rule, so eclipses stay what they are.</para>
/// </summary>
public static class Orrery
{
    public const int Most = 16, Maps = 8, MapsAtStar = 20, MapW = 512, MapH = 256, SkyW = MapW * 2, SkyH = MapH * 2; /* (Map: a planet's weather; Sky: the pictures of the bodies in the sky) */ const double AU = 149.598e6, Deg = Math.PI / 180;
    public static readonly List<SkyBody> Bodies = new();
    static PlanetDef own = new(), planet = new(); static SkyBody me; static bool star; static V3 eye;
    /// <summary>Is this the space round a star, between its planets (Travel)?</summary>
    public static bool AtStar => star;
    /// <summary>The star of this world as a body (null: the world is nowhere in a universe).</summary>
    public static PlanetDef Sun { get; private set; }
    /// <summary>The universe's clock now (life-size hours).</summary>
    public static double Hours => Sky.Epoch + Sky.Day * own.Day;
    /// <summary>How far through its year the planet is by the clock (0: the northern spring's equinox, when its world began, to 1).</summary>
    public static double YearPart { get { double y = (Hours - spring) / planet.YearHours; return y - Math.Floor(y); } }
    static double spring;
    /// <summary>A day here from noon to noon as the sky goes now (life-size hours); how many of them the planet's year has (0: the sun never sets here).</summary>
    public static double NoonHours => Turning.SunDay(own) * HoursPerSecond;
    public static double YearDays => planet.YearHours / NoonHours;
    /// <summary>Life-size hours in a second of the game's physics (times are 1 / sqrt(scale)).</summary>
    public static double HoursPerSecond => Math.Sqrt(own.Scale) / 3600;
    public static PlanetDef Own => own; public static PlanetDef Planet => planet;
    /// <summary>The planet's tilt (radians) as the sky has it.</summary>
    public static double Tilt = 23.44 * Deg;
    /// <summary>The sun as seen here: how strong (Earth: 1), how far (life-size km), its radius as an angle (as it is, as drawn), the share of it that is covered.</summary>
    public static double Strength = 1, SunKm = AU, SunAngle = .266 * Deg, SunShown = .8 * Deg, Eclipse;
    /// <summary>A black hole's disc: from where gas can still go round it to so far out (its own radii); which way it lies in the star's axes.</summary>
    public const double DiscFrom = 3, DiscTo = 16; static readonly V3 DiscAxis = M.Nrm(new V3(.24, .95, .12));
    /// <summary>What covers it; the body that throws the most light on the night here.</summary>
    public static SkyBody Before, Lamp;
    /// <summary>The sun's light as an eye used to it sees it (Earth's: 1, 1, 1): its colour, and a weak sun less weak than it is.</summary>
    public static V3 SunColour = new(1, 1, 1); public static double SunBright = 1;
    static double season, turn;
    /// <summary>How far round its year the planet is (radians): 0 at the northern spring's equinox, pi / 2 at midsummer there.</summary>
    public static double Angle => season;
    /// <summary>The world's axes in Q.</summary>
    static V3 AX = new(1, 0, 0), AY = new(0, 1, 0), AZ = new(0, 0, 1);
    static V3 ToWorld(V3 q) => new(M.Dot(q, AX), M.Dot(q, AY), M.Dot(q, AZ));
    /// <summary>From the world's axes into Q's, which don't turn (the stars' view: <see cref="Turning"/>), and back.</summary>
    internal static V3 ToStars(V3 p) => AX * p.X + AY * p.Y + AZ * p.Z;
    internal static V3 FromStars(V3 q) => ToWorld(q);

    /// <summary>What a solar panel gets of what it would over Earth.</summary>
    public static double Power => Math.Min(3, Strength) * (1 - Eclipse);

    // ---------- which bodies there are
    public static void Make(PlanetDef p)
    {
        own = p; planet = p.Round?.Planet ?? p; star = p.Kind == PlanetKind.Star; eye = new V3(); Bodies.Clear(); Sky.Day = Sky.Lost = 0; Tilt = planet.Tilt * Deg; me = p.IsMoon ? new SkyBody(p, true) : null; Sky.Epoch = spring = star ? 0 : Equinox(planet); Eclipse = 0; Before = Lamp = null; if (star) planetStart = 0;
        var at = planet.At ?? Universe.RealPlace(planet.Name); Sun = at == null ? null : star ? p : PlanetDef.OfStar(planet, at); if (star) foreach (var q in Universe.Planets(at.Universe, at.Star)) Add(Travel.Known(q) with { Scale = p.Scale }, false);
        else if (at != null)
        {
            var all = Universe.Planets(at.Universe, at.Star); if (at.Planet <= all.Count)
            {
                var host = all[at.Planet - 1]; if (p.IsMoon || p.NoGround) Bodies.Add(new SkyBody(planet, false) { Host = true }); // (a giant one is at is drawn as a body of its sky: it has no ground)
                foreach (var m in Universe.Moons(host)) if (!p.IsMoon || m.Name != p.Name) Add(m with { Scale = planet.Scale, Round = m.Round with { Planet = planet } }, true); // (round this very planet: the seed typed for it, its own size)
                foreach (var q in all) if (q.At.Planet != at.Planet) Add(Travel.Known(q) with { Scale = planet.Scale }, false); // (one this save has been on: with its own seed, which is also where it stands on its orbit)
            }
        }
        double heat = planet.Star.Heat; double Black(double nm) => Math.Exp(.014388 / (nm * 1e-9) * (1 / 5772.0 - 1 / heat)); double r = Math.Pow(Black(610), .6), g = Math.Pow(Black(550), .6), b = Math.Pow(Black(465), .6), top = Math.Max(r, Math.Max(g, b)); SunColour = new(r / top, g / top, b / top);
        Step(new V3());
    }
    static void Add(PlanetDef d, bool moon) { Bodies.Add(new SkyBody(d, moon) { Colour = Plain(d) }); }
    /// <summary>The colour of one seen only as a point.</summary>
    internal static V3 Plain(PlanetDef d) => d.Kind == PlanetKind.Gas ? d.Mass < 40 && d.Temp < 120 ? new(.45, .65, .85) : new(.85, .72, .55) : d.Look switch { PlanetLook.Temperate => new(.45, .6, .85), PlanetLook.Frozen => new(.85, .9, .95), PlanetLook.Desert => new(.85, .5, .3), PlanetLook.Hothouse => new(.95, .88, .65), PlanetLook.Lava => new(.5, .25, .15), _ => d.Kind == PlanetKind.Ice ? new(.8, .85, .9) : new(.5, .48, .46) };

    // ---------- where they are
    /// <summary>Turned about the axis (up) by a, against the clock seen from the north.</summary>
    static V3 Turn(V3 v, double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(v.X * c + v.Z * s, v.Y, v.Z * c - v.X * s); }
    /// <summary>On an oval orbit (radius 1) so far round by its mean speed: how far round it is, and how far out.</summary>
    internal static (double angle, double r) Round(double mean, double e)
    {
        double E = mean; if (e > .6) { double m = Math.IEEERemainder(mean, 2 * Math.PI), lo = m - e, hi = m + e; for (int i = 0; i < 12; i++) { double c = (lo + hi) / 2; if (c - e * Math.Sin(c) < m) lo = c; else hi = c; } E = mean - m + (lo + hi) / 2; } /* (so oval that the quick way could miss: halved to near it first) */ for (int i = 0; i < 12; i++) { double d = (E - e * Math.Sin(E) - mean) / (1 - e * Math.Cos(E)); E -= d; if (Math.Abs(d) < 1e-12) break; }
        double half = Math.Floor(mean / (2 * Math.PI) + .5) * 2 * Math.PI; return (half + 2 * Math.Atan2(Math.Sqrt(1 + e) * Math.Sin((E - half) / 2), Math.Sqrt(1 - e) * Math.Cos((E - half) / 2)), 1 - e * Math.Cos(E));
    }
    /// <summary>A place on the planet's path's plane (E1, E2 across it, so far over it) in Q.</summary>
    static V3 Path(double x, double y, double over) => Path(x, y, over, Tilt);
    static V3 Path(double x, double y, double over, double tilt) { double s = Math.Sin(tilt), c = Math.Cos(tilt); return new(x, y * s + over * c, over * s - y * c); }
    /// <summary>A planet on its way round the sun at an hour (life-size km). Its orbit lies so that at its spring equinox it is as far off as it is on average.</summary>
    static V3 Helio(PlanetDef d, double hours, double start, double lean) => Helio(d, hours, start, lean, Tilt);
    static V3 Helio(PlanetDef d, double hours, double start, double lean, double tilt) // (asked from many threads at once: nothing set on the way)
    {
        double e = d.Oval; var (a, r) = Round(2 * Math.PI * hours / d.YearHours + start, e); a += Math.PI - Round(Math.PI / 2 - e, e).angle; r *= d.Distance * AU; return Path(r * Math.Cos(a), r * Math.Sin(a), r * Math.Sin(a - start) * Math.Sin(lean), tilt);
    }
    /// <summary>How near the ways of two planets of a star come to each other (AU; the nearer one's first): they lie in one plane, their long axes nearly the same way.</summary>
    internal static double Nearest(PlanetDef q, PlanetDef p)
    {
        static double Lies(PlanetDef d) => Math.PI - Round(Math.PI / 2 - d.Oval, d.Oval).angle; static double At(PlanetDef d, double w, double a) => d.Distance * (1 - d.Oval * d.Oval) / (1 + d.Oval * Math.Cos(a - w)); double wq = Lies(q), wp = Lies(p), least = 1e9; for (int i = 0; i < 72; i++) { double a = i * Math.PI / 36; least = Math.Min(least, At(p, wp, a) - At(q, wq, a)); } return least;
    }
    static double StartOf(PlanetDef d) => new SkyBody(d, false).Start; static double planetStart;
    /// <summary>The first hour after 0 at which it is spring there: when its world begins.</summary>
    static double Equinox(PlanetDef d)
    {
        planetStart = StartOf(d); if (d.Comet) { double near = Math.Clamp(1.15 * Math.Sqrt(d.Star.Light), d.Distance * (1 - d.Oval) * 1.05, d.Distance), E = -Math.Acos(Math.Clamp((1 - near / d.Distance) / d.Oval, -1, 1)), q = (E - d.Oval * Math.Sin(E) - planetStart) / (2 * Math.PI); return (q - Math.Floor(q)) * d.YearHours; } // (a comet: on its way in, its ice beginning to go)
        double m = (Math.PI / 2 - d.Oval - planetStart) / (2 * Math.PI); return (m - Math.Floor(m)) * d.YearHours;
    }
    /// <summary>A moon on its way round its planet at an hour, in Q (life-size km).</summary>
    static V3 MoonQ(SkyBody b, double hours)
    {
        var o = b.Def.Round; var (a, r) = Round(2 * Math.PI * hours * 3600 / Orbit.Month(o.Km, o.Planet.Mass) + b.Start, o.Oval); V3 A = Turn(new V3(1, 0, 0), b.Node), B = Turn(new V3(0, 0, -1), b.Node) * Math.Cos(b.Lean) + new V3(0, Math.Sin(b.Lean), 0); return (A * Math.Cos(a) + B * Math.Sin(a)) * (r * o.Km);
    }
    /// <summary>The axes of a moon's world in Q: its planet over latitude 0, longitude 0, north as near the planet's as that leaves.</summary>
    static (V3 x, V3 y, V3 z) MoonAxes(V3 q) { V3 z = M.Nrm(q) * -1, y = M.Nrm(new V3(0, 1, 0) - z * z.Y); return (M.Cross(y, z), y, z); }
    /// <summary>The way to the sun when it is so far round (SUNA): its height over the equator is the season's, and it goes from east to west. (On a moon: as it
    /// stands now, turned to there.)</summary>
    public static V3 SunAt(double a)
    {
        if (star) return Sky.SUN; if (me != null) return Turn(Sky.SUN, Sky.SUNA - a); double s = Math.Sin(season) * Math.Sin(Tilt), c = Math.Sqrt(1 - s * s); return new(c * Math.Cos(a), s, c * Math.Sin(a));
    }
    /// <summary>An angle (radians) as it is drawn.</summary>
    public static double Shown(double a) => a * (1 + 2.5 * Math.Exp(-a / (1.5 * Deg)));

    /// <summary>How far the sun's longitude is round the equator at a season.</summary>
    static double Ascent(double season) => Math.Atan2(Math.Sin(season) * Math.Cos(Tilt), Math.Cos(season));
    static double SeasonAt(double hours, out double km) { V3 h = Helio(planet, hours, planetStart, 0); double s = Math.Sin(Tilt), c = Math.Cos(Tilt); km = h.Len; return Math.Atan2(-(h.Y * s - h.Z * c), -h.X); }
    /// <summary>Where the sun stands at an hour: how far round it is (as Sky.SUNA), its height over the equator (sine), the same half a month later, as the warmth follows it, and how far off it is (life-size km).</summary>
    internal static (double sun, double decl, double late, double km) SunThen(double hours)
    {
        if (star) return (0, 0, 0, SunKm); double s = SeasonAt(hours, out double km), t = Math.Sin(Tilt); if (me == null) return (TurnAt(own, hours) + Sky.Ahead - Ascent(s), Math.Sin(s) * t, Math.Sin(s - .5) * t, km);
        var (x, y, z) = MoonAxes(MoonQ(me, hours)); V3 q = Path(Math.Cos(s), Math.Sin(s), 0); return (Math.Atan2(M.Dot(q, z), M.Dot(q, x)), M.Dot(q, y), M.Dot(q, y), km);
    }
    /// <summary>The time of year and how the world lies in Q, from the clock and the hour; on a moon the hour too. Sets Sky.SUN.</summary>
    public static void Season() => Season(true);
    /// <summary>carry: what flies keeps its speed among the stars if the world turns a little faster or slower now (not when a world has just been read in).</summary>
    public static void Season(bool carry) { Lie(); Turning.Set(RateOver(Hours - Span / 2 * HoursPerSecond, Span), carry); }
    /// <summary>How far a planet has turned at an hour (radians): once in its day, so that whichever world looks at it sees the same side.</summary>
    internal static double TurnAt(PlanetDef d, double hours) { double t = hours / d.TurnHours; return (t - Math.Floor(t)) * 2 * Math.PI; }
    /// <summary>A moon's turning is taken over at least so many seconds: over a thousandth of one it would be mostly rounding.</summary>
    const double Span = 60;
    /// <summary>How this world turns on average over so many seconds from an hour (rad/s, in its own axes).</summary>
    static V3 RateOver(double hours, double seconds)
    {
        if (star || seconds <= 0) return new(); if (me == null) return new(0, 2 * Math.PI / own.GameDay, 0);
        var (x0, y0, z0) = MoonAxes(MoonQ(me, hours)); var (x, y, z) = MoonAxes(MoonQ(me, hours + seconds * HoursPerSecond)); // (the turn that takes the one to the other)
        V3 s = (M.Cross(x0, x) + M.Cross(y0, y) + M.Cross(z0, z)) * .5; double sin = s.Len, cos = (M.Dot(x0, x) + M.Dot(y0, y) + M.Dot(z0, z) - 1) / 2; if (sin < 1e-15) return new();
        s = s * (Math.Atan2(sin, cos) / sin / seconds); return new(M.Dot(s, x), M.Dot(s, y), M.Dot(s, z));
    }
    static void Lie()
    {
        if (star) { season = turn = 0; AX = new(1, 0, 0); AY = new(0, 1, 0); AZ = new(0, 0, 1); double far = Math.Max(eye.Len, 1); SunKm = far * own.Scale / 1000; Sky.SUN = eye.Len > 1 ? eye / -far : new V3(1, 0, 0); return; } // (the star in the middle)
        season = SeasonAt(Hours, out SunKm); if (me == null)
        {
            turn = TurnAt(own, Hours) + Sky.Ahead; Sky.SUNA = Math.IEEERemainder(turn - Ascent(season), 2 * Math.PI);
            AX = Turn(new V3(1, 0, 0), turn); AY = new(0, 1, 0); AZ = Turn(new V3(0, 0, 1), turn); Sky.SUN = SunAt(Sky.SUNA); return;
        }
        (AX, AY, AZ) = MoonAxes(MoonQ(me, Hours)); turn = Math.Atan2(AZ.X, AZ.Z); Sky.SUN = ToWorld(Path(Math.Cos(season), Math.Sin(season), 0)); Sky.SUNA += Math.IEEERemainder(Math.Atan2(Sky.SUN.Z, Sky.SUN.X) - Sky.SUNA, 2 * Math.PI);
    }
    /// <summary>The clock goes on by so many of the game's physics seconds, and the world turns under the ships by just that much.</summary>
    public static void Coast(double seconds)
    {
        double from = Hours; Sky.Day += seconds * HoursPerSecond / own.Day; Lie(); double span = Math.Max(seconds, Span); Turning.Set(RateOver(from + (seconds - span) / 2 * HoursPerSecond, span), true);
    }
    /// <summary>Everything in the sky seen from the camera (the world's frame, m).</summary>
    public static void Step(V3 cam)
    {
        eye = cam; Season(); double hours = Hours; V3 hp = star ? new V3() : Helio(planet, hours, planetStart, 0), see = cam * (own.Scale / 1000), sun = star ? new V3() : Sky.SUN * SunKm;
        Strength = planet.Star.Light * Math.Pow(AU / SunKm, 2); SunBright = Math.Clamp(Math.Pow(Strength, .3), .2, 1.4); if (planet.Star.Kind >= StarKind.White && Strength < 1e-4) SunBright = .2 * Math.Pow(Strength / 1e-4, .3); /* (a dead star's day is a night) */ SunAngle = Math.Asin(Math.Min(1, planet.Star.Radius * (planet.Star.Fed > 0 ? DiscTo : 1) * 695700 / SunKm)); /* (of a black hole one sees its disc) */ SunShown = Shown(SunAngle);
        V3 from0 = me != null ? MoonQ(me, hours) : new V3(); double planetR = planet.RadiusE * PlanetDef.EarthKm; V3 sunQ = star ? new V3() : M.Nrm(hp * -1);
        foreach (var b in Bodies)
        {
            V3 q = b.Host ? new V3() : b.IsMoon ? MoonQ(b, hours) : Helio(b.Def, hours, b.Start, b.Lean) - hp; // (in Q, from the planet's middle)
            V3 w = ToWorld(q - from0), rel = w - see; double rad = b.Def.RadiusE * PlanetDef.EarthKm; b.Km = rel.Len; b.Dir = M.Nrm(rel); b.Light = M.Nrm(sun - w); b.Angle = Math.Asin(Math.Min(1, rad / Math.Max(b.Km, rad))); b.Shown = Shown(b.Angle); b.Phase = (1 - M.Dot(b.Light, b.Dir)) / 2;
            // its planet's shadow on a moon; which side of it faces here (a moon's the one to its planet, a planet's as it turns)
            double behind = -M.Dot(q, sunQ), side = b.IsMoon && behind > 0 ? (q + sunQ * behind).Len : 1e30; b.Lit = side > planetR + rad ? 1 : Math.Max(.03, M.Sm(planetR - rad, planetR + rad, side));
            b.Face = b.IsMoon ? M.Nrm(ToWorld(q)) * -1 : ToWorld(Turn(new V3(0, 0, 1), TurnAt(b.Def, hours)));
            if (b.Def.Kind == PlanetKind.Gas) b.Axis = ToWorld(b.Host || b.IsMoon ? new V3(0, 1, 0) : Upright(Upright(new V3(0, 1, 0), b.Def.Tilt * Deg), -Tilt)); // (its own axis among the stars, seen from here)
            if (b.Def.Comet) { V3 sunTo = Helio(b.Def, hours, b.Start, b.Lean); b.Au = sunTo.Len / AU; b.Going = M.Nrm(ToWorld(Helio(b.Def, hours + 2, b.Start, b.Lean) - sunTo)); }
            double from = b.IsMoon || b.Host ? SunKm : Helio(b.Def, hours, b.Start, b.Lean).Len, light = planet.Star.Light * Math.Pow(AU / from, 2) * Math.Pow(rad / b.Km, 2) * b.Phase * b.Lit * b.Grey * (b.Def.Kind == PlanetKind.Gas || b.Def.Bar > 5 ? .78 : .5); b.Shine = light / 4.4e-6; b.Magnitude = -12.7 - 2.5 * Math.Log10(Math.Max(1e-14, b.Shine));
        }
        Bodies.Sort((a, b) => b.Km.CompareTo(a.Km)); Eclipse = 0; Before = Lamp = null; V3 s1 = star ? Sky.SUN : M.Nrm(sun - see);
        foreach (var b in Bodies)
        {
            if (Lamp == null || b.Shine > Lamp.Shine) Lamp = b; if (b.Km > SunKm || b.Shown < SunShown * .05) continue; double c = Covered(SunShown, b.Shown, Math.Acos(Math.Clamp(M.Dot(b.Dir, s1), -1, 1))); if (c > Eclipse) { Eclipse = c; Before = b; }
        }
    }
    /// <summary>The share of a disc of radius r that one of radius q covers, their middles d apart.</summary>
    internal static double Covered(double r, double q, double d)
    {
        if (d >= r + q) return 0; if (d <= Math.Abs(r - q)) return q >= r ? 1 : q * q / (r * r); double a = Math.Acos((d * d + r * r - q * q) / (2 * d * r)), b = Math.Acos((d * d + q * q - r * r) / (2 * d * q));
        return (r * r * (a - Math.Sin(2 * a) / 2) + q * q * (b - Math.Sin(2 * b) / 2)) / (Math.PI * r * r);
    }

    // ---------- for ships: places and speeds in the game's metres and seconds
    /// <summary>A world's frame at a moment: its middle and how it moves in Q (m, m/s), its axes there.</summary>
    public readonly record struct Frame(V3 At, V3 Vel, V3 X, V3 Y, V3 Z)
    {
        public V3 Out(V3 p) => X * p.X + Y * p.Y + Z * p.Z; public V3 In(V3 q) => new(M.Dot(q, X), M.Dot(q, Y), M.Dot(q, Z));
    }
    /// <summary>This world's frame so many physics seconds from now.</summary>
    public static Frame Here(double later = 0)
    {
        double h = Hours + later * HoursPerSecond; if (Turning.InStars) return new(me == null ? new() : PlaceQ(me, h), me == null ? new() : SpeedQ(me, h), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)); // (the stars' view: Q's own axes)
        if (me == null) return later != 0 && !star ? PlanetFrame(TurnAt(own, h) + Sky.Ahead) : new(new(), new(), AX, AY, AZ); var (x, y, z) = MoonAxes(MoonQ(me, h)); return new(PlaceQ(me, h), SpeedQ(me, h), x, y, z);
    }
    /// <summary>The frame of one of the bodies one can go to from here, so many seconds from now: the planet's moons, or round a star its planets.</summary>
    public static Frame Of(SkyBody moon, double later = 0) { if (star) return InStar(PlanetFrame(0), moon.Def, moon.Start, later); double h = Hours + later * HoursPerSecond; var (x, y, z) = MoonAxes(MoonQ(moon, h)); return new(PlaceQ(moon, h), SpeedQ(moon, h), x, y, z); }
    static V3 PlaceQ(SkyBody b, double h) => MoonQ(b, h) * (1000 / own.Scale);
    static V3 SpeedQ(SkyBody b, double h) { const double d = 1 / 60.0; return (MoonQ(b, h + d) - MoonQ(b, h - d)) * (1000 / own.Scale / (2 * d / HoursPerSecond)); }
    /// <summary>The star's own axes (what its world has): x to where the sun of every spring equinox stands off, y over the plane the planets go round in. From a
    /// planet's, whose axis leans over in that plane.</summary>
    static V3 Upright(V3 q, double tilt) { double s = Math.Sin(tilt), c = Math.Cos(tilt); return new(q.X, q.Y * c + q.Z * s, q.Z * c - q.Y * s); }
    /// <summary>Where a planet is at an hour, from its star's middle, in the star's axes (life-size km).</summary>
    public static V3 PlanetKm(PlanetDef d, double start, double hours) => Helio(d, hours, start, 0, 0);
    /// <summary>Where a moon is at an hour, from its planet's middle, in their star's axes (life-size km).</summary>
    public static V3 MoonKm(SkyBody moon, double hours) => Upright(MoonQ(moon, hours), moon.Def.Round.Planet.Tilt * Deg);
    /// <summary>A frame that lies in a planet's Q, seen from its star: where the planet is on its way round, so many seconds from now.</summary>
    static Frame InStar(Frame f, PlanetDef d, double start, double later)
    {
        double h = Hours + later * HoursPerSecond, k = 1000 / own.Scale, t = d.Tilt * Deg; double e = Math.Max(1 / 60.0, d.YearHours * 1e-7); V3 at = PlanetKm(d, start, h) * k, v = (PlanetKm(d, start, h + e) - PlanetKm(d, start, h - e)) * (k * HoursPerSecond / (2 * e));
        return new(at + Upright(f.At, t), v + Upright(f.Vel, t), Upright(f.X, t), Upright(f.Y, t), Upright(f.Z, t));
    }
    /// <summary>This planet's world seen from its star, so many seconds from now.</summary>
    public static Frame HereInStar(double later = 0) => star ? Here() : InStar(Here(), planet, planetStart, later);
    /// <summary>Another planet, or this one, seen from the star; how far round its world lies.</summary>
    public static Frame PlanetInStar(SkyBody b, double later = 0, double turned = 0) => InStar(PlanetFrame(turned), b.Def, b.Start, later);
    /// <summary>A point of this world (m) seen from its star, in the star's axes (life-size km).</summary>
    public static V3 ToStar(V3 p) { double k = own.Scale / 1000; if (star) return p * k; var f = Here(); return PlanetKm(planet, planetStart, Hours) + Upright(f.At + f.Out(p), Tilt) * k; }
    /// <summary>How a body lies at an hour, in its star's axes: its longitude 90, its north and its longitude 0.</summary>
    internal static (V3 x, V3 y, V3 z) AxesOf(PlanetDef d, SkyBody b, double hours)
    {
        double t = (d.Round?.Planet ?? d).Tilt * Deg; if (d.Name == own.Name && !star) { var f = Here(); return (Upright(f.X, t), Upright(f.Y, t), Upright(f.Z, t)); } if (d.IsMoon) { var (x, y, z) = MoonAxes(MoonQ(b, hours)); return (Upright(x, t), Upright(y, t), Upright(z, t)); }
        double a = TurnAt(d, hours); return (Upright(Turn(new V3(1, 0, 0), a), t), Upright(new V3(0, 1, 0), t), Upright(Turn(new V3(0, 0, 1), a), t));
    }
    /// <summary>The planet's own frame, when its sky has turned this far (Turned): what its world has when one comes back to it.</summary>
    public static Frame PlanetFrame(double turned) => new(new(), new(), Turn(new V3(1, 0, 0), turned), new(0, 1, 0), Turn(new V3(0, 0, 1), turned));
    /// <summary>How far round a planet's world lies in Q at an hour: by its own turning, and what was saved with it (its sky_ahead).</summary>
    public static double LiesAt(PlanetDef d, double hours, System.Text.Json.Nodes.JsonNode saved) => d.IsMoon || d.Kind == PlanetKind.Star ? 0 : TurnAt(d, hours) + ((double?)saved?["sky_ahead"] ?? 0);
    /// <summary>This world seen so many seconds from now (or before now), turning on as it does.</summary>
    public static (Frame lies, V3 rate) At(double later) => (Here(later), RateOver(Hours + (later - Span / 2) * HoursPerSecond, Span));

    /// <summary>A comet's tail (life-size km) when it is so far from its star: up to a third of the way from the Sun to Earth for a big one.</summary>
    public static double TailKm(PlanetDef d, double au) { double a = Geysers.Near(au, d); return a <= 0 ? 0 : AU * (.03 + .3 * a) * Math.Clamp(Math.Pow(d.RadiusE * PlanetDef.EarthKm / 15, .35), .5, 1.3); }

    // ---------- what the shaders get (header.glsl: uSk0 .. uSk8, uBd)
    public static void Uniforms(float[] u, int at)
    {
        void V(int i, V3 v, double w) { u[at + i] = (float)v.X; u[at + i + 1] = (float)v.Y; u[at + i + 2] = (float)v.Z; u[at + i + 3] = (float)w; }
        double open = 1 - Eclipse * .985; V3 blue = new(.06, .18, .6), pale = new(.5, .68, .93), dusk = new(1.1, .4, .12), amb = new(.5, .62, .9), limb = new(.22, .48, 1);
        if (Atmosphere.Own is { } air && air.Bar >= Atmosphere.Vacuum && !World.Planet.Life)
        {   // what the air is full of: dust, acid haze, tar; else it is blue as any clear air
            if (World.Planet.Look == PlanetLook.Desert) { blue = new(.46, .30, .16); pale = new(.86, .62, .38); dusk = new(.35, .5, .85); amb = new(.62, .5, .36); limb = new(.85, .5, .25); }
            else if (World.Planet.Look == PlanetLook.Hothouse) { blue = new(.62, .46, .17); pale = new(.95, .78, .45); dusk = new(1.1, .5, .15); amb = new(.8, .66, .4); limb = new(1, .8, .45); }
            else if (World.Planet.Look == PlanetLook.Lava) { blue = new(.3, .13, .07); pale = new(.7, .35, .18); amb = new(.6, .35, .25); limb = new(1, .4, .2); }
            else if (World.Planet.IsMoon && air.T < 150) { blue = new(.42, .24, .07); pale = new(.8, .52, .2); dusk = new(.9, .4, .12); amb = new(.65, .45, .22); limb = new(.9, .55, .25); }
        }
        if (Atmosphere.Airless) amb = new(.085, .085, .09); // (shadows are lit by the ground alone)
        // round a black hole the light goes in curves (sky.frag, hole): the way to it and how far it is, its disc; or a pulsar's beams
        var core = planet.Star; double rs = core.Radius * 695700, away = SunKm / rs; bool lens = core.Kind == StarKind.Hole && away < 20000; V(360, new V3(), 0); V(364, new V3(0, 1, 0), 0); V(368, new V3(0, 0, core.Kind switch { StarKind.Giant or StarKind.Super => .5, StarKind.White or StarKind.Neutron => 0, _ => 5 }), 0); // (z: how small the cells are that boil on it)
        if (lens) { V(360, Sky.SUN, away); V(364, star ? DiscAxis : FromStars(DiscAxis), DiscFrom); V(368, new V3(DiscTo, core.Fed > 0 ? 1 : 0, 0), 0); }
        else if (core.Pulse > 0 && SunAngle > 2e-6) { double turns = Environment.TickCount64 / 1000.0 / Math.Max(core.Pulse, 1.5) * 2 * Math.PI, lean = .5; V3 ax = new(Math.Sin(lean) * Math.Cos(turns), Math.Cos(lean), Math.Sin(lean) * Math.Sin(turns)); V(360, ax, -Math.Clamp(3e7 / SunKm, .02, 2.5)); } // (slower than it is: no eye should be flashed at)
        V(0, SunColour * (SunBright * open), lens ? 1e-7 : 2 * Math.Sin(SunShown / 2)); V(4, blue, Math.Min(Bodies.Count, Most)); double much = Atmosphere.Airless ? 0 : Math.Min(1, Math.Pow(Atmosphere.Planet.Bar, .35)); V(16, amb, much); V(20, SunColour, open); V(24, limb, much); // (much: how much the air reddens a low sun and glows round the planet: Mars a sixth of Earth)
        double lamp = Lamp == null ? 0 : Math.Min(2.5, Math.Pow(Lamp.Shine, .35)); V(28, Lamp?.Dir ?? new V3(0, 1, 0), Lamp == null || Lamp.Shine < 1e-3 ? 0 : Lamp.Shown); V(32, new V3(.12, .16, .3) * (Lamp == null || Lamp.Shine < 1e-3 ? 0 : lamp), 0);
        V(36, AX, 0); V(40, AY, 0); V(44, AZ, 0); // (the stars stand still in Q)
        // the sixteen that are most to see: discs, then the brightest points, the farther first as they are
        var see = Bodies; if (Bodies.Count > Most) { var best = Bodies.OrderBy(b => b.Shown >= .12 * Deg ? -1000 - b.Shown : b.Magnitude).Take(Most).ToHashSet(); see = Bodies.Where(best.Contains).ToList(); }
        int rings = 0, comets = 0; for (int i = 0; i < see.Count && rings < 4; i++) if (see[i].Def.Kind == PlanetKind.Gas && see[i].Shown >= .12 * Deg && see[i].Def.Ring is { Thick: > 0 } r) { V(304 + rings * 8, see[i].Axis, i); V(308 + rings * 8, new V3(r.In, r.Out, r.Thick), 0); rings++; }
        if (me == null && !star && own.Comet) { double a = Geysers.Near(SunKm / AU, own); if (a > 0) { V(336, new V3(0, 1, 0), -a); V(340, Sky.SUN * -1, 0); V(344, new V3(), 0); comets = 1; } }
        foreach (var b in Bodies.Where(b => b.Def.Comet).OrderBy(b => b.Km)) if (comets < 2 && TailKm(b.Def, b.Au) is > 0 and var tail)
            {
                double au = b.Km / AU, a = Geysers.Near(b.Au, b.Def) * Math.Clamp(Math.Pow(b.Def.RadiusE * PlanetDef.EarthKm / 12, .4), .5, 1.4) * Math.Clamp(Math.Pow(1.2 / Math.Max(.05, au), .8), .06, 1.6), head = Math.Clamp(3e5 / b.Km, .0035, .05), far = Math.Min(tail / b.Km, 3);
                V(336 + comets * 12, b.Dir, a); V(340 + comets * 12, b.Light * -far, head); V(344 + comets * 12, M.Nrm(b.Light * -1 - b.Going * .38) * (far * .7), 0); comets++;
            }
        V(8, pale, rings); V(12, dusk, comets);
        for (int i = 0; i < see.Count && i < Most; i++)
        {
            var b = see[i]; int o = 48 + i * 16; bool dot = b.Shown < .12 * Deg; double lum = dot ? Math.Pow(Math.Clamp((5.5 - b.Magnitude) / 9, 0, 1), 1.5) * 4 : 1.15 / Math.Pow(b.Grey, 1.65) * b.Lit; // (a point: as bright as it looks; a disc: so that its lit side is bright, dark ones a little less)
            V(o, b.Dir, dot ? -1 : Math.Sin(Math.Min(b.Shown, 1.5))); V(o + 4, b.Light, b.Map); V(o + 8, b.Face, lum); V(o + 12, b.Colour, b.Def.Kind != PlanetKind.Gas && b.Def.Bar > .05 ? 1 : 0);
        }
    }

    // ---------- pictures of the near ones, from the same ground one would land on
    /// <summary>Draws the bodies seen as more than a dot here (the world's own ground is made after: this uses the generator for each of them in turn).</summary>
    public static byte[][] Bake(out int layers)
    {
        var l = Bodies.Where(b => Shown(Math.Asin(Math.Min(1, b.Def.RadiusE * PlanetDef.EarthKm / (star ? b.Def.GameReachKm * own.Scale : b.Host ? own.Round?.Km ?? planet.RadiusE * PlanetDef.EarthKm : b.IsMoon ? own.IsMoon ? Math.Abs(b.Def.Round.Km - own.Round.Km) : b.Def.Round.Km : b.Def.Distance == planet.Distance ? AU : Math.Abs(b.Def.Distance - planet.Distance) * AU)))) > .3 * Deg).OrderByDescending(b => b.Host).ThenByDescending(b => b.Angle).Take(star ? MapsAtStar : Maps).ToList();
        layers = l.Count + 1; int n = 0; // (the last: the galaxy they all stand before)
 for (int s = SkyW; s >= 4; s >>= 1) n++; var mips = new byte[n][]; for (int k = 0; k < n; k++) mips[k] = new byte[layers * (SkyW >> k) * (SkyH >> k) * 4];
        var place = planet.At ?? Universe.RealPlace(planet.Name); int uni = place?.Universe ?? 1; long sun = place?.Star ?? Universe.Sun; Galaxy.Set(l.Count, uni, sun);
        void Layer(int i, byte[] px)
        {
            Array.Copy(px, 0, mips[0], i * px.Length, px.Length);
            for (int k = 1; k < n; k++) { int W = SkyW >> k, H = SkyH >> k, sw = W * 2; var nx = new byte[W * H * 4]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) for (int c = 0; c < 4; c++) { int s0 = (2 * y * sw + 2 * x) * 4 + c; nx[(y * W + x) * 4 + c] = (byte)((px[s0] + px[s0 + 4] + px[s0 + sw * 4] + px[s0 + sw * 4 + 4] + 2) >> 2); } Array.Copy(nx, 0, mips[k], i * nx.Length, nx.Length); px = nx; }
        }
        Layer(l.Count, Twice(Galaxy.Map(uni, sun, MapW, MapH)));
        for (int i = 0; i < l.Count; i++)
        {
            var px = SkyMaps.Get(l[i].Def) ?? Paint(l[i].Def); l[i].Map = i; double r = 0, g = 0, b = 0, w = 0; for (int y = 0; y < SkyH; y += 2) { double a = Math.Sin((y + .5) / SkyH * Math.PI); for (int x = 0; x < SkyW; x += 2) { int q = (y * SkyW + x) * 4; r += a * px[q]; g += a * px[q + 1]; b += a * px[q + 2]; w += a * 255; } } l[i].Colour = new(r / w, g / w, b / w);
            Layer(i, px);
        }
        return mips;
    }
    /// <summary>A map of MapW x MapH as one of SkyW x SkyH, smooth between.</summary>
    internal static byte[] Twice(byte[] m)
    {
        var o = new byte[SkyW * SkyH * 4]; for (int y = 0; y < SkyH; y++) { int y0 = (y - 1) >> 1, y1 = Math.Min(MapH - 1, y0 + 1), wy = (y & 1) == 0 ? 3 : 1; y0 = Math.Max(0, y0); for (int x = 0; x < SkyW; x++) { int x0 = (x - 1) >> 1, x1 = (x0 + 1) & MapW - 1, wx = (x & 1) == 0 ? 3 : 1; x0 &= MapW - 1; int k = (y * SkyW + x) * 4, a = (y0 * MapW + x0) * 4, b = (y0 * MapW + x1) * 4, c = (y1 * MapW + x0) * 4, d = (y1 * MapW + x1) * 4; for (int i = 0; i < 4; i++) o[k + i] = (byte)(((m[a + i] * (4 - wx) + m[b + i] * wx) * (4 - wy) + (m[c + i] * (4 - wx) + m[d + i] * wx) * wy + 8) >> 4); } }
        return o;
    }
    /// <summary>A map of a body: longitude -180 to 180 across, north at the top.</summary>
    internal static byte[] Paint(PlanetDef d)
    {
        var px = new byte[SkyW * SkyH * 4]; bool gas = d.Kind == PlanetKind.Gas; if (gas) SeedNoise(d.Seed); else World.InitWorldData(0, 0, d, true);
        // the ground as on the map (GroundPaint: four tiles by two), drawn a hair wider to fit; over it its clouds
        const int L = 1, Cols = 4, Own = GroundPaint.Own, Px = GroundPaint.Px; var tiles = new byte[Cols * 2][]; Parallel.For(0, tiles.Length, i => { var t = new byte[Px * Px * 4]; GroundPaint.Tile(d, L, i % Cols, i / Cols, t, new short[Px * Px], new byte[Px * Px]); tiles[i] = t; });
        bool wet = !gas && d.Sea > 0, thick = !gas && d.Bar > 5, tar = !gas && d.IsMoon && d.Temp < 150 && d.Bar > .05;
        Parallel.For(0, SkyH, y =>
        {
            double la = Math.PI / 2 - (y + .5) * Math.PI / SkyH, ty = (y + .5) * Own * 2 / SkyH; int row = Math.Min(1, (int)(ty / Own)); double v = ty - row * Own + .5; int v0 = (int)v; double fv = v - v0;
            for (int x = 0; x < SkyW; x++)
            {
                double lo = (x + .5) * 2 * Math.PI / SkyW - Math.PI, ux = Math.Cos(la) * Math.Sin(lo) * 1000, uy = Math.Sin(la) * 1000, uz = Math.Cos(la) * Math.Cos(lo) * 1000; int k = (y * SkyW + x) * 4;
                double tx = (x + .5) * Own * Cols / SkyW; int col = Math.Min(Cols - 1, (int)(tx / Own)); double u = tx - col * Own + .5; int u0 = (int)u; double fu = u - u0; var t = tiles[row * Cols + col]; int q = (v0 * Px + u0) * 4; double C(int c) => (t[q + c] * (1 - fu) + t[q + 4 + c] * fu) * (1 - fv) + (t[q + Px * 4 + c] * (1 - fu) + t[q + Px * 4 + 4 + c] * fu) * fv; double r = C(0), g = C(1), b = C(2);
                if (!gas)
                {
                    double cloud = wet || thick ? Math.Clamp((Fb(ux, uy * 1.8, uz, 620, 5, 3, 4) + Fb(ux, uy * 2.5, uz, 190, 4, 5, 4) * .5) * 2.6 + .12, 0, .92) : 0; if (thick) cloud = .86 + cloud * .14;
                    var (cr, cg, cb) = tar ? (214.0, 150.0, 62.0) : thick ? (238.0, 218.0, 170.0) : (248.0, 250.0, 252.0); if (tar) cloud = .9 + .1 * Math.Clamp(Fb(ux, uy * 4, uz, 700, 3, 3, 4) + .5, 0, 1); if (thick) { double band = Fb(ux * .4, uy * 3, uz * .4, 500, 4, 6, 4) * 34; cr += band; cg += band; cb += band; }
                    r += (cr - r) * cloud; g += (cg - g) * cloud; b += (cb - b) * cloud;
                }
                px[k] = (byte)Math.Clamp(r, 0, 255); px[k + 1] = (byte)Math.Clamp(g, 0, 255); px[k + 2] = (byte)Math.Clamp(b, 0, 255); px[k + 3] = 255;
            }
        });
        SkyMaps.Put(d, px); return px;
    }
    /// <summary>A giant's clouds: belts along its turning, torn by storms; brown and cream, pale gold when cold, blue when small and cold, dark when hot.</summary>
    internal static (double, double, double) Giant(PlanetDef d, double la, double x, double y, double z)
    {
        bool blue = d.Mass < 40 && d.Temp < 120, hot = d.Temp > 500; double stir = Fb(x, y * 3, z, 260, 5, 7, 2), lat = Math.Sin(la) * 1000 + stir * (blue ? 14 : 46), belt = Fb(lat * 1.0, 300, 700, 170, 4, 9, 2) * 1.5 + stir * .16, t = Math.Clamp(belt + .5, 0, 1), pole = M.Sm(.75, 1, Math.Abs(Math.Sin(la)));
        (double, double, double) a, b; if (blue) { a = (92, 142, 214); b = (150, 196, 236); } else if (hot) { a = (70, 40, 34); b = (190, 104, 60); } else if (d.Temp < 100) { a = (186, 158, 112); b = (236, 216, 172); } else { a = (150, 98, 62); b = (238, 222, 194); }
        // one great storm, a third of the way to a pole
        var r = new Random(d.Seed); double sa = r.NextDouble() * 2 * Math.PI, sl = (r.Next(2) * 2 - 1) * (.3 + .15 * r.NextDouble()); V3 s = new(Math.Cos(sl) * Math.Cos(sa), Math.Sin(sl), Math.Cos(sl) * Math.Sin(sa)), u = new(x / 1000, y / 1000, z / 1000), off = u - s; double eye = Math.Exp(-(off.X * off.X + off.Z * off.Z + off.Y * off.Y * 5) / .022); if (!hot) t += (-.35 - t) * eye * .9;
        double k = 1 - pole * .3; double C(double p, double q, double red) => Math.Clamp((p + (q - p) * t) * k + red * eye, 0, 255); return (C(a.Item1, b.Item1, blue ? 0 : 26), C(a.Item2, b.Item2, 0), C(a.Item3, b.Item3, 0));
    }
}
