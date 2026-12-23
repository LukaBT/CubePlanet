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
            // ---- seas shut in under the ice of bodies without air
            var europa = D("europa"); var (over, water) = europa.Buried; string none = string.Join(", ", new[] { "earth", "mars", "moon", "io", "mercury", "venus", "phobos", "titan", "ceres" }.Where(n => D(n).Buried.water > 0));
            Check(over is > 500 and < 1200 && water is > 10000 and < 40000 && none == "" && (europa with { Rules = 7 }).Buried.water == 0 && Composition.Of(europa).All.Any(q => q.what == "Water" && q.pct is > 3 and < 15), $"Europa: {water:0} m of water under {over:0} m of ice on average (life-size {water / europa.High / 1000:0} and {over / europa.High / 1000:0.0} km); none on Earth, Mars, the Moon, Io{(none == "" ? "" : ": but " + none)}");
            string icy = string.Join("; ", new[] { "ganymede", "callisto", "enceladus", "dione", "triton", "pluto" }.Select(n => { var (i, w) = D(n).Buried; return $"{n} {(w > 0 ? $"{i:0} m of ice, {w:0} of water" : "frozen through")}"; })); Check(D("ganymede").Buried.ice > over * 4, icy);
            Go(europa); var made = new List<Chunk>();
            {
                int b = World.bandOf(World.R), wrongs = 0, unseen = 0, caves = 0; var said = new List<string>(); double atVent = 0, plain = 0; V3 vent = PlanetTerrain.Vents[0];
                V3 away = vent; for (int i = 1; i < 400 && ((away - vent).Len == 0 || PlanetTerrain.VentNear(away, out _) >= 0); i++) away = M.Nrm(vent + new V3(Math.Sin(i), Math.Cos(i * 1.7), Math.Sin(i * 2.3)) * (i * .002)); int vb = 0, vf = 0, vx = 0, vy = 0, vz = 0;
                foreach (V3 u in new[] { vent, away })
                {
                    double ice = PlanetTerrain.IceOver(u, out double from, out double to, out double bottom); (int id, int n) run = (-1, 0); var runs = new List<(int id, int n)>(); int firstWater = 0, f0 = 0, x0 = 0, z0 = 0;
                    for (double h = from + 1; h > bottom - 40; h -= 1)
                    {
                        V3 p = u * (World.R + h); if (!BlockPos.TryAt(p.X, p.Y, p.Z, out var c)) continue; int id = Strata.Gen(World.bands[c.B], c.F, c.X, c.Y, c.Z), kind = id == Water ? 1 : id == Basalt || id == Gravel ? 2 : id == 0 ? 3 : 0; if (id == 0 && h < to + 10) caves++; if (kind == 1 && firstWater == 0) { firstWater = c.Y; f0 = c.F; x0 = c.X; z0 = c.Z; if (u.X == vent.X) (vb, vf, vx, vy, vz) = (c.B, c.F, c.X, c.Y, c.Z); }
                        if (kind == 1 && Columns.Nothing(World.bands[c.B], c.F, c.X >> 5, c.Y >> 5, c.Z >> 5)) unseen++; if (kind == run.id) run.n++; else { if (run.n > 0) runs.Add(run); run = (kind, 1); }
                        if (Math.Abs(h - to) < 40 && ((int)h & 31) == 0 || Math.Abs(h - bottom) < 40 && ((int)h & 31) == 0) { var k = new Chunk { key = ck(c.B, c.F, c.X >> 5, c.Y >> 5, c.Z >> 5), band = c.B, face = c.F, cx = c.X >> 5, cy = c.Y >> 5, cz = c.Z >> 5 }; ChunkGenerator.Ensure(k); for (int y = 0; y < 32; y++) for (int j = 0; j < 32; j += 5) { int is0 = k.d == null ? 0 : k.d[j + 32 * (j + 32 * y)], want = Strata.Gen(World.bands[c.B], c.F, (c.X & ~31) + j, (c.Y & ~31) + y, (c.Z & ~31) + j); if ((is0 == Water) != (want == Water) || (is0 == Gravel) != (want == Gravel)) wrongs++; } }
                    }
                    runs.Add(run); int wet = runs.Where(r => r.id == 1).Sum(r => r.n), rock = runs.Last().id == 2 ? runs.Last().n : 0; if (u.X == vent.X) atVent = ice; else plain = ice; said.Add($"{ice:0} m of ice, {wet} of water, rock"); if (wet < (to - bottom) * .9 || rock < 20) wrongs += 100000;
                    double half = Climate.At(u * (World.R + from - ice / 2)).T - 273.15, low = Climate.At(u * (World.R + to + 1.5)).T - 273.15, sea = Climate.At(u * (World.R + to - 20)).T - 273.15, top = Climate.At(u * (World.R + from - 8)).T - 273.15; string of = Climate.At(u * (World.R + to - 20)).Of; if (!(top < -140 && half > top + 20 && half < -60 && low is > -4 and <= 0 && Math.Abs(sea) < .1 && of == "WATER")) wrongs += 1000; said.Add($"{top:0} C on top, {half:0} half way down, {low:0} at its foot, the sea {sea:0}");
                }
                Check(wrongs == 0 && unseen == 0 && caves == 0 && atVent < plain * .45, $"dug down under a geyser: {said[0]}; {said[1]}; away from it: {said[2]}; {said[3]} ({wrongs} wrong, {unseen} in chunks not made, {caves} caves by the sea)");
                // ---- a shaft down to it and a tunnel into its side, without air: the water freezes where it comes in
                for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { long k = ck(vb, vf, (vx >> 5) + dx, (vy >> 5) + dy, (vz >> 5) + dz); if (World.chunks.ContainsKey(k)) continue; var c = new Chunk { key = k, band = vb, face = vf, cx = (vx >> 5) + dx, cy = (vy >> 5) + dy, cz = (vz >> 5) + dz }; AddChunk(c); made.Add(c); }
                foreach (var c in made) { ChunkGenerator.Ensure(c); c.built = true; }
                BlockPos At(int x, int y, int z) => new(false, vb, vf, vx + x, vy + y, vz + z); for (int y = 1; y < 24; y++) At(0, y, 0).Set(0); BlockActions.NotifyNeighbors(At(0, 1, 0)); int open = 0; for (int n = 0; n < 1200; n++) WaterSim.WaterStep(); for (int y = 1; y < 24; y++) if (At(0, y, 0).Id == 0) open++; bool below = (At(0, 0, 0).Id == Water || At(0, 0, 0).Id == Ice) && At(0, -3, 0).Id == Water;
                Check(open >= 21 && below, $"a shaft dug down to it stays open ({open} of 23 m), the sea lies still under it");
                At(0, 0, 0).Set(0); BlockActions.NotifyNeighbors(At(0, 0, 0)); for (int n = 0; n < 1200; n++) WaterSim.WaterStep(); Check(At(0, -2, 0).Id == Water && At(0, 2, 0).Id == 0, "a block of its water taken out: it neither rises nor runs off");
            }
            // ---- who lives there
            Go(moon); Settings.SET.animals = 1; V3 g = M.Nrm(new V3(.3, .5, .8)), at0 = g * (World.R + 1); var bear = Entities.Spawn("polar_bear", at0); bear.SetNum("natural", 1); var pet = Entities.Spawn("polar_bear", at0); (C.x, C.y, C.z) = (at0.X, at0.Y, at0.Z); int gone = NaturalSpawn.Choke(), came = 0; for (int i = 0; i < 40; i++) came += NaturalSpawn.SpawnAt(g, World.R + 1, new Random(i)).Count;
            Check(gone == 1 && bear.Removed && !pet.Removed && came == 0 && Atmosphere.Outside(World.R).O2Bar < Breathing.NoO2, $"in {Atmosphere.Outside(World.R).Bar:0.0} bar of nitrogen a wild polar bear goes and none come; one put there by hand stays");
            Go(D("earth")); var bear2 = Entities.Spawn("polar_bear", g * (World.R + 1)); bear2.SetNum("natural", 1); Check(NaturalSpawn.Choke() == 0, "on Earth it stays");
        }
        finally { Settings.SET.animals = animals; WorldSave.Home = home; Entities.Clear(); Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; P.on = wasOn; }
    }
}
