namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Rooms on planets and moons keep their own heat: through each wall by what it is made of, to the air outside by its temperature and density, or into the ground; machines and heaters
    /// warm them, thermostats run them; a landed ship's hull loses more in air than in a vacuum.</summary>
    static void RoomHeatTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); PlanetDef D(string n) => Universe.Find(n, out _); int bi = 0, f = 0, x0 = 0, y0 = 0, z0 = 0; var made = new List<Chunk>(); bool loud = Environment.GetEnvironmentVariable("SELFTEST_VERBOSE") == "1"; double mult = EnergyRules.Mult;
        void Enter(string name, int under = -30)
        {
            foreach (var c in made) FreeChunk(c); made.Clear(); Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(0, 0, World.TerrainLatest, D(name)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; Orrery.Step(new V3()); Frost.Forget();
            var (_, _, g0) = SpotInFront(16); bi = BlockAccess.P2b(g0.X, g0.Y, g0.Z); f = PF; x0 = PX; y0 = PY - under; z0 = PZ;
            for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); made.Add(c); } ChunkGenerator.Ensure(c); c.built = true; }
        }
        BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z); BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(At(x, y, z), At(x, y, z).Id);
        void Put(int x, int y, int z, string block) { int id = Id(block); var p = At(x, y, z); p.Set(id); BEH[id]?.OnPlace(p, id); }
        // a room of 3 x 3 x 3 inside walls of one block (the valve in one of them), with buried: in so much solid all round
        GasRoom Box(string wall, int buried = 0, string around = "regolith")
        {
            GasRooms.Reset(); // (a room at the same valve again: found anew)
            for (int x = -9; x <= 9; x++) for (int y = -9; y <= 9; y++) for (int z = -9; z <= 9; z++) { int m = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))); SetCell(bi, f, x0 + x, y0 + y, z0 + z, m <= 1 ? 0 : m == 2 ? Id(wall) : m <= 2 + buried ? Id(around) : 0); }
            Put(2, 0, 0, "valve"); var r = GasRooms.Form(At(2, 0, 0)); r.Vent = false; r.SetAir(1); return r;
        }
        double Loss(GasRoom r, double t) { r.Temp = t; GasRooms.HeatStep(1); return r.HeatOutW; }
        double Expect(double kWall) { var air = Atmosphere.Outside(At(2, 0, 0)); double tOut = GasRooms.OutsideT(At(2, 0, 0)); return 54 / (1 / 8.0 + 1 / kWall + 1 / WallHeat.Out(air, tOut)) * (293.15 - tOut); }
        try
        {
            EnergyRules.Mult = 25; var lost = new Dictionary<string, double>(); string said = "";
            foreach (var name in new[] { "earth", "mars", "titan", "moon" })
            {
                Enter(name); var r = Box("concrete_grey"); double outside = GasRooms.OutsideT(At(2, 0, 0)), first = r.Temp; double w = Loss(r, 293.15), want = Expect(WallHeat.K(Id("concrete_grey")));
                lost[name] = w / (293.15 - outside); said += $"{name} {outside - 273.15:0} C: {UI.Watts(w)} ({lost[name]:0.0} W/K), "; if (loud) Console.WriteLine($"     {name}: {w:0} W, expected {want:0}, air {r.UAir:0.0} W/K, ground {r.UGround:0.0}");
                Check(Math.Abs(first - outside) < .5 && Math.Abs(w / want - 1) < .08 && r.UGround == 0, $"{name}: a closed room of concrete starts as warm as the air ({outside - 273.15:0} C); kept at 20 C it loses {UI.Watts(w)} through its walls ({UI.Watts(want)} by the numbers)");
            }
            Check(lost["titan"] > lost["earth"] && lost["earth"] > lost["mars"] && lost["mars"] > lost["moon"], "Titan's dense cold air takes the most a kelvin, then Earth's, Mars's thin air little, the Moon's vacuum only what is radiated: " + said);
            // ---- insulation, and a heater: where it settles
            Enter("mars"); var room = Box("concrete_grey"); double bare = Loss(room, 293.15); room = Box("insulation"); double ins = Loss(room, 293.15); double ua = room.UAir + room.UGround, tOut2 = GasRooms.OutsideT(At(2, 0, 0)); room.Temp = tOut2;
            for (int h = 0; h < 500; h++) { GasRooms.AddHeat(At(0, 0, 0), 100 * 86400); GasRooms.HeatStep(86400); } // (500 days: a metre of insulation keeps it for months)
            Check(ins < bare / 15 && Math.Abs(room.Temp - (tOut2 + 100 / ua)) < 1, $"on Mars insulation in place of concrete: {UI.Watts(ins)} instead of {UI.Watts(bare)}; a 100 W heater in it brings it in the end to {room.Temp - 273.15:0} C from {tOut2 - 273.15:0}");
            // ---- dug into the Moon: its heat goes into the ground
            Enter("moon", 14); room = Box("concrete_grey", 6); GasRooms.HeatStep(1); Check(room.UAir == 0 && room.UGround > .3 && room.TGround is > 180 and < 290, $"a room dug six metres into the Moon's regolith: {room.UGround:0.0} W/K into the ground at {room.TGround - 273.15:0} C, none into space");
            // ---- what is in the air, gas by gas: a room's in kg, outside in kg a cubic metre; a planet's whole atmosphere
            { Enter("mars"); room = Box("insulation"); var mars = Universe.Find("mars", out _); var tit = Universe.Find("titan", out _); var ear = Universe.Find("earth", out _); string line = UI.MixLine(room.C.G, null), outside = UI.MixLine(Atmosphere.Outside(World.R + 2).Comp ?? Gas.CompOf(Atmosphere.Outside(World.R + 2).Gas), Atmosphere.Outside(World.R + 2).Density);
              double e = UI.AirKg(ear), m = UI.AirKg(mars), t = UI.AirKg(tit);
              Check(line.StartsWith("NITROGEN 78 %") && line.Contains("OXYGEN 21 %") && line.Contains(" KG") && outside.StartsWith("CARBON DIOXIDE 9") && outside.Contains("/M3") && Math.Abs(e / 5.15e18 - 1) < .05 && m / 2.5e16 is > .6 and < 1.6 && t / 9e18 is > .6 and < 1.6,
                    $"what is in the air: the room's {line}; Mars's {outside}; all of Earth's air {e:0.00e0} kg (5.15e18), Mars's {m:0.0e0} (2.5e16), Titan's {t:0.0e0} (9e18)"); }
            // ---- the machines in it warm it; a thermostat runs it
            Enter("mars"); room = Box("insulation"); Put(0, -1, 0, "battery"); E(0, -1, 0).SetNum("energy", EnergyRules.Kwh(400)); Put(1, -1, 0, "heater"); E(1, -1, 0).SetNum("target", 293.15); Put(-1, -1, 0, "thermostat"); var th = E(-1, -1, 0); th.SetNum("on", 1); th.SetNum("target_c", 20);
            for (int i = 0; i < 30; i++) BlockActions.Tick(.1); /* (the game's own heat step each second) */ double heater = HeaterBehavior.Power(Id("heater")) * WaterMachines.JoulesPerE; string tt = BEH[th.BlockId].UiText(th, "room"), st = BEH[th.BlockId].UiText(th, "status");
            Check(room.HeaterInW > heater * .5 && room.HeatInW >= room.HeaterInW && tt.StartsWith("ROOM ON THE GROUND") && !st.Contains("NOTHING TO DO"), $"a heater in a room on Mars puts {UI.Watts(room.HeaterInW)} into it; its thermostat: {tt} / {st}");
            // ---- Titan: water stays water in a warm room, freezes outside it
            Enter("titan"); room = Box("insulation"); room.Temp = 293.15; Frost.Forget(); V3 inside = At(0, 0, 0).Center, outdoor = At(0, 4, 0).Center; SetCell(bi, f, x0 - 1, y0 + 3, z0 - 1, Id("stone")); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) SetCell(bi, f, x0 + x, y0 + 3, z0 + z, Id("stone"));
            WaterSim.PlaceWater(inside.X, inside.Y, inside.Z); WaterSim.PlaceWater(outdoor.X, outdoor.Y, outdoor.Z); Wake(bi, f, x0, y0, z0); Wake(bi, f, x0, y0 + 4, z0); for (int i = 0; i < 300; i++) WaterSim.WaterStep();
            int wIn = 0, iceIn = 0; for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) { var c = Wcell(bi, f, x0 + x, y0 + y, z0 + z); if (c.id == Water) wIn += WaterSim.Wl(c); if (c.id == Ice) iceIn++; } bool froze = At(0, 4, 0).Id == Ice;
            Check(wIn == 8 && iceIn == 0 && froze, $"on Titan a block of water stays water in a room kept at 20 C; outside on its roof it is ice");
            // ---- a ship's room: in Titan's air its blankets don't keep heat as in a vacuum
            {
                double Hull(V3 at)
                {
                    Vessels.Clear(); GasRooms.Reset(); var v = new Vessel { Name = "Hut", Asleep = true, Sas = false }; V3 up = M.Nrm(at); v.Ey = up; v.Ex = M.Nrm(M.Cross(new V3(0, 1, 0), up)); v.Ez = M.Cross(v.Ex, up); v.Pos = at; int tw = Id("tank_wall");
                    for (int x = 0; x < 5; x++) for (int y = 0; y < 5; y++) for (int z = 0; z < 5; z++) if (x is 0 or 4 || y is 0 or 4 || z is 0 or 4) v.Set(x, y, z, tw, 0, null); int valve = Id("valve"); v.Set(4, 2, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State)); Vessels.Add(v); v.RefreshContents();
                    var r = GasRooms.Form(v.At(4, 2, 2)); r.Vent = false; r.SetAir(1); r.Temp = 293.15; GasRooms.HeatStep(1); return r.HeatOutW;
                }
                double ground = Hull(At(0, 8, 0).Center), orbit = Hull(M.Nrm(At(0, 0, 0).Center) * (World.R + 2e6)); Check(ground > orbit * 20 && orbit > 0, $"a ship's cabin at 20 C: {UI.Watts(ground)} lost landed on Titan, {UI.Watts(orbit)} in space");
            }
        }
        finally { EnergyRules.Mult = mult; Vessels.Clear(); GasRooms.Reset(); foreach (var c in made) FreeChunk(c); Frost.Forget(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
