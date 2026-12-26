namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>What drives a vessel burns by the vessel's time: ten times the flight in time warp costs ten times the fuel (or battery), whatever turns it.</summary>
    static void WarpFuelTest()
    {
        bool wasOn = P.on; try
        {
            P.on = false; LeaveLand(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); V3 up = M.Nrm(new V3(.3, .5, .8)), ez = M.Nrm(M.Cross(new V3(0, 1, 0), up)); int bat = GameAssets.BlockReg.Id("battery");
            double Fuel(Vessel v) => VesselPhysics.Get(v).Tanks.Sum(t => v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0); double Charge(Vessel v) => v.Cells().Where(c => c.id == bat).Sum(c => v.Entity(c.x, c.y, c.z).Num("energy"));
            foreach (var (name, build, alt, fast, thr) in new (string, Func<Vessel>, double, double, double)[] { ("Helicopter", () => BuildHeli("Helicopter"), 2000, 0, .5), ("Jet", () => BuildJetOnWheels("Jet"), 4000, 90, .7), ("Motorboat's propellers", () => DemoWorld.BuildMotorboat("Boat"), 3000, 0, 1), ("Hot Air Balloon", () => DemoWorld.BuildHotAirBalloon("Balloon"), 1500, 0, 0) })
            {
                var used = new List<double>(); foreach (double warp in new[] { 1.0, 10.0 })
                {
                    Vessels.Clear(); GasRooms.Reset(); TimeWarp.Reset(); var v = build(); V3 at = up * (World.R + alt); if (name.Contains("Balloon")) DemoWorld.Afloat(v, at, M.Cross(up, ez), up, ez, out _); else { v.Ex = M.Cross(up, ez); v.Ey = up; v.Ez = ez; v.Pos = at; Vessels.Add(v); v.RefreshContents(); } v.Asleep = false; v.Sas = true; v.Vel = ez * -fast; EnergyNet.Changed(); foreach (var c in v.Cells().Where(c => c.id == bat)) v.Entity(c.x, c.y, c.z).SetNum("energy", BatteryBehavior.Capacity);
                    if (name.Contains("Balloon")) { var b = VesselPhysics.Get(v).Balloons[0]; v.Entity(b.X, b.Y, b.Z).SetNum("hold", v.ToWorld(v.CoM).Len - World.R); } // (keeping its height: its burner on, now and then)
                    void Run(double flight) { for (double t = 0; t < flight - 1e-9; t += .1 * warp) { v.Throttle = thr; if (!name.Contains("Balloon")) v.Asleep = false; TimeWarp.Passed(.1, .1 * warp); BlockActions.Tick(.1); VesselPhysics.Tick(.1 * warp); } }
                    Run(10); double f0 = Fuel(v), c0 = Charge(v); Run(name.Contains("Balloon") ? 600 : 30); used.Add(Fuel(v) > 0 || f0 > 0 ? f0 - Fuel(v) : c0 - Charge(v));
                }
                Check(used[0] > 0 && Math.Abs(used[1] / used[0] - 1) < .2, $"{name}: {(name.Contains("Balloon") ? "ten minutes" : "half a minute")} of flight takes {used[0]:0.00} at 1x and {used[1]:0.00} at 10x ({(name.Contains("Moto") ? "E out of its batteries" : "kg of fuel")})");
            }
        }
        finally { P.on = wasOn; TimeWarp.Reset(); HomeAgain(); }
    }
}
