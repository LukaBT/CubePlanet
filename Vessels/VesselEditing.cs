namespace CubePlanet;

/// <summary>
/// Breaking, placing and using blocks on vessels, at any time (standing, seated in the pod view, landed or flying). Placing goes into the
/// grid of the block aimed at; G switches to always the planet's grid or always a vessel's grid (<see cref="Grid"/>): building a tower
/// beside a rocket, or adding to a rocket by clicking the ground next to it. Only blocks that can be on a vessel (see VesselAssembly) go
/// into a vessel's grid. Items from a broken block (and a chest's contents) drop where it was; what no longer touches the rest flies off.
/// </summary>
public static class VesselEditing
{
    /// <summary>0: the grid of the block aimed at; 1: always the planet's grid; 2: always a vessel's grid.</summary>
    public static int Grid;
    static readonly string[] GridNames = { "the grid of the block you aim at", "the planet's grid", "a vessel's grid" };
    public static void ToggleGrid() { Grid = (Grid + 1) % 3; UI.Note("Placing into " + GridNames[Grid] + " (G to change)", 3); }
    public static string HudLine() => Grid == 0 || Vessels.All.Count == 0 && Grid == 1 ? "" : Grid == 1 ? "\nPLACING INTO THE PLANET GRID (G)" : "\nPLACING INTO A VESSEL GRID (G)";

    static V3 Local(Vessel v, V3 dir) => new(M.Dot(dir, v.Ex), M.Dot(dir, v.Ey), M.Dot(dir, v.Ez));
    static string FacingName(BlockDefinition d, int state) { var f = d.State.Find("facing"); return f == null ? "north" : f.Values[f.Index((uint)state)]; }

    /// <summary>Facing index of a block placed in a vessel while looking along the local direction l (BlockActions.FacingFor in the vessel's axes).</summary>
    public static int FacingFor(BlockDefinition d, V3 l)
    {
        var f = d.State.Find("facing"); if (f == null) return 0;
        string dir = Math.Abs(l.X) > Math.Abs(l.Z) ? (l.X > 0 ? "east" : "west") : (l.Z > 0 ? "south" : "north");
        if (Array.IndexOf(f.Values, "up") >= 0 && Math.Abs(l.Y) > Math.Max(Math.Abs(l.X), Math.Abs(l.Z))) dir = l.Y > 0 ? "up" : "down";
        if (!d.FacingAway) dir = dir switch { "east" => "west", "west" => "east", "north" => "south", "south" => "north", "up" => "down", _ => "up" };
        return Math.Max(0, Array.IndexOf(f.Values, dir));
    }

    /// <summary>Cells of the multiblock that (x, y, z) belongs to (just that cell for normal blocks).</summary>
    public static List<(int x, int y, int z)> Parts(Vessel v, int x, int y, int z)
    {
        int id = v.Get(x, y, z), st = v.StateAt(x, y, z); var d = DEFS[id]; var o = new List<(int, int, int)>();
        int me = d == null || d.Parts.Length == 0 ? -1 : d.PartOf((uint)st);
        if (me < 0 && v.InRing(x) && v.Ring is { Hull: true, Nose: > 0 } hb && IsNose(id))
        {   // a hull's nose is one piece: all its panels together
            for (int i = 0; i < hb.N; i++) for (int k = hb.NoseAt; k < hb.W; k++) if (v.Get(Vessel.RX + i, 0, k) == id) o.Add((Vessel.RX + i, 0, k));
            return o;
        }
        if (me < 0) { o.Add((x, y, z)); return o; }
        string face = FacingName(d, st); int turn = ORIENT[id] ? BlockOrient.Of(st) : 0;
        var (ox, oy, oz) = BlockActions.PartOffset(face, turn, d.Parts[me]);
        for (int i = 0; i < d.Parts.Length; i++)
        {
            var (px, py, pz) = BlockActions.PartOffset(face, turn, d.Parts[i]);
            int qx = x - ox + px, qy = y - oy + py, qz = z - oz + pz; if (v.Get(qx, qy, qz) == id) o.Add((qx, qy, qz));
        }
        return o;
    }

