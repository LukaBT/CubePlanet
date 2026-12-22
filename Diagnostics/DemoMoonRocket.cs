namespace CubePlanet;

/// <summary>
/// Rockets for crews in a Command Pod (VESSELS.md section 71), built of hull frames and ordinary blocks. The Moon Rocket flies as Apollo did, from the bottom:
/// <list type="bullet">
/// <item>the first stage: four methane engines under a round tank for oxygen and methane;</item>
/// <item>the second: four hydrogen engines, its tanks, and over them a tube with the lander standing in it, held by two decouplers;</item>
/// <item>the command ship, on the tube's rim: two vacuum engines, tanks, thrusters on four sides, and on nine decouplers the Command Pod with a docking hatch and parachutes on top.</item>
/// </list>
/// In orbit the command ship lets go, turns round, docks with the lander's top and pulls it out of the tube; both go to the Moon; the lander goes down with two and comes back up without its lower half; the
/// command ship goes home and only the pod comes down. The Crew Rocket is the same without a lander, narrower: into orbit and back.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>The first cell over a rocket's hull, where its command ship starts, and its pod's lowest middle cell.</summary>
    internal readonly record struct CrewRocket(Vessel V, int Rim, (int x, int y, int z) Pod, (int x, int y, int z) Lander);
    static readonly (int x, int z)[] Four = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>A lander, its engine's cell at (0, y, 0): below, tanks round the engine with four folded legs; on four decouplers the part that comes back: its own engine and tanks, thrusters, the cabin with a docking hatch on top.
    /// 8 m tall; its cabin's lowest middle cell.</summary>
    internal static (int x, int y, int z) PutLander(Vessel v, int y)
    {
        void P(int x, int yy, int z, string n, string facing = null) => SelfTest.PutPart(v, x, yy, z, Id(n), facing);
        P(0, y, 0, "vacuum_engine", "down"); foreach (var (x, z) in Four) { P(x, y, z, x != 0 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank"); P(2 * x, y, 2 * z, "landing_leg_light", "down"); }
        foreach (var (x, z) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) }) { P(x, y, z, "liquid_hydrogen_tank"); P(x, y + 2, z, "liquid_hydrogen_tank"); }
        foreach (var (x, z) in Four) { P(x, y + 1, z, "decoupler", "up"); P(x, y + 2, z, x != 0 ? "liquid_oxygen_tank" : "reaction_wheel"); }
        P(0, y + 2, 0, "vacuum_engine", "down");
        foreach (int s in new[] { 1, -1 })
        {
            P(2 * s, y + 2, 0, "rcs_thruster", s > 0 ? "east" : "west"); P(s, y + 2, 2, "rcs_thruster", "south"); P(s, y + 2, -2, "rcs_thruster", "north");
            P(2 * s, y + 2, s, "rcs_thruster", "up"); P(2 * s, y + 2, -s, "rcs_thruster", "down");
        }
        SelfTest.PutCabin(v, 0, y + 3, 0, "lander_cabin"); P(0, y + 7, 0, "docking_hatch_1", "up");
        Fill(v, y, y, 1, .75); return (0, y + 3, 0);
    }
    /// <summary>The tanks of layers ya .. yb so full.</summary>
    static void Fill(Vessel v, int ya, int yb, double hydrogen, double oxygen)
    {
        foreach (var (x, y, z, id, _) in v.Cells().ToList()) if (y >= ya && y <= yb && DEFS[id]?.Vessel?.Tank is { } t) v.Entity(x, y, z)?.SetNum("fill", t.Capacity * (t.Propellant == "liquid_oxygen" ? oxygen : hydrogen));
    }

    /// <summary>A command ship whose lowest layer is at y, on the rim of a hull `wide` cells out from its middle: a floor with two vacuum engines and the decouplers that hold it down, two layers of tanks, thrusters on
    /// four sides, nine decouplers, the Command Pod, and on that a docking hatch, a braking parachute and three big ones. Its pod's lowest middle cell.</summary>
    static (int x, int y, int z) PutCommandShip(Vessel v, int y, int wide, bool hollow)
    {
        void P(int x, int yy, int z, string n, string facing = null) => SelfTest.PutPart(v, x, yy, z, Id(n), facing); double r2 = (wide + .3) * (wide + .3);
        for (int x = -wide; x <= wide; x++) for (int z = -wide; z <= wide; z++)
            {
                if (x * x + z * z > r2 || hollow && x == 0 && z == 0) continue; // (over the lander's hatch: open)
                if (z == 0 && Math.Abs(x) == 1) P(x, y, z, "vacuum_engine", "down"); else if (x == 0 && Math.Abs(z) == (hollow ? 1 : 0)) P(x, y, z, "decoupler", "down"); else P(x, y, z, Math.Abs(x) == 1 && Math.Abs(z) == 1 ? "reaction_wheel" : "hull_skin");
            }
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++)
            {
                int q = x * x + z * z; if (q > 5) continue; P(x, y + 1, z, q <= 1 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank");
                P(x, y + 2, z, q > 2 ? "hull_skin" : z == 0 ? "liquid_oxygen_tank" : "liquid_hydrogen_tank"); if (q <= 2) P(x, y + 3, z, "decoupler", "up");
            }
        foreach (var (dx, dz, f) in new[] { (1, 0, "east"), (-1, 0, "west"), (0, 1, "south"), (0, -1, "north") })
        { P(3 * dx, y + 1, 3 * dz, "rcs_thruster", f); P(3 * dx + dz, y + 1, 3 * dz + dx, "rcs_thruster", "up"); P(3 * dx - dz, y + 1, 3 * dz - dx, "rcs_thruster", "down"); }
        SelfTest.PutCabin(v, 0, y + 4, 0, "crew_capsule"); P(0, y + 8, 0, "docking_hatch_1", "up"); P(0, y + 8, -1, "drogue_parachute", "up"); foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1) }) P(x, y + 8, z, "parachute", "up");
        Fill(v, y, y + 2, .9, .9); return (0, y + 4, 0);
    }

    /// <summary>The Moon Rocket (lander) or the Crew Rocket (none), its lowest cell (0, 0, 0) at pos, upright along ey, asleep; full. Null and why.</summary>
    internal static CrewRocket? BuildCrewRocket(bool lander, V3 pos, V3 ex, V3 ey, V3 ez, out string report)
    {
        report = null; var v = new Vessel { Name = lander ? "Moon Rocket" : "Crew Rocket", Sas = true, Asleep = true, Ex = ex, Ey = ey, Ez = ez, Pos = pos }; void P(int x, int y, int z, string n, string facing = null) => SelfTest.PutPart(v, x, y, z, Id(n), facing);
        // the hull's levels: the first stage's tanks, the bay with the second's engines, its oxygen, its hydrogen, the tube
        int s1 = lander ? 7 : 8, split = HullFrameBehavior.BestSplit(s1), bay = s1 + 1, ox = bay + 1, hy = ox + 1, top = hy + 2, end = lander ? top + 11 : top + 1, wide = lander ? 3 : 2, y0 = 2;
        P(0, 1, 0, "hull_frame"); var fe = v.Entity(0, 1, 0); var beh = (HullFrameBehavior)BEH[Id("hull_frame")]; fe.SetNum("diameter", wide * 2 + 1); fe.SetNum("length", end); fe.SetNum("nose", 0); fe.SetNum("open_top", 1);
        foreach (var (lv, mk) in new[] { (split, 2), (s1, 2), (bay, 1), (ox, 2), (hy, 2), (top, 2) }) { fe.SetNum("level", lv); beh.UiSet(fe, "mark", mk); } if (lander) { fe.SetNum("level", top + 1); beh.UiSet(fe, "mark", 1); }
        int reach = lander ? 2 : 1; foreach (var (x, z) in Four) { P(reach * x, 0, reach * z, "methane_engine", "down"); for (int k = 1; k <= reach; k++) P(k * x, 1, k * z, "liquid_pipe"); }
        Vessels.Add(v); beh.UiSet(fe, "build", 1); for (int i = 0; i < 4000 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1); var pl = HullFrameBehavior.PlanOf(fe); if (pl.Why != null) { report = "the hull frame: " + pl.Why; Vessels.Remove(v); return null; }
        // the second stage's engines in their bay, over the decoupler that cuts the hull; nothing of the frame's in the tube
        v.Set(0, y0 + s1, 0, 0); P(0, y0 + s1, 0, "decoupler", "up"); foreach (var c in v.Cells().Where(q => !v.InRing(q.x) && (q.y == y0 + bay || q.y > y0 + top)).ToList()) v.Set(c.x, c.y, c.z, 0);
        P(0, y0 + bay, 0, "liquid_pipe"); foreach (var (x, z) in Four) P(x, y0 + bay, z, "rocket_engine", "down"); foreach (var (x, z) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) }) P(x, y0 + bay, z, "reaction_wheel");
        v.Entity(0, y0 + hy, 0)?.SetNum("prop", 0); // (hydrogen, not methane)
        (int, int, int) cabin = default; if (lander) { P(1, y0 + top + 1, 0, "decoupler", "up"); P(-1, y0 + top + 1, 0, "decoupler", "up"); cabin = PutLander(v, y0 + top + 2); }
        int rim = y0 + end; var pod = PutCommandShip(v, rim, wide, lander);
        // full tanks
        var ports = v.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => (q.x, q.y, q.z)).OrderBy(q => q.y).ToList(); string loads = "";
        foreach (var (x, y, z) in ports)
        {
            var e = v.Entity(x, y, z); if (y == y0 + s1 || y == y0 + bay) continue; GasRooms.Form(v.At(x, y, z)); BEH[Id("tank_port")].UiSet(e, "fill", 1); var room = TankPortBehavior.Tank(v.At(x, y, z)); if (room == null || room.Holds == 0) { report = $"the tank at {y - y0} m did not fill"; Vessels.Remove(v); return null; }
            loads += $"{TankPortBehavior.Prop(e).Replace("liquid_", "")} {TankPortBehavior.Kg(room) / 1000:0.0} t, ";
        }
        TankPortBehavior.Lumps(v, ports); v.RefreshContents(); VesselPhysics.WeighTanks(v); var inf = VesselPhysics.Get(v); double lift = inf.Main.Where(e => e.Y < y0).Sum(e => e.D.Thrust(1.01325));
        report = $"{v.Name}: {v.Count} blocks, {v.MaxY + 1} m, {v.Mass / 1000:0.0} t, thrust to weight {lift / v.Mass / PlanetBody.G0:0.00}; {loads}{inf.Decouplers.Count} decouplers"; return new CrewRocket(v, rim, pod, cabin);
    }

    /// <summary>A flight with no window: everything the autopilots do from one step to the next, each step's cost.</summary>
    internal sealed class Mission
    {
        public Vessel Ship; public string Tag = "MISSION"; public double Most = 1666; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); double hours = Orrery.Hours;
        static bool Busy => MoonPilot.V != null && !MoonPilot.Holding || OrbitAutopilot.V != null || AirlessPilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null || DockAutopilot.V != null || CapsuleReturn.V != null || VesselDocking.Assist != null;
        /// <summary>What was said, of all the flights; Loud: also written out.</summary>
        public static readonly List<string> Story = new(); public static bool Loud = true;
        static void Tell(string s) { Story.Add(s); if (Loud) Console.WriteLine(s); }
        /// <summary>The ship is where its pilot sits.</summary>
        void Follow() { if (Pilot.Seated) Ship = Pilot.V; }
        public void Say(string what)
        {
            Follow(); VesselPhysics.WeighTanks(Ship); double days = (Orrery.Hours - hours) / Orrery.HoursPerSecond / 3600; bool down = OrbitAutopilot.OnGround(Ship); var e = Orb(Ship);
            Tell($"{Tag} {clock.Elapsed.TotalSeconds,4:0} s  {what}: {Ship.Name} at {World.Planet.Name}, {(down ? $"on the ground, leaning {Lean(Ship):0.0} degrees" : $"{e.PeriAlt / 1000:0.0} x {e.ApoAlt / 1000:0.0} km")}, {Ship.Mass / 1000:0.0} t, {LaunchAutopilot.DvLeft(Ship, true):0} m/s left, {Vessels.All.Count} vessels, hour {days:0.0}");
        }
        /// <summary>Its orbit, as the stars see it (a turning ground does not).</summary>
        public static OrbitPlan.Elements Orb(Vessel v) => Turning.Stars(() => OrbitPlan.Of(v.ToWorld(v.CoM), v.Vel));
        public static double Lean(Vessel v) => Math.Acos(Math.Clamp(M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))), -1, 1)) * 180 / Math.PI;
        /// <summary>Until nothing flies it any more, or done, or so many seconds.</summary>
        public void Fly(double limit, Func<bool> done = null)
        {
            double t = 0; int[] seen = new int[7]; bool loud = Environment.GetEnvironmentVariable("MISSION_LOG") == "1";
            void Log(int i, List<string> l) { if (l.Count < seen[i]) seen[i] = 0; for (; seen[i] < l.Count; seen[i]++) if (loud) Console.WriteLine($"{Tag}        {l[seen[i]]}"); }
            while (t < limit && Busy && !(done?.Invoke() ?? false))
            {
                Follow(); bool low = AirlessPilot.V != null || LandingAutopilot.V != null || LaunchAutopilot.V != null || VesselDocking.Assist != null; Sky.Pass(0, Sky.Out(Ship.ToWorld(Ship.CoM).Len));
                double dt = low ? .5 : Math.Clamp(Math.Min(Math.Min(MoonPilot.MaxDt, OrbitAutopilot.MaxDt), Math.Min(Math.Min(DockAutopilot.MaxDt, AirlessPilot.MaxDt), CapsuleReturn.MaxDt)), .1, Most); VesselPhysics.Tick(dt); t += dt; Travel.Check();
                Log(0, LaunchAutopilot.Log); Log(1, OrbitAutopilot.Log); Log(2, MoonPilot.Log); Log(3, DockAutopilot.Log); Log(4, AirlessPilot.Log); Log(5, LandingAutopilot.Log); Log(6, CapsuleReturn.Log);
            }
            Follow();
        }
        public void Wait(double s, double dt = .1) { for (double t = 0; t < s; t += dt) VesselPhysics.Tick(dt); Follow(); }
        /// <summary>The pilot over into another cabin's seat.</summary>
        public void Board(Vessel v, string cabin)
        {
            int id = Id(cabin); var c = v.Cells().First(q => q.id == id); var s = CubePlanet.Cabin.Seat(v.At(c.x, c.y, c.z)); Pilot.Leave(); Pilot.Sit(v, s.X, s.Y, s.Z); Ship = v;
        }
        public static Vessel With(string block) { int id = Id(block); return Vessels.All.FirstOrDefault(v => v.Cells().Any(c => c.id == id)); }
        public static bool Has(Vessel v, string block) { int id = Id(block); return v.Cells().Any(c => c.id == id); }
        public bool Bad(string why) { Tell($"{Tag} {clock.Elapsed.TotalSeconds,4:0} s  STOPPED: {why} (launch {LaunchAutopilot.State}; orbit {OrbitAutopilot.State}; docking {DockAutopilot.State}; moon {MoonPilot.State}; airless {AirlessPilot.State}; assist {VesselDocking.AssistState})"); return false; }
    }

    /// <summary>--moonmission: the Moon Rocket flown there and back by its autopilots, no window, nothing saved.</summary>
    static LandingSite.Spot padSpot; // (the same pad for every flight of one run)
    public static int RunMoonMission(bool lander = true)
    {
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; Reentry.Mult = Program.Heat >= 0 ? Program.Heat : Reentry.LifeSize; Vessels.Clear(); P.on = false; Travel.Headless = true; WorldSave.Current = WorldSave.Home = null;
        var sw = System.Diagnostics.Stopwatch.StartNew(); int tries = 0; LandingSite.Spot spot = padSpot; for (; spot == null || tries < 400 && !(spot.Ok && spot.Rough < 1 && spot.Alt > 3); tries++) spot = LandingSite.Find(.05 + .003 * (tries % 50), tries * .37); padSpot = spot; if (Mission.Loud) Console.WriteLine($"MISSION a pad after {tries} places, {sw.Elapsed.TotalSeconds:0.0} s"); V3 top = spot.Top, ey = M.Nrm(top), ex = M.Nrm(M.Cross(ey, new V3(0, 0, 1))), ez = M.Cross(ex, ey);
        var b = BuildCrewRocket(lander, top + ey * .02 - (ex + ez) * .5, ex, ey, ez, out string rep); if (Mission.Loud) Console.WriteLine("MISSION " + rep); if (b is not { } r) return 1; var m = new Mission { Ship = r.V }; P.on = true; P.fly = P.space = false; P.ride = null; P.p = top + ey * 2 + ex * 8; r.V.Asleep = false; m.Wait(5); m.Board(r.V, "crew_capsule");
        return (lander ? Moon(m) : Orbit(m)) ? 0 : 1;
    }
    /// <summary>The Crew Rocket's flight: into orbit, round once, and home.</summary>
    static bool Orbit(Mission m)
    {
        m.Say("on the pad"); if (!LaunchAutopilot.StartToOrbit(m.Ship, new OrbitPlan.Goal { Peri = 100000, Apo = 100000 }, out string why)) return m.Bad("launch: " + why); m.Fly(6000); m.Say("after the launch"); if (OrbitAutopilot.OnGround(m.Ship) || Mission.Orb(m.Ship).PeriAlt < 60000) return m.Bad("no orbit");
        if (Mission.Has(m.Ship, "rocket_engine")) { string s = VesselSplit.Drop(m.Ship); m.Wait(5); m.Say("the command ship alone (" + s + ")"); } return Home(m);
    }
    static bool Home(Mission m)
    {
        if (!CapsuleReturn.Start(m.Ship, out string why)) return m.Bad("down: " + why); m.Fly(40000); m.Wait(10); m.Say("home (" + CapsuleReturn.Log.LastOrDefault(l => l.Contains("km from"))?[11..] + ")"); return OrbitAutopilot.OnGround(m.Ship) && Mission.Has(m.Ship, "crew_capsule") && CapsuleReturn.Phase == CapsuleReturn.Done;
    }
    /// <summary>The two decouplers under the lander, on the floor of its tube.</summary>
    internal static void LetLanderGo(Vessel v)
    {
        int plate = Plate(); VesselSplit.Fire(v, VesselPhysics.Get(v).Decouplers.Where(d => v.Get(d.X - (int)Math.Round(d.North.X), d.Y - (int)Math.Round(d.North.Y), d.Z - (int)Math.Round(d.North.Z)) == plate).ToList());
    }
    static bool Moon(Mission m)
    {
        string why; if (Environment.GetEnvironmentVariable("MISSION_HOME") == "1")
        {   // (only the way home: the command ship put into the orbit)
            V3 c = M.Nrm(m.Ship.ToWorld(m.Ship.CoM)); VesselSplit.Drop(m.Ship); VesselSplit.Drop(m.Ship); foreach (var o in Vessels.All.Where(o => o != m.Ship).ToList()) Vessels.Remove(o); m.Ship.Pos += c * 90000; V3 ax = M.Nrm(M.Cross(c, new V3(.2, 1, 0))); m.Ship.Vel = Turning.Against(m.Ship.ToWorld(m.Ship.CoM), M.Cross(ax, c) * Math.Sqrt(PlanetBody.Mu / (World.R + 90000))); m.Ship.AngVel = new V3(); m.Wait(2); m.Say("put into orbit");
            return Home(m);
        }
        m.Say("on the pad"); if (!LaunchAutopilot.StartToOrbit(m.Ship, new OrbitPlan.Goal { Peri = 100000, Apo = 100000 }, out why)) return m.Bad("launch: " + why); m.Fly(6000); m.Say("after the launch"); if (OrbitAutopilot.OnGround(m.Ship) || Mission.Orb(m.Ship).PeriAlt < 60000) return m.Bad("no orbit");
        // the command ship out, round, and onto the lander's top
        string s = VesselSplit.Drop(m.Ship); m.Wait(5); m.Say("the command ship alone (" + s + ")"); var stack = Mission.With("lander_cabin"); if (stack == null || stack == m.Ship) return m.Bad("the lander did not stay behind");
        var port = DockAutopilot.Free(stack, 1).FirstOrDefault(); if (port == null) return m.Bad("the lander has no free hatch"); if (!DockAutopilot.Start(m.Ship, stack, (port.X, port.Y, port.Z), out why)) return m.Bad("docking: " + why);
        m.Fly(20000); m.Say("docked"); if (!Mission.Has(m.Ship, "lander_cabin")) return m.Bad("not docked");
        // the lander let go of its tube, which is left behind
        var joints = FlightData.Make(m.Ship, (Pilot.PX, Pilot.PY, Pilot.PZ), true).Joints(); if (Environment.GetEnvironmentVariable("MISSION_LOG") == "1") foreach (var q in joints) Console.WriteLine($"MISSION        decouplers {q.Cells.Count}, {(q.Far ? "far" : "own")}: {q.A} | {q.B}");
        var hold = joints.FirstOrDefault(q => q.Far && (q.A + q.B).Contains("THE REST OF IT") && (q.A + q.B).Contains("VACUUM ENGINE")); if (hold == null) return m.Bad("the engines page does not list what holds the lander"); VesselSplit.Fire(m.Ship, hold.Cells); m.Wait(60); m.Say("the lander out of its tube"); if (Mission.Has(m.Ship, "rocket_engine") || !Mission.Has(m.Ship, "lander_cabin")) return m.Bad("the lander did not come out");
        // to the Moon
        var moon = Travel.Moons.First(); if (!MoonPilot.Start(m.Ship, moon, MoonPilot.Usual(moon.Def), out why)) return m.Bad("to the Moon: " + why); m.Fly(3e6); m.Wait(6); m.Say("round the Moon"); if (!World.Planet.IsMoon) return m.Bad("not at the Moon");
        // two down in the lander
        m.Board(m.Ship, "lander_cabin"); int n = VesselDocking.Undock(m.Ship); m.Wait(5); m.Say($"undocked ({n})"); var mother = Mission.With("crew_capsule"); if (mother == null || mother == m.Ship) return m.Bad("not undocked: " + VesselDocking.UndockRefused); mother.Name = "Command Ship"; m.Ship.Name = "Lander";
        LandingSite.Spot spot = null; for (int i = 0; i < 400 && spot is not { Ok: true }; i++) { V3 under = Turning.Stars(() => Turning.ToGround(M.Rot(M.Nrm(m.Ship.ToWorld(m.Ship.CoM)), OrbitPlan.Of(m.Ship.ToWorld(m.Ship.CoM), m.Ship.Vel).Normal, 1.5 + i * .012))); spot = LandingSite.Find(OrbitPlan.Lat(under), OrbitPlan.Lon(under)); }
        var can = LandingSite.Look(m.Ship, spot, LaunchAutopilot.DvLeft(m.Ship, true)); if (!can.Ok || !OrbitAutopilot.Start(m.Ship, can.Goal, out why, spot.Top) && AirlessPilot.V == null) return m.Bad("the landing: " + can.Why + " " + why); m.Fly(100000); m.Wait(20);
        V3 now = m.Ship.ToWorld(m.Ship.CoM); m.Say($"down on the Moon, {(M.Nrm(now) - M.Nrm(spot.Top)).Len * World.R:0.0} m from the place"); if (!OrbitAutopilot.OnGround(m.Ship) || Mission.Lean(m.Ship) > 12) return m.Bad("not standing");
        // back up without the lower half, and docked
        s = VesselSplit.Drop(m.Ship); m.Wait(1); m.Say("the lower half stays (" + s + ")"); port = DockAutopilot.Free(mother, 1).FirstOrDefault(); if (port == null) return m.Bad("the command ship has no free hatch"); if (!DockAutopilot.Start(m.Ship, mother, (port.X, port.Y, port.Z), out why)) return m.Bad("back up: " + why);
        m.Fly(200000); m.Say("docked again"); if (!Mission.Has(m.Ship, "crew_capsule")) return m.Bad("not docked with the command ship");
        // home in the command ship, the lander left at the Moon; down under parachutes
        m.Board(m.Ship, "crew_capsule"); VesselDocking.Undock(m.Ship); m.Wait(5); m.Say("all in the command ship"); if (!MoonPilot.Start(m.Ship, null, 90000, out why)) return m.Bad("home: " + why); m.Fly(3e6); m.Wait(6); m.Say("round Earth again"); if (World.Planet.IsMoon) return m.Bad("still at the Moon");
        return Home(m);
    }
}
