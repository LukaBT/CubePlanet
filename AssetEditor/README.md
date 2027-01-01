# Asset Editor (Cube Planet)

A Python / Tkinter editor for **block, item and entity textures and every definition file** of Cube Planet (and the older 2D game: its
projects still load). It writes exactly the files the game loads from `Assets/`.

```
pip install pillow          # Tkinter ships with Python (Linux: apt install python3-tk)
python asset_editor.py
python test_editor.py       # headless checks (loads ../Assets, 3D rules, icons, export)
python test_gui.py          # builds the windows hidden and drives the Block 3D tab
```

## Working on the game's assets
**File > Open Cube Planet Assets folder** (shown when the editor sits in the CubePlanet repo), edit, then **File > Save** (or **Export
game files to folder** and pick `Assets/`). Both write the three texture folders (one PNG per texture, named after it; pictures of deleted
or renamed textures are removed), their definitions files and every definitions file; *Save* adds the editor's `project_settings.json`.
Run the game with `--assets <folder>` to try an export that is somewhere else. Old projects and asset folders with atlases still open;
saving writes them in the new form.

| File | Content |
|---|---|
| `block_textures/`, `item_textures/`, `entity_textures/` | One PNG per texture, named after it: block textures 16x16, item pictures 32x32 (only items with their own picture, named like the item), entity skins any size (up to 256) |
| `block_texture_definitions.txt`, `item_texture_definitions.txt`, `entity_texture_definitions.txt` | `{"textures": [{"name": "grass"}, ...]}`: the textures in order (their GPU layers) |
| (old format, still read) `block_texture_atlas.png`, `item_texture_atlas.png` | Texture grids (RGBA). Block textures 16x16 (square, power of two), item pictures 32x32 (only items with `icon` "texture": block items get their icon from the game, see below) |
| (old format, still read) `block_texture_definitions.txt`, `item_texture_definitions.txt` | `texture_size: W H`, `textures_per_row: N`, `texture_rows: N`, then `id name x y` |
| `block_definitions.txt`, `item_definitions.txt`, `ui_definitions.txt` | `{"blocks": [...]}`, `{"items": [...]}`, `{"uis": [...]}` |
| `recipe_definitions.txt`, `sound_definitions.txt`, `entity_definitions.txt` | `{"recipes": [...]}`, `{"sounds": [...], "materials": [...], "events": [...]}`, `{"entities": []}` (optional when loading) |

