namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>
    /// --benchgas [N]: headless, N gas compressors (default 40) side by side taking in the open air and pushing into one manifold pipe that
    /// leads to a 10 x 10 x 10 big gas tank (they keep running: the tank takes 900,000 mol); coal generators under them. Prints the machine
    /// tick and the compressors' share.
    /// </summary>
    public static void BenchGas(int n)
    {
        World.InitWorldData(1200, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        int x0b = -n / 2 - 4, x1b = n / 2 + 16;
        if (!FindBigSite(x0b, x1b, 8, 34)) { Console.WriteLine("BENCHGAS no site"); return; }
        int stone = Id("stone_bricks"), wall = Id("tank_wall"); int It(string s) => GameAssets.ItemReg.Id(s);
        for (int y = -2; y <= 14; y++) for (int z = 8; z <= 34; z++) for (int x = x0b; x <= x1b; x++) Cell(x, y, z, y <= -1 ? stone : 0);
        // the tank: inside x 1..10, y 1..10, z 21..30; the valve in its north face
        for (int y = 0; y <= 11; y++) for (int z = 20; z <= 31; z++) for (int x = 0; x <= 11; x++)
                    Cell(x, y, z, x == 0 || x == 11 || y == 0 || y == 11 || z == 20 || z == 31 ? wall : 0);
        Put(5, 1, 20, "valve"); var room = GasRooms.Form(At(5, 1, 20));
        Put(5, 1, 19, "gas_pipe"); Put(5, 1, 18, "gas_pipe");
        int xa = 5 - n / 2;
        for (int x = Math.Min(xa, 5); x <= Math.Max(xa + n - 1, 5); x++) Put(x, 1, 17, "gas_pipe");
        for (int i = 0; i < n; i++)
        {
            int x = xa + i; Put(x, 1, 16, "gas_compressor", "south"); var c = E(x, 1, 16); c.SetNum("target", 20); c.SetNum("on", 1);
            for (int z = 12; z <= 16; z++) { Put(x, 0, z, "coal_generator", "north"); E(x, 0, z).Inv("fuel")[0] = new ItemStack(It("coal"), 64); }
        }
        Console.WriteLine($"BENCHGAS {n} gas compressors on one manifold into a {room?.Free:0} m3 tank");
        { // the worst flood fill: from a valve standing in the open (it stops at GasRoom.MaxCells)
            GasRooms.Flood(At(5, 3, 10)); // warm up (JIT)
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var fl = GasRooms.Flood(At(5, 3, 10)); double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var fr = GasRooms.Flood(At(5, 5, 25)); double msr = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            // the same a piece at a time, the way a valve standing in the open looks for its room: the worst step
            Put(5, 3, 10, "valve"); GasRooms.Request(At(5, 3, 10)); double worst = 0; int steps = 0; var stepMs = new List<double>();
            while (GasRooms.Jobs > 0 && steps < 1000) { t0 = System.Diagnostics.Stopwatch.GetTimestamp(); GasRooms.Tick(.1); double sm = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; stepMs.Add(sm); worst = Math.Max(worst, sm); steps++; }
            Cell(5, 3, 10, 0);
            Console.WriteLine($"BENCHGAS flood fill in the open: {fl.List.Count} cells, state {fl.State}, {ms:0.0} ms at once; a piece a step: {steps} steps, worst {worst:0.00} ms ({string.Join(" ", stepMs.Select(x => x.ToString("0.0")))}); the {fr.List.Count} m3 tank: {msr:0.00} ms");
        }
        for (int i = 0; i < 30; i++) BlockActions.Tick(.1);
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0; var times = new List<double>(); var searches = new List<int>(); var gcs = new List<string>();
        EnergyNet.TypeProf = new();
        for (int i = 0; i < 400; i++) { long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var tp0 = new Dictionary<string, long>(EnergyNet.TypeProf); int ev0 = BlockAccess.EditVer, pv0 = PipeContents.Ver, rv0 = GasRooms.Ver; long[] pr0 = (long[])BlockActions.Prof.Clone(); long[] pp0 = (long[])EnergyNet.PP.Clone(); int s0 = GasNet.Searches, g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2); BlockActions.Tick(.1); times.Add((System.Diagnostics.Stopwatch.GetTimestamp() - t0) / F); searches.Add(GasNet.Searches - s0); gcs.Add($"gc {GC.CollectionCount(0) - g0}/{GC.CollectionCount(1) - g1}/{GC.CollectionCount(2) - g2}, tanks {(BlockActions.Prof[0] - pr0[0]) / F:0.0} energy {(BlockActions.Prof[2] - pr0[2]) / F:0.0} (plan {(EnergyNet.PP[0] - pp0[0]) / F:0.0} solve {(EnergyNet.PP[1] - pp0[1]) / F:0.0} settle {(EnergyNet.PP[3] - pp0[3]) / F:0.0}) ticks {(BlockActions.Prof[3] - pr0[3]) / F:0.0}; edits +{BlockAccess.EditVer - ev0} pipes +{PipeContents.Ver - pv0} rooms +{GasRooms.Ver - rv0}; top {EnergyNet.TypeProf.Select(kv => (kv.Key, d: kv.Value - tp0.GetValueOrDefault(kv.Key))).OrderByDescending(x => x.d).Select(x => $"{x.Key} {x.d / F:0.0}").First()}"); }
        long comp = EnergyNet.TypeProf.Where(kv => kv.Key.EndsWith("gas_compressor")).Sum(kv => kv.Value);
        var c0 = E(xa, 1, 16);
        Console.WriteLine($"BENCHGAS tick avg {times.Average():0.00} ms, worst {times.Max():0.00} ms; compressors {comp / F / times.Count:0.00} ms a tick ({comp / F / times.Count / n * 1000:0} us each); " +
                          $"tank {room?.Bar:0.000} bar; first: {BEH[c0.BlockId].Describe(c0)}");
        Console.WriteLine("BENCHGAS slowest ticks: " + string.Join(", ", times.Select((v, i) => (v, i)).OrderByDescending(p => p.v).Take(6).Select(p => $"#{p.i} {p.v:0.0} ms ({searches[p.i]} searches, {gcs[p.i]})")) + $"; {searches.Average():0} searches a tick on average" + $"; gen0 GCs {GC.CollectionCount(0)}, gen2 {GC.CollectionCount(2)}");
        EnergyNet.TypeProf = null;
    }
}
