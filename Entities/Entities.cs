namespace CubePlanet;

/// <summary>
/// Every entity of the world being played: spawning, ticking (only where the land is loaded, so nothing falls through ungenerated chunks),
/// merging dropped items, dropping items from broken blocks and the player's hand, and finding the entity the player looks at.
/// Saved by <see cref="EntitySave"/>.
/// </summary>
public static class Entities
{
    public static readonly List<Entity> All = new();
    static readonly Dictionary<long, Entity> byUid = new();
    /// <summary>The next unique id (saved with the world).</summary>
    public static long NextUid = 1;
    public static Random Rng { get; private set; } = new(12345);
    /// <summary>The entities' random numbers from the start again (a self-test whose animals' wandering must not depend on the tests before it).</summary>
    public static void Reseed(int seed = 12345) => Rng = new Random(seed);
    /// <summary>The player's entity (made when the first tick runs in a world).</summary>
    public static Entity Player;
    /// <summary>Seconds before the player can pick up items: from broken blocks / dropped from the hand (Minecraft: 10 and 40 ticks).</summary>
    public const double BlockDropDelay = .5, HandDropDelay = 2;
    /// <summary>Off for headless world builders that break blocks (demo worlds): breaking then drops nothing.</summary>
    public static bool DropsOn = true;
    /// <summary>Entity tick length: 20 ticks a second (the player excepted).</summary>
    public const double Step = .05;

    public static Entity Get(long uid) => byUid.TryGetValue(uid, out var e) ? e : null;
    public static int Count(string idName) => All.Count(e => !e.Removed && e.Def.IdName == idName);

    /// <summary>A new entity of this type at pos (Init runs: item pickup delay, full health ...).</summary>
    public static Entity Spawn(EntityDefinition d, V3 pos, V3 vel = default)
    {
        var e = new Entity(d, NextUid++) { Pos = pos, Vel = vel, Look = Collision.GridAx(pos, EntityPhysics.Up(pos)).Item1 };
        e.PrevPos = e.Pos; e.PrevLook = e.Look;
        e.Beh.Init(e); Add(e); return e;
    }
    public static Entity Spawn(string name, V3 pos, V3 vel = default) => Spawn(GameAssets.EntityReg.Get(name), pos, vel);
    /// <summary>Adds an entity as it is (loading a save).</summary>
    public static void Add(Entity e)
    {
        if (byUid.ContainsKey(e.Uid)) e.Uid = NextUid++; // two saves merged / a damaged file: keep ids unique
        All.Add(e); byUid[e.Uid] = e; NextUid = Math.Max(NextUid, e.Uid + 1);
        if (e.PrevPos.Len2 == 0) { e.PrevPos = e.Pos; e.PrevLook = e.Look; }
        e.Pending = (e.Uid % 16) / 16.0 * Step; // spread the ticks of many entities over the frames
    }
    /// <summary>Forgets every entity (leaving a world, the self-test's save / reload).</summary>
    public static void Clear() { All.Clear(); byUid.Clear(); Player = null; NextUid = 1; mergeT = 0; GameClock.Reset(); NaturalSpawn.FirstThin = true; }

