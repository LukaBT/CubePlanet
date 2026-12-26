namespace CubePlanet;

/// <summary>Every vessel of the world: collision and ray tests against them, using them, putting one back into the planet grid.</summary>
public static class Vessels
{
    public static readonly List<Vessel> All = new();
    public static int NextId = 1;
    public static void Clear() { Explosions.Clear(); foreach (var v in All.ToArray()) Remove(v); Bearings.Clear(); Joints.Clear(); NextId = 1; Highlight.VT = null; Pilot.V = null; P.ride = null; DockAutopilot.Load(null); LaunchAutopilot.V = null; OrbitAutopilot.Abort(); MoonPilot.V = null; AirlessPilot.V = null; CapsuleReturn.V = null; PlacePilot.V = null; }
    public static Vessel Add(Vessel v)
    {
        if (v.Id == 0) v.Id = NextId++; else NextId = Math.Max(NextId, v.Id + 1);
        All.Add(v); v.Listed = true;
        foreach (var (k, e) in v.Ents) { var (x, y, z) = Vessel.Unkey(k); e.Pos = v.At(x, y, z); BlockStates.entities[e.Pos.Key] = e; }
        if (v.Ents.Count > 0) EnergyNet.Changed();
        VesselEditing.Reconnect(v);
        return v;
    }
    /// <summary>Takes a vessel out of the world (docked into another, put back, broken up): its block entities leave the block entity table
    /// (those that moved on to another vessel or the planet already have their new cells there).</summary>
    public static void Remove(Vessel v)
    {
        if (!All.Remove(v)) return;
        v.Listed = false;
        foreach (var (k, e) in v.Ents)
        {
            var (x, y, z) = Vessel.Unkey(k); long key = v.At(x, y, z).Key;
            if (BlockStates.entities.TryGetValue(key, out var g) && g == e) BlockStates.entities.Remove(key);
        }
        if (v.Ents.Count > 0) EnergyNet.Changed();
    }
    /// <summary>The vessel with this id (null: none).</summary>
    public static Vessel ById(int id) { var a = All; for (int i = 0; i < a.Count; i++) if (a[i].Id == id) return a[i]; return null; }

    /// <summary>Inside a vessel block's collision box (players and animals stand on vessels this way, like on elevator cars).</summary>
    public static bool SolidAt(double x, double y, double z)
    {
        var w = new V3(x, y, z);
        foreach (var v in All)
        {
            if (v.Count == 0) continue;
            V3 c = v.BoundsCentre; double r = v.BoundsRadius;
            if ((w - c).Len2 > r * r) continue;
            if (v.SolidAt(w)) return true;
        }
        return false;
    }

    /// <summary>The vessel with a solid block at world point w, or null.</summary>
    public static Vessel At(V3 w)
    {
        foreach (var v in All)
        {
            if (v.Count == 0) continue;
            V3 c = v.BoundsCentre; double r = v.BoundsRadius;
            if ((w - c).Len2 <= r * r && v.SolidAt(w)) return v;
        }
        return null;
    }
    /// <summary>Velocity of the vessel's material at world point w (its centre of mass's velocity and its spin).</summary>
    public static V3 PointVel(Vessel v, V3 w) => v.Vel + M.Cross(v.AngVel, w - v.ToWorld(v.CoM));

    public sealed class Hit { public Vessel V; public int X, Y, Z; public double Dist; public V3 Point; public int Id; }
    /// <summary>The first vessel block whose selection box the ray enters within reach (steps of 0.05 m), or null.</summary>
    public static Hit Raycast(V3 from, V3 dir, double reach)
    {
        Hit best = null;
        foreach (var v in All)
        {
            if (v.Count == 0) continue;
            V3 c = v.BoundsCentre; double r = v.BoundsRadius, along = M.Dot(c - from, dir);
            if ((c - from).Len > reach + r || along < -r) continue;
            V3 lo = v.ToLocal(from), ld = new(M.Dot(dir, v.Ex), M.Dot(dir, v.Ey), M.Dot(dir, v.Ez));
            double t0 = Math.Max(0, along - r), t1 = Math.Min(reach, along + r);
            if (best != null) t1 = Math.Min(t1, best.Dist);
            for (double t = t0; t <= t1; t += .05)
                if (v.SelectsAt(lo + ld * t, out int x, out int y, out int z) && !(Pilot.V == v && (x, y, z) == (Pilot.PX, Pilot.PY, Pilot.PZ))) { best = new Hit { V = v, X = x, Y = y, Z = z, Dist = t, Point = from + dir * t, Id = v.Get(x, y, z) }; break; }
        }
        return best;
    }

