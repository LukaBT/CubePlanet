namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 90: the autopilot to a place, with whatever a vessel has to get there.
    static void PlaceTest()
    {
        double wasMult = EnergyRules.Mult; bool wasOn = P.on, loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null; string only = Environment.GetEnvironmentVariable("PLACE_ONLY") ?? ""; bool Do(string n) => only == "" || only.Contains(n); int Id(string n) => GameAssets.BlockReg.Id(n);
        void On(string world) { Vessels.Clear(); GasRooms.Reset(); LeaveLand(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(world, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); }
        void Stand(Vessel v, V3 at, V3 ahead, double over = .05) { V3 u = M.Nrm(at); v.Ey = u; v.Ez = -M.Nrm(ahead - u * M.Dot(ahead, u)); v.Ex = M.Cross(v.Ey, v.Ez); v.Pos = at + u * over - v.DirToWorld(new V3((v.MinX + v.MaxX + 1) * .5, v.MinY, (v.MinZ + v.MaxZ + 1) * .5)); Vessels.Add(v); v.RefreshContents(); v.Asleep = false; foreach (var c in v.Cells()) if (BEH[c.id] is BatteryBehavior) v.Entity(c.x, c.y, c.z).SetNum("energy", BatteryBehavior.Capacity); EnergyNet.Changed(); }
        void Run(double secs, Func<bool> each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { TimeWarp.Passed(.1, .1); BlockActions.Tick(.1); VesselPhysics.Tick(.1); if (each != null && each()) return; } }
        (PlacePilot.Plan p, bool went, double t, double off, double hit, int lost) To(Vessel v, V3 place, double most, Vessel ship = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var p = PlacePilot.Look(v, place, ship); while (p.Working) PlacePilot.Work(p, 100); if (loud) Console.WriteLine($"  PLACE {v.Name}: {(p.Ok ? $"{p.Way}, {p.Seconds:0} s, {p.Ends}, uses {p.Uses:0.0} of {p.Has:0.0}" : "no: " + p.Why)} ({sw.ElapsedMilliseconds} ms to find, {p.Route?.Way?.Count} corners, {p.Route?.Length:0} m)"); int cells = v.Count; double t = 0, hit = 0; if (!PlacePilot.Start(p, out string why)) return (p, false, 0, 0, 0, 0);
            int k = 0; double c0 = 0; Run(most, () => { t += .1; V3 up = M.Nrm(v.ToWorld(v.CoM)); if (loud && k++ % (int)(most / 40 * 10) == 0) Console.WriteLine($"    {t:0} s {PlacePilot.State} | alt {v.ToWorld(v.CoM).Len - R:0.0} vz {M.Dot(v.Vel, up):0.0} v {v.Vel.Len:0.0} thr {v.Throttle:0.00} off {Surface.To(v.ToWorld(v.CoM), p.End).far:0} aside {M.Dot(v.Vel, v.Ex):0.0} turn {M.Dot(v.AngVel, up) * 57.3:0.0} deg/s, cmd {v.Roll:0.0}, to the side {Math.Atan2(M.Dot(Surface.To(v.ToWorld(v.CoM), p.End).way, v.Ex), M.Dot(Surface.To(v.ToWorld(v.CoM), p.End).way, -v.Ez)) * 57.3:0}"); c0 = v.Vel.Len; hit = Math.Max(hit, cells - v.Count); return PlacePilot.V == null; });
            if (loud) foreach (string l in PlacePilot.Log) Console.WriteLine("    LOG " + l); return (p, PlacePilot.V == null && !PlacePilot.Failed, t, Surface.To(v.ToWorld(v.CoM), p.End).far, c0, cells - v.Count);
        }
        bool Upright(Vessel v) => M.Dot(v.Ey, M.Nrm(v.ToWorld(v.CoM))) > .95;
        try
        {
            P.on = false; EnergyRules.Mult = EnergyRules.Normal; On("earth"); LandingSite.Spot flat = null; V3 d0 = default; for (int i = 0; i < 400 && flat == null; i++) { V3 d = OrbitPlan.Dir((i % 20 - 10) * .06, i * .05); if (LandingSite.Ground(d).h > 15 && LandingSite.Find(OrbitPlan.Lat(d), OrbitPlan.Lon(d)) is { Ok: true, Moved: < 60 } s && LandingSite.Ground(Surface.Go(M.Nrm(s.Top), M.Nrm(Surface.Level(new V3(.3, .9, .1), M.Nrm(s.Top))), 1500)) is { h: > 5, water: false }) { flat = s; d0 = M.Nrm(s.Top); } }
            V3 east = M.Nrm(Surface.Level(new V3(.3, .9, .1), d0)), north = M.Cross(d0, east); if (loud) Console.WriteLine($"  PLACE site {flat.Biome} {flat.Lat:0.000} {flat.Lon:0.000} {flat.Alt:0} m");
            if (Do("ground"))
            {
                int n = 0, same = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); var q = new List<Surface.Spot>(); for (int i = 0; i < 2000; i++) q.Add(Surface.Quick(Surface.Go(d0, M.Rot(east, d0, i), 100 + i))); double t1 = sw.Elapsed.TotalMilliseconds; sw.Restart(); double worst = 0; for (int i = 0; i < 2000; i++) { var a = Surface.At(Surface.Go(d0, M.Rot(east, d0, i), 100 + i)); if (a.Wet != q[i].Wet || a.Blocked) continue; n++; worst = Math.Max(worst, Math.Min(5, Math.Abs(a.Top - q[i].Top))); if (Math.Abs(a.Top - q[i].Top) < .3) same++; }
                Check(same > n * .85 && n > 1800, $"the ground from the terrain itself is where its blocks are at {same} of {n} places ({t1 / 2:0.0} us each; block by block {sw.Elapsed.TotalMilliseconds / 2:0.0}), {worst:0.0} m off at most (what grows there)");
            }
            if (Do("menu"))
            {   // what the map offers in each one's seat, standing and flying
                foreach (string n in new[] { "Car", "Helicopter", "Tandem Helicopter", "Jet", "Hot Air Balloon", "Airship", "Motorboat", "Lander", "Capsule Rocket" }) foreach (bool up in new[] { false, true })
                    {
                        if (up ? n is "Car" or "Motorboat" : n is "Hot Air Balloon" or "Airship") continue; Vessels.Clear(); GasRooms.Reset(); V3 at = M.Nrm(flat.Top) * (flat.Top.Len + (up ? 560 : 0) + .05); var v = Hangar.Find(n).Build(new Hangar.Pose { Pos = at, Ex = M.Cross(d0, -north), Ey = d0, Ez = -north, Rho = 1000 })[0]; v.RefreshContents(); var pod = VesselPhysics.Get(v).Pod.Value; Pilot.Sit(v, pod.x, pod.y, pod.z); v.Asleep = !up; bool rocket = n is "Lander" or "Capsule Rocket"; if (up) v.Vel = rocket ? v.Ey * 150 : -v.Ez * (n == "Jet" ? 85 : 5);
                        var (titles, goes) = UI.MsOffers(v); bool ok = rocket ? up ? goes.Contains("LAND") : goes.Contains("LAUNCH INTO AN ORBIT") && goes.Contains("GO TO A PLACE") : goes.Count == 1 && goes[0] == "GO TO A PLACE" && !titles.Contains("NOT IN AN ORBIT"); Pilot.V = null; Check(ok, $"in the seat of a {n} {(up ? "in the air" : "on the ground")} the map offers: {string.Join(", ", goes)} ({titles})");
                    }
            }
            if (Do("heli"))
            {
                var v = BuildHeli("Helicopter"); Stand(v, flat.Top, north); Run(2); var r = To(v, Surface.Go(d0, east, 1500) * R, 300);
                Check(r.went && r.off < 3 && r.lost == 0 && Upright(v), $"a helicopter told to go to a place 1.5 km away flies there and sets down {r.off:0.0} m from where it was to go, {r.p.Ends}, in {r.t:0} s ({r.p.Seconds:0} s and {r.p.Share * 100:0}% of its fuel were said)");
            }
            // something built: asphalt on the planet's own grid, over the ground, from a corner so many blocks along x and z
            BlockPos corner = default; int asphalt = Id("asphalt"); void Lay(int xa, int xb, int za, int zb) { for (int x = xa; x <= xb; x++) for (int z = za; z <= zb; z++) if (corner.TryOffset(x, 0, z, out var q)) SetCell(q.B, q.F, q.X, q.Y, q.Z, asphalt); } V3 Top(int x, int z) { corner.TryOffset(x, 0, z, out var q); V3 c = q.Center; return c + M.Nrm(c) * .5; }
            void Corner(int reach) { double high = 0; for (int x = -40; x <= reach; x += 20) for (int z = -120; z <= 120; z += 20) { BlockPos.TryAt(flat.Top.X, flat.Top.Y, flat.Top.Z, out var q0); if (q0.TryOffset(x, 0, z, out var q)) high = Math.Max(high, LandingSite.Ground(M.Nrm(q.Center)).h); } V3 at = d0 * (R + high + 12.5); BlockPos.TryAt(at.X, at.Y, at.Z, out corner); }
            void Tell(int xb, int step) { if (loud) Console.WriteLine("  PLACE cells " + string.Join("", Enumerable.Range(-10, 160).Select(x => { corner.TryOffset(x, 0, 0, out var q); V3 c = q.Center; return q.Id == asphalt ? GetAt(c.X, c.Y, c.Z) == asphalt ? "#" : "g" : "."; }))); if (loud) Console.WriteLine("  PLACE built: " + string.Join(" ", Enumerable.Range(0, xb / step + 1).Select(i => { var q = Surface.At(M.Nrm(Top(i * step, 0))); return $"{q.Top - Top(i * step, 0).Len:0.0}{(q.Wet ? "w" : "")}{(q.Blocked ? "b" : "")}/{Surface.To(Top(0, 0), Top(i * step, 0)).far:0}/{Side3(i * step):0.0}"; })));
                double Side3(int x) { V3 a = M.Nrm(Top(0, 0)), t = Surface.To(Top(0, 0), Top(20, 0)).way, w = Surface.To(Top(0, 0), Top(x, 0)).way; return M.Dot(w, M.Cross(a, t)) * Surface.To(Top(0, 0), Top(x, 0)).far; } }
            if (Do("car"))
            {   // low over the ground, on wheels: roads and level ground; where there is none it says so
                Vessels.Clear(); GasRooms.Reset(); Corner(160); Lay(-10, 150, -6, 6); Lay(138, 150, 7, 100); Lay(60, 137, 88, 100); Tell(140, 10); var v = BuildCar("Car"); Stand(v, Top(0, 0), Top(20, 0) - Top(0, 0)); Run(3); var r = To(v, Top(70, 94), 200); var no = PlacePilot.Look(v, Surface.Go(d0, east, 900) * R); while (no.Working) PlacePilot.Work(no, 100);
                Check(r.went && r.off < 5 && r.lost == 0 && Upright(v) && !no.Ok && no.Why.Contains("level ground"), $"a car drives itself along a road round two corners, {r.p.Route?.Length:0} m to a place {r.p.Far:0} m away, and stops {r.off:0.0} m from there in {r.t:0} s ({r.p.Seconds:0} said); off the road: {no.Why}");
            }
            if (Do("air"))
            {
                Vessels.Clear(); GasRooms.Reset(); var v = DemoWorld.BuildAirship("Airship"); DemoWorld.Afloat(v, M.Nrm(flat.Top) * (flat.Top.Len + 140), east, d0, -north, out string said); Run(5); var r = To(v, Surface.Go(d0, east, 1200) * R, 900);
                Check(r.went && r.off < 60 && r.lost == 0 && Upright(v), $"an airship floats 1.2 km and comes down {r.off:0} m from there in {r.t:0} s ({r.p.Seconds:0} said)");
            }
            if (Do("jet"))
            {   // off a runway, to where there is nothing level: it circles there; and back to the runway
                Vessels.Clear(); GasRooms.Reset(); Corner(1000); Lay(-20, 1000, -12, 12); Tell(1000, 50); var v = BuildJetOnWheels("Jet"); Stand(v, Top(0, 0), Top(20, 0) - Top(0, 0)); v.Sas = true; Run(3); var r = To(v, Surface.Go(M.Nrm(Top(500, 0)), M.Nrm(Surface.Level(Top(500, 60) - Top(500, 0), M.Nrm(Top(500, 0)))), 6000) * R, 190); bool level = r.p.Strip?.Found == 1; double far = Surface.To(v.ToWorld(v.CoM), r.p.End).far;
                Check(r.p.Ok && r.lost == 0 && (level ? r.went : PlacePilot.V == v && far < 2500), $"a jet takes off from a runway by itself and flies to a place 6 km away, {r.p.Ends}: after {r.t:0} s it is {far:0} m from there"); if (level) return;
                foreach (var q in VesselPhysics.Get(v).Tanks) v.Entity(q.X, q.Y, q.Z).SetNum("fill", DEFS[v.Get(q.X, q.Y, q.Z)].Vessel.Tank.Capacity); var b = To(v, Top(500, 0), 500); Check(b.went && b.lost == 0 && b.off < 520 && v.Vel.Len < .5 && Upright(v) && Math.Abs(v.ToWorld(v.CoM).Len - Top(500, 0).Len) < 4, $"told to go to the runway it comes in and lands on it, {b.p.Ends}: it stands after {b.t:0} s, {b.off:0} m from its middle");
            }
            if (Do("motor"))
            {   // round the land by water: from one side of an island or a headland to the other
                Vessels.Clear(); GasRooms.Reset(); V3 a = default, b = default; bool Deep(V3 d) => LandingSite.Ground(d) is { water: true, h: < -14 }; for (int c = 0; c < 40 && a.Len2 == 0; c++)
                {   // (along great circles: land between two deep waters not farther apart than two kilometres)
                    V3 d = OrbitPlan.Dir(c * .02, c * .5), t = M.Nrm(Surface.Level(new V3(0, 1, 0), d) + M.Cross(d, new V3(0, 1, 0)) * .3); double wet = -1e9; bool land = false; for (double q = 0; q < 2 * R && a.Len2 == 0; q += 250) { V3 w = Surface.Go(d, t, q); double h = LandingSite.Far(w, 100).h; if (h > 3) land = true; if (h > -16) continue; if (land && q - wet < 5000 && Deep(w) && Deep(Surface.Go(d, t, wet))) { a = Surface.Go(d, t, wet); b = w; } wet = q; land = false; }
                }
                if (loud) Console.WriteLine($"  PLACE water {a.X:0.00} {b.X:0.00} {Surface.To(a, b).far:0} m"); var v = DemoWorld.BuildMotorboat("Motorboat"); Stand(v, a * R, Surface.To(a, b).way, -.8 - (0)); Run(20); var r = To(v, b * R, 1500); Check(r.went && r.off < 60 && r.lost == 0 && Upright(v), $"a motorboat goes round the land between, {r.p.Route?.Length:0} m by water to a place {r.p.Far:0} m away, and stops {r.off:0} m from there in {r.t:0} s ({r.p.Seconds:0} said, {r.p.Share * 100:0}% of its battery)");
            }
            if (Do("rocket"))
            {   // nothing but engines under it: up into an orbit, and down there
                On("moon"); V3 d = OrbitPlan.Dir(.1, .4); var s = LandingSite.Find(OrbitPlan.Lat(d), OrbitPlan.Lon(d)); V3 u = M.Nrm(s.Top), e = M.Nrm(Surface.Level(new V3(0, 1, 0), u)), n = M.Cross(u, e); Vessels.Clear(); GasRooms.Reset(); var v = BuildHopper("Lander", s.Top + u * .05 - n * .5 - M.Cross(n, u) * -.5, n, u, M.Cross(n, u)); if (!Vessels.All.Contains(v)) Vessels.Add(v); v.RefreshContents(); Run(3); var r = To(v, Surface.Go(u, e, 40000) * R, 9000);
                Check(r.went && r.off < 60 && r.lost == 0 && Upright(v), $"a rocket on the Moon told to go to a place 40 km away: {r.p.Way}, {(r.p.Ok ? r.p.Ends : r.p.Why)}; it stands {r.off:0.0} m from there after {r.t:0} s");
            }
        }
        finally { EnergyRules.Mult = wasMult; P.on = wasOn; TimeWarp.Reset(); PlacePilot.Abort(); HomeAgain(); }
    }
}
