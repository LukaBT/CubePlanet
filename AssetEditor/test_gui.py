"""
Builds the editor's windows without showing them (the main window is withdrawn before Tk ever draws it) and drives the Block 3D tab
through the same methods its buttons call: python AssetEditor/test_gui.py
"""
import copy
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import asset_editor as ae  # noqa: E402
import block3d as b3  # noqa: E402

fails = 0
def check(ok, what):
    global fails
    print(("ok   " if ok else "FAIL ") + what)
    if not ok: fails += 1

app = ae.App(); app.withdraw()
try:
    app.project, _ = ae.load_project(ae.GAME_ASSETS); app.build_tabs()
    titles = [app.nb.tab(i, "text") for i in range(len(app.tabs))]
    T = lambda title: app.tabs[titles.index(title)]
    check("Block 3D" in titles and "Entity Textures" in titles and "Sounds" in titles and "Recipes" in titles and "Entities" in titles, f"tabs: {', '.join(titles)}")
    des = T("Block 3D"); p = app.project
    door_id = next(i for i, d in p.defs["block"].items() if d["id_name"] == "oak_door")
    des.cur = door_id; des.load()
    check(des.v["model"].get() == "boxes" and des.v["rotation"].get() == "horizontal" and des.v["behavior"].get() == "door", "door loads into the form")
    check(set(des.sv) == {"half", "open", "facing"}, f"preview state controls: {sorted(des.sv)}")
    des.sv["open"][0].set("true"); des.update_preview()
    check(des._ph is not None, "preview renders the open door")
    check("4 / 16" in des.l_bits.cget("text"), f"bit counter: {des.l_bits.cget('text')}")
    # edit a copy of stone: preset, field, part, render flag, sound, icon
    sid = max(p.defs["block"]) + 1; p.defs["block"][sid] = copy.deepcopy(next(d for d in p.defs["block"].values() if d["id_name"] == "stone"))
    p.defs["block"][sid].update(id=sid, id_name="test_block")
    des.refresh(); des.cur = sid; des.load()
    des.c_preset.set("Stairs (joining, upside down)"); des.apply_preset()
    check(b3.defn(p.defs["block"][sid])["rotation"] == "horizontal" and len(b3.defn(p.defs["block"][sid])["boxes"]) == 2, "stairs preset applied")
    for k, v in {"name": "power", "type": "integer", "min": "0", "max": "15", "default": "0", "storage": "packed"}.items(): des.fv[k].set(v)
    des.field_set()
    check(b3.schema(p.defs["block"][sid])[1] == 10, f"integer 0..15 + facing + half + shape = 10 bits ({des.l_bits.cget('text')})")
    for k, v in {"name": "big", "type": "integer", "min": "0", "max": "70000", "storage": "packed"}.items(): des.fv[k].set(v)
    des.field_set()
    check("16" in des.l_bits.cget("text") and str(des.l_bits.cget("foreground")) == "#a00", "over 16 bits is flagged")
    des.flb.selection_clear(0, "end"); des.flb.selection_set(1); des.field_remove()
    des.pv["x"].set("0"); des.pv["y"].set("1"); des.pv["z"].set("0"); des.pv["state"].set('{"power": 1}'); des.part_add()
    check(b3.defn(p.defs["block"][sid])["multiblock"]["parts"][0]["offset"] == [0, 1, 0], "multiblock part added")
    des.v["render.sway"].set("plant"); des.changed("render.sway")
    check(b3.defn(p.defs["block"][sid])["render"]["sway"] == "plant", "render flag written")
    des.v_texmode.set("six faces"); des.tex_mode()
    check(all(n in p.defs["block"][sid]["textures"] for n in b3.FACE_NAMES), "six-face texture slots filled from the current look")
    # icon for an item placing a real block
    fid = next(i for i, d in p.defs["block"].items() if d["id_name"] == "furnace"); des.cur = fid; des.load()
    iid = next(i for i, d in p.defs["item"].items() if d["id_name"] == "furnace"); before = p.tex["item"][iid]["img"].tobytes()
    des.make_icon()
    check(p.tex["item"][iid]["img"].tobytes() == before, "furnace icon regenerated identically")
    # list tabs
    T("Sounds").refresh(); T("Recipes").refresh(); T("Entities").refresh(); T("Entity Textures").refresh()
    check(T("Sounds").lb.size() == len(p.extra["sound"]) and T("Recipes").lb.size() == len(p.extra["recipe"]) and T("Entity Textures").lb.size() == len(p.tex["entity"]), "sounds, recipes and entity skins listed")
    # hardness, tools, which sound for what, recipes made by hand
    br = T("Breaking"); br.refresh(); ids = [str(i) for i, d in p.defs["block"].items() if d["id_name"] in ("dirt", "stone")]; br.t.tv.selection_set(ids); br.v["hardness"].set("2.5"); br.set("hardness"); br.v["tool"].set("shovel"); br.set("tool"); br.v["needs"].set("iron"); br.set("needs")
    got = [b3.defn(p.defs["block"][int(i)]) for i in ids]; check(len(br.t.tv.get_children()) == len(p.defs["block"]) and all(d["hardness"] == 2.5 and d["tool"] == "shovel" and d["needs"] == "iron" for d in got) and br.t.tv.set(ids[0], "hand") == "never" and br.t.tv.set(ids[0], "iron") == "1.7", "hardness, tool and least grade set for two blocks at once, the seconds with them")
    br.tv["name"].set("multimeter"); br.tv["kind"].set("axe"); br.tv["grade"].set("iron"); br.tv["speed"].set("5"); br.set_tool(); check(b3.defn(next(d for d in p.defs["item"].values() if d["id_name"] == "multimeter"))["tool"] == {"kind": "axe", "grade": "iron", "speed": 5}, "any item can be made a tool")
    su = T("Sound uses"); su.t.tv.selection_set(["stone"]); su.v["step"].set("wood_step"); su.set("step"); check(next(m for m in p.extra["material"] if m["id_name"] == "stone")["step"] == "wood_step", "a step on stone sounds like wood")
    su.kind.set("event"); su.show(); su.t.tv.selection_set(["dock"]); su.v["sound"].set("undock"); su.set("sound"); su.t.tv.selection_set(["wind"]); su.v["sound"].set("dock"); su.set("sound"); ev = {e["id_name"]: e["sound"] for e in p.extra["event"]}
    check(ev["dock"] == "undock" and ev["wind"] == "wind" and "rain" in su.choices("sound") and "dock" not in su.choices("sound"), "docking gets another sound; the wind takes only one that goes on")
    su.kind.set("block"); su.show(); i = next(str(i) for i, d in p.defs["block"].items() if d["id_name"] == "chest"); su.t.tv.selection_set([i]); su.v["break"].set("metal_break"); su.set("break"); check(b3.defn(p.defs["block"][int(i)])["sounds"]["break"] == "metal_break" and su.t.tv.set(i, "break") == "metal_break", "a chest breaks with a sound of its own")
    rc = T("Recipes"); rc.cur = next(i for i, r in enumerate(rc.items) if r["id_name"] == "torch"); rc.lb.selection_clear(0, "end"); rc.lb.selection_set(rc.cur); rc.on_select(); was = copy.deepcopy(rc.items[rc.cur]); rc.apply(); same = rc.items[rc.cur] == was; rc.vars["in"].set("2 stick, 1 #planks"); rc.apply(); check(same and rc.items[rc.cur]["in"] == [["stick", 2], ["#planks", 1]], "a recipe made by hand is read and changed in words")
    gd = T("Guide"); gd.refresh(); i = next(str(i) for i, d in p.defs["item"].items() if d["id_name"] == "stick"); gd.t.tv.selection_set([i]); gd.v["about"].set("For handles."); gd.set("about"); gd.v["with"].set("bucket, anvil"); gd.set("with"); d = b3.defn(p.defs["item"][int(i)]); ok = d["about"] == "For handles." and d["with"] == ["bucket", "anvil"]
    gd.v["with"].set("nothing_like_it"); gd.set("with"); bad = "nothing_like_it" in gd.say.cget("text"); gd.v["about"].set("5 $"); gd.set("about"); check(ok and bad and "$" in gd.say.cget("text") and d["about"] == "For handles." and d["with"] == ["bucket", "anvil"], "the guide's words for an item are set; unknown items and letters the game has not are refused")
    gd.v["with"].set(""); gd.set("with"); gd.steps.selection_set("1"); gd.pick_step(); gd.sv["name"].set("Bench"); gd.set_step(); check("with" not in d and p.extra["step"][1]["name"] == "Bench" and p.extra["step"][1]["opens"] == ["workbench"], "a step of the tech tree gets another name")
    import json, tempfile; out = tempfile.mkdtemp(); p.save(out, project=False); rcp = json.load(open(os.path.join(out, "recipe_definitions.txt"), encoding="utf-8")); check(len(rcp["steps"]) == len(p.extra["step"]) > 5 and len(rcp["recipes"]) == len(p.extra["recipe"]), "recipes and steps are saved together"); snd = json.load(open(os.path.join(out, "sound_definitions.txt"), encoding="utf-8")); q, _ = ae.load_project(out); check(len(snd["sounds"]) > 80 and len(snd["materials"]) == 10 and len(snd["events"]) > 30 and q.extra["event"] == p.extra["event"] and q.extra["material"] == p.extra["material"], "all three lists of the sound file are saved and read again")
finally:
    app.destroy()
print("GUI TEST " + ("OK" if fails == 0 else f"FAILED ({fails})"))
sys.exit(1 if fails else 0)
