namespace CubePlanet;

/// <summary>--machines [WORLD ...]: every machine set to work with all it needs on the ground of each world, and on a ship in orbit there: what it does in half a minute and what it says.</summary>
public static class MachineWorlds
{
    /// <summary>One machine with what it needs round it; Made: what tells that it worked.</summary>
    sealed class Rig { public string Name; public Func<Kit, Func<double>> Set; public double Secs = 30; public bool Fed; }
    /// <summary>A patch of ground, or a ship's grid: blocks put, things put into them.</summary>
    public sealed class Kit
    {
        public Vessel V; public Func<int, int, int, BlockPos> At; static int Id(string n) => GameAssets.BlockReg.Id(n); static int Item(string n) => GameAssets.ItemReg.Id(n);
        public BlockEntity Put(int x, int y, int z, string block, string facing = null)
        {
            int id = Id(block); var d = DEFS[id]; var ff = d.State.Find("facing"); int st = facing != null && ff != null ? (int)ff.With(0, Array.IndexOf(ff.Values, facing)) : 0; var p = At(x, y, z);
            if (V != null) { V.Set(x, y, z, id, st, d.State.Entity.Count > 0 && d.Parts.Length == 0 ? new BlockEntity(default, id, d.State) : null); BEH[id]?.OnPlace(V.At(x, y, z), id); return V.Entity(x, y, z); }
            p.Set(id, st); BEH[id]?.OnPlace(p, id); BlockActions.NotifyNeighbors(p); return BlockStates.EntityOrNew(p, id);
        }
        public BlockEntity E(int x, int y, int z) => V != null ? V.Entity(x, y, z) : BlockStates.EntityOrNew(At(x, y, z), At(x, y, z).Id);
        public void Power(params (int x, int y, int z)[] at) { foreach (var (x, y, z) in at) Put(x, y, z, "battery").SetNum("energy", BatteryBehavior.Capacity * .5); EnergyNet.Changed(); }
        public BlockEntity Tank(int x, int y, int z, int gas, double mol) { var t = Put(x, y, z, "tank"); t.SetNum("gas", gas); t.SetNum("mol", mol); return t; }
        public BlockEntity Give(BlockEntity e, string inv, string item, int n, int slot = 0) { e.Inv(inv)[slot] = new ItemStack(Item(item), n); return e; }
        public static double Count(BlockEntity e, string inv) => e.Inv(inv)?.Where(s => s is { IsEmpty: false }).Sum(s => s.Count) ?? 0;
        public double Batteries() { double s = 0; foreach (var e in V != null ? V.Ents.Values.AsEnumerable() : BlockStates.entities.Values) if (BEH[e.BlockId] is BatteryBehavior) s += e.Num("energy"); return s; }
        /// <summary>Its batteries kept half full: a machine is tried here, not how long a battery lasts.</summary>
        public void Feed() { foreach (var e in V != null ? V.Ents.Values.AsEnumerable() : BlockStates.entities.Values) if (BEH[e.BlockId] is BatteryBehavior) e.SetNum("energy", BatteryBehavior.Capacity * .5); }
        /// <summary>A water tank of walls, 3 x 3 x 3 inside over (x, y, z), its valve there.</summary>
        public GasRoom Water(int x, int y, int z, int units) { for (int a = -2; a <= 2; a++) for (int b = 0; b <= 4; b++) for (int c = -2; c <= 2; c++) { bool wall = Math.Abs(a) == 2 || Math.Abs(c) == 2 || b is 0 or 4; if (!wall || a == 0 && b == 0 && c == 0) continue; Put(x + a, y + b, z + c, "tank_wall"); } Put(x, y, z, "valve"); var r = GasRooms.Form(At(x, y, z)); if (r == null) return null; r.Vent = false; r.SetAir(1); r.PutLiquid(units, Blocks.Water); return r; }
    }
    static readonly Rig[] Rigs =
    {
        new() { Name = "coal_generator", Set = k => { k.Give(k.Put(0, 0, 0, "coal_generator", "north"), "fuel", "coal", 20); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "coal_generator + O2 tank", Set = k => { k.Give(k.Put(0, 0, 0, "coal_generator", "north"), "fuel", "coal", 20); k.Tank(0, 1, 0, Gas.Oxygen, 1200); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "gas_turbine + CH4 tank", Set = k => { k.Put(0, 0, 0, "gas_turbine", "north"); k.Put(0, 1, 0, "liquid_methane_tank"); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "fuel_cell + H2", Set = k => { k.Put(0, 0, 0, "fuel_cell"); k.Tank(0, 1, 0, Gas.Hydrogen, 1000); k.Put(1, 0, 0, "heater"); var h = k.E(1, 0, 0); h.SetNum("on", 1); var f = k.E(0, 0, 0); k.Put(2, 0, 0, "electric_lamp").SetNum("mode", 1); double s = 0; return () => f.Num("power"); } },
        new() { Name = "fuel_cell + H2 + O2", Set = k => { k.Put(0, 0, 0, "fuel_cell"); k.Tank(0, 1, 0, Gas.Hydrogen, 1000); k.Tank(-1, 0, 0, Gas.Oxygen, 1000); k.Put(2, 0, 0, "electric_lamp").SetNum("mode", 1); k.Put(1, 0, 0, "copper_cable"); var f = k.E(0, 0, 0); return () => f.Num("power"); } },
        new() { Name = "solar_panel_small", Set = k => { k.Put(0, 1, 0, "solar_panel_small"); k.Put(0, 0, 0, "copper_cable"); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "wind_turbine", Set = k => { k.Put(0, 2, 0, "wind_turbine", "north"); k.Put(0, 2, 1, "generator", "south"); k.Power((0, 2, 2)); k.Put(0, 1, 0, "stone"); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "rtg", Set = k => { k.Put(0, 0, 0, "rtg"); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "small_reactor", Set = k => { k.Put(0, 0, 0, "small_reactor", "north").SetNum("on", 1); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; }, Secs = 60 },
        new() { Name = "furnace (coal)", Set = k => { var e = k.Put(0, 0, 0, "furnace", "north"); k.Give(e, "input", "sand", 9); k.Give(e, "fuel", "coal", 5); return () => Kit.Count(e, "output"); } },
        new() { Name = "furnace + O2 tank", Set = k => { var e = k.Put(0, 0, 0, "furnace", "north"); k.Give(e, "input", "sand", 9); k.Give(e, "fuel", "coal", 5); k.Tank(0, 1, 0, Gas.Oxygen, 1200); return () => Kit.Count(e, "output"); } },
        new() { Name = "electric_furnace", Set = k => { var e = k.Put(0, 0, 0, "electric_furnace", "north"); k.Give(e, "input", "sand", 9); k.Power((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1)); return () => Kit.Count(e, "output"); }, Secs = 150, Fed = true },
        new() { Name = "jaw_crusher", Set = k => { var e = k.Put(0, 0, 0, "jaw_crusher", "north"); k.Give(e, "input", "iron_ore", 9); k.Power((1, 0, 0)); return () => Kit.Count(e, "output"); } },
        new() { Name = "smelter + liquid O2", Set = k => { var e = k.Put(0, 0, 0, "smelter", "north"); k.Give(e, "input", "iron_ore", 9); k.Give(e, "input", "coal", 9, 1); k.Put(0, 1, 0, "liquid_oxygen_tank"); k.Put(0, 2, 0, "liquid_oxygen_tank"); k.Put(0, 3, 0, "liquid_oxygen_tank"); k.Power((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, -1, 0)); e.Inv("input")[0].Count = 64; e.Inv("input")[1].Count = 64; return () => Kit.Count(e, "output"); }, Secs = 90, Fed = true },
        new() { Name = "millstone (motor)", Set = k => { var e = k.Put(0, 0, 0, "millstone"); k.Give(e, "input", "iron_ore", 9); k.Put(1, 0, 0, "electric_motor", "west").SetNum("mode", 1); k.Power((2, 0, 0)); return () => Kit.Count(e, "output"); } },
        new() { Name = "gas_turbine + CH4 + O2 tank", Set = k => { k.Put(0, 0, 0, "gas_turbine", "north"); k.Put(0, 1, 0, "liquid_methane_tank"); k.Tank(-1, 0, 0, Gas.Oxygen, 1200); k.Power((1, 0, 0)); double b = k.Batteries(); return () => k.Batteries() - b; } },
        new() { Name = "millstone (cable)", Set = k => { var e = k.Put(0, 0, 0, "millstone"); k.Give(e, "input", "iron_ore", 9); k.Power((1, 0, 0)); return () => Kit.Count(e, "output"); } },
        new() { Name = "plate_mill, plates", Set = k => { var e = k.Put(0, 0, 0, "plate_mill"); e.SetNum("rods", 0); k.Give(e, "input", "steel_ingot", 16); k.Power((1, 0, 0), (-1, 0, 0)); return () => e.Inv("output")?.Where(s => s is { IsEmpty: false } && s.Def.IdName == "steel_plate").Sum(s => s.Count) ?? 0; }, Secs = 60, Fed = true },
        new() { Name = "plate_mill, rods", Set = k => { var e = k.Put(0, 0, 0, "plate_mill"); e.SetNum("rods", 1); k.Give(e, "input", "steel_ingot", 16); k.Power((1, 0, 0), (-1, 0, 0)); return () => e.Inv("output")?.Where(s => s is { IsEmpty: false } && s.Def.IdName == "steel_rod").Sum(s => s.Count) ?? 0; }, Secs = 60, Fed = true },
        new() { Name = "extractor + belt", Set = k => { k.Give(k.Put(0, 0, 2, "chest", "north"), "slots", "stone", 20); k.Put(0, 0, 1, "extractor", "north"); k.Put(0, 0, 0, "conveyor_belt", "north"); k.Put(0, 0, -1, "conveyor_belt", "north"); var c = k.Put(0, 0, -2, "chest", "south"); k.Power((1, 0, 1)); return () => Kit.Count(c, "slots"); } },
        new() { Name = "electrolyzer (water tank)", Set = k => { k.Water(0, 1, 0, 60); k.Put(0, 0, 0, "electrolyzer", "down"); var t = k.Tank(0, -1, 0, Gas.Hydrogen, 0); k.Power((1, 0, 0), (-1, 0, 0)); return () => t.Num("mol"); } },
        new() { Name = "air_separator", Set = k => { k.Put(0, 0, 0, "air_separator"); var t = k.Tank(0, 1, 0, Gas.Oxygen, 0); k.Power((1, 0, 0)); return () => t.Num("mol"); } },
        new() { Name = "gas_compressor (air in)", Set = k => { var c = k.Put(0, 0, 0, "gas_compressor", "north"); var t = k.Put(0, 0, -1, "tank"); c.SetNum("target", 10); c.SetNum("on", 1); k.Power((1, 0, 0)); return () => t.Num("mol"); } },
        new() { Name = "liquefier (O2)", Set = k => { k.Put(0, 0, 0, "liquefier", "north"); k.Tank(0, 0, 1, Gas.Oxygen, 1200); var t = k.Put(0, 1, 0, "liquid_oxygen_tank"); t.SetNum("fill", 0); k.Power((1, 0, 0), (-1, 0, 0)); return () => t.Num("fill"); } },
        new() { Name = "sabatier_reactor", Set = k => { k.Put(0, 0, 0, "sabatier_reactor", "north"); k.Tank(0, 0, 1, Gas.Hydrogen, 1200); k.Tank(0, 0, -1, Gas.CarbonDioxide, 1200); var t = k.Put(0, 1, 0, "liquid_methane_tank"); t.SetNum("fill", 0); k.Power((1, 0, 0), (-1, 0, 0)); return () => t.Num("fill"); } },
        new() { Name = "wheat, lit and wet", Set = k => { k.Put(0, 0, 0, "farmland"); Farming.SetMoisture(k.At(0, 0, 0), 7); k.Put(0, 1, 0, "wheat"); k.Put(1, 1, 0, "grow_light").SetNum("mode", 1); k.Power((2, 1, 0)); int id = GameAssets.BlockReg.Id("wheat"); return () => k.At(0, 1, 0).Id == id ? CropBehavior.AgeOf(id, k.At(0, 1, 0).State) : -1; }, Secs = 150 },
        new() { Name = "wheat, wet, no light", Set = k => { k.Put(0, 0, 0, "farmland"); Farming.SetMoisture(k.At(0, 0, 0), 7); k.Put(0, 1, 0, "wheat"); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) k.Put(x, 3, z, "stone"); int id = GameAssets.BlockReg.Id("wheat"); return () => k.At(0, 1, 0).Id == id ? CropBehavior.AgeOf(id, k.At(0, 1, 0).State) : -1; }, Secs = 150 },
        new() { Name = "sprinkler", Set = k => { k.Water(0, 2, 0, 100); k.Put(0, 1, 0, "liquid_pipe"); k.Put(1, 1, 0, "liquid_pipe"); k.Put(2, 1, 0, "sprinkler", "east"); k.Put(3, 0, 0, "farmland"); k.Power((2, 0, 0)); return () => Farming.MoistureAt(k.At(3, 0, 0)); } },
        new() { Name = "charger", Set = k => { var e = k.Put(0, 0, 0, "charger"); k.Give(e, "slot", "electric_drill", 1); k.Power((1, 0, 0)); double b = k.Batteries(); return () => b - k.Batteries(); } },
        new() { Name = "liquid_pump (tank to tank)", Set = k => { k.Water(0, 0, 0, 100); k.Put(0, -1, 0, "liquid_pipe"); k.Put(1, -1, 0, "liquid_pipe"); k.Put(2, -1, 0, "liquid_pipe"); k.Put(3, -1, 0, "liquid_pump", "east").SetNum("mode", 1); k.Put(4, -1, 0, "liquid_pipe"); k.Put(5, -1, 0, "liquid_pipe"); k.Put(6, -1, 0, "liquid_pipe"); var r = k.Water(6, 0, 0, 0); k.Power((3, -1, 1)); return () => r?.Water ?? -1; } },
        new() { Name = "drill rig", Set = k => { if (k.V != null) return null; var e = k.Put(0, 0, 0, "miner"); e.Inv("bit")[0] = new ItemStack(GameAssets.ItemReg.Id("drill_bit_3"), 1); e.Inv("pipes")[0] = new ItemStack(GameAssets.ItemReg.Id("drill_pipe"), 20); k.Put(1, 0, 0, "chest", "north"); k.Power((-1, 0, 0)); return () => e.Num("deep"); } },
    };
    /// <summary>What each did where: how much, and what it says.</summary>
    public static readonly Dictionary<(string rig, string world), (double n, string says)> Found = new();
    public static int Run(string[] worlds)
    {
        if (worlds.Length == 0) worlds = new[] { "earth", "mars", "moon", "venus", "titan", "europa" }; var table = new Dictionary<(string, string), string>(); var rows = Rigs.Select(r => r.Name).ToList(); var cols = new List<string>();
        foreach (string w in worlds)
        {
            Vessels.Clear(); GasRooms.Reset(); World.InitWorldData(0, 0, World.TerrainLatest, Universe.Find(w, out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); EnergyRules.Mult = EnergyRules.Normal; PlayerPhysics.P.on = false; Entities.DropsOn = false; Orrery.Step(new V3());
            LandingSite.Spot s = null; for (int i = 0; i < 400 && s == null; i++) if (LandingSite.Find(.05 + .02 * (i % 13), i * .31) is { Ok: true, Alt: > 3 } q) s = q; if (s == null) { Console.WriteLine($"MACHINES {w}: no flat ground"); continue; } bool Up() { Orrery.Step(s.Top); return M.Dot(M.Nrm(s.Top), M.Nrm(Sky.SUN)) > .8; } for (int i = 0; i < 72 && !Up(); i++) Sky.SetSun(i * Math.PI / 36);
            foreach (bool ship in new[] { false, true })
            {
                string col = ship ? w + " orbit" : w; if (ship && w is not ("earth" or "moon")) continue; cols.Add(col);
                foreach (var rig in Rigs)
                {
                    string res; try
                    {
                        Vessels.Clear(); GasRooms.Reset(); Kit k; if (ship) { V3 u = M.Nrm(s.Top), al = M.Nrm(M.Cross(u, new V3(.2, .9, .1))); double r = R + Math.Max(LaunchAutopilot.AirTop, 5000) * 1.3; var v = new Vessel { Name = "Bench", Ey = u, Ez = al, Ex = M.Cross(u, al), Pos = u * r, Sas = true, Asleep = false }; Vessels.Add(v); v.Vel = Turning.Against(u * r, al * Math.Sqrt(PlanetBody.Mu / r)); k = new Kit { V = v, At = (x, y, z) => v.At(x, y, z) }; }
                        else { V3 g = s.Top + M.Nrm(s.Top) * .5; BlockPos.TryAt(g.X, g.Y, g.Z, out var c0); Site(c0); k = new Kit { At = (x, y, z) => { c0.TryOffset(x, y + 2, z, out var p); return p; } }; }
                        var made = rig.Set(k); if (made == null) { table[(rig.Name, col)] = "-"; continue; } EnergyNet.Changed(); if (k.V != null) k.V.RefreshContents(); for (int i = 0; i < rig.Secs * 10; i++) { if (rig.Fed) k.Feed(); BlockActions.Tick(.1); if (k.V != null) VesselPhysics.Tick(.1); }
                        string what = rig.Name.Split(' ')[0].Split(',')[0]; var e = (k.V != null ? k.V.Ents.Values.AsEnumerable() : BlockStates.entities.Values).FirstOrDefault(q => DEFS[q.BlockId].IdName == what || what == "drill" && q.BlockId == GameAssets.BlockReg.Id("miner")); string says = e == null ? "" : BEH[e.BlockId]?.Describe(e) ?? ""; double n = made(); res = $"{n:0.##}"; Found[(rig.Name, col)] = (n, says); Console.WriteLine($"MACHINES {col,-12} {rig.Name,-28} {res,9}   {says[..Math.Min(150, says.Length)]}");
                    }
                    catch (Exception ex) { res = "CRASH"; Console.WriteLine($"MACHINES {col} {rig.Name}: CRASH {ex.GetType().Name} {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"); }
                    table[(rig.Name, col)] = res;
                }
            }
        }
        Console.WriteLine("MACHINES " + "".PadRight(28) + string.Concat(cols.Select(c => c.PadLeft(13)))); foreach (string r in rows) Console.WriteLine("MACHINES " + r.PadRight(28) + string.Concat(cols.Select(c => table.GetValueOrDefault((r, c), "").PadLeft(13)))); return 0;
    }
    /// <summary>The ground there loaded, flat and bare.</summary>
    static void Site(BlockPos c0)
    {
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) { int cx = (c0.X >> 5) + x, cy = (c0.Y >> 5) + y, cz = (c0.Z >> 5) + z; long key = ck(c0.B, c0.F, cx, cy, cz); if (!chunks.TryGetValue(key, out var c)) { c = new Chunk { key = key, band = c0.B, face = c0.F, cx = cx, cy = cy, cz = cz }; AddChunk(c); } ChunkGenerator.Ensure(c); c.built = true; }
        int stone = GameAssets.BlockReg.Id("stone"); for (int x = -8; x <= 12; x++) for (int z = -8; z <= 8; z++) for (int y = -1; y <= 9; y++) if (c0.TryOffset(x, y, z, out var p)) { BlockStates.entities.Remove(p.Key); if (y < 0 ? p.Id != stone : p.Id != 0) p.Set(y < 0 ? stone : 0); } WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); GrowLights.Lit.Clear(); BlockLights.All.Clear();
    }
}
