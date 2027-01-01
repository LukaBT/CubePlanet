namespace CubePlanet;

public static partial class SelfTest
{
    // miner, hydrogen (electrolyzer, tank, fuel cell), charger + drill + chainsaw, grow light, sprinkler, elevator, conveyor belts, status lamp
    static void Utilities()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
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
        void Clear() { for (int y = 3; y <= 16; y++) for (int z = -6; z <= 8; z++) for (int x = -6; x <= 10; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } BlockLights.Reset(); GrowLights.Lit.Clear(); WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); PipeContents.Reset(); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key];
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        void Coal(int x, int y, int z, int count = 1) { for (int k = 0; k < count; k++) { Put(x - k, y, z, "coal_generator", "north"); E(x - k, y, z).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } }
        int CountIn(ItemStack[] inv, int item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == item).Sum(s => s.Count);
        double g = WaterMachines.G(At(0, 8, 0));

        // ----- drill rig: a bit 5 m wide on a string of drill pipes, down through 6 m of dirt into the chest beside it; everything of it stands in the shaft
        void Ground() { Clear(); for (int y = 1; y <= 7; y++) for (int z = -5; z <= 5; z++) for (int x = -5; x <= 5; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, Dirt); }
        Ground(); Put(0, 8, 0, "miner"); Put(1, 8, 0, "chest", "north"); Coal(-1, 8, 0, 2); var mn = E(0, 8, 0); int dirtItem = Item("dirt"), pipeId = GameAssets.BlockReg.Id("drill_pipe"), bitId = GameAssets.BlockReg.Id("drill_bit_5"); var round = DrillRigBehavior.Layer(2);
        Ticks(20); bool noBit = mn.Num("status") == 1 && mn.Num("mined") == 0; mn.Inv("bit")[0] = new ItemStack(Item("drill_bit_5"), 1); Ticks(20); bool first = At(0, 7, 0).Id == bitId && mn.Num("deep") == 1;
        Ticks(150); bool noPipe = mn.Num("status") == 5 && mn.Num("deep") == 1 && mn.Num("mined") == round.Length; mn.Inv("pipes")[0] = new ItemStack(Item("drill_pipe"), 5); Ticks(700); // (dirt: 8 E a block, 21 blocks a metre at 20 E/s: 8.4 s)
        int cutN = 0, edge = 0; for (int y = 2; y <= 7; y++) { foreach (var (x, z) in round) if ((x, z) != (0, 0) && At(x, y, z).Id == 0) cutN++; for (int z = -5; z <= 5; z++) for (int x = -5; x <= 5; x++) if (!round.Contains((x, z)) && At(x, y, z).Id == Dirt) edge++; }
        int string0 = Enumerable.Range(3, 5).Count(y => At(0, y, 0).Id == pipeId);
        Check(noBit && first && noPipe && mn.Num("deep") == 6 && string0 == 5 && At(0, 2, 0).Id == bitId && cutN == 6 * 20 && edge == 6 * (121 - 21) && CountIn(E(1, 8, 0).Inv("slots"), dirtItem) == 6 * 21,
            $"the drill rig: without a bit it waits, without a pipe it stays at 1 m; with five it is 6 m down on {string0} pipes with the bit under them, a round shaft 5 m wide ({cutN} of 120 blocks beside the string cut, {edge} of 600 round it left), {CountIn(E(1, 8, 0).Inv("slots"), dirtItem)} dirt up in the chest");
        // a pipe taken out of the string: it stops; one put in the rig: it mends it and goes on. Then up again
        At(0, 5, 0).Set(0); mn.Inv("pipes")[0] = null; Ticks(30); bool parted = mn.Num("status") == 6 && mn.Num("gap") == 3; mn.Inv("pipes")[0] = new ItemStack(Item("drill_pipe"), 1); Ticks(20); bool mended = At(0, 5, 0).Id == pipeId && mn.Num("gap") == 0;
        BEH[mn.BlockId].UiSet(mn, "do_raise", 1); Ticks(60); int bare = Enumerable.Range(2, 6).Count(y => At(0, y, 0).Id == 0);
        Check(parted && mended && mn.Num("deep") == 0 && bare == 6 && mn.Inv("bit")[0]?.Item == Item("drill_bit_5") && CountIn(mn.Inv("pipes"), Item("drill_pipe")) == 5, $"a pipe taken out of the string stops it, a new one mends it; raised: the shaft is empty, the bit and {CountIn(mn.Inv("pipes"), Item("drill_pipe"))} pipes are back in the rig");
        // something it can't cut
        Ground(); SetCell(bi, f, x0, y0 + 6, z0, 0); Put(0, 6, 0, "chest", "north"); Put(0, 8, 0, "miner"); Put(1, 8, 0, "chest", "north"); Coal(-1, 8, 0, 2); mn = E(0, 8, 0); mn.Inv("bit")[0] = new ItemStack(Item("drill_bit_3"), 1); mn.Inv("pipes")[0] = new ItemStack(Item("drill_pipe"), 5); Ticks(100); bool stuck = mn.Num("status") == 2 && mn.Num("deep") == 1;
        Check(stuck, "a chest in the ground stops it");
        mn.SetNum("mode", 0);
        // ----- hydrogen: coal -> electrolyzer (water below it) -> tank -> fuel cell -> oxygen generator
        Clear(); SetCell(bi, f, x0, y0 + 5, z0, Stone); SetCell(bi, f, x0, y0 + 6, z0, Water, 8); for (int k = 0; k < 4; k++) { var (ax, az) = k switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) }; SetCell(bi, f, x0 + ax, y0 + 6, z0 + az, Stone); }
        Put(0, 7, 0, "liquid_pipe"); // the electrolyzer takes water only from a pipe or tank
        Put(0, 8, 0, "electrolyzer", "up"); Put(0, 9, 0, "tank"); Coal(-1, 8, 0, 5); Put(1, 9, 0, "fuel_cell"); Put(1, 10, 0, "electric_lamp");
        Put(0, 8, 1, "gas_pipe"); Put(0, 8, 2, "gas_pipe"); Put(0, 8, 3, "tank"); // hydrogen out of the front (up) into a tank, oxygen out of a side along a gas pipe
        var el = E(0, 8, 0); var ht = E(0, 9, 0); var og = E(1, 10, 0); var ot = E(0, 8, 3); og.SetNum("mode", 1); // a lamp (on) the fuel cell lights
        Ticks(100);
        double kgExpect = ElectrolyzerBehavior.Power * 10 * WaterMachines.JoulesPerE * ElectrolyzerBehavior.Efficiency / Hydrogen.Hhv;
        double o2Expect = el.Num("made_kg") / Hydrogen.MolarMass / 2; // 2 H2O -> 2 H2 + O2
        Check(Math.Abs(el.Num("made_kg") - kgExpect) < kgExpect * .05 && og.Num("on") > 0 && Wl(Wcell(bi, f, x0, y0 + 6, z0)) <= 7 && (int)ht.Num("gas") == Gas.Hydrogen
              && (int)ot.Num("gas") == Gas.Oxygen && Math.Abs(ot.Num("mol") - o2Expect) < o2Expect * .02,
              $"electrolyzer: {el.Num("made_kg") * 1000:0.0} g of hydrogen in 10 s at 100 E/s (expected {kgExpect * 1000:0.0}) into the front tank, {ot.Num("mol"):0.0} mol oxygen along a gas pipe (expected {o2Expect:0.0}), {8 - Wl(Wcell(bi, f, x0, y0 + 6, z0))} unit(s) of water taken; the fuel cell gave the oxygen generator {og.Num("energy"):0} E; tank {Hydrogen.Bar(ht):0.000} bar");
        // ----- one pipe, two gases: hydrogen (front) and oxygen (side) share a line, then split to two tanks: each tank gets one gas
        Clear(); SetCell(bi, f, x0, y0 + 5, z0, Stone); SetCell(bi, f, x0, y0 + 6, z0, Water, 8); for (int k = 0; k < 4; k++) { var (ax, az) = k switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) }; SetCell(bi, f, x0 + ax, y0 + 6, z0 + az, Stone); }
        Put(0, 7, 0, "liquid_pipe"); Put(0, 8, 0, "electrolyzer", "up"); Coal(-1, 8, 0, 5);
        Put(0, 9, 0, "gas_pipe"); Put(0, 9, 1, "gas_pipe"); Put(0, 8, 1, "gas_pipe"); Put(0, 9, 2, "gas_pipe");
        Put(0, 9, 3, "gas_pipe"); Put(0, 9, 4, "tank"); Put(1, 9, 2, "gas_pipe"); Put(2, 9, 2, "tank");
        Ticks(60); var ta = E(0, 9, 4); var tb2 = E(2, 9, 2); var el2 = E(0, 8, 0);
        bool split = ta.Num("mol") > 0 && tb2.Num("mol") > 0 && (int)ta.Num("gas") != (int)tb2.Num("gas") && el2.Num("o2_vent") == 0;
        bool singleOne = PipeContents.CanCarry(At(0, 9, 1), 10000 + Gas.Hydrogen) && PipeContents.CanCarry(At(0, 9, 1), 10000 + Gas.Oxygen) && !PipeContents.CanCarry(At(0, 9, 1), 10000 + Gas.Nitrogen);
        Check(split && singleOne, $"a pipe carries hydrogen and oxygen side by side: tank A {Gas.Name((int)ta.Num("gas"))} {ta.Num("mol"):0.0} mol, tank B {Gas.Name((int)tb2.Num("gas"))} {tb2.Num("mol"):0.0} mol; and no third gas");
        // ----- pipe contents: two liquids side by side, not three
        Clear(); Put(2, 8, 0, "liquid_pipe"); int oil = Id("oil"); PipeContents.Claim(At(2, 8, 0), Water); bool d1 = PipeContents.CanCarry(At(2, 8, 0), oil);
        PipeContents.Claim(At(2, 8, 0), oil); bool d2 = !PipeContents.CanCarry(At(2, 8, 0), Lava) && PipeContents.CanCarry(At(2, 8, 0), Water) && PipeContents.CanCarry(At(2, 8, 0), oil);
        Check(d1 && d2, "a liquid pipe carries water and oil side by side, not a third liquid");
        // ----- charger + drill + chainsaw
        Clear(); Coal(-1, 8, 0, 2); Put(0, 8, 0, "charger"); var drill = new ItemStack(Item("electric_drill"), 1); E(0, 8, 0).Inv("slot")[0] = drill;
        Ticks(50); int charged = Tools.Charge(drill);
        Check(charged > 150 && charged < 200, $"the charger put {charged} E into the drill in 5 s (40 E/s x 95 %)");
        for (int z = 2; z <= 4; z++) for (int y = 9; y <= 11; y++) SetCell(bi, f, x0 + 5, y0 + y, z0 + z, Stone);
        bool falls = Entities.DropsOn; Entities.DropsOn = true; int Lying(int item) { int n = Entities.All.Where(e => !e.Removed && e.Item?.Item == item).Sum(e => e.Item.Count); Entities.All.RemoveAll(e => e.Item != null); return n; } Lying(0); var (ax2, _, _) = At(5, 10, 3).Axes(); int dug = Tools.Drill(drill, At(5, 10, 3), ax2); int left2 = 0;
        for (int z = 2; z <= 4; z++) for (int y = 9; y <= 11; y++) if (At(5, y, z).Id != 0) left2++;
        int stones = Lying(Item("stone")); Check(dug == 9 && left2 == 0 && stones == 9 && Math.Abs(charged - Tools.Charge(drill) - 9 * DrillRigBehavior.Cost(Stone)) < 9.5, $"the drill digs 3x3 ({dug} blocks, {stones} on the ground) for {charged - Tools.Charge(drill)} E");
        int log = BEH.Length > 0 ? Enumerable.Range(1, DEFS.Length - 1).First(i => LOGID[i]) : 0, leaf = Enumerable.Range(1, DEFS.Length - 1).First(i => LEAFS[i]);
        for (int y = 8; y <= 11; y++) SetCell(bi, f, x0 + 7, y0 + y, z0, log); for (int z = -1; z <= 1; z++) for (int x = 6; x <= 8; x++) SetCell(bi, f, x0 + x, y0 + 12, z0 + z, leaf);
        var saw = new ItemStack(Item("chainsaw"), 1); Tools.SetCharge(saw, 1000); int cut = Tools.Chainsaw(saw, At(7, 8, 0)); int treeLeft = 0;
        for (int y = 8; y <= 12; y++) for (int z = -1; z <= 1; z++) for (int x = 6; x <= 8; x++) if (At(x, y, z).Id != 0) treeLeft++;
        int logs = Lying(GameAssets.ItemReg.ItemForBlock(log)); Entities.DropsOn = falls; Check(cut == 13 && treeLeft == 0 && logs == 4 && Tools.Charge(saw) == 1000 - 26, $"the chainsaw fells a whole tree ({cut} blocks, {logs} logs on the ground, {1000 - Tools.Charge(saw)} E)");
        // ----- grow light: lit and powered, crops within 4 blocks grow twice as fast
        Clear(); Coal(-1, 8, 0); Put(0, 8, 0, "grow_light"); E(0, 8, 0).SetNum("mode", 1); Ticks(5);
        Check(GrowLights.Boost(At(3, 8, 2)) == 2 && GrowLights.Boost(At(6, 8, 0)) == 1, "a lit grow light makes crops within 4 blocks grow twice as fast");
        // ----- sprinkler: only from a pipe, with pressure; sprays only when farmland within 4 needs water
        void Basin(int x, int y, int z) { SetCell(bi, f, x0 + x, y0 + y, z0 + z, Water, 8); foreach (var (ax, az) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (At(x + ax, y, z + az).Id == 0) SetCell(bi, f, x0 + x + ax, y0 + y, z0 + z + az, Stone); }
        void Farm() { for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) { if (x == 0 && z == 0) continue; SetCell(bi, f, x0 + x, y0 + 7, z0 + z, Dirt); Farming.Till(At(x, 7, z)); } }
        int Moist() { int n = 0; for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) if (!(x == 0 && z == 0)) n += Farming.MoistureAt(At(x, 7, z)); return n; }
        // a water cell right behind it (no pipe): no water
        Clear(); Farm(); SetCell(bi, f, x0, y0 + 6, z0, Stone); SetCell(bi, f, x0, y0 + 7, z0, Water, 8); Put(0, 8, 0, "sprinkler", "up"); Coal(-1, 8, 0); Ticks(50);
        Check(E(0, 8, 0).Num("watered") == 0 && E(0, 8, 0).Num("status") == 1, $"a sprinkler takes no water straight from a water cell, only from a pipe (status {E(0, 8, 0).Num("status")})");
        // a pipe to a basin lower than the nozzle: no pressure
        Clear(); Farm(); Put(0, 7, 0, "liquid_pipe"); Put(0, 6, 0, "liquid_pipe"); Put(1, 6, 0, "liquid_pipe"); Basin(2, 6, 0); SetCell(bi, f, x0 + 2, y0 + 5, z0, Stone);
        Put(0, 8, 0, "sprinkler", "up"); Coal(-1, 8, 0); Ticks(50);
        Check(E(0, 8, 0).Num("watered") == 0 && E(0, 8, 0).Num("status") == 3, $"a sprinkler fed from a basin below its nozzle has no pressure (status {E(0, 8, 0).Num("status")})");
        // a pipe up to a raised basin (3 cells deep): wet soil -> no spray; dry soil -> spray, water used = moisture added
        Clear(); Farm(); Put(0, 7, 0, "liquid_pipe"); Put(0, 6, 0, "liquid_pipe"); for (int x = 1; x <= 3; x++) Put(x, 6, 0, "liquid_pipe"); for (int y = 7; y <= 9; y++) Put(3, y, 0, "liquid_pipe");
        for (int y = 10; y <= 12; y++) Basin(3, y, 0);
        Put(0, 8, 0, "sprinkler", "up"); Coal(-1, 8, 0);
        int Basins() { int n = 0; for (int y = 10; y <= 12; y++) n += Wl(Wcell(bi, f, x0 + 3, y0 + y, z0)); return n; }
        for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) if (!(x == 0 && z == 0)) Farming.SetMoisture(At(x, 7, z), 7);
        int wa = Basins(); Ticks(50); int wb = Basins(), ma = Moist();
        Farming.SetMoisture(At(1, 7, 1), 2); int m0 = Moist(); Ticks(50); int w1 = Basins(), m1 = Moist();
        Check(wa == wb && ma == 56 && m1 - m0 == wb - w1 && m1 == 64 && E(0, 8, 0).Num("status") == 0,
              $"a pipe-fed sprinkler waits while the soil is wet ({wa - wb} used) and sprays when farmland dries ({m1 - m0} moisture from {wb - w1} units of water)");
        // ----- elevator: 10 guide rails under a motor, a 3x3 car hung on their east side, a stop -> floors 0, 5, 8 (from the bottom);
        // the car carries the player; energy 70 kg x g x h / 80 %
        Clear(); Elevator.Cars.Clear(); for (int y = 4; y <= 13; y++) Put(0, y, 0, "guide_rail"); Put(0, 14, 0, "elevator"); var motor = E(0, 14, 0); motor.SetNum("energy", 50);
        bool noRails = !BEH[Id("elevator_car_3x3")].CanPlaceAt(At(6, 6, 6), Id("elevator_car_3x3"), out _);
        Put(1, 6, 0, "elevator_car_3x3"); Put(0, 10, -1, "elevator_stop"); SetCell(bi, f, x0 + 4, y0 + 10, z0, Stone); Put(4, 11, 0, "elevator_stop");
        var floors = Elevator.Floors(motor).Select(f => f - Elevator.Bottom(motor)).ToList(); bool gone = At(1, 6, 0).Id == 0;
        V3 FootAt(int x, int y, int z) { var c = At(x, y, z).Center; return c - M.Nrm(c) * .5; } // the bottom centre of a cell
        double ge = WaterMachines.G(At(0, 14, 0)), cost = Elevator.Cost(3, ge), back = Elevator.Cost(-3, ge);
        V3 inFloor = FootAt(3, 6, 1) - M.Nrm(FootAt(3, 6, 1)) * .05, overFloor = FootAt(3, 6, 1) + M.Nrm(FootAt(3, 6, 1)) * .05;
        bool solid = Collision.SolidAt(inFloor.X, inFloor.Y, inFloor.Z) && !Collision.SolidAt(overFloor.X, overFloor.Y, overFloor.Z);
        var P = PlayerPhysics.P; var keepP = P.p; bool keepOn = P.on, keepFly = P.fly, keepCore = P.core;
        P.p = FootAt(2, 6, 0) + M.Nrm(FootAt(2, 6, 0)) * .001; P.on = true; P.fly = false; P.core = false;
        Elevator.Update(.05, false, false); bool ate = Elevator.Update(.05, true, false) != 0;
        for (int i = 0; i < 400 && Math.Abs(motor.Num("fy") - motor.Num("target")) > 1e-9; i++) Elevator.Update(.05, false, false);
        double upDist = (P.p - FootAt(2, 9, 0)).Len, used = 50 - motor.Num("energy"), friction = Elevator.FrictionPerBlock * 9 * 3;
        Elevator.Update(.05, false, true); for (int i = 0; i < 400 && Math.Abs(motor.Num("fy") - motor.Num("target")) > 1e-9; i++) Elevator.Update(.05, false, false);
        double downDist = (P.p - FootAt(2, 4, 0)).Len;
        P.on = false; BEH[Id("elevator_stop")].OnUse(At(0, 10, -1), Id("elevator_stop"), 0); for (int i = 0; i < 400 && Math.Abs(motor.Num("fy") - motor.Num("target")) > 1e-9; i++) Elevator.Update(.05, false, false);
        double called = motor.Num("fy") - Elevator.Bottom(motor);
        P.p = keepP; P.on = keepOn; P.fly = keepFly; P.core = keepCore; Elevator.Update(.05, false, false);
        bool carBack = BEH[Id("elevator")].Harvest(At(0, 14, 0), Id("elevator"), 0).Any(s => s.Def?.IdName == "elevator_car_3x3");
        Check(noRails && gone && string.Join(",", floors) == "0,5,7,8" && solid && ate && upDist < .02 && Math.Abs(used - cost - friction) < 1e-6 && downDist < .02 && called == 5 && carBack && back < 0,
              $"elevator: rails + motor + 3x3 car, floors {string.Join(",", floors)}, the car floor is solid, carries the player 3 up for {used:0.00} E ({Elevator.Load:0} kg x {ge:0.00} x 3 / 0.8 + {friction:0.00} friction; off by {upDist:0.000}), back down (off by {downDist:0.000}), a stop calls it ({called}), breaking the motor gives the car back");
        Elevator.Cars.Clear();
        // ----- elevator end to end, as in the game: blocks placed by BlockActions.Place, power from a coal generator through a cable, the player
        // standing in the car with real physics pressing jump / sneak, a stop clicked through BlockActions.Use
        {
            Clear(); Elevator.Cars.Clear(); for (int z = -3; z <= 4; z++) for (int x = -3; x <= 5; x++) SetCell(bi, f, x0 + x, y0 + 3, z0 + z, Stone);
            V3 look = At(0, 4, 0).Axes().z;
            for (int y = 4; y <= 13; y++) BlockActions.Place(At(0, y, 0), Id("guide_rail"), look, out _);
            BlockActions.Place(At(0, 14, 0), Id("elevator"), look, out _); BlockActions.Place(At(-1, 14, 0), Id("copper_cable"), look, out _);
            for (int y = 4; y <= 13; y++) BlockActions.Place(At(-1, y, 0), Id("copper_cable"), look, out _);
            Coal(-2, 4, 0); BlockActions.Place(At(0, 10, -1), Id("elevator_stop"), look, out _);
            bool placed = BlockActions.Place(At(1, 4, 0), Id("elevator_car_3x3"), look, out string why);
            var m2 = BlockStates.entities.TryGetValue(At(0, 14, 0).Key, out var mm) ? mm : null;
            Ticks(100); double charged2 = m2?.Num("energy") ?? -1;
            V3 FootAt2(int x, int y, int z) { var c = At(x, y, z).Center; return c - M.Nrm(c) * .5; }
            var P2 = PlayerPhysics.P; var kP = P2.p; bool kOn = P2.on, kFly = P2.fly, kCore = P2.core;
            P2.p = FootAt2(2, 4, 0) + M.Nrm(FootAt2(2, 4, 0)) * .3; P2.on = true; P2.fly = false; P2.core = false; P2.vu = 0; P2.vh = new V3();
            for (int i = 0; i < 20; i++) { PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); }
            double startFy = m2?.Num("fy") ?? 0;
            PlayerPhysics.PlayerUpdate(.05, 0, 0, true, false, false);
            for (int i = 0; i < 120; i++) { PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); if (i % 2 == 0) Ticks(1); }
            double upFy = m2?.Num("fy") ?? 0; double feetUp = M.Dot(P2.p - FootAt2(2, 4, 0), M.Nrm(FootAt2(2, 4, 0)));
            PlayerPhysics.PlayerUpdate(.05, 0, 0, false, true, false); PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false);
            for (int i = 0; i < 120; i++) { PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); if (i % 2 == 0) Ticks(1); }
            double downFy = m2?.Num("fy") ?? 0;
            P2.p = FootAt2(-2, 10, 2) + M.Nrm(FootAt2(-2, 10, 2)) * .3;
            BlockActions.Use(At(0, 10, -1)); for (int i = 0; i < 120; i++) { PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); if (i % 2 == 0) Ticks(1); }
            double calledFy = m2?.Num("fy") ?? 0;
            // flying in the car: jump still rides (to the top, 2 under the motor) and the player is carried
            P2.p = FootAt2(2, 9, 0) + M.Nrm(FootAt2(2, 9, 0)) * .4; P2.fly = true; P2.vu = 0;
            PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); PlayerPhysics.PlayerUpdate(.05, 0, 0, true, false, false);
            for (int i = 0; i < 120; i++) { PlayerPhysics.PlayerUpdate(.05, 0, 0, false, false, false); if (i % 2 == 0) Ticks(1); }
            double flyFy = m2?.Num("fy") ?? 0, flyFeet = M.Dot(P2.p - FootAt2(2, 12, 0), M.Nrm(FootAt2(2, 12, 0)));
            P2.p = kP; P2.on = kOn; P2.fly = kFly; P2.core = kCore;
            Check(placed && m2 != null && charged2 > 1 && upFy > startFy + 4.5 && feetUp > 4.9 && Math.Abs(downFy - startFy) < 1e-6 && calledFy > startFy + 4.5 && flyFy == -2 && flyFeet > -.1 && flyFeet < .7,
                  $"elevator in play: placed {placed} ({why}), motor charged {charged2:0.0} E, floor {startFy} -> jump {upFy} (feet {feetUp:0.00} up) -> sneak {downFy} -> stop called {calledFy} -> flying jump {flyFy} (feet {flyFeet:0.00} over the top floor); {(m2 == null ? "" : BEH[m2.BlockId].Describe(m2))}");
            Elevator.Cars.Clear();
        }
        // ----- conveyor: chest A (10 iron ore) -> extractor -> belts east, a turn south, a slope up, a flat run, a slope down -> chest B
        Clear(); Put(0, 8, 0, "chest", "north"); E(0, 8, 0).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 10); Put(1, 8, 0, "extractor", "east"); Coal(1, 9, 0);
        Put(2, 8, 0, "conveyor_belt", "east"); Put(3, 8, 0, "conveyor_belt", "east"); Put(4, 8, 0, "conveyor_belt", "south"); Put(4, 8, 1, "conveyor_belt", "south");
        Put(4, 8, 2, "conveyor_belt", "south"); Put(4, 9, 3, "conveyor_belt", "south"); Put(4, 9, 4, "conveyor_belt", "south"); Put(4, 8, 5, "conveyor_belt", "south");
        Put(4, 8, 6, "conveyor_belt", "south"); Put(4, 8, 7, "chest", "north");
        string turn = Conveyor.Shape(At(4, 8, 0)), up = Conveyor.Shape(At(4, 8, 2)), down = Conveyor.Shape(At(4, 8, 5)), flat = Conveyor.Shape(At(4, 9, 4));
        Ticks(20); int riding = 0; for (int x = 2; x <= 4; x++) for (int y = 8; y <= 9; y++) for (int z = 0; z <= 6; z++) if (BlockStates.entities.TryGetValue(At(x, y, z).Key, out var be) && Conveyor.IsBelt(be.BlockId)) riding += be.Inv("belt").Count(s => s != null && !s.IsEmpty);
        Ticks(160);
        int arrived = CountIn(E(4, 8, 7).Inv("slots"), Item("iron_ore"));
        Check(turn == "right" && up == "slope up" && down == "slope down" && flat == "straight" && riding > 0 && arrived == 10 && CountIn(E(0, 8, 0).Inv("slots"), Item("iron_ore")) == 0,
              $"conveyor: shapes {turn} / {up} / {flat} / {down}; {riding} items riding after 2 s; {arrived} of 10 iron ore arrived over a turn, up and down");
        // ----- extractor set to leave 8 in its source: chest A (20 iron ore) -> chest B gets the 12 over 8; an extractor stocks a jaw crusher
        // with only a few batches (4 ore), not a whole stack
        Clear(); Put(0, 8, 0, "chest", "north"); E(0, 8, 0).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 20); Put(1, 8, 0, "extractor", "east"); Coal(1, 9, 0);
        E(1, 8, 0).SetNum("keep", 8); Put(2, 8, 0, "chest", "north");
        Put(0, 8, 3, "chest", "north"); E(0, 8, 3).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 20); Put(0, 8, 4, "extractor", "south"); Coal(-1, 8, 4); Put(0, 8, 5, "jaw_crusher", "north");
        Ticks(60);
        int keptA = CountIn(E(0, 8, 0).Inv("slots"), Item("iron_ore")), gotB = CountIn(E(2, 8, 0).Inv("slots"), Item("iron_ore")), stocked = CountIn(E(0, 8, 5).Inv("input"), Item("iron_ore"));
        Check(keptA == 8 && gotB == 12 && stocked == ItemsUtil.FeedLimit(Id("jaw_crusher"), Item("iron_ore")) && stocked == 4 && CountIn(E(0, 8, 3).Inv("slots"), Item("iron_ore")) == 16,
              $"extractor leaving 8 in its source: {keptA} left, {gotB} moved; a crusher is stocked with {stocked} ore (a few batches), not a stack");
        // ----- extractor set to fill its destination up to 8: chest A (20 iron ore) -> chest B gets 8 and it stops; through a belt it counts
        // the chest at the belt's end
        Clear(); Put(0, 8, 0, "chest", "north"); E(0, 8, 0).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 20); Put(1, 8, 0, "extractor", "east"); Coal(1, 9, 0);
        E(1, 8, 0).SetNum("limit", 8); Put(2, 8, 0, "chest", "north");
        Put(0, 8, 3, "chest", "north"); E(0, 8, 3).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 20); Put(1, 8, 3, "extractor", "east"); Coal(1, 9, 3); E(1, 8, 3).SetNum("limit", 5);
        Put(2, 8, 3, "conveyor_belt", "east"); Put(3, 8, 3, "conveyor_belt", "east"); Put(4, 8, 3, "chest", "north");
        Ticks(80);
        int filled = CountIn(E(2, 8, 0).Inv("slots"), Item("iron_ore")), viaBelt = CountIn(E(4, 8, 3).Inv("slots"), Item("iron_ore"));
        Check(filled == 8 && CountIn(E(0, 8, 0).Inv("slots"), Item("iron_ore")) == 12 && viaBelt >= 5 && viaBelt <= 9,
              $"extractor filling its destination up to 8: the chest got {filled}; through a belt (up to 5 at its end): {viaBelt} (what rides on the belt still arrives)");
        // ----- a row of chests that sorts: 20 iron ore and 20 copper ore pass a chest with an extractor set to iron ore, over a belt (often full) to its chest: all the iron is there, all the copper at the row's end; with room for
        // only some of the iron the rest goes on
        foreach (int room in new[] { 0, 8 })
        {
            Clear(); Put(0, 8, 0, "chest", "north"); E(0, 8, 0).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 20); E(0, 8, 0).Inv("slots")[1] = new ItemStack(Item("copper_ore"), 20); Put(1, 8, 0, "extractor", "east"); Put(2, 8, 0, "chest", "north"); Put(3, 8, 0, "extractor", "east"); Put(4, 8, 0, "chest", "north");
            Coal(1, 9, 0); Coal(3, 9, 0); Put(2, 8, 1, "extractor", "south"); Coal(1, 8, 1); E(2, 8, 1).SetNum("filter", Item("iron_ore")); if (room > 0) E(2, 8, 1).SetNum("limit", room); Put(2, 8, 2, "conveyor_belt", "south"); Put(2, 8, 3, "chest", "north"); Ticks(250);
            int iron = CountIn(E(2, 8, 3).Inv("slots"), Item("iron_ore")), past = CountIn(E(4, 8, 0).Inv("slots"), Item("iron_ore")), copper = CountIn(E(4, 8, 0).Inv("slots"), Item("copper_ore"));
            Check(copper == 20 && iron + past == 20 && (room == 0 ? past == 0 : iron >= room && iron <= room + 4), $"a sorting row ({(room == 0 ? "any amount" : $"up to {room}")}): of 20 iron ore {iron} at its own chest, {past} gone on; {copper} of 20 copper ore at the row's end");
        }
        // ----- status lamp: a battery at 80 % on its grid -> green
        Clear(); Put(0, 8, 0, "battery"); E(0, 8, 0).SetNum("energy", BatteryBehavior.Capacity * .8); Put(1, 8, 0, "status_lamp"); Ticks(5);
        Check(E(1, 8, 0).Num("level") == 2 && DEFS[Id("status_lamp")].State.Find("level").Value((uint)At(1, 8, 0).State) == 2, "the grid status lamp turns green at 80 % storage");
        Console.WriteLine($"UTILITIES miner {mn.Num("mined"):0} blocks; hydrogen {el.Num("made_kg") * 1000:0.0} g; drill {dug}; chainsaw {cut}; elevator 3 blocks {cost:0.00} E");
        Clear();
        foreach (var c in made) FreeChunk(c);
    }
}
