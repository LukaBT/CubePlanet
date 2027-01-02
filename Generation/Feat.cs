namespace CubePlanet;

/// <summary>A plant or building in its place: its blocks L as (x, z, y, block | state shifted by 16; 0: air) from (x, y, z) on, and how far it reaches (a..b, c..e; g..h up: nothing of it is put higher). st: built, it goes over everything; uw: it grows in water.</summary>
public class Feat { public int x, y, z; public int[] L; public int a, b, c, e, g, h; public bool st, uw; /** <summary>A building: its folder (a village: its middle's).</summary> */ public string what; /** <summary>A building: the columns it stands on, its paths too (x, z): no tree grows there.</summary> */ public HashSet<(int x, int z)> on; }
