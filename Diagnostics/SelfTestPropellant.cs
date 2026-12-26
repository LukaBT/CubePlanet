using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    static readonly List<Chunk> landMade = new(); static int landB, landF, landX, landY, landZ;
    static BlockPos OnLand(int x, int y, int z) => new(false, landB, landF, landX + x, landY + y, landZ + z);
    /// <summary>Another world, by name, with a piece of its land loaded round a dry place (y 0: the first free cell over the ground there), so many blocks each way.</summary>
    static void LandOf(string name, int wide, int deep = 20, int high = 20)
    {
        LeaveLand(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(name, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); landB = -1;
        for (int t = 0; t < 60000 && landB < 0; t++)
        {
            double y = 1 - 2 * (t + .5) / 60000, q = Math.Sqrt(1 - y * y); V3 u = new(q * Math.Cos(2.39996 * t), y, q * Math.Sin(2.39996 * t)); if (Math.Abs(y) > .3) continue; TerrainGen.Terrain(u.X, u.Y, u.Z, 40); double h = TerrainGen.gH; if (h < 5) continue; V3 g = u * (World.R + h + 1);
            int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int xx = PX, zz = PZ; if (xx < 100 || zz < 100 || xx > bands[b].fc * 32 - 100 || zz > bands[b].fc * 32 - 100) continue; (landB, landF, landX, landY, landZ) = (b, PF, xx, PY, zz);
        }
        if (landB < 0) throw new Exception($"{name}: no land found");
        for (int cx = (landX - wide) >> 5; cx <= (landX + wide) >> 5; cx++) for (int cz = (landZ - wide) >> 5; cz <= (landZ + wide) >> 5; cz++) for (int cy = (landY - deep) >> 5; cy <= (landY + high) >> 5; cy++) { var c = new Chunk { key = ck(landB, landF, cx, cy, cz), band = landB, face = landF, cx = cx, cy = cy, cz = cz }; AddChunk(c); landMade.Add(c); }
        Parallel.ForEach(landMade, c => ChunkGenerator.Ensure(c)); foreach (var c in landMade) c.built = true;
    }
    static void LeaveLand()
    {
        Vessels.Clear(); GasRooms.Reset(); foreach (var c in landMade) FreeChunk(c); landMade.Clear(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); WaterSim.Forget(); Frost.Forget();
    }
    static void HomeAgain() { LeaveLand(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }

    /// <summary>Rockets put down where the air is thicker than their walls hold (1.5 bar for plates): the gas in their tanks follows the outside's pressure, nothing bursts or runs out, on the way up and down either; a room
    /// closed in Venus's hot air holds that air.</summary>
    static void ThickAirTest()
    {
        try
        {
            foreach (string w in new[] { "venus", "titan", "earth", "moon" })
            {
                LeaveLand(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(w, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); V3 up = M.Nrm(new V3(.3, .5, .8)), ez = M.Nrm(M.Cross(new V3(0, 1, 0), up)) * -1; TerrainGen.Terrain(up.X, up.Y, up.Z, 40); double h = World.R + Math.Max(0, TerrainGen.gH) + 40;
                var bad = new List<string>(); var air = new List<string>(); int tanks = 0, cabins = 0, bursts = GasRooms.BlowOuts; double least = 1e9, bar = Atmosphere.Outside(h).Bar; Vessel ship = null;
                foreach (var d in Hangar.All.Where(d => d.Home == Hangar.Home.Rocket && d.Name is not ("Returning Booster Rocket" or "Starship Tanker")).OrderBy(d => d.Name == "Starship"))
                {
                    Vessels.Clear(); GasRooms.Reset(); var l = d.Build(new Hangar.Pose(up * h, M.Cross(up, ez), up, ez, 1000)); foreach (var v in l) v.Asleep = true; ship = l[0]; double kg = ship.LumpMass;
                    for (int i = 0; i < 40; i++) { BlockActions.Tick(.1); GasRooms.Work(5); }
                    foreach (var r in GasRooms.All.Values) { if (r.Propellant) { tanks++; least = Math.Min(least, r.Bar - r.Outside); } else { cabins++; double o2 = r.C.PartialBar(Substance.O2, r.Volume); air.Add($"{d.Name} {r.Bar:0.00}"); if (r.Bar is < .95 or > 1.1 || o2 is < .19 or > .24) bad.Add($"{d.Name}: the air in its cabin {r.Bar:0.00} bar, oxygen {o2:0.00} (its weakest wall {DEFS[r.Weak.Id]?.Name} at {r.Weak.X},{r.Weak.Y},{r.Weak.Z}, {r.WeakIn:0.#})"); } if (r.Leaking || r.Bar < r.Outside - r.WeakIn) bad.Add($"{d.Name}: a room of {r.Free:0} m3 {r.Bar:0.0} bar, {r.Holes} holes"); }
                    VesselPhysics.WeighTanks(ship); if (Math.Abs(ship.LumpMass - kg) > 1) bad.Add($"{d.Name}: {kg:0} kg in its tanks, then {ship.LumpMass:0}");
                }
                Check(bad.Count == 0 && GasRooms.BlowOuts == bursts && tanks >= 12 && cabins >= 4 && least > -.02 * Math.Max(1, bar), $"{w}, {bar:0.00} bar outside: the {tanks} tanks and {cabins} cabins of its rockets hold ({least:0.000} bar against the outside at the least), one breathes in them as at home ({string.Join(", ", air)} bar){(bad.Count > 0 ? ": " + string.Join("; ", bad) : "")}");
                if (w != "venus") continue;
                // up out of the air and down again, its engines emptying the tanks: nothing bursts; what they weigh is their liquid's alone
                double top = LaunchAutopilot.AirTop, most = 0; var bay = GasRooms.All.Values.First(r => !r.Propellant); foreach (bool down in new[] { false, true }) for (int i = 0; i <= 300; i++)
                    {
                        double a = (down ? 300 - i : i) / 300.0; ship.Pos = up * (h + top * 1.05 * a); foreach (var r in GasRooms.All.Values) if (r.Propellant) r.Water *= .995; BlockActions.Tick(1); foreach (var r in GasRooms.All.Values) if (r.Propellant) most = Math.Max(most, r.Bar - r.Outside);
                    }
                var t2 = GasRooms.All.Values.Where(r => r.Propellant).ToList(); Check(t2.Count == 4 && t2.All(r => !r.Leaking && r.Bar > r.Outside - .2 && r.Water > 0) && most < 1.6, $"a Starship up out of Venus's air and back ({top / 1000:0} km), its tanks emptied to {t2.Average(r => r.PoolVolume / r.Free) * 100:0} %: none burst (at most {most:0.00} bar over the outside); with {t2.Min(r => r.Bar):0} bar of its air let in again");
                Check(!bay.Leaking && bay.Bar is > .95 and < 1.1 && bay.WeakIn >= 100 - 1e-9 && GasRooms.BlowOuts == bursts, $"its crew space all that way: {bay.Bar:0.00} bar inside, {bay.Outside:0} outside, its walls hold {bay.WeakIn:0}");
                double t0 = bay.Temp; for (int i = 0; i < 60; i++) GasRooms.HeatStep(60); Check(bay.Temp - t0 is > 1 and < 20 && !bay.Leaking, $"at {GasRooms.OutsideT(bay.Valve) - 273.15:0} C outside its crew space gets {bay.Temp - t0:0.0} C warmer in an hour");
                TitaniumRoom(up * h, M.Cross(up, ez), up, ez);
                Thicken(up * h, M.Cross(up, ez), up, ez, ship.Mass - ship.LumpMass);
            }
        }
        finally { HomeAgain(); }
    }

    /// <summary>A room of titanium plates with its valve in the wall holds ordinary air in Venus's; one of aluminium plates is pushed in.</summary>
    static void TitaniumRoom(V3 at, V3 ex, V3 ey, V3 ez)
    {
        var said = new List<string>(); bool ok = true; foreach (string n in new[] { "titanium_plate", "aluminium_plate" })
        {
            Vessels.Clear(); GasRooms.Reset(); int bursts = GasRooms.BlowOuts, plate = GameAssets.BlockReg.Id(n), valve = GameAssets.BlockReg.Id("valve"); var v = new Vessel { Name = "Room", Asleep = true, Ex = ex, Ey = ey, Ez = ez, Pos = at };
            for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++)
            {
                int edge = (x is 0 or 4 ? 1 : 0) + (y is 0 or 4 ? 1 : 0) + (z is 0 or 4 ? 1 : 0); if (edge == 0) continue; if (edge > 1) { v.Set(x, y, z, GameAssets.BlockReg.Id("pipe_feedthrough")); continue; }
                if (x == 0 && y == 2 && z == 2) { v.Set(x, y, z, valve, 0, new BlockEntity(default, valve, DEFS[valve].State)); continue; }
                v.Set(x, y, z, plate, DemoWorld.PlateFacing(plate, x == 0 ? "west" : x == 4 ? "east" : y == 0 ? "down" : y == 4 ? "up" : z == 0 ? "north" : "south"));
            }
            Vessels.Add(v); var r = GasRooms.Form(v.At(0, 2, 2)); if (r == null) { ok = false; said.Add($"{n}: no room"); continue; } r.Vent = false; r.SetAir(Regulator.Bar); double most = r.Bar; if (n == "aluminium_plate") { r.Write(new Contents()); r.Set(Gas.Air, r.MolAt(Regulator.Bar)); }
            for (int i = 0; i < 30; i++) { BlockActions.Tick(.1); GasRooms.Work(5); }
            bool stood = GasRooms.BlowOuts == bursts && !r.Leaking; ok &= stood == (n == "titanium_plate"); said.Add($"{DEFS[plate].Name} {(stood ? $"holds {r.Bar:0.00} bar" : "is pushed in")}");
        }
        Check(ok, $"a room of plates there, {Atmosphere.Outside(at.Len).Bar:0} bar outside: {string.Join(", ", said)}");
    }

    /// <summary>A Starship of light walls in thick air has more nitrogen in its crew space than one would breathe; its frame's THICKEN WALLS changes them block for block, no hole on the way, and weighs what the thick ones do.</summary>
    static void Thicken(V3 at, V3 ex, V3 ey, V3 ez, double thickKg)
    {
        Vessels.Clear(); GasRooms.Reset(); int bursts = GasRooms.BlowOuts; var v = DemoWorld.BuildStarship(at, ex, ey, ez, 100000, 100000, 0, out string rep); if (v == null) { Check(false, "the light Starship builds: " + rep); return; }
        void Tick(int n) { for (int i = 0; i < n; i++) { BlockActions.Tick(.1); GasRooms.Work(5); } } Tick(20);
        var bay = GasRooms.All.Values.First(r => !r.Propellant); double was = bay.Bar, thinKg = v.Mass - v.LumpMass, holds = bay.WeakIn; var fe = v.Entity(0, 1, 0); var beh = (HullFrameBehavior)BEH[fe.BlockId]; string text0 = beh.UiText(fe, "build_text"); int blocks = v.Count;
        beh.UiSet(fe, "thick", 1); string text1 = beh.UiText(fe, "build_text"); for (int i = 0; i < 400 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1); Tick(30);
        bay = GasRooms.All.Values.First(r => !r.Propellant); double kg = v.Mass - v.LumpMass; string text2 = beh.UiText(fe, "build_text"); bay.SetAir(Regulator.Bar); Tick(20);
        Check(was > 80 && holds < 2 && text1 == "STOP" && text2 == text0 && v.Count == blocks && !bay.Leaking && GasRooms.BlowOuts == bursts && bay.WeakIn >= 100 - 1e-9 && bay.Bar is > .95 and < 1.1 && kg > thinKg + 50000 && Math.Abs(kg - thickKg) < 1000,
            $"a light one there: {was:0} bar in its crew space, walls for {holds:0.0}; {text0}, thick asked for: {text1}, done: {text2}, {(kg - thinKg) / 1000:0} t heavier ({kg / 1000:0} t empty, one built thick {thickKg / 1000:0}), walls for {bay.WeakIn:0} bar (weakest {DEFS[bay.Weak.Id]?.Name}), {bay.Bar:0.00} bar held");
    }

    /// <summary>A tanker's tanks broken open: what is in them runs out through the hole as fast as its height drives it, no further down than the hole, lies on the ground as liquid, and boils away where it is too warm for
    /// it (Earth) or there is no air (the Moon), and stays where it is cold enough (Titan). None is made or lost on the way.</summary>
    static void BrokenTankTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int wall = Id("tank_wall"), port = Id("tank_port"); var beh = (TankPortBehavior)BEH[port];
        // a box of 3 x 3 x so many inside, on the ground (its bottom wall y 0), its port in the west wall
        (Vessel v, GasRoom r) Tank(int tall, int prop, V3 at, V3 up)
        {
            V3 ex = M.Nrm(M.Cross(up, new V3(.3, .9, .1))); var v = new Vessel { Name = "Tank", Asleep = true, Ex = ex, Ey = up, Ez = M.Cross(ex, up) }; v.Pos = at - v.Ex * .5 - v.Ez * .5; for (int x = -2; x <= 2; x++) for (int y = 0; y <= tall + 1; y++) for (int z = -2; z <= 2; z++) if (Math.Abs(x) == 2 || Math.Abs(z) == 2 || y == 0 || y == tall + 1) v.Set(x, y, z, wall);
            v.Set(-2, 1, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); v.Entity(-2, 1, 0).SetNum("prop", prop); Vessels.Add(v); var r = GasRooms.Form(v.At(-2, 1, 0)); beh.UiSet(v.Entity(-2, 1, 0), "fill", 1); VesselPhysics.WeighTanks(v); return (v, r);
        }
        void Settle() { for (int i = 0; i < 20; i++) GasRooms.Work(1000); }
        int Lying(int liq) { int n = 0; foreach (var c in landMade) for (int i = 0; i < c.d.Length; i++) if (c.d[i] == liq) { int x = c.cx * 32 + (i & 31), z = c.cz * 32 + (i >> 5 & 31), y = c.cy * 32 + (i >> 10); n += WaterSim.Wl(Wcell(c.band, c.face, x, y, z)); } return n; }
        double water0 = WaterSim.Reservoir; void Run(double secs) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); GasRooms.Work(5); WaterSim.WaterTick(.1); if (((int)Math.Round(t * 10) & 1) == 0) WaterSim.WaterStep(); } }
        bool wasOn = P.on; try
        {
            P.on = false; foreach (var (name, prop) in new[] { ("earth", 2), ("titan", 2), ("moon", 1) })
            {
                LandOf(name, 40); if (name == "titan") for (int x = -18; x <= 18; x++) for (int z = -18; z <= 18; z++) for (int y = -1; y < 16; y++) SetCell(landB, landF, landX + x, landY + y, landZ + z, y < 0 || y < 2 && (Math.Abs(x) == 18 || Math.Abs(z) == 18) ? Id("stone") : 0); // (a flat floor: it lies on a slope)
                Settle(); int liq = TankPortBehavior.LiquidOf(TankPortBehavior.Props[prop]); int lay0 = Lying(liq); V3 at = OnLand(0, 0, 0).Center, up = M.Nrm(at); var (v, r) = Tank(8, prop, at - up * .5, up); double all = r.Water, mass = v.Mass; double g = r.G;
                v.Set(2, 3, 0, 0); Settle(); bool open = r.Leaking && r.Holes == 1; double s0 = r.SurfaceY; Run(1); double out1 = all - r.Water, want = .6 * Math.Sqrt(2 * g * (s0 - 3.5)) / GasRoom.Unit; bool cold = name == "titan";
                Run(9); int lies = Lying(liq) - lay0; double weighs = mass - v.Mass, gone = (all - r.Water) * GasRoom.Unit * LiquidDensity[liq]; double sum = r.Water + lies + Pouring.InAir + Pouring.Lost;
                Check(open && (name == "moon" ? out1 > want : Math.Abs(out1 - want) < want * .25) && lies > 20 && weighs > 0 && Math.Abs(weighs - gone) < gone * .2, $"{name}: a tank of {all * GasRoom.Unit:0} m3 of {DEFS[liq].Name.ToLowerInvariant()} with a hole {s0 - 3.5:0.0} m down: {out1:0} units out in the first second (its height alone drives {want:0}), after 10 s {lies} lie on the ground, {r.Water:0} are left, the vessel {weighs / 1000:0.0} t lighter");
                Run(cold ? 60 : 150); int late = Lying(liq) - lay0; double surf = r.SurfaceY;
                if (cold) Check(surf is > 2.99 and < 3.3 && r.Leaking && late > .97 * (all - r.Water) && Math.Abs(sum - all) < 3 && Pouring.Lost < 3, $"on Titan none of it boils: it stands at the hole's edge in the tank (level {surf:0.00}), {late} of the {all - r.Water:0} units that ran out lie on the ground");
                else Check(r.Water < 1 && late < 12, $"{name}: {(name == "moon" ? "without air" : "in the warm")} all of it is gone after 160 s: {r.Water:0} units in the tank, {late} on the ground");
                if (!cold) continue;
                // saved while it stands open, and loaded: as much in it; its port broken as well, at the bottom: the rest runs out
                double left = r.Water; var j = System.Text.Json.Nodes.JsonNode.Parse(GasRooms.Save().ToJsonString()); GasRooms.Load(j); for (int i = 0; i < 30; i++) { GasRooms.Work(1000); GasRooms.Tick(.1); } r = GasRooms.All.Values.First(); bool kept = left - r.Water is > -.01 and < 4 && left > 100 && r.Leaking && r.Holds == liq;
                VesselEditing.Break(v, -2, 1, 0); v.Asleep = true; Settle(); Run(90); Check(kept && (!GasRooms.All.Values.Any(q => q.Water > .1)) && v.LumpMass < 10, $"saved and loaded there are {left:0} units in it still; its port broken out of its bottom, the rest runs out ({GasRooms.All.Values.Sum(q => q.Water):0} left)");
                // a tank block broken by hand
                Vessels.Clear(); GasRooms.Reset(); int before = Lying(liq), block = Id("liquid_methane_tank"); var tb = OnLand(8, 0, 8); tb.Set(block); var te = BlockStates.EntityOrNew(tb, block); double cap = DEFS[block].Vessel.Tank.Capacity; te.SetNum("fill", cap); BlockActions.Break(tb); Run(20); int more = Lying(liq) - before; double units = cap / (GasRoom.Unit * LiquidDensity[liq]);
                Check(tb.Id != block && Math.Abs(more - units) < 2, $"a tank block of {cap:0} kg broken: {more} units of its methane lie there ({units:0.0} were in it)");
            }
            // ---- a round hull: its hole's height is counted up the hull
            LandOf("titan", 20); { V3 at = OnLand(0, 2, 0).Center, up = M.Nrm(at), ez = M.Nrm(M.Cross(new V3(0, 1, 0), up)); var ship = DemoWorld.BuildStarship(at, M.Cross(up, ez), up, ez, 400000, 200000, 0, out string rep); if (ship == null) { Check(false, rep); return; } ship.Asleep = true; Run(1); GasRoom low = GasRooms.All.Values.Where(q => q.Propellant).OrderBy(q => q.SurfaceY).First(); double s0 = low.SurfaceY, kg = ship.LumpMass; int hole = (int)s0 - 3;
              VesselEditing.Break(ship, Vessel.RX, 0, hole - ship.Ring.Z0 is var z && z == Math.Floor(z) ? (int)z : hole); ship.Asleep = true; Settle(); double bottom = 0; bool out1 = low.Leaking && GasRooms.HoleOut(low, low.HoleCells[0], out _, out _, out bottom); Run(150); Check(out1 && bottom < s0 - 1.5 && low.SurfaceY - bottom is > -.01 and < .9 && !GasRooms.All.Values.Any(q => q != low && q.Leaking) && ship.LumpMass < kg - 20000, $"a Starship on Titan, a panel out of its hull {s0 - bottom:0.0} m under the oxygen's surface: it sinks toward the hole's edge ({low.SurfaceY - bottom:0.00} m over its edge), {(kg - ship.LumpMass) / 1000:0} t of it gone; its other tanks are whole"); }
            // ---- weightless, far out: the pressure in it pushes it out, whichever wall is open; nothing lies anywhere
            LeaveLand(); World.InitWorldData(300000, 1337, World.TerrainLatest); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; V3 u2 = new(0, 1, 0); var (vs, rs) = Tank(8, 1, u2 * (World.R * 3), u2); vs.Asleep = false; vs.Vel = new V3(Math.Sqrt(PlanetBody.Gravity(World.R * 3) * World.R * 3), 0, 0); double full = rs.Water;
            vs.Set(0, 9, 0, 0); Settle(); Run(5); double five = rs.Water; Run(60); Check(rs.Leaking && five < full * .97 && five > full * .2 && rs.Water < full * .05, $"in space a hole in its top: {full - five:0} of {full:0} units out in 5 s, {rs.Water:0} left after a minute");
            // ---- the wall between two tanks broken: the bigger pool stays, the other liquid runs out; none of it just goes
            { Vessels.Clear(); GasRooms.Reset(); Pouring.Clear(); var (vt, ra) = Tank(9, 1, u2 * (World.R * 3), u2); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) vt.Set(x, 4, z, wall); vt.Set(-2, 7, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); vt.Entity(-2, 7, 0).SetNum("prop", 2); Settle(); GasRooms.Tick(.1); Settle();
              var rb = GasRooms.Form(vt.At(-2, 7, 0)); beh.UiSet(vt.Entity(-2, 7, 0), "fill", 1); double oxy = ra.Water, meth = rb?.Water ?? 0; vt.Set(0, 4, 0, 0); Settle(); GasRooms.Tick(.1); Settle(); double inIt = GasRooms.All.Values.Sum(q => q.Water); Check(oxy > 100 && meth > oxy && GasRooms.All.Values.Count(q => q.Water > 0) == 1 && GasRooms.All.Values.Any(q => q.Holds == LiquidMethane) && Math.Abs(inIt - meth) < 1 && Math.Abs(Pouring.InAir - oxy) < 2, $"the wall between {oxy:0} units of oxygen and {meth:0} of methane over it broken: {inIt:0} units of methane stay, {Pouring.InAir:0} of oxygen run out"); }
            // ---- who gets into a full tank is in its liquid, over it not
            Vessels.Clear(); GasRooms.Reset(); var (vp, rp) = Tank(8, 1, u2 * (World.R * 3), u2); rp.Water *= .5; V3 In(double y) => vp.ToWorld(new V3(.5, y, .5)); Check(GasRooms.PoolAt(In(2)) == rp.Holds && GasRooms.PoolAt(In(4.8)) == rp.Holds && GasRooms.PoolAt(In(5.3)) == 0 && GasRooms.PoolAt(In(12)) == 0, "half full, the liquid is in its lower half: in it at 2 and 4.8 m up, not at 5.3");
        }
        finally { P.on = wasOn; HomeAgain(); WaterSim.Reservoir = water0; }
    }
}
