namespace CubePlanet;

public static partial class SelfTest
{
    // water tanks are rooms with a pool (FLUIDS.md step 2): forming, Boyle's law, a pump filling a sealed room, a turbine on a pressurized
    // room, the compressor, liquid poured in, venting, the liquid's weight on the walls, old saves' tanks, saving, bursting
    static void TankTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var (_, _, g) = SpotInFront(16); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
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
        void Clear() { Tanks.Reset(); for (int y = 3; y <= 24; y++) for (int z = -3; z <= 7; z++) for (int x = -3; x <= 9; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key];
        void Ticks(int n, bool water = false) { for (int i = 0; i < n; i++) { BlockActions.Tick(.1); if (water && (i & 1) == 1) WaterSim.WaterStep(); } }
        // a 3 x 3 x 3 room (x 1..3, y 9..11, z 1..3) walled with tank walls (a window on top), valves on the bottom (2,8,2) and east (4,9,2) faces
        void Shell()
        {
            for (int y = 8; y <= 12; y++) for (int z = 0; z <= 4; z++) for (int x = 0; x <= 4; x++)
                    {
                        bool inside = x >= 1 && x <= 3 && y >= 9 && y <= 11 && z >= 1 && z <= 3;
                        SetCell(bi, f, x0 + x, y0 + y, z0 + z, inside ? 0 : y == 12 ? Id("tank_window") : Id("tank_wall"));
                    }
            Put(2, 8, 2, "valve"); Put(4, 9, 2, "valve");
        }
        Clear(); Shell();
        var t = GasRooms.Form(At(2, 8, 2)); bool sealedFirst = t != null && !t.Vent; t.Vent = true; t.Breathe();
        Check(t != null && t.Free == 27 && t.LiquidRoom() == 216 && GasRooms.Of(At(4, 9, 2)) == t && sealedFirst, $"a 3x3x3 room walled with tank blocks forms behind a valve ({t?.Free} m3; vented it takes {t?.LiquidRoom()} units of liquid), both valves see it");
        // Boyle: sealed with 1 bar of air, half full -> 2 bar; the walls' rating limits how full it gets
        t.Vent = false; t.Water = 0; t.SetAir(1); t.PutLiquid(108); double pHalf = t.Bar; int roomSealed = t.LiquidRoom();
        Check(Math.Abs(pHalf - 2) < .01 && Math.Abs(roomSealed - ((27 - 27 / t.MaxBar) / .125 - 108)) < 1.01 && Math.Abs(t.SurfaceY - (y0 + 9 + 1.5)) < 1e-9,
              $"sealed half full: {pHalf:0.000} bar (Boyle: 2), surface 1.5 blocks up; room before the walls' {t.MaxBar:0.0} bar: {roomSealed} units");
        // a room with no gas in it fills to the brim
        t.Water = 0; t.Set(0, 0); int vacRoom = t.LiquidRoom();
        Check(vacRoom == 216, $"a room pumped empty of gas takes liquid to the brim ({vacRoom} units)");
        // a pump fills the sealed room through a pipe from a pool below; the pressure rises (and so does the lift); no water is created or lost
        t.Water = 0; t.Vent = false; t.SetAir(1);
        for (int z = 0; z <= 4; z++) for (int x = 0; x <= 4; x++) SetCell(bi, f, x0 + x, y0 + 4, z0 + z, Stone);
        for (int z = 1; z <= 3; z++) for (int x = 1; x <= 3; x++) SetCell(bi, f, x0 + x, y0 + 5, z0 + z, Water, 8);
        for (int z = 0; z <= 4; z++) for (int x = 0; x <= 4; x++) if (x == 0 || x == 4 || z == 0 || z == 4) SetCell(bi, f, x0 + x, y0 + 5, z0 + z, Stone);
        Put(2, 6, 2, "liquid_pump", "up"); Put(2, 7, 2, "liquid_pipe"); E(2, 6, 2).SetNum("mode", 1);
        for (int x = -2; x <= 0; x++) { Put(x, 6, 2, x == 0 ? "copper_cable" : "coal_generator", "north"); if (x < 0) E(x, 6, 2).Inv("fuel")[0] = new ItemStack(GameAssets.ItemReg.Id("coal"), 16); }
        Put(1, 6, 2, "copper_cable");
        int Pool() { int n = 0; for (int z = 1; z <= 3; z++) for (int x = 1; x <= 3; x++) n += Wl(Wcell(bi, f, x0 + x, y0 + 5, z0 + z)); return n; }
        int pool0 = Pool(); Ticks(60, true);
        Check(t.Water > 20 && t.Bar > 1.05 && Math.Abs(Pool() + t.Water - pool0) < 1e-6 && E(2, 6, 2).Num("lift") > 2,
              $"a pump fills the sealed room through a pipe and its valve: {t.Water:0} units in, {t.Bar:0.00} bar, lift {E(2, 6, 2).Num("lift"):0.0}; pool + room = {Pool() + t.Water:0} (was {pool0})");
        E(2, 6, 2).SetNum("mode", 2); double pPump = t.Bar;
        // a turbine on the east valve, outlet into the air: at 10 bar the room gives ~92 blocks of head
        t.Water = 108; t.SetAir(10); Put(5, 9, 2, "liquid_turbine", "east"); Put(5, 10, 2, "copper_cable"); Put(5, 11, 2, "battery");
        var tb = E(5, 9, 2); tb.SetNum("mode", 1); double p10 = t.Bar, w0 = t.Water; Ticks(10);
        double head = tb.Num("head"), used = w0 - t.Water, e1 = E(5, 11, 2).Num("energy");
        Check(Math.Abs(p10 - 10) < .05 && head > 80 && used > 5 && t.Bar < p10 && e1 > used * 80 * WaterMachines.K * TurbineBehavior.Efficiency * BatteryBehavior.Efficiency && e1 < (used + 1) * 95 * WaterMachines.K * TurbineBehavior.Efficiency * BatteryBehavior.Efficiency, // the head falls from ~93 as it drains
              $"a turbine on a 10 bar room: head {head:0} blocks, {used:0} units -> battery {e1:0.0} E; the pressure drops to {t.Bar:0.00} bar as the air expands");
        tb.SetNum("mode", 2);
        // compressor: an old air compressor under the bottom valve (a wall under it: it stays one) pushes air into the room's gas
        SetCell(bi, f, x0 + 2, y0 + 7, z0 + 2, 0); Put(2, 7, 2, "compressor"); var co = E(2, 7, 2);
        Put(1, 7, 2, "copper_cable"); Put(1, 6, 2, "copper_cable");
        double pA = t.Bar, va = t.Volume, pin = Atmosphere.At(At(2, 7, 2)).Bar; Ticks(100);
        double pExpect = pA + CompressorBehavior.FreeAir * pin * 10 / va; // 0.5 m3 of outside air a second for 10 s into the gas space
        Check(Math.Abs(t.Bar - pExpect) < .05 * pExpect && co.Num("power") > 1, $"a compressor raises the pressure {pA:0.00} -> {t.Bar:0.00} bar (expected {pExpect:0.00}) using ~{co.Num("power"):0.0} E/s; {DEFS[At(2, 7, 2).Id].IdName}: {(BlockStates.entities.TryGetValue(At(2, 7, 2).Key, out var coe) ? BEH[coe.BlockId].Describe(coe) : "-")}");
        // water poured into the room (a bucket, say) becomes part of its pool
        double wBefore = t.Water; SetCell(bi, f, x0 + 3, y0 + 11, z0 + 3, Water, 8); Ticks(12);
        Check(Math.Abs(t.Water - wBefore - 8) < 1e-9 && At(3, 11, 3).Id == 0, $"water poured into a room joins its pool ({wBefore:0} -> {t.Water:0} units)");
        // right click the valve: VENTED (the outside's air at its pressure), then sealed again
        bool used1 = BlockActions.Use(At(2, 8, 2)); bool vented = t.Vent && Math.Abs(t.Bar - t.Outside) < 1e-9; BlockActions.Use(At(2, 8, 2)); bool regulated = t.Regulate && !t.Vent; BlockActions.Use(At(2, 8, 2));
        Check(used1 && vented && regulated && !t.Vent && !t.Regulate && t.Filter == Gas.Hydrogen, $"right click on the valve: VENTED ({t.Outside:0.00} bar, the outside's), again: REGULATED, again: SEALED taking only {Gas.Name(t.Filter)}");
        t.SetFilter(0);
        // save / load
        co.SetNum("on", 0); var js = GasRooms.Save(); double wS = t.Water; t.SetAir(3); double bS = t.Bar; js = GasRooms.Save(); GasRooms.Load(System.Text.Json.Nodes.JsonNode.Parse(js.ToJsonString())); var t2 = GasRooms.Of(At(2, 8, 2));
        Ticks(12);
        Check(t2 != null && Math.Abs(t2.Water - wS) < 1e-9 && !t2.Vent && t2.Holds == Water && t2.CellCount == 27 && Math.Abs(t2.Bar - bS) < 1e-9, $"rooms with a pool save and load ({t2?.Water:0} units, {t2?.Bar:0.00} bar)");
        // burst: breaking a wall spills the liquid into the room, the air leaks out
        double inTank = t2.Water; SetCell(bi, f, x0 + 2, y0 + 10, z0 + 0, 0); int n = 0; while (GasRooms.All.Count > 0 && n < 100) { Ticks(1); n++; }
        int spilled = 0; for (int y = 8; y <= 12; y++) for (int z = -1; z <= 5; z++) for (int x = -1; x <= 5; x++) spilled += Wl(Wcell(bi, f, x0 + x, y0 + y, z0 + z));
        Check(GasRooms.All.Count == 0 && spilled >= (int)inTank - 8, $"breaking a wall bursts the room: {spilled} of {inTank:0} units spill out, the air leaks out in {n / 10.0:0.0} s");

        // ----- an old save's water tank (a cuboid, its water and an air cushion in bar x m^3) becomes a room with that pool and that air
        Clear(); Shell(); Tanks.Reset();
        var old = System.Text.Json.Nodes.JsonNode.Parse($"[{{\"b\":{bi},\"f\":{f},\"min\":[{x0 + 1},{y0 + 9},{z0 + 1}],\"max\":[{x0 + 3},{y0 + 11},{z0 + 3}],\"water\":100,\"air\":29,\"vent\":false,\"liquid\":\"base:water\"}}]");
        Tanks.Load(old); Ticks(25); var lt = GasRooms.Of(At(2, 8, 2));
        Check(lt != null && lt.CellCount == 27 && GasRooms.Of(At(4, 9, 2)) == lt && lt.Water == 100 && Math.Abs(lt.Bar - 29 / 14.5) < .01 && !lt.Vent && GasRooms.All.Count == 1,
              $"an old save's water tank (100 units, 29 bar m3 of air) loads as a room: {lt?.Water:0} units, {lt?.Bar:0.00} bar (expected {29 / 14.5:0.00}), {GasRooms.All.Count} room(s), {lt?.CellCount} cells");

        // ----- the liquid's weight on the walls: a 1 x 12 x 1 shaft of stone full of water to 9 blocks; its bottom wall holds 1.5 bar less rho g h
        Clear();
        for (int y = 8; y <= 21; y++) for (int z = 1; z <= 3; z++) for (int x = 1; x <= 3; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, x == 2 && z == 2 && y >= 9 && y <= 20 ? 0 : Stone);
        Put(1, 20, 2, "valve");
        var sh = GasRooms.Form(At(1, 20, 2)); sh.Vent = true; sh.Breathe(); int put9 = sh.PutLiquid(72); Ticks(11);
        double gh = sh.Rho * sh.G * 9 / 1e5;
        Check(sh != null && put9 == 72 && Math.Abs(sh.SurfaceY - (y0 + 18)) < 1e-9 && Math.Abs(sh.WeakRating - (1.5 - gh)) < 1e-6 && sh.HasWeak,
              $"9 blocks of water in a stone shaft weigh {gh:0.000} bar on its bottom walls: they hold {sh?.WeakRating:0.000} bar against the gas (1.5 empty)");
        Console.WriteLine($"TANKS half full sealed {pHalf:0.00} bar; pump filled to {pPump:0.00} bar; turbine head {head:0}; compressor -> {pExpect:0.0} bar");
        Clear(); WaterFlow.Clear();
        foreach (var c in made) FreeChunk(c);
    }
}
