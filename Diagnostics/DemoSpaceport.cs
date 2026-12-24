namespace CubePlanet;

public static partial class DemoWorld
{
    /// <summary>--bill WORLD: what every vessel of a saved world is made of (blocks by kind).</summary>
    public static int RunBill(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name); if (w == null) { Console.WriteLine($"BILL no saved world '{name}'"); return 1; } var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); WorldSave.LoadInto(w.Folder);
        foreach (var v in Vessels.All) Console.WriteLine($"BILL {v.Name}|{v.Mass:0}|" + string.Join(",", v.Made().GroupBy(c => c.id).OrderByDescending(g => g.Count()).Select(g => $"{DEFS[g.Key].IdName}:{g.Count()}"))); return 0;
    }
}
