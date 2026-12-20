namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A loose moon (under 200 m: a body of plain cubes, <see cref="LooseMoon"/>): its making, digging and building, a sealed cave with machines, saving, explosions, a ship built on it and let go, and
    /// a Starship down onto it.</summary>
    static void LooseMoonTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); bool wasOn = P.on; string root = WorldSave.Root, dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_loose_" + Environment.ProcessId); Travel.Headless = true; bool loud = MoonPilot.Loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") != null;
        var pockets = (PlayerInventory.Hotbar.ToArray(), PlayerInventory.Main.ToArray()); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        Vessel Enter(PlanetDef d) { World.InitWorldData(0, 0, 3, d); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; return LooseMoon.Here; }
        static ulong Sum(Vessel v) { ulong s = 0; foreach (var c in v.Chunks.Values.OrderBy(c => c.CY * 1000003L + c.CZ * 1009 + c.CX)) { s = s * 31 + (ulong)c.Count; if ((c.CX + c.CY * 3 + c.CZ * 7) % 5 == 0) foreach (ushort b in c.Ids) s = s * 1099511628211 + b; } return s; }
        try
        {
            // ---- made from its values
            var def = Universe.Find("414:0:3:1", out _); WorldSave.ResetWorldState(); GasRooms.Reset(); P.on = false; var v = Enter(def); var watch = System.Diagnostics.Stopwatch.StartNew(); var again = World.Moon.Make(); double ms = watch.Elapsed.TotalMilliseconds; bool same = Sum(again) == Sum(v); long ores = 0, deep = 0; foreach (var c in again.Chunks.Values.Where(c => c.Full).Take(60)) foreach (ushort b in c.Ids) { deep++; if (b != Blocks.Stone && b != Blocks.PackedIce) ores++; }
            double ball = 4 / 3.0 * Math.PI * Math.Pow(def.GameRadius, 3); Check(def.Shape == MoonShape.Rock && v != null && same && v.Count / ball is > .6 and < 1.5 && v.Chunks.Values.All(c => c.CX > -20) && ores / (double)deep is > .01 and < .08, $"a loose moon of {def.GameRadius:0} m: {v?.Count:N0} blocks in {ms:0} ms, always the same; ores {100.0 * ores / Math.Max(1, deep):0.0} % of its inside");
            // the biggest there is
            PlanetDef big = null; for (long s = 0; s < 4000 && big == null; s++) foreach (var p in Universe.Planets(414, s)) foreach (var m in Universe.Moons(p)) if (m.Shape == MoonShape.Rock && m.GameRadius > 188) big ??= m;
            long had = GC.GetTotalMemory(true); watch.Restart(); var bv = big == null ? null : Enter(big); ms = watch.Elapsed.TotalMilliseconds; double mb = (GC.GetTotalMemory(true) - had) / 1048576.0; Check(bv != null && bv.Count > 15_000_000 && ms < 6000 && mb < 600, $"the biggest, {big?.Text} of {big?.GameRadius:0} m: {bv?.Count:N0} blocks, its world ready in {ms:0} ms, {mb:0} MB");

            // ---- dug into, built on
            v = Enter(def); if (Directory.Exists(dir)) Directory.Delete(dir, true); WorldSave.Home = WorldSave.Current = dir; WorldSave.CurrentName = "loose"; WorldSave.HomeBody = World.Planet.Name; Orrery.Step(new V3());
            int top = (int)World.Moon.Most + 4; while (v.Get(0, top, 0) == 0) top--; long n0 = v.Count; int made0 = v.Made().Count(), f = top - 12;
            for (int y = top; y > f + 3; y--) VesselEditing.Break(v, 0, y, 0); for (int x = -2; x <= 2; x++) for (int y = f; y <= f + 3; y++) for (int z = -2; z <= 2; z++) VesselEditing.Break(v, x, y, z); int dug = top - f - 3 + 100; bool empty = v.Get(0, f, 0) == 0 && v.Get(1, f + 2, 1) == 0 && v.Get(0, f - 1, 0) != 0 && v.Get(3, f, 0) != 0;
            Check(empty && n0 - v.Count == dug && Vessels.All.Count == 1 && v.Vel.Len == 0 && made0 == 0, $"a shaft and a cave 12 m down dug into it: {n0 - v.Count} blocks out of {dug}; it is still one body at rest");

            // ---- a sealed cave: a hatch's worth of rock back in the shaft, a valve in it, a compressor over it with a tank
            void Put(int x, int y, int z, string n, string facing = null) { int id = Id(n); var d = DEFS[id]; int st = 0; if (facing != null && d.State.Find("facing") is { } q) st = (int)q.With(0, Array.IndexOf(q.Values, facing)); v.Set(x, y, z, id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null); }
            BlockEntity E(int x, int y, int z) => BlockStates.Entity(v.At(x, y, z));
            for (int x = 3; x <= 8; x++) VesselEditing.Break(v, x, f + 1, 0); VesselEditing.Break(v, 4, f + 1, 1); VesselEditing.Break(v, 4, f + 2, 1); VesselEditing.Break(v, 4, f + 1, 2); var open = GasRooms.Form(v.At(0, f, 0)); Put(0, f + 4, 0, "stone"); Put(3, f + 1, 0, "valve");
            Put(4, f + 1, 0, "gas_compressor", "west"); Put(5, f + 1, 0, "gas_pipe"); Put(6, f + 1, 0, "tank"); Put(4, f + 1, 1, "fuel_cell"); Put(4, f + 1, 2, "tank"); Put(4, f + 2, 1, "tank");
            void Gas_(int x, int y, int z, int g, double mol) { var e = E(x, y, z); e.SetNum("gas", g); e.SetNum("mol", mol); } Gas_(6, f + 1, 0, Gas.Oxygen, 1000); Gas_(4, f + 1, 2, Gas.Hydrogen, 500); Gas_(4, f + 2, 1, Gas.Oxygen, 500); var gc = E(4, f + 1, 0); gc.SetNum("target", 1); gc.SetNum("on", 1);
            var room = GasRooms.Form(v.At(3, f + 1, 0)); Ticks(300); double inRoom = room?.Mol ?? 0, moved = 1000 - new TankStore(E(6, f + 1, 0)).Mol;
            Check(open == null && room != null && room.Bar > .95 && moved > 50 && Math.Abs(moved - inRoom) < 1e-6, $"the cave closed with a block of stone holds air: a compressor, run by a fuel cell, fills it through a valve with {inRoom:0} mol ({room?.Bar:0.00} bar); open to space it was no room");

            // ---- a solar panel and a battery on its ground, on the side in the sun
            V3 sun = Sky.SUN; int face = 0; for (int k = 1; k < 6; k++) if (Cube.DX[k] * sun.X + Cube.DY[k] * sun.Y + Cube.DZ[k] * sun.Z > Cube.DX[face] * sun.X + Cube.DY[face] * sun.Y + Cube.DZ[face] * sun.Z) face = k; int Tip(int dx, int dy, int dz) { int t = (int)World.Moon.Most + 4; while (v.Get(dx * t, dy * t, dz * t) == 0) t--; return t; }
            int up2 = Tip(0, 1, 0) + 1, bx = 8; while (v.Get(bx, up2, 8) != 0) up2++; while (v.Get(bx, up2 - 1, 8) == 0) up2--; bool put = VesselEditing.Place(v, bx, up2, 8, Id("battery"), new V3(0, -1, 0), out string why); int chest = Id("chest"); bool put2 = VesselEditing.Place(v, bx, up2 + 1, 8, chest, new V3(0, -1, 0), out string why2); if (E(bx, up2, 8) is { } bat) bat.SetNum("energy", 123);
            Check(put && put2 && v.Get(bx, up2, 8) == Id("battery") && E(bx, up2, 8) != null && E(bx, up2 + 1, 8) != null, $"a battery and a chest set on its ground by hand {why} {why2}");

            // ---- saved, left, opened again
            long count = v.Count; int made = v.Made().Count(); ulong before = Sum(v); double bar = room?.Mol ?? 0; WorldSave.Save(); long bytes = new FileInfo(Path.Combine(dir, "vessels", $"v.{LooseMoon.Id}.bin")).Length; World.Leave(); string there = WorldSave.Enter(dir); var j = WorldSave.ReadInfo(there); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(there); WorldSave.Current = there; v = LooseMoon.Here; Ticks(3);
            var r2 = GasRooms.All.Values.FirstOrDefault(); Check(v != null && v.Count == count && v.Made().Count() == made && Sum(v) == before && Math.Abs((E(bx, up2, 8)?.Num("energy") ?? 0) - 123) < 1e-6 && Math.Abs((r2?.Mol ?? 0) - bar) < 1 && Vessels.All.Count == 1, $"saved ({bytes / 1024.0:0.0} kB: only what was changed) and opened again: every block, the battery's 123 E and the cave's air ({r2?.Mol:0} mol) are there");

            // ---- TNT
            int hole = Tip(0, -1, 0); n0 = v.Count; Explosions.Clear(); Explosions.Detonate(v.ToWorld(new V3(.5, -hole - .5, .5)), 1600); Explosions.Finish(); Ticks(2); long gone = n0 - v.Count; int deepest = hole - Tip(0, -1, 0); Check(gone is > 60 and < 900 && Vessels.All.Count(o => o.Rock != null) == 1 && v.Vel.Len == 0 && deepest is > 0 and < 24, $"1,600 kg of TNT on its ground: a crater of {gone} blocks, {deepest} m deep, the moon stays whole and where it was ({Vessels.All.Count - 1} pieces thrown off)"); foreach (var o in Vessels.All.Where(o => o.Rock == null).ToList()) Vessels.Remove(o);

            // ---- a ship built on it stands on a decoupler and is let go with Space
            { int x = -8, z = -8, y = (int)World.Moon.Most + 4; while (v.Get(x, y, z) == 0) y--; y++; int dec = Id("decoupler"); Put(x, y, z, "decoupler", DEFS[dec].State.Find("facing") is { } q && q.Values.Contains("up") ? "up" : null); Put(x, y + 1, z, "steel_plate"); Put(x, y + 2, z, "command_pod"); n0 = v.Count; P.on = true; Pilot.Sit(v, x, y + 2, z); string said = VesselSplit.Stage(v); var ship = Pilot.V;
              Check(ship != null && ship.Rock == null && ship.Count is 2 or 3 && v.Count == n0 - ship.Count && Pilot.Seated, $"a ship built on it, let go from its seat: {ship?.Count} blocks with their pilot, a vessel of its own ({said})"); if (Pilot.Seated) Pilot.Leave(); P.ride = null; P.on = false; foreach (var o in Vessels.All.Where(o => o.Rock == null).ToList()) Vessels.Remove(o); }

            // ---- a Starship comes down on it
            {
                V3 u = M.Nrm(new V3(.1, 1, .15)), fwd = M.Nrm(M.Cross(u, new V3(1, 0, 0))); var ss = DemoWorld.BuildStarship(u * (World.Moon.Most + 60), u, fwd, M.Cross(u, fwd), 1000, 100000, 0, out _); ss.Asleep = false; VesselSplit.Stage(ss); VesselSplit.Stage(ss); ss.Throttle = 0; var ship = Vessels.All.First(o => VesselPhysics.Get(o).Pod != null); foreach (var o in Vessels.All.Where(o => o != ship && o.Rock == null).ToList()) Vessels.Remove(o);
                V3 c = ship.ToWorld(ship.CoM); ship.Pos += u * (World.Moon.Most + 130 - c.Len); ship.Vel = ship.AngVel = new V3(); ship.RefreshContents(); VesselPhysics.WeighTanks(ship); int blocks = ship.Count; n0 = v.Count; double have = LaunchAutopilot.DvLeft(ship, true); bool ok = MoonPilot.TouchDown(ship, out string w); double t = 0, hard = 0; while (MoonPilot.V != null && t < 3000) { VesselPhysics.Tick(.1); t += .1; if (VesselPhysics.Last.Contacts > 0) hard = Math.Max(hard, ship.Vel.Len); } for (int i = 0; i < 100; i++) VesselPhysics.Tick(.1);
                V3 side = new(0, 1, 0); foreach (int k in Enumerable.Range(0, 6)) { V3 q = new(Cube.DX[k], Cube.DY[k], Cube.DZ[k]); if (M.Dot(q, ship.Ey) > M.Dot(side, ship.Ey)) side = q; } double lean = Math.Acos(Math.Clamp(M.Dot(ship.Ey, side), -1, 1)) * 180 / Math.PI;
                Check(ok && MoonPilot.Phase == MoonPilot.Done && lean < 6 && ship.Vel.Len < .05 && ship.Asleep && ship.Count >= blocks /* (its legs out) */ && v.Count == n0, $"a Starship of {ship.Mass / 1000:0} t touches down on it in {t / 60:0} minutes, leaning {lean:0.0} degrees, {Math.Max(0, have - LaunchAutopilot.DvLeft(ship, true)):0} m/s spent, nothing broken{(ok ? "" : ": " + w)}{(MoonPilot.Phase == MoonPilot.Failed ? "; " + MoonPilot.State : "")}"); if (loud) Console.WriteLine($"     phase {MoonPilot.Phase}, {ship.Vel.Len:0.0000} m/s, asleep {ship.Asleep}, blocks {ship.Count} of {blocks}, the moon's {v.Count} of {n0}, met the ground at {hard:0.00} m/s");
                // and away again, into the orbit round its planet
                P.on = true; { var (x, y, z) = VesselPhysics.Get(ship).Pod.Value; Pilot.Sit(ship, x, y, z); } ok = MoonPilot.FlyAway(ship, out w); t = 0; string from = World.Planet.Name; int id = ship.Id; while (World.Planet.Name == from && t < 3000) { double dt = Math.Min(5, MoonPilot.MaxDt); VesselPhysics.Tick(dt); t += dt; Travel.Check(); } ship = Vessels.ById(id); var el = ship == null ? default : OrbitPlan.Of(ship.ToWorld(ship.CoM), ship.Vel);
                Check(ok && ship != null && World.Planet.Name == def.Round.Planet.Name && ship.Count >= blocks && el.Ecc < .3 && el.PeriAlt > 100000, $"and flies off it, out into an orbit of {el.PeriAlt / 1000:0} x {el.ApoAlt / 1000:0} km round {World.Planet.Name}{(ok ? "" : ": " + w)}");
            }
        }
        finally
        {
            pockets.Item1.CopyTo(PlayerInventory.Hotbar, 0); pockets.Item2.CopyTo(PlayerInventory.Main, 0); if (Pilot.Seated) Pilot.Leave(); MoonPilot.Abort(); Explosions.Clear(); Travel.Headless = false; WorldSave.ResetWorldState(); GasRooms.Reset(); WorldSave.Current = WorldSave.Home = null; WorldSave.Root = root; P.on = wasOn; P.ride = null; P.space = P.fly = false; P.vel = P.vh = new V3(); P.vu = 0; World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; try { Directory.Delete(dir, true); } catch { }
        }
    }
}
