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
///                 flee_radius (runs from a player closer than this; 0 = only when hit), drops [{"id_name", "min", "max"} or {"id_name", "count"}]
///   model         {"boxes": [{"from": [x,y,z], "to": [x,y,z], "texture": "block texture name", "pivot": [x,y,z], "swing": 1}]}
///                 pixels (16 = one block): x right, y up, z forward, origin at the feet; "swing" boxes (legs) swing about their pivot
///                 while walking, +1 / -1 for the two leg pairs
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
    public bool Gravity = true, Floats, Saved = true, Hop;
    public string PickupItem = "";
    public List<(string item, int min, int max)> Drops = new();
    public StateSchema State = new();
    public ModelBox[] Model = Array.Empty<ModelBox>();
    public JsonElement Json;

    /// <summary>A model box in pixels (16 = 1 block); Texture = block texture name; Swing != 0: a leg swinging about Pivot while walking.</summary>
    public sealed class ModelBox { public double X0, Y0, Z0, X1, Y1, Z1, PX, PY, PZ; public string Texture = ""; public int Swing; public int Tex; }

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
                    PX = pv[0], PY = pv[1], PZ = pv[2], Texture = Str(b, "texture"), Swing = Math.Sign((int)Num(b, "swing")) });
            }
            d.Model = list.ToArray();
        }
        d.State = StateSchema.Parse(Get(e, "properties.instance_state"), who, 32);
        if (d.Behavior == "item" && d.State.Find("item") is not { Type: "inventory" }) throw new InvalidDataException($"{who}: an item entity needs an inventory field \"item\" (1 slot) in instance_state");
        return d;
    }
}
