namespace CubePlanet;

/// <summary>
/// The standing water of the column <see cref="TerrainGen.Terrain"/> just made, a lake's or a river's (per thread, like its other results):
/// <see cref="gLS"/> how high its surface is (NaN: none), <see cref="gLN"/> that of one nearby (no caves above it - 40, see <see cref="Strata.Cavable"/>; no trees where gLS is set).
/// It is plain still water: nothing special happens to it, as with water a player places. <see cref="LakeTiles"/> and <see cref="Rivers"/> say where.
/// </summary>
public static class Lakes
{
    [ThreadStatic] public static double gLS, gLN;
}
