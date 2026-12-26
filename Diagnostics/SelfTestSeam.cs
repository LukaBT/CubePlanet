namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The seam between straight cells and a ring's band (VESSELS.md section 18, step 2): a radius-60 ring (6 layers, 5 wide, hollow: floor,
    /// ceiling and side walls) with a hub on its axis and a spoke out along +x to the band's inner face. Cells across the seam are
    /// neighbours: a spoke block placed against the ring's inner face holds on; a click on the ring's inner face from the spoke puts a
    /// straight block there; straight blocks stay out of the band; broken across, the spoke falls away from the ring (the hub part is no
    /// ring); a hollow spoke opened into the ring's hall is one airtight room with it.
    /// </summary>
    static void SeamTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on; P.on = false;
        VesselPhysics.NoContacts = true; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        try
        {
            int stone = Id("stone"), RX = Vessel.RX;
            Vessel Make(bool hall)
            {
                Vessels.Clear();
                var rb = new RingBand(60, 6, 5); var v = new Vessel { Name = "Seam", Asleep = false, Sas = false, Ring = rb };
                v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
                for (int i = 0; i < rb.N; i++) for (int k = 0; k < rb.W; k++) for (int j = 0; j < rb.T; j++)
                            if (j == 0 || j == rb.T - 1 || (hall && (k == 0 || k == rb.W - 1))) v.Set(RX + i, j, k, stone);
                for (int x = -2; x <= 1; x++) for (int y = -2; y <= 1; y++) for (int z = 0; z < 5; z++) v.Set(x, y, z, stone); // the hub on the axis
                Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
                return v;
            }
            var v = Make(false); var r = v.Ring; int rin = (int)r.Rin; // 54: the band's inner face

            // ---- across the seam: the ring cell on the inner face at the +x axis and the straight cell just inside it are each other's neighbours
            var (sx, sy, sz) = v.Next(RX, r.T - 1, 2, 2, out int back1); // +y of a ring cell: toward the axis
            var (rx, ry, rz) = v.Next(rin - 1, 0, 2, 0, out int back2);    // +x of the straight cell there
            Check((sx, sy, sz) == (rin - 1, 0, 2) && back1 == 0 && (rx, ry, rz) == (RX, r.T - 1, 2) && back2 == 2,
                  $"across the seam the ring's innermost cell at the +x axis and the straight cell inside it are neighbours: its face toward the axis meets that cell's +x face ({sx},{sy},{sz} face {back1}; ring cell {rx - RX},{ry},{rz} face {back2})");

            // ---- placing: a straight block against the ring's inner face holds on there (it touches the ring across the seam); the band
            // itself takes no straight block; a click on the inner face from inside puts a straight block in the cell there
            V3 look = v.DirToWorld(new V3(1, 0, 0));
            bool onRing = VesselEditing.Place(v, rin - 1, 0, 2, stone, look, out string why1) && v.Get(rin - 1, 0, 2) == stone;
            bool notInBand = !VesselEditing.Place(v, rin, 0, 2, stone, look, out string why2) && why2.Contains("band");
            V3 eye = v.ToWorld(rin - 3.5, -.5, 2.5), aim = M.Nrm(v.ToWorld(new V3(r.Cx + r.Rin, r.Cy - .5, 2.5)) - eye); // at the inner face just below the axis
            var hit = Vessels.Raycast(eye, aim, 6);
            bool clicked = hit != null && v.InRing(hit.X) && hit.Y == r.T - 1 && VesselEditing.Target(v, hit.X, hit.Y, hit.Z, hit.Point, aim, out int tx, out int ty, out int tz, out _, out var step)
                           && !v.InRing(tx) && (tx, ty, tz) == (rin - 1, -1, 2) && step == (-1, 0, 0) && VesselEditing.Place(v, tx, ty, tz, stone, aim, out _);
            Check(onRing && notInBand && clicked, $"a straight block against the ring's inner face holds on (it touches the ring across the seam){(onRing ? "" : ": " + why1)}; the band takes none (\"{why2}\"); clicked from inside, the ring's inner face takes a straight block in the cell there");

            // ---- holding together: a spoke from the hub to the ring is one vessel with it; broken across, the spoke's two pieces go with the
            // hub and with the ring, and the hub's part is no ring any more
            v = Make(true); // with its side walls: its floor and ceiling one piece
            for (int x = 2; x < rin; x++) for (int y = -1; y <= 0; y++) for (int z = 1; z <= 3; z++) v.Set(x, y, z, stone);
            VesselEditing.Break(v, RX + 100, 0, 2); int afterFar = Vessels.All.Count;
            VesselEditing.Break(v, 0, 0, 0); int afterHub = Vessels.All.Count; // a hub block: the hub holds together around it
            for (int y = -1; y <= 0; y++) for (int z = 1; z <= 3; z++) VesselEditing.Break(Vessels.All.First(q => q.Get(30, y, z) != 0), 30, y, z);
            var ringPart = Vessels.All.FirstOrDefault(q => q.RingCount > 0); var hubPart = Vessels.All.FirstOrDefault(q => q.Get(0, 1, 0) != 0);
            bool split = Vessels.All.Count == 2 && ringPart != null && hubPart != null && ringPart != hubPart && hubPart.Ring == null
                         && ringPart.Get(rin - 1, 0, 2) != 0 && hubPart.Get(29, 0, 2) != 0 && ringPart.Get(31, 0, 2) != 0;
            Check(afterFar == 1 && afterHub == 1 && split,
                  $"a spoke from the hub to the ring holds together with it (one vessel after a ring block and a hub block broke: {afterFar}, {afterHub}); cut across, the spoke's outer piece stays with the ring and the inner one goes with the hub, no ring any more ({Vessels.All.Count} vessels)");

            // ---- air: the ring's hall (floor, ceiling, side walls) is a closed room; a hollow spoke opened into it through its ceiling is
            // one room with it, closed too
            v = Make(true);
            var hallStart = BlockPos.InVessel(v.Id, RX + 50, 2, 2); var hall = GasRooms.Flood(hallStart); int hallCells = hall.List.Count;
            const int x0 = 40;
            for (int x = x0; x < rin; x++)
                for (int y = -1; y <= 1; y++) for (int z = 1; z <= 3; z++)
                        if (x == x0 || y != 0 || z != 2) v.Set(x, y, z, stone); // walls round the column (x, 0, 2), a cap at x0
            var tube = GasRooms.Flood(BlockPos.InVessel(v.Id, x0 + 5, 0, 2)); bool tubeShut = tube.State == 0 && tube.List.Count == rin - 1 - x0;
            v.Set(RX, r.T - 1, 2, 0); // the ceiling cell the tube ends on, opened
            var both = GasRooms.Flood(hallStart);
            Check(hall.State == 0 && hallCells == r.N * (r.T - 2) * (r.W - 2) && tubeShut && both.State == 0 && both.List.Count == hallCells + 1 + (rin - 1 - x0),
                  $"the ring's hall is a closed room ({hallCells} cells), the spoke's tube another ({tube.List.Count}); opened into each other through the ring's inner face they are one closed room ({both.List.Count} cells)");

            // ---- a cable in the ring's innermost cell and one in the spoke's end join across the seam: the ring's arm points at the axis
            // (its cell's up), the spoke's out along it (+x, east)
            v = Make(false); int cable = Id("aluminium_cable");
            v.Set(RX, r.T - 1, 2, 0);
            bool c1 = VesselEditing.Place(v, RX, r.T - 1, 2, cable, look, out string whyC1), c2 = VesselEditing.Place(v, rin - 1, 0, 2, cable, look, out string whyC2);
            bool Arm(int x, int y, int z, string dir) => DEFS[cable].State.Find(dir) is { } fd && fd.Index((uint)v.StateAt(x, y, z)) == 1;
            Check(c1 && c2 && Arm(RX, r.T - 1, 2, "up") && Arm(rin - 1, 0, 2, "east"),
                  $"a cable in the ring's innermost cell and one at the spoke's end join across the seam (the ring's arm toward the axis, the spoke's along it){(c1 && c2 ? "" : ": " + whyC1 + whyC2)}");

            // ---- step 3: a decoupler at the spoke's end facing the ring (+x, east) cuts the seam: fired, the hub and spoke let go of the ring
            v = Make(true);
            for (int x = 2; x < rin; x++) for (int y = -1; y <= 0; y++) for (int z = 1; z <= 3; z++) v.Set(x, y, z, stone);
            int dec = Id("decoupler"); var df = DEFS[dec].State.Find("facing");
            v.Set(rin - 1, 0, 2, dec, (int)df.With(0, Array.IndexOf(df.Values, "east"))); v.Set(rin - 1, -1, 2, dec, (int)df.With(0, Array.IndexOf(df.Values, "east")));
            for (int z = 1; z <= 3; z += 2) for (int y = -1; y <= 0; y++) v.Set(rin - 1, y, z, 0); // only the two decouplers hold the spoke to the ring
            var (rcx, rcy, rcz) = v.Next(rin - 1, 0, 2, 0);
            bool cuts = VesselPhysics.Cut(v, rin - 1, 0, 2, rcx, rcy, rcz);
            var fired = VesselPhysics.Get(v).Decouplers; var partsD = VesselSplit.Split(v, fired);
            bool letGo = fired.Count == 2 && partsD.Count == 2 && partsD.Count(q => q.RingCount > 0) == 1 && partsD.Single(q => q.RingCount == 0).Get(0, 0, 0) != 0
                         && partsD.Single(q => q.RingCount == 0).Ring == null;
            // on the curved band a docking hatch is a hatch: no ship docks there (it would have to bend with it)
            int port = Id("docking_hatch_1"); var ringD = partsD.First(q => q.RingCount > 0); int before = VesselDocking.Ports(ringD).Count(); bool put = VesselEditing.Place(ringD, RX + 50, 1, 2, port, look, out string whyPort); bool noPort = VesselDocking.Ports(ringD).Count() == before;
            Check(cuts && letGo && noPort, $"a decoupler at the spoke's end facing the ring cuts the seam: fired, hub and spoke ({partsD.FirstOrDefault(q => q.RingCount == 0)?.Count} cells) let go of the ring; a docking hatch on the band is no port to dock at ({(put ? "it is only a hatch" : whyPort)})");

            // ---- step 3: an item let go in the spinning ring's hall halfway between its axes (45 degrees round) falls onto the curved floor
            // and lies there with its up toward the axis, not one of the vessel's axes
            v = Make(true); Entities.DropsOn = true; double w = Math.Sqrt(9.81 / (r.Rout - 1)); v.AngVel = v.DirToWorld(new V3(0, 0, w));
            int i45 = r.N / 8; V3 dropL = v.Point(RX + i45 + .5, 3.5, 2.5);
            var item = Entities.DropItem(new ItemStack(GameAssets.ItemReg.Id("stone"), 1), v.ToWorld(dropL), Vessels.PointVel(v, v.ToWorld(dropL)), 10);
            EntityRiding.Board(item, v); item.LPos = dropL; item.PrevL = dropL; item.LVel = new V3(); EntityRiding.Sync(item);
            for (int t = 0; t < 800 && !(item.OnGround && item.LVel.Len < .05); t++) { VesselPhysics.Tick(.005); EntityRiding.Step(item, .005); }
            V3 inward = M.Nrm(new V3(r.Cx - item.LPos.X, r.Cy - item.LPos.Y, 0)), upI = EntityRiding.LocalUp(item);
            double rhoI = Math.Sqrt((item.LPos.X - r.Cx) * (item.LPos.X - r.Cx) + (item.LPos.Y - r.Cy) * (item.LPos.Y - r.Cy));
            Check(item.Ride == v && item.OnGround && M.Dot(upI, inward) > .9999 && Math.Abs(rhoI - (r.Rout - 1)) < .03,
                  $"an item let go in the spinning ring's hall 45 degrees round lands on the curved floor ({rhoI - (r.Rout - 1):+0.000;-0.000} m) with its up toward the axis ({Math.Acos(Math.Min(1, M.Dot(upI, inward))) * 180 / Math.PI:0.0} degrees off)");
            item.Removed = true; item.Ride = null; Entities.All.Remove(item); Entities.DropsOn = false;

            // ---- the --demoring hall with its glass hub and spoke: nothing of the ceiling is left across the spoke's shaft (its cells are
            // 0.87 m wide there, the spoke's 1 m: every one overlapping the shaft is open), and the hall, the opening, the spoke and the hub
            // are one airtight room (the plates beside the opening would let air past them into the rest of their cells: glass there)
            Vessels.Clear();
            // built as the demo's, small enough for one room (GasRoom.MaxCells: the 60 m hall alone is 20,358 cells)
            var dv = DemoWorld.BuildRing(30, 7); var dr = dv.Ring; dv.Ey = M.Nrm(face); dv.Ex = along; dv.Ez = M.Cross(dv.Ex, dv.Ey); dv.Pos = face; Vessels.Add(dv);
            int dcz = dr.W / 2, drin = (int)Math.Round(dr.Rin), blocking = 0;
            for (double sxx = -.98; sxx < 1; sxx += .07) for (double szz = dcz - .98; szz < dcz + 2; szz += .07) // the shaft's cross-section (x -1..1, z cz-1..cz+2), just past its end
                    if (dv.RingCellAt(new V3(sxx, -drin - .01, szz), out int bx, out int by, out int bz, out _) && dv.Get(bx, by, bz) != 0) blocking++;
            var room = GasRooms.Flood(BlockPos.InVessel(dv.Id, Vessel.RX + 50, 2, dcz)); var shaft = BlockPos.InVessel(dv.Id, 0, -drin / 2, dcz);
            Check(blocking == 0 && room.State == 0 && room.List.Contains(shaft) && room.List.Contains(BlockPos.InVessel(dv.Id, 0, 0, dcz)),
                  $"the demo's spoke opens into the hall with no ceiling across its shaft ({blocking} points blocked); hall, spoke and hub are one airtight room ({(room.State == 0 ? "closed" : "OPEN")}, {room.List.Count} cells)");

            // ---- a vessel's room has no small limit (the vessel bounds it): the 60 m demo hall (20,747 cells, more than a planet room's
            // 20,000) forms behind a valve in its floor and holds air; an edit away from it fills nothing again, a block put in it does
            // (one cell less), and a ceiling plate broken opens it
            Vessels.Clear(); GasRooms.Reset();
            var bv = DemoWorld.BuildRing(60, 11); var br = bv.Ring; bv.Ey = M.Nrm(face); bv.Ex = along; bv.Ez = M.Cross(bv.Ex, bv.Ey); bv.Pos = face; Vessels.Add(bv);
            int bcz = br.W / 2, valveId = Id("valve"); bv.Set(RX + 100, 0, bcz, valveId); var valve = BlockPos.InVessel(bv.Id, RX + 100, 0, bcz);
            var big = GasRooms.Form(valve); big?.SetAir(1); // (its reinforced glass holds 3 bar; plain glass, 0.3, would blow out)
            int cells0 = big?.CellCount ?? 0; bool holds = big != null && cells0 > 20000 && !big.Leaking && GasRooms.Of(BlockPos.InVessel(bv.Id, RX + 300, 3, bcz)) == big && Math.Abs(big.Bar - 1) < 1e-6 && Math.Abs(big.WeakRating - 1.5) < 1e-9; // the weakest: its aluminium plates
            bv.Set(0, 40, 0, stone); GasRooms.Tick(1.01); bool ignored = GasRooms.Jobs == 0; // far from the room and its walls
            // settled where they are, the next frame (GasRooms.Work): a block put in it is one cell less, one broken one more, a ceiling
            // plate broken and it leaks; no fill of the whole room
            int fb0 = GasRooms.LocalFellBack;
            bv.Set(RX + 200, 3, bcz, stone); GasRooms.Work(0); bool lessOne = GasRooms.Jobs == 0 && big.CellCount == cells0 - 1 && !big.Leaking;
            bv.Set(RX + 200, 3, bcz, 0); GasRooms.Work(0); bool back = GasRooms.Jobs == 0 && big.CellCount == cells0 && !big.Leaking;
            bool refilling = GasRooms.LocalFellBack == fb0; // (none fell back to the whole fill)
            bv.Set(RX + 250, br.T - 1, 1, 0); GasRooms.Work(0); // a ceiling plate gone
            Check(holds && ignored && refilling && lessOne && back && big.Leaking,
                  $"a valve in the 60 m demo hall's floor forms one room of {cells0} cells (over a planet room's 20,000) holding 1 bar (its weakest walls the plates, 1.5 bar: the reinforced glass holds 3); an edit away from it fills nothing again; the next frame a block put in it is one cell less, broken one more, and a ceiling plate broken makes it leak ({big?.Leaking}), without filling the whole room again");
            // ---- reinforced glass (glass with a steel wire mesh, from the assembler: 2 glass and a steel rod) holds 3 bar, plain glass 0.3
            int rglass = Id("reinforced_glass"); var rgRec = UI.RecipeMatches(Id("assembler"), "reinforced glass");
            Check(rglass > 0 && Math.Abs(GasRooms.Rating(rglass) - 3) < 1e-9 && Math.Abs(GasRooms.Rating(Id("glass")) - .3) < 1e-9 && AIRT[rglass] && rgRec.Count == 1,
                  $"reinforced glass holds {GasRooms.Rating(rglass):0.0} bar (glass {GasRooms.Rating(Id("glass")):0.0}), is airtight, and the assembler makes it ({rgRec.Count} recipe)");

            // ---- plugging is as quick: the plate put back, the room is closed the next frame (the air it kept still in it); two plates
            // broken, one put back: it still leaks through the other, through one hole; the other put back, closed
            int plateB = DemoWorld.Plate(), down = DemoWorld.PlateFacing(plateB, "down"); int fbP = GasRooms.LocalFellBack;
            double barLeak = big.Bar; bv.Set(RX + 250, br.T - 1, 1, plateB, down); GasRooms.Work(0);
            bool shut = !big.Leaking && big.CellCount == cells0 && big.HoleCells == null && Math.Abs(big.Bar - barLeak) < 1e-9;
            bv.Set(RX + 260, br.T - 1, 1, 0); bv.Set(RX + 270, br.T - 1, 9, 0); GasRooms.Work(0); bool two = big.Leaking && big.Holes == 2;
            bv.Set(RX + 260, br.T - 1, 1, plateB, down); GasRooms.Work(0); bool one = big.Leaking && big.Holes == 1;
            bv.Set(RX + 270, br.T - 1, 9, plateB, down); GasRooms.Work(0); bool none = !big.Leaking && big.CellCount == cells0;
            Check(shut && two && one && none && GasRooms.LocalFellBack == fbP,
                  $"a broken ceiling plate put back closes the hall's room the next frame, its air kept; two broken, it leaks through {(two ? 2 : 0)} holes, one put back through {(one ? 1 : 0)}, both back closed; none of it filled the whole room again");
            GasRooms.Reset();

            // ---- a block that cuts a room in two can't be settled where it is: a corridor one cell wide (5 cells) with the valve at one
            // end, a block put in its middle: the whole fill finds the room on the valve's side (2 cells); broken, the room is 5 again
            Vessels.Clear();
            var cv = new Vessel { Name = "Corridor", Asleep = false, Sas = false }; cv.Ey = M.Nrm(face); cv.Ex = along; cv.Ez = M.Cross(cv.Ex, cv.Ey); cv.Pos = face;
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 2; y++) for (int z = 0; z <= 2; z++) if (!(y == 1 && z == 1 && x >= 1 && x <= 5)) cv.Set(x, y, z, stone);
            cv.Set(0, 1, 1, valveId); Vessels.Add(cv);
            var cr = GasRooms.Form(BlockPos.InVessel(cv.Id, 0, 1, 1)); int fb1 = GasRooms.LocalFellBack, n5 = cr?.CellCount ?? 0;
            cv.Set(3, 1, 1, stone); GasRooms.Work(1000); bool fellBack = GasRooms.LocalFellBack == fb1 + 1 && cr.CellCount == 2 && !cr.Leaking;
            cv.Set(3, 1, 1, 0); GasRooms.Work(1000); bool whole = cr.CellCount == 5 && !cr.Leaking;
            Check(n5 == 5 && fellBack && whole, $"a block cutting a one-cell corridor in two is left to the whole fill: the room is the valve's side ({cr?.CellCount} cells after it was broken again, 2 with it)");
            // the corridor's far end wall broken: it leaks; a block put one cell further out shuts that pocket off: it is the room's now, closed
            cv.Set(6, 1, 1, 0); GasRooms.Work(0); bool leaks = cr.Leaking;
            cv.Set(7, 1, 1, stone); GasRooms.Work(0);
            Check(leaks && !cr.Leaking && cr.CellCount == 6, $"the corridor's end wall broken, it leaks; shut off one cell further out, the pocket joins and it is closed the next frame ({cr.CellCount} cells)");
            GasRooms.Reset();

            // ---- cables across the seam: in the --demoring hall (radius 60, its spoke 2 x 3 inside) a battery in the spoke, a cableId in its last
            // cell, a cable in the ring cell past it and a battery beyond: each of the six columns one network, the cables' arms joined both
            // ways (the grids' cells are not the same size, so a ring cell's step may land on another spoke cell than the oneNet stepping here)
            {
                var hv = DemoWorld.BuildRing(60, 11); var hr = hv.Ring; hv.Ey = M.Nrm(face); hv.Ex = along; hv.Ez = M.Cross(hv.Ex, hv.Ey); hv.Pos = face; Vessels.Add(hv);
                int cableId = Id("copper_cable"), battery = Id("battery"), hcz = hr.W / 2, hrin = (int)Math.Round(hr.Rin);
                var cdef = DEFS[cableId]; var fUp = cdef.State.Find("up"); var fDown = cdef.State.Find("down");
                var cols = new List<string>(); int good = 0;
                foreach (int cx in new[] { -1, 0 })
                    for (int czz = hcz - 1; czz <= hcz + 1; czz++)
                    {
                        var sc = (x: cx, y: -hrin, z: czz); var (rx2, ry2, rz2) = hv.Next(sc.x, sc.y, sc.z, 3); // the spoke's last cell, the ring cell past its -y face
                        var (bx, by, bz) = hv.Next(rx2, ry2, rz2, 3); // and oneNet further out, in the ring
                        hv.Set(sc.x, sc.y + 1, sc.z, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
                        hv.Set(bx, by, bz, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
                        hv.Set(sc.x, sc.y, sc.z, cableId); hv.Set(rx2, ry2, rz2, cableId);
                        var ps = hv.At(sc.x, sc.y, sc.z); var pr = hv.At(rx2, ry2, rz2); BEH[cableId].OnPlace(ps, cableId); BEH[cableId].OnPlace(pr, cableId);
                        bool armS = fDown != null && fDown.Value((uint)ps.State) == 1, armR = fUp != null && fUp.Value((uint)pr.State) == 1;
                        EnergyNet.Changed(); EnergyNet.Tick(.05);
                        var na = EnergyNet.NetOf.GetValueOrDefault(hv.At(sc.x, sc.y + 1, sc.z).Key); var nb = EnergyNet.NetOf.GetValueOrDefault(hv.At(bx, by, bz).Key);
                        bool oneNet = na != null && na == nb; if (oneNet && armS && armR) good++;
                        cols.Add($"{cx},{czz}: {(oneNet ? "one net" : "TWO NETS")}{(armS && armR ? "" : $" (arms {(armS ? "" : "spoke cable not down ")}{(armR ? "" : "ring cable not up")})")}");
                        foreach (var c in new[] { (sc.x, sc.y + 1, sc.z), (bx, by, bz), (sc.x, sc.y, sc.z), (rx2, ry2, rz2) }) hv.Set(c.Item1, c.Item2, c.Item3, 0);
                    }
                EnergyNet.Changed(); EnergyNet.Tick(.05);
                Check(good == 6, $"a cable run across the seam between the spoke and the ring joins: battery, cable in the spoke, cable in the ring, battery, in each of the spoke's 6 columns one network with the cables' arms joined ({string.Join("; ", cols)})");
                // at the spoke's edges the steps are lopsided (the ring's cells are narrower): a ring cell's step toward the axis lands on a spoke
                // cell whose own step lands on the next ring cell, or the other way round. Each such pair, cabled, joins both ways too
                var pairs = new List<((int x, int y, int z) s, (int x, int y, int z) r)>();
                for (int i = 0; i < hr.N; i++) for (int z = 0; z < hr.W; z++)
                    {
                        var rc = (x: Vessel.RX + i, y: hr.T - 1, z); var sc2 = hv.Next(rc.x, rc.y, rc.z, 2);
                        if (!hv.InRing(sc2.x) && sc2.y < 0 && Math.Abs(sc2.x) < 6 && hv.Next(sc2.x, sc2.y, sc2.z, 3) != rc) pairs.Add((sc2, rc));
                    }
                for (int x = -5; x <= 5; x++) for (int z = 0; z < hr.W; z++)
                    {
                        var sc2 = (x, y: -hrin, z); var rc = hv.Next(x, -hrin, z, 3);
                        if (hv.InRing(rc.x) && hv.Next(rc.x, rc.y, rc.z, 2) != sc2 && !pairs.Contains((sc2, rc))) pairs.Add((sc2, rc));
                    }
                int joined = 0; var bad = new List<string>(); var tl = new List<(BlockPos n, int face)>();
                foreach (var (sc2, rc) in pairs)
                {
                    var (bx, by, bz) = hv.Next(rc.x, rc.y, rc.z, 3);
                    hv.Set(sc2.x, sc2.y + 1, sc2.z, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
                    hv.Set(bx, by, bz, battery, 0, new BlockEntity(default, battery, DEFS[battery].State));
                    hv.Set(sc2.x, sc2.y, sc2.z, cableId); hv.Set(rc.x, rc.y, rc.z, cableId);
                    var ps = hv.At(sc2.x, sc2.y, sc2.z); var pr = hv.At(rc.x, rc.y, rc.z); BEH[cableId].OnPlace(ps, cableId); BEH[cableId].OnPlace(pr, cableId);
                    bool armS = fDown.Value((uint)ps.State) == 1, armR = fUp.Value((uint)pr.State) == 1;
                    ps.Touching(tl); bool sSees = tl.Exists(t => t.n.Equals(pr)); pr.Touching(tl); bool rSees = tl.Exists(t => t.n.Equals(ps));
                    EnergyNet.Changed(); EnergyNet.Tick(.05);
                    var na = EnergyNet.NetOf.GetValueOrDefault(hv.At(sc2.x, sc2.y + 1, sc2.z).Key); var nb = EnergyNet.NetOf.GetValueOrDefault(hv.At(bx, by, bz).Key);
                    if (na != null && na == nb && armS && armR && sSees && rSees) joined++;
                    else bad.Add($"spoke {sc2.x},{sc2.y},{sc2.z} / ring {rc.x - Vessel.RX},{rc.y},{rc.z}: {(na != null && na == nb ? "" : "two nets ")}{(armS ? "" : "no down arm ")}{(armR ? "" : "no up arm ")}{(sSees && rSees ? "" : "not touching both ways")}");
                    foreach (var c in new[] { (sc2.x, sc2.y + 1, sc2.z), (bx, by, bz), (sc2.x, sc2.y, sc2.z), (rc.x, rc.y, rc.z) }) hv.Set(c.Item1, c.Item2, c.Item3, 0);
                }
                EnergyNet.Changed(); EnergyNet.Tick(.05);
                Check(pairs.Count > 0 && joined == pairs.Count,
                      $"at the spoke's edges, where a ring cell's step and the spoke cell's step don't land on each other (the ring's cells are narrower), a cable through each such pair joins both ways: {joined} of {pairs.Count} pairs one network, both arms out, each touching the other{(bad.Count > 0 ? ": " + string.Join("; ", bad.Take(6)) : "")}");
            }
        }
        finally
        {
            Vessels.Clear(); Entities.DropsOn = dropsWas; P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
