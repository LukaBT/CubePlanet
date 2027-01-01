namespace CubePlanet;

/// <summary>
/// Furnace. Block entity fields: inventories "input", "fuel", "output" (1 slot each), numbers "progress" (seconds cooked), "burn" (seconds of
/// fuel left) and "burn_max"; optional packed boolean "lit" (state_overrides can show a lit front). Recipes: smelting entries of
/// recipe_definitions.txt; fuel: an item's fuel_time.
/// </summary>
public sealed class SmeltingBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override string Describe(BlockEntity e) => e.Num("no_air") > 0 ? Fire.Why(e.Pos) : e.Num("burn") > 0 ? e.Num("progress") > 0 ? $"SMELTING {e.Num("progress"):0} / {e.Num("cook_time"):0} S" : "BURNING, " + Wanting(e) : e.Inv("fuel")?[0] is not { IsEmpty: false } ? "NO FUEL" : Wanting(e);
    static string Wanting(BlockEntity e) => GameAssets.RecipeReg.Tell(e) is { Length: > 0 } w ? w : "NOTHING IN IT TO SMELT";
    public override string UiText(BlockEntity e, string key) => key == "batch" ? GameAssets.RecipeReg.Tell(e) : null;

    public override void OnTick(BlockEntity e, double dt)
    {
        var input = e.Inv("input"); var fuel = e.Inv("fuel"); var output = e.Inv("output");
        if (input == null || fuel == null || output == null) return;
        var r = input[0] is { IsEmpty: false } ? GameAssets.RecipeReg.SmeltingFor(input[0].Item) : null;
        bool canOut = r != null && Processing.Has(input, r.Batch) && Processing.Fits(output, r.Batch);
        double burn = e.Num("burn"); bool air = Fire.Can(e); e.SetNum("no_air", air ? 0 : 1);
        if (burn <= 0 && canOut && air && fuel[0] is { IsEmpty: false } f && f.Def?.FuelTime > 0)
        {   // light the next piece of fuel
            burn = f.Def.FuelTime; e.SetNum("burn_max", burn); e.SetNum("o2_rate", Fire.Of(f.Item) / burn);
            if (--f.Count <= 0) fuel[0] = null;
        }
        if (burn > 0 && air) air = Fire.Use(e, e.Num("o2_rate") * Math.Min(dt, burn)) > .5;
        bool lit = burn > 0 && air; // without oxygen around the fire goes out (what is left of the fuel waits)
        if (lit) burn = Math.Max(0, burn - dt);
        e.SetNum("burn", burn);
        if (lit && canOut)
        {
            double prog = e.Num("progress") + dt;
            if (prog >= r.Time)
            {
                prog = 0;
                Processing.Consume(input, r.Batch); Processing.Give(output, r.Batch);
            }
            e.SetNum("progress", prog);
            e.SetNum("cook_time", r.Time);
        }
        else e.SetNum("progress", Math.Max(0, e.Num("progress") - dt * 2)); // cools down without fuel or input
        var lf = DEFS[e.BlockId].State.Find("lit");
        if (lf != null && lf.Packed)
        {
            int st = e.Pos.State, want = (int)lf.With((uint)st, lit ? 1 : 0);
            if (want != st && e.Pos.Id == e.BlockId) BlockStates.Set(e.Pos, want);
        }
    }
}
