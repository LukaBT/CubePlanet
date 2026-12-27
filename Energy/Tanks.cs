namespace CubePlanet;

/// <summary>
/// Tank blocks (group tag "tank_wall": tank walls, tank windows, valves) hold 20 bar as a room's walls. A water tank is a room (<see cref="GasRoom"/>) with a pool of liquid in it,
/// behind the one Valve (FLUIDS.md step 2).
/// </summary>
public static class Tanks
{
    public static bool IsWall(int id) => DEFS[id]?.HasTag("tank_wall") ?? false;
    public static void Reset() { PipeContents.Reset(); GasRooms.Reset(); }
}