    // ---------- item drops ----------
    static EntityDefinition itemDef;
    static EntityDefinition ItemDef => itemDef ??= GameAssets.EntityReg.All.FirstOrDefault(d => d.Behavior == "item");
    /// <summary>A dropped item stack lying in the world (null if the game has no item entity type).</summary>
    public static Entity DropItem(ItemStack s, V3 pos, V3 vel, double pickupDelay)
    {
        if (s == null || s.IsEmpty || ItemDef == null) return null;
        var e = Spawn(ItemDef, pos, vel); e.Item = s.Clone(); e.SetNum("pickup", pickupDelay); return e;
    }
    /// <summary>The little pop a dropped item gets: up and a bit sideways.</summary>
    public static V3 PopVelocity(V3 up)
    {
        var (a, b) = Collision.GridAx(up * World.R, up);
        return a * (Rng.NextDouble() * 2.4 - 1.2) + b * (Rng.NextDouble() * 2.4 - 1.2) + up * (2 + Rng.NextDouble() * 1.5);
    }
    /// <summary>Items from a broken block, popping out of its cell.</summary>
    public static void DropAt(BlockPos p, IEnumerable<ItemStack> stacks)
    {
        if (p.Vessel is { } v) { if (DropsOn) EntityRiding.DropAt(v, p.X, p.Y, p.Z, stacks); } // they ride the vessel
        else DropAt(p.Center, stacks);
    }
    /// <summary>Items popping out of a world point (a vessel block broken).</summary>
    public static void DropAt(V3 c, IEnumerable<ItemStack> stacks)
    {
        if (!DropsOn) return;
        V3 g = EntityPhysics.Up(c); var (a, b) = Collision.GridAx(c, g);
        foreach (var s in stacks)
        {
            if (s == null || s.IsEmpty) continue;
            for (int left = s.Count; left > 0;)
            {   // whole stacks only (a chest's slot may hold more than a stack after a size change)
                int n = Math.Min(left, s.MaxStack); left -= n;
                V3 at = c - g * .3 + a * (Rng.NextDouble() * .5 - .25) + b * (Rng.NextDouble() * .5 - .25);
                DropItem(new ItemStack(s.Item, n, s.State), at, PopVelocity(g), BlockDropDelay);
            }
        }
    }
    /// <summary>Q: throws one of the held items (all of them with ctrl) the way the player looks.</summary>
    public static bool DropHeld(bool all)
    {
        var h = PlayerInventory.Held; if (h == null || h.IsEmpty || ItemDef == null) return false;
        int n = all ? h.Count : 1; if (!Throw(new ItemStack(h.Item, n, h.State))) return false;
        h.Count -= n; if (h.Count <= 0) PlayerInventory.Hotbar[PlayerInventory.Selected] = null; return true;
    }
    /// <summary>Throws a stack where one looks (Q, or beside an open window). False: nothing can lie about here, one keeps it.</summary>
    public static bool Throw(ItemStack s)
    {
        if (ItemDef == null) return false;
        V3 eye = new(C.x, C.y, C.z), g = PlayerPhysics.P.ride != null ? PlayerPhysics.P.gv : EntityPhysics.Up(eye);
        bool floating = PlayerPhysics.P.ride != null && Riding.Floating;
        var e = DropItem(s, eye - g * .35 - g * (ItemDef.Height * .5), Riding.WorldVel() * (PlayerPhysics.P.ride != null || PlayerPhysics.P.space ? 1 : 0) + C.f * (floating ? 2 : 5) + g * (floating ? 0 : 1.5), HandDropDelay);
        if (e != null && PlayerPhysics.P.ride is { } v) EntityRiding.Board(e, v); // thrown aboard: it moves with the vessel
        return true;
    }

