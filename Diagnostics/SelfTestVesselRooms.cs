namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 3: rooms in vessels. A cabin with a valve in orbit is a room (vacuum outside: it closes empty), holds the
    // air put in it, keeps it when the cabin splits off into a vessel of its own, is saved and loaded with it, and leaks out through a hole
    static void VesselRoomsTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_vessel_rooms_" + Environment.ProcessId);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Cabin", Asleep = true, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            int stone = Id("stone"), valveId = Id("valve");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++)
                        if (x == 0 || x == 6 || y == 0 || y == 6 || z == 0 || z == 6) v.Set(x, y, z, stone);
            for (int x = -10; x <= -2; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++) v.Set(x, y, z, stone); // a heavier part ...
            v.Set(-1, 3, 3, stone); // ... held on by one block
            v.Set(6, 3, 3, valveId, 0, new BlockEntity(default, valveId, DEFS[valveId].State));
            Vessels.Add(v);
            var valve = v.At(6, 3, 3); var r = GasRooms.Form(valve); var inside = v.At(3, 3, 3);
            Check(r != null && Math.Abs(r.Free - 125) < 1e-9 && r.Mol == 0 && r.Outside == 0 && r.HasWeak && Math.Abs(r.WeakRating - 1.5) < 1e-9 && GasRooms.Around(inside) == r && Atmosphere.At(inside).Indoor,
                  $"a cabin with a valve in a vessel in orbit is a room: {r?.Free:0} m3, closed empty (vacuum outside), its stone walls hold {r?.WeakRating:0.0} bar ({r?.Describe() ?? "no room"})");
            if (r == null) return;
            r.SetAir(1); Ticks(30);
            Check(All(r) && Math.Abs(r.Bar - 1) < 1e-6 && !r.Leaking, $"filled with 1 bar of air it holds it ({r.Bar:0.000} bar after 3 s)");

            // the cabin splits off (the block holding it to the heavier part broken): its air goes with its valve into the new vessel
            int id0 = v.Id; VesselEditing.Break(v, -1, 3, 3); Ticks(30);
            var nv = Vessels.All.FirstOrDefault(q => q.Get(6, 3, 3) == valveId);
            var r2 = nv == null ? null : GasRooms.Of(nv.At(6, 3, 3));
            Check(Vessels.All.Count == 2 && nv != null && nv.Id != id0 && r2 != null && r2.Valve.V == nv.Id && Math.Abs(r2.Bar - 1) < 1e-6 && Math.Abs(r2.Free - 125) < 1e-9
                  && !GasRooms.All.Values.Any(q => q.Valve.V == id0),
                  $"split off into a vessel of its own, the cabin is still a room with its air ({(r2 == null ? "none" : $"{r2.Bar:0.000} bar in vessel {r2.Valve.V}")})");
            if (r2 == null) return;

            // saved and loaded with its vessel
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            int nid = nv.Id; WorldSave.SaveTo(dir, "vessel_rooms"); Vessels.Clear(); GasRooms.Reset();
            WorldSave.LoadInto(dir, restorePlayer: false); Ticks(30);
            var nv2 = Vessels.ById(nid); var r3 = nv2 == null ? null : GasRooms.Of(nv2.At(6, 3, 3));
            Check(r3 != null && r3.Cells != null && Math.Abs(r3.Bar - 1) < 1e-6 && GasRooms.Around(nv2.At(3, 3, 3)) == r3,
                  $"saved and loaded with its vessel, the room is found again with its air ({(r3 == null ? "none" : $"{r3.Bar:0.000} bar")})");
            if (r3 == null) return;

            // saved while leaking: loaded again it still leaks through the same hole, with the air it had (it was dropped on loading, and a
            // station's hall was a vacuum at once); plugged, it holds what is left; a save from before the holes were saved finds its hole
            nv2.At(3, 6, 3).Set(0); Ticks(1); double atSave = r3.Bar; bool wasLeaking = r3.Leaking;
            void Reload(bool oldSave)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                WorldSave.SaveTo(dir, "vessel_rooms"); Vessels.Clear(); GasRooms.Reset();
                if (oldSave)
                {
                    var wj = Path.Combine(dir, "world.json"); var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(wj));
                    foreach (var g in root["gas_rooms"].AsArray()) g.AsObject().Remove("hole_cells");
                    File.WriteAllText(wj, root.ToJsonString());
                }
                WorldSave.LoadInto(dir, restorePlayer: false); Ticks(12);
            }
            Reload(false);
            nv2 = Vessels.ById(nid); var r4 = nv2 == null ? null : GasRooms.All.Values.FirstOrDefault(q => q.Valve.V == nid);
            var hole = nv2?.At(3, 6, 3) ?? default;
            Check(wasLeaking && r4 != null && r4.Cells != null && r4.Leaking && r4.Holes == 1 && r4.HoleCells is { Count: 1 } hcs && hcs[0].Key == hole.Key && r4.Bar < atSave && r4.Bar > .01
                  && GasRooms.Around(nv2.At(3, 3, 3)) == r4 && Math.Abs(r4.Free - 125) < 1e-9,
                  $"saved while it leaks ({atSave:0.000} bar), it is loaded leaking through the same 1 m2 hole and goes on ({(r4 == null ? "dropped on loading" : $"{r4.Bar:0.000} bar, {r4.Holes} holes, {r4.Free:0} m3, leaking {r4.Leaking}")})");
            if (r4 == null || nv2 == null) return;
            nv2.At(3, 6, 3).Set(stone); Ticks(1); double plugged = r4.Bar; Ticks(10);
            Check(GasRooms.All.ContainsKey(r4.Key) && !r4.Leaking && plugged > .01 && Math.Abs(r4.Bar - plugged) < 1e-9, $"the hole plugged after loading, it is sealed again and holds what was left ({r4.Bar:0.000} bar)");
            r4.SetAir(1); Ticks(5); nv2.At(3, 6, 3).Set(0); Ticks(1); atSave = r4.Bar;
            Reload(true);
            nv2 = Vessels.ById(nid); var r5 = nv2 == null ? null : GasRooms.All.Values.FirstOrDefault(q => q.Valve.V == nid);
            Check(r5 != null && r5.Leaking && r5.HoleCells is { Count: 1 } hc5 && hc5[0].Key == nv2.At(3, 6, 3).Key && r5.Bar < atSave && Math.Abs(r5.Free - 125) < 1e-9,
                  $"a save from before holes were saved: loaded leaking, its hole found where the fill gets out ({(r5 == null ? "dropped on loading" : $"{r5.Holes} holes, {r5.Free:0} m3")})");
            if (r5 == null) return; r3 = r5;

            // a hole in its roof: the air rushes out into space and the room is gone
            r3.SetAir(1); Ticks(3); bool leaking = r3.Leaking; double mid = r3.Bar; Ticks(100);
            Check(leaking && mid < .9 && !GasRooms.All.ContainsKey(r3.Key) && !Atmosphere.At(nv2.At(3, 3, 3)).Indoor && Atmosphere.At(nv2.At(3, 3, 3)).IsVacuum,
                  $"a 1 m2 hole in its roof: it leaks ({mid:0.000} bar after 0.3 s) and is gone after 12 s, a vacuum inside");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        static bool All(GasRoom r) => GasRooms.All.ContainsKey(r.Key);
    }
}
