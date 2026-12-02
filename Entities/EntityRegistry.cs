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
    public void Resolve(ItemRegistry items, BlockRegistry blocks, TextureSet skins, string file)
    {
        int B(string n, string who) => n == "air" || n == "base:air" ? 0 : blocks.Has(n) ? blocks.Id(n) : throw new InvalidDataException($"{file}: entity {who}: unknown block '{n}'");
        foreach (var d in All)
        {
            if (d.Needs is { } nd)
            {
                foreach (var f in nd.Foods)
                {
                    if (f.Block.Length > 0) { f.BlockId = B(f.Block, d.FullName); f.BecomesId = B(f.Becomes, d.FullName); if (f.BlockId == 0) throw new InvalidDataException($"{file}: entity {d.FullName} eats air"); }
                    else if (items.Has(f.Item)) f.ItemId = items.Id(f.Item); else throw new InvalidDataException($"{file}: entity {d.FullName} eats unknown item '{f.Item}'");
                }
                foreach (var w in nd.Drinks) { w.BlockId = B(w.Block, d.FullName); w.Liquid = Blocks.LIQ[w.BlockId]; w.BecomesId = w.Becomes.Length > 0 ? B(w.Becomes, d.FullName) : 0; if (w.Units <= 0 || w.BlockId == 0) throw new InvalidDataException($"{file}: entity {d.FullName}: a drink needs a block and units > 0"); }
                foreach (var f in nd.Foods) { if (f.BlockId != 0) nd.FoodBlocks.TryAdd(f.BlockId, f); if (f.ItemId != 0) nd.FoodItems.TryAdd(f.ItemId, f); }
                foreach (var w in nd.Drinks) nd.DrinkBlocks.TryAdd(w.BlockId, w);
                foreach (var h in nd.Hunts) { if (!Has(h)) throw new InvalidDataException($"{file}: entity {d.FullName} hunts unknown entity '{h}'"); var prey = Get(h); nd.Prey.Add(prey); prey.Hunters.Add(d); }
            }
            if (d.Spawn != null)
                foreach (var b in d.Spawn.Biomes) if (Array.IndexOf(TerrainGen.BNM, b) < 0) throw new InvalidDataException($"{file}: entity {d.FullName} spawns in unknown biome '{b}' (biomes: {string.Join(", ", TerrainGen.BNM)})");
            if (d.Model.Length > 0)
            {   // the skin, and each box's face rectangles in it
                if (!skins.Has(d.Skin)) throw new InvalidDataException($"{file}: entity {d.FullName}: skin '{d.Skin}' is not an entity texture (entity_textures/{d.Skin}.png)");
                d.SkinLayer = skins.Layer(d.Skin); (d.SkinW, d.SkinH) = skins.Size.TryGetValue(d.Skin, out var sz) ? sz : (skins.W, skins.H);
                foreach (var b in d.Model)
                {
                    var (w, h, dd) = EntityDefinition.BoxSize(b); b.Faces = EntityDefinition.BoxFaces(b.U, b.V, w, h, dd);
                    if (b.U + 2 * (w + dd) > d.SkinW || b.V + dd + h > d.SkinH) Console.Error.WriteLine($"warning: entity {d.FullName}: a box at uv {b.U},{b.V} ({w}x{h}x{dd}) reaches past its {d.SkinW}x{d.SkinH} skin");
                }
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