    // ---------- tick ----------
    static double mergeT;
    /// <summary>Time spent (Stopwatch ticks) and calls, for the bench report.</summary>
    public static long ProfTicks, ProfCalls, MergeMaxTicks, MergeTicks, MergePasses; public static int MergeLastMoving;
    public static void Tick(double dt)
    {
        long prof0 = System.Diagnostics.Stopwatch.GetTimestamp(); try { TickInner(dt); } finally { ProfTicks += System.Diagnostics.Stopwatch.GetTimestamp() - prof0; ProfCalls++; }
    }
    static void TickInner(double dt)
    {
        if (!World.Started && Player == null && All.Count == 0) return;
        if (Player == null && World.Started && GameAssets.EntityReg.All.FirstOrDefault(d => d.Behavior == "player") is { } pd) { Player = Spawn(pd, PlayerPhysics.P.p); }
        int n = All.Count; // entities spawned during the tick start next tick
        for (int i = 0; i < n; i++)
        {
            var e = All[i]; if (e.Removed) continue;
            if (e != Player)
            {   // frozen in unloaded land (like Minecraft); whether it is loaded is checked twice a second (thousands of saved animals cost little)
                if (e.Ride == null && e.Num("ride") > 0) Reboard(e);
                if ((e.LoadCheckT -= dt) <= 0) { e.LoadCheckT = .5; e.LoadedNow = e.Ride != null || LoadedAt(e.Pos); }
                if (!e.LoadedNow && !EntityRiding.InSpace(e)) continue; // aboard a vessel and in space it always moves
            }
            if (e == Player) { e.Beh.Tick(e, dt); continue; } // the player's body follows the player physics every frame
            // everything else: fixed 20 ticks a second like Minecraft (ticks spread over the frames by each entity's start offset), drawn
            // between its last two positions, so the cost does not grow with the frame rate
            e.Pending += dt; int steps = 0, maxSteps = Math.Max(3, (int)Math.Ceiling(dt / Step) + 1); // time warp: as many ticks as the game time needs
            while (e.Pending >= Step && !e.Removed)
            {
                e.PrevPos = e.Pos; e.PrevLook = e.Look; e.PrevAnim = e.Anim; e.PrevL = e.LPos;
                e.Age += Step; if (e.HurtT > 0) e.HurtT -= Step;
                e.Beh.Tick(e, Step); e.Pending -= Step;
                if (e.Def.DespawnTime > 0 && e.Age > e.Def.DespawnTime) e.Removed = true;
                if (e.Pos.Len < 1 || double.IsNaN(e.Pos.X)) e.Removed = true; // fell to the planet's centre / broke
                if (++steps >= maxSteps) { e.Pending = 0; break; } // a long frame: catch up at most 3 ticks more
            }
            EntityRiding.Sync(e); // aboard: where the vessel is now (it moved since the tick)
        }
        mergeT += dt; if (mergeT >= .25) { mergeT = 0; long m0 = System.Diagnostics.Stopwatch.GetTimestamp(); MergeItems(); long mt = System.Diagnostics.Stopwatch.GetTimestamp() - m0; MergeMaxTicks = Math.Max(MergeMaxTicks, mt); MergeTicks += mt; MergePasses++; MergeLastMoving = mergeMoving.Count; }
        GameClock.Tick(dt);
        if (All.Any(e => e.Removed)) { foreach (var e in All) if (e.Removed) byUid.Remove(e.Uid); All.RemoveAll(e => e.Removed); }
    }
    /// <summary>A saved entity that was aboard a vessel: aboard it again once it is loaded (its place in the vessel's grid).</summary>
    static void Reboard(Entity e)
    {
        if (Vessels.ById((int)e.Num("ride")) is not { } v) return;
        e.Ride = v; e.LPos = new V3(e.Num("ride_x"), e.Num("ride_y"), e.Num("ride_z")); e.PrevL = e.LPos;
        e.LVel = new V3(e.Num("ride_vx"), e.Num("ride_vy"), e.Num("ride_vz")); e.RideAxis = (int)e.Num("ride_axis"); e.RideSign = e.Num("ride_sign") < 0 ? -1 : 1;
        foreach (var k in RideKeys) e.Numbers.Remove(k);
        EntityRiding.Sync(e); e.PrevPos = e.Pos;
    }
    internal static readonly string[] RideKeys = { "ride", "ride_x", "ride_y", "ride_z", "ride_vx", "ride_vy", "ride_vz", "ride_axis", "ride_sign" };
    static bool LoadedAt(V3 p) => BlockPos.TryAt(p.X, p.Y, p.Z, out var bp) && bp.Loaded;

