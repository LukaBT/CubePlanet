# Cube Planet (C# / .NET 8 / Vulkan + DirectX 11)

Desktop port of `CubePlanet.html`: a round, fully editable voxel planet built from a cube-sphere with
polar "bands", a Cartesian core, caves, biomes, trees, villages and other structures, distant LOD terrain,
sun shadows, day/night sky with stars, aurora, clouds, atmosphere limb glow, ocean waves, glass/ice shading
and radial-gravity player physics.

How the systems fit together, what every working block has to answer (no air, no weight, heat, dark, aboard a vessel), and which blocks there are for what: **MECHANICS.md**.

## Run
Started, a small window says what is being loaded (`UI/Splash.cs`: Windows' own drawing, there after 0.3 s); the game's window comes up with its start screen on it. That has one question a page (`UI/Menu.cs`), behind it the
planet it is about (its own ground as on the map, `GroundTiles`, turning): CONTINUE (the last world), SINGLEPLAYER, MULTIPLAYER (nothing yet), OPTIONS, QUIT. SINGLEPLAYER lists all worlds by when they were played, each with where one was last
(its planet, and the ship one was in or the place) and when it was last opened; the wheel, the arrows or typing a part of its name find one; another name; DELETE asks, moves it to `%APPDATA%/CubePlanet/deleted_worlds` and can be
undone; + NEW WORLD (its name; Earth, the Moon, Mars, a planet with life or any planet of another star, or one picked on the map, and what it is like there; electricity; the heat of coming down; the universe's number and the place
typed: under NUMBERS). Esc goes back a page and never closes the game; Enter does what the page is for; F11 full screen.

A new world is an EMPTY one or a copy of a READY-MADE one (`Worlds/Saving/DemoWorlds.cs`): twelve worlds of `demo_worlds/`, next to the exe, what they are in its `list.json`. The copy is made beside the worlds and moved in whole,
under the next free name; the one it came from is never played. `--makedemos demo_worlds [NAME ...]` (no window, some 5 minutes) makes them anew with their own demo commands. `DemoWorldsTest` opens every one.

OPTIONS (`UI/Options.cs`; in a world Esc, OPTIONS): video (quality, full screen, frames a second, how far one sees, shadows, clouds ...), mouse and camera, keys, the game (how often it saves, animals, falling, farms). Every
key can be changed (`Physics/Keybinds.cs`): on foot, in a ship, always; one that is taken is swapped, so none ever does two things at once. The code goes on by the usual keys: what is pressed is translated where the window hands it
on (`Keybinds.Map`, `Keybinds.Down`). Not changeable: the mouse, Esc, the numbers. All in `settings.json`.

Opening, making and leaving a world goes in steps on a thread of its own behind a loading screen (`UI/Loading.cs`), then the land round the player is built, the world standing still, till it is there (15 s at most). A world that
cannot be read is left as it is, and the start screen says so. Esc (`UI/PauseMenu.cs`: back to the game, options, save, leave; beside it game mode, hour, season and fire of this world) > LEAVE THIS WORLD saves it and goes back there (`--benchleave` with `--bench` tests leaving and loading worlds). `CP_MENU="SINGLEPLAYER;type=moon;wait=1;pic=FILE;quit"`
presses its buttons for a test; MenuTest.
A new world defaults to radius 300,000: Earth gravity, the air up to 66 km, 1.55 km/s orbits (benches and tools without `--radius` still use 1200). Worlds are saved every minute, from the menu (Esc, SAVE NOW) and when the
game closes.
```
dotnet run -c Release                       # the start screen
dotnet run -c Release -- --radius 1200 --seed 1337
```
Requires the .NET 8 SDK and a GPU with Vulkan 1.1 or DirectX 11. Packages (OpenTK windowing, Silk.NET Vulkan + shaderc, Direct3D 11 +
SPIRV-Cross) are restored from NuGet.

**Renderers**: Vulkan by default; on a PC without Vulkan (Intel HD 4000 / 4400 / 5500 graphics: 3rd-5th gen Core CPUs, older GPUs) the
game starts on **DirectX 11** by itself. Esc > OPTIONS > VIDEO > GRAPHICS switches it (applies on restart); `--dx11` / `--vulkan` force one.
Both draw the same picture: the shaders are written once in GLSL; for DirectX they are compiled to SPIR-V, turned into HLSL by
SPIRV-Cross and compiled by Windows' d3dcompiler_47 (cached in `%APPDATA%/CubePlanet/vkcache`, the first start takes a few seconds
longer). `--dxshaders` (no window) checks every shader through that path; the self-test does too. On integrated graphics the first start
picks the LOW preset at 75 % resolution. Measured on an RX 5700 XT: DirectX 11 ~205 FPS, Vulkan ~220 FPS (no vsync, same view).
The previous OpenGL version is kept in `../CubePlanet_OpenGL_backup`.
Settings are saved to `%APPDATA%/CubePlanet/settings.json` (or the platform equivalent).

## Build a single exe
```
dotnet publish -c Release            # Windows: win-x64 is the default
dotnet publish -c Release -p:OneFile=true   # Assets and demo worlds inside the exe too: one file, nothing beside it
dotnet publish -c Release -r linux-x64   # or osx-arm64, osx-x64, win-arm64 ...
```
Output: `bin/Release/net8.0/<rid>/publish/CubePlanet.exe` - one self-contained file (no .NET install needed, glfw3.dll is
embedded and unpacked to a temp folder on first launch, no .pdb) plus the `Assets` folder next to it (ship both). Delete the old `bin/` and `obj/` folders first if you built before.

## Controls
WASD walk, Space jump (double-tap = fly), Ctrl / double-tap W sprint, Shift sneak / fly down,
mouse wheel or 1-9 hotbar, LMB break (hold repeats), RMB place / use (doors, beds, chests, furnaces: one use per click;
Shift + RMB places against them), MMB pick block, V free camera (in creative), F fly (free cam: level; the wheel sets its
speed), M the map of the universe, E inventory + item palette, H the tech tree and the guide (in a window: the page of what the mouse is on), Esc or Tab the menu (Esc closes an open window first),
F11 fullscreen, arrow keys also look, Q drops one held item (Ctrl + Q the whole stack), in a window a stack dragged beside it and let go is dropped (or picked up and clicked there: left all of it, right one), LMB on an animal hits it, with a bow in hand hold RMB to draw and let go to shoot.
O watches the launch autopilot's rocket (the camera behind it, the mouse turns the view; O again back to where you were).
Flying freely in space (not aboard a vessel) the view turns freely, as in the planet's core: nothing levels it. Floating aboard a
vessel the view stays level to its floor, like walking; **B** makes the face you look at the floor (the vessel direction nearest the view,
where your body fits; the view rolls to match); nothing else changes it while you float. Out of a pod you float with the pod's floor. Seated, the view and W/S A/D Q/E and the RCS keys follow the
pod's own frame, also when the pod was docked sideways into another vessel's grid.
Time warp: . faster, , slower, / back to 1x (1, 2, 5, 10, 50, 100, 1000 ... 1,000,000x; Worlds/TimeWarp.cs): one world clock for the sun, clouds,
machines, animals, items and plant growth; you and the camera move at normal speed, water at its own rate. When the machines and animals
can't keep up, the warp actually run backs off (the readout under the compass says "RUNNING 240X").
In windows: LMB pick up / put down / swap a stack, RMB take half / put one, Shift + LMB move a stack between the block and
your inventory; in the palette LMB takes a full stack, RMB one item, clicking it with a stack on the mouse deletes that stack, the wheel
scrolls, and the search box (click it, type; Esc / Enter leaves it) filters blocks and items by name.
Creative rules for now: placing does not use up items. Breaking a block drops it (and a chest's / machine's contents) as items on the
ground; walk over them to pick them up (see Entities).

## Code layout
The old single `static partial class W` is split into static classes by area; `GlobalUsings.cs` imports them all (`global using static`), so code
keeps using short names (`R`, `chunks`, `Blk(...)`, `C`, `P`, `SET`, ...). A class's own members and locals still win over those imports.
```
Program.cs, Game.cs, Settings.cs, GlobalUsings.cs
Assets/                the 7 AssetEditor files (blocks, items, UIs, both atlases + their indexes), copied next to the exe
AssetLoading/          AssetPaths, DefinitionFile (tolerant JSON), TextureDefinitionFile, AtlasLoader, GameAssets (loads everything at startup)
Blocks/                BlockDefinition, BlockBox, BlockRegistry, BlockTables (per-block arrays built from the definitions), BlockIds (named IDs: Stone, Water, ...),
                       StateSchema (instance_state fields), BlockVariant (look / geometry per state word), BlockEntity, Behaviors/ (door, bed, container,
                       smelting, ...)
Items/                 ItemDefinition, ItemRegistry, ItemStack, PlayerInventory, RecipeRegistry
Sounds/                every sound of sound_definitions.txt and Assets/sounds (SoundRegistry.cs), heard by air, walls, hulls and distance (SOUNDS.md)
Entities/              EntityDefinition, EntityRegistry, Entity, Entities (spawn, tick, item merging, drops), EntityPhysics, EntityBehaviors
                       (player, item, projectile, animal), EntitySave (entity files)
Worlds/                World (radius, bands, chunks, edits, world creation), BlockAccess (position <-> block, Blk / SetCell), Cube (face axes, seams),
                       Band, Chunk, CoreGrid (Cartesian core), ChunkLoader, ChunkWorkers (worker threads), WaterSim (+ bucket), BlockEditing,
                       BlockPos (band or core cell), BlockStates (state words + block entities), BlockActions (place / break / use, multiblocks, ticking),
                       Saving/ (WorldSave: world.json, world list, load / save; RegionFile: 8x8x8-chunk region files)
Generation/            Noise, Terrain (TerrainGen: heights + biomes), Caves, Columns (caches), Strata, Ores, ChunkGenerator, Features, Structures, GroundCover
Physics/               Camera, Player (PlayerPhysics), Collision, camera / player state, RayHit
Rendering/             Renderer (pipelines + frame), FrameUniforms, Highlight, Glsl (loads the embedded shaders)
Rendering/Chunks/      Mesher, ChunkMeshes (upload + mesh jobs), LodTerrain, mesh types
Rendering/Effects/     Sky (sun, time, atmosphere), Shadows, CloudNoise, NoiseVolume
Rendering/Vulkan/      Gpu as partial files: Gpu (device), Swapchain, RenderPasses, Descriptors, Memory, Images, Frame, ShaderCompiler, Pipelines
Rendering/Shaders/     .glsl / .vert / .frag sources, embedded into the exe as "shaders/<file>"
UI/                    UI as partial files (Font, Draw2D, Hotbar, Screens (windows from ui_definitions), PauseMenu, Options, Compass, Gauges (dials, air panel), FlightHud (navball), FlightComputer*, UniverseMap, MapInfo, StartScreen) + Hud, UiRegistry
Util/                  V3, M (math)
Energy/                EnergyNet (cable networks, balancing), WaterMachines (turbine, pump, battery, spring, pipe water paths),
                       Kinetics (rotation networks: wind turbine, shaft, generator; coal generator)
Diagnostics/           Fingerprint (--fingerprint), SelfTest (--selftest, --showcase), EditBench (--benchedit), Png, item icon sheet (--iconsheet) (screenshots)
checks/                check.ps1 and the fingerprints it compares: do worlds still come out the same?
AssetEditor/           the Python / Tkinter asset editor (block3d.py = 3D rules + icon renderer, editor3d_tabs.py = Block 3D / Sounds / Recipes / Entities)
```

## Assets (blocks, items, textures)
Everything comes from `Assets/`, in exactly the format the Python AssetEditor writes. They are loaded before anything else; a broken file
stops the game with a message naming the file and the problem, and so does an unknown block name in code (`Blocks.Stone` ...).
* **Textures, like Minecraft's: one PNG per texture**, named after it, in three folders, each with its definitions file listing the
  textures in order (`{"textures": [{"name": "grass"}, ...]}`, room for per-texture settings later):
  `block_textures/` + `block_texture_definitions.txt` (16 x 16), `item_textures/` + `item_texture_definitions.txt` (32 x 32: only items with
  their own picture; block items draw their icon from the block's model) and `entity_textures/` + `entity_texture_definitions.txt` (entity
  skins, any size up to 256). Definitions refer to textures **by name** (`"textures": {"top": "oak_log_top"}`; an item's picture is the item
  texture named like the item; an entity model names its skin). A texture's GPU layer is its place in the list + 1, handed out at load (no
  numbers in any file); a name without a picture shows a magenta / black checkerboard. Pictures of another size are scaled to the layer size
  (blocks, items); skins keep theirs (AssetLoading/TextureFolders.cs). An old asset folder with atlases (`block_texture_atlas.png` + `id name
  x y` definitions) still loads.
* Block IDs are 2 bytes (1..65535, 0 = air); chunk data is `ushort[]`. Item IDs are a separate space. Rows are flipped on load (row 0 =
  the bottom of a face). The GPU holds each kind as a texture array (blocks with a mip chain; items and skins without); most desktop GPUs
  allow 2048+ layers, and the game says so clearly at start if a GPU allows fewer. The bucket keeps item id 200, so new items take the next
  id above the highest one.
* Today's 117 blocks were exported once from the old procedural textures (identical bytes); each block has an item that places it, plus `bucket`.
* Game keys in `properties.definition` (all optional): `model` (cube / cross / liquid / attached + `attach`: vine / pod / boxes), `random_offset`,
  `waterlogged` (underwater plants), `lod_color`, `render.layer` (opaque / cutout / translucent / liquid), `render.connect_group`
  (faces between equal groups are hidden: leaves, glass, ice), `render.sway` (none / leaves / plant / underwater), `render.emissive`,
  `render.casts_shadow`; required on every block: `mass` (kg), `airtight` (true / false, see Airtight), `drag_cd` and `crash_speed` (see Rocket parts). `group_tags` used: `log`, `leaves`. The full key list with defaults is the comment at the top of `Blocks/BlockDefinition.cs`.
* Textures: `all`, or `top` / `bottom` / `side`, or per face `north` (-z) / `south` (+z) / `east` (+x) / `west` (-x) / `top` / `bottom`
  (a face uses its own slot, then `side`, then `all`). Logs use this for their ring tops.
* 3D shapes: `"model": "boxes"` with `"boxes": [{"x","y","z","w","h","d", "textures": {...}}]` in block units (0..1, y = up). Boxes are drawn
  through the same curved-cube mapping as full blocks, textures are cut to the box (a slab shows the lower half of the texture).
* `geometry.collision` / `geometry.selection` are lists of 3D boxes (the editor's 2D `{"x","y","width","height"}` form also works and spans
  the full depth). Missing collision = full block for cubes, none for other models; missing selection = full block (none for liquids).
  Player collision, the targeted-block raycast, the highlight outline and block placement all use them.
* `rotation` (none / horizontal / all) is read and checked; turning boxes by the block's facing needs per-block state, which comes in phase 4.
* Example box blocks: oak / stone / cobblestone slab (`half` bottom / top, chosen like stairs from where you click), oak / stone /
  cobblestone vertical slab (half-thick, rotating, stands against the side you look at), oak / stone brick stairs, oak fence.
* Any block with a packed `half` field whose values are `bottom` and `top` is placed upside down by an upper-half click (BlockActions.Place).
* **Stairs** (`behavior: stairs`): `half` bottom / top (placed upside down when you click the upper half of a side or the underside of a block)
  and `shape` straight / inner_left / inner_right / outer_left / outer_right, joined like Minecraft's from the neighbouring stairs; the boxes
  of each shape are state_overrides. **Fences** (`behavior: connecting`, `connects_to: ["fence"]`): `north` / `east` / `south` / `west`
  arms towards fences and full solid blocks. The **bed** has a solid mattress and legs at the outer corners.

## Game modes: survival, creative and the free camera (2026-12-31, Worlds/GameMode.cs, Items/Digging.cs, Items/Crafting.cs, UI/CraftPanel.cs)
Every new world starts in survival, a copy of a ready-made one too; changed at any time (Esc, GAME MODE: the pockets stay as they are). **Survival**: one begins with bare hands. No hunger, no health. **Creative**: everything is free.
**Free camera**: one flies through everything and only looks (nothing broken, placed or carried; V turns it on in creative and leads back to the mode one came from).
* **Breaking takes time**: `hardness` (stone 1) x 4 s by hand, divided by the speed of the right tool (`tool`: pickaxe, axe, shovel). `needs` (stone, iron, steel): the least grade that breaks it at all; without it the screen says
  what it takes. What one breaks falls to the ground and is picked up by walking over it (also what the electric drill and the chainsaw take down), and placing uses it up. Batteries and tanks are put down empty; no flying by oneself, no free camera, no teleporting, no filling up for nothing.
* **Tools** are items with `"tool": {"kind", "grade", "speed"}`: stone x4, iron x6, steel x9; the electric drill and the chainsaw x14.
* **Tools wear out** (Items/ItemState.cs): `instance_state.durability` of an item counts down from its greatest value, which is its default, so a new tool is state 0. One less for each block broken (not for flowers), each shot of a bow, each
  tilling, each fire lit; at 0 it is gone. Not in creative. A bar along the foot of the slot shows what is left once it is not new (a blue one how full an electric tool is), and under the mouse an item says all it remembers: durability, charge, what
  is in a bucket.
* **Making things**: the blocks key opens the inventory with a list of all that can be made in place of the creative window: what one can make now first, each with what it takes (green: one has it). Click: one, shift and click: a
  stack. A **workbench** and an **anvil** within 4 blocks add theirs; a right click on them opens the same list. Recipes: `"type": "crafting"` in recipe_definitions.txt; `#planks` means any item with that group tag. None makes mass.
* The furnace melts copper, tin, lead and gold ore too, whole or (a little more metal) crushed, and gets less out than the smelter; lead melted twice gives silver. The small crusher and the sawmill can be turned by hand (a button in their window).
* **What one has had** in one's pockets is kept with the world (`had` in world.json): the tech tree shows it.
* Benches: `--survival`, CP_PLAY `dig=on/off`, `give=item,n`, `have=`, `wear=n` (the tool in the hand), `cave=depth` (the eyes into a long cave near by, with lamps). `--drill METRES [--places N] [--bit 3|5|9] [--on PLANET]` (no window): what a real drill rig brings up at a few places; 200 m with the 5 m wide bit: some 4,000 blocks, 88 of them ore, in 35 minutes. SurvivalTest plays the way from nothing to iron tools by clicks and checks that every item that is not a thing of nature can be made, beginning with bare hands (a new item without a recipe fails it).

## Trees, villages and ruins out of files (2027-01-02, Generation/WorldStructures.cs, Structures.cs, Features.cs)

Everything that grows or stands in the world is a file in `Assets/structures`, of the kind a Structure Scanner writes: `trees/oak`, `villages/house`, `ruins/pyramid`, `reefs/kelp` ... A folder is a kind, each file in it one way it can look. Which
file stands somewhere and which way round goes by the place alone. `Assets/structure_definitions.txt` says what stands where: biomes, how many, on which blocks, how level the ground must be, what fills the gap under it, what a village is made of,
and what people of a biome build with instead of oak. There is nothing of it in the code.

- **Another tree or house**: build it, save it with a scanner, copy the file from `worlds/NAME/structures` into a folder of `Assets/structures`. A new folder needs a line in the rules. The middle of the lowest layer is its foot; a plant stands on the
  ground, a building's lowest layer lies in it; a village's building has its front to the south. Mistakes in the rules are named when the game starts.
- More or other files change what land not yet touched looks like, also in worlds there are (chunks somebody changed are saved whole and stay).
- No tree grows where a building or a path is. Plants under water never come out of it. Blocks keep their state (doors, stairs); one's own changes on them stay. What is *set* on machines in such a file is not taken over.
- From far off woods are drawn by the same rules (`WorldStructures.Canopy`).
- `--places [--planet NAME] [--near LAT,LON]` lists what was built near a place, for looking at it (CP_PLAY `at=LAT,LON`). Tests: WorldStructuresTest, StructureFolderTest.

## Saved structures and the builder (2027-01-02, Structures/, UI/StructurePages.cs, Rendering/Hologram.cs)

A building or a vessel can be saved and built again: one file each in the folder `structures` of the world it was saved in (`worlds/NAME/structures`, `Blueprint.Root`; blocks are written by name). To have one in another world, copy its file there.

- **Structure Scanner** (block 545): put against a building it fits a box round everything built that hangs together (`ScannerBehavior.Fit`); the box can be set by hand, the side one is setting is lit in the world. Only what
  somebody built is taken (`Worlds/Built.cs`), or the ground in the box too. **Vessels** are saved from any seat: Tab, SAVE THIS VESSEL.
- **What is kept**: blocks, how they stand, wires, and what is *set* on machines: the numbers a block lists under `"keeps"` in block_definitions.txt (`"#filter"`: an item, `"lv*"`: all that begin so). Never what is in them: chests, tanks and
  batteries come empty. A new machine with settings needs `"keeps"`.
- **The page** lists all that are saved: picture, size, cubic metres, weight, blocks, and every thing it is made of with its amount (at a builder: how many of them are there).
- **Ready-made ones** come with the game (`Assets/structures/buildings` and `vessels`, seven and nine, in every world, made by `--makestructures Assets/structures`; the buildings are in Diagnostics/DemoBuilders.cs): run it again when a block in them changes. One's own
  of the same name stands before it. `--demobuilders NAME` makes the ready-made world **Builders** of them.
- **Builder** (block 546): takes the parts out of itself and the chests that touch it (and those that touch those), in creative free if one likes. 1 to 16 drones, 40 kW each, 0.6 s a block and a second more for every 3 t. Layer by
  layer from the ground. With less power it is slower, what lacks is left out until it is there, what stands is not built twice: it also mends a damaged building. Turned by quarters, farther, sideways, higher. A vessel is one from its
  first block on and is held still until it is whole (`Vessel.Build`).
