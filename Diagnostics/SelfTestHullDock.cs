namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// A hull rocket docks at a ring station's spine (VESSELS.md section 20): both keep their grids for a reason (the hull's skin is a curved
    /// band, the spine holds the bearing's joint), so the spine comes into the rocket's grid and the joint goes with it. A 40 m ring built
    /// by its frame with its bearing and spine (the Docking Hatch at the vestibule's end); a 7 m Hull Frame rocket with a docking hatch on
    /// its flat nose top, turned against the station's grid. Docked: the joint's axis and point stay where they were in the world, the ring
    /// spins on, the station's air closes again through the bearing's passage; both hatches opened, the rocket's cabin is one room with
    /// the hall. Undocked: the spine (at the joint) keeps the bearing, the rocket its hull.
    /// </summary>
    static void HullDockTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on; P.on = false; bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        VesselPhysics.NoContacts = true; VesselPhysics.GravityOverride = q => q * (-gm / Math.Pow(q.Len, 3)); VesselPhysics.MuOverride = gm; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0;
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            int frame = Id("ring_frame"), stone = Id("stone"), hatch = Id("docking_hatch_3"), valve = Id("valve");
            int F(int block, string fs) { var ff = DEFS[block].State.Find("facing"); return ff == null ? 0 : (int)ff.With(0, Array.IndexOf(ff.Values, fs)); }
            var st = new Vessel { Name = "Station", Asleep = false, Sas = false }; st.Ey = M.Nrm(face); st.Ex = along; st.Ez = M.Cross(st.Ex, st.Ey); st.Pos = face;
            st.Set(0, 0, -1, stone); st.Set(0, 0, 0, frame, F(frame, "south"), new BlockEntity(default, frame, DEFS[frame].State)); Vessels.Add(st); Go(st, along * Math.Sqrt(gm / face.Len));
            var e = st.Entity(0, 0, 0); e.SetNum("radius", 40); e.SetNum("width", 9); e.SetNum("spokes", 2); e.SetNum("bearing", 1); e.SetNum("build", 1);
            for (int t = 0; t < 1000 && e.Num("build") > .5; t++) BEH[frame].OnTick(e, .1);
            var b = Bearings.All.FirstOrDefault(); if (b == null) { Check(false, "the station's bearing engaged"); return; }
            var ring = b.Ring; var spine = b.Spine; b.Hr = b.Ia * Math.Sqrt(9.81 / (ring.Ring.Rout - 1)); spine.Sas = true;
            ring.Set(Vessel.RX + 60, 0, 4, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            var hall = GasRooms.Form(ring.At(Vessel.RX + 60, 0, 4)); hall?.SetAir(1);
            for (int t = 0; t < 20; t++) { VesselPhysics.Tick(.1); GasRooms.Work(1000); }
            hall = GasRooms.Of(ring.At(Vessel.RX + 60, 0, 4)); bool hallOk0 = hall != null && !hall.Leaking;

            // ---- the rocket: a 7 m hull 6 long, a 7 m nose cut flat with a docking hatch on it, a deck at 8; air in its crew space
            var pa = VesselDocking.Ports(spine).First(q => q.Size == 3); V3 n = spine.DirToWorld(pa.N);
            var rk = new Vessel { Name = "Hull Rocket", Asleep = false, Sas = true }; rk.Ey = -n; rk.Ex = spine.DirToWorld(new V3(0, 1, 0)); rk.Ez = M.Cross(rk.Ex, rk.Ey); rk.Pos = spine.Pos;
            rk.Set(0, 0, 0, Id("hull_frame"), 0, new BlockEntity(default, Id("hull_frame"), DEFS[Id("hull_frame")].State)); rk.Set(1, 9, 1, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(rk); var fe = rk.Entity(0, 0, 0); var beh = (HullFrameBehavior)BEH[Id("hull_frame")];
            fe.SetNum("diameter", 7); fe.SetNum("length", 6); fe.SetNum("nose", 1); fe.SetNum("open_top", 2); fe.SetNum("level", 8); beh.UiSet(fe, "mark", HullFrameBehavior.Deck);
            beh.UiSet(fe, "build", 1); for (int t = 0; t < 100 && fe.Num("build") > .5; t++) beh.OnTick(fe, .1);
            var pl = HullFrameBehavior.PlanOf(fe); var pb = VesselDocking.Ports(rk).FirstOrDefault(q => q.Size == 3);
            Check(pl.Why == null && rk.Ring is { Hull: true, Tip: HullFrameBehavior.HatchTip } && pb != null && (rk.DirToWorld(pb.N) + n).Len < 1e-9 && rk.Get(0, 7 + 6, 0) == hatch,
                  $"a Hull Frame with TOP: DOCK HATCH: its nose cut flat {2 * HullFrameBehavior.HatchTip:0} m across, a cap and a 3 x 3 docking hatch on it facing up ({pl.Why ?? "built"}; {beh.UiText(fe, "top_text")})");
            if (pb == null) return;
            var cabin = GasRooms.Form(rk.At(1, 9, 1)); cabin?.SetAir(1);
            rk.Pos += pa.Face - pb.Face; Go(rk, StarVel(spine), StarSpin(spine));

            // ---- docked: the spine comes into the rocket's grid, the joint with it
            V3 P0 = b.Point, A0 = b.Axis; double spin0 = b.RingSpin; int spineN = spine.Count, rkN = rk.Count;
            // a tank's liquid on the spine (a lump: mass not in its blocks), as much again as the spine: docked, it comes along at once
            { V3 lc = spine.CoM; spine.SetLump(Vessel.CellKey(0, 1, 0), spine.Mass, lc, (lc.X * lc.X, lc.Y * lc.Y, lc.Z * lc.Z, lc.X * lc.Y, lc.X * lc.Z, lc.Y * lc.Z)); }
            V3 vel0 = StarVel(spine); double m0 = spine.Mass + rk.Mass, ringM = ring.Mass;
            var joined = VesselDocking.Dock(pa, pb, out string why); V3 pair = Turning.Seen(Bearings.Body(b).com, b.Vcom); // (all of it goes at one speed among the stars; over the ground each part at its own)
            Check(joined != null && Math.Abs(joined.Mass - m0) < 1e-6 * m0 && (StarVel(joined) - vel0).Len < 1e-3 && (pair - vel0).Len < 1e-3,
                  $"docked, the spine's tank liquid (a lump: {m0 / 2000:0} t) comes along at once: the joined mass {joined?.Mass / 1000:0} t of {m0 / 1000:0} t, its speed {((joined == null ? vel0 : StarVel(joined)) - vel0).Len:0.000} m/s off, the pair's {(pair - vel0).Len:0.000} m/s (it was shared over the mass without it: +28 % for the big station)");
            {   // the flight computer: the docked ship alone, and the two together
                var seam = joined?.Seams.FirstOrDefault(); bool shipSmaller = seam != null && seam.Cells.Count == joined.Cells().Count(c => seam.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z)));
                (int x, int y, int z)? at = null; if (seam != null) foreach (var c in joined.Cells()) if (seam.Cells.Contains(Vessel.CellKey(c.x, c.y, c.z))) { at = (c.x, c.y, c.z); break; }
                var part = joined == null ? null : FlightData.Make(joined, at, true); var rest = joined == null ? null : FlightData.Make(joined, null, false);
                Check(part != null && shipSmaller && part.ShipOnly && part.CanSplit && part.Blocks == seam.Cells.Count && part.Mass < rest.Mass && Math.Abs(rest.Mass - joined.Mass) < 1e-6 * joined.Mass,
                      $"the flight computer takes the docked side alone ({part?.Blocks} blocks, {part?.Mass / 1000:0.0} t) or the whole ({rest?.Mass / 1000:0.0} t, the vessel {joined?.Mass / 1000:0.0})");
            }
            double moved = (b.Point - P0).Len, turned = Math.Acos(Math.Clamp(M.Dot(b.Axis, A0), -1, 1));
            Check(joined == rk && b.Spine == rk && Bearings.Of(rk) == b && !Vessels.All.Contains(spine) && rk.Count == spineN + rkN && rk.Ring is { Hull: true } && moved < .05 && turned < 1e-9 && Math.Abs(b.RingSpin - spin0) < 1e-9,
                  $"docked ({why ?? "joined"}): the spine's {spineN} blocks came into the rocket's grid (the rocket keeps its hull), the bearing's spine is the rocket now; the joint's point {moved * 1000:0} mm from where it was, its axis {turned:0e0} rad off, the ring on at {Pilot.Rpm(b.RingSpin):0.00} rpm");
            for (int t = 0; t < 100; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
            var hall1 = GasRooms.Of(ring.At(Vessel.RX + 60, 2, 4)); var cab1 = GasRooms.Of(rk.At(1, 10, 1));
            Check(hallOk0 && hall1 != null && !hall1.Leaking && Math.Abs(hall1.Bar - 1) < .01 && cab1 != null && cab1 != hall1 && !cab1.Leaking,
                  $"the station's air closes again through the bearing's passage into its spine, now in the rocket's grid ({hall1?.CellCount} cells, {hall1?.Bar:0.000} bar{(hall1?.Leaking == true ? $", LEAKING {hall1.Holes}" : "")}); the rocket's cabin is its own room ({cab1?.CellCount} cells)");
            // a hole broken to space in the hall's wall on the still part (the room's valve is on the ring), then plugged: it says sealed again
            // at once (only a hole on the valve's vessel was looked at: the room leaked on till the game was loaded again)
            if (hall1?.Cells is { } hc)
            {
                (int x, int y, int z, int id, int st)? wall = null;
                foreach (var c in rk.Cells())
                {
                    if (!hc.Walls.Contains(rk.At(c.x, c.y, c.z)) || !Blocks.AIRT[c.id]) continue;
                    bool inside = false, outside = false;
                    for (int d = 0; d < 6; d++) { var nq = rk.At(c.x + DX[d], c.y + DY[d], c.z + DZ[d]); if (hc.List.Contains(nq)) inside = true; else if (nq.Id == 0) outside = true; }
                    if (inside && outside) { wall = (c.x, c.y, c.z, c.id, c.state); break; }
                }
                if (wall is { } wl)
                {
                    rk.Set(wl.x, wl.y, wl.z, 0); for (int t = 0; t < 20; t++) { GasRooms.Work(1000); BlockActions.Tick(.1); }
                    var leaking = GasRooms.Of(ring.At(Vessel.RX + 60, 2, 4)); bool leaked = leaking?.Leaking == true;
                    rk.Set(wl.x, wl.y, wl.z, wl.id, wl.st); for (int t = 0; t < 20; t++) { GasRooms.Work(1000); BlockActions.Tick(.1); }
                    var after = GasRooms.Of(ring.At(Vessel.RX + 60, 2, 4)); after?.SetAir(1); // (the air the hole let out put back for the checks after)
                    Check(leaked && after != null && !after.Leaking,
                          $"a hole broken in the hall's wall on the still part makes the hall leak ({leaked}), and plugged again it is sealed again at once ({(after == null ? "no room" : after.Leaking ? $"STILL LEAKING, {after.Holes} holes" : "sealed")}), though the room's valve is on the ring");
                }
                else Check(false, "a wall of the hall on the still part with space behind it, for the hole");
            }
            foreach (var c in rk.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.OpenNow(rk.At(c.x, c.y, c.z));
            for (int t = 0; t < 100; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
            var one = GasRooms.Of(ring.At(Vessel.RX + 60, 2, 4));
            Check(one != null && one.Contains(rk.At(1, 10, 1)) && !one.Leaking && Math.Abs(one.Bar - 1) < .02,
                  $"both docking hatches opened: the rocket's cabin and the ring's hall are one room ({one?.CellCount} cells, {one?.Bar:0.000} bar{(one?.Leaking == true ? $", LEAKING {one.Holes}" : "")})");

            // ---- undocked: the part at the joint keeps the bearing; the rocket its hull
            foreach (var c in rk.Cells().Where(q => q.id == hatch && DEFS[hatch].PartOf((uint)q.state) == 0).ToList()) HatchBehavior.CloseNow(rk.At(c.x, c.y, c.z));
            for (int t = 0; t < 60; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(1000); }
            int seamN = rk.Seams.FirstOrDefault()?.Cells.Count ?? 0; string rkName = rk.Name, stName = spine.Name; bool seamBearing = rk.Seams.FirstOrDefault()?.HadBearing == true;
            // a second port on the station, far from the hatch (a lander's): just undocked, the two must not dock again at once (the guard let
            // go as soon as any pair of ports was a metre apart: the pair just undocked docked again the next moment)
            {
                int port1 = Id("docking_hatch_1"); var seamC = rk.Seams.First().Cells; var rkCell = rk.Cells().First(q => !seamC.Contains(Vessel.CellKey(q.x, q.y, q.z)));
                var free = rk.Cells().Where(q => seamC.Contains(Vessel.CellKey(q.x, q.y, q.z)) && rk.Get(q.x + 1, q.y, q.z) == 0 && rk.Get(q.x + 2, q.y, q.z) == 0)
                    .OrderByDescending(q => Math.Abs(q.x - rkCell.x) + Math.Abs(q.y - rkCell.y) + Math.Abs(q.z - rkCell.z)).Select(q => (q.x + 1, q.y, q.z)).First(); // (the station's cell farthest from the rocket)
                rk.Set(free.Item1, free.Item2, free.Item3, port1, F(port1, "east")); spineN++; // (the station's)
            }
            int off = VesselDocking.Undock(rk);
            var sp2 = b.Spine; var rk2 = Vessels.All.FirstOrDefault(q => q != ring && q != sp2);
            int nAfter = Vessels.All.Count; for (int t = 0; t < 300; t++) VesselPhysics.Tick(.1);
            Check(Vessels.All.Count == nAfter && rk2 != null && Vessels.All.Contains(rk2) && rk2.Count == rkN,
                  $"30 s after undocking the two are still apart ({Vessels.All.Count} vessels, {nAfter} after undocking), though the station has another port far from the hatch");
            Check(off == 1 && Bearings.All.Contains(b) && sp2.Ring == null && sp2.Count == spineN && rk2 != null && rk2.Ring is { Hull: true } && rk2.Count == rkN && seamN == Math.Min(spineN - 1, rkN) && sp2.Seams.Count == 0 && sp2.Name == stName && rk2.Name == rkName && seamBearing,
                  $"undocked ({off} off{(VesselDocking.UndockRefused is string ur ? ": " + ur : "")}): the station's part ({sp2.Count} blocks, no band) keeps the bearing, the rocket ({rk2?.Count} blocks) its hull");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas; Entities.DropsOn = dropsWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
        // undocking parts the two along the docking's seam only (Vessel.Seams): a station's own hull that goes on across the docking plane
        // beside the hatch is not cut (a Starship docked deep in a station's tube took the station's drive with it when it undocked)
        {
            var v = new Vessel { Name = "Seam" }; int rock = Id("stone");
            for (int x = 0; x <= 4; x++) { v.Set(x, 0, 0, rock); v.Set(x, 0, 1, rock); }
            var seam = new HashSet<long> { Vessel.CellKey(0, 0, 1), Vessel.CellKey(1, 0, 1), Vessel.CellKey(2, 0, 1) }; // (x 3, 4 across: the station's own)
            var plate = new List<(int x, int y, int z)> { (0, 0, 0) };
            var with = VesselDocking.Contact(v, plate, new V3(0, 0, 1), seam).OrderBy(c => c.x).ToList(); var without = VesselDocking.Contact(v, plate, new V3(0, 0, 1));
            Check(with.Count == 2 && with[0].x == 1 && with[1].x == 2 && without.Count == 4,
                  $"undocking cuts hull against hull only where the other vessel's blocks are across the docking plane ({with.Count} cells; without the docking's seam all {without.Count}, the station's own hull too)");
        }
    }
}
