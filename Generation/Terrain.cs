using System.Numerics;

namespace CubePlanet;

/// <summary>Height, surface blocks and biome of a terrain column (results in the [ThreadStatic] g* slots).</summary>
public static class TerrainGen
{
    // ---------- terrain ----------
    // results: height above sea level, top block, filler block, filler thickness, frozen-water flag, biome
    // per-thread result slots (Terrain() / BaseBlk() are called from the chunk worker threads as well)
    [ThreadStatic] public static double gH, gS;
    [ThreadStatic] public static int gT, gF, gFD, gI, gB;
    // terracotta strata of badlands / red canyon walls, one entry per block of height (repeats every 24)
    internal static readonly int[] BANDS = { Terracotta, OrangeTerracotta, Terracotta, Terracotta, YellowTerracotta, Terracotta, WhiteTerracotta, Terracotta, RedTerracotta, Terracotta, OrangeTerracotta, Terracotta, BrownTerracotta, Terracotta, YellowTerracotta, WhiteTerracotta, Terracotta, OrangeTerracotta, RedTerracotta, Terracotta, Terracotta, OrangeTerracotta, Terracotta, WhiteTerracotta };
    /// <summary>Filler value meaning "terracotta bands by height" (BaseBlk picks the band); 0 is never a real filler.</summary>
    public const int FillBands = 0;
    public static readonly string[] BNM = { "Ocean", "Plains", "Forest", "Birch Forest", "Taiga", "Snowy Plains", "Jungle", "Savanna", "Desert", "Badlands", "Swamp", "Mountains", "Beach", "Snowy Peaks",
        "Lush Forest", "Cherry Grove", "Oasis", "Red Canyon", "Snowy Taiga", "Old Growth Taiga", "Glacier Peaks", "Coral Reef", "Kelp Forest", "Frozen Ocean", "Deep Ocean", "Tropical Beach", "Tropical Island", "Stony Shore", "Bamboo Jungle", "Flower Meadow", "Volcano", "Warm Ocean",
        "Dark Plains", "Red Desert", "Ice Plains", "Scorched Plains", "Lava Plains", "Bare Land", "Dust Plains", "Sulphur Plains", // (from here: ground without life)
        "Highlands", "Dry Ice Cap", "Nitrogen Plains", "Tholin Dunes", "Methane Sea", "Methane Shore", "Ice Uplands", "Tar Flats", "Graphite Plains", "Iron Plains", "Comet Crust", "Geyser Field" };

    // noise slots used by the biome code (each slot has its own random offset): 27 lush/cherry, 28 oasis, 29 volcano, 30 canyon region, 31 islands, 32 sand/clay/island detail,
    // 33 ice / ash detail, 34 icebergs, 35 sea ridges, 36 trenches, 37 canyon lines, 38 canyon plateau, 39 meadow, 40 bamboo, 41 old growth, 42 coral reef
    /// <summary>The column in a direction (a unit vector), its lakes too; lw: how far apart the samples are (0: the blocks themselves).</summary>
    public static void Terrain(double ux, double uy, double uz, double lw)
    {
        if (World.Void) { gH = 0; gT = Stone; gB = 0; Lakes.gLS = Lakes.gLN = double.NaN; return; }
        PlanetTerrain.Land(ux, uy, uz, lw);
        Lakes.gLS = Lakes.gLN = double.NaN; double level = Rivers.Level, edge = Rivers.Edge; bool far = lw > 0;
        if (double.IsNaN(level)) { if (PlanetTerrain.Wet && edge > 3) { LakeTiles.Apply(ux, uy, uz, lw); Rivers.Level = double.NaN; } if (edge < 30 && !far) Lakes.gLN = double.IsNaN(Lakes.gLN) ? gH : Math.Max(Lakes.gLN, gH); }
        else if (far) { gH = level; gT = SeaId; Lakes.gLS = level; }
        else Lakes.gLS = Lakes.gLN = level;
    }

    public static string BiomeName(V3 p)
    {
        double r = p.Len; Terrain(p.X / r, p.Y / r, p.Z / r, 0); return BNM[gB];
    }
}
