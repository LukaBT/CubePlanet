using System.Text.Json;

namespace CubePlanet;

/// <summary>
/// A machine recipe: items in (each with a count), items out (counts may be fractions: 0.6 planks a log, 0.13 copper concentrate from
/// crushed ore; the machine keeps the fraction and hands out a whole item when it adds up), optional gas in / out through gas pipes (mol),
/// optional water in (units of 125 kg, from a liquid pipe at its back), and the work: seconds at full power (electric machines) or E of
/// rotation (millstone, sawmill). JSON: {"name", "in": [["iron_ore", 1]], "out": [["iron_concentrate", 0.7]],
/// "gas_in": ["oxygen", 1100], "gas_out": ["hydrogen", 400], "water": 1, "time": 20}; the old form {"input", "output", "count", "work"} too.
/// "liquid_out": ["water", 7]: a liquid it makes (units of an eighth of a block, fractions kept), into a tank by its valve or liquid pipes at any side, or out of a pipe at its front.
/// "steady": true: its gas is taken and given all the while instead of at the end (more than tanks hold at once), and what goes in is used up at the start.
/// </summary>
public sealed class ProcRecipe
{
    public string Name = "";
    public (int item, int count)[] In = Array.Empty<(int, int)>();
    public (int item, double count)[] Out = Array.Empty<(int, double)>();
    public int GasIn, GasOut, Water, LiquidOut; public double GasInMol, GasOutMol, LiquidUnits, Time = 10; public bool Steady;
    /// <summary>What a batch really takes (kWh, "kwh"; 0: not said): EnergyRules. Time is then only the quickest it can be done.</summary>
    public double Kwh;
    /// <summary>The first input (machines that take one kind of item).</summary>
    public int Input => In.Length > 0 ? In[0].item : 0;
    public bool Uses(int item) => In.Any(i => i.item == item);
    /// <summary>kg going in: items, gas and water (the self-test checks that <see cref="MassOut"/> is never more).</summary>
    public double MassIn => In.Sum(i => Mass.OfItem(i.item) * i.count) + (GasIn > 0 ? GasInMol * Gas.MolarMass[GasIn] : 0) + Water * WaterMachines.UnitKg;
    public double MassOut => Out.Sum(o => Mass.OfItem(o.item) * o.count) + (GasOut > 0 ? GasOutMol * Gas.MolarMass[GasOut] : 0) + (LiquidOut > 0 ? LiquidUnits * Blocks.LiquidDensity[LiquidOut] / 8 : 0);
    public override string ToString() => Name.Length > 0 ? Name : string.Join(" + ", In.Select(i => $"{i.count} {GameAssets.ItemReg.Get(i.item)?.IdName}"));
}

