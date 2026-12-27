namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Every world's clouds come from its own air: three kinds one over the other on Earth, a closed yellow deck over Venus at a height where a balloon base has air to float in, thin veils on Mars, haze on Titan, none on the Moon; no two worlds have the same.</summary>
    static void CloudsTest()
    {
        try
        {
            Clouds.Sky3 On(string name) { World.InitWorldData(0, 0, Universe.Find(name, out _)); return Clouds.Now; }
            var e = On("Earth"); double cools = Atmosphere.Top; Check(e != null && e.Heaps.Dense > 0 && e.Flakes.Dense > 0 && e.Veils.Dense > 0, "Earth has all three kinds"); if (e == null) return;
            Check(e.Heaps.From is > 500 and < 2500 && e.Heaps.To < e.Flakes.From && e.Flakes.To < e.Veils.From && e.Veils.From is > 7000 and < 14000 && e.Veils.From < cools, $"one over the other: heaps {e.Heaps.From:0} to {e.Heaps.To:0} m, flakes {e.Flakes.From:0} to {e.Flakes.To:0} m, veils {e.Veils.From:0} m");
            var v = On("Venus"); double air = v == null ? 0 : Atmosphere.Outside(World.R + v.Heaps.To).Bar; Check(v is { Closed: true } && air is > 1 and < 1.4 && v.Colour.Z < v.Colour.X * .7, $"Venus: a closed yellow deck, its top {v?.Heaps.To:0} m up in {air:0.00} bar");
            float[] u = new float[24]; Clouds.Uniforms(u, 0); Check(u[22] > 1.5 && u[23] > 3000, $"its air hides the ground from over it: {Math.Exp(-u[22]) * 100:0}% of the light gets through all of it");
            var t = On("Titan"); Check(t is { Closed: false } && t.Of.Contains("methane") && t.Colour.Z < .5, "Titan: orange haze and clouds of methane"); Clouds.Uniforms(u, 0); Check(t.Veils.Dense == 0 && u[22] > 2 && u[23] is > 1000 and < 15000, $"its haze is all through its air, not a shell one goes through: {Math.Exp(-u[22]) * 100:0}% of the light comes through all of it, half of it lies under {u[23] * Math.Log(2) / 1000:0.0} km");
            World.InitWorldData(0, 0, Universe.Find("Venus", out _)); double AirAt(double up) => Atmosphere.SkyAir(World.R + up); double step = 0; for (double up = 0; up < Atmosphere.Top; up += 500) step = Math.Max(step, Math.Abs(AirAt(up) - Math.Min(1, Atmosphere.Outside(World.R + up).Bar / Atmosphere.Atm))); Check(AirAt(v.Heaps.To) > .9 && step < .001, $"over Venus's clouds the sky is as bright as under a bar of air ({AirAt(v.Heaps.To):0.00}), and darkens only as the air over it gets thinner (off by {step:0.0000} at most)");
            var m = On("Mars"); Check(m != null && m.Heaps.Dense == 0 && m.Flakes.Dense == 0 && m.Veils.Dense > 0, $"Mars: only thin veils, {m?.Veils.From:0} m up");
            Check(On("Moon") == null, "the Moon: none, there is no air"); Clouds.Uniforms(u, 0); Check(u.All(x => x == 0), "nor any haze");
            Check(new[] { e, v, t, m }.Select(x => x.Seed.X).Distinct().Count() == 4, "no two of them have the same pattern");
            // ---- on a world of one's own: hotter and drier, the heaps begin higher
            Clouds.Sky3 Own(double water) { World.InitWorldData(0, 0, new PlanetDef { Name = "Own", Water = water }); return Clouds.Now; }
            var wet = Own(5.4); var dry = Own(.4); Check(wet != null && dry != null && dry.Heaps.From > wet.Heaps.From && dry.Heaps.Cover < wet.Heaps.Cover, $"less sea: fewer clouds, and higher ({wet?.Heaps.From:0} m over a world of sea, {dry?.Heaps.From:0} m over one of land)");
        }
        finally { TestWorld(); }
    }
}
