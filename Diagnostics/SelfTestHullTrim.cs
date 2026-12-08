namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// A hull's nose broken off (VESSELS.md section 20): the demo hull rocket in orbit, its nose (one block) broken: the curved band ends
    /// at the top of the hull's straight part (no nose left), so the cap and hatch up there are plain blocks again, not cut to a skin that
    /// is gone; the trimmed band loads back as saved; its Hull Frame's REPAIR builds the nose again on the whole band. Then the top half of
    /// a nose, cut lower down: what is left keeps the nose's curve.
    /// </summary>
    static void HullTrimTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on, dropsWas = Entities.DropsOn; P.on = false; Entities.DropsOn = false;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset();
            V3 ey = M.Nrm(face), ez = M.Cross(along, ey);
            var rk = DemoWorld.BuildHullRocket(face, along, ey, ez); rk.Asleep = false; rk.Vel = along * Math.Sqrt(gm / rk.ToWorld(rk.CoM).Len);
            var band0 = rk.Ring; int nose = VesselEditing.NoseId, hatch = Id("docking_hatch_3");
            var nc = rk.Cells().First(c => c.id == nose); var hc = rk.Cells().First(c => c.id == hatch);
            bool capCut0 = rk.CutBySkin(hc.x, hc.y, hc.z) || rk.Cells().Any(c => !rk.InRing(c.x) && c.y >= band0.Z0 + band0.NoseAt && rk.CutBySkin(c.x, c.y, c.z));
            int blocks0 = rk.Count;
            VesselEditing.Break(rk, nc.x, nc.y, nc.z);
            var b1 = rk.Ring; int cutAbove = b1 == null ? -1 : rk.Cells().Count(c => !rk.InRing(c.x) && c.y >= band0.Z0 + band0.NoseAt && rk.CutBySkin(c.x, c.y, c.z));
            var loaded = b1 == null ? null : RingBand.HullSkin(b1.Rout, b1.W, b1.Cy, b1.Cx, b1.Z0, b1.N, b1.Nose, b1.Tip, asSaved: true);
            Check(capCut0 && b1 is { Hull: true, Nose: 0 } && b1.W == band0.NoseAt && rk.Get(hc.x, hc.y, hc.z) == hatch && cutAbove == 0 && loaded != null && band0.Holds(loaded) && loaded.W == b1.W,
                  $"the demo rocket's nose broken off ({blocks0 - rk.Count} cells): its curved band ends at the top of the straight part ({b1?.W} of {band0.W} along, nose {b1?.Nose}), the cap and hatch above are plain blocks again (cut to the skin: {cutAbove}); it loads back as saved");

            // REPAIR: the frame builds the whole skin again
            var fc = rk.Cells().First(c => c.id == Id("hull_frame")); var fe = rk.Entity(fc.x, fc.y, fc.z); var beh = (HullFrameBehavior)BEH[Id("hull_frame")];
            string why = HullFrameBehavior.PlanOf(fe).Why; beh.UiSet(fe, "build", 1); for (int i = 0; i < 400 && fe.Num("build") > .5; i++) beh.OnTick(fe, .1);
            var b2 = rk.Ring; int noseCells = rk.Cells().Count(c => c.id == nose), cutAgain = rk.Cells().Count(c => !rk.InRing(c.x) && c.y >= band0.Z0 + band0.NoseAt && rk.CutBySkin(c.x, c.y, c.z));
            Check(why == null && b2 != null && b2.W == band0.W && b2.Nose == band0.Nose && Math.Abs(b2.Tip - band0.Tip) < 1e-9 && noseCells > 0 && cutAgain > 0 && rk.Count == blocks0,
                  $"its Hull Frame's REPAIR ({why ?? "allowed"}) puts the nose back on the whole band ({b2?.W} along, nose {b2?.Nose}, {noseCells} nose cells, {cutAgain} blocks inside it cut to its skin again, {rk.Count} of {blocks0} blocks)");

            // the band cut in the nose's middle keeps the nose's curve below
            var half = band0.Trimmed(band0.W - band0.Nose / 2); bool same = true;
            for (double w = 0; w <= half.W; w += .25) same &= Math.Abs(half.RoutAt(w) - band0.RoutAt(w)) < 1e-9;
            Check(same && half.Nose == band0.Nose - band0.Nose / 2 && Math.Abs(half.Tip - band0.RoutAt(half.W)) < 1e-12 && band0.Holds(half),
                  $"a nose cut halfway keeps its curve below the cut (top {2 * half.Tip:0.00} m across, {half.Nose} m of nose left)");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = onWas; Entities.DropsOn = dropsWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
