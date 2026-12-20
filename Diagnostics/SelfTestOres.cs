namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Ores by what a world is made of and what happened to it (OreRules, terrain version 5): the rules, the ground itself, a loose moon, meteoric iron's use.</summary>
    static void OreTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); PlanetDef D(string n) => Universe.Find(n, out _); double Much(PlanetDef p, int id) => OreRules.Of(p).FirstOrDefault(q => q.id == id).much; int[] metals = { CopperOre, GoldOre, TinOre, LeadOre, ZincOre };
        try
        {
            // ---- the rules
            PlanetDef earth = D("earth"), mars = D("mars"), moon = D("moon"), io = D("io"), titan = D("titan"), phobos = D("phobos"), merc = D("mercury"), venus = D("venus");
            Check(Ores.ORES.All(o => Math.Abs(Much(earth, o.id) - 1) < .01) && Much(earth, MeteoricIron) == 0, "Earth has all the ores it had, each as much as ever");
            Check(new[] { mars, moon, io, titan, phobos, merc, venus }.All(p => Much(p, CoalOre) == 0 && Much(p, Bauxite) == 0) && Much(mars, IronOre) is > 1.3 and < 2.5 && metals.All(m => Much(mars, m) is > .05 and < .6 && Much(moon, m) < .1) && Much(moon, IlmeniteOre) > 1 && Much(moon, IlmeniteOre) > Much(merc, IlmeniteOre), $"without life no coal, without rain no bauxite; Mars has {Much(mars, IronOre):0.0} x Earth's iron ore and {Much(mars, CopperOre):0.00} x its copper, the Moon {Much(moon, IlmeniteOre):0.0} x its ilmenite and {Much(moon, CopperOre):0.00} x its copper");
            Check(Much(io, Blocks.Sulphur) >= 3 && Much(titan, IronOre) == 0 && Much(titan, MeteoricIron) > .2 && Much(phobos, MeteoricIron) > 1 && Much(phobos, NickelOre) > 1.5 && Much(venus, MeteoricIron) == 0 && Much(mars with { Rules = 3 }, CoalOre) == 1, $"sulphur on Io, only fallen rock and iron in Titan's ice, metal all through Phobos ({Much(phobos, MeteoricIron):0.0}); worlds of before keep Earth's ores");
            int n = 0, bad = 0; var has = new Dictionary<int, int>(); for (long s = 0; s < 500; s++) foreach (var p in Universe.Planets(414, s)) foreach (var b in Universe.Moons(p).Prepend(p)) { var l = OreRules.Of(b); if (b.NoGround) { if (l.Count > 0) bad++; continue; } n++; if (l.Count == 0 || l.Any(q => !(q.much > 0 && q.much <= 3)) || l.Any(q => q.id == CoalOre) != b.Life || l.Select(q => q.id).Distinct().Count() != l.Count) bad++; foreach (var q in l) has[q.id] = has.GetValueOrDefault(q.id) + 1; } Check(bad == 0, $"{n} planets and moons: every one has something to dig for, coal only where there is life ({has.GetValueOrDefault(CoalOre)} of them)");

            // ---- the ground itself: the same chunks under the land of a few worlds
            Dictionary<int, int> Dig(PlanetDef d, int terrain, out long cells, out Dictionary<(int, int, int), ushort[]> raw)
            {
                World.InitWorldData(d == null ? 300000 : 0, 1337, terrain, d); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; raw = new(); var l = new List<Chunk>(); int b0 = -1, f = 0, x0 = 0, y0 = 0, z0 = 0;
                for (int t = 0; t < 4000 && b0 < 0; t++) { double y = 1 - 2 * (t + .5) / 4000, q = Math.Sqrt(1 - y * y); V3 u = new(q * Math.Cos(2.39996 * t), y, q * Math.Sin(2.39996 * t)); if (Math.Abs(y) > .6) continue; TerrainGen.Terrain(u.X, u.Y, u.Z, 0); if (TerrainGen.gH < 6) continue; V3 g = u * (World.R + TerrainGen.gH); int b = P2b(g.X, g.Y, g.Z); if (b < 0 || PX < 200 || PZ < 200 || PX > bands[b].fc * 32 - 200 || PZ > bands[b].fc * 32 - 200 || PY < 260) continue; b0 = b; f = PF; x0 = PX >> 5; y0 = PY >> 5; z0 = PZ >> 5; }
                for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) for (int y = -5; y <= 0; y++) l.Add(new Chunk { key = ck(b0, f, x0 + x, y0 + y, z0 + z), band = b0, face = f, cx = x0 + x, cy = y0 + y, cz = z0 + z });
                Parallel.ForEach(l, c => { BlockAccess.ResetBlkCache(); ChunkGenerator.Ensure(c); }); var got = new Dictionary<int, int>(); cells = 0; foreach (var c in l) { raw[(c.cx - x0, c.cy - y0, c.cz - z0)] = c.d; foreach (ushort v in c.d) if (v != 0) { cells++; got[v] = got.GetValueOrDefault(v) + 1; } } return got;
            }
            int Of(Dictionary<int, int> g, params int[] ids) => ids.Sum(i => g.GetValueOrDefault(i)); int[] coal = { CoalOre, DeepslateCoalOre }, iron = { IronOre, DeepslateIronOre }, copper = { CopperOre, DeepslateCopperOre };
            var e3 = Dig(null, 3, out long ce, out var r3); var e5 = Dig(null, 5, out _, out var r5); long other = 0, sulphur = 0; foreach (var (k, a) in r3) { var b = r5[k]; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) { if (b[i] == Blocks.Sulphur) sulphur++; else other++; } } Check(other == 0 && sulphur > 0 && Of(e3, coal) > 200, $"Earth's ground is as before but for {sulphur} blocks of sulphur in {ce:N0}");
            double Per(int c, long all) => c * 1e6 / Math.Max(1, all); double eIron = Per(Of(e5, iron), ce), eCop = Per(Of(e5, copper), ce);
            var m5 = Dig(mars, 5, out long cm, out _); var l5 = Dig(moon, 5, out long cl, out _); double mIron = Per(Of(m5, iron), cm), mCop = Per(Of(m5, copper), cm); Check(Of(m5, coal) == 0 && Of(m5, Bauxite, Water, Oil) == 0 && mIron > eIron * 1.15 && mCop < eCop * .7 && mCop > 0 && Of(m5, Basalt) > 10000, $"Mars, a million blocks: {mIron:0} of iron ore (Earth {eIron:0}), {mCop:0} of copper ({eCop:0}), no coal");
            Check(Of(l5, coal) + Of(l5, Bauxite, Water, Oil) == 0 && Of(l5, IlmeniteOre) > Of(e5, IlmeniteOre) * .8 && Of(l5, MeteoricIron) > 0 && Per(Of(l5, copper), cl) < eCop * .2 && Of(l5, Anorthosite) > 10000, $"the Moon: {Per(Of(l5, IlmeniteOre), cl):0} of ilmenite, {Of(l5, MeteoricIron)} blocks of meteoric iron near its surface, no water, no coal");
            var t5 = Dig(titan, 5, out long ct, out _); Check(Of(t5, iron) + Of(t5, copper) + Of(t5, coal) == 0 && Of(t5, CarbonStone) > 50 && Of(t5, MeteoricIron) > 0, $"Titan's ice: {Per(Of(t5, CarbonStone), ct):0} of carbon stone a million, {Of(t5, MeteoricIron)} blocks of meteoric iron, nothing else");

            // ---- a loose moon, and what its metal is good for
            var rock = D("414:0:3:1"); World.InitWorldData(0, 0, rock.Terrain, rock); var v = LooseMoon.Here; var inside = new Dictionary<int, int>(); long all = 0; foreach (var c in v.Chunks.Values.Where(c => c.Full).Take(200)) foreach (ushort b in c.Ids) { all++; inside[b] = inside.GetValueOrDefault(b) + 1; } Check(Of(inside, MeteoricIron) / (double)all is > .004 and < .06 && Of(inside, coal) == 0 && Of(inside, MeteoricIron) > Of(inside, iron), $"a loose moon of {DEFS[Strata.Upper].Name.ToLowerInvariant()}: {100.0 * Of(inside, MeteoricIron) / all:0.0} % of its inside is meteoric iron");
            var def = DEFS[Id("refiner")].Json.ToString(); double steel = 58 * GameAssets.ItemReg.Get(GameAssets.ItemReg.Id("nickel_steel_ingot")).Mass, block = DEFS[MeteoricIron].Mass; Check(def.Contains("\"meteoric_iron\"") && steel < block && steel > block * .85, $"a block of it ({block / 1000:0.0} t) melts in the refiner into 58 ingots of nickel steel ({steel / 1000:0.0} t), without coal");
        }
        finally { Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
