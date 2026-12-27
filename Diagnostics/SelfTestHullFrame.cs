namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The Hull Frame (VESSELS.md section 19, step 4): on a vessel in empty space, a 9 m hull 26 m long with bulkheads at 8 and 19 and a
    /// deck at 22: an oxygen tank, a methane tank above it and a crew space on top. Built: the skin, round caps and bulkheads of plates
    /// trimmed to it (nothing drawn past its inner face, a deck covering the circle), two sealed tanks apart and a sealed crew space, the
    /// fuel line up the axis to an engine against the frame, and both tanks feeding it.
    /// </summary>
    static void HullFrameTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool onWas = P.on; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = _ => new V3();
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            int frame = Id("hull_frame"), port = Id("tank_port"), meng = Id("methane_engine");
            var v = new Vessel { Name = "Stage", Asleep = false, Sas = false, Pos = new V3(0, 8 * R, 0) };
            v.Set(0, 0, 0, frame, 0, new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(v);
            var e = v.Entity(0, 0, 0); var beh = (HullFrameBehavior)BEH[frame];
            e.SetNum("diameter", 9); e.SetNum("length", 26);
            foreach (var (lv, mk) in new[] { (8, 2), (19, 2), (22, 1) }) { e.SetNum("level", lv); beh.UiSet(e, "mark", mk); }
            var pl = HullFrameBehavior.PlanOf(e);
            Check(pl.Why == null && pl.Spaces.Count == 3 && pl.Spaces[0].prop == 1 && pl.Spaces[1].prop == 2 && pl.Spaces[2].crew && pl.Ports == 2 && pl.Pipes == 7 && pl.Ladders == 3 && pl.Panels == 28 * 26,
                  $"the plan: {beh.UiText(e, "plan")}; {beh.UiText(e, "levels")}; {beh.UiText(e, "tanks")}; {beh.UiText(e, "bom")}");
            beh.UiSet(e, "build", 1); for (int i = 0; i < 100 && e.Num("build") > .5; i++) beh.OnTick(e, .1);
            var hb = v.Ring; double y0 = 1;
            Check(hb is { Hull: true } && e.Num("done") == pl.Cells.Count && v.Count == pl.Cells.Count + 1,
                  $"built: {v.Count} blocks, the vessel's skin {2 * hb?.Rout:0.#} m across ({hb?.N} panels round), {Mass.Text(v.Mass)}");

            // ---- drawn: nothing past the skin's inner face but the skin; a deck covers the circle (less its ladder hole)
            var mesh = VesselMesh.Build(v); int past = 0; double deck = 0, ri = hb.Rin;
            foreach (var q in mesh)
                foreach (var c in new[] { q.A, q.B, q.C, q.D })
                {
                    double r = Math.Sqrt(Sq(c.X - .5) + Sq(c.Z - .5));
                    if (c.Y > y0 + .01 && c.Y < y0 + 26 - .01 && r > ri + 1e-6 && r < hb.Rout - 1e-6) past++;
                }
            foreach (var q in mesh)
                if (q.N.Y > .99 && Math.Abs(q.A.Y - (y0 + 22 + Sheets.Thick(DemoWorld.Plate()))) < 1e-9) deck += .5 * (M.Cross(q.B - q.A, q.C - q.A).Len + M.Cross(q.C - q.A, q.D - q.A).Len);
            double want = Math.PI * ri * ri - 1;
            Check(past == 0 && Math.Abs(deck / want - 1) < .01,
                  $"drawn: no corner between the skin's faces but its own ({past}); the deck at 22 m covers {deck:0.0} m2 (the circle inside the skin less the ladder's hole: {want:0.0})");

            // ---- the tanks: sealed, apart; the crew space sealed
            var rO = GasRooms.Form(v.At(0, 1, 0)); var rM = GasRooms.Form(v.At(0, 9, 0));
            v.Set(2, 20, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); var rC = GasRooms.Form(v.At(2, 20, 0)); // a valve in the crew space's floor
            Check(rO != null && rM != null && rC != null && !rO.Leaking && !rM.Leaking && !rC.Leaking && rO != rM && Math.Abs(rO.Free - pl.Spaces[0].m3) < 5 && Math.Abs(rM.Free - pl.Spaces[1].m3) < 5,
                  $"the bulkheads seal: an oxygen tank of {rO?.Free:0} m3 and a methane tank of {rM?.Free:0} m3 above it, apart ({pl.Inside} cells a layer; the plan said {pl.Spaces[0].m3:0} and {pl.Spaces[1].m3:0}), and the crew space ({rC?.Free:0} m3) sealed");
            v.Set(2, 20, 0, DemoWorld.Plate(), DemoWorld.PlateFacing(DemoWorld.Plate(), "down"));

            // ---- fuel: an engine against the frame draws from both tanks up the line
            v.Set(0, -1, 0, meng, (int)DEFS[meng].State.Find("facing").With(0, Array.IndexOf(DEFS[meng].State.Find("facing").Values, "down")));
            var tp = (TankPortBehavior)BEH[port]; tp.UiSet(v.Entity(0, 1, 0), "fill", 1); tp.UiSet(v.Entity(0, 9, 0), "fill", 1);
            double o0 = TankPortBehavior.Kg(rO), m0 = TankPortBehavior.Kg(rM);
            var inf = VesselPhysics.Get(v); v.Engines.Add(Vessel.CellKey(0, -1, 0)); v.Throttle = 1;
            for (int i = 0; i < 50; i++) { VesselPhysics.StepOnce(v, VesselPhysics.Step); v.AngVel = new V3(); }
            double dO = o0 - TankPortBehavior.Kg(rO), dM = m0 - TankPortBehavior.Kg(rM);
            Check(inf.Engines.Count == 1 && dO > 0 && dM > 0 && Math.Abs(dO / dM - 3.6) < .05 && v.Vel.Len > 0,
                  $"an engine against the frame draws up the fuel line from both: {Mass.Text(dO)} of oxygen to {Mass.Text(dM)} of methane ({dO / dM:0.00}), {v.Vel.Len:0.00} m/s");

            // ---- another curved band refused; the best split
            e.SetNum("done", 0); beh.UiSet(e, "best", 1); int split = -1; for (int k = 1; k < 26; k++) if (HullFrameBehavior.Mark(e, k) == 2 && k != 19) split = k;
            Check(HullFrameBehavior.BestSplit(20) == 11 && split == HullFrameBehavior.BestSplit(19) && split == 11 && HullFrameBehavior.Mark(e, 19) == 2 && HullFrameBehavior.Mark(e, 8) == 0,
                  $"BEST SPLIT: {beh.UiText(e, "best")}: oxygen {split - .5:0.0} layers to methane {19 - split - .5:0.0} (the volumes of 3.6 kg of oxygen to 1 of methane: 1.33), the crew space's bulkhead kept");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
        }
    }
    /// <summary>
    /// The nose (VESSELS.md section 19, step 5): a Hull Frame's 9 m hull, 20 m and a nose twice its diameter (18 m, a tangent ogive) with
    /// bulkheads at 11 and 20 and a deck at 24 up in the nose: its profile (the hull's radius at its foot, level with the cylinder, to a
    /// point), its panels meeting at the tip, nothing drawn outside it, a deck trimmed to it, the crew space up into it sealed, its skin
    /// solid, and from the front a fraction of a flat top's drag.
    /// </summary>
    static void HullNoseTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool onWas = P.on; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = _ => new V3();
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            int frame = Id("hull_frame"), port = Id("tank_port"); var beh = (HullFrameBehavior)BEH[frame];
            Vessel Make(double x, int nose, (int, int)[] marks)
            {
                var v = new Vessel { Name = "Nose", Asleep = false, Sas = false, Pos = new V3(x, 8 * R, 0) };
                v.Set(0, 0, 0, frame, 0, new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(v);
                var e = v.Entity(0, 0, 0); e.SetNum("diameter", 9); e.SetNum("length", 20); e.SetNum("nose", nose);
                foreach (var (lv, mk) in marks) { e.SetNum("level", lv); beh.UiSet(e, "mark", mk); }
                beh.UiSet(e, "build", 1); for (int i = 0; i < 100 && e.Num("build") > .5; i++) beh.OnTick(e, .1);
                return v;
            }
            var v = Make(0, 3, new[] { (11, 2), (20, 2), (24, 1) }); var hb = v.Ring; var pl = HullFrameBehavior.PlanOf(v.Entity(0, 0, 0));
            bool down = true; for (double w = 20; w < 38; w += .25) down &= hb.RoutAt(w + .25) <= hb.RoutAt(w) + 1e-12;
            V3 tip = new(.5, 1 + 38, .5); double tipOff = 0; for (int i = 0; i < hb.N; i++) tipOff = Math.Max(tipOff, (v.Point(Vessel.RX + i, 0, 38) - tip).Len);
            Check(hb.Nose == 18 && hb.W == 38 && Math.Abs(hb.RoutAt(20) - 4.5) < 1e-12 && Math.Abs(hb.SlopeAt(20.0001)) < 1e-3 && hb.RoutAt(38) < 1e-9 && down && tipOff < 1e-9 && pl.Panels == hb.N * 38,
                  $"a nose twice the diameter: 18 m, {hb.RoutAt(20):0.00} m at its foot (level with the hull: slope {hb.SlopeAt(20.0001):0.0000}), {hb.RoutAt(29):0.00} m halfway, {hb.RoutAt(37):0.00} m a metre short of the tip; its {hb.N} panels round meet at the tip ({tipOff:0e0} m); {pl.Panels} panels in all");

            // ---- drawn: nothing outside the skin's outer face at its height; the deck at 24 trimmed to the narrower circle there
            var mesh = VesselMesh.Build(v); int outside = 0; double deck = 0;
            foreach (var q in mesh)
                foreach (var c in new[] { q.A, q.B, q.C, q.D })
                {
                    double w = c.Y - 1, r = Math.Sqrt(Sq(c.X - .5) + Sq(c.Z - .5));
                    if (w > 0 && w < 38 && r > hb.RoutAt(w) + 1e-6) outside++;
                }
            foreach (var q in mesh)
                if (q.N.Y > .99 && Math.Abs(q.A.Y - (1 + 24 + Sheets.Thick(DemoWorld.Plate()))) < 1e-9) deck += .5 * (M.Cross(q.B - q.A, q.C - q.A).Len + M.Cross(q.C - q.A, q.D - q.A).Len);
            double ri = hb.RinAt(24), want = Math.PI * ri * ri - 1;
            Check(outside == 0 && Math.Abs(deck / want - 1) < .02,
                  $"drawn: no corner outside the skin ({outside}); the deck 4 m up the nose covers {deck:0.0} m2 (its circle there, {2 * ri:0.00} m across, less the ladder's hole: {want:0.0})");

            // ---- the crew space reaches up into the nose and is sealed; the nose's skin is solid, outside it is not
            v.Set(2, 21, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); var rc = GasRooms.Form(v.At(2, 21, 0));
            int high = 0; if (rc?.Cells != null) foreach (var c in rc.Cells.List) high = Math.Max(high, c.Y);
            double rs = hb.RoutAt(30.5) - RingBand.SkinThickness / 2; V3 onSkin = new(.5 + rs, 31.5, .5), past = new(.5 + rs + .2, 31.5, .5);
            Check(rc != null && !rc.Leaking && high >= 1 + 35 && v.SolidLocal(onSkin) && !v.SolidLocal(past),
                  $"the crew space goes up into the nose to {high - 1} m and is sealed ({rc?.Free:0} m3); the nose's skin is solid, 20 cm outside it is not");

            // ---- the nose is one piece: one of its panels broken takes it all off (its panels back); the frame's REPAIR puts it back
            int noseId = VesselEditing.NoseId, noseCells = 0; for (int i = 0; i < hb.N; i++) for (int k = hb.NoseAt; k < hb.W; k++) if (v.Get(Vessel.RX + i, 0, k) == noseId) noseCells++;
            bool dropsWas = Entities.DropsOn; Entities.DropsOn = false; int before = v.Count;
            VesselEditing.Break(v, Vessel.RX + 5, 0, 30); int left = 0; for (int i = 0; i < hb.N; i++) for (int k = hb.NoseAt; k < hb.W; k++) if (v.Get(Vessel.RX + i, 0, k) != 0) left++;
            int gone = before - v.Count; Entities.DropsOn = dropsWas;
            var fe = v.Entity(0, 0, 0); string label = beh.UiText(fe, "build_text"); beh.UiSet(fe, "build", 1); for (int i = 0; i < 100 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1);
            int back = 0; for (int i = 0; i < hb.N; i++) for (int k = hb.NoseAt; k < hb.W; k++) if (v.Get(Vessel.RX + i, 0, k) == noseId) back++;
            var rc2 = TankPortBehavior.Tank(v.At(2, 21, 0)) ?? GasRooms.Form(v.At(2, 21, 0)); for (int i = 0; i < 20; i++) GasRooms.Work(1000); rc2 = TankPortBehavior.Tank(v.At(2, 21, 0)) ?? GasRooms.Form(v.At(2, 21, 0));
            Check(noseCells == hb.N * 18 && gone == noseCells && left == 0 && label == "REPAIR" && back == noseCells && rc2 != null && !rc2.Leaking && Vessels.All.Count == 1,
                  $"the nose is one piece ({noseCells} cells, drawn without seams): one panel broken, all of it comes off ({gone} cells); the frame says {label} and puts it back ({back}), the crew space sealed again");

            // ---- from the front: a pointed nose against a flat top
            var flat = Make(100, 0, new[] { (11, 2) });
            double cn = VesselPhysics.Get(v).CdA[2], cf = VesselPhysics.Get(flat).CdA[2];
            Check(cn < .5 * cf, $"from the front a pointed nose meets the air with {cn:0.0} m2 of Cd x area, a flat top {cf:0.0} ({cn / cf * 100:0} %)");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
        }
    }
    /// <summary>
    /// A vessel resting on the ground and woken (a block broken): aboard, its weight is felt (the ground's push counts like thrust), not
    /// free fall; it settles and sleeps again.
    /// </summary>
    static void LandedFeltTest()
    {
        int stone = GameAssets.BlockReg.Id("stone");
        var (_, _, g) = SpotInFront(28); int bi = BlockAccess.P2b(g.X, g.Y, g.Z); int f = PF, x0 = PX, y0 = PY + 24, z0 = PZ;
        for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    long k = ck(bi, f, (x0 >> 5) + dx, (y0 >> 5) + dy, (z0 >> 5) + dz);
                    if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = (x0 >> 5) + dx, cy = (y0 >> 5) + dy, cz = (z0 >> 5) + dz }; AddChunk(c); }
                    ChunkGenerator.Ensure(c); c.built = true;
                }
        for (int y = -1; y <= 12; y++) for (int z = -4; z <= 4; z++) for (int x = -4; x <= 4; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, y == -1 ? stone : 0);
        try
        {
            Vessels.Clear(); var b = new BlockPos(false, bi, f, x0, y0, z0); var (ax, upg, az) = b.Axes();
            var v = new Vessel { Name = "Lander", Sas = true, Asleep = false };
            V3 ey = M.Nrm(upg), ex = M.Nrm(ax - ey * M.Dot(ax, ey)), ez = az - ey * M.Dot(az, ey); ez = M.Nrm(ez - ex * M.Dot(ez, ex));
            v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = b.Center - (ex + ey + ez) * .5 + ey * .3; // dropped from 30 cm
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) { v.Set(x, 0, z, stone); for (int y = 1; y <= 6; y++) if (x != 0 || z != 0) v.Set(x, y, z, stone); }
            Vessels.Add(v);
            double t = 0; while (t < 10 && !v.Asleep) { VesselPhysics.Tick(.05); t += .05; }
            double slept = t; v.Asleep = false; v.SleepT = 0; // woken
            V3 felt1 = new(); for (int i = 0; i < 5; i++) { VesselPhysics.Tick(.05); felt1 += VesselPhysics.FeltAt(v, v.ToWorld(.5, 1.2, .5)) / 5; } // (over a quarter of a second: each of its corners takes its share of the weight again)
            double t2 = 0; V3 felt2 = felt1; while (t2 < 10 && !v.Asleep) { VesselPhysics.Tick(.05); t2 += .05; if (!v.Asleep) felt2 = VesselPhysics.FeltAt(v, v.ToWorld(.5, 1.2, .5)); }
            double gl = VesselPhysics.GravityAt(v.ToWorld(.5, 1.2, .5)).Len;
            Check(slept < 10 && Math.Abs(felt1.Len / gl - 1) < .05 && M.Dot(felt1, -v.Ey) > .99 * felt1.Len && Math.Abs(felt2.Len / gl - 1) < .05 && v.Asleep,
                  $"a vessel resting on the ground (asleep after {slept:0.0} s), woken: aboard it feels {felt1.Len:0.00} m/s^2 down at once and {felt2.Len:0.00} while it settles (gravity {gl:0.00}; it used to be free fall), asleep again after {t2:0.0} s");
        }
        finally { Vessels.Clear(); for (int y = -1; y <= 12; y++) for (int z = -4; z <= 4; z++) for (int x = -4; x <= 4; x++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, 0); }
    }
    static double Sq(double a) => a * a;
}
