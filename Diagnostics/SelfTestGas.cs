namespace CubePlanet;

public static partial class SelfTest
{
    // the atmosphere (pressure by height, presets, sealed rooms), big gas tanks (forming with a block inside, purge, save, burst), the gas
    // compressor (vacuum pump, filling a room with hydrogen, a 200 bar bottle machines cannot fill), its screen (typed target, buttons)
    // FLUIDS.md step 1: substances, phases, labels; carbon dioxide turning liquid in a high-pressure tank; old saves
    static void FluidsInWorld(Action clear, Action<int, int, int, string, string> put, Func<int, int, int, BlockEntity> e, Func<int, int, int, BlockPos> at)
    {
        double co2 = Substance.VapourBar(Substance.CO2, 293.15), o2 = Substance.VapourBar(Substance.O2, 90.19), n2 = Substance.VapourBar(Substance.N2, 77.36);
        Check(Math.Abs(co2 - 57.3) < 1 && Math.Abs(o2 - 1.01325) < 1e-9 && Math.Abs(n2 - 1.01325) < 1e-9 && !Substance.Condensable(Substance.O2, 293) && !Substance.Condensable(Substance.H2, 293) && !Substance.Condensable(Substance.N2, 293)
              && double.IsPositiveInfinity(Substance.VapourBar(Substance.O2, 200)),
              $"vapour pressure: carbon dioxide {co2:0.0} bar at 20 C (real 57.3), oxygen and nitrogen 1 atm at their boiling points; hydrogen, oxygen and nitrogen cannot be liquid at 20 C");
        var mix = new Contents(); mix.Add(Gas.CompOf(Gas.Hydrogen), 1); mix.Add(Gas.CompOf(Gas.Oxygen), 1); var airC = new Contents(); airC.Add(Gas.AirComp, 10);
        var o2c = new Contents(); o2c.Add(Gas.CompOf(Gas.Oxygen), 99); o2c.Add(Gas.CompOf(Gas.Nitrogen), 1);
        Check(mix.Label == Gas.Mixed && mix.Text().Contains("H2 50%") && airC.Label == Gas.Air && o2c.Label == Gas.Oxygen && Math.Abs(Gas.MolarMass[Gas.Air] - .028966) < 2e-6,
              $"labels: half hydrogen half oxygen is '{mix.Text()}', air is {Gas.Name(airC.Label)} ({Gas.MolarMass[Gas.Air] * 1000:0.000} g/mol), 99% oxygen is {Gas.Name(o2c.Label)}");
        // carbon dioxide into a high-pressure tank: it stops rising at the vapour pressure and turns liquid until the tank is full of liquid
        clear(); put(0, 9, 0, "high_pressure_tank", null); var hp = new TankStore(e(0, 9, 0)); double psat = Substance.VapourBar(Substance.CO2, hp.T);
        double inGas = hp.Put(Gas.CarbonDioxide, 8000, 100); double barA = hp.Bar, kgA = hp.Kg, liqA = hp.C.LiquidVolume;
        double ideal = hp.MolAt(57.3) * Substance.M[Substance.CO2];
        double more = hp.Put(Gas.CarbonDioxide, 1e6, 100); double barB = hp.Bar, kgB = hp.Kg, liqB = hp.C.LiquidVolume;
        Check(Math.Abs(inGas - 8000) < 1e-6 && Math.Abs(barA - psat) < .01 && liqA > .1 && liqA < .5 && Math.Abs(barB - psat) < .01 && liqB > .99 && kgB > 750 && kgB < 800 && hp.Gas == Gas.CarbonDioxide && hp.What.Contains("LIQUID"),
              $"carbon dioxide into a 200 bar tank: 8,000 mol stop at {barA:0.0} bar with {liqA * 1000:0} l liquid; filled up it holds {kgB:0} kg ({liqB * 1000:0} l liquid) at {barB:0.0} bar, " +
              $"where gas alone would give {ideal:0} kg ('{hp.What}')");
        double kg0 = hp.Kg, got = hp.Take(5000), dkg = kg0 - hp.Kg;
        Check(Math.Abs(got - 5000) < 1e-6 && Math.Abs(dkg - 5000 * Substance.M[Substance.CO2]) < 1e-6 && Math.Abs(hp.Bar - psat) < .01,
              $"taking 5000 mol of its gas: {dkg:0.0} kg out, the liquid boils to keep it at {hp.Bar:0.0} bar");
        // a tank from an old save holds only "gas" and "mol": that much of that gas, kept as contents once it changes
        put(1, 9, 0, "tank", null); var old = e(1, 9, 0); old.Numbers.Clear(); old.SetNum("gas", Gas.Oxygen); old.SetNum("mol", 500);
        var ts = new TankStore(old); bool read = ts.Gas == Gas.Oxygen && Math.Abs(ts.Mol - 500) < 1e-9; ts.Put(Gas.Oxygen, 100);
        Check(read && Math.Abs(ts.Mol - 600) < 1e-9 && old.Num("fg1") == 600 && old.Num("mol") == 600 && (int)old.Num("gas") == Gas.Oxygen,
              "an old save's tank (gas oxygen, 500 mol) reads as 500 mol of oxygen and keeps its contents after that");
        // renamed blocks: old saves' names map onto the new ones
        var ren = (Dictionary<string, string>)typeof(WorldSave).GetField("Renamed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        string[] olds = { "base:liquid_tank_wall", "base:liquid_tank_window", "base:gas_tank", "base:high_pressure_gas_tank", "base:hydrogen_tank" };
        bool mapped = olds.All(o => ren.TryGetValue(o, out var n) && GameAssets.BlockReg.Id(n.Split(':')[1]) > 0) && GameAssets.BlockReg.Id("tank_wall") > 0 && GameAssets.BlockReg.Id("high_pressure_tank") > 0;
        Check(mapped && DEFS[GameAssets.BlockReg.Id("tank")].Name == "Tank (30 bar)" && DEFS[GameAssets.BlockReg.Id("tank_wall")].Name == "Tank Wall",
              "renamed: Tank Wall, Tank Window, Tank (30 bar), High-Pressure Tank (200 bar); old saves' names map onto them");
        clear();
    }

    static void GasTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int Item(string n) => GameAssets.ItemReg.Id(n);
        // ----- the planet's air, from the planet: Earth's density x the factor for 9.81 m/s^2 at the surface, 1 atm at sea level, the
        // barometric formula with gravity GM / r^2 (8.6 km scale height near the ground), never a vacuum (radius 1200: 0.87 bar far out)
        int oldAtmo = Atmosphere.Index; Atmosphere.Index = 0;
        double H = 8.314 * 293 / (Gas.MolarMass[Gas.Air] * WaterMachines.G0), kA = Gas.MolarMass[Gas.Air] / (8.314 * 293);
        double gSurf = PlanetBody.G * PlanetBody.Mass / (R * R);
        Check(Math.Abs(gSurf - 9.81) < 1e-9 && Math.Abs(PlanetBody.Mu - 9.81 * R * R) < 1e-3 * R * R && Math.Abs(PlanetBody.Gravity(2 * R) - 9.81 / 4) < 1e-9
              && Math.Abs(PlanetBody.Gravity(R) - 9.81 * PlayerPhysics.GravK(R)) < 1e-9 && Math.Abs(PlanetBody.Gravity(3 * R) - 9.81 * PlayerPhysics.GravK(3 * R)) < 1e-9,
              $"planet body: {PlanetBody.Mass:0.###e0} kg ({PlanetBody.DensityFactor:0} x Earth's density) gives {gSurf:0.000} m/s2 at the surface, the same falloff as the player's gravity; orbit {PlanetBody.OrbitSpeed(R):0} m/s, escape {PlanetBody.EscapeSpeed(R):0} m/s");
        // the air: the real formula up to 40% of its top, then brought down to 0.00001 of the surface at the top, nothing above
        double top = Atmosphere.Top, mA = Gas.MolarMass[Gas.Air];
        double Real(double h) => 1.01325 * Math.Exp(-kA * PlanetBody.Mu * (1 / R - 1 / (R + h)));
        var sea = Atmosphere.Outside(R); var low = Atmosphere.Outside(R + 100); var lower = Atmosphere.Outside(R + .3 * top);
        var mid = Atmosphere.Outside(R + .7 * top); var under = Atmosphere.Outside(R + top - 1e-6); var space = Atmosphere.Outside(R + top); var far = Atmosphere.Outside(1e12);
        var deep = Atmosphere.Outside(R - 300);
        double wantDeep = 1.01325 * Math.Exp(kA * 9.81 * (R * R - (R - 300) * (R - 300)) / (2 * R));
        double atTop = Real(top) / 1.01325, wantMid = Real(.7 * top) * Math.Pow(1e-5 / atTop, .25);
        bool falls = true; double prev = 2;
        for (int i = 0; i <= 400; i++) { double b = Atmosphere.Outside(R + top * i / 400.0).Bar; falls &= b <= prev; prev = b; }
        Check(Math.Abs(sea.Bar - 1.01325) < 1e-9 && Math.Abs(low.Bar - Real(100)) < 1e-9 && Math.Abs(low.Bar / (1.01325 * Math.Exp(-100 / H)) - 1) < 1e-3
              && Math.Abs(lower.Bar - Real(.3 * top)) < 1e-9 && Math.Abs(mid.Bar - wantMid) < 1e-9 && Math.Abs(under.Bar / 1.01325e-5 - 1) < 1e-3
              && space.Bar == 0 && far.Bar == 0 && space.IsVacuum && falls && Math.Abs(deep.Bar - wantDeep) < 1e-9 && Math.Abs(top - Atmosphere.TopFor(R, HMAX, mA, 293)) < 1e-9
              && sea.Gas == Gas.Air && Math.Abs(sea.Density - 1.205) < .01 && Math.Abs(sea.O2Bar - .2123) < .001,
              $"atmosphere: {sea.Bar:0.000} bar of air at sea level ({sea.Density:0.000} kg/m3, {sea.O2Bar:0.000} bar oxygen), {low.Bar:0.0000} bar 100 up (scale height {H:0} m), real up to 40% of the top ({lower.Bar:0.000} bar at {.3 * top:0}), {mid.Bar:0.0000} bar at {.7 * top:0}, {under.Bar:0.0e0} just under the top at {top:0} m, nothing above");
        // the sky is drawn from the same air: full at the ground, the pressure ratio above, nothing above the air
        Check(Math.Abs(Atmosphere.SkyAir(R) - 1) < 1e-12 && Math.Abs(Atmosphere.SkyAir(R + .7 * top) - mid.Bar / 1.01325) < 1e-9 && Atmosphere.SkyAir(R + top) == 0,
              $"the sky follows the air ({Atmosphere.SkyAir(R + .7 * top):0.000} of the ground's at {.7 * top:0} m, none above {top:0} m)");
        // big planets: the real air, cut where it reaches 0.00001 of the surface: Earth's radius 100 km up, radius 600,000 118 km
        double earthTop = Atmosphere.TopFor(6371000, 252, mA, 293), bigTop = Atmosphere.TopFor(600000, 252, mA, 293);
        double bigR(double h) => Atmosphere.Ratio(600000 + h, 600000, bigTop, mA, 293); double realR(double h) => Atmosphere.RealRatio(600000 + h, 600000, mA, 293);
        double earthUnder = Atmosphere.Ratio(6371000 + earthTop - 1, 6371000, earthTop, mA, 293) * 1.01325;
        Check(Math.Abs(earthTop - 100000) < 1000 && earthUnder > .9e-5 && earthUnder < 1.1e-5 && Atmosphere.Ratio(6371000 + earthTop, 6371000, earthTop, mA, 293) == 0
              && Math.Abs(bigTop - 118100) < 200 && bigR(.9 * bigTop) == realR(.9 * bigTop) && Math.Abs(bigR(13200) * 1.01325 - .225) < .001 && bigR(bigTop) == 0,
              $"big planets: the real air up to where it is 0.00001 of the surface, then nothing: Earth's radius {earthTop / 1000:0.0} km ({earthUnder:0.0e0} bar just under), radius 600,000 {bigTop / 1000:0.0} km ({bigR(13200) * 1.01325:0.000} bar at 13.2 km)");

        // ----- time warp: ramps up to the chosen warp while the simulation keeps up, backs off when a frame's simulation is over budget
        TimeWarp.Reset(); TimeWarp.Faster(); TimeWarp.Faster(); TimeWarp.Faster(); TimeWarp.Faster(); // 50x
        for (int i = 0; i < 200; i++) TimeWarp.Measured(1);
        double ramped = TimeWarp.Actual, game = TimeWarp.SimDt(.02);
        for (int i = 0; i < 5; i++) TimeWarp.Measured(TimeWarp.BudgetMs * 2);
        double backed = TimeWarp.Actual; string txt = TimeWarp.Text; TimeWarp.Stop(); double offDt = TimeWarp.SimDt(.02);
        Check(TimeWarp.Levels[4] == 50 && Math.Abs(ramped - 50) < 1e-9 && Math.Abs(game - 1) < 1e-9 && backed < 30 && txt.Contains("RUNNING") && offDt == .02 && TimeWarp.Text == null,
              $"time warp: 50x gives {game:0.00} game s in a 20 ms frame, backs off to {backed:0}x over budget ({txt}), / stops it");

        // ----- a test site in the air
        var (_, _, g0) = SpotInFront(16); int bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        var chunksMade = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); chunksMade.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, string block, string facing = null)
        {
            int id = Id(block); var p = At(x, y, z); if (BlockStates.entities.TryGetValue(p.Key, out var old) && old.BlockId != id) BlockStates.entities.Remove(p.Key); uint w = 0; var ff = DEFS[id]?.State.Find("facing");
            if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
            p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p);
        }
        void Clear() { Tanks.Reset(); for (int y = 3; y <= 14; y++) for (int z = -4; z <= 6; z++) for (int x = -6; x <= 8; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } PipeContents.Reset(); }
        BlockEntity E(int x, int y, int z) => BlockStates.entities[At(x, y, z).Key];
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        // a 2 x 2 x 2 room (x 2..3, y 8..9, z -1..0) walled with tank walls, a valve on its west face at (1,8,0)
        Clear();
        for (int y = 7; y <= 10; y++) for (int z = -2; z <= 1; z++) for (int x = 1; x <= 4; x++)
                {
                    bool inside = x >= 2 && x <= 3 && y >= 8 && y <= 9 && z >= -1 && z <= 0;
                    SetCell(bi, f, x0 + x, y0 + y, z0 + z, inside ? 0 : Id("tank_wall"));
                }
        SetCell(bi, f, x0 + 3, y0 + 9, z0 + 0, Stone); // a block inside takes up room
        Put(1, 8, 0, "valve");
        var room = GasRooms.Form(At(1, 8, 0)); var outside = Atmosphere.Outside(At(1, 8, 0));
        Check(room != null && room.Free == 7 && room.Gas == Gas.Air && Math.Abs(room.Bar - outside.Bar) < 1e-9 && Math.Abs(room.MaxBar - (outside.Bar + 20)) < 1e-9 && Atmosphere.At(At(2, 8, -1)).Indoor,
              $"a 2x2x2 room walled with tank blocks and a valve forms a room ({room?.Free} m3 free: a stone inside takes 1), full of the outside air at {room?.Bar:0.000} bar, rated {room?.MaxBar:0.0} bar");
        // a liquid tank valve in the same shell: no water tank forms there
        Put(4, 8, 0, "liquid_tank_valve"); bool noLiquid = Tanks.Form(At(4, 8, 0)) == null; SetCell(bi, f, x0 + 4, y0 + 8, z0 + 0, Id("tank_wall")); BlockStates.entities.Remove(At(4, 8, 0).Key);
        Check(noLiquid, "a liquid tank valve on a gas tank's shell forms no water tank (one kind of tank per room)");

        // ----- vacuum pump: a gas compressor with its back on the valve and its front in the open pumps the room down to its target
        void Power(int x, int y, int z, int n) { for (int k = 0; k < n; k++) { Put(x, y + k, z, "coal_generator", "north"); E(x, y + k, z).Inv("fuel")[0] = new ItemStack(Item("coal"), 64); } }
        Put(0, 8, 0, "gas_compressor", "west"); var gc = E(0, 8, 0); Power(0, 9, 0, 4);
        bool burnBefore = Atmosphere.CanBurn(At(2, 8, -1));
        UI.OpenBlockUi("compressor", At(0, 8, 0), Id("gas_compressor"));
        bool typed = UI.TestNumber("target", "0.02"); string label = UI.TestLabel("status") ?? "";
        UI.CloseScreen();
        Ticks(700);
        Check(typed && Math.Abs(Atmosphere.At(At(2, 8, -1)).Bar - .02) < .002 && room.Bar < .021 && burnBefore && !Atmosphere.CanBurn(At(2, 8, -1)) && gc.Num("vent") > 0,
              $"vacuum pump: target typed on its screen (0.02 bar), the room goes {outside.Bar:0.000} -> {room.Bar:0.000} bar; fire burns in it before, not after ({gc.Num("power"):0.0} E/s at the end)");
        Check(!label.Contains("{") && label.Length > 0, $"the screen fills its placeholders (status: '{label}')");

        // ----- fill it with hydrogen: what little air is left is purged, the hydrogen that leaves the tank is all in the room
        Put(-1, 8, 0, "tank"); var h2 = E(-1, 8, 0); h2.SetNum("gas", Gas.Hydrogen); h2.SetNum("mol", 1000);
        Put(0, 8, 0, "gas_compressor", "east"); gc = E(0, 8, 0); gc.SetNum("target", 5);
        Ticks(200);
        double moved = 1000 - h2.Num("mol");
        Check(room.Gas == Gas.Hydrogen && room.Bar > 2 && Math.Abs(moved - room.Mol) < 1e-6,
              $"a gas compressor fills the emptied room with hydrogen: {moved:0} mol left the tank, {room.Mol:0} mol ({room.Bar:0.00} bar) are in the room (the air left was let out)");

        // ----- a 200 bar bottle: machines (30 bar) cannot fill it past 30, the compressor can
        room.Set(Gas.Oxygen, room.MolAt(20)); double total = room.Mol;
        Put(-1, 8, 0, "high_pressure_tank"); var hp = new TankStore(E(-1, 8, 0));
        double byMachine = GasNet.Push(At(-1, 8, 0), At(0, 8, 0), Gas.Oxygen, 1e6); // a machine touching it
        Check(Math.Abs(hp.Bar - GasNet.MachineBar) < 1e-6 && hp.MaxBar == 200, $"a machine fills a high-pressure bottle only to {hp.Bar:0} bar (its outlet pressure), the bottle takes {hp.MaxBar:0}");
        hp.Take(byMachine);
        Put(0, 8, 0, "gas_compressor", "west"); gc = E(0, 8, 0); gc.SetNum("target", 200);
        Ticks(400);
        Check(hp.Bar > 100 && Math.Abs(hp.Mol + room.Mol - total) < 1e-6 && hp.Gas == Gas.Oxygen,
              $"the gas compressor squeezes the room's oxygen into the bottle: {hp.Bar:0} bar ({hp.Kg:0.0} kg), room {room.Bar:0.00} bar; no gas made or lost ({hp.Mol + room.Mol:0} of {total:0} mol), {gc.Num("power"):0.0} E/s");

        // ----- its screen: typed values are clamped to what it can do, buttons set presets and switch it off
        UI.OpenBlockUi("compressor", At(0, 8, 0), Id("gas_compressor"));
        UI.TestNumber("target", "999"); double clamped = gc.Num("target");
        UI.TestButton("preset_2"); double preset = gc.Num("target");
        UI.TestButton("on"); bool off = gc.Num("on") < .5; UI.TestButton("gas_filter"); int filt = (int)gc.Num("gas_filter");
        string pressures = UI.TestLabel("pressures") ?? ""; UI.CloseScreen();
        Ticks(5); bool idle = (int)gc.Num("status") == 1 && gc.Num("plan_n") == 0;
        Check(clamped == 250 && preset == 5 && off && idle && filt == 1 && pressures.Contains("bar") && !pressures.Contains("{"),
              $"compressor screen: 999 typed -> {clamped} bar (its maximum), preset button -> {preset} bar, ON/OFF button stops it, gas button -> only {Gas.Name(filt)}; '{pressures}'");
        // an old air compressor (saved worlds) turns into a gas compressor: outlet toward the tank it fed, intake into the open, its settings kept
        Put(6, 9, 0, "tank"); Put(6, 8, 0, "compressor"); E(6, 8, 0).SetNum("target", 7); Ticks(1);
        var oldC = At(6, 8, 0); var upF = DEFS[oldC.Id].State.Find("facing"); var ac = BlockStates.entities.GetValueOrDefault(oldC.Key);
        Check(oldC.Id == Id("gas_compressor") && upF.Values[upF.Index((uint)oldC.State)] == "up" && ac != null && ac.BlockId == oldC.Id,
              $"an old air compressor under a gas tank becomes a gas compressor facing {upF?.Values[upF.Index((uint)oldC.State)]} (into the tank)");

        // ----- save / load, then a broken wall lets the gas out
        var js = GasRooms.Save(); GasRooms.Load(System.Text.Json.Nodes.JsonNode.Parse(js.ToJsonString())); var r2 = GasRooms.Of(At(1, 8, 0));
        Check(r2 != null && Math.Abs(r2.Mol - room.Mol) < 1e-9 && r2.Gas == room.Gas && r2.Free == 7, "rooms save and load");
        Ticks(11); bool filledAgain = r2.CellCount == 7 && Atmosphere.At(At(2, 8, -1)).Indoor; double barBefore = r2.Bar;
        SetCell(bi, f, x0 + 2, y0 + 10, z0 + 0, 0); int leakTicks = 0; while (GasRooms.All.Count > 0 && leakTicks < 100) { Ticks(1); leakTicks++; }
        Check(filledAgain && GasRooms.All.Count == 0 && !Atmosphere.At(At(2, 8, -1)).Indoor && leakTicks > 2,
              $"a loaded room fills again; breaking a wall lets the gas out through the hole ({barBefore:0.00} bar to the outside's in {leakTicks / 10.0:0.0} s), then the room is open");

        // ----- FLUIDS.md step 2: a room of any shape found by a flood fill, the pressure its walls hold, a blowout, a leak, a hole plugged
        {
            Clear(); Atmosphere.Index = 3; // a planet without air
            // an L-shaped room of ordinary stone: inside x 0..4, z 0..1 and x 0..1, z 2..4, y 8..9; the valve in the west wall
            bool In(int x, int y, int z) => y >= 8 && y <= 9 && ((x >= 0 && x <= 4 && z >= 0 && z <= 1) || (x >= 0 && x <= 1 && z >= 2 && z <= 4));
            for (int y = 7; y <= 10; y++) for (int z = -1; z <= 5; z++) for (int x = -1; x <= 5; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, In(x, y, z) ? 0 : Stone);
            Put(-1, 8, 0, "valve");
            var lr = GasRooms.Form(At(-1, 8, 0));
            Check(lr != null && lr.Free == 32 && lr.Mol == 0 && lr.HasWeak && Math.Abs(lr.WeakRating - 1.5) < 1e-9 && Atmosphere.At(At(1, 9, 4)).Indoor && Atmosphere.At(At(4, 8, 1)).Indoor && !Atmosphere.At(At(3, 12, 3)).Indoor,
                  $"an L-shaped room of stone forms behind a valve ({lr?.Free} m3, a vacuum on a planet without air); its stone walls hold {lr?.WeakRating:0.0} bar");
            lr.Set(Gas.Air, lr.MolAt(1)); int b0 = GasRooms.BlowOuts; Ticks(11);
            bool held = GasRooms.BlowOuts == b0 && !lr.Leaking && Math.Abs(lr.Bar - 1) < 1e-9 && Atmosphere.CanBurn(At(1, 9, 3));
            // a glass block in its ceiling holds only 0.3 bar: it blows out, the air leaks into space
            SetCell(bi, f, x0 + 3, y0 + 10, z0 + 0, Id("glass")); int n = 0; while (!lr.Leaking && n < 20) { Ticks(1); n++; }
            double atBlow = lr.Bar; Ticks(1); double after = lr.Bar;
            double snd = Math.Sqrt(1.4 * Gas.R * 293.15 / Gas.MolarMass[Gas.Air]), expect = Math.Exp(-.6 * snd * .5787 / 32 * .1);
            bool blown = GasRooms.BlowOuts == b0 + 1 && At(3, 10, 0).Id == 0 && lr.Holes == 1;
            n = 0; while (GasRooms.All.ContainsKey(lr.Key) && n < 100) { Ticks(1); n++; }
            Check(held && blown && Math.Abs(after / atBlow - expect) < .01 && !GasRooms.All.ContainsKey(lr.Key) && !Atmosphere.At(At(1, 9, 3)).Indoor,
                  $"1 bar of air in it holds; a glass block put into its ceiling blows out (0.3 bar), the air rushes out through the 1 m2 hole: {atBlow:0.00} -> {after:0.00} bar in 0.1 s (choked flow: x{expect:0.000}), gone in {n / 10.0 + .1:0.0} s");
            // on Earth: with a glass window it can be pumped down only to 0.3 bar under the outside; a hole lets the air in, plugging it closes the room again
            Atmosphere.Index = 0; SetCell(bi, f, x0 + 3, y0 + 10, z0 + 0, Id("glass"));
            lr = GasRooms.Form(At(-1, 8, 0)); double outsideBar = lr?.Outside ?? 0;
            double got = lr?.Take(1e9) ?? 0;
            bool floor = lr != null && Math.Abs(lr.WeakRating - .3) < 1e-9 && Math.Abs(lr.Bar - (outsideBar - .3)) < 1e-6 && got > 0;
            SetCell(bi, f, x0 + 4, y0 + 10, z0 + 1, 0); n = 0; while (lr != null && !lr.Leaking && n < 20) { Ticks(1); n++; }
            bool leaking = lr != null && lr.Leaking; Ticks(1); double rising = lr?.Bar ?? 0;
            SetCell(bi, f, x0 + 4, y0 + 10, z0 + 1, Stone); n = 0; while (lr != null && lr.Leaking && n < 20) { Ticks(1); n++; }
            Check(floor && leaking && rising > outsideBar - .3 && lr != null && GasRooms.All.ContainsKey(lr.Key) && !lr.Leaking && lr.Gas == Gas.Air,
                  $"on Earth a room with a glass window empties only to {outsideBar - .3:0.00} bar (outside {outsideBar:0.00}, the window holds 0.3); a hole lets air in ({rising:0.00} bar after 0.1 s), a block put back closes it at {lr?.Bar:0.000} bar");
        }

        // ----- a vacuum chamber built the way a player builds it: every block placed by BlockActions.Place while looking at it (the valve
        // early, the shell closed last), the compressor placed from outside in front of the valve, a coal generator beside it, the screen
        // opened with a right click and the target typed. Twice: looking level at the valve, and looking steeply down at the floor in front
        // of it (a block that can face up / down would face up there).
        string PlayerChamber(double down)
        {
            Clear(); var (ax, ay, az) = At(0, 9, 0).Axes();
            V3 Look(double dx, double dy, double dz) => M.Nrm(ax * dx + ay * dy + az * dz);
            var east = Look(1, -down, 0); int wallId = Id("tank_wall");
            // the room: inside x 2..4, y 8..10, z -1..1; the valve in the middle of its west face (1, 9, 0)
            BlockActions.Place(At(1, 9, 0), Id("valve"), east, out _);
            for (int y = 7; y <= 11; y++) for (int z = -2; z <= 2; z++) for (int x = 1; x <= 5; x++)
                    {
                        bool shell = x == 1 || x == 5 || y == 7 || y == 11 || z == -2 || z == 2;
                        if (shell && !(x == 1 && y == 9 && z == 0)) BlockActions.Place(At(x, y, z), wallId, Look(1, -.3, .2), out _);
                    }
            BlockActions.Place(At(0, 9, 0), Id("gas_compressor"), east, out string why);
            BlockActions.Place(At(0, 9, 1), Id("coal_generator"), east, out _); E(0, 9, 1).Inv("fuel")[0] = new ItemStack(Item("coal"), 64);
            BlockActions.Place(At(0, 9, -1), Id("coal_generator"), east, out _); E(0, 9, -1).Inv("fuel")[0] = new ItemStack(Item("coal"), 64);
            Ticks(15); // the valve forms the tank within a second
            var r = GasRooms.Of(At(1, 9, 0)); var c = BlockStates.entities.GetValueOrDefault(At(0, 9, 0).Key);
            bool opened = BlockActions.Use(At(0, 9, 0)) && UI.TestLabel("status") != null; bool typed = UI.TestNumber("target", "0.05"); UI.CloseScreen();
            double before = r?.Bar ?? -1; Ticks(2000); // 27 m3 at 0.5 m3 a second: ln(20) x 54 s to 0.05 bar
            string facing = c == null ? "-" : DEFS[c.BlockId].State.Find("facing").Values[DEFS[c.BlockId].State.Find("facing").Index((uint)At(0, 9, 0).State)];
            return $"{(r == null ? "no tank formed" : $"tank {r.Free:0} m3 {before:0.000} -> {r.Bar:0.000} bar")}, compressor facing {facing}{(why != null ? " (" + why + ")" : "")}, screen {(opened ? "opened" : "did not open")}, typed {typed}; {(c == null ? "" : BEH[c.BlockId].Describe(c))}";
        }
        string level = PlayerChamber(0); double levelBar = GasRooms.Of(At(1, 9, 0))?.Bar ?? -1;
        string steep = PlayerChamber(2.5); double steepBar = GasRooms.Of(At(1, 9, 0))?.Bar ?? -1;
        Check(levelBar >= 0 && levelBar < .06 && steepBar >= 0 && steepBar < .06, $"a vacuum chamber built like a player: looking level: {level} | looking down: {steep}");
        // the screen's "Turn around" swaps intake and outlet: now it fills the chamber from the open air again
        string F() => DEFS[At(0, 9, 0).Id].State.Find("facing").Values[DEFS[At(0, 9, 0).Id].State.Find("facing").Index((uint)At(0, 9, 0).State)];
        string f0 = F(); BlockActions.Use(At(0, 9, 0)); bool flipped = UI.TestButton("flip"); string ends = UI.TestLabel("ends") ?? ""; UI.CloseScreen();
        E(0, 9, 0).SetNum("target", 1); Ticks(600); double refilled = GasRooms.Of(At(1, 9, 0))?.Bar ?? -1;
        Check(flipped && f0 == "west" && F() == "east" && refilled > .5 && ends.Contains("IN: OPEN AIR") && ends.Contains("OUT: GAS PIPE / TANK"),
              $"the compressor screen's Turn around swaps intake and outlet ({f0} -> {F()}; '{ends}'): the chamber fills again to {refilled:0.00} bar");

        // ----- other planets: fire, wind, sunlight, suction and compressors follow the air
        Clear();
        string Planet(int i)
        {
            Atmosphere.Index = i; var a = Atmosphere.At(At(0, 8, 0));
            Put(0, 9, 0, "tank"); Put(0, 8, 0, "gas_compressor", "up"); E(0, 9, 0).SetNum("mol", 0); E(0, 9, 0).SetNum("gas", 0); Put(-1, 8, 0, "battery"); E(-1, 8, 0).SetNum("energy", BatteryBehavior.Capacity); Ticks(20); // a battery: coal will not burn without oxygen
            var tank = new TankStore(E(0, 9, 0));
            double suction = WaterMachines.MaxSuction(WaterMachines.G(At(0, 8, 0)), 0, WaterMachines.Rho, a.Bar * 1e5);
            return $"{Atmosphere.Planet.Key}: {a.Bar:0.###} bar, fire {(Atmosphere.CanBurn(At(0, 8, 0)) ? "yes" : "no")}, wind x{a.Density / Atmosphere.EarthDensity:0.###}, sun x{Atmosphere.SunThrough(At(0, 8, 0)):0.00}, suction {suction:0.0} blocks, air compressor -> {tank.Mol:0} mol {Gas.Name(tank.Gas)}";
        }
        string earth = Planet(0); double eMol = new TankStore(E(0, 9, 0)).Mol; var eStore = new TankStore(E(0, 9, 0)); int eGas = eStore.Gas; var eComp = eStore.C.Comp();
        string mars = Planet(1); var mComp = new TankStore(E(0, 9, 0)).C.Comp(); double mMol = new TankStore(E(0, 9, 0)).Mol; int mGas = new TankStore(E(0, 9, 0)).Gas; bool mFire = Atmosphere.CanBurn(At(0, 8, 0));
        string venus = Planet(2); double vSun = Atmosphere.SunThrough(At(0, 8, 0)); double vRho = Atmosphere.At(At(0, 8, 0)).Density / Atmosphere.EarthDensity;
        string none = Planet(3); double nMol = new TankStore(E(0, 9, 0)).Mol; double nSun = Atmosphere.SunThrough(At(0, 8, 0));
        Check(eMol > 0 && mGas == Gas.CarbonDioxide && mMol > 0 && mMol < eMol * .02 && !mFire && vSun < .01 && vRho > 40 && nMol == 0 && nSun > 1.3 && nSun < 1.4,
              $"other planets: {earth}; {mars}; {venus}; {none}");
        Console.WriteLine($"GAS bottle {hp.Bar:0} bar; {earth}; {mars}; {venus}; {none}");
        Check(eGas == Gas.Air && Math.Abs(eComp[Substance.N2] - .78084) < 1e-6 && Math.Abs(eComp[Substance.O2] - .20946) < 1e-6 && Math.Abs(mComp[Substance.CO2] - .9517) < 1e-6 && Math.Abs(mComp[Substance.N2] - .027) < 1e-6,
              $"a compressor takes in the air as it is: Earth's into a tank is {Gas.Name(eGas)} ({eComp[Substance.N2] * 100:0.00}% nitrogen, {eComp[Substance.O2] * 100:0.00}% oxygen), Mars's {mComp[Substance.CO2] * 100:0.00}% carbon dioxide, {mComp[Substance.N2] * 100:0.0}% nitrogen");
        Atmosphere.Index = oldAtmo;
        FluidsInWorld(Clear, Put, E, At);
        Clear(); Tanks.Reset();
        foreach (var c in chunksMade) FreeChunk(c);
    }
}
