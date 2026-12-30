namespace CubePlanet;

/// <summary>
/// The big part of a block's instance state: inventories and numbers (furnace slots + cook progress, a chest's 27 slots, a machine's energy
/// and tanks). Created from the block's entity fields in instance_state; numbers start at their "default".
/// </summary>
public sealed class BlockEntity
{
    /// <summary>Its cell (a vessel's block entities move with their cells: assembly, docking, splitting, putting back; a valve's room goes
    /// with it, <see cref="GasRooms.ValveMoved"/>).</summary>
    public BlockPos Pos { get => pos; internal set { var old = pos; pos = value; if (!old.Equals(value)) GasRooms.ValveMoved(this, old); } }
    BlockPos pos;
    public readonly int BlockId;
    /// <summary>The energy that went through it in its network's last step (E/s), and in which step (what it sounds like: Sounds).</summary>
    internal float Flow; internal int FlowAt = -9;
    public readonly Dictionary<string, ItemStack[]> Inventories = new();
    public readonly Dictionary<string, double> Numbers = new();

    public BlockEntity(BlockPos pos, int blockId, StateSchema schema)
    {
        this.pos = pos; BlockId = blockId;
        foreach (var f in schema.Entity)
        {
            if (f.Type == "inventory") Inventories[f.Name] = new ItemStack[f.Slots];
            else Numbers[f.Name] = f.DefNumber;
        }
    }
    public double Num(string name) => Numbers.TryGetValue(name, out double v) ? v : 0;
    public void SetNum(string name, double v) => Numbers[name] = v;
    public ItemStack[] Inv(string name) => Inventories.TryGetValue(name, out var a) ? a : null;
    /// <summary>Text it holds (a sign's): kept as the name of a number ("#txt:" + the text), so it is saved, loaded and copied with its
    /// numbers in every save format there is.</summary>
    public string Text
    {
        get { foreach (var k in Numbers.Keys) if (k.StartsWith(TextKey, StringComparison.Ordinal)) return k[TextKey.Length..]; return ""; }
        set
        {
            foreach (var k in Numbers.Keys.Where(k => k.StartsWith(TextKey, StringComparison.Ordinal)).ToList()) Numbers.Remove(k);
            if (!string.IsNullOrEmpty(value)) Numbers[TextKey + value] = 1;
        }
    }
    const string TextKey = "#txt:";
    /// <summary>Every item stack this entity holds (dropped / lost when the block is broken).</summary>
    public IEnumerable<ItemStack> AllItems() => Inventories.Values.SelectMany(a => a).Where(s => s != null && !s.IsEmpty);
}
