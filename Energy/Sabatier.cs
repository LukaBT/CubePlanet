namespace CubePlanet;

/// <summary>
/// The Sabatier reactor: CO2 + 4 H2 -> CH4 + 2 H2O over hot nickel. Hydrogen comes from the gas tanks its gas pipes reach at any side, carbon dioxide too; with none in them it takes it out of the air
/// round it where that is mostly carbon dioxide (Mars, Venus), by an intake of its own of <see cref="Intake"/> m^3 a second. The methane leaves liquid, into rocket tanks or a tank by its valve
/// (<see cref="LiquidLines"/>); without a place for it the reactor stops. The water goes into another tank by its valve, for the electrolyzer; without one it leaves as steam.
/// <para><b>Power.</b> The reaction gives heat and needs none. What costs is making the methane liquid (0.5 kWh a kg) and pressing thin air together (the isothermal work, 70 % efficient: 13 kJ a mol on
/// Mars). The hydrogen costs far more: an electrolyzer's 3 mol a second make 12 g of methane. With the electrolyzer's oxygen that is 4 kg of oxygen for each of methane; an engine burns 3.6.</para>
/// Numbers: "status", "power", "made" and "water_made" (kg), "steam" (its water is lost), "air" (its carbon dioxide comes from the air), "carry", "water_kg" (not yet a whole unit).
/// </summary>
public sealed class SabatierBehavior : BlockBehavior, IEnergyMachine
{
    public const double Power = 100, Intake = 40, MinShare = .5; const string Methane = "liquid_methane";
    /// <summary>Kg a mol: carbon dioxide, hydrogen, methane; the water is what is left of them, so that nothing is lost.</summary>
    public static readonly double Co2 = Gas.MolarMass[Gas.CarbonDioxide], H2 = Gas.MolarMass[Gas.Hydrogen], Ch4 = .016043, H2O = Co2 + 4 * H2 - Ch4;
    /// <summary>Energy for a mol of methane made liquid (E).</summary>
    public static readonly double ECool = .5 * 3.6e6 * Ch4 / WaterMachines.JoulesPerE;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);

    /// <summary>What the air round it gives: mol of carbon dioxide a second its intake reaches, and E for a mol of it. (A sealed room's air is left alone.)</summary>
    public static (double mol, double e) Air(BlockPos p)
    {
        var air = Atmosphere.At(p); if (air.Indoor || air.Bar < .001) return default; var comp = air.Comp ?? Gas.CompOf(air.Gas); double sum = comp?.Sum() ?? 0; if (sum <= 0 || comp[Substance.CO2] / sum < MinShare) return default;
        double share = comp[Substance.CO2] / sum; return (Intake * air.Bar * 1e5 * share / (Gas.R * air.T), (Gas.R * air.T * Math.Log(Math.Max(1, 1 / air.Bar)) / CompressorBehavior.Efficiency + CompressorBehavior.BaseJPerMol) / share / WaterMachines.JoulesPerE);
    }
    /// <summary>Mol of methane it could make this step with what there is, and E for each; why not (status: 0 it works, 1 no hydrogen, 2 no carbon dioxide, 3 nowhere for the methane).</summary>
    static (double mol, double each, int why) Can(BlockEntity e, double dt)
    {
        double h = Processing.GasStored(e, Gas.Hydrogen) / 4; if (h <= 1e-6) return (0, 0, 1); double c = Processing.GasStored(e, Gas.CarbonDioxide), each = ECool; bool air = c <= 1e-6; if (air) { var (mol, work) = Air(e.Pos); c = mol * dt; each += work; } e.SetNum("air", air ? 1 : 0); if (c <= 1e-9) return (0, 0, 2);
        double room = LiquidLines.RoomKg(e, Methane, "carry") / Ch4; return room <= 1e-6 ? (0, 0, 3) : (Math.Min(Math.Min(h, c), room), each, 0);
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { var (mol, each, why) = Can(e, dt); e.SetNum("status", why > 0 ? why : 4); if (why == 0) p.Demand = Math.Min(Power * dt, mol * each); }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", got / dt); if (got <= 0 || (int)e.Num("status") is not (0 or 4)) return; var (most, each, why) = Can(e, dt); if (why > 0) return; double x = Math.Min(most, got / each);
        // (tanks may hold a few per cent of other gases: only the real ones count, the others are let out)
        var tally = GasNet.NewTally(); Pull(e, Gas.Hydrogen, x * 4, tally); double h = tally[Substance.H2] / 4, y = Math.Min(x, h);
        if (e.Num("air") < .5) { var ct = GasNet.NewTally(); double went = Pull(e, Gas.CarbonDioxide, y, ct); if (ct[Substance.CO2] < y - 1e-12 && went > 0) Pull(e, Gas.CarbonDioxide, (y - ct[Substance.CO2]) * went / Math.Max(1e-12, ct[Substance.CO2]), ct); double c = ct[Substance.CO2]; if (c > y) { Processing.GasPush(e, Gas.CarbonDioxide, c - y); } y = Math.Min(y, c); }
        if (h > y + 1e-12) Processing.GasPush(e, Gas.Hydrogen, (h - y) * 4); if (y <= 0) return;
        bool rocket = LiquidLines.RocketKg(e, Methane) > 1e-6; var own = rocket ? null : LiquidLines.Pool(e, Methane); LiquidLines.Pour(e, Methane, y * Ch4, "carry"); e.SetNum("made", e.Num("made") + y * Ch4);
        double water = y * H2O, left = LiquidLines.Fill(e, LiquidLines.Pool(e, "water", own), "water", water, "water_kg"); e.SetNum("water_made", e.Num("water_made") + water - left); e.SetNum("steam", left > water * .5 ? 1 : 0); e.SetNum("status", 0);
    }
    static double Pull(BlockEntity e, int gas, double mol, double[] tally) { double got = 0; foreach (var side in GasNet.Sides(e)) { if (mol - got <= 1e-12) break; got += GasNet.Pull(side, e.Pos, gas, mol - got, tally); } return got; }

    static string State(BlockEntity e) => (int)e.Num("status") switch
    {
        0 => $"MAKING {Rate(e):0.0} G OF LIQUID METHANE A SECOND, CARBON DIOXIDE FROM {(e.Num("air") > .5 ? "THE AIR" : "TANKS")}", 1 => "NO HYDROGEN IN THE GAS TANKS ON ITS GAS PIPES",
        2 => "NO CARBON DIOXIDE: IN GAS TANKS ON ITS GAS PIPES, OR AIR THAT IS MOSTLY THAT", 3 => "NO ROOM FOR LIQUID METHANE: PIPE IT TO A METHANE ROCKET TANK OR A TANK'S VALVE", _ => $"NO POWER: NEEDS UP TO {Units.P(Power)}",
    };
    static double Rate(BlockEntity e) => e.Num("power") / (ECool + (e.Num("air") > .5 ? Air(e.Pos).e : 0)) * Ch4 * 1000;
    public override string UiText(BlockEntity e, string key) => key switch
    {
        "status" => State(e), "gas_text" => $"HYDROGEN {Mass.Text(Processing.GasStored(e, Gas.Hydrogen) * H2)}   CARBON DIOXIDE {Mass.Text(Processing.GasStored(e, Gas.CarbonDioxide) * Co2)}{(Air(e.Pos).mol is > 0 and var m ? $"   AIR: {m * Co2 * 1000:0} G A SECOND" : "")}",
        "power_text" => $"{Units.P(e.Num("power"))} / {Units.P(Power)}, {Mass.Text(e.Num("made"))} of methane made", "room_text" => $"Room for {Mass.Text(LiquidLines.RoomKg(e, Methane, "carry"))} of liquid methane",
        "water_text" => e.Num("steam") > .5 ? "ITS WATER IS LOST AS STEAM: GIVE IT A TANK OF ITS OWN, BY ITS VALVE" : $"{Mass.Text(e.Num("water_made"))} of water made", _ => null,
    };
    public override string Describe(BlockEntity e) => $"SABATIER REACTOR: {State(e)}  {Units.P(e.Num("power"))} / {Units.P(Power)}{(e.Num("steam") > .5 && (int)e.Num("status") == 0 ? "  ITS WATER IS LOST (NO TANK)" : "")}";
}
