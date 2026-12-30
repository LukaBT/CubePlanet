namespace CubePlanet;

/// <summary>What an entity type does each tick (properties.definition.behavior). The default is a plain physics body.</summary>
public class EntityBehavior
{
    static readonly Dictionary<string, EntityBehavior> all = new()
    {
        [""] = new EntityBehavior(), ["player"] = new PlayerEntityBehavior(), ["item"] = new ItemEntityBehavior(),
        ["projectile"] = new ProjectileBehavior(), ["animal"] = new AnimalBehavior(),
    };
    public static EntityBehavior For(string name) => all.TryGetValue(name ?? "", out var b) ? b : all[""];

    /// <summary>A new entity (not one loaded from a save).</summary>
    public virtual void Init(Entity e) { if (e.Def.MaxHealth > 0 && !e.Numbers.ContainsKey("health")) e.SetNum("health", e.Def.MaxHealth); }
    public virtual void Tick(Entity e, double dt) => EntityPhysics.Move(e, dt);
    /// <summary>Damage from a hit (from = where it came from). False if it takes no damage.</summary>
    public virtual bool Hurt(Entity e, double damage, V3 from)
    {
        if (e.Def.MaxHealth <= 0 || e.HurtT > 0 || e.Removed) return false;
        e.HurtT = .5; e.SetNum("health", e.Num("health") - damage);
        V3 g = e.Up, away = e.Pos - from; away = M.Nrm(away - g * M.Dot(away, g));
        e.Vel += away * 4 + g * 4; // knock-back
        if (e.Num("health") <= 0) Die(e);
        return true;
    }
    protected virtual void Die(Entity e)
    {
        e.Removed = true;
        foreach (var (item, min, max) in e.Def.Drops)
        {
            int count = Entities.Rng.Next(min, max + 1);
            if (count > 0 && GameAssets.ItemReg.Has(item)) Entities.DropItem(new ItemStack(GameAssets.ItemReg.Id(item), count), e.Center, Entities.PopVelocity(e.Up), Entities.BlockDropDelay);
        }
    }
}

/// <summary>The player as an entity: its body moves with the player physics (<see cref="PlayerPhysics"/>); this keeps the entity at the same
/// place so other entities can find it (item pickup, projectiles). Saved in world.json with the camera and inventory, not in the entity files.</summary>
public sealed class PlayerEntityBehavior : EntityBehavior
{
    public override void Tick(Entity e, double dt)
    {
        var P = PlayerPhysics.P;
        if (P.on) { e.Pos = P.p; e.Vel = P.vh + P.gv * P.vu; e.OnGround = P.gnd; e.InLiquid = P.wet; }
        else { V3 c = new(C.x, C.y, C.z); e.Pos = c - Up(c) * PlayerPhysics.EYE; e.Vel = new V3(); }
        e.Look = C.f;
    }
    static V3 Up(V3 p) => EntityPhysics.Up(p);
    public override bool Hurt(Entity e, double damage, V3 from) => false; // no player health yet
}

/// <summary>
/// A dropped item stack: falls, floats, slides; picked up by the player when close (after its pickup delay); joins same items lying close by
/// into one stack (<see cref="Entities"/> merges them); disappears after despawn_time seconds in loaded land, like Minecraft's 5 minutes.
/// </summary>
public sealed class ItemEntityBehavior : EntityBehavior
{
    public override void Init(Entity e) { if (!e.Numbers.ContainsKey("pickup")) e.SetNum("pickup", e.Def.PickupDelay); }
    public override void Tick(Entity e, double dt)
    {
        var s = e.Item; if (s == null || s.IsEmpty) { e.Removed = true; return; }
        EntityPhysics.Move(e, dt);
        double wait = e.Num("pickup"); if (wait > 0) e.SetNum("pickup", Math.Max(0, wait - dt));
        var pl = Entities.Player;
        if (wait <= 0 && pl != null && PlayerPhysics.P.on && (pl.Center - e.Center).Len < e.Def.PickupRadius)
        {
            int had = s.Count; PlayerInventory.Add(s); if (s.Count < had) Sounds.Play("pick_up", e.Center); // takes what fits; the rest stays on the ground
            if (s.Count <= 0) { e.Item = null; e.Removed = true; }
        }
    }
    public override bool Hurt(Entity e, double damage, V3 from) => false;
}

/// <summary>An arrow-like projectile: flies with gravity and a little drag, damages the first living entity it passes through (more when
/// faster), sticks in the block it hits and falls again when that block is gone.</summary>
public sealed class ProjectileBehavior : EntityBehavior
{
    public override void Tick(Entity e, double dt)
    {
        if (e.Num("stuck") > 0)
        {
            if (EntityPhysics.Hit(e.Pos - e.Up * .02, e.HalfW + .03, e.Def.Height + .04)) { Pickup(e, dt); return; } // still touching the block it hit
            e.SetNum("stuck", 0); // the block it was stuck in was broken
        }
        V3 from = e.Center; double speed = e.Vel.Len;
        EntityPhysics.Move(e, dt);
        V3 to = e.Center;
        long owner = (long)e.Num("owner");
        foreach (var t in Entities.All)
        {
            if (t == e || t.Removed || t.Uid == owner || t.Def.MaxHealth <= 0) continue;
            if ((t.Center - from).Len > (to - from).Len + t.Def.Width + t.Def.Height) continue;
            int steps = Math.Max(8, (int)Math.Ceiling((to - from).Len / .08)); // fast arrows: samples closer than the smallest animal
            for (int k = 0; k <= steps; k++)
                if (t.Contains(from + (to - from) * ((double)k / steps), .05))
                {
                    t.Beh.Hurt(t, e.Def.Damage * Math.Max(.25, speed / 20), from); e.Removed = true; return;
                }
        }
        if (e.Blocked && !e.InLiquid) { e.SetNum("stuck", 1); e.Vel = new V3(); return; }
        if (e.Vel.Len2 > 1e-4) e.Look = M.Nrm(e.Vel);
    }
    /// <summary>A stuck projectile with a pickup_item goes back into the inventory when the player walks by (after half a second).</summary>
    static void Pickup(Entity e, double dt)
    {
        var pl = Entities.Player; string it = e.Def.PickupItem;
        if (it.Length == 0 || pl == null || !PlayerPhysics.P.on || e.Num("stuck_t") < .5 || (pl.Center - e.Center).Len > 1.5 || !GameAssets.ItemReg.Has(it)) { e.SetNum("stuck_t", e.Num("stuck_t") + dt); return; }
        var s = new ItemStack(GameAssets.ItemReg.Id(it), 1); PlayerInventory.Add(s); if (s.Count == 0) e.Removed = true;
    }
}
