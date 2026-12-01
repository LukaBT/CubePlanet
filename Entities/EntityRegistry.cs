namespace CubePlanet;

/// <summary>Every entity type from entity_definitions.txt, by ID and by "namespace:id_name" (unknown names throw). Model textures and drop items
/// are checked when the assets load.</summary>
public sealed class EntityRegistry
{
    readonly Dictionary<int, EntityDefinition> byId = new();
    readonly Dictionary<string, EntityDefinition> byName = new();
    public readonly List<EntityDefinition> All = new();

    public EntityRegistry(IEnumerable<EntityDefinition> defs, string file)
    {
        All.AddRange(defs.OrderBy(d => d.Id));
        foreach (var d in All)
        {
            if (d.Id < 1 || d.Id > 65535) throw new InvalidDataException($"{file}: entity '{d.FullName}' has id {d.Id}, ids must be 1..65535");
            if (!byId.TryAdd(d.Id, d)) throw new InvalidDataException($"{file}: entity id {d.Id} is used twice");
            if (!byName.TryAdd(d.FullName, d)) throw new InvalidDataException($"{file}: entity name '{d.FullName}' is used twice");
        }
    }
    /// <summary>Resolves model textures (block texture names) and checks drop items (after the block textures and items are loaded).</summary>
    public void Resolve(ItemRegistry items, Func<string, int> blockTex, string file)
    {
        foreach (var d in All)
        {
            foreach (var b in d.Model)
            {
                b.Tex = blockTex(b.Texture);
                if (b.Tex == 0) throw new InvalidDataException($"{file}: entity {d.FullName}: model texture '{b.Texture}' is not a block texture");
            }
            foreach (var (item, _) in d.Drops) if (!items.Has(item)) throw new InvalidDataException($"{file}: entity {d.FullName} drops unknown item '{item}'");
        }
    }

    public EntityDefinition Get(int id) => byId.TryGetValue(id, out var d) ? d : null;
    public bool Has(string name) => byName.ContainsKey(name.Contains(':') ? name : "base:" + name);
    public EntityDefinition Get(string name) => byName.TryGetValue(name.Contains(':') ? name : "base:" + name, out var d) ? d : throw new KeyNotFoundException($"unknown entity '{name}' (not in {AssetPaths.EntityDefinitions})");
}
