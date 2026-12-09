namespace CubePlanet;

public static partial class SelfTest
{
    // Things aboard a vessel in orbit: the items of a block broken aboard ride along with it (and are aboard again after a save), an item
    // coasting beside it boards it; cables placed aboard join their neighbours (and a vessel's cables are joined when it is listed); the
    // free camera (V) aboard moves with the vessel, the body stays aboard, and back as the player they are aboard at the camera; the HUD
    // names the vessel block in view
    static void VesselAboardTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        V3 pWas = P.p, pvh = P.vh; double pvu = P.vu, cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core, readyWas = P.ready, dropsWas = Entities.DropsOn;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        var before = Entities.All.ToHashSet();
        try
        {
            Vessels.Clear(); P.on = true; P.fly = false; P.core = false; P.space = false; P.ready = true; Entities.DropsOn = true;
            var v = new Vessel { Name = "Cabin", Asleep = false, Sas = false };
            V3 up = M.Nrm(face); v.Ey = up; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int stone = Id("stone");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++)
                        if (x == 0 || x == 6 || y == 0 || y == 6 || z == 0 || z == 6) v.Set(x, y, z, stone);
            v.Set(3, 1, 3, stone);
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            void Step(double dt) { VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, 0, 0, false, false, false); Entities.Tick(dt); }

            // a block broken aboard: its item floats in the cabin, moving with it at orbital speed
            VesselEditing.Break(v, 3, 1, 3);
            var item = Entities.All.FirstOrDefault(e => !before.Contains(e) && e.Item is { IsEmpty: false });
            bool aboard0 = item?.Ride == v;
            for (int i = 0; i < 200; i++) Step(.05);
            V3 lp = item?.LPos ?? default; double off = item == null ? 99 : (item.Pos - v.ToWorld(item.LPos)).Len, rel = item == null ? 99 : (item.Vel - Vessels.PointVel(v, item.Pos)).Len;
            bool inside = lp.X > 1 && lp.X < 6 && lp.Y > 1 && lp.Y < 6 && lp.Z > 1 && lp.Z < 6;
            Check(aboard0 && item.Ride == v && inside && off < 1e-6 && rel < 1 && v.Vel.Len > 1000,
                  $"the item of a stone block broken aboard a cabin in orbit ({v.Vel.Len:0} m/s) floats in it for 10 s (at {lp.X:0.00}, {lp.Y:0.00}, {lp.Z:0.00}, {rel:0.00} m/s against the cabin) instead of being left behind");
            // saved and loaded: aboard again at the same place in the vessel's grid
            if (item != null)
            {
                item.LVel = new V3(); // (still: where it was saved is what's checked; the tick after loading still moves it by the orbit's tidal pull, under a micrometre)
                EntitySave.Snapshot(); V3 l0 = item.LPos; item.Ride = null; item.Pos = new V3(1, 2, 3); Entities.Tick(.01);
                Check(item.Ride == v && (item.LPos - l0).Len < 1e-6 && (item.Pos - v.ToWorld(l0)).Len < 1e-6, $"an item aboard is saved with its place in the vessel's grid and is aboard there again after loading (aboard {item.Ride == v}{(item.Ride != null && item.Ride != v ? " another: " + item.Ride.Name : "")}, {(item.LPos - l0).Len:0.000000} m from its place in the grid, {(item.Pos - v.ToWorld(l0)).Len:0.000000} m in the world)");
            }
            // an item coasting in space beside the cabin, at its speed: it boards
            var drift = Entities.DropItem(new ItemStack(stone, 1), v.ToWorld(2.5, 4, 2.5), Vessels.PointVel(v, v.ToWorld(2.5, 4, 2.5)), 1);
            bool free0 = drift?.Ride == null; Step(.1);
            Check(free0 && drift?.Ride == v, "an item coasting in space inside a vessel's bounds and as fast as it boards it");

            // cables placed aboard join each other; breaking one lets go; a vessel listed with unjoined cables gets them joined
            int cable = Id("copper_cable"); var cd = DEFS[cable]; var east = cd.State.Find("east"); var west = cd.State.Find("west");
            bool onP = P.on; P.on = false;
            bool placed = VesselEditing.Place(v, 1, 1, 1, cable, v.Ez, out _) && VesselEditing.Place(v, 2, 1, 1, cable, v.Ez, out _);
            P.on = onP;
            bool joined = east.Index((uint)v.StateAt(1, 1, 1)) == 1 && west.Index((uint)v.StateAt(2, 1, 1)) == 1;
            VesselEditing.Break(v, 2, 1, 1); bool letGo = east.Index((uint)v.StateAt(1, 1, 1)) == 0;
            var v2 = new Vessel { Name = "Wire", Asleep = true }; v2.Pos = face + up * 50; v2.Ex = v.Ex; v2.Ey = v.Ey; v2.Ez = v.Ez;
            for (int x = 0; x < 3; x++) v2.Set(x, 0, 0, cable);
            Vessels.Add(v2);
            bool listed = east.Index((uint)v2.StateAt(0, 0, 0)) == 1 && east.Index((uint)v2.StateAt(1, 0, 0)) == 1 && west.Index((uint)v2.StateAt(1, 0, 0)) == 1 && east.Index((uint)v2.StateAt(2, 0, 0)) == 0;
            Vessels.Remove(v2);
            Check(placed && joined && letGo && listed, "cables placed aboard join each other, let go when one is broken, and a vessel's cables are joined when it is listed");

            // the HUD names the vessel block in view
            P.p = v.ToWorld(3.5, 1, 3.5); C.f = v.Ex; C.u = v.Ey; Riding.Board(v, Vessels.PointVel(v, P.p)); Step(.05);
            Highlight.TG = null; Highlight.VP = v.At(6, 2, 3); string hud = Hud.HudText(); Highlight.VP = null;
            Check(hud.Contains("TARGET STONE (ON CABIN)") && hud.Contains("ABOARD CABIN"), "aboard, the HUD names the vessel block in view as well as the aboard line");
            // the outline is drawn where the targeted block is now, a frame after it was found (the cabin 95 m on); middle click picks it
            Vessels.Target(6); var vpT = Highlight.VP; Step(.05); Highlight.Refresh();
            V3 eyeW = new(C.x, C.y, C.z); double outlineOff = Highlight.VT == null ? 999 : (Highlight.VT[0] - eyeW).Len;
            Check(vpT != null && Highlight.VT != null && outlineOff < 6,
                  $"the outline of the vessel block in view is drawn where it is now, the frame after it was found (its corner {outlineOff:0.00} m from the eye at {v.Vel.Len:0} m/s; target {vpT?.X},{vpT?.Y},{vpT?.Z})");
            int selWas = PlayerInventory.Selected; var hotWas = PlayerInventory.Hotbar.ToArray();
            for (int i = 0; i < PlayerInventory.Hotbar.Length; i++) PlayerInventory.Hotbar[i] = null;
            BlockEditing.PickBlock(); int picked = PlayerInventory.Hotbar[PlayerInventory.Selected]?.Item ?? 0;
            for (int i = 0; i < hotWas.Length; i++) PlayerInventory.Hotbar[i] = hotWas[i]; PlayerInventory.Selected = selWas; Highlight.VP = null; Highlight.VT = null;
            // a large solar panel aboard: its 3 x 3 panel (a moving part, it tilts) is drawn as on the planet (a vessel cell has Core set,
            // and the moving parts' pass skipped core cells: only the posts showed, 2026-12-10)
            int movers0 = MovingParts.BuildMoversOnly(); bool onP2 = P.on; P.on = false;
            bool panelIn = VesselEditing.Place(v, 2, 1, 2, Id("solar_panel_large"), v.Ey * -1, out string panelWhy); P.on = onP2;
            int movers1 = MovingParts.BuildMoversOnly();
            Check(panelIn && movers1 - movers0 >= 9 * 12, $"a large solar panel aboard has its 3 x 3 panel drawn ({movers1 - movers0} quads of moving parts{(panelIn ? "" : ", NOT PLACED: " + panelWhy)})");
            Check(picked != 0 && picked == GameAssets.ItemReg.ItemForBlock(stone), $"middle click on a vessel block puts its item in hand (got {(picked == 0 ? "nothing" : GameAssets.ItemReg.Get(picked).Name)})");

            // the free camera aboard: it moves with the cabin; the body stays aboard; back as the player, aboard at the camera
            V3 body = P.lp; PlayerPhysics.SetMode(false); Step(.05);
            V3 c0 = v.ToLocal(new V3(C.x, C.y, C.z));
            for (int i = 0; i < 40; i++) Step(.05);
            V3 c1 = v.ToLocal(new V3(C.x, C.y, C.z)); double kept = (c1 - c0).Len, bodyMoved = (P.lp - body).Len;
            Camera.CamMove(0, 0, 1, false); Step(.05); double rose = M.Dot(v.ToLocal(new V3(C.x, C.y, C.z)) - c1, new V3(0, 1, 0));
            PlayerPhysics.SetMode(true); Step(.05);
            V3 eyeL = v.ToLocal(new V3(C.x, C.y, C.z));
            Check(kept < 1e-3 && bodyMoved < 1e-9 && P.ride == v && Math.Abs(rose - 1) < 1e-3 && P.on && P.ride == v && Math.Abs(eyeL.Y - (c1.Y + 1)) < .05,
                  $"the free camera aboard stays put in the cabin as it flies at {v.Vel.Len:0} m/s (moved {kept:0.0000} m in it in 2 s), the body stays aboard; back as the player they are aboard where the camera was (body moved {bodyMoved:0.0000}, rose {rose:0.000}, eye y {eyeL.Y:0.00} for {c1.Y + 1:0.00}, aboard {P.ride == v})");
        }
        finally
        {
            foreach (var e in Entities.All) if (!before.Contains(e) && e != Entities.Player) e.Removed = true;
            Entities.Tick(0); // takes the removed ones out
            Pilot.V = null; Vessels.Clear(); P.space = false; P.ride = null; P.vel = new V3(); P.on = onWas; P.fly = flyWas; P.core = coreWas; P.ready = readyWas; P.p = pWas; P.vh = pvh; P.vu = pvu; C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            Entities.DropsOn = dropsWas; Highlight.VP = null;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