    /// <summary>Points the block outline at the vessel block in view when it is nearer than the planet block (Highlight.TG), else clears it.</summary>
    public static void Target(double reach)
    {
        Highlight.VT = null; Highlight.VP = null; if (All.Count == 0) return;
        var cam = new V3(C.x, C.y, C.z); var h = Raycast(cam, C.f, reach); var tg = Highlight.TG;
        if (h == null || (tg != null && (new V3(tg.x, tg.y, tg.z) - cam).Len < h.Dist)) return;
        Highlight.TG = null; Highlight.VT = CellCorners(h.V, h.X, h.Y, h.Z); Highlight.VP = h.V.At(h.X, h.Y, h.Z);
    }

    /// <summary>World corners of a vessel cell (for outlines), in the order Highlight uses (bit 0: x, bit 1: y, bit 2: z).</summary>
    public static V3[] CellCorners(Vessel v, int x, int y, int z)
    {
        var o = new V3[8];
        for (int i = 0; i < 8; i++) o[i] = v.ToWorld(x + (i & 1), y + ((i >> 1) & 1), z + ((i >> 2) & 1));
        return o;
    }

    // ---------- using a vessel's blocks ----------
    /// <summary>Is the block a seat to fly from (of a cabin: only its seats)?</summary>
    public static bool IsSeat(int id, int state) => DEFS[id]?.Vessel is { Command: true } && (Cabin.Of(id) == null || Cabin.RoleOf(id, state) == Cabin.Role.Seat);
    static long putBackAsk; static int putBackId;
    /// <summary>Right click on a vessel block: the command pod seats the player (<see cref="Pilot"/>); sneak + right click (twice) on the pod
    /// of a vessel still where it was built puts it back into the planet grid.</summary>
    public static void Use(Hit h, bool sneaking = false)
    {
        var d = DEFS[h.Id];
        if (d?.Vessel is not { Command: true } || !IsSeat(h.Id, h.V.StateAt(h.X, h.Y, h.Z))) { VesselEditing.Use(h.V, h.X, h.Y, h.Z); return; }
        if (!sneaking) { Pilot.Sit(h.V, h.X, h.Y, h.Z); return; }
        if (!h.V.Home) { UI.Note("This vessel has moved: it can't go back into the ground", 2.5); return; }
        long now = Environment.TickCount64;
        if (putBackId != h.V.Id || now - putBackAsk > 5000)
        {
            putBackId = h.V.Id; putBackAsk = now;
            UI.Note($"{h.V.Name}: {h.V.Count} blocks, {Mass.Text(h.V.Mass)}. Sneak + right-click the pod again to put it back into the ground", 5); return;
        }
        putBackId = 0;
        if (!PutBack(h.V, out string why)) UI.Note(why, 3); else UI.Note($"{h.V.Name} is part of the ground again", 3);
    }

    /// <summary>Puts every block of a vessel that has not moved back into the planet cells it came from (states, chests and tanks too).</summary>
    public static bool PutBack(Vessel v, out string why)
    {
        why = null;
        if (!v.Home) { why = "It has moved"; return false; }
        var home = new BlockPos(false, v.HomeB, v.HomeF, v.HomeX, v.HomeY, v.HomeZ);
        var cells = new List<(BlockPos p, int id, int state, BlockEntity e)>();
        foreach (var (x, y, z, id, state) in v.Cells())
        {
            if (!home.TryOffset(x, y, z, out var p) || p.B != v.HomeB || p.F != v.HomeF) { why = "Its cells are no longer in the grid"; return false; }
            int there = p.Id;
            if (there != 0 && !LIQ[there] && SPC[there] == 0) { why = $"{BN[there]} is in the way"; return false; }
            cells.Add((p, id, state, v.Entity(x, y, z)));
        }
        foreach (var c in cells) c.p.Set(c.id, c.state);
        Remove(v);
        foreach (var c in cells) if (c.e != null) { c.e.Pos = c.p; BlockStates.entities[c.p.Key] = c.e; }
        foreach (var c in cells) BlockActions.NotifyNeighbors(c.p);
        return true;
    }
}
