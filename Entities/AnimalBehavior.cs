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

    public override void Init(Entity e)
    {
        base.Init(e);
        if (e.Def.Needs is { } n && !e.Numbers.ContainsKey("food"))
        { e.SetNum("food", n.FoodCap * (.6 + Entities.Rng.NextDouble() * .4)); e.SetNum("water", n.WaterCap * (.6 + Entities.Rng.NextDouble() * .4)); }
    }

    public override void Tick(Entity e, double dt)
    {
        var d = e.Def; V3 g = e.Up; var (tu, tv) = GridAx(e.Pos, g);
        double flee = e.Num("flee"); if (flee > 0) e.SetNum("flee", flee -= dt);
        e.ThinkT -= dt;
        if (e.ThinkT <= 0) { e.ThinkT = .8 + Entities.Rng.NextDouble() * .4; Think(e); flee = e.Num("flee"); }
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
                if (e.Num("gstuck") > 5 || e.Num("gtime") > 25) { e.SetNum("goal", goal = GoalNone); e.SetNum("ai_t", 3); e.SetNum("walk", 1); double a = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = tu * Math.Cos(a) + tv * Math.Sin(a); }
            }
        }
        else
        {
            double ai = e.Num("ai_t") - dt;
            if (ai <= 0)
            {   // next idea: stand still or walk somewhere
                ai = 2 + Entities.Rng.NextDouble() * 5;
                bool walk = Entities.Rng.NextDouble() < .6; e.SetNum("walk", walk ? 1 : 0);
                if (walk) { double a = Entities.Rng.NextDouble() * 2 * Math.PI; e.Look = tu * Math.Cos(a) + tv * Math.Sin(a); if (d.Aquatic) e.Look += g * (Entities.Rng.NextDouble() - .5); }
            }
            e.SetNum("ai_t", ai);
            speed = d.WalkSpeed * (e.Num("walk") > 0 ? 1 : 0);
        }
        if (d.Aquatic && e.InLiquid) swim3d = true;

        double G = PlayerPhysics.Gravity * GravK(e.Pos.Len);
        double vu = M.Dot(e.Vel, g); V3 vh = e.Vel - g * vu;
        if (swim3d)
        {   // swimming in 3D: no sinking or floating while it swims somewhere; fish turn back before leaving the water
            V3 dir = e.Look.Len2 > 1e-9 ? M.Nrm(e.Look) : tu;
            if (d.Aquatic) { V3 ahead = e.Center + dir * (e.HalfW + .6); if (!Blocks.LIQ[GetAt(ahead.X, ahead.Y, ahead.Z)]) { dir = M.Nrm(-dir + (tu * (Entities.Rng.NextDouble() - .5) + tv * (Entities.Rng.NextDouble() - .5))); e.Look = dir; } }
            want = dir * speed; V3 v = e.Vel + (want - e.Vel) * (1 - Math.Exp(-4 * dt));
            e.Vel = v + g * (G * dt * (d.Floats ? -.25 : 1)); // cancels the gravity / buoyancy the physics adds
        }
        else
        {
            V3 look = e.Look - g * M.Dot(e.Look, g); if (look.Len2 < 1e-6) look = tu; look = M.Nrm(look); e.Look = look;
            want = look * speed;
            if (d.Hop && !e.InLiquid)
            {   // hopping: push off from the ground, carried by the jump (no walking in between)
                if (e.OnGround && speed > 0 && e.HurtT <= .3) { vh = want * 1.3; vu = Math.Sqrt(2 * G * .45); }
                else if (e.OnGround) vh *= Math.Exp(-12 * dt);
            }
            else if (e.HurtT <= .3) vh += (want - vh) * (1 - Math.Exp(-(e.OnGround ? 10 : e.InLiquid ? 3 : 1) * dt)); // knock-back first, then walking
            e.Vel = vh + g * vu;
        }
        EntityPhysics.Move(e, dt);
        if (!swim3d && speed > 0 && e.HitWall && e.OnGround) e.Vel += g * Math.Sqrt(2 * G * d.JumpHeight); // jump up a step
        if (!swim3d && e.InLiquid && !d.Aquatic && M.Dot(e.Vel, g) < 2) e.Vel += g * (G * .6 * dt); // swim up
        if (d.Aquatic && !e.InLiquid && e.OnGround && Entities.Rng.NextDouble() < dt * 2) e.Vel += g * 3 + tu * (Entities.Rng.NextDouble() * 2 - 1) * 2; // flopping on land
        double hs = (e.Vel - g * M.Dot(e.Vel, g)).Len; e.Anim += hs * dt * 4;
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
        if ((n.FoodKgDay > 0 && food <= 0) || (n.WaterUnitsDay > 0 && water <= 0)) Damage(e, d.MaxHealth * day); // starving / dying of thirst: one game day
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
        if (thirsty && (!hungry || wf <= ff) && FindWater(e, n, out var wpos)) { SetGoal(e, GoalWater, wpos); return; }
        if (!hungry) return;
        // food on the ground (meat from a kill, crops, seeds)
        Entity bestItem = null; double bd = n.SenseRadius;
        foreach (var o in Entities.All)
            if (!o.Removed && o.Item is { IsEmpty: false } s && n.Foods.Any(f => f.ItemId == s.Item)) { double dd = (o.Pos - e.Pos).Len; if (dd < bd) { bd = dd; bestItem = o; } }
        if (bestItem != null) { SetGoal(e, GoalItem, bestItem.Pos); e.SetNum("tuid", bestItem.Uid); return; }
        // prey
        if (n.Prey.Count > 0)
        {
            Entity prey = null; bd = n.SenseRadius;
            foreach (var o in Entities.All) if (!o.Removed && o != e && n.Prey.Contains(o.Def)) { double dd = (o.Pos - e.Pos).Len; if (dd < bd) { bd = dd; prey = o; } }
            if (prey != null) { SetGoal(e, GoalPrey, prey.Pos); e.SetNum("tuid", prey.Uid); return; }
        }
        if (FindBlock(e, n.SenseRadius, id => n.Foods.Any(f => f.BlockId == id && id != 0), true, out var fpos)) SetGoal(e, GoalBlock, fpos);
        else if (thirsty && FindWater(e, n, out wpos)) SetGoal(e, GoalWater, wpos);
    }
    static void SetGoal(Entity e, int goal, V3 at) { e.SetNum("goal", goal); e.SetNum("tx", at.X); e.SetNum("ty", at.Y); e.SetNum("tz", at.Z); e.SetNum("gbest", 0); e.SetNum("gstuck", 0); e.SetNum("gtime", 0); }

    static bool TargetPos(Entity e, int goal, out V3 p)
    {
        p = new V3(e.Num("tx"), e.Num("ty"), e.Num("tz"));
        if (goal == GoalItem || goal == GoalPrey)
        {
            var t = Entities.Get((long)e.Num("tuid")); if (t == null || t.Removed) return false;
            p = goal == GoalPrey ? t.Center : t.Pos; return true;
        }
        if (!BlockPos.TryAt(p.X, p.Y, p.Z, out var c) || !c.Loaded) return false;
        var n = e.Def.Needs; int id = c.Id;
        return goal == GoalBlock ? n.Foods.Any(f => f.BlockId == id) : n.Drinks.Any(w => w.BlockId == id);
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
                if (!BlockPos.TryAt(t.X, t.Y, t.Z, out var c)) return false; int id = c.Id; var f = n.Foods.FirstOrDefault(x => x.BlockId == id); if (f == null) return false;
                BlockStates.entities.Remove(c.Key); c.Set(f.BecomesId); BlockActions.NotifyNeighbors(c);
                if (f.BecomesId == Water) WaterSim.Reservoir -= 8; // a water plant eaten: its cell becomes water from the water cycle
                e.SetNum("food", Math.Min(n.FoodCap, e.Num("food") + f.Kg));
                return false;
            }
            case GoalWater:
            {
                if (!BlockPos.TryAt(t.X, t.Y, t.Z, out var c)) return false; int id = c.Id; var w = n.Drinks.FirstOrDefault(x => x.BlockId == id); if (w == null) return false;
                double drank = n.WaterCap - e.Num("water"); e.SetNum("water", n.WaterCap);
                double owed = e.Num("owed") + drank;
                if (w.Liquid && !c.Core)
                    while (owed >= 1) { int took = WaterSim.TakeWater(Wcell(c.B, c.F, c.X, c.Y, c.Z), 1); if (took == 0) break; owed -= took; WaterSim.Reservoir += took; } // the water goes on into the water cycle
                else if (!w.Liquid && owed >= w.Units) { owed -= w.Units; WaterSim.Reservoir += w.Units; c.Set(w.BecomesId); BlockActions.NotifyNeighbors(c); }
                e.SetNum("owed", owed);
                e.SetNum("wx", t.X); e.SetNum("wy", t.Y); e.SetNum("wz", t.Z); e.SetNum("wmem", 1); // remember this water
                return false;
            }
            case GoalItem:
            {
                var it = Entities.Get((long)e.Num("tuid")); if (it?.Item is not { IsEmpty: false } s) return false;
                var f = n.Foods.FirstOrDefault(x => x.ItemId == s.Item); if (f == null) return false;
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

    /// <summary>Water it can drink: the remembered spot if it still has water, else the nearest surface water / snow it sees.</summary>
    static bool FindWater(Entity e, EntityDefinition.NeedsSpec n, out V3 at)
    {
        at = default;
        if (e.Num("wmem") > 0)
        {
            V3 m = new(e.Num("wx"), e.Num("wy"), e.Num("wz"));
            if ((m - e.Pos).Len < 64 && BlockPos.TryAt(m.X, m.Y, m.Z, out var c) && c.Loaded && n.Drinks.Any(w => w.BlockId == c.Id)) { at = m; return true; }
            e.SetNum("wmem", 0); // dried up / frozen / built over
        }
        return FindBlock(e, n.SenseRadius, id => n.Drinks.Any(w => w.BlockId == id), true, out at);
    }

    /// <summary>
    /// The nearest cell within radius whose block matches: the 5 x 5 x 5 cells around it first, then 80 random cells (so a big radius costs
    /// the same). exposed: the cell above must not be solid ground or the same liquid (it can be reached: grass you can graze, water's surface).
    /// </summary>
    public static bool FindBlock(Entity e, double radius, Func<int, bool> want, bool exposed, out V3 at)
    {
        at = default; V3 g = e.Up; V3 feet = e.Pos + g * .3;
        if (!BlockPos.TryAt(feet.X, feet.Y, feet.Z, out var here)) return false;
        double best = double.MaxValue; BlockPos found = default; bool any = false; int r = Math.Max(2, (int)radius);
        void Try(int dx, int dy, int dz)
        {
            double d2 = dx * dx + dz * dz + dy * dy * 2; if (d2 >= best || d2 > radius * radius) return;
            if (!here.TryOffset(dx, dy, dz, out var q) || !q.Loaded) return;
            int id = q.Id; if (!want(id)) return;
            if (exposed && q.TryOffset(0, 1, 0, out var a)) { int ai = a.Id; if (ai == id && LIQ[id] || (ai != 0 && SPC[ai] == 0 && !LIQ[ai] && !LEAFS[ai])) return; }
            best = d2; found = q; any = true;
        }
        for (int dy = -2; dy <= 2; dy++) for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) Try(dx, dy, dz);
        for (int i = 0; i < 80; i++) Try(Entities.Rng.Next(-r, r + 1), Entities.Rng.Next(-4, 4), Entities.Rng.Next(-r, r + 1));
        if (any) at = found.Center;
        return any;
    }
}
