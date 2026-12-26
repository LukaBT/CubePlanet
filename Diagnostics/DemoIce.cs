namespace CubePlanet;

/// <summary>
/// --demoice NAME: on Europa, by a geyser where the ice is thinnest (VESSELS.md section 90): a shaft a drill rig has dug through to the sea, with its lift; a second rig beside it that has just begun; and in the
/// sea under the shaft a submarine. A board beside each says what to do. Nothing is overwritten: the name must be free.
/// </summary>
public static partial class DemoWorld
{
    public static int RunIce(string name)
    {
        string folder = WorldSave.FolderFor(name); if (Directory.Exists(folder)) { Console.WriteLine($"DEMOICE a world folder '{folder}' already exists: not touching it"); return 1; }
        World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find("europa", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); Vessels.Clear(); P.on = false; EnergyRules.Mult = EnergyRules.Normal; WorldSave.Current = folder; WorldSave.CurrentName = name;
        // level ice near a geyser, and as thin as it gets
        V3 u = default; double ice = 1e9; for (int i = 0; i < 3000; i++)
        {
            V3 q = M.Nrm(PlanetTerrain.Vents[i % PlanetTerrain.Vents.Length] + new V3(Math.Sin(i), Math.Cos(i * 1.7), Math.Sin(i * 2.3)) * .0003); if (!(PlanetTerrain.IceOver(q, out _, out _, out _) is > 50 and var d) || d >= ice) continue; V3 e = M.Nrm(M.Cross(q, Math.Abs(q.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), n = M.Cross(q, e);
            double h = LandingSite.Ground(q).h, rough = 0; for (int k = 0; k < 16; k++) rough = Math.Max(rough, Math.Abs(LandingSite.Ground(M.Nrm(q + (e * Math.Cos(k * Math.PI / 8) + n * Math.Sin(k * Math.PI / 8)) * ((k % 2 == 0 ? 30 : 14) / R))).h - h)); if (rough < 3) { ice = d; u = q; }
        }
        if (ice > 1e8) { Console.WriteLine("DEMOICE no level ice near a geyser"); return 1; }
        PlanetTerrain.IceOver(u, out double top, out double foot, out double bed); V3 g = u * (R + Math.Floor(top) + 1.5); bi = P2b(g.X, g.Y, g.Z); f = PF; x0 = PX; y0 = PY; z0 = PZ; LoadSite(-50, 70, -14, 36, -50, 50); int iceB = Id("ice"), Q = 24;
        for (int x = -18; x <= 44; x++) for (int z = -26; z <= 14; z++) for (int y = -6; y <= 24; y++) { int was = At(x, y, z).Id; if (y < 0 ? was == 0 : was != 0) Cell(x, y, z, y < 0 ? iceB : 0); }

        void Run(double secs) { for (int i = 0; i < secs * 10; i++) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); } }
        BlockEntity Rig(int x) { Put(x, 0, 0, "heavy_drill_rig"); for (int k = 1; k <= 4; k++) { Put(x, 0, k, "battery"); E(x, 0, k).SetNum("energy", BatteryBehavior.Capacity); } return E(x, 0, 0); }
        // ---- the first: down to the sea, then made into the lift
        var rig = Rig(0); var beh = (DrillRigBehavior)BEH[rig.BlockId]; beh.UiSet(rig, "do_free", 1); double t = 0; for (; t < 7200 && rig.Num("status") != 15; t += 10) { Run(10); if (E(0, 0, 1).Num("energy") < BatteryBehavior.Capacity * .1) for (int k = 1; k <= 4; k++) E(0, 0, k).SetNum("energy", BatteryBehavior.Capacity); }
        int deep = (int)rig.Num("deep"); Console.WriteLine($"DEMOICE {ice:0} m of ice at {OrbitPlan.Lat(u) * 57.2958:0.0} {OrbitPlan.Lon(u) * 57.2958:0.0}; the rig {deep} m down after {t / 60:0} min: {beh.Describe(rig)}; battery {E(0, 0, 1).Num("energy") / BatteryBehavior.Capacity * 100:0}%"); if (rig.Num("status") != 15) return 1;
        for (int k = 1; k <= 4; k++) { BlockStates.entities.Remove(At(0, 0, k).Key); At(0, 0, k).Set(0); } Put(1, 0, -3, "battery"); Put(0, 0, -3, "copper_cable"); EnergyNet.Changed(); Put(0, 0, 1, "battery"); E(0, 0, 1).SetNum("energy", BatteryBehavior.Capacity); beh.UiSet(rig, "do_lift", 1); for (t = 0; t < 3600 && At(0, 0, 0).Id == rig.BlockId; t += 1) Run(1);
        var motor = BlockStates.entities.TryGetValue(At(0, 4, -2).Key, out var me) ? me : null; int rails = motor == null ? 0 : Elevator.Rails(motor); Console.WriteLine($"DEMOICE the lift: {rails} rails, {(motor == null ? "no motor" : BEH[motor.BlockId].Describe(motor))}"); if (rails < deep) return 1;
        foreach (var (x, z) in new[] { (-6, -6), (8, -6), (18, -6), (32, -6) }) Put(x, 0, z, "lamp_post");
        // ---- the second: just begun
        var second = Rig(Q); beh.UiSet(second, "do_free", 1); Run(8); Console.WriteLine($"DEMOICE the second rig: {beh.Describe(second)}");
        // ---- the submarine in the sea under the shaft
        P.p = u * (R + foot - 1); (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.f = M.Nrm(M.Cross(u, new V3(.3, .9, .1))); C.u = u; string said = Hangar.Spawn(Hangar.Find("Submarine")); var sub = Hangar.Last; if (sub == null) { Console.WriteLine("DEMOICE submarine: " + said); return 1; }
// (the ice hangs down steeply round the shaft: right under it, as high as the whole of it fits in the water; there it holds its depth)
        double down = 6; bool Fits() { sub.Pos += u * (R + foot - down) - sub.ToWorld(sub.CoM); foreach (var (p, _, _, _) in VesselPhysics.Get(sub).Shell) { V3 w = sub.ToWorld(p); w += M.Nrm(w - sub.ToWorld(sub.CoM)) * 1.5; if (!LIQ[GetAt(w.X, w.Y, w.Z)]) return false; } return true; } while (!Fits() && down < 150) down++; sub.Vel = sub.AngVel = new V3(); sub.Sas = true; sub.Asleep = false;
        void Sea(double secs, double way) { for (int i = 0; i < secs * 10; i++) { sub.Trans = new V3(0, way, 0); BlockActions.Tick(.1); VesselPhysics.Tick(.1); } sub.Trans = new V3(); } Sea(1, -1); Sea(1, 1); Sea(180, 0); V3 sc = sub.ToWorld(sub.CoM);
        Console.WriteLine($"DEMOICE the submarine: {said}; {R + foot - sc.Len:0} m under the ice's foot, {Surface.To(u, sc).far:0} m from under the shaft, {(sub.Asleep ? "at rest" : $"{sub.Vel.Len:0.00} m/s")}; {foot - bed:0} m of sea");

        { PlanetTerrain.IceOver(M.Nrm(sc), out _, out double f2, out _); int solid = 0, wet = 0, n = 0; double upMost = 0; foreach (var (p, _, _, _) in VesselPhysics.Get(sub).Shell) { V3 w = sub.ToWorld(p); n++; upMost = Math.Max(upMost, w.Len - R); if (Collision.TerrainSolidAt(w.X, w.Y, w.Z)) solid++; else if (LIQ[GetAt(w.X, w.Y, w.Z)]) wet++; } Console.WriteLine($"DEMOICE   its corners: {n}, {solid} in the ice, {wet} in water; its top {upMost:0.0}, the ice's foot there {f2:0.0}, at the shaft {foot:0.0}; ballast {Ballast.Mode(sub)} {Ballast.Holding(sub):0.0}, level {sub.Hydro?.LevelR - R:0.0}"); }

        // ---- the boards
        void Board(int x, int z, params string[] lines)
        {
            for (int l = 0; l < lines.Length; l++) { int y = lines.Length - l; if (lines[l].Length > SignBehavior.MaxChars) throw new InvalidOperationException("a sign too long: " + lines[l]); for (int k = -3; k <= 3; k++) Cell(x + k, y, z + 1, Id("concrete_white")); Put(x, y, z, "sign", "north"); var e = E(x, y, z); e.Text = lines[l]; e.SetNum("size", Math.Min(5, .5 * .75 * lines[l].Length / .86)); }
        }
        string Far(int m) => $"{m} M"; Board(-9, 6, "LIFT TO THE SEA", $"{Far(deep)} OF ICE", "STAND IN IT", "SNEAK DOWN  JUMP UP"); Board(15, 6, "DRILL RIG", "RIGHT CLICK IT", "AT THE WATER IT STOPS", "THEN MAKE IT A LIFT"); Board(35, 6, "SUBMARINE", "DOWN THE LIFT", $"{Far((int)(R + foot - sc.Len))} UNDER THE SHAFT", "N DIVE  H RISE");

        // ---- the player on the ice before them
        V3 feet = At(3, 0, -14).Center - M.Nrm(At(3, 0, -14).Center) * .49, uu = M.Nrm(feet), look = At(3, 2, 4).Center - feet; P.on = true; P.fly = P.space = P.core = false; P.ride = null; P.p = feet; P.vh = new V3(); P.vu = 0; C.f = M.Nrm(look - uu * M.Dot(look, uu)); C.u = uu; V3 eye = P.p + uu * PlayerPhysics.EYE; (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); Camera.CamUpdate(0);
        string Eye(V3 a, V3 b) => string.Join(",", new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z }.Select(q => q.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))); V3 side = sub.DirToWorld(new V3(1, 0, 0));
        Console.WriteLine($"DEMOICE view boards eye={Eye(At(-9, 2, -3).Center, At(-9, 2, 6).Center)}"); Console.WriteLine($"DEMOICE view rig eye={Eye(At(Q - 10, 4, -12).Center, At(Q, 0, 2).Center)}"); Console.WriteLine($"DEMOICE view sub eye={Eye(sc + side * 16 - uu * 5, sc)}"); Console.WriteLine($"DEMOICE view shaft eye={Eye(u * (R + foot - 8), u * (R + foot + 4) + side * 2)}");
        WorldSave.SaveTo(folder, name); Console.WriteLine($"DEMOICE saved '{name}'"); return 0;
    }
}
