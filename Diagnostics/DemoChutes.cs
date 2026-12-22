namespace CubePlanet;

/// <summary>
/// --demochutes NAME [BODY] [drop]: a small rocket that comes back under parachutes (VESSELS.md section 68), standing on open ground, the player in its
/// pod. Z and Space: it lifts off; X: engines off; Space: the capsule leaves the rocket; O: its braking parachute, O again: the three big ones.
/// drop: the capsule alone, falling, 3 km up (to look at its parachutes).
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The capsule (3 x 3 x 4: heavy hull at the bottom, the pod in the middle, a braking parachute on top with three big ones round it) on a
    /// decoupler on a stage of three hydrogen engines and 27 tanks; its cell (0, 0, 0) at pos, upright along ey. Asleep. alone: only the capsule.</summary>
    internal static Vessel BuildCapsuleRocket(string name, V3 pos, V3 ex, V3 ey, V3 ez, bool alone)
    {
        var v = new Vessel { Name = name, Sas = true, Asleep = true, Ex = ex, Ey = ey, Ez = ez, Pos = pos }; void P(int x, int y, int z, string n, string facing = null) => SelfTest.PutPart(v, x, y, z, Id(n), facing); int b = 0;
        if (!alone)
        {
            foreach (var (x, z) in new[] { (0, 0), (1, 0), (-1, 0) }) P(x, 0, z, "rocket_engine", "down");
            foreach (var (x, z) in new[] { (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) }) P(x, 0, z, "reaction_wheel");
            for (int y = 1; y <= 3; y++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) P(x, y, z, x == 0 && z == 0 || y == 2 && Math.Abs(x) + Math.Abs(z) == 1 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank");
            P(0, 4, 0, "decoupler", "up"); b = 5;
        }
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
            {
                bool cross = x * z == 0; P(x, b, z, cross ? "pressure_hull" : "hull_skin"); P(x, b + 1, z, x == 0 && z == 0 ? "command_pod" : cross ? "reaction_wheel" : "hull_skin"); P(x, b + 2, z, "hull_skin");
            }
        P(0, b + 3, 0, "drogue_parachute", "up"); foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1) }) P(x, b + 3, z, "parachute", "up"); P(0, b + 3, -1, "pressure_hull"); // (a weight against the third: it hangs straight)
        return v;
    }

    /// <summary>Is there land all round a place, 1 to 4 km off (a capsule drifts before it comes down).</summary>
    static bool Inland(V3 top)
    {
        V3 u = M.Nrm(top), e = M.Nrm(M.Cross(new V3(0, 1, 0), u)), n = M.Cross(u, e);
        for (int r = 1000; r <= 4000; r += 1000) for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6; if (LandingSite.Ground(M.Nrm(top + (e * Math.Cos(a) + n * Math.Sin(a)) * r)).water) return false; }
        return true;
    }

    public static int RunChutesWorld(string name, string body, bool drop)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOCHUTES a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(body, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false;
        LandingSite.Spot spot = null; for (int i = 0; i < 400; i++) { spot = LandingSite.Find(.1 + .013 * (i % 50), i * .37); if (spot.Ok && spot.Rough < 1 && spot.Alt > 3 && Inland(spot.Top)) break; } V3 top = spot.Top, ey = M.Nrm(top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))), ez = M.Cross(ex, ey);
        var v = BuildCapsuleRocket(drop ? "Capsule" : "Capsule Rocket", top + ey * (drop ? 3000 : .02) - (ex + ez) * .5, ex, ey, ez, drop); Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v);
        if (drop) { v.Asleep = false; v.Vel = ey * -90 + ex * 6; } else { v.Asleep = false; for (int i = 0; i < 600 && !v.Asleep; i++) VesselPhysics.Tick(.05); }
        var pod = VesselPhysics.Get(v).Pod.Value; P.on = true; P.fly = P.space = false; P.ride = null; C.f = ez * -1; C.u = ey; Camera.CamUpdate(0); Pilot.Sit(v, pod.x, pod.y, pod.z);
        double lean = Math.Acos(Math.Clamp(M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))), -1, 1)) * 180 / Math.PI; var c = drop ? v : BuildCapsuleRocket("", new V3(), ex, ey, ez, true); c.RefreshContents();
        Console.WriteLine($"DEMOCHUTES saved '{name}' on {World.Planet.Name}: {v.Mass / 1000:0.0} t, leaning {lean:0.0} degrees; {LaunchAutopilot.DvLeft(v):0} m/s in its tanks; at lat {spot.Lat * 180 / Math.PI:0.0}, lon {spot.Lon * 180 / Math.PI:0.0}, {spot.Alt:0} m, {spot.Biome}; the capsule ({c.Mass / 1000:0.0} t) lands at {Parachutes.LandingSpeed(c.Mass, VesselPhysics.Get(c).Chutes.Sum(q => q.D.CdA), top):0.0} m/s");
        Sky.SetSun(Math.PI / 2 - spot.Lon - .7); WorldSave.SaveTo(folder, name); return 0; // (mid-morning there)
    }
}
