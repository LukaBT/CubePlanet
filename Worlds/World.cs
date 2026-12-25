using System.Numerics;

namespace CubePlanet;

/// <summary>World state shared by every system: planet radius and height scaling, bands, loaded chunks, player edits; world creation and spawn.</summary>
public static class World
{
    public const int CS = 32, CORE = 96, FC0 = 6;
    public const double PI = Math.PI;
    public static double R;
    public static int BC, OUTER, RD = 6, MAXL = 8, MINL = 2;
    public static List<Band> bands = new();
    public static Dictionary<long, Chunk> chunks = new();   // main thread (iteration)
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<long, Chunk> chunkMap = new(); // same content, for lookups from worker threads
    public static void AddChunk(Chunk ch) { chunks[ch.key] = ch; chunkMap[ch.key] = ch; }
    public static Dictionary<long, ushort> edits = new();
    public static Dictionary<long, int> ecount = new();
    public static double HS = 1, HMAX = 100, MH = 70, OD = 24, DEP = 48, CAVB = 100;
    /// <summary>World-size scaling: biome regions (BSC), landforms such as mountains/rivers/ocean relief (LSC) and continent wavelength (LCN, blocks).</summary>
    public static double BSC = 1, LSC = 1, LCN = 900;
    public static int SEEDV = 1;
    /// <summary>The terrain generator's version this world was made with (world.json "terrain"; none: 1). A world keeps its own: only its edited chunks
    /// are saved, so a changed generator would put other ground beside what was built.</summary>
    public static int TerrainV = TerrainLatest; public const int TerrainLatest = 9, TerrainTests = 2; // (the tests and demos keep the ground they were built on)
    /// <summary>What the planet is (terrain version 3: its ground is made from it; before: an Earth of this radius).</summary>
    public static PlanetDef Planet = new();
    /// <summary>No ground here: round a giant or a star (PlanetDef.NoGround). Nothing but ships, the sky and gravity.</summary>
    public static bool Void;
    /// <summary>The world of a loose moon: empty but for it, a body of blocks in the middle (<see cref="LooseMoon"/>).</summary>
    public static bool Rock; public static LooseMoon Moon;
    public static int bandOf(double r) => 31 - BitOperations.LeadingZeroCount((uint)Math.Floor(r / CORE));

    public static bool Started;

