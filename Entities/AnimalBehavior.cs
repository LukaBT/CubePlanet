namespace CubePlanet;

/// <summary>
/// An animal (behavior "animal"). Without needs it stands around or wanders, jumps up steps (jump_height), swims, and runs away when hurt or
/// when a player or one of its hunters comes closer than flee_radius; "hop" animals move in little jumps, "aquatic" ones swim in 3D and
/// suffocate on land. With "needs" it also gets hungry and thirsty:
/// <list type="bullet">
/// <item>numbers "food" (kg in its belly, up to food_kg_day x reserve_days) and "water" (units, up to water_units_day x reserve_days) go down
///   by the day's need over a game day (Settings day length, faster with the tick speed); at 0 it loses its health over one game day.</item>
/// <item>Below half it looks around about once a second (within sense_radius; nearby cells, then random ones; remembered water first): water
///   for thirst; for hunger a food item lying on the ground, then prey it hunts, then a food block (grass, leaves, plants, crops).</item>
/// <item>It walks (or swims, if it dives) there and eats: a block turns into its "becomes" (grass -> dirt, tall grass -> air), and the world
///   grows it back by its own rules (grass spreads, plants sprout, leaves grow: <see cref="BlockGrowth"/>); an item is taken from the stack;
///   prey is bitten until it dies and its meat is eaten.</item>
/// <item>Drinking fills it up; what it drank is owed to the world and taken from the water cell a whole unit at a time (1 unit = 125 L), the
///   water going on into the water cycle (reservoir), so no water is made or lost. A snow "drink" is used up after its units.</item>
/// </list>
/// Goals are numbers too ("goal" 1 block, 2 water, 3 item, 4 prey; target "tx/ty/tz" or "tuid"), so a saved animal carries on.
/// </summary>
public sealed class AnimalBehavior : EntityBehavior
{
    const int GoalNone = 0, GoalBlock = 1, GoalWater = 2, GoalItem = 3, GoalPrey = 4;
    /// <summary>Per kind (--watchanimals): 0 thirsty looks, 1 water found, 2 not found, 3 drinks, 4 units taken, 5 meals, 6 died of thirst, 7 of hunger.</summary>
    public static readonly Dictionary<string, long[]> Stats = new();
    static void Stat(Entity e, int i, long n = 1) { if (!Stats.TryGetValue(e.Def.IdName, out var a)) Stats[e.Def.IdName] = a = new long[8]; a[i] += n; }

    public override void Init(Entity e)
    {
        base.Init(e);
        if (e.Def.Needs is { } n && !e.Numbers.ContainsKey("food"))
        { e.SetNum("food", n.FoodCap * (.6 + Entities.Rng.NextDouble() * .4)); e.SetNum("water", n.WaterCap * (.6 + Entities.Rng.NextDouble() * .4)); }
    }

    /// <summary>Bench: animal ticks, time in Think and in EntityPhysics.Move (Stopwatch ticks), block lookups the moves made.</summary>
    public static long ProfAnimalTicks, ProfThink, ProfMove, ProfMoveSolid;
    public override void Tick(Entity e, double dt)
    {
        // aboard a vessel: placed where the vessel is now (it moved since the last tick: in orbit ~70 m); it steers its velocity against the
        // vessel's grid and faces the way it faced in it
        if (e.Ride is { } rv0) { EntityRiding.Sync(e); e.Vel = rv0.DirToWorld(e.LVel); if (e.LLook.Len2 > 1e-9) e.Look = rv0.DirToWorld(e.LLook); }
        var d = e.Def; V3 g = e.Up; var (tu, tv) = GridAx(e.Pos, g);
        double flee = e.Num("flee"); if (flee > 0) e.SetNum("flee", flee -= dt);
        e.ThinkT -= dt;
        if (e.ThinkT <= 0) { e.ThinkT = .8 + Entities.Rng.NextDouble() * .4; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); Think(e); ProfThink += System.Diagnostics.Stopwatch.GetTimestamp() - t0; flee = e.Num("flee"); }
        ProfAnimalTicks++;
        Metabolism(e, dt);
        if (e.Removed) return;

