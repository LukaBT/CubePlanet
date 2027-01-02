namespace CubePlanet;

/// <summary>
/// CP_PLAY structure=...: looking at the scanner, the builder and burning leaks in a bench, with a folder of saved structures of its own (never the player's).
/// site: level ground before the eyes, a small house with a scanner against it, a builder that always has power; save=Name: a ready-made vessel saved; build,Name,drones,turn: the builder begins; page=scanner / builder / off; eye,m ahead of the
/// builder,m right,m up,at ahead,at up: from there; skip=s: the builder's time alone goes on; leak,Name,height: that vessel with a hole in its methane tank and a torch under it.
/// </summary>
static class PlayStructures
{
    static BlockPos at; static BlockEntity builder, scanner; static (Vessel v, int x, int y, int z) hole; static int Id(string n) => GameAssets.BlockReg.Id(n);
    static BlockPos Cell(int x, int y, int z) { at.TryOffset(x, y, z, out var p); return p; }
    /// <summary>Each frame: the builder has power.</summary>
    public static void Step() { if (builder == null) return; for (int i = 2; i <= 5; i++) if (BlockStates.Entity(Cell(i, 0, 1)) is { } b) b.SetNum("energy", BatteryBehavior.Capacity); }
    public static string Do(string arg)
    {
        var a = arg.Split(','); double N(int i, double or = 0) => a.Length > i ? double.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture) : or; switch (a[0])
        {
            case "site":
                {
                    Blueprint.Root = Path.Combine(Path.GetTempPath(), "cubeplanet_structures_bench"); if (Directory.Exists(Blueprint.Root)) Directory.Delete(Blueprint.Root, true); Blueprint.Forget(); V3 e = new(C.x, C.y, C.z), u = M.Nrm(e); TerrainGen.Terrain(u.X, u.Y, u.Z, 1); V3 g = u * (World.R + TerrainGen.gH + 2); BlockPos.TryAt(g.X, g.Y, g.Z, out at);
                    int n = (int)N(1, 26); for (int x = -n; x <= n; x++) for (int z = -n - 14; z <= n; z++) for (int y = -2; y < 20; y++) { var p = Cell(x, y, z); int want = y < -1 ? Dirt : y == -1 ? Grass : 0; if (p.Loaded && p.Id != want) p.Set(want); }
                    Sky.SetHour(N(2, 10)); Orrery.Step(new V3(C.x, C.y, C.z)); var (ax, _, az) = at.Axes(); V3 N0 = az * -1; void Put(int x, int y, int z, string b, V3 look, bool up = false) => BlockActions.Place(Cell(x - 16, y, z - 6), Id(b), look, out _, up); for (int x = 0; x < 9; x++) for (int z = 0; z < 7; z++) { Put(x, 0, z, "stone_bricks", N0); if (x is 0 or 8 || z is 0 or 6) for (int y = 1; y < 4; y++) if (!(x == 4 && z == 6 && y < 3)) Put(x, y, z, x is 0 or 8 && z is 0 or 6 ? "oak_log" : y == 2 && (x is 2 or 6 || z is 2 or 4) ? "glass" : "oak_planks", N0); }
                    for (int k = 0; k < 4; k++) for (int x = -1; x <= 9; x++) { Put(x, 4 + k, k - 1, "roof_red_stairs", az); Put(x, 4 + k, 7 - k, "roof_red_stairs", N0); if (k == 3) Put(x, 7, 3, "oak_planks", N0); } for (int k = 1; k < 3; k++) for (int z = k; z <= 6 - k; z++) { Put(0, 3 + k, z, "oak_planks", N0); Put(8, 3 + k, z, "oak_planks", N0); } Put(4, 1, 6, "oak_door", N0); Put(2, 1, 1, "chest", az); Put(6, 1, 2, "red_bed", N0); Put(3, 3, 3, "electric_lamp", N0); Put(7, 1, 1, "table", N0);
                    var sp = Cell(-16 + 9, 0, -3); sp.Set(Id("structure_scanner")); scanner = BlockStates.EntityOrNew(sp, Id("structure_scanner")); ScannerBehavior.Fit(scanner); ScannerBehavior.Take(scanner, "Small House", out _).Save();
                    at.Set(Id("structure_builder"), (int)DEFS[Id("structure_builder")].State.Find("facing").With(0, 0)); builder = BlockStates.EntityOrNew(at, Id("structure_builder")); builder.SetNum("free", 1); for (int i = 1; i <= 5; i++) { Cell(i, 0, i == 1 ? 0 : 1).Set(i == 1 ? Id("gold_cable") : Id("battery")); BlockStates.EntityOrNew(Cell(i, 0, 1), Id("battery")); } Cell(1, 0, 1).Set(Id("gold_cable")); foreach (int i in new[] { 0, 1 }) BEH[Id("gold_cable")].OnPlace(Cell(1, 0, i), Id("gold_cable")); EnergyNet.Changed(); return "level ground, a house with a scanner, a builder";
                }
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
            case "burns": return $"holes burning {FuelFire.Count}, flames {Flames.Count}, hottest wall {FuelFire.Hottest:0} s, tanks burst {FuelFire.Burst}";
        }
        return "no such thing: " + arg;
    }
}
