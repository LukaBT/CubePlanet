using System.Diagnostics;
using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The ground on the map (GroundPaint, UI/MapGround.cs) and the ships on it (UI/MapShips.cs, Visit): what the painter paints is the ground one lands on, tiles fit together; the flat map keeps under the pointer what was there; a ship clicked is
    /// picked; one who goes to it moves with it, in an orbit as on the ground.</summary>
    static void MapGroundTest()
    {
        bool wasOn = P.on, start = UI.startScreen; try
        {
            World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear(); TimeWarp.Reset();
            // ---- the painter, another run of the game
            const int Px = GroundPaint.Px, Room = 20 + Px * Px * 7; var psi = new ProcessStartInfo(Environment.ProcessPath, new[] { "--groundtiles" }) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }; using (var run = Process.Start(psi))
            {
                var clock = Stopwatch.StartNew(); var asked = new List<(int l, int x, int y)> { (3, 5, 2), (3, 6, 2), (9, 326, 201), (9, 326, 202), (12, 2610, 1610), (9, 1, 1), (9, 2, 1) }; run.StandardInput.WriteLine($"P 7 {GroundPaint.Write(World.Planet)}"); foreach (var (l, x, y) in asked) run.StandardInput.WriteLine($"T {l} {x} {y}"); run.StandardInput.Flush();
                var got = new Dictionary<(int, int, int), byte[]>(); for (int i = 0; i < asked.Count; i++) { var b = new byte[Room]; var read = Task.Run(() => run.StandardOutput.BaseStream.ReadExactly(b)); if (!read.Wait(30000)) break; if (BitConverter.ToInt32(b, 0) == GroundPaint.Magic && BitConverter.ToInt32(b, 4) == 7) got[(BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), BitConverter.ToInt32(b, 16))] = b; } double secs = clock.Elapsed.TotalSeconds;
                Check(asked.All(got.ContainsKey), $"the painter gives the {got.Count} tiles asked for in {secs:0.0} s, its start included"); if (!asked.All(got.ContainsKey)) return;
                short High(byte[] b, int i, int j) => BitConverter.ToInt16(b, 20 + Px * Px * 4 + (j * Px + i) * 2); double most = 0; int n = 0; var rng = new Random(4); foreach (var (l, x, y) in asked) for (int k = 0; k < 60; k++) { int i = rng.Next(Px), j = rng.Next(Px); double step = Math.PI / (1L << l) / GroundPaint.Own; V3 u = OrbitPlan.Dir(Math.PI / 2 - (y * GroundPaint.Own + j - .5) * step, -Math.PI + (x * GroundPaint.Own + i - .5) * step * (1 << GroundPaint.Wide(l, y))); TerrainGen.Terrain(u.X, u.Y, u.Z, World.R * step); most = Math.Max(most, Math.Abs(High(got[(l, x, y)], i, j) - TerrainGen.gH)); n++; }
                Check(most <= 1.01, $"its ground is the one of this world: at {n} places at most {most:0.0} m off (whole metres)"); int seam = 0; for (int k = 0; k < Px; k++) { for (int c = 0; c < 2; c++) if (Math.Abs(High(got[(3, 5, 2)], GroundPaint.Own + c, k) - High(got[(3, 6, 2)], c, k)) > 1) seam++; for (int c = 0; c < 2; c++) if (Math.Abs(High(got[(9, 1, 1)], GroundPaint.Own + c, k) - High(got[(9, 2, 1)], c, k)) > 1) seam++; for (int c = 0; c < 2; c++) if (Math.Abs(High(got[(9, 326, 201)], k, GroundPaint.Own + c) - High(got[(9, 326, 202)], k, c)) > 1) seam++; } Check(seam == 0, $"tiles side by side and one over the other share their edges ({seam} places apart)");
                { int rows = 0, bad = 0; double thin = 1, broad = 0; foreach (int l in new[] { 0, 3, 9, 12 }) for (int y = 0; y < 1 << l; y++) { int w = GroundPaint.Wide(l, y); rows++; if (l > 0 && w > GroundPaint.Wide(l - 1, y >> 1) + 1) bad++; if (y > 0 && y < (1 << l) - 1) { double as_ = Math.Cos(Math.PI / 2 - (y + .5) * Math.PI / (1 << l)) * (1 << w); thin = Math.Min(thin, as_); broad = Math.Max(broad, as_); } } Check(bad == 0 && thin > .3 && broad <= 1.001, $"round a pole tiles are wider, each within one of the coarser level: over {rows} rows their pixels are {thin:0.00} to {broad:0.00} as wide as high"); }
                run.StandardInput.Close(); Check(run.WaitForExit(5000), "it ends when nobody asks any more"); if (!run.HasExited) run.Kill();
            }
            // ---- two ships in an orbit, a car on the ground
            V3 n0 = OrbitPlan.NormalOf(.5, .4), at0 = M.Nrm(M.Cross(M.Nrm(M.Cross(n0, OrbitPlan.Dir(.1, 1))), n0)) * (R + 100000), way = M.Nrm(M.Cross(n0, at0)); var (station, ship) = DemoWorld.OrbitShips(at0, way, PlanetBody.Mu, 40000, new V3(), 0, 40);
            V3 land = default; for (int i = 0; i < 4000 && land.Len == 0; i++) { double y = -.6 + 1.2 * (i * 37 % 997) / 997.0, q = Math.Sqrt(1 - y * y); V3 w = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); TerrainGen.Terrain(w.X, w.Y, w.Z, 0); if (TerrainGen.gH is > 20 and < 200 && double.IsNaN(Lakes.gLS)) land = w * (R + Math.Ceiling(TerrainGen.gH) + 1); }
            var car = BuildCar("Car"); { V3 u = M.Nrm(land); car.Ey = u; car.Ex = M.Nrm(M.Cross(new V3(0, 1, 0), u)); car.Ez = M.Cross(car.Ex, u); car.Pos = land; car.Vel = car.AngVel = new V3(); car.Asleep = true; Vessels.Add(car); car.Asleep = true; }
            P.on = true; P.fly = false; P.ride = null; P.space = false; P.p = M.Nrm(land) * (land.Len + 3); C.x = P.p.X; C.y = P.p.Y; C.z = P.p.Z; UI.startScreen = false; if (UI.mapOpen) UI.ToggleMap(); if (UI.FlatNow.on) UI.MapShow("globe");
            void Frame(double x = 500, double y = 450, bool held = false, bool click = false, double wheel = 0) => UI.MapFrame(x, y, held, click, wheel); void Frames(int k) { for (int i = 0; i < k; i++) { Frame(); Thread.Sleep(2); } } void Click(double x, double y) { Frame(x, y); Frame(x, y, true, true); Frame(x, y); }
            // ---- laid out flat
            UI.ToggleMap(); Frame(); UI.MapShow("Earth"); Frame(); UI.FcPress = "FLAT MAP"; Frame(); Frame(); var f0 = UI.FlatNow; Check(f0.on && UI.FcPress == null, "FLAT MAP lays the body out flat"); double back = 0; for (int i = 0; i < 200; i++) { var rnd = OrbitPlan.Dir(-1.4 + 2.8 * i / 199, i * 2.1); var (x, y) = UI.FlatScreen(rnd); back = Math.Max(back, (UI.FlatGround(x, y) - rnd).Len); } Check(back < 1e-9, "a place on it and the same place on the ground go over into each other");
            UI.MapShow("flat,20,30,400"); Frame(); double worst = 0; foreach (double wheel in new[] { 1, 3, 4, -2, 5, -6 }) { V3 under = UI.FlatGround(330, 260); Frame(330, 260, false, false, wheel); for (int i = 0; i < 60; i++) { Frame(330, 260); Thread.Sleep(2); } var (x, y) = UI.FlatScreen(under); worst = Math.Max(worst, Math.Sqrt((x - 330) * (x - 330) + (y - 260) * (y - 260))); } Check(worst < 3, $"the wheel zooms where the pointer is: what is under it moves {worst:0.0} pixels at most");
            foreach (var (la, across) in new[] { (0, 2000), (60, 300), (-45, 20), (75, 2) }) { UI.MapShow($"flat,{la},30,{across}"); Frame(); var (m, px) = UI.FlatScaleNow; V3 l = UI.FlatGround(500 - px / 2, UI.FlatScreen(OrbitPlan.Dir(UI.FlatNow.lat, UI.FlatNow.lon)).y), r = UI.FlatGround(500 + px / 2, UI.FlatScreen(OrbitPlan.Dir(UI.FlatNow.lat, UI.FlatNow.lon)).y); double real = Math.Acos(Math.Clamp(M.Dot(l, r), -1, 1)) * R; Check(Math.Abs(real / m - 1) < .02 && px is > 20 and < 400, $"the scale at {la} degrees, {across} km across: {m:0} m are {px:0} pixels, on the ground {real:0} m"); }
            { V3 held = UI.FlatGround(400, 300); Frame(400, 300, true, true); for (int i = 1; i <= 10; i++) Frame(400 + 12 * i, 300 + 7 * i, true); Frame(520, 370); var (x, y) = UI.FlatScreen(held); Check(Math.Abs(x - 520) < 2 && Math.Abs(y - 370) < 2, "dragged, the ground goes with the pointer"); }
            // ---- a ship clicked there and on the globe
            foreach (var v in new[] { car, station }) { V3 g = M.Nrm(v.ToWorld(v.CoM)); double turn = v == car ? .02 : 1; UI.MapShow(FormattableString.Invariant($"flat,{OrbitPlan.Lat(g) * 180 / Math.PI + turn},{OrbitPlan.Lon(g) * 180 / Math.PI + turn},{(v == car ? 40 : 600)}")); Frame(); var (x, y) = UI.FlatScreen(g); Click(x, y); Check(UI.MapShipPicked == v.Name && UI.MsNow().titles.Contains(v.Name.ToUpperInvariant()) && UI.MsNow().titles.Contains("THE SHIP"), $"{v.Name} clicked on the flat map: {UI.MsNow().titles}"); }
            UI.MapShow("Moon"); Frame(); Check(UI.MapShipPicked == null && UI.MsNow().titles.StartsWith("MOON"), $"another body picked: about that, not the ship any more ({UI.MsNow().titles[..Math.Min(40, UI.MsNow().titles.Length)]})"); UI.MapShow("Earth"); Frame();
            UI.FcPress = "GLOBE"; Frame(); Frame(); Check(!UI.FlatNow.on, "GLOBE: back to it"); UI.ToggleMap();
            // ---- there, and with it
            void Go(double secs) { for (double t = 0; t < secs; t += .1) { VesselPhysics.Tick(.1); if (!Pilot.Seated) { if (P.ride != null) Riding.Tick(.1, 0, 0, false, false, false); else if (P.space) PlayerPhysics.SpaceTick(.1, 0, 0, false, false); else PlayerPhysics.PlayerUpdate(.1, 0, 0, false, false, false); } } }
            foreach (var v in new[] { station, ship })
            {
                string said = Visit.To(v, false); double Off() => (P.p - v.ToWorld(v.CoM)).Len; double d0 = Off(); V3 vel = P.ride == v ? Riding.WorldVel() : P.vel, with = Vessels.PointVel(v, P.p); double rel = (vel - with).Len, fast = Turning.Seen(v).Len; V3 l0 = v.ToLocal(P.p); Go(120); double moved = (v.ToLocal(P.p) - l0).Len; Check(!Pilot.Seated && d0 < v.BoundsRadius + 4 && rel < .05 && moved < 3 && fast > 500, $"teleported to {v.Name} at {fast:0} m/s: {d0:0.0} m from its middle, {rel:0.00} m/s against it; two minutes later {moved:0.0} m from there ({said})");
            }
            Visit.To(ship, true); Check(Pilot.V == ship, "into its seat: one sits in it"); string sc = Visit.To(car, false); Go(3); Check(!Pilot.Seated && !P.space && (P.p - car.ToWorld(car.CoM)).Len < 9 && !Collision.Pcol(P.p, HW), $"to the car on the ground, out of the ship's seat: {(P.p - car.ToWorld(car.CoM)).Len:0.0} m from it, on one's feet ({sc})");
        }
        finally { if (Pilot.Seated) Pilot.Leave(); if (UI.mapOpen) UI.ToggleMap(); P.on = wasOn; P.ride = null; P.space = false; UI.startScreen = start; UI.FcPress = null; Vessels.Clear(); TestWorld(); }
    }
}
