using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// One block from block_definitions.txt. Editor keys: type, namespace, id_name, id, name, stateless, group_tags, textures, ui_id, properties.definition,
/// properties.instance_state (see <see cref="StateSchema"/>). Game keys read from properties.definition (all optional, defaults in brackets):
///   model [cube]          cube | cross (crossed sprites) | liquid | attached (see attach) | boxes (see boxes) | flames (sheets on the sides of what burns round it: Flames.Sheets)
///   boxes                 boxes model: [{"x","y","z","w","h","d", "textures": {...optional, same slots as the block}}] in block units (0..1)
///   geometry.collision    physical hitbox, list of boxes (missing: full block for cubes, nothing for other models; [] = walk through)
///   geometry.selection    what the cursor targets / breaks (missing: full block, nothing for liquids; [] = untargetable)
///   geometry.state_overrides  [{"when": {state fields}, "boxes", "collision", "selection", "textures"}]: every matching entry replaces those keys
///                         (textures are merged into the block's slots), in list order
///   rotation [none]       none | horizontal | all: boxes, geometry and face textures turn with the "facing" state field (added automatically:
///                         north, east, south, west [, up, down]); "north" = as written in the definition
///   placement_facing [toward_player]  toward_player (the block's north side faces you, e.g. a furnace front) | away (stairs, doors, beds)
///   multiblock.parts      [{"offset": [x, y, z], "state": {fields identifying the part}}], offsets relative to the facing; placing checks that
///                         every part fits, breaking one part removes all
///   behavior              name of the C# behaviour (door, bed, container, smelting, stairs, connecting, ...)
///   connects_to           connecting blocks (fences): group tags of the neighbours they join (full solid cubes always count)
///   attach                vine (thin planes on supporting sides) | pod (small box hanging on a log)
///   random_offset [true]  cross: jitter the sprite position per block
///   waterlogged [false]   sits inside water (underwater plants: water faces next to it are hidden, breaking it leaves water)
///   lod_color [r,g,b]     colour of this block as a surface block on distant LOD terrain
///   mass                  kg of the whole block (every block has one, see Mass: density x the volume it really fills)
///   keeps                 numbers of its state that are set by the player, which a saved structure remembers (never what is in it) (Blueprint)
///   burns                 {"seconds", "catches"}: how long a fire takes to eat it, how easily it catches (0 to 1; 1: from any spark) (Flames)
///   airtight              does its material hold air (every block says; false: leaves, sand, chests, machines with vents or intakes);
///                         which faces seal comes from its collision boxes in that state (Blocks.SealedFaces: a plate seals one face)
///   drag_cd [1.05]        drag coefficient of its faces that meet the air on a vessel (flat 1.05, nose cone 0.3)
///   crash_speed [10]      impact speed in m/s that breaks it on a vessel (glass 6, plants 5, soil 8, wood 12, stone 15, metal 20)
///   crush [crash_speed/2] bar a wall of it takes between water outside and a dry room inside a vessel before it gives in
///   engine, fuel_tank, decoupler, docking_port, command, reaction_wheel: rocket parts, see <see cref="VesselPart"/>
///   render.layer [opaque] opaque (hides neighbour faces) | cutout | translucent | liquid
///   render.connect_group  faces between two blocks of the same group are hidden (leaves, glass, ice)
///   render.sway [none]    none | leaves | plant | underwater (vertex animation in the shader)
///   render.emissive [0]   > 0: self-lit and glowing (lava, magma, sea lanterns)
///   render.casts_shadow [true]
///   sounds                {"break", "place", "step", "use"}: sound id_names from sound_definitions.txt (nothing plays yet)
/// textures: "all", or "top" / "bottom" / "side", or per face "north" (-z) / "south" (+z) / "east" (+x) / "west" (-x) / "top" / "bottom";
/// a face takes its own slot, then "side" (horizontal faces), then "all".
/// group_tags used by the game: "log" (trees / cocoa attach to it), "leaves".
/// </summary>
public sealed class BlockDefinition
{
    public int Id; public string Namespace, IdName, Name;
    public string FullName => Namespace + ":" + IdName;
    public string[] Tags = Array.Empty<string>();
    public readonly Dictionary<string, int> Textures = new(); // flattened slot path ("all", "lower.closed") -> block texture layer
    /// <summary>Block texture name -> layer (set by GameAssets before blocks are parsed; unknown names throw).</summary>
    public static Func<string, int> TextureLayer = n => throw new InvalidDataException($"block texture '{n}': textures are not loaded");
    public string Model = "cube", Attach = "", RenderLayer = "opaque", ConnectGroup = "", Sway = "none", Rotation = "none", Behavior = "", UiId = "";
    /// <summary>The item that places it, when it is one kind of that (<see cref="BlockKinds"/>); null: no kinds.</summary>
    public string KindOf;
    public bool FacingAway;
    /// <summary>It stands on the block it is clicked onto and points away from it (a thruster, a propeller, a decoupler): 2. 1: the same, but on top of a block as it is looked at (an engine set on the stage under it: its bell down). 0: it only goes by how one looks.</summary>
    public int Mount;
    /// <summary>What is set on it: the numbers of its state a saved structure remembers ("keeps"; <see cref="Blueprint"/>). "lv*": all that begin so; "#filter": an item.</summary>
    public string[] Keeps = Array.Empty<string>();
    public string[] ConnectsTo = Array.Empty<string>();
    /// <summary>Texture of each face of the default state, in the mesher's face order: +x (east), -x (west), +y (top), -y (bottom), +z (south), -z (north).</summary>
    public int[] Faces = new int[6];
    public sealed class ModelBox { public BlockBox Box; public Dictionary<string, int> Tex; public int[] Faces; }
    public ModelBox[] Boxes = Array.Empty<ModelBox>();
    /// <summary>null = full block.</summary>
    public BlockBox[] Collision, Selection;
    /// <summary>A state override: Boxes replace the model's boxes, AddBoxes are added to them (cable / pipe arms: one override per side).</summary>
    public sealed class Override { public JsonElement When; public ModelBox[] Boxes, AddBoxes; public BlockBox[] Collision, Selection; public bool HasCollision, HasSelection; public Dictionary<string, int> Textures; }
    public Override[] Overrides = Array.Empty<Override>();
    public sealed class Part { public int X, Y, Z; public JsonElement State; }
    /// <summary>A moving part (properties.definition.moving_parts): boxes (they may reach out of the block, e.g. blades) turning around Axis
    /// through Pivot (block-local) at the speed of the block's rotation network (block entity numbers "angle" / "speed") times Speed.</summary>
    /// <summary>Axis2 (optional, "axis2"): a second turn applied first, by the block entity number "angle2" (a sun tracker tilting both ways).</summary>
    /// <summary>HideAtRest ("hide_at_rest"): not drawn while its angle is 0 and it is still (a hatch's leaf: closed, the cells' own boxes show it).</summary>
    public sealed class MovingPart { public ModelBox[] Boxes; public V3 Axis = new(0, 0, 1), Pivot = new(.5, .5, .5); public V3? Axis2; public double Speed = 1; public bool HideAtRest; }
    public MovingPart[] MovingParts = Array.Empty<MovingPart>();
    public Part[] Parts = Array.Empty<Part>();
    /// <summary>properties.definition.cabin: a cabin one sits in, many blocks big (<see cref="CubePlanet.Cabin"/>): its parts, collision, air and look come from it.</summary>
    public Cabin Cabin;
    public StateSchema State = new();
    public Dictionary<string, string> Sounds = new();
    public static readonly string[] FaceNames = { "east", "west", "top", "bottom", "south", "north" };
    public bool RandomOffset = true, Waterlogged, CastsShadow = true;
    /// <summary>geometry.collision / geometry.selection = "boxes": the visible boxes of the current state (cables, pipes).</summary>
    public bool CollideBoxes, SelectBoxes;
    /// <summary>connect_solid (default true): "connecting" blocks also join full solid cubes (fences do, cables and pipes don't).</summary>
    public bool ConnectSolid = true;
    public double Emissive, Hardness = 1;
    /// <summary>Which tool breaks it quickly ("": none does), the least grade of it that breaks it at all (0: a bare hand), and what can be made standing at it ("workbench", "anvil"; see <see cref="Digging"/>, <see cref="Crafting"/>).</summary>
    public string Tool = "", Station = ""; public int Needs;
    /// <summary>How long it burns (s; 0: it doesn't) and how easily it catches (0 to 1).</summary>
    public double BurnSeconds, BurnCatches;
    /// <summary>"light_level" (0..15): the block light it gives off aboard a vessel (VesselLight), one less a block; "ring_sky": a ring's sky
    /// (its sky panels, sun strips): the faces of a ring's hall open up to it are lit by the ring's day, and it glows with it.</summary>
    public int LightLevel; public bool RingSky;
    /// <summary>Mass in kg of the whole block (a multiblock: all its parts), properties.definition.mass; see <see cref="Mass"/>.</summary>
    public double Mass;
    /// <summary>properties.definition.airtight: the material holds air (see <see cref="Blocks.SealedFaces"/>); AirtightSet: the key is there.</summary>
    public bool Airtight, AirtightSet;
    /// <summary>properties.definition.drag_cd: drag coefficient of its exposed faces (a flat face 1.05, a nose cone less); crash_speed: m/s
    /// of impact that breaks it. Every block says both (DragSet / CrashSet: the key is there).</summary>
    /// <summary>What it takes a blast to break it (kJ; 0: from its mass and crash speed, Explosions.Toughness).</summary>
    public double Blast;
    /// <summary>properties.definition.heat: what it stands of the hot air of going fast (Reentry).</summary>
    public Reentry.Def Heat = new();
    /// <summary>The air it takes the place of (m^3; below 0: what its collision boxes hold): cloth, drawn as a whole block, next to none.</summary>
    public double Displaces = -1;
    public double DragCd = 1.05, CrashSpeed = 10; public bool DragSet, CrashSet;
    /// <summary>properties.definition.crush: the pressure (bar) a wall of it takes before it gives in (the water's outside a dry room deep
    /// under: Buoyancy.Crush); without the key, half its crash_speed (glass 3 bar, about 30 m of water; wood 6, stone 7.5, metal 10).</summary>
    public double Crush = 5;
    /// <summary>Rocket part keys (engine, fuel_tank, decoupler, docking_port, command, reaction_wheel; the "launch_pad" group tag); null: none.</summary>
    public VesselPart Vessel;
    public int[] LodColor = { 128, 128, 128 };
    public JsonElement Json; // the full definition, for keys other systems read
    /// <summary>Do some states look or collide differently (rotation, overrides)? Then the game looks up a variant per state word.</summary>
    public bool HasVariants => Rotation != "none" || Overrides.Length > 0;

