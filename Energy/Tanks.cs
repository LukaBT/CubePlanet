using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// What is left of the old water tanks (FLUIDS.md step 2): a water tank is now a room (<see cref="GasRoom"/>) with a pool of liquid in it,
/// behind the one Valve. Tank blocks (group tag "tank_wall": tank walls, tank windows, valves) hold 20 bar as a room's walls. Old saves'
/// water tanks (a cuboid, its liquid in units of 125 l and an air cushion of air bar x m^3) load as rooms with that pool and that air.
/// </summary>
public static class Tanks
{
    public static bool IsWall(int id) => DEFS[id]?.HasTag("tank_wall") ?? false;
    /// <summary>The cells of a cuboid room's six faces (edges and corners do not count): where an old save's tank had its valve.</summary>
    public static IEnumerable<BlockPos> Shell(int b, int f, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) { yield return new(false, b, f, x0 - 1, y, z); yield return new(false, b, f, x1 + 1, y, z); }
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { yield return new(false, b, f, x, y, z0 - 1); yield return new(false, b, f, x, y, z1 + 1); }
        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { yield return new(false, b, f, x, y0 - 1, z); yield return new(false, b, f, x, y1 + 1, z); }
    }
    /// <summary>Old saves' water tanks become rooms (after <see cref="GasRooms.Load"/>).</summary>
    public static void Load(JsonNode n)
    {
        if (n is not JsonArray a) return;
        foreach (var x in a)
        {
            string ln = (string)x["liquid"] ?? ""; int liq = ln.Length > 0 && GameAssets.BlockReg.Has(ln) ? GameAssets.BlockReg.Id(ln) : 0;
            GasRooms.AddLegacyTank((int)x["b"], (int)x["f"], (int)x["min"][0], (int)x["min"][1], (int)x["min"][2], (int)x["max"][0], (int)x["max"][1], (int)x["max"][2],
                (double)x["water"], liq, (double)x["air"], (bool)x["vent"]);
        }
    }
    public static void Reset() { PipeContents.Reset(); GasRooms.Reset(); }
}
