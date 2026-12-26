using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Engine groups (VESSELS.md section 36): sets of a vessel's engines and thrusters the pilot puts together and names on the flight computer, to
/// switch and to limit together. On: all its engines lit, its thrusters allowed to fire. The limit (0.05..1) scales its engines' throttle
/// (an engine in several groups: the lowest). While an autopilot flies, limits and switched off thrusters don't count: it plans with
/// everything the vessel has. Cells are vessel cell keys, so groups are moved with the cells when vessels part and dock.
/// </summary>
public sealed class EngineGroup
{
    public string Name = "GROUP"; public double Limit = 1; public HashSet<long> Cells = new();
    public const int MaxName = 20;
}

public static class EngineGroups
{
    /// <summary>Is an autopilot flying it (its limits don't count then)?</summary>
    public static bool Auto(Vessel v) => LaunchAutopilot.V == v || LandingAutopilot.Flies(v) || VesselDocking.Assist == v || OrbitAutopilot.V == v || DockAutopilot.V == v || MoonPilot.V == v || AirlessPilot.V == v || CapsuleReturn.V == v || TripPilot.V == v || PlacePilot.V == v;
    /// <summary>What share of the throttle an engine gets now (1: all).</summary>
    public static double LimitNow(Vessel v, long key)
    {
        if (v.Groups.Count == 0 || Auto(v)) return 1; double l = 1;
        foreach (var g in v.Groups) if (g.Limit < l && g.Cells.Contains(key)) l = g.Limit;
        return l;
    }
    public static bool ThrusterOff(Vessel v, long key) => v.RcsOff.Count > 0 && v.RcsOff.Contains(key) && !Auto(v);

    /// <summary>The engines of a group that are still there.</summary>
    public static List<VesselPhysics.EngineCell> Engines(Vessel v, EngineGroup g) => VesselPhysics.Get(v).Engines.Where(e => g.Cells.Contains(e.Key)).ToList();
    public static bool On(Vessel v, EngineGroup g) { var es = Engines(v, g); return es.Count > 0 && es.All(e => e.D.Rcs ? !v.RcsOff.Contains(e.Key) : v.Engines.Contains(e.Key)); }
    /// <summary>Lights (or puts out) a group's engines and lets its thrusters fire (or not); the throttle stays.</summary>
    public static string Switch(Vessel v, EngineGroup g, bool on)
    {
        if (Auto(v)) return "An autopilot is flying: switch it off first"; var es = Engines(v, g); if (es.Count == 0) return $"{g.Name}: none of its engines are left";
        foreach (var e in es)
            if (e.D.Rcs) { if (on) v.RcsOff.Remove(e.Key); else v.RcsOff.Add(e.Key); }
            else if (on) { if (v.Engines.Add(e.Key)) e.Out = false; } else v.Engines.Remove(e.Key);
        if (on && v.Throttle > 0 && es.Any(e => !e.D.Rcs)) v.Asleep = false;
        return $"{g.Name}: {(on ? "on" : "off")}{(on && v.Throttle <= 0 && es.Any(e => !e.D.Rcs) ? " (throttle up with Shift or Z)" : "")}";
    }
    /// <summary>Engines and cells that are gone leave the groups; empty groups go.</summary>
    public static void Clean(Vessel v)
    {
        if (v.Groups.Count == 0 && v.RcsOff.Count == 0) return; var have = VesselPhysics.Get(v).Engines.Select(e => e.Key).ToHashSet();
        foreach (var g in v.Groups) g.Cells.IntersectWith(have); v.Groups.RemoveAll(g => g.Cells.Count == 0); v.RcsOff.IntersectWith(have);
    }

