namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 14 step 4d: farms on vessels. Wheat on farmland in a sealed cabin in free fall grows, turns the cabin's carbon
    // dioxide into oxygen and gives off the water it drinks into the air, which the cabin's regulator condenses into a water tank; a
    // sprinkler fed from a water tank waters dry farmland on the vessel; a grow light on the vessel speeds up crops near it
    static void VesselFarmTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        double tickWas = Settings.SET.tick;
        try
        {
            Vessels.Clear(); Settings.SET.tick = 1;
            var v = new Vessel { Name = "Farm", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            void Put(int x, int y, int z, string n, string facing = null)
            {
                int id = Id(n); var d = DEFS[id]; int st = 0;
                if (facing != null && d.State.Find("facing") is { } f) st = (int)f.With(0, Array.IndexOf(f.Values, facing));
                v.Set(x, y, z, id, st, d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null);
            }
            BlockEntity E(int x, int y, int z) => BlockStates.EntityOrNew(v.At(x, y, z), v.Get(x, y, z));
            int stone = Id("stone"), wall = Id("tank_wall"), wheat = Id("wheat");
            void Shell(int x0, int y0, int z0, int x1, int y1, int z1, int id)
            {
                for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++)
                            if (x == x0 || x == x1 || y == y0 || y == y1 || z == z0 || z == z1) v.Set(x, y, z, id);
            }
            // the farm cabin (5 x 5 x 5 inside) with 9 wheat on farmland; its regulator valve has a liquid pipe to a water tank behind it
            Shell(0, 0, 0, 6, 6, 6, stone);
            for (int x = 2; x <= 4; x++) for (int z = 2; z <= 4; z++) { Put(x, 1, z, "farmland"); Put(x, 2, z, "wheat"); }
            Shell(1, 3, 1, 3, 5, 3, wall); Put(3, 4, 2, "valve"); // a small tank inside the cabin: its valve is also a wall of the cabin
            Put(3, 3, 6, "valve"); Put(3, 3, 7, "liquid_pipe"); Shell(1, 1, 8, 5, 5, 12, wall); Put(3, 3, 8, "valve");
            Put(6, 3, 3, "sea_lantern"); // (plants need light, and no sun comes in through stone)
            // a sprinkler below, fed from a second water tank, by dry farmland
            Shell(0, -14, 0, 4, -10, 4, wall); Put(4, -12, 2, "valve"); Put(5, -12, 2, "liquid_pipe"); Put(6, -12, 2, "sprinkler", "east");
            Put(6, -11, 2, "battery"); Put(7, -12, 2, "farmland"); Put(8, -12, 2, "farmland");
            Vessels.Add(v);
            var cabin = GasRooms.Form(v.At(3, 3, 6)); var tank = GasRooms.Form(v.At(3, 3, 8)); var src = GasRooms.Form(v.At(4, -12, 2));
            if (cabin == null || tank == null || src == null) { Check(false, "the farm vessel's cabin and tanks form rooms"); return; }
            var inner = GasRooms.Form(v.At(3, 4, 2));
            Check(inner != null && inner != cabin && inner.Free == 1 && GasRooms.Of(v.At(3, 4, 2)) == inner && GasNet.StoreAt(v.At(3, 4, 2)) == inner && GasRooms.Around(v.At(4, 4, 2)) == cabin,
                  $"a tank inside a cabin: its valve, also in the cabin's wall, forms the tank's own room ({inner?.Free:0} m3) and pipes at it reach the tank, not the cabin");
            for (int x = 2; x <= 4; x++) for (int z = 2; z <= 4; z++) Farming.SetMoisture(v.At(x, 1, z), 8);
            Farming.SetMoisture(v.At(7, -12, 2), 8); Farming.SetMoisture(v.At(8, -12, 2), 8); // wet until the sprinkler's turn (dry bare farmland turns back to dirt)
            cabin.SetAir(1); { var c = cabin.C; c.G[Substance.CO2] += 60; c.Equilibrate(cabin.Volume); cabin.Write(c); }
            cabin.Regulate = true; cabin.RegBar = .5; cabin.RegO2 = .1; // below what it holds: the regulator only condenses here
            int Stages() { int s = 0; for (int x = 2; x <= 4; x++) for (int z = 2; z <= 4; z++) s += CropBehavior.AgeOf(wheat, v.At(x, 2, z).State); return s; }
            int s0 = Stages(); double co0 = cabin.C.G[Substance.CO2], ox0 = cabin.C.G[Substance.O2], res0 = WaterSim.Reservoir;
            Ticks(900);
            int grown = Stages() - s0; double tookCO2 = co0 - cabin.C.G[Substance.CO2], gaveO2 = cabin.C.G[Substance.O2] - ox0;
            Check(grown >= 9 && Math.Abs(tookCO2 - Math.Min(co0, grown * Farming.CO2PerStage)) < 1e-6 && Math.Abs(gaveO2 - tookCO2) < 1e-6
                  && Math.Abs(tank.Water + cabin.Vapour - grown) < 1e-6 && tank.Water >= 1 && WaterSim.Reservoir == res0,
                  $"wheat in a sealed cabin in orbit grows {grown} stages in 90 s, turning {tookCO2:0.0} mol of carbon dioxide into as much oxygen; the {grown} units " +
                  $"of water it drank went into the air and the regulator condensed {tank.Water:0} into the water tank behind it ({cabin.Vapour:0.00} still in the air)");

            // the sprinkler
            src.PutLiquid(40); src.SetAir(1); E(6, -11, 2).SetNum("energy", BatteryBehavior.Capacity);
            Farming.SetMoisture(v.At(7, -12, 2), 0); Farming.SetMoisture(v.At(8, -12, 2), 0); Ticks(100);
            int m1 = Farming.MoistureAt(v.At(7, -12, 2)), m2 = Farming.MoistureAt(v.At(8, -12, 2));
            Check(m1 == 8 && m2 == 8 && Math.Abs(src.Water - (40 - 16)) < 1e-9,
                  $"a sprinkler on the vessel, fed from a water tank (its air's pressure pushes the water: nothing weighs anything here), waters dry farmland to {m1} and {m2} of 8 " +
                  $"({40 - src.Water:0} units from the tank; {BEH[Id("sprinkler")].Describe(E(6, -12, 2))})");

            // a grow light on the vessel speeds up crops within 4 blocks of it, on the same vessel only
            var lamp = v.At(3, 5, 3); GrowLights.Lit[lamp.Key] = lamp; var near = v.At(3, 2, 3);
            double boost = GrowLights.Boost(near); bool planet = BlockPos.TryAt(C.x, C.y, C.z, out var wp) && GrowLights.Boost(wp) == 1;
            GrowLights.Lit.Clear();
            Check(boost == 2 && planet, $"a lit grow light aboard makes crops near it on the vessel grow twice as fast ({boost:0}x), not planet crops at the same numbers");

            // a plant aboard is drawn from both sides: its two crossed quads each both ways round (the pipeline culls back faces: one way only,
            // a quarter of the directions round it saw nothing)
            var pv = new Vessel { Name = "Pot", Asleep = true, Pos = new V3(0, World.R + 3000, 0), Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1) };
            pv.Set(0, 0, 0, Id("stone")); pv.Set(0, 1, 0, Id("poppy"));
            var pq = VesselMesh.Build(pv).Where(q => Math.Abs(M.Dot(q.N, new V3(0, 1, 0))) < .1 && (q.A + q.C).Y * .5 > 1).ToList();
            int seen = 0; foreach (var look in new[] { new V3(1, 0, 0), new V3(-1, 0, 0), new V3(0, 0, 1), new V3(0, 0, -1), M.Nrm(new V3(1, 0, 1)), M.Nrm(new V3(-1, 0, -1)), M.Nrm(new V3(1, 0, -1)), M.Nrm(new V3(-1, 0, 1)) })
                if (pq.Count(q => M.Dot(q.N, look) < -.01) >= 1) seen++; // a quad facing the eye looking along look
            Check(pq.Count == 4 && seen == 8, $"a poppy aboard: {pq.Count} quads (its 2 crossed quads both ways round), seen from {seen} of 8 directions round it");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); GrowLights.Lit.Clear(); Settings.SET.tick = tickWas; }
    }
}
