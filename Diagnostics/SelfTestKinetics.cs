namespace CubePlanet;

public static partial class SelfTest
{
    // rotation power: wind turbine -> shafts -> generator -> cable -> battery; blocked blades; load slows the rotor; coal generator
    static void Kinetic()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var (_, _, g) = SpotInFront(16); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        var made = new List<Chunk>();
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
        void Put(int x, int y, int z, int id, string facing = null)
        {
            var p = At(x, y, z); uint w = 0; var ff = DEFS[id]?.State.Find("facing");
            if (facing != null && ff != null) w = ff.With(0, Array.IndexOf(ff.Values, facing));
            p.Set(id, (int)w); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p);
        }
        void Clear() { for (int y = 1; y <= 15; y++) for (int z = -3; z <= 8; z++) for (int x = -7; x <= 10; x++) { var p = At(x, y, z); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); } }
        Clear();
        int wt = Id("wind_turbine"), shaft = Id("shaft"), gen = Id("generator"), cable = Id("copper_cable"), bat = Id("battery"), coal = Id("coal_generator");
        // moving parts turn with the facing: a shaft standing up turns around y; a turbine facing east has its blades east of the hub
        var sv = Variant(shaft, (int)DEFS[shaft].State.Find("facing").With(0, Array.IndexOf(DEFS[shaft].State.Find("facing").Values, "up"))).Moving[0];
        var tv = Variant(wt, (int)DEFS[wt].State.Find("facing").With(0, Array.IndexOf(DEFS[wt].State.Find("facing").Values, "east"))).Moving[0];
        Check(Math.Abs(Math.Abs(sv.Axis.Y) - 1) < 1e-9 && tv.Pivot.X > 1 && Math.Abs(Math.Abs(tv.Axis.X) - 1) < 1e-9 && DEFS[wt].MovingParts[0].Boxes.Length == 5,
              $"moving parts parse and turn with the facing (shaft up: axis {sv.Axis.X:0},{sv.Axis.Y:0},{sv.Axis.Z:0}; turbine east: pivot x {tv.Pivot.X:0.0})");
        // turbine at z 0 facing north (blades in the z -1 plane), shafts z 1..2, generator z 3 with its back to the shaft, cable, battery
        // placed the way a player does (clicking the face they look at): only a shaft line out of the turbine's back drives a generator
        {
            Kinetics.FixedSpeed = 8; Kinetics.FixedHeading = Kinetics.HeadingFrom("north");
            var (ax, ay, az) = At(0, 8, 0).Axes();
            double Probe(int sx, int sy, int sz, V3 look)
            {
                Clear(); Put(0, 8, 0, wt, "north");
                BlockActions.Place(At(sx, sy, sz), shaft, look, out _); BlockActions.Place(At(2 * sx, 8 + 2 * (sy - 8), 2 * sz), gen, look, out _);
                for (int i = 0; i < 20; i++) BlockActions.Tick(.1);
                return BlockStates.entities.TryGetValue(At(2 * sx, 8 + 2 * (sy - 8), 2 * sz).Key, out var ge0) ? ge0.Num("input") : -1;
            }
            double back = Probe(0, 8, 1, -az), east = Probe(1, 8, 0, -ax), west = Probe(-1, 8, 0, ax), top = Probe(0, 9, 0, -ay);
            Check(back > 0 && east == 0 && west == 0 && top == 0, $"only the turbine's back drives a shaft (placed by look): back {back:0.0}, east {east:0.0}, west {west:0.0}, top {top:0.0} E/s");
            Clear();
        }
        // a fixed wind for the checks: 8 m/s from the north (into a turbine facing north)
        Kinetics.FixedSpeed = 8; Kinetics.FixedHeading = Kinetics.HeadingFrom("north");
        Put(0, 8, 0, wt, "north"); Put(0, 8, 1, shaft, "north"); Put(0, 8, 2, shaft, "north"); Put(0, 8, 3, gen, "south"); Put(0, 8, 4, cable); Put(0, 8, 5, bat);
        var te = BlockStates.entities[At(0, 8, 0).Key]; var se = BlockStates.entities[At(0, 8, 2).Key]; var ge = BlockStates.entities[At(0, 8, 3).Key]; var be = BlockStates.entities[At(0, 8, 5).Key];
        double inSum = 0; for (int i = 0; i < 100; i++) { BlockActions.Tick(.1); inSum += ge.Num("input") * .1; }
        double expect = inSum * GeneratorBehavior.Efficiency * BatteryBehavior.Efficiency, shear = WindTurbineBehavior.Shear(te), pSmall = te.Num("power");
        double at10 = EnergyRules.Nature(.42 * .5 * 1.225 * Math.PI * 2.5 * 2.5); // (42 % of the wind through its circle: 5 kW at 10 m/s, and the world's multiplier)
        Check(Math.Abs(pSmall / (at10 * Math.Min(1.5, Math.Pow(.8 * shear, 3) * te.Num("rho"))) - 1) < .001 && te.Num("rho") > .98 && Math.Abs(ge.Num("input") - pSmall) < 1e-6 && se.Num("speed") > 0 && se.Num("angle") == te.Num("angle"),
              $"wind turbine (wind 8 m/s x{shear:0.00} height, straight in) {pSmall:0.0} E/s turns the shafts ({Kinetics.Rpm(se):0} rpm, one shared angle) into the generator");
        Check(be.Num("energy") > 20 && Math.Abs(be.Num("energy") - expect) < expect * .05 + 1, $"generator charges the battery: {be.Num("energy"):0.0} E in 10 s (expected {expect:0.0})");
        double loaded = te.Num("speed");
        // wind direction: only the part along the axis counts (45 degrees: cos^3 = 0.35 of the power; from the side: nothing);
        // from behind it gives the same power but turns the other way
        double PowerFrom(double heading) { Kinetics.FixedHeading = heading; BlockActions.Tick(.1); return te.Num("power"); }
        double p45 = PowerFrom(Math.Atan2(1, -1)), pBack = PowerFrom(Kinetics.HeadingFrom("south"));
        string hudBack = BEH[wt].Describe(te);
        for (int i = 0; i < 150; i++) BlockActions.Tick(.1);
        double backSpeed = te.Num("speed");
        Check(Math.Abs(p45 / pSmall - Math.Pow(Math.Sqrt(.5), 3)) < .01 && Math.Abs(pBack - pSmall) < 1e-9 && backSpeed < -loaded * .8 && hudBack.Contains("FROM BEHIND"),
              $"from NE {p45 / pSmall * 100:0}% of the power; from behind the same power turning the other way ({loaded:0.00} -> {backSpeed:0.00} rad/s)");
        double pSide = PowerFrom(Kinetics.HeadingFrom("east")); string hud = BEH[wt].Describe(te);
        for (int i = 0; i < 100; i++) BlockActions.Tick(.1);
        Check(pSide == 0 && Math.Abs(te.Num("speed")) < loaded * .2 && hud.Contains("FROM THE SIDE"), $"wind from the side: no power, the turbine runs down ({Kinetics.Rpm(te):0.0} rpm; HUD: {hud})");
        Kinetics.FixedHeading = Kinetics.HeadingFrom("north");
        // without the generator the rotor turns faster (load slows it)
        BlockStates.entities.Remove(At(0, 8, 3).Key); SetCell(bi, f, x0, y0 + 8, z0 + 3, 0);
        for (int i = 0; i < 100; i++) BlockActions.Tick(.1);
        Check(te.Num("speed") > loaded * 1.3, $"load slows the rotor: {loaded * 60 / (2 * Math.PI):0} rpm with the generator, {Kinetics.Rpm(te):0} rpm free");
        double freeSmall = te.Num("speed");
        // a block in the blades' 5 x 5 area stops it
        SetCell(bi, f, x0 + 2, y0 + 10, z0 - 1, Stone);
        for (int i = 0; i < 60; i++) BlockActions.Tick(.1);
        Check(te.Num("blocked") == 1 && te.Num("power") == 0 && te.Num("speed") < loaded * .2, $"a block in front of the blades stops the turbine ({Kinetics.Rpm(te):0.0} rpm)");
        SetCell(bi, f, x0 + 2, y0 + 10, z0 - 1, 0);
        for (int i = 0; i < 2; i++) BlockActions.Tick(.1);
        Check(te.Num("blocked") == 0 && te.Num("power") > 0, "clearing the blades starts it again");
        // two turbines back to back on one line (one facing north, one south): the wind along the line pushes both the same way
        Clear();
        Put(0, 8, 0, wt, "north"); Put(0, 8, 1, shaft, "north"); Put(0, 8, 2, gen, "north"); Put(0, 8, 3, shaft, "south"); Put(0, 8, 4, wt, "south"); Put(1, 8, 2, cable); Put(2, 8, 2, bat);
        var gm = BlockStates.entities[At(0, 8, 2).Key];
        for (int i = 0; i < 100; i++) BlockActions.Tick(.1);
        double inN = gm.Num("input"), spN = gm.Num("speed");
        Kinetics.FixedHeading = Kinetics.HeadingFrom("south"); for (int i = 0; i < 150; i++) BlockActions.Tick(.1);
        double inS = gm.Num("input"), spS = gm.Num("speed"); Kinetics.FixedHeading = Kinetics.HeadingFrom("north");
        V3 axN = MovingParts.WorldAxis(Variant(shaft, (int)DEFS[shaft].State.Find("facing").With(0, 0)).Moving[0].Axis);
        V3 axS = MovingParts.WorldAxis(Variant(shaft, (int)DEFS[shaft].State.Find("facing").With(0, Array.IndexOf(DEFS[shaft].State.Find("facing").Values, "south"))).Moving[0].Axis);
        Check(Math.Abs(inN - 2 * pSmall) < 1e-6 && Math.Abs(inS - inN) < 1e-6 && spN > 0 && spS < 0 && (axN - axS).Len < 1e-9,
              $"back-to-back turbines add up ({inN:0.0} E/s = 2 x {pSmall:0.0}); wind from the other end turns the line the other way ({spN:0.00} / {spS:0.00} rad/s); shafts placed either way round turn alike");
        // large turbine (11 blocks): 4.84 x the power at the same wind, turns slower, needs an 11 x 11 area; two generators share it
        Clear(); int big = Id("wind_turbine_large");
        Put(0, 8, 0, big, "north"); Put(0, 8, 1, gen, "north"); Put(0, 8, 2, gen, "south"); Put(1, 8, 1, cable); Put(1, 8, 2, cable); Put(2, 8, 1, bat);
        var lt = BlockStates.entities[At(0, 8, 0).Key]; var g1 = BlockStates.entities[At(0, 8, 1).Key]; var g2 = BlockStates.entities[At(0, 8, 2).Key];
        for (int i = 0; i < 100; i++) BlockActions.Tick(.1);
        Check(Math.Abs(lt.Num("power") / pSmall - 4.84) < .01 && Math.Abs(g1.Num("input") - lt.Num("power") / 2) < 1e-6 && Math.Abs(g2.Num("input") - g1.Num("input")) < 1e-9 && g2.Num("power") > 0,
              $"large turbine {lt.Num("power"):0.0} E/s ({lt.Num("power") / pSmall:0.0} x the small one), shared by two generators on its shaft ({g1.Num("input"):0.0} + {g2.Num("input"):0.0})");
        BlockStates.entities.Remove(At(0, 8, 2).Key); BlockStates.entities.Remove(At(0, 8, 1).Key); SetCell(bi, f, x0, y0 + 8, z0 + 1, 0); SetCell(bi, f, x0, y0 + 8, z0 + 2, 0);
        for (int i = 0; i < 100; i++) BlockActions.Tick(.1);
        Check(Math.Abs(lt.Num("speed") / freeSmall - 5.0 / 11) < .05, $"bigger blades turn slower: large {Kinetics.Rpm(lt):0} rpm free, small {freeSmall * 60 / (2 * Math.PI):0} rpm");
        SetCell(bi, f, x0 + 5, y0 + 13, z0 - 1, Stone); BlockActions.Tick(.1);
        Check(lt.Num("blocked") == 1 && BEH[big].Describe(lt).Contains("11 X 11"), "a block at the corner of the 11 x 11 area blocks the large turbine");
        Clear();


        // cable limits: 10 coal generators (200 E/s) -> a line of cable -> 3 batteries; copper carries 155 E/s (1.9 MW), gold 256, two copper lines 310
        {
            Clear(); int coalId = GameAssets.ItemReg.Id("coal");
            for (int k = 0; k < 10; k++) { int x = 3 - k % 4, y = 8 - k / 4; Put(x, y, 6, coal, "north"); BlockStates.entities[At(x, y, 6).Key].Inv("fuel")[0] = new ItemStack(coalId, 8); }
            for (int x = 8; x <= 10; x++) Put(x, 8, 6, bat); double Full() => Enumerable.Range(8, 3).Sum(x => BlockStates.entities[At(x, 8, 6).Key].Num("energy"));
            double Rate(string cableName, bool second)
            {
                int c = Id(cableName); for (int x = 4; x <= 7; x++) Put(x, 8, 6, c);
                for (int x = 3; x <= 8; x++) { var p = At(x, 9, 6); BlockStates.entities.Remove(p.Key); SetCell(bi, f, x0 + x, y0 + 9, z0 + 6, 0); if (second) Put(x, 9, 6, Id("copper_cable")); }
                for (int x = 8; x <= 10; x++) BlockStates.entities[At(x, 8, 6).Key].SetNum("energy", 0);
                for (int i = 0; i < 10; i++) BlockActions.Tick(.1);
                double e0 = Full();
                for (int i = 0; i < 50; i++) BlockActions.Tick(.1);
                return (Full() - e0) / 5 / BatteryBehavior.Efficiency;
            }
            double rCopper = Rate("copper_cable", false); string hudC = EnergyNet.DescribeCable(At(5, 8, 6));
            double rGold = Rate("gold_cable", false); string hudG = EnergyNet.DescribeCable(At(5, 8, 6));
            double rTwo = Rate("copper_cable", true);
            Check(Math.Abs(rCopper - EnergyRules.Kw(1900)) < 1 && hudC.Contains("LIMIT") && Math.Abs(rGold - 200) < 1 && !hudG.Contains("LIMIT") && Math.Abs(rTwo - 200) < 1 && EnergyNet.Capacity(Id("superconductor_cable")) == 8192,
                  $"cable limits: 200 E/s of coal through copper {rCopper:0.0} E/s ({hudC}), gold {rGold:0.0} ({hudG}), two copper lines {rTwo:0.0}");
            Clear();
        }
        // coal generator -> cable -> battery: it burns only while the battery has room or something needs energy; one coal = 800 E
        Put(6, 8, 0, coal, "north"); Put(7, 8, 0, cable); Put(8, 8, 0, bat);
        var ce = BlockStates.entities[At(6, 8, 0).Key]; var cb = BlockStates.entities[At(8, 8, 0).Key];
        int coalItem = GameAssets.ItemReg.Id("coal");
        Check(ce.Inv("fuel") is { Length: 1 } && DEFS[coal].UiId.EndsWith("coal_generator"), "coal generator has a fuel slot and a window");
        cb.SetNum("energy", BatteryBehavior.Capacity); ce.Inv("fuel")[0] = new ItemStack(coalItem, 2);
        for (int i = 0; i < 30; i++) BlockActions.Tick(.1);
        Check(ce.Num("burn") == 0 && ce.Inv("fuel")[0]?.Count == 2, "coal generator burns nothing while the battery is full and nothing needs energy");
        cb.SetNum("energy", 0); ce.Inv("fuel")[0] = new ItemStack(coalItem, 1);
        bool lit = false;
        for (int n = 0; n < 50; n++) { BlockActions.Tick(.1); lit |= DEFS[coal].State.Find("lit").Index((uint)At(6, 8, 0).State) == 1; }
        double coalE = ce.Num("burn_max") * CoalGeneratorBehavior.Rate, got5 = cb.Num("energy") / BatteryBehavior.Efficiency; // a coal lasts 856 s at 20 E/s
        Check(Math.Abs(coalE - 17120) < 100 && ce.Inv("fuel")[0] == null && lit && got5 > 80 && got5 < 110 && Math.Abs(ce.Num("burn") - (ce.Num("burn_max") - got5 / CoalGeneratorBehavior.Rate)) < 2,
              $"one coal makes {coalE:0} E (25 kg x 24 MJ/kg x 35 %), {ce.Num("burn_max"):0} s at full output; {got5:0} E in the first 5 s, front lit while burning");
        Console.WriteLine($"WIND at 8 m/s: small turbine {pSmall:0.0} E/s, large {lt.Num("power"):0.0} E/s; {loaded * 60 / (2 * Math.PI):0} rpm loaded; battery {be.Num("energy"):0.0} E in 10 s; coal: {coalE:0} E per piece");
        Kinetics.FixedSpeed = null; Kinetics.FixedHeading = null;
        Clear();
        foreach (var c in made) FreeChunk(c);
    }
}
