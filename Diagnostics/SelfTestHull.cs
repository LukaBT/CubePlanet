namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// The thin hull skin (VESSELS.md section 19, step 3): a 9 m hull 12 m long round the vessel's y axis, 1/16 m of steel panels, square
    /// end caps of tank walls. Its geometry, its mass (panels, not blocks: the centre of mass where the mass is, not held on the axis like a
    /// ring's), what may be placed where (panels only in the skin, whole blocks inside it up to it, the cells it cuts left open, fins
    /// outside), the space inside one sealed tank of the circle's cells, a panel broken (it leaks) and put back (sealed), air drag all
    /// round, no ring up aboard, saved and loaded, and cut all the way round it comes apart in two.
    /// </summary>
    static void HullTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        const int RX = Vessel.RX; const double Rh = 4.5; const int L = 12;
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_hulltest_" + Environment.ProcessId);
        bool onWas = P.on; P.on = false; bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = _ => new V3();
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            int skin = Id("hull_skin"), win = Id("hull_window"), wall = Id("tank_wall"), port = Id("tank_port"), stone = Id("stone");
            var v = new Vessel { Name = "Hull", Asleep = false, Sas = false, Pos = new V3(0, 8 * R, 0) };
            var hb = v.Ring = RingBand.HullSkin(Rh, L, 0, 0, 0); int N = hb.N;
            for (int i = 0; i < N; i++) for (int k = 0; k < L; k++) v.Set(RX + i, 0, k, i == 3 && k == 6 ? win : skin);
            Vessels.Add(v);

            // ---- geometry: panels on the circle round y, 1/16 m thick, ~1 m wide; back and forth exact
            V3 o0 = v.Point(RX + 5, 0, 7), i0 = v.Point(RX + 5, 1, 7), o1 = v.Point(RX + 6, 0, 8); double Rad(V3 p) => Math.Sqrt(p.X * p.X + p.Z * p.Z);
            V3 rt = v.RingCoords(v.Point(RX + 5.3, .4, 7.8)); double width = Math.Sqrt(Sq(o1.X - o0.X) + Sq(o1.Z - o0.Z));
            Check(N == 28 && Math.Abs(Rad(o0) - Rh) < 1e-12 && Math.Abs(Rad(i0) - (Rh - 1.0 / 16)) < 1e-12 && o0.Y == 7 && o1.Y == 8 && Math.Abs(width - 2 * Rh * Math.Sin(Math.PI / N)) < 1e-9
                  && (rt - new V3(RX + 5.3, .4, 7.8)).Len < 1e-9 && v.SolidLocal(v.Point(RX + 5.5, .5, 7.5)) && !v.SolidLocal(v.Point(RX + 5.5, 3, 7.5)),
                  $"a hull skin 9 m across: {N} panels round, {width:0.000} m wide, from {Rad(o0):0.000} to {Rad(i0):0.0000} m out (1/16 m), along the vessel's y; onto it and back exact; solid only in its thickness");

            // ---- mass: the panels' own (40 kg a square metre), the middle where it is (a ring's is held on its axis)
            double skinKg = v.Mass; V3 c0 = v.CoM; v.Set(2, 6, 0, stone); V3 c1 = v.CoM; double ms = DEFS[stone].Mass;
            Check(Math.Abs(skinKg - (N * L - 1) * DEFS[skin].Mass - DEFS[win].Mass) < 1e-6 && Math.Abs(c0.X) < .01 && Math.Abs(c0.Z) < .01 && Math.Abs(c0.Y - 6) < 1e-3
                  && Math.Abs((c1.X * (skinKg + ms) - c0.X * skinKg) / ms - 2.5) < 1e-9,
                  $"the skin weighs its panels' {Mass.Text(skinKg)} (a whole block's mass a cell would be {Mass.Text(N * L * 2700.0)}), its middle on the axis halfway up (the window a little heavier: {c0.X:0.0000} m off); a block put off the axis moves it there ({c1.X:0.000} m: not held on the axis like a ring's)");
            v.Set(2, 6, 0, 0);

            // ---- what goes where
            int inside = 0, cut = 0;
            for (int x = -5; x <= 4; x++) for (int z = -5; z <= 4; z++)
                {
                    if (!hb.Inside(new V3(x + .5, 6.5, z + .5))) continue;
                    if (v.CutBySkin(x, 6, z)) cut++; else inside++;
                }
            V3 look = new(1, 0, 0);
            v.Set(RX + 7, 0, 2, 0);
            bool stoneRefused = !VesselEditing.Place(v, RX + 7, 0, 2, stone, look, out string whyStone);
            bool skinBack = VesselEditing.Place(v, RX + 7, 0, 2, skin, look, out string whySkin) && v.Get(RX + 7, 0, 2) == skin;
            bool skinOutRefused = !VesselEditing.Place(v, 0, 13, 0, skin, look, out string whySkinOut);
            bool cutRefused = !VesselEditing.Place(v, 4, 5, 0, port, look, out string whyCut); // a machine can't be cut to it
            bool cutStone = VesselEditing.Place(v, 4, 5, 0, stone, look, out _) && v.Get(4, 5, 0) == stone // a plain block can: trimmed
                            && v.SolidLocal(new V3(4.2, 5.5, .5)) && !v.SolidLocal(new V3(4.9, 5.5, .99)); v.Set(4, 5, 0, 0);
            bool finOk = !v.CutBySkin(4, 5, 4) && v.CutBySkin(4, 5, 0) && !v.CutBySkin(5, 5, 0) && !v.CutBySkin(3, 5, 0) && !v.CutBySkin(4, -1, 0);
            Check(stoneRefused && skinBack && skinOutRefused && cutRefused && cutStone && finOk && inside == 44 && cut == 16,
                  $"placing: a stone in the skin refused (\"{whyStone}\"), a panel there fits back; a panel off the skin refused (\"{whySkinOut}\"); a machine in a cell the skin cuts refused (\"{whyCut}\"), a plain block there trimmed to the skin (solid inside it, not past it); {inside} whole cells a layer inside, {cut} cut by the skin; blocks outside it (fins) and past its ends free");

            // ---- the inside sealed: square caps of tank walls at both ends, a Tank Port in the bottom one: one tank of the circle's cells
            for (int x = -5; x <= 4; x++) for (int z = -5; z <= 4; z++) { v.Set(x, -1, z, wall); v.Set(x, L, z, wall); }
            v.Set(0, -1, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); v.Entity(0, -1, 0).SetNum("prop", 2);
            var room = GasRooms.Form(BlockPos.InVessel(v.Id, 0, -1, 0)); int circle = 0;
            for (int x = -5; x <= 4; x++) for (int z = -5; z <= 4; z++) if (hb.Inside(new V3(x + .5, 0, z + .5))) circle++;
            var beh = (TankPortBehavior)BEH[port]; beh.UiSet(v.Entity(0, -1, 0), "fill", 1); double kg = TankPortBehavior.Kg(room);
            double real = Math.PI * Sq(Rh - 1.0 / 16) * L;
            Check(room != null && !room.Leaking && Math.Abs(room.Free - circle * L) < 1e-6 && Math.Abs(kg - circle * L * 422.6) < 1,
                  $"capped at both ends the hull is one sealed tank: {room?.Free:0} m3 ({circle} cells a layer: those whose middle is inside the skin; the cylinder holds {real:0}), {Mass.Text(kg)} of methane");
            v.Set(RX + 10, 0, 4, 0); for (int k = 0; k < 20; k++) GasRooms.Work(1000);
            var r2 = TankPortBehavior.Tank(BlockPos.InVessel(v.Id, 0, -1, 0)); bool leaks = r2 != null && r2.Leaking;
            v.Set(RX + 10, 0, 4, skin); for (int k = 0; k < 20; k++) GasRooms.Work(1000);
            var r3 = TankPortBehavior.Tank(BlockPos.InVessel(v.Id, 0, -1, 0)) ?? GasRooms.Form(BlockPos.InVessel(v.Id, 0, -1, 0));
            Check(leaks && r3 != null && !r3.Leaking, $"a panel taken out: the tank leaks ({r2?.Holes} hole); put back: sealed again");

            // ---- air drag all round (a ring's band has none), no ring up aboard
            var inf = VesselPhysics.Get(v); double side = inf.CdA[0], end = inf.CdA[2];
            Check(side > .8 * 2 * Rh * L && side < 1.2 * (2 * Rh + 2) * (L + 2) && end > 0 && !Riding.RingUp(v, new V3(3, 5, 0), out _),
                  $"air drag on the skin: {side:0} m2 (Cd x area) from the side (9 m x 12 m of cylinder and the caps), {end:0} from the end; aboard, up is the vessel's own (no ring up)");

            // ---- saved and loaded
            double m0 = v.Mass; int n0 = v.Count;
            var snap = VesselSave.Take((bw, e) => { }); VesselSave.Write(dir, snap, (p, b) => File.WriteAllBytes(p, b));
            VesselSave.Load(dir, i => i, r => null);
            var v2 = Vessels.All.FirstOrDefault(); var h2 = v2?.Ring;
            Check(v2 != null && h2 != null && h2.Hull && (h2.N, h2.W, h2.Rout, h2.Cx, h2.Cy, h2.Z0, h2.Axis, h2.Th) == (N, L, Rh, 0.0, 0.0, 0.0, 1, 1.0 / 16) && v2.Count == n0
                  && Math.Abs(v2.Mass - m0) < 1e-6 * m0 && v2.SolidLocal(v2.Point(RX + 5.5, .5, 7.5)),
                  $"saved and loaded, the hull comes back the same: {v2?.Count} cells, {Mass.Text(v2?.Mass ?? 0)}");

            // ---- cut all the way round halfway up: the two halves (each with a cap) come apart
            for (int i = 0; i < N; i++) VesselEditing.Break(v2, RX + i, 0, 6);
            var parts = Vessels.All.ToList();
            Check(parts.Count == 2 && parts.All(q => q.Ring is { Hull: true }) && parts.Sum(q => q.Count) == n0 - N,
                  $"cut all the way round, it comes apart in two ({string.Join(" + ", parts.Select(q => q.Count))} cells), each keeping its skin");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas; Entities.DropsOn = dropsWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
