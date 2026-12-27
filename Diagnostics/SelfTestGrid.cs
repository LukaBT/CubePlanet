namespace CubePlanet;

public static partial class SelfTest
{
    // the grid: a 60-block line at LV vs at MV (transformers), a machine on MV, wires between connectors, pylons
    static void Grid()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var (_, _, g) = SpotInFront(16); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = (PX & ~31) + 20, y0 = PY + 24, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 3; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null)
        {
            int id = Id(block); var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing");
            if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
            p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p);
        }
        void Clear() { Wires.Reset(); for (int y = 4; y <= 14; y++) for (int z = -2; z <= 6; z++) for (int x = -2; x <= 70; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } }
        int coal = GameAssets.ItemReg.Id("coal");
        void Source() { for (int k = 0; k < 10; k++) { int x = 3 - k % 4, y = 8 - k / 4; Put(x, y, 0, "coal_generator", "north"); BlockStates.entities[At(x, y, 0).Key].Inv("fuel")[0] = new ItemStack(coal, 8); } } // (200 E/s, 2.45 MW)
        void Sink(int bx) { for (int x = bx; x <= bx + 2; x++) Put(x, 8, 0, "battery"); }
        // delivered E/s into the three batteries from bx on (after 1 s to settle, over 5 s)
        double Delivered(int bx)
        {
            var b = Enumerable.Range(bx, 3).Select(x => BlockStates.entities[At(x, 8, 0).Key]).ToList(); foreach (var q in b) q.SetNum("energy", 0);
            for (int i = 0; i < 10; i++) BlockActions.Tick(.1);
            double e0 = b.Sum(q => q.Num("energy"));
            for (int i = 0; i < 50; i++) BlockActions.Tick(.1);
            return (b.Sum(q => q.Num("energy")) - e0) / 5 / BatteryBehavior.Efficiency;
        }
        // 200 E/s of coal over 60 blocks of copper at LV: limited to 155 E/s and losing a hundredth on the way
        Clear(); Source(); for (int x = 4; x <= 63; x++) Put(x, 8, 0, "copper_cable"); Sink(64);
        double lv = Delivered(64); string hudLv = EnergyNet.DescribeCable(At(30, 8, 0));
        // the same line at MV: transformer up (back LV to the generators, front MV to the line), transformer down at the far end
        Put(4, 8, 0, "transformer_lv_mv", "east"); Put(63, 8, 0, "transformer_lv_mv", "west");
        double mvCopper = Delivered(64); string hudCu = EnergyNet.DescribeCable(At(30, 8, 0));
        Check(mvCopper == 0 && hudCu.Contains("INSULATION FAILS"), $"copper (rated LV) on an MV line carries nothing ({hudCu})");
        for (int x = 5; x <= 62; x++) Put(x, 8, 0, "diamond_cable"); // rated up to MV
        double mv = Delivered(64); string hudMv = EnergyNet.DescribeCable(At(30, 8, 0)); var tr = BlockStates.entities[At(4, 8, 0).Key];
        Check(Math.Abs(lv / EnergyRules.Kw(1900) - .99) < .004 && Math.Abs(mv / 200 - .96) < .004 && hudLv.StartsWith("LV") && hudMv.StartsWith("MV") && tr.Num("ok") > 0 && Math.Abs(tr.Num("flow") - 200) < 1,
              $"60 blocks: copper at LV {lv:0.0} of 200 E/s arrive ({hudLv}); diamond stepped up to MV {mv:0.0} E/s ({hudMv}; transformer {tr.Num("flow"):0.0} E/s)");
        // unload the middle of the line (and a wind turbine standing there): power and rotation keep going through unloaded land
        {
            var mid = new List<Chunk>();
            // chunks holding only line cable: not the generators / first transformer (x <= 5) nor the far end (x >= 62)
            for (int cx = x0 >> 5; cx <= (x0 + 70) >> 5; cx++)
                if ((cx << 5) > x0 + 5 && (cx << 5) + 31 < x0 + 62 && chunks.TryGetValue(ck(bi, f, cx, (y0 + 8) >> 5, z0 >> 5), out var mc)) mid.Add(mc);
            if (mid.Count == 0) // no whole chunk fits between: take the chunk at x 30 if it holds neither end
                for (int cx = (x0 + 30) >> 5, ok = 1; ok == 1; ok = 0)
                    if ((cx << 5) > x0 + 5 && (cx << 5) + 31 < x0 + 62 && chunks.TryGetValue(ck(bi, f, cx, (y0 + 8) >> 5, z0 >> 5), out var mc2)) mid.Add(mc2);
            int mx = mid.Count > 0 ? Math.Clamp((mid[0].cx << 5) - x0 + 16, 8, 58) : 30;
            Kinetics.FixedSpeed = 10; Kinetics.FixedHeading = Kinetics.HeadingFrom("north");
            int yc = Math.Min(14, (((y0 + 8) >> 5) << 5) + 31 - y0 - 3); // stay inside the line's chunk
            Put(mx, yc, 3, "wind_turbine", "north"); Put(mx, yc, 4, "generator", "north");
            for (int i = 0; i < 5; i++) BlockActions.Tick(.1);
            foreach (var c in mid) FreeChunk(c);
            var wt = BlockStates.entities[At(mx, yc, 3).Key]; var gn = BlockStates.entities[At(mx, yc, 4).Key];
            double unl = Delivered(64); bool gone = mid.Count > 0 && !At(mx, 8, 0).Loaded;
            Check(gone && Math.Abs(unl - mv) < .5 && wt.Num("speed") > 0 && gn.Num("input") > 0 && GridCache.Count > 0,
                  $"with the middle of the line unloaded ({mid.Count} chunk(s), {GridCache.Count} grid blocks remembered) {unl:0.0} E/s still arrive; a wind turbine there turns ({Kinetics.Rpm(wt):0} rpm, {gn.Num("input"):0.0} E/s in)");
            var json = GridCache.Save(); GridCache.Load(System.Text.Json.Nodes.JsonNode.Parse(json.ToJsonString()));
            Check(GridCache.Count == json.Count && Math.Abs(Delivered(64) - mv) < .5, "remembered grid blocks save and load (the line still delivers)");
            foreach (var c in mid) AddChunk(c);
            BlockStates.entities.Remove(At(mx, yc, 3).Key); BlockStates.entities.Remove(At(mx, yc, 4).Key); SetCell(bi, f, x0 + mx, y0 + yc, z0 + 3, 0); SetCell(bi, f, x0 + mx, y0 + yc, z0 + 4, 0);
            Kinetics.FixedSpeed = null; Kinetics.FixedHeading = null;
        }
        // a machine on the MV line does nothing (machines run on LV)
        Put(30, 9, 0, "battery"); var wrong = BlockStates.entities[At(30, 9, 0).Key];
        for (int i = 0; i < 20; i++) BlockActions.Tick(.1);
        Check(wrong.Num("energy") == 0 && EnergyNet.WrongVoltage.TryGetValue(At(30, 9, 0).Key, out var wv) && wv == 8, "a battery on the MV line gets nothing (WRONG VOLTAGE)");
        // a transformer turned the wrong way (MV side toward the generators) fights the other one: it passes nothing
        Put(4, 8, 0, "transformer_lv_mv", "west");
        for (int i = 0; i < 5; i++) BlockActions.Tick(.1);
        Check(BlockStates.entities[At(4, 8, 0).Key].Num("ok") < 0, "a transformer with a side on the wrong voltage passes nothing");

        // superconductor: no loss, but 20 W of cooling per block while the network has a source (50 blocks: 1 kW)
        Clear(); Source(); for (int x = 4; x <= 53; x++) Put(x, 8, 0, "superconductor_cable"); Sink(54);
        double sc = Delivered(54); string hudSc = EnergyNet.DescribeCable(At(20, 8, 0));
        Check(Math.Abs(sc - (200 - EnergyRules.Kw(1))) < .02 && hudSc.Contains("COOLING"), $"50 blocks of superconductor deliver {sc:0.00} of 200 E/s ({hudSc})");
        // wires: generators -> gold cable -> connector ==40 blocks of wire== connector -> gold cable -> batteries
        Clear(); Source(); Put(4, 8, 0, "gold_cable"); Put(5, 8, 0, "wire_connector"); Put(45, 8, 0, "wire_connector"); Put(46, 8, 0, "gold_cable");
        Sink(47);
        bool linked = Wires.Connect(At(5, 8, 0), At(45, 8, 0)); var link = Wires.Links.FirstOrDefault();
        double wired = Delivered(47);
        Check(linked && link != null && Math.Abs(link.Length - 40) < .5 && wired > 190 && wired < 200 && Math.Abs(link.Flow - 200) < 1 && Wires.Describe(At(5, 8, 0)).StartsWith("1 WIRE"),
              $"a 40-block wire carries {link?.Flow:0.0} E/s between connectors, {wired:0.0} E/s arrive ({Wires.Describe(At(5, 8, 0))})");
        Put(5, 8, 60, "wire_connector");
        Check(!Wires.Connect(At(5, 8, 0), At(5, 8, 60)) && Wires.Links.Count == 1, "a wire longer than 48 blocks is refused");
        var saved = Wires.Save(); Wires.Load(System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString()));
        Check(Wires.Links.Count == 1 && Wires.Same(Wires.Links[0].A, At(5, 8, 0)) && Math.Abs(Wires.Links[0].Length - link.Length) < 1e-9, "wires save and load");
        SetCell(bi, f, x0 + 45, y0 + 8, z0, 0); BlockActions.Tick(.1);
        Check(Wires.Links.Count == 0, "breaking a connector takes its wire down");
        // an HV line: LV-MV, diamond (MV), MV-HV, connector ==40 blocks of wire at HV== connector, MV-HV and LV-MV back down
        Clear(); Source();
        Put(4, 8, 0, "transformer_lv_mv", "east"); Put(5, 8, 0, "diamond_cable"); Put(6, 8, 0, "transformer_mv_hv", "east"); Put(7, 8, 0, "wire_connector");
        Put(47, 8, 0, "wire_connector"); Put(48, 8, 0, "transformer_mv_hv", "west"); Put(49, 8, 0, "diamond_cable"); Put(50, 8, 0, "transformer_lv_mv", "west");
        Sink(51);
        Wires.Connect(At(7, 8, 0), At(47, 8, 0)); double hv = Delivered(51); var hl = Wires.Links.FirstOrDefault();
        double hvExpect = 200 * (1 - 2 * .02 - 2 * .005);
        Check(hl != null && hl.Level == 64 && Math.Abs(hv - hvExpect) < .8, $"an HV line (4 transformers: 2 x 2 % + 2 x 0.5 %) delivers {hv:0.0} of 200 E/s (expected ~{hvExpect:0.0}), wire at {Voltage.Name(hl?.Level ?? 0)}");
        Clear();
        // a pylon: 5 blocks tall, its top holds the wire
        BlockActions.Place(At(10, 6, 4), Id("pylon"), new V3(0, 0, 1), out _);
        Check(At(10, 10, 4).Id == Id("pylon") && Wires.IsAnchor(At(10, 10, 4)) && !Wires.IsAnchor(At(10, 6, 4)), "a pylon stands 5 blocks tall and holds wires at its top");
        Console.WriteLine($"GRID 200 E/s over 60 blocks: copper LV {lv:0.0} E/s arrive, diamond MV {mv:0.0} E/s; 50 superconductor {sc:0.0}; 40-block wire {wired:0.0} E/s; HV line {hv:0.0} E/s");
        Clear();
        foreach (var c in made) FreeChunk(c);
    }
}
