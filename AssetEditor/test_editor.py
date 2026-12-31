"""
Headless checks of the Asset Editor (no window is opened):
  python AssetEditor/test_editor.py [export_dir]
Loads the game's Assets folder, checks the 3D rules against what the game does, renders block icons, loads an old 2D project if one is
around, and exports every file to export_dir (default: a temp folder) so the game can be run on the export:
  CubePlanet --assets <export_dir> --selftest   /   --fingerprint
"""
import os
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import asset_editor as ae  # noqa: E402
import block3d as b3  # noqa: E402
import editor3d_tabs  # noqa: E402

fails = 0
def check(ok, what):
    global fails
    print(("ok   " if ok else "FAIL ") + what)
    if not ok: fails += 1

p, warnings = ae.load_project(ae.GAME_ASSETS)
blocks = {d["id_name"]: d for d in p.defs["block"].values()}
items = {d["id_name"]: d for d in p.defs["item"].values()}
check(len(blocks) >= 128 and len(items) >= 133 and len(p.tex["entity"]) >= 30, f"game assets load: {len(blocks)} blocks, {len(items)} items, {len(p.defs['ui'])} UIs, "
      f"{len(p.extra['recipe'])} recipes, {len(p.extra['sound'])} sounds ({len(warnings)} notes)")