/// <summary>Reading recipes and running them on a machine's "input" / "output" inventories.</summary>
public static class Processing
{
    static int ItemId(string n, string owner) => GameAssets.ItemReg.Has(n) ? GameAssets.ItemReg.Id(n) : throw new InvalidDataException($"{owner}: unknown item '{n}'");
    static int GasId(string n, string owner) { int g = Array.IndexOf(Gas.Names, n); return g > 0 ? g : throw new InvalidDataException($"{owner}: unknown gas '{n}' ({string.Join(", ", Gas.Names.Skip(1))})"); }
    public static List<ProcRecipe> Parse(JsonElement? arr, string owner, double defaultTime)
    {
        var res = new List<ProcRecipe>(); if (arr is not { ValueKind: JsonValueKind.Array } a) return res;
        foreach (var r in a.EnumerateArray())
        {
            var p = new ProcRecipe { Name = DefinitionFile.Str(r, "name") };
            if (DefinitionFile.Get(r, "in") is { ValueKind: JsonValueKind.Array } ins)
            {
                p.In = ins.EnumerateArray().Select(x => (ItemId(x[0].GetString(), owner), x.GetArrayLength() > 1 ? x[1].GetInt32() : 1)).ToArray();
                p.Out = DefinitionFile.Get(r, "out") is { ValueKind: JsonValueKind.Array } outs ? outs.EnumerateArray().Select(x => (ItemId(x[0].GetString(), owner), x.GetArrayLength() > 1 ? x[1].GetDouble() : 1)).ToArray() : p.Out;
                p.Time = DefinitionFile.Num(r, "time", defaultTime);
            }
            else
            {   // old form: one item in, one kind out
                p.In = new[] { (ItemId(DefinitionFile.Str(r, "input"), owner), 1) };
                p.Out = new[] { (ItemId(DefinitionFile.Str(r, "output"), owner), DefinitionFile.Num(r, "count", 1)) };
                p.Time = DefinitionFile.Num(r, "work", defaultTime);
            }
            if (DefinitionFile.Get(r, "gas_in") is { ValueKind: JsonValueKind.Array } gi) { p.GasIn = GasId(gi[0].GetString(), owner); p.GasInMol = gi[1].GetDouble(); }
            if (DefinitionFile.Get(r, "gas_out") is { ValueKind: JsonValueKind.Array } go) { p.GasOut = GasId(go[0].GetString(), owner); p.GasOutMol = go[1].GetDouble(); }
            p.Water = (int)DefinitionFile.Num(r, "water"); p.Kwh = DefinitionFile.Num(r, "kwh"); p.Steady = DefinitionFile.Bool(r, "steady", false);
            if (DefinitionFile.Get(r, "liquid_out") is { ValueKind: JsonValueKind.Array } lo) { string ln = lo[0].GetString(); if (!GameAssets.BlockReg.Has(ln) || !Blocks.LIQ[GameAssets.BlockReg.Id(ln)]) throw new InvalidDataException($"{owner}: '{ln}' is not a liquid"); p.LiquidOut = GameAssets.BlockReg.Id(ln); p.LiquidUnits = lo[1].GetDouble(); }
            if (p.In.Length == 0 || p.Out.Length == 0 && p.GasOut == 0 && p.LiquidOut == 0) throw new InvalidDataException($"{owner}: a recipe needs something in and something out");
            res.Add(p);
        }
        return res;
    }
    static int Count(ItemStack[] inv, int item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == item && s.State == 0).Sum(s => s.Count);
    /// <summary>The input inventory holds everything the recipe takes.</summary>
    public static bool Has(ItemStack[] inv, ProcRecipe r) => r.In.All(i => Count(inv, i.item) >= i.count);
    static string CarryKey(int item) => "carry:" + (GameAssets.ItemReg.Get(item)?.IdName ?? item.ToString());
    /// <summary>Whole items the next batch hands out (the kept fraction + this batch's count).</summary>
    static int Whole(BlockEntity e, int item, double count) => (int)Math.Floor(e.Num(CarryKey(item)) + count + 1e-9);
    /// <summary>Everything the recipe makes fits into the output inventory.</summary>
    public static bool Fits(BlockEntity e, ItemStack[] output, ProcRecipe r) => Fits(e, output, r.Out);
    public static bool Fits(BlockEntity e, ItemStack[] output, IEnumerable<(int item, double count)> outs)
    {
        if (output == null) return false;
        var copy = output.Select(x => x?.Clone()).ToArray();
        foreach (var (item, count) in outs) { int n = Whole(e, item, count); if (n > 0 && ItemsUtil.Insert(copy, new ItemStack(item, n)) < n) return false; }
        return true;
    }
    public static void Consume(ItemStack[] inv, ProcRecipe r)
    {
        foreach (var (item, count) in r.In)
        {
            int left = count;
            for (int i = 0; i < inv.Length && left > 0; i++)
                if (inv[i] is { IsEmpty: false } s && s.Item == item && s.State == 0) { int m = Math.Min(left, s.Count); s.Count -= m; left -= m; if (s.Count <= 0) inv[i] = null; }
        }
    }
    /// <summary>Hands out 'count' of an item (a fraction is kept for the next time).</summary>
    public static void Give(BlockEntity e, ItemStack[] output, int item, double count)
    {
        string k = CarryKey(item); double c = e.Num(k) + count; int n = (int)Math.Floor(c + 1e-9);
        if (n > 0) ItemsUtil.Insert(output, new ItemStack(item, n));
        e.SetNum(k, Math.Max(0, c - n));
    }
    public static void GiveAll(BlockEntity e, ItemStack[] output, ProcRecipe r) { foreach (var (item, count) in r.Out) Give(e, output, item, count); }
    /// <summary>The first recipe whose inputs are all there and whose outputs fit.</summary>
    public static ProcRecipe Job(BlockEntity e, IReadOnlyList<ProcRecipe> recipes)
    {
        var input = e.Inv("input"); var output = e.Inv("output"); if (input == null || output == null) return null;
        foreach (var r in recipes) if (Has(input, r) && Fits(e, output, r)) return r;
        return null;
    }
    /// <summary>mol of a gas in the tanks reachable through the gas pipes on any side (each tank once).</summary>
    public static double GasStored(BlockEntity e, int gas)
    {
        return GasNet.StoredAround(e, gas);
    }
    public static double GasPull(BlockEntity e, int gas, double mol) { double got = 0; foreach (var side in GasNet.Sides(e)) { if (mol - got <= 1e-9) break; got += GasNet.Pull(side, e.Pos, gas, mol - got); } return got; }
    /// <summary>Pushes gas into the tanks on any side; returns what did not fit (it goes into the air).</summary>
    public static double GasPush(BlockEntity e, int gas, double mol, bool onlySetToIt = false) { foreach (var side in GasNet.Sides(e)) { if (mol <= 1e-9) break; mol -= GasNet.Push(side, e.Pos, gas, mol, GasNet.MachineBar, null, onlySetToIt); } return Math.Max(0, mol); }
}

