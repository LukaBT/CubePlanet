using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Time is the player's: no autopilot speeds it up; the player's warp goes back to 1x by itself when a burn comes, and when the flight is over. And down in a deep sea its floor is drawn, the planet's far side is not.</summary>
    static void WarpTest()
    {
        bool wasOn = P.on, start = UI.startScreen;
        try
        {
            World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear(); TimeWarp.Reset(); UI.startScreen = false;
            V3 n0 = OrbitPlan.NormalOf(.3, .4), at0 = M.Nrm(M.Cross(M.Nrm(M.Cross(n0, OrbitPlan.Dir(.1, 1))), n0)) * (R + 100000), way = M.Nrm(M.Cross(n0, at0)); var (station, ship) = DemoWorld.OrbitShips(at0, way, PlanetBody.Mu, 40000, new V3(), 0, 18); Vessels.Remove(station); var pod = VesselPhysics.Get(ship).Pod.Value; P.on = true; Pilot.Sit(ship, pod.x, pod.y, pod.z); for (int i = 0; i < 20; i++) VesselPhysics.Tick(.1);
            const double Frame = 1 / 60.0; void One() { TimeWarp.AutoStep(Frame); TimeWarp.Actual = TimeWarp.Want; VesselPhysics.Tick(TimeWarp.SimDt(Frame)); }
            bool ok = OrbitAutopilot.Start(ship, new OrbitPlan.Goal { Peri = 140000, Apo = 200000 }, out string why); Check(ok, "into another orbit: " + why); if (!ok) return;
            // ---- it waits: at 1x, however long
            int fast = 0, frames = 0; for (; frames < 600; frames++) { One(); if (TimeWarp.Level > 0) fast++; } Check(fast == 0 && OrbitAutopilot.V == ship, $"an autopilot that waits for its burn leaves time alone ({fast} of {frames} frames sped up)");
            // ---- the player speeds it up: for each burn it is back at 1x before the engines light, and stays there till they press again
            int stops = 0, lit = 0, wrong = 0; double clock = 0; bool burning = false; for (int i = 0; i < 400000 && OrbitAutopilot.V == ship; i++)
            {
                bool works = OrbitAutopilot.MaxDt <= .1; if (!works && TimeWarp.Level == 0) for (int k = 0; k < 6; k++) TimeWarp.Faster();
                int was = TimeWarp.Level; One(); clock += TimeWarp.SimDt(Frame); if (was > 0 && TimeWarp.Level == 0) stops++; bool now = ship.Throttle > 0; if (now && !burning) { lit++; if (TimeWarp.Level > 0) wrong++; } burning = now;
            }
            var e = Turning.Stars(() => OrbitPlan.Of(ship.ToWorld(ship.CoM), ship.Vel)); One(); Check(lit >= 1 && stops >= 1 && wrong == 0 && TimeWarp.Level == 0 && Math.Abs(e.PeriAlt - 140000) < 4000 && Math.Abs(e.ApoAlt - 200000) < 4000, $"the player's warp of 1,000 times: back to 1x by itself {stops} times on the way, {lit} burns, {wrong} of them lit in fast time, and at the end; now {e.PeriAlt / 1000:0} x {e.ApoAlt / 1000:0} km");
            OrbitAutopilot.Abort(); TimeWarp.Faster(); for (int i = 0; i < 30; i++) One(); Check(TimeWarp.Level == 1, "without an autopilot the player's warp stays as it is"); TimeWarp.Reset(); Pilot.Leave(); Vessels.Clear();

            // ---- the ground far down in a sea
            var sea = new PlanetDef { Name = "Deep", Water = 5.4 }; World.InitWorldData(0, 0, sea); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; double deepest = 0; V3 there = new(0, 0, 1); for (int i = 0; i < 20000; i++) { double y = 1 - 2 * (i + .5) / 20000, q = Math.Sqrt(1 - y * y); TerrainGen.Terrain(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i), 60); if (TerrainGen.gH < deepest) { deepest = TerrainGen.gH; there = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); } }
            int rd = RD; bool fine = LODNEAR; RD = 48; LODNEAR = true; string bad = ""; foreach (double over in new[] { 60.0, 400, 1500, -deepest - 5, -deepest + 300 }) foreach (double look in new[] { -1.0, -.4, 0 })
            {
                V3 eye = there * (R + deepest + over), side = M.Nrm(M.Cross(there, new V3(.3, .8, .1))); (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.f = M.Nrm(there * look + side * Math.Sqrt(1 - look * look + 1e-9)); C.u = M.Nrm(M.Cross(M.Cross(C.f, there + side * .01), C.f)); C.fov = 1.05; C.asp = 1.7; Camera.CamUpdate(0);
                LodTerrain.lodMap.Clear(); for (int k = 0; k < 40; k++)
                {   // (the pieces made as the game makes them, without a graphics card)
                    LodTerrain.CollectLod(); if (LodTerrain.lodPending.Count == 0) break; while (LodTerrain.lodPending.Count > 0) if (LodTerrain.lodDone.TryDequeue(out var q)) { LodTerrain.lodPending.Remove(q.k); var m = LodMesh.Of(q.vd, q.o); m.o = q.o; m.tm = double.MaxValue; LodTerrain.lodMap[q.k] = m; } else Thread.Sleep(1);
                }
                V3 floor = there * (R + deepest); int under = LodTerrain.lodQ.Count(q => look < -.9 ? (q.m.c - floor).Len < q.m.r : (q.m.c - eye).Len < over * 4 + 3000), far = LodTerrain.lodQ.Count(q => M.Dot(q.m.c, there) < 0); 
                if (look < -.9 && over > RD * CS && over < -deepest) // (from over the sea its surface, drawn by the near land, hides the floor)
                {   // (and the very piece the eye is over: a hole there once let the water shine through)
                    int f = Cube.FaceOf(there.X, there.Y, there.Z); double pn = M.Dot(there, Cube.N[f]), a = (Math.Atan2(M.Dot(there, Cube.U[f]), pn) + PI / 4) / (PI / 2), b = (Math.Atan2(M.Dot(there, Cube.V[f]), pn) + PI / 4) / (PI / 2); bool has = false;
                    for (int lv = 2; lv <= LodTerrain.Finest && !has; lv++) has = LodTerrain.lodMap.TryGetValue(LodTerrain.LodKey(f, lv, (int)(a * (1 << lv)), (int)(b * (1 << lv))), out var piece) && LodTerrain.lodQ.Any(q => q.m == piece); if (!has) bad += $"{over:0} m over it: a hole right under the eye; ";
                }
                if (look < -.3 && under == 0 || far > 0) bad += $"{over:0} m over it looking {look:0.0}: {under} pieces under the eye, {far} of the far side; ";
            }
            RD = rd; LODNEAR = fine; Check(deepest < -3000 && bad == "", $"in a sea {-deepest:0} m deep its floor is drawn from every height over it, and nothing of the planet's far side{(bad == "" ? "" : ": " + bad)}");
        }
        finally { TimeWarp.Reset(); OrbitAutopilot.Abort(); if (Pilot.Seated) Pilot.Leave(); LodTerrain.lodMap.Clear(); LodTerrain.lodQ.Clear(); UI.startScreen = start; P.on = wasOn; P.ride = null; P.space = false; Vessels.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); TestWorld(); }
    }
}