snd = [f for s in p.extra["sound"] for f in s["files"]]
check(len(snd) > 200 and all(os.path.exists(os.path.join(ae.GAME_ASSETS, *f.split("/"))) for f in snd) and not any("sound_definitions" in w for w in warnings), f"all {len(snd)} sound files are in Assets")
# ---- which sound goes with what: every sound the game's code plays by name stands in the list, and none there is not played
import glob, re  # noqa: E402
code = "".join(open(f, encoding="utf-8").read() for d in ("Blocks", "Energy", "Entities", "Items", "Physics", "Sounds", "UI", "Vessels", "Worlds") for f in glob.glob(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", d, "**", "*.cs"), recursive=True))
code = re.sub(r"///.*", "", code); played = {n for m in re.finditer(r"\b(?:Play|Hold|Ui|Hum|Air|Event)\((?:[^\"();]|\([^()]*\))*\"([a-z_]+)\"", code) for n in [m.group(1)]} | set(re.findall(r'"([a-z_]+)"', re.search(r"kindName = \{(.*?)\}", code).group(1)))
events = {e["id_name"] for e in p.extra["event"]}
check(played == events and len(events) > 30, f"the {len(events)} things the game makes a sound for are all in the list of sound uses (not in it: {sorted(played - events)}, never played: {sorted(events - played)})")
import game_tabs as gt  # noqa: E402
said = [b3.defn(d) for d in p.defs["item"].values()]; known = {d["id_name"] for d in p.defs["item"].values()}
check(all(d.get("about") and not set((d["about"] + d.get("found", "")).upper()) - gt.FONT and set(d.get("with", [])) <= known for d in said) and all(set(s["opens"]) <= known for s in p.extra["step"]) and len(p.extra["step"]) > 5, f"the guide says something of all {len(said)} items, in letters the game has")
game = lambda f, w: re.findall(r'"([a-z]*)"', re.search(w + r" = \{(.*?)\}", open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Items", f), encoding="utf-8").read()).group(1))
check(game("Digging.cs", "Kinds") == gt.TOOLS and game("Digging.cs", "Grades") == gt.GRADES and game("Crafting.cs", "Stations") == editor3d_tabs.STATIONS, "tools, grades and stations are the game's")
check(gt.seconds(blocks["iron_ore"]) is None and gt.seconds(blocks["iron_ore"], "pickaxe", "stone", 4) < 2 and gt.seconds(blocks["stone"]) == 4, "the Breaking table's seconds: iron ore not by hand, stone in 4")
tex = lambda tid: p.tex["block"][tid]["img"] if tid in p.tex["block"] else None

# ---- the 3D rules match the game
door = blocks["oak_door"]
_, bits = b3.schema(door)
check(bits == 4, f"door packs half + open + facing into {bits} bits")
v = b3.variant(door, {"half": "lower", "open": True, "facing": "north"})
check(v["boxes"][0][0] == (0, 0, 0, .1875, 1, 1), f"open door box {v['boxes'][0][0]}")
v = b3.variant(door, {"half": "upper", "open": False, "facing": "north"})
check(v["faces"][4] == ae_tex if (ae_tex := door["properties"]["definition"]["geometry"]["state_overrides"][0]["textures"]["all"]) else False, "upper door half uses its own texture")
st = b3.variant(blocks["oak_stairs"], {"facing": "east"})
hi = [b for b, _ in st["boxes"] if b[1] >= .5][0]
check(hi[0] >= .5 and hi[3] == 1, f"stairs facing east: high box on the east side {hi}")
fu = blocks["furnace"]
sh = b3.variant(blocks["shaft"], {"facing": "up"}); wt = b3.variant(blocks["wind_turbine"], {"facing": "east"})
check(abs(sh["moving"][0]["axis"][1]) == 1 and wt["moving"][0]["pivot"][0] > 1 and len(wt["moving"][0]["boxes"]) == 5, "moving parts turn with the facing (shaft up, turbine east)")
tx = lambda t: None
a0, a1 = b3.block_picture(blocks["wind_turbine"], tx, 64, None, 0.0), b3.block_picture(blocks["wind_turbine"], tx, 64, None, 0.6)
check(a0.getbbox() is not None and a0.tobytes() != a1.tobytes(), "turbine preview draws its blades and they turn with the angle")
check(b3.variant(fu, {"lit": False, "facing": "south"})["faces"][4] == fu["textures"]["north"], "furnace facing south shows its front on the south face")
check(b3.variant(fu, {"lit": True, "facing": "north"})["faces"][5] != fu["textures"]["north"], "lit furnace front texture (state override)")
check(b3.schema(blocks["water"])[1] == 3, "water level 1..8 needs 3 bits")
check(b3.faces_of(b3.flatten(blocks["oak_log"]["textures"]))[2] != b3.faces_of(b3.flatten(blocks["oak_log"]["textures"]))[0], "log top differs from side")

# ---- item icons: block items are drawn by the game, only "texture" items stay in the item atlas
check(p.icon_kind(items["stone"]["id"]) == "model" and p.icon_kind(items["oak_stairs"]["id"]) == "model", "cube / boxes blocks get model icons")
check(p.icon_kind(items["poppy"]["id"]) == "sprite" and p.icon_kind(items["vine"]["id"]) == "sprite", "plants and vines get flat sprite icons")
check(p.icon_kind(items["oak_door"]["id"]) == "texture" and p.icon_kind(items["coal"]["id"]) == "texture", "the door and plain items keep their own picture")
ids = [int(l.split()[0]) for l in p.tex_defs_text("item").splitlines()[3:]]
check(items["stone"]["id"] not in ids and items["oak_door"]["id"] in ids and items["coal"]["id"] in ids, "item atlas lists only texture items")
check(p.tex["item"][items["furnace"]["id"]].get("generated") and p.tex["item"][items["furnace"]["id"]]["img"].getbbox() is not None, "editor shows a preview for model icons")

# ---- UI definitions: the compressor screen (number box, buttons, placeholders) has no problems and previews; mistakes are found
uis = {d["id_name"]: d for d in p.defs["ui"].values()}
cmp_ui = uis["compressor"]
probs_all = {n: ae.ui_problems(d, uis) for n, d in uis.items()}
shapes = ae.ui_preview(cmp_ui, uis)
check(not any(probs_all.values()), f"every game UI is free of problems ({len(uis)} UIs){'' if not any(probs_all.values()) else ': ' + str({k: v for k, v in probs_all.items() if v})}")
check(any(s[0] == "text" and "{target}" not in s[3] and "bar" in s[3] for s in shapes) and sum(1 for w in cmp_ui["widgets"] if w["type"] == "button") >= 8
      and any(w["type"] == "number_input" for w in cmp_ui["widgets"]), f"compressor UI previews its number box and buttons ({len(shapes)} shapes)")
bad = {"window": {"width": 100, "height": 50}, "widgets": [{"type": "slider", "id_name": "a"}, {"type": "number_input", "id_name": "n", "key": "target", "min": 5, "max": 1, "position": {"x": 90, "y": 0}, "size": {"width": 40, "height": 12}},
       {"type": "button", "id_name": "b", "text": "{block.on", "action": "explode", "position": {"x": 0, "y": 0}}, {"type": "ui_panel", "id_name": "b", "position": {"x": 0, "y": 0}, "ui_id": {"id_name": "nope"}}]}
bp = ae.ui_problems(bad, uis)
check(len(bp) >= 7 and any("unknown widget type" in x for x in bp) and any("min must" in x for x in bp) and any("action" in x for x in bp)
      and any("outside" in x for x in bp) and any("unknown UI" in x for x in bp) and any("twice" in x for x in bp) and any("unbalanced" in x for x in bp), f"UI mistakes are found ({len(bp)}: {'; '.join(bp)})")
grid_ui = {"window": {"width": 100, "height": 60}, "widgets": [{"type": "recipe_grid", "id_name": "g", "columns": 12, "rows": 2, "position": {"x": 0, "y": 0}}]}
gp = ae.ui_problems(grid_ui, uis); asm = uis["assembler"]
check(any("outside" in x for x in gp) and not ae.ui_problems(asm, uis) and sum(1 for s in ae.ui_preview(asm, uis) if s[0] == "rect" and s[3] == 17) == 72,
      f"a recipe grid wider than its window is found ({gp}); the assembler's 12 x 6 grid previews")
pv = ae.ui_preview(uis["chest"], uis)
check(sum(1 for s in pv if s[0] == "rect" and s[3] == 18) == 27 + 27 + 10, f"chest preview draws its 27 slots and the embedded player inventory ({len(pv)} shapes)")

# ---- the Block 3D tab offers every behaviour the game knows
import re  # noqa: E402
game_beh = re.findall(r'\["([a-z_0-9]+)"\] = \(\) =>', open(os.path.join(ae.ROOT, "..", "Blocks", "Behaviors", "BlockBehavior.cs"), encoding="utf-8").read())
check(game_beh and len(game_beh) > 60 and set(game_beh) == set(b3.BEHAVIORS) - {""}, f"editor behaviour list matches the game's ({len(game_beh)}; missing {sorted(set(game_beh) - set(b3.BEHAVIORS))}, extra {sorted(set(b3.BEHAVIORS) - set(game_beh) - {''})})")

# ---- a preset on a copy
import copy  # noqa: E402
d = b3.apply_preset(copy.deepcopy(blocks["stone"]), "Door (2 tall, opens)")
check(d["properties"]["definition"]["behavior"] == "door" and "half" in d["properties"]["instance_state"] and b3.schema(d)[1] == 4, "door preset adds behaviour, parts and state")

# ---- old 2D projects still load
old = os.path.normpath(os.path.join(ae.ROOT, "..", "..", "refs", "AssetEditor", "projects", "Game"))
if os.path.isdir(old):
    p2, w2 = ae.load_project(old)
    check(len(p2.tex["block"]) > 0 and p2.extra["recipe"] == [], f"old 2D project loads ({len(p2.tex['block'])} block textures, {len(w2)} notes)")

# ---- entities: every game entity passes the editor's rules (the same the game checks); mistakes are found; the preview draws the model
import editor3d_tabs as et  # noqa: E402
ents = {d["id_name"]: d for d in p.extra["entity"]}
probs = {n: et.entity_problems(d, p, p.extra["entity"]) for n, d in ents.items()}
check({"player", "item", "arrow", "deer"} <= set(ents) and not any(probs.values()), f"game entities load and pass the rules ({', '.join(ents)}){'' if not any(probs.values()) else ': ' + str(probs)}")
bad = copy.deepcopy(ents["deer"]); bad["id"] = ents["item"]["id"]; bad["id_name"] = "deer2"; bad["properties"]["definition"]["behavior"] = "dragon"
bad["properties"]["definition"]["model"]["texture"] = "no_such_skin"; bad["properties"]["definition"]["drops"] = [{"id_name": "unobtainium"}]
bad["properties"]["definition"]["hitbox"]["height"] = 0
bi = copy.deepcopy(ents["item"]); bi["properties"]["instance_state"] = {}
bp = et.entity_problems(bad, p, p.extra["entity"]) + et.entity_problems(bi, p, [])
check(len(bp) == 6 and any("twice" in x for x in bp) and any("behavior" in x for x in bp) and any("not an entity texture" in x for x in bp) and any("unknown item" in x for x in bp)
      and any("hitbox" in x for x in bp) and any("inventory field" in x for x in bp), f"entity mistakes are found ({len(bp)}: {'; '.join(bp)})")
ip = {d["id_name"]: et.item_entity_problems(d, p) for d in p.defs["item"].values()}
check(not any(ip.values()) and {"bow", "arrow", "rabbit_spawner", "duck_spawner"} <= set(items), f"bows and spawners name real entities{'' if not any(ip.values()) else ': ' + str({k: v for k, v in ip.items() if v})}")
bow = copy.deepcopy(items["bow"]); bow["properties"]["definition"].update(projectile="base:deer", ammo="base:nothing")
sp = copy.deepcopy(items["rabbit_spawner"]); sp["properties"]["definition"]["entity"] = "base:unicorn"
bb = et.item_entity_problems(bow, p) + et.item_entity_problems(sp, p)
check(len(bb) == 3, f"a bow shooting a deer, unknown ammo and a spawner of an unknown entity are found ({'; '.join(bb)})")
check({"rabbit", "boar", "goat", "duck"} <= set(ents) and ents["rabbit"]["properties"]["definition"].get("hop") and ents["arrow"]["properties"]["definition"].get("pickup_item"), "animals and the arrow's pickup item are in the entity file")
game_biomes = re.findall(r'"([A-Z][A-Za-z ]+)"', re.search(r"BNM = \{(.*?)\};", open(os.path.join(ae.ROOT, "..", "Generation", "Terrain.cs"), encoding="utf-8").read(), re.S).group(1))
check(len(game_biomes) > 40 and game_biomes == et.BIOMES, f"editor biome list matches the game's ({len(game_biomes)} biomes)")
animals = [e for e in p.extra["entity"] if e["properties"]["definition"].get("behavior") == "animal"]
check(len(animals) >= 30 and all(e["properties"]["definition"].get("spawn") for e in animals), f"{len(animals)} animals, all with spawn rules")
bn = copy.deepcopy(ents["wolf"]); d2 = bn["properties"]["definition"]
d2["needs"]["foods"].append({"block": "base:moon_cheese", "kg": 1}); d2["needs"]["hunts"].append("base:unicorn"); d2["needs"]["drinks"] = []
d2["spawn"]["biomes"].append("Atlantis"); d2["spawn"]["group"] = [3, 1]; d2["spawn"]["on"] = "sky"; bn["id_name"] = "wolf2"; bn["id"] = 999
nb = et.entity_problems(bn, p, p.extra["entity"])
check(len(nb) == 6 and any("moon_cheese" in x for x in nb) and any("unicorn" in x for x in nb) and any("no drinks" in x for x in nb) and any("Atlantis" in x for x in nb)
      and any("group" in x for x in nb) and any("spawn.on" in x for x in nb), f"needs / spawn mistakes are found ({len(nb)}: {'; '.join(nb)})")
gp = {d["id_name"]: et.block_growth_problems(d, p) for d in p.defs["block"].values()}
grown = [n for n, d in blocks.items() if d["properties"]["definition"].get("growth")]
check(not any(gp.values()) and {"grass", "oak_log", "sand"} <= set(grown), f"{len(grown)} blocks have growth rules and pass{'' if not any(gp.values()) else ': ' + str({k: v for k, v in gp.items() if v})}")
pp = {d["id_name"]: et.block_physical_problems(d) for d in p.defs["block"].values()}
check(not any(pp.values()) and blocks["stone"]["properties"]["definition"]["airtight"] is True and blocks["chest"]["properties"]["definition"]["airtight"] is False,
      f"every block has a mass and says whether it is airtight{'' if not any(pp.values()) else ': ' + str({k: v for k, v in pp.items() if v})}")
bp = copy.deepcopy(blocks["stone"]); del bp["properties"]["definition"]["airtight"]; bp["properties"]["definition"]["mass"] = 0
del bp["properties"]["definition"]["drag_cd"]; bp["properties"]["definition"]["crash_speed"] = -1
check(len(et.block_physical_problems(bp)) == 4, "a block without airtight, mass, drag_cd and crash speed is reported")
eng = copy.deepcopy(blocks["rocket_engine"]); eng["properties"]["definition"]["engine"]["isp_sea"] = 900; eng["properties"]["definition"]["engine"]["fuel"] = "petrol"
check(not et.block_physical_problems(blocks["rocket_engine"]) and len(et.block_physical_problems(eng)) == 2, "rocket engine keys are checked (Isp, propellant)")
bg = copy.deepcopy(blocks["grass"]); g2 = bg["properties"]["definition"]["growth"]
g2["spreads_into"].append("base:moon_dust"); g2["sprouts"].append({"block": "base:space_tulip", "weight": 1}); g2["sprout_in"] = "lava"; g2["sprout_max"] = 40
gb = et.block_growth_problems(bg, p)
check(len(gb) == 4, f"growth mistakes are found ({'; '.join(gb)})")
pv = et.entity_preview(ents["deer"], p)
check(pv.size == (440, 220) and len(set(pv.getdata())) > 6, f"the deer model previews ({len(set(pv.getdata()))} colours)")

# ---- export everything
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(tempfile.gettempdir(), "cubeplanet_editor_export")
import shutil  # noqa: E402
if os.path.isdir(out): shutil.rmtree(out)
p.save(out, project=False)
names = sorted(os.listdir(out))
counts = {k: len([f for f in os.listdir(os.path.join(out, k + "_textures")) if f.endswith(".png")]) for k in ("block", "item", "entity")}
check(all(os.path.isfile(os.path.join(out, k + "_texture_definitions.txt")) for k in ("block", "item", "entity")) and not any(n.endswith("atlas.png") for n in names)
      and counts["block"] >= 280 and counts["item"] >= 90 and counts["entity"] >= 30, f"export wrote 3 texture folders with their definitions, no atlases ({counts})")
# ---- round trip: the export holds exactly the game's files (same definitions, same texture names in the same order, same pictures)
import json  # noqa: E402
def j(d, f): return ae.loads_tolerant(open(os.path.join(d, f), encoding="utf-8").read())
same = {f: j(out, f) == j(ae.GAME_ASSETS, f) for f in ("entity_definitions.txt", "block_texture_definitions.txt", "item_texture_definitions.txt", "entity_texture_definitions.txt")}
tex_refs = lambda d: {b["id_name"]: b.get("textures") for b in j(d, "block_definitions.txt")["blocks"]}
same["block texture references"] = tex_refs(out) == tex_refs(ae.GAME_ASSETS)
same["items (any order)"] = sorted(map(json.dumps, j(out, "item_definitions.txt")["items"])) == sorted(map(json.dumps, j(ae.GAME_ASSETS, "item_definitions.txt")["items"]))
check(all(same.values()), f"exported texture lists, texture references, items and entities equal the game's ({', '.join(f for f, v in same.items() if not v) or 'all equal'})")
from PIL import ImageChops  # noqa: E402
diff = [f"{k}/{f}" for k in ("block", "item", "entity") for f in os.listdir(os.path.join(ae.GAME_ASSETS, k + "_textures"))
        if not os.path.exists(os.path.join(out, k + "_textures", f))
        or ImageChops.difference(ae.Image.open(os.path.join(out, k + "_textures", f)).convert("RGBA"), ae.Image.open(os.path.join(ae.GAME_ASSETS, k + "_textures", f)).convert("RGBA")).getbbox()]
check(not diff, f"exported pictures equal the game's ({len(diff)} differ: {diff[:5]})")
p2, w2 = ae.load_project(out)
check(len(p2.tex["entity"]) == len(p.tex["entity"]) and p2.block_tex_names(p2.defs["block"][1]) == p.block_tex_names(p.defs["block"][1]), "the export loads back (entity skins, block texture names)")
print("EDITOR TEST " + ("OK" if fails == 0 else f"FAILED ({fails})"))
sys.exit(1 if fails else 0)
