namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 3: rooms in vessels. A cabin with a valve in orbit is a room (vacuum outside: it closes empty), holds the
    // air put in it, keeps it when the cabin splits off into a vessel of its own, is saved and loaded with it, and leaks out through a hole
    static void VesselRoomsTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_vessel_rooms");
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

            // a hole in its roof: the air rushes out into space and the room is gone
            nv2.At(3, 6, 3).Set(0); Ticks(20); bool leaking = r3.Leaking; double mid = r3.Bar; Ticks(100);
            Check(leaking && mid < .9 && !GasRooms.All.ContainsKey(r3.Key) && !Atmosphere.At(nv2.At(3, 3, 3)).Indoor && Atmosphere.At(nv2.At(3, 3, 3)).IsVacuum,
                  $"a 1 m2 hole in its roof: it leaks ({mid:0.000} bar after 2 s) and is gone after 12 s, a vacuum inside");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        static bool All(GasRoom r) => GasRooms.All.ContainsKey(r.Key);
    }
}
