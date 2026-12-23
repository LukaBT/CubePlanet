namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The ring's curved band (VESSELS.md section 18, step 1): a ring of radius 200 m in orbit, its floor layer 3 cells wide, its axis off the
    /// vessel's origin. Its cells are ~1 m at the rim and 0.9 m at the band's inner face; cell coordinates go onto the ring and back; it closes
    /// (the cell after the last is the first, in lookups, block positions and the mesh); its mass, centre of mass and inertia are the ring's;
    /// collision, ray tests and placing work on the curved cells, across the ring's start too; the band's limits hold; spun about its axis it
    /// spins cleanly; it is saved and loaded with its ring.
    /// </summary>
    static void RingTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, flyWas = P.fly, coreWas = P.core; V3 pWas = P.p; double cx0 = C.x, cy0 = C.y, cz0 = C.z; V3 cf0 = C.f, cu0 = C.u;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_ringtest_" + Environment.ProcessId);
        try
        {
            Vessels.Clear(); P.on = false; // no player in the way of placing
            const double Cx = 5, Cy = -3, Z0 = 2; const int Wd = 3;
            var rb = new RingBand(200, 20, Wd, Cx, Cy, Z0); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int stone = Id("stone");
            for (int i = 0; i < N; i++) for (int k = 0; k < Wd; k++) v.Set(RX + i, 0, k, stone);
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            int secQuads0 = VesselMesh.Sections(v).Sum(q => q.Q.Length + q.W.Length); // drawn once: from here on edits rebuild only the sections they touch
            V3 W(double a, double rho, double z) => v.ToWorld(Cx + rho * Math.Cos(a), Cy + rho * Math.Sin(a), Z0 + z);

            // ---- its cells: ~1 m around at the rim, 0.9 m at the band's inner face (10 %); no band thicker than 25 %, no ring under 30 m
            bool Throws(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }
            double wOut = rb.CellWidth(rb.Rout), wIn = rb.CellWidth(rb.Rin);
            Check(N == 1257 && Math.Abs(wOut - 1) < .001 && Math.Abs(wIn - .9) < .001 && RingBand.MaxLayers(200) == 20 && Throws(() => new RingBand(200, 51, 3)) && Throws(() => new RingBand(20, 2, 3)),
                  $"a ring of radius 200 m: {N} cells around, {wOut:0.000} m wide at the rim and {wIn:0.000} m at the band's inner face 20 layers in; a band over 25 % thick or a ring under 30 m is refused");

            // ---- onto the ring and back, and it closes: the cell after the last is the first
            var rng = new Random(5); double worst = 0;
            for (int t = 0; t < 2000; t++)
            {
                V3 g = new(RX + rng.NextDouble() * N, rng.NextDouble() * 20, rng.NextDouble() * Wd), back = v.RingCoords(v.Point(g));
                worst = Math.Max(worst, new V3(back.X - g.X, back.Y - g.Y, back.Z - g.Z).Len);
            }
            double seam = (v.Point(RX + N, 7.3, 1.2) - v.Point(RX, 7.3, 1.2)).Len;
            bool wraps = v.Get(RX + N, 0, 1) == stone && v.Get(RX - 1, 0, 1) == stone && v.Wrap(RX + N) == RX && v.Wrap(RX - 1) == RX + N - 1;
            bool offset = v.At(RX + N - 1, 0, 1).TryOffset(1, 0, 0, out var bp) && bp.X == RX && bp.Id == stone;
            Check(worst < 1e-9 && seam < 1e-9 && wraps && offset,
                  $"ring cell coordinates go onto the ring and back ({worst:0e0} m off at worst of 2000), and it closes: the corner after the last cell is the first's ({seam:0e0} m), lookups and block positions wrap");

            // ---- mass, centre of mass, inertia: every cell a whole stone block at radius 199.5 (its middle)
            double m = Vessel.CellMass(stone, null), Mt = m * N * Wd, rc = 199.5;
            double wantAxis = Mt * (rc * rc + 1.0 / 6), wantSide = Mt * (rc * rc / 2 + (Wd * Wd - 1) / 12.0 + 1.0 / 6);
            var I = v.Inertia(); V3 com = v.CoM;
            double eAxis = Math.Abs(I[2, 2] / wantAxis - 1), eSide = Math.Max(Math.Abs(I[0, 0] / wantSide - 1), Math.Abs(I[1, 1] / wantSide - 1)), eOff = Math.Max(Math.Abs(I[0, 1]), Math.Max(Math.Abs(I[0, 2]), Math.Abs(I[1, 2]))) / wantAxis;
            Check(Math.Abs(v.Mass / Mt - 1) < 1e-12 && (com - new V3(Cx, Cy, Z0 + Wd / 2.0)).Len < 1e-9 && eAxis < 1e-9 && eSide < 1e-9 && eOff < 1e-9,
                  $"the ring's mass {Mass.Text(v.Mass)}, centre of mass on its axis ({(com - new V3(Cx, Cy, Z0 + Wd / 2.0)).Len:0e0} m off), inertia about the axis M (r^2 + 1/6) and across it M (r^2 / 2 + ...) to {Math.Max(eAxis, eSide):0e0}");

            // ---- the mesh: no face between neighbouring cells (around the ring's start too), every corner on the rim or 1 m in
            var mesh = VesselMesh.Build(v); double radErr = 0, zMin = 1e9, zMax = -1e9;
            foreach (var q in mesh)
                foreach (var p in new[] { q.A, q.B, q.C, q.D })
                {
                    double rho = Math.Sqrt((p.X - Cx) * (p.X - Cx) + (p.Y - Cy) * (p.Y - Cy));
                    radErr = Math.Max(radErr, Math.Min(Math.Abs(rho - 200), Math.Abs(rho - 199))); zMin = Math.Min(zMin, p.Z); zMax = Math.Max(zMax, p.Z);
                }
            Check(mesh.Count == 2 * N * (Wd + 1) && radErr < 1e-9 && Math.Abs(zMin - Z0) < 1e-9 && Math.Abs(zMax - Z0 - Wd) < 1e-9,
                  $"its mesh is closed: {mesh.Count} faces (2 N (width + 1) = {2 * N * (Wd + 1)}: floor, underside and the two edges, none between cells), every corner on the radii 200 and 199 ({radErr:0e0} m)");

            // ---- collision on the curved cells
            bool inFloor = new[] { 1e-5, 1.0, 3.0, 2 * Math.PI - 1e-5 }.All(a => v.SolidAt(W(a, 199.5, 1.5)) && Vessels.SolidAt(W(a, 199.5, 1.5).X, W(a, 199.5, 1.5).Y, W(a, 199.5, 1.5).Z));
            bool free = !v.SolidAt(W(1, 198.5, 1.5)) && !v.SolidAt(W(1, 200.5, 1.5)) && !v.SolidAt(W(1, 199.5, 3.5)) && !v.SolidAt(W(1, 199.5, -.5));
            Check(inFloor && free, "the floor is solid all round (on both sides of the ring's start too); above it, below it and beyond its width is not");

            // ---- ray test and placing: from 3 m above the floor in the ring's last cell, looking down onto it
            double da = rb.Da, a0 = 2 * Math.PI - .3 * da; V3 eye = W(a0, 197, 1.5), look = M.Nrm(W(a0, 199, 1.5) - eye);
            var hit = Vessels.Raycast(eye, look, 6);
            bool hitOk = hit != null && hit.V == v && (hit.X, hit.Y, hit.Z) == (RX + N - 1, 0, 1) && Math.Abs(hit.Dist - 2) < .06;
            bool tgt = hit != null && VesselEditing.Target(v, hit.X, hit.Y, hit.Z, hit.Point, look, out int tx, out int ty, out int tz, out _, out var step) && (tx, ty, tz) == (RX + N - 1, 1, 1) && step == (0, 1, 0);
            bool placed = VesselEditing.Place(v, RX + N - 1, 1, 1, stone, look, out string why1) && v.Get(RX + N - 1, 1, 1) == stone;
            // across the ring's start: from cell 0, one layer up, looking back along the ring at that block's side
            V3 eye2 = W(.5 * da, 198.5, 1.5), look2 = M.Nrm(W(-.5 * da, 198.5, 1.5) - eye2);
            var hit2 = Vessels.Raycast(eye2, look2, 6);
            bool tgt2 = hit2 != null && (hit2.X, hit2.Y, hit2.Z) == (RX + N - 1, 1, 1) && VesselEditing.Target(v, hit2.X, hit2.Y, hit2.Z, hit2.Point, look2, out int sx, out int sy, out int sz, out _, out var step2)
                        && (sx, sy, sz) == (RX, 1, 1) && step2 == (1, 0, 0);
            bool placed2 = VesselEditing.Place(v, RX, 1, 1, stone, look2, out string why2) && v.Get(RX, 1, 1) == stone;
            Check(hitOk && tgt && placed && tgt2 && placed2,
                  $"a ray down onto the floor hits the ring's last cell {hit?.Dist:0.00} m away; a block placed on it goes one layer in; one placed against its side from cell 0 goes into cell 0 (across the ring's start) {why1}{why2}");
            bool deep = !VesselEditing.Place(v, RX + 5, 20, 1, stone, look, out string whyDeep), outside = !VesselEditing.Place(v, RX + 5, -1, 1, stone, look, out string whyOut);
            Check(deep && whyDeep.Contains("axis") && outside && whyOut.Contains("band"), $"the band's limits hold: \"{whyDeep}\"; \"{whyOut}\"");
            // a plate lying on the floor (a 1/16 m panel on its cell's outer side), clicked at a flat 26 degrees: the block goes into the cell
            // over its top face (the cell the ray came through is the plate's own for its last 0.9 m)
            int plate = Id("aluminium_plate"); var pf = DEFS[plate].State.Find("facing");
            v.Set(RX + 100, 1, 1, plate, (int)pf.With(0, Array.IndexOf(pf.Values, "down")));
            V3 eye3 = W((100.5 - 3) * da, 197.5, 1.5), look3 = M.Nrm(W(100.5 * da, 199 - 1.0 / 16, 1.5) - eye3);
            var hit3 = Vessels.Raycast(eye3, look3, 6);
            bool flat = hit3 != null && (hit3.X, hit3.Y, hit3.Z) == (RX + 100, 1, 1) && VesselEditing.Target(v, hit3.X, hit3.Y, hit3.Z, hit3.Point, look3, out int px, out int py, out int pz, out _, out var step3)
                        && (px, py, pz) == (RX + 100, 2, 1) && step3 == (0, 1, 0) && VesselEditing.Place(v, px, py, pz, stone, look3, out _) && v.Get(RX + 100, 2, 1) == stone;
            Check(flat, $"a block placed on a plate lying on the floor, looking at it at a flat {Math.Abs(Math.Asin(M.Dot(look3, M.Nrm(W(100.5 * da, 199, 1.5) - v.ToWorld(Cx, Cy, Z0 + 1.5))))) * 180 / Math.PI:0} degrees, goes into the cell over the plate's top face");

            // ---- the drawn mesh, rebuilt only where the edits above touched it, is the whole mesh made again
            int secQuads = VesselMesh.Sections(v).Sum(q => q.Q.Length + q.W.Length), whole = VesselMesh.Build(v).Count;
            Check(secQuads == whole && secQuads != secQuads0, $"after placing blocks the mesh's sections, each rebuilt only when an edit touched it, have the faces of the whole mesh made again ({secQuads} and {whole}; {secQuads0} before)");

            // ---- drawn by the GPU: the quaternion the shader turns a section's vertices with is the vessel's rotation, whichever way it points
            var rq = new Random(11); double qErr = 0;
            for (int t = 0; t < 500; t++)
            {
                V3 a1 = M.Nrm(new V3(rq.NextDouble() - .5, rq.NextDouble() - .5, rq.NextDouble() - .5)), b1 = M.Nrm(M.Cross(a1, new V3(rq.NextDouble() - .5, rq.NextDouble() - .5, rq.NextDouble() - .5)));
                if (t < 4) (a1, b1) = t switch { 0 => (new V3(1, 0, 0), new V3(0, 1, 0)), 1 => (new V3(-1, 0, 0), new V3(0, -1, 0)), 2 => (new V3(0, 0, 1), new V3(0, -1, 0)), _ => (new V3(0, -1, 0), new V3(-1, 0, 0)) }; // 180-degree turns
                V3 c1 = M.Cross(a1, b1), pq = new(rq.NextDouble() * 40 - 20, rq.NextDouble() * 40 - 20, rq.NextDouble() * 40 - 20);
                qErr = Math.Max(qErr, (MovingParts.Turn(MovingParts.Quat(a1, b1, c1), pq) - (a1 * pq.X + b1 * pq.Y + c1 * pq.Z)).Len);
            }
            Check(qErr < 1e-9, $"the GPU's turn of a vessel's mesh (a quaternion) is the vessel's rotation, whichever way it points ({qErr:0e0} m off at worst, 20 m out)");
            // the view test with a wide view (110 degrees, 16:9): a section beside the camera that reaches into the screen's edge is drawn
            // (it went missing: holes at the screen's edges), one well outside is not
            {
                double fov0 = C.fov, asp0 = C.asp, tan0 = Camera.visTan; double cx1 = C.x, cy1 = C.y, cz1 = C.z; V3 f1 = C.f, u1 = C.u, rt1 = C.rt, up1 = C.up;
                C.fov = 110 * Math.PI / 180; C.asp = 16 / 9.0; Camera.visTan = Math.Tan(C.fov / 2); C.x = C.y = C.z = 0;
                C.f = new V3(0, 0, -1); C.up = new V3(0, 1, 0); C.rt = new V3(1, 0, 0);
                double ta = Camera.visTan * C.asp, ca = 1 / Math.Sqrt(1 + ta * ta), sa = ta * ca; // the right side's plane: normal (ca, 0, sa) (out of the view)
                V3 Out(double gap) => new V3(ca, 0, sa) * gap + new V3(sa, 0, -ca) * 1.2; // a centre gap from that plane, 1.2 m along it
                bool inEdge = Camera.Vis(Out(8.4).X, Out(8.4).Y, Out(8.4).Z, 10.7), pastEdge = !Camera.Vis(Out(30).X, Out(30).Y, Out(30).Z, 10.7);
                C.fov = fov0; C.asp = asp0; Camera.visTan = tan0; C.x = cx1; C.y = cy1; C.z = cz1; C.f = f1; C.u = u1; C.rt = rt1; C.up = up1;
                Check(inEdge && pastEdge, "with a 110-degree view a mesh section beside the camera reaching into the screen's edge counts as in view; one well past it does not");
            }

            // ---- spun about its axis it spins cleanly (it coasts on rails) and its floor feels w^2 r
            double w = Math.Sqrt(9.81 / 200); v.AngVel = v.Ez * w - Turning.W; // (its spin among the stars)
            V3 fl = VesselPhysics.FeltAt(v, W(1, 200, 1.5)); double want = w * w * (W(1, 200, 1.5) - v.ToWorld(v.CoM)).Len;
            Check(VesselPhysics.CanCoast(v) && Math.Abs(fl.Len - want) < .001 * want && Math.Abs(fl.Len - 9.81) < .02,
                  $"spun about its axis at {Pilot.Rpm(w):0.00} rpm it spins cleanly (coasts on rails) and its floor feels {fl.Len:0.00} m/s^2");

            // ---- aboard the spinning ring: up points at its axis wherever you are; you stand on its curved floor and walk along it
            P.on = true; P.fly = false; P.core = false; P.space = false;
            double a4 = 300.5 * da; V3 feet0 = W(a4, 197.5, 1.5), inward = M.Nrm(v.ToWorld(Cx, Cy, Z0 + 1.5) - W(a4, 197.5, 1.5));
            P.p = feet0; C.f = M.Nrm(W(a4 + .01, 197.5, 1.5) - feet0); C.u = inward; Camera.CamUpdate(0);
            Riding.Board(v, Vessels.PointVel(v, P.p));
            void Step4(double dt, double fw = 0) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, false, false, false); }
            for (int t = 0; t < 60; t++) Step4(.05);
            V3 upW = v.DirToWorld(Riding.UpLocal), inNow = M.Nrm(v.ToWorld(Cx, Cy, P.lp.Z) - P.p); double rhoFeet = Math.Sqrt((P.lp.X - Cx) * (P.lp.X - Cx) + (P.lp.Y - Cy) * (P.lp.Y - Cy));
            bool stands = P.ride == v && Riding.InRing && M.Dot(upW, inNow) > .9999 && M.Dot(M.Nrm(P.gv), inNow) > .9999 && Riding.Ground && Math.Abs(rhoFeet - 199) < .03;
            double ang0 = Math.Atan2(P.lp.Y - Cy, P.lp.X - Cx);
            for (int t = 0; t < 40; t++) Step4(.05, 1);
            double walked = (Math.Atan2(P.lp.Y - Cy, P.lp.X - Cx) - ang0) * 199; rhoFeet = Math.Sqrt((P.lp.X - Cx) * (P.lp.X - Cx) + (P.lp.Y - Cy) * (P.lp.Y - Cy));
            upW = v.DirToWorld(Riding.UpLocal); inNow = M.Nrm(v.ToWorld(Cx, Cy, P.lp.Z) - P.p);
            Check(stands && Math.Abs(walked) > 3 && Riding.Ground && Math.Abs(rhoFeet - 199) < .03 && M.Dot(upW, inNow) > .9999,
                  $"aboard the spinning ring up points at its axis (the view levels to it), the player lands on its curved floor and walks {Math.Abs(walked):0.0} m along it in 2 s, still on the floor ({rhoFeet - 199:+0.000;-0.000} m) with up still at the axis");
            Vessels.Clear(); Vessels.Add(v); P.ride = null; Riding.InRing = false; P.on = false;

            // ---- saved and loaded with its ring
            double m0 = v.Mass; var I0 = v.Inertia(); int c0 = v.Count;
            var snap = VesselSave.Take((bw, e) => { }); VesselSave.Write(dir, snap, (p, b) => File.WriteAllBytes(p, b));
            VesselSave.Load(dir, i => i, r => null);
            var v2 = Vessels.All.FirstOrDefault(); var r2 = v2?.Ring; var I2 = v2?.Inertia();
            Check(v2 != null && r2 != null && (r2.N, r2.T, r2.W, r2.Rout, r2.Cx, r2.Cy, r2.Z0) == (N, 20, Wd, 200.0, Cx, Cy, Z0) && v2.Count == c0 && Math.Abs(v2.Mass - m0) < 1e-6 * m0
                  && Math.Abs(I2[2, 2] / I0[2, 2] - 1) < 1e-12 && v2.Get(RX, 1, 1) == stone && v2.SolidAt(v2.ToWorld(Cx + 199.5, Cy, Z0 + 1.5)),
                  $"saved and loaded, the ring comes back the same: {v2?.Count} cells, {Mass.Text(v2?.Mass ?? 0)}, its curved cells solid");

            // ---- broken across once, the ring still holds together the long way round (one vessel); across twice, it falls in two
            bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
            for (int k = 0; k < Wd; k++) VesselEditing.Break(v2, RX + 10, 0, k);
            int afterOne = Vessels.All.Count, cells1 = v2.Count;
            for (int k = 0; k < Wd; k++) VesselEditing.Break(v2, RX + 600, 0, k);
            int afterTwo = Vessels.All.Count, sum2 = Vessels.All.Sum(q => q.Count);
            Entities.DropsOn = dropsWas;
            Check(afterOne == 1 && afterTwo == 2 && sum2 == cells1 - Wd && Vessels.All.All(q => q.Ring == r2),
                  $"broken across once the ring stays one vessel ({afterOne}); broken across a second time it falls in {afterTwo} parts ({sum2} cells in all), each keeping the ring's band");

            // ---- the --demoring hall (radius 60, 11 wide, plates 1/16 m thick, not spinning): the player starts standing clear of the floor
            // plates and a right click on the floor ahead places a block there
            Vessels.Clear(); Entities.All.Clear();
            var hv = DemoWorld.BuildRing(60, 11); var hr = hv.Ring;
            hv.Ey = M.Nrm(face); hv.Ex = along; hv.Ez = M.Cross(hv.Ex, hv.Ey); hv.Pos = face; Vessels.Add(hv); hv.Vel = along * Math.Sqrt(gm / hv.ToWorld(hv.CoM).Len);
            void StepH(double dt, double fw = 0, bool sneak = false, bool ctrl = false) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, false, sneak, ctrl); }
            double Layer() => hr.Rout - Math.Sqrt((P.lp.X - hr.Cx) * (P.lp.X - hr.Cx) + (P.lp.Y - hr.Cy) * (P.lp.Y - hr.Cy)); // of the feet, from the rim
            DemoWorld.SpawnInRing(hv); Camera.CamUpdate(0);
            for (int t = 0; t < 20; t++) StepH(.05);
            double spawnLayer = Layer(); bool clear = P.ride == hv && !Riding.ColFine(hv, P.lp) && spawnLayer >= 1;
            hv.RingCellAt(P.lp + Riding.UpLocal * .5, out int cxH, out _, out _, out _); // the column the player stands in (the spoke's opening is further on)
            int freeLayers = Enumerable.Range(0, hr.T).Count(j => hv.Get(cxH, j, hr.W / 2) == 0);
            int planks = Id("acacia_planks"), sel = PlayerInventory.Selected; var heldWas = PlayerInventory.Hotbar[sel];
            PlayerInventory.Hotbar[sel] = new ItemStack(GameAssets.ItemReg.Id("acacia_planks"), 64);
            int hx = cxH + 3, hz = hr.W / 2; V3 eyeH = new(C.x, C.y, C.z);
            C.f = M.Nrm(hv.ToWorld(hv.Point(hx + .5, .99, hz + .5)) - eyeH); UI.toast = null;
            BlockEditing.Edit(false, true, false, true);
            bool clicked = hv.Get(hx, 1, hz) == planks; string clickNote = UI.toast;
            Check(clear && clicked && hr.T == 8 && freeLayers == 6, $"in the demo's hall ({hr.T} layers, {freeLayers} free between the floor and the ceiling) the player starts on the floor plates (feet {spawnLayer - 1:+0.000;-0.000} m over them), clear of them, and a right click on the floor 3 m ahead puts a block on it{(clicked ? "" : $" (NOT PLACED: {clickNote})")}");
            // stood through a floor plate, head in the hall and feet out under the ring (where an earlier demo left a player): boarding lifts
            // the body out up into the hall; floating at the floor at full speed stops on its plates
            P.ride = null; P.space = true; P.p = hv.ToWorld(hv.Point(hx - 6 + .5, -.6, hz + .5)); Riding.Board(hv, Vessels.PointVel(hv, P.p));
            double lifted = Layer(); bool unstuck = !Riding.ColFine(hv, P.lp) && lifted > .99 && lifted < 1.2;
            P.lp += Riding.UpLocal * 2; P.lv = new V3(); bool upFree = !Riding.ColFine(hv, P.lp); // up in the hall (6 m high), then down at full speed (6 m/s: 10 cm a step before)
            for (int t = 0; t < 30; t++) StepH(.05, 0, true, true);
            double fell = Layer(); bool held = upFree && !Riding.ColFine(hv, P.lp) && fell > .99 && fell < 1.05;
            Check(unstuck && held, $"a player stood through the floor plate is lifted out into the hall on boarding (feet {lifted - 1:+0.000;-0.000} m over the plates); floating down onto them at full speed stops on them ({fell - 1:+0.000;-0.000} m)");
            PlayerInventory.Hotbar[sel] = heldWas;
            // spun to 1 g, the player walks round the ring (its floor curving up ahead, at a slant to the vessel's x and y) as freely as
            // across it (along z, where the floor is straight)
            hv.Set(hx, 1, hz, 0); // (the block put on the floor ahead above)
            hv.AngVel = hv.DirToWorld(new V3(0, 0, 1)) * Math.Sqrt(9.81 / (hr.Rout - 1 - .9));
            double Ang() => Math.Atan2(P.lp.Y - hr.Cy, P.lp.X - hr.Cx);
            double Rad() => Math.Sqrt((P.lp.X - hr.Cx) * (P.lp.X - hr.Cx) + (P.lp.Y - hr.Cy) * (P.lp.Y - hr.Cy));
            // from 8 places round it (the floor at every slant to the vessel's x and y, the seam crossed too): 2 s each way along it
            var walks = new List<string>(); double worstWalk = 1e9, worstFeet = 0;
            for (int k8 = 0; k8 < 8; k8++)
                foreach (int way in new[] { 1, -1 })
                {
                    int cx8 = Vessel.RX + k8 * hr.N / 8; V3 feetL = hv.Point(cx8 + .5, 1.02, hz + .5); var (cax, _, _) = hv.CellAxes(cx8, 1, hz);
                    Riding.RingUp(hv, feetL, out V3 up8);
                    P.ride = null; P.space = true; P.lv = new V3(); P.p = hv.ToWorld(feetL); C.f = M.Nrm(hv.DirToWorld(cax * way + up8 * .2)); C.u = M.Nrm(hv.DirToWorld(up8 - cax * way * .2));
                    Riding.Board(hv, Vessels.PointVel(hv, P.p)); Camera.CamUpdate(0); for (int t = 0; t < 10; t++) StepH(.05);
                    double walkAng0 = Ang(); for (int t = 0; t < 40; t++) StepH(.05, 1);
                    double dAng = Ang() - walkAng0; if (dAng > Math.PI) dAng -= 2 * Math.PI; if (dAng < -Math.PI) dAng += 2 * Math.PI;
                    double went = Math.Abs(dAng) * Rad(); if (went < worstWalk) { worstWalk = went; worstFeet = Layer() - 1; } walks.Add($"{went:0.0}");
                }
            Riding.RingUp(hv, P.lp, out V3 upHere); C.f = M.Nrm(hv.DirToWorld(new V3(0, 0, 1) + upHere * .2)); C.u = hv.DirToWorld(upHere); Camera.CamUpdate(0);
            double z0w = P.lp.Z; for (int t = 0; t < 20; t++) StepH(.05, 1); double across = Math.Abs(P.lp.Z - z0w);
            Check(P.ride == hv && worstWalk > 2 * 4.3 * .8 && across > 1 * 4.3 * .6 && Math.Abs(worstFeet) < .05,
                  $"spun to 1 g the player walks round the ring from 8 places, each way, as freely as across it: in 2 s {string.Join(", ", walks)} m (4.3 m/s walking; the floor at every slant to the vessel's x and y, the seam crossed; feet {worstFeet:+0.000;-0.000} m over the floor plates), across it {across:0.0} m in 1 s{(P.ride == hv ? "" : " (GOT OFF)")}");
            // standing still at each of the 8 places, then walking across into the hall's side wall: the body stays put (the fall into the
            // floor once slid it along a slanted floor, building up to 55 m/s: the player slid back and frames slowed, 2026-12-09)
            double worstDrift = 0, worstLv = 0; var driftAt = "";
            for (int k8 = 0; k8 < 8; k8++)
            {
                int cx8 = Vessel.RX + k8 * hr.N / 8 + 3; V3 feetL = hv.Point(cx8 + .5, 1.02, hz + .5); Riding.RingUp(hv, feetL, out V3 up8);
                P.ride = null; P.space = true; P.lv = new V3(); P.p = hv.ToWorld(feetL); C.f = M.Nrm(hv.DirToWorld(new V3(0, 0, 1) + up8 * .2)); C.u = hv.DirToWorld(up8);
                Riding.Board(hv, Vessels.PointVel(hv, P.p)); Camera.CamUpdate(0); for (int t = 0; t < 10; t++) StepH(.05);
                double stand0 = Ang(); for (int t = 0; t < 60; t++) StepH(1 / 60.0);
                double still = Math.Abs(Ang() - stand0) * Rad(); worstLv = Math.Max(worstLv, P.lv.Len);
                for (int t = 0; t < 120; t++) StepH(1 / 60.0, 1); // 4.3 m/s for 2 s: at the wall (5 m away) after about 1.2 s
                double push0 = Ang(); for (int t = 0; t < 60; t++) StepH(1 / 60.0, 1);
                double pushed = Math.Abs(Ang() - push0) * Rad(); worstLv = Math.Max(worstLv, P.lv.Len);
                if (Math.Max(still, pushed) > worstDrift) { worstDrift = Math.Max(still, pushed); driftAt = $"place {k8}: {still:0.000} m standing, {pushed:0.000} m at the wall"; }
            }
            Check(P.ride == hv && worstDrift < .01 && worstLv < 1,
                  $"spun to 1 g, standing still for 1 s at 8 places round the ring and pushing into its side wall for 1 s, the body stays put (worst {driftAt}) and its speed stays small ({worstLv:0.00} m/s)");
            Vessels.Clear(); Entities.All.Clear(); P.ride = null; Riding.InRing = false;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            Vessels.Clear(); P.ride = null; P.space = false; Riding.InRing = false; P.on = onWas; P.fly = flyWas; P.core = coreWas; P.p = pWas; C.x = cx0; C.y = cy0; C.z = cz0; C.f = cf0; C.u = cu0;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
