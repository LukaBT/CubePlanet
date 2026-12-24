namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Energy in real units (EnergyRules): what every recipe takes, the world's multiplier, the power setting, sun, wind, batteries and cables; worlds of before keep their numbers; no energy out of nothing.</summary>
    static void EnergyTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n); double was = EnergyRules.Mult, wasSun = Sky.SUNA, J = WaterMachines.JoulesPerE;
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ; var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -2; dx <= 1; dx++) { long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); } ChunkGenerator.Ensure(c); c.built = true; }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z); void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        void Put(int x, int y, int z, string block, string facing = null) { int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing"); if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing)); p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key]; int CountIn(ItemStack[] inv, string item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == Item(item)).Sum(s => s.Count);
        void Clear() { Tanks.Reset(); GasRooms.Reset(); for (int y = -2; y <= 8; y++) for (int z = -3; z <= 3; z++) for (int x = -20; x <= 6; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } }
        double Kwh(double e) => e * J / 3.6e6;
        try
        {
            Check(Units.P(1) == "12.3 kW" && Units.P(1000 / J * .1) == "100 W" && Units.P(2e6 / J) == "2 MW" && Units.E(2000) == "6.81 kWh" && Units.E(0) == "0 Wh" && Units.E(3.6e9 / J) == "1 MWh", $"power in watts, energy in watt-hours ({Units.P(1)}, {Units.P(2e6 / J)}, {Units.E(2000)})");

            // ---- every recipe: its real energy, at every multiplier and power setting; before: as it was
            int n = 0; var bad = new List<string>(); foreach (var d in DEFS) if (d != null && BEH[d.Id] is IndustryBehavior && IndustryBehavior.PowerOf(d.Id) > 0)
                {
                    var e = new BlockEntity(default, d.Id, d.State); double p0 = IndustryBehavior.PowerOf(d.Id); foreach (var r in IndustryBehavior.RecipesOf(d.Id))
                    {
                        n++; e.SetNum("boost", 0); EnergyRules.Mult = 0; var old = IndustryBehavior.Pace(e, r); if (old.time != r.Time || old.draw != p0) bad.Add($"{d.IdName} {r} changed for old worlds"); if (r.Kwh <= 0) bad.Add($"{d.IdName} {r} has no energy");
                        foreach (double m in new[] { 1.0, 25, 100 }) { EnergyRules.Mult = m; double first = 0; for (int b = 0; b < 3; b++) { e.SetNum("boost", b); var (t, w) = IndustryBehavior.Pace(e, r); if (Math.Abs(Kwh(t * w) * m / r.Kwh - 1) > 1e-9 || t < r.Time / IndustryBehavior.Boosts[b] - 1e-9) bad.Add($"{d.IdName} {r} x{m} boost {b}: {Kwh(t * w) * m:0.0} kWh in {t:0.0} s"); if (b == 0) first = t; else if (Math.Abs(t * IndustryBehavior.Boosts[b] / first - 1) > 1e-9) bad.Add($"{d.IdName} {r}: power x{IndustryBehavior.Boosts[b]} is not that much quicker"); } }
                    }
                }
            Check(n > 100 && bad.Count == 0, $"{n} recipes take their real energy over the world's multiplier; four times the power, a quarter of the time; as before in old worlds{(bad.Count > 0 ? ": " + string.Join("; ", bad.Take(4)) : "")}");

            // ---- nothing for nothing: hydrogen there and back, whatever the multiplier
            foreach (double m in new[] { 0.0, 25, 100 }) { EnergyRules.Mult = m; double into = Hydrogen.Hhv / ElectrolyzerBehavior.Efficiency, outOf = Hydrogen.Lhv * FuelCellBehavior.Efficiency; if (outOf >= into) Check(false, "a fuel cell gives back more than the electrolyzer took"); }
            EnergyRules.Mult = 100; Clear(); foreach (var (x, y) in new[] { (0, 0), (1, 0) }) Put(x, y, 0, "battery"); E(0, 0, 0).SetNum("energy", BatteryBehavior.Capacity); E(1, 0, 0).SetNum("energy", 0); double s0 = E(0, 0, 0).Num("energy"); Ticks(600); double s1 = E(0, 0, 0).Num("energy") + E(1, 0, 0).Num("energy"); Check(s1 <= s0 + 1e-6 && Math.Abs(Kwh(BatteryBehavior.Capacity) - 400) < .01, $"batteries hold {Units.E(BatteryBehavior.Capacity)} and make none ({Units.E(s0)} before, {Units.E(s1)} after a minute side by side)");

            // ---- a smelter making bricks, measured at its batteries; then with four times the power
            (double kwh, double secs) Bricks(double mult, int boost)
            {
                EnergyRules.Mult = mult; Clear(); Put(0, 0, 0, "smelter", "north"); for (int x = 1; x <= 5; x++) for (int y = 0; y <= 3; y++) { Put(x, y, 0, "battery"); E(x, y, 0).SetNum("energy", BatteryBehavior.Capacity / 2); } double before = 20 * BatteryBehavior.Capacity / 2; var m = E(0, 0, 0); BEH[m.BlockId].UiSet(m, "boost", boost); m.Inv("input")[0] = new ItemStack(Item("dark_regolith"), 5);
                int i = 0; for (; i < 9000 && CountIn(m.Inv("output"), "regolith_bricks") < 4; i++) Ticks(1); double after = 0; for (int x = 1; x <= 5; x++) for (int y = 0; y <= 3; y++) after += E(x, y, 0).Num("energy"); return (Kwh(before - after) * BatteryBehavior.Efficiency, i / 10.0);
            }
            var b1 = Bricks(25, 0); var b4 = Bricks(25, 2); var b100 = Bricks(100, 0); var bOld = Bricks(0, 0); Check(Math.Abs(b1.kwh - 128) < 2 && Math.Abs(b1.secs - 115.2) < 1 && Math.Abs(b4.kwh - 128) < 2 && Math.Abs(b4.secs - 28.8) < 1 && Math.Abs(b100.kwh - 32) < 1 && Math.Abs(bOld.secs - 20) < .5 && Math.Abs(bOld.kwh - 4.09) < .2, $"4 bricks (3,200 kWh in reality) at x25: {b1.kwh:0} kWh in {b1.secs:0} s; with power x4 {b4.kwh:0} kWh in {b4.secs:0} s; at x100 {b100.kwh:0} kWh in {b100.secs:0} s; in a world of before {bOld.kwh:0.0} kWh in {bOld.secs:0} s");
            // ---- changed while it works: what is done stays done
            { EnergyRules.Mult = 25; Clear(); Put(0, 0, 0, "smelter", "north"); var m = E(0, 0, 0); m.Inv("input")[0] = new ItemStack(Item("dark_regolith"), 5); for (int x = 1; x <= 5; x++) for (int y = 0; y <= 3; y++) { Put(x, y, 0, "battery"); E(x, y, 0).SetNum("energy", BatteryBehavior.Capacity / 2); } Ticks(576); double half = m.Num("progress") / m.Num("cook_time"); BEH[m.BlockId].UiSet(m, "boost", 2); double still = m.Num("progress") / m.Num("cook_time"); string text = BEH[m.BlockId].UiText(m, "boost_text"), say = BEH[m.BlockId].Describe(m); Ticks(150); Check(Math.Abs(half - .5) < .02 && Math.Abs(half - still) < 1e-9 && CountIn(m.Inv("output"), "regolith_bricks") == 4 && text == "POWER x4: up to 16 MW" && say.Contains("MW"), $"turned up half way it goes on from there ({text})"); }
            // ---- one thin cable: no more than copper carries
            { EnergyRules.Mult = 25; Clear(); Put(0, 0, 0, "smelter", "north"); Put(1, 0, 0, "copper_cable"); for (int x = 2; x <= 6; x++) { Put(x, 0, 0, "battery"); Put(x, 1, 0, "battery"); E(x, 0, 0).SetNum("energy", BatteryBehavior.Capacity / 2); E(x, 1, 0).SetNum("energy", BatteryBehavior.Capacity / 2); } var m = E(0, 0, 0); m.Inv("input")[0] = new ItemStack(Item("dark_regolith"), 5); Ticks(100); double mw = m.Num("power") * J / 1e6; Check(mw is > 1.7 and < 1.95, $"through one copper cable it gets {mw:0.00} MW of its 4"); }

            // ---- sun and wind against the numbers of before
            Clear(); Put(0, 0, 0, "solar_panel_medium"); var pe = BlockStates.entities.Values.First(q => BEH[q.BlockId] is SolarPanelBehavior); Put(0, 1, 3, "battery"); double best = 0, at = 0; for (int h = 0; h < 24; h++) { Sky.SetSun(h * Math.PI / 12); double l = SolarPanelBehavior.OnPanel(pe.Pos, 0); if (l > best) { best = l; at = h * Math.PI / 12; } } Sky.SetSun(at); var pl = new EnergyPlan(); double Sun(double m) { EnergyRules.Mult = m; pl = new EnergyPlan(); BEH[pe.BlockId].OnPlace(pe.Pos, pe.BlockId); ((IEnergyMachine)BEH[pe.BlockId]).Plan(pe, 1e-6, ref pl); return (pl.Fixed + pl.Dispatch + pl.DispatchStore) / 1e-6 * J / 1000; }
            double sOld = Sun(0), s25 = Sun(25), sReal = Sun(1); Check(sOld > 20 && Math.Abs(s25 / sOld - 22.0 / 171.675) < .01 && Math.Abs(s25 / sReal - 25) < .5, $"a medium solar panel now: {sReal:0.00} kW in reality, {s25:0.0} at x25, {sOld:0} in a world of before");
            { Put(0, 4, 0, "wind_turbine", "north"); var te = E(0, 4, 0); var wt = (WindTurbineBehavior)BEH[te.BlockId]; double w0 = 0, w25 = 0; var (fs, fh) = (Kinetics.FixedSpeed, Kinetics.FixedHeading); Kinetics.SetWind(8, 0); EnergyRules.Mult = 0; w0 = wt.Power(te); EnergyRules.Mult = 25; w25 = wt.Power(te); (Kinetics.FixedSpeed, Kinetics.FixedHeading) = (fs, fh); Check(w0 > 0 && w25 / w0 is > .95 and < 1.15, $"a wind turbine at x25 gives what it always did ({Units.P(w0)}, now {Units.P(w25)})"); }
            double rock = EnergyRules.DigKwh(Stone), soil = EnergyRules.DigKwh(Dirt); EnergyRules.Mult = 25; double secs = DrillRigBehavior.DigCost(Stone) / 20; Check(rock == 7.5 && soil < 1 && secs is > 3.5 and < 5.5, $"a miner takes {secs:0.0} s for a block of stone");

            // ---- with the world: saved, read again; one without it is of before
            string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_energy_" + Environment.ProcessId); var (h0, c0) = (WorldSave.Home, WorldSave.Current); WorldSave.Home = WorldSave.Current = null; EnergyRules.Mult = 25; WorldSave.SaveTo(dir, "energy"); double saved = WorldSave.EnergyOf(WorldSave.ReadInfo(dir)); EnergyRules.Mult = 0; WorldSave.SaveTo(dir, "energy"); double none = WorldSave.EnergyOf(WorldSave.ReadInfo(dir)); try { Directory.Delete(dir, true); } catch { } (WorldSave.Home, WorldSave.Current) = (h0, c0);
            Check(saved == 25 && none == 0 && !EnergyRules.Real && BatteryBehavior.Capacity == 2000 && EnergyNet.CableSpec(Id("copper_cable")).Cap == 64, "a world keeps its multiplier; one without has the old numbers");
        }
        finally { EnergyRules.Mult = was; Sky.SetSun(wasSun); Clear(); foreach (var c in made) FreeChunk(c); }
    }
}
