namespace CubePlanet;

/// <summary>
/// --drill METRES [--on PLANET] [--places N] [--bit 3|5|9] (no window): what a drill rig brings up. A real rig with its bit, pipes, a full battery and a chest beside it is put on the land at a few places far apart and drills so deep, once with each
/// bit; what comes into the chest is counted. Says how long it took, what ore there was, and what the biggest finds were.
/// </summary>
public static class DrillCheck
{
    public static int Run(double metres, string planet, int places, int only)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int It(string n) => GameAssets.ItemReg.Id(n); var def = planet == null ? null : Universe.Find(planet, out _); EnergyRules.Mult = EnergyRules.Normal;
        var ores = Ores.ORES.SelectMany(o => new[] { o.id, o.deep }).Append(Blocks.Sulphur).Append(Blocks.UraniumOre).Append(Blocks.LithiumOre).Append(Blocks.MeteoricIron).Append(Blocks.CarbonStone).ToHashSet(); string Kind(int b) => DEFS[b].IdName.Replace("deepslate_", "");
        foreach (var (rig, bit) in new[] { ("miner", "drill_bit_3"), ("heavy_drill_rig", "drill_bit_5"), ("heavy_drill_rig", "drill_bit_9") })
        {
            if (only > 0 && !bit.EndsWith("_" + only)) continue;
            var sum = new Dictionary<string, double>(); double blocks = 0, hours = 0, down = 0; int done = 0; var each = new List<string>();
            for (int t = 0, at = 0; t < 4000 && at < places; t++)
            {
                World.InitWorldData(def == null ? 300000 : 0, 1337, def); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); PlayerPhysics.P.on = false; World.chunks.Clear(); World.chunkMap.Clear();
                double y = 1 - 2 * ((t * 37 % 4000) + .5) / 4000, q = Math.Sqrt(1 - y * y), a = 2.39996 * (t * 37 % 4000); V3 u = new(q * Math.Cos(a), y, q * Math.Sin(a)); var g = LandingSite.Ground(u); if (g.h < 4 || Math.Abs(y) > .8) continue; V3 p0 = u * (World.R + g.h + 3); if (!BlockPos.TryAt(p0.X, p0.Y, p0.Z, out var c0)) continue;
                var made = new List<Chunk>(); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int k = -1; k <= 1; k++) { var c = new Chunk { key = BlockAccess.ck(c0.B, c0.F, (c0.X >> 5) + x, (c0.Y >> 5) + k, (c0.Z >> 5) + z), band = c0.B, face = c0.F, cx = (c0.X >> 5) + x, cy = (c0.Y >> 5) + k, cz = (c0.Z >> 5) + z }; World.AddChunk(c); made.Add(c); }
                Parallel.ForEach(made, c => ChunkGenerator.Ensure(c)); foreach (var c in made) c.built = true; while (c0.TryOffset(0, -1, 0, out var dn) && dn.Loaded && (dn.Id == 0 || DEFS[dn.Id].Model is "cross" or "attached")) c0 = dn; if (!c0.TryOffset(0, -1, 0, out var floor) || Blocks.LIQ[floor.Id]) continue; at++;
                BlockPos At(int x, int k, int z) { c0.TryOffset(x, k, z, out var p); return p; } BlockEntity Put(int x, int k, int z, string n) { var p = At(x, k, z); p.Set(Id(n)); var be = BlockStates.EntityOrNew(p, Id(n)); BEH[Id(n)]?.OnPlace(p, Id(n)); return be; }
                var e = Put(0, 0, 0, rig); var bat = Put(1, 0, 0, "battery"); var chest = Put(-1, 0, 0, "chest"); e.Inv("bit")[0] = new ItemStack(It(bit), 1); e.SetNum("limit", metres); var beh = (DrillRigBehavior)BEH[e.BlockId]; var pipe = new ItemStack(It("drill_pipe"), 64); double secs = 0; var got = new Dictionary<int, int>();
                void Empty(ItemStack[] inv) { for (int i = 0; inv != null && i < inv.Length; i++) if (inv[i] is { IsEmpty: false } s) { got[s.Item] = got.GetValueOrDefault(s.Item) + s.Count; inv[i] = null; } }
                while (secs < 4e5 && e.Num("status") is 0 or 13 or 3) { bat.SetNum("energy", BatteryBehavior.Capacity); for (int i = 0; i < 2; i++) if (e.Inv("pipes")[i] is not { Count: > 32 }) e.Inv("pipes")[i] = pipe.Clone(); for (int i = 0; i < 20; i++) { BlockActions.Tick(.1); EnergyNet.Tick(.1); } secs += 2; Empty(chest.Inv("slots")); }
                Empty(e.Inv("output")); double deep = e.Num("deep"); int all = got.Values.Sum(); var found = got.Where(o => GameAssets.ItemReg.Get(o.Key).PlacesBlockId is > 0 and var b && ores.Contains(b)).GroupBy(o => Kind(GameAssets.ItemReg.Get(o.Key).PlacesBlockId)).ToDictionary(o => o.Key, o => o.Sum(r => r.Value));
                foreach (var (k, n) in found) sum[k] = sum.GetValueOrDefault(k) + n; blocks += all; hours += secs / 3600; down += deep; done++; each.Add($"DRILL     {OrbitPlan.Lat(u) * 57.2958:0} {OrbitPlan.Lon(u) * 57.2958:0}: {deep:0} m in {secs / 60:0} min, {all} blocks, {found.Values.Sum()} of ore{(e.Num("status") == 14 ? "" : "; stopped: " + beh.Describe(e))} ({string.Join(", ", found.OrderByDescending(o => o.Value).Select(o => $"{o.Key} {o.Value}"))})");
            }
            if (done == 0) { Console.WriteLine("DRILL no land found"); return 1; }
            Console.WriteLine($"DRILL {rig}, {bit}: on average {down / done:0} m down, {hours / done * 60:0} min, {blocks / done:0} blocks, {sum.Values.Sum() / done:0.0} of ore ({100 * sum.Values.Sum() / blocks:0.00} %): {string.Join(", ", sum.OrderByDescending(o => o.Value).Select(o => $"{o.Key} {o.Value / done:0.0}"))}"); foreach (string s in each) Console.WriteLine(s);
        }
        return 0;
    }
}
