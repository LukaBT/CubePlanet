namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Light aboard vessels (VesselLight): a light block lights the cells round it one less a block and not through walls, a wall broken
    /// lets it out, a lamp aboard lights too; a ring's hall under its sky panels is lit by its day (a roof shades it, less round its edge),
    /// the faces outside it are lit by the sun; the ring's clock; the planet's shadow; vessels near the camera in orbit cast shadows.
    /// </summary>
    static void VesselLightTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int stone = Id("stone"), lantern = Id("sea_lantern"), sky = Id("sky_panel");
        double sunaWas = Sky.SUNA; double cx0 = C.x, cy0 = C.y, cz0 = C.z; bool orbitWas = C.orbit;
        // one rule of what block light passes, the planet's and vessels' (BlockLight): air, glass, a fence; not stone, nor a floor plate
        // (airtight); before, the planet's passed plates and a vessel's stopped at glass
        {
            int glass = Id("reinforced_glass"), plate = Id("aluminium_plate"), fence = Id("oak_fence");
            Check(BlockLight.Pass(0) && BlockLight.Pass(glass) && BlockLight.Pass(fence) && !BlockLight.Pass(stone) && !BlockLight.Pass(plate) && VesselLight.Pass(glass) == BlockLight.Pass(glass),
                  $"block light passes air, glass and a fence, not stone or a floor plate, the same on the planet and on vessels (BlockLight)");
        }
        try
        {
            Vessels.Clear();
            // ---- block light in a closed stone box (9 x 9 x 9), a sea lantern (15) inside
            var v = new Vessel { Name = "Box", Asleep = true, Pos = new V3(0, World.R + 5000, 0), Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1) };
            for (int x = 0; x <= 8; x++) for (int y = 0; y <= 8; y++) for (int z = 0; z <= 8; z++) if (x == 0 || x == 8 || y == 0 || y == 8 || z == 0 || z == 8) v.Set(x, y, z, stone);
            v.Set(2, 1, 2, lantern); Vessels.Add(v);
            VesselLight.Build(v);
            int next = VesselLight.Level(v, 3, 1, 2), far = VesselLight.Level(v, 2, 1, 6), outside = VesselLight.Level(v, 2, 1, -1);
            // a wall broken beside it: the light gets out there (worked out again round the change)
            v.Set(2, 1, 0, 0); int outNow = VesselLight.Level(v, 2, 1, -1), dirty = v.LightDirty.Count;
            v.Set(2, 1, 2, 0); int gone = VesselLight.Level(v, 3, 1, 2);
            VesselLight.SetLamp(v.At(4, 4, 4), 9); int lamp = VesselLight.Level(v, 5, 4, 4);
            Check(next == 14 && far == 11 && outside == 0 && outNow == 12 && dirty > 0 && gone == 0 && lamp == 8,
                  $"a sea lantern aboard lights the cells round it one less a block ({next} beside it, {far} 4 blocks off), not through the walls ({outside} outside); a wall broken beside it lets it out ({outNow}); taken away it is dark ({gone}); a lit lamp (9) lights too ({lamp} beside it)");

            // ---- the light worked out round each change is the light lit all again: 300 random edits (stone, glass, sea lanterns, air, lamps)
            //      in a 24 x 12 x 24 room, the levels compared with a fresh Build every 25
            {
                var bx = new Vessel { Name = "Light box", Asleep = true, Pos = new V3(0, World.R + 7000, 0), Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1) };
                for (int x = 0; x <= 25; x++) for (int y = 0; y <= 13; y++) for (int z = 0; z <= 25; z++) if (x == 0 || x == 25 || y == 0 || y == 13 || z == 0 || z == 25) bx.Set(x, y, z, stone);
                Vessels.Add(bx); VesselLight.Build(bx); var rnd = new Random(7); int[] kinds = { stone, Id("glass"), lantern, 0, 0, stone };
                int rounds = 0, wrong = 0, litN = 0; string first = null;
                for (int e = 1; e <= 300; e++)
                {
                    int x = rnd.Next(1, 25), y = rnd.Next(1, 13), z = rnd.Next(1, 25);
                    if (rnd.Next(8) == 0) VesselLight.SetLamp(bx.At(x, y, z), rnd.Next(0, 16)); else bx.Set(x, y, z, kinds[rnd.Next(kinds.Length)]);
                    if (e % 25 != 0) continue;
                    var inc = new int[26, 14, 26]; for (int a = 0; a < 26; a++) for (int b = 0; b < 14; b++) for (int c = 0; c < 26; c++) inc[a, b, c] = VesselLight.Level(bx, a, b, c);
                    VesselLight.Build(bx); rounds++;
                    for (int a = 0; a < 26; a++) for (int b = 0; b < 14; b++) for (int c = 0; c < 26; c++)
                            {
                                int full = VesselLight.Level(bx, a, b, c); if (full > 0) litN++;
                                if (full != inc[a, b, c]) { wrong++; first ??= $"({a},{b},{c}) {inc[a, b, c]} not {full}"; }
                            }
                }
                Vessels.Remove(bx);
                Check(wrong == 0 && litN > 1000, $"the light worked out round each of 300 random edits is the light lit all again ({rounds} comparisons, {litN} lit cells, {wrong} differ{(first != null ? ", first " + first : "")})");
            }

            // ---- a ring's hall: a stone floor, sky panels 6 layers up, a stone roof over columns 10..14 x 3..7
            var rb = new RingBand(60, 8, 11); int RX = Vessel.RX;
            var r = new Vessel { Name = "Ring", Asleep = true, Ring = rb, Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = new V3(0, World.R + 9000, 0) };
            for (int i = 0; i < rb.N; i++) for (int k = 0; k < rb.W; k++) { r.Set(RX + i, 0, k, stone); r.Set(RX + i, 7, k, sky); }
            for (int i = 10; i <= 14; i++) for (int k = 3; k <= 7; k++) r.Set(RX + i, 3, k, stone);
            double open = VesselLight.Sky(r, RX + 5, 1, 5), edge = VesselLight.Sky(r, RX + 10, 1, 5), mid = VesselLight.Sky(r, RX + 12, 1, 5);
            bool inHall = VesselLight.Inside(r, RX + 5, 1, 5), inRoofed = VesselLight.Inside(r, RX + 12, 1, 5), under = VesselLight.Inside(r, RX + 5, -1, 5);
            Check(open == 1 && Math.Abs(edge - .75) < 1e-9 && Math.Abs(mid - .25) < 1e-9 && inHall && inRoofed && !under,
                  $"in a ring's hall the floor under its sky panels is open to its sky ({open:0.00}), under a roof less toward its middle ({edge:0.00} at its edge, {mid:0.00} 3 in); the hall and the roofed part are inside, under the floor outside");
            // its mesh: the floor's top faces are lit by the ring's sky, the floor's underside by the sun, the sky panels' undersides glow
            var secs = VesselMesh.Sections(r); int top = 0, bottom = 0, glow = 0;
            foreach (var s in secs)
                foreach (var q in s.Q)
                {
                    V3 m = (q.A + q.C) * .5; double rad = Math.Sqrt((m.X - rb.Cx) * (m.X - rb.Cx) + (m.Y - rb.Cy) * (m.Y - rb.Cy)), toAxis = M.Dot(q.N, M.Nrm(new V3(rb.Cx - m.X, rb.Cy - m.Y, 0)));
                    int sh = q.Sh & 4095;
                    if (Math.Abs(rad - (rb.Rout - 1)) < .05 && toAxis > .99) { if (sh == VesselLight.InteriorBase + VesselLight.InteriorSpan) top++; }
                    if (Math.Abs(rad - rb.Rout) < .05 && toAxis < -.99 && sh == VesselLight.Exterior) bottom++;
                    if (Math.Abs(rad - (rb.Rout - 7)) < .05 && toAxis < -.99 && sh == VesselLight.SkyGlow) glow++;
                }
            Check(top > 0 && bottom >= rb.N * rb.W && glow >= rb.N * rb.W - 25 && secs.All(s => s.ExtN <= s.Q.Length),
                  $"the ring's mesh: {top} floor faces lit by its sky, {bottom} of {rb.N * rb.W} under the floor lit by the sun (they alone cast its shadows), {glow} sky panel faces glowing with its day");

            // ---- the ring's clock and the planet's shadow
            Sky.SUNA = 0; Sky.SunVec(); double noon = RingDay.Hour, dayL = RingDay.Daylight(12), nightL = RingDay.Daylight(0), dawn = RingDay.Daylight(6);
            V3 sunSide = Sky.SUN * (World.R + 90000), behind = -Sky.SUN * (World.R + 90000), offAxis = -Sky.SUN * (World.R + 90000) + M.Nrm(M.Cross(Sky.SUN, new V3(0, 0, 1))) * (World.R * 1.2);
            Check(Math.Abs(noon - 12) < 1e-9 && dayL == 1 && nightL == 0 && Math.Abs(dawn - .5) < 1e-9 && Sky.Sunlit(sunSide) && !Sky.Sunlit(behind) && Sky.Sunlit(offAxis),
                  $"a ring's clock: {noon:0.0} h at sun angle 0, daylight {dayL} at noon, {nightL} at midnight, {dawn:0.00} at 6:00; in orbit the sun is seen on its side, not straight behind the planet, seen again off to the side of its shadow");

            // ---- shadows by a vessel in orbit: drawn (the vessels only), none in the planet's shadow, none in orbit with no vessel near
            Vessels.Clear(); Vessels.Add(r); C.orbit = false;
            void At(V3 p) { C.x = p.X; C.y = p.Y; C.z = p.Z; }
            V3 cam = r.BoundsCentre + Sky.SUN * 10;
            r.Pos += sunSide - r.BoundsCentre; cam = r.BoundsCentre + Sky.SUN * 10; At(cam); Shadows.ShadowPrep(); int lit = Shadows.shN; bool only = Shadows.shVesOnly;
            r.Pos += behind - r.BoundsCentre; At(r.BoundsCentre + new V3(0, 0, 10)); Shadows.ShadowPrep(); int eclipsed = Shadows.shN;
            At(sunSide + Sky.SUN * 5000); Shadows.ShadowPrep(); int alone = Shadows.shN;
            Check(SET.shadows < 1 || lit >= 1 && only && eclipsed == 0 && alone == 0,
                  $"in orbit by a vessel in the sun its shadows are drawn ({lit} cascades, vessels only {only}); behind the planet none ({eclipsed}); in orbit with no vessel near none ({alone})");
        }
        finally
        {
            Vessels.Clear();
            Sky.SUNA = sunaWas; Sky.SunVec(); C.x = cx0; C.y = cy0; C.z = cz0; C.orbit = orbitWas; Shadows.ShadowPrep();
        }
    }
}
