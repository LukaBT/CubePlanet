namespace CubePlanet;

/// <summary>
/// A thing that moves freely in the world (not on the block grid): the player, a dropped item stack, an arrow, an animal. Its type is an
/// <see cref="EntityDefinition"/>; its instance state is position, velocity, facing, age, a packed state word and the numbers / inventories
/// its definition's instance_state declares (an item entity's stack is its 1-slot inventory "item"). All of it is saved (<see cref="EntitySave"/>).
/// </summary>
public sealed class Entity
{
    /// <summary>Unique and kept across saves (projectiles remember who shot them, later: leashes, riders).</summary>
    public long Uid;
    public readonly EntityDefinition Def; public readonly EntityBehavior Beh;
    /// <summary>Position = the bottom centre of the hitbox (the feet); Look = the way it faces (any length; animals keep it along the ground).</summary>
    public V3 Pos, Vel, Look;
    public double Age; public uint State;
    public readonly Dictionary<string, double> Numbers = new();
    public readonly Dictionary<string, ItemStack[]> Inventories = new();
    // set by the physics each tick (not saved)
    public bool OnGround, InLiquid, HitWall, Blocked, Removed;
    /// <summary>Walk animation phase and hurt cooldown (not saved).</summary>
    public double Anim, HurtT, ThinkT;
    /// <summary>Is its land loaded (checked twice a second, not every frame).</summary>
    internal bool LoadedNow; internal double LoadCheckT;
    /// <summary>Item merging: where the stack was and how big when it was last compared with its neighbours (unchanged pairs are not compared again).</summary>
    internal V3 MergePos; internal int MergeCount = -1;
    /// <summary>Time saved up while far from the camera (ticked 20 times a second there instead of every frame).</summary>
    internal double Pending, CheckT;
    /// <summary>Position, facing and walk phase before the last tick: drawing blends to the current ones (ticks are 20 a second).</summary>
    public V3 PrevPos, PrevLook; public double PrevAnim;
    /// <summary>Aboard a vessel (<see cref="EntityRiding"/>): its position, the one before the last tick and velocity in the vessel's grid,
    /// and its up there (a local axis and sign); Pos and Vel follow from them every frame. Rail: its orbit while coasting in space.</summary>
    public Vessel Ride; public V3 LPos, PrevL, LVel, LLook; public int RideAxis = 1, RideSign = 1; public Kepler.Rail Rail; // (LLook: its facing in the vessel's grid: it turns with it)
    /// <summary>How far between its last tick and the next one the entity is (0..1), for drawing.</summary>
    public double Blend => Math.Clamp(Pending / Entities.Step, 0, 1);
    public V3 DrawPos => Ride is { } rv ? rv.ToWorld(PrevL + (LPos - PrevL) * Blend) : PrevPos + (Pos - PrevPos) * Blend;
    public V3 DrawLook { get { var l = PrevLook + (Look - PrevLook) * Blend; return l.Len2 > 1e-9 ? l : Look; } }
    public double DrawAnim => PrevAnim + (Anim - PrevAnim) * Blend;

    public Entity(EntityDefinition def, long uid)
    {
        Def = def; Uid = uid; Beh = EntityBehavior.For(def.Behavior);
        foreach (var f in def.State.Entity)
        {
            if (f.Type == "inventory") Inventories[f.Name] = new ItemStack[f.Slots];
            else Numbers[f.Name] = f.DefNumber;
        }
    }
    public double Num(string name) => Numbers.TryGetValue(name, out double v) ? v : 0;
    public void SetNum(string name, double v) => Numbers[name] = v;
    public ItemStack[] Inv(string name) => Inventories.TryGetValue(name, out var a) ? a : null;
    /// <summary>An item entity's stack (null for other entities).</summary>
    public ItemStack Item { get => Inv("item")?[0]; set { var a = Inv("item"); if (a != null) a[0] = value; } }
    public V3 Up => Ride is { } rv ? rv.DirToWorld(EntityRiding.LocalUp(this)) : EntityPhysics.Up(Pos);
    public V3 Center => Pos + Up * (Def.Height * .5);
    public double HalfW => Def.Width * .5;
    /// <summary>Mass in kg: an item entity weighs what its stack does.</summary>
    public double Mass => Item is { IsEmpty: false } s ? (s.Def?.Mass ?? 0) * s.Count : Def.Mass;
    /// <summary>Is the point inside the hitbox (a box standing on Pos, its sides along the block grid; a little wider for aiming at small things)?</summary>
    public bool Contains(V3 p, double pad = 0)
    {
        V3 g = Up, d = p - Pos; double y = M.Dot(d, g); if (y < -pad || y > Def.Height + pad) return false;
        var (a1, a2) = GridAx(Pos, g); double hw = HalfW + pad;
        return Math.Abs(M.Dot(d, a1)) <= hw && Math.Abs(M.Dot(d, a2)) <= hw;
    }
    public override string ToString() => $"{Def.IdName}#{Uid}" + (Item is { IsEmpty: false } s ? $" ({s})" : "");
}