- **What one sees**: the structure as blue light with a bright line going up through it (red: something is in the way), drones over the place they work, each with a beam to the block that grows under it. The outline is there all the time, or only with the page open (`show`); what one picks in a builder's list is shown at once.
- **Aboard a vessel** (landed, flying, in an orbit) both work too. The scanner saves the part of the ship in its box (`Blueprint.Part`), cells of the ship's straight grid, its round skin not. The builder builds onto its own ship: what it builds is part of
  that ship from the first block on. It takes its parts from every chest aboard and its power from the ship's network, starts where the structure touches the ship and grows outward (`BuilderBehavior.Reach`), so it holds together at every moment. Left out, and shown
  red: what has no room (the ground, a hull's skin: `VesselEditing.Room`), what can't be on a vessel, and what would touch nothing with a whole face (the edges of a house's roof). Scanner and
  builder always stand upright in the ship's grid. Outline and drones are kept in the ship's frame.
- **Shipyard**: a whole vessel (round hulls too) a builder aboard builds beside its ship as one of its own; one without a round hull can become part of the ship instead (`join`). Until it is done it goes where the ship goes, however that flies and turns
  (`Vessel.Carrier`, `BuilderBehavior.Carry` after each physics tick), is not stepped, touches nothing and docks with nothing; then it is let go as fast as the ship. Its builder broken off, what there is flies on by itself. It goes through saving.
- **The files** (`Blueprint.Write`): gzip; a head (name, kind, size, mass) the list reads alone, the blocks by name with place and state, what is set on machines, wires, and of a vessel its hull, engine groups and docked parts. Buildings and vessels have the same
  kind of file, no world holds any of it: it can be copied to another computer.
- Not in it: two vessels joined (a train, both halves of a ring station: each is saved by itself).
- `Built.Is` also mended an old fault: after a world was opened again nothing in it counted as built, so a rocket begun in an earlier session could not be assembled.

Tests: StructureTest, StructureVesselTest, ReadyStructuresTest, StructureAboardTest, ShipyardTest. Looking at it in a bench: CP_PLAY `structure=site`, `structure=build,Name,drones`, `structure=page,scanner` (Diagnostics/PlayStructures.cs).

**Mending tools** (Items/Repair.cs): where a tool is made (out of a machine: at the anvil), with the thing most of it is made of; each piece gives back its share of the uses. Worn tools stand first in the list of what can be made.

**Ladders anywhere** (Physics/Ladders.cs): walking against one or the jump key climbs, sneak goes down, with no key one hangs there, a step away lets go.

## The tech tree and the guide (2026-12-31, Items/TechTree.cs, UI/GuidePages.cs)
H, GUIDE in the inventory's window, or TECH TREE AND GUIDE in the menu; in both game modes. It tells when it is opened and never puts anything on the screen by itself.
* **TECH TREE**: every thing there is on one page, in ten steps from bare hands to other worlds. Under the mouse a thing lights up all it takes, down to the first tree (blue), and what it leads to (green); a click holds it, another opens
  its page. Gold: what opens a new step. In survival a green line under what one has had.
* **ALL THINGS**: a list that says under each name what makes it (the machines, by hand, or nature), and a page for each: what it is for, its weight and what breaks it, how to get it (where nature has it; every way to make it, with the station and what goes in), all it takes from the beginning, what is made of it or at it.
  Everything on a page is a link. Looked through by name, and by what things are for (`ItemGroups`).
* **Nothing of it is written twice**: ways and steps come from the recipes and machines themselves, so a new recipe finds its own step. A thing belongs to the first step that has all it takes; its station has to come from a step before.
  By hand are only, per item in item_definitions.txt: `about` (what it is for), `found` (where nature has it), `away` (only on other worlds), `with` (items needed to get it: a bucket); and in recipe_definitions.txt the `steps`:
  `{"name", "about", "opens": [stations, machines and pickaxes that count from that step on]}`. The asset editor's **Guide** tab edits all of it.
* **A new item needs an `about`**, in letters the screen has: `GuideTest` and `test_editor.py` fail without. CP_PLAY: `guide=ITEM` (its page; any other word: where it was last), `guide=off`.
* The two pods had no picture in any window (their shape is an outline, not boxes): `ItemIcons.CabinBoxes`.

## Block state, items, windows, behaviours
* **State** (`properties.instance_state`, see `Blocks/StateSchema.cs`): booleans, strings with `values` and integers with `min` / `max` are packed
  into one 16-bit word per block (checked at load; 0 = every field at its default, so chunks without state allocate nothing); inventories,
  numbers and fields with `"storage": "entity"` live in a block entity. Water's level (1..8) is its `level` state. State words and block
  entities survive chunks being dropped and regenerated (like player edits; phase 5 saves them in chunk files).
* **Rotation**: `"rotation": "horizontal"` / `"all"` adds a `facing` field; boxes, geometry and face textures turn with it. `placement_facing`:
  `toward_player` (a furnace's north texture faces you) or `away` (stairs, doors, beds).
* **state_overrides** (`geometry.state_overrides`): `{"when": {...}, "boxes", "collision", "selection", "textures"}` - e.g. an open door's box,
  the upper door half's texture, a lit furnace front.
* **Multiblocks**: `multiblock.parts` `[{"offset": [x, y, z], "state": {...}}]` relative to the facing; placing checks every part fits, breaking
  any part removes all; each part is told apart by its state (`half`, `part`).
* **Behaviours** (`"behavior": "name"`, `Blocks/Behaviors/`): hooks OnPlace, OnBreak, OnUse, OnTick (10 per second for block entities),
  OnNeighborChanged. `door` (both halves open / close), `bed` (sleep through the night), `container`, `smelting` (furnace: input / fuel / output,
  progress, lit front). (The old example machine `oxygen_generator` is gone: oxygen comes from air separation units and electrolyzers.)
  A block with `ui_id` opens that window on right click.
* **Items**: `ItemStack {item, count, state}`; item state is packed into 32 bits (the bucket's `fill`). Item `fuel_time` (seconds in a furnace),
  `behavior: bucket` + `capacity`. The hotbar and 27 slots are the player inventory; icons come from the item atlas (second texture array).
* **Windows** (`ui_definitions.txt`): `window {width, height}` + widgets `label`, `slot` (`storage {scope: block|player, key}`, `mode: output_only`),
  `slot_grid` (`rows`, `columns`, `slot_size`, `storage.key_pattern` with `{index}`), `progress_bar` (`current_from: block.<number>`, `max` or
  `max_from`, `orientation`, `color`, `label`), `ui_panel` (embeds another UI, e.g. `player_inventory`). Built in: player_inventory, chest,
  furnace, compressor and the machines'.
* **More files** (next to the editor's 7, edited by hand for now): `recipe_definitions.txt` (smelting recipes), `particle_definitions.txt` (fire, smoke, blasts and every other effect; read again when it is saved while the game runs, VESSELS.md section 98), `sound_definitions.txt` (every sound and its files in `Assets/sounds/`; blocks
  say in `properties.definition.sounds` what they are made of and sound like; read again when it is saved, SOUNDS.md), `entity_definitions.txt` (entity types, see Entities).
* New content: oak door, red bed, chest, furnace, oxygen generator; items coal, iron / gold / copper ingot, oxygen canister.
* Shaders no longer know block IDs: the mesher writes material flags (sway, emissive, no shadow, ice) into each vertex.
* Editing: `AssetEditor/` in this repo is the Python editor extended for 3D blocks (Block 3D tab with face-texture thumbnails, a 3D preview
  per state, state / multiblock / geometry editors, item icons from blocks; Sounds, Recipes tabs; an Entities tab with a form, model preview and the game's rules). File > Open Cube Planet Assets
  folder, edit, File > Export into `Assets/`. See `AssetEditor/README.md` (every key, complete examples). `python AssetEditor/test_editor.py`
  exports to a temp folder; `CubePlanet --assets <folder> --selftest` runs the game on such an export.

## Saving
`%APPDATA%/CubePlanet/worlds/<name>/`: `world.json` (name, version, seed, radius, camera, player, sun angle, inventory, and the block / item ID
tables of the save), `regions/r.<band*6+face>.<cx/8>.<cy/8>.<cz/8>.bin` (up to 8x8x8 chunks each, every chunk deflate-compressed) and `core.bin`
(edits inside the Cartesian core). Every touched chunk (player edits, water flow, state changes, block entities) is stored whole: 2-byte block
IDs, state words and its block entities. Untouched chunks are not stored; they are regenerated from the seed. Saved chunks are used exactly as
saved (a later change to world generation does not change what was built), and IDs are remapped by name when the asset files changed.
Entities are saved apart from the blocks: `entities/e.<band*6+face>.<cx/8>.<cy/8>.<cz/8>.bin` (the same regions; `e.core.bin` for the core),
each entity with its type ID, unique id, position, velocity, facing, age, state word, numbers and inventories; `world.json` holds the
`entity_ids` table (remapped by name like blocks / items; a type removed from the game is skipped) and `entity_next_uid`.

## Plant growth (Blocks/BlockGrowth.cs)
Random block ticks like Minecraft's: every loaded chunk within 64 blocks of you gets 256 random cells a second (each cell about every
2 minutes, faster with the tick speed setting), and blocks with a `growth` rule in their definition act on them. Only chunks something changed (your edits, grazing, chunks
from the save) are ticked: generated land is already in balance, so it never churns (no constant re-meshing or water waking up). The rules work the same for generated and placed blocks:
* **Grass spreads**: a grass block turns a random one of the 26 cells around it into itself if that is bare dirt with open space above
  (air, a plant, glass ...). Grazed patches and dirt you place grow over from the edges: dirt touched by 3 grass blocks in ~20 minutes;
  each grass type spreads as itself. Grass under an opaque block (not a log) dies back to dirt.
* **Plants sprout** on grass with air above (10 % of its ticks, ~20 minutes per grass block): tall grass and a few flowers on grass, ferns and berry bushes on taiga
  grass, ferns on jungle grass, dry grass on savanna grass ...; only while fewer than `sprout_max` of every 25 places around (5 x 5) hold a
  plant (grass: 7, about 28 %). Natural meadows are denser, so they stay as generated; grazed land comes back to that.
* **Seagrass sprouts** on sand, gravel, dirt and clay under full water (20 %); its cell's water goes into the water cycle (reservoir),
  and an animal eating it puts the water back, so water is conserved.
* **Leaves grow back** on trees: a log fills air within 2 blocks that touches at least 3 leaf / log faces (one a leaf): holes browsed
  into a crown fill again, the crown does not grow outward or down the bare trunk, and not past `leaf_max` leaves around the log.
* Definition (`properties.definition.growth`): `spreads_into` [blocks], `dies_into`, `sprouts` [{block, weight}], `sprout_chance`,
  `sprout_max`, `sprout_in` (air / water), `leaves`, `leaf_max`. Unknown block names stop the game at load; the editor's Validate lists them.

## Entities (Entities/)
Everything that moves freely instead of sitting in a block cell is an entity: the player, dropped items, projectiles, animals. A type is
defined in `Assets/entity_definitions.txt` (edited in the asset editor's Entities tab): `id`, `id_name`, `properties.definition`
(`behavior` player / item / projectile / animal, `hitbox {width, height}`, `mass`, `gravity`, `floats`, `drag`, `friction`, `saved`,
`despawn_time`, `max_health`, item: `pickup_delay`, `pickup_radius`, `merge_radius`, projectile: `damage`, `pickup_item`, animal: `walk_speed`,
`jump_height`, `hop`, `flee_radius`, `aquatic`, `dives`, `drops` [{id_name, min, max}], `needs`, `spawn`,
`model {texture, boxes: [{from, to, uv, pivot, swing}]}` in pixels: the skin in `entity_textures/` and where each box's faces are in it) and `properties.instance_state` (the same field
types as blocks; numbers and inventories are saved with each entity).
* **Skins** (like Minecraft's entity textures): every entity model names one picture in `entity_textures/` and each of its boxes takes
  its six faces from it at `uv`, in the usual box layout (a box of W x H x D pixels: top W x D and bottom W x D in the first row after a
  D-wide gap, then the -x side D x H, front W x H, +x side D x H and back W x H). One skin pixel is one model pixel. The skins of today's 32
  entities were made from the textures their boxes used before (and eyes drawn on the heads); paint them in the editor's Entity Textures
  tab. The skins are a separate texture array in both renderers (binding 9; skin faces carry material flag 64 and 8-bit uvs).
* **Player**: an entity whose body is the player physics (saved in world.json as before, not in the entity files).
* **Dropped items** (`item`): breaking a block pops its drops (and everything its block entities held) out as item entities. They fall
  with the planet's gravity, slide, float up in water, are picked up when you come within 1.5 blocks (after 0.5 s; 2 s for items thrown
  with Q), and disappear after 5 minutes in loaded land. Items of the same kind closer than 1 block join into one stack up to the stack
  size (40 + 40 -> 64 + 16), so a lot of broken blocks end up as a few stacks. Drawn spinning and bobbing: block items as small cubes,
  others as their picture; bigger stacks show 2-5 copies.
* **Bow and arrows**: an item with `"behavior": "bow"` (`projectile` entity, `ammo` item, `draw_time` s, `max_speed` blocks/s). Hold RMB
  to draw (the bar shows how far), let go to shoot; the speed grows with the draw like Minecraft's ((p^2 + 2p) / 3 of 50 blocks/s, a tap
  under 10 % shoots nothing), each shot uses one arrow from the inventory and the arrow gets the player's own speed added.
* **Arrow** (`projectile`): flies with gravity and drag, damages the first living entity it passes through (4 x speed / 20 blocks/s: a full
  draw does 10), never its shooter, sticks in the block it hits, falls when that block is broken, and is picked up again (`pickup_item`).
* **Animals** (`animal`): stand around or wander, jump up steps (`jump_height`), swim, run away for a while when hit; shy ones also run
  from a player or one of their hunters closer than `flee_radius`; `hop` animals move in little jumps, `aquatic` ones (fish) swim in 3D
  and suffocate on land, `dives` ones swim down to food and prey. Killed, they drop `min`..`max` of each drop. Spawner items (palette)
  place one with a right click; LMB hits (2 damage). Looking at an animal shows its health, food, water and what it is doing.
* **Hunger and thirst** (`needs`, Entities/AnimalBehavior.cs). Amounts are per game day (the day length setting; the tick speed slider
  does not speed animals up, it is for crops), from real animals: food ~ 0.09 x mass^0.75 kg (deer 70 kg: 2.2 kg, rabbit 0.15 kg, elephant 45 kg), water ~ 0.1 x mass^0.8
  litres in water units (1 unit = 125 L: a deer drinks 0.024 units, one unit every ~40 game days; desert animals 0.1-0.5 of that). The
  belly holds 3 days of food (`reserve_days`) and 1.5 of water (`water_reserve_days`). Below half, about once a second the animal looks
  around: it sees the top of the ground in each column (the 5 x 5 around it and 64 columns spread over its `sense_radius`; water from
  twice as far), and remembers where it last drank and grazed: water for thirst; for hunger food items lying on the ground (meat from a
  kill, crops, seeds), then prey it `hunts`, then food blocks. Nothing in sight: it sets off one way for 15 s (towards what it remembers,
  else downhill for water), looking as it goes. It walks (divers swim) there, walking up 1-block steps (like the player's step-up, up to
  its `jump_height`), not into deep water (it drinks at the edge; one that fell in climbs out onto the bank), and avoids for a minute a
  spot it could not get to. There it:
  * **grazes / browses** a block: grass becomes dirt (0.3 kg), tall grass, flowers, leaves become air (0.15 / 0.05 / 0.2 kg), crops are
    eaten for good; water plants become water. Nothing is remembered: the world grows it back by its own rules (see Plant growth).
    Fence your farms.
  * **drinks** to full; what it drank is owed and taken from the water cell a whole unit at a time, the unit going on into the water
    cycle (reservoir), so no water is made or lost. Polar animals also eat snow (a snow block = 1.6 units, then it is gone).
  * **hunts**: a predator chases its prey (2.4 x walking speed), bites once a second (`attack`), and eats the meat its kill drops.
  * With no water left it dies in 2 game days, with no food in 5. Unloaded animals wait (they neither eat nor starve).
  * `--watchanimals NAME [--days N]` (no window) lets a saved world's animals live N game days and reports how often they found water
    and food, drank, ate, and died of thirst or hunger, and what food and water is really around them. In Steel Demo 2 (70 animals) the
    first version lost 63 in 3 days (weak senses, no exploring, a zebra stuck at a 1-block slope); now all 70 live.
* **Natural spawning** (Entities/NaturalSpawn.cs, options, GAME: ANIMALS): every 1.5 s one spot 24-72 blocks from you
  (loaded land) is tried: its biome from the terrain generator and its surface (ground, water surface, under water) pick an animal by
  `spawn.weight` among those listing that biome, in a group of `spawn.group`. Nothing spawns with 24 animals within 96 blocks or when that
  kind already has `max_near` within 64. Animals are saved, so a place keeps its animals; the caps keep it from filling up.
* **Only where they can breathe**: with under 0.10 bar of oxygen outside no animals appear, whatever the biome, and wild ones that are there go. Those put down by hand stay.

  | animal | kg | food kg/day | water/day | eats | drinks | spawns in | traits |
  |---|---|---|---|---|---|---|---|
  | Deer | 70 | 2.178 | 3 L | grass, leaves, crops | water | Forest, Birch Forest, Taiga, Cherry Grove, Lush Forest, Old Growth Taiga, Flower Meadow | shy (8) |
  | Rabbit | 2 | 0.151 | 0.17 L | grass, crops | water | Plains, Forest, Flower Meadow, Birch Forest, Savanna, Desert, Cherry Grove | hops, shy (6) |
  | Boar | 90 | 2.63 | 3.7 L | grass, crops, berries | water | Forest, Jungle, Lush Forest, Swamp, Old Growth Taiga |  |
  | Goat | 50 | 1.692 | 2.3 L | grass, leaves, desert plants | water | Mountains, Snowy Peaks, Stony Shore, Badlands, Red Canyon | shy (5) |
  | Duck | 1.2 | 0.103 | 0.12 L | grass, crops, water plants, seeds | water | Swamp, Plains, Oasis, Forest, Lush Forest (water) | dives, shy (4) |
  | Bison | 700 | 12.248 | 19 L | grass | water | Plains, Savanna, Flower Meadow |  |
  | Horse | 500 | 9.516 | 14 L | grass, crops | water | Plains, Flower Meadow, Savanna | shy (6) |
  | Sheep | 70 | 2.178 | 3 L | grass | water | Mountains, Plains, Flower Meadow, Stony Shore | shy (4) |
  | Pheasant | 1.2 | 0.103 | 0.12 L | grass, crops, seeds | water | Plains, Forest, Birch Forest, Flower Meadow | shy (6) |
  | Fox | 6 | 0.345 | 0.42 L | berries, hunts rabbit, pheasant, duck | water | Forest, Birch Forest, Taiga, Cherry Grove | shy (5) |
  | Squirrel | 0.5 | 0.054 | 0.058 L | leaves, seeds, berries | water | Forest, Birch Forest, Old Growth Taiga, Cherry Grove | hops, shy (7) |
  | Wolf | 40 | 1.431 | 1.9 L | hunts deer, rabbit, sheep, goat, arctic hare | water | Taiga, Snowy Taiga, Old Growth Taiga, Snowy Plains |  |
  | Moose | 450 | 8.793 | 13 L | grass, leaves, water plants | water | Taiga, Snowy Taiga, Old Growth Taiga, Swamp | dives |
  | Arctic Hare | 4 | 0.255 | 0.3 L | grass, leaves, desert plants | water + snow | Snowy Plains, Snowy Taiga, Glacier Peaks, Snowy Peaks | hops, shy (7) |
  | Arctic Fox | 4 | 0.255 | 0.3 L | hunts arctic hare, penguin | water + snow | Snowy Plains, Snowy Taiga, Glacier Peaks, Frozen Ocean | shy (5) |
  | Polar Bear | 450 | 8.793 | 13 L | hunts seal, arctic hare, fish | water + snow | Frozen Ocean, Glacier Peaks, Snowy Plains | dives |
  | Seal | 100 | 2.846 | 4 L | hunts fish | water + snow | Frozen Ocean, Stony Shore, Glacier Peaks | dives, shy (5) |
  | Penguin | 20 | 0.851 | 1.1 L | hunts fish | water + snow | Frozen Ocean, Glacier Peaks | dives, shy (4) |
  | Camel | 500 | 9.516 | 4.3 L | grass, leaves, desert plants | water | Desert, Badlands, Oasis |  |
  | Fennec Fox | 1.2 | 0.103 | 0.024 L | desert plants, hunts lizard | water | Desert, Badlands | shy (7) |
  | Lizard | 0.5 | 0.054 | 0.0063 L | desert plants | water | Desert, Badlands, Red Canyon, Savanna, Volcano | shy (5) |
  | Zebra | 350 | 7.283 | 11 L | grass | water | Savanna | shy (7) |
  | Elephant | 4000 | 45.268 | 76 L | grass, leaves, desert plants | water | Savanna, Jungle |  |
  | Giraffe | 1000 | 16.005 | 25 L | grass, leaves | water | Savanna | shy (6) |
  | Ostrich | 100 | 2.846 | 2 L | grass, desert plants, seeds | water | Savanna, Desert | shy (8) |
  | Parrot | 0.4 | 0.045 | 0.048 L | leaves, seeds, berries | water | Jungle, Bamboo Jungle, Tropical Island | shy (4) |
  | Tapir | 250 | 5.658 | 8.3 L | grass, leaves, water plants | water | Jungle, Bamboo Jungle | dives, shy (5) |
  | Frog | 0.1 | 0.016 | 0.016 L | grass, water plants | water | Swamp, Lush Forest | hops, shy (3) |
  | Turtle | 150 | 3.858 | 5.5 L | water plants | water | Tropical Beach, Beach, Tropical Island | dives |
  | Fish | 0.5 | 0.054 | 0.058 L | water plants | water | Ocean, Kelp Forest, Deep Ocean, Swamp, Frozen Ocean, Stony Shore (underwater) | aquatic, shy (4) |
  | Tropical Fish | 0.2 | 0.027 | 0.028 L | water plants | water | Coral Reef, Warm Ocean, Tropical Island, Tropical Beach (underwater) | aquatic, shy (4) |

* Entities (all but the player) tick 20 times a second like Minecraft, their ticks spread over the frames, and are drawn blended between
  their last two ticks, so their cost does not grow with the frame rate. Their boxes are drawn one-sided (like the terrain), up to 80
  blocks away and not behind the camera; small parts are left out beyond 32 blocks. Wild animals farther than 128 blocks go away, and
  over 24 within 128 blocks are thinned out of sight (on loading a world at once); animals from spawners always stay.
  `--benchlife` (no window) measures animals, spawning and plant growth; `--bench N --world NAME --benchanimals` runs them in a bench
  and prints the entity cost per frame (`--set rd=12` for your render distance, `--benchplayer` to keep the saved player mode).
* Every build is optimised, Debug too (CubePlanet.csproj `Optimize`): an unoptimised Debug build (`dotnet run`, an IDE's Debug button)
  ran Steel Demo 2 at 24 FPS instead of 207.
* Entities only move in loaded land (they wait in unloaded chunks, like Minecraft's).

## What was ported 1:1
Terrain/biome/cave noise (same seed gives the same planet), column & cave caches, cube-face seam wrapping,
band system, Cartesian core, features (trees, plants, 7 structure types), ground cover, mesher with skylight
propagation and band-seam handling, procedural 16x16 texture atlas (now exported to Assets/), all original GLSL (sky, clouds, aurora,
water waves/foam, glass & ice, LOD terrain + sea, shadow map, atmosphere), LOD quadtree, camera, orbit mode,
player & free-cam physics, editing, HUD, compass / UP-DOWN markers, hotbar, palette, menu
(Esc: the options, the hour, the season).

## Player collision
The player walks up ledges up to 0.6 blocks high without jumping (stairs, slabs), like Minecraft's step height: when walking is blocked on
the ground, the move is tried 0.6 higher and the player settles onto the step if that gets further. Full blocks still need a jump. The camera glides up after
the step (the body moves at once), so stairs feel smooth. Collision boxes may reach y = 1.5: fences use that, so they cannot be jumped over.
Falling uses the same hitbox width as walking (it used to be 0.03 narrower per side, which let you drop into gaps the walking box does not
fit through, e.g. digging down while standing near a block's edge, and then you were stuck inside the walls). As a safety net, a player found
overlapping blocks (a chunk finished loading around them, an edit) is pushed out by the smallest free move: sideways first, then upwards.
Tested by dropping the player into dug shafts at 780 positions on radius 800 / 1200 / 20,000 / 70,000 planets: 0 stuck (was ~22%).

## Water
Finite water flow is back, ported from the original: every water block is 8 units, water falls, spreads and equalises, smooths slopes, and
equalises through pressure (U-tubes, tunnels). Oceans and lakes cost nothing until disturbed. Hotbar slot 9 is the bucket again
(break = scoop up to 8 units, place = pour). The water block (in the creative window) places 8 units that flow.
Water surfaces are closed everywhere: where a full-height water cell (under water, ice or a block) meets open water whose surface sits
lower (~0.8), the step between them gets a face, and underwater plants (seagrass, kelp, ...) count as water for all surface checks and
get water faces themselves, so they no longer leave holes or gaps in the surface. Waves only move surface vertices, so every surface corner that touches
something other than open water (a block, ice, a capped or higher water column) is pinned: waves fade out within one block of edges
instead of pulling the surface away from the faces next to it.

Performance: the simulation runs on the main thread (it changes the same block data the player, physics and renderer use) but costs at most 1.5 ms per frame: each tick's work (the cells active when the tick starts, at most 400, and 6 pressure searches; 5 ticks/s) is spread over frames. A cell that moved waits for the next tick, so water falls 5 blocks/s and spreads about 3 blocks/s (Minecraft: about 4). Its changes are meshed by the worker threads (a chunk version redoes a mesh that went stale meanwhile), and water only moves in loaded chunks. `--benchwater` (no window) checks generated water is at rest and times a spreading pool.

## Hydro power and energy
**Blocks** (all in the creative palette, search "water" / "cable"):
* **Cables** join machines into an energy network (they connect to blocks with the group tag `energy`, in all 6 directions, and to
  each other); machines touching each other are connected too. Each cable block carries a limited amount: **Copper** 785 kW, **Gold**
  256, **Diamond** 1024, **Superconductor** 8192. Energy is routed through the network as a maximum flow, so a thin cable limits only
  its own branch and parallel lines add up; a machine makes / takes only what gets through. Looking at a cable shows its flow, e.g.
  "64.0 / 785 kW AT ITS LIMIT". (Energy/CableFlow.cs)
* **Liquids**: water, **lava**, **oil** and **liquid oxygen** all flow with the same finite-liquid rules (8 units a block, never created
  or lost). They do not mix: a heavier liquid sinks under a lighter one (water under oil). Lava is thick (moves every 6th tick) and glows;
  lava touching water freezes (a full cell to obsidian, else cobblestone) and boils a unit of the water off into the water cycle. Liquid
  oxygen open to the air boils away (about 0.2 units a second per open cell); keep it in a tank. The bucket holds one liquid at a time.
  Pipes, pumps, turbines, valves and tanks work with any liquid (one liquid per tank); energy uses the liquid's density (oil 850 kg/m^3,
  lava 3100, liquid oxygen 1141), so the same drop of oil gives 85 % of water's energy.
* **Oil reservoirs**: lenses of oil 35..90 blocks below the surface under a cap of **Oil Shale** (about one per 300 x 300 blocks). Dig
  or drill down to the shale, run a liquid pipe into the oil and pump it up into a tank. The oil only moves once something reaches it.
* **Pipe** (`Blocks/BlockKinds.cs`): one block in the hand for liquids, gases and steam. Put against a pipe, a tank or a machine that takes only one of them it is that kind; put beside nothing, it is whatever
  flows through it first. A right click with an empty hand turns the whole line, sneaking one block of it. Lines of different kinds side by side stay apart. A liquid pipe opens at its ends only (the side opposite its single connection).
* **Liquid Turbine**: water flows from its back (intake) to its front (outlet; it faces you when placed, up or down when you look up or
  down). Energy = units x head x 0.1 x 0.8 E, head = the intake's water surface over the outlet's (a pipe from a lake's bottom down to the
  turbine is a penstock). At most 16 units (2 blocks) of water a second.
* **Liquid Pump**: lifts water from its back to its front (or to the top end of a pipe column) for units x lift x 0.1 / 0.75 E.
* **Battery**: 2000 E, 613 kW in or out, 95 % each way.
* **Spring**: water comes out of its front (right click: 1, 2, 4, 8, 16 units/s) for streams, waterfalls and fountains you build.
* **Drain**: takes up to 32 units/s from the cell in front of it back into the water cycle (where a turbine's water goes without a river
  or sea nearby).
* Pipe and machine outlets push water into the body they open into (filling its column, then its lowest surface cells nearby) but never
  over a basin's walls: a pump stops when its tank is full.

`--demoworld NAME [--demosecs S]` (no window) builds a saved world with two plants next to spawn and runs them for S seconds (default 200):
plant A (a reservoir on pillars fed by 3 springs, 3 penstocks to 3 turbines on "on", a tailwater basin with drains, 4 batteries and an
oxygen generator) and plant B, joined by a cable (a pool, a pump on auto lifting water 19 blocks into a tank, a turbine on auto letting it
back down). It refuses to touch an existing world folder.
* The **oxygen generator** also takes energy from a network now (besides burning fuel).

Right click a turbine or pump to switch **auto / on / off**. Auto is the useful one:
* the network is balanced every 0.1 s: production of turbines set to "on" against demand (machines, pumps set to "on");
* surplus charges batteries, then runs pumps on auto (pumped storage: water goes up while energy is spare), the rest is wasted;
* a deficit opens turbines on auto (a dam keeps its water until energy is needed: the lake is the storage), then batteries; if still short,
  every consumer gets the same share.

Pump up + turbine down gives back about 50 % (0.75 x 0.8 and the batteries): storage, never free energy. Looking at a machine shows its
mode, head / lift, flow and power in the HUD.

**Water cycle** (no water is ever created): the world's water + `WaterSim.Reservoir` (saved in world.json) stays constant. Springs draw
from the reservoir; water arriving on top of the sea goes back into it. The reservoir starts at about an ocean's volume, so the sea never
visibly changes.

**Flow**: every move of the water simulation (and of machines) is measured per cell (Worlds/WaterFlow.cs, units/s smoothed over 1.5 s).
The mesher puts each moving cell's flow into the free vertex bits of its water faces (direction in 8 steps + strength 0..7 on top faces,
falling strength on side faces) and the water shader draws it: ripples and foam streaks drifting with the flow, faster and whiter the
stronger it is, and white streaks running down waterfalls. A steady stream does not re-mesh: chunks are re-meshed (in the background) only
when the drawn flow of a cell changes. Liquid turbines and pumps idle while their chunk is unloaded (water only moves in loaded land).

## Energy in real units, and a world's multiplier (2026-12-20, Energy/EnergyRules.cs)

Everything shows watts and watt-hours. (Inside, energy is still counted in E, 12,262 J: a unit of water falling 10 blocks.) Everything uses as much as in reality, whatever the
older sections below say.

* **The multiplier** is chosen with a new world (REAL x1, NORMAL x25, EASY x100; `"energy"` in world.json, `--energy N` for benches). It only touches what goes one way: sun and wind give that many times more; crushing,
  melting, smelting, pulling metals and oxygen out of rock, and digging take that many times less. What can go both ways stays real (pumps and turbines, electrolyzer and fuel cell, liquefier and Sabatier reactor, batteries,
  motors, vehicles, engines): multiplied, an electrolyzer and a fuel cell would run each other for ever.
* **Recipes** (block definitions, "industry"): `"kwh"` is what a batch really takes, `"kw"` what the machine can draw. A batch takes its energy / the multiplier / the power, but never less than `"time"`, the quickest the
  machine can handle it. Slow ones at x25 are aluminium (2.3 minutes for 6 ingots), titanium (5.6 for 4), 4 regolith bricks (2 minutes) and glass from anorthosite (1.8).
* **Power setting**: the button on a machine's screen gives it x1, x2 or x4 its power, and it is done in as much less time; the energy of a batch is the same.
* At x25: solar panels 5.5, 22 and 50 kW (220 W a square metre in reality), wind turbines 126, 248 and 611 kW at 10 m/s (42 % of the wind's power), a drill rig 4.4 s for a block of rock (7.5 kWh in reality). Always: a battery
  400 kWh and 1 MW, a lamp 100 W, a grow light 800 W, copper cable 1.9 MW at LV with 0.017 % lost a block, the smelter and the refiner 4 MW. Hand tools keep their light cost.
* `EnergyTest`.

## The grid: voltage, transformers, power lines
The grid is AC with three voltage levels (Energy/Grid.cs): **LV** (x1, all machines), **MV** (x8), **HV** (x64).
* Every part of a network between transformers has one level, set by the transformer sides touching it (LV if none).
* A cable carries a *current*: its capacity times the level, so copper carries 785 kW at LV, diamond 1024 at LV / 8192 at MV.
* **Voltage ratings** (insulation): copper and gold cable take LV only, diamond and superconductor up to MV, wires and wire connectors
  up to HV (in real grids high voltage goes overhead, where air is the insulation). A cable on a higher level than its rating carries
  nothing (HUD: ITS INSULATION FAILS). So HV is only possible on power lines.
* Losses are I^2 R: a block at its full current loses a share of what it carries (copper 0.3 %, gold 0.2 %, diamond 0.1 %, wire 0.01 %
  per block of span; wire current 512). The same energy at a higher level is a smaller current, so it loses (level)^2 less: 981 kW over
  60 blocks arrives as 644 kW on copper at LV (capped at 64, then losses), 942 kW on diamond at MV (after two transformers).
* **Superconductor** has no loss but needs cooling: 613 W per block while its network has a source (100 blocks: 61.3 kW), so it pays
  off for big power over short distances; over 2000 blocks the cooling alone is 1.23 MW.
* **Transformer LV-MV** (up to 12.6 MW) and **Transformer MV-HV** (100 MW): the back is the low side (green / yellow face), the front
  the high side (yellow / red). LV-MV loses 2 %, the big MV-HV 0.5 % (like real large transformers). A side touching a part at another level (two transformers fighting) passes nothing.
* **Machines run on LV only**: on an MV / HV part they do nothing (HUD: WRONG VOLTAGE). Step down with a transformer first.
* **Power lines**: a **Pylon** (5 blocks tall) holds a wire at its top; a **Wire Connector** (an insulator, joins cables like a cable)
  holds one anywhere. Right click two of them with the **Wire Spool** to string a wire (at most 48 blocks, counted in blocks); again on
  the same pair removes it. A wire is like a cable as long as its span: 6.28 MW of current x the level (402 MW at HV), 0.01 % loss
  per block at full current: the best way to go far. Wires are drawn sagging, saved with the world, and fall when an end is broken.
* Looking at a cable shows its level, flow, capacity and loss; at a pylon / connector its wires; at a transformer its sides and flow.
* **The grid works in unloaded land.** Cables, machines, transformers, pylon tops and rotation parts are remembered when their chunk
  unloads (Energy/Grid.cs GridCache, saved in world.json as `grid_cache`), so a long power line, a far wind farm or a coal plant keeps
  delivering wherever you are. Machines (block entities) always stay in memory; only liquid turbines and pumps need their chunk loaded.
* `--demogrid NAME [--demosecs S]` (no window) builds a world with a wind farm stepping up to MV, wires over 3 pylons to a town 80 blocks
  away (transformer back to LV, batteries, an oxygen generator), and beside it 4 coal generators feeding 110 blocks of plain LV copper:
  the MV line loses almost nothing, the LV line a third of what it carries.
* `--demogrid2 NAME [--demosecs S]` (no window) builds a world with every level and a very long line: a plant (4 large wind turbines,
  8 coal generators, a diamond LV bus) with an LV-MV-HV substation; an HV line on pylons standing on the real ground (stone foundations
  in water) up to ~1000 blocks long; a town substation HV-MV-LV with 10 batteries and 2 oxygen generators; and from the town's MV bus
  an MV branch line ~160 blocks to a village (LV-MV, 3 batteries). It then reloads the saved world with no chunks loaded and checks
  that the town and the village still get their power.

## Hydraulics with real physics (Energy/WaterMachines.cs)
* **Player gravity** is a game value, 30 m/s^2 (~3 g, like other block games: a snappy 1.35-block jump, 0.6 s in the air). The
  options (GAME: REAL FALLING) switch it to 9.81 m/s^2 with a 4.95 m/s jump that still clears a block (1.25 blocks, ~1 s in the
  air). Both scale with the planet's gravity factor. Machines always use real gravity.
* Gravity where a machine is: g = 9.81 m/s^2 x the planet's gravity factor (full on the surface, falling linearly toward the centre
  inside the planet, with the square of the distance out in space). 1 block = 1 m, 1 unit = 125 kg of water, 1 E = 12,262 J (a unit falling 10 blocks on the surface).
* Energy per kg water gains or gives between two ends: g x the height difference + the pressure difference / 1000 (a sealed tank's
  pressure; open water 0). A turbine gets 80 % of what the water gives; with less gravity the same drop gives less, a tank's pressure
  the same anywhere. Heads are shown in blocks at the local gravity (and in J/kg).
* **Suction**: a pump can only pull water up to itself as far as the outside air pushes it: (1 atm + a source's pressure - water's
  vapour pressure - a margin against cavitation) / (1000 x g) = ~7.5 blocks on the surface, twice that at half gravity. Put pumps low
  (down in the water) and push up.
* **Pump curve**: the Liquid Pump is centrifugal: it gives water at most a fixed energy per kg (60 blocks of
  head at surface gravity, so 120 at half gravity); its flow falls as the head rises (16 units/s at no head, 0 at the maximum) and
  its efficiency is best at ~60 % of the maximum (75 %), poorer at low and high heads. Against a sealed tank it stalls near 6 bar.
* **High-Pressure Pump** (piston, positive displacement): a steady 4 units/s up to 265 blocks of head at surface gravity (~26 bar),
  85 % efficient: the pump for filling pressurized tanks (up to their 20 bar).
* **Pipes have friction** (Darcy-Weisbach, f = 0.015): each pipe block of bore D loses f/D x v^2/2 J/kg, an open end 0.5 x v^2/2,
  v = flow / area; a pipe is 0.45 m wide inside. A turbine runs at the flow giving the most power (friction = a third of its head, at most
  16 units/s): 20 pipes from a 2 bar tank let it take 9 u/s. A pump must also overcome the friction (its curve meets lift + friction).
  The HUD shows how much of the head the pipes take.
* **Liquid Pipe Valve** (in a pipe line, back to front, one way): water flows on its own when the far end is lower or the near end under
  pressure, as fast as friction allows (all the available energy goes into friction: Q = sqrt(available / K)): a pressurized tank
  pushing water up a pipe like a water tower, a siphon between lakes. A 3 bar tank pushed water 12 blocks up into a basin and
  stopped where its pressure balanced the height. Right click: OPEN / CLOSED.
* The HUD on a pump says why it stops: too high a suction ("CAN'T PULL WATER UP MORE THAN X BLOCKS HERE") or too much head ("TOO HIGH").
  Definition key "pump": {"type": "centrifugal" / "piston", "max_head" (blocks at surface gravity), "flow", "efficiency"}.

## Water tanks, pressure and the compressor (Energy/GasRooms.cs, WaterMachines.cs)
* **A water tank is a room** (see Rooms below) with water in it: put a **Valve** in the wall of a closed space walled with tank blocks
  (**Tank Wall**, **Tank Window**, the Valve; any shape, up to 20,000 m^3). Its liquid lies at the bottom as a pool, layer by layer
  from the lowest cells up, the gas above it. 1 block = 1 m^3 = 8 units (1 unit = 125 l). Water already inside (poured in, or a liquid
  pipe at the valve) is taken in. Pipes and machines connect at valves (a valve right behind / in front of a turbine or pump, or at the
  end of its pipes). The pool is drawn inside, seen through windows; the HUD on a valve shows the room, its pool and the level.
* **Real physics**: a sealed room holds the pool and a gas cushion following Boyle's law (p x V_gas = constant at one temperature), so
  pumping water in squeezes the gas and raises the pressure (half full from empty at 1 bar = 2 bar). Water itself barely compresses,
  so **pressure stores energy, not water**: every bar over the outside air is 10.2 blocks of head for a turbine taking from it, and the
  same lift for a pump pushing into it. The water's own weight presses on the walls under its surface too: a wall 9 blocks under the
  surface carries ~0.9 bar more than the gas alone.
* The walls hold what they are rated for (tank blocks 20 bar over the outside); a sealed room is filled only up to that. A little more
  (up to 5 % over, an old save, the outside air thinning) is let out by the valve like a relief valve; more than that **bursts** the
  weakest wall. Right click a valve: **SEALED** (takes any gas) / **VENTED** (open to the outside, at the outside's pressure, fills to the
  brim) / **SEALED** for one gas only, and round again.
* **Gas Compressor** with its front on a valve and its back in the open: pumps 0.5 m^3 of the air around it a second into the sealed
  room, up to its target (a vented room: it says to seal it first), using energy for the isothermal compression work at 70 % (about
  159 kW at 10 bar). The air gives that energy back as head: water leaving the room lets the air expand, the pressure falls.
* Breaking a wall bursts the room: its water spills out through the hole into the world.
* Old saves: a liquid tank becomes a room with its water and air; the Liquid Tank Valve and the Gas Tank Valve are the Valve.
* `--demotank NAME [--demosecs S]` (no window) builds a pumped-storage plant: a sealed 5 x 5 x 5 tank at 8 bar with windows, a pump
  lifting water from a pool into it with a high-pressure (piston) pump (coal powered), a compressor on its top valve, and a turbine on its low valve sending the water back
  down into the pool and charging batteries; the hotbar has a multimeter.

## Gas storage and compressors (Energy/Gases.cs, GasRooms.cs, Compressor.cs)
Why not a liquid pump: liquids barely squeeze, so a pump only pushes them along. Gas has to be squeezed into a smaller volume to be stored,
which takes a compressor.
* **Gas stores**: the **Tank (30 bar)** (1 m^3, ~1230 mol), the **High-Pressure Tank (200 bar)** (1 m^3, 6.7 times as much; only
  a compressor fills it past 30 bar) and **rooms**. Machines deliver their gas at up to 30 bar (real PEM electrolyzers and air
  separation plants do), into the store with the lowest pressure first.
* **What a store holds** (Energy/Fluids.cs, FLUIDS.md): real substances (hydrogen, oxygen, nitrogen, argon, carbon dioxide) as gas and
  liquid at its temperature. Air is a real mixture (78.08 % nitrogen, 20.95 % oxygen, 0.93 % argon, 0.04 % carbon dioxide); Mars-like
  air 95.2 % carbon dioxide, Venus-like 96.5 %. Each substance has a critical point and a vapour pressure curve: carbon dioxide squeezed
  past ~57 bar at 20 C turns liquid (a High-Pressure Tank holds 773 kg of it that way, against ~100 kg as gas), while oxygen, nitrogen
  and hydrogen stay gas at any pressure at 20 C (they need cooling). Pipes and machines carry one gas at a time by its label: hydrogen,
  oxygen, air, carbon dioxide, nitrogen, argon (95 % or more of one substance, or air), or mixed gas; a compressor moves a mixture as it
  is. The HUD shows what is in a store ("CARBON DIOXIDE 773 KG, 773 KG OF IT LIQUID"). Old saves: their tanks keep their gas.
* **Rooms** (FLUIDS.md step 2): put a **Valve** in a wall of any closed space: a flood fill from the valve finds every cell air reaches
  (up to 20,000 m^3, any shape; walls are airtight blocks, faces sealed by slabs, plates and closed doors count, see Airtight below).
  A habitat, a vacuum chamber, a big gas tank and a Mars chamber are the same thing with different contents; what is inside breathes
  its gas. It closes full of the outside air; another gas goes in once it is under 0.05 bar (the rest is purged). Right click the
  valve: which gas it takes.
  * **Walls hold a pressure difference**: tank walls and tank windows 20 bar, glass, windows and doors 0.3 bar, other airtight
    blocks 1.5 bar, titanium plates, hatches, valves and command pods 100 bar (a base on Venus), pressure hull 60 (1 atm with a margin: a habitat of ordinary blocks holds air on a planet without; `pressure_rating` in a block's
    definition overrides it). Only walls with something open behind them count: a thick wall of earth holds any pressure. Machines and
    compressors fill and empty a room only within what its weakest wall holds (the HUD names it, the compressor says so); past that (the
    air outside changes, a weaker block goes in) that block **blows out**.
  * **Holes leak**: break or open a wall and the gas rushes out (or the air in) through the hole, choked flow at the speed of sound:
    a 32 m^3 room loses 31 % of its pressure difference in 0.1 s per m^2 of hole. Put a block back before it is equal and the room
    closes again with what is left; once equal, the room is gone.
  * The flood fill runs again only after a block (or a door) changes near the room, a piece a step (a valve in the open floods 20,000
    cells: 20-30 ms at once, ~3 ms a step spread over ten steps). Old saves: a big gas tank becomes a room with the same gas.
  * **A pool**: a room may hold a liquid at the bottom (Water tanks above); the gas has the space the liquid leaves.
* **Gas Compressor** (faces a way): takes in at its back (gas pipes, a tank, a valve, or the open air), pushes out of its
  front. It takes in 0.5 m^3 a second at the intake's pressure (so it moves little in thin air and a lot from a full tank), costs the
  isothermal work R T ln(p_out / p_in) a mol at 70 % (up to 981 kW), up to 250 bar. With its front in the open it is a **vacuum pump**:
  it vents what it takes in and the target is how far it pumps its intake down (a room pumped empty is a vacuum chamber).
* **Compressor screen** (right click it): type the exact target pressure (absolute bar; Enter sets, Esc cancels; or the
  - / + ends or the mouse wheel), preset buttons (0.01 / 1 / 5 / 10 / 20 / 30 / 200 bar), ON/OFF, which gas it moves (any / one), and
  live intake and outlet pressure, gas, flow, power and status.
  A gas compressor placed against a valve, tank or gas pipe turns its intake (back) toward it, whichever way you were
  looking (looking down at the floor would otherwise point it up); the screen shows what its intake and outlet are on and has **Turn
  around** (swap them: a vacuum pump becomes a filler). **A vacuum chamber**: a room walled with tank blocks, a gas compressor with its back on the valve
  and its front in the open, power, a low target (0.01 bar).

## The atmosphere (Energy/Atmosphere.cs)
Machines no longer assume 1 bar of air outside; they ask what is around them: inside a sealed room it is that room's gas, outside it is
the planet's atmosphere, worked out from the planet (Worlds/PlanetBody.cs): it has Earth's density (5,500 kg/m^3), and the gravitational constant is
as many times the real one as the planet is smaller (radius 1200: 5,309 times), which gives 9.81 m/s^2 at the surface; above the ground it falls as 1 / r^2.
The preset's pressure is at the surface; above it the real isothermal barometric formula with that gravity,
p = p0 exp(-(GM M / R T) (1 / R - 1 / r)) (near the ground p0 exp(-h / 8.6 km) for air at 20 C; underground the pressure rises).
**The air has a top**, and above it there is nothing: the height where the real formula falls to 0.00001 of the surface pressure. On an
Earth-sized planet (radius 6,371 km) that is 100 km, where it jumps from 0.00001 bar to 0; radius 600,000: 118 km. A small planet with
Earth's gravity never gets that thin (the real air levels off at 0.88 bar around a radius 1200 planet, 0.03 bar at 30,000), so its top
is a game height instead, 0.22 R (or above the clouds), whichever is lower. Up to 40% of the top the pressure is the real one; above
that, where the real air has not got thin enough by itself, it is brought smoothly down to the same 0.00001 at the top
(x (cut / real(top))^(s^2), s = (x - 0.4) / 0.6, x = height / top): radius 1200: 352 m top, 0.28 bar at 211 m, 0.006 bar at 281 m;
radius 30,000: 6.6 km top. Over a radius of about 550 km nothing is changed: the real air, cut at its top. The sky is drawn from the
same air: its brightness, the haze, the sunset colour and the glow seen from space follow the pressure ratio (pressure is the weight of
the air above you), so it is black above the top. The air
pressure where you are (or the sealed room's gas) is shown at the top right. Every planet has its own (`PlanetDef`); tests put another over the Earth's (`Atmosphere.Index`): Earth-like air (1 bar), Mars-like
(0.006 bar of carbon dioxide, -63 C), Venus-like (92 bar of carbon dioxide, 464 C) or none (vacuum). What follows the air:
* **Fire** (furnace, coal generator, smelter, oxygen generator) needs 0.1 bar of oxygen around it: none on Mars, Venus, in a vacuum or in
  a room full of hydrogen.
  Where there is none, an oxygen tank touching the machine or on its pipes does (gas, or a liquid oxygen tank), and in a sealed room the fire uses the room's oxygen up (`Energy/Fire.cs`; the gas turbine too).
* **Fuel cell**: oxygen from the air, or from oxygen tanks on its gas pipes where there is none (half a mol per mol of hydrogen).
* **Air separator**: makes oxygen in proportion to the oxygen in the air around it (nothing in a vacuum or carbon dioxide); argon, as much as that air has, goes into tanks set to take argon (for ion engines); the nitrogen
  (3.7 mol for each of oxygen) goes into tanks set to take nitrogen (right click a tank), else back into the air.
* **Wind turbines**: power follows the air's density (Mars: 1.2 % of Earth's; Venus: 55 times, with its natural wind 10 times weaker);
  none inside a sealed room.
* **Solar panels**: more light without air (x1.36: the full 1361 W/m^2), almost none under Venus's 92 bar.
* **Pumps**: suction is the outside pressure pushing water up their pipe: ~7.9 blocks on Earth, none in thin air or a vacuum.
* **Water tanks** (rooms with a pool): vented = the outside's pressure; the rating, head and stored air energy count from the outside's pressure.
* **Compressors** take in the air around them (carbon dioxide on Mars and Venus, nothing in a vacuum).
Not yet: water boiling in thin air or heat, breathing for the player.

## Machines that use energy (Energy/Utilities.cs)
* **Drill Rig** (245 kW) and **Heavy Drill Rig** (4.9 MW), `Energy/DrillRig.cs`: a rig turns a **Drill Bit** (3, 5 or 9 m wide) at the end of a string of **Drill Pipes**, one block for every metre from the
  rig down to the bit; all of it stands in the shaft. The bit cuts a round layer block by block (7.5 kWh a cubic metre of rock, divided by the world's multiplier), then the rig adds a pipe and goes a metre deeper. What it
  cuts comes up inside the string, into the rig and the chests touching it. Its screen: bit, pipes, how deep, stop, raise the string (all pipes and the bit come back). No pipes left, a pipe broken out of the string,
  something it can't cut: it stops and says so; a new pipe put in the rig mends a broken string. On a landed ship it needs a hole in the floor under it; taking off with the string in the ground tears it off.
* **Large Electrolyzer** (24.5 MW), **Large Liquefier** (24.5 MW), **Large Air Separation Unit** (12.3 MW): twenty and ten times the ordinary ones, by the same rules (key `"scale": {"by"}`).
* **Methane from coal**: the Volatile Oven makes 132 kg of liquid methane of 300 kg of coal and 375 kg of water. The assembler makes everything the rockets are built of now (hull skin, hull frames, methane engines, tank
  ports, parachutes, landing legs, ...), and a button on its screen stops it at 1, 4, 16 or 64 of a kind.
* **Electrolyzer** (1.23 MW) + **Tank** + **Fuel Cell**: water from a liquid pipe or a valve at the electrolyzer's back (not loose
  water) is split with real numbers (141.8 MJ per kg of hydrogen, 70 %, 9 kg of water per kg): **hydrogen** leaves through its front,
  **oxygen** (half as many mol) through its sides, each along **Gas Pipes** into gas tanks (or a tank touching that side); with no oxygen line
  the oxygen goes into the air. A gas tank is 1 m^3 up to 30 bar (~1230 mol), one gas at a time; right click sets which gas it takes. The fuel
  cell (490 kW on demand, 55 %, oxygen from the air) burns hydrogen from tanks touching it or on its gas pipes. Round trip ~33 %, but it keeps
  for ever: one full tank of hydrogen = ~133,000 E through the fuel cell.
* **A pipe has two tubes in it**: two liquids (water and oil) or two gases (hydrogen and oxygen) share a line without mixing, not three. The first to flow claims a tube; it is free again after 60 s of nothing.
* **Charger** + **Electric Drill** / **Chainsaw** (items with a charge, up to 4000 E): the charger fills the tool in its slot (490 kW,
  95 %). The drill digs 3 x 3 across the face you look at (2 E + 6 E x hardness a block), the chainsaw fells a whole tree (2 E a block);
  what they dig goes into your inventory. The HUD shows the charge of the tool in your hand.
* **Grow Light** (12.3 kW): a lamp; while lit, crops within 4 blocks grow twice as fast.
* **Sprinkler**: takes water only from a liquid pipe (with water) at its back (the pipe's far end in water or at a valve). The water needs pressure:
  the source's surface (plus a tank's air pressure) must stand above the nozzle, so feed it from a higher basin or a pressurised tank.
  Every 4 s it checks the farmland within a radius of 4 blocks (its row and two below); when any of it is at moisture 6 of 8 or less it
  sprays (you see the drops), filling the dry farmland back to 8: 1 unit of water per moisture level, 0.3 E a unit. Wet soil: no spray.
* **Elevator** (built like a real traction lift): a straight column of **Guide Rails** up one side of the shaft, an **Elevator Motor** (the
  hoist, on the grid) on top of the rails, and an **Elevator Car 1x1 / 3x3 / 5x5** placed against the rails at any height: it hangs on the
  rails from that side (guide shoes, a frame, railings), hangs from a cable to the motor and has a counterweight running down the rails as it
  rises. Its floor is solid and carries you. Floors: the bottom of the rails, the top (2 blocks under the motor) and each **Elevator Stop**
  on a landing beside the shaft (next to the rails or anywhere along the car's sides): the car stops level with the block the stop stands on
  (a stop mounted on a wall at chest height: one block below it). In the car (walking or flying): jump = next floor up, sneak = next floor down; right
  click a stop to call the car, the motor to send it to the bottom. It will not move into blocks in the shaft. Energy: the counterweight
  balances the car, so the motor lifts you: 70 kg x gravity x height / 80 %, going down gives half back, plus 0.01 E per
  block per car cell; it keeps 50 E from the grid (61.3 kW). Breaking the motor gives the car back.
* **Conveyor Belt** + **Extractor**: items really ride on belts (4 per belt, 1.5 blocks a second, the belt surface moves). Belts shape
  themselves from their neighbours: a belt fed from its side becomes a curve; a belt with a belt one up in front climbs to it; a belt below and
  in front of a belt's end takes the items down. At the end items go onto the next belt or into the chest / machine in front (a furnace input
  if it can smelt them, fuel slots for fuel), else they wait. The extractor (0.2 E an item, 4 a second) takes items from the chest / machine
  output at its back and puts them on the belt (or into the inventory) in front. Right click a belt with an item to put it on, with an empty
  hand to take its items. Standing on a flat belt carries you.
* **Grid Status Lamp**: green above half of the grid's storage, yellow above 10 %, red below (or no storage); glows.
* `--demosprinkler NAME [--demosecs S]` (no window) shows the sprinkler: A works (a water tower higher than the nozzle feeds it through a
  liquid pipe), B has a pipe but its basin is lower than the nozzle (no pressure), C stands on a water block (no pipe).
* `--demoutility NAME [--demosecs S]` (no window) builds a world with all of them on a coal grid; the hotbar has the charged tools.
* Units: 1 E = 12,262 J (a unit of water falling 10 blocks on the surface), so 12.3 kW is about 12 kW.

## Rotation machines and the multimeter (Energy/Mechanical.cs, Energy/Multimeter.cs)
* Rotation lines now have **loads** besides generators; a line shares its sources' power between them in proportion to what each wants.
* **Gearbox**: joins shafts on all six sides (a turbine's horizontal shaft can turn down a tower, or split to several machines).
* **Millstone** (184 kW of rotation): does the jaw crusher's work with rotation (an ore block -> crushed ore of the same mass, coral ->
  crushed limestone, a coal seam block -> coal + tailings), 120 E a block. **Sawmill** (184 kW): a log -> 0.6 of a block of planks and
  wood chips (squaring a trunk and the saw cuts lose ~40 %, as in a real sawmill), 60 E a log. Both take a shaft on any side but the top;
  windows with input, progress and two output slots. Driven by a wind turbine, a motor or a gearbox line.
  Its name in the game is **Small Crusher**; it and the sawmill take a cable as well as a shaft.
* **A pump on a shaft**: the Liquid Pump and the High-Pressure Pump also take a shaft on a side across their axis (at most 370 kW): a wind pump.
* **Multimeter** (item): hold it and look at any block of an energy network: the HUD shows the whole network (machines, cable blocks,
  wires, transformers, voltage levels), what it makes and could make, what is used and wanted, losses, storage, and what limits it in
  plain words: machines short of power, cables / wires / transformers at their limit, cables above their voltage rating, generators at
  their 368 kW with rotation left over, batteries at their 613 kW charge rate, full or running empty, production nobody takes, machines on
  the wrong voltage, high losses. On a shaft or rotation machine: its line (sources, what the loads want and get).
* `--demomill NAME [--demosecs S]` (no window) builds a world with a large windmill on a tower, a gearbox and a vertical shaft down to a
  gearbox on the ground driving a millstone (iron ore), a sawmill (oak logs) and a wind pump (a pipe down into a pool, a pipe up into a
  raised glass tank); the hotbar has a multimeter.

## Mass (Items/Mass.cs)
Every block and item has a mass in kg (shown in its tooltip), for rockets later and anything else that has to be lifted. The rule for content:
* A block is 1 m^3 and weighs what fills it: stone 2,700 kg, iron ore 4,000 kg, oak planks 750 kg, a block of steel would be 7,850 kg (so a
  rocket uses plates, not blocks); slabs and stairs the part they fill; leaves 25 kg; machines what a steel case with its insides weighs.
  properties.definition.mass on the block (a multiblock: all its parts); the item that places it weighs the same; other items have their own.
* Sizes: ingot 1/64 m^3 (a 25 cm cube: steel 123 kg, copper 140 kg), plate as much metal as 1/16 of a block (= 4 ingots, steel 491 kg; drawn 1/8 thick, two texture pixels, to look at and to stand on),
  rod 1/16 x 1/16 x 1 block (1/4 ingot), crushed ore / concentrate / crushed limestone 250 kg, gold bar 1 kg, coal 25 kg.
* **As it is drawn**: solid things (slabs, stairs, fences, furniture, the anvil) weigh their drawn volume x their material's density; nothing is denser than what it is made of; what is hollow (cases, walls, decks) weighs less; a broken
  block never leaves more than it weighed. Plates are drawn twice as thick as they weigh, on purpose. MassTest checks all blocks.
* **No recipe makes mass**: what comes out never weighs more than what goes in (gas and water from pipes count, burnt fuel does not); the
  rest is what the real process loses (CO2, SO2, water, dust). **Whole batches** (since 2027-01-02): every recipe takes and gives whole items, so a batch is as
  big as it has to be (5 sand -> 3 glass); the yields are a little kinder than real ones to keep batches small. A machine with too few of something waits, and its window says for what ("7 OF 10 CRUSHED COPPER ORE",
  `Processing.Tell`). A fraction in a recipe stops the game from starting. The self-test checks every recipe and that every block and item has a mass.
* Fuel energy (fuel_time) is not by mass yet: a coal lump and a log still burn for the old times.

## Airtight (Blocks.SealedFaces)
Every block says whether its material holds air (`airtight`, a checkbox in the AssetEditor block form next to `mass`), for sealed rooms
and vessel cabins (VESSELS.md). Which faces seal follows from its collision boxes in its state, turned with its facing: a full block seals
all six faces, a bottom slab its bottom, a steel plate the face it lies on (a plate hull holds air), a closed door its side and an open one
the other side. Air passes between two cells unless one of them seals the face between them. Not airtight: leaves, plants, liquids, loose
sand / gravel / snow / hay, farmland, fences, beds, chests, cables and pipes, and machines with vents, intakes or moving parts (furnaces,
generators, motors, pumps, compressors, the industry machines). Airtight: stone, soil, logs, planks, glass, ice, metal plates, slabs and
stairs, tank walls / windows / valves, gas tanks, batteries, transformers, lamps. The self-test checks every block has the key and the
sealed faces of stone, slabs, stairs, plates in all six facings, doors and chests.

## Rocket parts (Vessels/VesselPart.cs; the plan is VESSELS.md)
Phase 0 of the vessel plan: the blocks and keys a rocket needs. Nothing flies yet: assembling, flight and orbits are the next phases.
Every block now also says `drag_cd` (drag coefficient of its faces that meet the air: a flat face 1.05, the nose cone 0.3) and
`crash_speed` (impact in m/s that breaks it: plants 5, glass and ice 6, loose soil 8, wood 12, stone 15, metal 20; `blast`, kJ, is what an explosion needs to break it, if not from those two: VESSELS.md section 61); both are fields in the
AssetEditor block form next to `mass`. Part keys, all in real units:
* `engine` {fuel, oxidizer, mix (oxidizer / fuel by mass), thrust_vac (N), isp_sea, isp_vac (s), gimbal (degrees)}: the nozzle is the
  north face, placed "away" (it points away from you: place it looking down and it fires down). Propellant flow is the same at any
  pressure; thrust falls with the outside pressure as the Isp does.
* `fuel_tank` {propellant, volume (m^3)}: liquid hydrogen 70.85 kg/m^3, liquid oxygen 1,141 kg/m^3. The block's `mass` is the empty tank.
* `decoupler` {impulse (N s)}, `docking_port` {size}, `command` {crew, sas}, `reaction_wheel` {torque (N m), power (W)}; group tag
  `launch_pad`: launch pad and clamps, where assembling a rocket will stop.

| block | mass | what it does |
|---|---|---|
| Vessel Control | 900 kg | 1 seat, SAS; airtight (called Command Pod before 2026-12-22) |
| Heat Shield, Heat Shield Tiles, Tiled Hull Skin | 37.5, 25, 65 kg | against the heat of coming back into the air: the first chars away and wears, tiles do not (VESSELS.md section 72) |
| Command Pod | 5.8 t | 5 m wide, one goes inside: 3 seats, SAS, hatches, its own battery (80 kWh), oxygen and air (VESSELS.md section 70) |
| Lander Cabin | 1.9 t | the same for a lander: 2 seats, 40 kWh |
| Propellant Tank of hydrogen | 35 kg empty | 67.3 kg of hydrogen (0.95 m^3) |
| Propellant Tank of oxygen (methane and argon too: right click with an empty hand) | 60 kg empty | 1,084 kg of oxygen (0.95 m^3) |
| Rocket Engine (H2/O2) | 450 kg | 200 kN in vacuum / 162 kN at sea level, Isp 452 / 366 s, 45 kg/s, O/F 6, gimbal 6 degrees |
| Vacuum Engine (H2/O2) | 300 kg | 110 kN in vacuum, Isp 465 s, only 47 kN at sea level, O/F 5.5, gimbal 4 degrees |
| Methane Engine | 1,600 kg | like Raptor: 2,000 kN in vacuum / 1,869 kN at sea level, Isp 350 / 327 s, methane and oxygen at O/F 3.6, gimbal 15 degrees |
| Methane Vacuum Engine | 2,000 kg | like Raptor Vacuum: 2,530 kN in vacuum, Isp 380 s (220 at sea level: an upper stage's), O/F 3.6, no gimbal |
| Decoupler | 50 kg | splits the rocket, 2,500 N s push; stays with its south side |
| Side Decoupler | 80 kg | holds a booster at a rocket's side: strong pistons, 10,000 N s, that push it straight out (put one near its foot and one near its top), and a pump line, 400 kg/s: boosters can feed the main rocket (TAB, SHIP) |
| Nose Cone | 60 kg | drag_cd 0.3 |
| Fin | 80 kg | a thin plate standing out from the side you place it on |
| Launch Pad | 1,900 kg | the floor a rocket is built on |
| Launch Clamp | 600 kg | a post with an arm that holds the rocket's side; counts as pad |
| Docking Hatch (1 x 1) | 260 kg | a ring on its north face, a way through |
| Reaction Wheel | 120 kg | 5,000 N m, 300 W |

All are made in the assembler from metal parts (aluminium for tanks, cones, fins and the pod, nickel steel and titanium for engines).
Hydrogen is the light one: one oxygen tank needs 2.7 hydrogen tanks at O/F 6. A pod on one engine, three hydrogen tanks and one oxygen
tank burns 28 s for 2.7 km/s in vacuum, enough for orbit on the default radius-300,000 world (about 2.2 km/s with losses).
The self-test checks every block has both keys, the part numbers (thrust, flow, tank contents) and that rocket by Tsiolkovsky.

## Vessels: assembling a rocket (Vessels/)
Phase 1 of VESSELS.md: a rocket becomes its own object, standing where it was built (flying it: next section).
* Build a floor of **Launch Pad** blocks, build the rocket on it with a **Vessel Control** or a **Command Pod** in it, and right-click it (a seat in the pod). Everything that
  would become the rocket is outlined for 6 seconds with its block count, mass and the height of its centre of mass above the pad; right-click
  the pod again within those seconds to assemble it.
* What it takes: from the pod, every block touching it (and touching those, and so on), any kind of block, but never a launch pad or clamp and
  never anything at or below the top of the pad it stands on. Air and liquids don't connect. A ladder or tower touching the rocket comes along.
* Refused, with the place outlined in red: a block that touches it but was not placed by a player (the ground beside the pad: leave a gap
  or make it a pad block); a block that can't be on a vessel yet (plain blocks, doors, beds, chests, stairs, fences, rocket parts, cables,
  batteries, solar panels, lamps, electric furnaces and chargers can; other machines, pipes and tanks not yet); no pad under it; a band
  border or cube edge of the planet grid; more than 20,000 blocks.
* **Machines on a vessel** work as on the planet: they join through its cables into energy networks. A solar panel there gets the full
  sun without air (x1.37), nothing in the planet's shadow or behind the vessel's own blocks, and no sky light when shaded. Lamps on a
  vessel do not light the world yet.
* The vessel has its own grid of true 1 m cubes in sparse 16^3 chunks, so it gets a little narrower than it was on the curved planet grid.
  Its mass, centre of mass and inertia (kg m^2) are kept as running sums, including chest contents and tank propellant.
* You can stand and walk on it (it collides like the ground) and it is drawn up to 3 km away. Sneak + right-click the pod twice to put the
  whole vessel back into the ground block for block, chests and tanks with their contents (only while it has not moved).
* Saved in the world folder, apart from the regions: `vessels/vessels.json` (name, frame, velocities, where it was built) and
  `vessels/v.<id>.bin` (its chunks and block entities, gzip).
* Self-test: the three refusals, what assembly takes, mass / centre of mass / inertia against sums by hand, the frame, collision, a ray
  hitting the nose cone, hidden faces, saving and loading, putting it back. `SELFTEST_VERBOSE=1` prints every passing check with its numbers.
* Bench `--showrocket`: two rockets on pads in front of the camera, the left one assembled, the right one outlined as assembling would take it.

## Vessels: flying (Vessels/VesselPhysics.cs, VesselSplit.cs, Pilot.cs)
Phase 2 of VESSELS.md: an assembled vessel is a rigid body.
* Right-click its Vessel Control (or a seat in its Command Pod) to sit in it (sneak + right-click still puts an unmoved vessel back). While seated: **W / S** pitch,
  **A / D** yaw, **Q / E** roll, **Shift / Ctrl** throttle up / down, **Z** full throttle, **X** cut, **Space** next stage, **T** SAS
  on / off (holds the attitude when no steering key is held), **C** chase camera / inside the pod, **F** leave the seat, **Tab** the flight computer (masses, stages, engine groups, decouplers, rooms, power, and a globe to fly into any orbit, land anywhere or dock with any vessel; VESSELS.md sections 35 to 38), **1 to 9** its engine groups. The HUD shows
  altitude, speed, vertical speed, mass, throttle, burning engines, hydrogen and oxygen left, air pressure, gravity and orbit speed there.
* **Aboard a moving vessel** (Physics/Riding.cs): leaving the seat (F) in flight you stay aboard, in the vessel's frame: you move and
  collide in its grid and the view turns with it. You feel gravity minus the vessel's own acceleration: in orbit nothing, so you
  **float** (**W A S D / Space / Shift** push you along the view up to 3 m/s, Ctrl twice as fast; let go and you steady yourself within
  about 2 s); under thrust or landed you are pressed to the face it pushes you toward and **walk** on it. The HUD says which. Flying (F,
  double Space) is off aboard a moving vessel and in free flight: you already float, and it would leave you standing still over the
  ground while the vessel flies on (aboard a landed one it takes you off it as usual). More than 3 m out of its bounds you fly freely.
  Benches take `--demoroot DIR` for `--world` from another worlds folder. The HUD shows the air around your head: a sealed room of the vessel or the vacuum outside.
* **Rooms on vessels**: a Valve in the wall of a closed space of a vessel makes it a room as on the planet (no liquid pool yet). Built
  on the ground it holds the air it closed around, launched it keeps it; formed in orbit it starts as a vacuum. Docking two vessels
  mixes rooms that become one; a room split off goes with its valve; a hole lets the air out into space.
* **Gas on vessels**: tanks, gas pipes, gas compressors, fuel cells, electrolyzers and air separators work on a vessel exactly as on the
  planet (the same code: a vessel's cells are block positions). Out in the vacuum a fuel cell takes its oxygen from tanks on its pipes;
  a compressor fills a cabin from a tank through its Valve.
* **Water on vessels**: water tanks (a room with a Valve) hold a pool on a vessel too, and liquid pipes, pumps and the pipe valve move it.
  The gravity that counts is the one felt aboard: none in orbit (only the gas pressure above a pool pushes water: a tank at 2 bar
  empties into one at 1 bar until the two meet), the planet's when it rests on the ground, the push of the engines under thrust. No loose
  water on a vessel: an open pipe end there pours nothing.
* **Life support**: right click a room's Valve to **REGULATED** (after VENTED): it holds the room at 1.013 bar with 0.21 bar of oxygen
  from the gas tanks on its gas pipes (oxygen first, then nitrogen, then air; up to 20 mol a second). You
  breathe the room around your head at real rates (0.84 kg of oxygen in, 1.0 kg of carbon dioxide out a day); the regulator puts the
  oxygen back, the carbon dioxide stays for now. The HUD warns in thin air (oxygen under 0.16 bar), with no air (under 0.10 or a
  vacuum) and in stale air (1 % carbon dioxide). There is no health yet. On a vessel a fuel cell's water goes into a water tank on its
  liquid pipes (on the planet into the water cycle as before).
* **Farms on vessels**: farmland, crops and sprinklers work aboard (till with the hoe; seeds only on farmland). A sprinkler there is fed
  by a water tank's air pressure; grow lights aboard speed up crops near them. In any sealed room (on the planet too) each stage a crop
  grows turns up to 5 mol of carbon dioxide into the same amount of oxygen, so crops take back what you breathe out. Aboard, the water a
  crop drinks goes into the room's air as vapour, and a REGULATED valve condenses it into a water tank on its liquid pipes: water goes
  round tank -> sprinkler -> soil -> crop -> air -> tank.
* **Free flight**: you keep the velocity you had (the spot beside the pod: the ship's, its spin included) and fall on your own
  trajectory, with the same gravity, air drag and 50 Hz steps as vessels: out of a ship in orbit you orbit beside it. **W A S D / Space /
  Shift** push you gently (1.5 m/s^2) along the view. Coming within 1 m of a moving vessel slower than 3 m/s against it you are aboard
  again. The HUD shows your height and speed and the nearest vessel's distance and relative speed. Hitting the ground stops you; double
  Space (flying) ends free flight. Out of a vessel slower than 2 m/s (landed) you just walk. Free flight and being aboard are saved with
  the world (aboard: as free flight, which boards again when loaded).
* Staging (Space): first the engines of the lowest part with engines light (throttle to full if it was off); after that each press
  fires the lowest decouplers, the part below flies off as its own vessel, and the next engines up light. Boosters at its sides light with
  the first stage and go first (VESSELS.md section 73); with three landing legs and a reaction wheel or thrusters each they fly home and
  land beside the pad by themselves, C watches them (section 82). A decoupler stays with the part
  on its south side and pushes both apart.
* Engines burn hydrogen and oxygen from the tanks of their own stage (not across a decoupler), at the real flow; thrust and Isp fall with
  air pressure from vacuum to sea level. Tanks are placed **full** for now (filling them is later work).
* Gravity weakens with height like the planet's; drag uses each block's `drag_cd` over the vessel's silhouette from each side, so fins at
  the tail keep it pointing into the air. The air thins with height (`Atmosphere`).
* Ground: the vessel's outer corners collide with the planet's blocks (bounce and friction); a block that hits faster than its
  `crash_speed` breaks, and what is no longer attached flies off as its own vessel. A vessel at rest goes to sleep (no cost) until its
  engines are lit.
* Editing, any time (standing on it, seated in the pod view, landed or flying): break its blocks (items and a chest's contents drop
  out; what no longer touches the rest flies off as its own vessel), place blocks against it (they go into the vessel's grid and must
  touch it with a whole face; machines can't go on yet), right-click chests to open them and doors to open them. **G** chooses where
  placed blocks go: the grid of the block you aim at (default), always the planet's grid (building beside a rocket), or always a
  vessel's grid (adding to a rocket by clicking the ground next to it); the HUD says which when it is not the default.
* Mass: every block, everything in its chests (any block with an inventory) and its tanks' propellant, kept up to date as you fill or
  empty them, plus the seated player: 70 kg of body and everything carried (hotbar, inventory). The HUD shows both (MASS ... (YOU ...)).
  Creative stacks are heavy: 64 stone is 173 t, too much for a small rocket.
* Saved with the vessel: awake or asleep, throttle, SAS and which engines are lit; tank contents are in the tanks' block entities.
* Self-test: Tsiolkovsky (dv and burn time in empty space), terminal velocity of a falling block, a 45 degree ballistic shot, a spinning
  vessel split by a decoupler (momentum and angular momentum kept, separation speed from the impulse), the staging order, fins turning a
  beam into a wind, a vessel landing and going to sleep, a glass block breaking on the ground.
* **Fire** (`Worlds/Flames.cs`): wood, leaves, grass, hay and spilt methane burn where there is oxygen; lightning, rocket flames, blasts, lava and the Lighter light them, wind drives it, rain and water put it out. Settings, Fire: it spreads, or stays where it is lit (saved with the world).
* **Landing by hand**: a ring on the ground shows where a falling ship comes down; over the ball it says when to brake, how much throttle to hold and when to put the engines out, or why it can't be stopped (`Vessels/LandingGuide.cs`).
* **RCS thrusters** (RCS Thruster block, 40 kg, 450 N; hydrogen and oxygen from tanks they touch, or that a fuel pipe reaches): they push away from their nozzle and help
  turning. **R** in the seat (or the THRUSTERS button beside the ball) moves the ship with them (`Vessels/Thrusters.cs`): six arrows at the ship show where each key pushes it as you see it,
  A / D left and right, Shift / Ctrl up and down, W / S away and back; the SAS keeps it from turning; over them how fast it gains speed and how long the propellant lasts. R again: steering.
  The **Methane Thruster** (120 kg, 30 kN) does the same on methane and oxygen, off a big rocket's main tanks: the Starship has 40 in 8 groups, each on a fuel line. Thrusters that are not even
  about a ship's middle are throttled so that they don't turn it, where its reaction wheels could not hold it. Without R, along the ship's own axes: **H / N** along the nose, **J / L** along local x, **I / K** along local z (only those pointing the right way fire). Staging
  and the throttle leave them alone.
* **Docking**: two Docking Ports of different vessels join when their faces are within 0.3 m (0.2 m sideways), the two grids line up
  within 5 degrees (faces opposite, roll a multiple of 90 degrees) and they move alike (0.3 m/s, 2 degrees/s) for half a second. The
  seated pilot's vessel (else the heavier) takes the other's blocks into its grid, turned with their facings; momentum and angular
  momentum are kept. **U** in the seat, or right-clicking a docked port, undocks with a small push. **Y** in the seat: the docking
  autopilot lines your grid up with the nearest free port within 500 m and brings yours in with RCS (holds 3 m out until lined up,
  then at most 0.5 m/s, slowing to 0.08 m/s for the last metre); the HUD shows gap, offset, closing speed and alignment.
* `--demostation NAME [--demosecs S]`: a radius-300,000 world with an ISS-like space station (4,500 blocks, 121 x 11 x 110 m) in a
  circular orbit 90 km up (1,505 m/s, 27 minutes a lap) and you floating in its habitat. Five modules joined by open hatches into one
  1,930 m^3 room (lab, habitat with beds and the command pod, life support, two farms of 156 crops with sprinklers and grow lights); a
  REGULATED valve with oxygen and nitrogen bottles outside; a 102 m^3 water tank on a water main that the regulator refills with the
  water the crops give off; a 120 m truss with 24 tracking solar panels feeding 21 batteries on a gold ceiling main; an airlock on the lab's
  side (a 3 x 3 x 3 chamber, inner and outer 2 x 2 hatches, the Airlock Panel, behind it in the lab 6 Gas Compressors on its gas pipe
  each filling a 200 bar bottle of air: out in 25-30 s, in about 4 s) and the Ferry (a 3 x 3 x 3 cabin with its own air, a
  pod and RCS: U in its seat undocks it, Y docks it again) docked on a 3 x 3 Docking Hatch at farm B's end. After saving it runs the station for S
  seconds (600) without a window and reports its air, power, crops and water (not saved). `--benchworld` and the demos take
  `--demoroot DIR` to use another worlds folder.
* `--demolaunch NAME [--demosecs S] [--payload KG]` (`--payload`: cargo of aluminium plates under the nose, for the payload test): the `--demostation` station in its orbit, and on the ground below its orbit (in its orbit plane:
  the planet does not turn) a ground station: a levelled apron, a 5 x 5 launch pad, a service tower, propellant tanks and a control
  building with a glass front, you standing in it. On the pad an uncrewed two-stage rocket (76 blocks, 21.1 t, 13.9 t of liquid hydrogen
  and oxygen, 8 m tall): stage 1 five sea-level engines under 27 tanks; a decoupler; stage 2 one more sea-level engine (thrust to
  weight 2.7 when it lights; a vacuum engine had 1.5 there and 0.6 lit low, and fell back), 14 tanks, the command pod
  with two reaction wheels, 12 RCS thrusters, nose cones round a docking port. The **launch autopilot** (Vessels/LaunchAutopilot.cs,
  VESSELS.md section 17) flies it with only a pilot's controls (throttle, staging, steering, RCS): it waits for the launch window
  (about 2 minutes after the world opens), climbs steeply out of the thick air and turns late (40 degrees from vertical by 40 km), drops stage 1 at
  27 km, coasts to a 72 km apoapsis and circularises, waits in the parking orbit until the station is the Hohmann angle ahead, burns
  up to the station's 90 km orbit, steers onto a point 150 m out from the lab's free docking port (Clohessy-Wiltshire targeting,
  replanned as it closes), stops there and hands over to the docking autopilot: docked about 25 minutes after the world opens (time
  warp works: the autopilot steps itself in tenths of a second). The HUD shows each step; **M** puts the camera behind the rocket. The
  mission is saved with the world. After saving the command flies it once without a window (not saved) and reports each step. Bench
  `--launchcheck <prefix>` with `--world NAME --benchplayer` on a `--demolaunch` world: the mission watched, a picture at each step;
  `--playlaunch <prefix>` plays it as a player, every action a key press through the game's own key handling (M, `.`, `,`, `/`).
  If the autopilot gives up (the pod broken off, out of propellant, the station gone) the HUD says LAUNCH AUTOPILOT FAILED and why.
* Aboard a vessel: items of a block broken there (and Q) ride along with it, floating in orbit and slowed by the cabin air; out of its
  bounds they fly on, in space on their own orbit, and board a vessel they drift into. Cables and pipes join their neighbours on vessels.
  The HUD names the vessel block in view (with its machine line). V (free camera) aboard moves the camera in the vessel's frame and
  leaves the body aboard; back as the player you are aboard where the camera is (if that is free). The planet's limb glow is drawn
  before the vessels, so their walls hide it. Bench `--stationcheck <prefix>` with `--world NAME --benchplayer` on a `--demostation`
  world: a scripted look around the station, a picture each step; at the end it makes a wall farm the player's way (right clicks: dirt
  onto the hull wall, a hoe, seeds) and puts a bed onto the wall; then it cycles the airlock out and back in, opens the two docking
  hatches into the Ferry and looks at the Ferry and the airlock from outside.
* **Blocks any way up** (VESSELS.md section 15), on the planet and on vessels: a block's top can point any of six ways (bits 13..15 of
  its state; old saves are all upright). Its look, collision, selection, airtight faces and multiblock parts turn with it. **R** cycles
  how blocks are placed: AUTO (onto the face you click when floating aboard or in free flight, else upright), UPRIGHT (against the
  gravity felt; aboard, the way you stand), ONTO THE FACE YOU CLICK. Seeds always go onto the farmland's face, and a crop grows out of its
  farmland's top, so a farm can be on a wall or a ceiling; hoes till a block's own top. Blocks that join or work by up stay upright:
  cables, pipes and fences, stairs, belts, elevators, pumps and drains, turbines, shafts, gearboxes, generators, motors, springs, solar
  panels; so do liquids, vines and blocks that already face all six ways (engines, ports, sprinklers) and vessel parts. Bench
  `--orientshow` builds a stone wall in front of the camera with farmland and wheat, a bed, a log, a furnace, a chest, a slab and stairs
  placed onto it. Self-test: the turn maths, turned collision, part offsets and crops on the planet and aboard.
* **Pressure Hatches** (VESSELS.md section 16; 2 x 2 and 3 x 3, any of six ways, on the planet and on vessels; rated 100 bar): right
  click swings the leaf 180 degrees in 2 s to lie flat against the wall beside the opening; closed it seals the room side of its cells;
  open, its thin frame (1/16 m) leaves a 2 x 2 hatch 1.875 m clear (the player is 1.8 m).
  It opens only while the two sides differ by less than 0.05 bar; click again within 3 s to equalise two rooms through its small valve,
  then it opens (never toward the open: an airlock cycles that). Rooms joined through an open hatch (or a broken wall) become one, their
  gases mixed; shut again, each gets its share back at the same pressure. Bench `--hatchshow`: three hatches in a wall, closed,
  opening and half way, and a Docking Hatch showing its collar.
* **Docking Hatches** (2 x 2, 3 x 3): a Pressure Hatch that is also a docking port, its square collar on the docking side. Only the same
  size docks, on the middle of its square, any quarter-turn of roll. Docked, each hatch opens into the small closed space between the
  two (it counts as the same pressure), so the two cabins become one room (the second hatch equalises first if their pressures differ).
  Undocking (U in the seat) is refused while a hatch is open; hull pressed against hull round the hatches comes apart with them.
* **Airlock Panel**: put it in a wall of a small room (at most 125 m^3) with hatches in its walls, its front in that room: it is the
  chamber's valve and runs the cycle. A hatch with a room behind it is the inner one, one without (space, the planet's air) the outer.
  It has no pump of its own: put Gas Compressors with their intake (back) on the panel or on a gas pipe from it, and tanks (200 bar
  bottles) at their outlets. Click the panel, or a hatch of its chamber that the pressure holds shut: cycling out shuts the inner hatch,
  and the compressors (only now; otherwise they say WAITING FOR ITS AIRLOCK) pump the chamber's air into the bottles down to 0.1 bar,
  then the rest is vented and the outer hatch opens. One compressor (0.5 m^3/s) takes about 2 minutes for 27 m^3 into 150 bar bottles
  (about 1,900 E: squeezing to 150 bar costs far more than to 1 bar); six take about 25 s. Switched off or without power the panel waits
  for them; with none at all it vents the air. Cycling in shuts the outer hatch, the bottles give the air back through its valve as
  choked flow (10 mol/s per bar in the bottles: from 150 bar the chamber fills in under a second) and the inner hatch opens (about 4 s
  in all); without bottles air comes in from inside (time constant 1.5 s). Its HUD line shows the step, the chamber's pressure and both
  hatches.
* `--demoorbit NAME`: a radius-300,000 world with a Station and a Shuttle (8 RCS thrusters, you seated) in the same circular orbit
  90 km up, 25 m apart, ports facing; it then docks them once without a window and reports (the saved world is not changed). Open it
  and press Y to dock, or fly it yourself. Bench `--dockdemo <prefix>` with `--world NAME`: the autopilot docks, pictures every 8 s.
* Self-test: docking joins the grids (an engine turned with them), momentum and angular momentum kept; undocking; rolled ports refused;
  the autopilot docking in orbit.
* **Orbits on rails** (Vessels/Kepler.cs): above the highest ground a vessel's centre of mass (and the player in free flight) follows its
  Kepler orbit exactly, worked out from the orbit's start each step, so nothing drifts however long it coasts. Thrust, RCS, drag and a
  suit push change the orbit (it starts again from there with the new velocity); a docking, a contact or loading a world does too.
  Coasting (no engine, steering, air or spin) moves in one step a frame at any time warp. Lower down the 50 Hz steps of before take
  over (ground contacts), with no jump between the two. The flight HUD shows apoapsis and periapsis (ESCAPING on a hyperbola).
  Self-test: the propagator against closed forms, a whole orbit coming back to where it started, a 10 s burn against the rocket
  equation, two bodies 8 m apart on one orbit for an hour, crossing between rails and steps.
* Bench `--flyrocket <prefix>` (with `--bench 40`): `--showrocket`, then sits in the assembled rocket at 5 s, stages it, stages again
  when it burns out; a picture `<prefix>_N.png` every 4 s and the HUD in the console every second.

## Metal processing (Energy/Industry.cs)
The same four steps for every metal: **Crush -> Smelt -> Refine -> Shape**, plus optional extras that give more metal or work faster. Electric
machines with three input and three output slots (industry key: power + recipes); the first recipe whose items are there runs (one that needs
oxygen only when the oxygen is there; a batch keeps its recipe once started). Gas comes from gas tanks on gas pipes at any side, water out of
the machine's own tank (`"water_tank": 8` units): a water bucket in its bucket slot pours in what fits and stays in the slot, and a liquid pipe or tank valve at the back tops it up; a blue bar shows how much is in it. A recipe may have
`"extras"`: what it can do without but is better with (limestone in the smelter: more iron; oxygen in the refiner: three times as fast, less power). Every furnace's and machine's window has its recipes beside it (`UI/RecipeList.cs`, made
from the recipes, nothing to write for a new machine): a click puts one batch out of the inventory in, shift all there is. The concentrator's waste rock comes out as tailings; the smelter's slag and gases simply leave. Ores are rich veins: iron ore 50 % Fe (real high-grade
hematite), copper ore 10 % Cu, gold ore 0.1 % Au (1 kg per t).
**Iron and steel**: seven recipes from ore to steel, and one ore block always comes out whole, with nothing left over:

| Steel out of one iron ore | without limestone | with limestone in the smelter |
|---|---|---|
| furnace (6 iron), anvil | 4 | |
| crusher, smelter, refiner | 9 | 12 |
| crusher, concentrator, smelter, refiner | 12 | 15 |
| crusher, concentrator, hydrogen furnace, refiner | 16 | |

The other metals go by the same steps, whole ingots out of one ore block and nothing left over (a bit kinder than the ores' real grades). The furnace takes whole ore only, the smelter crushed ore or concentrate:

| | furnace | crusher, smelter | crusher, concentrator, smelter |
|---|---|---|---|
| Copper | 1 | 2 | 3 |
| Tin | 1 | 2 | 3 |
| Lead | 1 | 2 | 3 |
| Gold | 2 | 3 | 4 |
| Zinc | | 2 | 3 (concentrate goes to the refiner) |
| Nickel | | 1 | 2 |
| Aluminium | | | 15 (electrolysis cell) |
| Titanium | | | 4 (refiner) |
| Uranium | | | 2 concentrate (centrifuges) |

* **Jaw Crusher** (490 kW, optional but more metal): an ore block -> crushed ore of the same mass (iron 16, copper 12, gold and tin 10 of 250 kg and 1 tailings),
  coal seam -> 48 coal + 1 tailings, coral (calcium carbonate) -> 6 crushed limestone. The millstone does the same with rotation.
* **Ore Concentrator** (613 kW, 2 to 8 units of water a batch, optional, the most metal): magnetic separation (4 crushed iron ore -> 3 iron
  concentrate + 1 tailings), froth flotation (4 copper -> 1 concentrate + 3 tailings), gravity separation (5 gold -> 2 gold
  concentrates of 20 kg + 3 tailings). **Tailings** (250 kg, the finely ground waste rock): the concentrator washes 7 into a block of
  sand (as real mines sell washed tailings as building sand), and sand melts into glass.
* **Smelter** (736 kW): coal is the fuel and the carbon that takes the oxygen out of the ore; crushed limestone (optional) gives more iron.
  Iron: 3 concentrate + 8 coal -> 4 pig iron, 4 crushed ore + 8 coal -> 3; a limestone with it: one more. Copper: 3 concentrate + 2 coal -> 3 blister copper; 6 crushed ore + 2 coal -> 1.
  Gold: a concentrate -> a bar; 10 crushed ore + 2 coal -> 3; 8 anode slime -> 1.
* **Refiner** (981 kW): 4 pig iron -> 3 steel ingots in 15 s as an electric arc furnace, or in 5 s
  with 1,100 mol of oxygen from its gas tanks (the basic oxygen process, when the oxygen is there); 9 iron + 1 coal -> 8 steel. Blister copper
  -> a pure copper ingot + anode slime (electrorefining; the slime holds the gold).
* **Air Separation Unit** (1.23 MW, optional): liquefies and distils air, ~38 mol (1.2 kg) of oxygen a second into gas tanks (real ~0.4 kWh
  per m^3); a 30 bar tank holds ~1,230 mol, so one is enough for a batch of steel.
* **Placing plates** (and envelope fabric; `Worlds/Sheets.cs`, PlateTest): a plate goes where you point, whatever way you look, and an outline shows the spot. On a block's face: flat against it; near an
  edge of the face: standing along that edge (sneak: flat). On a plate near its edge: the next one in line, so floors and walls grow plate by plate (sneak: standing up along that edge: walls on a floor, a
  roof on a wall, no gaps). On its middle, or where the next place is taken: over it. They are aimed at as if 3/16 thick (1/8 in fact), and the look ray no longer passes through them.
* **Plate Rolling Mill** (981 kW): 4 ingots -> a plate (steel or copper). **Rod Rolling Mill** (736 kW): an ingot -> 4 rods. Plates and
  rods are blocks you can place: a plate lies against the surface you look at (floor, wall, ceiling), a rod points the way you look.
* From one iron ore block the best way with coal gives 15 steel ingots, ~3.8 plates (a stack of 64 ore: 240 plates).
* **More metals** (ores generated in new land: tin, lead, zinc, lithium, ilmenite 10-300 blocks down in stone and deepslate, nickel deep at
  60-400, bauxite in big patches just under the soil). Same steps:
  | Metal | Ore (grade) | Concentrate (concentrator) | Then | Real-life use |
  |---|---|---|---|---|
  | Tin | tin ore, cassiterite (3 %) | gravity separation | smelter: 2 + 2 coal -> 3 tin ingots | bronze, solder, tinplate |
  | Lead + silver | lead ore, galena (6 % Pb) | froth flotation | smelter -> lead bullion; refiner -> lead ingot + silver bar | radiation shielding |
  | Zinc | zinc ore, sphalerite (8 %) | froth flotation | refiner (electrowinning): 3 -> 3 ingots | brass, galvanising steel |
  | Nickel | nickel ore, pentlandite (2 %) | froth flotation | smelter: 3 + 1 coal -> 2 nickel matte; refiner -> nickel ingot | nickel steel, stainless steel |
  | Titanium | ilmenite (9 % Ti) | magnetic separation | refiner (Kroll process, 90 s): 4 + 2 coal -> 4 ingots; coal alone cannot reduce it | aircraft and rocket parts |
  | Lithium | spodumene (3 % Li), in granite | froth flotation | electrolysis cell (molten salt): 3 -> 3 ingots of 8 kg, lighter than water | batteries |
  | Aluminium | bauxite (26 % Al) | Bayer process -> alumina + red mud (tailings) | **electrolysis cell** (3.68 MW): 5 alumina + 2 coal (the anodes) -> 15 ingots | light structures, rockets, power lines |
  Crushed ore smelts too (less metal), except titanium, lithium and aluminium. The aluminium cell's energy is shortened (real Hall-Heroult
  needs ~13 kWh a kg, about 50 times more).
* **Alloys** (smelter): bronze (7 copper + 1 tin -> 8), brass (2 copper + 1 zinc -> 3), 9 % nickel steel (10 steel + 1 nickel -> 11;
  what real tanks for liquid oxygen and LNG are made of: it stays tough at -196 C).
* **Assembler** (no power, no time: it makes a thing as soon as its parts are in): builds machines from metal parts, one product at a time.
  Its screen shows every product in a grid like a crafting table's recipe book, with a search box above it (product names) and a
  scrollbar beside it (click / drag, or the mouse wheel): click one to make it (one batch of its parts moves from your inventory into the assembler; shift + click:
  as many as you have), dimmed = parts missing, hover = what it needs and how many you have. The screen lists what the chosen one needs and
  how much of each is loaded; extractors and belts bring it only those parts. Parts it also makes: **copper coil** (6 copper rods;
  motor and generator windings), **circuit board** (a copper rod, a gold bar, a silver bar), **bearing** (2 bronze rods). Every machine has a
  recipe of real parts (coils in motors and generators, bearings in what turns, a circuit board in what is electric; lithium, copper
  and carbon in batteries, aluminium blades on wind turbines, titanium for the 200 bar bottle, nickel electrodes in the electrolyzer, copper busbars in the
  electrolysis cell), the rest steel plates and rods up to the machine's mass (never less: no recipe makes mass); cables and pipes several
  at a time. 196 recipes: every machine, vehicle and ship part. (In survival it is what builds the machines; houses and furniture are made by hand at the workbench.)
* **Uses**: plates (1/16 block of metal) of aluminium 169 kg, titanium 282 kg, steel 491 kg, nickel steel 494 kg, brass 522 kg, bronze 547 kg,
  copper 560 kg, lead 709 kg; rods of aluminium, titanium, steel, copper, bronze, brass. **Aluminium cable**: same current as copper, 1.6
  times the loss, a third of the mass (4 kg a block; real overhead lines are aluminium for that reason).
* The simple furnace still works the old way, with realistic losses: an iron ore block -> 6 wrought iron ingots (a bloomery keeps ~40 %
  of the iron; it takes no crushed ore or concentrate, those are for the smelter), 5 sand -> 3
  glass, 6 cobblestone -> 5 stone; each block of copper, tin and lead ore -> an ingot, of gold ore -> 2.
* Extractors and belts: an extractor takes the first item the block in front (or the machine at the end of its belt line) can use; a
  machine with several input slots keeps one slot per kind of item, so one ingredient cannot fill them all, and is stocked with only a
  few batches of each (4 x the most one recipe takes; by hand a whole stack), so items spread over a row of machines instead of the first
  one taking a stack. Right click an extractor holding an item: it moves only that item (empty hand: any item again; sneak + right click
  places blocks against it). Right click one that moves any item with an empty hand: how many of each item it **leaves in its source**
  (0 / 8 / 16 / 32): in a row of chests joined by extractors, each chest keeps some for the machine beside it and passes only the surplus on;
  then how many of each item it **fills its destination up to** (64 / 256 / 1024; the chest in front, or the one at the end of its belt): a
  long supply line goes on past a big chest instead of filling it first. Of two extractors at the same chest the one set to an item goes
  first: one that moves anything leaves it that item while there is room where it goes. So a row of chests joined by extractors **sorts**:
  beside each chest one set to a thing, and what none of them takes ends in the last chest.
* `--demosteel NAME [--demosecs S]` (no window) builds an automatic steel works: an ore chest -> jaw crusher -> ore concentrator (water
  from a basin a spring keeps full; its tailings go to a chest through an extractor set to tailings) -> smelter (coal from a chest, limestone from a second crusher grinding coral) -> refiner (oxygen tanks
  filled by an air separation unit) -> plate mill -> a chest of steel plates; coal generators under the floor. It runs 420 s before saving
  (7 plates by then).
* `--demometals NAME [--demosecs S]` (no window, default 600 s) builds a **metal works**: one line for every metal (iron -> steel plates
  and rods, copper (its anode slime -> gold), gold, tin, aluminium, lead -> lead + silver, zinc, nickel, lithium, titanium), each sized from the
  recipe times so every stage keeps up with the one before it: one jaw crusher sets the pace, e.g. iron 1 crusher : 11 concentrators :
  10 smelters : 7 arc-furnace refiners : 4 rolling mills for plates + 1 for rods; aluminium 1 : 10 : 12 electrolysis cells, copper 1 : 8 : 2 smelters : 8 refiners. Stages hand on through
  rows of chests joined by extractors (leaving 8 in each chest for the machine beside it, pushing toward the stage they feed), concentrators
  share a water pipe down to a spring-fed cell and put tailings in a chest on top, coal / limestone come from chests on top, coal
  generators under each line. In 20 minutes it makes ~210 steel plates and 670 rods, ~310 gold, ~210 tin, ~210 aluminium, ~200 zinc, ~170 lead, ~140 lithium, ~120 copper, ~100 nickel and ~60 titanium ingots.
* `--demoingots NAME` (no window, some 3 minutes) builds the ready-made world **Ore to Ingots**: ten kinds of ore into one start chest, a row of chests
  that sorts them to ten lines (each with as many machines at x4 as its pace takes, coal and limestone brought to them, seven reactors), and
  small stations for plain iron, bronze, brass and nickel steel. Two stacks of every ore go through first; what the second gave, and how long
  it took, is on the lines' signs and in the report (also how long one machine of each kind would take). `CP_ALONE=iron_ore,...`: those alone as well;
  `CP_WHERE=iron_ore`: where what is left of it is; `CP_NET=x,y,z;...`: what is at those cells.
* `--demoaddgas NAME [--demosecs S]` (no window, default 2400 s) adds a gas yard to a metal works world, south of the factory (a door in
  its south wall): three big gas tanks (4 x 6 x 4 inside, 96 m^3) filled with **air** (6 gas compressors taking in the open air), **oxygen**
  (2 vacuum pumps empty it first, since a tank closes full of air, then 6 air separation units) and **hydrogen** (2 vacuum pumps, then 14
  electrolyzers on a spring-fed water pipe). Sets the planet's air to Earth. In 40 minutes: 2.3 t of air at 20 bar, 2.65 t of oxygen and
  166 kg of hydrogen at 21 bar. The world is added to and saved in place.
* **Coal and limestone supply** (built by `--demometals`, added to a saved one by `--demoaddcoal NAME [--demosecs S]`, default 900 s): a
  station at the walkway's east end, flush with the floor (a chest of coal ore -> jaw crusher, 48 coal a block, tailings into a chest on
  top; a chest of coral -> jaw crusher -> crushed limestone), a row of chests joined by extractors under the walkway, and for every machine
  row that takes coal or limestone from chests on top (iron smelters, copper, tin, lead, nickel smelters, aluminium cells,
  titanium refiners) a branch: an extractor (coal, limestone or both, filling up to 256 at the row), a belt up out of the floor in the gap
  west of the line, a lift into the top chests, extractors between them (each filled up to 64). When everything is full it backs up and
  the crushers wait; a chest of coal ore runs it ~9 hours. The add-on also tops every coal generator up to 64 coal.
* **Coal generators** get a power station's energy out of coal: 25 kg x 24 MJ/kg x 35 % = 17,100 E a coal (856 s at 245 kW; it was the
  furnace's 40 s = 800 E), so the generator floors under the metal works last about a day of running on 64 coal each.
* `--demoaddhall NAME [--demosecs S]` (no window, default 1800 s) adds an **assembly hall** to a metal works world, south of the factory's
  east end: conveyor belts (270) bring it the steel plates and rods, copper (+ the anode slime's gold), gold and silver from the lines'
  product chests (an extractor with its own coal generator at each); in the hall a row of chests joined by extractors feeds, in the order
  parts are made, a rolling mill (copper rods) and assemblers for copper coils, circuit boards, extractors, ore concentrators, smelters, gas
  tanks and tank walls. Parts go back into the row for the machines further on; finished things stay in each machine's own chest
  (a full chest stops only that machine); what no machine took ends in the last 12 chests. In 30 minutes: 38 extractors, 20 ore
  concentrators, 12 smelters, 34 gas tanks, 51 tank walls.

## Electric machines, lamps, solar (Energy/Electric.cs)
* **Electric Lamp** (6.13 kW): lights up when powered and gives **block light** around it (level 9 at the lamp, one less per block,
  separate from sky light so it shows at night; Rendering/Chunks/Mesher.cs block light, packed into the top 4 bits of the vertex sky
  word, `lamp` term in common.glsl). Right click: AUTO (lit at night only, like a street light) / ON / OFF. No power: dark.
* **Electric Furnace** (147 kW while working): smelts the furnace recipes without fuel, twice as fast; slower if the grid is short.
* **Electric Motor**: the reverse of a generator: up to 368 kW in, 90 % out as rotation at its front (a shaft line, generators or other
  rotation machines). Right click: 100 % / 50 % / 25 % / OFF.
* **Solar Panels**: small (1 block, 36.8 kW), medium (2 x 2, 172 kW), large (3 x 3, 441 kW) in full sun straight on. Output = that x the
  share of sunlight falling straight on the panel (cos of the angle) with a fade near the horizon; nothing at night. Right click: FIXED (flat) /
  1-AXIS (turns about its north-south axis to follow the sun east to west, 2 % for its motor) / 2-AXIS (also tilts north-south, so it
  faces the sun straight on, 4 %). Tilting stops where the panel's corners would touch the ground (a big panel on its short post tilts
  less). 1-axis more than doubles the output at a low sun in the east or west; 2-axis also wins when the sun stays to the north or south
  (another x2.4 in the self-test). Every part of a big panel joins cables, so panels side by
  side form one array; the HUD works on any part.
* **Shade**: every 2 s a panel traces 3 rays (across its surface) toward the sun: through blocks nearby (opaque blocks and leaves block it,
  glass and water do not) and over the terrain further out, up to ~420 blocks, also in unloaded land (mountains, valleys). A shaded part
  still gets 12 % (sky light); the HUD says IN SHADE / PARTLY SHADED. At a low sun even a tree 40 blocks away or a lamp post shades.
* `--demoelectric NAME [--demosecs S]` (no window) builds a world at sunset: a solar farm on a deck 10 up, clear of hills and trees (fixed and tracking panels of all sizes) into a
  battery bank with 2 coal generators as night backup, a street of lamps on AUTO, 2 electric furnaces smelting iron ore, and a motor
  turning a shaft line into a generator.

## Wind, shafts, generators, coal
Rotation is its own network (Energy/Kinetics.cs), turned into energy by a generator:
* **Wind** is one for the whole world: a speed (0..16 m/s, about 8 on average, gusting) and a direction it comes from, in compass terms of
  the block grid (north = -z), turning slowly (a full turn in about 2.3 hours). It is saved with the world (`wind_clock` in world.json).
  Looking at a turbine shows it: "WIND 9.5 M/S FROM NW, 71% INTO THE FRONT" (or FROM BEHIND).
  Tests and benches can set it to stay (`Kinetics.SetWind`; kept with the world as `wind_set`).
* **Wind Turbines** (small 5, medium 7, large 11 blocks across): a hub block; its blades turn in front of it and need a free
  diameter x diameter area there (air or plants), else it stops (HUD: BLOCKED). What it makes depends on:
  * the wind along its axis: v = wind speed x |cos(angle between the wind and the way the blades face)|; wind from the side gives
    nothing (it does not turn at all). Wind from the front turns it one way, from behind the other way (same power). Two turbines
    back to back on one shaft line both push the same way; every part of a line is drawn turning the same way;
  * height: the wind is x0.8 at sea level up to x1.26 at 60 blocks above it;
  * size: at 10 m/s straight in, small 10, medium 20, large 589 kW (the swept area); power grows with v^3 (half the wind = an eighth
    of the power), at most 1.5 x that, nothing below 2.5 m/s. Bigger blades turn slower.
  Rotation comes out of its back only (shafts on its sides or top do nothing). Place it on the end of a shaft (blades toward you).
* **Shaft**: a rod carrying rotation along its axis (placed along your look), drawn turning. Ends join the next shaft, a turbine's back
  or a generator. Looking at one that no turbine drives says NOT DRIVEN.
* **Generator**: the shaft runs through it (either end); it takes up to 368 kW of rotation and gives 90 % of it to the cable network.
  Several turbines on one shaft line add up; several generators on it share (a large turbine needs two). Load slows the rotor (it turns
  fastest with nothing to drive).
* **Coal Generator**: right click opens a window with a fuel slot (coal 856 s, planks 321 s...: 21.4 x their furnace time, a power station's 35 % of the fuel's energy). 245 kW while burning, and it burns only
  when its network needs energy or a battery has room, so no fuel is wasted: one coal = 800 E. Its front glows while it burns.
* All parts of a rotation network share one angle and speed (block entity numbers `angle`, `speed`, updated 10 times a second); the
  renderer turns the moving parts every frame from them (Rendering/MovingParts.cs: blocks with `moving_parts` within 96 blocks, built on
  the CPU, drawn with the terrain pipeline). Any block can have moving parts (see the AssetEditor README, `moving_parts`).
* `--demowind NAME [--demosecs S]` (no window) builds a saved world with a wind farm (turbines on 14-block towers: large, medium and small
  facing north, small ones facing east, south and west, each with a shaft and generator, cables down to 3 batteries and an oxygen
  generator) and a coal plant (coal generator with 16 coal charging a battery), run for S s (60). The wind starts from about WNW.

## Farming (water really used)
Water goes soil -> plant -> air; nothing is created or lost (Blocks/Behaviors/FarmingBehaviors.cs).
* **Wooden Hoe** (right click): tills dirt or grass (air above) into **Farmland**.
* **Farmland** holds water (`moisture` 0..8 units, darker when wet). Every 8-14 s, if not full, it takes 1 unit from the nearest water
  within 4 blocks sideways (its own row or one below), so that water's level really drops. Dry farmland without a crop turns back to dirt.
* **Crops** (Wheat Seeds, Carrot, Potato, Beetroot Seeds plant onto farmland only): every 25-45 s a growing crop drinks 1 unit from its
  farmland and grows a stage; that water goes to the water cycle's reservoir (the plant gives it off). On dry farmland a crop pauses,
  wilts back a stage after 3 dry checks; a seed (first stage) lies dormant 3 times as long, then dries up into a dead bush. Ripe crops
  use no water.
  They need air (a tenth of a bar), 0 to 46 C, and the open sky or a lamp (`Plants` in `Energy/Fire.cs`): without them a crop waits as it is and says what it lacks.
* Breaking a ripe crop drops its harvest (wheat + 0-3 seeds, 2-4 carrots / potatoes, beetroot + 1-3 seeds) on the ground, an unripe
  one gives its seed back. Wheat needs 7 units (about one water block) per plant per harvest, so a farm needs a real supply: a lake or
  river nearby, a spring feeding an irrigation channel, or a pump. An overflowing channel washes crops away.
* Farm blocks tick only in loaded chunks (like machines).
* **Tick speed** (options, GAME: FARMS GROW, x1 .. x50): how much faster farm blocks tick: soil soaking up water, crops growing
  and wilting. The water per stage stays the same, only time runs faster. Farm changes re-mesh in the background (no main-thread stalls).
* `--demofarm NAME [--demosecs S]` (no window) builds a saved world with three farms: A irrigated (a spring feeding a glass-covered channel),
  B the same crops with no water (half grown, wilting), C wheat around a pond with no supply (the pond sinks as they drink).

## Deliberately left out (as requested)
* Touch controls (this is a desktop build). Mouse capture uses native cursor grabbing, so the "drag to look" fallback is gone.

## Renderer (Vulkan)
* Window/input: OpenTK (GLFW, no GL context). Rendering: Vulkan via Silk.NET. The GLSL is compiled to SPIR-V at startup with shaderc and
  cached in `%APPDATA%/CubePlanet/vkcache` (plus a Vulkan pipeline cache), so only the first start compiles anything.
* Reverse-Z depth (D32 float, infinite far plane): no z-fighting at planet scale.
* All per-frame values sit in one uniform buffer; per-draw values are push constants. Chunk meshes live in pooled 64 MB GPU blocks
  (no per-chunk allocations), uploaded through a staging ring, freed once the GPU is done with them. All LOD patches share one index buffer.
* Chunk vertices are packed into 16 bytes (was 40) and use 16-bit indices when possible: about 2.5x less mesh memory and upload bandwidth.
* Same view, same settings as the old OpenGL build on an RX 5700 XT: 102 FPS (OpenGL) vs 273 FPS (Vulkan).

## Frame rate (2026-12-02)
Measured with `--bench N [--world NAME] --novsync`, which now also prints the GPU time of every part of the frame (Vulkan timestamp
queries, Rendering/Vulkan/GpuTimer.cs: shadows, terrain, LOD + sky + entities, water + glass, clouds, bloom, composite, UI), the CPU phases
and how many terrain triangles were drawn. With render distance 12, 8x MSAA and every effect on (RX 5700 XT, 1280 x 720) the frame was
GPU-bound on terrain geometry (tens of millions of vertices; resolution made no difference):

| | before | after |
|---|---|---|
| fresh world | 225 FPS | 410 FPS |
| Steel Demo 2 | 298 FPS | 386 FPS |
| flying 40 blocks/s | 206 FPS | 311 FPS |

* **Faces turned away** (setting "Skip faces turned away"): each chunk's opaque faces are stored by direction (+y, +x, +z, -y, -x, -z);
  groups that cannot face the camera (it is behind the plane of the chunk's farthest face in that direction, with room for the planet's
  curvature) are not drawn, and visible neighbouring groups draw as one range (ChunkMeshes.DrawFacing). ~37% of the triangles in view.
* **Unlit caves** ("Hide unlit caves far away"): 63% of all block faces get no sky or block light at all (deep in caves; light reaches 15
  blocks into any opening). They are stored in their own groups and not drawn for chunks farther than 64 blocks while the camera has open
  sky above it; shadow maps leave them out too. Underground or under a roof everything is drawn. A very long straight tunnel seen from far
  away could show sky at its dark end. Together with the facing groups, 26% of the triangles in view are drawn.
* **Plants** have their own group: "Plant distance" draws them only that close (off by default: 160 blocks gives ~3%).
* **Coarse far terrain** ("Coarse terrain beyond", default 160 blocks, 0 = off): every chunk also gets a second mesh built from 2x2x2
  block cells (a cell is solid if any block in it is; the top half's block gives the texture; light from the brightest of the fine
  cells beside each face). Chunks farther than the setting draw it instead: ~1/3 fewer triangles drawn, terrain GPU time 1.38 -> 1.10 ms.
  Fresh world 392 -> 433 FPS with it, looking out from 60 blocks up 259 -> 312 FPS. Far silhouettes can be up to one block taller; it
  never opens holes (cells along chunk borders show a face if any of the real blocks next to it is open). Meshing takes ~10% longer.
* **Many animals** (`--bench 10 --benchentities N`: N land animals within 70 blocks, most in view): 0 / 100 / 500 / 1000 / 2000 / 3000
  animals give 399 / 395 / 309 / 203 / 107 / 75 FPS (before: 398 / 318 / 59 / 10 / - / 3). Entity collision maps the box's centre onto
  the curved block grid once per move and linearises around it (the self-test checks it against the exact test on 4000 boxes), reading
  each block near the box once instead of ~200 exact lookups (70 -> 8 us per animal tick); animal models skip faces turned away, are
  written straight in the GPU vertex format, and draw in batches (past ~750 animals in view the rest used to be left out).
* **Many dropped items** (`--benchitems N`: N stacks of different items lying within 70 blocks): 300 / 1000 / 3000 / 10000 stacks give
  393 / 391 / 331 / 153 FPS (before: 386 / 370 / 203 / 64, with 53 ms stutters from merging). Merging compares only pairs where a stack
  moved, is new or changed (nothing when everything lies still); resting items look for water 4 times a second and set up no collision
  grid; stacks farther than 24 blocks draw as one copy instead of up to five.
* The facing and dark groups are only an index order inside each mesh: `--meshhash` prints TRIHASH (the set of triangles in any order), unchanged by them.
* Biggest setting costs that remain: 8x MSAA (~0.8 ms; 4x ~0.3 ms), render distance, shadows and clouds (~0.3 ms each).

## Graphics settings (options, VIDEO)
**Render resolution** (30-100 %, changes live): the 3D world is drawn at a fraction of the window size and upscaled with light sharpening,
the HUD and menus stay at full resolution. This is the biggest single win on weak / integrated graphics, where the cost scales with pixels.
**First start on integrated graphics** (school / office PCs, laptops) automatically picks the LOW preset at 75 % resolution and render
distance 6, and says so on screen; everything can be changed afterwards.
QUALITY: LOW / MID / HIGH / ULTRA (or mix your own; then none is lit). Every feature can be switched off for slower PCs:
* **Shadows** off / near / medium / far: 1-3 shadow cascades. Near = 112 blocks around you, medium covers the whole chunk range,
  far (1800 blocks) lets distant mountains cast shadows on the LOD terrain. Cascades are cached and only redrawn when needed.
* **Ambient occlusion**: darkens block corners and crevices (computed in the mesher; toggling re-meshes the world in the background).
* **Anisotropic filtering**: sharp block textures at grazing angles.
* **Bloom**: glow around the sun, lava, magma and sea lanterns (HDR scene target + 6-level blur chain).
* **God rays**: light shafts around the sun through gaps in clouds / trees.
* **Water reflections (SSR)**: water reflects the terrain using the previous frame (falls back to the sky reflection).
* **Clouds** off / low / high / ultra (24 / 40 / 64 raymarch steps): volumetric cumulus rendered at half resolution in their own pass.
  A 128^3 Perlin-Worley + Worley noise volume (built on first start, cached as `vkcache/cloudnoise_v1.bin`) gives the shapes;
  a large-scale weather pattern at two non-matching scales decides where clouds form, so the sky doesn't repeat. Flat bases, rounded
  towering tops, wispy undersides, light marched toward the sun (Beer + powder + forward scattering), shadows on the ground. They stop
  at terrain (scene distance buffer), and bloom and god rays respect cloud cover, so sun rays shine through the gaps. Cost on an RX 5700 XT
  looking at a cloudy sky: 273 FPS off, 213 low, 201 high, 190 ultra.
* **FXAA**: cheap edge smoothing. **MSAA** 0/2/4/8x (applies on restart; `--msaa N` overrides it).
Measured on an RX 5700 XT at render distance 12: LOW 373 FPS, MEDIUM 334, HIGH 310, ULTRA 253.

## Distant terrain (LOD)
LOD patches are built on thread-pool threads; until a patch is ready its parent patch is drawn, so turning around no longer freezes
(worst frame after a 180 degree turn on a radius-70,000 planet: 224 ms before, 6 ms now). The LOD terrain sits behind the voxel terrain
through a small proportional depth offset in the vertex shader (the slope-scaled depth bias used before pushed steep patch skirts and horizon
patches to the far plane, where the sky was drawn over them: the white seam lines on big planets). The LOD sea keeps real skirts too.

Since 2026-12-21: the finest level of the quadtree follows the planet's size (`World.MAXL`, 8 to 12: cells of some 14 m near the ground; it was 8 everywhere, 115 m cells on a 300 km
Earth, 33 m on the Moon); each level finer costs some 3.5 % of the frame near the ground (Earth over a forest 99 -> 88 FPS at the most detail). GRAPHICS: "Fine distant terrain near the ground" (`lodnear`, on; off on weak graphics at the first start) turns it back to level 8 at most; rivers and forests stay. Patches wholly within the near land the
shader leaves to the chunks are not made. Rivers narrower than a cell colour it as far as they are water (`Rivers.Half`), and forests raise it by their trees' height and colour it with
their leaves as far as they cover it (`LodTerrain.Canopy`, the chances and kinds of `Features.PlantAt`): the forest no longer ends in a cliff where the chunks end.
Under pressure and temperature a line gives the air gas by gas, the most first: its share by volume and, in a room, its mass there, outside its mass in a cubic metre. The map's air box
gives each gas's mass in the whole atmosphere (Earth's 5.3e18 kg).

## Command line
`--radius N --seed N`, `--msaa 0|2|4|8`, `--novsync`, and for testing: `--bench SECONDS` (starts immediately with a fixed free camera,
ignores input, prints FPS + chunk pipeline timings, does not save settings), `--shot file.png`, `--set name=value` (any settings field,
this run only, e.g. `--set ssr=0`), `--hour H --yaw DEG --pitch DEG --up N` (bench camera), `--turnat S` (turn 180 degrees after S seconds and report the worst frame), `--syncmesh` (mesh on the main thread, for debugging).
`--assets DIR` loads the asset files from another folder (e.g. an editor export). `--world NAME` plays a saved world right away (or creates it with `--radius` / `--seed`); with `--bench` it is loaded read-only (`--benchsave` saves it when the run ends). `--startshot file.png` saves a picture of the start screen and quits.
`--selftest` (no window): rule checks (slab collision, the player landing on a slab, raycast / selection boxes, placing next to a slab, box meshing, doors as multiblocks, facing of stairs / beds / furnaces, moving items in a chest window, furnace smelting, state surviving chunk regeneration, water level as state, save -> clear -> load giving identical chunks, state words and block entities); exit code 1 on failure. `--showcase` (with `--bench`): places a row of example blocks in front of the camera; `--showui inventory|chest|furnace` opens a window over it.
`--genprofile [--radius N] [--seed N]` (no window): generates and meshes the ~3000 chunks around spawn on one thread and prints the
time of every phase. Measured (2026-11-27, before -> after the speed-ups, same world and the same meshes): generation 1.48 -> 0.71 ms a
chunk (shared cave-water columns, a faster Perlin noise with identical values, a tighter block loop), meshing 3.05 -> 1.87 ms (a cached
1-block border, buried cells skipped, faces written straight into the vertex lists, skylight copied row by row and seeded only where it can
spread), hot code compiled fully optimised from the start; first load in the game 3.5-3.9 s -> 2.3-2.7 s. `--benchmachines` (no window): builds 64 / 256 / 1024 small factories (generator, cables, battery, furnace, lamp, conveyor line, pump) and
times the machine tick (10 a second): 704 machines 0.46 ms, 2,816 machines 1.4 ms, 11,264 machines 6.1 ms (it was 1.8 / 8 / 29 ms). Power networks
are kept between ticks and rebuilt only after a grid block, transformer, anchor, machine or wire changes; each tick the machines plan (one
thread, fixed order: plans touch the world), every network's shares, cable routing (a max-flow graph built once per network) and losses are
worked out on all cores (from 128 networks up), then the machines settle (one thread); definition numbers (power, light level, speed) are
read from the JSON once. The bench prints the time of each part and phase; SERIAL=1 runs the solve phase on one thread to compare.
In the window the energy step is spread over the frames until the next one is due (`EnergyNet.Start` / `Advance` / `Finish`): the machines plan a few at a time, the routing runs on another core (it touches nothing of
the world), then the machines get their share a few at a time. Capacities are counted per second, whatever a step's length: so they stay the same from step to step and the last routing is the start of the next one. In
"Space Program" (1,000 machines, 600 MW) every tenth of a second one frame had taken 25 ms among frames of 5: 160 FPS, 1 frame in 20 over 20 ms; now 192 FPS, 999 of 1,000 frames under 10 ms. What changes by itself farther than
48 m off (water, lamps) is meshed again at most four times a second, a block with opaque ones on all sides not at all; an autosave packs and writes its text on its own thread (72 -> 11 ms of the game's).
In the max-flow graph, blocks that pass any amount and touch (machines, generators) are merged into one node, so only cables, wires and
transformers are routed through: the metal works (3,766 block entities, ~3,600 coal generators under its floors) went from 12.9 ms a tick
(10.8 ms of it routing 400 generators per line one path at a time) to ~4 ms. Extractors cache which machine takes which item, and fire
checks for the air once a second. `--benchworld NAME [--benchticks N]` (no window) loads a saved world and prints its tick, the parts and
the machine types that cost most. Gas pipes: each connected network is searched once for every machine on it (its pipes as a tree, the stores at its ends;
a machine's paths to the stores, the pipes it claims, come from the tree), and searched again only when a block, what a pipe carries
(for that gas) or a big gas tank changes, or every 1-2 game seconds (staggered); a path's claim is refreshed every few seconds. `--benchgas
[N]` (no window): N gas compressors on one manifold into a big gas tank: 80 of them went from 13 ms a tick (spikes over 20 ms) to 1.7 ms.
Belt lines remember where they end until a block changes; "does one more fit" no longer copies the inventory.
`--meshhash` (no window):
one hash over every mesh around spawn; `checks/check.ps1` compares it with `checks/meshhash.txt` like the world fingerprints.

`--benchedits` (with `--bench`, opens a window): after 8 s it digs / fills a block in the ground every 0.15 s and reports frame times with and
without edits; `--editsync` meshes edited chunks on the main thread (the old way) to compare. Measured (Utility Demo, RX 5700 XT, no vsync):
old worst frame 13.8 ms while editing (4.7 ms of meshing per chunk), new 7.7 ms, the same as without edits.

`--benchedit` (no window): time per block edit (setting the block + meshing the chunks it changes; the meshing now runs on the workers) and autosave time on the main thread vs in the background.
`--bench N --flyspeed V` (window): flies the free camera at V blocks/s and lists every frame over 25 ms with what it spent its time on
(chunk work, LOD uploads, shadows, scene, update, UI, end frame, GPU wait, time between frames) and the garbage collections in it.
`--benchfly` / `--benchgen` (no window): the main thread's non-drawing work while flying, block lookups in ungenerated chunks.
Smooth flight: concurrent garbage collection with sustained low latency while playing, chunk block arrays on the pinned object heap (no
copying by short collections), the game thread above normal priority and all background work (generation, meshing, LOD, scan) below it.
`--iconsheet file.png` (no window): every inventory icon in one picture, rasterized from the same faces the UI draws. Like Minecraft, no icon pictures are stored: a block item is drawn live in its slot from its 3D model (Items/ItemIcons.cs: a cached list of faces, drawn back to front with the block textures), plants as their block texture, and only items with `icon` "texture" (door, ingots...) use the item atlas (32 px).
`--fingerprint [--radius N] [--seed N] [--fprd CHUNKS]` (no window): generates every chunk around the bench spawn point (default 12 chunks) plus the core and prints a hash of the block data. `checks/check.ps1` builds, compares the hashes with `checks/fingerprint.txt` and runs the self-test; worlds saved with an older land generator must keep them.

## Cheaper clouds, rays and reflections (2026-12-19)
Near the sea the graphics card's time set the frame rate (9 ms a frame at 1920 x 1080, everything on). Looking the same, cheaper (both Vulkan and
Direct3D 11; BEST EFFECTS in the options, `fullfx`, brings the old way back):
* **Clouds**: a quarter of their half resolution pixels marched each frame, the other three looked up in the frame before's picture where that bit of
  cloud was then, within what is round them now (cloud_resolve.frag).
* **Cloud shadows**: a map of 8 km round where the sun's ray comes through the clouds, drawn every dozen frames (cloud_shadow.frag); before, every pixel
  of ground and water worked out the clouds over it.
* **God rays**: with the bloom chain's step at a quarter of the resolution instead of for every pixel. **Reflections**: 15 longer steps and the crossing
  found between two of them, instead of 28.
* **Measured** (RX 5700 XT, alone, all settings at their most): the sea 103 to about 150 FPS, World 1 154 to 236, Vehicles 278 to 334; new worlds on the 300 km
  planet, three seeds, 134 / 141 / 128 to 164 / 173 / 158, flying at 60 m/s 113 to 137. Pictures differ by 0.1 to 3 of 255 (plants swaying).
* **What is left there**: the ground, 3 to 4 of 6 ms, and that is its triangles, not its pixels (at a quarter of the pixels 2.1 of 3.0 ms). Drawing the
  nearest chunks first gained nothing.

## Smoother everywhere else (2026-12-19)

Measured at 1920x1080 and the highest settings, one run at a time (Ryzen 5 3600, RX 5700 XT):

With the clouds, rays and reflections above, the build before all of it against this one, back to back: new 300 km worlds 128 to 140 -> 172 to 188 FPS,
Orbit Demo 97 -> 158, World 1 146 -> 247, Starship Fleet 156 -> 306, Vehicles 257 -> 323, flying at 60 m/s 113 -> 155 and at 300 m/s 71 -> 132. Ring
stations seen from space, 300 to 560 FPS, are 0 to 2 % slower. (Compare builds back to back: the same build gave 561 FPS one day and 512 the next.)

* **Opening a ring station**: the first frame 0.4 s in place of 3.5 to 4.2. A vessel's sections are made on all cores, the nearest first, within
  each frame's time (`VesselMesh.SideBySide`); its shell only where something is near; its tanks, light and water are found side by side while the
  world loads (0.8 s longer on the loading screen); a hall's light check is spread over frames.
* **Flying at 300 m/s**: 60 frames over 25 ms became 1. A chunk left behind was looked through for power and rotation blocks on the main thread;
  the workers note that once (`Chunk.HasGrid`). At the edge of the view a chunk waits for the next one ahead (`ChunkMeshes.Coming`) instead of
  being meshed twice.
* **Ships breaking up**: the longest frame 130 ms in place of 270. Every changed piece's parts, drag, shell and near corners are worked out side by
  side at the start of a tick (`VesselPhysics.MakeReady`); the code of blasts and crashes is compiled while the world loads (`ReadyCode`), methods
  with loops optimised from the start (`TieredCompilationQuickJitForLoops` off).
* **Chunk meshes**: 1.45 ms in place of 2.3, the near mesh the same to the byte (`--meshhash`). Buried blocks and the sea's inside are passed over
  32 cells at a time, block light is flooded only where a light reaches the chunk, and finished meshes use their buffers again.
* **Equal faces merged far away** ("Merge equal faces far away", `mergefar`): past 128 blocks the lit faces side by side that look the same are
  drawn as one (`Mesher.Merge`), a fifth fewer triangles and 7 to 9 % more frames. `--meshhash` prints FARMESH: every face covered, once.

Tried and left out: skipping chunks hidden behind others by occlusion queries. Up to 40 % of the chunks in view were hidden, but nearly all of them
underground, where their dark faces were not drawn anyway: 2 % fewer triangles and no more frames. A larger garbage collector budget paused less
and ran slower.

## Planets that turn (2026-12-22)

Every planet and moon turns about its axis as fast as the real one would at this size (times are 1/sqrt(21.2367) of the real ones), and its day follows from that. The map (M) shows it for each:

| | Day, noon to noon | Year |
|---|---|---|
| Earth | 5.2 hours (312 min) | 1,902 hours = 365 of its days |
| Mars | 5.4 hours (322 min) | 3,579 hours = 668 of its days |
| Venus | 608 hours | 1,169 hours = 1.9 of its days |
| Moon | 155 hours | goes round Earth in 6 days |

The clock on the screen shows real hours and minutes of the day here and how long it is (`Sky.Clock`: "EARTH 2:36 OF 5:12" is noon); there are no shorter game hours. (The orbits are worked out life-size, on a clock 4.6 times as fast: `Orrery.Hours`, never shown.) The settings have a slider for the time of day and one for the **time of year** (day 1 is the northern spring's first; the hour stays). "Animal, station day (s)" there is how many seconds a day of the animals' hunger and thirst
and of the lights in ring stations takes: it has nothing to do with the sun.

Time warp makes the day pass faster, on the ground too. The ground turns under an orbit, so a ship that is to land may first wait in its orbit until the place comes round under it; the landing page says how
long. Only new worlds turn: older ones keep their day length setting. How it works: VESSELS.md section 67.

## Trips to any body of the star system (2026-12-21)

The flight computer's orbit page (and the map's FLY THERE) now offers every body of the star system: under the moons and planets it flies to
directly, "FARTHER: A TRIP OF SEVERAL FLIGHTS" lists the rest, each planet with its moons. A trip (`Vessels/TripPilot.cs`) is the flights it
takes, one after another, each flown by the autopilot for moons and planets:
* from a moon back round its planet first (from one nothing can orbit, such as Phobos: away from it);
* to the planet the body is, or goes round, if that is another one;
* to the moon, if it is one. So from the Moon to Ganymede: back round Earth, to Jupiter, to Ganymede.

What it costs: the first flight exactly as the autopilot works it out, the later ones estimated from where the bodies' orbits are on average (the
cheapest way between round orbits, a share more for what that leaves out). It only sets off with 15 % more than that in its tanks. Flown in the
self-test from an orbit round Earth: to Phobos 2,048 m/s for 1,911 said, to Ganymede 3,598 for 3,509. Between flights it waits 8 s in the orbit it
came to, then works out the next; a flight that fails stops the trip. It is saved with the world and goes on across the worlds it passes
through. **TripTest**: the Sun's system (20 planets and small bodies, 25 moons), the trip to Phobos flown, from there to the Moon worked out (3
flights), and what it says when the ship has too little.

`CP_PLAY` has two more commands: `bodies` (every body of the sky from where the camera is: how high, which way, how far from the sun, how bright),
`want=NAME` (the flight computer works out the way there).

## Parachutes (2026-12-22, VESSELS.md section 68)

Two blocks: a Drogue Parachute (12 m, brakes at high speed) and a Parachute (31 m, to land on). Put them on top of a ship; flying, O opens the drogues, O again the big ones, and the HUD says how fast it will
land. They open slowly, never pull harder than the g set, tear off when opened too fast, and do nothing without air. Right click one to let it open by itself at a height, or to pack it again after landing. The
landing autopilot uses them: a Starship then burns from 65 m/s instead of 300.

## Landing legs reach the ground (2026-12-21)

The legs came out 3 m each, the same, and the ground is made of blocks: a foot on a step of one block leaned the Starship 6 degrees, on Mars it
stood 9.4 degrees over, 0.4 from falling (its centre of mass 21.6 m over feet that stand 3.5 m from its middle: it tips over at about 10).
Now each leg reaches down to the ground under it, by up to 4 m more (`LandingLegBehavior.Level`), so it stands upright:
* measured where each foot will be when the vessel stands upright over where it comes down (measured tilted, a root 21 m under the centre of
  mass was 4.6 m beside that, over a pad's edge);
* when the legs come out, by the landing autopilot every second from 60 m down to 8 m (never once a foot could touch: a leg changed under it as it
  stood rocked it over), and by the autopilot for airless bodies once it holds still over the place;
* the vessel's lowest point is worked out again after (a leg drawn in left it where the long one had been).

Landed now: Mars 0.0 degrees (was 9.4), Titan 0.1 (6.0), the Moon 0.4, Earth's pad 0.0. The landing tests check how much farther it could lean
before it tipped over (more than 5 degrees: about 9 on all of them), not only its lean.

## No Earth numbers in the code: gravity and air from the planet (2026-12-21)

Some vessel code took Earth's gravity (9.81 m/s^2) or Earth's sea-level air (1.013 bar, 1.225 kg/m^3) for any world's, written out where it was
needed. Now every such place asks the world it is on (`VesselPhysics.SurfaceG`, `SurfaceBar`, `SurfaceDensity`, `GravityAt`, `BarAt`,
`DensityAt`):
* the landing autopilot: whether its engines made for the air can land it (twice its weight on that ground), their push, the fall it expects;
* the landing site's estimate of the way down, the launch autopilot's thrust to weight, whether rotors can lift a craft, water running into a hull.

One g and one atmosphere are still units to measure by (a ring spun to 1 g, the G readouts, engines' Isp, where water boils at 1 atm): each is
written once, `PlanetBody.G0`, `VesselPart.G0` (9.80665, Isp's own), `Atmosphere.Atm`, `Atmosphere.StdDensity`. **EarthNumbersTest** reads the
sources (beside the game, or `CP_SOURCE`) and fails on any of these numbers written anywhere else (comments and text left out).

The autopilots' tuning came from Earth too. Taken generally now, with Earth's numbers unchanged on Earth:
* the parking orbit is 6 km over the top of the air (Earth: 72 km as before; Titan 35);
* the climb's heights (`LaunchAutopilot.SameAir`) are where the air has thinned to the same share of the ground's as at the tuned heights on Earth,
  the descent's correction heights that share of the air's depth (`AirScale`), the dynamic pressures it climbs under that share of Earth's gravity;
* in thick air its vacuum engines stay off while the ones made for the air lift it twice over, and come on where they push more for what they burn;
* the landing burn keeps falling (it had come to rest in the air when its push was many times its weight, and taken standing still for landed),
  keeps leaning to stop a drift near the ground before it stands up straight; a ship with no lower stage left climbs on instead of giving up.

**AirLandingTest** (Titan: 1.45 bar, 1.17 m/s^2) lands the Starship's ship falling from 2.5 km and flies it back into an orbit over the air;
**MarsLandingTest** (thin air, 3.4 m/s^2) down from an orbit and up again, as MoonLandingTest on the Moon. The whole way down from an orbit on
Earth (`--landtest`) now ends 2.2 m from the pad's middle (4.8 before).

Not yet: under weak gravity the landing burn moves the ship little sideways (from 300 m up some 60 to 90 m on Titan, against kilometres on Earth),
and a fall from an orbit through Titan's deep air ends some 300 m short of the place; both need the descent to steer while it falls.

## Weather (2026-12-27)

`Worlds/Weather.cs`: what it is at a place and an hour follows from the planet, the place and the hour alone. Nothing is drawn by lot while one plays and nothing is saved; any hour to come can be asked for (`Weather.At(p, hours)`), so the
forecast is what will be. `--weathermap file.png` draws a planet's weather at nine hours and measures it; `WeatherTest`, `WindyPlacesTest`, `WindyBoostersTest`.
* **Latitude**: rain at the equator and round 52 degrees (some 15 % of the time), little at 26 (3 %); easterly winds near the equator, westerly ones in the middle latitudes, which carry the weather along.
* **The time of year**: the belts follow the sun (at 13 degrees north it rains 16 % of the summer, 1 % of the winter), the wind is stronger in winter (9 against 7 m/s at 51 degrees).
* **The hour**: over the tropics' land it thunders on 14 % of the afternoons and 1 % of the nights; fog on damp, calm mornings.
* **Other worlds**: dust storms on Mars, now and then round all of it; methane rain on Titan; showers under Venus's deck that dry up on the way down, and wind up there; none without air.
* **Seen**: the clouds are drawn from the same map of the whole planet (`Weather.Map`, a layer of the sky's maps; brought up to date in the background): what one sees is what falls. Rain curtains, fog and dust from afar
  (`low` in clouds.frag); drops, flakes, sand, splashes and lightning near by, not under a roof (`WeatherLook`); snow and wet ground, waves, leaves.
* **What it does** (`WeatherWork`): water for farmland under the open sky and into open tanks and pools near the player (from the water cycle's reservoir); clouds and dust take light from solar panels; turbines go by the wind where
  they stand; rain stops at anything solid or airtight, glass too, and falls through leaves (`WeatherWork.Stops`, for the soil and for the drops one sees); whatever flies, floats in the air or hangs on parachutes goes through moving air (`VesselPhysics.AirVel`). It never breaks buildings.
* **The autopilots**: they plan with the wind at each height. Falling rockets point into the air as it comes, and wait a moment over the ground till they no longer drift; boosters keep more propellant; planes land into the wind, their
  nose straightened just before the wheels touch; airships and helicopters say when it blows too hard and when it will be calmer.
* **The setting** (none, calm, normal, wild) is chosen for a new world and saved with it; worlds from before have normal weather. The map (M) shows the weather, and what comes where one is. Time warp takes the weather along, as the sun.

* **It moves** (`Weather.Turns`): the weather goes round the planet's axis with its belts of wind (30 m/s to the east in the middle latitudes, 18 m/s to the west near the equator on Earth; round Venus with its high winds),
  and the clouds' shapes with it, on the same clock, so they pass over instead of coming and going where they stand (`Sky.Gone`; `cAt` in common.glsl). By themselves they change far more slowly than they go.
* **Snow lies in layers** (`SnowCover`, `Worlds/Snow.cs`, block `snow_layer`, 1 to 8 eighths of a block): where it snows they come down one at a time, and over 1 C they go one at a time, faster the warmer it is. How deep it lies
  follows from the place and the hour alone (what fell in the 20 hours of play before, less what melted and settled; `Climate.Place` and `Climate.Then` give how warm it was then, the same as the gauge shows now), so land one comes to
  has its snow, and only chunks that are saved anyway keep how deep it was. What one clears stays clear until more falls. It lies on whole blocks and leaves under the open sky, not on water, plants or lamps nor under
  ships; what walks sinks in by a layer, legs and wheels press through to the ground. No block is whitened: only layers are white. Land too far away to have blocks is white by the same rule, coarser (`SnowCover.Far`, the weather map's alpha). Rain or snow goes by the real ground's height now: a mountain
  was asked about the inside of itself, 55 C, and got rain on its snow.
* **Waves feel the bottom** (`wave.glsl`, `shoal`): over so much water they are at most .39 of its depth high and deep, so in a strong wind no trough bares the ground at a flat beach. A chunk's water carries its depth at each corner
  (`Mesher.Deep`), the far sea has it from the ground under it.
* **What asks for the weather asks for no lakes**: `Climate.At(..., water: false)`. The lightning looked at nine places every 2.7 s, and each had all the water of its land worked out: the game stood still for an eighth of a second.

* **The wind to come** (`WeatherWork.Mean(p, ahead)`): a way down takes minutes, so landings are worked out with the wind as it will be there by then; airships look at it all the way before they say yes. A burn in the air stops
  once the touchdown gets no nearer. Landing legs feel for the ground under all of each foot, not its middle only. Tests make all the wind so many times stronger (`Weather.Test`), so that calm places stay calm.

## Haze that has no edge (2026-12-27)

Heavy air (over one bar) and the tar in Titan's air are one haze that thins out with height (`thick`, `thickSky`, `colm` in common.glsl; `Clouds.Sky3.Haze`, `Clouds.Uniforms`), added up along each line of sight round the planet's
curve. The ground, the clouds, the sky and the planet's edge from space all go by it, with clouds or without; there is no height at which it begins or ends. The sky is as bright as Earth's under a bar of air or more
(`Atmosphere.SkyAir`). Before, Titan's haze was a shell 12 km up, and over Venus's clouds all haze was left out: a bare ball with a ring round it when the clouds were set to off.

## Clouds in layers, from each world's own air (2026-12-27)

`Rendering/Effects/Clouds.cs` works them out from the planet's pressure, warmth, gravity, seas and turning, `CloudsTest`:
* **Three kinds, one over the other**: heaps from where rising air condenses (on Earth some 1.3 km, not all at one height nor equally tall), fields of small flakes (some 5 km), veils of ice (some 10 km).
* **Venus**: one closed yellow deck with bands, its top where the air is as heavy as Earth's, under it dim; the Cloud Base floats just over it. **Titan**: orange haze, a few methane clouds.
  **Mars**: thin veils only. **No air**: none. More sea: more clouds and lower ones. Each planet's seed gives its own pattern.
* **None vanish with height**: what is near is marched, what is far is looked up once (or five times along the layer), and the two pass into each other by how far off the cloud is. Before, far ones were cut
  at 20 km unless one was 8 to 12 km over the layer, so they went and came back on the way up.
* **Heavy air hides what is far** (`thick` in common.glsl): by all the air between the eye and the place, not by that at the eye. From 38 km over Venus its ground is not seen; before, it was as sharp as on the Moon.
  A closed deck has its own drawing (`deck` in clouds.frag), near and far lit by one rule; the glow round the planet and thin clouds start from the deck's top. Clouds are kept multiplied by how much they
  hide, so their edges have no dark outline.
* **Dry worlds with air (Mars)**: the wind has carried the iron dust into some regions and swept others down to dark basalt sand (PlanetTerrain, `swept`); heights are as they were. How much a low sun reddens, the glow
  round the planet and its aurora follow how much air there is (`much` in Orrery.Uniforms: Mars a sixth of Earth); before, Mars shone at its edge like Earth and its evenings were blood red.
* **Down in a deep sea** the floor is drawn (`LodTerrain.Eye`): pieces of the far ground were looked for only near the sea's level, so a floor 4 km down was left out and the far side of the planet showed.

## Leaves no longer cost what they hide, cheaper clouds (2026-12-21)

On Earth's ground the graphics card's time sets the frame rate, and most of it is the ground's pixels. The shader for the ground throws away
the see-through pixels of leaves (and the dry cells of a boat's hold), and a shader that can do that is worked out for every pixel before the card
knows whether something nearer hides it: a forest was shaded many times over. Now (Vulkan and Direct3D 11, `Renderer.CutMode`):
* Faces with see-through pixels (leaves, `BlockTables.CUTC`) are kept apart from the solid faces in their chunk's mesh (with the box models).
* First the leaves' depth alone (a small shader that only throws away their see-through pixels), then the solid faces by a shader that throws
  nothing away, so the card skips every hidden pixel before shading it, then the leaves' colour only where they are what is seen (equal depth).
* Far away, leaves are still merged into larger faces, among themselves (`--meshhash`: the same triangles near, every far face covered once).
* **Clouds** (when "Full quality clouds" is off): the quarter of their pixels marched each frame takes half the steps, offset anew each time, and is
  averaged with what it was the time before, so the same as before at 0.6 ms in place of 1.0.
* **Measured** (RX 5700 XT, 1920 x 1080, a new 300 km Earth world, the build before back to back): see the table below. Pictures of forest near and
  far, both renderers, differ only by the leaves swaying.

| settings | before | now | ground | clouds |
|---|---|---|---|---|
| highest, full quality clouds, MSAA 8, 110 degrees | 90 FPS | 104 FPS | 6.1 -> 4.8 ms | 2.1 ms (as before) |
| the same, full quality clouds off | 109 FPS | 127 FPS | 5.6 -> 4.8 ms | 1.0 -> 0.6 ms |
| near-identical look (one-sided faces, MSAA 2, plants to 96 m) | 204 FPS | 257 FPS | 2.1 -> 1.6 ms | 1.0 -> 0.6 ms |

Tried and left out: merging equal faces near the camera too (5 % more frames at most, with the risk of seams), and drawing the nearest chunks first
(no change once the hidden pixels are skipped).

## The kinds of stars (2026-12-23)
`Worlds/Star.cs`, `Universe.Rules` 2 (new worlds; "stars" in world.json, none written: the stars of before, 0.12 to 4 Suns, all burning). A star is drawn as two numbers: the mass it was born with (Kroupa's
count of how many are how heavy, 0.013 to 150 Suns) and its age (0 to 10 billion years). What it is now follows from how long such a star burns, so there are as many of each as there really are:

| Kind | Of all stars | Radius (Suns) | |
|---|---|---|---|
| Red dwarfs | 66 % | 0.13 to 0.66 | |
| Brown dwarfs | 18 % | 0.1 | too light to burn, they only cool |
| Orange, yellow, white, blue ones | 10 % | 0.6 to 17 | blue ones over 25,000 K: 1 in 290,000 |
| White dwarfs | 4.8 % | 0.005 to 0.014 | born with 1 to 8 Suns, dead |
| Giants | 0.23 % | up to some 320 | the last tenth of a life |
| Neutron stars, pulsars | 0.4 %; 1 in 78,000 | 12 km | a young one sweeps two beams round (drawn slower than it is) |
| Black holes | 0.13 % | 2.95 km a Sun | one in eight has a disc of gas |
| Supergiants | 1 in 1.6 million | up to 1,700 | |

* **Their planets** (`Universe.FamilyOf`) are made as they were when the star was young, then a giant swallows those near it and roasts the rest, a white dwarf's go outward and freeze, and nothing stays round one
  that exploded but what a few made anew. Life only by stars that burn.
* **The middle** ("middle" as a star's number): a black hole of 2.5 to 40 million Suns, 26,000 light years from star 0. Big enough that a ship goes round it in hours; a small one would take it round a
  hundred times a second (a ship is set down farther off there, the free camera near).
* **A black hole is drawn** (sky.frag, `hole`) by following each pixel's light back through bent space (Schwarzschild): 2 / b far out, step by step within 24 of its radii. Its disc, 3 to 16 radii, is brighter
  and bluer where it comes towards one. Ships and near planets are not bent.
* **FIND STARS** on the map (`UI/StarFinder.cs`): kinds to switch on (black holes among them), a slider for the width with two ends (7 km to 2,500 Suns, by the logarithm), the nearest, biggest or smallest
  first; the list can be clicked, on the map those found shine and the others fade. Looked for on all cores but two (`Universe.Search`: the nearest up to 600 light years off, or 1,500 till there is one;
  the biggest and smallest within 500).
* `--starcount U N` counts the kinds; `--starsnear U:S`. `--hunt U N`: of the first N stars those with the most worlds to live on, giants with the most living moons, the closest orbits. Tests: StarKindsTest, TeleportTest.
* Not yet: double stars, planets without a star, black holes that bend what is near them, X-rays from a disc.

## Planets from their values (2026-12-19)

Worlds are made by a generator that knows nothing of Earth: it is given what a planet is, works out what follows, and makes the ground of it
(`Worlds/PlanetDef.cs`, `Generation/PlanetTerrain.cs`, `Plates.cs`, `Rivers.cs`). Worlds made by older rules don't open any more (2026-12-27, `WorldSave.Opens`): their ground would be another round what was built.

**What decides a planet** (saved in world.json, "planet"):

| value | Earth | what it decides |
|---|---|---|
| star's mass, age | 1 Sun, 4.6 billion years | its light, size, colour, how long it lives |
| distance, how oval the orbit | 1 AU, 0.0167 | sunlight, year |
| kind, share of iron | rock, 0.33 | density: radius from mass |
| mass | 1 Earth | radius, gravity, escape speed (whether it keeps air), inner heat |
| water | 1 (Earth's oceans) | sea level, whether its crust can move in plates |
| air | 1.013 bar | pressure, warmth held in, whether craters are worn down |
| day, tilt | 23.934 h, 23.44 degrees | how unlike the equator and the poles are |
| seed | the world's | where things are on it |
| scale | 21.2367 | how many times smaller the game's universe is |

**What follows**: radius and gravity; sunlight; whether it keeps its air (light over escape speed^4, the "cosmic shoreline"); its temperature (Earth 15 C,
Venus 463, Mars -59; really 15, 464, -63) and look (temperate, frozen, desert, hothouse, lava, barren); how much is sea; plates or not; life;
how high mountains and volcanoes get; craters.

**This Earth** is 1 : 21.2367. For gravity, warmth and sunlight to stay as they are, lengths are 1/s, masses 1/s^3 (all is as dense as it really is), the
gravitational constant s (21.2367 x 6.674e-11 = 1.417e-9: GM is then 1/s^2), times 1/sqrt(s), a star's power 1/s^2: radius 300 km, 6.24e20 kg, its sun 2.08e26 kg, 32,759 km in radius, 7,044,326 km away and giving 8.5e23 W, a year of 79.26 days and a real day
of 5.19 hours, which is how long it turns in the game too. The world of seed 1337 is planet **2027294810:sun:3** (`--findseed N` looks for others).

**Mountains** are 1/sqrt(s), not 1/s: crust pushed together has a cross-section of the way its plates moved (which goes with the radius) times its
thickness (which doesn't), so height goes with sqrt(radius / gravity): 1,920 m for Everest's 8,849, 800 m of mean sea depth for 3,688. Unscaled the
rule gives Venus 9.1 km (really 11) and the Moon 11.4 (10.8). Nothing is higher than rock bears (1 / gravity).

* **The ground**: 26 plates with poles of their own make mountain belts, trenches, island arcs, rifts and mid-ocean ridges by how they meet; continents have
  shelves and uplands; ridges branch and valleys stay smooth as water cuts them (33 degrees steep on average, a kilometre up and down within 2 km).
* **Rivers** drain the whole planet (0.7 s when a world opens): every one begins high, takes in others, cuts gorges through rims and ends in the sea. Their
  water stands in level reaches behind sills of rock, so none stands against air.
* **Climate**: warm by latitude and height, wet under the belts of rising air and dry at 30 degrees and far inland; biomes follow from that.
* **Other planets**: craters and dark plains without air, red dunes and ice caps in thin air, baked rock under thick, lava close to the star. Gravity, air
  and sky are the planet's. Gas giants have no ground.
* On the start screen, NEW WORLD, NUMBERS: the place (earth, venus, mars, mercury, a universe's number or `universe:star:planet`), RANDOM, WITH LIFE, UNIVERSE (one at random, at
  its home). Commands: `--planet WHAT`, `--planets U[:S]` (stars with their planets and moons), `--starsnear U[:S]` (the nearest stars),
  `--planetmap FILE.png` (a map, with figures beside the real Earth's), `--planetat LAT,LON`, `--findearth N`, `--findseed N`.
* Not yet: seas are water only.

## The universe from one number (2026-12-19)

`Worlds/Universe.cs`. Everything comes from the universe's number by a chain of seeds: universe -> star -> planet -> moon (`414:0:2:3`). Each seed decides its own
body and its ground, and is asked for each thing apart (`Topic`), so a later rule for one thing changes no other. Nothing is listed or stored.

* **Stars** are numbered from 0 and every number is a star. Space is cut into cubes of 10 light years with 4 stars each, as many as round the Sun; the cubes are
  numbered outward shell by shell, so the number tells the place and a place its nearest stars (3.5 light years to the next on average, up to 10^15 stars).
* **Star 0 is home**, in the middle. Its seed is drawn again, always in the same order, until it has a planet with life, 30 to 90 % sea, 6 to 13 m/s^2,
  5 to 25 C and air to breathe; a new world by the universe's number alone (`414`) begins there. Universe 414's is 414:0:3: 323 km, 11.0 m/s^2, 5 C, 83 % sea.
* **The real Sun** is not one of them: `earth`, `mars` ..., or `414:sun:3`, with its 8 planets and 22 of its moons.
* **Moons** lie between where their planet's tides would tear them apart and a third of the way to the edge of its pull. Giants have up to five big ones from the
  disc they formed in (4 in all on average), rock planets a big one only if something hit them hard (3 in 10), and both small caught ones.
  By radius in the game: from 10 km **round** (200 km life-size: where gravity makes a ball), from 200 m **lumpy**, both for the planets' round chunks; smaller
  ones are **loose rocks** for plain cubes. A small body is as dense as a big one: the Moon comes out at 85 km and 1.51 m/s^2 (really 82, 1.62).
* Of 10.9 million planets 6.8 % have life; the one most like Earth among them is 54991:4:4 (306 km, 14 C, 65 % sea).
* A world saves its planet's values, its place and the number of the rules (`PlanetDef.Rules`: 2; worlds without it 1), so it stays as it is if rules change.
  Addresses `universe:star:planet` from before this are other planets now (worlds made from them keep theirs).
* Not yet: travel between stars.

## Worlds on moons (2026-12-19)

A new world can be on a moon: `moon`, `phobos`, `europa`, `titan` ... or `universe:star:planet:moon` (`414:0:2:3`), on the start screen or with `--planet`. A
moon has a planet's values and `Orbit` (its planet, how far, how oval, how tilted), saved with the world ("planet" / "round").

* **Round** ones (from 10 km) get the planets' ground with craters of six sizes instead of four, the smallest a few blocks wide, and dark plains of old lava
  mostly on the side facing their planet. Nothing is higher than a sixteenth of the radius.
* **Lumpy** ones (200 m to 10 km, `PlanetTerrain.Lumpy`) are longest towards their planet and shortest along their axis, with lumps and up to three great
  hollows: the ground is up to 1.6 times as far from the middle in one place as in another. `World.R` is the depth of the deepest hollow (`PlanetDef.Base`).
* **Ice** ones have a skin of ice, clean or dark with dust. **Tides** (`PlanetDef.Kneaded`: planet's mass, own size, how oval, distance^-7.5; Io 1) make a moon
  all volcanoes and sulphur (over 0.3, Io) or its ice ever new, without craters and crossed by brown cracks (over 0.02, Europa). Of the real ones only Io erupts.
* **Little gravity**: gravity is the moon's own (the Moon 1.51 m/s^2: a jump goes 8 m up with real gravity on). Where it is under 1 m/s^2 and there is no air, the
  suit's jets hold you down while you walk, and a jump lets go into free flight: off Phobos (3.2 m/s to leave, a jump is 5) for good, unless you push back
  (W A S D, Space, Shift). Double Space flies as always. Without air nothing slows a fall.
* Without air the sunlight is white to the horizon and ends at once behind it. The middle of the side facing the planet is latitude 0, longitude 0.
* **Loose** ones (under 200 m) are bodies of plain cubes: see "Loose moons".

## To the Moon and back (2026-12-19)

A ship can fly from a planet to its moons and back (VESSELS.md section 63). In the seat: Tab, TRAVEL: a click on the moon works out the way and what it costs, FLY THERE flies it.
From an orbit 100 km over Earth the Moon takes 593 m/s to get on the way and 156 to stay, a day or two of flight: time warp now goes to 10,000x (keys , and .).

* **One clock.** Planets turn in their own day; sun, moons and planets move with the ships' own time, warp included, as fast as gravity says (`Orrery.Coast`). Rings keep their own days.
* **One world at a time** is there in blocks (`Vessels/Travel.cs`). Within the reach of a moon's gravity (3,116 km from the Moon) the ship goes over to its world: same place, speed and
  attitude, a fifth of a second to a second. Vessels within 20 km that fly along come too.
* **What stays.** Each body has its own folder in the save: the world it began on in the save's root, the others in `worlds/NAME`. What you built, animals and machines stand still while
  you are away; vessels in orbit are where it has taken them. A save opens on the body you were on.
* **Landing without air** (`AirlessPilot`): LANDING page and P, launch from the ORBIT page. A Starship of 770 t stands 7 m from the place, leaning under a degree.
* `--demorockets NAME`: a field with four rockets: the Starship, a Moon Rocket that flies as Apollo did (a lander, and a ship that stays in orbit), a Crew Rocket and a small capsule rocket. `--demospaceport NAME`: a whole space programme in one world: all the rockets, the works that make them and their fuel, a station, a base on the Moon (VESSELS.md section 74). `--demoboosters NAME`: two rockets with boosters at their sides (VESSELS.md section 73). `--demoreentry NAME`: falling into the air in a Command Pod as from the Moon, things without a shield beside it. `--demopod NAME`: the Command Pod and the
  Lander Cabin to walk into. `--moonmission`, `--crewmission`: both flown there and back by the autopilots with no window (VESSELS.md sections 70, 71).
* `--demomoon NAME`: a world with a fuelled Starship in orbit, ready to go.
* Not yet: autopilot landings on moons with air were not tried.

## Between the planets, the universe map, a universe by its number (2026-12-20)

* **A new world** takes one number, its universe. It begins on the planet of star 0 that is best to live on: of those that are alive, warm, with air to breathe and land and sea, the one
  most like Earth (star 0's seed is drawn again until it has one). BEGIN ON says otherwise: a star (`17`: its best planet), `star:planet:moon`, or `earth`, `mars`, `moon` (with
  radius and seed, as before). MAP looks round the universe typed and starts a world on what is picked there (START HERE).
* **The map** (key M, `UI/UniverseMap.cs`) goes in one zoom from all the stars down to a moon's craters. Click a star, planet or moon: what is known of it stands on the right; twice: go
  there. It shows orbits, spheres of influence, you, your ship's way and the other ships', at the same clock the ships fly by. There are 10^15 stars: close by all are shown, farther out
  one cube of space in 8, 64 ..., always real ones. FLY THERE opens the flight computer on that body. The orbit view (O) is gone; O now watches the launch.
* **Teleport**: pick any planet, moon or star on the map. TELEPORT ME sets you on its ground where a new world would begin (a giant, a star, a loose moon: floating beside it);
  TELEPORT WITH MY SHIP, in a seat, takes the ship, what is joined to it and what is parked in it into a round orbit there, or beside a moon too small to orbit. It is also the only way to
  other stars yet. What you leave is saved and waits; WHERE YOU BEGAN on the map finds the way back from another star.
* **Pictures** of planets are drawn from their own ground. The generator makes one planet at a time, so the map and the menus have another, windowless run of the game paint them (`--groundtiles`,
  `Worlds/GroundTiles.cs`). Those one sees in the sky, with clouds, are drawn while a world is made (`Worlds/SkyMaps.cs`). Both are kept in %APPDATA%/CubePlanet/skymaps.
* **Spheres of influence** (`PlanetDef.GameReachKm`): distance x (mass / mass of what it goes round)^(2/5). Earth 43,540 km, the Moon 3,116, Mars 27,182, Jupiter 2.27 million. A ship
  orbits the one body whose sphere it is in; the HUD, flight computer and map say which. Where a sphere would end inside a body or just over it (Phobos), three radii are taken.
* **Other planets**: TRAVEL page (VESSELS.md section 64). A Starship needs some 1,600 m/s to Mars and 1,160 back; Mars and home takes 300 days with the waits: time
  warp goes to 1,000,000x.
* **The free camera** went at a speed that grew with the planet's size (250 times too fast on one of 300 km) and with the height over the sea (on a mountain 70 times too fast again). Now
  12 m/s near the ground anywhere, faster only with the height over what is below, and it starts and stops softly. The HUD shows its speed.
* `--demotrip NAME --to Mars!,Earth [--from 414]`: a Starship flown there with no window and what it took; "!" lands. CP_PLAY `map=universe|near|system|NUMBER|Body,radii|off`.
* Not yet: flying between stars (teleport goes there), rings. The planets of a star go round in one plane. Moons show from a planet's sphere on, not from between the planets.

## Loose moons (2026-12-20)

Moons under 200 m in radius (70 to 200; `414:0:3:1`, 90 m, is the only moon of universe 414's home) are rocks of plain cubes, not the planets' round chunks. One can start on them, fly to
them, land on them, dig through them and live in them (VESSELS.md section 65).

* **A body of blocks**, as a vessel is, lying still in its own world: 3 million blocks at 90 m, 30 million at 191. It is ready in under a second, and only what is changed is saved.
* **Everything works on it and in it** that works aboard a vessel: machines, cables, power, chests, farms. A cave closed with blocks holds air. TNT digs the same craters as in a planet's stone.
* **Ores** lie in it from just under the dust, several times as thick as in a planet: iron, nickel and copper most.
* **It hardly pulls** (0.001 to 0.004 m/s^2): you float. Close by and slow you are held along with it; W A S D, Space and Shift push, Ctrl harder, as outside a ship.
* **Ships**: TRAVEL page as to any other; then TOUCH DOWN ON IT, STOP BESIDE IT, FLY AWAY (P touches down). Phobos, Deimos and other moons too small to orbit go the same way.
* **Building a ship there**: what is built on it is part of it. Put a decoupler under the ship, its arrow to the ship, sit down in it and press Space: it is let go.
* Not yet: a ship cannot dock at a port built on one (it lands).

## What worlds are made of, and how warm a place is (2026-12-20)

* **Composition** (`Worlds/Composition.cs`): every planet, moon and star has one, worked out from its values, on the map (M) on the right: all of it by weight (metal, rock, water, carbon, gas),
  its crust by elements, which ices lie where it is coldest, its air by volume. The crust follows from what happened to it: granite with plates and water, basalt, the Moon's highlands and dark
  plains, Io's sulphur, raw stone, dark stone with carbon and water, ice. Mars's has 12 % iron (Earth's 6), because less of it sank to its core.
* **Ices** by the cold: water under 150 K without air, sulphur dioxide 125, carbon dioxide 80 (under Mars's air 148), ammonia 75, methane 45, nitrogen 42. So Mars has dry ice at its poles,
  Jupiter's moons only water ice, Saturn's dry ice too, and nitrogen ice begins at Neptune. A planet under 150 K has nitrogen for air, not carbon dioxide.
* **The ground follows it**:
  * the Moon has grey regolith over anorthosite, dark regolith over basalt in its plains, ice in the pits at its poles, where the sun never shines;
  * Mars has iron regolith over basalt and caps of dry ice with water ice round them; Io sulphur and sulphur dioxide frost; small bodies chondrite, or carbon stone if they come from far out;
  * ice moons are ice all through; from Neptune on nitrogen ice fills the low ground, with methane ice and brown tholin over it.
  * Caves hold water only where there is water, lava only where the body is still hot, oil only where something lived.
* **Ores follow too** (`Generation/OreRules.cs`). An element is not enough, something has to have gathered it: coal takes life, bauxite rain in
  the warm, copper, gold, tin, lead, zinc, redstone and lapis hot water in cracks, lithium the last of molten granite, iron ore water or air that rust, nickel and ilmenite molten rock, diamonds depth and a volcano.
  * Mars: 1.6 x Earth's iron ore, a third of its copper, no coal. The Moon: ilmenite, hardly any copper. Io: sulphur. Ice moons: only what fell on them, carbon stone and some metal.
  * **Meteoric iron** (7.8 t a block) lies near the surface where no air rusts it, and all through loose moons and others that never melted. The refiner melts a block into 58 nickel steel ingots,
    without coal: the first metal one can make on a world without life.
  * Sulphur lies in the ground of worlds with volcanoes or plates, Earth too. The map lists every body's ores against Earth's.
* **Bright ice** throws sunlight back, so icy moons are as cold as really: Triton 38 K (it was 49), Ganymede 110, Titan 92.
* **Methane seas**: where the air is thick and it is 88 to about 115 K (Titan; 1 body in 260 in universe 414) there are seas, lakes and rivers of liquid methane, most near the poles, dark and
  brown. It flows, carries ships (less than half as dense as water: they lie deeper), can be pumped, and does not boil there. Everywhere else liquid methane, oxygen, argon and hydrogen
  boil away in the open, as before; now by the place's temperature and pressure.
* **Ices that go** (`Energy/Frost.cs`): dry ice, nitrogen ice, methane ice and sulphur dioxide frost last where it is cold enough. Put down in the warm they are gone in some minutes: dry ice
  and nitrogen ice as gas, methane ice as liquid or gas. In a sealed room the gas stays: one block of dry ice is 35,000 mol, 7 bar in a room of 125 m^3, and nothing to breathe.
* Not yet: gas from methane is not kept in rooms; water poured out on a cold world does not freeze.
* **Temperature** (`Energy/Climate.cs`) is the place's now: the one its ground was made with (latitude, height), the season (tilt and an oval orbit; the HUD names it after the hour), the hour
  (warmest two hours after noon), the sea near by. Under the ground it is the year's mean, then warmer the deeper; the sea is 4 C deep down. Without air it is the ground's: on the Moon 108 C at
  noon, -176 at night or in a shadow. Over the air: what a thing floating there in the sun or in the shadow gets to.
* **Days far apart from nights make a place colder** (`Climate.Uneven`): hot ground sends out far more heat than cold ground saves, so thin air costs warmth: 14 C on Mars, half a degree in a desert on
  Earth. Mars round 4.6 S goes from 9 C on its warmest afternoons to -82 C in its coldest nights; the Curiosity rover there measures about 2 and -88.
* **Air freezes out** (`Climate.Least`): it gets no colder than where the air itself begins to lie down as ice: Mars's winter poles stay at some -126 C.
* **Heat from within** (`PlanetDef.Tides`): a moon its planet's tides knead is warmed by them, measured by Io's 2.24 W/m2. It shows where the sun is weak: a moon of a dim
  star at -178 C, by the light alone -236. Io gains 6 C, Europa 1.
* **Sea ice as thick as the cold makes it** (`PlanetTerrain.iceDeep`): on a sea frozen all over the ice grows until what comes up from within just gets through it (567 W/m x ln(273 K / the
  temperature on top) / heat flow, heights scaled as everywhere): 59 blocks over 660 m of water on that moon; without tides such a sea is frozen to the bottom. Where any sea is open, as on Earth, it is a block thick.
* **Seas shut in under the ice** (`PlanetDef.Buried`): a body with a crust of ice and no sea on top has one under it, if the ice (as thick as lets the heat from within
  through) does not reach down to its rock. Europa: about 585 m of ice, 900 where it is thick, thinner under its cracks, 150 m or so of it below the ground's level under a geyser: there one drills. Then 28 km of
  water and a floor of gravel on basalt. Ganymede, Callisto and Enceladus have theirs kilometres down; Dione, Triton and Pluto are frozen through. The ice warms from -176 C on top to 0 at its foot; the ice's
  weight adds to the water's pressure on a submarine. Without air, water that comes into a tunnel freezes there. The map says how deep (ITS SURFACE, SEA). Not yet: water that rises in a shaft, anything alive.
* **Heat close by** (`HeatNear`): lava, magma, a burning furnace or generator within 10 m, by its temperature and how much of it one sees, with walls in between stopping it: FEELS LIKE 139 C
  (LAVA) 5 m from a pool of 3 x 3 m. Nothing hurts yet.
* Rooms on a planet are as warm as it is outside them. Pressures and what machines make still go by the planet's mean temperature.

## Living off a world without life (2026-12-20)

No coal, no air, often no water to be seen: these machines make what is needed of the ground (built in the assembler; power from solar panels, fuel cells or batteries).

* **Volatile Oven** (1.23 MW) heats what holds water or gas: packed ice -> 7 units of water, snow 3, carbon stone -> 2 coal and 250 kg of water, tholin -> 18 coal and nitrogen, dry ice ->
  carbon dioxide, nitrogen ice -> nitrogen, methane ice -> liquid methane. The liquid goes into a tank by its valve or liquid pipes at any side, or out of a pipe at its front; with none it waits.
* **Regolith Cell** (3.68 MW) melts ground and runs a current through it (no water, no coal):
  | Block | Time | Oxygen | Metal |
  |---|---|---|---|
  | regolith | 400 s | 448 kg | 3 aluminium, 5 silicon, 0.75 iron |
  | dark regolith | 400 s | 464 kg | 1.8 iron, 1.8 aluminium, 5 silicon |
  | iron regolith (Mars) | 360 s | 400 kg | 1.4 iron, 1.6 aluminium, 4 silicon |
  | anorthosite | 640 s | 736 kg | 8 aluminium, 8 silicon |
  | titanium oxide | 60 s | 43 kg | 0.9 titanium, without the Kroll process's carbon |

  The oxygen comes all the while; tanks that are full stop it, without any it goes into the air.
* **Hydrogen Furnace** (1.47 MW): hydrogen takes the oxygen out of ore instead of coal, and comes back as water for the electrolyzer. 2 iron concentrate + 8,600 mol -> 3 iron ingots and 150 kg of
  water; ilmenite -> iron and titanium oxide (crushed ilmenite works too, with less out of it).
* **Liquefier** (2.45 MW, `Energy/Liquefier.cs`): oxygen, hydrogen or argon from the gas tanks on its gas pipes becomes liquid and goes over liquid pipes (or straight from its side) into rocket tanks:
  tank blocks and the rooms of Tank Ports set to that propellant, on the ground or aboard; else into a tank by its valve. 1.5 kg of oxygen a second, 68 g of hydrogen, 1.7 kg of argon: what real plants
  need (0.45, 10 and 0.4 kWh a kg), not shortened. One regolith cell gives 1.1 kg of oxygen a second, an air separation unit 1.2. Its screen picks the gas; AUTO takes whichever there is and has room.
  Full tanks or no power stop it and no gas is lost. `LiquefierTest`.
* **Sabatier Reactor** (1.23 MW, `Energy/Sabatier.cs`): carbon dioxide + 4 hydrogen -> liquid methane + water, at most 0.68 kg of methane a second. Hydrogen comes from gas tanks on its gas pipes; carbon
  dioxide too (a block of dry ice in the volatile oven is 35,000 mol), or out of air that is mostly carbon dioxide: on Mars 0.2 kg of methane a second a reactor. The methane goes where the
  liquefier's liquids go; the water into another tank by its valve, back to the electrolyzer (without one it leaves as steam). Works aboard a landed ship. The reaction needs no power, only making the
  methane liquid and pressing thin air together does; the hydrogen costs most: one electrolyzer's is enough for 12 g of methane a second (44 kg an hour), and its oxygen, made liquid, is 4 kg for each of
  methane, of which an engine burns 3.6. `SabatierTest` runs all of it on Mars.
* Where both put their liquid: `Energy/LiquidLines.cs`.
* **Other ways without coal**: the smelter takes copper and nickel concentrate with oxygen (their own sulphur burns); the refiner melts meteoric iron into nickel steel, and 9 iron ingots with
  one coal into 8 steel.
* **To build with** (smelter): 4 regolith + 1 sulphur -> 4 sulphur concrete (no water in it), 5 dark regolith -> 4 regolith bricks, 4 iron regolith -> 3 red ones, anorthosite -> glass. All airtight.
* **Solar panels of silicon** (assembler) need no circuit board, so no copper, gold or silver from elsewhere.
* Energies are shortened, as the aluminium cell's is: a real cell needs some 20 kWh for a kg of oxygen. No recipe makes mass.
* For recipes (block definitions, "industry"): `"liquid_out": ["water", 7]`, and `"steady": true` for gas taken and given all the while. `RegolithTest`.

## Dwarf planets, belts, comets, carbon and iron planets, rings, geysers (2026-12-20)

* **Small bodies** (`PlanetDef.Little`) stand after a star's planets in its list, so planets keep their numbers. Round the Sun: Ceres, Vesta, Pallas, Hygiea, Psyche, Pluto (with Charon), Haumea, Makemake,
  Eris and the comets Halley, Hale-Bopp and Tempel 2. Other stars have a belt of stones by the snow line if no planet is in the way, a belt of ice beyond the last planet, and one or two comets. All can
  be begun on, flown to and teleported to. Like the planets they all go round in one plane. Belts are dots on the map; between the planets there are no loose stones to hit.
* **Comets** go round on very oval orbits. Within 3.4 times Earth's distance (by their star's light) their ice goes: geysers on them, a haze round them, a blue tail of gas and a pale one of dust away from
  the sun, in the sky and on the map. A new world on one begins on its way in.
* **Carbon planets**: one star in fourteen was born with more carbon than oxygen. Its dead rock planets are graphite, silicon carbide and tar, with three times Earth's diamonds and no iron ore.
  **Iron planets**: a core whose rock was knocked off, bare nickel iron; Psyche is one as small as an asteroid, with gold and nickel. Where something lives nothing is changed.
* **Uses**: tar in the volatile oven gives 24 coal and 8 units of liquid methane, graphite in the smelter 64 coal, silicon carbide in the regolith cell 36 silicon and 36 coal, a block of nickel iron in the
  refiner 58 ingots of nickel steel.
* **Rings** (`PlanetDef.Ring`): Saturn's, thin ones round Uranus, and two in five of the other cold giants' (one in eight of the warm ones'). Drawn by sky.frag where the view meets their plane, with the
  planet's shadow on them and theirs on it. They are only seen: a ship flies through. Moons go round in the same plane, so from most of them a ring is a thin line; Iapetus sees it open.
* **Geysers** (`Energy/Geysers.cs`, where: `PlanetTerrain.Vents`): water from a sea under the ice (Europa, Enceladus and others like them), nitrogen by day (Triton, Pluto), sulphur dioxide (Io), a comet's
  ices. Each blows for a while and rests. The jet pushes: one who steps into a mouth on Enceladus goes up some 400 m, a ship standing over it is lifted if it is light enough for the gravity there. A block
  over the mouth stops it. What is in the pack doesn't count. A new world there begins in sight of one.
* **Flying there**: the flight page lists them under the planets. Round comets and Psyche an orbit would go slower than some 30 m/s: the ship stops beside them instead (its course put right up to 14 times on
  the way, the nearer the finer), TOUCH DOWN ON IT lands it, FLY AWAY leaves faster than it can be held. A moon in the way in (Charon) is passed through. Flown with a Starship from an orbit round Earth:
  Tempel 2 and home 4.8 km/s, Psyche and home 4.9 km/s, Ceres 2.3 and Pluto 2.6 km/s one way.
* Coming over a landing place by a small moon's ground the ship stays as high as the highest ground till it is near, then comes down in a cone (it flew into a hill on Enceladus).
* Small cubes drawn far from the camera (explosions, geysers) lie at most 128 m from where their draw begins; farther ones get places of their own (they were squeezed to 128 m before).
* For pictures (`CP_PLAY`): `geyser=off,up`, `comet=Name` (the day its tail is longest). `NewWorldsTest`.

## A base on the Moon, a Starship from Earth to it (2026-12-21, Diagnostics/DemoMoonBase.cs)

`--demomoonbase NAME` (no window) makes two saved worlds of one Earth and its Moon (energy multiplier 25, the newest ground):
* **On the Moon**, on flat ground where a new world there begins: a landing pad (17 x 17), lamp posts round it; a nuclear power station 44 m east (one block of fuel behind two metres of
  concrete with a door to the east, one turbine, 49 radiator panels south of it, a tank of water) run at 1.4 % of its power: 1.4 MW of heat, some 230 kW of electricity, no pumps needed
  (hot water rising by itself carries that much); a cable under the ground to the habitat 40 m west.
* **The habitat**: one sealed room 27 x 17 x 4 m inside, walls of insulation, two metres of regolith on its roof; a farm under grow lights (wheat, carrots, potatoes), a common room with the
  thermostat (21 C), heaters, radiators in the south wall, batteries and the air's tanks (regulated to sea-level air), living quarters with four beds and windows of reinforced glass (a Window
  holds 0.3 bar: one blew out), and at each end an airlock: a chamber between two pressure hatches, its panel over the inner hatch, a compressor and a bottle for the chamber's air.
* **On Earth** a Starship (tanks full, no cargo) on its pad, the power station of `--demonuclear` beside it.
* "NAME (start on Earth)": the player in the Starship's seat on the pad. "NAME": the same flown by the autopilots (up into an orbit, to the Moon, down on the pad), the player in its seat there.
* **Time is the player's** (`TimeWarp.AutoStep`, since 2026-12-27): no autopilot speeds time up. The player does (key .), and when a burn, a landing or a docking comes it goes back to 1x by itself, over
  whatever the player had set, says so, and stays there until they speed it up again. The flight computer lists a Moon flight's burns (leave, brake) and when each comes.
* Reactors run below 1.5 % of their power without their pumps (`ReactorBehavior.Natural`); started before they are full of water they wait.

## Rooms on planets and moons keep their own heat (2026-12-20)

A sealed room on the ground (dug in, built on it, on any planet or moon) was always the outside air's temperature: heaters, machines and thermostats did nothing there. Now every room has
its own temperature (`GasRooms.HeatStep`, `Energy/WallHeat.cs`); a room closing on the ground starts as warm as the air it closed round, a saved one keeps its own.
* **Through its walls**, every face of them, block by block outward: into the wall from the room's air (8 W/m^2 K), through each block by what it is made of (a metre of steel 40 W/m^2 K,
  stone and concrete 1.6, wood 0.15, ice 2.2, soil 0.7, regolith 0.1, the new **Insulation** block 0.035: eight from a glass and an aluminium rod in the assembler), out into the air by its
  density (Earth 10, Mars 1, Titan 21) and what radiates at the temperature there, into a lake 300; where solid goes on for six blocks, into the ground at the ground's own temperature.
  The temperature outside is the place's: day, night, season, latitude. Sunlight on the roof is not counted.
* A room of concrete, 3 x 3 x 3 inside, at 20 C: 1.1 kW on Earth, 3.9 kW on Mars, 13 kW on Titan, 3.5 kW in the Moon's night; of insulation a twenty-third of that.
* Electricity used by machines inside a room heats it, as on vessels; heaters and thermostats work on the ground; water stays liquid in a warm room on Titan and freezes outside it.
* **A ship's room** in air: its blankets keep heat only in a vacuum, so landed (or flying low) it loses what the air outside takes: a small cabin at 20 C 155 W in space, 15 kW on Titan.
  `RoomHeatTest`.

## Nuclear power, radiation, water in the cold (2026-12-20)

**Water where it can't stay liquid** (`WaterSim.Cold`, `Frost.WaterAt`): water put down under -20 C freezes, the colder the quicker (some ten seconds on Titan), and where the air is under 0.006 bar
(Mars, the Moon) at any temperature: it freezes too, whole, none of it lost. A block of ice takes a block of water; what ran apart near it is drawn in, a last thin film goes as frost. In a milder frost ice grows too
slowly to see. The ground's own seas and rivers stay as they were made. On a methane world the water shader draws the methane, water is drawn as
water: before, water put into Titan's lake was drawn as methane and joined its surface (it was still water, sinking to the bottom). Under it the screen turns the colour of what one is in.

**Radiation** (`Energy/Radiation.cs`), beside pressure and temperature under the compass, everywhere: green, yellow from 100 uSv/h, red where 5 Sv would come in less than a day; on the map
"RADIATION ON IT". It only shows; nobody is harmed. Measured against: Earth's ground 0.11 uSv/h, the Moon 60 (57), Mars 27 (28), Io 1.48 Sv/h (1.5), Europa 223 mSv/h (225), Ganymede 3.3 mSv/h.
* Cosmic rays, 77 uSv/h between the planets: the ground under one hides half, air by its weight overhead (Mars's half, Earth's all but a thousandth), a magnetic field most of the rest, at the equator
  more. Rock overhead: a fifth left a metre. Belts round a planet with a field (Jupiter's fed by Io, a lighter giant's far weaker; Earth's begin over the air, so low orbits are under them, as
  really). The star's particles with the square of the distance. The rock (granite most, ice none), uranium ore close by.
* What gives it off (`IRadiant`): reactors running (2 million Sv/h a metre from a block of fuel at full power) or shut down, used fuel, a melted core, radioisotope generators, small reactors. Through
  whatever lies between: 40 g/cm^2 take it to a third, so a reactor's steel wall leaves a twenty-thousandth and two metres of concrete a hundred-thousandth more.

**Reactors of any size** (`Energy/Reactor.cs`): no multiplier on any of it.
* The core is a closed room of reactor blocks (only the faces count, as for rooms): fuel, isotope targets and water inside; reactor walls, control rods, reactor pumps, steam generators and the
  controller in its walls. What it can do follows from what it holds: one block of fuel or a hundred by the same rules. A block of fuel: 100 MW of heat for four years. Control rods: one for every 8.
  Pumps and steam generators: 200 MW each. 3 x 3 x 3 fuel: 2.7 GW of heat, some 900 MW of electricity.
* The controller (front out, back to the core): START, at most so many % of full power; the rods follow what the turbines take and keep the water at about 300 C. It fills with water through a
  liquid pipe at a pump or at its front, from a tank or a cooling water intake (13.5 t for 27 blocks of fuel); started before that, it waits. Pumps need 400 kW each, a battery to start.
* Shut down, what fission left behind still gives heat: 6 % at once, 1 % after hours. The steam then goes past the turbines straight into their condensers; hot water rising by itself carries 2 %.
  What is left over boils the water away (a relief valve over 347 C), and the fuel melts at 1,230 C: ruined, it shines for ever, it does not explode. Unless that is switched off, the controller
  shuts down when too hot, short of water, or when the pumps lose power.
* **Steam turbines**, 10 MW a block, in a row; steam pipes from the steam generators, liquid pipes to the cooling. Each has its own transformer (`IAnyVoltage`): any cable voltage. What share of
  the heat becomes electricity follows from the cold end: 34 % into a river, 32 % with cooling towers, 17 % with radiator panels (they must run hot to stay small).
* **Cooling** (`Energy/CoolingLoop.cs`), shared by everything on one loop of liquid pipes, the coldest first: a cooling water intake in a river, a lake or the sea (70 MW for 150 kW; in a pool
  somebody filled it boils it away), cooling towers (20 MW for 100 kW and 9 kg of water a second, needing air), radiator panels of 3 x 3 m (31 kW from a turbine, 57 kW from a small reactor, the
  only way in a vacuum: some 2,700 of them for a block of fuel at full power, so in space run it low or use small reactors).
* **Small reactor**: one block, 1 MW for ten years, runs at 630 C; cools itself in air (by its density: a fiftieth on Mars) or water, otherwise by liquid pipes (60 panels in a vacuum). Too small to melt.
* **Radioisotope generator**: 8 kg of plutonium-238, 300 W day and night for decades (half after 88 years), 4.5 kW of heat into a ship's room. Plutonium-238 from isotope targets put among the
  fuel: spare neutrons, 4 kg in a target, at best a kilogram for 22 GWh of heat (sped up by the world's multiplier: no energy can be won that way round).
* **Fuel**: uranium ore (Earth as much as tin, Mars a sixth, the Moon a twentieth, icy moons none) -> jaw crusher ->
  ore concentrator (acid leaching: yellowcake) -> enrichment centrifuges (to 4.5 % U-235, 77 MWh real a batch) -> assembler: a block of fuel takes 72 blocks of ore. Used fuel comes back as spent fuel.
* Everything may go on ships and stations. `--demonuclear NAME [--demosecs S]`: one block of fuel, four turbines, four towers, a tank, batteries as the load, a small reactor, a generator.
  `ColdWaterTest`, `NuclearTest`.

## The sky of every world (2026-12-19)

`Worlds/Orrery.cs` works out where the sun, planets and moons stand from their orbits and the days since the world began (`Sky.Day`, saved as "sky_day"); `sky.frag`
draws them. One game day is one of the planet's own days, so a month and a year have as many as they should (Earth: 29.8 and 366).

* **The sun** rises in the east and stands higher in summer than in winter by
  the planet's tilt. Its size, colour and strength follow from the star and the distance. An eye gets used to weak light, so the picture is darkened only by
  strength^0.3; solar panels get the real share (3.7 % at Jupiter, at most three times Earth's). Planets that keep one side to their star have a sun that never moves.
* **Moons and planets** show phases, come up later every day and cover each other. Near ones are drawn from a map of their own ground, made by the same generator
  (Mars over Phobos is the Mars one would land on), giants with belts and a storm; far ones are points as bright as they would be. The stars turn with the sky.
* **On a moon** its planet stands still over latitude 0, longitude 0 and goes through its phases once a day. From Io the sun is behind Jupiter for 5 % of every day.
* **Eclipses**: the covered share of the sun is taken from its light, the sky's and the panels'. Night light comes from the brightest body there is: none at new
  Moon, much under a full Jupiter.
* **Sizes**: small discs, the sun too, are drawn up to 3.5 times as wide as they are, big ones as they are.
* **Air** colours the sky: blue when clear, tan over Mars with a blue dusk, yellow over Venus, orange over Titan. Without air shadows are nearly black.
* `OrreryTest` checks it against the real sky: the Moon 0.51 to 0.57 degrees wide, Jupiter 19.5 from Io (really 19.6), Venus never over 46 degrees from the sun (47).
* CP_PLAY: `see=NAME,degrees up,m high,sun's height`, `day=N`, `sun=DEGREES`.
* Not yet: rings, the planets' own surface clouds moving, animals and crops minding the seasons.

## World generation
* **Terrain:** Planets from their values, above (`Generation/PlanetTerrain.cs`).
* **Caves (Caves & Cliffs style):** cheese caverns, spaghetti tunnels with varying thickness, a wide tunnel network in
  some regions, and ravines that open to the surface in lowlands. Caves reach about 100 blocks below sea level
  (`CAVB` in `World.cs`); `World.CaveS()` holds all the thresholds.
* **Lakes** (Generation/LakeTiles.cs): the ground is looked at in tiles of 1,024 x 1,024 blocks, every 8 blocks, the first time something in one
  is asked for (about 40 ms; those round and ahead of the camera in the background); each hollow at least 1.6 blocks deep fills up to its
  lowest rim, a tile's edge counting as open. The shore is where the real ground comes through; where the samples missed a dip the rim is
  raised to the water. No caves within 40 blocks below lake water, no trees or buildings in it; the distant terrain shows them too. Lake
  water is plain still water with no special rules, exactly like a pool a player builds.
* **Looking it over** (no window): `--terrainaudit [--radius N] [--seed N] [--sites N] [--auditpng DIR]` (water standing against
  air, steps of 5 blocks and more, dead straight ones, with pictures), `--terrainblocks` (water beside or over air in the made blocks),
  `--terrainmap DIR [--mapstep N]` (maps).
* **Aquifers and lava:** like Minecraft's aquifers, the planet is split into ~40-block regions (Voronoi on the sphere, Generation/Aquifers.cs); each is dry (25 %) or has one water level (-54..-2), so flooded caves are level and at rest when generated. Where a cave crosses into a region with another level, a 3-block stone barrier keeps the water apart. The deepest caves hold lava lakes (static blocks, self-lit, solid).
* **Deepslate:** stone changes to deepslate 56-72 blocks below the surface (and the whole core is deepslate).
* **Ores:** coal, copper, iron, gold, redstone, lapis, diamond and (mountains only) emerald, each in its own depth range with
  a deepslate variant. Vein counts and depth ranges are the `ORES` table in `Chunks.cs`.
* New blocks are ids 58-75 (all in the block palette, E).

## Biomes v3 (new)
New blocks are ids 76-117 (all in the E palette). New noise slots 27-42 are used by the biome code (`World.Terrain()`), the biome list is `BNM`.

**Land:** Lush Forest (big vine oaks, flowering azalea trees, moss, bluebells), Cherry Grove (cherry trees, pink petals), Oasis (pool + grass ring + palms inside the desert),
Red Canyon (terraced plateaus cut by winding slot canyons with banded strata), Snowy Taiga, Old Growth Taiga (giant 2x2 spruce, podzol, berry bushes), Glacier Peaks (snow / packed ice / blue ice),
Bamboo Jungle, Flower Meadow, Stony Shore (cold gravel coast with boulders), Tropical Beach (pale coral sand + palms), Volcano (basalt cone, ash, obsidian rim, lava crater).

**Sea:** the sea floor now has sand bars, ridges and deep trenches. Warm Ocean (lagoons, tropical islands with palms), Coral Reef (coral trees / domes / tubes in 5 colours, fans, sea pickles, seagrass),
Kelp Forest (cold sea, tall kelp), Frozen Ocean (icebergs), Deep Ocean (trenches, clay), plus sunken ruins (prismarine + sea lanterns) next to the shipwrecks.

**Mechanics:** underwater plants (ids 110-117) live inside the water body: water faces next to them are hidden, you can still swim through them, breaking one leaves water (not an air pocket),
they sway gently in the shader. Magma blocks and sea lanterns are self-lit like lava.

## World-size scaling (radius 200 - 10,000,000)
`InitWorld` sets `BSC` (biome-region size, ~sqrt of radius), `LSC` (mountain / river / ocean-relief size, ~radius^0.3), `LCN` (continent size, ~radius^0.85) and a taller `HS` / deeper `OD` on big worlds.
Small things (oases, islands, icebergs, coral, ice patches) keep their size. A little small-scale roughness is added back on big worlds so terrain does not turn smooth.
Chunk keys were widened (19/18/19 bits) and block-edit/water/cave keys are now 64-bit hashes, which is what allows radii past 20,000.

## Chunk loading
Worker threads (cores - 2, max 14) do both jobs, meshing first: block data generation (terrain, caves, ores, trees, structures) and meshing
(faces, skylight, ambient occlusion). A chunk is meshed only once its 26 neighbours have block data, so its lighting is right the first time
(no second relight pass). The main thread only uploads finished meshes, so loading costs it almost nothing. Edited chunks are meshed by the
workers first of all (the old mesh stays drawn until the new one arrives, a frame or two later): meshing them on the main thread cost ~4 ms
a chunk, up to ~20 ms an edit. The scan for which chunks to load also runs in the background. Chunks behind you are
meshed too (at lower priority), so turning around doesn't show holes.
Measured (render distance 12, 2967 chunks): everything generated and meshed 3.5 s after start, 0 ms of meshing on the main thread
(before: 1446 visible chunks meshed on the main thread at about 2 ms each, inside a 5-9 ms per-frame budget).
Thread safety: terrain result slots and the block-lookup scratch values (`P*`, `N*`, `W*` results, the one-entry chunk cache) are
`[ThreadStatic]`, workers find chunks through a `ConcurrentDictionary` mirror (`chunkMap`), player edits and water levels are read under locks,
and each chunk is claimed through `Chunk.gst` (generation) / `Chunk.mst` (meshing).

## The screen

* **Top middle**: the compass; under it latitude and longitude, the body, the time of day, the season and the ground; the time warp.
* **Top right** (`UI/Gauges.cs`): dials for the air's pressure (green: good to breathe, yellow: thin, red: none), the temperature and the radiation, with the good part of each marked; under them what the air is made of
  as a bar with its shares (with a pointer on the screen, E or Esc open: the mouse over it shows all of it with its mass), the room one is in (sealed, or where it leaks), what is wrong with the air, what heat is felt.
* **Bottom** in a seat or flying free in space (`UI/FlightHud.cs`, VESSELS.md section 75): the ball with the ways to fly, the ship on its left, its orbit or the landing on its right.
* **Two screens for a ship** (VESSELS.md section 79). **M, the map: where to, and how.** Its panel has two pages, MISSION (another world, dock, land, another orbit, one's own burns: a target, a yes or no, one button)
  and ABOUT (the world picked). In a car, a boat, a helicopter, a plane or an airship it asks for a place instead, GO TO A PLACE, and the autopilot drives, sails or flies there (VESSELS.md section 90; **P**: down right here). **Tab, the ship: is it all right?** Its stages and tanks, engines, cabin, power.
* **E, VESSELS**: ready-made vessels with pictures (`UI/VesselsTab.cs`, VESSELS.md section 78): a click builds one into the world, SIT IN IT goes to its seat, TAKE IT AWAY takes it out again.
* **Top left**: only what has no gauge: mode, height, FPS, the block looked at, wings, rotors, parachutes and the like. **F3** adds the technical numbers (chunks, LOD, face, band, block).
