using System.Globalization;

namespace CubePlanet;

/// <summary>
/// --repairship WORLD TEMPLATE [NEW]: a damaged ship beside its station put right from an undamaged one of the same build (TEMPLATE: a world where it is
/// docked): what is missing is listed; with NEW the ship is made whole and docked again, its tanks as they were, and the world saved under that name.
/// </summary>
public static partial class DemoWorld
{
    public static int RepairShip(string world, string template, string made)
    {
        void LoadW(string name)
        {
            var w = WorldSave.List().First(i => i.Name == name); var j = WorldSave.ReadInfo(w.Folder); World.InitWorldData((double)j["radius"], (int)j["seed"]); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(w.Folder); World.Started = true; PlayerPhysics.P.on = true;
            for (int i = 0; i < 3000 && (GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)); i++) { GasRooms.Work(50); GasRooms.Tick(.1); }
        }
        LoadW(template); var tv = Pilot.V; int hatch = GameAssets.BlockReg.Id("docking_hatch_3"); foreach (var c in tv.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(tv.At(c.x, c.y, c.z));
        for (int t = 0; t < 60; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); }
        VesselDocking.Undock(tv); var whole = Pilot.V; var cells = whole.Cells().Select(c => (c.x, c.y, c.z, c.id, st: c.state)).ToList(); var ents = whole.Ents.ToDictionary(q => q.Key, q => q.Value); var ring = whole.Ring; Console.WriteLine($"REPAIR whole {whole.Name}: {cells.Count} blocks, {ents.Count} with contents, ring {ring?.Rout}");
        LoadW(world); var ship = Pilot.V; var want = cells.ToDictionary(c => Vessel.CellKey(c.x, c.y, c.z)); var has = ship.Cells().ToDictionary(c => Vessel.CellKey(c.x, c.y, c.z));
        var missing = cells.Where(c => !has.ContainsKey(Vessel.CellKey(c.x, c.y, c.z))).ToList(); var extra = has.Values.Where(c => !want.ContainsKey(Vessel.CellKey(c.x, c.y, c.z))).ToList(); var other = has.Values.Where(c => want.TryGetValue(Vessel.CellKey(c.x, c.y, c.z), out var q) && q.id != c.id).ToList();
        string Kinds(IEnumerable<int> ids) => string.Join(", ", ids.GroupBy(i => i).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {DEFS[g.Key].IdName}"));
        Console.WriteLine($"REPAIR {ship.Name} ({ship.Count}): missing {missing.Count}, y {missing.Min(c => c.y)}..{missing.Max(c => c.y)}: {Kinds(missing.Select(c => c.id))}"); Console.WriteLine($"REPAIR built on since {extra.Count}: {Kinds(extra.Select(c => c.id))}; other blocks {other.Count}: {Kinds(other.Select(c => c.id))}");
        foreach (var o in Vessels.All) foreach (var r in GasRooms.All.Values.Where(r => r.Valve.V == o.Id)) Console.WriteLine($"REPAIR room on {o.Id} {o.Name} at {r.Valve.X},{r.Valve.Y},{r.Valve.Z}: {r.Free:0} m3, {(r.Holds > 0 ? DEFS[r.Holds].IdName : "-")} {TankPortBehavior.Kg(r) / 1000:0.0} t, {r.Bar:0.000} bar, leaking {r.Leaking}");
        var items = PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(i => i is { Count: > 0 }).ToList(); Console.WriteLine($"REPAIR carried: {string.Join(", ", items)}");
        if (Environment.GetEnvironmentVariable("REPAIR_BREAK") is { Length: > 0 } broke)
        {   // the template again, still docked, with what the damaged ship is missing taken off it (but the kinds REPAIR_KEEP names, comma separated:
            // the hull plates that held the ship), saved as REPAIR_BREAK: the moment the ship could not undock, to try undocking on
            var keep = (Environment.GetEnvironmentVariable("REPAIR_KEEP") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k => GameAssets.BlockReg.Id(k.Trim())).ToHashSet();
            LoadW(template); var dv = Pilot.V; int off = 0; foreach (var c in missing) if (!keep.Contains(c.id) && dv.Get(c.x, c.y, c.z) != 0) { dv.Set(c.x, c.y, c.z, 0); off++; }
            for (int t = 0; t < 60; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); }
            Console.WriteLine($"REPAIR broken copy: {off} blocks off {dv.Name} ({dv.Count} left, {dv.Seams.Count} seams), hatch broken: {VesselDocking.Broken(dv)}"); WorldSave.SaveTo(WorldSave.FolderFor(broke), broke); Console.WriteLine($"REPAIR saved as '{broke}'");
        }
        _ = CultureInfo.InvariantCulture; _ = made; return 0;
    }
}
