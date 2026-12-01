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
            foreach (var (item, _, _) in d.Drops) if (!items.Has(item)) throw new InvalidDataException($"{file}: entity {d.FullName} drops unknown item '{item}'");
            if (d.PickupItem.Length > 0 && !items.Has(d.PickupItem)) throw new InvalidDataException($"{file}: entity {d.FullName}: pickup_item '{d.PickupItem}' is not an item");
        }
    }

    /// <summary>Items that name an entity (spawn_entity: "entity"; bow: "projectile" + "ammo") must name real ones.</summary>
    public void CheckItems(ItemRegistry items, string itemFile)
    {
        foreach (var it in items.All)
        {
            string ent = DefinitionFile.Str(it.Json, "properties.definition.entity"), proj = DefinitionFile.Str(it.Json, "properties.definition.projectile"), ammo = DefinitionFile.Str(it.Json, "properties.definition.ammo");
            if (it.Behavior == "spawn_entity" && !Has(ent)) throw new InvalidDataException($"{itemFile}: item {it.FullName} spawns unknown entity '{ent}' (not in {AssetPaths.EntityDefinitions})");
            if (it.Behavior == "bow")
            {
                if (!Has(proj) || Get(proj).Behavior != "projectile") throw new InvalidDataException($"{itemFile}: bow {it.FullName}: projectile '{proj}' is not a projectile entity");
                if (ammo.Length > 0 && !items.Has(ammo)) throw new InvalidDataException($"{itemFile}: bow {it.FullName}: ammo '{ammo}' is not an item");
            }
        }
    }
    public EntityDefinition Get(int id) => byId.TryGetValue(id, out var d) ? d : null;
    public bool Has(string name) => byName.ContainsKey(name.Contains(':') ? name : "base:" + name);
    public EntityDefinition Get(string name) => byName.TryGetValue(name.Contains(':') ? name : "base:" + name, out var d) ? d : throw new KeyNotFoundException($"unknown entity '{name}' (not in {AssetPaths.EntityDefinitions})");
}