Loading accepts a bare list or a single object, `//` and `/* */` comments and trailing commas. IDs are 1..65535 (0 = air / empty); block IDs and
item IDs are separate spaces. Definitions name textures (block `textures` slots, a model's skin); inside the editor each texture has a
number (shown in the texture tabs) that only lives while it is open. The game stops at startup with the file name and problem when something
is wrong (unknown model, texture, sound, UI, too many state bits, two parts with the same state...).

## Tabs
* **Item / Block / Entity Textures** - pixel editor (pen, eraser, fill, picker, make-transparent, undo, rotate, flip, bulk text import /
  export). Entity textures are skins of any size (new ones 64 x 64); a new entity in the Entities tab gets a blank skin named like it.
* **Item / Block / UI Definitions** - list + JSON editor with helpers (groups, add property, texture slot, geometry preset (3D presets first,
  then the old 2D ones), link UI, UI widgets).
* **Block 3D** - the block of the list as a form: model and attach, rotation, placement facing, behaviour, UI; **face textures** with
  thumbnails in three modes (*all*, *top / side / bottom*, *six faces*; switching fills the new slots from the current look); render flags;
  **geometry presets** (full, slabs, bottom / top slab, vertical slab, joining / upside-down stairs, connecting fence, fence post, door, bed,
  plant, no hitbox); sound slots; the **instance-state field editor** with
  a live packed-bit counter (red above 16); the **multiblock part editor**; a **3D preview** with a picker per state field (facing, open,
  half...); **Animate moving parts** (turns `moving_parts` in the preview); **Refresh item icon preview** (block items are not painted into the item atlas: the game draws their icon itself, see `icon`).
* **Sounds** (the list, its files in `Assets/sounds/`, a Play button; recordings, and what `make_sounds.py` makes, see SOUNDS.md), **Recipes** (a furnace's; and what is made by hand, at the workbench or the anvil, typed as `1 #planks, 4 stick`), **Entities** (form, model / needs / spawn JSON, a front and side preview drawn from the skin, the game's rules).
* **Breaking** - every block in one table with its hardness, tool, least grade and the seconds it takes by hand and with each tool: pick one or many, set a value for all of them; under it the tools (any item can be one). The
  same three fields of a single block are in Block 3D.
* **Guide** - what the game's guide says: a table of all items with what each is for, where nature has it, whether only on other worlds, and what one needs first to get it; under it the steps of the tech tree and what opens each. Letters
  the game cannot write and items that do not exist are refused.
* **Sound uses** - which sound is heard for what, in three tables: *what blocks are made of* (a material's step, break, place, hit), *single blocks* (their material, sounds of their own), *the game itself* (docking, wind, picking up,
  explosions ...). Only sounds that fit are offered; Play plays the picked one.
* **Project Settings** - default namespace, texture sizes, atlas grid.

## Block keys
Top level: `type` "block", `namespace`, `id_name`, `id`, `name`, `stateless`, `group_tags` (game uses `log`, `leaves`), `textures`, `ui_id`
`{namespace, id_name}`, `properties.definition`, `properties.instance_state`.

`textures` - slots -> block texture IDs: `all`; or `top` / `bottom` / `side`; or `north` (-z) / `south` (+z) / `east` (+x) / `west` (-x) /
`top` / `bottom`. A face uses its own slot, then `side`, then `all`. A rotating block's `north` side is its front.

`properties.definition` (all optional, default first):

| Key | Meaning |
|---|---|
| `model` | `cube` / `cross` (crossed sprites) / `liquid` / `attached` (+ `attach`: `vine` / `pod`) / `boxes` |
| `boxes` | `[{"x","y","z","w","h","d", "textures": {...}}]` block units 0..1, y up; textures are cut to the box |
| `geometry.collision` | boxes the player collides with; missing = full block for cubes, none otherwise; `[]` = walk through |
| `geometry.selection` | boxes the cursor targets; missing = full block (none for liquids) |
| `geometry.state_overrides` | `[{"when": {field: value}, "boxes", "add_boxes", "collision", "selection", "textures"}]` in order, matching ones win; `add_boxes` adds boxes instead of replacing them (cable / pipe arms: one override per side) |
| `rotation` | `none` / `horizontal` / `all`; adds a `facing` state field (north, east, south, west [, up, down]) |
| `placement_facing` | `toward_player` (front faces you) / `away` (stairs, doors, beds) |
| `moving_parts` | `[{"axis": "x"/"y"/"z" (default z), "pivot": [x, y, z] (default the centre), "speed": 1, "boxes": [boxes as in "boxes", may reach out of the block]}]`: boxes turning around the axis through the pivot (block units, before the facing turn; north = -z is the front) at the block's rotation network speed x `speed` (block entity numbers `angle`, `speed`: add them to `instance_state`). Drawn turning in the game and in the Block 3D preview (Animate). A `boxes` model may have no fixed boxes if it has moving parts (shaft). |
| `multiblock.parts` | `[{"offset": [x, y, z], "state": {...}}]` relative to the facing; every part needs a different state |
| `behavior` | `door`, `bed`, `container`, `smelting`, `stairs` (shape from neighbours, `half` from the click), `connecting` (fences, cables, pipes: fields `north` `east` `south` `west`, optional `up` `down`), liquid pipes: group tag `liquid_pipe` + key `pipe`: `{"diameter": m}` (0.35 if missing), `turbine`, `pump` (key `pump`: `{"type": "centrifugal" / "piston", "max_head", "flow", "efficiency"}`), `battery`, `spring`, `drain` (hydro power), `wind_turbine` (key `wind_turbine`: `{"diameter": blade span in blocks, "power": E/s at 10 m/s straight into the blades}`), `shaft`, `generator` (rotation; see `moving_parts`), `coal_generator` (inventory `fuel`, numbers `burn` `burn_max`), cables: group tag `energy_cable` + key `cable`: `{"capacity": E/s at LV, "loss": share lost per block at full current, "max_voltage": "LV" / "MV" / "HV" (insulation), "upkeep": E/s per block (cooling)}` (64, 0.003, LV, 0 if missing), `lamp` (key `lamp`: `{"level" (<= 9), "power", "grow": 1 for a grow light}`, state `lit`), `electric_furnace` (key `electric_furnace`: `{"power", "speed"}`, inventories `input` `output`), `motor`, `gearbox`, `processor` (millstone, sawmill: key `processing`: `{"power", "recipes": [{"input", "output", "count", "work"}]}`, inventories `input` `output`), `mechanical_pump`, `tank_valve` (with group tag `liquid_tank_wall` on every tank block), `compressor`, `pipe_valve`, `miner` (key `miner`: `{"radius", "depth", "power"}`), `electrolyzer`, `gas_tank` (numbers `gas` 1 hydrogen / 2 oxygen, `mol`, `filter`), `fuel_cell`, gas pipes: group tag `gas_pipe`, dual pipes: extra group tag `dual_pipe`, `charger` (inventory `slot`), `sprinkler`, `elevator` (the motor, on top of blocks with id_name `guide_rail`), `elevator_car` (key `elevator_car`: `{"size": 1 / 3 / 5}`), `elevator_stop`, `extractor`, `conveyor` (states `shape` straight/left/right, `slope` flat/up/down, inventory `belt` 4 slots), `status_lamp` (state `level` 0..2), `solar_panel` (key `solar`: `{"power", "tilt_max"}`, a moving part as the panel; multiblock state `part`, first part = main), `transformer` (key `transformer`: `{"low": "LV", "high": "MV", "rating": E/s, "loss": share (0.02)}`; back = low side), any block: key `wire_anchor`: `{"x", "y", "z" attach point, "when": {state field: value}}` (wires attach there; a pylon uses `when` for its top part), liquids: model `liquid` + state `level` 1..8, key `liquid`: `{"density" kg/m^3, "viscosity" (moves every n-th tick), "boil" (units/s off an open surface)}`, `farmland` (state `moisture` 0..8), `crop` (state `age`; key `crop`: `{"seed": item, "harvest": [{"item", "min", "max"}]}`; see the game README) |
| `connects_to` | connecting blocks: group tags of the neighbours they join (full solid cubes count unless `connect_solid` is false) |
| `connect_solid` | `true` (default, fences) / `false` (cables, pipes): whether connecting blocks join any full solid cube |
| `geometry.collision`, `geometry.selection` = `"boxes"` | collide / select with the visible boxes of the current state (cables, pipes) |
| group tags `energy`, `energy_cable`, `water_pipe` | `energy`: cables connect to it; `energy_cable`: carries energy between machines; `water_pipe`: pipes connect to it and carry water for turbines / pumps |
| `hardness`, `tool`, `needs` | how long it takes to break in survival (1: stone, 4 s by hand), the quick tool (`pickaxe`, `axe`, `shovel`), the least grade that breaks it (`stone`, `iron`, `steel`) |
| `station` | `workbench` / `anvil`, with behavior `station`: what can be made standing at it |
| `render.layer` | `opaque` (hides neighbour faces) / `cutout` / `translucent` / `liquid` |
| `render.connect_group` | faces between equal groups are hidden (`leaves`, `glass`, `ice`, any name) |
| `render.sway` | `none` / `leaves` / `plant` / `underwater` |
| `render.emissive` | > 0: self-lit and glowing |
| `render.casts_shadow` | `true` |
| `random_offset` | `true` (cross sprites jitter per block) |
| `waterlogged` | `false` (underwater plants) |
| `lod_color` | `[r, g, b]` colour on distant terrain |
| `sounds` | `{"material", "break", "place", "step", "hit", "use", "shut", "run"}` -> sound `id_name`s (SOUNDS.md) |
| `hardness`, `drops`, `default_state` | written by the editor; the game does not use them yet (creative rules) |

`properties.instance_state` - one entry per field:
`{"type": "boolean", "default": false}`, `{"type": "string", "values": [...], "default": "..."}`, `{"type": "integer", "min": 1, "max": 8,
"default": 8}` are **packed** into 16 bits per block; `{"type": "number", "default": 0}`, `{"type": "inventory", "slots": 27}` and any field
with `"storage": "entity"` live in the block's **entity** (saved with the chunk).

## Item keys
`type` "item", `namespace`, `id_name`, `id`, `name`, `group_tags`, `properties.definition`: `stack_size` (64), `places_block`
`{namespace, id_name}`, `fuel_time` (seconds in a furnace), `behavior` (`bucket`, `hoe`, `multimeter`, `drill`, `chainsaw` (instance state `charge`: integer E; `durability`: how many uses a tool has, its greatest value as the default), `wire_spool` with key `wire`: `{"capacity": E/s of current at LV, "loss", "max_voltage", "max_length": blocks, "texture": block texture of the drawn wire}`), `capacity`; `properties.instance_state`: packed fields only
(32 bits per stack, e.g. the bucket's `fill`).

Item icons (`properties.definition.icon`), like Minecraft: `"model"` = the game draws the placed block's 3D model live in the slot, like Minecraft (default for `cube` / `boxes` blocks; multiblocks such as beds show all parts), `"sprite"` = the block's texture drawn flat (default for `cross` / `attached` / `liquid` blocks: flowers, saplings, vines), `"texture"` = the item's own picture in the item atlas (default for items that place no block; the door uses it for its flat door picture). `icon_state` sets block state values for the icon, e.g. `{"east": true, "west": true}` shows a fence with bars; rotating blocks show their front unless `facing` is given.

## UI keys
`window {width, height}` in UI units, `widgets`: `label` (`text`; with `size {width}`: small, in as many lines as it takes), `slot` (`storage {scope: block | player, key}`, `mode: output_only`, `accepts: bucket`: only items of that behavior),
`slot_grid` (`rows`, `columns`, `slot_size`, `start_index`, `storage {scope, key_pattern}` with `{index}`), `progress_bar` (`size`,
`current_from: block.<number field>`, `max` or `max_from`, `orientation: vertical`, `color [r,g,b]`, `label`), `ui_panel` (`ui_id`, embeds another UI),
`number_input` (`key: block.<number field>`, `min`, `max`, `step`, `decimals`, `unit`, `name`, `size`: the player clicks it and types the exact value,
or uses its - / + ends or the mouse wheel), `button` (`text`, `size`, `action`: `toggle:key` (0 / 1), `set:key=value`, `cycle:key:n` (0 .. n-1)).
`recipe_grid` (`columns`, `rows`, `slot_size`, `key` default `block.recipe`): every recipe of a machine that makes the one chosen on its screen
(the assembler) as its product's icon; a click chooses it and loads one batch of parts from the player's inventory (shift: all there are),
dimmed = parts missing, hovering lists the parts; a search box above it (13 high, matches the product's name) and a scrollbar right of it
(7 wide: click / drag it, or the mouse wheel).
Texts of labels, buttons and number inputs may hold placeholders `{block.key}` or `{block.key:0.00}`: the block behaviour's text for that key, or else its
entity number, formatted. The UI tab draws a **preview** of the window as the game does (embedded panels too) and lists **problems** (unknown widget
types, missing keys, min not below max, bad button actions, unbalanced braces, repeated id_names, widgets outside the window, unknown UIs).
Player storage keys: `hotbar[i]` (0..8), `main[i]` (0..26). Block storage keys: an inventory field, `name` or `name[i]`.

## Recipes, sounds, entities
```json
{"recipes": [{"type": "smelting", "id_name": "iron_ingot_from_iron_ore", "input": {"namespace": "base", "id_name": "iron_ore"},
              "output": {"namespace": "base", "id_name": "iron_ingot", "count": 1}, "time": 8}]}
{"sounds": [{"id": 1, "id_name": "door_open", "about": "A door opening", "group": "blocks", "level": 64, "files": ["sounds/blocks/door_open_1.wav", "sounds/blocks/door_open_2.wav"]}]}
{"entities": [{"type": "entity", "namespace": "base", "id_name": "deer", "id": 4, "name": "Deer",
  "properties": {"definition": {"behavior": "animal", "hitbox": {"width": 0.7, "height": 1.4}, "mass": 70, "max_health": 10, "walk_speed": 1.6,
                                "floats": true, "drops": [], "model": {"texture": "deer", "boxes": [{"from": [-4, 11, -8], "to": [4, 19, 8], "uv": [0, 0]},
                                  {"from": [-4, 0, 5], "to": [-2, 11, 7], "uv": [48, 0], "pivot": [-3, 11, 6], "swing": 1}]}},
                 "instance_state": {"health": {"type": "number", "default": 10}}}}]}
```
**Entities tab**: one entity type per row. `behavior`: `player` (the player's body), `item` (a dropped stack; needs the 1-slot inventory
field `item`; `pickup_delay`, `pickup_radius`, `merge_radius`, `despawn_time`), `projectile` (`damage` at 20 blocks/s, `pickup_item` given
back when a stuck one is walked over), `animal` (`walk_speed`, `max_health`, `jump_height`, `hop`, `flee_radius`, `drops`
[{id_name, min, max}] or [{id_name, count}], `aquatic`, `dives`, `needs`, `spawn`) or none (a plain physics body).
`needs`: `food_kg_day`, `water_units_day` (1 unit = 125 L), `reserve_days` (food, default 3), `water_reserve_days` (default 1.5), `sense_radius`, `attack`, `foods` ([{block, kg, becomes}
| {item, kg}]), `drinks` ([{block: base:water} | {block, units, becomes}]), `hunts` (entities). `spawn`: `biomes` (the game's biome names),
`weight`, `group` [min, max], `max_near`, `on` (ground / water / underwater). The tab checks blocks, items, prey and biome names. `hitbox` in blocks (the box stands on the
entity's feet), `mass` kg, `gravity`, `floats` (rises in liquids), `drag` / `friction` (1/s), `saved` (false: never written to the world's
entity files). `model`: `texture` = the skin (an entity texture), `boxes` in pixels (16 = 1 block), x right, y up, z forward, origin at the feet; each box's
`uv` [u, v] = where its faces start in the skin (box layout: first row after a D gap top W x D, bottom W x D; second row -x side D x H,
front W x H, +x side D x H, back W x H; W x H x D = the box's size rounded up);
`swing` +1 / -1 with a `pivot` makes a leg swing while walking. `instance_state` takes the same fields as blocks; all are saved per entity.
The tab draws the model from the front and side with the faces from its skin and the hitbox (yellow), and lists what the game would refuse
(unknown behaviour or skin, a box without uv or reaching past its skin, a bad hitbox, ids used twice, unknown drop items, an item entity without its `item` slot). An item with `"behavior":
"spawn_entity"` and `"entity": "base:deer"` places that entity where it is right-clicked; a bow is an item with `"behavior": "bow"`,
`"projectile": "base:arrow"` (a projectile entity), `"ammo": "base:arrow"` (an item, used up per shot; leave out for free shots),
`"draw_time"` (s) and `"max_speed"` (blocks/s). The Item Definitions tab's Validate warns when a spawner or bow names an entity or item
that does not exist (the game refuses to start with one).

## Examples
Texture IDs below are those of the current `Assets/`; `properties.definition` keys the game does not need are left out.

**Dirt** (plain cube):
```json
{"type": "block", "namespace": "base", "id_name": "dirt", "id": 3, "name": "Dirt", "stateless": true, "group_tags": [],
 "textures": {"all": 3},
 "properties": {"definition": {"model": "cube", "render": {"layer": "opaque"}, "lod_color": [121, 85, 58]}, "instance_state": {}}}
```
**Grass block with top / side / bottom** (the current grass uses one texture; a grass top texture would go into `top`):
```json
{"type": "block", "id_name": "grass", "id": 1, "textures": {"top": 1, "side": 1, "bottom": 3},
 "properties": {"definition": {"model": "cube", "lod_color": [89, 161, 61]}, "instance_state": {}}}
```
**Flower**:
```json
{"type": "block", "id_name": "poppy", "id": 47, "textures": {"all": 47},
 "properties": {"definition": {"model": "cross", "render": {"layer": "cutout", "sway": "plant", "casts_shadow": false},
   "geometry": {"collision": [], "selection": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 1, "d": 1}]}}, "instance_state": {}}}
```
**Slab**:
```json
{"type": "block", "id_name": "oak_slab", "id": 118, "textures": {"all": 31},
 "properties": {"definition": {"model": "boxes", "render": {"layer": "cutout"},
   "boxes": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5, "d": 1}],
   "geometry": {"collision": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5, "d": 1}], "selection": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5, "d": 1}]}},
  "instance_state": {}}}
```
**Door** (2 tall, opens, upper half texture by state):
```json
{"type": "block", "id_name": "oak_door", "id": 124, "stateless": false, "textures": {"all": 125},
 "properties": {"definition": {"model": "boxes", "rotation": "horizontal", "placement_facing": "away", "behavior": "door",
   "boxes": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 1, "d": 0.1875}],
   "multiblock": {"parts": [{"offset": [0, 0, 0], "state": {"half": "lower"}}, {"offset": [0, 1, 0], "state": {"half": "upper"}}]},
   "sounds": {"use": "door_open", "break": "wood_break"},
   "geometry": {"collision": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 1, "d": 0.1875}], "selection": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 1, "d": 0.1875}],
     "state_overrides": [{"when": {"half": "upper"}, "textures": {"all": 126}},
                         {"when": {"open": true}, "boxes": [{"x": 0, "y": 0, "z": 0, "w": 0.1875, "h": 1, "d": 1}],
                          "collision": [{"x": 0, "y": 0, "z": 0, "w": 0.1875, "h": 1, "d": 1}], "selection": [{"x": 0, "y": 0, "z": 0, "w": 0.1875, "h": 1, "d": 1}]}]}},
  "instance_state": {"half": {"type": "string", "values": ["lower", "upper"], "default": "lower"}, "open": {"type": "boolean", "default": false}}}}
```
**Bed** (2 long, pillow on the head part):
```json
{"type": "block", "id_name": "red_bed", "id": 125, "stateless": false, "textures": {"top": 127, "side": 129, "bottom": 31},
 "properties": {"definition": {"model": "boxes", "rotation": "horizontal", "placement_facing": "away", "behavior": "bed",
   "boxes": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5625, "d": 1}],
   "multiblock": {"parts": [{"offset": [0, 0, 0], "state": {"part": "foot"}}, {"offset": [0, 0, -1], "state": {"part": "head"}}]},
   "geometry": {"collision": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5625, "d": 1}], "selection": [{"x": 0, "y": 0, "z": 0, "w": 1, "h": 0.5625, "d": 1}],
     "state_overrides": [{"when": {"part": "head"}, "textures": {"top": 128}}]}},
  "instance_state": {"part": {"type": "string", "values": ["foot", "head"], "default": "foot"}}}}
```
**Chest** (block entity with 27 slots, opens the `chest` UI):
```json
{"type": "block", "id_name": "chest", "id": 126, "stateless": false, "ui_id": {"namespace": "base", "id_name": "chest"},
 "textures": {"north": 130, "side": 131, "top": 132, "bottom": 132},
 "properties": {"definition": {"model": "boxes", "rotation": "horizontal", "behavior": "container",
   "boxes": [{"x": 0.0625, "y": 0, "z": 0.0625, "w": 0.875, "h": 0.875, "d": 0.875}]},
  "instance_state": {"slots": {"type": "inventory", "slots": 27}}}}
```
**Furnace** (lit front by state, smelting behaviour):
```json
{"type": "block", "id_name": "furnace", "id": 127, "stateless": false, "ui_id": {"namespace": "base", "id_name": "furnace"},
 "textures": {"north": 133, "side": 135, "top": 136, "bottom": 136},
 "properties": {"definition": {"model": "cube", "rotation": "horizontal", "behavior": "smelting",
   "geometry": {"state_overrides": [{"when": {"lit": true}, "textures": {"north": 134}}]}},
  "instance_state": {"lit": {"type": "boolean", "default": false}, "input": {"type": "inventory", "slots": 1}, "fuel": {"type": "inventory", "slots": 1},
   "output": {"type": "inventory", "slots": 1}, "progress": {"type": "number", "default": 0}, "cook_time": {"type": "number", "default": 10},
   "burn": {"type": "number", "default": 0}, "burn_max": {"type": "number", "default": 1}}}}
```
## Notes
* Texture and id_names are lowercased `a-z 0-9 _`. New blocks get the lowest free ID and an item that places them.
* The 2D game's projects (2D geometry `{"x","y","width","height"}`, 2D multiblock offsets `[x, y]`) load unchanged; the game reads 2D boxes as
  full-depth 3D boxes and 2D offsets with z = 0.
* `PythonAssetToolManager.txt` is the original design notes of the 2D editor.