    /// <summary>Can a block be in this cell of a vessel: in a ring's band only what is bent with it, in a hull only what its skin leaves room for (blocks cut to it, or none), and no ground there.</summary>
    public static bool Room(Vessel v, int x, int y, int z, BlockDefinition d)
    {
        if (v.InRing(x)) { if (y < 0 || y >= v.Ring.T || z < 0 || z >= v.Ring.W || v.Ring.Hull && (y != 0 || !d.HasTag("hull_skin"))) return false; }
        else if (v.Ring is { Hull: true } && v.CutBySkin(x, y, z) && Vessel.CutsToSkin(d)) { if (!v.CutFits(x, y, z)) return false; } else if (v.InBand(x, y, z)) return false;
        V3 w = v.ToWorld(v.Point(x + .5, y + .5, z + .5)); return !Collision.TerrainSolidAt(w.X, w.Y, w.Z);
    }

    static int noseId = -1, thickNose = -1;
    /// <summary>The same of thick walls (HullFrameBehavior: a crew space's that hold 100 bar).</summary>
    public static int ThickNoseId => thickNose >= 0 ? thickNose : thickNose = GameAssets.BlockReg.Has("hull_nose_thick") ? GameAssets.BlockReg.Id("hull_nose_thick") : 0;
    public static bool IsNose(int id) => id != 0 && (id == NoseId || id == ThickNoseId);
    /// <summary>The Hull Nose block: a hull's nose skin, one piece (Parts: breaking any of it breaks it all).</summary>
    public static int NoseId => noseId >= 0 ? noseId : noseId = GameAssets.BlockReg.Has("hull_nose") ? GameAssets.BlockReg.Id("hull_nose") : 0;
    /// <summary>Breaks a vessel block: its items (and a chest's contents) drop there, the rest splits into what still holds together.</summary>
    public static void Break(Vessel v, int x, int y, int z)
    {
        int id = v.Get(x, y, z); if (id == 0) return; Sounds.Of(id, "break", v.At(x, y, z));
        var cells = Parts(v, x, y, z); var drops = ItemsUtil.PlainDrops(id);
        if (IsNose(id) && cells.Count > 1) foreach (var s in drops) s.Count *= cells.Count; // (the nose: a panel for each of its cells)
        foreach (var (cx, cy, cz) in cells) if (v.Entity(cx, cy, cz) is { } e) drops.AddRange(e.AllItems().Select(s => s.Clone()));
        foreach (var c in cells) Pouring.TankBroken(v.At(c.x, c.y, c.z));
        foreach (var c in cells)
        {
            if (Pilot.V == v && c == (Pilot.PX, Pilot.PY, Pilot.PZ)) Pilot.Leave();
            v.Engines.Remove(Vessel.CellKey(c.x, c.y, c.z)); v.Set(c.x, c.y, c.z, 0);
        }
        if (GridCache.IsGridId(id)) EnergyNet.Changed();
        if (Entities.DropsOn) EntityRiding.DropAt(v, x, y, z, drops); // they ride the vessel
        Neighbours(v, cells);
        if (v.Count == 0) { Vessels.Remove(v); return; }
        // the bounds shrink only when a straight cell on them went (a ring cell's take in the whole ring); what came loose flies off
        if (cells.Any(c => !v.InRing(c.x) && (c.x == v.MinX || c.x == v.MaxX || c.y == v.MinY || c.y == v.MaxY || c.z == v.MinZ || c.z == v.MaxZ))) v.RecomputeBounds();
        if (v.Build == null) foreach (var p in VesselSplit.SplitAround(v, cells)) p.Asleep = false; // (one still being built doesn't hold together yet)
    }

