namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>From the map straight to other bodies (Travel.Teleport): on foot and with the ship, to planets, moons, a giant, a star, another star's planet, and back to what was left.</summary>
    static void TeleportTest()
    {
        bool wasOn = P.on; string root = WorldSave.Root, dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_teleport_" + Environment.ProcessId); Travel.Headless = true; var pockets = (PlayerInventory.Hotbar.ToArray(), PlayerInventory.Main.ToArray()); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
        bool Go(PlanetDef d, bool ship) { Travel.Want(d, ship); bool ok = Travel.Check(); for (int i = 0; i < 20; i++) VesselPhysics.Tick(.1); return ok && World.Planet.Name == d.Name; }
        double Over() { V3 u = M.Nrm(P.p); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); return P.p.Len - World.R - TerrainGen.gH; }
        try
        {
            World.InitWorldData(300000, 1337, 3); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); if (Directory.Exists(dir)) Directory.Delete(dir, true); WorldSave.Home = WorldSave.Current = dir; WorldSave.CurrentName = "teleport"; WorldSave.HomeBody = "Earth"; var sun = Universe.Planets(1, Universe.Sun); PlanetDef D(string n) => sun.First(q => q.Name == n); var moon = Universe.Moons(D("Earth")).First(q => q.Name == "Moon");
            var ship = TripShip(100000, 300000); int id = ship.Id, blocks = ship.Count; for (int i = 0; i < 20; i++) VesselPhysics.Tick(.1); V3 left = ship.ToWorld(ship.CoM); double h0 = Orrery.Hours;
            // ---- alone, out of the seat of a ship in orbit: onto the Moon's ground, at the same moment
            bool ok = Go(moon, false); double over = Over(); Check(ok && !Pilot.Seated && P.on && !P.space && P.ride == null && Vessels.All.Count == 0 && over is > -2 and < 8 && Math.Abs(Orrery.Hours - h0) < 1, $"alone to the Moon: on its ground ({over:0.0} m over it), the ship left in its orbit");
            // ---- and back: the Earth one left, the ship still there
            ok = Go(D("Earth"), false); ship = Vessels.ById(id); over = Over(); Check(ok && World.SEEDV == 1337 && WorldSave.Current == dir && ship != null && ship.Count == blocks && Math.Abs(ship.ToWorld(ship.CoM).Len - left.Len) < 3000 && over is > -2 and < 8, $"back on the Earth one left, {over:0.0} m over its ground, the ship in its orbit");
            // ---- with the ship, standing still (asleep) as one on the ground: into a round orbit of Mars
            var (x, y, z) = VesselPhysics.Get(ship).Pod.Value; P.ride = null; Pilot.Sit(ship, x, y, z); ship.Asleep = true; double fuel = LaunchAutopilot.DvLeft(ship, true); ok = Go(D("Mars"), true); ship = Vessels.ById(id); var e = ship == null ? default : OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); bool gone = !File.Exists(Path.Combine(dir, "vessels", $"v.{id}.bin"));
            Check(ok && ship != null && Pilot.V == ship && ship.Count == blocks && e.Ecc < .01 && Math.Abs(e.PeriAlt - MoonPilot.Usual(World.Planet)) < 2000 && gone && Math.Abs(LaunchAutopilot.DvLeft(ship, true) - fuel) < fuel * .02, $"with the ship to Mars: in an orbit {e.PeriAlt / 1000:0} x {e.ApoAlt / 1000:0} km up, its pilot aboard, no longer on Earth");
            ship.Vel = ship.Vel * .5; Travel.Want(World.Planet, true); Travel.Check(); e = OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); Check(World.Planet.Name == "Mars" && e.Ecc < .01 && Vessels.All.Count == 1, $"round the body it is at: back into a round orbit ({e.PeriAlt / 1000:0} x {e.ApoAlt / 1000:0} km)");
            // ---- another star's planet, the star itself, a giant
            var far = Universe.MostHabitable(1, 17) ?? Universe.Planets(1, 17).First(q => !q.NoGround); ok = Go(far, true); ship = Vessels.ById(id); e = ship == null ? default : OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); Check(ok && ship != null && Pilot.V == ship && ship.Count == blocks && e.Ecc < .01 && Orrery.Sun.Name == "Star 1-17", $"with the ship to {far.Name}, a planet of another star: {e.PeriAlt / 1000:0} x {e.ApoAlt / 1000:0} km up");
            var star = PlanetDef.OfStar(new PlanetDef { Star = far.Star }, new(1, 17, 0)); ok = Go(star, true); ship = Vessels.ById(id); e = ship == null ? default : OrbitPlan.Of(ship.ToWorld(ship.CoM), Turning.Seen(ship)); Check(ok && Orrery.AtStar && ship != null && e.Ecc < .01 && Travel.Moons.Any(q => q.Def.Name == far.Name), $"to its star: an orbit {(e.PeriAlt + World.R) / World.R:0} star radii wide, its planets round it");
            ok = Go(D("Jupiter"), false); double r = P.p.Len / World.R; for (int i = 0; i < 100; i++) { VesselPhysics.Tick(.1); PlayerPhysics.SpaceTick(.1, 0, 0, false, false); } Check(ok && P.space && World.Void && r > 1.05 && P.p.Len > World.R && Math.Abs(Turning.Seen(P.p, P.vel).Len / Math.Sqrt(PlanetBody.Mu / P.p.Len) - 1) < .02, $"alone to Jupiter: floating in an orbit, {r:0.00} of its radii from its middle");
            // ---- moons too small to orbit: a loose one, alone and with a ship
            var rock = Universe.Find("414:0:3:1", out _); ok = Go(rock, false); Check(ok && World.Rock && P.space && P.p.Len > World.Moon.Far(P.p) - 2 && P.p.Len < World.Moon.Most + 20, $"alone to a loose moon: floating {P.p.Len - World.Moon.Far(P.p):0.0} m over its ground");
            ok = Go(star, false); ship = Vessels.ById(id); if (ship != null) { (x, y, z) = VesselPhysics.Get(ship).Pod.Value; P.ride = null; P.space = false; Pilot.Sit(ship, x, y, z); ok &= Go(rock, true); ship = Vessels.ById(id); } double off = ship == null ? 0 : ship.ToWorld(ship.CoM).Len; Check(ok && ship != null && Pilot.V == ship && ship.Count == blocks && ship.Vel.Len < 2 && off > World.Moon.Most + ship.BoundsRadius && off < 600, $"and with the ship, fetched from the star it was left at: {off:0} m from its middle, {ship?.Vel.Len:0.00} m/s");
            // ---- to the black hole in a universe's middle: round it, near enough to see it, no faster than one can look
            {
                Universe.Rules = 2; var mid = PlanetDef.OfStar(new PlanetDef { Star = Universe.StarOf(1, Universe.Middle) }, new(1, Universe.Middle, 0)); ok = Go(mid, true); ship = Vessels.ById(id); V3 c0 = ship?.ToWorld(ship.CoM) ?? new(); e = ship == null ? default : OrbitPlan.Of(c0, Turning.Seen(ship)); double radii = c0.Len / World.R, period = 2 * Math.PI * Math.Sqrt(Math.Pow(c0.Len, 3) / PlanetBody.Mu); for (int i = 0; i < 200; i++) VesselPhysics.Tick(.1); double held = ship == null ? 9 : Math.Abs(ship.ToWorld(ship.CoM).Len / c0.Len - 1);
                Check(ok && Orrery.AtStar && ship != null && Pilot.V == ship && ship.Count == blocks && e.Ecc < .01 && radii is > 10 and < 100 && period > 290 && held < .001 && Math.Abs(World.R - 2.9532 * mid.Star.Mass * 1000 / mid.Scale) < 2, $"with the ship to {mid.Name}: a black hole of {mid.Star.Mass / 1e6:0.0} million Suns, {World.R / 1000:N0} km of radius here; round it {radii:0} radii out, once in {period / 60:0} minutes, held to {held:0.0e0}");
                Universe.Rules = 1;
            }
            ok = Go(D("Earth"), false); Check(ok && World.SEEDV == 1337 && WorldSave.Current == dir && !Pilot.Seated && Over() is > -2 and < 8, "and home, to the Earth one began on");
        }
        finally
        {
            pockets.Item1.CopyTo(PlayerInventory.Hotbar, 0); pockets.Item2.CopyTo(PlayerInventory.Main, 0); if (Pilot.Seated) Pilot.Leave(); MoonPilot.Abort(); Travel.Headless = false; WorldSave.ResetWorldState(); GasRooms.Reset(); WorldSave.Current = WorldSave.Home = null; WorldSave.Root = root; P.on = wasOn; P.ride = null; P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; try { Directory.Delete(dir, true); } catch { }
        }
    }
}
