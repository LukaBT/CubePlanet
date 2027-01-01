namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Ores by what a world is made of and what happened to it (OreRules): the rules, the ground itself, a loose moon, meteoric iron's use.</summary>
    static void OreTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); PlanetDef D(string n) => Universe.Find(n, out _); double Much(PlanetDef p, int id) => OreRules.Of(p).FirstOrDefault(q => q.id == id).much; int[] metals = { CopperOre, GoldOre, TinOre, LeadOre, ZincOre };
        try
        {
            // ---- the rules
            PlanetDef earth = D("earth"), mars = D("mars"), moon = D("moon"), io = D("io"), titan = D("titan"), phobos = D("phobos"), merc = D("mercury"), venus = D("venus");
            Check(Ores.ORES.All(o => Math.Abs(Much(earth, o.id) - 1) < .01) && Much(earth, MeteoricIron) == 0, "Earth has all the ores it had, each as much as ever");
            Check(new[] { mars, moon, io, titan, phobos, merc, venus }.All(p => Much(p, CoalOre) == 0 && Much(p, Bauxite) == 0) && Much(mars, IronOre) is > 1.3 and < 2.5 && metals.All(m => Much(mars, m) is > .05 and < .6 && Much(moon, m) < .1) && Much(moon, IlmeniteOre) > 1 && Much(moon, IlmeniteOre) > Much(merc, IlmeniteOre), $"without life no coal, without rain no bauxite; Mars has {Much(mars, IronOre):0.0} x Earth's iron ore and {Much(mars, CopperOre):0.00} x its copper, the Moon {Much(moon, IlmeniteOre):0.0} x its ilmenite and {Much(moon, CopperOre):0.00} x its copper");
            Check(Much(io, Blocks.Sulphur) >= 3 && Much(titan, IronOre) == 0 && Much(titan, MeteoricIron) > .2 && Much(phobos, MeteoricIron) > 1 && Much(phobos, NickelOre) > 1.5 && Much(venus, MeteoricIron) == 0, $"sulphur on Io, only fallen rock and iron in Titan's ice, metal all through Phobos ({Much(phobos, MeteoricIron):0.0})");
            int n = 0, bad = 0; var has = new Dictionary<int, int>(); for (long s = 0; s < 500; s++) foreach (var p in Universe.Planets(414, s)) foreach (var b in Universe.Moons(p).Prepend(p)) { var l = OreRules.Of(b); if (b.NoGround) { if (l.Count > 0) bad++; continue; } n++; if (l.Count == 0 || l.Any(q => !(q.much > 0 && q.much <= 3)) || l.Any(q => q.id == CoalOre) != b.Life || l.Select(q => q.id).Distinct().Count() != l.Count) bad++; foreach (var q in l) has[q.id] = has.GetValueOrDefault(q.id) + 1; } Check(bad == 0, $"{n} planets and moons: every one has something to dig for, coal only where there is life ({has.GetValueOrDefault(CoalOre)} of them)");

            // ---- the ground itself: the same chunks under the land of a few worlds
            (int b, int f, int x, int z) deepAt = default; int deepY = 0; var oreIds = new HashSet<int>(Ores.ORES.SelectMany(o => new[] { o.id, o.deep }).Append(Blocks.Sulphur).Append(UraniumOre).Append(LithiumOre)); var seen = new Dictionary<int, int>(); long walls = 0;
            Dictionary<int, int> Dig(PlanetDef d, out long cells)
            {
                World.InitWorldData(d == null ? 300000 : 0, 1337, d); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; var l = new List<Chunk>(); int b0 = -1, f = 0, x0 = 0, y0 = 0, z0 = 0;
                for (int t = 0; t < 4000 && b0 < 0; t++) { double y = 1 - 2 * (t + .5) / 4000, q = Math.Sqrt(1 - y * y); V3 u = new(q * Math.Cos(2.39996 * t), y, q * Math.Sin(2.39996 * t)); if (Math.Abs(y) > .6) continue; TerrainGen.Terrain(u.X, u.Y, u.Z, 0); if (TerrainGen.gH < 6) continue; V3 g = u * (World.R + TerrainGen.gH); int b = P2b(g.X, g.Y, g.Z); if (b < 0 || PX < 200 || PZ < 200 || PX > bands[b].fc * 32 - 200 || PZ > bands[b].fc * 32 - 200 || PY < 260) continue; b0 = b; f = PF; x0 = PX >> 5; y0 = PY >> 5; z0 = PZ >> 5; } deepAt = (b0, f, x0, z0); deepY = y0;
                for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) for (int y = -5; y <= 0; y++) l.Add(new Chunk { key = ck(b0, f, x0 + x, y0 + y, z0 + z), band = b0, face = f, cx = x0 + x, cy = y0 + y, cz = z0 + z });
                Parallel.ForEach(l, c => { BlockAccess.ResetBlkCache(); ChunkGenerator.Ensure(c); }); var got = new Dictionary<int, int>(); cells = 0; foreach (var c in l) foreach (ushort v in c.d) if (v != 0) { cells++; got[v] = got.GetValueOrDefault(v) + 1; }
                // what one sees of it in caves: the faces of rock with air (or water) before them, and how many of them are ore
                seen.Clear(); walls = 0; foreach (var c in l) for (int i = 0; i < 32768; i++) { int v = c.d[i], x = i & 31, z = i >> 5 & 31, y = i >> 10; if (v == 0 || LIQ[v] || SPC[v] != 0) continue; if (!(oreIds.Contains(v) || v == Strata.Upper || v == Strata.Lower)) continue; int faces = 0; void F(bool ok, int j) { if (ok && (c.d[j] == 0 || LIQ[c.d[j]])) faces++; } F(x > 0, i - 1); F(x < 31, i + 1); F(z > 0, i - 32); F(z < 31, i + 32); F(y > 0, i - 1024); F(y < 31, i + 1024); if (faces == 0) continue; walls += faces; if (oreIds.Contains(v)) seen[v] = seen.GetValueOrDefault(v) + faces; } return got;
            }
            int Of(Dictionary<int, int> g, params int[] ids) => ids.Sum(i => g.GetValueOrDefault(i)); int[] coal = { CoalOre, DeepslateCoalOre }, iron = { IronOre, DeepslateIronOre }, copper = { CopperOre, DeepslateCopperOre };
            var e5 = Dig(null, out long ce); Check(Of(e5, coal) > 200 && Of(e5, Blocks.Sulphur) > 0, $"in {ce:N0} blocks of Earth {Of(e5, coal)} of coal ore, {Of(e5, Blocks.Sulphur)} of sulphur");
            string inCaves = string.Join(", ", seen.GroupBy(q => DEFS[q.Key].IdName.Replace("deepslate_", "")).Select(q => $"{q.Key} {q.Sum(r => r.Value)}")); double share = 100.0 * seen.Values.Sum() / Math.Max(1, walls); Check(share is > 1 and < 4, $"of {walls:N0} faces of rock in caves {share:0.00} % are ore: {inCaves}; in the rock {100.0 * oreIds.Sum(i => e5.GetValueOrDefault(i)) / ce:0.00} %");
            {   // far down, where no chunk is ever loaded, a drill finds what would be there if one were
                int ores5 = 0, other = 0, plain = 0, n5 = 0; var (db, df, dx, dz) = deepAt; for (int cy = deepY - 7; cy >= deepY - 9; cy--) { var c = new Chunk { key = ck(db, df, dx, cy, dz), band = db, face = df, cx = dx, cy = cy, cz = dz }; ChunkGenerator.Ensure(c); for (int i = 0; i < 32768; i++) { var p = new BlockPos(false, db, df, dx * 32 + (i & 31), cy * 32 + (i >> 10), dz * 32 + (i >> 5 & 31)); n5++; int id = DeepGround.IdAt(p); if (id != c.d[i]) other++; if (oreIds.Contains(id)) { ores5++; if (p.Id != id) plain++; } } }
                Check(other == 0 && ores5 > 300 && plain == ores5, $"in {n5:N0} blocks far down that are not loaded a drill finds {ores5} of ore, the same as if they were ({other} others)");
            }
            double Per(int c, long all) => c * 1e6 / Math.Max(1, all); double eIron = Per(Of(e5, iron), ce), eCop = Per(Of(e5, copper), ce);
            var m5 = Dig(mars, out long cm); var l5 = Dig(moon, out long cl); double mIron = Per(Of(m5, iron), cm), mCop = Per(Of(m5, copper), cm); Check(Of(m5, coal) == 0 && Of(m5, Bauxite, Water, Oil) == 0 && mIron > eIron * 1.15 && mCop < eCop * .7 && mCop > 0 && Of(m5, Basalt) > 10000, $"Mars, a million blocks: {mIron:0} of iron ore (Earth {eIron:0}), {mCop:0} of copper ({eCop:0}), no coal");
            Check(Of(l5, coal) + Of(l5, Bauxite, Water, Oil) == 0 && Of(l5, IlmeniteOre) > Of(e5, IlmeniteOre) * .8 && Of(l5, MeteoricIron) > 0 && Per(Of(l5, copper), cl) < eCop * .2 && Of(l5, Anorthosite) > 10000, $"the Moon: {Per(Of(l5, IlmeniteOre), cl):0} of ilmenite, {Of(l5, MeteoricIron)} blocks of meteoric iron near its surface, no water, no coal");
            var t5 = Dig(titan, out long ct); Check(Of(t5, iron) + Of(t5, copper) + Of(t5, coal) == 0 && Of(t5, CarbonStone) > 50 && Of(t5, MeteoricIron) > 0, $"Titan's ice: {Per(Of(t5, CarbonStone), ct):0} of carbon stone a million, {Of(t5, MeteoricIron)} blocks of meteoric iron, nothing else");

            // ---- a loose moon, and what its metal is good for
            var rock = SomeMoon(MoonShape.Rock); World.InitWorldData(0, 0, rock); var v = LooseMoon.Here; var inside = new Dictionary<int, int>(); long all = 0; foreach (var c in v.Chunks.Values.Where(c => c.Full).Take(200)) foreach (ushort b in c.Ids) { all++; inside[b] = inside.GetValueOrDefault(b) + 1; } Check(Of(inside, MeteoricIron) / (double)all is > .004 and < .06 && Of(inside, coal) == 0 && Of(inside, MeteoricIron) > Of(inside, iron), $"a loose moon of {DEFS[Strata.Upper].Name.ToLowerInvariant()}: {100.0 * Of(inside, MeteoricIron) / all:0.0} % of its inside is meteoric iron");
            var def = DEFS[Id("refiner")].Json.ToString(); double steel = 58 * GameAssets.ItemReg.Get(GameAssets.ItemReg.Id("nickel_steel_ingot")).Mass, block = DEFS[MeteoricIron].Mass; Check(def.Contains("\"meteoric_iron\"") && steel < block && steel > block * .85, $"a block of it ({block / 1000:0.0} t) melts in the refiner into 58 ingots of nickel steel ({steel / 1000:0.0} t), without coal");
        }
        finally { Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
