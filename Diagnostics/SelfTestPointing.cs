using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A ship held to a direction (Pointing): each of them reached and kept, at 1x and in time warp, a steering key going first; the target and its port; the camera that keeps the planet down.</summary>
    static void PointingTest()
    {
        bool wasOn = P.on; double cam = Settings.SET.camship; bool chase = Pilot.Chase; int warp = TimeWarp.Level;
        try
        {
            World.InitWorldData(300000, 1337, 3); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear();
            V3 n0 = OrbitPlan.NormalOf(.2, .4), at0 = M.Nrm(M.Cross(M.Nrm(M.Cross(n0, OrbitPlan.Dir(.1, 1))), n0)) * (World.R + 100000), way = M.Nrm(M.Cross(n0, at0)); var (station, ship) = DemoWorld.OrbitShips(at0, way, PlanetBody.Mu, 400, M.Nrm(at0) * 60, 18); Vessels.Remove(station); Vessels.Add(station);
            P.on = true; P.space = P.fly = false; P.ride = null; var (sx, sy, sz) = VesselPhysics.Get(ship).Pod.Value; Pilot.Sit(ship, sx, sy, sz); for (int i = 0; i < 50; i++) VesselPhysics.Tick(.1);
            double Off(int mode) { V3 d = Pointing.Dir(ship, mode).Value, f = mode == Pointing.Port ? Pointing.Mine(ship).NW : ship.DirToWorld(Pilot.PodFrame().y); return Math.Acos(Math.Clamp(M.Dot(d, f), -1, 1)) * 180 / Math.PI; }
            // ---- no target: its three directions say so, the others can be had
            string none = Pointing.Press(ship, Pointing.At); Check(ship.HoldTo == 0 && none.Contains("target") && Pointing.Can(ship, Pointing.Along) && !Pointing.Can(ship, Pointing.Port), $"without a target: \"{none}\"");
            var free = DockAutopilot.Free(station).First(); Pointing.Aim(station, (free.X, free.Y, free.Z)); Check(Pointing.TargetPort() != null && Pointing.ByTarget(ship) && Pointing.Way(ship).Len < 5, $"a port as the target, near by: the ways go by it ({Pointing.Way(ship).Len:0.00} m/s against it)");
            // ---- every direction: how long till it points there, and is it still there a minute later
            Pointing.Against = false; var took = new double[10]; var kept = new double[10]; for (int mode = Pointing.Along; mode <= Pointing.Port; mode++)
            {
                Pointing.Press(ship, mode); double t = 0; while (t < 300 && (Off(mode) > 1.5 || (ship.AngVel + Turning.W).Len > .02)) { VesselPhysics.Tick(.1); t += .1; } took[mode] = t; for (int i = 0; i < 600; i++) { VesselPhysics.Tick(.1); kept[mode] = Math.Max(kept[mode], Off(mode)); }
            }
            Check(took.Skip(1).All(t => t < 299) && kept.Skip(1).All(k => k < 3), $"the ship turned to all nine directions, each in {took.Skip(1).Min():0} to {took.Skip(1).Max():0} s, and stayed within {kept.Max():0.0} degrees of them for a minute");
            V3 up = M.Nrm(ship.ToWorld(ship.CoM)); Pointing.Press(ship, Pointing.Out); Check(M.Dot(Pointing.Dir(ship, Pointing.Out).Value, up) > .99 && M.Dot(Pointing.Dir(ship, Pointing.In).Value, up) < -.99 && M.Dot(Pointing.Dir(ship, Pointing.Along).Value, M.Nrm(Turning.Seen(ship))) > .999999 && Math.Abs(M.Dot(Pointing.Dir(ship, Pointing.Normal).Value, up)) < 1e-6, "out is away from the planet, in to it, normal across the orbit");
            // ---- the port lined up: the two faces look at each other
            Pointing.Press(ship, Pointing.Port); for (int i = 0; i < 1500; i++) VesselPhysics.Tick(.1); double face = M.Dot(Pointing.Mine(ship).NW, Pointing.TargetPort().NW); Check(face < -.999, $"lined up with the target's port: the faces look at each other ({Math.Acos(Math.Clamp(-face, -1, 1)) * 180 / Math.PI:0.00} degrees off)");
            // ---- time warp: round half its orbit in long ticks, still along its way
            Pointing.Press(ship, Pointing.Along); for (int i = 0; i < 1500; i++) VesselPhysics.Tick(.1); V3 was = M.Nrm(Turning.Seen(ship)); TimeWarp.Level = 5; double worst = 0; int ticks = 0; double per = Kepler.Shape(ship.ToWorld(ship.CoM), Turning.Seen(ship), PlanetBody.Mu).period; for (double t = 0; t < per / 2; t += 20) { VesselPhysics.Tick(20); ticks++; worst = Math.Max(worst, Off(Pointing.Along)); }
            double turned = Math.Acos(Math.Clamp(M.Dot(was, M.Nrm(Turning.Seen(ship))), -1, 1)) * 180 / Math.PI; TimeWarp.Level = 0; Check(worst < 3 && turned > 120, $"in time warp, {ticks} ticks of 20 s: its way turned {turned:0} degrees, its nose with it (at most {worst:0.0} degrees off)");
            // ---- a steering key goes first; HOLD ends it; the target gone ends it
            Pilot.Steering = true; ship.Pitch = 1; for (int i = 0; i < 30; i++) { ship.Pitch = 1; VesselPhysics.Tick(.1); } double by = Off(Pointing.Along); Pilot.Steering = false; ship.Pitch = 0; for (int i = 0; i < 1200; i++) VesselPhysics.Tick(.1); double back = Off(Pointing.Along); Check(by > 1 && ship.HoldTo == Pointing.Along && back < 2, $"steered by hand it turns away ({by:0.0} degrees in 3 s), let go it comes back ({back:0.0})");
            Pointing.Press(ship, Pointing.At); Vessels.Remove(station); VesselPhysics.Tick(.1); Check(ship.HoldTo == 0 && ship.Sas && Pointing.Target == null, "the target gone: it holds the attitude it has"); Pointing.Press(ship, Pointing.Back); Pointing.Press(ship, Pointing.Back); Check(ship.HoldTo == 0 && ship.Pitch == 0, "the same button again: it lets go");
            // ---- the camera outside: the planet down, however the ship lies; or with the ship
            Pilot.Chase = true; Settings.SET.camship = 0; up = M.Nrm(ship.ToWorld(ship.CoM)); Pilot.Follow(); double level = M.Dot(P.gv, up); V3 nose = ship.DirToWorld(Pilot.PodFrame().y); Settings.SET.camship = 1; Pilot.Follow(); double with = M.Dot(P.gv, nose); Check(level > .9999 && with > .9999 && M.Dot(nose, up) < .9, $"the camera outside keeps the planet down (its up {Math.Acos(Math.Min(1, level)) * 57.3:0.0} degrees from the sky, the nose {Math.Acos(M.Dot(nose, up)) * 57.3:0} off it), or turns with the ship");
        }
        finally { TimeWarp.Level = warp; Settings.SET.camship = cam; Pilot.Chase = chase; Pilot.Steering = false; Pointing.Clear(); if (Pilot.Seated) Pilot.Leave(); Vessels.Clear(); WorldSave.ResetWorldState(); P.on = wasOn; P.ride = null; P.space = false; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
