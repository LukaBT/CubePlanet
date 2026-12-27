namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 1: vessel cells are block positions, so machines tick on a vessel and join through its cables: a solar
    // panel in orbit charges a battery, not in the planet's shadow nor behind the vessel's own blocks; saved and loaded with the vessel
    static void VesselMachinesTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double keepA = Sky.SUNA; Sky.SunVec(); V3 sun = Sky.SUN;
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_vessel_machines_" + Environment.ProcessId);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Panel Test", Asleep = true, Sas = false };
            V3 ey = sun, ex = M.Nrm(M.Cross(ey, Math.Abs(ey.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), ez = M.Cross(ex, ey);
            v.Ex = ex; v.Ey = ey; v.Ez = ez; v.Pos = sun * (R * 3);
            void Put(int x, int y, int z, string n) { int id = Id(n); var d = DEFS[id]; v.Set(x, y, z, id, 0, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null); }
            Put(0, 0, 0, "solar_panel_small"); Put(1, 0, 0, "copper_cable"); Put(2, 0, 0, "battery"); Put(0, -1, 0, "steel_plate");
            double m0 = v.Mass;
            Vessels.Add(v);
            var pp = v.At(0, 0, 0); var panel = BlockStates.Entity(pp); var bat = BlockStates.Entity(v.At(2, 0, 0));
            bool pos = pp.Id == Id("solar_panel_small") && pp.TryOffset(1, 0, 0, out var nb) && nb.Id == Id("copper_cable") && nb.InAVessel && !nb.InCore
                       && pp.Key != new BlockPos(true, 0, 0, 0, 0, 0).Key && pp.Key != BlockPos.InVessel(v.Id + 1, 0, 0, 0).Key && (pp.Center - v.ToWorld(.5, .5, .5)).Len < 1e-9;
            Check(pos && panel != null && bat != null && panel.Pos.Equals(pp) && Math.Abs(v.Mass - m0) < 1e-9,
                  $"vessel cells are block positions (ids, neighbours, keys, centres) and its machines' block entities are found by them ({(panel == null ? "no panel entity" : panel.Pos.ToString())})");

            Ticks(40); double inSun = panel.Num("power"), e1 = bat.Num("energy"), want = EnergyRules.Nature(.22) * Atmosphere.SunThrough(pp);
            v.Pos = -sun * (R * 1.5); Ticks(40); double inShadow = panel.Num("power");
            v.Pos = sun * (R * 3); Put(0, 2, 0, "stone"); Ticks(40); double shaded = panel.Num("power");
            v.Set(0, 2, 0, 0); v.Ex = -ex; v.Ey = -ey; Ticks(40); double away = panel.Num("power");
            v.Ex = ex; v.Ey = ey; Ticks(40); double back = panel.Num("power");
            Check(Math.Abs(inSun - want) < .01 && e1 > 0 && inShadow < .01 && shaded < .01 && away < .01 && Math.Abs(back - want) < .01,
                  $"a small solar panel on a vessel in orbit: {inSun:0.00} E/s in full sun ({want:0.00} without air; the battery holds {e1:0} E), {inShadow:0.00} in the planet's shadow, " +
                  $"{shaded:0.00} behind a block of its own, {away:0.00} turned away, {back:0.00} turned back");

            // placed by hand under the steel plate: a 2 x 2 panel gets one block entity (its main part), as on the planet, and its mode
            // turns with a right click
            bool onWas = P.on; P.on = false; int med = Id("solar_panel_medium");
            bool placed = VesselEditing.Place(v, 0, -2, 0, med, v.Ez, out string why); P.on = onWas;
            var medE = v.Ents.Values.Where(e => e.BlockId == med).ToList(); int cellsMed = v.Cells().Count(c => c.id == med);
            if (medE.Count == 1) VesselEditing.Use(v, medE[0].Pos.X, medE[0].Pos.Y, medE[0].Pos.Z);
            Check(placed && cellsMed == 4 && medE.Count == 1 && BlockStates.Entity(medE[0].Pos) == medE[0] && medE[0].Num("mode") == 1,
                  $"a 2 x 2 solar panel placed onto a vessel: {cellsMed} cells, {medE.Count} block entity, right click sets it to tracking ({why ?? "placed"})");

            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            double eSaved = bat.Num("energy"); int vid = v.Id;
            WorldSave.SaveTo(dir, "vessel_machines");
            Vessels.Clear(); bool gone = !BlockStates.entities.Values.Any(e => e.Pos.InAVessel);
            WorldSave.LoadInto(dir, restorePlayer: false);
            var v2 = Vessels.ById(vid); var bat2 = v2 == null ? null : BlockStates.Entity(v2.At(2, 0, 0));
            double eLoaded = bat2?.Num("energy") ?? -1; Ticks(40);
            Check(gone && v2 != null && bat2 != null && Math.Abs(eLoaded - eSaved) < 1e-6 && bat2.Num("energy") > eLoaded + 1,
                  $"saved and loaded with its vessel, the battery keeps its {eSaved:0.0} E and charges on ({(bat2 == null ? "no battery" : $"{bat2.Num("energy"):0.0} E")}); a vessel taken out leaves no block entities behind");
        }
        finally
        {
            Vessels.Clear(); Sky.SUNA = keepA; Sky.SunVec();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
