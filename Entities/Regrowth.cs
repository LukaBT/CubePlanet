using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// What grazing animals ate grows back: each eaten block (grass that became dirt, a tall grass or leaf block that became air) is remembered
/// with the time it regrows (its food's regrow_days). When that time comes and the cell still holds what the animal left, the block comes
/// back; grass under a block that was built on it stays dirt. Times count in game days (<see cref="Clock"/>, day length x tick speed), and
/// only while the cell is loaded the change is made (unloaded ones wait). Saved in world.json ("regrow", "animal_clock").
/// </summary>
public static class Regrowth
{
    public sealed class Entry { public BlockPos Pos; public int Original, Left; public double Due; }
    public static readonly List<Entry> Pending = new();
    /// <summary>Game days since the world began (animals' hunger and thirst, regrowth).</summary>
    public static double Clock;
    static double checkT;

    public static void Add(BlockPos p, int original, int left, double days) { if (days > 0) Pending.Add(new Entry { Pos = p, Original = original, Left = left, Due = Clock + days }); }

    /// <summary>Advances the clock (dt real seconds) and regrows what is due.</summary>
    public static void Tick(double dt)
    {
        Clock += DayFrac(dt);
        checkT += dt; if (checkT < 1 || Pending.Count == 0) return; checkT = 0;
        Pending.RemoveAll(e =>
        {
            if (e.Due > Clock || !e.Pos.Loaded) return false;
            if (e.Pos.Id != e.Left) return true; // something else is there now
            bool ground = Blocks.SPC[e.Original] == 0 && !Blocks.LEAFS[e.Original];
            if (ground && e.Pos.TryOffset(0, 1, 0, out var above) && above.Id != 0 && Blocks.SPC[above.Id] == 0 && !Blocks.LIQ[above.Id]) return true; // built over: stays dirt
            e.Pos.Set(e.Original); BlockActions.NotifyNeighbors(e.Pos); return true;
        });
    }
    /// <summary>Game days in dt real seconds (the day length setting, sped up by the tick speed like crops).</summary>
    public static double DayFrac(double dt) => dt * Math.Max(1, Settings.SET.tick) / Math.Max(1, Settings.SET.day);

    public static JsonNode Save()
    {
        var a = new JsonArray();
        foreach (var e in Pending)
            a.Add(new JsonObject { ["p"] = new JsonArray(e.Pos.Core, e.Pos.B, e.Pos.F, e.Pos.X, e.Pos.Y, e.Pos.Z), ["b"] = GameAssets.BlockReg.Get(e.Original)?.FullName, ["l"] = e.Left == 0 ? "air" : GameAssets.BlockReg.Get(e.Left)?.FullName, ["t"] = e.Due });
        return a;
    }
    public static void Load(JsonNode clock, JsonNode list)
    {
        Reset(); Clock = clock is JsonNode c ? (double)c : 0;
        if (list is not JsonArray a) return;
        int Id(string n) => n == "air" ? 0 : n != null && GameAssets.BlockReg.Has(n) ? GameAssets.BlockReg.Id(n) : -1;
        foreach (var n in a)
        {
            var p = n["p"].AsArray(); int o = Id((string)n["b"]), l = Id((string)n["l"]); if (o <= 0 || l < 0) continue; // a block removed from the game
            Pending.Add(new Entry { Pos = new BlockPos((bool)p[0], (int)p[1], (int)p[2], (int)p[3], (int)p[4], (int)p[5]), Original = o, Left = l, Due = (double)n["t"] });
        }
    }
    public static void Reset() { Pending.Clear(); Clock = 0; checkT = 0; }
}
