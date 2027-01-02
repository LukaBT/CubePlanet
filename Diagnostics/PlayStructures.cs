namespace CubePlanet;

/// <summary>
/// CP_PLAY structure=...: looking at the scanner, the builder and burning leaks in a bench, with a folder of saved structures of its own (never the player's).
/// site: level ground before the eyes, a small house with a scanner against it, a builder that always has power; save=Name: a ready-made vessel saved; build,Name,drones,turn: the builder begins; page=scanner / builder / off; aboard,Name / see / up: a builder on a station in an orbit; eye,m ahead of the
/// builder,m right,m up,at ahead,at up: from there; skip=s: the builder's time alone goes on; leak,Name,height: that vessel with a hole in its methane tank and a torch under it.
/// </summary>
static class PlayStructures
{
    static V3[] from; static BlockPos battery; static BlockPos at; static BlockEntity builder, scanner; static (Vessel v, int x, int y, int z) hole; static int Id(string n) => GameAssets.BlockReg.Id(n);
    static BlockPos Cell(int x, int y, int z) { at.TryOffset(x, y, z, out var p); return p; }
    /// <summary>Each frame: the builder has power.</summary>
    public static void Step() { if (from != null && builder?.Pos.Vessel is { } v) { V3 w(V3 q) => v.ToWorld(new V3(builder.Pos.X + .5, builder.Pos.Y + .5, builder.Pos.Z + .5) + q); V3 e = w(from[0]); C.x = e.X; C.y = e.Y; C.z = e.Z; C.f = M.Nrm(w(from[1]) - e); C.u = v.Ey; if (BlockStates.Entity(battery) is { } ab) ab.SetNum("energy", BatteryBehavior.Capacity); return; } if (builder == null) return; for (int i = 2; i <= 5; i++) if (BlockStates.Entity(Cell(i, 0, 1)) is { } b) b.SetNum("energy", BatteryBehavior.Capacity); }
    static Vessel Joined(List<Vessel> l) { foreach (var v in l) VesselEditing.Reconnect(v); return l[0]; }
    public static string Do(string arg)
    {
        var a = arg.Split(','); double N(int i, double or = 0) => a.Length > i ? double.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture) : or; switch (a[0])
        {
            case "site":
                {
                    Blueprint.Root = Path.Combine(Path.GetTempPath(), "cubeplanet_structures_bench"); if (Directory.Exists(Blueprint.Root)) Directory.Delete(Blueprint.Root, true); Blueprint.Forget(); V3 e = new(C.x, C.y, C.z), u = M.Nrm(e); TerrainGen.Terrain(u.X, u.Y, u.Z, 1); V3 g = u * (World.R + TerrainGen.gH + 2); BlockPos.TryAt(g.X, g.Y, g.Z, out at);
                    int n = (int)N(1, 26); for (int x = -n; x <= n; x++) for (int z = -n - 14; z <= n; z++) for (int y = -2; y < 20; y++) { var p = Cell(x, y, z); int want = y < -1 ? Dirt : y == -1 ? Grass : 0; if (p.Loaded && p.Id != want) p.Set(want); }
                    Sky.SetHour(N(2, 10)); Orrery.Step(new V3(C.x, C.y, C.z)); var (ax, _, az) = at.Axes(); DemoWorld.House((x, y, z, b, look, up) => BlockActions.Place(Cell(x - 16, y, z - 6), Id(b), look switch { "south" => az, "east" => ax, "west" => ax * -1, _ => az * -1 }, out _, up)); var sp = Cell(-16 + 9, 0, -3); sp.Set(Id("structure_scanner")); scanner = BlockStates.EntityOrNew(sp, Id("structure_scanner")); ScannerBehavior.Fit(scanner); ScannerBehavior.Take(scanner, "Small House", out _).Save();
                    at.Set(Id("structure_builder"), (int)DEFS[Id("structure_builder")].State.Find("facing").With(0, 0)); builder = BlockStates.EntityOrNew(at, Id("structure_builder")); builder.SetNum("free", 1); for (int i = 1; i <= 5; i++) { Cell(i, 0, i == 1 ? 0 : 1).Set(i == 1 ? Id("gold_cable") : Id("battery")); BlockStates.EntityOrNew(Cell(i, 0, 1), Id("battery")); } Cell(1, 0, 1).Set(Id("gold_cable")); foreach (int i in new[] { 0, 1 }) BEH[Id("gold_cable")].OnPlace(Cell(1, 0, i), Id("gold_cable")); EnergyNet.Changed(); return "level ground, a house with a scanner, a builder";
                }
            case "aboard":
                {   // aboard,Lunar Station: that one in an orbit, a builder on its back with a battery, turning slowly; the eyes go along (see)
                    Blueprint.Root = Path.Combine(Path.GetTempPath(), "cubeplanet_structures_bench"); Blueprint.Forget(); V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(new V3(0, 1, 0), up)); var v = Joined(Hangar.Find(a[1]).Orbit(up, along, 250000)); int top = v.SMaxY; var spot = v.Cells().Where(c => c.y == top && v.Get(c.x, top + 1, c.z) == 0 && !v.InRing(c.x)).OrderBy(c => Math.Abs(c.x - (v.SMinX + v.SMaxX) / 2) + Math.Abs(c.z - (v.SMinZ + v.SMaxZ) / 2)).First(); bool was = PlayerPhysics.P.on; PlayerPhysics.P.on = false;
                    bool put = VesselEditing.Place(v, spot.x, top + 1, spot.z, Id("structure_builder"), v.DirToWorld(new V3(0, 0, -1)), out string why); if (!put) return why; builder = v.Entity(spot.x, top + 1, spot.z); builder.SetNum("free", 1); VesselEditing.Place(v, spot.x, top + 2, spot.z, Id("battery"), v.Ex, out _); battery = v.At(spot.x, top + 2, spot.z); BlockStates.EntityOrNew(battery, Id("battery")); v.AngVel = v.Ey * .03; v.Sas = false; v.Asleep = false; from = new[] { new V3(14, 9, 14), new V3(0, 0, -5) }; return $"{v.Name}: {v.Count} blocks, a builder at {spot.x}, {top + 1}, {spot.z}, size {v.SMinX}..{v.SMaxX} {v.SMinY}..{top} {v.SMinZ}..{v.SMaxZ}";
                }
            case "yard": BuilderBehavior.Choose(builder, a[1]); builder.SetNum("drones", 16); builder.SetNum("far", N(2, 10)); builder.SetNum("up", N(3)); builder.SetNum("side", N(4)); return BuilderBehavior.Start(builder) ?? "builds " + a[1];
            case "see": from = new[] { new V3(N(1), N(2), N(3)), new V3(N(4), N(5), N(6)) }; return "seen from there";
            case "up": builder.SetNum("join", 1); builder.SetNum("up", N(1)); builder.SetNum("far", N(2)); builder.SetNum("side", N(3)); return BuilderBehavior.State(builder);
            case "save": { string name = a[1]; var old = Hangar.Raw(Hangar.Find(name), M.Nrm(at.Center), M.Nrm(at.Axes().z) * -1)[0]; Blueprint.Of(name, old, out _)?.Save(); foreach (var v in Vessels.All.ToArray()) { GasRooms.Drop(v); Vessels.Remove(v); } return name + " saved"; }
            case "build": BuilderBehavior.Choose(builder, a[1]); builder.SetNum("drones", N(2, 4)); builder.SetNum("turn", N(3)); builder.SetNum("far", N(4)); builder.SetNum("side", N(5)); return BuilderBehavior.Start(builder) ?? $"builds {a[1]}";
            case "show": BuilderBehavior.Choose(builder, a[1]); builder.SetNum("turn", N(2)); builder.SetNum("far", N(3)); return a[1] + " chosen";
            case "page": if (a[1] == "off") UI.CloseStructures(); else UI.OpenStructures(a[1] == "scanner" ? scanner.Pos : builder.Pos); return "page " + a[1];
            case "eye": { var (x, y, z) = at.Axes(); V3 f = z * -1, e = at.Center + f * N(1) + x * N(2) + y * N(3), to = at.Center + f * N(4) + x * N(6) + y * N(5); PlayerPhysics.P.on = false; C.x = e.X; C.y = e.Y; C.z = e.Z; C.f = M.Nrm(to - e); C.u = M.Nrm(y - C.f * M.Dot(y, C.f)); return "eyes there"; }
            case "skip": { var b = (BuilderBehavior)BEH[builder.BlockId]; for (double t = 0; t < N(1); t += .1) { var pl = new EnergyPlan(); b.Plan(builder, .1, ref pl); b.Settle(builder, .1, 0, pl.Demand); b.OnTick(builder, .1); } return BuilderBehavior.State(builder); }
            case "leak":
                {
                    V3 up = M.Nrm(at.Center), z = at.Axes().z; var v = Hangar.Raw(Hangar.Find(a[1]), up, z * -1)[0]; var j = at.Center + z * -18 - up * .48; v.Pos += j - v.ToWorld((v.MinX + v.MaxX + 1) / 2.0, v.MinY, (v.MinZ + v.MaxZ + 1) / 2.0); v.Asleep = true; for (int i = 0; i < 20; i++) GasRooms.Work(1000); var r = GasRooms.All.Values.Where(q => q.Valve.V == v.Id && q.Holds == LiquidMethane).OrderBy(q => q.Valve.Y).FirstOrDefault(); if (r == null) return "no methane tank";
                    V3 eye = new V3(C.x, C.y, C.z); var wall = v.Cells().Where(c => !v.Get(c.x, c.y, c.z).Equals(0) && Enumerable.Range(0, 6).Any(k => { var (nx, ny, nz) = v.Next(c.x, c.y, c.z, k, out _); return GasRooms.Of(v.At(nx, ny, nz)) == r; }) && DEFS[c.id].HasTag("hull_skin")).Select(c => (c, w: v.ToWorld(v.Point(c.x + .5, c.y + .5, c.z + .5)))).ToList() is { Count: > 0 } walls ? walls.Where(c => Math.Abs(M.Dot(c.w - walls.MinBy(q => M.Dot(q.w, up)).w, up) - N(2, 3)) < .6).OrderBy(c => (c.w - eye).Len).FirstOrDefault() : default; if (wall.c.id == 0) return "no wall there";
                    hole = (v, wall.c.x, wall.c.y, wall.c.z); v.Set(wall.c.x, wall.c.y, wall.c.z, 0); V3 way = M.Nrm(wall.w - v.ToWorld((v.MinX + v.MaxX + 1) / 2.0, 0, (v.MinZ + v.MaxZ + 1) / 2.0)); way = M.Nrm(way - up * M.Dot(way, up)); for (int s = 2; s < 90; s++) { V3 q = wall.w + way * s; BlockPos.TryAt(q.X, q.Y, q.Z, out var p); while (p.TryOffset(0, -1, 0, out var below) && below.Id == 0) p = below; if (p.Id == 0) p.Set(Id("torch")); } return $"{v.Name}: a hole {M.Dot(wall.w - j, up):0} m up, {r.Water * GasRoom.Unit:0} m3 of methane behind it";
                }
            case "light": { var (v, x, y, z) = hole; var p = v.At(x, y, z); V3 w = p.Center, o = M.Nrm(w - v.ToWorld((v.MinX + v.MaxX + 1) / 2.0, 0, (v.MinZ + v.MaxZ + 1) / 2.0)); V3 u = M.Nrm(w), s; o = M.Nrm(o - u * M.Dot(o, u)); s = M.Cross(o, u); V3 e = w + o * N(1, 9) + s * N(2, 9) + u * N(3, 1); FuelFire.LightHole(p, w); C.x = e.X; C.y = e.Y; C.z = e.Z; C.f = M.Nrm(w + o * 3 - e); C.u = u; return "the hole lit"; }
            case "find":
                {   // the scanners and builders of this world; find,n: the eyes are where its player was; the n-th one's page opened
                    var l = BlockStates.entities.Values.Where(e => BEH[e.BlockId] is ScannerBehavior or BuilderBehavior).OrderBy(e => (e.Pos.Center - new V3(C.x, C.y, C.z)).Len).ToList(); foreach (var e in l) Console.WriteLine($"PLAY {DEFS[e.BlockId].Name} {e.Pos}, {(e.Pos.Center - new V3(C.x, C.y, C.z)).Len:0} m off, text '{e.Text}', " + string.Join(" ", e.Numbers.Where(n => n.Value != 0).Select(n => $"{n.Key}={n.Value:0.##}")));
                    if (a.Length > 1 && l.Count > (int)N(1)) { var e = l[(int)N(1)]; V3 u = M.Nrm(e.Pos.Center), side = M.Nrm(M.Cross(u, new V3(.3, .8, .2))); V3 eye = e.Pos.Center + side * N(2, 6) + u * N(3, 3); C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.f = M.Nrm(e.Pos.Center + u - eye); C.u = u; UI.OpenStructures(e.Pos); } return $"{l.Count} scanners and builders, {Hologram.Quads} quads of light";
                }
            case "burns": return $"holes burning {FuelFire.Count}, flames {Flames.Count}, hottest wall {FuelFire.Hottest:0} s, tanks burst {FuelFire.Burst}";
        }
        return "no such thing: " + arg;
    }
}
