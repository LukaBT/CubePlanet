using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The way back into an orbit (OrbitRescue): a ship flying away, one whose path dips into the air as well, one that comes down: found, flown, and the way asked for before is then worked out by itself;
    /// too little fuel, too late: it says so.</summary>
    static void OrbitRescueTest()
    {
        bool wasOn = P.on, start = UI.startScreen; try
        {
            World.InitWorldData(300000, 1337, 3); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); TimeWarp.Reset(); V3 n0 = OrbitPlan.NormalOf(.3, .4), up = M.Nrm(M.Cross(M.Nrm(M.Cross(n0, OrbitPlan.Dir(.1, 1))), n0)), way = M.Nrm(M.Cross(n0, up)); double mu = PlanetBody.Mu; Vessel ship = null; UI.startScreen = false; if (UI.mapOpen) UI.ToggleMap();
            // a ship so high (km), so fast along (of the round orbit's speed there) and up (m/s)
            void Fly(double high, double along, double climb) { OrbitAutopilot.Abort(); if (Pilot.Seated) Pilot.Leave(); Vessels.Clear(); V3 at = up * (R + high * 1000); var (st, sh) = DemoWorld.OrbitShips(at, way, mu, 40000, new V3(), 0, 40); Vessels.Remove(st); ship = sh; ship.Pos += at - ship.ToWorld(ship.CoM); ship.Vel = Turning.Against(at, way * (Math.Sqrt(mu / at.Len) * along) + up * climb); P.on = true; P.space = P.fly = false; P.ride = null; var (x, y, z) = VesselPhysics.Get(ship).Pod.Value; Pilot.Sit(ship, x, y, z); for (int i = 0; i < 20; i++) VesselPhysics.Tick(.1); }
            OrbitPlan.Elements Is() => Turning.Stars(() => OrbitPlan.Of(ship.ToWorld(ship.CoM), ship.Vel)); string Say(OrbitPlan.Elements e) => $"{e.PeriAlt / 1000:0} x {(e.Ecc < 1 ? (e.ApoAlt / 1000).ToString("0") : "away")} km"; double Have() => LaunchAutopilot.DvLeft(ship, true); void Go(double most) { double t = 0; while (OrbitAutopilot.V != null && t < most) { double dt = Math.Clamp(OrbitAutopilot.MaxDt, .1, 20); Sky.Pass(0, Sky.Out(ship.ToWorld(ship.CoM).Len)); VesselPhysics.Tick(dt); t += dt; } }
            Fly(100, 1, 0); Check(OrbitRescue.Of(ship) == OrbitRescue.Trouble.None && !OrbitRescue.Look(ship, 5000).Ok, "in an orbit there is nothing to rescue");
            foreach (var (what, high, along, climb, trouble) in new[] { ("flying away", 100.0, 1.43, 120.0, OrbitRescue.Trouble.Leaving), ("flying away, its path from out of the air", 140, 1.25, 1000, OrbitRescue.Trouble.Leaving), ("coming down again, still climbing", 90, .9, 250, OrbitRescue.Trouble.Falling), ("on an orbit wider than Earth's pull", 100, 1.4115, 0, OrbitRescue.Trouble.Leaving) })
            {
                Fly(high, along, climb); var was = Is(); var q = OrbitRescue.Look(ship, Have()); double have = Have(); bool ok = OrbitRescue.Start(ship, have, out string why); Go(60000); var e = Is(); double used = have - Have(); Check(q.What == trouble && q.Ok && ok && e.Ecc < .06 && e.PeriAlt > OrbitPlan.Floor * .9 && Math.Abs(e.PeriAlt - q.High) < Math.Max(30000, q.High * .1) && used < q.Dv * 1.12 + 20, $"{what} ({Say(was)}): {q.Dv:0} m/s in {q.In / 60:0} min for a round orbit {q.High / 1000:0} km up; flown: {Say(e)}, {used:0} m/s used{(ok ? "" : " (" + why + ")")}");
            }
            // ---- no: too little left, too late
            Fly(100, 1.43, 120); var poor = OrbitRescue.Look(ship, 60); Check(!poor.Ok && poor.Why.Contains("60"), $"with 60 m/s left: \"{poor.Why}\""); Fly(75, .7, -300); var late = OrbitRescue.Look(ship, 5000); Check(!late.Ok && late.What == OrbitRescue.Trouble.Falling, $"seconds before the air: \"{late.Why}\"");
            // ---- on the map: the Moon asked for while it flies away; the button; the Moon's answer comes by itself
            Fly(100, 1.43, 120); void Frames(int n) { for (int i = 0; i < n; i++) UI.MapFrame(5, 450, false, false); } void Press(string b) { UI.FcPress = b; UI.MapFrame(5, 450, false, false); if (UI.FcPress != null) { Check(false, $"no button {b} on: {UI.MsNow().titles}"); UI.FcPress = null; } Frames(3); }
            UI.ToggleMap(); Frames(30); bool first = UI.MsNow().titles.Contains("NOT IN AN ORBIT"); foreach (string page in new[] { "ANOTHER ORBIT", "LAND" }) { Press(page); Press("GET BACK INTO AN ORBIT"); Check(OrbitAutopilot.Flies(ship), $"the button on the page {page}"); OrbitAutopilot.Abort(); BurnPlan.Clear(ship); Press("< BACK"); }
            Press("ANOTHER WORLD"); Press("MOON"); Press("GET BACK INTO AN ORBIT"); bool flies = OrbitAutopilot.Flies(ship); Go(60000); Frames(5); var s = UI.MsNow(); Check(first && flies && s.titles.Contains("TO MOON") && UI.MsAnswer.ok, $"the Moon asked for while flying away: the button brings it into {Say(Is())}, then the Moon is answered by itself: {s.titles}, yes {UI.MsAnswer.ok}");
        }
        finally { UI.FcPress = null; if (UI.mapOpen) UI.ToggleMap(); UI.startScreen = start; OrbitAutopilot.Abort(); MoonPilot.Abort(); TimeWarp.Reset(); if (Pilot.Seated) Pilot.Leave(); Vessels.Clear(); WorldSave.ResetWorldState(); P.on = wasOn; P.ride = null; P.space = false; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
