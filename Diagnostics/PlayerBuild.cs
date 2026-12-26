namespace CubePlanet;

/// <summary>
/// Builds a vessel the way a player does (VESSELS.md section 91): stands where a body fits, looks at a block, right clicks with the next one in hand (<see cref="BlockEditing.Edit"/>, the game's own click), and at the end right clicks
/// the seat twice. What cannot be built like that, and why, is told. The plan is a ready-made vessel's blocks.
/// </summary>
public sealed class PlayerBuild
{
    public readonly List<string> Cant = new(); public int Clicks, Undone, Planks, After; public Vessel Made; public string Said;
    readonly Vessel plan; readonly BlockPos origin; readonly Dictionary<(int x, int y, int z), (int id, int st)> want = new();
    static readonly V3[] Looks = MakeLooks();
    static V3[] MakeLooks()
    {   // straight and slanted ways to look, the slanted ones first (straight on, the body is mostly in the way)
        var l = new List<V3>(); foreach (var (x, y, z) in new[] { (0, -1, 0), (0, 1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1) }) l.Add(new V3(x + .013, y + .017, z + .011)); foreach (double p in new[] { -.5, .5, -1.0, 1.0, -.15, .15, -1.35, 1.35 }) for (int k = 0; k < 32; k++) { double a = k * Math.PI / 16 + .05; l.Add(new V3(Math.Cos(a) * Math.Cos(p), Math.Sin(p), Math.Sin(a) * Math.Cos(p))); } return l.ToArray();
    }
    /// <param name="at">where the plan's cell (0, 0, 0) goes in the planet's grid; the plan's axes along the grid's.</param>
    public PlayerBuild(Vessel plan, BlockPos at) { this.plan = plan; origin = at; foreach (var c in plan.Cells()) if (!LIQ[c.id]) want[(c.x, c.y, c.z)] = (c.id, c.state); Lend(); }
    /// <summary>A wagon has no seat, and only a seat can be asked to make a vessel: a helm on top of it, broken off again when it is one.</summary>
    bool lent; (int x, int y, int z)? seatAt; public (int x, int y, int z) Seat => seatAt ?? VesselPhysics.Get(plan).Pod.Value; void Lend()
    {
        if (VesselPhysics.Get(plan).Pod != null) return; var c = plan.Cells().Where(q => plan.Get(q.x, q.y + 1, q.z) == 0 && DEFS[q.id].Model == "cube").OrderByDescending(q => q.y).ThenBy(q => Math.Abs(q.x) + Math.Abs(q.z)).First(); int helm = GameAssets.BlockReg.Id("helm"); SelfTest.PutPart(plan, c.x, c.y + 1, c.z, helm, "north"); want[(c.x, c.y + 1, c.z)] = (helm, plan.StateAt(c.x, c.y + 1, c.z)); lent = true;
    }
    BlockPos At((int x, int y, int z) c) { origin.TryOffset(c.x, c.y, c.z, out var p); return p; }

    /// <summary>What a player decides by how they look and where they click: which way it faces, which way up, which half.</summary>
    static uint Turned(BlockDefinition d, uint st) { uint r = 0; if (d.State.Find("facing") is { } f) r = r * 8 + (uint)f.Index(st) + 1; if (d.State.Find("half") is { Values: not null } h && Array.IndexOf(h.Values, "top") >= 0 && Array.IndexOf(h.Values, "bottom") >= 0) r = r * 8 + (uint)h.Index(st) + 1; return r; }
    static bool Same(int id, int a, int b) => Rod(id) && Along(id, a) == Along(id, b) || Turned(DEFS[id], (uint)a) == Turned(DEFS[id], (uint)b) && (!BlockOrient.Can(id) || BlockOrient.Of(a) == BlockOrient.Of(b));
    /// <summary>A rod has no front: up is as good as down.</summary>
    static bool Rod(int id) => DEFS[id].IdName.EndsWith("_rod"); static int Along(int id, int st) { var f = DEFS[id].State.Find("facing"); return f.Values[f.Index((uint)st)] switch { "up" or "down" => 0, "north" or "south" => 1, _ => 2 }; }
    static bool Right(BlockDefinition d, int id, int st, int face) => d.State.Find("facing") is not { } f || f.Index((uint)st) == face || Rod(id) && Along(id, (int)f.With((uint)st, face)) == Along(id, st);
    static string Tell(int id, int st) { var d = DEFS[id]; string s = d.IdName; if (d.State.Find("facing") is { } f) s += " " + f.Values[f.Index((uint)st)]; if (BlockOrient.Can(id) && BlockOrient.Of(st) != 0) s += ", its top " + BlockOrient.Names[BlockOrient.Of(st)]; return s; }