    /// <summary>Places block id into vessel cell (x, y, z) as a player looking along look would; false with a reason if it can't go there.</summary>
    /// <param name="orient">which way its top points in the vessel's grid (<see cref="BlockOrient"/>; 0 = the vessel's up)</param>
    public static bool Place(Vessel v, int x, int y, int z, int id, V3 look, out string why, bool upperHalf = false, int orient = 0, (int x, int y, int z)? on = null)
    {
        why = null; var d = DEFS[id]; if (d == null || id == 0) { why = "Nothing to place"; return false; }
        if (LIQ[id] && id != Blocks.Water) { why = "Only water can be poured onto a vessel"; return false; } // (water: a full cell, then it flows: VesselWater)
        if (!VesselAssembly.CanBeOnVessel(d)) { why = $"{d.Name} can't be on a vessel yet"; return false; }
        if (!ORIENT[id]) orient = 0;
        var ff = d.State.Find("facing"); int facing = BlockActions.Mounted(d, FacingFor(d, BlockOrient.Back(orient, v.DirToCell(x, y, z, look))), on); // in the block's own frame (a ring cell's: bent with it)
        uint word = (uint)BlockOrient.With(ff != null ? (int)ff.With(0, facing) : 0, orient);
        var hf = d.State.Find("half");
        if (hf != null && hf.Packed && hf.Values != null && Array.IndexOf(hf.Values, "top") >= 0 && Array.IndexOf(hf.Values, "bottom") >= 0)
            word = hf.With(word, Array.IndexOf(hf.Values, upperHalf ? "top" : "bottom"));
        var cells = new List<(int x, int y, int z, uint w)>();
        if (d.Parts.Length == 0) cells.Add((x, y, z, word));
        else
        {
            string face = ff != null ? ff.Values[facing] : "north";
            foreach (var part in d.Parts) { var (ox, oy, oz) = BlockActions.PartOffset(face, orient, part); cells.Add((x + ox, y + oy, z + oz, d.State.Apply(word, part.State))); }
        }
        bool skin = d.HasTag("hull_skin");
        foreach (var c in cells)
        {
            if (v.InRing(c.x) && v.Ring.Hull)
            {   // a hull's skin: one thin layer of panels (up its nose a panel becomes the nose's seamless skin)
                if (c.y != 0 || c.z < 0 || c.z >= v.Ring.W) { why = "Outside the hull's skin"; return false; }
                if (v.Ring.Nose > 0 && c.z >= v.Ring.NoseAt && NoseId > 0) { if (id == GameAssets.BlockReg.Id("hull_skin")) id = NoseId; else if (d.IdName == "hull_skin_thick") id = ThickNoseId; d = DEFS[id]; }
                if (!skin) { why = "Only hull skin panels go in a hull's skin (blocks go inside it, on the grid)"; return false; }
            }
            if (v.InRing(c.x) && (c.y < 0 || c.y >= v.Ring.T || c.z < 0 || c.z >= v.Ring.W))
            {   // the ring's curved cells only exist in its band, where they are close to 1 m wide
                why = c.y >= v.Ring.T ? $"Too close to the axis for the ring's curved blocks (its band is {v.Ring.Rin:0} to {v.Ring.Rout:0} m out): this needs a straight section"
                                      : "Outside the ring's band"; return false;
            }
            if (v.Get(c.x, c.y, c.z) is int was && was != 0 && !LIQ[was]) { why = $"{d.Name} needs {cells.Count} free cells"; return false; } // (water is pushed out, as on the planet)
            if (v.Ring is { Hull: true } && !v.InRing(c.x) && v.CutBySkin(c.x, c.y, c.z) && Vessel.CutsToSkin(d))
            {   // a plain block cut to the skin (a deck's or a bulkhead's edge)
                if (!v.CutFits(c.x, c.y, c.z)) { why = "No room there: the skin fills that cell"; return false; }
            }
            else if (v.InBand(c.x, c.y, c.z)) { why = v.Ring.Hull ? "Too close to the hull's skin: only plain blocks go there, cut to it (not machines)" : "That is in the ring's band: only its curved blocks go there (place against the ring's cells)"; return false; }
            V3 w = v.ToWorld(c.x + .5, c.y + .5, c.z + .5); if (Collision.TerrainSolidAt(w.X, w.Y, w.Z)) { why = "The ground is in the way"; return false; }
        }
        string cant = null; BlockOrient.Placing = orient; bool can = BEH[id] is not { } beh || beh.CanPlaceAt(v.At(x, y, z), id, out cant); BlockOrient.Placing = 0;
        if (!can) { why = cant; return false; } // seeds need farmland
        bool touches = false;
        var nb = new List<(int x, int y, int z)>();
        foreach (var c in cells)
        {
            if (touches) break;
            v.Around(c.x, c.y, c.z, nb); // across the seam between straight cells and a ring's band too
            foreach (var (nx, ny, nz) in nb) if (v.Get(nx, ny, nz) != 0 && !cells.Any(o => (o.x, o.y, o.z) == (nx, ny, nz))) { touches = true; break; }
        }
        if (!touches) { why = "It must touch the vessel with a whole face"; return false; }
        // one block entity for a single block; a multiblock's machine makes its own on its main part (OnPlace), as on the planet
        var under = cells.Select(c => (id: v.Get(c.x, c.y, c.z), st: v.StateAt(c.x, c.y, c.z))).ToList(); // (water there: put back if the player is in the way)
        foreach (var c in cells) v.Set(c.x, c.y, c.z, id, (int)c.w, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? new BlockEntity(default, id, d.State) : null);
        // in the way: aboard this vessel the player's box stands in its grid (Riding), else the planet's up
        if (P.on && !Pilot.Seated && (P.ride == v ? Riding.Col(v, P.lp) : Collision.Pcol(P.p, PlayerPhysics.HW))) { for (int i = 0; i < cells.Count; i++) v.Set(cells[i].x, cells[i].y, cells[i].z, under[i].id, under[i].st); v.RecomputeBounds(); why = "You are in the way"; return false; }
        if (BlockKinds.Is(id)) { BlockKinds.Clicked = on is { } o ? v.At(x + o.x, y + o.y, z + o.z) : null; if (BEH[id] == null) BlockKinds.Placed(v.At(x, y, z), id); }
        BEH[id]?.OnPlace(v.At(x, y, z), id); BlockKinds.Clicked = null; Sounds.Of(id, "place", v.At(x, y, z));
        Neighbours(v, cells.Select(c => (c.x, c.y, c.z)).ToList());
        if (GridCache.IsGridId(id)) EnergyNet.Changed();
        v.Asleep = false; v.SleepT = 0;
        return true;
    }