    /// <summary>
    /// Item stacks of the same item (and state) closer than their merge_radius join: the smaller stack moves into the bigger one up to the
    /// stack size (what does not fit stays), so a mine's worth of broken stone ends up as a few full stacks instead of hundreds of items.
    /// </summary>
    public static int MergeItems()
    {
        // stacks in a grid of 1-block cells (lists reused between passes); a stack that has not moved or changed since the last pass is
        // "still": two still stacks were already compared then, so only pairs with at least one moving / new / changed stack are compared
        int merged = 0; var grid = mergeGrid;
        var moving = mergeMoving; moving.Clear();
        foreach (var e in All)
            if (!e.Removed && e.Def.Behavior == "item" && e.Item is { IsEmpty: false } s2 && s2.Count < s2.MaxStack)
            {
                bool still = e.MergeCount == s2.Count && (e.Pos - e.MergePos).Len2 < 1e-4;
                e.MergePos = e.Pos; e.MergeCount = s2.Count; if (!still) moving.Add(e);
            }
        if (moving.Count == 0) return 0; // everything lies still: nothing new to compare
        foreach (var l in grid.Values) { l.Clear(); mergePool.Push(l); }
        grid.Clear();
        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
        foreach (var e in All)
        {
            if (e.Removed || e.Def.Behavior != "item" || e.Item is not { IsEmpty: false } s || s.Count >= s.MaxStack) continue;
            long k = Key((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y), (int)Math.Floor(e.Pos.Z));
            if (!grid.TryGetValue(k, out var l)) grid[k] = l = mergePool.Count > 0 ? mergePool.Pop() : new(); l.Add(e);
        }
        foreach (var a in moving)
            {
                if (a.Removed) continue;
                int ax = (int)Math.Floor(a.Pos.X), ay = (int)Math.Floor(a.Pos.Y), az = (int)Math.Floor(a.Pos.Z);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue(Key(ax + dx, ay + dy, az + dz), out var l2)) continue;
                            foreach (var b in l2)
                            {
                                if (b == a || b.Removed || a.Removed) continue;
                                ItemStack sa = a.Item, sb = b.Item;
                                if (sa == null || sb == null || !sa.Stacks(sb) || (a.Pos - b.Pos).Len > Math.Min(a.Def.MergeRadius, b.Def.MergeRadius)) continue;
                                var (big, small) = sa.Count >= sb.Count ? (a, b) : (b, a);
                                int m = Math.Min(small.Item.Count, big.Item.MaxStack - big.Item.Count); if (m <= 0) continue;
                                big.Item.Count += m; small.Item.Count -= m; merged++;
                                big.SetNum("pickup", Math.Max(big.Num("pickup"), small.Num("pickup"))); big.Age = Math.Min(big.Age, small.Age); // the joined stack lasts as long as the newest part
                                if (small.Item.Count <= 0) { small.Item = null; small.Removed = true; }
                                big.MergeCount = -1; // changed: compared again next pass
                            }
                        }
            }
        return merged;
    }
    static readonly Dictionary<long, List<Entity>> mergeGrid = new(); static readonly Stack<List<Entity>> mergePool = new(); static readonly List<Entity> mergeMoving = new();

    // ---------- looking at entities ----------
    /// <summary>The nearest living entity (one with health) on the ray within reach, and its distance; null if none.</summary>
    public static Entity Raycast(V3 from, V3 dir, double reach, out double dist)
    {
        Entity best = null; dist = reach;
        foreach (var e in All)
        {
            if (e.Removed || e == Player || e.Def.MaxHealth <= 0 || (e.Center - from).Len > reach + e.Def.Width + e.Def.Height) continue;
            for (double t = 0; t < dist; t += .05) if (e.Contains(from + dir * t, .1)) { best = e; dist = t; break; }
        }
        return best;
    }
    /// <summary>Left click on an entity: hits it (2 damage, no weapons yet). True if an entity was in front of the block the player aims at.</summary>
    public static bool Attack(double reach)
    {
        V3 eye = new(C.x, C.y, C.z); var blockHit = BlockEditing.Raycast(reach);
        double blockDist = blockHit == null ? reach : (new V3(blockHit.x, blockHit.y, blockHit.z) - eye).Len;
        var e = Raycast(eye, C.f, blockDist, out _); if (e == null) return false;
        e.Beh.Hurt(e, 2, eye); return true;
    }
    /// <summary>The same against a vessel's block: the entity appears in the cell in front of the face clicked, aboard (moving with it).</summary>
    public static bool SpawnOnVessel(ItemStack held, Vessel v, int hx, int hy, int hz, V3 point)
    {
        string name = DefinitionFile.Str(held.Def.Json, "properties.definition.entity");
        if (!GameAssets.EntityReg.Has(name) || !VesselEditing.Target(v, hx, hy, hz, point, C.f, out int x, out int y, out int z, out _, out _) || v.Get(x, y, z) != 0) return false;
        V3 c = v.ToWorld(v.Point(x + .5, y + .5, z + .5));
        var e = Spawn(GameAssets.EntityReg.Get(name), c, Vessels.PointVel(v, c)); EntityRiding.Board(e, v);
        e.LPos -= EntityRiding.LocalUp(e) * .49; e.PrevL = e.LPos; EntityRiding.Sync(e); e.PrevPos = e.Pos; // its feet on the cell's floor
        V3 look = new V3(C.x, C.y, C.z) - e.Pos, g = e.Up; if ((look - g * M.Dot(look, g)).Len2 > 1e-6) e.Look = M.Nrm(look - g * M.Dot(look, g)); // facing the player
        return true;
    }
    /// <summary>Right click with an item whose behaviour is "spawn_entity" (properties.definition.entity): the entity appears on the clicked block.</summary>
    public static bool SpawnFromItem(ItemStack held, RayHit T)
    {
        string name = DefinitionFile.Str(held.Def.Json, "properties.definition.entity");
        if (T == null || !GameAssets.EntityReg.Has(name) || !BlockPos.TryAt(T.px, T.py, T.pz, out var cell)) return false;
        V3 c = cell.Center, g = EntityPhysics.Up(c); var d = GameAssets.EntityReg.Get(name);
        var e = Spawn(d, c - g * .5 + g * .01);
        V3 look = new V3(C.x, C.y, C.z) - c; e.Look = M.Nrm(look - g * M.Dot(look, g)); // facing the player
        return true;
    }
}