/// <summary>
/// An electric processing machine (crusher, ore concentrator, smelter, refiner, rolling mills): definition key "industry": {"power": E/s at
/// full speed (0: needs no power),
/// "recipes": [<see cref="ProcRecipe"/>]}. Inventories "input" and "output" (several slots); the first recipe whose inputs are all in the input
/// slots and whose outputs fit runs; less power = slower. Gas comes from / goes to gas tanks through gas pipes on any side (gas it makes with
/// nowhere to go is let into the air); water comes from a liquid pipe or tank valve at its back. A batch waits at the end until its gas and
/// water are there.
/// </summary>
public sealed class IndustryBehavior : BlockBehavior, IEnergyMachine
{
    sealed class Spec { public double Power, Kw; public bool Burns, Choose, Rolls; public List<ProcRecipe> Recipes = new(); }
    static readonly Dictionary<int, Spec> specs = new();
    static Spec SpecOf(int id)
    {
        lock (specs)
        {
            if (specs.TryGetValue(id, out var s)) return s;
            s = new Spec();
            if (DEFS[id] != null && DefinitionFile.Get(DEFS[id].Json, "properties.definition.industry") is { ValueKind: JsonValueKind.Object } j)
            {
                s.Power = DefinitionFile.Num(j, "power", 20); s.Kw = DefinitionFile.Num(j, "kw"); s.Burns = DefinitionFile.Bool(j, "burns", false); s.Choose = DefinitionFile.Bool(j, "choose", false); s.Rolls = DefinitionFile.Bool(j, "rolls", false); s.Recipes = Processing.Parse(DefinitionFile.Get(j, "recipes"), $"block {DEFS[id].FullName}", 10);
            }
            return specs[id] = s;
        }
    }
    public static IReadOnlyList<ProcRecipe> RecipesOf(int id) => BEH[id] is IndustryBehavior ? SpecOf(id).Recipes : Array.Empty<ProcRecipe>();
    public static double PowerOf(int id) => SpecOf(id).Power;
    // ---------- how much power, how long. Its power setting (number "boost": 0 x1, 1 x2, 2 x4) lets it take more and be done as much sooner: the energy a batch takes stays the same
    public static readonly double[] Boosts = { 1, 2, 4 };
    static double Boost(BlockEntity e) => Boosts[Math.Clamp((int)e.Num("boost"), 0, Boosts.Length - 1)];
    /// <summary>The most it can take (E/s).</summary>
    static double Most(BlockEntity e, Spec s) => s.Power <= 0 ? 0 : (EnergyRules.Real && s.Kw > 0 ? EnergyRules.Kw(s.Kw) : s.Power) * Boost(e);
    /// <summary>Seconds a batch takes at full power: its energy over the machine's power, but never quicker than the machine can handle it.</summary>
    static double Time(BlockEntity e, Spec s, ProcRecipe r) => s.Power <= 0 || r.Time <= 0 ? r.Time : EnergyRules.Real && r.Kwh > 0 ? Math.Max(r.Time / Boost(e), EnergyRules.Work(r.Kwh) / Most(e, s)) : r.Time / Boost(e);
    /// <summary>E/s it takes meanwhile.</summary>
    static double Draw(BlockEntity e, Spec s, ProcRecipe r) => s.Power <= 0 ? 0 : EnergyRules.Real && r is { Kwh: > 0, Time: > 0 } ? EnergyRules.Work(r.Kwh) / Time(e, s, r) : Most(e, s);
    /// <summary>For tests and lists: seconds and E/s of a recipe on a machine as it is set.</summary>
    public static (double time, double draw) Pace(BlockEntity e, ProcRecipe r) { var s = SpecOf(e.BlockId); return (Time(e, s, r), Draw(e, s, r)); }
    /// <summary>A machine that makes the one recipe chosen on its screen ("choose": true, the assembler) instead of the first one it can.</summary>
    public static bool Chooses(int id) => BEH[id] is IndustryBehavior && SpecOf(id).Choose;
    /// <summary>The recipe chosen on a choosing machine's screen (number "recipe").</summary>
    public static ProcRecipe Chosen(BlockEntity e) { var r = SpecOf(e.BlockId).Recipes; return r.Count == 0 ? null : r[Math.Clamp((int)e.Num("recipe"), 0, r.Count - 1)]; }
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    // status: 0 working, 1 idle, 2 waiting for gas, 3 waiting for water, 4 no power, 5 no fire, 6 nowhere for its liquid, 7 its gas tanks are full
    /// <summary>The liquid it made (kept till whole units): into a tank, or out of a pipe at its front. False: nothing takes it.</summary>
    static bool Pour(BlockEntity e, ProcRecipe r)
    {
        double w = e.Num("liquid_out") + r.LiquidUnits; int n = (int)Math.Floor(w + 1e-9), put = 0; if (n > 0 && WaterMachines.PoolAround(e, r.LiquidOut) is { } pool && pool.LiquidRoom() > 0) put = pool.PutLiquid(Math.Min(n, pool.LiquidRoom()), r.LiquidOut);
        if (put < n && e.Pos.V == 0 && WaterMachines.Dir(e) is var fd && e.Pos.TryOffset(fd.Item1, fd.Item2, fd.Item3, out var front) && front.Loaded && WaterMachines.IsPipe(front.Id)) { var o = WaterMachines.OutletEnd(e, r.LiquidOut); if (o.Ok && o.Pool == null && WaterMachines.Room(o.Cell, r.LiquidOut) > 0) put += AddLiquid(o.Cell, n - put, r.LiquidOut); }
        if (put < n && r.Out.Length == 0 && put == 0) return false; // (it is all it makes: it waits rather than lose it)
        e.SetNum("liquid_out", Math.Max(0, w - n)); e.SetNum("liquid_kept", e.Num("liquid_kept") + put); e.SetNum("liquid_lost", put < n ? 1 : 0); return true;
    }
    bool TryFinish(BlockEntity e, ProcRecipe r)
    {
        WaterEnd src = default;
        if (r.Steady)
        {   // (what went in is used up, its gas is given)
            if (!Processing.Fits(e, e.Inv("output"), r)) { e.SetNum("status", 1); return false; } if (r.LiquidOut > 0 && !Pour(e, r)) { e.SetNum("status", 6); return false; }
            Processing.GiveAll(e, e.Inv("output"), r); e.SetNum("loaded", 0); e.SetNum("batches", e.Num("batches") + 1); e.SetNum("status", 0); return true;
        }
        if (r.GasIn > 0 && Processing.GasStored(e, r.GasIn) < r.GasInMol - 1e-6) { e.SetNum("status", 2); return false; }
        if (r.Water > 0) { src = ElectrolyzerBehavior.WaterIn(e); if (!src.Ok || src.Available < r.Water) { e.SetNum("status", 3); return false; } }
        if (r.LiquidOut > 0 && !Pour(e, r)) { e.SetNum("status", 6); return false; }
        if (r.GasIn > 0) Processing.GasPull(e, r.GasIn, r.GasInMol);
        if (r.Water > 0) { if (src.Pool != null) src.Pool.TakeLiquid(r.Water); else TakeWater(src.Cell, r.Water); }
        Processing.Consume(e.Inv("input"), r); Processing.GiveAll(e, e.Inv("output"), r);
        if (r.GasOut > 0) { double vent = Processing.GasPush(e, r.GasOut, r.GasOutMol); e.SetNum("vented", vent > 1e-9 ? 1 : 0); e.SetNum("gas_out_kg", e.Num("gas_out_kg") + (r.GasOutMol - vent) * Gas.MolarMass[r.GasOut]); }
        e.SetNum("batches", e.Num("batches") + 1); e.SetNum("status", 0);
        return true;
    }
    /// <summary>The recipe to run: the one in progress while its items are still there; else the first whose items are there and whose gas /
    /// water is there too (oxygen makes the refiner faster: without it, the slower recipe runs); else the first whose items are there (it
    /// then waits for its gas / water at the end).</summary>
    static ProcRecipe Pick(BlockEntity e, List<ProcRecipe> recipes)
    {
        var input = e.Inv("input"); var output = e.Inv("output"); if (input == null || output == null) return null;
        int most = (int)e.Num("most"); if (most > 0) { bool enough = false; foreach (var x in output) if (x is { IsEmpty: false } && x.Count >= Math.Min(most, x.MaxStack)) enough = true; e.SetNum("enough", enough ? 1 : 0); if (enough) return null; }
        if (SpecOf(e.BlockId).Choose) { var c = Chosen(e); return c != null && Processing.Has(input, c) && Processing.Fits(e, output, c) ? c : null; }
        int ji = (int)e.Num("job"); if (ji >= 0 && ji < recipes.Count && e.Num("loaded") > 0) return recipes[ji];
        if (ji >= 0 && ji < recipes.Count && e.Num("progress") > 0 && Processing.Has(input, recipes[ji]) && Processing.Fits(e, output, recipes[ji])) return recipes[ji];
        var s2 = SpecOf(e.BlockId);
        ProcRecipe any = null;
        foreach (var r in recipes)
        {
            if (s2.Rolls && Rod(r) != e.Num("rods") > 0) continue; // (a rolling mill makes plates, or rods)
            if (!Processing.Has(input, r) || !Processing.Fits(e, output, r)) continue;
            any ??= r;
            if (r.GasIn > 0 && Processing.GasStored(e, r.GasIn) < (r.Steady ? 1e-3 : r.GasInMol) - 1e-6) continue;
            if (r.Water > 0) { var w = ElectrolyzerBehavior.WaterIn(e); if (!w.Ok || w.Available < r.Water) continue; }
            return r;
        }
        return any;
    }
    static bool Rod(ProcRecipe r) => r.Out.Length > 0 && GameAssets.ItemReg.Get(r.Out[0].item)?.IdName.EndsWith("_rod") == true;
    /// <summary>Its light goes out once it has stood still for four seconds: one that waits a moment between two batches would make its chunk's mesh and light anew twice each time.</summary>
    static void Dark(BlockEntity e, double dt) { double d = Math.Min(9, e.Num("dark") + dt); e.SetNum("dark", d); if (d >= 4) Electric.SetBool(e, "lit", false); }
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        var s = SpecOf(e.BlockId);
        if (s.Burns && !Fire.Can(e)) { e.SetNum("status", 5); Dark(e, dt); return; } // its fire needs oxygen around it
        var r = Pick(e, s.Recipes);
        if (r == null) { e.SetNum("status", 1); e.SetNum("progress", 0); e.SetNum("job", -1); Dark(e, dt); return; }
        int ji = s.Recipes.IndexOf(r); if (ji != (int)e.Num("job")) { e.SetNum("job", ji); e.SetNum("progress", 0); }
        double T = Time(e, s, r); e.SetNum("cook_time", T);
        if (e.Num("progress") >= T - 1e-9 && TryFinish(e, r)) { e.SetNum("progress", 0); r = Pick(e, s.Recipes); if (r == null) return; e.SetNum("job", s.Recipes.IndexOf(r)); T = Time(e, s, r); e.SetNum("cook_time", T); }
        if (e.Num("progress") >= T - 1e-9) return; // waiting for gas / water
        if (r.Steady) { if (r.GasIn > 0 && Processing.GasStored(e, r.GasIn) <= 1e-6) { e.SetNum("status", 2); return; } if (r.GasOut > 0 && Full(e, r, T)) { e.SetNum("status", 7); return; } if (e.Num("status") is 2 or 7) e.SetNum("status", 4); }
        if (s.Power > 0) p.Demand = Draw(e, s, r) * dt;
    }
    /// <summary>Has it tanks for this gas, and no room in them? (With none at all it goes into the air.)</summary>
    static bool Full(BlockEntity e, ProcRecipe r, double T) => GasNet.RoomAround(e, r.GasOut) <= r.GasOutMol / Math.Max(1e-9, T) * .02 && GasNet.StoredAround(e, r.GasOut) > 1e-6;
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        var s = SpecOf(e.BlockId); WaterMachines.Show(e, "power", got / dt);
        int ji = (int)e.Num("job"); if (ji < 0 || ji >= s.Recipes.Count) return; var r = s.Recipes[ji]; double T = Time(e, s, r);
        if (e.Num("progress") >= T - 1e-9) return;
        double share = s.Power > 0 ? Math.Min(1, got / (Draw(e, s, r) * dt)) : 1;
        if (s.Burns && share > 0) { double o2 = 0; foreach (var (item, count) in r.In) if (GameAssets.ItemReg.Get(item)?.FuelTime > 0) o2 += count * Fire.Of(item); if (o2 > 0) { share *= Fire.Use(e, o2 * Math.Min(1, dt * share / Math.Max(1e-9, T))); if (share <= 1e-6) { e.SetNum("status", 5); return; } } }
        if (share <= 0) { if (e.Num("status") != 5 && (!r.Steady || e.Num("status") is not (2 or 7))) e.SetNum("status", 4); return; }
        if (r.Steady)
        {
            if (r.GasIn > 0 && Processing.GasStored(e, r.GasIn) <= 1e-6 || r.GasOut > 0 && Full(e, r, T)) return; if (e.Num("loaded") <= 0) { if (!Processing.Has(e.Inv("input"), r)) return; Processing.Consume(e.Inv("input"), r); e.SetNum("loaded", 1); }
            double part = Math.Min(dt * share, T - e.Num("progress")) / Math.Max(1e-9, T); if (r.GasIn > 0) { double want = r.GasInMol * part, took = Processing.GasPull(e, r.GasIn, want); if (took < want) share *= want > 0 ? took / want : 0; part = Math.Min(part, took / r.GasInMol); }
            if (r.GasOut > 0 && GasNet.RoomAround(e, r.GasOut) is var left && left < r.GasOutMol * part && (left > 1e-6 || GasNet.StoredAround(e, r.GasOut) > 1e-6)) { share *= left / (r.GasOutMol * part); part = left / r.GasOutMol; } // (no more than its tanks still take)
            if (r.GasOut > 0) { double mol = r.GasOutMol * part, vent = Processing.GasPush(e, r.GasOut, mol); e.SetNum("vented", vent > mol * .5 ? 1 : 0); e.SetNum("gas_out_kg", e.Num("gas_out_kg") + (mol - vent) * Gas.MolarMass[r.GasOut]); }
        }
        e.SetNum("status", 0);
        double prog = Math.Min(T, e.Num("progress") + dt * share); e.SetNum("progress", prog);
        if (prog >= T - 1e-9 && TryFinish(e, r)) e.SetNum("progress", 0);
        { e.SetNum("dark", 0); Electric.SetBool(e, "lit", true); }
    }
    // ---- the screen of a choosing machine (ui "assembler"): which recipe, what it needs and how much of it is loaded
    static string ItemName(int item) => (GameAssets.ItemReg.Get(item)?.Name ?? "?").ToUpperInvariant();
    public override string UiText(BlockEntity e, string key)
    {
        var s = SpecOf(e.BlockId); var c = s.Choose ? Chosen(e) : null;
        string Need(int from, int n) => c == null ? "" : string.Join(", ", c.In.Skip(from).Take(n).Select(i =>
            $"{i.count} {ItemName(i.item)} ({e.Inv("input")?.Where(x => x is { IsEmpty: false } && x.Item == i.item).Sum(x => x.Count) ?? 0})"));
        return key switch
        {
            "recipe_name" => c == null ? "-" : $"{string.Join(" + ", c.Out.Select(o => (o.count != 1 ? $"{o.count:0.##} " : "") + ItemName(o.item)))}",
            "recipe_pos" => $"{Math.Clamp((int)e.Num("recipe"), 0, Math.Max(0, s.Recipes.Count - 1)) + 1} / {s.Recipes.Count}",
            "recipe_info" => c == null ? "" : (c.Time <= 0 && s.Power <= 0 ? "INSTANT, NO POWER" : $"{Time(e, s, c):0} S AT {Units.P(Draw(e, s, c))}") + $", PARTS {Mass.Text(c.MassIn)} -> {Mass.Text(c.MassOut)}",
            "needs1" => Need(0, 2), "needs2" => Need(2, 2), "needs3" => Need(4, 2),
            "status" => Describe(e),
            "rolls_text" => e.Num("rods") > 0 ? "MAKES RODS" : "MAKES PLATES",
            "most_text" => e.Num("most") > 0 ? $"STOPS AT {e.Num("most"):0} IN ITS OUTPUT" : "MAKES AS MANY AS FIT",
            "boost_text" => $"POWER x{Boost(e):0}: up to {Units.P(Most(e, s))}",
            _ => null,
        };
    }
    /// <summary>How many of its product a machine leaves in its output before it stops (number "most", 0: till it is full; set on the assembler's screen): so that one does not eat all there is of a metal.</summary>
    static readonly double[] Mosts = { 0, 1, 4, 16, 64 };
    public override void UiSet(BlockEntity e, string key, double v)
    {
        if (key == "do_rolls") { e.SetNum("rods", e.Num("rods") > 0 ? 0 : 1); e.SetNum("progress", 0); e.SetNum("job", -1); return; }
        if (key == "do_most") { e.SetNum("most", Mosts[(Array.IndexOf(Mosts, e.Num("most")) + 1) % Mosts.Length]); return; }
        if (key == "boost")
        {   // (what is done stays done)
            var sp = SpecOf(e.BlockId); int ji = (int)e.Num("job"); var now = ji >= 0 && ji < sp.Recipes.Count ? sp.Recipes[ji] : null; double was = now == null ? 0 : Time(e, sp, now); e.SetNum("boost", Math.Clamp((int)v, 0, Boosts.Length - 1)); if (was > 0) { double T = Time(e, sp, now); e.SetNum("progress", e.Num("progress") / was * T); e.SetNum("cook_time", T); } return;
        }
        int n = SpecOf(e.BlockId).Recipes.Count; if (n == 0) return;
        int r = Math.Clamp((int)e.Num("recipe"), 0, n - 1);
        var rs = SpecOf(e.BlockId).Recipes; bool Gone(int i) => rs[i].Out.Any(o => GameAssets.ItemReg.Get(o.item)?.HasTag("retired") == true); // (what has been replaced is not offered any more)
        int step = key == "recipe_next" ? 1 : key == "recipe_prev" ? n - 1 : 0; if (step > 0) { r = (r + step) % n; for (int i = 0; i < n && Gone(r); i++) r = (r + step) % n; } else if (key == "recipe") r = Math.Clamp((int)v, 0, n - 1); else return;
        e.SetNum("recipe", r); e.SetNum("progress", 0); e.SetNum("job", -1);
    }
    public override string Describe(BlockEntity e)
    {
        var s = SpecOf(e.BlockId); int ji = (int)e.Num("job"); var r = ji >= 0 && ji < s.Recipes.Count ? s.Recipes[ji] : null;
        string what = r == null ? "" : $"{r}  ";
        return (int)e.Num("status") switch
        {
            1 => e.Num("enough") > 0 && e.Num("most") > 0 ? $"HAS MADE {e.Num("most"):0}: TAKE SOME OUT AND IT GOES ON" : s.Choose ? "WAITING FOR PARTS (OR THE OUTPUT IS FULL)" : "IDLE: NOTHING IT CAN WORK IN THE INPUT SLOTS, OR THE OUTPUT IS FULL",
            2 => $"{what}WAITING FOR {r?.GasInMol:0} MOL OF {Gas.Name(r?.GasIn ?? 0).ToUpperInvariant()} (GAS TANKS ON GAS PIPES AT ANY SIDE; {Processing.GasStored(e, r?.GasIn ?? 0):0} THERE)",
            3 => $"{what}WAITING FOR {r?.Water} UNITS OF WATER (A LIQUID PIPE OR TANK VALVE AT ITS BACK)",
            4 => $"{what}NO POWER: NEEDS {Units.P(r == null ? Most(e, s) : Draw(e, s, r))}",
            5 => Fire.Why(e.Pos),
            6 => $"{what}NOWHERE FOR ITS {DEFS[r?.LiquidOut ?? 0]?.Name.ToUpperInvariant()}: A TANK BY ITS VALVE OR LIQUID PIPES AT A SIDE, OR A PIPE AT ITS FRONT",
            7 => $"{what}ITS {Gas.Name(r?.GasOut ?? 0).ToUpperInvariant()} TANKS ARE FULL",
            _ when s.Power <= 0 && (r?.Time ?? 0) <= 0 => s.Choose ? "MAKES IT AS SOON AS ITS PARTS ARE IN" : $"{what}READY",
            _ => $"{what}{e.Num("progress"):0.0} / {e.Num("cook_time"):0} S  {(s.Power > 0 ? $"{Units.P(e.Num("power"))} / {Units.P(r == null ? Most(e, s) : Draw(e, s, r))}" : "SELF-HEATED")}" +
                 (r?.GasOut > 0 ? (e.Num("vented") > 0 ? $"  {Gas.Name(r.GasOut).ToUpperInvariant()} INTO THE AIR (NO TANK ON ITS GAS PIPES)" : $"  {e.Num("gas_out_kg"):0.0} KG {Gas.Name(r.GasOut).ToUpperInvariant()} STORED") : "") + (r?.LiquidOut > 0 ? e.Num("liquid_lost") > 0 ? $"  ITS {DEFS[r.LiquidOut].Name.ToUpperInvariant()} IS LOST (NO TANK)" : $"  {e.Num("liquid_kept"):0} UNITS OF {DEFS[r.LiquidOut].Name.ToUpperInvariant()} MADE" : "")
        };
    }
}

