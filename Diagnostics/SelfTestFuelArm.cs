using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The Fuelling Arm: a tank of methane on the ground, a pipe, an arm beside a rocket: what leaves the tank is in the rocket, and the rocket is heavier by it; without power, switched off, full, or
    /// gone: nothing flows.</summary>
    static void FuelArmTest()
    {
        bool wasOn = P.on; try
        {
            World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear(); GasRooms.Reset(); P.on = false; V3 land = default; bool field = false; for (int i = 0; i < 4000 && !field; i++) { land = LandingSite.Find(.03 + .004 * (i % 60), i * .37) is { Ok: true, Rough: < 3, Alt: > 3 } s ? s.Top : default; field = land.Len > 0 && DemoWorld.FieldSite(M.Nrm(land), 40, 40, 8); } Check(field, "a field for a pad"); if (!field) return;
            // (a floor, the tank at x -30, its pipe along z 0 to the arm at x -8, the rocket at 0)
            int stone = GameAssets.BlockReg.Id("stone"); for (int x = -34; x <= 8; x++) for (int z = -8; z <= 8; z++) { DemoWorld.At(x, -1, z).Set(stone, 0); for (int y = 0; y <= 40; y++) if (DemoWorld.At(x, y, z).Id != 0) DemoWorld.At(x, y, z).Set(0, 0); }
            var tank = DemoWorld.TankBox(-32, 0, -4, 9, 7, 9, -24, 1, 0, "liquid_methane", .6); for (int x = -23; x <= -9; x++) DemoWorld.PutAt(x, 1, 0, "liquid_pipe"); DemoWorld.PutAt(-8, 1, 0, "fuelling_arm"); var arm = DemoWorld.E(-8, 1, 0); double unit = LiquidLines.Unit("liquid_methane");
            var b = DemoWorld.At(0, 0, 0); var (ax, upg, az) = b.Axes(); V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = M.Cross(ex, ey); var rocket = DemoWorld.BuildCrewRocket(false, b.Center - (ex + ey + ez) * .5 + ey * .02, ex, ey, ez, out string why)?.V; Check(rocket != null, "a rocket beside it: " + why); if (rocket == null) return;
            var port = VesselPhysics.Get(rocket).FuelPorts.Select(p => (p.x, p.y, p.z)).Distinct().Select(c => (c, room: TankPortBehavior.Tank(rocket.At(c.x, c.y, c.z)))).First(q => TankPortBehavior.Prop(rocket.Entity(q.c.x, q.c.y, q.c.z)) == "liquid_methane" && q.room != null); port.room.Water *= .3; VesselPhysics.WeighTanks(rocket);
            void Run(double secs) { for (double t = 0; t < secs; t += .1) BlockActions.Tick(.1); } double T() => tank.Water * unit; double Rk() => port.room.Water * unit;
            double t0 = T(), r0 = Rk(), m0 = rocket.Mass; Run(5); string dead = BEH[arm.BlockId].Describe(arm); Check(Rk() == r0 && dead.Contains("NO POWER"), $"without power nothing flows: {dead}");
            DemoWorld.PutAt(-8, 0, 0, "battery"); DemoWorld.E(-8, 0, 0).SetNum("energy", BatteryBehavior.Capacity); Run(4); double t1 = T(), r1 = Rk(), m1 = rocket.Mass; string says = BEH[arm.BlockId].Describe(arm); Check(r1 - r0 > 2000 && Math.Abs(t0 - t1 - (r1 - r0)) < 1 && Math.Abs(m1 - m0 - (r1 - r0)) < 5 && FuellingArmBehavior.Hoses().Any(), $"with a battery: {(r1 - r0) / 1000:0.0} t into the rocket in 4 s, {(t0 - t1) / 1000:0.0} out of the tank, the rocket {(m1 - m0) / 1000:0.0} t heavier: {says}");
            { int hoses = FuellingArmBehavior.Hoses().Count(); long made = EntityLists.Rebuilds; for (int i = 0; i < 1000; i++) hoses += FuellingArmBehavior.Hoses().Count(); long again = EntityLists.Rebuilds - made; Check(hoses == 1001 && again <= 2, $"its hose is drawn each frame ({hoses} of 1001) without all the machines of the world being gone through for it ({again} times in 1,000 frames)"); }
            BEH[arm.BlockId].OnUse(arm.Pos, arm.BlockId, 0); Run(2); double off = Rk(); Run(2); Check(Rk() == off, "clicked: off, nothing flows"); BEH[arm.BlockId].OnUse(arm.Pos, arm.BlockId, 0);
            Run(30); double full = port.room.Free / GasRoom.Unit * unit; string done = BEH[arm.BlockId].Describe(arm); Check(Math.Abs(Rk() - full) < 5 && done.Contains("NOTHING TO FILL") && !FuellingArmBehavior.Hoses().Any(), $"full at {Rk() / 1000:0.0} t it stops and lets go: {done}");
            port.room.Water *= .5; Vessels.Remove(rocket); GasRooms.Drop(rocket); double left = T(); Run(3); Check(T() == left, "the rocket gone: nothing leaves the tank");
        }
        finally { P.on = wasOn; Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