    public bool HasTag(string t) => Array.IndexOf(Tags, t) >= 0;
    /// <summary>Texture of a slot, falling back to "all" / "default" / the first slot.</summary>
    public int Texture(string slot = "all") => Texture(Textures, slot);
    static int Texture(Dictionary<string, int> tex, string slot)
    {
        if (tex.TryGetValue(slot, out int t) || tex.TryGetValue("all", out t) || tex.TryGetValue("default", out t)) return t;
        foreach (var v in tex.Values) return v;
        return 0;
    }
    /// <summary>Face textures from a slot map: the face's own slot, then side (horizontal faces), then all.</summary>
    public static int[] FacesOf(Dictionary<string, int> tex)
    {
        var f = new int[6];
        for (int i = 0; i < 6; i++)
            f[i] = tex.TryGetValue(FaceNames[i], out int t) ? t : (i != 2 && i != 3 && tex.TryGetValue("side", out t)) ? t : Texture(tex, "all");
        return f;
    }

    public static BlockDefinition Parse(JsonElement e, string file)
    {
        var b = new BlockDefinition { Json = e };
        b.Id = Get(e, "id") is { ValueKind: JsonValueKind.Number } id ? id.GetInt32() : throw new InvalidDataException($"{file}: a block has no numeric id");
        b.IdName = Str(e, "id_name"); b.Namespace = Str(e, "namespace", "base"); b.Name = Str(e, "name", b.IdName);
        if (b.IdName.Length == 0) throw new InvalidDataException($"{file}: block {b.Id} has no id_name");
        string who = $"{file}: block {b.FullName}";
        if (Get(e, "group_tags") is { ValueKind: JsonValueKind.Array } tags) b.Tags = tags.EnumerateArray().Select(t => t.GetString() ?? "").ToArray();
        if (Get(e, "textures") is { ValueKind: JsonValueKind.Object } tex) Flatten(b.Textures, tex, "");
        b.Faces = FacesOf(b.Textures);
        if (Get(e, "ui_id") is { ValueKind: JsonValueKind.Object } ui) b.UiId = Str(ui, "namespace", "base") + ":" + Str(ui, "id_name");
        const string D = "properties.definition.";
        b.Model = Str(e, D + "model", "cube"); b.Attach = Str(e, D + "attach"); b.Rotation = Str(e, D + "rotation", "none");
        b.Behavior = Str(e, D + "behavior");
        b.Keeps = Get(e, D + "keeps") is { ValueKind: JsonValueKind.Array } kp ? kp.EnumerateArray().Select(q => q.GetString()).ToArray() : Array.Empty<string>();
        b.Mount = Get(e, D + "mount") is { ValueKind: JsonValueKind.String } mt ? mt.GetString() == "out" ? 2 : 1 : 0;
        if (Get(e, D + "connects_to") is { ValueKind: JsonValueKind.Array } ct) b.ConnectsTo = ct.EnumerateArray().Select(t => t.GetString() ?? "").ToArray(); b.KindOf = Str(e, D + "kind_of", null); b.FacingAway = Str(e, D + "placement_facing", "toward_player") == "away";
        if (Get(e, D + "boxes") is { ValueKind: JsonValueKind.Array } boxes) b.Boxes = ParseBoxes(boxes);
        foreach (var mb in b.Boxes) mb.Faces = FacesOf(mb.Tex == null ? b.Textures : Merge(b.Textures, mb.Tex));
        b.Collision = BlockBox.ParseList(Get(e, D + "geometry.collision")) ?? (b.Model == "cube" ? null : Array.Empty<BlockBox>());
        b.Selection = BlockBox.ParseList(Get(e, D + "geometry.selection")) ?? (b.Model == "liquid" ? Array.Empty<BlockBox>() : null);
        b.CollideBoxes = Str(e, D + "geometry.collision") == "boxes"; b.SelectBoxes = Str(e, D + "geometry.selection") == "boxes";
        if (b.CollideBoxes) b.Collision = b.Boxes.Select(m => m.Box).ToArray();
        if (b.SelectBoxes) b.Selection = b.Boxes.Select(m => m.Box).ToArray();
        b.ConnectSolid = Bool(e, D + "connect_solid", true);
        b.Collision = FullToNull(b.Collision); b.Selection = FullToNull(b.Selection);
        if (Get(e, D + "geometry.state_overrides") is { ValueKind: JsonValueKind.Array } ovs)
            b.Overrides = ovs.EnumerateArray().Select(o =>
            {
                var ov = new Override { When = Get(o, "when") ?? default };
                if (Get(o, "boxes") is { ValueKind: JsonValueKind.Array } ob) ov.Boxes = ParseBoxes(ob);
                if (Get(o, "add_boxes") is { ValueKind: JsonValueKind.Array } oa) ov.AddBoxes = ParseBoxes(oa);
                if (Get(o, "collision") is { ValueKind: JsonValueKind.Array } oc) { ov.Collision = FullToNull(BlockBox.ParseList(oc)); ov.HasCollision = true; }
                if (Get(o, "selection") is { ValueKind: JsonValueKind.Array } os) { ov.Selection = FullToNull(BlockBox.ParseList(os)); ov.HasSelection = true; }
                if (Get(o, "textures") is { ValueKind: JsonValueKind.Object } ot) { ov.Textures = new(); Flatten(ov.Textures, ot, ""); }
                return ov;
            }).ToArray();
        if (Get(e, D + "multiblock.parts") is { ValueKind: JsonValueKind.Array } parts)
            b.Parts = parts.EnumerateArray().Select(p =>
            {
                var off = Get(p, "offset") is { ValueKind: JsonValueKind.Array } oa ? oa.EnumerateArray().Select(v => v.GetInt32()).ToArray() : new int[3];
                if (off.Length == 2) off = new[] { off[0], off[1], 0 }; // the editor's 2D offsets
                return new Part { X = off[0], Y = off[1], Z = off.Length > 2 ? off[2] : 0, State = Get(p, "state") ?? default };
            }).ToArray();
        if (Get(e, D + "moving_parts") is { ValueKind: JsonValueKind.Array } mps)
            b.MovingParts = mps.EnumerateArray().Select(mp =>
            {
                var m = new MovingPart { Boxes = Get(mp, "boxes") is { ValueKind: JsonValueKind.Array } mb ? ParseBoxes(mb, true) : Array.Empty<ModelBox>(), Speed = Num(mp, "speed", 1) };
                m.HideAtRest = Get(mp, "hide_at_rest") is { ValueKind: JsonValueKind.True };
                m.Axis = Str(mp, "axis", "z") switch { "x" => new V3(1, 0, 0), "y" => new V3(0, 1, 0), _ => new V3(0, 0, 1) };
                if (Str(mp, "axis2", "") is { Length: > 0 } a2) m.Axis2 = a2 switch { "x" => new V3(1, 0, 0), "y" => new V3(0, 1, 0), _ => new V3(0, 0, 1) };
                if (Get(mp, "pivot") is { ValueKind: JsonValueKind.Array } pv && pv.GetArrayLength() == 3) { var a = pv.EnumerateArray().Select(v => v.GetDouble()).ToArray(); m.Pivot = new V3(a[0], a[1], a[2]); }
                foreach (var x in m.Boxes) x.Faces = FacesOf(x.Tex == null ? b.Textures : Merge(b.Textures, x.Tex));
                return m;
            }).ToArray();
        if (Get(e, D + "sounds") is { ValueKind: JsonValueKind.Object } snd) foreach (var p in snd.EnumerateObject()) b.Sounds[p.Name] = p.Value.GetString();
        b.RandomOffset = Bool(e, D + "random_offset", true); b.Waterlogged = Bool(e, D + "waterlogged");
        b.RenderLayer = Str(e, D + "render.layer", b.Model == "cube" ? "opaque" : b.Model == "liquid" ? "liquid" : "cutout");
        b.ConnectGroup = Str(e, D + "render.connect_group"); b.Sway = Str(e, D + "render.sway", "none");
        b.LightLevel = Math.Clamp((int)Num(e, D + "light_level"), 0, 15); b.RingSky = Bool(e, D + "ring_sky", false);
        b.Emissive = Num(e, D + "render.emissive"); b.CastsShadow = Bool(e, D + "render.casts_shadow", true); b.Hardness = Num(e, D + "hardness", 1); b.Tool = Str(e, D + "tool"); b.Needs = Array.IndexOf(Digging.Grades, Str(e, D + "needs")); b.Station = Str(e, D + "station");
        if (Array.IndexOf(Digging.Kinds, b.Tool) < 0) throw new InvalidDataException($"{file}: block {b.FullName}: unknown tool '{b.Tool}' (pickaxe, axe, shovel)"); if (b.Needs < 0 || b.Needs > 0 && b.Tool.Length == 0) throw new InvalidDataException($"{file}: block {b.FullName}: \"needs\" is one of stone, iron, steel, and there has to be a \"tool\""); if (b.Station.Length > 0 && Array.IndexOf(Crafting.Stations, b.Station) < 1) throw new InvalidDataException($"{file}: block {b.FullName}: unknown station '{b.Station}'");
        b.BurnSeconds = Num(e, D + "burns.seconds"); b.BurnCatches = Num(e, D + "burns.catches"); b.Mass = Num(e, D + "mass");
        b.AirtightSet = Get(e, D + "airtight") is { ValueKind: JsonValueKind.True or JsonValueKind.False }; b.Airtight = Bool(e, D + "airtight");
        b.DragSet = Get(e, D + "drag_cd") is { ValueKind: JsonValueKind.Number }; b.DragCd = Num(e, D + "drag_cd", 1.05); b.Displaces = Num(e, D + "displaces", -1);
        b.CrashSet = Get(e, D + "crash_speed") is { ValueKind: JsonValueKind.Number }; b.CrashSpeed = Num(e, D + "crash_speed", 10); b.Blast = Num(e, D + "blast", 0);
        b.Crush = Num(e, D + "crush", b.CrashSpeed / 2); if (b.Crush <= 0) throw new InvalidDataException($"{who}: crush must be > 0 bar");
        b.Vessel = VesselPart.Parse(e, who, b.Tags); b.Heat = Reentry.Def.Parse(e, who, b.Mass);
        if (Get(e, D + "lod_color") is { ValueKind: JsonValueKind.Array } lc && lc.GetArrayLength() >= 3) b.LodColor = lc.EnumerateArray().Take(3).Select(v => v.GetInt32()).ToArray();
        string[] models = { "cube", "cross", "liquid", "attached", "boxes", "flames" }, layers = { "opaque", "cutout", "translucent", "liquid" }, sways = { "none", "leaves", "plant", "underwater" };
        if (Array.IndexOf(models, b.Model) < 0) throw new InvalidDataException($"{who}: unknown model '{b.Model}' (use {string.Join(", ", models)})");
        if (Array.IndexOf(layers, b.RenderLayer) < 0) throw new InvalidDataException($"{who}: unknown render.layer '{b.RenderLayer}' (use {string.Join(", ", layers)})");
        if (Array.IndexOf(sways, b.Sway) < 0) throw new InvalidDataException($"{who}: unknown render.sway '{b.Sway}' (use {string.Join(", ", sways)})");
        if (b.Model == "attached" && b.Attach != "vine" && b.Attach != "pod") throw new InvalidDataException($"{who}: model 'attached' needs attach = vine or pod");
        b.Cabin = Cabin.Parse(e, who);
        if (b.Model == "boxes" && b.Boxes.Length == 0 && b.MovingParts.Length == 0 && b.Cabin == null) throw new InvalidDataException($"{who}: model 'boxes' needs a non-empty boxes list (or moving_parts)");
        if (b.Rotation != "none" && b.Rotation != "horizontal" && b.Rotation != "all") throw new InvalidDataException($"{who}: unknown rotation '{b.Rotation}' (use none, horizontal, all)");

        // instance state (packed fields: 16 bits); rotating blocks get a "facing" field if they don't declare one
        b.State = StateSchema.Parse(Get(e, "properties.instance_state"), who, 16);
        if (b.Rotation != "none" && b.State.Find("facing") == null)
        {
            var vals = b.Rotation == "all" ? new[] { "north", "east", "south", "west", "up", "down" } : new[] { "north", "east", "south", "west" };
            var f = new StateSchema.Field { Name = "facing", Type = "string", Values = vals, Count = vals.Length, Packed = true, Bits = vals.Length > 4 ? 3 : 2, Shift = b.State.Bits };
            b.State.Packed.Add(f); b.State.Bits += f.Bits;
            if (b.State.Bits > 16) throw new InvalidDataException($"{who}: packed state fields need {b.State.Bits} bits with facing, at most 16 fit");
        }
        if (b.Cabin != null) { b.Parts = b.Cabin.Parts(b.State); if (b.State.Bits > BlockOrient.Shift) throw new InvalidDataException($"{who}: a cabin of {b.Parts.Length} cells is too big"); }
        else if (b.Parts.Length > 0)
        {   // every part must be told apart by its state, so breaking any part finds the others
            var words = b.Parts.Select(p => b.State.Apply(0, p.State)).ToArray();
            if (words.Distinct().Count() != words.Length) throw new InvalidDataException($"{who}: multiblock parts need different \"state\" values (e.g. half: lower / upper)");
        }
        return b;
    }

