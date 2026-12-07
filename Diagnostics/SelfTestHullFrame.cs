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
                if (q.N.Y > .99 && Math.Abs(q.A.Y - (y0 + 22 + 1.0 / 16)) < 1e-9) deck += .5 * (M.Cross(q.B - q.A, q.C - q.A).Len + M.Cross(q.C - q.A, q.D - q.A).Len);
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
    static double Sq(double a) => a * a;
}