    /// <summary>
    /// The cell a block placed against vessel cell (hx, hy, hz) goes into, for a ray along dir that hit it at world point `point`: the cell
    /// beyond the face of the block the ray went in through (a thin block, a plate lying on its cell's far side: the cell over that face,
    /// however flat the ray), worked out in the hit cell's grid (a ring cell's: the ring's, so it is the curved neighbour across the face,
    /// around the ring's start too). upper: the ray hit the upper half (slabs); step: from the hit cell to the new one (its orientation).
    /// False: no cell for it.
    /// </summary>
    public static bool Target(Vessel v, int hx, int hy, int hz, V3 point, V3 dir, out int tx, out int ty, out int tz, out bool upper, out (int x, int y, int z) step)
    {
        bool ring = v.InRing(hx);
        V3 G(V3 w) => v.GridCoords(v.ToLocal(w), ring);
        static int F(double a) => (int)Math.Floor(a);
        V3 hl = G(point);
        // the face it went in through: from the hit point (in the cell's own 0..1), the nearest way out of the block's selection boxes
        // among the faces that look back along the ray
        int id = v.Get(hx, hy, hz), st = VARG[id] ? v.StateAt(hx, hy, hz) : 0; V3 f = InCell(v, hx, hy, hz, point); int best = Sheets.Face(id, st, f, v.DirToCell(hx, hy, hz, dir));
        if (best >= 0)
        {
            (tx, ty, tz) = v.Next(hx, hy, hz, best, out int back); // across the seam: the other grid's cell there (a straight cell on the band's inner face)
            upper = DY[best] < 0 || (DY[best] == 0 && f.Y > .5); step = (-DX[back], -DY[back], -DZ[back]); return true; // in the new cell's own axes
        }
        // no face found (the hit point deep in the block): the cell the ray came from, as before
        V3 before = point - dir * .06, bl = G(before);
        tx = v.Wrap(F(bl.X)); ty = F(bl.Y); tz = F(bl.Z);
        for (int k = 0; k < 20 && (tx, ty, tz) == (hx, hy, hz); k++) { before -= dir * .05; bl = G(before); tx = v.Wrap(F(bl.X)); ty = F(bl.Y); tz = F(bl.Z); }
        upper = false; step = default;
        if ((tx, ty, tz) == (hx, hy, hz)) return false;
        upper = ty < hy || (ty == hy && hl.Y - Math.Floor(hl.Y) > .5);
        int dx = tx - hx; if (ring) { int n = v.Ring.N; dx = ((dx % n) + n) % n; if (dx > n / 2) dx -= n; }
        step = (dx, ty - hy, tz - hz); return true;
    }

    /// <summary>A world point in a vessel cell's own 0..1 (a ring cell's: the ring's).</summary>
    internal static V3 InCell(Vessel v, int x, int y, int z, V3 point)
    {
        bool ring = v.InRing(x); V3 l = v.GridCoords(v.ToLocal(point), ring); double fx = l.X - x; if (ring) { int n = v.Ring.N; fx = ((fx % n) + n) % n; if (fx > n / 2.0) fx -= n; } return new V3(fx, l.Y - y, l.Z - z);
    }

    /// <summary>The orientation "upright" means in a vessel cell: the way the player aboard stands (or floated last); otherwise against the
    /// gravity felt there (landed: the planet's up), or the vessel's own up in free fall.</summary>
    public static int Upright(Vessel v, int x, int y, int z)
    {
        if (P.ride == v)
        {   // the way the player stands, in the cell's own axes (a ring cell's: turned with the ring)
            V3 u = v.DirToCell(x, y, z, v.DirToWorld(Riding.UpLocal));
            return BlockOrient.FromDir(u.X, u.Y, u.Z);
        }
        V3 g = v.DirToCell(x, y, z, VesselPhysics.FeltAt(v, v.ToWorld(x + .5, y + .5, z + .5)));
        return g.Len < Riding.Weightless ? 0 : BlockOrient.FromDir(-g.X, -g.Y, -g.Z);
    }