    static void Hold(int block) { if (PlayerInventory.Hotbar[0] is { IsEmpty: false } h && h.Item == GameAssets.ItemReg.ItemForBlock(block)) { h.Count = 64; PlayerInventory.Selected = 0; return; } PlayerInventory.Hotbar[0] = new ItemStack(GameAssets.ItemReg.Id(DEFS[block].KindOf ?? DEFS[block].IdName), 64); PlayerInventory.Selected = 0; }
    static bool Stand(V3 eye, V3 look) { (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.f = look; V3 u = M.Nrm(eye); C.u = M.Nrm(u - look * M.Dot(u, look)); P.p = eye - u * PlayerPhysics.EYE; return !Collision.Pcol(P.p, PlayerPhysics.HW) && (Vessels.All.Count == 0 || !Vessels.All.Any(v => (v.BoundsCentre - P.p).Len < v.BoundsRadius + 3 && (v.SolidAt(P.p + u * .1) || v.SolidAt(eye)))); }

    /// <summary>One block by clicking on one beside it; false: not from here (yet).</summary>
    bool Click((int x, int y, int z) c, out string why)
    {
        var (id, st) = want[c]; var at = At(c); var d = DEFS[id]; why = "nothing beside it to click on"; if (at.Id == id && Same(id, at.State, st)) return true; if (at.Id != 0 && !LIQ[at.Id]) { why = $"{DEFS[at.Id].IdName} is in its place"; return false; }
        var (ax, ay, az) = at.Axes(); Hold(id); bool any = false, right = false; string said = null; int dead = 0; int tr = 0, body = 0, miss = 0, other = 0; string saw = "";
        for (int f = 0; f < 6; f++)
        {
            if (!at.TryOffset(DX[f], DY[f], DZ[f], out var n) || n.Id == 0 || LIQ[n.Id]) continue; any = true; V3 to = n.Center - at.Center; int orient = BlockOrient.ForPlacing(id, -DX[f], -DY[f], -DZ[f], 0, BEH[id] is CropBehavior); if (BlockOrient.Can(id) && orient != BlockOrient.Of(st)) continue;
            foreach (V3 aim in new[] { at.Center + to * .62, at.Center + to * .62 + ay * .27, at.Center + to * .62 - ay * .27, n.Center, at.Center + to * .85, at.Center + to * .52, at.Center + to * .8 + ax * .3 - az * .2, at.Center + to * .8 - ax * .3 + az * .2 }) foreach (V3 l in Looks)
                {
                    V3 look = M.Nrm(ax * l.X + ay * l.Y + az * l.Z); if (M.Dot(look, to) < .12) continue; int face = BlockActions.Mounted(d, BlockActions.FacingFor(d, at, look, orient), (DX[f], DY[f], DZ[f])); if (!Right(d, id, st, face)) continue; right = true;
                    foreach (double far in new[] { 2.4, 3.6, 5.2 })
                    {
                        tr++; if (!Stand(aim - look * far, look)) { body++; continue; } var hit = BlockEditing.Raycast(6); if (hit == null) miss++; else if (!BlockPos.Of(hit).Equals(n)) { other++; saw = DEFS[hit.id].IdName; } if (hit == null || !BlockPos.Of(hit).Equals(n) || !BlockPos.TryAt(hit.px, hit.py, hit.pz, out var before) || !before.Equals(at)) continue;
                        UI.toast = null; Clicks++; BlockEditing.Edit(false, true, BlockActions.CanUse(n.Id), true); for (int k = 0; k < 4 && at.Id != id && at.Id != 0 && d.KindOf != null && DEFS[at.Id].KindOf == d.KindOf; k++) { var held = PlayerInventory.Hotbar[0]; PlayerInventory.Hotbar[0] = null; BlockKinds.Next(at, true); PlayerInventory.Hotbar[0] = held; } if (at.Id == id && Same(id, at.State, st)) return true; said = at.Id == 0 || LIQ[at.Id] ? UI.toast : $"it came out as {Tell(at.Id, at.State)}"; if (at.Id == id) { Undone++; ItemsUtil.Remove(at); } if (++dead > 6) { why = said ?? "the click did nothing"; return false; }
                    }
                }
        }
        why = !any ? why : said ?? (!right ? $"no way of looking at what is beside it turns it to {Tell(id, st)}" : $"no place to stand from where one can click there ({tr} tried: {body} no room for the body, {miss} saw nothing, {other} saw something else first: {saw})"); return false;
    }

    /// <summary>With a plank beside it to click on, taken away again after.</summary>
    bool OnPlank((int x, int y, int z) c, out string why)
    {
        why = null; int plank = GameAssets.BlockReg.Id("oak_planks"); var at = At(c); if (at.Id != 0 && !LIQ[at.Id]) return false; bool beside = false; for (int f = 0; f < 6; f++) beside |= at.TryOffset(DX[f], DY[f], DZ[f], out var n) && n.Id != 0 && !LIQ[n.Id]; if (!beside) { why = "nothing beside it to click on"; return false; }
        for (int f = 0; f < 6; f++)
        {
            if (!at.TryOffset(DX[f], DY[f], DZ[f], out var p) || p.Id != 0 && !LIQ[p.Id]) continue; int was = p.Id; p.Set(plank); bool ok = Click(c, out string w); if (!ok) why = w; if (Sight(p)) BlockEditing.Edit(true, false); else ItemsUtil.Remove(p); if (p.Id == plank) ItemsUtil.Remove(p); if (was != 0 && p.Id == 0) p.Set(was); if (ok) { Planks++; return true; }
        }
        return false;
    }
    /// <summary>What has to stay out so that one sees the seat: the fewest blocks on a straight way to it that hold nothing else.</summary>
    List<(int x, int y, int z)> Way((int x, int y, int z) seat)
    {
        var over = want.Keys.Where(c => c.y > seat.y && Math.Abs(c.x - seat.x) <= 1 && Math.Abs(c.z - seat.z) <= 1).OrderByDescending(c => c.y).ToList(); if (over.Count > 0 && over.All(c => DEFS[want[c].id].Parts.Length == 0) && Holds(over)) return over; // (all that is over it and round that: room to reach in)
        List<(int x, int y, int z)> best = null; foreach (int f in new[] { 2, 0, 1, 4, 5 }) { var l = new List<(int x, int y, int z)>(); for (int k = 1; k <= 8; k++) { var c = (seat.x + DX[f] * k, seat.y + DY[f] * k, seat.z + DZ[f] * k); if (want.TryGetValue(c, out var q)) { if (DEFS[q.id].Parts.Length > 0) { l = null; break; } l.Add(c); } } if (l == null || l.Count == 0 || best != null && l.Count >= best.Count) continue; if (Holds(l)) best = l; } return best ?? new();
    }
    bool Holds(List<(int x, int y, int z)> without) { var all = want.Keys.Where(c => !without.Contains(c)).ToHashSet(); var q = new Queue<(int x, int y, int z)>(); var s0 = VesselPhysics.Get(plan).Pod.Value; q.Enqueue(s0); var seen = new HashSet<(int, int, int)> { s0 }; while (q.Count > 0) { var c = q.Dequeue(); for (int f = 0; f < 6; f++) { var n = (c.x + DX[f], c.y + DY[f], c.z + DZ[f]); if (all.Contains(n) && seen.Add(n)) q.Enqueue(n); } } return seen.Count == all.Count; }
    /// <summary>One block put onto the vessel it is now.</summary>
    bool ClickAboard((int x, int y, int z) c, out string why)
    {
        var s0 = VesselPhysics.Get(plan).Pod.Value; var v = Made; int x = c.x - s0.x, y = c.y - s0.y, z = c.z - s0.z; var (id, st) = want[c]; var d = DEFS[id]; Hold(id); why = "nothing beside it to click on"; int dead = 0; V3 mid = v.ToWorld(x + .5, y + .5, z + .5);
        for (int f = 0; f < 6; f++)
        {
            if (v.Get(x + DX[f], y + DY[f], z + DZ[f]) == 0) continue; V3 to = v.DirToWorld(new V3(DX[f], DY[f], DZ[f])); why = "no place to stand from where one can click there";
            foreach (V3 aim in new[] { mid + to * .62, mid + to, mid + to * .62 + v.Ey * .27, mid + to * .62 - v.Ey * .27 }) foreach (V3 l in Looks)
                {
                    V3 look = M.Nrm(v.DirToWorld(l)); if (M.Dot(look, to) < .12) continue; int face = BlockActions.Mounted(d, VesselEditing.FacingFor(d, v.DirToCell(x, y, z, look)), (DX[f], DY[f], DZ[f])); if (!Right(d, id, st, face)) continue;
                    foreach (double far in new[] { 2.4, 3.6, 5.2 })
                    {
                        if (!Stand(aim - look * far, look) || Vessels.Raycast(new V3(C.x, C.y, C.z), C.f, 6) is not { } hit || (hit.X, hit.Y, hit.Z) != (x + DX[f], y + DY[f], z + DZ[f]) || !VesselEditing.Target(v, hit.X, hit.Y, hit.Z, hit.Point, C.f, out int tx, out int ty, out int tz, out _, out _) || (tx, ty, tz) != (x, y, z)) continue;
                        UI.toast = null; Clicks++; BlockEditing.Edit(false, true, true, true); if (v.Get(x, y, z) == id && Same(id, v.StateAt(x, y, z), st)) return true; why = v.Get(x, y, z) == 0 ? UI.toast ?? "the click did nothing" : $"it came out as {Tell(v.Get(x, y, z), v.StateAt(x, y, z))}"; if (v.Get(x, y, z) != 0) return false; if (++dead > 6) return false;
                    }
                }
        }
        return false;
    }

    /// <summary>All of it, each block as soon as there is one to click on; then the seat. tick: the world goes on meanwhile.</summary>
    public Vessel Build(Action tick, string name, BlockPos? held = null)
    {
        P.on = true; P.fly = true; P.space = P.core = false; P.ride = null; VesselEditing.Grid = 0; BlockOrient.Mode = 0; UI.CloseScreen();
        // (a part of several blocks is one click: on the cell its other cells are counted from)
        var todo = new List<(int x, int y, int z)>(); foreach (var (c, (id, st)) in want) { var d = DEFS[id]; if (d.Parts.Length > 0 && d.PartOf((uint)st) is int p && !(d.Parts[Math.Max(p, 0)] is { X: 0, Y: 0, Z: 0 })) continue; todo.Add(c); }
        var seat = VesselPhysics.Get(plan).Pod ?? default; var late = new List<(int x, int y, int z)>(); if (want.TryGetValue(seat, out var sq) && DEFS[sq.id].Cabin == null && !Open(seat)) { late = Way(seat); todo.RemoveAll(late.Contains); }
        todo = todo.OrderBy(c => c.y).ThenBy(c => Math.Abs(c.x) + Math.Abs(c.z)).ToList(); var last = new Dictionary<(int, int, int), string>(); int left = -1; while (todo.Count > 0 && todo.Count != left) { left = todo.Count; todo.RemoveAll(c => { bool ok = Click(c, out string why); if (!ok) last[c] = why; return ok; }); tick(); }
        if (todo.Count > 0) { left = -1; while (todo.Count > 0 && todo.Count != left) { left = todo.Count; todo.RemoveAll(c => { bool ok = Click(c, out string why) || OnPlank(c, out why); if (!ok) last[c] = why ?? "?"; return ok; }); } }
        foreach (var g in todo.GroupBy(c => (Tell(want[c].id, want[c].st), last.GetValueOrDefault(c, "?")))) Cant.Add($"{g.Count()} x {g.Key.Item1}: {g.Key.Item2}"); tick(); if (held is { } h) { if (Sight(h)) BlockEditing.Edit(true, false); if (h.Id != 0 && !LIQ[h.Id]) Cant.Add("the plank that held it can't be broken"); } if (Assemble(name) is not { } made) return null;
        // what was left out to get at the seat, onto the vessel now
        left = -1; late.Reverse(); while (late.Count > 0 && late.Count != left) { left = late.Count; late.RemoveAll(c => { bool ok = ClickAboard(c, out string why); if (ok) After++; else last[c] = why; return ok; }); } foreach (var (c, (id, st)) in want) if (BEH[id] is RotorBehavior && plan.Entity(c.x, c.y, c.z)?.Num("cw") > .5) { var s1 = VesselPhysics.Get(plan).Pod.Value; if (!SightAboard(made, c.x - s1.x, c.y - s1.y, c.z - s1.z)) Cant.Add($"{DEFS[id].IdName}: can't be clicked on to turn the other way"); else BlockEditing.Edit(false, true, false, true); }
        if (lent) { if (SightAboard(made, 0, 0, 0)) BlockEditing.Edit(true, false); if (made.Get(0, 0, 0) != 0) Cant.Add("the helm put on it can't be broken off"); else { var s2 = VesselPhysics.Get(plan).Pod.Value; seatAt = s2; plan.Set(s2.x, s2.y, s2.z, 0); want.Remove(s2); } }
        foreach (var c in late) Cant.Add($"onto the finished vessel: {Tell(want[c].id, want[c].st)}: {last[c]}"); return made;
    }
    /// <summary>Is there a way to look at this cell in the plan, straight along the grid?</summary>
    bool Open((int x, int y, int z) c) { for (int f = 0; f < 6; f++) { if (DY[f] < 0) continue; bool free = true; for (int k = 1; k <= 6 && free; k++) free = !want.ContainsKey((c.x + DX[f] * k, c.y + DY[f] * k, c.z + DZ[f] * k)); if (free) return true; } return false; }
    Vessel Assemble(string name)
    {
        if (VesselPhysics.Get(plan).Pod is not { } s0) { Said = "it has no seat"; return null; } var seat = At(s0); int had = Vessels.All.Count; bool cabin = BEH[seat.Id] is CabinBehavior; if (cabin && want.Where(q => q.Value.id == seat.Id).Select(q => At(q.Key)).Where(q => BEH[q.Id] is CabinBehavior).FirstOrDefault(Sight) is { } wall && wall.Id == seat.Id) { } else if (!Sight(seat)) { Said = "no place to stand from where one sees its seat"; return null; } Hold(GameAssets.BlockReg.Id("helm")); PlayerInventory.Hotbar[0] = null;
        BlockEditing.Edit(false, true, false, true); Said = UI.toast; if (cabin) { if (UI.toast == null) CommandPodBehavior.Assemble(seat); Said = UI.toast; if (Vessels.All.Count == had) CommandPodBehavior.Assemble(seat); UI.CloseScreen(); } /* (its panel's button) */ else BlockEditing.Edit(false, true, false, true); if (Vessels.All.Count == had) { Said = UI.toast; return null; } Said += " / " + UI.toast; Made = Vessels.All[^1]; Made.Name = name; return Made;
    }
    /// <summary>Stands where one looks right at a block.</summary>
    internal static bool Sight(BlockPos p)
    {
        var (ax, ay, az) = p.Axes(); foreach (double far in new[] { 2.5, 3.5, 5 }) foreach (V3 l in Looks) foreach (double h in new[] { 0, .2, -.3 }) { V3 look = M.Nrm(ax * l.X + ay * l.Y + az * l.Z); if (Stand(p.Center + ay * h - look * far, look) && BlockEditing.Raycast(6) is { } hit && BlockPos.Of(hit).Equals(p)) return true; } return false;
    }

    internal static bool SightAboard(Vessel v, int x, int y, int z)
    {
        V3 mid = v.ToWorld(x + .5, y + .5, z + .5); foreach (double far in new[] { 2.5, 3.5, 5 }) foreach (V3 l in Looks) foreach (double h in new[] { 0, -.35, .35 }) { V3 look = M.Nrm(v.DirToWorld(l)); if (Stand(mid + v.Ey * h - look * far, look) && Vessels.Raycast(new V3(C.x, C.y, C.z), C.f, 6) is { } hit && hit.V == v && (hit.X, hit.Y, hit.Z) == (x, y, z)) return true; } return false;
    }
    /// <summary>What is not the same as in the plan: blocks, how they are turned, what is in them, its mass.</summary>
    public List<string> Differs()
    {
        var l = new List<string>(); if (Made == null) return l; var s0 = Seat; var groups = new Dictionary<string, int>(); void Add(string s) => groups[s] = groups.GetValueOrDefault(s) + 1;
        foreach (var (c, (id, st)) in want)
        {
            int x = c.x - s0.x, y = c.y - s0.y, z = c.z - s0.z, got = Made.Get(x, y, z); if (got != id) { Add($"{DEFS[id].IdName}: {(got == 0 ? "missing" : DEFS[got].IdName + " instead")}"); continue; } int gs = Made.StateAt(x, y, z); if (gs != st) Add($"{Tell(id, st)}: state {gs} for {st}{(Same(id, gs, st) ? "" : " (turned another way)")}");
            var a = plan.Entity(c.x, c.y, c.z); var b = Made.Entity(x, y, z); if (a == null && b == null) continue; foreach (string k in (a?.Numbers.Keys ?? Enumerable.Empty<string>()).Union(b?.Numbers.Keys ?? Enumerable.Empty<string>())) { double va = a?.Num(k) ?? 0, vb = b?.Num(k) ?? 0; if (Math.Abs(va - vb) > 1e-6 * Math.Max(1, Math.Abs(va))) Add($"{DEFS[id].IdName}: {k} {vb:0.##} for {va:0.##}"); }
        }
        int more = Made.Count - want.Count; if (more > 0) Add($"{more} blocks too many: {string.Join(", ", Made.Cells().Where(q => !want.ContainsKey((q.x + s0.x, q.y + s0.y, q.z + s0.z))).GroupBy(q => DEFS[q.id].IdName).Select(g => $"{g.Count()} {g.Key}"))}"); foreach (var (k, n) in groups.OrderByDescending(q => q.Value)) l.Add($"{n} x {k}"); return l;
    }
}