        // where to go
        double speed; V3 want; bool swim3d = false;
        int goal = (int)e.Num("goal"); V3 target = default; bool hasTarget = goal != GoalNone && TargetPos(e, goal, out target);
        if (goal != GoalNone && !hasTarget) { e.SetNum("goal", goal = GoalNone); }
        if (flee > 0) speed = d.WalkSpeed * 2.2;
        else if (hasTarget)
        {
            if (Reached(e, goal, target)) { if (!Act(e, goal, target)) e.SetNum("goal", goal = GoalNone); speed = 0; }
            else
            {
                V3 to = target - e.Pos; double vto = M.Dot(to, g); V3 flat = to - g * vto;
                if (flat.Len2 > 1e-4) e.Look = M.Nrm(flat);
                speed = d.WalkSpeed * (goal == GoalPrey ? 2.4 : 1.2);
                if (d.Dives && e.InLiquid && to.Len2 > 1e-4) { swim3d = true; e.Look = M.Nrm(to); }
                // giving up: no closer for 5 s, or 25 s in all
                double dist = to.Len, best = e.Num("gbest"); e.SetNum("gtime", e.Num("gtime") + dt);
                if (dist < best - .3 || best == 0) { e.SetNum("gbest", dist); e.SetNum("gstuck", 0); } else e.SetNum("gstuck", e.Num("gstuck") + dt);
                if (e.Num("gstuck") > 5 || e.Num("gtime") > 25)
                {   // cannot get there (a high bank, a wall): avoid that spot for a while, forget it if it was a remembered one
                    SetKept(e, "bx", "by", "bz", target); e.SetNum("bt", e.Age + 60);
                    foreach (var mk in new[] { "w", "f" }) if (e.Num(mk + "mem") > 0 && (Kept(e, mk + "x", mk + "y", mk + "z") - target).Len < 3) e.SetNum(mk + "mem", 0);
                    e.SetNum("goal", goal = GoalNone); e.SetNum("ai_t", 3); e.SetNum("walk", 1); double a = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = tu * Math.Cos(a) + tv * Math.Sin(a);
                }
            }
        }
        else
        {
            double ex = e.Num("explore");
            if (ex > 0) { e.SetNum("explore", ex - dt); if (e.HitWall && !e.OnGround) { var (u2, v2) = (tu, tv); double a2 = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = u2 * Math.Cos(a2) + v2 * Math.Sin(a2); } }
            double ai = e.Num("ai_t") - dt;
            if (ai <= 0 && ex <= 0)
            {   // next idea: stand still or walk somewhere
                ai = 2 + Entities.Rng.NextDouble() * 5;
                bool walk = Entities.Rng.NextDouble() < .6; e.SetNum("walk", walk ? 1 : 0);
                if (walk) { double a = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = tu * Math.Cos(a) + tv * Math.Sin(a); if (d.Aquatic) e.Look += g * (Entities.Rng.NextDouble() - .5); }
            }
            e.SetNum("ai_t", ai);
            speed = d.WalkSpeed * (ex > 0 ? 1.2 : e.Num("walk") > 0 ? 1 : 0);
        }
        if (d.Aquatic && e.InLiquid) swim3d = true;

