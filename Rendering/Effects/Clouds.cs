namespace CubePlanet;

/// <summary>
/// The clouds of a world, from its own air: three kinds, one over the other, as really.
/// <list type="bullet">
/// <item><b>Heaps</b>: air that rises from the ground cools until what it carries condenses; that height is their foot, higher over dry land than over sea. They swell the more the warmer it is. Not all
/// begin at one height, nor grow as tall (common.glsl, cW).</item>
/// <item><b>Flakes</b>: a third of the way up to where the air stops cooling, thin fields of small ones.</item>
/// <item><b>Veils</b>: of ice, near that height, drawn out by the wind.</item>
/// </list>
/// Water where there are seas; under an air as heavy as Venus's one closed pale yellow deck, its top where the air is as heavy as Earth's; over a cold world with thick air (Titan) orange haze and a few
/// clouds of methane; on Mars only thin veils. Where they lie comes from the planet's seed and how fast it turns: no two look the same.
/// </summary>
public static class Clouds
{
    /// <summary>From, to (m over the sea), how much of the sky (0 few, 1 nearly all, 2 closed), how wide its shapes are (m), how dense (0: there is none of it).</summary>
    public readonly record struct Layer(double From, double To, double Cover, double Size, double Dense);
    /// <summary>Haze: how much fine haze is all through its air (its optical depth, straight down).</summary>
    public sealed record Sky3(Layer Heaps, Layer Flakes, Layer Veils, V3 Colour, V3 Seed, double Belts, bool Closed, string Of, double Haze = 0);

    static Sky3 now; static (PlanetDef p, int air, double r, bool none) made;
    /// <summary>Those of the world one is on (null: none).</summary>
    public static Sky3 Now
    {
        get { bool none = World.Void || World.Rock; if (!ReferenceEquals(made.p, World.Planet) || made.air != Atmosphere.Index || made.r != World.R || made.none != none) { now = none ? null : Make(World.Planet); made = (World.Planet, Atmosphere.Index, World.R, none); } return now; }
    }
    /// <summary>How high (m) the air is so thin (bar).</summary>
    static double Where(double bar) { double a = 0, b = Atmosphere.Top; for (int i = 0; i < 50; i++) { double m = (a + b) / 2; if (Atmosphere.Outside(World.R + m).Bar > bar) a = m; else b = m; } return a; }

    static Sky3 Make(PlanetDef d)
    {
        var air = Atmosphere.Planet; double bar = air.Bar, T = air.T, top = Atmosphere.Top, g = PlanetBody.Surface; if (bar < .002) return null;
        bool own = Atmosphere.Own != null; double sea = own ? d.Sea : bar is > .1 and < 5 ? d.Sea : 0, k = Math.Min(1, top / 40000), heavy = Math.Clamp(PlanetBody.G0 / g, .5, 3); // (k: a small world's air ends lower)
        double still = Math.Min(bar > .25 ? Where(.2) : top * .35, top * .45); // (where air has cooled as far as it does: under 0.2 bar it loses its heat to space)
        var r = new Random(d.Seed * 7919 + 17); V3 seed = new(r.NextDouble(), r.NextDouble(), r.NextDouble()); double belts = Math.Clamp(Math.Pow(23.934 / d.TurnHours, .35), .5, 2); // (the faster it turns the more belts of cloud and clear sky)
        Sky3 Is(Layer a, Layer b, Layer c, V3 colour, string of, bool closed = false, double haze = 0) => new(a, b, c, colour, seed, belts, closed, of, haze);
        if (bar > 5 && sea <= 0)
        {
            double up = Where(1.15), thick = Math.Min(3500, up * .3), mid = Where(.45); return Is(new(up - thick, up, 2, 7000 * k, 1), new(mid, mid + 700 * k, .1, 5200 * k, .6), new(Where(.1), 0, .2, 26000 * k, .22), T > 500 ? new(1, .79, .37) : new(1, .95, .86), T > 330 ? "sulphuric acid" : "carbon dioxide ice", true);
        }
        if (T < 150 && bar > .05) { double foot = still * .3; return Is(new(foot, foot + 2200 * k, -.12, 4200 * k, 1), new(0, 0, 0, 1, 0), new(0, 0, 0, 1, 0), new(1, .68, .34), "methane, in a haze of tar", haze: 2.6); }
        if (sea > 0)
        {
            double warm = Math.Clamp((T - 250) / 45, 0, 1), foot = Math.Clamp(125 * (5 + 17 * (1 - sea)) * heavy, 500, 4000) * k, mid = Math.Max(still * .36, foot + 1500 * k), thick = Math.Min((700 + 1700 * warm) * Math.Min(heavy, 1.6) * k, mid - foot - 400 * k), more = (sea - .71) * .5 + (bar > 5 ? .4 : 0);
            return Is(new(foot, foot + thick, more + (warm - .84) * .25, thick * 1.6, 1), new(mid, mid + 450 * k, -.04 + more, 2600 * k, .7), new(Math.Max(still * .75, mid + 1200 * k), 0, -.2 + more, 24000 * k, .4), new(1, 1, 1), T < 255 ? "ice" : "water");
        }
        double high = bar > .05 ? still * .7 : Math.Min(Where(bar * .15), top * .4); return Is(new(0, 0, 0, 1, 0), bar > .05 ? new(still * .4, still * .4 + 400 * k, -.12, 2800 * k, .5) : new(0, 0, 0, 1, 0), new(high, 0, bar > .05 ? .05 : -.02, 28000 * k, bar > .05 ? .4 : .13), d.Look == PlanetLook.Desert ? new(1, .86, .70) : new(1, .95, .89), "ice");
    }

    /// <summary>For the shaders (header.glsl, uCl).</summary>
    internal static void Uniforms(float[] u, int at)
    {
        void V(int i, double a, double b, double c, double d) { u[at + i * 4] = (float)a; u[at + i * 4 + 1] = (float)b; u[at + i * 4 + 2] = (float)c; u[at + i * 4 + 3] = (float)d; }
        Array.Clear(u, at, 24); double R = World.R, bar = World.Void || World.Rock ? 0 : Atmosphere.Planet.Bar;
        // (heavy air hides what lies behind it, by how much of it there is between: all of it, from space to the ground, and how high it is e times thinner)
        double tar = Now?.Haze ?? 0; if (bar > 1.05 || tar > 0) { u[at + 22] = (float)(.032 * Math.Max(0, bar - 1) + tar); u[at + 23] = (float)Math.Max(200, .65 * Where(bar / Math.E)); /* (what floats in it thins out faster than the gas) */ }
        if (Now is not { } s) return; var (h, f, v) = (s.Heaps, s.Flakes, s.Veils);
        V(0, h.Cover, h.Size, h.Dense, 51 / Math.Max(1, h.To - h.From)); V(1, R + f.From, R + f.To, f.Cover, f.Size); V(2, R + v.From, v.Cover, v.Size, v.Dense); V(3, s.Colour.X, s.Colour.Y, s.Colour.Z, f.Dense); V(4, s.Seed.X, s.Seed.Y, s.Seed.Z, s.Belts); V(5, 300000 / R, s.Closed ? 1 : 0, u[at + 22], u[at + 23]);
    }
}
