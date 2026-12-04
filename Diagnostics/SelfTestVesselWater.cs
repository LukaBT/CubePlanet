namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 4b: water on vessels. Two water tanks on a vessel in free fall joined by liquid pipes and a pipe valve:
    // with no felt gravity only the gas pressure moves the water, from the tank at 2 bar into the one at 1 bar until the two pressures
    // meet; an electrolyzer on the same pipes splits water from the first tank into hydrogen
    static void VesselWaterTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Water Test", Asleep = false, Sas = false }; // awake: in free fall (no physics steps here: it stays put)
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            void Put(int x, int y, int z, string n, string facing = null)
            {
                int id = Id(n); var d = DEFS[id]; int st = 0;
                if (facing != null && d.State.Find("facing") is { } f) st = (int)f.With(0, Array.IndexOf(f.Values, facing));
                v.Set(x, y, z, id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            }
            int wall = Id("tank_wall");
            void Tank(int z0) { for (int x = 0; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = z0; z <= z0 + 4; z++) if (x == 0 || x == 4 || y == 0 || y == 4 || z == z0 || z == z0 + 4) v.Set(x, y, z, wall); }
            Tank(0); Tank(8); Put(2, 2, 4, "valve"); Put(2, 2, 8, "valve");
            Put(2, 2, 5, "liquid_pipe"); Put(2, 2, 6, "liquid_pipe_valve", "north"); Put(2, 2, 7, "liquid_pipe");
            Put(3, 2, 7, "liquid_pipe"); Put(4, 2, 7, "electrolyzer", "east"); Put(5, 2, 7, "tank"); Put(4, 3, 7, "battery");
            var pv = BlockStates.EntityOrNew(v.At(2, 2, 6), v.Get(2, 2, 6)); pv.SetNum("closed", 1);
            Vessels.Add(v);
            var a = GasRooms.Form(v.At(2, 2, 8)); var b = GasRooms.Form(v.At(2, 2, 4));
            if (a == null || b == null) { Check(false, "two water tanks on a vessel form rooms"); return; }
            int put = a.PutLiquid(120); a.SetAir(2); b.SetAir(1); // 15 m3 of water under 2 bar of air, an empty tank at 1 bar
            double gFree = WaterMachines.G(a.Valve); v.Asleep = true; double gRest = WaterMachines.G(a.Valve), gPlanet = WaterMachines.G0 * GravK(a.Valve.Center.Len); v.Asleep = false;
            Check(put == 120 && a.Water == 120 && a.AcceptsLiquid(Water) && gFree < 1e-3 && Math.Abs(gRest - gPlanet) < 1e-3 * gPlanet,
                  $"a water tank on a vessel takes a pool ({put} units, {a.Bar:0.00} bar above it); the gravity it feels: {gFree:0.000000} m/s2 in free fall, {gRest:0.00} resting on the ground (the planet's there)");
            var bat = BlockStates.EntityOrNew(v.At(4, 3, 7), v.Get(4, 3, 7)); var el = BlockStates.EntityOrNew(v.At(4, 2, 7), v.Get(4, 2, 7)); var h2 = BlockStates.EntityOrNew(v.At(5, 2, 7), v.Get(5, 2, 7));
            bat.SetNum("energy", BatteryBehavior.Capacity);
            pv.SetNum("closed", 0); Ticks(300);
            // what the electrolyzer took: whole units into its own tank, split from there (9 kg of water a kg of hydrogen)
            double taken = 120 - a.Water - b.Water, split = el.Num("made_kg") * 9 / 125 + el.Num("water");
            Check(b.Water > 40 && Math.Abs(a.Bar - b.Bar) < .03 && Math.Abs(taken - Math.Round(taken)) < 1e-9 && taken >= 1 && Math.Abs(taken - split) < 1e-6,
                  $"in free fall only pressure moves it: through the pipe valve {b.Water:0} units went from the 2 bar tank to the 1 bar one, until they meet " +
                  $"({a.Bar:0.000} and {b.Bar:0.000} bar); the other {taken:0} went to the electrolyzer ({split:0.000} split or in it)");
            Check(el.Num("made_kg") > 0 && new TankStore(h2).Gas == Gas.Hydrogen && new TankStore(h2).Mol > 0,
                  $"an electrolyzer on the same pipes splits the first tank's water: {el.Num("made_kg") * 1000:0} g of hydrogen in its tank ({el.Num("status")} status)");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); }
    }
}
