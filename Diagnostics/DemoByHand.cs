namespace CubePlanet;

/// <summary>
/// --byhand [NAME ...] : ready-made vessels built again block by block as a player builds them (<see cref="PlayerBuild"/>), on launch pad blocks and at a quay in the sea; what could not be built, what came out different.
/// </summary>
public static partial class DemoWorld
{
    /// <summary>A plan of each: its blocks as the ready-made one has them (not in the world), and whether it is built in the water: how many of its layers under the sea's top.</summary>
    static readonly (string name, Func<Vessel> plan, int under)[] HandPlans =
    {
        ("Car", () => SelfTest.BuildCar("Car"), -1), ("Helicopter", () => SelfTest.BuildHeli("Helicopter"), -1), ("Tandem Helicopter", () => SelfTest.BuildTandem("Tandem Helicopter"), -1), ("Jet", () => SelfTest.BuildJetOnWheels("Jet"), -1),
        ("Lander", () => Taken(p => SelfTest.BuildHopper("Lander", p, new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1))), -1), ("Capsule Rocket", () => Taken(p => BuildCapsuleRocket("Capsule Rocket", p, new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1), false)), -1),
        ("Booster Rocket", () => Taken(p => BuildBoosterRocket("Booster Rocket", 2, p, new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1))), -1), ("Returning Booster Rocket", () => Taken(p => BuildBoosterRocket("Returning Booster Rocket", 2, p, new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1), true)), -1),
        ("Locomotive", () => SelfTest.BuildLoco("Locomotive"), -1), ("Wagon", () => SelfTest.BuildWagon("Wagon"), -1), ("Hot Air Balloon", () => BuildHotAirBalloon("Hot Air Balloon"), -1), ("Airship", () => BuildAirship("Airship"), -1), ("Motorboat", () => BuildMotorboat("Motorboat"), 1), ("Submarine", () => SelfTest.BuildSub("Submarine", 1025), 3), ("Carrier", () => SelfTest.BuildCarrier("Carrier"), 3),
    };
    static Vessel Taken(Func<V3, Vessel> build) { bool on = P.on; P.on = false; var v = build(new V3(0, R + 5000, 0)); v.Asleep = true; if (!Vessels.All.Contains(v)) Vessels.Add(v); P.on = on; return v; }

    /// <summary>Open sea for it, deep off the quay, and the base: an apron of asphalt, a runway to the north of it.</summary>
    static bool HandSite()
    {
        V3 up0 = M.Nrm(new V3(C.x, C.y, C.z)), side = M.Nrm(M.Cross(up0, new V3(1, 0, 0)));
        for (int t = 0; t < 20000; t++)
        {
            V3 d = M.Rot(up0, M.Rot(side, up0, t * .7), t * .0004), g = d * (R + 40); int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b]; if (xx < 300 || zz < 1200 || xx > B.fc * 32 - 300 || zz > B.fc * 32 - 300) continue;
            bool Sea(int xa, int xb, int za, int zb, int step, double deep) { for (int x = xa; x <= xb; x += step) for (int z = za; z <= zb; z += step) { V3 q = Gp(B, ff, zz + z + .5, xx + x + .5, R); if (LandingSite.Ground(M.Nrm(q)).h > -deep) return false; } return true; }
            if (!Sea(-150, 60, -40, 80, 40, 3) || !Sea(-12, 12, -960, -40, 24, 3) || !Sea(60, 160, -60, 100, 30, 28)) continue; bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner); return true;
        }
        return false;
    }
    static bool Paved(int x, int z) => x >= -150 && x <= 60 && z >= -20 && z <= 70 || Math.Abs(x) <= 12 && z >= -920 && z < -20;

    /// <summary>What was not right with those built last (tests).</summary>
    internal static readonly List<string> HandFaults = new();
    public static int RunByHand(string[] names)
    {
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; EnergyRules.Mult = EnergyRules.Normal; Entities.DropsOn = false; HandFaults.Clear();
        Console.WriteLine("BYHAND machines that can keep nothing (no instance_state): " + string.Join(", ", Enumerable.Range(1, DEFS.Length - 1).Where(i => DEFS[i] is { } q && q.State.Entity.Count == 0 && (BEH[i] is IEnergyMachine or CabinBehavior || BEH[i]?.GetType().GetMethod("OnTick")?.DeclaringType is { } dt && dt != typeof(BlockBehavior) || q.UiId.Length > 0)).Select(i => DEFS[i].IdName)));
        if (!HandSite()) { Console.WriteLine("BYHAND no open sea for it"); return 1; } LoadSite(-70, 100, -40, 70, -40, 90); int asphalt = Id("asphalt"), pad = Id("launch_pad"), stone = Id("stone_bricks"), bad = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var (name, plan, under) in HandPlans)
        {
            if (names.Length > 0 && !names.Contains(name)) continue; Vessels.Clear(); GasRooms.Reset(); var v = plan(); int w = v.MaxX - v.MinX + 1, l = v.MaxZ - v.MinZ + 1, x1 = under < 0 ? -w / 2 : 62, z1 = 0; sw.Restart(); if (SelfTest.Loose(v) is { Count: > 0 } off) Console.WriteLine($"BYHAND {name}: the ready-made one has {off.Count} blocks joined to nothing: {string.Join(", ", off.Take(6).Select(o => $"{DEFS[o.id].IdName} {o.x},{o.y},{o.z}"))}"); if (SelfTest.Loose(v).Count > 0) { bad++; HandFaults.Add($"{name}: the ready-made one has blocks joined to nothing"); }
            if (under < 0) for (int x = x1 - 3; x <= x1 + w + 2; x++) for (int z = z1 - 3; z <= z1 + l + 2; z++) Cell(x, 1, z, pad); if (name is "Locomotive" or "Wagon") { for (int x = x1 - 3; x <= x1 + w + 2; x++) for (int z = -60; z <= 20; z++) Cell(x, 1, z, asphalt); for (int z = -60; z <= 20; z++) foreach (int x in new[] { x1, x1 + 3 }) Cell(x, 2, z, Id("rail")); } if (name == "Jet") LoadSite(-16, 16, -2, 30, -820, -40); if (name is "Car" or "Jet") for (int x = -8; x <= 8; x++) for (int z = name == "Jet" ? -800 : -90; z < z1 - 3; z++) Cell(x, 1, z, asphalt); if (under >= 0) for (int z = z1 - 4; z <= z1 + l + 4; z++) for (int y = -4; y <= 1; y++) for (int x = 56; x <= 60; x++) Cell(x, y, z, stone);
            int yy = name is "Locomotive" or "Wagon" ? 3 : under < 0 ? 2 : -under; var at = At(x1 - v.MinX, yy - v.MinY, z1 - v.MinZ); var job = new PlayerBuild(v, at); BlockPos? plank = null;
            if (under >= 0)
            {   // in the water: held to the quay by one plank, which is broken again at the end
                var c = v.Cells().Where(q => q.x == v.MinX).OrderBy(q => Math.Abs(q.y - v.MinY)).ThenBy(q => Math.Abs(q.z - (v.MinZ + l / 2))).First(); plank = At(61, yy + c.y - v.MinY, z1 + c.z - v.MinZ); plank.Value.Set(Id("oak_planks"));
            }
            var made = job.Build(() => { for (int i = 0; i < 5; i++) BlockActions.Tick(.1); }, name, plank); Console.WriteLine($"BYHAND {name}: {v.Count} blocks, {job.Clicks} clicks ({job.Undone} taken back, {job.Planks} with a plank to click on, {job.After} onto the finished vessel), {sw.Elapsed.TotalSeconds:0.0} s; {job.Said}"); foreach (string s in job.Cant.Take(12)) Console.WriteLine("BYHAND   can't: " + s); foreach (string s in job.Differs().Take(14)) Console.WriteLine("BYHAND   differs: " + s);
            if (made != null) { made.RefreshContents(); v.RefreshContents(); Console.WriteLine($"BYHAND   mass {made.Mass:0.0} kg, the ready-made one {v.Mass:0.0}"); } if (made == null || job.Cant.Count > 0) { bad++; HandFaults.Add($"{name}: {(job.Cant.Count > 0 ? job.Cant[0] : job.Said)}"); } if (made != null && Math.Abs(made.Mass / v.Mass - 1) > .15) { bad++; HandFaults.Add($"{name}: {made.Mass:0} kg, not {v.Mass:0}"); }
            if (made != null && !names.Contains("nofly"))
            {   // the same done with both, from the same place: the numbers side by side
                P.on = false; V3 ex = made.Ex, ey = made.Ey, ez = made.Ez, pos = made.Pos; var s0 = job.Seat; string a = Try(made, name), h = ""; Vessels.Clear(); GasRooms.Reset(); v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = pos - ex * s0.x - ey * s0.y - ez * s0.z; v.Vel = v.AngVel = new V3(); v.Asleep = false; v.SleepT = 0; Vessels.Add(v); v.RefreshContents(); h = Try(v, name); Console.WriteLine($"BYHAND   {(Alike(a, h) ? "flies the same" : "FLIES DIFFERENTLY")}: by hand {a}; ready-made {h}"); if (!Alike(a, h)) { bad++; HandFaults.Add($"{name}: by hand {a}, ready-made {h}"); } Vessels.Clear(); GasRooms.Reset();
            }
            foreach (var c in v.Cells()) { var p = At(x1 - v.MinX + c.x, yy - v.MinY + c.y, z1 - v.MinZ + c.z); if (p.Id != 0 && !LIQ[p.Id]) p.Set(0); }
        }
        Console.WriteLine($"BYHAND {bad} not as they should be"); return bad;
    }

    static bool Alike(string a, string b) { double[] N(string s) => System.Text.RegularExpressions.Regex.Matches(s, @"-?[\d.]+").Select(m => double.Parse(m.Value.TrimEnd('.'), System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var x = N(a); var y = N(b); return x.Length == y.Length && x.Zip(y).All(q => Math.Abs(q.First - q.Second) <= Math.Max(1.5, .04 * Math.Abs(q.Second))); }
    /// <summary>What somebody at its controls would do first with it; what came of it.</summary>
    static string Try(Vessel v, string name)
    {
        v.Sas = true; v.Asleep = false; var inf = VesselPhysics.Get(v); EnergyNet.Changed(); V3 p0 = v.ToWorld(v.CoM), up = M.Nrm(p0); double h0 = p0.Len; int n0 = v.Count; void Run(double secs, Action each = null) { for (int i = 0; i < secs * 10; i++) { each?.Invoke(); BlockActions.Tick(.1); VesselPhysics.Tick(.1); } }
        double Up() => v.ToWorld(v.CoM).Len - h0; double Far() => Surface.To(p0, v.ToWorld(v.CoM)).far; string T(double x) => x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); string End(string s) => s + (v.Count == n0 ? "" : $", {n0 - v.Count} blocks lost"); Run(2);
        switch (name)
        {
            case "Wagon": v.Asleep = false; v.SleepT = 0; v.Vel = -v.Ez * 5; Run(5); return End($"{T(Far())} m in 5 s after a push, {T(v.Vel.Len)} m/s");
            case "Locomotive": case "Car": v.Throttle = 1; Run(8); return End($"{T(Far())} m in 8 s, {T(v.Vel.Len)} m/s");
            case "Helicopter": case "Tandem Helicopter": Rotors.Engage(v, 20); Run(15); double h1 = Up(); v.Pitch = -1; Run(8); v.Pitch = 0; Run(6); return End($"{T(h1)} m up, then {T(Far())} m ahead, {T(Up())} m up");
            case "Jet": { double off = -1, t = 0; if (v.Engines.Count == 0) VesselSplit.Stage(v); v.Throttle = 1; Run(30, () => { t += .1; v.Pitch = v.Vel.Len > 60 && M.Dot(-v.Ez, up) < .14 ? 1 : 0; if (off < 0 && Up() > 3) off = Far(); }); return End($"off the ground after {T(off)} m, after 30 s {T(Up())} m up at {T(v.Vel.Len)} m/s"); }
            case "Lander": VesselSplit.Stage(v); v.Throttle = 1; Run(12); return End($"{T(Up())} m up after 12 s at {T(v.Vel.Len)} m/s");
            case "Capsule Rocket": VesselSplit.Stage(v); v.Throttle = 1; Run(15); return End($"{T(Up())} m up after 15 s at {T(v.Vel.Len)} m/s");
            case "Booster Rocket": case "Returning Booster Rocket":
                {
                    BoosterReturn.Done.Clear(); if (!OrbitAutopilot.Start(v, new OrbitPlan.Goal { Peri = 95000, Apo = 95000 }, out string why)) return "no launch: " + why; double t = 0; for (; t < 2500 && (LaunchAutopilot.V != null || OrbitAutopilot.V != null || BoosterReturn.Trips.Count > 0); t += .1) VesselPhysics.Tick(.1);
                    var s = Vessels.All.Where(o => VesselPhysics.Get(o).Pod != null).OrderByDescending(o => o.ToWorld(o.CoM).Len).FirstOrDefault(); if (s == null) return "nothing left"; var el = Turning.Stars(() => OrbitPlan.Of(s.ToWorld(s.CoM), s.Vel)); return $"in an orbit of {T(el.PeriAlt / 1000)} x {T(el.ApoAlt / 1000)} km with {T(LaunchAutopilot.DvLeft(s, true) / 10)} x 10 m/s left, boosters home {BoosterReturn.Done.Count(q => q.landed)}";
                }
            case "Motorboat": case "Carrier": { double d0 = v.Hydro is { InLiquid: true } hy ? hy.LevelR - p0.Len : -99; v.Throttle = 1; Run(30); return End($"{T(Far())} m in 30 s, {T(v.Vel.Len)} m/s, afloat {T(Up())} m from where it was"); }
            case "Submarine": v.Throttle = 1; Run(10); double f1 = Far(); v.Throttle = 0; Run(25, () => v.Trans = new V3(0, -1, 0)); v.Trans = new V3(); return End($"{T(f1)} m in 10 s, then {T(-Up())} m down in 25 s");
            default:
                {
                    var c = inf.Balloons[0]; var e = v.Entity(c.X, c.Y, c.Z); if (name.StartsWith("Hot")) BEH[e.BlockId].UiSet(e, "hot", 1); foreach (var c1 in v.Cells().Where(q => BEH[q.id] is GasRoomValveBehavior or BalloonBehavior).ToList()) GasRooms.Form(v.At(c1.x, c1.y, c1.z)); BEH[e.BlockId].UiSet(e, "fill", 1); string said = UI.toast; Run(60, () => v.Trans = new V3(0, 1, 0)); v.Trans = new V3(); return End($"{T(Up())} m up in a minute");
                }
        }
    }

    // ---------- the demo world
    /// <summary>--demobyhand NAME: every one of them built on a base in the sea, block by block with a player's clicks, assembled at its seat, and left standing for the player to try. Nothing is overwritten: the name must be free.</summary>
    public static int RunHandWorld(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOBYHAND a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; EnergyRules.Mult = EnergyRules.Normal; Entities.DropsOn = false; WorldSave.Current = folder; WorldSave.CurrentName = name;
        if (!HandSite()) { Console.WriteLine("DEMOBYHAND no open sea for it"); return 1; } LoadSite(-160, 130, -8, 70, -70, 90); LoadSite(-16, 16, -8, 40, -930, -70); int asphalt = Id("asphalt"), pad = Id("launch_pad"), stone = Id("stone_bricks"), rail = Id("rail");
        // ---- the base, with walls down into the sea round it
        for (int x = -150; x <= 60; x++) for (int z = -920; z <= 70; z++) { if (!Paved(x, z)) continue; Cell(x, 1, z, asphalt); if (!(Paved(x - 1, z) && Paved(x + 1, z) && Paved(x, z - 1) && Paved(x, z + 1))) for (int y = -4; y <= 0; y++) Cell(x, y, z, stone); }
        for (int z = -16; z <= 66; z++) foreach (int x in new[] { -146, -143 }) Cell(x, 2, z, rail);
        LandingAutopilot.Pads.Clear(); LandingAutopilot.HasPad = false; foreach (var (n, x, z) in new[] { ("Booster Pad 1", -132, 58), ("Booster Pad 2", -92, 58) }) { for (int a = -8; a <= 8; a++) for (int b = -8; b <= 8; b++) Cell(x + a, 1, z + b, pad); V3 c = At(x, 1, z).Center; LandingAutopilot.Pads.Add((n, c + M.Nrm(c) * .5)); }
        // ---- where each stands (the middle of its place; its nose to the north, down the runway) and what its board says
        var places = new (string name, int x, int z, string[] says)[]
        {
            ("Jet", 0, -8, new[] { "JET", "SPACE  Z  S AT 60 M/S", "OR M  GO TO A PLACE" }), ("Car", 24, 0, new[] { "CAR", "SHIFT CTRL THROTTLE", "A D STEER  B BRAKE" }), ("Helicopter", 40, 0, new[] { "HELICOPTER", "SHIFT UP  CTRL DOWN", "W S FLY  A D TURN" }), ("Tandem Helicopter", 24, 32, new[] { "TANDEM HELICOPTER", "SHIFT UP  CTRL DOWN", "W S FLY  A D TURN" }),
            ("Lander", 42, 34, new[] { "LANDER", "SPACE  Z", "P LANDS IT" }), ("Capsule Rocket", 0, 32, new[] { "CAPSULE ROCKET", "SPACE  Z", "O PARACHUTES" }), ("Returning Booster Rocket", -104, 4, new[] { "BOOSTER ROCKET", "G FLIES IT TO ORBIT", "BOOSTERS LAND BACK" }),
            ("Hot Air Balloon", 34, 58, new[] { "HOT AIR BALLOON", "H UP  N DOWN" }), ("Airship", -30, 30, new[] { "AIRSHIP", "H UP  N DOWN", "SHIFT CTRL  A D" }), ("Locomotive", -145, 10, new[] { "TRAIN", "SHIFT CTRL THROTTLE", "B BRAKE" }), ("Wagon", -145, 20, null),
            ("Motorboat", 63, 40, new[] { "MOTORBOAT", "SHIFT CTRL THROTTLE", "A D STEER" }), ("Submarine", 63, 10, new[] { "SUBMARINE", "N DIVE  H RISE", "SHIFT CTRL THROTTLE" }), ("Carrier", 82, -45, new[] { "CARRIER", "ITS HELM IS AT THE BOW" }),
        };
        int bad = 0, blocks = 0, clicks = 0; foreach (var (n, px, pz, says) in places)
        {
            var (_, plan, under) = HandPlans.First(q => q.name == n); var there = Vessels.All.ToList(); var v = plan(); int w = v.MaxX - v.MinX + 1, l = v.MaxZ - v.MinZ + 1, x1 = under < 0 ? px - w / 2 : px, z1 = pz - (under < 0 ? l / 2 : 0); bool rails = n is "Locomotive" or "Wagon", big = n is "Hot Air Balloon" or "Airship"; if (rails) x1 = -146 + (-1 - v.MinX) + (v.MinX + 1);
            if (under < 0 && !rails) { int r = big ? 2 : 2; int xa = big ? px - 3 : x1 - r, xb = big ? px + 3 : x1 + w - 1 + r, za = big ? pz - 6 : z1 - r, zb = big ? pz + 6 : z1 + l - 1 + r; for (int x = xa; x <= xb; x++) for (int z = za; z <= zb; z++) Cell(x, 1, z, pad); }
            int yy = rails ? 3 : under < 0 ? 2 : -under; var at = At(x1 - v.MinX, yy - v.MinY, z1 - v.MinZ); var job = new PlayerBuild(v, at); BlockPos? plank = null; var planks = new List<BlockPos>();
            if (under >= 0) { var c = v.Cells().Where(q => q.x == v.MinX).OrderBy(q => Math.Abs(q.y - v.MinY)).ThenBy(q => Math.Abs(q.z - (v.MinZ + l / 2))).ThenBy(q => q.z).First(); for (int x = 61; x < x1; x++) { var p = At(x, yy + c.y - v.MinY, z1 + c.z - v.MinZ); p.Set(Id("oak_planks")); planks.Add(p); } plank = planks[^1]; }
            var made = job.Build(() => { for (int i = 0; i < 3; i++) BlockActions.Tick(.1); }, n == "Returning Booster Rocket" ? "Booster Rocket" : n, plank); foreach (var p in planks) if (p.Id == Id("oak_planks")) p.Set(0); foreach (var u in Vessels.All.Where(u => u != made && !there.Contains(u)).ToList()) { GasRooms.Drop(u); Vessels.Remove(u); }
            clicks += job.Clicks; blocks += v.Count; foreach (string s in job.Cant.Take(6)) Console.WriteLine($"DEMOBYHAND {n} can't: {s}"); if (made == null || job.Cant.Count > 0) { Console.WriteLine($"DEMOBYHAND {n}: {job.Said}"); bad++; if (made == null) continue; }
            P.on = false; made.Sas = n is not ("Car" or "Locomotive" or "Wagon"); EnergyNet.Changed(); if (big) { var c = VesselPhysics.Get(made).Balloons[0]; var e = made.Entity(c.X, c.Y, c.Z); if (n.StartsWith("Hot")) BEH[e.BlockId].UiSet(e, "hot", 1); foreach (var c1 in made.Cells().Where(q => BEH[q.id] is BalloonBehavior).ToList()) GasRooms.Form(made.At(c1.x, c1.y, c1.z)); BEH[e.BlockId].UiSet(e, "fill", 1); e.SetNum("holds", 1); e.SetNum("hold", made.ToWorld(made.CoM).Len - R); /* (as after a touch of N: it stays at the height it stands at) */ }
            for (int i = 0; i < 200 && (i < 50 || !made.Asleep); i++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } if (says != null) Board(under >= 0 ? 55 : rails ? -138 : px + (big ? 9 : Math.Max(w / 2 + 6, 7)), under >= 0 ? z1 + (n == "Carrier" ? 40 : 4) : pz + (rails ? -4 : 0), says);
            Console.WriteLine($"DEMOBYHAND {made.Name}: {made.Count} blocks by {job.Clicks} clicks, {Mass.Text(made.Mass)}, {(made.Asleep ? "at rest" : $"{made.Vel.Len:0.00} m/s")}");
        }
        for (int i = 0; i < 300 && !Vessels.All.All(v => v.Asleep); i++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); }
        void Board(int x, int z, string[] lines) { for (int k = 0; k < lines.Length; k++) { int y = 1 + lines.Length - k; if (lines[k].Length > SignBehavior.MaxChars) throw new InvalidOperationException("a sign too long: " + lines[k]); for (int a = -3; a <= 3; a++) Cell(x + a, y, z - 1, Id("concrete_white")); Put(x, y, z, "sign", "south"); var e = E(x, y, z); e.Text = lines[k]; e.SetNum("size", Math.Min(5, .5 * .75 * lines[k].Length / .86)); } }
        Array.Clear(PlayerInventory.Hotbar); PlayerInventory.Selected = 1; V3 feet = At(12, 2, 14).Center - M.Nrm(At(12, 2, 14).Center) * .49, uu = M.Nrm(feet), look = At(20, 2, -6).Center - feet; P.on = true; P.fly = P.space = P.core = false; P.ride = null; P.p = feet; P.vh = new V3(); P.vu = 0; C.f = M.Nrm(look - uu * M.Dot(look, uu)); C.u = uu; V3 eye = P.p + uu * PlayerPhysics.EYE; (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); Camera.CamUpdate(0);
        Console.WriteLine($"DEMOBYHAND {places.Length} vessels, {blocks:N0} blocks, {clicks:N0} clicks; {bad} not whole; {Vessels.All.Count(v => v.Asleep)} of {Vessels.All.Count} at rest; joined: {Joints.All.Count}"); int gone = 0; string first = ""; for (int z = -920; z <= -21; z++) for (int x = -12; x <= 12; x++) if (At(x, 1, z).Id != asphalt) { if (gone++ == 0) first = $"{x},{z}: {At(x, 1, z).Id}"; } Console.WriteLine($"DEMOBYHAND runway: {gone} blocks missing {first}"); string E3(V3 a, V3 b) => string.Join(",", new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z }.Select(q => q.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
        Console.WriteLine($"DEMOBYHAND view base eye={E3(At(90, 60, 120).Center, At(-20, 0, 10).Center)}"); Console.WriteLine($"DEMOBYHAND view near eye={E3(At(12, 6, 24).Center, At(30, 1, -4).Center)}"); Console.WriteLine($"DEMOBYHAND view west eye={E3(At(-120, 26, 85).Center, At(-80, 8, 20).Center)}"); Console.WriteLine($"DEMOBYHAND view dock eye={E3(At(30, 24, 75).Center, At(75, 0, 20).Center)}");
        WorldSave.SaveTo(folder, name); Console.WriteLine($"DEMOBYHAND saved '{name}'");
        if (Environment.GetEnvironmentVariable("HAND_FLY") != null) { P.on = false; Console.WriteLine("DEMOBYHAND the booster rocket: " + Try(Vessels.All.First(v => v.Name == "Booster Rocket"), "Returning Booster Rocket")); foreach (var u in Vessels.All.Where(u => u.Name.Contains("ooster"))) Console.WriteLine($"DEMOBYHAND   booster rest: {u.Name}, {u.Count} blocks, {u.ToWorld(u.CoM).Len - R:0} m up, {u.Vel.Len:0.0} m/s, {Surface.To(At(-99, 1, 24).Center, u.ToWorld(u.CoM)).far:0} m away"); foreach (var q in BoosterReturn.Done) Console.WriteLine($"DEMOBYHAND   {q.name}: {(q.landed ? "landed" : "lost")}, {q.off:0.0} m off, {q.note}"); }
        return bad;
    }
}
