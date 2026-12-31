namespace CubePlanet;

/// <summary>Breaking, placing, using and picking blocks with the item in the selected hotbar slot.</summary>
public static class BlockEditing
{

    // ---------- editing ----------
    /// <summary>March along the view ray; returns the first solid block hit plus the empty cell just before it.</summary>
    /// <remarks>A block is hit where the ray enters one of its selection boxes (geometry.selection). px/py/pz is the last point in the cell before
    /// the hit cell, so placing next to a slab or a flower never lands inside that block's own cell.</remarks>
    public static RayHit Raycast(double reach)
    {
        double px = C.x, py = C.y, pz = C.z, lx0 = C.x, ly0 = C.y, lz0 = C.z; long cell = long.MinValue;
        for (double t = 0; t <= reach; t += .04) // (finer than the thinnest block: a plate 6 cm thick looked at straight on was missed one time in ten at 7)
        {
            double x = C.x + C.f.X * t, y = C.y + C.f.Y * t, z = C.z + C.f.Z * t;
            if (x * x + y * y + z * z < CORE * CORE)
            {
                int ci = (int)Math.Floor(x), cj = (int)Math.Floor(y), ck = (int)Math.Floor(z); long key = long.MinValue + 1 + cEk(ci, cj, ck); // core cells, kept apart from the band cell hashes
                if (key != cell) { px = lx0; py = ly0; pz = lz0; cell = key; }
                int id = CoreAt(x, y, z), st = VARG[id] ? BlockStates.Get(new BlockPos(true, 0, 0, ci, cj, ck)) : 0;
                if (Selects(id, st, x - ci, y - cj, z - ck)) return new RayHit { x = x, y = y, z = z, px = px, py = py, pz = pz, core = true, id = id, state = st, ci = ci, cj = cj, ck = ck };
                lx0 = x; ly0 = y; lz0 = z; continue;
            }
            int bi = P2b(x, y, z);
            if (bi >= 0)
            {
                int f = PF, bx = PX, by = PY, bz = PZ; double fx = PFX, fy = PFY, fz = PFZ;
                long key = Mix(bi * 6 + f, bx, by, bz);
                if (key != cell) { px = lx0; py = ly0; pz = lz0; cell = key; }
                int hb = Blk(bi, f, bx, by, bz), st = VARG[hb] ? BlockStates.GetCell(bi, f, bx, by, bz) : 0;
                if (Selects(hb, st, fx, fy, fz)) return new RayHit { x = x, y = y, z = z, px = px, py = py, pz = pz, id = hb, state = st, bi = bi, f = f, bx = bx, by = by, bz = bz };
            }
            lx0 = x; ly0 = y; lz0 = z;
        }
        return null;
    }
    /// <param name="useClick">the right button went down this frame: using a block (door, chest...) happens once per click, not while held</param>
    /// <param name="sneaking">sneak + right click places against a usable block instead of using it</param>
    public static void Edit(bool brk, bool plc, bool sneaking = false, bool useClick = false)
    {
        var held = PlayerInventory.Held;
        var T = Raycast(P.on ? 6 : 10);
        if (plc && Detonator.Held)
        {   // the detonator: a charge links to it, anywhere else fires them
            if (!useClick) return; var vt = Vessels.Raycast(new V3(C.x, C.y, C.z), C.f, P.on ? 6 : 10);
            if (vt != null && ChargeBehavior.Is(vt.Id)) VesselEditing.Use(vt.V, vt.X, vt.Y, vt.Z); else if (T != null && ChargeBehavior.Is(T.id)) BlockActions.Use(BlockPos.Of(T)); else Detonator.Fire(new V3(C.x, C.y, C.z)); return;
        }
        if (plc && held is { IsEmpty: false } && held.Def?.Behavior == "lighter")
        {
            if (!useClick) return; V3 eye = new(C.x, C.y, C.z); var lit = Vessels.All.Count > 0 ? Vessels.Raycast(eye, C.f, P.on ? 6 : 10) : null; if (lit != null && T != null && lit.Dist > (new V3(T.x, T.y, T.z) - eye).Len) lit = null; Flames.ByHand(T, lit); return;
        }
        // a vessel block nearer than the planet block: use it, break it, or place against it (into the vessel's grid, or the planet's with G)
        if (Vessels.All.Count > 0 && Vessels.Raycast(new V3(C.x, C.y, C.z), C.f, P.on ? 6 : 10) is { } vh && (T == null || vh.Dist < (new V3(T.x, T.y, T.z) - new V3(C.x, C.y, C.z)).Len))
        {
            var v = vh.V;
            bool pod = Vessels.IsSeat(vh.Id, v.StateAt(vh.X, vh.Y, vh.Z));
            // the pod: right click sits, sneak + right click puts an unmoved vessel back; doors and chests: right click uses them;
            // sneak + right click places against them
            if (plc && sneaking && BlockKinds.CanTurn(vh.Id)) { if (useClick) BlockKinds.Next(v.At(vh.X, vh.Y, vh.Z), true); return; }
            if (plc && (pod ? !sneaking || v.Home : !sneaking && VesselEditing.CanUse(v, vh.X, vh.Y, vh.Z)))
            {
                if (useClick) { if (pod) Vessels.Use(vh, sneaking); else VesselEditing.Use(v, vh.X, vh.Y, vh.Z); }
                return;
            }
            if ((brk || plc) && held is { IsEmpty: false } && held.Def?.Behavior == "bucket") { WaterSim.VesselBucketUse(held, vh, brk, plc); return; } // water aboard
            if (brk) { if (Digging.Through(v.At(vh.X, vh.Y, vh.Z))) { PlayerInventory.Taking = true; try { VesselEditing.Break(v, vh.X, vh.Y, vh.Z); } finally { PlayerInventory.Taking = false; } } return; }
            if (plc && held is { IsEmpty: false } && held.Def?.Behavior == "hoe") { if (useClick && !Farming.Till(v.At(vh.X, vh.Y, vh.Z))) UI.Note("A hoe tills dirt or grass with air above it", 1.5); return; } // farming aboard
            if (!plc) return;
            if (held is { IsEmpty: false } && held.Def?.Behavior == "spawn_entity") { if (useClick && !Entities.SpawnOnVessel(held, v, vh.X, vh.Y, vh.Z, vh.Point)) UI.Note("Nothing can appear there", 1.5); return; } // an animal aboard
            int put = PlayerInventory.HeldBlock; if (put == 0) return;
            V3 before = vh.Point - C.f * .06; string why;
            if (VesselEditing.Grid == 1)
            {   // into the planet's grid, at the cell in front of the vessel face
                if (!BlockPos.TryAt(before.X, before.Y, before.Z, out var wat) || !BlockActions.Replaceable(wat.Id)) return;
                if (Vessels.SolidAt(wat.Center.X, wat.Center.Y, wat.Center.Z)) { UI.Note("A vessel is in the way", 1.5); return; }
                if (!BlockActions.Place(wat, put, C.f, out why)) UI.Note(why, 1.5); else if (P.on && Pcol(P.p, HW)) ItemsUtil.Remove(wat); else GameMode.Placed(wat);
                return;
            }
            if (Sheets.Is(put) && Sheets.Find(vh, C.f, sneaking, out var sp))
            {   // a plate: where one points
                if (sp.At.Vessel is not { } pv) return; if (!VesselEditing.Place(pv, sp.At.X, sp.At.Y, sp.At.Z, put, Sheets.Way(sp.At, sp.Side), out why)) UI.Note(why, 1.5); else GameMode.Placed(sp.At); return;
            }
            // the cell the ray came from, in the hit cell's grid (a ring cell's: the ring's)
            if (!VesselEditing.Target(v, vh.X, vh.Y, vh.Z, vh.Point, C.f, out int tx, out int ty, out int tz, out bool upperV, out var step)) return;
            int vo = BlockOrient.ForPlacing(put, step.x, step.y, step.z, VesselEditing.Upright(v, tx, ty, tz), BEH[put] is CropBehavior); // any way up
            if (!VesselEditing.Place(v, tx, ty, tz, put, C.f, out why, upperV, vo, (-step.x, -step.y, -step.z))) UI.Note(why, 1.5); else { if (!GameMode.Survival && BEH[put] is BatteryBehavior && v.Entity(tx, ty, tz) is { } full) full.SetNum("energy", BatteryBehavior.Capacity); GameMode.Placed(v.At(tx, ty, tz)); }
            return;
        }
        if (plc && sneaking && T != null && BlockKinds.CanTurn(T.id)) { if (useClick) BlockKinds.Next(BlockPos.Of(T), true); return; }
        if (plc && !sneaking && T != null && BlockActions.CanUse(T.id)) { if (useClick) BlockActions.Use(BlockPos.Of(T)); return; }
        if (plc && T != null && VesselEditing.Grid == 2 && PlayerInventory.HeldBlock is int vb && vb != 0 && !LIQ[vb])
        {   // G: into a vessel's grid, against the planet block aimed at
            if (!VesselEditing.PlaceNear(new V3(T.px, T.py, T.pz), vb, C.f, out string vwhy)) UI.Note(vwhy, 1.5); else PlayerInventory.UseOne();
            return;
        }
        if (held is { IsEmpty: false } && held.Def?.Behavior == "bucket") { BucketUse(held, brk, plc); return; }
        if (brk && T != null && held is { IsEmpty: false } && held.Def?.Behavior == "drill") { Tools.Drill(held, BlockPos.Of(T), C.f); return; }
        if (brk && T != null && held is { IsEmpty: false } && held.Def?.Behavior == "chainsaw") { Tools.Chainsaw(held, BlockPos.Of(T)); return; }
        if (plc && held is { IsEmpty: false } && held.Def?.Behavior == "wire_spool") { if (T != null && useClick) Wires.Use(BlockPos.Of(T)); return; }
        if (plc && held is { IsEmpty: false } && held.Def?.Behavior == "spawn_entity") { if (T != null && useClick && !Entities.SpawnFromItem(held, T)) UI.Note("Nothing can appear there", 1.5); return; }
        if (brk && Entities.Attack(P.on ? 6 : 10)) return; // an animal in front of the block: hit it
        if (plc && held is { IsEmpty: false } && held.Def?.Behavior == "hoe") { if (T != null && useClick) { if (!Farming.Till(BlockPos.Of(T))) UI.Note("A hoe tills dirt or grass with air above it", 1.5); } return; }
        if (T == null) return;
        if (brk)
        {
            int old0 = T.id; if (!Digging.Through(BlockPos.Of(T))) return;
            PlayerInventory.Taking = true; try { BlockActions.Break(BlockPos.Of(T)); } finally { PlayerInventory.Taking = false; }
            if (UWP[old0]) PlaceWater(T.x, T.y, T.z); // underwater plants leave water behind, not an air pocket
            V3 g = M.Nrm(new V3(T.x, T.y, T.z));
            for (int k = 1; k < 6; k++)
            {
                double X = T.x + g.X * k, Y = T.y + g.Y * k, Z = T.z + g.Z * k; int b = GetAt(X, Y, Z);
                if (SPC[b] != 0 && ATT[b] == 0 || SnowCover.Is(b)) { SetAt(X, Y, Z, 0); if (UWP[b]) PlaceWater(X, Y, Z); } else break;
            }
        }
        else if (plc)
        {
            bool rp = SPC[T.id] != 0 || SnowCover.Is(T.id) && !(SnowCover.Is(PlayerInventory.HeldBlock) && SnowCover.Layers(T.state) == 8);
            double X = rp ? T.x : T.px, Y = rp ? T.y : T.py, Z = rp ? T.z : T.pz;
            int sel = PlayerInventory.HeldBlock; if (sel == 0) return;
            if (Sheets.Is(sel) && Sheets.Find(T, C.f, sneaking, out var sp))
            {   // a plate: where one points
                if (Vessels.All.Count > 0 && Vessels.SolidAt(sp.At.Center.X, sp.At.Center.Y, sp.At.Center.Z)) { UI.Note("A vessel is in the way", 1.5); return; }
                if (!BlockActions.Place(sp.At, sel, Sheets.Way(sp.At, sp.Side), out string cant)) UI.Note(cant, 1.5); else if (P.on && Pcol(P.p, HW)) { ItemsUtil.Remove(sp.At); UI.Note("You are in the way", 1.5); } else GameMode.Placed(sp.At);
                return;
            }
            if ((X - C.x) * (X - C.x) + (Y - C.y) * (Y - C.y) + (Z - C.z) * (Z - C.z) > 1 && BlockPos.TryAt(X, Y, Z, out var at))
            {
                if (LIQ[sel]) { PlaceLiquid(X, Y, Z, 8, sel); return; }
                if (Vessels.All.Count > 0 && Vessels.SolidAt(at.Center.X, at.Center.Y, at.Center.Z)) { UI.Note("A vessel is in the way", 1.5); return; }
                // upper half like Minecraft: clicked the underside of a block, or the upper half of a side face
                bool upper; var hitPos = BlockPos.Of(T);
                if (at.TryOffset(0, 1, 0, out var above) && above.Equals(hitPos)) upper = true;
                else if (at.TryOffset(0, -1, 0, out var below) && below.Equals(hitPos)) upper = false;
                else { LocalAt(T.x, T.y, T.z, out _, out double hy, out _); upper = hy > .5; }
                // any way up: the clicked face's direction in the new cell's axes (none when a plant there is replaced)
                int po = 0; (int x, int y, int z)? on = null;
                if (!rp) { var (ax, ay, az) = at.Axes(); V3 dd = at.Center - hitPos.Center; po = BlockOrient.ForPlacing(sel, Math.Sign(Math.Round(M.Dot(dd, ax))), Math.Sign(Math.Round(M.Dot(dd, ay))), Math.Sign(Math.Round(M.Dot(dd, az))), 0, BEH[sel] is CropBehavior); on = (-Math.Sign(Math.Round(M.Dot(dd, ax))), -Math.Sign(Math.Round(M.Dot(dd, ay))), -Math.Sign(Math.Round(M.Dot(dd, az)))); }
                if (!BlockActions.Place(at, sel, C.f, out string why, upper, po, on)) { UI.Note(why, 1.5); return; }
                if (!GameMode.Survival && BEH[sel] is BatteryBehavior && BlockStates.EntityOrNew(at, sel) is { } full) full.SetNum("energy", BatteryBehavior.Capacity); // (a new battery comes charged, as a new tank comes full)
                if (P.on && Pcol(P.p, HW)) ItemsUtil.Remove(at); /* would trap the player: undo (no drops) */ else GameMode.Placed(at);
            }
        }
    }
    public static void PickBlock()
    {
        var T = Raycast(P.on ? 6 : 10); int id;
        // a vessel block nearer than the planet block: that one (as Edit chooses)
        if (Vessels.All.Count > 0 && Vessels.Raycast(new V3(C.x, C.y, C.z), C.f, P.on ? 6 : 10) is { } vh && (T == null || vh.Dist < (new V3(T.x, T.y, T.z) - new V3(C.x, C.y, C.z)).Len)) id = vh.Id;
        else if (T == null) return;
        else id = T.core ? T.id : Blk(T.bi, T.f, T.bx, T.by, T.bz);
        if (id == 0 || LIQ[id]) return;
        PlayerInventory.PickBlock(id);
    }
}
