namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 24: a vessel's water in levels (eighths of a cell). On a ring spinning at 1 g, between walls: a bucket poured on the
    // floor spreads into a thin sheet; a column of water 4 m high collapses and runs out along the floor until it is level; not a level is
    // lost or made, and the ring's mass goes with the water (125 kg a level); scooping takes levels out; held cold it freezes into ice as
    // high as it was, warmed it melts into as many levels; a block placed into it pushes the water out.
    static void VesselWaterLevelsTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on; VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            const int T = 14, Wd = 5; var rb = new RingBand(60, T, Wd); int N = rb.N, RX = Vessel.RX, W = Blocks.Water;
            var v = new Vessel { Name = "Water Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall");
            // a sealed tube (floor, walls, ceiling at layer 7) with air in it: the water's room (in a vacuum it would boil)
            for (int i = 0; i < N; i++) for (int k = 0; k < Wd; k++) for (int y = 0; y <= 7; y++) if (y == 0 || y == 7 || k == 0 || k == Wd - 1) v.Set(RX + i, y, k, wall);
            // two dams across the channel (5 high, the air over them): a stretch 40 cells long (cells 10..49) for the column, the rest for the bucket
            for (int y = 1; y <= 5; y++) for (int k = 1; k < Wd - 1; k++) { v.Set(RX + 9, y, k, wall); v.Set(RX + 50, y, k, wall); }
            int valve = Id("valve"); v.Set(RX + 200, 7, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 59.5);
            var room = GasRooms.Form(v.At(RX + 200, 7, 2)); room?.SetAir(1.013);
            if (room == null || room.Leaking) { Check(false, "the water ring's tube is a sealed room"); return; }
            void Run(double secs) { for (double t = 0; t < secs; t += .05) { VesselPhysics.Tick(.05); BlockActions.Tick(.05); } }
            (int cells, int levels, int most) Water(int i0, int i1)
            {
                int c = 0, l = 0, m = 0;
                for (int i = i0; i <= i1; i++) for (int y = 1; y <= 6; y++) for (int k = 1; k < Wd - 1; k++) { int lv = VesselWater.Level(v, RX + i, y, k); if (lv > 0) { c++; l += lv; m = Math.Max(m, lv); } }
                return (c, l, m);
            }
            double m0 = v.Mass;
            // a bucket (8 levels) poured on the floor at cell 100
            int put = VesselWater.Pour(v, RX + 100, 1, 2, 8, VesselWater.DownAt(v, RX + 100, 1, 2) ^ 1);
            Run(10);
            var (bc, bl, bm) = Water(60, 140);
            Check(put == 8 && bl == 8 && bc >= 4 && bm <= 2,
                  $"a bucket of water (8 levels) poured on a spinning ring's floor spreads out: {bc} cells, at most {bm} levels deep ({bm / 8.0:0.000} m), {bl} levels in all");
            // a column of water 3 x 4 high (cells 10..12, all across): 36 full cells, it collapses and runs out along the 40 m channel
            for (int i = 10; i <= 12; i++) for (int y = 1; y <= 4; y++) for (int k = 1; k < Wd - 1; k++) v.Set(RX + i, y, k, W);
            double m1 = v.Mass; Run(60);
            var (cc, cl, cm) = Water(10, 49);
            int high = 0; for (int i = 10; i <= 49; i++) for (int k = 1; k < Wd - 1; k++) if (VesselWater.Level(v, RX + i, 2, k) > 0) high++;
            int lo = 9, hi = 0; for (int i = 10; i <= 49; i++) for (int k = 1; k < Wd - 1; k++) { int lv = VesselWater.Level(v, RX + i, 1, k); lo = Math.Min(lo, lv); hi = Math.Max(hi, lv); }
            Check(cl == 36 * 8 && high == 0 && hi - lo <= 1 && Math.Abs(v.Mass - m1) < 1e-6 * m1 && Math.Abs(m1 - m0 - (8 + 36 * 8) * 125) < 1,
                  $"a column of water 4 m high collapses and runs out along a 40 m channel until level: {cl / 8.0:0.0} cells of water ({36} before) in {cc} cells, none over the first layer, from {lo} to {hi} levels deep; the ring's mass went up by {(m1 - m0) / 1000:0.000} t with the water and stays as it flows");
            // scooped: a bucket takes 8 levels out of the channel's water
            int took = 0; for (int i = 10; i <= 49 && took < 8; i++) took += VesselWater.Take(v, RX + i, 1, 2, 8 - took);
            Run(5);
            Check(took == 8 && Water(10, 49).levels == 36 * 8 - 8 && Math.Abs(v.Mass - (m1 - 1000)) < 1,
                  $"a bucket scoops 8 levels out of it: {Water(10, 49).levels / 8.0:0.0} cells of water left, the ring 1 t lighter");
            // the room held at -20 C: the channel's water (2 and 3 levels deep) freezes into ice as high, solid only that high
            int ice = Blocks.Ice; double m2 = v.Mass; var levelsBefore = new Dictionary<(int, int), int>();
            for (int i = 10; i <= 49; i++) for (int k = 1; k < Wd - 1; k++) levelsBefore[(i, k)] = VesselWater.Level(v, RX + i, 1, k);
            for (int q = 0; q < 30; q++) { room.Temp = 253.15; Run(1); }
            int same = 0, iceCells = 0; bool solidRight = true;
            for (int i = 10; i <= 49; i++) for (int k = 1; k < Wd - 1; k++)
                {
                    int il = VesselWater.IceLevel(v, RX + i, 1, k); if (il > 0) iceCells++; if (il == levelsBefore[(i, k)]) same++;
                    if (il > 0 && i % 7 == 0)
                    {
                        V3 pLo = v.Point(RX + i + .5, 1 + (il - .5) / 8, k + .5), pHi = v.Point(RX + i + .5, 1 + (il + .5) / 8, k + .5);
                        solidRight &= v.SolidLocal(pLo) && !v.SolidLocal(pHi);
                    }
                }
            Check(iceCells == levelsBefore.Count && same == levelsBefore.Count && solidRight && Math.Abs(v.Mass - m2) < 1e-6 * m2,
                  $"held at -20 C the channel's water freezes into ice as high as it was: {iceCells} cells of ice, {same} of them the same levels as their water (2 or 3), solid just under their tops and not just over ({solidRight}); the mass the same ({(v.Mass - m2) / 1000:+0.000;-0.000} t)");
            // warmed to 15 C it melts into the same levels of water
            for (int q = 0; q < 30; q++) { room.Temp = 288.15; Run(1); }
            Check(Water(10, 49).levels == 36 * 8 - 8 && Enumerable.Range(10, 40).All(i => VesselWater.IceLevel(v, RX + i, 1, 2) == 0),
                  $"warmed to 15 C it melts into as many levels of water: {Water(10, 49).levels / 8.0:0.0} cells' worth, no ice left");
            // a block placed into the water pushes it out (as on the planet)
            int stone = Id("stone"); int lvAt = VesselWater.Level(v, RX + 30, 1, 2);
            bool placed = VesselEditing.Place(v, RX + 30, 1, 2, stone, v.DirToWorld(v.CellDir(RX + 30, 1, 2, new V3(0, -1, 0))), out string why);
            Check(lvAt > 0 && placed && v.Get(RX + 30, 1, 2) == stone,
                  $"a block placed into the water ({lvAt} levels deep there) takes its cell: {(placed ? "placed" : "refused: " + why)}");
            // water placed as a block (as the player does) goes on, a full cell, and runs out along the floor
            int LevelsAt() { int n = 0; for (int i = 51; i < N; i++) for (int k = 1; k < Wd - 1; k++) for (int y = 1; y <= 6; y++) n += VesselWater.Level(v, RX + i, y, k); return n; }
            int wBefore = LevelsAt(); bool wOk = VesselEditing.Place(v, RX + 120, 1, 2, Blocks.Water, v.DirToWorld(v.CellDir(RX + 120, 1, 2, new V3(0, -1, 0))), out string wWhy);
            Run(10); int wPlaced = LevelsAt() - wBefore, wDeep = VesselWater.Level(v, RX + 120, 1, 2);
            Check(wOk && wPlaced == 8 && wDeep < 8, $"water placed aboard as a block goes on ({(wOk ? "placed" : "refused: " + wWhy)}), 8 levels, and runs out along the floor ({wDeep} left where it was put)");
            // a hole in the tube for 10 s: the air going out takes its share of the heat (n R T of the room's heat capacity), the room isn't
            // cooled to space's temperature
            double t0 = room.Temp, n0 = room.Mol, cap = room.HeatCap;
            VesselEditing.Break(v, RX + 250, 7, 2); Run(10);
            var inRoom = v.At(RX + 250, 3, 2); string leakLine = UI.RoomLine(room, inRoom.Center), leakTag = UI.RoomTag(Atmosphere.RoomAt(inRoom), Atmosphere.At(inRoom).Indoor); double hudT = Atmosphere.At(inRoom).T, roomT = room.Temp;
            // the compass's air line aboard: the room around the head, not the planet's sky there (it said VACUUM in the ring's hall)
            P.ride = null; P.on = true; P.fly = false; P.space = false; P.p = v.ToWorld(v.Point(RX + 250.5, 2.02, 2.5)); Riding.Board(v, Vessels.PointVel(v, P.p));
            string airLine = UI.AirLine(true); P.ride = null; P.on = false;
            v.Set(RX + 250, 7, 2, wall); Run(3);
            double lost = n0 - room.Mol, want = lost * 8.314 * t0 / cap, drop = t0 - room.Temp;
            Check(lost > 0 && drop > 0 && drop < want * 3 + .05 && room.Temp > 273.15,
                  $"a hole in the room for 10 s: {lost / n0 * 100:0.0}% of its air out, it cools {drop:0.000} K (the air's work out {want:0.000} K of its heat), not to space's 150 K");
            string sealedLine = UI.RoomLine(room, inRoom.Center), sealedTag = UI.RoomTag(Atmosphere.RoomAt(inRoom), Atmosphere.At(inRoom).Indoor);
            Check(leakLine.Contains("LEAKING (1 M2 OF HOLES, NEAREST 4 M AWAY)") && sealedLine.Contains("SEALED, NO LEAK") && sealedLine.Contains("HEAT IN") && sealedLine.Contains("RADIATES")
                  && Math.Abs(hudT - roomT) < 1e-9 && Math.Abs(roomT - 293.15) > 1e-3 && leakTag == " (LEAKING ROOM)" && sealedTag == " (SEALED ROOM)" && airLine.Contains(" BAR ") && airLine.EndsWith("(LEAKING ROOM)"),
                  $"the HUD in the room says '{leakLine}' and{leakTag} with the hole (under the compass, standing in it: '{airLine}'), '{sealedLine}' and{sealedTag} closed again, and the room's own temperature ({hudT - 273.15:0.000} C, not the gas law's 20 C)");
            // water under a block (a pier's plank over a lake) fills up to it, as on the planet, and the step down to the open water beside it
            // is drawn on its side: at an eighth below, a slot along the pier showed the lake's bed
            {
                int px = v.Wrap(RX + 330), qx = v.Wrap(px + 1), plank = Id("oak_planks");
                for (int xx = px - 1; xx <= qx + 1; xx++) for (int yy = 2; yy <= 4; yy++) v.Set(v.Wrap(xx), yy, 2, 0);
                VesselWater.Quiet = true; v.Set(px, 2, 2, W, 0); v.Set(qx, 2, 2, W, 0); VesselWater.Quiet = false; v.Set(px, 3, 2, plank);
                double covered = VesselMesh.WaterTop(v, px, 2, 2), open = VesselMesh.WaterTop(v, qx, 2, 2);
                V3 stepLo = v.Point(px + 1, 2 + WaterSurface.Full, 2), stepHi = v.Point(px + 1, 3, 3);
                bool step = VesselMesh.Build(v).Any(q => q.Water && new[] { q.A, q.B, q.C, q.D }.Any(p => (p - stepLo).Len < 1e-6) && new[] { q.A, q.B, q.C, q.D }.Any(p => (p - stepHi).Len < 1e-6));
                Check(Math.Abs(covered - 1) < 1e-9 && Math.Abs(open - WaterSurface.Full) < 1e-9 && step,
                      $"full water under a plank fills up to it ({covered:0.000}), beside it open water's surface at {open:0.000}, and the step between them is drawn ({(step ? "yes" : "NO: a slot")})");
            }
            // the rules a liquid is drawn by, one set for the planet's mesher and the vessels' (WaterSurface): a cover it doesn't reach shows its
            // surface, one it fills to hides it; a full cell's surface at 0.8, a level's a tenth each; the step down beside an open surface
            {
                int rock = Id("stone"), glass = Id("glass");
                bool rules = WaterSurface.ToTop(rock, 8) && WaterSurface.ToTop(rock, 0) && !WaterSurface.ToTop(rock, 2) && WaterSurface.ToTop(W, 2) && !WaterSurface.ToTop(0, 8)
                             && WaterSurface.Hidden(2, W, rock, false, true) && !WaterSurface.Hidden(2, W, rock, false, false) && WaterSurface.Hidden(2, W, W, false, true) && !WaterSurface.Hidden(2, W, 0, false, false)
                             && WaterSurface.Hidden(0, W, W, false, true) && !WaterSurface.Hidden(0, W, W, true, true) && WaterSurface.Wall(0, W, true, 0) && !WaterSurface.Wall(0, W, true, rock) && !WaterSurface.Wall(2, W, true, 0)
                             && Math.Abs(WaterSurface.Height(0) - .8) < 1e-12 && Math.Abs(WaterSurface.Height(8) - .8) < 1e-12 && Math.Abs(WaterSurface.Height(3) - .3) < 1e-12
                             && WaterSurface.ToTop(glass, 8) && WaterSurface.InsetOf(0, Id("oak_slab")) == WaterSurface.Inset && WaterSurface.InsetOf(0, rock) == 0 && WaterSurface.InsetOf(2, Id("oak_slab")) == 0;
                Check(rules, "one set of rules draws liquid on the planet and on vessels (WaterSurface): under a block it fills to, no surface; under one it doesn't reach, its own; full at 0.8, a tenth a level; the step down beside an open surface; a side against a slab a centimetre in");
            }
            // water a little under a block (a ring's lake drained under its pier) has its surface drawn: hidden by the plank, the bed showed
            // through the gap between them; its quads carry its cell's light (inside a ring's hall lit by its day, not the sun: its surface
            // turning with the ring went light and dark once a turn)
            {
                int px = v.Wrap(RX + 330), qx = v.Wrap(px + 1), plank = Id("oak_planks");
                for (int xx = px - 1; xx <= qx + 1; xx++) for (int yy = 2; yy <= 4; yy++) v.Set(v.Wrap(xx), yy, 2, 0);
                VesselWater.Quiet = true; v.Set(px, 2, 2, W, 2); v.Set(qx, 2, 2, W, 2); VesselWater.Quiet = false; v.Set(px, 3, 2, plank);
                double top = VesselMesh.WaterTop(v, px, 2, 2);
                var corners = new[] { v.Point(px, 2 + top, 2), v.Point(px + 1, 2 + top, 2), v.Point(px, 2 + top, 3), v.Point(px + 1, 2 + top, 3) };
                var surf = VesselMesh.Build(v).Where(q => q.Water && new[] { q.A, q.B, q.C, q.D }.All(p => corners.Any(c => (p - c).Len < 1e-6))).ToList();
                int sh = VesselLight.Shade(v, px, 2, 2), drawn = surf.Count > 0 ? MovingParts.WaterSh(surf[0].Sh) & 4095 : -1; bool inside = VesselLight.Inside(v, px, 2, 2);
                Check(Math.Abs(top - .2) < 1e-9 && surf.Count == 1 && surf[0].Sh == sh && drawn == (inside ? (sh & 4095) : 40) && MovingParts.WaterSh(VesselLight.Exterior) == 40
                      && MovingParts.WaterSh(VesselLight.InteriorBase + 30 | 5 << 12) == (VesselLight.InteriorBase + 30 | 5 << 12),
                      $"water 2/8 deep under a plank has its surface drawn ({surf.Count} quad at {top:0.000}), with its cell's light ({(inside ? "inside" : "outside")}: drawn with shade {drawn}; inside a hall lit by the ring's day, outside by the sun)");
            }
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
