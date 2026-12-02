using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// One entity type from entity_definitions.txt (players, dropped items, projectiles, animals). Entity IDs are their own ID space (1..65535);
/// saves keep a name -> ID table, like blocks and items, so IDs may change between versions.
/// <code>
/// properties.definition:
///   behavior      "player" | "item" | "projectile" | "animal" | "" (plain physics body)                (code in EntityBehaviors.cs)
///   hitbox        {"width": 0.25, "height": 0.25}  blocks; the box stands on the entity's position (its feet)
///   mass          kg (items: the stack's mass instead)        gravity   true: falls (scaled with the planet's gravity)
///   drag          air drag 1/s                                friction  ground friction 1/s     floats   true: rises in liquids
///   saved         false: never written to the world's entity files (the player is saved in world.json)
///   despawn_time  seconds before it disappears (0 = never)    max_health  health points (animals)
///   item:         pickup_delay, pickup_radius, merge_radius (blocks; same items closer than this join into one stack)
///   projectile:   damage (at 20 blocks/s, scales with speed), pickup_item (a stuck one gives this item back when the player walks by)
///   animal:       walk_speed (blocks/s), jump_height (blocks it jumps up, default 1.3), hop (moves in hops like a rabbit),
///                 flee_radius (runs from a player or a hunter closer than this; 0 = only when hit), drops [{"id_name", "min", "max"} or {"id_name", "count"}],
///                 aquatic (lives in water: swims in 3D, suffocates on land), dives (swims down to food / prey under water)
///   needs         {"food_kg_day", "water_units_day" (1 unit = 125 L), "reserve_days" (how long a full belly lasts, default 3),
///                  "water_reserve_days" (default 1.5; food: reserve_days, default 3), "sense_radius" (blocks, default 16; water is seen from twice as far), "attack" (damage per bite when hunting, default 3),
///                  "foods": [{"block", "kg", "becomes" (default air)} | {"item", "kg"}] (eaten blocks grow back by BlockGrowth rules),
///                  "drinks": [{"block": "base:water"} | {"block": "base:snow", "units": 1.6, "becomes": "air"}],
///                  "hunts": ["base:rabbit", ...]}   no "needs": never hungry or thirsty
///   spawn         {"biomes": ["Plains", ...], "weight", "group": [min, max], "max_near" (same animals within 64 blocks), "on": ground | water | underwater}
///   model         {"texture": "deer", "boxes": [{"from": [x,y,z], "to": [x,y,z], "uv": [u,v], "pivot": [x,y,z], "swing": 1}]}
///                 pixels (16 = one block): x right, y up, z forward, origin at the feet; "swing" boxes (legs) swing about their pivot
///                 while walking, +1 / -1 for the two leg pairs. "texture" is the entity's skin (entity_textures/deer.png); each box takes
///                 its faces from the skin at "uv" (pixels, top-left) in the usual box layout, W x H x D = the box's size rounded up:
///                   row 1 (D high):     [D gap] [top W] [bottom W]
///                   row 2 (H high):     [-x side D] [front W] [+x side D] [back W]
/// properties.instance_state: like a block's: packed fields (32 bits), numbers and inventories, all saved with the entity
/// </code>
/// </summary>
public sealed class EntityDefinition
{
    public int Id; public string Namespace, IdName, Name;
    public string FullName => Namespace + ":" + IdName;
    public string Behavior = "";
    public double Width = .5, Height = .5, Mass, Drag = .5, Friction = 8, DespawnTime, MaxHealth, WalkSpeed = 1.5, Damage = 4;
    public double PickupDelay = .5, PickupRadius = 1.5, MergeRadius = 1, JumpHeight = 1.3, FleeRadius;
    public bool Gravity = true, Floats, Saved = true, Hop, Aquatic, Dives;
    public NeedsSpec Needs; public SpawnSpec Spawn;
    /// <summary>Entity types that hunt this one (filled by the registry): shy animals run from them too.</summary>
    public readonly HashSet<EntityDefinition> Hunters = new();
    public string PickupItem = "";
    public List<(string item, int min, int max)> Drops = new();
    public StateSchema State = new();
    public ModelBox[] Model = Array.Empty<ModelBox>();
    public JsonElement Json;

