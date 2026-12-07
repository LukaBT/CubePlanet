namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 16 step 1: a 2 x 2 Pressure Hatch in a bulkhead between two rooms of a vessel in orbit, each with its own valve. The
    // pressure keeps it shut; a second click equalises, then it swings open and the two rooms become one; shut again, each room gets its
    // share of the gas back
    static void HatchTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        if (!GameAssets.BlockReg.Has("pressure_hatch_2")) { Check(false, "the Pressure Hatch blocks exist"); return; }
        int hatch = Id("pressure_hatch_2"), stone = Id("tank_wall"), valve = Id("valve");
        bool onWas = P.on;
        void Ticks(int n) { for (int i = 0; i < n; i++) { BlockActions.Tick(.1); GasRooms.Tick(.1); } }
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            var v = new Vessel { Name = "Bulkhead", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            // a hollow 9 x 5 x 5 box split at x = 4 by a bulkhead with a 2 x 2 opening at y, z = 1..2; a valve in each end wall
            for (int x = 0; x <= 8; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 4; z++)
                        if (x == 0 || x == 8 || x == 4 || y == 0 || y == 4 || z == 0 || z == 4) if (!(x == 4 && y is 1 or 2 && z is 1 or 2)) v.Set(x, y, z, stone);
            v.Set(0, 2, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State)); v.Set(8, 2, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(v);
            // placed looking east from the west room: the leaf on the west side, swinging into it
            bool placed = VesselEditing.Place(v, 4, 1, 1, hatch, v.Ex, out string why);
            var main = v.At(4, 1, 1); int parts = 0; for (int y = 1; y <= 2; y++) for (int z = 1; z <= 2; z++) if (v.Get(4, y, z) == hatch) parts++;
            int sealedClosed = SealedFaces(hatch, v.StateAt(4, 2, 2));
            var west = GasRooms.Form(v.At(0, 2, 2)); var east = GasRooms.Form(v.At(8, 2, 2));
            if (!placed || west == null || east == null || west == east) { Check(false, $"a 2 x 2 hatch in a bulkhead between two rooms (placed {placed} {why}, rooms {west != null} {east != null})"); return; }
            west.SetAir(1.013); east.SetAir(.3); double n0 = west.Mol + east.Mol;
            Check(parts == 4 && (sealedClosed & (1 << 1)) != 0 && !HatchBehavior.IsOpen(main) && Math.Abs(HatchBehavior.Normal(main).X - 1) < 1e-9,
                  $"a 2 x 2 Pressure Hatch fills a 2 x 2 opening in a bulkhead (4 cells), faces east and its closed leaf seals the west face of its cells: two rooms, {west.Volume:0} and {east.Volume:0} m^3");

            // the pressure keeps it shut; clicked again it equalises, then opens
            VesselEditing.Use(v, 4, 2, 1); bool held = !HatchBehavior.IsOpen(main);
            VesselEditing.Use(v, 4, 2, 1); bool eq = BlockStates.EntityOrNew(main, hatch)?.Num("eq") > 0;
            int t = 0; while (!HatchBehavior.IsOpen(main) && t < 400) { Ticks(1); t++; }
            double pw = west.Bar, pe = east.Bar, nNow = west.Mol + (GasRooms.All.ContainsKey(east.Key) ? east.Mol : 0); // opened, the east room may be joined into the west one already
            Check(held && eq && HatchBehavior.IsOpen(main) && Math.Abs(pw - pe) < HatchBehavior.MaxDiff && Math.Abs(nNow - n0) < 1e-6,
                  $"1.013 bar against 0.3 holds it shut; clicked again its valve equalises the two rooms in {t / 10.0:0.0} s ({pw:0.000} and {pe:0.000} bar, no gas lost), then it opens");

            // it swings open in 2 s; the two rooms become one
            Ticks(25); var e = BlockStates.EntityOrNew(main, hatch);
            var one = GasRooms.Around(v.At(2, 2, 2)); bool joinedUp = one != null && one == GasRooms.Around(v.At(6, 2, 2));
            Check(Math.Abs(e.Num("angle") - Math.PI) < 1e-9 && e.Num("speed") == 0 && SealedFaces(hatch, v.StateAt(4, 2, 2)) == 0 && joinedUp && Math.Abs(one.Mol - n0) < 1e-6,
                  $"the leaf swings 180 degrees in {HatchBehavior.SwingTime:0} s and seals nothing; the two rooms are one ({one?.Volume:0} m^3, {one?.Bar:0.000} bar, all the gas)");

            // the player (1.8 m, standing on the floor at y = 1, feet on the frame's bottom bar) fits through the open 2 x 2 opening
            int ua = Riding.UpAxis, us = Riding.UpSign; Riding.UpAxis = 1; Riding.UpSign = 1;
            bool fits = Enumerable.Range(0, 11).All(k => !Riding.Col(v, new V3(3.5 + k * .2, 1.07, 2)));
            bool frame = Enumerable.Range(0, 11).Any(k => Riding.Col(v, new V3(3.5 + k * .2, 1.25, 2))); // 18 cm higher the head hits the top bar
            Riding.UpAxis = ua; Riding.UpSign = us;
            Check(fits && frame, $"the player (1.8 m) floats through the open 2 x 2 hatch without touching its frame (1.875 m clear)");

            // shut again: two rooms, each with its share of the gas at the same pressure
            VesselEditing.Use(v, 4, 1, 2); Ticks(60);
            var w2 = GasRooms.Around(v.At(2, 2, 2)); var e2 = GasRooms.Around(v.At(6, 2, 2)); double p1 = one?.Bar ?? 0;
            bool two = w2 != null && e2 != null && w2 != e2;
            Check(!HatchBehavior.IsOpen(main) && two && Math.Abs(w2.Bar - p1) < .002 && Math.Abs(e2.Bar - p1) < .002 && Math.Abs(w2.Mol + e2.Mol - n0) < 1e-6 && w2.Key != e2.Key,
                  $"shut again it seals: two rooms again, {(two ? $"{w2.Bar:0.000} and {e2.Bar:0.000}" : $"- (west {w2 != null}, east {e2 != null}, open {HatchBehavior.IsOpen(main)}, angle {e.Num("angle"):0.00})")} bar (both as before), no gas lost");

            // one side pumped down to a vacuum: one click leaves it shut (it says why); a second one equalises the two rooms
            if (two)
            {
                e2.SetAir(0); VesselEditing.Use(v, 4, 1, 1); bool shut = !HatchBehavior.IsOpen(main) && e.Num("eq") == 0;
                string hud = BEH[hatch].Describe(e), note = UI.toast ?? "";
                Check(shut && hud.Contains("CLOSED") && hud.Contains("0.00 BAR") && note.Contains("Click again"), $"against a vacuum one click leaves it shut ('{hud}'; '{note}')");
            }
        }
        finally { P.on = onWas; Vessels.Clear(); GasRooms.Reset(); }
    }
}
