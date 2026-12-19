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
            var w = WorldSave.List().First(i => i.Name == name); var j = WorldSave.ReadInfo(w.Folder); World.InitWorldData((double)j["radius"], (int)j["seed"], WorldSave.TerrainOf(j), WorldSave.PlanetOf(j)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.LoadInto(w.Folder); World.Started = true; PlayerPhysics.P.on = true;
            for (int i = 0; i < 3000 && (GasRooms.Jobs > 0 || GasRooms.All.Values.Any(r => r.Cells == null)); i++) { GasRooms.Work(50); GasRooms.Tick(.1); }
        }
        LoadW(template); var tv = Pilot.V; int hatch = GameAssets.BlockReg.Id("docking_hatch_3"); foreach (var c in tv.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(tv.At(c.x, c.y, c.z));
        for (int t = 0; t < 60; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); }
        string stationName = tv.Seams.FirstOrDefault()?.Other ?? "Ring Station"; // (a seam: the smaller side's name, then the other's)
        VesselDocking.Undock(tv); var whole = Pilot.V; var cells = whole.Cells().Select(c => (c.x, c.y, c.z, c.id, st: c.state)).ToList(); var ents = whole.Ents.ToDictionary(q => q.Key, q => q.Value); var ring = whole.Ring; Console.WriteLine($"REPAIR whole {whole.Name}: {cells.Count} blocks, {ents.Count} with contents, hull {ring?.Rout} m, {ring?.W} along, nose {ring?.Nose}; the station {stationName}");
        foreach (var r in GasRooms.All.Values.Where(r => r.Valve.V == whole.Id)) Console.WriteLine($"REPAIR whole's room at {r.Valve.X},{r.Valve.Y},{r.Valve.Z} ({DEFS[whole.Get(r.Valve.X, r.Valve.Y, r.Valve.Z)].IdName}): {r.Free:0} m3, {r.Bar:0.000} bar, {TankPortBehavior.Kg(r) / 1000:0.0} t");
        LoadW(world); var ship = Pilot.V; var want = cells.ToDictionary(c => Vessel.CellKey(c.x, c.y, c.z)); var has = ship.Cells().ToDictionary(c => Vessel.CellKey(c.x, c.y, c.z));
        var missing = cells.Where(c => !has.ContainsKey(Vessel.CellKey(c.x, c.y, c.z))).ToList(); var extra = has.Values.Where(c => !want.ContainsKey(Vessel.CellKey(c.x, c.y, c.z))).ToList(); var other = has.Values.Where(c => want.TryGetValue(Vessel.CellKey(c.x, c.y, c.z), out var q) && q.id != c.id).ToList();
        string Kinds(IEnumerable<int> ids) => string.Join(", ", ids.GroupBy(i => i).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {DEFS[g.Key].IdName}"));
        Console.WriteLine($"REPAIR {ship.Name} ({ship.Count}): missing {missing.Count}, y {missing.Min(c => c.y)}..{missing.Max(c => c.y)}: {Kinds(missing.Select(c => c.id))}"); Console.WriteLine($"REPAIR built on since {extra.Count}: {Kinds(extra.Select(c => c.id))}; other blocks {other.Count}: {Kinds(other.Select(c => c.id))}");
        foreach (var o in Vessels.All) foreach (var r in GasRooms.All.Values.Where(r => r.Valve.V == o.Id)) Console.WriteLine($"REPAIR room on {o.Id} {o.Name} at {r.Valve.X},{r.Valve.Y},{r.Valve.Z}: {r.Free:0} m3, {(r.Holds > 0 ? DEFS[r.Holds].IdName : "-")} {TankPortBehavior.Kg(r) / 1000:0.0} t, {r.Bar:0.000} bar, leaking {r.Leaking}");
        var items = PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(i => i is { Count: > 0 }).ToList(); Console.WriteLine($"REPAIR carried: {string.Join(", ", items)}");
        if (made == null && Environment.GetEnvironmentVariable("REPAIR_BREAK") is { Length: > 0 } broke)
        {   // the template again, still docked, with what the damaged ship is missing taken off it (but the kinds REPAIR_KEEP names, comma separated:
            // the hull plates that held the ship), saved as REPAIR_BREAK: the moment the ship could not undock, to try undocking on
            var keep = (Environment.GetEnvironmentVariable("REPAIR_KEEP") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(k => GameAssets.BlockReg.Id(k.Trim())).ToHashSet();
            LoadW(template); var dv = Pilot.V; int off = 0; foreach (var c in missing) if (!keep.Contains(c.id) && dv.Get(c.x, c.y, c.z) != 0) { dv.Set(c.x, c.y, c.z, 0); off++; }
            for (int t = 0; t < 60; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); }
            Console.WriteLine($"REPAIR broken copy: {off} blocks off {dv.Name} ({dv.Count} left, {dv.Seams.Count} seams), hatch broken: {VesselDocking.Broken(dv)}"); WorldSave.SaveTo(WorldSave.FolderFor(broke), broke); Console.WriteLine($"REPAIR saved as '{broke}'");
        }
        if (made == null) return 0;
        Console.WriteLine($"REPAIR {ship.Name}'s hull now {ship.Ring?.Rout} m, {ship.Ring?.W} along, nose {ship.Ring?.Nose}");
        return Mend(made, ship, whole.Name, stationName, ring, cells, ents, missing, Kinds);
    }

    /// <summary>The damaged world as loaded (ship: its pilot's vessel), made whole and saved as a new world: the blocks the template has that the ship
    /// lacks put back (the ones stuck on the station taken off it), the ship turned and moved into the station's grid (the two shared it while docked)
    /// and docked at the pair of ports that faces, methane from the station's depot to match the oxygen it has at the engines' mix, air in its cabin.</summary>
    static int Mend(string made, Vessel ship, string shipName, string stationName, RingBand hull, List<(int x, int y, int z, int id, int st)> cells, Dictionary<long, BlockEntity> ents, List<(int x, int y, int z, int id, int st)> missing, Func<IEnumerable<int>, string> kinds)
    {
        if (WorldSave.List().Any(i => i.Name == made) || Directory.Exists(WorldSave.FolderFor(made))) { Console.WriteLine($"REPAIR refused: a world '{made}' is there already"); return 1; }
        // the station: the vessel holding blocks the ship lacks, where the ship had them (the same grid)
        var station = Vessels.All.Where(o => o != ship).OrderByDescending(o => missing.Count(c => o.Get(c.x, c.y, c.z) == c.id)).FirstOrDefault();
        var stuck = station == null ? new() : missing.Where(c => station.Get(c.x, c.y, c.z) == c.id).ToList();
        if (station == null || stuck.Count == 0) { Console.WriteLine("REPAIR refused: no vessel holds any of the missing blocks where the ship had them (not the same grid)"); return 1; }
        Console.WriteLine($"REPAIR station {station.Id} {station.Name} ({station.Count}) holds {stuck.Count} of them: {kinds(stuck.Select(c => c.id))}; taken off it");
        foreach (var c in stuck) station.Set(c.x, c.y, c.z, 0);
        // the hull's skin as long as it was (the nose's broken top had trimmed it: the panels put back are curved ones again), as a Hull Frame's REPAIR does
        if (hull is { Hull: true } && (ship.Ring == null || hull.Holds(ship.Ring))) { ship.Ring = hull; ship.Ver++; ship.MeshByChunk = null; }
        int put = 0; foreach (var c in missing) if (ship.Get(c.x, c.y, c.z) == 0) { ents.TryGetValue(Vessel.CellKey(c.x, c.y, c.z), out var e); ship.Set(c.x, c.y, c.z, c.id, c.st, e); put++; }
        Console.WriteLine($"REPAIR put back on {ship.Name}: {put} blocks, now {ship.Count} (whole: {cells.Count})");
        var shipCells = cells.Select(c => Vessel.CellKey(c.x, c.y, c.z)).ToHashSet();
        // into the station's grid, moving and turning with it, and docked at the ship's port whose face meets one of the station's
        ship.Ex = station.Ex; ship.Ey = station.Ey; ship.Ez = station.Ez; ship.Pos = station.Pos; ship.Vel = station.Vel; ship.AngVel = station.AngVel;
        var pair = VesselDocking.Ports(ship).SelectMany(p => VesselDocking.Ports(station).Where(q => q.Size == p.Size && (q.Face - p.Face).Len < .05 && M.Dot(q.NW, p.NW) < -.99).Select(q => (p, q))).FirstOrDefault();
        if (pair.p == null) { Console.WriteLine($"REPAIR refused: no port of the ship faces one of the station's ({string.Join(", ", VesselDocking.Ports(ship).Select(p => $"{p.X},{p.Y},{p.Z} size {p.Size}"))} / {string.Join(", ", VesselDocking.Ports(station).Select(p => $"{p.X},{p.Y},{p.Z} size {p.Size}"))})"); return 1; }
        if (!VesselDocking.Ready(pair.p, pair.q, out string notReady)) Console.WriteLine($"REPAIR (ports not ready by the rules: {notReady}; joined anyway, they meet exactly)");
        // the station still has the seam of the docking the nose broke out of (the ship came off by a block mined, not by undocking): gone
        int stale = station.Seams.RemoveAll(s => s.Cells.Count(shipCells.Contains) * 2 > s.Cells.Count); if (stale > 0) Console.WriteLine($"REPAIR {stale} old seam(s) taken off the station");
        ship.Name = shipName; station.Name = stationName; // (the names they had before the nose broke: undocking by hand had swapped them)
        var dv = VesselDocking.Dock(pair.p, pair.q, out string why); if (dv == null) { Console.WriteLine($"REPAIR refused: {why}"); return 1; }
        for (int t = 0; t < 100; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); foreach (var (_, e) in dv.Ents.ToArray()) if (GasRooms.IsValve(e.BlockId)) GasRooms.Request(e.Pos); }
        Console.WriteLine($"REPAIR docked: {dv.Id} {dv.Name}, {dv.Count} blocks, seams {dv.Seams.Count}, hatch broken {VesselDocking.Broken(dv)}; pilot in {Pilot.V?.Name}");
        // the propellant: the ship's methane tank given the depot's methane to burn all its oxygen (3.6 to 1)
        int lox = TankPortBehavior.LiquidOf("liquid_oxygen"), ch4 = TankPortBehavior.LiquidOf("liquid_methane");
        var ports = dv.Cells().Where(q => BEH[q.id] is TankPortBehavior).Select(q => (q.x, q.y, q.z)).ToList();
        GasRoom TankAt((int x, int y, int z) q) => TankPortBehavior.Tank(dv.At(q.x, q.y, q.z)) ?? GasRooms.Form(dv.At(q.x, q.y, q.z));
        var mine = ports.Where(q => shipCells.Contains(Vessel.CellKey(q.x, q.y, q.z))).ToList();
        var oxT = mine.Select(TankAt).FirstOrDefault(r => r != null && r.Holds == lox);
        var chPort = mine.FirstOrDefault(q => (int)(dv.Entity(q.x, q.y, q.z)?.Num("prop") ?? -1) == 2); var chT = chPort == default ? null : TankAt(chPort);
        var depot = ports.Where(q => !shipCells.Contains(Vessel.CellKey(q.x, q.y, q.z))).Select(TankAt).Where(r => r != null && r.Holds == ch4).OrderByDescending(TankPortBehavior.Kg).FirstOrDefault();
        if (oxT == null || chT == null || depot == null) { Console.WriteLine($"REPAIR refused: tanks not found (ship oxygen {oxT != null}, ship methane {chT != null}, depot methane {depot != null})"); return 1; }
        double want = TankPortBehavior.Kg(oxT) / 3.6 - TankPortBehavior.Kg(chT), rho = LiquidDensity[ch4];
        want = Math.Min(want, Math.Min(TankPortBehavior.Kg(depot), chT.Free * rho - TankPortBehavior.Kg(chT)));
        if (want > 0) { double units = want / (GasRoom.Unit * rho); depot.Water -= units; if (chT.Holds != ch4) { chT.Write(new Contents()); chT.Liquid = ch4; } chT.Water += units; }
        Console.WriteLine($"REPAIR methane moved {want / 1000:0.0} t: ship {TankPortBehavior.Kg(chT) / 1000:0.0} t methane to {TankPortBehavior.Kg(oxT) / 1000:0.0} t oxygen, depot left {TankPortBehavior.Kg(depot) / 1000:0.0} t");
        // air where the ship's own rooms (not tanks) have none
        foreach (var r in GasRooms.All.Values.Where(r => r.Valve.V == dv.Id && shipCells.Contains(Vessel.CellKey(r.Valve.X, r.Valve.Y, r.Valve.Z)) && BEH[dv.Get(r.Valve.X, r.Valve.Y, r.Valve.Z)] is not TankPortBehavior).ToList())
        {
            double was = r.Bar; if (!r.Leaking && was < Regulator.Bar * .9) r.SetAir(Regulator.Bar);
            Console.WriteLine($"REPAIR room at {r.Valve.X},{r.Valve.Y},{r.Valve.Z}: {r.Free:0} m3, {was:0.000} -> {r.Bar:0.000} bar, leaking {r.Leaking}");
        }
        // its engines shut and the throttle closed: the damaged ship was saved with them lit at 52 % and nothing to burn, and given methane
        // they burnt it away docked in seconds
        int lit = dv.Engines.RemoveWhere(shipCells.Contains); dv.Throttle = 0; Console.WriteLine($"REPAIR {lit} lit engine(s) shut, throttle 0");
        // and the propellant pumps moving oxygen or methane switched OFF: one still unloading the ship's methane into the depot (how all of it
        // got there) took the methane put back away again in seconds
        foreach (var (_, e) in dv.Ents.ToArray())
        {
            if (BEH[e.BlockId] is not PropellantPumpBehavior) continue; int pr = (int)e.Num("prop"); bool mineP = shipCells.Contains(Vessel.CellKey(e.Pos.X, e.Pos.Y, e.Pos.Z));
            bool off = pr is 1 or 2; if (off) e.SetNum("prop", 4);
            Console.WriteLine($"REPAIR propellant pump at {e.Pos.X},{e.Pos.Y},{e.Pos.Z} ({(mineP ? "ship" : "station")}): prop {pr}, reversed {e.Num("reverse")}, amount {e.Num("amount_t")} t, moved {e.Num("batch") / 1000:0.0} t{(off ? ": switched OFF" : "")}");
        }
        TankPortBehavior.Lumps(dv, ports); dv.RefreshContents();
        for (int t = 0; t < 50; t++) { BlockActions.Tick(.1); GasRooms.Work(200); GasRooms.Tick(.1); }
        WorldSave.SaveTo(WorldSave.FolderFor(made), made); Console.WriteLine($"REPAIR saved as '{made}' in {WorldSave.FolderFor(made)}");
        return 0;
    }
}
