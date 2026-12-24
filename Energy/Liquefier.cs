namespace CubePlanet;

/// <summary>
/// The liquefier: squeezes a gas, cools it and lets it expand, round and round, till it is liquid (oxygen at -183 C, argon -186, hydrogen -253). Takes oxygen, hydrogen or argon out of the gas tanks its
/// gas pipes reach at any side, and fills with it what its liquid pipes reach: rocket tanks (tank blocks, the rooms of Tank Ports set to that propellant) to the brim, on the ground or aboard, else a tank
/// by its valve. So a base makes its own rocket fuel of water, regolith or air.
/// <para><b>Power.</b> What real plants need, not shortened: 0.45 kWh for a kg of oxygen, 0.4 of argon, 10 of hydrogen; a mol of any of them takes about as much. With 200 E/s it makes some 1.5 kg of
/// oxygen a second (one regolith cell gives 1.1, an air separation unit 1.2).</para>
/// Its screen: which gas, or whichever there is and has room (AUTO). Numbers: "gas" (0 auto, 1 to 3), "job" (the one it works on, -1 none), "status", "made" (kg), "carry0".. (kg not yet a whole unit for a room).
/// </summary>
public sealed class LiquefierBehavior : BlockBehavior, IEnergyMachine
{
    public const double Power = 200; static double Big(int id) => Electric.Key(BEH[id], id, "scale", "by", 1);
    static readonly (int gas, string liquid, double kwhKg)[] kinds = { (Gas.Oxygen, "liquid_oxygen", .45), (Gas.Hydrogen, "liquid_hydrogen", 10), (Gas.Argon, "liquid_argon", .4) };
    static readonly string[] names = { "AUTO", "OXYGEN", "HYDROGEN", "ARGON" };
    static double KgMol(int k) => Gas.MolarMass[kinds[k].gas];
    /// <summary>Energy for a mol of the k-th gas (0 oxygen, 1 hydrogen, 2 argon).</summary>
    public static double EPerMol(int k) => kinds[k].kwhKg * 3.6e6 * KgMol(k) / WaterMachines.JoulesPerE;

    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);

    // ---------- its work. status: 0 working, 1 no gas, 2 nowhere for its liquid, 3 no power
    static int Choose(BlockEntity e)
    {
        int want = Math.Clamp((int)e.Num("gas"), 0, kinds.Length), job = (int)e.Num("job"), status = 1, full = -1;
        bool Can(int k) { if (Processing.GasStored(e, kinds[k].gas) <= 1e-6) return false; if (LiquidLines.RoomKg(e, kinds[k].liquid, "carry" + k) > 1e-6) return true; status = 2; full = k; return false; }
        if (want > 0) job = Can(want - 1) ? want - 1 : -1; else if (job < 0 || job >= kinds.Length || !Can(job)) { job = -1; for (int k = 0; k < kinds.Length && job < 0; k++) if (Can(k)) job = k; }
        e.SetNum("job", job); if (job < 0) { e.SetNum("status", status); e.SetNum("full", full); } return job;
    }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        int k = Choose(e); if (k < 0) return; double mol = Math.Min(Processing.GasStored(e, kinds[k].gas), LiquidLines.RoomKg(e, kinds[k].liquid, "carry" + k) / KgMol(k)); e.SetNum("status", 3); p.Demand = Math.Min(Power * Big(e.BlockId) * dt, mol * EPerMol(k));
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", got / dt); int k = (int)e.Num("job"); if (k < 0 || k >= kinds.Length || got <= 0) return; double room = LiquidLines.RoomKg(e, kinds[k].liquid, "carry" + k) / KgMol(k), mol = Processing.GasPull(e, kinds[k].gas, Math.Min(got / EPerMol(k), room)); if (mol <= 0) return;
        double kg = mol * KgMol(k), left = LiquidLines.Pour(e, kinds[k].liquid, kg, "carry" + k); if (left > 1e-9) Processing.GasPush(e, kinds[k].gas, left / KgMol(k)); /* (taken by another in the same moment: back into its tank) */ e.SetNum("made", e.Num("made") + kg - left); e.SetNum("status", 0);
    }

    // ---------- what it says
    public override void UiSet(BlockEntity e, string key, double v) { if (key == "gas") { e.SetNum("gas", Math.Clamp((int)v, 0, kinds.Length)); e.SetNum("job", -1); e.SetNum("made", 0); } }
    static string Name(int k) => names[k + 1];
    static string State(BlockEntity e)
    {
        int k = (int)e.Num("job"), want = Math.Clamp((int)e.Num("gas"), 0, kinds.Length); switch ((int)e.Num("status"))
        {
            case 0 when k >= 0: { double kgs = e.Num("power") / EPerMol(k) * KgMol(k); return $"MAKING {(kgs < .1 ? $"{kgs * 1000:0} G" : $"{kgs:0.00} KG")} OF LIQUID {Name(k)} A SECOND"; }
            case 2: { int f = Math.Clamp((int)e.Num("full"), 0, kinds.Length - 1); return $"NO ROOM FOR LIQUID {Name(f)}: PIPE IT TO {(f == 1 ? "A" : "AN")} {Name(f)} ROCKET TANK OR A TANK'S VALVE"; }
            case 3: return $"NO POWER: NEEDS {Units.P(Power * Big(e.BlockId))}";
            default: return $"NO {(want > 0 ? Name(want - 1) : "OXYGEN, HYDROGEN OR ARGON")} IN THE GAS TANKS ON ITS GAS PIPES";
        }
    }
    public override string UiText(BlockEntity e, string key)
    {
        if (key.Length == 2 && key[0] == 'g' && key[1] is >= '0' and <= '3') { int i = key[1] - '0'; return i == (int)e.Num("gas") ? $"[{names[i]}]" : names[i]; }
        int want = (int)e.Num("gas"), k = (int)e.Num("job") is >= 0 and < 3 and var j ? j : want > 0 ? want - 1 : -1;
        return key switch
        {
            "status" => State(e), "power_text" => $"{Units.P(e.Num("power"))} / {Units.P(Power * Big(e.BlockId))}, {Mass.Text(e.Num("made"))} made",
            "gas_text" => string.Join("   ", Enumerable.Range(0, kinds.Length).Select(i => $"{Name(i)} {Mass.Text(Processing.GasStored(e, kinds[i].gas) * KgMol(i))}")),
            "room_text" => k < 0 ? "" : $"Room for {Mass.Text(LiquidLines.RoomKg(e, kinds[k].liquid, "carry" + k))} of liquid {Name(k).ToLowerInvariant()}", _ => null,
        };
    }
    public override string Describe(BlockEntity e) => $"LIQUEFIER{((int)e.Num("gas") > 0 ? $" ({names[(int)e.Num("gas")]})" : "")}: {State(e)}  {Units.P(e.Num("power"))} / {Units.P(Power * Big(e.BlockId))}{(e.Num("made") > 0 ? $"  {Mass.Text(e.Num("made")).ToUpperInvariant()} MADE" : "")}";
}
