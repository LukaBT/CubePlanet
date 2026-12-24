namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 25: machines aboard. Every block that couldn't be on a vessel can be placed on one; in a ring's sealed hall with air
    // they work as on the planet: coal generators drive a motor, a shaft and a gearbox into a millstone and a sawmill; a coal furnace smelts;
    // a jaw crusher crushes; an extractor feeds a belt line into a chest; a drain fills the vessel's water store and a spring empties it; a
    // miner aboard digs the planet's ground under a landed vessel, never the vessel. The player walks up a slab and a stair aboard a 1 g ring.
    static void MachinesAboardTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, flyWas = P.fly, coreWas = P.core; V3 pWas = P.p; double cx0 = C.x, cy0 = C.y, cz0 = C.z; V3 cf0 = C.f, cu0 = C.u;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            const int T = 14, Wd = 9; var rb = new RingBand(60, T, Wd); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Works Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall");
            for (int i = 0; i < N; i++) for (int k = 0; k < Wd; k++) for (int y = 0; y <= 9; y++) if (y == 0 || y == 9 || k == 0 || k == Wd - 1) v.Set(RX + i, y, k, wall);
            int valve = Id("valve"); v.Set(RX + 300, 9, 4, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            var room = GasRooms.Form(v.At(RX + 300, 9, 4)); room?.SetAir(1.013);
            if (room == null || room.Leaking) { Check(false, "the works ring's hall is a sealed room"); return; }
            void Put(int i, int y, int k, string block, string facing = null)
            {
                int id = Id(block); uint w = 0; var ff = DEFS[id]?.State.Find("facing");
                if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
                v.Set(RX + i, y, k, id, (int)w, DEFS[id].State.Entity.Count > 0 && DEFS[id].Parts.Length == 0 ? new BlockEntity(default, id, DEFS[id].State) : null);
                BEH[id]?.OnPlace(v.At(RX + i, y, k), id); BlockActions.NotifyNeighbors(v.At(RX + i, y, k));
            }
            BlockEntity E(int i, int y, int k) => BlockStates.entities.TryGetValue(v.At(RX + i, y, k).Key, out var e) ? e : null;
            void Ticks(int n) { for (int q = 0; q < n; q++) BlockActions.Tick(.1); }
            void Coal(int i, int y, int k) { Put(i, y, k, "coal_generator", "north"); E(i, y, k).Inv("fuel")[0] = new ItemStack(Item("coal"), 16); }
            int Count(ItemStack[] inv, string item) => inv == null ? 0 : inv.Where(s => s != null && !s.IsEmpty && s.Item == Item(item)).Sum(s => s.Count);

            // ---- every kind refused before can be placed (as the player does: VesselEditing.Place), each on the floor in its own spot
            string[] kinds = { "shaft", "gearbox", "electric_motor", "generator", "spring", "millstone", "sawmill", "mechanical_pump", "wind_turbine", "coal_generator",
                               "furnace", "jaw_crusher", "ore_concentrator", "smelter", "refiner", "plate_mill", "rod_mill", "electrolysis_cell", "assembler",
                               "transformer_lv_mv", "transformer_mv_hv", "conveyor_belt", "extractor", "miner", "drain", "liquid_turbine" };
            var refused = new List<string>(); int slot = 0; // (in cells 180..355: the ring is 377 cells round)
            foreach (var kname in kinds)
            {
                int id = Id(kname); if (id <= 0) { refused.Add(kname + " (no such block)"); continue; }
                int x = RX + 180 + 7 * slot++; V3 look = v.DirToWorld(v.CellDir(x, 1, 4, new V3(0, -.3, -1)));
                if (!VesselEditing.Place(v, x, 1, 4, id, look, out string why)) refused.Add($"{kname}: {why}");
            }
            Check(refused.Count == 0, $"every machine refused before can be placed aboard: {kinds.Length - refused.Count} of {kinds.Length}{(refused.Count > 0 ? " (refused: " + string.Join("; ", refused) + ")" : "")}");

            // ---- coal generators -> cable -> motor -> shaft -> gearbox -> millstone and sawmill (the planet's Mechanical test, aboard)
            int I0 = 20, K0 = 4; // (planet x -> i, z -> k)
            Coal(I0, 1, K0 - 2); Coal(I0 + 1, 1, K0 - 2); Put(I0, 1, K0 - 1, "copper_cable"); Put(I0, 1, K0, "electric_motor", "south"); Put(I0, 1, K0 + 1, "shaft", "south"); Put(I0, 1, K0 + 2, "gearbox");
            Put(I0 + 1, 1, K0 + 2, "millstone"); Put(I0 - 1, 1, K0 + 2, "sawmill");
            var mill = E(I0 + 1, 1, K0 + 2); var saw = E(I0 - 1, 1, K0 + 2);
            mill.Inv("input")[0] = new ItemStack(Item("iron_ore"), 2); saw.Inv("input")[0] = new ItemStack(Item("oak_log"), 2);
            // a coal furnace with iron ore and coal; a jaw crusher with two coal generators beside it
            Put(60, 1, 4, "furnace", "north"); var fur = E(60, 1, 4); fur.Inv("input")[0] = new ItemStack(Item("iron_ore"), 1); fur.Inv("fuel")[0] = new ItemStack(Item("coal"), 2);
            Put(80, 1, 4, "jaw_crusher", "north"); Coal(79, 1, 4); Coal(79, 2, 4); var cr = E(80, 1, 4); cr.Inv("input")[0] = new ItemStack(Item("iron_ore"), 1);
            // a chest of iron ore -> extractor (east, powered by a coal generator over it) -> 3 belts -> a chest
            Put(100, 1, 4, "chest", "north"); E(100, 1, 4).Inv("slots")[0] = new ItemStack(Item("iron_ore"), 10); Put(101, 1, 4, "extractor", "east"); Coal(101, 2, 4);
            Put(102, 1, 4, "conveyor_belt", "east"); Put(103, 1, 4, "conveyor_belt", "east"); Put(104, 1, 4, "conveyor_belt", "east"); Put(105, 1, 4, "chest", "north");
            // a drain (facing a pool of 3 full cells) and a spring (facing an empty cell) on the vessel's water store
            Put(130, 1, 4, "drain", "east"); for (int q = 1; q <= 3; q++) v.Set(RX + 130 + q, 1, 4, Blocks.Water);
            Put(150, 1, 4, "spring", "east"); E(150, 1, 4).SetNum("rate", 8);
            Ticks(220);
            int dust = Count(mill.Inv("output"), "crushed_iron_ore"), planks = Count(saw.Inv("output"), "oak_planks"), chips = Count(saw.Inv("output"), "wood_chips");
            Check(dust > 0 && planks > 0 && chips > 0 && E(I0, 1, K0 + 1).Num("speed") != 0,
                  $"aboard, coal generators drive a motor, a shaft and a gearbox into a millstone (2 iron ore -> {dust} crushed iron ore) and a sawmill (2 oak logs -> {planks} planks, {chips} wood chips); the shaft at {Kinetics.Rpm(E(I0, 1, K0 + 1)):0} rpm");
            Check(Count(fur.Inv("output"), "iron_ingot") > 0 && Count(cr.Inv("output"), "crushed_iron_ore") > 0,
                  $"a coal furnace aboard smelts in the hall's air ({Count(fur.Inv("output"), "iron_ingot")} iron ingots from an iron ore), a jaw crusher crushes ({Count(cr.Inv("output"), "crushed_iron_ore")} crushed iron ore)");
            int arrived = Count(E(105, 1, 4).Inv("slots"), "iron_ore");
            Check(arrived > 0, $"an extractor aboard feeds a belt line into a chest: {arrived} of 10 iron ore arrived");
            double store = v.WaterStore; int poured = 0; for (int q = 1; q <= 4; q++) poured += VesselWater.Level(v, RX + 150 + q, 1, 4);
            for (int q = 1; q <= 8; q++) for (int y = 1; y <= 3; y++) poured += 0;
            int pool = 0; for (int i = 131; i <= 133; i++) pool += VesselWater.Level(v, RX + i, 1, 4);
            int spread = 0; foreach (var (x, y, z, id, _) in v.Cells()) if (id == Blocks.Water) spread += VesselWater.Level(v, x, y, z);
            Check(pool < 24 && Math.Abs(spread + v.WaterStore - 24) < 1e-9 && spread - pool > 0,
                  $"a drain aboard empties a pool into the vessel's water store and a spring pours it out again: the pool {pool} of 24 levels, the store {v.WaterStore:0} levels, out of the spring {spread - pool}; no water made or lost ({spread + v.WaterStore:0} levels in all)");

            // ---- a miner on a vessel in flight: no ground under it, and its own vessel's cells stay
            Put(170, 2, 4, "miner"); Put(170, 2, 3, "chest", "north"); Coal(171, 2, 4);
            v.Set(RX + 170, 1, 4, Id("stone")); Ticks(50);
            Check(v.Get(RX + 170, 1, 4) == Id("stone") && Count(E(170, 2, 3).Inv("slots"), "cobblestone") + Count(E(170, 2, 3).Inv("slots"), "stone") == 0,
                  $"a miner aboard a vessel in flight digs nothing (no ground under it; it never digs the vessel): \"{BEH[Id("miner")].Describe(E(170, 2, 4))}\"");

            // ---- the player walks up a slab and a stair aboard (spun to 1 g on the floor): the floor's first layer is 1
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 59.5);
            string Way = "east"; int sx = RX + 360; v.Set(sx + 3, 1, 4, Id("stone_slab")); v.Set(sx + 7, 1, 4, Id("oak_stairs"), StairsFacing(Id("oak_stairs"), Way)); v.Set(sx + 8, 1, 4, Id("stone"));
            void StepH(double dt, double fw = 0) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, false, false, false); }
            P.on = true; P.fly = false; P.core = false;
            double Feet() => v.GridCoords(P.lp, true).Y; double Along() => v.GridCoords(P.lp, true).X - sx;
            void Start(double way)
            {   // on the floor at the walk's start, then the view set along the ring (after boarding: it levels the view to the ring's up)
                V3 feetL = v.Point(sx + .5, 1.02, 4.5); Riding.RingUp(v, feetL, out V3 up0);
                P.ride = null; P.space = true; P.lv = new V3(); P.p = v.ToWorld(feetL); C.f = M.Nrm(v.DirToWorld(v.Point(sx + 1.5, 1.02, 4.5) - feetL)); C.u = v.DirToWorld(up0);
                Riding.Board(v, Vessels.PointVel(v, P.p)); Camera.CamUpdate(0); for (int t = 0; t < 10; t++) StepH(.05);
                Riding.RingUp(v, P.lp, out V3 upH); V3 ahead = M.Nrm(v.Point(sx + 1.5, 1.02, 4.5) - v.Point(sx + .5, 1.02, 4.5)) * way;
                C.f = M.Nrm(v.DirToWorld(ahead + upH * .2)); C.u = v.DirToWorld(upH); Camera.CamUpdate(0);
            }
            (double onSlab, double top, double along) Walk(double way)
            {
                Start(way); double slab = 0, hi = 0;
                for (int t = 0; t < 60; t++)
                {
                    StepH(.05, 1); double a = Along(), f = Feet();
                    if (a > 3.3 && a < 3.7) slab = Math.Max(slab, f); if (a > -2 && a < 12) hi = Math.Max(hi, f);
                }
                return (slab, hi, Along());
            }
            var (onSlab, top, went) = Walk(1); if (went < 1) (onSlab, top, went) = Walk(-1); // (the view's forward may come out the other way round)
            Check(P.ride == v && onSlab > 1.45 && onSlab < 1.6 && top > 1.95,
                  $"aboard a 1 g ring the player walks up onto a slab (feet at layer {onSlab:0.00}, its top 1.5) and up a stair onto the block behind it (highest {top:0.00}, its top 2): {went:0.0} m along");

            // ---- on the planet: a miner on a landed vessel's deck digs the ground under the vessel into a chest beside it
            Vessels.Clear(); GasRooms.Reset(); P.ride = null; P.on = false;
            VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.NoContacts = false;
            C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0;
            var (_, _, gnd) = SpotInFront(20); int bi = BlockAccess.P2b(gnd.X, gnd.Y, gnd.Z); int pf = PF, x0 = PX + 40, y0 = PY + 30, z0 = PZ;
            for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                        long kk = ck(bi, pf, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                        if (!chunks.TryGetValue(kk, out var ch)) { ch = new Chunk { key = kk, band = bi, face = pf, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(ch); }
                        ChunkGenerator.Ensure(ch); ch.built = true;
                    }
            int stoneId = Id("stone");
            for (int y = -4; y <= 10; y++) for (int z = -8; z <= 8; z++) for (int x = -8; x <= 8; x++) { BlockStates.entities.Remove(new BlockPos(false, bi, pf, x0 + x, y0 + y, z0 + z).Key); SetCell(bi, pf, x0 + x, y0 + y, z0 + z, y < 0 ? stoneId : 0); }
            var bp = new BlockPos(false, bi, pf, x0, y0, z0); var (ax, upg, _) = bp.Axes();
            V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = M.Cross(ex, ey);
            var deck = new Vessel { Name = "Mining Lander", Asleep = true, Sas = false }; deck.Ex = ex; deck.Ey = ey; deck.Ez = ez;
            for (int x = 0; x <= 6; x++) for (int z = 0; z <= 6; z++) deck.Set(x, 0, z, wall);
            deck.Pos = bp.Center - ey * .5 - ex * 3.5 - ez * 3.5; Vessels.Add(deck); // its deck on the ground (the cells under it: stone)
            int deckCells = deck.Count;
            void DPut(int x, int y, int z, string block, string facing = null)
            {
                int id = Id(block); uint w = 0; var ff = DEFS[id]?.State.Find("facing"); if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
                deck.Set(x, y, z, id, (int)w, DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); BEH[id]?.OnPlace(deck.At(x, y, z), id); BlockActions.NotifyNeighbors(deck.At(x, y, z));
            }
            DPut(3, 1, 3, "miner"); deck.Set(3, 0, 3, 0); DPut(4, 1, 3, "chest", "north"); DPut(2, 1, 3, "coal_generator", "north");
            BlockStates.entities[deck.At(2, 1, 3).Key].Inv("fuel")[0] = new ItemStack(Item("coal"), 16);
            var minerE = BlockStates.entities[deck.At(3, 1, 3).Key];
            minerE.Inv("bit")[0] = new ItemStack(Item("drill_bit_9"), 1); minerE.Inv("pipes")[0] = new ItemStack(Item("drill_pipe"), 10); deck.Set(3, 0, 3, wall); Ticks(20); bool shut = minerE.Num("status") == 7; deck.Set(3, 0, 3, 0);
            Ticks(300);
            int dug = 0; for (int y = -4; y <= -1; y++) for (int z = -4; z <= 4; z++) for (int x = -4; x <= 4; x++) if (new BlockPos(false, bi, pf, x0 + x, y0 + y, z0 + z).Id == 0) dug++;
            int gotItems = BlockStates.entities[deck.At(4, 1, 3).Key].Inv("slots").Where(q => q != null && !q.IsEmpty).Sum(q => q.Count);
            Check(shut && dug > 0 && gotItems > 0 && deck.Count == deckCells + 2,
                  $"a drill rig on a landed vessel's deck drills through a hole in it (with the floor shut it waits): {dug} blocks of stone dug under the vessel, {gotItems} items in the chest beside it, the vessel's own other {deckCells - 1} deck cells all still there (\"{BEH[Id("miner")].Describe(minerE)}\")");
            deck.Pos += ey * 40; Ticks(3); Check(minerE.Num("status") == 8 && minerE.Num("deep") == 0, $"taking off with the string in the ground tears it off: \"{BEH[Id("miner")].Describe(minerE)}\""); deck.Pos += ey * -40;
            // a wind turbine on the landed deck (on a mast, its blades clear of the deck) turns in the wind, outside in the planet's air
            for (int y = 1; y <= 4; y++) DPut(1, y, 1, "stone"); double best = 0; string bestF = ""; // (a mast: the blades turn clear of the deck)
            foreach (var fc in new[] { "north", "south", "east", "west" })
            {
                deck.Set(1, 5, 1, 0); DPut(1, 5, 1, "wind_turbine", fc); var wt = BlockStates.entities[deck.At(1, 5, 1).Key];
                Kinetics.SetWind(12, 0); double pw = ((WindTurbineBehavior)BEH[wt.BlockId]).Power(wt); if (pw > best) { best = pw; bestF = fc; }
            }
            Kinetics.Natural();
            Check(best > 0, $"a wind turbine on a landed vessel turns in a 12 m/s wind: {best:0.0} E/s facing {bestF}");
        }
        finally
        {
            Kinetics.Natural(); Vessels.Clear(); GasRooms.Reset(); P.ride = null; P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
    static int StairsFacing(int id, string f) { var ff = DEFS[id]?.State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Math.Max(0, Array.IndexOf(ff.Values, f))); }
}
