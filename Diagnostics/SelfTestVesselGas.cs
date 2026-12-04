namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 4a: gas machines on vessels. Outside a cabin on a vessel in orbit, a gas compressor powered by a fuel cell
    // (hydrogen and oxygen from tanks touching it: there is no air out there) takes oxygen from a tank through gas pipes and fills the
    // cabin through its valve
    static void VesselGasTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Gas Cabin", Asleep = true, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            void Put(int x, int y, int z, string n, string facing = null)
            {
                int id = Id(n); var d = DEFS[id]; int st = 0;
                if (facing != null && d.State.Find("facing") is { } f) st = (int)f.With(0, Array.IndexOf(f.Values, facing));
                v.Set(x, y, z, id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            }
            int stone = Id("stone");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++) for (int z = 0; z <= 6; z++)
                        if (x == 0 || x == 6 || y == 0 || y == 6 || z == 0 || z == 6) v.Set(x, y, z, stone);
            Put(6, 3, 3, "valve");
            Put(7, 3, 3, "gas_compressor", "west"); Put(8, 3, 3, "gas_pipe"); Put(9, 3, 3, "gas_pipe"); Put(10, 3, 3, "tank");
            Put(7, 3, 4, "fuel_cell"); Put(7, 3, 5, "tank"); Put(7, 4, 4, "tank");
            Vessels.Add(v);
            BlockEntity E(int x, int y, int z) => BlockStates.Entity(v.At(x, y, z));
            var o2 = E(10, 3, 3); o2.SetNum("gas", Gas.Oxygen); o2.SetNum("mol", 1000);
            var h2 = E(7, 3, 5); h2.SetNum("gas", Gas.Hydrogen); h2.SetNum("mol", 500);
            var o2f = E(7, 4, 4); o2f.SetNum("gas", Gas.Oxygen); o2f.SetNum("mol", 500);
            var gc = E(7, 3, 3); gc.SetNum("target", 1); gc.SetNum("on", 1);
            var room = GasRooms.Form(v.At(6, 3, 3));
            Check(room != null && room.Mol == 0 && GasNet.Reach(v.At(8, 3, 3), v.At(7, 3, 3), Gas.Oxygen).Count == 1,
                  $"a cabin on a vessel in orbit with a valve, a gas compressor at it and gas pipes from its back to an oxygen tank ({room?.Describe() ?? "no room"})");
            if (room == null) return;
            Ticks(300);
            double moved = 1000 - new TankStore(o2).Mol, inRoom = room.Mol, usedH2 = 500 - new TankStore(h2).Mol, usedO2 = 500 - new TankStore(o2f).Mol;
            Check(GasRooms.All.ContainsKey(room.Key) && moved > 900 && Math.Abs(moved - inRoom) < 1e-6 && room.Gas == Gas.Oxygen && usedH2 > 0 && Math.Abs(usedO2 - usedH2 / 2) < 1e-6,
                  $"the compressor, run by a fuel cell ({usedH2:0.00} mol of hydrogen and {usedO2:0.00} of oxygen from its tanks, no air out here), moves {moved:0} mol of oxygen " +
                  $"through the pipes into the cabin: {inRoom:0} mol, {room.Bar:0.000} bar ({gc.Num("power"):0.0} E/s at the end)");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); }
    }
}