    /// <summary>A model box in pixels (16 = 1 block); U, V = where its faces start in the skin; Swing != 0: a leg swinging about Pivot while
    /// walking. Faces = each face's rectangle in the skin (pixels x0, y0, x1, y1; faces +x, -x, +y, -y, +z front, -z back), set by the registry.</summary>
    public sealed class ModelBox { public double X0, Y0, Z0, X1, Y1, Z1, PX, PY, PZ; public int U, V, Swing; public (int x0, int y0, int x1, int y1)[] Faces = new (int, int, int, int)[6]; }
    /// <summary>The skin: entity texture name, its layer in the entity skin array and its own size in pixels.</summary>
    public string Skin = ""; public int SkinLayer, SkinW, SkinH;
    /// <summary>The usual box layout: the six faces' rectangles in the skin for a box of size w x h x d starting at u, v.</summary>
    public static (int, int, int, int)[] BoxFaces(int u, int v, int w, int h, int d) => new[]
    {
        (u + d + w, v + d, u + d + w + d, v + d + h),   // +x side
        (u, v + d, u + d, v + d + h),                   // -x side
        (u + d, v, u + d + w, v + d),                   // top
        (u + d + w, v, u + d + w + w, v + d),           // bottom
        (u + d, v + d, u + d + w, v + d + h),           // front (+z)
        (u + d + w + d, v + d, u + d + w + d + w, v + d + h), // back (-z)
    };
    public static (int w, int h, int d) BoxSize(ModelBox b) => (Math.Max(1, (int)Math.Ceiling(b.X1 - b.X0 - 1e-6)), Math.Max(1, (int)Math.Ceiling(b.Y1 - b.Y0 - 1e-6)), Math.Max(1, (int)Math.Ceiling(b.Z1 - b.Z0 - 1e-6)));

    public sealed class Food { public string Block = "", Item = "", Becomes = "air"; public double Kg; public int BlockId, ItemId, BecomesId; }
    public sealed class Drink { public string Block = "", Becomes = ""; public double Units = 1; public int BlockId, BecomesId; public bool Liquid; }
    /// <summary>Hunger and thirst: amounts per game day (Settings day length, sped up by the tick speed).</summary>
    public sealed class NeedsSpec
    {
        public double FoodKgDay, WaterUnitsDay, ReserveDays = 3, WaterReserveDays = 1.5, SenseRadius = 16, Attack = 3;
        public List<Food> Foods = new(); public List<Drink> Drinks = new(); public string[] Hunts = Array.Empty<string>();
        public readonly HashSet<EntityDefinition> Prey = new();
        /// <summary>Foods / drinks by block or item id (filled by the registry): lookups instead of list scans.</summary>
        public readonly Dictionary<int, Food> FoodBlocks = new(), FoodItems = new(); public readonly Dictionary<int, Drink> DrinkBlocks = new();
        public double FoodCap => FoodKgDay * ReserveDays; public double WaterCap => WaterUnitsDay * WaterReserveDays;
    }
    public sealed class SpawnSpec { public string[] Biomes = Array.Empty<string>(); public double Weight = 1; public int GroupMin = 1, GroupMax = 1, MaxNear = 6; public string On = "ground"; }

    public static readonly string[] Behaviors = { "", "player", "item", "projectile", "animal" };