    // ---------- leaving a world (back to the start screen) ----------
    /// <summary>Empties everything the world left in memory and on the GPU: background jobs, chunks and their meshes, distant terrain, edits,
    /// machines, water, power lines, tanks, elevators. The caller saves the world first.</summary>
    public static void Leave()
    {
        Started = false; TimeWarp.Reset(); HeatNear.Reset(); Frost.Forget(); WaterSim.Forget(); CoolingLoop.Reset(); ReactorBehavior.Reset(); SteamTurbineBehavior.Reset(); Radiation.Known.Clear();
        ChunkWorkers.SetGenList(Array.Empty<Chunk>()); ChunkWorkers.SetMeshList(Array.Empty<Chunk>());
        try { ChunkLoader.scanTask?.Wait(); } catch { }
        ChunkLoader.scanTask = null; ChunkLoader.pending.Clear(); ChunkLoader.pi = 0; ChunkLoader.lastScan = new V3(1e9, 0, 0);
        foreach (var ch in chunks.Values) { ChunkMeshes.DropMesh(ch.mesh); ChunkMeshes.DropMesh(ch.wmesh); ChunkMeshes.DropMesh(ch.cmesh); ch.mesh = ch.wmesh = ch.cmesh = null; }
        chunks.Clear(); chunkMap.Clear(); ResetBlkCache(); ChunkLoader.chunksVer++; ChunkLoader.meshVer++;
        while (ChunkWorkers.meshDone.TryDequeue(out _)) { }
        LodTerrain.Reset();
        foreach (var c in Shadows.cas) c.valid = false;
        WorldSave.ResetWorldState();
        Elevator.Cars.Clear(); Conveyor.Later.Clear(); PipeContents.Reset(); WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); Highlight.TG = null; Vessels.Clear(); P.space = false; P.ride = null; Highlight.ClearMarks();
        ClearFeatCaches(); // new generation: patches and caches of this world are not used by the next one
    }

    // ---------- world creation ----------
    public static void InitWorld(double radius, int seed, int terrain = TerrainLatest, PlanetDef planet = null) => Loading.Now(Making(radius, seed, terrain, planet));
    /// <summary>A world made in parts, for the loading screen (<see cref="Loading"/>): only what the graphics card gets is done by the game's own thread.</summary>
    public static List<Loading.Step> Making(double radius, int seed, int terrain = TerrainLatest, PlanetDef planet = null)
    {
        int layers = 0; var maps = default(byte[][]); List<(PlanetDef Def, int Map, V3 Colour)> drawn = null; string name = (planet?.Name ?? "Earth").ToUpperInvariant();
        return new()
        {
            new("DRAWING THE SKY OVER " + name, 1.2, false, () => { var sw = System.Diagnostics.Stopwatch.StartNew(); Orrery.Make(planet ?? PlanetDef.Earth(radius, seed)); maps = Orrery.Bake(out layers); if (Program.Bench > 0) Console.WriteLine($"SKY {Orrery.Bodies.Count} bodies, {Orrery.Bodies.Count(b => b.Map >= 0)} maps drawn in {sw.ElapsedMilliseconds} ms"); drawn = Orrery.Bodies.Where(b => b.Map >= 0).Select(b => (b.Def, b.Map, b.Colour)).ToList(); }), // (before the world's own ground: the generator makes one at a time)
            new("DRAWING THE SKY OVER " + name, .1, true, () => Gpu.SetSky(maps, layers)),
            new("SHAPING THE LAND AND THE RIVERS", 1.5, false, () => { InitWorldData(radius, seed, terrain, planet); foreach (var (d, map, c) in drawn) if (Orrery.Bodies.Find(b => b.Def.Name == d.Name) is { } b) { b.Map = map; b.Colour = c; } }),
            new("FILLING THE AIR", .2, true, () => { MakeAtmosphereResources(); SetHour(9); Started = true; P.ready = true; }),
            new("LOOKING FOR A PLACE TO STAND", .4, false, () => { if (P.on) ToPlayer(); if (P.on && Void) { P.space = true; P.vel = new V3(); P.rail = null; } }), // (nothing to stand on: floating)
        };
    }
    /// <summary>World parameters, bands and spawn point only (no GPU): shared by InitWorld and the headless world fingerprint.</summary>
    /// <param name="planet">terrain version 3: the planet; none: Earth, at this radius.</param>
    public static void InitWorldData(double radius, int seed, int terrain = TerrainTests, PlanetDef planet = null, bool sky = false)
    {
        Rock = planet is { IsMoon: true, Shape: MoonShape.Rock } && !sky; Void = Rock || planet is { NoGround: true } && !sky; Moon = null; if (Void) terrain = planet.Terrain; if (terrain < 3) planet = null; if (terrain > 3 && planet != null) terrain = Math.Min(terrain, planet.Terrain); /* (a world of before, or one its save knows: its ground stays) */ Planet = planet ?? PlanetDef.Earth(radius, seed); bool home = planet == null || planet.IsEarth; if (planet != null) { radius = planet.Base; seed = planet.Seed; }
        PlanetBody.Surface = home ? PlanetBody.G0 : planet.Gravity * (planet.Small ? Math.Pow(planet.GameRadius / Math.Round(planet.Base), 2) : 1); Atmosphere.Own = home ? null : Atmosphere.Of(planet); // (Earth's air stays the setting's)
        TerrainV = terrain; R = Math.Round(radius); SeedNoise(seed); SEEDV = seed; ClearFeatCaches();
        double rr0 = R / 1200; BSC = Math.Max(1, Math.Sqrt(rr0)); LSC = Math.Max(1, Math.Pow(rr0, .3)); LCN = R <= 1000 ? R * .9 : 900 * Math.Pow(R / 1000, .85);
        HS = R <= 1200 ? Math.Max(.4, R / 1000) : Math.Min(2.5, 1.2 * Math.Pow(rr0, .2)); OD = 24 * Math.Max(1, HS); HMAX = Math.Ceiling(96 * HS + 12); MH = 70 * HS; HA = Math.Acos(R / (R + HMAX)) + .02; MAXL = Math.Clamp((int)Math.Round(Math.Log2(R * PI / 2 / (LodTerrain.Grid * 14))), 8, 12); /* (distant land in cells of some 14 m near the ground: it was level 8 everywhere, 115 m cells on a 300 km Earth; each level finer costs some 3.5 % of the frame near the ground) */ DEP = Math.Max(48, R - CORE);
        if (Void)
        {   // (no bands, so no chunk anywhere; "ground" at its radius: a giant's clouds, a star's face)
            Ground4(); if (Rock) { PlanetTerrain.Make(Planet, true); Void = false; Moon = new LooseMoon(Planet); Void = true; R = Math.Round(Planet.GameRadius); PlanetBody.Surface = Planet.Gravity; } // (its ground from the generator, as its picture is)
            HMAX = 100; DEP = 48; BC = OUTER = 0; bands.Clear(); lodDelta = 1e-3; spd = 1; Hydrology.Clear(); Orrery.Make(Planet); V3 out0 = M.Nrm(new V3(.3, .2, 1)); C.x = out0.X * R * 1.5; C.y = out0.Y * R * 1.5; C.z = out0.Z * R * 1.5; C.u = out0; C.f = M.Nrm(M.Cross(out0, new V3(0, 1, 0)));
            if (Rock) { foreach (var old in Vessels.All.Where(v => v.Rock != null).ToList()) Vessels.Remove(old); Vessels.Add(Moon.Make()); var (at, up) = Moon.Begin(); V3 eye = at + up * PlayerPhysics.EYE, e = M.Nrm(M.Cross(new V3(0, 1, 0), up)); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.u = up; C.f = M.Nrm(M.Cross(up, e) - up * .35); }
            return;
        }
        Ground4();
        if (terrain >= 3) { PlanetTerrain.Make(Planet, sky); HMAX = PlanetTerrain.Top; HA = Math.Acos(R / (R + HMAX)) + .02; if (sky) return; } // (sky: only to draw it as it looks from another world, Orrery.Bake)
        Orrery.Make(Planet); WaterSim.Forget();
        BC = bandOf(R + HMAX + 2) + 1; OUTER = CORE << BC; bands.Clear();
        for (int b = 0; b < BC; b++) { int fc = FC0 << b, cols = fc * CS; bands.Add(new Band { b = b, fc = fc, cols = cols, rows = (CORE / CS) * (1 << b) * CS, inner = CORE << b, d = PI / 2 / cols }); }
        lodDelta = bands[bandOf(R)].d; spd = 1;
        if (TerrainV < 2) Hydrology.Build(); else Hydrology.Clear(); // version 1's lakes, before anything generates terrain columns (since: LakeTiles)
        Spawn();
    }
    /// <summary>What seas, rivers and lakes are of here; what stands in its caves (0: nothing), whether lava does at their bottom.</summary>
    public static int SeaId = 9, CaveId = 9; public static bool CaveLava = true;
    /// <summary>The liquid and the rock of this world: by what it is made of since terrain version 4, water and stone before.</summary>
    static void Ground4()
    {
        bool own = TerrainV >= 4, lakes = own && Planet.Lakes > 0, wet = !own || Planet.Sea > 0; SeaId = lakes ? LiquidMethane : Water; CaveId = wet ? Water : lakes ? LiquidMethane : 0; CaveLava = !own || Planet.Volcanic || Planet.Look == PlanetLook.Lava; WAT[Water] = !lakes; if (LiquidMethane > 0) WAT[LiquidMethane] = lakes; /* (the water shader draws one liquid a world: its sea's. Water put down on a methane world was drawn as methane, one surface with the lake) */
        Ores.Here = TerrainV >= 5 ? OreRules.Veins(Planet).Where(v => TerrainV >= 7 || v.Id != UraniumOre).ToArray() : null; // (uranium only in the ground of version 7, whatever the planet's rules)
        (Strata.Upper, Strata.Lower) = !own || Planet.Sea > 0 || Planet.Life ? (Stone, Deepslate) : Planet.Look == PlanetLook.Lava ? (Basalt, Basalt) : Composition.Of(Planet).Kind switch
        {
            Composition.CrustKind.Granite => (Stone, Deepslate), Composition.CrustKind.Highlands => (Anorthosite, Basalt), Composition.CrustKind.Ice => (PackedIce, PackedIce), Composition.CrustKind.Raw => (Chondrite, Chondrite), Composition.CrustKind.Dark => (CarbonStone, CarbonStone), Composition.CrustKind.Carbon => (Graphite, SiliconCarbide), Composition.CrustKind.Metal => (NickelIron, NickelIron), Composition.CrustKind.Comet => (PackedIce, PackedIce), _ => (Basalt, Deepslate),
        };
    }
    internal static void Spawn()
    {
        int n0 = 900; double ga = PI * (3 - Math.Sqrt(5)); double[] best = null, any = null;
        if (Planet.Small)
        {   // on the side its planet stands over, not right under it; on level ground
            double flat = 1e9; V3 to = new(0, 0, 1); int by = PlanetTerrain.Vents.Length; for (int i = 0; i < by * 12 || best == null && i < by * 12 + n0 || by == 0 && i < n0; i++) { int k0 = i - by * 12; double y = 1 - 2 * (Math.Max(k0, 0) + .5) / n0, rr = Math.Sqrt(1 - y * y), x = Math.Cos(ga * k0) * rr, z = Math.Sin(ga * k0) * rr; if (k0 < 0) { V3 q0 = M.Nrm(PlanetTerrain.Vents[i / 12] + new V3(Math.Cos(i * .52), Math.Sin(i * .52), Math.Sin(i * 1.7) * .3) * (Math.Min(170, R * .25) / R)); (x, y, z) = (q0.X, q0.Y, q0.Z); } /* (where there are geysers: in sight of one) */ if (Planet.IsMoon ? z is < .45 or > .85 || Math.Abs(y) > .5 : Math.Abs(y) > .6) continue; V3 u = new(x, y, z), e = M.Nrm(M.Cross(u, new V3(0, 1, 0))), n = M.Cross(u, e); double At(double a, double b) { V3 q = M.Nrm(u * R + e * a + n * b); Terrain(q.X, q.Y, q.Z, 1); return gH; } double h = At(0, 0), up = 0; if (gT == Lava || TerrainV >= 4 && h < 2 && Planet.Lakes > 0) continue; for (int k = 0; k < 8; k++) up = Math.Max(up, Math.Abs(At(12 * Math.Cos(k * .785), 12 * Math.Sin(k * .785)) - h)); if (up < flat) { flat = up; best = new[] { x, y, z, h }; } }
            n0 = 0;
        }
        for (int i = 0; i < n0; i++)
        {
            double y = 1 - 2 * (i + .5) / n0, rr = Math.Sqrt(1 - y * y), th = ga * i, x = Math.Cos(th) * rr, z = Math.Sin(th) * rr;
            Terrain(x, y, z, 200);
            if (gH > 3 && gH < (TerrainV >= 3 ? 90 : 14) && (gT == Grass || TerrainV >= 3 && i > n0 / 2 && Planet.Life && Array.IndexOf(Features.GR, gT) >= 0 && gT != Snow) && Math.Abs(y) < (TerrainV >= 3 ? .75 : .6)) { best = new[] { x, y, z, gH }; break; }
            if (gH > 2 && (any == null || TerrainV >= 3 && Math.Abs(any[1]) > .6 && Math.Abs(y) < .6)) any = new[] { x, y, z, gH }; // (no such place: any land, on other planets not by the pole)
        }
        var s = best ?? any ?? new[] { 0, 1, 0, 0.0 };
        Camera.Over(M.Nrm(new V3(s[0], s[1], s[2])));
        double p = R + Math.Max(s[3], 0) + (P.on ? 4 : 30); C.x = s[0] * p; C.y = s[1] * p; C.z = s[2] * p;
    }
}
