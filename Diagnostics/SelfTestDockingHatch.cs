namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 16 step 2: two vessels, each a 5 x 5 x 5 box with a 2 x 2 Docking Hatch in one wall and a valve, dock hatch to hatch
    // (the second turned round and rolled a quarter turn); the hatches open into each other and the two rooms become one; undocking is
    // refused while they are open; shut, they come apart again. A 3 x 3 hatch doesn't dock with a 2 x 2 one
    static void DockingHatchTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        if (!GameAssets.BlockReg.Has("docking_hatch_2")) { Check(false, "the Docking Hatch blocks exist"); return; }
        int hatch = Id("docking_hatch_2"), big = Id("docking_hatch_3"), wall = Id("tank_wall"), valve = Id("valve");
        bool onWas = P.on;
        void Ticks(int n) { for (int i = 0; i < n; i++) { BlockActions.Tick(.1); GasRooms.Tick(.1); } }
        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), ax = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), az = M.Cross(ax, up);
        // a hollow box s cells a side with an n x n hatch in its x = s - 1 wall (y, z from 1) and a valve in the x = 0 wall: docked, the two
        // hulls touch all round the hatches
        Vessel Box(string name, int s, int n, int hid, V3 ex, V3 ey, V3 ez, out bool placed)
        {
            var v = new Vessel { Name = name, Asleep = false, Sas = false, Ex = ex, Ey = ey, Ez = ez, Pos = up * (R * 3) };
            for (int x = 0; x < s; x++) for (int y = 0; y < s; y++) for (int z = 0; z < s; z++)
                        if (x == 0 || x == s - 1 || y == 0 || y == s - 1 || z == 0 || z == s - 1)
                            if (!(x == s - 1 && y >= 1 && y <= n && z >= 1 && z <= n)) v.Set(x, y, z, wall);
            v.Set(0, 2, 2, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
            Vessels.Add(v);
            placed = VesselEditing.Place(v, s - 1, 1, 1, hid, v.Ex, out _); // looking out through the opening: it faces out, its leaf inside
            return v;
        }
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = false;
            var a = Box("Station", 5, 2, hatch, ax, up, az, out bool pa);
            // the ship turned round (its +x against the station's) and rolled a quarter turn: its y is the station's z
            var b = Box("Ship", 5, 2, hatch, -ax, az, up, out bool pb);
            b.Pos += a.ToWorld(new V3(5, 2, 2)) - b.ToWorld(new V3(5, 2, 2)); // the two docking faces' middles together
            var ra = GasRooms.Form(a.At(0, 2, 2)); var rb = GasRooms.Form(b.At(0, 2, 2));
            if (!pa || !pb || ra == null || rb == null) { Check(false, $"two boxes with a Docking Hatch each (placed {pa} {pb}, rooms {ra != null} {rb != null})"); return; }
            ra.SetAir(1.013); rb.SetAir(.5); double n0 = ra.Mol + rb.Mol;
            var portA = VesselDocking.Ports(a).ToList(); var portB = VesselDocking.Ports(b).ToList();
            bool ready = portA.Count == 1 && portB.Count == 1 && VesselDocking.Ready(portA[0], portB[0], out _);

            // the size: a 3 x 3 hatch on a third vessel is never ready against a 2 x 2 one
            var c3 = Box("Big", 6, 3, big, ax, up, az, out bool p3); var portC = VesselDocking.Ports(c3).ToList();
            string why3 = ""; bool sizeNo = p3 && portC.Count == 1 && portC[0].Size == 3 && !VesselDocking.Ready(portA[0], portC[0], out why3) && why3.Contains("size");
            Vessels.Remove(c3);
            Check(ready && sizeNo && portA[0].Size == 2 && (portA[0].C - new V3(4, 1.5, 1.5)).Len < 1e-9,
                  $"a 2 x 2 Docking Hatch is one 2 m port docking on its middle (cell {portA[0].C.X} {portA[0].C.Y} {portA[0].C.Z}); against a 3 x 3 one: '{why3}'");

            // docking: held ready for half a second they join; the ship's hatch, turned and rolled, is still one whole 2 x 2 hatch
            for (int i = 0; i < 8 && Vessels.All.Count > 1; i++) VesselDocking.Tick(.1);
            var v = Vessels.All.Count == 1 ? Vessels.All[0] : null;
            if (v == null) { Check(false, $"the two Docking Hatches dock ({Vessels.All.Count} vessels)"); return; }
            // the ship's hatch lands in the cells in front of the station's (x = 5), its room beyond (x = 6..8)
            var mainB = CubePlanet.Electric.MainPart(v.At(5, 1, 1)); var partsB = VesselEditing.Parts(v, 5, 2, 2);
            bool whole = v == a && partsB.Count == 4 && partsB.All(q => q.x == 5 && q.y is 1 or 2 && q.z is 1 or 2) && BlockStates.EntityOrNew(mainB, hatch) != null
                         && Math.Abs(HatchBehavior.Normal(mainB).X + 1) < 1e-9 && partsB.Count(q => v.Entity(q.x, q.y, q.z) != null) == 1;
            bool bothDocked = VesselPhysics.Get(v).Ports.Count == 2 && VesselPhysics.Get(v).Ports.All(p => VesselDocking.Docked(v, p.x, p.y, p.z, p.n));
            Check(whole && bothDocked, $"docked (the ship turned round and rolled): its hatch is still one 2 x 2 hatch facing the station's, its main part at {mainB.X} {mainB.Y} {mainB.Z}, both ports docked");

            // the station's hatch opens at once (behind it only the small closed space between the two); the ship's is held by 0.5 against
            // about 1 bar, clicked again it equalises and opens: one room
            Ticks(12); var rA = GasRooms.Around(v.At(2, 2, 2)); var rB = GasRooms.Around(v.At(7, 2, 2));
            VesselEditing.Use(v, 4, 2, 2); bool aOpen = HatchBehavior.IsOpen(CubePlanet.Electric.MainPart(v.At(4, 2, 2)));
            Ticks(25);
            VesselEditing.Use(v, 5, 2, 2); bool bHeld = !HatchBehavior.IsOpen(mainB); VesselEditing.Use(v, 5, 2, 2);
            int t = 0; while (!HatchBehavior.IsOpen(mainB) && t < 400) { Ticks(1); t++; }
            Ticks(25); var one = GasRooms.Around(v.At(2, 2, 2));
            bool joined = one != null && one == GasRooms.Around(v.At(7, 2, 2)) && GasRooms.Around(v.At(5, 2, 2)) == one;
            Check(rA != null && rB != null && rA != rB && aOpen && bHeld && HatchBehavior.IsOpen(mainB) && joined,
                  $"the station's hatch opens straight away (a small closed space behind it); the ship's, held by its 0.5 bar, equalises in {t / 10.0:0.0} s and opens: one room through both hatches ({one?.Volume:0} m^3, {one?.Bar:0.000} bar)");

            // undocking is refused while they are open
            int off = VesselDocking.Undock(v); string refused = VesselDocking.UndockRefused ?? "";
            Check(off == 0 && Vessels.All.Count == 1 && refused.Contains("close the hatches"), $"undocking with the hatches open is refused ('{refused}')");

            // both shut: two rooms again; then they undock, pushed apart, each hatch whole
            VesselEditing.Use(v, 4, 2, 2); VesselEditing.Use(v, 5, 2, 2); Ticks(60);
            var r1 = GasRooms.Around(v.At(2, 2, 2)); var r2 = GasRooms.Around(v.At(7, 2, 2));
            if (r2 != null) { r2.Liquid = Id("liquid_oxygen"); r2.Water = 3; } double m1 = r1?.Mol ?? 0, m2 = r2?.Mol ?? 0;
            off = VesselDocking.Undock(v);
            // both keep the grid: the station is the one with cell 4 1 1, the ship the one with 5 1 1
            var st = Vessels.All.FirstOrDefault(o => o.Get(4, 1, 1) == hatch); var sh = Vessels.All.FirstOrDefault(o => o.Get(5, 1, 1) == hatch);
            bool apart = off == 1 && st != null && sh != null && st != sh && VesselEditing.Parts(st, 4, 1, 1).Count == 4 && VesselEditing.Parts(sh, 5, 1, 1).Count == 4;
            double rel = apart ? M.Dot(sh.Vel - st.Vel, st.DirToWorld(new V3(1, 0, 0))) : 0;
            Check(r1 != null && r2 != null && r1 != r2 && apart && rel > 0,
                  $"shut, the rooms part ({r1?.Bar:0.000} and {r2?.Bar:0.000} bar) and the two undock (the hulls touching round the hatches come apart too), the ship moving off at {rel:0.000} m/s, each hatch whole{(off == 0 ? $" (not undocked: '{VesselDocking.UndockRefused}')" : "")}");
            if (apart)
            {   // saved the moment they came apart, before their valves have found their rooms again: what is in them is saved too
                GasRooms.Load(System.Text.Json.Nodes.JsonNode.Parse(GasRooms.Save().ToJsonString())); string twice = GasRooms.Save().ToJsonString(); GasRooms.Load(System.Text.Json.Nodes.JsonNode.Parse(twice)); Ticks(40);
                var s1 = GasRooms.Around(st.At(2, 2, 2)); var s2 = GasRooms.Around(sh.At(7, 2, 2));
                Check(s1 != null && s2 != null && Math.Abs(s1.Mol - m1) < 1e-6 * m1 && Math.Abs(s2.Mol - m2) < .02 * m2 && Math.Abs(s2.Water - 3) < 1e-6 && s2.Holds == Id("liquid_oxygen"),
                      $"saved and loaded the moment after undocking: the station keeps {s1?.Mol:0.0} of {m1:0.0} mol, the ship {s2?.Mol:0.0} of {m2:0.0} mol and {s2?.Water:0.0} of 3 eighths of liquid oxygen");
                // docked again, both hatches open, shut and undocked in the same moment: each leaves with its share of the air
                if (s2 != null) { s2.Water = 0; s2.Liquid = 0; } var po = VesselDocking.Ports(st).First(); var ps = VesselDocking.Ports(sh).First(); sh.Pos += po.Face - ps.Face; var v2 = VesselDocking.Dock(po, ps, out string whyD);
                if (v2 == null) { Check(false, "docked again: " + whyD); return; }
                Ticks(12); foreach (int hx in new[] { 4, 5 }) { var mp = CubePlanet.Electric.MainPart(v2.At(hx, 2, 2)); VesselEditing.Use(v2, hx, 2, 2); if (!HatchBehavior.IsOpen(mp)) VesselEditing.Use(v2, hx, 2, 2); for (int w = 0; w < 400 && !HatchBehavior.IsOpen(mp); w++) Ticks(1); Ticks(25); }
                var all = GasRooms.Around(v2.At(2, 2, 2)); bool same = all != null && all == GasRooms.Around(v2.At(7, 2, 2)); double mA = all?.Mol ?? 0, bar = all?.Bar ?? 0;
                foreach (int hx in new[] { 4, 5 }) HatchBehavior.CloseNow(CubePlanet.Electric.MainPart(v2.At(hx, 2, 2)));
                for (int w = 0; w < 100 && new[] { 4, 5 }.Any(hx => HatchBehavior.IsOpen(CubePlanet.Electric.MainPart(v2.At(hx, 2, 2)))); w++) BlockActions.Tick(.1); // (the leaves swing shut; the rooms have not noticed yet)
                int o2 = VesselDocking.Undock(v2); Ticks(40); var st2 = Vessels.All.FirstOrDefault(o => o.Get(4, 1, 1) == hatch); var sh2 = Vessels.All.FirstOrDefault(o => o.Get(5, 1, 1) == hatch);
                var t1 = st2 == null ? null : GasRooms.Around(st2.At(2, 2, 2)); var t2 = sh2 == null ? null : GasRooms.Around(sh2.At(7, 2, 2));
                Check(same && o2 == 1 && t1 != null && t2 != null && t1 != t2 && Math.Abs(t1.Bar / bar - 1) < .01 && Math.Abs(t2.Bar / bar - 1) < .01, $"hatches shut and undocked in the same moment ({o2} {VesselDocking.UndockRefused}, one room before: {same}): {t1?.Bar:0.000} bar in the station, {t2?.Bar:0.000} in the ship ({bar:0.000} before), {t1?.Mol + t2?.Mol:0} of {mA:0} mol");
                // only docking ports let go: docked once more, two blocks built across the join (one on each roof, side by side) hold the two
                // together and undocking is refused; taken off again, it undocks
                if (t1 != null && t2 != null)
                {
                    Vessel Redock() { var s0 = Vessels.All.FirstOrDefault(o => o.Get(4, 1, 1) == hatch); var s1 = Vessels.All.FirstOrDefault(o => o.Get(5, 1, 1) == hatch); if (s0 == null || s1 == null || s0 == s1) return null; var q1 = VesselDocking.Ports(s0).First(); var q2 = VesselDocking.Ports(s1).First(); s1.Pos += q1.Face - q2.Face; return VesselDocking.Dock(q1, q2, out _); }
                    var v3 = Redock(); int touchN = v3 != null && v3.Seams.Count == 1 ? v3.Seams[0].Touch?.Count ?? -1 : -1; bool touchKept = touchN == 25;
                    int o3 = 0, o4 = 0; string whyB = "";
                    if (v3 != null) { v3.Set(4, 5, 2, wall); v3.Set(5, 5, 2, wall); o3 = VesselDocking.Undock(v3); whyB = VesselDocking.UndockRefused ?? ""; v3.Set(4, 5, 2, 0); v3.Set(5, 5, 2, 0); o4 = VesselDocking.Undock(v3); }
                    Check(touchKept && o3 == 0 && whyB.Contains("built across") && o4 == 1 && Vessels.All.Count == 2,
                          $"two blocks built across a docking hold it ({o3} off: '{whyB}'); taken off, it undocks ({o4} off); the docking kept {touchN} touching faces (25: the 5 x 5 walls)");
                    // docked again and the ship's hatch broken off: it can't undock; its wall against the station mined away, it comes off on its own,
                    // with no seam left and each its name back
                    var v4 = Redock(); int all4 = v4?.Count ?? 0; bool broken = false; int o5 = -1; string why5 = ""; var removed = new List<(int x, int y, int z)>();
                    if (v4 != null)
                    {
                        foreach (var q in VesselEditing.Parts(v4, 5, 1, 1).ToList()) v4.Set(q.x, q.y, q.z, 0);
                        broken = VesselDocking.Broken(v4); o5 = VesselDocking.Undock(v4); why5 = VesselDocking.UndockRefused ?? "";
                        foreach (var c in v4.Cells().Where(c => c.x == 5).ToList()) { v4.Set(c.x, c.y, c.z, 0); removed.Add((c.x, c.y, c.z)); }
                        VesselSplit.SplitAround(v4, removed);
                    }
                    var names = Vessels.All.Select(o => o.Name).OrderBy(q => q).ToList();
                    Check(broken && o5 == 0 && why5.Contains("broken") && Vessels.All.Count == 2 && Vessels.All.All(o => o.Seams.Count == 0) && names.SequenceEqual(new[] { "Ship", "Station" }),
                          $"with its hatch broken a docked ship can't undock ('{why5}'); mined free it comes off ({Vessels.All.Count} vessels: {string.Join(", ", Vessels.All.Select(o => $"{o.Name} {o.Count} seams {o.Seams.Count}"))})");
                }
            }
        }
        finally { P.on = onWas; Vessels.Clear(); GasRooms.Reset(); }
    }
}