    public static EntityDefinition Parse(JsonElement e, string file)
    {
        var d = new EntityDefinition { Json = e };
        d.Id = Get(e, "id") is { ValueKind: JsonValueKind.Number } id ? id.GetInt32() : throw new InvalidDataException($"{file}: an entity has no numeric id");
        d.IdName = Str(e, "id_name"); d.Namespace = Str(e, "namespace", "base"); d.Name = Str(e, "name", d.IdName);
        if (d.IdName.Length == 0) throw new InvalidDataException($"{file}: entity {d.Id} has no id_name");
        string who = $"{file}: entity {d.FullName}";
        const string D = "properties.definition.";
        d.Behavior = Str(e, D + "behavior");
        if (Array.IndexOf(Behaviors, d.Behavior) < 0) throw new InvalidDataException($"{who}: unknown behavior '{d.Behavior}' ({string.Join(", ", Behaviors.Skip(1))} or none)");
        d.Width = Num(e, D + "hitbox.width", .5); d.Height = Num(e, D + "hitbox.height", .5);
        if (d.Width <= 0 || d.Height <= 0 || d.Width > 4 || d.Height > 8) throw new InvalidDataException($"{who}: hitbox must be 0..4 wide and 0..8 high");
        d.Mass = Num(e, D + "mass"); d.Gravity = Bool(e, D + "gravity", true); d.Drag = Num(e, D + "drag", .5); d.Friction = Num(e, D + "friction", 8);
        d.Floats = Bool(e, D + "floats"); d.Saved = Bool(e, D + "saved", true); d.DespawnTime = Num(e, D + "despawn_time");
        d.MaxHealth = Num(e, D + "max_health"); d.WalkSpeed = Num(e, D + "walk_speed", 1.5); d.Damage = Num(e, D + "damage", 4);
        d.PickupDelay = Num(e, D + "pickup_delay", .5); d.PickupRadius = Num(e, D + "pickup_radius", 1.5); d.MergeRadius = Num(e, D + "merge_radius", 1);
        d.Aquatic = Bool(e, D + "aquatic"); d.Dives = Bool(e, D + "dives") || d.Aquatic;
        d.JumpHeight = Num(e, D + "jump_height", 1.3); d.FleeRadius = Num(e, D + "flee_radius"); d.Hop = Bool(e, D + "hop"); d.PickupItem = Str(e, D + "pickup_item");
        if (Get(e, D + "drops") is { ValueKind: JsonValueKind.Array } ds)
            foreach (var x in ds.EnumerateArray())
            {
                int c = (int)Num(x, "count", 1), mn = (int)Num(x, "min", c), mx = (int)Num(x, "max", mn);
                if (mn < 0 || mx < mn) throw new InvalidDataException($"{who}: drop '{Str(x, "id_name")}' needs 0 <= min <= max");
                d.Drops.Add((Str(x, "id_name"), mn, mx));
            }
        if (Get(e, D + "model.boxes") is { ValueKind: JsonValueKind.Array } bs)
        {
            var list = new List<ModelBox>();
            foreach (var b in bs.EnumerateArray())
            {
                double[] V(string k, double[] def) => Get(b, k) is { ValueKind: JsonValueKind.Array } a && a.GetArrayLength() == 3 ? a.EnumerateArray().Select(x => x.GetDouble()).ToArray() : def;
                var f = V("from", null); var t = V("to", null);
                if (f == null || t == null) throw new InvalidDataException($"{who}: a model box needs \"from\" and \"to\" ([x, y, z] in pixels)");
                var pv = V("pivot", new[] { (f[0] + t[0]) / 2, Math.Max(f[1], t[1]), (f[2] + t[2]) / 2 });
                list.Add(new ModelBox { X0 = Math.Min(f[0], t[0]), Y0 = Math.Min(f[1], t[1]), Z0 = Math.Min(f[2], t[2]), X1 = Math.Max(f[0], t[0]), Y1 = Math.Max(f[1], t[1]), Z1 = Math.Max(f[2], t[2]),
                    PX = pv[0], PY = pv[1], PZ = pv[2], Swing = Math.Sign((int)Num(b, "swing")),
                    U = Get(b, "uv") is { ValueKind: JsonValueKind.Array } uv && uv.GetArrayLength() == 2 ? uv[0].GetInt32() : 0, V = Get(b, "uv") is { ValueKind: JsonValueKind.Array } uv2 && uv2.GetArrayLength() == 2 ? uv2[1].GetInt32() : 0 });
            }
            d.Model = list.ToArray(); d.Skin = Str(e, D + "model.texture");
            if (d.Model.Length > 0 && d.Skin.Length == 0) { Console.Error.WriteLine($"warning: {who}: the model has no \"texture\" (its skin in entity_textures): not drawn"); d.Model = Array.Empty<ModelBox>(); }
        }
        if (Get(e, D + "needs") is { ValueKind: JsonValueKind.Object } nd)
        {
            var n = d.Needs = new NeedsSpec { FoodKgDay = Num(nd, "food_kg_day"), WaterUnitsDay = Num(nd, "water_units_day"), ReserveDays = Num(nd, "reserve_days", 3), WaterReserveDays = Num(nd, "water_reserve_days", 1.5), SenseRadius = Num(nd, "sense_radius", 16), Attack = Num(nd, "attack", 3) };
            if (n.FoodKgDay < 0 || n.WaterUnitsDay < 0 || n.ReserveDays <= 0 || n.WaterReserveDays <= 0 || n.SenseRadius <= 0 || n.SenseRadius > 64) throw new InvalidDataException($"{who}: needs: amounts must be >= 0, reserve_days > 0, sense_radius 1..64");
            if (Get(nd, "foods") is { ValueKind: JsonValueKind.Array } fs)
                foreach (var x in fs.EnumerateArray())
                {
                    var f = new Food { Block = Str(x, "block"), Item = Str(x, "item"), Kg = Num(x, "kg"), Becomes = Str(x, "becomes", "air") };
                    if ((f.Block.Length > 0) == (f.Item.Length > 0) || f.Kg <= 0) throw new InvalidDataException($"{who}: a food needs either \"block\" or \"item\" and kg > 0");
                    n.Foods.Add(f);
                }
            if (Get(nd, "drinks") is { ValueKind: JsonValueKind.Array } dr)
                foreach (var x in dr.EnumerateArray()) n.Drinks.Add(new Drink { Block = Str(x, "block"), Units = Num(x, "units", 1), Becomes = Str(x, "becomes") });
            if (Get(nd, "hunts") is { ValueKind: JsonValueKind.Array } hs) n.Hunts = hs.EnumerateArray().Select(h => h.GetString() ?? "").ToArray();
            if (n.WaterUnitsDay > 0 && n.Drinks.Count == 0) throw new InvalidDataException($"{who}: needs water but has no drinks");
            if (n.FoodKgDay > 0 && n.Foods.Count == 0) throw new InvalidDataException($"{who}: needs food but has no foods");
        }
        if (Get(e, D + "spawn") is { ValueKind: JsonValueKind.Object } sp)
        {
            var s = d.Spawn = new SpawnSpec { Weight = Num(sp, "weight", 1), MaxNear = (int)Num(sp, "max_near", 6), On = Str(sp, "on", "ground") };
            if (Get(sp, "biomes") is { ValueKind: JsonValueKind.Array } bi) s.Biomes = bi.EnumerateArray().Select(b => b.GetString() ?? "").ToArray();
            if (Get(sp, "group") is { ValueKind: JsonValueKind.Array } gr && gr.GetArrayLength() == 2) { s.GroupMin = gr[0].GetInt32(); s.GroupMax = gr[1].GetInt32(); }
            if (s.On != "ground" && s.On != "water" && s.On != "underwater") throw new InvalidDataException($"{who}: spawn.on must be ground, water or underwater");
            if (s.GroupMin < 1 || s.GroupMax < s.GroupMin || s.Weight <= 0) throw new InvalidDataException($"{who}: spawn needs weight > 0 and 1 <= group min <= max");
        }
        d.State = StateSchema.Parse(Get(e, "properties.instance_state"), who, 32);
        if (d.Behavior == "item" && d.State.Find("item") is not { Type: "inventory" }) throw new InvalidDataException($"{who}: an item entity needs an inventory field \"item\" (1 slot) in instance_state");
        return d;
    }
}
