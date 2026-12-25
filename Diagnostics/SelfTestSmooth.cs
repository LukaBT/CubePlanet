namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Nothing the game's own thread waits for or works out all at once: a ship with rooms flying through the air over ever new ground (each second the outside temperature round it), all the background threads busy.</summary>
    static void SmoothTest()
    {
        bool wasOn = P.on; try
        {
            World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; if (Turning.On) Orrery.Season(false);
            V3 up = M.Nrm(new V3(.3, .5, .8)), along = M.Nrm(M.Cross(new V3(0, 1, 0), up)); for (int i = 0; i < 4000; i++) { up = M.Nrm(M.Rot(up, along, .003)); if (TerrainHigh(up) > 40 && TerrainHigh(M.Rot(up, M.Nrm(M.Cross(up, along)), .06)) > 20) break; } along = M.Nrm(M.Cross(M.Cross(up, along), up));
            Vessels.Clear(); var ship = DemoWorld.BuildStarship(up * (R + 10000), along, up, M.Cross(along, up), 1000, 1000, 0, out string why); ship.RefreshContents(); ship.Asleep = false; ship.Vel = along * 900; for (int i = 0; i < 30; i++) { BlockActions.Tick(.1); GasRooms.Work(20); }
            int rooms = GasRooms.All.Values.Count(r => r.Valve.V == ship.Id && r.Cells != null); long made = LakeTiles.Made; var sw = new System.Diagnostics.Stopwatch(); var ms = new List<double>(); V3 pos0 = ship.Pos;
            for (int s = 0; s < 20; s++) { V3 q = M.Rot(pos0, M.Nrm(M.Cross(up, along)), 1200.0 * s / R); ship.Pos = q; sw.Restart(); GasRooms.HeatStep(1); ms.Add(sw.Elapsed.TotalMilliseconds); }
            Check(rooms > 0 && ms.Skip(1).Max() < 12 && LakeTiles.Made == made, $"a Starship with {rooms} rooms over new ground each second: the heat of its rooms takes {ms.Skip(1).Average():0.0} ms a second, at the most {ms.Skip(1).Max():0.0}; {LakeTiles.Made - made} lake maps made for it");
            // ---- up from the ground, fast, over flat land: looked along for what it might hit only while there may be something
            double Fast(double high, out bool hit) { ship.Pos = up * (R + Math.Max(0, TerrainHigh(up)) + high); ship.Vel = up * 250; ship.Asleep = false; int n0 = FastImpacts.Count; var t = new List<double>(); for (int i = 0; i < 12; i++) { V3 at = ship.Pos; sw.Restart(); FastImpacts.Tick(new List<(Vessel, Vessel)>(), 1 / 60.0); t.Add(sw.Elapsed.TotalMilliseconds); ship.Pos = at + ship.Vel / 60; } hit = FastImpacts.Count > n0; t.Sort(); return t[t.Count / 2]; }
            double low = Fast(400, out _); Check(low < 5, $"250 m/s up, 400 m over the ground (the highest mountain there is stands {HMAX:0} m): {low:0.00} ms a tick to see that nothing is in its way");
            // ---- but what is built up there it hits
            { V3 q = up * (R + Math.Max(0, TerrainHigh(up)) + 700) + up * (ship.BoundsRadius * 2 + 4) + along * 1.5; int stone = GameAssets.BlockReg.Id("stone"), put = 0; V3 side = M.Nrm(M.Cross(up, along)); for (int a = -6; a <= 6; a++) for (int b = -6; b <= 6; b++) if (BlockPos.TryAt(q.X + along.X * a + side.X * b, q.Y + along.Y * a + side.Y * b, q.Z + along.Z * a + side.Z * b, out var bp)) { bp.Set(stone); put++; } int blocks = ship.Count; for (int i = 0; i < 60; i++) { if (i == 0) { ship.Pos = up * (R + Math.Max(0, TerrainHigh(up)) + 700); ship.Vel = up * 250; } VesselPhysics.Tick(1 / 60.0); } int now = Vessels.All.Where(v => v.Count > 0).Select(v => v.Count).DefaultIfEmpty(0).Max(); Check(put > 100 && now < blocks, $"a platform of {put} blocks built 700 m up is hit all the same: {blocks} blocks before, {now} after"); }
            // ---- all background threads busy: what the game needs from another core it does itself
            using (var go = new ManualResetEventSlim()) { int busy = Environment.ProcessorCount * 6; for (int i = 0; i < busy; i++) ThreadPool.UnsafeQueueUserWorkItem(_ => go.Wait(4000), null); Thread.Sleep(30); sw.Restart(); int sum = 0; var s1 = new Side(() => sum += 5); s1.Now(); double w1 = sw.Elapsed.TotalMilliseconds; go.Set(); var s2 = new Side(() => sum += 7); Thread.Sleep(20); s2.Now(); s2.Now(); Check(w1 < 50 && sum == 12, $"with {busy} jobs before it in the line the game waits {w1:0.0} ms for its own; each done once ({sum})"); }
            // ---- a save writes a ship's blocks anew only when they have changed, and then does
            Vessels.Clear(); var car = BuildCar("Car"); Vessels.Add(car); byte[] Save() => VesselSaveBlocks(car); var b1 = Save(); var b2 = Save(); var cell = car.Cells().First(); car.Set(cell.x, cell.y + 9, cell.z, GameAssets.BlockReg.Id("stone")); var b3 = Save(); Check(ReferenceEquals(b1, b2) && !ReferenceEquals(b2, b3) && !b2.AsSpan().SequenceEqual(b3), $"saved twice its blocks are written once; with a block more, again");
        }
        finally { P.on = wasOn; Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
        static byte[] VesselSaveBlocks(Vessel v) { VesselSave.Take((w, e) => { }); return v.SavedAs?.data; }
        static double TerrainHigh(V3 d) { d = M.Nrm(d); TerrainGen.Land(d.X, d.Y, d.Z, 0); return TerrainGen.gH; }
    }
}