/// <summary>
/// Air separation unit: cools air until it turns liquid and distils it (oxygen boils at -183 C, nitrogen at -196 C), the way nearly all
/// industrial oxygen is made. Real cost ~0.4 kWh per m^3 of oxygen (~32 kJ a mol, 2.6 E): with 100 E/s it makes ~38 mol (1.2 kg) of
/// oxygen a second, 25 times what an electrolyzer of the same power gives as its by-product. The oxygen goes into gas tanks on gas pipes at
/// any side; the nitrogen (3.7 mol for each of oxygen) into tanks set to take nitrogen (right click a tank), else back into the air. Stops
/// when the oxygen tanks are full.
/// </summary>
public sealed class AirSeparatorBehavior : BlockBehavior, IEnergyMachine
{
    double Big(int id) => Electric.Key(this, id, "scale", "by", 1);
    public const double Power = 100, EPerMol = 32000 / WaterMachines.JoulesPerE;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Room(BlockEntity e)
    {
        return GasNet.RoomAround(e, Gas.Oxygen);
    }
    /// <summary>Share of its full output the air around it allows: its intake takes a fixed volume, so it follows the oxygen in it (Earth's
    /// sea-level air, 0.21 bar of oxygen, is full output; a vacuum or carbon dioxide gives nothing).</summary>
    public static double AirShare(BlockEntity e) => Math.Clamp(Atmosphere.At(e.Pos).O2Bar / .2, 0, 1);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p)
    {
        double share = AirShare(e); e.SetNum("air_share", share); if (share <= 1e-6) { e.SetNum("room", -1); return; }
        double room = Room(e); e.SetNum("room", room); if (room <= 1e-6) return;
        p.Demand = Math.Min(Power * Big(e.BlockId) * share * dt, room * EPerMol);
    }
    public void Settle(BlockEntity e, double dt, double made, double got)
    {
        WaterMachines.Show(e, "power", got / dt); if (got <= 0) return;
        double mol = got / EPerMol, left = Processing.GasPush(e, Gas.Oxygen, mol);
        e.SetNum("o2_kg", e.Num("o2_kg") + (mol - left) * Gas.MolarMass[Gas.Oxygen]);
        double n2 = (mol - left) * Gas.AirComp[Substance.N2] / Gas.AirComp[Substance.O2], n2Left = Processing.GasPush(e, Gas.Nitrogen, n2, true);
        e.SetNum("n2_kg", e.Num("n2_kg") + (n2 - n2Left) * Gas.MolarMass[Gas.Nitrogen]);
    }
    public override string Describe(BlockEntity e) => e.Num("room") < 0 ? $"NO OXYGEN IN THE AIR HERE ({Atmosphere.At(e.Pos).Text})" : e.Num("room") <= 1e-6 ? "NO ROOM: NEEDS A GAS TANK (OR GAS PIPES TO ONE) THAT TAKES OXYGEN" :
        $"MAKING {e.Num("power") / EPerMol:0.0} MOL ({e.Num("power") / EPerMol * Gas.MolarMass[Gas.Oxygen] * 3600:0} KG AN HOUR) OF OXYGEN  {Units.P(e.Num("power"))} / {Units.P(Power * Big(e.BlockId))}  {e.Num("o2_kg"):0.0} KG MADE{(e.Num("n2_kg") > 0 ? $", {e.Num("n2_kg"):0.0} KG OF NITROGEN KEPT" : "")}";
}
