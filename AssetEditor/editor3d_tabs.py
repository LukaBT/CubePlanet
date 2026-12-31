"""
Cube Planet tabs of the Asset Editor: Block 3D (model, face textures with thumbnails, render flags, geometry presets, rotation, behaviour,
UI, sounds, instance-state fields with the 16-bit check, multiblock parts, a 3D preview per state, item icon from the block) and simple
list editors for sounds and recipes, and the entity editor (form, model preview, the game's rules). They edit the project's definition dicts directly; the JSON tabs show the result.
"""
import copy
import json
import os
import tkinter as tk
from tkinter import ttk, messagebox, simpledialog

try: import winsound  # (Windows: the Sounds tab plays its files)
except ImportError: winsound = None

from PIL import Image, ImageDraw, ImageTk

import block3d as b3


def _set(root, path, value):
    parts = path.split(".")
    for part in parts[:-1]:
        if not isinstance(root.get(part), dict): root[part] = {}
        root = root[part]
    if value is None:
        root.pop(parts[-1], None)
    else: root[parts[-1]] = value


def _get(root, path, default=None):
    for part in path.split("."):
        if not isinstance(root, dict) or part not in root: return default
        root = root[part]
    return root


class BlockDesigner(ttk.Frame):
    """Block 3D tab."""
    TEX_MODES = {"all": ["all"], "top / side / bottom": ["top", "side", "bottom"], "six faces": b3.FACE_NAMES}

    def __init__(self, master, app):
        super().__init__(master)
        self.app, self.cur, self.ids, self.thumbs, self.loading = app, None, [], {}, False
        self._build()
        self.refresh()

    @property
    def p(self): return self.app.project
    @property
    def d(self): return self.p.defs["block"].get(self.cur)

    # ---------------------------------------------------------------- layout
    def _build(self):
        left = ttk.Frame(self); left.pack(side="left", fill="y", padx=4, pady=4)
        self.v_filter = tk.StringVar(); self.v_filter.trace_add("write", lambda *_: self.refresh())
        ttk.Entry(left, textvariable=self.v_filter).pack(fill="x")
        self.lb = tk.Listbox(left, width=28, exportselection=False, font=("Courier", 10)); self.lb.pack(fill="y", expand=True)
        self.lb.bind("<<ListboxSelect>>", lambda e: self.on_select())

        mid = ttk.Frame(self); mid.pack(side="left", fill="both", expand=True, padx=4, pady=4)
        f = ttk.LabelFrame(mid, text="Model, rotation, behaviour"); f.pack(fill="x")
        self.v = {}
        def combo(parent, key, label, values, r, c, width=14, readonly=True):
            ttk.Label(parent, text=label).grid(row=r, column=c, sticky="e", padx=2)
            cb = ttk.Combobox(parent, values=values, width=width, state="readonly" if readonly else "normal")
            cb.grid(row=r, column=c + 1, sticky="w", pady=1); cb.bind("<<ComboboxSelected>>", lambda e, k=key: self.changed(k))
            if not readonly: cb.bind("<Return>", lambda e, k=key: self.changed(k))
            self.v[key] = cb; return cb
        combo(f, "model", "model", b3.MODELS, 0, 0); combo(f, "attach", "attach", ["", "vine", "pod"], 0, 2)
        combo(f, "rotation", "rotation", b3.ROTATIONS, 0, 4); combo(f, "placement_facing", "placement", ["toward_player", "away"], 1, 0)
        combo(f, "behavior", "behavior", b3.BEHAVIORS, 1, 2); combo(f, "ui_id", "UI (ui_id)", [], 1, 4)

        tf = ttk.LabelFrame(mid, text="Face textures (thumbnails show the default state)"); tf.pack(fill="x", pady=4)
        mf = ttk.Frame(tf); mf.pack(fill="x")
        self.v_texmode = tk.StringVar(value="all")
        for m in self.TEX_MODES:
            ttk.Radiobutton(mf, text=m, value=m, variable=self.v_texmode, command=self.tex_mode).pack(side="left", padx=4)
        self.slot_frame = ttk.Frame(tf); self.slot_frame.pack(fill="x")

        rf = ttk.LabelFrame(mid, text="Render"); rf.pack(fill="x")
        combo(rf, "render.layer", "layer", b3.RENDER_LAYERS, 0, 0); combo(rf, "render.sway", "sway", b3.SWAYS, 0, 2)
        combo(rf, "render.connect_group", "connect group", ["", "leaves", "glass", "ice"], 0, 4, readonly=False)
        combo(rf, "render.emissive", "emissive", ["0", "0.5", "1"], 1, 0, 6, readonly=False)
        self.chk = {}
        for i, (key, label, dflt) in enumerate([("render.casts_shadow", "casts shadow", True), ("waterlogged", "waterlogged", False), ("random_offset", "random offset", True)]):
            var = tk.BooleanVar(value=dflt); self.chk[key] = (var, dflt)
            ttk.Checkbutton(rf, text=label, variable=var, command=lambda k=key: self.changed(k)).grid(row=1, column=2 + i, padx=4, sticky="w")

        bkf = ttk.LabelFrame(mid, text="Breaking (hardness: 1 is stone, 4 s by hand; tool: the quick one; needs: the least grade; all blocks as a table: the Breaking tab)"); bkf.pack(fill="x", pady=4)
        combo(bkf, "hardness", "hardness", ["0.03", "0.15", "0.4", "0.7", "1", "1.5", "3"], 0, 0, 10, readonly=False); combo(bkf, "tool", "tool", ["", "pickaxe", "axe", "shovel"], 0, 2, 10); combo(bkf, "needs", "needs", ["", "stone", "iron", "steel"], 0, 4, 10)
        phf = ttk.LabelFrame(mid, text="Physical (vessels; airtight: the material holds air, the faces its collision boxes cover seal)"); phf.pack(fill="x", pady=4)
        combo(phf, "mass", "mass (kg)", [], 0, 0, 10, readonly=False)
        self.v_air = tk.BooleanVar(value=True)
        ttk.Checkbutton(phf, text="airtight (false: leaves, sand, chests, machines with vents)", variable=self.v_air,
                        command=lambda: self.changed("airtight")).grid(row=0, column=2, padx=8, sticky="w")
        combo(phf, "drag_cd", "drag_cd", ["1.05", "0.3"], 1, 0, 10, readonly=False)
        combo(phf, "crash_speed", "crash speed (m/s)", ["5", "6", "8", "12", "15", "20"], 1, 2, 10, readonly=False)

        gf = ttk.LabelFrame(mid, text="Geometry preset (writes model, boxes, collision / selection; doors and beds also parts and state)")
        gf.pack(fill="x", pady=4)
        self.c_preset = ttk.Combobox(gf, values=list(b3.GEOMETRY_PRESETS_3D), state="readonly", width=24); self.c_preset.current(0)
        self.c_preset.pack(side="left", padx=4); ttk.Button(gf, text="Apply preset", command=self.apply_preset).pack(side="left")

        sf = ttk.LabelFrame(mid, text="Sounds (material: what a step on it and breaking it sound like; the others: sounds of its own, from the Sounds tab)"); sf.pack(fill="x")
        for i, slot in enumerate(b3.SOUND_SLOTS): combo(sf, "sounds." + slot, slot, [], i // 4, i % 4 * 2, 12)

        st = ttk.LabelFrame(mid, text="Instance state fields"); st.pack(fill="both", expand=True, pady=4)
        self.flb = tk.Listbox(st, height=6, exportselection=False, font=("Courier", 9)); self.flb.pack(side="left", fill="both", expand=True)
        self.flb.bind("<<ListboxSelect>>", lambda e: self.field_selected())
        ff = ttk.Frame(st); ff.pack(side="left", fill="y", padx=4)
        self.fv = {k: tk.StringVar() for k in ("name", "type", "default", "values", "min", "max", "slots", "storage")}
        for r, (k, label) in enumerate([("name", "name"), ("type", "type"), ("default", "default"), ("values", "values (a,b,c)"),
                                        ("min", "min"), ("max", "max"), ("slots", "slots"), ("storage", "storage")]):
            ttk.Label(ff, text=label).grid(row=r, column=0, sticky="e")
            if k == "type": ttk.Combobox(ff, textvariable=self.fv[k], values=b3.FIELD_TYPES, state="readonly", width=12).grid(row=r, column=1)
            elif k == "storage": ttk.Combobox(ff, textvariable=self.fv[k], values=["packed", "entity"], state="readonly", width=12).grid(row=r, column=1)
            else: ttk.Entry(ff, textvariable=self.fv[k], width=15).grid(row=r, column=1)
        bf = ttk.Frame(ff); bf.grid(row=8, column=0, columnspan=2)
        ttk.Button(bf, text="Add / update", command=self.field_set).pack(side="left"); ttk.Button(bf, text="Remove", command=self.field_remove).pack(side="left")
        self.l_bits = ttk.Label(ff, text=""); self.l_bits.grid(row=9, column=0, columnspan=2)

        right = ttk.Frame(self); right.pack(side="left", fill="y", padx=4, pady=4)
        self.preview = ttk.Label(right); self.preview.pack()
        self.animate = tk.BooleanVar(value=False); self.angle = 0.0
        ttk.Checkbutton(right, text="Animate moving parts (blades, shafts)", variable=self.animate, command=self.animate_tick).pack(anchor="w")
        self.state_frame = ttk.LabelFrame(right, text="Preview state"); self.state_frame.pack(fill="x", pady=4)
        ttk.Button(right, text="Refresh item icon preview", command=self.make_icon).pack(fill="x")
        mp = ttk.LabelFrame(right, text="Multiblock parts (offset relative to the facing; north = -z)"); mp.pack(fill="x", pady=6)
        self.plb = tk.Listbox(mp, height=4, exportselection=False, font=("Courier", 9)); self.plb.pack(fill="x")
        pf = ttk.Frame(mp); pf.pack(fill="x")
        self.pv = {k: tk.StringVar(value="0") for k in "xyz"}; self.pv["state"] = tk.StringVar(value='{"half": "upper"}')
        for i, k in enumerate("xyz"): ttk.Label(pf, text=k).grid(row=0, column=i * 2); ttk.Entry(pf, textvariable=self.pv[k], width=4).grid(row=0, column=i * 2 + 1)
        ttk.Entry(mp, textvariable=self.pv["state"]).pack(fill="x")
        pb = ttk.Frame(mp); pb.pack(fill="x")
        ttk.Button(pb, text="Add part", command=self.part_add).pack(side="left", expand=True, fill="x")
        ttk.Button(pb, text="Remove part", command=self.part_remove).pack(side="left", expand=True, fill="x")
        self.status = ttk.Label(right, text="", wraplength=260, foreground="#a33"); self.status.pack(fill="x", pady=4)

    # ---------------------------------------------------------------- list / load
    def refresh(self):
        flt = self.v_filter.get().strip().lower()
        self.ids = [i for i in sorted(self.p.defs["block"]) if flt in self.p.defs["block"][i]["id_name"]]
        self.lb.delete(0, "end")
        for i in self.ids: self.lb.insert("end", f"{i:5d}  {self.p.defs['block'][i]['id_name']}")
        self.v["ui_id"]["values"] = [""] + [d["id_name"] for _, d in sorted(self.p.defs["ui"].items())]
        sounds = [""] + [s.get("id_name", "") for s in self.p.extra["sound"]]
        for slot in b3.SOUND_SLOTS: self.v["sounds." + slot]["values"] = [""] + [m["id_name"] for m in self.p.extra["material"]] if slot == "material" else sounds  # (which sound goes with a material: the Sound uses tab)
        if self.cur in self.ids: self.lb.selection_set(self.ids.index(self.cur)); self.load()
        elif self.ids: self.cur = self.ids[0]; self.lb.selection_set(0); self.load()

    def on_select(self):
        sel = self.lb.curselection()
        if sel: self.cur = self.ids[sel[0]]; self.load()

    def load(self):
        d = self.d
        if d is None: return
        self.loading = True
        pd = b3.defn(d)
        for key, cb in self.v.items():
            if key == "ui_id": cb.set(_get(d, "ui_id.id_name", ""))
            elif key.startswith("sounds."): cb.set(_get(pd, key, ""))
            else: cb.set(str(_get(pd, key, {"model": "cube", "rotation": "none", "placement_facing": "toward_player", "render.layer": "opaque" if pd.get("model", "cube") == "cube" else "cutout", "render.sway": "none", "render.emissive": "0"}.get(key, ""))))
        for key, (var, dflt) in self.chk.items(): var.set(bool(_get(pd, key, dflt)))
        self.v_air.set(bool(pd.get("airtight", True)))
        tex = d.get("textures", {}) or {}
        self.v_texmode.set("six faces" if any(n in tex for n in ("north", "south", "east", "west")) else "top / side / bottom" if any(n in tex for n in ("top", "side", "bottom")) else "all")
        self.loading = False
        self.tex_mode(rewrite=False); self.fields_refresh(); self.parts_refresh(); self.state_controls(); self.update_preview()

    # ---------------------------------------------------------------- edits
    def dirty(self):
        self.app.dirty = True; self.fields_refresh(); self.update_preview()

    def changed(self, key):
        if self.loading or self.d is None: return
        d = self.d; pd = d.setdefault("properties", {}).setdefault("definition", {})
        if key in self.chk:
            var, dflt = self.chk[key]; _set(pd, key, None if var.get() == dflt else var.get())
        elif key == "airtight": pd["airtight"] = bool(self.v_air.get())
        elif key == "ui_id":
            n = self.v[key].get(); d.pop("ui_id", None)
            if n: d["ui_id"] = {"namespace": self.p.s["namespace"], "id_name": n}
        else:
            val = self.v[key].get().strip()
            if key == "render.emissive":
                try: val = float(val or 0)
                except ValueError: val = 0.0
                _set(pd, key, val or None)
            elif key == "attach": _set(pd, key, val or None)
            elif key in ("tool", "needs"):
                _set(pd, key, val or None)
                if key == "tool" and not val: _set(pd, "needs", None); self.v["needs"].set("")
                elif key == "needs" and val and not pd.get("tool"): _set(pd, "tool", "pickaxe"); self.v["tool"].set("pickaxe")  # (the game asks for a tool with it)
            elif key in ("mass", "drag_cd", "crash_speed", "hardness"):
                try: _set(pd, key, float(val) if float(val) != int(float(val)) else int(float(val)))
                except ValueError: _set(pd, key, None)
            elif key.startswith("sounds.") or key in ("behavior", "render.connect_group"): _set(pd, key, val or None)
            else: _set(pd, key, val)
            if key == "model" and val == "boxes" and not pd.get("boxes"): pd["boxes"] = [b3.box(0, 0, 0, 1, 1, 1)]
        if key == "rotation": self.state_controls()
        self.dirty()

    def tex_mode(self, rewrite=True):
        for w in self.slot_frame.winfo_children(): w.destroy()
        d = self.d
        if d is None: return
        slots = self.TEX_MODES[self.v_texmode.get()]
        tex = d.setdefault("textures", {}); flat = b3.flatten(tex)
        if rewrite and not self.loading:   # switching mode: fill the new slots from the current look, drop the others
            faces = b3.faces_of(flat); new = {}
            for s in slots: new[s] = faces[b3.FACE_NAMES.index(s)] if s in b3.FACE_NAMES else (faces[0] if s == "side" else faces[2] if s == "all" else faces[b3.FACE_NAMES.index(s)])
            for k in [k for k in tex if not isinstance(tex[k], dict)]: tex.pop(k)
            tex.update(new); flat = b3.flatten(tex); self.app.dirty = True
        names = [f"{i} {t['name']}" for i, t in sorted(self.p.tex["block"].items())]
        for r, s in enumerate(slots):
            ttk.Label(self.slot_frame, text=s, width=7).grid(row=r // 3, column=(r % 3) * 3, sticky="e")
            lab = ttk.Label(self.slot_frame); lab.grid(row=r // 3, column=(r % 3) * 3 + 1)
            cb = ttk.Combobox(self.slot_frame, values=names, state="readonly", width=20); cb.grid(row=r // 3, column=(r % 3) * 3 + 2, padx=(0, 8))
            tid = flat.get(s, b3.texture_of(flat, s) if flat else None)
            if tid in self.p.tex["block"]: cb.set(f"{tid} {self.p.tex['block'][tid]['name']}")
            self.thumb(lab, tid)
            cb.bind("<<ComboboxSelected>>", lambda e, s=s, cb=cb, lab=lab: self.set_slot(s, cb, lab))
        self.update_preview()

    def thumb(self, label, tid):
        im = self.p.tex["block"].get(tid, {}).get("img")
        im = (im or Image.new("RGBA", (16, 16), (255, 0, 255, 255))).resize((32, 32), Image.NEAREST)
        ph = ImageTk.PhotoImage(im); self.thumbs[id(label)] = ph; label.configure(image=ph)

    def set_slot(self, slot, cb, lab):
        tid = int(cb.get().split()[0]); self.d.setdefault("textures", {})[slot] = tid; self.thumb(lab, tid); self.dirty()

    def apply_preset(self):
        if self.d is None: return
        b3.apply_preset(self.d, self.c_preset.get()); self.load(); self.app.dirty = True

    # ---------------------------------------------------------------- instance state
    def fields_refresh(self):
        if self.d is None: return
        ist = self.d.get("properties", {}).get("instance_state", {}) or {}
        self.flb.delete(0, "end")
        for k, f in ist.items():
            bits = b3.field_bits(f) if isinstance(f, dict) else 0
            self.flb.insert("end", f"{k:14s} {f.get('type', '?') if isinstance(f, dict) else '?':9s} {'entity' if bits == 0 else str(bits) + ' bit'}")
        fields, total = b3.schema(self.d)
        auto = " (incl. automatic facing)" if any(n == "facing" for n, _, _ in fields) and "facing" not in ist else ""
        self.l_bits.configure(text=f"packed bits: {total} / 16{auto}", foreground="#a00" if total > 16 else "#070")
        self.status.configure(text="Too many packed state bits: mark big fields storage = entity" if total > 16 else "")

    def field_selected(self):
        sel = self.flb.curselection()
        if not sel: return
        ist = self.d["properties"]["instance_state"]; name = list(ist)[sel[0]]; f = ist[name]
        self.fv["name"].set(name); self.fv["type"].set(f.get("type", "string")); self.fv["default"].set(json.dumps(f.get("default", "")))
        self.fv["values"].set(",".join(map(str, f.get("values", [])))); self.fv["min"].set(str(f.get("min", ""))); self.fv["max"].set(str(f.get("max", "")))
        self.fv["slots"].set(str(f.get("slots", ""))); self.fv["storage"].set(f.get("storage", "packed"))

    def field_set(self):
        if self.d is None: return
        name = self.fv["name"].get().strip()
        if not name: return messagebox.showinfo("State field", "Give the field a name.")
        t = self.fv["type"].get() or "string"; f = {"type": t}
        raw = self.fv["default"].get().strip()
        if raw:
            try: f["default"] = json.loads(raw)
            except ValueError: f["default"] = raw
        if t == "string": f["values"] = [v.strip() for v in self.fv["values"].get().split(",") if v.strip()]
        if t == "integer":
            for k in ("min", "max"):
                if self.fv[k].get().strip(): f[k] = int(self.fv[k].get())
        if t == "inventory": f["slots"] = int(self.fv["slots"].get() or 1)
        if self.fv["storage"].get() == "entity" and t in ("boolean", "string", "integer"): f["storage"] = "entity"
        self.d.setdefault("properties", {}).setdefault("instance_state", {})[name] = f
        self.d["stateless"] = False; self.state_controls(); self.dirty()

    def field_remove(self):
        sel = self.flb.curselection()
        if not sel: return
        ist = self.d["properties"]["instance_state"]; ist.pop(list(ist)[sel[0]])
        if not ist: self.d["stateless"] = True
        self.state_controls(); self.dirty()

    # ---------------------------------------------------------------- multiblock
    def parts_refresh(self):
        self.plb.delete(0, "end")
        for prt in _get(b3.defn(self.d) if self.d else {}, "multiblock.parts", []) or []:
            self.plb.insert("end", f"{prt.get('offset')}  {json.dumps(prt.get('state', {}))}")

    def part_add(self):
        if self.d is None: return
        try: off = [int(self.pv[k].get()) for k in "xyz"]; st = json.loads(self.pv["state"].get() or "{}")
        except ValueError as e: return messagebox.showerror("Part", f"Offset must be integers and state JSON: {e}")
        pd = self.d.setdefault("properties", {}).setdefault("definition", {})
        pd.setdefault("multiblock", {}).setdefault("parts", []).append({"offset": off, "state": st})
        self.parts_refresh(); self.dirty()

    def part_remove(self):
        sel = self.plb.curselection()
        if not sel: return
        parts = b3.defn(self.d)["multiblock"]["parts"]; parts.pop(sel[0])
        if not parts: b3.defn(self.d).pop("multiblock")
        self.parts_refresh(); self.dirty()

    # ---------------------------------------------------------------- preview
    def state_controls(self):
        for w in self.state_frame.winfo_children(): w.destroy()
        self.sv = {}
        if self.d is None: return
        fields, _ = b3.schema(self.d); dv = b3.default_values(self.d)
        for r, (name, f, _) in enumerate(fields):
            vals = [json.dumps(v) if not isinstance(v, str) else v for v in b3.field_values(f)]
            ttk.Label(self.state_frame, text=name).grid(row=r, column=0, sticky="e")
            cb = ttk.Combobox(self.state_frame, values=vals, state="readonly", width=12); cb.grid(row=r, column=1)
            d0 = dv.get(name); cb.set(d0 if isinstance(d0, str) else json.dumps(d0))
            if name == "facing": cb.set("south")
            cb.bind("<<ComboboxSelected>>", lambda e: self.update_preview()); self.sv[name] = (cb, f)

    def preview_state(self):
        st = {}
        for name, (cb, f) in getattr(self, "sv", {}).items():
            v = cb.get(); st[name] = v if f.get("type", "string") == "string" or name == "facing" else json.loads(v)
        return st

    def update_preview(self):
        if self.d is None or self.loading: return
        try:
            tex = lambda tid: self.p.tex["block"].get(tid, {}).get("img")
            im = b3.block_picture(self.d, tex, 192, self.preview_state() if getattr(self, "sv", None) else None, self.angle)
        except Exception as e:  # half-written definitions must not break the tab
            im = Image.new("RGBA", (192, 192)); self.status.configure(text=f"preview: {e}")
        bg = Image.new("RGBA", im.size, (60, 60, 70, 255)); bg.alpha_composite(im)
        self._ph = ImageTk.PhotoImage(bg); self.preview.configure(image=self._ph)

    def animate_tick(self):
        """Turn the moving parts (properties.definition.moving_parts) about 1 turn per 2.5 s, like a free-spinning turbine."""
        if getattr(self, "_anim", None): self.after_cancel(self._anim); self._anim = None
        if not self.animate.get(): self.angle = 0.0; self.update_preview(); return
        self.angle = (self.angle + 2 * 3.14159265 / 50) % (2 * 3.14159265); self.update_preview()
        self._anim = self.after(50, self.animate_tick)

    def make_icon(self):
        """Block items get their icon from the game (the 3D model at 128 px, or the texture for plants), so nothing is painted into the
        item atlas; this only refreshes the editor's preview of it."""
        if self.d is None: return
        self.p.refresh_icon_previews(); self.app.dirty = True
        self.status.configure(text="item icon preview refreshed: the game draws block item icons itself (set \"icon\": \"texture\" on the item to paint your own)", foreground="#070")

    def flush(self): pass


class ListTab(ttk.Frame):
    """A list of definition dicts (project.extra[kind]) edited with a small form. fields: (path, label, choices or None)."""
    def __init__(self, master, app, kind, fields, new_def, title, extra=None):
        super().__init__(master)
        self.app, self.kind, self.fields, self.new_def, self.cur = app, kind, fields, new_def, None
        left = ttk.Frame(self); left.pack(side="left", fill="y", padx=4, pady=4)
        self.lb = tk.Listbox(left, width=34, exportselection=False, font=("Courier", 10)); self.lb.pack(fill="y", expand=True)
        self.lb.bind("<<ListboxSelect>>", lambda e: self.on_select())
        bf = ttk.Frame(left); bf.pack(fill="x")
        ttk.Button(bf, text="New", command=self.new).pack(side="left", expand=True, fill="x"); ttk.Button(bf, text="Delete", command=self.delete).pack(side="left", expand=True, fill="x")
        form = ttk.LabelFrame(self, text=title); form.pack(side="left", fill="both", expand=True, padx=4, pady=4)
        self.vars, self.combos = {}, {}
        for r, (path, label, choices) in enumerate(fields):
            ttk.Label(form, text=label).grid(row=r, column=0, sticky="e", padx=4, pady=2)
            var = tk.StringVar(); self.vars[path] = var
            if choices is not None: cb = ttk.Combobox(form, textvariable=var, width=40); cb.grid(row=r, column=1, sticky="w"); self.combos[path] = (cb, choices)
            else: ttk.Entry(form, textvariable=var, width=42).grid(row=r, column=1, sticky="w")
        ttk.Button(form, text="Apply", command=self.apply).grid(row=len(fields), column=1, sticky="w", pady=6)
        if extra: ttk.Button(form, text=extra[0], command=lambda: self.cur is not None and extra[1](self.items[self.cur])).grid(row=len(fields) + 1, column=1, sticky="w")
        self.refresh()

    @property
    def items(self): return self.app.project.extra[self.kind]
    def label(self, d): return f"{d.get('id', '')!s:>4} {d.get('id_name', '?')}"
    def refresh(self):
        self.lb.delete(0, "end")
        for d in self.items: self.lb.insert("end", self.label(d))
        for path, (cb, choices) in self.combos.items(): cb["values"] = choices(self.app.project) if callable(choices) else choices
    def on_select(self):
        sel = self.lb.curselection()
        if not sel: return
        self.cur = sel[0]; d = self.items[self.cur]
        for path, var in self.vars.items(): v = _get(d, path, ""); var.set("" if v is None else json.dumps(v) if isinstance(v, (list, dict, bool)) else str(v))
    def new(self):
        name = simpledialog.askstring("New", "id_name:", parent=self)
        if not name: return
        self.items.append(self.new_def(self.app.project, name)); self.app.dirty = True; self.refresh()
        self.lb.selection_set(len(self.items) - 1); self.on_select()
    def delete(self):
        if self.cur is None or self.cur >= len(self.items): return
        self.items.pop(self.cur); self.cur = None; self.app.dirty = True; self.refresh()
    def apply(self):
        if self.cur is None: return
        d = self.items[self.cur]
        for path, var in self.vars.items():
            raw = var.get().strip()
            try: val = json.loads(raw) if raw and (raw[0].isdigit() or raw[0] in "-[{" or raw in ("true", "false")) else raw
            except ValueError: val = raw
            _set(d, path, val if raw != "" else None)
        self.app.dirty = True; self.refresh(); self.lb.selection_set(self.cur)
    def flush(self): pass


def sounds_tab(master, app):
    def new(p, name): return {"id": max([s.get("id", 0) for s in p.extra["sound"]] + [0]) + 1, "id_name": name, "about": "", "group": "blocks", "level": 60, "files": [f"sounds/blocks/{name}.wav"]}
    def play(d):  # (the first time its first file, then the next)
        names = d.get("files") or []; played[0] += 1; path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", *names[played[0] % len(names)].split("/")) if names else ""
        if not os.path.exists(path): messagebox.showinfo("Sound", f"There is no file {path or 'given'}"); return
        if winsound: winsound.PlaySound(path, winsound.SND_FILENAME | winsound.SND_ASYNC)
    played = [-1]
    return ListTab(master, app, "sound", [("id", "id", None), ("id_name", "id_name", None), ("about", "about", None), ("group", "group (its volume)", ["ships", "world", "machines", "blocks", "screen"]),
                    ("level", "level (dB, a metre away)", None), ("vary", "vary (pitch, a share)", None), ("loop", "loop (true: goes round and round)", ["", "true"]), ("files", "files (a list of .wav, from Assets/)", None)], new,
                   "Sound (blocks reference id_name in properties.definition.sounds)", extra=("Play (again: its next file)", play))


STATIONS = ["hand", "workbench", "anvil"]  # the game's Crafting.Stations


class RecipesTab(ListTab):
    """Furnace recipes and what is made by hand, at the workbench or the anvil. What a thing takes is typed as "1 #planks, 4 stick" (# and a word: any item with that group tag)."""
    def on_select(self):
        super().on_select()
        if self.cur is None: return
        d = self.items[self.cur]; self.vars["in"].set(self.words(d.get("in", []))); self.vars["out"].set(self.words([d["out"]]) if d.get("out") else "")
    @staticmethod
    def words(l): return ", ".join(f"{q[1] if len(q) > 1 else 1} {q[0]}" for q in l)
    def read(self, text):
        out = []; names = {d["id_name"] for d in self.app.project.defs["item"].values()}; tags = {t for d in self.app.project.defs["item"].values() for t in d.get("group_tags", [])}
        for part in filter(None, (q.strip() for q in text.split(","))):
            w = part.split(); n, c = (w[1], w[0]) if len(w) == 2 else (w[0], "1")
            if not c.isdigit() or int(c) < 1: raise ValueError(f"'{part}': write a number and an item, such as 4 stick")
            if (n[1:] not in tags) if n.startswith("#") else n not in names: raise ValueError(f"There is no item{' with the group tag' if n.startswith('#') else ''} '{n.lstrip('#')}'")
            out.append([n, int(c)])
        return out
    def new(self):
        name = simpledialog.askstring("New", "id_name:", parent=self)
        if not name: return
        ns = self.app.project.s["namespace"]; by_hand = messagebox.askyesno("New recipe", "Is it made by hand, at the workbench or the anvil? (No: in a furnace)", parent=self)
        self.items.append({"type": "crafting", "id_name": name, "station": "workbench", "in": [["stick", 1]], "out": ["stick", 1]} if by_hand else {"type": "smelting", "id_name": name, "input": {"namespace": ns, "id_name": ""}, "output": {"namespace": ns, "id_name": "", "count": 1}, "time": 10})
        self.app.dirty = True; self.refresh(); self.lb.selection_set(len(self.items) - 1); self.on_select()
    def apply(self):
        if self.cur is None: return
        d = self.items[self.cur]; v = {k: x.get().strip() for k, x in self.vars.items()}; ns = self.app.project.s["namespace"]; names = {q["id_name"] for q in self.app.project.defs["item"].values()}
        try:
            if v["type"] == "crafting":
                ins, out = self.read(v["in"]), self.read(v["out"])
                if not ins or len(out) != 1 or out[0][0].startswith("#"): raise ValueError("It takes one thing or more, and makes one thing")
                if v["station"] not in STATIONS: raise ValueError(f"The station is one of {', '.join(STATIONS)}")
                n = {"type": "crafting", "id_name": v["id_name"], "station": v["station"], "in": ins, "out": out[0]}
            else:
                for k in ("input.id_name", "output.id_name"):
                    if v[k] not in names: raise ValueError(f"There is no item '{v[k]}'")
                num = lambda t: int(float(t)) if float(t) == int(float(t)) else float(t)
                n = {"type": "smelting", "id_name": v["id_name"], "input": {"namespace": ns, "id_name": v["input.id_name"]}, "output": {"namespace": ns, "id_name": v["output.id_name"], "count": num(v["output.count"] or 1)}, "time": num(v["time"] or 10)}
        except ValueError as e: messagebox.showinfo("Recipe", str(e)); return
        d.clear(); d.update(n); self.app.dirty = True; self.refresh(); self.lb.selection_set(self.cur); self.on_select()
    def label(self, d): return f"{d.get('station', 'furnace')[:9]:9} {d.get('id_name', '?')}"


def recipes_tab(master, app):
    items = lambda p: sorted(d["id_name"] for d in p.defs["item"].values())
    return RecipesTab(master, app, "recipe", [("type", "type", ["smelting", "crafting"]), ("id_name", "id_name", None), ("station", "crafting: made at", STATIONS), ("in", "crafting: takes (1 #planks, 4 stick)", None), ("out", "crafting: makes (1 workbench)", None),
                      ("input.id_name", "furnace: input item", items), ("output.id_name", "furnace: output item", items), ("output.count", "furnace: output count", None), ("time", "furnace: time (seconds)", None)], None,
                      "Recipe (smelting: a furnace, its fuel is an item's fuel_time; crafting: by hand, at the workbench or the anvil, in Progress worlds)")


ENTITY_BEHAVIORS = ["", "player", "item", "projectile", "animal"]  # the game's EntityDefinition.Behaviors
STATE_TYPES = ("boolean", "string", "integer", "number", "inventory")
# the game's biomes: an animal's spawn.biomes must use these names
BIOMES = b3.from_game("Generation/Terrain.cs", r"BNM = \{(.*?)\};", r'"([A-Z][A-Za-z ]+)"')
SPAWN_ON = ("ground", "water", "underwater")


def entity_problems(d, project, others=()):
    """Mistakes in an entity definition that the game would refuse (or show wrongly). others: every definition (unique ids / names)."""
    out = []
    if not isinstance(d.get("id"), int) or not 1 <= d["id"] <= 65535: out.append("id must be a whole number 1..65535")
    if not d.get("id_name"): out.append("id_name is missing")
    for o in others:
        if o is d: continue
        if o.get("id") == d.get("id"): out.append(f"id {d.get('id')} is used twice ({o.get('id_name')})")
        if o.get("id_name") == d.get("id_name") and o.get("namespace", "base") == d.get("namespace", "base"): out.append(f"id_name '{d.get('id_name')}' is used twice")
    df = _get(d, "properties.definition", {}) or {}
    beh = df.get("behavior", "")
    if beh not in ENTITY_BEHAVIORS: out.append(f"unknown behavior '{beh}' ({', '.join(b for b in ENTITY_BEHAVIORS if b)} or none)")
    w, h = _get(df, "hitbox.width", .5), _get(df, "hitbox.height", .5)
    if not isinstance(w, (int, float)) or not isinstance(h, (int, float)) or not (0 < w <= 4 and 0 < h <= 8): out.append("hitbox must be 0..4 wide and 0..8 high")
    st = _get(d, "properties.instance_state", {}) or {}
    for k, f in st.items():
        if not isinstance(f, dict) or f.get("type", "string") not in STATE_TYPES: out.append(f"state field '{k}': type must be one of {', '.join(STATE_TYPES)}")
    if beh == "item" and _get(st, "item.type") != "inventory": out.append("an item entity needs an inventory field \"item\" (1 slot) in instance_state")
    boxes = _get(df, "model.boxes", []) or []
    skins = {t["name"]: t["img"] for t in project.tex.get("entity", {}).values()} if project else {}
    skin_name = _get(df, "model.texture", "")
    if boxes and project and skin_name not in skins: out.append(f"model texture '{skin_name}' is not an entity texture (entity_textures/{skin_name}.png)")
    sw, sh = skins[skin_name].size if skin_name in skins else (10 ** 6, 10 ** 6)
    for i, b in enumerate(boxes):
        if not (isinstance(b, dict) and all(isinstance(b.get(k), list) and len(b[k]) == 3 for k in ("from", "to"))):
            out.append(f"model box {i + 1}: needs from and to ([x, y, z] in pixels)"); continue
        uv = b.get("uv")
        if not (isinstance(uv, list) and len(uv) == 2 and all(isinstance(v, int) for v in uv)): out.append(f"model box {i + 1}: needs \"uv\": [u, v] (where its faces start in the skin)"); continue
        bw, bh, bd = box_size(b)
        if uv[0] + 2 * (bw + bd) > sw or uv[1] + bd + bh > sh: out.append(f"model box {i + 1}: its faces at uv {uv} ({bw}x{bh}x{bd}) reach past the {sw}x{sh} skin")
    items = {x["id_name"] for x in project.defs["item"].values()} if project else set()
    for x in df.get("drops", []) or []:
        if items and x.get("id_name") not in items: out.append(f"drops unknown item '{x.get('id_name')}'")
        c = x.get("count", 1); mn = x.get("min", c); mx = x.get("max", mn)
        if not (isinstance(mn, (int, float)) and isinstance(mx, (int, float)) and 0 <= mn <= mx): out.append(f"drop '{x.get('id_name')}': needs 0 <= min <= max")
    pi = df.get("pickup_item", "")
    if pi and items and pi.split(":")[-1] not in items: out.append(f"pickup_item '{pi}' is not an item")
    # needs: foods / drinks name real blocks and items, hunted animals exist
    nd = df.get("needs")
    if isinstance(nd, dict) and project:
        blocks = {x["id_name"] for x in project.defs["block"].values()} | {"air"}
        ents = {e.get("id_name") for e in project.extra["entity"]}
        nm = lambda s: (s or "").split(":")[-1]
        for k in ("food_kg_day", "water_units_day"):
            if not isinstance(nd.get(k, 0), (int, float)) or nd.get(k, 0) < 0: out.append(f"needs.{k} must be a number >= 0")
        if not 0 < nd.get("sense_radius", 16) <= 64: out.append("needs.sense_radius must be 1..64")
        for fd in nd.get("foods", []) or []:
            if bool(fd.get("block")) == bool(fd.get("item")) or not fd.get("kg", 0) > 0: out.append(f"food {fd}: needs a block or an item, and kg > 0"); continue
            if fd.get("block") and (nm(fd["block"]) not in blocks or nm(fd["block"]) == "air"): out.append(f"eats unknown block '{fd['block']}'")
            if fd.get("block") and nm(fd.get("becomes", "air")) not in blocks: out.append(f"food '{fd['block']}' becomes unknown block '{fd.get('becomes')}'")
            if fd.get("item") and nm(fd["item"]) not in items: out.append(f"eats unknown item '{fd['item']}'")
        for w in nd.get("drinks", []) or []:
            if nm(w.get("block")) not in blocks or nm(w.get("block")) == "air": out.append(f"drinks unknown block '{w.get('block')}'")
            if not w.get("units", 1) > 0: out.append(f"drink '{w.get('block')}': units must be > 0")
        if nd.get("water_units_day", 0) > 0 and not nd.get("drinks"): out.append("needs water but has no drinks")
        if nd.get("food_kg_day", 0) > 0 and not nd.get("foods"): out.append("needs food but has no foods")
        for h in nd.get("hunts", []) or []:
            if nm(h) not in ents: out.append(f"hunts unknown entity '{h}'")
    sp = df.get("spawn")
    if isinstance(sp, dict):
        for b in sp.get("biomes", []) or []:
            if b not in BIOMES: out.append(f"spawns in unknown biome '{b}'")
        g = sp.get("group", [1, 1])
        if not (isinstance(g, list) and len(g) == 2 and 1 <= g[0] <= g[1]): out.append("spawn.group must be [min, max] with 1 <= min <= max")
        if sp.get("on", "ground") not in SPAWN_ON: out.append(f"spawn.on must be one of {', '.join(SPAWN_ON)}")
        if not sp.get("weight", 1) > 0: out.append("spawn.weight must be > 0")
    return out


PROPELLANTS = b3.from_game("Vessels/VesselPart.cs", r"class Propellants(.*?)\};", r'\["([a-z_]+)"\]')


def block_physical_problems(block):
    """Keys every block must have for vessels: mass (kg, > 0), airtight (true / false), drag_cd (0..2), crash_speed (m/s, > 0);
    and the rocket part keys when it has them (engine, fuel_tank, reaction_wheel: see VesselPart.cs)."""
    out, df = [], _get(block, "properties.definition", {}) or {}
    num = lambda v: isinstance(v, (int, float)) and not isinstance(v, bool)
    m = df.get("mass")
    if not num(m) or m <= 0: out.append("mass: every block needs its mass in kg (> 0)")
    if not isinstance(df.get("airtight"), bool): out.append("airtight: every block must say true or false (does its material hold air?)")
    if not num(df.get("drag_cd")) or not 0 < df["drag_cd"] <= 2: out.append("drag_cd: every block needs a drag coefficient 0..2 (flat face 1.05)")
    if not num(df.get("crash_speed")) or df["crash_speed"] <= 0: out.append("crash_speed: every block needs the impact speed in m/s that breaks it")
    en = df.get("engine")
    if en is not None:
        if not isinstance(en, dict): out.append("engine must be an object")
        else:
            tv, isea, ivac, mix = en.get("thrust_vac"), en.get("isp_sea", 0), en.get("isp_vac"), en.get("mix", 6)
            if en.get("air_breathing"): tv, isea, ivac, mix = en.get("thrust"), en.get("isp"), en.get("isp"), 0  # a jet: at sea level, on its fuel alone
            if not (num(tv) and tv > 0 and num(ivac) and ivac > 0 and num(isea) and 0 <= isea <= ivac):
                out.append("engine: needs thrust_vac (N) > 0 and 0 <= isp_sea <= isp_vac (s); one that breathes air thrust and isp")
            if not 0 <= en.get("gimbal", 0) <= 30: out.append("engine: gimbal is 0..30 degrees")
            if en.get("fuel", "liquid_hydrogen") not in PROPELLANTS or (mix > 0 and en.get("oxidizer", "liquid_oxygen") not in PROPELLANTS):
                out.append(f"engine: propellants are {', '.join(PROPELLANTS)}")
    tk = df.get("fuel_tank")
    if tk is not None and (not isinstance(tk, dict) or tk.get("propellant") not in PROPELLANTS or not num(tk.get("volume")) or not 0 < tk["volume"] <= 1):
        out.append(f"fuel_tank: needs propellant ({', '.join(PROPELLANTS)}) and volume 0..1 m^3")
    rw = df.get("reaction_wheel")
    if rw is not None and (not isinstance(rw, dict) or not num(rw.get("torque")) or rw["torque"] <= 0): out.append("reaction_wheel: needs torque (N m) > 0")
    return out


def block_growth_problems(block, project):
    """properties.definition.growth of a block (grass spreading, plants sprouting, leaves growing): names real blocks, sane numbers."""
    out, g = [], _get(block, "properties.definition.growth", None)
    if g is None: return out
    if not isinstance(g, dict): return ["growth must be an object"]
    blocks = {x["id_name"] for x in project.defs["block"].values()} | {"air"}
    nm = lambda s: (s or "").split(":")[-1]
    for b in g.get("spreads_into", []) or []:
        if nm(b) not in blocks: out.append(f"growth: spreads into unknown block '{b}'")
    if g.get("dies_into") and nm(g["dies_into"]) not in blocks: out.append(f"growth: dies into unknown block '{g['dies_into']}'")
    for s in g.get("sprouts", []) or []:
        if nm(s.get("block")) not in blocks or nm(s.get("block")) == "air": out.append(f"growth: sprouts unknown block '{s.get('block')}'")
        if not s.get("weight", 1) > 0: out.append(f"growth: sprout '{s.get('block')}' needs weight > 0")
    if g.get("sprout_in", "air") not in ("air", "water"): out.append("growth: sprout_in must be air or water")
    if not 0 <= g.get("sprout_chance", .1) <= 1: out.append("growth: sprout_chance must be 0..1")
    if not 0 <= g.get("sprout_max", 7) <= 25: out.append("growth: sprout_max is plants per 25 places (0..25)")
    if g.get("leaves") and nm(g["leaves"]) not in blocks: out.append(f"growth: unknown leaves '{g['leaves']}'")
    return out


def item_entity_problems(item, project):
    """An item that names an entity: a spawner ("behavior": "spawn_entity", "entity") or a bow ("projectile" entity, "ammo" item)."""
    out, df = [], _get(item, "properties.definition", {}) or {}
    ents = {e.get("id_name"): e for e in project.extra["entity"]}
    items = {x["id_name"] for x in project.defs["item"].values()}
    name = lambda s: (s or "").split(":")[-1]
    if df.get("behavior") == "spawn_entity" and name(df.get("entity")) not in ents: out.append(f"spawns unknown entity '{df.get('entity')}'")
    if df.get("behavior") == "bow":
        pe = ents.get(name(df.get("projectile")))
        if pe is None or _get(pe, "properties.definition.behavior") != "projectile": out.append(f"bow: projectile '{df.get('projectile')}' is not a projectile entity")
        if df.get("ammo") and name(df["ammo"]) not in items: out.append(f"bow: ammo '{df['ammo']}' is not an item")
    return out


def box_size(b):
    """A model box's size in skin pixels: width (x), height (y), depth (z), rounded up (the game's EntityDefinition.BoxSize)."""
    import math
    return tuple(max(1, math.ceil(abs(b["to"][k] - b["from"][k]) - 1e-6)) for k in range(3))


def box_faces(u, v, w, h, d):
    """The six faces' rectangles in the skin (x0, y0, x1, y1): +x, -x, top, bottom, front (+z), back (-z), as the game lays them out."""
    return [(u + d + w, v + d, u + d + w + d, v + d + h), (u, v + d, u + d, v + d + h), (u + d, v, u + d + w, v + d),
            (u + d + w, v, u + d + w + w, v + d), (u + d, v + d, u + d + w, v + d + h), (u + d + w + d, v + d, u + d + w + d + w, v + d + h)]


def entity_preview(d, project, size=220):
    """Front and side view of the model, each box showing its front / +x face from the skin, the hitbox as a yellow outline."""
    im = Image.new("RGBA", (size * 2, size), (60, 60, 70, 255)); dr = ImageDraw.Draw(im)
    df = _get(d, "properties.definition", {}) or {}
    boxes = [b for b in (_get(df, "model.boxes", []) or []) if isinstance(b, dict) and isinstance(b.get("from"), list) and isinstance(b.get("to"), list)]
    w, h = _get(df, "hitbox.width", .5), _get(df, "hitbox.height", .5)
    w = w if isinstance(w, (int, float)) else .5; h = h if isinstance(h, (int, float)) else .5
    ext = max([abs(v) for b in boxes for v in b["from"] + b["to"]] + [w * 8, h * 16, 8])
    sc = (size * .42) / ext
    skins = {t["name"]: t["img"] for t in project.tex.get("entity", {}).values()} if project else {}
    skin = skins.get(_get(df, "model.texture", ""))
    def face(b, fc):
        """The box's face picture from the skin (None: no skin / no uv)."""
        uv = b.get("uv")
        if skin is None or not (isinstance(uv, list) and len(uv) == 2): return None
        r = box_faces(uv[0], uv[1], *box_size(b))[fc]
        return skin.crop(r) if r[2] <= skin.size[0] and r[3] <= skin.size[1] else None
    for view, ox in ((0, 0), (1, size)):  # 0: front (x across), 1: side (z = forward across)
        cx, base = ox + size / 2, size * .9
        dr.line((ox + 4, base, ox + size - 4, base), fill=(110, 110, 120, 255))
        a = 0 if view == 0 else 2
        depth = (lambda b: -max(b["from"][2], b["to"][2])) if view == 0 else (lambda b: max(b["from"][0], b["to"][0]))
        for b in sorted(boxes, key=depth):
            x0, x1 = sorted((b["from"][a], b["to"][a])); y0, y1 = sorted((b["from"][1], b["to"][1]))
            r = (int(cx + x0 * sc), int(base - y1 * sc), int(cx + x1 * sc), int(base - y0 * sc))
            pic = face(b, 4 if view == 0 else 0)
            if pic is not None and r[2] > r[0] and r[3] > r[1]:
                if view == 0: pic = pic.transpose(Image.FLIP_LEFT_RIGHT)  # the front seen from in front: its left is the box's +x
                im.alpha_composite(pic.resize((r[2] - r[0], r[3] - r[1]), Image.NEAREST), (r[0], r[1]))
            else: dr.rectangle(r, fill=(200, 0, 200, 255))
            dr.rectangle(r, outline=(30, 30, 30, 255))
        dr.rectangle((cx - w * 8 * sc, base - h * 16 * sc, cx + w * 8 * sc, base), outline=(255, 220, 0, 255))
        dr.text((ox + 6, 4), "front" if view == 0 else "side (forward = right)", fill=(230, 230, 230, 255))
    return im


class EntitiesTab(ttk.Frame):
    """entity_definitions.txt: entity types (player, dropped item, projectiles, animals). A form for the common keys, JSON boxes for the model,
    instance state and drops, a front / side preview of the model with its hitbox, and the game's rules checked before applying."""
    FIELDS = [("id", "id"), ("id_name", "id_name"), ("name", "name"), ("properties.definition.behavior", "behavior"),
              ("properties.definition.hitbox.width", "hitbox width (blocks)"), ("properties.definition.hitbox.height", "hitbox height (blocks)"),
              ("properties.definition.mass", "mass (kg)"), ("properties.definition.gravity", "gravity (true / false)"),
              ("properties.definition.floats", "floats in liquids"), ("properties.definition.saved", "saved with the world"),
              ("properties.definition.drag", "air drag (1/s)"), ("properties.definition.friction", "ground friction (1/s)"),
              ("properties.definition.despawn_time", "despawn after (s, 0 = never)"), ("properties.definition.max_health", "max health"),
              ("properties.definition.walk_speed", "walk speed (animal)"), ("properties.definition.damage", "damage (projectile)"),
              ("properties.definition.pickup_delay", "pickup delay (item, s)"), ("properties.definition.pickup_radius", "pickup radius (item)"),
              ("properties.definition.merge_radius", "merge radius (item)"), ("properties.definition.pickup_item", "pickup item (projectile)"),
              ("properties.definition.jump_height", "jump height (animal, blocks)"), ("properties.definition.hop", "hops (animal, true / false)"),
              ("properties.definition.flee_radius", "flees players / hunters closer than"),
              ("properties.definition.aquatic", "aquatic (lives in water)"), ("properties.definition.dives", "dives (swims down to food)")]
    JSON = [("properties.definition.model", "model {\"boxes\": [{from, to, texture, pivot, swing}]} (pixels, 16 = 1 block)"),
            ("properties.instance_state", "instance_state (saved per entity)"), ("properties.definition.drops", "drops [{id_name, min, max}]"),
            ("properties.definition.needs", "needs {food_kg_day, water_units_day (1 unit = 125 L), foods [{block, kg, becomes} | {item, kg}], drinks, hunts}"),
            ("properties.definition.spawn", "spawn {biomes [...], weight, group [min, max], max_near, on: ground | water | underwater}")]

    def __init__(self, master, app):
        super().__init__(master); self.app, self.cur = app, None
        left = ttk.Frame(self); left.pack(side="left", fill="y", padx=4, pady=4)
        self.lb = tk.Listbox(left, width=28, exportselection=False, font=("Courier", 10)); self.lb.pack(fill="y", expand=True)
        self.lb.bind("<<ListboxSelect>>", lambda e: self.on_select())
        bf = ttk.Frame(left); bf.pack(fill="x")
        for t, c in (("New", self.new), ("Duplicate", self.duplicate), ("Delete", self.delete)): ttk.Button(bf, text=t, command=c).pack(side="left", expand=True, fill="x")
        mid = ttk.Frame(self); mid.pack(side="left", fill="y", padx=4, pady=4)
        form = ttk.LabelFrame(mid, text="Entity"); form.pack(fill="x")
        self.vars = {}
        for r, (path, label) in enumerate(self.FIELDS):
            ttk.Label(form, text=label).grid(row=r, column=0, sticky="e", padx=4, pady=1)
            var = tk.StringVar(); self.vars[path] = var
            if path.endswith("behavior"): ttk.Combobox(form, textvariable=var, values=ENTITY_BEHAVIORS, width=24).grid(row=r, column=1, sticky="w")
            else: ttk.Entry(form, textvariable=var, width=26).grid(row=r, column=1, sticky="w")
        bb = ttk.Frame(mid); bb.pack(fill="x", pady=4)
        ttk.Button(bb, text="Apply", command=self.apply).pack(side="left"); ttk.Button(bb, text="Check + preview", command=self.check).pack(side="left", padx=4)
        self.status = ttk.Label(mid, text="", wraplength=330, justify="left"); self.status.pack(fill="x")
        right = ttk.Frame(self); right.pack(side="left", fill="both", expand=True, padx=4, pady=4)
        self.preview = ttk.Label(right); self.preview.pack(anchor="w")
        self.texts = {}
        for path, label in self.JSON:
            ttk.Label(right, text=label).pack(anchor="w")
            t = tk.Text(right, height=7, font=("Courier", 9), wrap="none"); t.pack(fill="both", expand=True); self.texts[path] = t
        self.refresh()

    @property
    def items(self): return self.app.project.extra["entity"]
    def refresh(self):
        self.lb.delete(0, "end")
        for d in self.items: self.lb.insert("end", f"{d.get('id', '')!s:>4} {d.get('id_name', '?')}")
        if self.cur is not None and self.cur < len(self.items): self.lb.selection_set(self.cur)
    def on_select(self):
        sel = self.lb.curselection()
        if not sel: return
        self.cur = sel[0]; self.show(self.items[self.cur])
    def show(self, d):
        for path, var in self.vars.items():
            v = _get(d, path, None); var.set("" if v is None else json.dumps(v) if isinstance(v, bool) else str(v))
        for path, t in self.texts.items():
            t.delete("1.0", "end"); v = _get(d, path, None)
            if v is not None: t.insert("1.0", json.dumps(v, indent=1, ensure_ascii=False))
        self.update_preview(d); self.status.configure(text="")
    def update_preview(self, d):
        try: im = entity_preview(d, self.app.project)
        except Exception as e:  # half-written definitions must not break the tab
            im = Image.new("RGBA", (440, 220), (60, 60, 70, 255)); self.status.configure(text=f"preview: {e}")
        self._ph = ImageTk.PhotoImage(im); self.preview.configure(image=self._ph)
    def form_def(self):
        """The selected definition with the form and JSON boxes applied (a copy; raises ValueError on bad JSON)."""
        d = copy.deepcopy(self.items[self.cur])
        for path, var in self.vars.items():
            raw = var.get().strip()
            if raw == "": _set(d, path, None); continue
            try: val = json.loads(raw) if raw[0].isdigit() or raw[0] in "-[{" or raw in ("true", "false") else raw
            except ValueError: val = raw
            _set(d, path, val)
        for path, t in self.texts.items():
            raw = t.get("1.0", "end").strip()
            try: _set(d, path, json.loads(raw) if raw else None)
            except ValueError as e: raise ValueError(f"{path}: {e}")
        return d
    def check(self):
        if self.cur is None: return None
        try: d = self.form_def()
        except ValueError as e: self.status.configure(text=str(e), foreground="#a00"); return None
        probs = entity_problems(d, self.app.project, self.items)
        self.status.configure(text="\n".join(probs) if probs else "OK: the game will load this entity", foreground="#a00" if probs else "#070")
        self.update_preview(d); return d, probs
    def apply(self):
        r = self.check()
        if r is None: return
        d, probs = r
        if probs and not messagebox.askyesno("Entity", "The game would refuse this entity:\n" + "\n".join(probs) + "\n\nApply anyway?"): return
        self.items[self.cur] = d; self.app.dirty = True; self.refresh()
    def new(self):
        name = simpledialog.askstring("New entity", "id_name:", parent=self)
        if not name: return
        nid = max([e.get("id", 0) for e in self.items] + [0]) + 1
        self.items.append({"type": "entity", "namespace": self.app.project.s.get("namespace", "base"), "id_name": name, "id": nid, "name": name.replace("_", " ").title(),
                           "properties": {"definition": {"behavior": "animal", "hitbox": {"width": .6, "height": 1}, "mass": 20, "max_health": 10,
                                                         "model": {"texture": name, "boxes": [{"from": [-4, 4, -6], "to": [4, 12, 6], "uv": [0, 0]}]}},
                                          "instance_state": {"health": {"type": "number", "default": 10}}}})
        if name not in self.app.project.tex_names("entity"): self.app.project.add_texture("entity", name)  # its skin (paint it in Entity Textures)
        self.cur = len(self.items) - 1; self.app.dirty = True; self.refresh(); self.show(self.items[self.cur])
    def duplicate(self):
        if self.cur is None: return
        d = copy.deepcopy(self.items[self.cur]); d["id"] = max(e.get("id", 0) for e in self.items) + 1; d["id_name"] = d.get("id_name", "entity") + "_copy"
        self.items.append(d); self.cur = len(self.items) - 1; self.app.dirty = True; self.refresh(); self.show(d)
    def delete(self):
        if self.cur is None or self.cur >= len(self.items): return
        if not messagebox.askyesno("Delete", f"Delete entity '{self.items[self.cur].get('id_name')}'? Saved worlds drop entities of a removed type."): return
        self.items.pop(self.cur); self.cur = None; self.app.dirty = True; self.refresh()
    def flush(self): pass