    /// <summary>Which multiblock part a state word belongs to (-1 if none).</summary>
    public int PartOf(uint word)
    {
        if (Cabin != null) { int c = State.Packed.First(f => f.Name == Cabin.CellField).Index(word); return c < Parts.Length ? c : -1; }
        for (int i = 0; i < Parts.Length; i++) if (Parts[i].State.ValueKind == JsonValueKind.Object && State.Matches(word, Parts[i].State)) return i;
        return -1;
    }

    static ModelBox[] ParseBoxes(JsonElement arr, bool free = false) => arr.EnumerateArray().Select(be =>
    {
        var mb = new ModelBox { Box = BlockBox.Parse(be, free) };
        if (Get(be, "textures") is { ValueKind: JsonValueKind.Object } bt) { mb.Tex = new(); Flatten(mb.Tex, bt, ""); }
        return mb;
    }).ToArray();
    static BlockBox[] FullToNull(BlockBox[] l) => l != null && l.Length == 1 && l[0].Equals(BlockBox.Full) ? null : l;
    public static Dictionary<string, int> Merge(Dictionary<string, int> a, Dictionary<string, int> b)
    {
        var m = new Dictionary<string, int>(a); foreach (var kv in b) m[kv.Key] = kv.Value; return m;
    }
    static void Flatten(Dictionary<string, int> into, JsonElement o, string prefix)
    {
        foreach (var p in o.EnumerateObject())
        {
            string k = prefix.Length == 0 ? p.Name : prefix + "." + p.Name;
            if (p.Value.ValueKind == JsonValueKind.Number) into[k] = p.Value.GetInt32(); // old files: the texture's layer number
            else if (p.Value.ValueKind == JsonValueKind.String) into[k] = TextureLayer(p.Value.GetString());
            else if (p.Value.ValueKind == JsonValueKind.Object) Flatten(into, p.Value, k);
        }
    }
}
