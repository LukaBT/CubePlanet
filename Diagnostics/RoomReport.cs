namespace CubePlanet;

/// <summary>
/// --roomreport NAME (no window, nothing saved): loads a saved world and says what its vessels are and what sealed rooms it has: each
/// room's vessel, size, air, temperature, whether it was saved leaking, and, filled again from its start cell now, whether it is closed or
/// where its air gets out (the last cell in and the one past it, with the blocks there).
/// </summary>
public static class RoomReport
{
    public static int Run(string name)
    {
        var w = WorldSave.List().FirstOrDefault(i => i.Name == name);
        if (w == null) { Console.WriteLine($"ROOMREPORT no saved world '{name}'"); return 1; }
        var j = WorldSave.ReadInfo(w.Folder);
        World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        WorldSave.LoadInto(w.Folder); var rideV = PlayerPhysics.P.ride; V3 rideL = PlayerPhysics.P.lp; PlayerPhysics.P.on = false;
        Console.WriteLine($"ROOMREPORT '{name}': {Vessels.All.Count} vessel(s), {GasRooms.All.Count} sealed room(s)");
        foreach (var v in Vessels.All) Console.WriteLine($"  vessel {v.Id} '{v.Name}': {v.Count} blocks, {Mass.Text(v.Mass)}{(v.Ring != null ? $", a ring {v.Ring.Rout:0.0} m out, {v.Ring.W} wide" : "")}");
        if (rideV is { Ring: not null } rv)
        {   // where the player is aboard, and the floor's layers 0 and 1 round there that are empty (holes dug)
            rv.CellAtLocal(rideL, out int px, out int py, out int pz);
            var holes = new List<string>();
            for (int dx = -12; dx <= 12; dx++) for (int dz = -12; dz <= 12; dz++) for (int y = 0; y <= 1; y++) if (rv.InRing(px + dx) && rv.Get(px + dx, y, pz + dz) == 0) holes.Add($"({px + dx - Vessel.RX},{y},{pz + dz})");
            Console.WriteLine($"  the player rides vessel {rv.Id} at cell ({px - Vessel.RX} round the ring, {py}, {pz}){(PlayerPhysics.P.space ? " floating" : "")}; empty floor cells round there: {string.Join(" ", holes)}");
        }
        string Where(BlockPos p) => p.V != 0 ? $"vessel {p.V} cell ({p.X}, {p.Y}, {p.Z})" : $"planet {p}";
        string Block(BlockPos p) { int id = p.Id; return id == 0 ? "empty" : DEFS[id]?.Name ?? $"#{id}"; }
        foreach (var r in GasRooms.All.Values.ToArray())
        {
            Console.WriteLine($"  room, valve at {Where(r.Valve)} ({Block(r.Valve)}): {r.Free:#,0} m3, {r.Bar:0.0000} bar, {r.Temp - 273.15:0.00} C, pool {r.Water:0} units; saved {(r.Leaking ? $"LEAKING ({r.Holes} holes)" : "sealed")}");
            var fl = GasRooms.Flood(r.Start);
            if (fl.State == 0) { Console.WriteLine($"    filled again from {Where(r.Start)}: closed, {fl.List.Count:#,0} cells, {fl.Barriers.Count:#,0} outer walls"); continue; }
            Console.WriteLine($"    filled again from {Where(r.Start)}: OPEN after {fl.List.Count:#,0} cells; out from {Where(fl.OutFrom)} ({Block(fl.OutFrom)}) to {Where(fl.OutTo)} ({Block(fl.OutTo)})");
            if (fl.OutFrom.V != 0 && fl.OutFrom.Vessel is { } ov)
            {   // the blocks round the way out (its column up from it, and its neighbours in the same layer)
                var o = fl.OutFrom; var col = new List<string>();
                for (int y = o.Y; y <= o.Y + 6; y++) col.Add($"{y}: {Block(ov.At(o.X, y, o.Z))}");
                Console.WriteLine($"    the column there: {string.Join(", ", col)}");
                var nb = new List<string>();
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) nb.Add($"({dx},{dz}) {Block(ov.At(o.X + dx, o.Y, o.Z + dz))}/{Block(ov.At(o.X + dx, o.Y + 1, o.Z + dz))}");
                Console.WriteLine($"    beside it (that layer / the one above): {string.Join(", ", nb)}");
            }
        }
        return 0;
    }
}