        double G = e.Ride is { } rg ? VesselPhysics.FeltAt(rg, e.Pos).Len : PlayerPhysics.Gravity * GravK(e.Pos.Len);
        double vu = M.Dot(e.Vel, g); V3 vh = e.Vel - g * vu;
        if (swim3d)
        {   // swimming in 3D: no sinking or floating while it swims somewhere; fish turn back before leaving the water
            V3 dir = e.Look.Len2 > 1e-9 ? M.Nrm(e.Look) : tu;
            if (d.Aquatic) { V3 ahead = e.Center + dir * (e.HalfW + .6); if (!Blocks.LIQ[IdAt(e, ahead)]) { dir = M.Nrm(-dir + (tu * (Entities.Rng.NextDouble() - .5) + tv * (Entities.Rng.NextDouble() - .5))); e.Look = dir; } }
            want = dir * speed; V3 v = e.Vel + (want - e.Vel) * (1 - Math.Exp(-4 * dt));
            e.Vel = v + g * (G * dt * (d.Floats ? -.25 : 1)); // cancels the gravity / buoyancy the physics adds
        }
        else
        {
            V3 look = e.Look - g * M.Dot(e.Look, g); if (look.Len2 < 1e-6) look = tu; look = M.Nrm(look); e.Look = look;
            if (!d.Dives && !e.InLiquid && speed > 0 && e.OnGround)
            {   // land animals do not walk into deep water (a step down into it, nothing to stand on): they turn away
                V3 ahead = e.Pos + look * (e.HalfW + .5) + g * .3, below = ahead - g * 1.2;
                bool wetAhead = Blocks.Wet(IdAt(e, ahead)), wetBelow = !wetAhead && IdAt(e, ahead) == 0 && Blocks.Wet(IdAt(e, below));
                if (wetAhead || wetBelow)
                {
                    speed = 0;
                    if ((int)e.Num("goal") == GoalWater && d.Needs is { } nw)
                    {   // at the water's edge on the way to drink: drink here
                        V3 at = wetAhead ? ahead : below;
                        if (CellAt(e, at, out var wc) && nw.DrinkBlocks.ContainsKey(wc.Id)) { Act(e, GoalWater, wc.Center); e.SetNum("goal", GoalNone); }
                    }
                    else if (e.Num("goal") == 0) { double a = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = tu * Math.Cos(a) + tv * Math.Sin(a); }
                }
            }
            want = look * speed;
            if (d.Hop && !e.InLiquid)
            {   // hopping: push off from the ground, carried by the jump (no walking in between)
                if (e.OnGround && speed > 0 && e.HurtT <= .3) { vh = want * 1.3; vu = Math.Sqrt(2 * G * .45); }
                else if (e.OnGround) vh *= Math.Exp(-12 * dt);
            }
            else if (e.HurtT <= .3) vh += (want - vh) * (1 - Math.Exp(-(e.OnGround ? 10 : 3) * dt)); // knock-back first, then walking (some control in the air: jumps up steps carry on)
            e.Vel = vh + g * vu;
        }
        long m0 = System.Diagnostics.Stopwatch.GetTimestamp(); long s0 = Collision.SolidCalls;
        if (e.Ride is { } rv1) e.LVel = Loc(rv1, e.Vel); // (the vessel's physics moves it by that)
        EntityPhysics.Move(e, dt, speed > 0 && !swim3d ? Math.Min(1.05, d.JumpHeight) : 0);
        if (e.Ride is { } rv2) { e.Vel = rv2.DirToWorld(e.LVel); g = e.Up; }
        ProfMove += System.Diagnostics.Stopwatch.GetTimestamp() - m0; ProfMoveSolid += Collision.SolidCalls - s0;
        if (!swim3d && speed > 0 && e.HitWall && e.OnGround)
        {   // jump up a step, still walking forward (the wall stopped it: without this it would land where it jumped)
            V3 lk = e.Look - g * M.Dot(e.Look, g); if (lk.Len2 > 1e-6) lk = M.Nrm(lk);
            e.Vel = lk * speed + g * Math.Sqrt(2 * G * d.JumpHeight);
        }
        if (!swim3d && e.InLiquid && !d.Aquatic && M.Dot(e.Vel, g) < 2) e.Vel += g * (G * .6 * dt); // swim up
        if (!swim3d && e.InLiquid && !d.Aquatic && e.HitWall && M.Dot(e.Vel, g) < 5) e.Vel += g * (5 - M.Dot(e.Vel, g)); // climb out onto the bank (like the player)
        if (!swim3d && e.InLiquid && !d.Dives && e.Num("goal") == 0 && e.Num("flee") <= 0 && speed == 0) e.SetNum("walk", 1); // land animals do not idle while swimming
        if (d.Aquatic && !e.InLiquid && e.OnGround && Entities.Rng.NextDouble() < dt * 2) e.Vel += g * 3 + tu * (Entities.Rng.NextDouble() * 2 - 1) * 2; // flopping on land
        double hs = (e.Vel - g * M.Dot(e.Vel, g)).Len; e.Anim += hs * dt * 4;
        if (e.Ride is { } rv3) { e.LVel = Loc(rv3, e.Vel); e.LLook = Loc(rv3, e.Look); } // (the tick ends with it placed where the vessel is: EntityRiding.Sync)
    }

    public override bool Hurt(Entity e, double damage, V3 from)
    {
        if (!base.Hurt(e, damage, from)) return false;
        V3 g = e.Up, away = e.Pos - from; e.Look = M.Nrm(away - g * M.Dot(away, g)); e.SetNum("flee", 5); e.SetNum("walk", 1); e.SetNum("goal", GoalNone);
        return true;
    }

    // ---------- hunger and thirst ----------
    static void Metabolism(Entity e, double dt)
    {
        var d = e.Def; double day = GameClock.DayFrac(dt);
        if (d.Aquatic && !e.InLiquid) Damage(e, d.MaxHealth * dt / 30); // a fish on land: dead in 30 s
        if (d.Needs is not { } n) return;
        double food = Math.Max(0, e.Num("food") - n.FoodKgDay * day), water = Math.Max(0, e.Num("water") - n.WaterUnitsDay * day);
        e.SetNum("food", food); e.SetNum("water", water);
        // without water it dies in 2 game days, without food in 5 (after its reserves are used up)
        bool dry = n.WaterUnitsDay > 0 && water <= 0, starving = n.FoodKgDay > 0 && food <= 0;
        if (dry || starving) { Damage(e, d.MaxHealth * day * Math.Max(dry ? .5 : 0, starving ? .2 : 0)); if (e.Removed) Stat(e, dry ? 6 : 7); }
    }
    static void Damage(Entity e, double h)
    {
        if (e.Def.MaxHealth <= 0) return;
        e.SetNum("health", e.Num("health") - h);
        if (e.Num("health") <= 0) { e.Removed = true; DropAll(e); }
    }
    static void DropAll(Entity e)
    {
        foreach (var (item, min, max) in e.Def.Drops)
        {
            int count = Entities.Rng.Next(min, max + 1);
            if (count > 0 && GameAssets.ItemReg.Has(item)) Entities.DropItem(new ItemStack(GameAssets.ItemReg.Id(item), count), e.Center, Entities.PopVelocity(e.Up), Entities.BlockDropDelay);
        }
    }
    public static double FoodFrac(Entity e) => e.Def.Needs is { FoodKgDay: > 0 } n ? e.Num("food") / n.FoodCap : 1;
    public static double WaterFrac(Entity e) => e.Def.Needs is { WaterUnitsDay: > 0 } n ? e.Num("water") / n.WaterCap : 1;

    // ---------- looking around (about once a second) ----------
    static void Think(Entity e)
    {
        var d = e.Def; V3 g = e.Up;
        // danger: a player or a hunter too close
        if (d.FleeRadius > 0)
        {
            Entity threat = null; double best = d.FleeRadius;
            if (Entities.Player is { } pl && PlayerPhysics.P.on) { double dd = (pl.Pos - e.Pos).Len; if (dd < best) { best = dd; threat = pl; } }
            if (d.Hunters.Count > 0)
                foreach (var o in Entities.All) if (!o.Removed && d.Hunters.Contains(o.Def)) { double dd = (o.Pos - e.Pos).Len; if (dd < best) { best = dd; threat = o; } }
            if (threat != null)
            {
                V3 away = e.Pos - threat.Pos; away -= g * M.Dot(away, g);
                if (away.Len2 > 1e-6) { e.Look = M.Nrm(away); e.SetNum("flee", Math.Max(e.Num("flee"), 1.5)); e.SetNum("goal", GoalNone); return; }
            }
        }
        if (d.Needs is not { } n || e.Num("flee") > 0) return;
        int goal = (int)e.Num("goal"); if (goal != GoalNone) return;
        double ff = FoodFrac(e), wf = WaterFrac(e);
        bool thirsty = n.WaterUnitsDay > 0 && wf < .5, hungry = n.FoodKgDay > 0 && ff < .5;
        if (thirsty && (!hungry || wf <= ff))
        {
            Stat(e, 0);
            if (FindWater(e, n, out var wpos)) { Stat(e, 1); SetGoal(e, GoalWater, wpos); return; }
            Stat(e, 2); Explore(e, true); return; // nothing in sight: go looking (downhill: water gathers low)
        }
        if (!hungry) return;
        // food on the ground (meat from a kill, crops, seeds)
        Entity bestItem = null; double bd = n.SenseRadius;
        foreach (var o in Entities.All)
            if (!o.Removed && o.Item is { IsEmpty: false } s && n.FoodItems.ContainsKey(s.Item)) { double dd = (o.Pos - e.Pos).Len; if (dd < bd) { bd = dd; bestItem = o; } }
        if (bestItem != null) { SetGoal(e, GoalItem, bestItem.Pos); e.SetNum("tuid", bestItem.Uid); return; }
        // prey
        if (n.Prey.Count > 0)
        {
            Entity prey = null; bd = n.SenseRadius * 1.5;
            foreach (var o in Entities.All) if (!o.Removed && o != e && n.Prey.Contains(o.Def)) { double dd = (o.Pos - e.Pos).Len; if (dd < bd) { bd = dd; prey = o; } }
            if (prey != null) { SetGoal(e, GoalPrey, prey.Pos); e.SetNum("tuid", prey.Uid); return; }
        }
        if (n.FoodBlocks.Count > 0 && FindSurface(e, n.SenseRadius, id => n.FoodBlocks.ContainsKey(id), out var fpos)) { SetGoal(e, GoalBlock, fpos); return; }
        if (thirsty && FindWater(e, n, out var w2)) { SetGoal(e, GoalWater, w2); return; }
        Explore(e, false);
    }
    /// <summary>
    /// Nothing to eat or drink in sight: walk one way for 15 s (looking around every second as it goes) instead of idling. Thirsty: the
    /// remembered water's way, else downhill (the lowest ground 12 blocks away in 8 directions). Hungry: the remembered grazing, else on in
    /// the way it went, turning off walls.
    /// </summary>
    static void Explore(Entity e, bool water)
    {
        if (e.Num("explore") > 0) return; // still on its way
        V3 g = e.Up; var (tu, tv) = GridAx(e.Pos, g); V3 dir = default; bool have = false;
        string mk = water ? "w" : "f";
        if (e.Num(mk + "mem") > 0)
        {
            V3 m = Kept(e, mk + "x", mk + "y", mk + "z"), to = m - e.Pos; to -= g * M.Dot(to, g);
            if (to.Len > 2 && to.Len < 160) { dir = M.Nrm(to); have = true; } else e.SetNum(mk + "mem", 0);
        }
        if (!have && water)
        {
            double low = double.MaxValue;
            for (int k = 0; k < 8; k++)
            {
                double ang = k * Math.PI / 4 + Entities.Rng.NextDouble() * .3; V3 d = tu * Math.Cos(ang) + tv * Math.Sin(ang);
                if (!ColumnTop(e, (int)Math.Round(M.Dot(d, tv) * 12), (int)Math.Round(M.Dot(d, tu) * 12), out int top, out _)) continue; // block x runs along tv, z along tu
                double hgt = top + Entities.Rng.NextDouble() * .5; if (hgt < low) { low = hgt; dir = d; have = true; }
            }
        }
        if (!have) { double ang = Entities.Rng.NextDouble() * 2 * Math.PI; dir = e.Num("walk") > 0 && e.Look.Len2 > 1e-6 ? e.Look : tu * Math.Cos(ang) + tv * Math.Sin(ang); }
        e.Look = dir; e.SetNum("explore", 15); e.SetNum("walk", 1); e.SetNum("ai_t", 15);
    }
    static void SetGoal(Entity e, int goal, V3 at) { e.SetNum("goal", goal); SetKept(e, "tx", "ty", "tz", at); e.SetNum("gbest", 0); e.SetNum("gstuck", 0); e.SetNum("gtime", 0); }

    // ---------- aboard a vessel (EntityRiding): the places it keeps are in the vessel's grid, the blocks it sees are the vessel's ----------
    /// <summary>A place it keeps (its goal, remembered water and grazing, a spot it could not reach): aboard, in the vessel's frame (the
    /// vessel moves: in orbit 1.5 km a second), else in the world's.</summary>
    static void SetKept(Entity e, string a, string b, string c, V3 w) { V3 k = e.Ride is { } v ? v.ToLocal(w) : w; e.SetNum(a, k.X); e.SetNum(b, k.Y); e.SetNum(c, k.Z); }
    static V3 Kept(Entity e, string a, string b, string c) { V3 k = new(e.Num(a), e.Num(b), e.Num(c)); return e.Ride is { } v ? v.ToWorld(k) : k; }
    /// <summary>The cell at a world point: aboard, the vessel's (a ring's band or its straight cells), else the planet's.</summary>
    static bool CellAt(Entity e, V3 w, out BlockPos p)
    {
        if (e.Ride is { } v) { v.CellAtLocal(v.ToLocal(w), out int x, out int y, out int z); p = v.At(x, y, z); return true; }
        return BlockPos.TryAt(w.X, w.Y, w.Z, out p);
    }
    static int IdAt(Entity e, V3 w) => e.Ride != null ? (CellAt(e, w, out var p) ? p.Id : 0) : GetAt(w.X, w.Y, w.Z);
    static V3 Loc(Vessel v, V3 w) => new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez));
    /// <summary>Boarded or left a vessel: the places it kept were in the other frame.</summary>
    public static void Forget(Entity e) { e.SetNum("goal", GoalNone); e.SetNum("wmem", 0); e.SetNum("fmem", 0); e.SetNum("bt", 0); }

    static bool TargetPos(Entity e, int goal, out V3 p)
    {
        p = Kept(e, "tx", "ty", "tz");
        if (goal == GoalItem || goal == GoalPrey)
        {
            var t = Entities.Get((long)e.Num("tuid")); if (t == null || t.Removed) return false;
            p = goal == GoalPrey ? t.Center : t.Pos; return true;
        }
        if (!CellAt(e, p, out var c) || !c.Loaded) return false;
        var n = e.Def.Needs; int id = c.Id;
        return goal == GoalBlock ? n.FoodBlocks.ContainsKey(id) : n.DrinkBlocks.ContainsKey(id);
    }
    static bool Reached(Entity e, int goal, V3 t)
    {
        V3 g = e.Up, d = t - e.Pos; double v = M.Dot(d, g), h = (d - g * v).Len;
        if (goal == GoalPrey) { var p = Entities.Get((long)e.Num("tuid")); return p != null && (p.Center - e.Center).Len < e.HalfW + p.HalfW + .7; }
        if (goal == GoalItem) return h < e.HalfW + .9 && Math.Abs(v) < 1.2 + e.Def.Height;
        return h < e.HalfW + 1.1 && v > -1.7 && v < e.Def.Height + .6;
    }
    /// <summary>Eats / drinks / bites at the target; true to keep the goal (prey still alive).</summary>
    static bool Act(Entity e, int goal, V3 t)
    {
        var n = e.Def.Needs;
        switch (goal)
        {
            case GoalBlock:
            {
                if (!CellAt(e, t, out var c)) return false; int id = c.Id; if (!n.FoodBlocks.TryGetValue(id, out var f)) return false;
                BlockStates.entities.Remove(c.Key); c.Set(f.BecomesId); BlockActions.NotifyNeighbors(c);
                if (f.BecomesId == Water) WaterSim.Reservoir -= 8; // a water plant eaten: its cell becomes water from the water cycle
                e.SetNum("food", Math.Min(n.FoodCap, e.Num("food") + f.Kg)); Stat(e, 5);
                SetKept(e, "fx", "fy", "fz", t); e.SetNum("fmem", 1); e.SetNum("explore", 0); // remember where it grazed
                return false;
            }
            case GoalWater:
            {
                if (!CellAt(e, t, out var c)) return false; int id = c.Id; if (!n.DrinkBlocks.TryGetValue(id, out var w)) return false;
                double drank = n.WaterCap - e.Num("water"); e.SetNum("water", n.WaterCap); Stat(e, 3);
                double owed = e.Num("owed") + drank;
                if (w.Liquid && !c.Core)
                    while (owed >= 1) { int took = WaterSim.TakeWater(Wcell(c.B, c.F, c.X, c.Y, c.Z), 1); if (took == 0) break; owed -= took; WaterSim.Reservoir += took; Stat(e, 4, took); } // the water goes on into the water cycle
                else if (w.Liquid && c.InAVessel && c.Vessel is { } dv) while (owed >= 1) { int took = VesselWater.Take(dv, c.X, c.Y, c.Z, (int)owed); if (took == 0) break; owed -= took; } // a vessel's water: in levels (VesselWater)
                else if (!w.Liquid && owed >= w.Units) { owed -= w.Units; WaterSim.Reservoir += w.Units; c.Set(w.BecomesId); BlockActions.NotifyNeighbors(c); }
                e.SetNum("owed", owed);
                SetKept(e, "wx", "wy", "wz", t); e.SetNum("wmem", 1); e.SetNum("explore", 0); // remember this water
                return false;
            }
            case GoalItem:
            {
                var it = Entities.Get((long)e.Num("tuid")); if (it?.Item is not { IsEmpty: false } s) return false;
                if (!n.FoodItems.TryGetValue(s.Item, out var f)) return false;
                while (s.Count > 0 && e.Num("food") < n.FoodCap) { s.Count--; e.SetNum("food", Math.Min(n.FoodCap, e.Num("food") + f.Kg)); }
                if (s.Count <= 0) { it.Item = null; it.Removed = true; }
                return false;
            }
            case GoalPrey:
            {
                var p = Entities.Get((long)e.Num("tuid")); if (p == null || p.Removed) return false;
                if (e.Num("atk_t") > e.Age) return true;
                p.Beh.Hurt(p, n.Attack, e.Pos); e.SetNum("atk_t", e.Age + 1); // one bite a second
                return !p.Removed; // dead: its meat is food on the ground for the next look around
            }
        }
        return false;
    }

    /// <summary>Water it can drink: the remembered spot if it still has water, else the nearest it sees (water shows from twice the sense radius).</summary>
    static bool FindWater(Entity e, EntityDefinition.NeedsSpec n, out V3 at)
    {
        at = default;
        if (e.Num("wmem") > 0)
        {
            V3 m = Kept(e, "wx", "wy", "wz");
            if ((m - e.Pos).Len < 2 * n.SenseRadius && CellAt(e, m, out var c) && c.Loaded && n.DrinkBlocks.ContainsKey(c.Id)) { at = m; return true; }
        }
        return FindSurface(e, Math.Min(48, n.SenseRadius * 2), id => n.DrinkBlocks.ContainsKey(id), out at);
    }

    /// <summary>
    /// What an animal sees: the top of the ground in each column around it (the first block from 6 above its feet down to 12 below that is
    /// not air: a plant, a leaf, water, grass), plus anything wanted on the way down (leaves in a tree crown, grass under tall grass). The 5 x 5
    /// columns around it, then 64 random columns spread evenly over the disc of the radius; the nearest match wins.
    /// </summary>
    public static bool FindSurface(Entity e, double radius, Func<int, bool> want, out V3 at)
    {
        at = default; V3 g = e.Up; V3 feet = e.Pos + g * .3;
        if (!CellAt(e, feet, out var here)) return false;
        double best = double.MaxValue; BlockPos found = default; bool any = false;
        bool bad = e.Num("bt") > e.Age; V3 badAt = Kept(e, "bx", "by", "bz");
        void Column(int dx, int dz)
        {
            double d2 = dx * dx + dz * dz; if (d2 >= best || d2 > radius * radius) return;
            if (!here.TryOffset(dx, 6, dz, out var q) || !q.Loaded) return;
            for (int dy = 6; dy >= -12; dy--)
            {
                int id = q.Id;
                if (id != 0 && want(id))
                {
                    double dd = d2 + dy * dy * 2;
                    if (dd < best && (!bad || (q.Center - badAt).Len > 2)) { best = dd; found = q; any = true; } // not where it could not get to
                    return;
                }
                if (id != 0 && SPC[id] == 0 && !LEAFS[id]) return; // solid ground / water that is not food: the surface, nothing below is seen
                if (!q.TryOffset(0, -1, 0, out q) || !q.Loaded) return;
            }
        }
        for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) Column(dx, dz);
        for (int i = 0; i < 64; i++)
        {
            double r = radius * Math.Sqrt(Entities.Rng.NextDouble()), a = Entities.Rng.NextDouble() * 2 * Math.PI;
            Column((int)Math.Round(r * Math.Cos(a)), (int)Math.Round(r * Math.Sin(a)));
        }
        if (any) at = found.Center;
        return any;
    }
    /// <summary>Height of the ground top (relative to the animal's cell) of the column dx, dz away.</summary>
    static bool ColumnTop(Entity e, int dx, int dz, out int top, out int id)
    {
        top = 0; id = 0; V3 feet = e.Pos + e.Up * .3;
        if (!CellAt(e, feet, out var here) || !here.TryOffset(dx, 8, dz, out var q)) return false;
        for (int dy = 8; dy >= -24; dy--)
        {
            if (!q.Loaded) return false;
            id = q.Id; if (id != 0 && SPC[id] == 0) { top = dy; return true; }
            if (!q.TryOffset(0, -1, 0, out q)) return false;
        }
        return false;
    }
}