    /// <summary>The blocks next to changed cells hear of it, as on the planet (cables and fences join or let go of their neighbours).</summary>
    public static void Neighbours(Vessel v, List<(int x, int y, int z)> cells)
    {
        var nb = new List<(int x, int y, int z)>();
        foreach (var c in cells)
        {
            v.Around(c.x, c.y, c.z, nb);
            foreach (var (nx, ny, nz) in nb)
            {
                int nid = v.Get(nx, ny, nz);
                if (nid == 0 || BEH[nid] is not { } b || cells.Contains((nx, ny, nz))) continue;
                b.OnNeighborChanged(v.At(nx, ny, nz), nid, v.At(c.x, c.y, c.z));
            }
        }
    }
    /// <summary>Cables, pipes and fences of a vessel joined to the neighbours they have in its grid (a vessel built or loaded: the states it
    /// was saved or assembled with may point at blocks that are not there).</summary>
    public static void Reconnect(Vessel v)
    {
        foreach (var (x, y, z, id, _) in v.Made().ToList()) if (BEH[id] is ConnectingBehavior cb) cb.OnPlace(v.At(x, y, z), id);
    }

    /// <summary>Right click on a vessel block that has a use: a door opens / closes, a chest (any block with a window) opens with its contents.</summary>
    public static bool CanUse(Vessel v, int x, int y, int z)
    {
        var d = DEFS[v.Get(x, y, z)]; if (d == null) return false;
        return BlockKinds.CanTurn(d.Id) || d.Vessel?.Command == true || d.UiId.Length > 0 || d.Behavior == "door" || (BEH[v.Get(x, y, z)]?.Usable ?? false);
    }
    public static void Use(Vessel v, int x, int y, int z)
    {
        int id = v.Get(x, y, z); var d = DEFS[id]; if (d == null) return;
        if (BlockKinds.CanTurn(id)) { BlockKinds.Next(v.At(x, y, z)); return; }
        if (d.Behavior == "door" && d.State.Find("open") is { } f)
        {
            int open = f.Index((uint)v.StateAt(x, y, z)) == 0 ? 1 : 0;
            foreach (var (cx, cy, cz) in Parts(v, x, y, z)) v.Set(cx, cy, cz, id, (int)f.With((uint)v.StateAt(cx, cy, cz), open), v.Entity(cx, cy, cz)); Sounds.Of(id, open != 0 ? "use" : "shut", v.At(x, y, z));
            return;
        }
        if (d.UiId.Length == 0 || d.Cabin != null) { int was = v.StateAt(x, y, z); BEH[id]?.OnUse(v.At(x, y, z), id, was); if (BEH[id] is not HatchBehavior) Sounds.Used(v.At(x, y, z), id, was); return; } // a machine's own use (a solar panel's mode)
        if (d.UiId.Length > 0)
        {
            var e = v.Entity(x, y, z);
            if (e == null) { e = new BlockEntity(default, id, d.State); v.Set(x, y, z, id, v.StateAt(x, y, z), e); }
            Sounds.Of(id, "use", v.At(x, y, z)); UI.OpenEntityUi(d.UiId, e, id, () => Vessels.All.Contains(v) && v.Entity(x, y, z) == e);
        }
    }

    /// <summary>Grid 2: a block placed against the planet goes into the vessel whose grid has an empty cell there touching it.</summary>
    public static bool PlaceNear(V3 at, int id, V3 look, out string why)
    {
        why = "No vessel next to that place";
        foreach (var v in Vessels.All.OrderBy(q => (q.BoundsCentre - at).Len))
        {
            if ((v.BoundsCentre - at).Len > v.BoundsRadius + 2) continue;
            V3 l = v.ToLocal(at); int x = (int)Math.Floor(l.X), y = (int)Math.Floor(l.Y), z = (int)Math.Floor(l.Z);
            if (v.Get(x, y, z) != 0) continue;
            bool near = false; for (int k = 0; k < 6 && !near; k++) near = v.Get(x + DX[k], y + DY[k], z + DZ[k]) != 0;
            if (!near) continue;
            return Place(v, x, y, z, id, look, out why);
        }
        return false;
    }
}
