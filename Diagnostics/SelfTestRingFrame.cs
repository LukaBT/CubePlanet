namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The Ring Frame (VESSELS.md section 18, step 4): on a small vessel in orbit, facing south, it builds a 40 m ring 9 wide with 4 spokes
    /// and a hub round itself: the vessel is one piece, a ring vessel with the frame's band; a valve in the hall's floor closes one room of
    /// hall, spokes and hub. It refuses facing east, spokes in a ring under 7 wide, and the ground too near. With materials it takes plates
    /// and glass from the vessel's chests, waits when they run out and goes on when there are more, using what its plan says.
    /// </summary>
    static void RingFrameTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.GravityOverride = q => q * (-gm / Math.Pow(q.Len, 3)); VesselPhysics.MuOverride = gm;
        bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        try
        {
            int frame = Id("ring_frame"), stone = Id("stone"), plate = DemoWorld.Plate(), glass = Id("reinforced_glass"), valveId = Id("valve");
            if (frame <= 0) { Check(false, "the Ring Frame block exists"); return; }
            var ff = DEFS[frame].State.Find("facing"); int Facing(string fs) => (int)ff.With(0, Array.IndexOf(ff.Values, fs));
            (Vessel v, BlockEntity e) Make(string facing, V3 at)
            {
                var v = new Vessel { Name = "Core", Asleep = false, Sas = false }; v.Ey = M.Nrm(at); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = at;
                v.Set(0, 0, -1, stone); // something to stand it on
                v.Set(0, 0, 0, frame, Facing(facing), new BlockEntity(default, frame, DEFS[frame].State));
                Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / at.Len);
                var e = v.Entity(0, 0, 0); e.SetNum("radius", 40); e.SetNum("width", 9); e.SetNum("layers", 0); e.SetNum("spokes", 2); e.SetNum("windows", 1);
                return (v, e);
            }
            var beh = (RingFrameBehavior)BEH[frame];
            int Build(BlockEntity e, int ticks) { e.SetNum("build", 1); int t = 0; while (e.Num("build") > .5 && t < ticks) { beh.OnTick(e, .1); t++; } return t; }

            // its screen's power setting (the trunk's cable) on a 200 m ring 100 wide (319,000 blocks): only the fittings are put in again, not
            // the ring's shape (half a second: the game stood still each click)
            {
                Vessels.Clear(); var (vt, et) = Make("south", face); et.SetNum("radius", 200); et.SetNum("width", 100); et.SetNum("bearing", 1); et.SetNum("rcs", 1);
                var sw = System.Diagnostics.Stopwatch.StartNew(); var pa = RingFrameBehavior.PlanOf(et); double tShape = sw.Elapsed.TotalMilliseconds;
                sw.Restart(); et.SetNum("power", 3); var pb = RingFrameBehavior.PlanOf(et); double tPower = sw.Elapsed.TotalMilliseconds;
                bool sameShape = pa.Cells.Count - pa.Cables == pb.Cells.Count - pb.Cables && pb.Cable == GameAssets.BlockReg.Id("diamond_cable") && pb.Cells.Count(c => c.id == pb.Cable) == pb.Cables;
                Check(tPower < 50 && sameShape, $"on a 200 m ring 100 wide ({pb.Cells.Count:N0} blocks) its power setting changed puts only the fittings in again: {tPower:0} ms (the whole plan: {tShape:0} ms), now {pb.Cables} diamond cables");
                Vessels.Clear();
            }
            // ---- built free (the game's creative rules): one piece, a ring vessel with the frame's band
            Vessels.Clear(); GasRooms.Reset();
            var (v1, e1) = Make("south", face); var pl = RingFrameBehavior.PlanOf(e1);
            int ticks = Build(e1, 1000), ringCells = pl.Cells.Count(c => c.x >= Vessel.RX / 2);
            var r = v1.Ring; bool shape = r != null && pl.Why == null && r.N == 254 && r.T == 6 && r.W == 9 && Math.Abs(r.Cx - .5) < 1e-9 && Math.Abs(r.Cy - .5) < 1e-9 && r.Z0 == 2 - 4
                                 && Math.Abs(r.Rout - 40.5) < 1e-9 && v1.RingCount == ringCells && e1.Num("done") == pl.Cells.Count;
            int parts = VesselSplit.Split(v1, null).Count;
            Check(shape && parts == 1 && pl.Plates > 0 && pl.Glass > 0,
                  $"a Ring Frame facing south builds a 40 m ring (254 cells round, 6 layers, 9 wide) with 4 spokes and a hub round itself in {ticks} ticks: {pl.Cells.Count} blocks ({pl.Plates} plates, {pl.Glass} reinforced glass), the vessel one piece ({parts})");
            // the hall, the spokes and the hub one closed room behind a valve in the hall's floor
            v1.Set(Vessel.RX + 100, 0, 4, valveId); var room = GasRooms.Form(BlockPos.InVessel(v1.Id, Vessel.RX + 100, 0, 4));
            bool hubIn = room != null && room.Contains(BlockPos.InVessel(v1.Id, 0, 0, 2)) && room.Contains(BlockPos.InVessel(v1.Id, 20, 0, 2)) && room.Contains(BlockPos.InVessel(v1.Id, 0, -20, 2));
            Check(room != null && !room.Leaking && hubIn, $"a valve in its hall's floor closes one room of hall, spokes and hub ({room?.CellCount} cells)");
            GasRooms.Reset();
            // other ways round: facing north with 1 spoke, facing south with 2 and no windows: one piece, one closed room each
            var other = new List<string>();
            foreach (var (fc, sp, win) in new[] { ("north", 0, 1), ("south", 1, 0) })
            {
                Vessels.Clear(); GasRooms.Reset(); var (vo, eo) = Make(fc, face); eo.SetNum("spokes", sp); eo.SetNum("windows", win); Build(eo, 1000);
                int z = vo.Ring?.W / 2 ?? 0; vo.Set(Vessel.RX + 100, 0, z, valveId); var ro = GasRooms.Form(BlockPos.InVessel(vo.Id, Vessel.RX + 100, 0, z));
                bool ok = vo.Ring != null && VesselSplit.Split(vo, null).Count == 1 && ro != null && !ro.Leaking && ro.Contains(BlockPos.InVessel(vo.Id, 0, 0, fc == "north" ? -2 : 2));
                other.Add($"{fc} {RingFrameBehavior.SpokeCounts[sp]} spoke(s) {(win > 0 ? "windows" : "no windows")}: {(ok ? "ok" : "FAILED")} ({ro?.CellCount} cells)");
            }
            Check(other.All(x => x.Contains(": ok")), "built other ways round it is one piece with one closed room: " + string.Join("; ", other));
            GasRooms.Reset();

            // ---- its screen: the plan and its bill of materials; the radius typed in, the spokes and the materials switched
            Vessels.Clear(); var (vu, eu) = Make("south", face);
            UI.OpenBlockUi("ring_frame", eu.Pos, frame);
            string plan0 = UI.TestLabel("plan") ?? "", bom0 = UI.TestLabel("bom") ?? "", st0 = UI.TestLabel("status") ?? "";
            UI.TestNumber("radius", "80"); string plan1 = UI.TestLabel("plan") ?? "";
            UI.TestButton("spokes"); string sp1 = UI.TestLabel("spokes") ?? ""; UI.TestButton("materials"); string mat = UI.TestLabel("materials") ?? "", bom2 = UI.TestLabel("bom2") ?? "";
            UI.CloseScreen();
            Check(plan0.StartsWith("Radius 40 m: 254 cells round") && bom0.Contains(" plates, ") && st0 == "Ready to build" && plan1.StartsWith("Radius 80 m") && sp1 == "1 SPOKE"
                  && mat.StartsWith("USE MATERIALS") && bom2.StartsWith("Has 0 plates"),
                  $"its screen shows the plan (\"{plan0}\"), the bill of materials (\"{bom0}\") and \"{st0}\"; a radius typed in changes the plan (\"{plan1[..Math.Min(20, plan1.Length)]}...\"), the spokes button cycles ({sp1}), materials switch on ({bom2})");

            // ---- what it refuses
            Vessels.Clear();
            var (v2, e2) = Make("east", face); string east = RingFrameBehavior.PlanOf(e2).Why;
            e2.SetNum("spokes", 0); e2.SetNum("width", 5); Vessels.Clear(); var (v3, e3) = Make("south", face); e3.SetNum("width", 5); string narrow = RingFrameBehavior.PlanOf(e3).Why;
            Vessels.Clear(); var (v4, e4) = Make("south", M.Nrm(face) * (R + 30)); Build(e4, 5); // (the test world's planet: R)
            Check(east != null && east.Contains("north or south") && narrow != null && narrow.Contains("7 wide") && v4.Ring == null && e4.Num("done") == 0,
                  $"it refuses facing east (\"{east}\"), spokes in a ring 5 wide (\"{narrow}\"), and the ground 30 m below (nothing built)");

            // ---- with materials: from the vessel's chests; it waits when they run out and goes on when there are more
            Vessels.Clear();
            var (v5, e5) = Make("south", face); e5.SetNum("use_materials", 1); var pl5 = RingFrameBehavior.PlanOf(e5);
            int chest = Id("chest"), ip = GameAssets.ItemReg.Id("aluminium_plate"), ig = GameAssets.ItemReg.Id("reinforced_glass");
            BlockEntity Chest(int x) { v5.Set(x, 0, -1, chest, 0, new BlockEntity(default, chest, DEFS[chest].State)); return v5.Entity(x, 0, -1); }
            void Fill(BlockEntity c, int item, int n) { var s = c.Inv("slots"); for (int i = 0; i < s.Length && n > 0; i++) if (s[i] == null) { int k = Math.Min(64, n); s[i] = new ItemStack(item, k); n -= k; } }
            var chests = Enumerable.Range(1, 8).Select(x => Chest(x)).ToList();
            int half = pl5.Plates / 2; for (int i = 0; i < chests.Count && half > 0; i++) { int k = Math.Min(half, 27 * 64); Fill(chests[i], ip, k); half -= k; }
            Fill(chests[^1], ig, pl5.Glass);
            // the ladders up the spokes and the power trunk's cables in a chest of their own
            var fitChest = Chest(9); int il = GameAssets.ItemReg.Id("ladder"), ic = GameAssets.ItemReg.Id(DEFS[pl5.Cable].IdName);
            Fill(fitChest, il, pl5.Ladders); Fill(fitChest, ic, pl5.Cables); chests.Add(fitChest);
            Build(e5, 1000); bool waits = e5.Num("build") > .5 && e5.Num("done") < pl5.Cells.Count && (int)e5.Num("waiting") == plate;
            int rest = pl5.Plates - pl5.Plates / 2; for (int i = 0; i < chests.Count && rest > 0; i++) { int room2 = chests[i].Inv("slots").Count(q => q == null) * 64; int k = Math.Min(rest, room2); Fill(chests[i], ip, k); rest -= k; }
            int extraLeft = chests.Sum(c => c.Inv("slots").Where(q => q != null && q.Item == ip).Sum(q => q.Count)); // what is in them now
            Build(e5, 1000); int platesLeft = chests.Sum(c => c.Inv("slots").Where(q => q != null && q.Item == ip).Sum(q => q.Count)), glassLeft = chests.Sum(c => c.Inv("slots").Where(q => q != null && q.Item == ig).Sum(q => q.Count));
            int fitLeft = fitChest.Inv("slots").Where(q => q != null).Sum(q => q.Count);
            Check(waits && e5.Num("done") == pl5.Cells.Count && platesLeft == 0 && glassLeft == 0 && fitLeft == 0 && v5.RingCount > 0 && pl5.Ladders > 0 && pl5.Cables > 0,
                  $"with materials it takes plates, glass, ladders and cables from the vessel's chests, waits for more halfway ({(waits ? "waited" : "DID NOT WAIT")}), and with the rest put in finishes using {pl5.Plates} plates, {pl5.Glass} glass, {pl5.Ladders} ladders and {pl5.Cables} {DEFS[pl5.Cable].Name.ToLowerInvariant()}s, none left over ({platesLeft}, {glassLeft}, {fitLeft})");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); Entities.DropsOn = dropsWas; P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
