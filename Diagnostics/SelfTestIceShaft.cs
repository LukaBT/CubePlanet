using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Through Europa's ice to the sea under it: a drill rig on the ice digs a shaft to the water by itself, far below what is loaded, turns into the shaft's lift, a player rides down it, and a submarine floats in the sea there.</summary>
    static void IceShaftTest()
    {
        bool wasOn = P.on, fly = P.fly; double mult = EnergyRules.Mult; var made = new List<Chunk>(); try
        {
            World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("europa", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; EnergyRules.Mult = 25;
            // a level place near a geyser, where the ice is thinnest; only the land at the top loaded
            V3 u = default; double ice = 1e9; for (int i = 0; i < 400; i++) { V3 q = M.Nrm(PlanetTerrain.Vents[i % PlanetTerrain.Vents.Length] + new V3(Math.Sin(i), Math.Cos(i * 1.7), Math.Sin(i * 2.3)) * .00025); if (PlanetTerrain.IceOver(q, out double f0, out double t0, out _) is > 50 and var d && d < ice && LandingSite.Ground(q).h is var gh && Math.Abs(LandingSite.Ground(M.Nrm(q + new V3(.00004, 0, .00003))).h - gh) < 1) { ice = d; u = q; } }
            PlanetTerrain.IceOver(u, out double from, out double foot, out double bed); V3 at = u * (R + from + 2); BlockPos.TryAt(at.X, at.Y, at.Z, out var c0); while (c0.TryOffset(0, -1, 0, out var dn) && dn.Id == 0) c0 = dn;
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) { var c = new Chunk { key = ck(c0.B, c0.F, (c0.X >> 5) + x, (c0.Y >> 5) + y, (c0.Z >> 5) + z), band = c0.B, face = c0.F, cx = (c0.X >> 5) + x, cy = (c0.Y >> 5) + y, cz = (c0.Z >> 5) + z }; AddChunk(c); made.Add(c); } Parallel.ForEach(made, c => ChunkGenerator.Ensure(c)); foreach (var c in made) c.built = true;
            BlockPos At(int x, int y, int z) { c0.TryOffset(x, y, z, out var p); return p; } int Id(string n) => GameAssets.BlockReg.Id(n); void Put(int x, int y, int z, string n) { var p = At(x, y, z); p.Set(Id(n)); BlockStates.EntityOrNew(p, Id(n)); BEH[Id(n)]?.OnPlace(p, Id(n)); }
            Put(0, 0, 0, "heavy_drill_rig"); Put(1, 0, 0, "battery"); var e = BlockStates.entities[At(0, 0, 0).Key]; var beh = (DrillRigBehavior)BEH[e.BlockId]; void Ticks(int n) { for (int i = 0; i < n; i++) { if (BlockStates.entities.TryGetValue(At(1, 0, 0).Key, out var b)) b.SetNum("energy", BatteryBehavior.Capacity); BlockActions.Tick(.1); EnergyNet.Tick(.1); } }
            beh.UiSet(e, "do_free", 1); var sw = System.Diagnostics.Stopwatch.StartNew(); int t1 = 0; while (e.Num("status") != 15 && t1 < 40000) { Ticks(20); t1 += 20; } double ms = sw.Elapsed.TotalMilliseconds / (t1 / 10.0); int deep = (int)e.Num("deep"); string says = beh.Describe(e);
            Check(e.Num("status") == 15 && Math.Abs(deep - ice) < 4 && At(0, -deep - 1, 0).Id == Water && At(0, -deep, 0).Id == Id("drill_bit_5") && !At(0, -deep, 0).Loaded, $"a rig on Europa's ice, near a geyser: {deep} m down through {ice:0} m of ice in {t1 / 600.0:0.0} minutes, and there it stops: {says} ({ms:0.0} ms a second)");
            // the string up, rails left: the lift
            beh.UiSet(e, "do_lift", 1); int t2 = 0; while (At(0, 0, 0).Id == e.BlockId && t2 < 6000) { Ticks(10); t2 += 10; } var m = At(0, 4, -2); var me = BlockStates.entities.TryGetValue(m.Key, out var q0) ? q0 : null; int rails = me == null ? 0 : Elevator.Rails(me); bool open = true; for (int y = 0; y < deep; y++) open &= At(0, -y, 0).Id == 0 && At(1, -y, 1).Id == 0;
            Check(BEH[m.Id] is ElevatorBehavior && rails == deep + 4 && open && me.Num("car") == 3, $"made a lift: its string up and gone in {t2 / 600.0:0.0} minutes, {rails} rails from the motor to the water, the shaft {(open ? "open" : "not open")}, a car of 3 x 3 at the top{(me == null ? $" ({beh.Describe(e)}, mode {e.Num("mode")}, {e.Num("deep")} m, wait {e.Num("wait"):0.0}, gap {e.Num("gap")}, status {e.Num("status")}, power {e.Num("power"):0.0})" : "")}"); if (me == null) return;
            // down
            P.on = true; P.fly = false; P.core = false; P.space = false; P.ride = null; P.vu = 0; P.vh = new V3(); V3 up = M.Nrm(At(0, 0, 0).Center); P.p = At(0, 0, 0).Center - up * .49; bool stands = Elevator.SolidAt(P.p.X - up.X * .06, P.p.Y - up.Y * .06, P.p.Z - up.Z * .06); Elevator.Update(.02, false, false); UI.toast = null; Elevator.Update(.02, false, true); string rideSays = UI.toast ?? "nothing said"; double secs = 0, most = 0, r0 = P.p.Len; while (secs < 400 && Math.Abs(me.Num("fy") - me.Num("target")) > 1e-6) { double was = P.p.Len; Elevator.Update(.02, false, false); most = Math.Max(most, (was - P.p.Len) / .02); secs += .02; } double gone = r0 - P.p.Len, over = P.p.Len - R - foot;
            Check(stands && Math.Abs(gone - deep) < 3 && over is > -1 and < 4, $"a player steps in and rides down {gone:0} m in {secs:0} s ({most:0.0} m/s), to {over:0.0} m over the sea ({(stands ? "" : "not standing in it; ")}{rideSays}; floors {string.Join(",", Elevator.Floors(me))}, at {me.Num("fy")}, asked {me.Num("target")}, {me.Num("energy"):0} E)");
            Elevator.Update(.02, true, false); double upS = 0; while (upS < 400 && Math.Abs(me.Num("fy") - me.Num("target")) > 1e-6) { Elevator.Update(.02, false, false); upS += .02; } Check(Math.Abs(P.p.Len - r0) < 1, $"and up again on what its motor keeps ({me.Num("energy"):0} E left)");
            // a submarine in the sea down there, put in from the foot of the shaft
            P.p = u * (R + foot - 1); (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.f = M.Nrm(M.Cross(u, new V3(.3, .9, .1))); C.u = u; string said = Hangar.Spawn(Hangar.Find("Submarine")); var sub = Hangar.Last; Check(sub != null, "a submarine from the vessels tab: " + said); if (sub == null) return; P.on = false; int n0 = sub.Count; double s0 = sub.ToWorld(sub.CoM).Len; for (int i = 0; i < 600; i++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } double s1 = sub.ToWorld(sub.CoM).Len;
            Check(sub.Count == n0 && Math.Abs(s1 - s0) < 15 && s1 < R + foot - 5, $"it floats whole {R + foot - s1:0} m under the ice's foot a minute on ({s1 - s0:+0.0;-0.0} m), {(R + foot - bed - R):0} m of sea there");
        }
        finally { P.on = wasOn; P.fly = fly; EnergyRules.Mult = mult; Vessels.Clear(); GasRooms.Reset(); foreach (var c in made) FreeChunk(c); foreach (var k in Elevator.Cars.Values.ToList()) Elevator.Forget(k.E.Pos); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