    // ---------- vessels parting and joining ----------
    /// <summary>v's cells for which went is true are another vessel's now (the same cells): each group goes with its engines, both sides
    /// keeping its name and limit.</summary>
    public static void Part(Vessel v, Vessel to, Func<long, bool> went)
    {
        foreach (var g in v.Groups.ToList())
        {
            var gone = g.Cells.Where(went).ToHashSet(); if (gone.Count == 0) continue;
            to.Groups.Add(new EngineGroup { Name = g.Name, Limit = g.Limit, Cells = gone }); g.Cells.ExceptWith(gone); if (g.Cells.Count == 0) v.Groups.Remove(g);
        }
        foreach (long k in v.RcsOff.Where(went).ToList()) { v.RcsOff.Remove(k); to.RcsOff.Add(k); }
    }
    /// <summary>b's groups come into a with its cells (moved: a cell's key in b to its key in a).</summary>
    public static void Join(Vessel a, Vessel b, Func<long, long> moved)
    {
        foreach (var g in b.Groups) a.Groups.Add(new EngineGroup { Name = g.Name, Limit = g.Limit, Cells = g.Cells.Select(moved).ToHashSet() });
        foreach (long k in b.RcsOff) a.RcsOff.Add(moved(k));
    }

    // ---------- saving ----------
    static JsonArray Keys(IEnumerable<long> ks) => new(ks.SelectMany(k => { var (x, y, z) = Vessel.Unkey(k); return new JsonNode[] { x, y, z }; }).ToArray());
    static HashSet<long> Keys(JsonNode n) { var s = new HashSet<long>(); if (n is JsonArray a) for (int i = 0; i + 2 < a.Count; i += 3) s.Add(Vessel.CellKey((int)a[i], (int)a[i + 1], (int)a[i + 2])); return s; }
    /// <summary>For vessels.json (null: nothing to save).</summary>
    public static JsonObject Save(Vessel v) => v.Groups.Count == 0 && v.RcsOff.Count == 0 ? null
        : new JsonObject { ["groups"] = new JsonArray(v.Groups.Select(g => (JsonNode)new JsonObject { ["name"] = g.Name, ["limit"] = g.Limit, ["cells"] = Keys(g.Cells) }).ToArray()), ["thrusters_off"] = Keys(v.RcsOff) };
    public static void Load(Vessel v, JsonNode n)
    {
        v.Groups.Clear(); v.RcsOff.Clear(); if (n is not JsonObject o) return;
        if (o["groups"] is JsonArray a) foreach (var g in a.OfType<JsonObject>()) v.Groups.Add(new EngineGroup { Name = (string)g["name"] ?? "GROUP", Limit = g["limit"] is JsonNode l ? Math.Clamp((double)l, .05, 1) : 1, Cells = Keys(g["cells"]) });
        v.RcsOff.UnionWith(Keys(o["thrusters_off"]));
    }

    // ---------- ready-made ----------
    /// <summary>Groups most rockets want, for the engines in no group yet (mine: only these cells): by stage and kind, a kind of more than six
    /// in a stage as its centre and its outer ones. stageOf: an engine's stage number (0: only one). Returns how many were made.</summary>
    public static int Standard(Vessel v, Func<VesselPhysics.EngineCell, int> stageOf, Func<long, bool> mine)
    {
        var done = v.Groups.SelectMany(g => g.Cells).ToHashSet(); int made = 0;
        foreach (var k in VesselPhysics.Get(v).Engines.Where(e => !e.D.Rcs && mine(e.Key) && !done.Contains(e.Key)).GroupBy(e => (stage: stageOf(e), id: v.Get(e.X, e.Y, e.Z))).OrderBy(g => g.Key.stage).ThenByDescending(g => g.Sum(e => e.D.ThrustVac)))
        {
            string at = k.Key.stage > 0 ? $"S{k.Key.stage} " : ""; V3 c = new(); foreach (var e in k) c += e.At; c /= k.Count(); V3 d = k.First().Dir;
            double Off(VesselPhysics.EngineCell e) { V3 q = e.At - c; return (q - d * M.Dot(q, d)).Len; }
            void Make(string name, IEnumerable<VesselPhysics.EngineCell> es) { var s = es.Select(e => e.Key).ToHashSet(); if (s.Count == 0) return; v.Groups.Add(new EngineGroup { Name = name.Length > EngineGroup.MaxName ? name[..EngineGroup.MaxName] : name, Cells = s }); made++; }
            if (k.Count() > 6) { Make(at + "CENTRE", k.Where(e => Off(e) < 1.6)); Make(at + "OUTER", k.Where(e => Off(e) >= 1.6)); }
            else Make(at + (DEFS[k.Key.id]?.Name ?? "ENGINES").ToUpperInvariant().Replace(" ENGINE", ""), k);
        }
        return made;
    }
}
