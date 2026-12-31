"""
Tabs that show many definitions as one table: Breaking (how hard each block is, which tool breaks it, the tools themselves) and Sound uses (which sound goes with what: a material's step or break, a block's own, whatever happens
in the game). Pick one row or many, set a value under the table: it goes into all of them. The game's rules: Items/Digging.cs, Sounds/SoundRegistry.cs.
"""
import os
import tkinter as tk
from tkinter import ttk, messagebox
import block3d as b3
try: import winsound
except ImportError: winsound = None

TOOLS = ["", "pickaxe", "axe", "shovel"]       # Digging.Kinds
GRADES = ["", "stone", "iron", "steel"]        # Digging.Grades
HAND_SECONDS = 4                                # Digging.HandSeconds
MATERIAL_USES = ["step", "break", "place", "hit"]
OWN_USES = ["step", "break", "place", "hit", "use", "shut", "run"]


def play_sound(app, name, turn=[0]):
    """The next file of that sound."""
    d = next((s for s in app.project.extra["sound"] if s.get("id_name") == name), None); files = (d or {}).get("files") or []
    if not files: messagebox.showinfo("Sound", f"There is no sound called '{name}'" if name else "Pick a sound first"); return
    turn[0] += 1; path = os.path.join(app.project.path or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets"), *files[turn[0] % len(files)].split("/"))
    if not os.path.exists(path): messagebox.showinfo("Sound", f"There is no file {path}"); return
    if winsound: winsound.PlaySound(path, winsound.SND_FILENAME | winsound.SND_ASYNC)


def seconds(block, kind="", grade="", speed=1):
    """How long breaking takes (Digging.Seconds); None: not at all."""
    d = b3.defn(block); fits = bool(kind) and d.get("tool", "") == kind; need = GRADES.index(d.get("needs", "")) if d.get("needs", "") in GRADES else 0
    if need and not (fits and GRADES.index(grade) >= need) or float(d.get("hardness", 1)) < 0: return None
    return float(d.get("hardness", 1)) * HAND_SECONDS / (speed if fits else 1)


class Table(ttk.Frame):
    """A filtered table with several rows picked at once. cols: (key, heading, width)."""
    def __init__(self, master, cols, on_pick, height=20):
        super().__init__(master); self.rows, self.on_pick, self.order = [], on_pick, None
        top = ttk.Frame(self); top.pack(fill="x"); ttk.Label(top, text="Look for").pack(side="left"); self.v_filter = tk.StringVar(); self.v_filter.trace_add("write", lambda *_: self.fill()); ttk.Entry(top, textvariable=self.v_filter, width=30).pack(side="left", padx=4)
        ttk.Button(top, text="Pick all shown", command=lambda: self.tv.selection_set(self.tv.get_children())).pack(side="left"); self.count = ttk.Label(top, text=""); self.count.pack(side="left", padx=8)
        f = ttk.Frame(self); f.pack(fill="both", expand=True); self.cols = [c[0] for c in cols]; self.tv = ttk.Treeview(f, columns=self.cols, show="headings", height=height, selectmode="extended")
        for key, head, w in cols: self.tv.heading(key, text=head, command=lambda k=key: self.sort(k)); self.tv.column(key, width=w, anchor="w")
        sb = ttk.Scrollbar(f, command=self.tv.yview); self.tv.configure(yscrollcommand=sb.set); self.tv.pack(side="left", fill="both", expand=True); sb.pack(side="left", fill="y"); self.tv.bind("<<TreeviewSelect>>", lambda e: self.on_pick())
    def sort(self, key): self.order = (key, not self.order[1]) if self.order and self.order[0] == key else (key, False); self.fill()
    def set_rows(self, rows): self.rows = rows; self.fill()  # rows: (iid, tuple of values)
    def fill(self):
        keep = set(self.tv.selection()); q = self.v_filter.get().strip().lower(); rows = [r for r in self.rows if not q or any(q in str(v).lower() for v in r[1])]
        if self.order:
            i = self.cols.index(self.order[0])
            def k(r):
                try: return (0, float(r[1][i]), "")
                except ValueError: return (1, 0, str(r[1][i]))
            rows = sorted(rows, key=k, reverse=self.order[1])
        self.tv.delete(*self.tv.get_children())
        for iid, vals in rows: self.tv.insert("", "end", iid=iid, values=vals)
        self.tv.selection_set([i for i, _ in rows if i in keep]); self.count.configure(text=f"{len(rows)} of {len(self.rows)}")
    def picked(self): return list(self.tv.selection())


class BreakingTab(ttk.Frame):
    """Hardness, tool and least grade of every block; under it the tools."""
    def __init__(self, master, app):
        super().__init__(master); self.app = app
        ttk.Label(self, text="How long a block takes to break in a Progress world: hardness x 4 seconds by hand, divided by the speed of the right tool. Needs: the least grade that breaks it at all (empty: a bare hand). Hardness -1: never.").pack(anchor="w", padx=6, pady=4)
        self.t = Table(self, [("name", "Block", 220), ("material", "Material", 80), ("hardness", "Hardness", 70), ("tool", "Tool", 80), ("needs", "Needs", 70), ("hand", "By hand (s)", 90), ("stone", "Stone tool (s)", 90), ("iron", "Iron tool (s)", 90), ("steel", "Steel tool (s)", 90)], self.pick)
        self.t.pack(fill="both", expand=True, padx=6)
        f = ttk.LabelFrame(self, text="Set for all picked blocks (Ctrl or Shift and click: several)"); f.pack(fill="x", padx=6, pady=4); self.v = {k: tk.StringVar() for k in ("hardness", "tool", "needs")}
        ttk.Label(f, text="hardness").grid(row=0, column=0, padx=4); e = ttk.Entry(f, textvariable=self.v["hardness"], width=8); e.grid(row=0, column=1); e.bind("<Return>", lambda _: self.set("hardness")); ttk.Button(f, text="Set hardness", command=lambda: self.set("hardness")).grid(row=0, column=2, padx=(2, 16))
        for i, (k, vals) in enumerate((("tool", TOOLS), ("needs", GRADES))):
            ttk.Label(f, text=k).grid(row=0, column=3 + i * 3, padx=4); ttk.Combobox(f, textvariable=self.v[k], values=vals, state="readonly", width=10).grid(row=0, column=4 + i * 3); ttk.Button(f, text=f"Set {k}", command=lambda k=k: self.set(k)).grid(row=0, column=5 + i * 3, padx=(2, 16))
        self.say = ttk.Label(f, text="", foreground="#a33"); self.say.grid(row=1, column=0, columnspan=9, sticky="w", padx=4)
        g = ttk.LabelFrame(self, text="The tools (items). To make any item a tool, type its id_name and set its kind"); g.pack(fill="x", padx=6, pady=4)
        self.tools = ttk.Treeview(g, columns=("name", "kind", "grade", "speed"), show="headings", height=6, selectmode="browse")
        for c, h, w in (("name", "Item", 200), ("kind", "Kind", 90), ("grade", "Grade", 90), ("speed", "Speed (hand = 1)", 120)): self.tools.heading(c, text=h); self.tools.column(c, width=w, anchor="w")
        self.tools.pack(side="left", padx=4, pady=4); self.tools.bind("<<TreeviewSelect>>", lambda e: self.pick_tool()); h = ttk.Frame(g); h.pack(side="left", anchor="n", pady=4); self.tv = {k: tk.StringVar() for k in ("name", "kind", "grade", "speed")}
        for r, (k, label, vals) in enumerate((("name", "item", None), ("kind", "kind (empty: no tool)", TOOLS), ("grade", "grade", GRADES), ("speed", "speed", None))):
            ttk.Label(h, text=label).grid(row=r, column=0, sticky="e", padx=4); w = ttk.Entry(h, textvariable=self.tv[k], width=22) if vals is None else ttk.Combobox(h, textvariable=self.tv[k], values=vals, state="readonly", width=20); w.grid(row=r, column=1, sticky="w", pady=1)
        ttk.Button(h, text="Set tool", command=self.set_tool).grid(row=4, column=1, sticky="w", pady=3); self.refresh()

    @property
    def blocks(self): return self.app.project.defs["block"]
    def refresh(self):
        items = self.app.project.defs["item"]; tools = [(d["id_name"], b3.defn(d)["tool"]) for _, d in sorted(items.items()) if isinstance(b3.defn(d).get("tool"), dict)]
        best = {(t.get("kind"), t.get("grade")): float(t.get("speed", 1)) for _, t in sorted(tools, key=lambda q: -float(q[1].get("speed", 1)))}
        rows = []; sec = lambda s: "never" if s is None else f"{s:.1f}"
        for i, d in sorted(self.blocks.items()):
            pd = b3.defn(d); k = pd.get("tool", ""); rows.append((str(i), (d["id_name"], (pd.get("sounds") or {}).get("material", ""), f"{float(pd.get('hardness', 1)):g}", k, pd.get("needs", ""), sec(seconds(d)), *(sec(seconds(d, k, g, best.get((k, g), 1))) for g in GRADES[1:]))))
        self.t.set_rows(rows); self.tools.delete(*self.tools.get_children())
        for n, t in tools: self.tools.insert("", "end", iid=n, values=(n, t.get("kind", ""), t.get("grade", ""), f"{float(t.get('speed', 1)):g}"))
    def pick(self):
        p = self.t.picked()
        if len(p) == 1:
            pd = b3.defn(self.blocks[int(p[0])]); self.v["hardness"].set(f"{float(pd.get('hardness', 1)):g}"); self.v["tool"].set(pd.get("tool", "")); self.v["needs"].set(pd.get("needs", ""))
    def set(self, key):
        p = [self.blocks[int(i)] for i in self.t.picked()]; val = self.v[key].get().strip(); self.say.configure(text="")
        if not p: self.say.configure(text="Pick a block in the table first"); return
        if key == "hardness":
            try: val = float(val)
            except ValueError: self.say.configure(text="Hardness is a number: 1 is stone, 0.35 is dirt"); return
            val = int(val) if val == int(val) else val
        left = 0
        for d in p:
            pd = d.setdefault("properties", {}).setdefault("definition", {})
            if key == "needs" and val and not pd.get("tool"): left += 1; continue  # (the game does not take it: which tool?)
            if val == "": pd.pop(key, None)
            else: pd[key] = val
            if key == "tool" and val == "": pd.pop("needs", None)
        if left: self.say.configure(text=f"{left} blocks have no tool yet: set that first")
        self.app.dirty = True; self.refresh()
    def pick_tool(self):
        s = self.tools.selection()
        if s: [self.tv[k].set(v) for k, v in zip(("name", "kind", "grade", "speed"), self.tools.item(s[0], "values"))]
    def set_tool(self):
        n = self.tv["name"].get().strip(); d = next((q for q in self.app.project.defs["item"].values() if q["id_name"] == n), None)
        if d is None: messagebox.showinfo("Tool", f"There is no item called '{n}'"); return
        pd = d.setdefault("properties", {}).setdefault("definition", {}); kind = self.tv["kind"].get()
        if not kind: pd.pop("tool", None)
        else:
            try: sp = float(self.tv["speed"].get() or 1)
            except ValueError: messagebox.showinfo("Tool", "Speed is a number: how many times as fast as a hand"); return
            pd["tool"] = {"kind": kind, "grade": self.tv["grade"].get(), "speed": int(sp) if sp == int(sp) else sp}
        self.app.dirty = True; self.refresh()
    def flush(self): pass


class SoundUsesTab(ttk.Frame):
    """Which sound is heard for what. Three tables: materials, single blocks, the game itself."""
    KINDS = (("material", "What blocks are made of"), ("block", "Single blocks"), ("event", "The game itself"))
    HELP = {"material": "A step on any block, breaking it, putting it down, a knock on it: by its material (which material a block has: the next table). Place and hit may be empty: then the break is heard, quieter or duller.",
            "block": "The material of each block, and sounds of its own where it has them: they count before the material's. use and shut: opened and closed; run: while it works (needs a sound that loops).",
            "event": "Everything the game itself makes a sound for. Empty: it is silent. What goes on (engines, wind) needs a sound that loops, the others one that does not: only those are offered."}
    def __init__(self, master, app):
        super().__init__(master); self.app = app; self.kind = tk.StringVar(value="material"); top = ttk.Frame(self); top.pack(fill="x", padx=6, pady=4)
        for k, label in self.KINDS: ttk.Radiobutton(top, text=label, value=k, variable=self.kind, command=self.show).pack(side="left", padx=6)
        self.help = ttk.Label(self, text="", wraplength=1000); self.help.pack(anchor="w", padx=6); self.body = ttk.Frame(self); self.body.pack(fill="both", expand=True, padx=6); self.form = ttk.LabelFrame(self, text="Set for all picked rows"); self.form.pack(fill="x", padx=6, pady=6); self.show()

    @property
    def p(self): return self.app.project
    def rows(self):
        k = self.kind.get()
        if k == "material": return [(m["id_name"], (m["id_name"], *(m.get(w, "") for w in MATERIAL_USES))) for m in self.p.extra["material"]]
        if k == "event": return [(e["id_name"], (e.get("about", ""), e["id_name"], e.get("sound", ""), "goes on" if e.get("lasts") else "once")) for e in self.p.extra["event"]]
        out = []
        for i, d in sorted(self.p.defs["block"].items()): s = b3.defn(d).get("sounds") or {}; out.append((str(i), (d["id_name"], s.get("material", ""), *(s.get(w, "") for w in OWN_USES))))
        return out
    def show(self):
        k = self.kind.get(); self.help.configure(text=self.HELP[k]); [w.destroy() for w in self.body.winfo_children()]; [w.destroy() for w in self.form.winfo_children()]
        cols = {"material": [("name", "Material", 120)] + [(w, w, 170) for w in MATERIAL_USES], "event": [("about", "What happens", 300), ("name", "Its name in the game", 160), ("sound", "Sound", 200), ("lasts", "Heard", 90)], "block": [("name", "Block", 220), ("material", "material", 90)] + [(w, w, 110) for w in OWN_USES]}[k]
        self.t = Table(self.body, cols, self.pick); self.t.pack(fill="both", expand=True); self.v = {}
        for i, w in enumerate({"material": MATERIAL_USES, "event": ["sound"], "block": ["material"] + OWN_USES}[k]):
            r, c = i // 4, i % 4 * 4; v = self.v[w] = tk.StringVar(); ttk.Label(self.form, text=w).grid(row=r, column=c, sticky="e", padx=3); cb = ttk.Combobox(self.form, textvariable=v, state="readonly", width=16); cb.grid(row=r, column=c + 1, pady=2); cb.configure(postcommand=lambda cb=cb, w=w: cb.configure(values=self.choices(w)))
            ttk.Button(self.form, text="Set", width=4, command=lambda w=w: self.set(w)).grid(row=r, column=c + 2); ttk.Button(self.form, text="Play", width=5, command=lambda w=w: self.play(w)).grid(row=r, column=c + 3, padx=(0, 12))
        self.say = ttk.Label(self.form, text="", foreground="#a33"); self.say.grid(row=5, column=0, columnspan=16, sticky="w", padx=4); self.refresh()
    def refresh(self): self.t.set_rows(self.rows())
    def picked(self):
        ids = set(self.t.picked()); k = self.kind.get(); return [self.p.defs["block"][int(i)] for i in ids] if k == "block" else [m for m in self.p.extra[k] if m["id_name"] in ids]
    def choices(self, w):
        if w == "material": return [""] + [m["id_name"] for m in self.p.extra["material"]]
        want = w == "run"
        if self.kind.get() == "event":
            kinds = {bool(e.get("lasts")) for e in self.picked()}
            if len(kinds) != 1: return []
            want = kinds.pop()
        return [""] + [s["id_name"] for s in sorted(self.p.extra["sound"], key=lambda s: s["id_name"]) if bool(s.get("loop")) == want]
    def pick(self):
        p = self.picked()
        if len(p) == 1: s = (b3.defn(p[0]).get("sounds") or {}) if self.kind.get() == "block" else p[0]; [v.set(s.get(w, "")) for w, v in self.v.items()]
    def play(self, w):
        n = self.v[w].get()
        if w == "material": n = next((m.get("break", "") for m in self.p.extra["material"] if m["id_name"] == n), "")
        play_sound(self.app, n)
    def set(self, w):
        p, val, k = self.picked(), self.v[w].get(), self.kind.get(); self.say.configure(text="")
        if not p: self.say.configure(text="Pick a row in the table first"); return
        if val not in self.choices(w): self.say.configure(text="Pick rows that are all heard once, or all go on" if k == "event" else f"'{val}' can't be used here"); return
        if k == "material" and w in ("step", "break") and not val: self.say.configure(text="A material needs a step and a break"); return
        for d in p:
            if k == "block":
                pd = d.setdefault("properties", {}).setdefault("definition", {}); s = pd.setdefault("sounds", {})
                if val: s[w] = val
                else: s.pop(w, None)
                if not s: pd.pop("sounds")
            elif val or k == "event": d[w] = val
            else: d.pop(w, None)
        self.app.dirty = True; self.refresh()
    def flush(self): pass
