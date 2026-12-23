using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

/// <summary>A frozen moon of a dim star, its sea kept liquid by its planet's tides: how warm those make it, how thick its ice is, and that nothing that breathes lives there.</summary>
public static partial class SelfTest
{
    static void FrozenSeaTest()
    {
        bool wasOn = P.on; string home = WorldSave.Home; double animals = Settings.SET.animals; WorldSave.Home = null; const string Kneaded = "1:2482440092083:8:1";
        try
        {
            PlanetDef D(string n) => Universe.Find(n, out _); void Go(PlanetDef d) { World.InitWorldData(0, 0, World.TerrainLatest, d); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); Entities.Clear(); P.on = false; Orrery.Step(new V3()); }
            // ---- heat from within
            var moon = D(Kneaded); var before = moon with { Rules = 6 }; double t = moon.Temp - 273.15, t0 = before.Temp - 273.15, io = D("io").Temp, io0 = (D("io") with { Rules = 6 }).Temp, eu = D("europa").Temp - (D("europa") with { Rules = 6 }).Temp;
            Check(t is > -190 and < -165 && t0 < -230 && moon.Tides is > 1.5 and < 2.6 && D("earth").Temp == (D("earth") with { Rules = 6 }).Temp && D("earth").Tides == 0, $"kneaded by its giant ({moon.Tides:0.0} W/m^2 come up, Io's 2.2) the moon is at {t:0} C, by its star's light alone {t0:0}");
            Check(io - io0 is > 2 and < 9 && eu is >= 0 and < 1.5, $"Io is {io - io0:0.0} K warmer for it, Europa {eu:0.0}");
            Check(Math.Abs(Frost.GoesAt(Blocks.NitrogenIce, 1.1e-5) - 37) < 1 && Math.Abs(Frost.GoesAt(Blocks.NitrogenIce, .1249) - 63.2) < .5, $"nitrogen ice goes at {Frost.GoesAt(Blocks.NitrogenIce, 1.1e-5):0.0} K in Pluto's air, {Frost.GoesAt(Blocks.NitrogenIce, .1249):0.0} where it would melt");
            // ---- the ice: as thick as lets that heat through
            (int ice, int packed, double depth, int wrong) Sea(PlanetDef d, bool made)
            {
                Go(d); int b = World.bandOf(World.R), f = 4; var B = World.bands[b]; double deepest = 0; int bx = 0, bz = 0; for (int i = 1; i < 40; i++) for (int j = 1; j < 40; j++) { int x = B.cols * i / 40, z = B.cols * j / 40; V3 u = GpA(f, -Math.PI / 4 + (z + .5) * B.d, -Math.PI / 4 + (x + .5) * B.d, 1); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); if (TerrainGen.gH < deepest && TerrainGen.gH > -World.R * .5) { deepest = TerrainGen.gH; (bx, bz) = (x, z); } }
                int top = (int)(World.R - B.inner) - 1, ice = 0, packed = 0; for (int y = top; y > 0; y--) { int id = Strata.Gen(B, f, bx, y, bz); if (id == Ice) ice++; else if (id == PackedIce) packed++; else break; } int wrong = 0;
                if (made) foreach (int cy in new[] { top >> 5, (top - ice - packed) >> 5 }) { var c = new Chunk { key = ck(b, f, bx >> 5, cy, bz >> 5), band = b, face = f, cx = bx >> 5, cy = cy, cz = bz >> 5 }; ChunkGenerator.Ensure(c); int x0 = bx & 31, z0 = bz & 31; for (int y = 0; y < 32; y++) { int at = cy * 32 + y; if (at <= top && (c.d == null ? 0 : c.d[x0 + 32 * (z0 + 32 * y)]) != Strata.Gen(B, f, bx, at, bz)) wrong++; } }
                return (ice, packed, -deepest, wrong);
            }
            var s = Sea(moon, true); double should = 567 * Math.Log(273.15 / moon.Temp) / moon.Within * moon.High; var s0 = Sea(before, false);
            Check(s.ice == 1 && Math.Abs(s.packed + 1 - should) < should * .15 && s.packed < s.depth - 50 && s.wrong == 0, $"its sea, {s.depth:0} m deep, is ice {s.ice + s.packed} m thick ({should:0} by the heat it lets through), water under it; the chunks are made so ({s.wrong} blocks not)");
            Check(s0.ice == 1 && s0.packed == 0, "a world made before keeps its ice, a block thick");
            var still = moon with { Round = moon.Round with { Oval = 0 } }; var q = Sea(still, false); Check(still.Tides == 0 && q.packed + 2 > q.depth, $"on a round orbit nothing would knead it: {still.Temp - 273.15:0} C, its sea frozen to the bottom ({q.ice + q.packed} of {q.depth:0} m)");
            Go(D("earth")); int most = 0; for (int i = 0; i < 3000; i++) { double y = 1 - 2 * (i + .5) / 3000, r = Math.Sqrt(1 - y * y), a = i * 2.39996; TerrainGen.Terrain(Math.Cos(a) * r, y, Math.Sin(a) * r, 0); if (TerrainGen.gH < 0) most = Math.Max(most, TerrainGen.gI); } Check(most == 1, "Earth's polar seas stay under a block of ice");
            // ---- who lives there
            Go(moon); Settings.SET.animals = 1; V3 g = M.Nrm(new V3(.3, .5, .8)), at0 = g * (World.R + 1); var bear = Entities.Spawn("polar_bear", at0); bear.SetNum("natural", 1); var pet = Entities.Spawn("polar_bear", at0); (C.x, C.y, C.z) = (at0.X, at0.Y, at0.Z); int gone = NaturalSpawn.Choke(), came = 0; for (int i = 0; i < 40; i++) came += NaturalSpawn.SpawnAt(g, World.R + 1, new Random(i)).Count;
            Check(gone == 1 && bear.Removed && !pet.Removed && came == 0 && Atmosphere.Outside(World.R).O2Bar < Breathing.NoO2, $"in {Atmosphere.Outside(World.R).Bar:0.0} bar of nitrogen a wild polar bear goes and none come; one put there by hand stays");
            Go(D("earth")); var bear2 = Entities.Spawn("polar_bear", g * (World.R + 1)); bear2.SetNum("natural", 1); Check(NaturalSpawn.Choke() == 0, "on Earth it stays");
        }
        finally { Settings.SET.animals = animals; WorldSave.Home = home; Entities.Clear(); Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; P.on = wasOn; }
    }
}
