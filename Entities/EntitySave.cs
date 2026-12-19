using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Entities on disk: &lt;world&gt;/entities/e.{band*6+face}.{cx>>3}.{cy>>3}.{cz>>3}.bin, one file per region (the same 8x8x8 chunk regions as the
/// block data), e.core.bin for the Cartesian core. world.json holds the entity ID table ("entity_ids", name -> ID, like block_ids / item_ids)
/// and the next unique id. Types with "saved": false (the player) are not written.
/// <code>
/// file:    "CPEN", int version, int count, records
/// record:  int entity type ID, int byte length, then: long uid, double pos x y z, vel x y z, look x y z, age, uint state word, byte flags
///          (1 = on ground), int numbers (string name, double value)..., int inventories (string name, int slots, per slot int item (0 = empty)
///          [+ int count, uint state])...
/// </code>
/// The byte length lets a loader skip records of entity types that were removed from the game.
/// </summary>
public static class EntitySave
{
    const int Version = 1;
    public const string Folder = "entities";

    /// <summary>The file an entity at p is stored in.</summary>
    public static string FileOf(V3 p)
    {
        if (!BlockPos.TryAt(p.X, p.Y, p.Z, out var bp)) return "e.out.bin"; // outside the block grid (very high up)
        if (bp.Core) return "e.core.bin";
        return "e" + RegionFile.NameOf(bp.B, bp.F, bp.X >> 5, bp.Y >> 5, bp.Z >> 5)[1..];
    }

    /// <summary>Every saved entity serialized now (main thread), grouped by file name; written later by <see cref="Write"/>.</summary>
    public static Dictionary<string, (int count, byte[] data)> Snapshot(Func<Entity, bool> which = null)
    {
        var groups = new Dictionary<string, (int count, MemoryStream ms, BinaryWriter w)>();
        foreach (var e in Entities.All)
        {
            if (e.Removed || !e.Def.Saved || which != null && !which(e)) continue;
            if (e.Ride is { } rv)
            {   // aboard a vessel: its place in the vessel's grid (put aboard again when loaded), not where the vessel happens to be
                double[] vals = { rv.Id, e.LPos.X, e.LPos.Y, e.LPos.Z, e.LVel.X, e.LVel.Y, e.LVel.Z, e.RideAxis, e.RideSign };
                for (int i = 0; i < vals.Length; i++) e.SetNum(Entities.RideKeys[i], vals[i]);
            }
            else foreach (var k in Entities.RideKeys) e.Numbers.Remove(k);
            string f = FileOf(e.Pos);
            if (!groups.TryGetValue(f, out var g)) { var ms = new MemoryStream(); groups[f] = g = (0, ms, new BinaryWriter(ms)); }
            WriteRecord(g.w, e); groups[f] = (g.count + 1, g.ms, g.w);
        }
        return groups.ToDictionary(kv => kv.Key, kv => { kv.Value.w.Flush(); return (kv.Value.count, kv.Value.ms.ToArray()); });
    }
    /// <summary>Writes the files and deletes entity files of regions that have no entities any more.</summary>
    /// <param name="more">Written beside what is there, under names that begin so (a ship come from another world).</param>
    public static void Write(string worldFolder, Dictionary<string, (int count, byte[] data)> files, string more = null)
    {
        string dir = Path.Combine(worldFolder, Folder); Directory.CreateDirectory(dir);
        foreach (var (name, (count, data)) in files)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) { w.Write("CPEN".ToCharArray()); w.Write(Version); w.Write(count); w.Write(data); }
            WorldSave.WriteAtomic(Path.Combine(dir, more == null ? name : more + name[2..]), ms.ToArray());
        }
        if (more != null) return;
        foreach (var old in Directory.GetFiles(dir, "e.*.bin")) if (!files.ContainsKey(Path.GetFileName(old))) File.Delete(old);
    }

    static void WriteRecord(BinaryWriter w, Entity e)
    {
        using var ms = new MemoryStream();
        using (var b = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
        {
            b.Write(e.Uid);
            foreach (var v in new[] { e.Pos, e.Vel, e.Look }) { b.Write(v.X); b.Write(v.Y); b.Write(v.Z); }
            b.Write(e.Age); b.Write(e.State); b.Write((byte)(e.OnGround ? 1 : 0));
            b.Write(e.Numbers.Count); foreach (var (k, v) in e.Numbers) { b.Write(k); b.Write(v); }
            b.Write(e.Inventories.Count);
            foreach (var (k, inv) in e.Inventories)
            {
                b.Write(k); b.Write(inv.Length);
                foreach (var s in inv) { bool has = s != null && !s.IsEmpty; b.Write(has ? s.Item : 0); if (has) { b.Write(s.Count); b.Write(s.State); } }
            }
        }
        w.Write(e.Def.Id); w.Write((int)ms.Length); w.Write(ms.GetBuffer(), 0, (int)ms.Length);
    }

    /// <summary>The saved entity ID table for world.json.</summary>
    public static JsonObject IdTable() { var o = new JsonObject(); foreach (var d in GameAssets.EntityReg.All) o[d.FullName] = d.Id; return o; }

    /// <summary>Loads every entity file of a world (item IDs are remapped by the caller's item map). Returns how many entities were read.</summary>
    public static int Load(string worldFolder, JsonObject idTable, Func<int, int> mapItem)
    {
        // saved entity type ID -> current type (by name; types removed from the game are skipped)
        var map = new Dictionary<int, EntityDefinition>();
        if (idTable != null) foreach (var (name, v) in idTable) { if (GameAssets.EntityReg.Has(name)) map[(int)v] = GameAssets.EntityReg.Get(name); }
        else foreach (var d in GameAssets.EntityReg.All) map[d.Id] = d;
        string dir = Path.Combine(worldFolder, Folder); if (!Directory.Exists(dir)) return 0;
        int n = 0;
        foreach (var file in Directory.GetFiles(dir, "e.*.bin"))
        {
            using var r = new BinaryReader(File.OpenRead(file));
            if (new string(r.ReadChars(4)) != "CPEN") throw new InvalidDataException(Path.GetFileName(file) + " is not an entity file");
            int ver = r.ReadInt32(); if (ver > Version) throw new InvalidDataException($"{Path.GetFileName(file)} was saved by a newer version ({ver})");
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                int type = r.ReadInt32(); var bytes = r.ReadBytes(r.ReadInt32());
                if (!map.TryGetValue(type, out var def)) continue;
                var e = ReadRecord(def, bytes, mapItem); if (e == null) continue;
                Entities.Add(e); n++;
            }
        }
        return n;
    }
    static Entity ReadRecord(EntityDefinition def, byte[] bytes, Func<int, int> mapItem)
    {
        using var b = new BinaryReader(new MemoryStream(bytes));
        var e = new Entity(def, b.ReadInt64());
        V3 V() => new(b.ReadDouble(), b.ReadDouble(), b.ReadDouble());
        e.Pos = V(); e.Vel = V(); e.Look = V(); e.Age = b.ReadDouble(); e.State = b.ReadUInt32(); e.OnGround = (b.ReadByte() & 1) != 0;
        int nn = b.ReadInt32(); for (int i = 0; i < nn; i++) { string k = b.ReadString(); e.SetNum(k, b.ReadDouble()); }
        int ni = b.ReadInt32();
        for (int i = 0; i < ni; i++)
        {
            string k = b.ReadString(); int slots = b.ReadInt32(); var inv = e.Inv(k);
            for (int s = 0; s < slots; s++)
            {
                int item = b.ReadInt32(); if (item == 0) continue;
                int count = b.ReadInt32(); uint st = b.ReadUInt32(); item = mapItem(item);
                if (inv != null && s < inv.Length && item != 0) inv[s] = new ItemStack(item, count, st); // an item removed from the game: gone
            }
        }
        if (def.Behavior == "item" && e.Item is not { IsEmpty: false }) return null; // its item no longer exists
        return e;
    }
}
