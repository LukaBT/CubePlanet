using System.Globalization;

namespace CubePlanet;

/// <summary>
/// How much energy things really take. Worlds made since 2026-12-20 count in real joules and watts; those before keep the numbers they were built with (<see cref="Mult"/> 0), so nothing in them stops.
/// <para><b>The multiplier</b> (1: all as in reality, 25: normal, 100: easy; chosen with the world, "energy" in world.json) helps where energy only goes one way: sun and wind give that many times more,
/// work that cannot be turned back into energy (crushing, melting, smelting, pulling metals and oxygen out of rock, digging) takes that many times less. Everything that can go both ways stays real: water lifted and let down, hydrogen made and burnt,
/// batteries, motors and generators, vehicles. Multiplied, a fuel cell beside an electrolyzer would run for ever.</para>
/// Inside, energy is still counted in E (<see cref="WaterMachines.JoulesPerE"/> joules); nobody sees it: <see cref="Units"/> writes watts and watt-hours.
/// </summary>
public static class EnergyRules
{
    public const double Normal = 25;
    /// <summary>This world's multiplier; 0: a world of before, with its own numbers.</summary>
    public static double Mult;
    public static bool Real => Mult > 0;
    /// <summary>E/s of so many kW; E of so many kWh.</summary>
    public static double Kw(double kw) => kw * 1000 / WaterMachines.JoulesPerE;
    public static double Kwh(double kwh) => kwh * 3.6e6 / WaterMachines.JoulesPerE;
    /// <summary>E that work of so many real kWh takes in this world.</summary>
    public static double Work(double kwh) => Kwh(kwh) / Math.Max(Mult, 1e-9);
    /// <summary>E/s of sun or wind that really are so many kW.</summary>
    public static double Nature(double kw) => Kw(kw) * Mult;
    /// <summary>Digging a block out (kWh): loose ground hardly any, ice some, rock a machine's 7.5 a cubic metre.</summary>
    public static double DigKwh(int id) => DEFS[id] is not { } d ? 1 : d.Mass < 60 ? .05 : d.Mass < 1000 ? 1.5 : d.Mass < 1900 ? .5 : 7.5;
}

/// <summary>Energy and power as they are written: watts and watt-hours.</summary>
public static class Units
{
    static string N(double v) => v.ToString(Math.Abs(v) >= 100 ? "0" : Math.Abs(v) >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
    /// <summary>Power given in E/s.</summary>
    public static string P(double e) { double w = e * WaterMachines.JoulesPerE, a = Math.Abs(w); return a < .5 ? "0 W" : a < 999.5 ? $"{w.ToString("0", CultureInfo.InvariantCulture)} W" : a < 999.5e3 ? N(w / 1e3) + " kW" : a < 999.5e6 ? N(w / 1e6) + " MW" : N(w / 1e9) + " GW"; }
    /// <summary>Energy given in E.</summary>
    public static string E(double e) { double j = e * WaterMachines.JoulesPerE, wh = j / 3600, a = Math.Abs(wh); return a < .05 ? "0 Wh" : a < 999.5 ? N(wh) + " Wh" : a < 999.5e3 ? N(wh / 1e3) + " kWh" : a < 999.5e6 ? N(wh / 1e6) + " MWh" : N(wh / 1e9) + " GWh"; }
}
