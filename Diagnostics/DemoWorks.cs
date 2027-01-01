namespace CubePlanet;

/// <summary>
/// The works of --demospaceport (VESSELS.md section 74): mines on drill rigs, a line for every metal, a hall that builds rocket parts out of them, a fuel plant with its tanks, and the nuclear power stations that drive it all.
/// Every line is sized from its recipes' own times and energy, so that each stage keeps up with the one before it.
/// </summary>
public static partial class DemoWorld
{
    // ---------- how many machines a line needs ----------
    /// <summary>What a line's ore gives and takes, a second.</summary>
    sealed class Flow { public readonly Dictionary<string, double> Out = new(), Fed = new(); public double Watts; /* each stage's machines: what they do, batches for a block of ore */ public readonly List<(string block, double batches, ProcRecipe recipe)> Steps = new(); }
    /// <summary>The line with as many machines at each stage (at x4) as so much ore a second needs, at most <paramref name="cap"/> of the kinds named there (what the power allows).</summary>
    static Line Sized(Line l, double ore, Dictionary<string, int> cap, out Flow flow)
    {
        string Name(int i) => GameAssets.ItemReg.Get(i).IdName; flow = new Flow(); var have = new Dictionary<string, double> { [l.Ore] = ore }; var stages = new List<Group[]>();
        foreach (var st in l.Stages)
        {
            var next = new Dictionary<string, double>(); var made = new List<Group>();
            foreach (var g in st)
            {
                if (g.Block == "chest") { foreach (var (k, v) in have) if (g.In == null || k == g.In) next[k] = next.GetValueOrDefault(k) + v; made.Add(g); continue; }
                int id = Id(g.Block); var e = new BlockEntity(default, id, DEFS[id].State); e.SetNum("boost", 2); var tops = (g.Top ?? Array.Empty<(string item, int stacks)>()).Select(t => t.item).ToHashSet();
                var r = IndustryBehavior.RecipesOf(id).FirstOrDefault(q => q.GasIn == 0 && q.In.Any(i => have.ContainsKey(Name(i.item)) && (g.In == null || Name(i.item) == g.In)) && q.In.All(i => have.ContainsKey(Name(i.item)) || tops.Contains(Name(i.item)))); if (r == null) continue;
                double share = 1.0 / st.Count(o => o.Block != "chest" && o.In == g.In), per = r.In.Where(i => have.ContainsKey(Name(i.item))).Min(i => have[Name(i.item)] / i.count) * share; var (time, draw) = IndustryBehavior.Pace(e, r);
                int n = Math.Max(1, (int)Math.Ceiling(per * time * 1.15)); if (cap != null && cap.TryGetValue(g.Block, out int most) && n > most) { n = most; per = Math.Min(per, n / time); }
                foreach (var (item, count) in r.In) if (!have.ContainsKey(Name(item))) flow.Fed[Name(item)] = flow.Fed.GetValueOrDefault(Name(item)) + per * count;
                foreach (var (item, count) in r.Out) if (Name(item) != "tailings" && (g.Out == null || Name(item) == g.Out)) next[Name(item)] = next.GetValueOrDefault(Name(item)) + per * count;
                flow.Steps.Add((g.Block, per / ore, r)); flow.Watts += per * time * draw * WaterMachines.JoulesPerE; made.Add(g with { N = n });
            }
            stages.Add(made.ToArray()); have = next;
        }
        foreach (var (k, v) in have) flow.Out[k] = v; return l with { Stages = stages.ToArray() };
    }

    // ---------- the metal works ----------
    const string Super = "superconductor_cable";
    /// <summary>North of the walkway, and south of it: the line, ore blocks a second.</summary>
    static readonly (string name, double ore)[] WorksA = { ("COPPER", .32), ("GOLD", .06), ("TIN", .04), ("ALUMINIUM", .1), ("IRON / STEEL", .1) }, WorksB = { ("LEAD / SILVER", .3), ("ZINC", .03), ("NICKEL", .08), ("TITANIUM", .05) };
    const int Pitch = 14, BusA = -5, BusB = 6;
    sealed class Works { public int Hub, West; public List<(string what, BlockEntity machine, BlockEntity chest)> Hall = new(); public List<Built> Lines = new(); public List<BlockEntity> Rigs = new(); public Dictionary<string, Flow> Flows = new(); public int Head; public BlockEntity CoalCrusher, LimeCrusher; }

    static void Superline(int xa, int xb, int y, int za, int zb) { for (int x = Math.Min(xa, xb); x <= Math.Max(xa, xb); x++) for (int z = Math.Min(za, zb); z <= Math.Max(za, zb); z++) { var p = At(x, y, z); if (p.Id == Id(Super)) continue; BlockStates.entities.Remove(p.Key); Cell(x, y, z, 0); Put(x, y, z, Super); } }
    internal static void PutAt(int x, int y, int z, string b, string facing = null) { BlockStates.entities.Remove(At(x, y, z).Key); Cell(x, y, z, 0); Put(x, y, z, b, facing); }
    static BlockEntity Extract(int x, int y, int z, string facing, string filter = null, double keep = 0, double limit = 0)
    { PutAt(x, y, z, "extractor", facing); var e = E(x, y, z); if (filter != null) e.SetNum("filter", GameAssets.ItemReg.Id(filter)); if (keep > 0) e.SetNum("keep", keep); if (limit > 0) e.SetNum("limit", limit); return e; }

    /// <summary>A body of ore in the ground under (x, z), from the surface down, as wide as a 9 m bit's shaft; a drill rig on it, its bit and pipes in it; a railing round the shaft.</summary>
    static BlockEntity Mine(int x, int z, string ore, int deep, string rig, (int x, int z)[] gaps)
    {
        int id = Id(ore), y0b = -deep; LoadBox(x - 6, x + 6, y0b - 2, 2, z - 6, z + 6); foreach (var (dx, dz) in DrillRigBehavior.Layer(4)) for (int y = -1; y >= y0b; y--) Cell(x + dx, y, z + dz, id);
        PutAt(x, 0, z, rig); var e = E(x, 0, z); e.Inv("bit")[0] = new ItemStack(GameAssets.ItemReg.Id("drill_bit_9"), 1); for (int k = 0; k * 64 < deep - 1 && k < 3; k++) e.Inv("pipes")[k] = new ItemStack(GameAssets.ItemReg.Id("drill_pipe"), Math.Min(64, deep - 1 - 64 * k)); e.SetNum("limit", deep);
        for (int k = -6; k <= 6; k++) foreach (var (px, pz, f) in new[] { (x + k, z - 6, "north"), (x + k, z + 6, "south"), (x - 6, z + k, "west"), (x + 6, z + k, "east") }) if (Math.Abs(k) < 6 && !gaps.Any(q => q.x == px && q.z == pz)) Put(px, 0, pz, "railing", f);
        return e;
    }

    /// <summary>A station of coal ore and coral sand (so many stacks of each) at x head, and from it, under the walkway, a row that fills the chests on top of every row of machines that takes coal or limestone.</summary>
    static (BlockEntity coal, BlockEntity lime) BuildSupply(List<CoalBranch> branches, int head, int stacks)
    {
        int It(string n) => GameAssets.ItemReg.Id(n);
        // the coal and limestone station and its row under the walkway (as in the metal works), on cable instead of generators
        Superline(branches.Min(b => b.Col) - 1, head + 6, -2, 1, 1); foreach (var b in branches) Superline(b.Col, b.Col, -2, b.D < 0 ? 0 : 1, b.D < 0 ? 1 : 2); Superline(head, head + 4, -2, 0, 0); for (int x = head; x <= head + 4; x++) Superline(x, x, -2, -1, -1);
        PutAt(head + 4, -1, -1, "chest", "south"); for (int i = 0; i < stacks; i++) E(head + 4, -1, -1).Inv("slots")[i] = new ItemStack(It("coal_ore"), 64);
        Extract(head + 3, -1, -1, "west"); PutAt(head + 2, -1, -1, "jaw_crusher", "south"); var coal = E(head + 2, -1, -1); coal.SetNum("boost", 2); Extract(head + 2, 0, -1, "up", "tailings"); PutAt(head + 2, 1, -1, "chest", "south");
        Extract(head + 1, -1, -1, "west", "coal"); PutAt(head, -1, -1, "chest", "south"); Extract(head, -1, 0, "south", limit: 512);
        PutAt(head + 4, -1, 1, "chest", "south"); for (int i = 0; i < stacks; i++) E(head + 4, -1, 1).Inv("slots")[i] = new ItemStack(It("coral_sand"), 64);
        Extract(head + 3, -1, 1, "west"); PutAt(head + 2, -1, 1, "jaw_crusher", "south"); var lime = E(head + 2, -1, 1); lime.SetNum("boost", 2); Extract(head + 1, -1, 1, "west", limit: 256); PutAt(head, -1, 1, "chest", "south");
        int west = branches.Min(b => b.Col); var feeds = branches.Select(b => b.Col).ToHashSet(); for (int x = head - 2; x >= west; x -= 2) PutAt(x, -1, 1, "chest", "south"); for (int x = head - 1; x > west; x -= 2) Extract(x, -1, 1, "west", keep: feeds.Contains(x + 1) ? 16 : 0, limit: 512);
        foreach (var b in branches)
        {
            int d = b.D, c = b.Col, ez = d < 0 ? 0 : 2; string dir = d < 0 ? "north" : "south"; Extract(c, -1, ez, dir, b.Filter, limit: 256); int z0b = ez + d; PutAt(c, -1, z0b, "conveyor_belt", dir); if (d < 0) { z0b += d; PutAt(c, -1, z0b, "conveyor_belt", dir); }
            for (int z = z0b + d; z != b.Zm; z += d) PutAt(c, 0, z, "conveyor_belt", dir); PutAt(c, 0, b.Zm, "chest", "south"); Extract(c, 1, b.Zm, "up", limit: 64); PutAt(c, 2, b.Zm, "chest", "south");
            for (int x = c + 1; x < b.Lx; x += 2) { Extract(x, 2, b.Zm, "east", limit: 64); if (x + 1 < b.Lx) PutAt(x + 1, 2, b.Zm, "chest", "south"); }
            for (int x = c + 1; x <= b.Lx - 1; x++) PutAt(x, 1, b.Zm, Super); PutAt(b.Lx - 1, 0, b.Zm, Super);
            for (int i = 0; i + 1 < b.N; i++) { int x = b.Lx + 2 * i + 1; Extract(x, 2, b.Zm, "east", limit: 64); PutAt(x, 1, b.Zm, Super); if (At(x, 0, b.Zm).Id == 0) PutAt(x, 0, b.Zm, Super); }
        }
        return (coal, lime);
    }

    static Works BuildWorks()
    {
        var w = new Works(); int It(string n) => GameAssets.ItemReg.Id(n); var cap = new Dictionary<string, int> { ["electrolysis_cell"] = 4 }; var branches = new List<CoalBranch>();
        void Row((string name, double ore)[] row, Line[] all, int bus, int outward)
        {
            for (int i = 0; i < row.Length; i++)
            {
                var src = all.First(q => q.Name == row[i].name);
                if (src.Name == "IRON / STEEL") { var s = src.Stages.ToArray(); src = src with { Stages = s[..^1] }; }
                cap["refiner"] = src.Name == "TITANIUM" ? 3 : 99; var l = Sized(src, row[i].ore, cap, out var fl); w.Flows[l.Name] = fl; int lx = 1 + i * Pitch, S = l.Stages.Length, zb0 = bus + outward * 4 * S;
                BuildMetalLine(l, lx, zb0, -outward, w.Lines, true);
                // its mine: the rig, an extractor from it onto a belt to the ore chest, a cable along the belt to the line's floor
                int zr = zb0 + outward * 9; string to = outward < 0 ? "south" : "north"; w.Rigs.Add(Mine(lx, zr, l.Ore, 60, row[i].ore > .15 ? "heavy_drill_rig" : "miner", new[] { (lx, zr - outward * 6), (lx + 1, zr - outward * 6) }));
                Extract(lx, 0, zr - outward, to, l.Ore); for (int z = zr - 2 * outward; z != zb0; z -= outward) Put(lx, 0, z, "conveyor_belt", to);
                for (int z = zr; z != zb0; z -= outward) Put(lx + 1, 0, z, Super); Superline(lx + 1, lx + 1, -1, zb0 + outward, zb0 + outward);
                // its coal and limestone
                int col = lx - 2; for (int k = 0; k < S; k++) { var tops = l.Stages[k].Where(g => g.Top != null).ToList(); if (tops.Count == 0) continue; var items = tops.SelectMany(g => g.Top.Select(t => t.item)).Distinct().ToList(); branches.Add(new CoalBranch { Line = l.Name, Filter = items.Count == 1 ? items[0] : null, Lx = lx, Zm = zb0 - outward * (4 * k + 2), D = outward, Col = col, N = tops.Sum(g => g.N) }); col -= 2; }
            }
        }
        Row(WorksA, RowA, BusA, -1); Row(WorksB, RowB, BusB, 1);
        int last = 1 + (Math.Max(WorksA.Length, WorksB.Length) - 1) * Pitch + 10, head = w.Head = last % 2 == 0 ? last + 1 : last;
        int west = w.West = branches.Min(b => b.Col); (w.CoalCrusher, w.LimeCrusher) = BuildSupply(branches, head, 4);
        // their mines, east of the station: coal north, limestone sand south; belts to its two chests
        int rx = head + 14; foreach (var (z, ore, s) in new[] { (-11, "coal_ore", -1), (11, "coral_sand", 1) })
        {
            w.Rigs.Add(Mine(rx, z, ore, 60, ore == "coal_ore" ? "heavy_drill_rig" : "miner", new[] { (rx - 6, z), (rx - 6, z + s) })); Extract(rx - 1, 0, z, "west", ore); for (int x = rx - 2; x > head + 5; x--) Put(x, 0, z, "conveyor_belt", "west"); for (int x = rx; x >= head + 6; x--) Put(x, 0, z + s, Super);
            // down into the ground at the end, into the station's chest from the side
            string to = s < 0 ? "south" : "north"; for (int k = z; k != 2 * s; k -= s) PutAt(head + 5, 0, k, "conveyor_belt", to); PutAt(head + 5, -1, 2 * s, "conveyor_belt", to); PutAt(head + 5, -1, s, "conveyor_belt", "west");
            for (int k = z + s; k != s * 3; k -= s) Put(head + 6, 0, k, Super); Superline(head + 6, head + 6, -1, 0, s * 3);
        }
        // the trunk that joins all of it: along both product rows, across at the station
        Superline(0, head + 6, -1, BusA + 1, BusA + 1); Superline(0, head + 6, -1, BusB - 1, BusB - 1); Superline(head + 6, head + 6, -1, BusA + 1, BusB - 1); Superline(head + 6, head + 6, -2, 0, 2);
        return w;
    }

    // ---------- the parts hall ----------
    /// <summary>What the hall makes, in pairs along its row (north, south of it): block, what it makes, what goes back into the row for the machines after it. A smelter and a mill take what is named.</summary>
    static readonly (string block, string what, string of, string and, bool part)[] HallMakes =
    {
        ("smelter", "nickel_steel_ingot", "steel_ingot", "nickel_ingot", true), ("plate_mill", "copper_rod", "copper_ingot", null, true), // (one alloy a pair: they are fed over the top)
        ("smelter", "bronze_ingot", "copper_ingot", "tin_ingot", true), ("plate_mill", "titanium_rod", "titanium_ingot", null, true), ("plate_mill", "steel_rod", "steel_ingot", null, true), ("plate_mill", "steel_plate", "steel_ingot", null, true),
        ("plate_mill", "steel_plate", "steel_ingot", null, true), ("plate_mill", "aluminium_rod", "aluminium_ingot", null, true), ("plate_mill", "bronze_rod", "bronze_ingot", null, true), ("plate_mill", "titanium_plate", "titanium_ingot", null, true),
        ("plate_mill", "aluminium_plate", "aluminium_ingot", null, true), ("plate_mill", "nickel_steel_plate", "nickel_steel_ingot", null, true), ("assembler", "bearing", null, null, true), ("assembler", "circuit_board", null, null, true),
        ("assembler", "hull_skin", null, null, false), ("assembler", "hull_frame", null, null, false), ("assembler", "tank_port", null, null, false), ("assembler", "methane_engine", null, null, false), ("assembler", "methane_vacuum_engine", null, null, false), ("assembler", "rocket_engine", null, null, false),
        ("assembler", "vacuum_engine", null, null, false), ("assembler", "propellant_tank", null, null, false), ("assembler", "reaction_wheel", null, null, false), ("assembler", "rcs_thruster", null, null, false),
        ("assembler", "decoupler", null, null, false), ("assembler", "side_decoupler", null, null, false), ("assembler", "nose_cone", null, null, false), ("assembler", "fin", null, null, false), ("assembler", "parachute", null, null, false), ("assembler", "drogue_parachute", null, null, false),
        ("assembler", "docking_hatch_1", null, null, false), ("assembler", "docking_hatch_3", null, null, false), ("assembler", "crew_capsule", null, null, false), ("assembler", "lander_cabin", null, null, false), ("assembler", "copper_coil", null, null, true), ("assembler", "landing_leg", null, null, false), ("assembler", "landing_leg_light", null, null, false),
        ("assembler", "pressure_hull", null, null, false), ("assembler", "pipe", null, null, false), ("assembler", "propellant_pump", null, null, false), ("assembler", "ladder", null, null, false), ("assembler", "tank_wall", null, null, false),
    };
    /// <summary>How many of it wait in its chest.</summary>
    static int Stock(string what, bool part) => part ? 16 : what switch { "hull_skin" => 1024, "crew_capsule" or "lander_cabin" => 2, "ladder" or "pipe" => 32, _ => what == "propellant_tank" ? 64 : 12 };
    /// <summary>The hall west of the metal works: belts bring it every line's products and coal; a row of chests carries them past its machines, no more than 4 of a kind in each; what is made of them stops at a stack or so of each, so that nothing eats all of a metal.</summary>
    static void BuildHall(Works w)
    {
        int west = w.West, hub = w.Hub = west - 7, pairs = HallMakes.Length / 2, n = 2 * pairs + 2; int X(int i) => hub - 2 * i;
        Superline(X(n), hub + 2, -1, 0, 0); for (int i = 0; i < n; i++) Superline(X(i), X(i), -1, -1, 1); Superline(hub + 2, hub + 2, -1, -2, 0); Superline(hub + 2, 0, -1, BusA + 1, BusA + 1); Superline(hub + 2, hub + 2, -1, BusA + 1, -2);
        foreach (var b in w.Lines)
        {   // out of its last product chest: across to the belt along the walkway
            var stock = E(b.Products[^1].x, 0, b.Products[^1].z).Inv("slots"); int si = 0; foreach (var o in w.Flows[b.L.Name].Out.Keys) stock[si++] = new ItemStack(GameAssets.ItemReg.Id(o), 64); // (a stack to begin with)
            if (b.L.Name == "ZINC") continue; bool north = b.D > 0; var (px, pz) = b.Products[^1]; int s = north ? 1 : -1; string to = north ? "south" : "north"; Extract(px, 0, pz + s, to, b.L.Name == "LEAD / SILVER" ? "silver_ingot" : null, limit: 48); for (int z = pz + 2 * s; z != (north ? -2 : 2); z += s) PutAt(px, 0, z, "conveyor_belt", to);
        }
        int east = w.Lines.Max(b => b.Products[^1].x); for (int x = east; x > hub; x--) { PutAt(x, 0, -2, "conveyor_belt", "west"); PutAt(x, 0, 2, "conveyor_belt", "west"); }
        PutAt(hub, 0, -2, "conveyor_belt", "south"); PutAt(hub, 0, -1, "conveyor_belt", "south"); PutAt(hub, 0, 2, "conveyor_belt", "north"); PutAt(hub, 0, 1, "conveyor_belt", "north");
        Extract(west - 1, -1, 1, "west", "coal", limit: 128); for (int x = west - 2; x > hub + 1; x--) PutAt(x, -1, 1, "conveyor_belt", "west"); PutAt(hub + 1, 0, 1, "conveyor_belt", "west");
        for (int i = 0; i < n; i++) PutAt(X(i), 0, 0, "chest", "south"); var feeds = Enumerable.Range(0, pairs).Select(k => 2 * k + 1).ToHashSet(); for (int i = 0; i + 1 < n; i++) Extract(X(i) - 1, 0, 0, "west", keep: feeds.Contains(i) ? 1 : 0, limit: 4);
        var recipes = IndustryBehavior.RecipesOf(Id("assembler")).ToList(); if (HallMakes.Length % 2 != 0) throw new Exception("the hall's machines stand in pairs");
        for (int m = 0; m < 2 * pairs; m++)
        {
            var (block, what, of, and, part) = HallMakes[m]; int side = m % 2 == 0 ? -1 : 1, x = X(2 * (m / 2) + 1), zm = 2 * side; string toward = side < 0 ? "north" : "south", back = side < 0 ? "south" : "north";
            Extract(x, 0, side, toward, of); PutAt(x, 0, zm, block, toward); var e = E(x, 0, zm); if (block == "assembler") { int ri = recipes.FindIndex(r => r.Out[0].item == GameAssets.ItemReg.Id(what)); if (ri < 0) throw new Exception("no recipe makes " + what); e.SetNum("recipe", ri); } else { e.SetNum("boost", 2); e.SetNum("rods", what.EndsWith("_rod") ? 1 : 0); }
            if (and != null)
            {   // the second of an alloy's two metals over the top, so that neither fills the machine alone
                Extract(x, 1, 0, "up", and); PutAt(x, 2, 0, "chest", "south"); Extract(x, 2, side, toward, limit: 64); PutAt(x, 2, zm, "chest", "south"); Extract(x, 1, zm, "down"); PutAt(x, 1, side, Super);
            }
            Extract(x - 1, 0, zm, "west", limit: Stock(what, part)); e.SetNum("most", Math.Min(16, Stock(what, part))); PutAt(x - 2, 0, zm, "chest", toward); if (part) Extract(x - 2, 0, side, back, limit: 4); w.Hall.Add((what, e, E(x - 2, 0, zm)));
            Put(x - 2, 0, zm + side, "sign", toward); E(x - 2, 0, zm + side).Text = GameAssets.ItemReg.Get(GameAssets.ItemReg.Id(what)).Name.ToUpperInvariant().Replace(" (", "\n(");
        }
    }

    // ---------- power ----------
    /// <summary>Power stations of one block of fuel each (<see cref="NuclearPlant"/>), rows of them from the site's (0, 0) on, 12 m apart: their water from a spring in the ground, their power over a cable on the turbines down to a row in the ground (z 8).</summary>
    static List<BlockEntity> PowerRow(int count)
    {
        var res = new List<BlockEntity>(); int bx = x0;
        for (int i = 0; i < count; i++)
        {
            x0 = bx + i * 12; NuclearPlant();
            // its tank is kept full by a pump under it, out of a well a spring feeds (four cooling towers let 36 kg of steam a second go)
            PutAt(-7, 0, -2, "valve"); GasRooms.Form(At(-7, 0, -2)); PutAt(-7, -1, -2, "liquid_pump", "up"); E(-7, -1, -2).SetNum("mode", 1); PutAt(-7, -2, -2, "liquid_pipe"); Cell(-7, -3, -2, Water, 8); foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Cell(-7 + dx, -3, -2 + dz, Id("concrete_grey"));
            Cell(-7, -4, -2, 0); Put(-7, -4, -2, "spring", "up"); E(-7, -4, -2).SetNum("rate", 1); Superline(-6, -6, -1, -2, 8);
            for (int z = 3; z <= 7; z++) Put(0, 2, z, Super); for (int y = 1; y >= 0; y--) Put(0, y, 7, Super); Superline(0, 0, -1, 7, 8);
            var r = E(0, 1, -1); BEH[r.BlockId].UiSet(r, "on", 1); res.Add(r);
        }
        x0 = bx; Superline(-6, (count - 1) * 12, -1, 8, 9); return res;
    }

    // ---------- rocket fuel ----------
    sealed class Fuel { public List<BlockEntity> Makers = new(); public List<(string name, GasRoom room, int liquid)> Tanks = new(); public BlockEntity Oven, Rig, Crusher; }
    /// <summary>A tank of tank walls with its lowest corner at (x, y, z), w x h x d outside, its valve in the wall at (vx, vy, vz), filled so far.</summary>
    internal static GasRoom TankBox(int x, int y, int z, int w, int h, int d, int vx, int vy, int vz, string liquid, double fill)
    {
        int wall = Id("tank_wall"); for (int i = 0; i < w; i++) for (int j = 0; j < h; j++) for (int k = 0; k < d; k++) Cell(x + i, y + j, z + k, i == 0 || i == w - 1 || j == 0 || j == h - 1 || k == 0 || k == d - 1 ? wall : 0);
        PutAt(vx, vy, vz, "valve"); var room = GasRooms.Form(At(vx, vy, vz)) ?? throw new Exception($"the {liquid} tank did not form"); room.Vent = false; room.SetAir(1); room.PutLiquid((int)(room.Free * 8 * fill), Id(liquid)); return room;
    }
    static void Bottles(int x0b, int x1b, int y, int z, int gas) { for (int x = x0b; x <= x1b; x++) { Put(x, y, z, "tank"); var t = E(x, y, z); t.SetNum("gas", gas); } }

    /// <summary>The fuel plant: water split by large electrolyzers, oxygen out of the air, both made liquid; methane out of coal and water; three tanks. From (0, 0) east, its cables in the ground.</summary>
    static Fuel BuildFuel(int cells, int airs)
    {
        var f = new Fuel(); int end = cells * 3;
        // the electrolyzers in a row (z 0): water at their backs (z 1), hydrogen out of their fronts (z -1), oxygen up (y 1)
        for (int i = 0; i < cells; i++) { Put(i * 3, 0, 0, "large_electrolyzer", "north"); f.Makers.Add(E(i * 3, 0, 0)); Put(i * 3, 1, 0, "gas_pipe"); }
        for (int x = 0; x <= end; x++) { Put(x, 0, 1, "liquid_pipe"); Put(x, 0, -1, "gas_pipe"); Put(x, 2, 0, "gas_pipe"); } for (int i = 0; i < cells; i++) Put(i * 3, 1, 0, "gas_pipe"); Superline(-1, end + 4, -1, -1, 0); Superline(-1, end + 4, -2, -1, -1);
        foreach (int x in new[] { 1, end / 2 / 3 * 3 + 1, end - 2 }) { Put(x, -1, 1, "liquid_pipe"); Cell(x, -2, 1, Water, 8); foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Cell(x + dx, -2, 1 + dz, Id("concrete_grey")); Cell(x, -3, 1, 0); Put(x, -3, 1, "spring", "up"); E(x, -3, 1).SetNum("rate", 4); }
        Bottles(2, 7, 0, -2, Gas.Hydrogen); Put(end + 1, 0, -1, "large_liquefier", "north"); var lh = E(end + 1, 0, -1); lh.SetNum("gas", 2); f.Makers.Add(lh);
        // its hydrogen into the first tank
        for (int z = -2; z >= -4; z--) Put(end + 1, 0, z, "liquid_pipe"); Put(end + 1, 1, -4, "liquid_pipe"); f.Tanks.Add(("LIQUID HYDROGEN", TankBox(end - 4, 0, -15, 11, 9, 11, end + 1, 1, -5, "liquid_hydrogen", .5), Id("liquid_hydrogen")));
        // the oxygen: the electrolyzers' and the air's on one pipe (z 6), liquefiers north of it, the units that take it out of the air south
        int zo = 6; Put(end, 1, 0, "gas_pipe"); Put(end, 1, 0, "gas_pipe"); for (int z = 1; z <= zo; z++) Put(end + 0, 2, z, "gas_pipe"); for (int y = 1; y >= 0; y--) Put(end, y, zo, "gas_pipe"); Cell(end, 1, 0, 0);
        for (int x = 0; x < end; x++) Put(x, 0, zo, "gas_pipe"); for (int i = 0; i < airs; i++) { Put(1 + 3 * i, 0, zo + 1, "large_air_separator"); f.Makers.Add(E(1 + 3 * i, 0, zo + 1)); } Bottles(14, 21, 0, zo + 1, Gas.Oxygen); Superline(-1, end + 4, -1, zo + 1, zo + 1); Superline(-1, -1, -1, 0, zo + 1); Superline(-1, end + 4, -1, zo - 1, zo - 1);
        for (int i = 0; i < 3; i++) { int x = end - 2 - 3 * i; Put(x, 0, zo - 1, "large_liquefier", "north"); var l = E(x, 0, zo - 1); l.SetNum("gas", 1); f.Makers.Add(l); } for (int x = end - 8; x <= end + 7; x++) Put(x, 0, zo - 2, "liquid_pipe"); Put(end + 7, 1, zo - 2, "liquid_pipe");
        f.Tanks.Add(("LIQUID OXYGEN", TankBox(end + 8, 0, zo - 7, 11, 9, 11, end + 8, 1, zo - 2, "liquid_oxygen", .5), Id("liquid_oxygen")));
        // methane: a coal mine, its crusher, an oven that gasifies it with steam and makes methane of the gas
        int xm = end + 10, zm = 18; f.Rig = Mine(xm - 24, zm, "coal_ore", 60, "miner", new[] { (xm - 18, zm), (xm - 18, zm + 1) }); Extract(xm - 23, 0, zm, "east", "coal_ore"); for (int x = xm - 22; x < xm - 6; x++) Put(x, 0, zm, "conveyor_belt", "east"); for (int x = xm - 24; x <= xm - 6; x++) Put(x, 0, zm + 1, Super);
        Put(xm - 6, 0, zm, "jaw_crusher", "north"); f.Crusher = E(xm - 6, 0, zm); f.Crusher.SetNum("boost", 2); Extract(xm - 6, 1, zm, "up", "tailings"); Put(xm - 6, 2, zm, "chest", "south"); Extract(xm - 5, 0, zm, "east", "coal"); Put(xm - 4, 0, zm, "volatile_oven", "north"); f.Oven = E(xm - 4, 0, zm); f.Oven.SetNum("boost", 2); f.Makers.Add(f.Oven);
        Put(xm - 4, 0, zm + 1, "liquid_pipe"); Put(xm - 4, -1, zm + 1, "liquid_pipe"); Cell(xm - 4, -2, zm + 1, Water, 8); foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) Cell(xm - 4 + dx, -2, zm + 1 + dz, Id("concrete_grey")); Cell(xm - 4, -3, zm + 1, 0); Put(xm - 4, -3, zm + 1, "spring", "up"); E(xm - 4, -3, zm + 1).SetNum("rate", 4);
        Superline(xm - 24, xm - 5, -1, zm + 1, zm + 1); Superline(xm - 6, xm - 5, -1, zm, zm); Superline(xm - 24, xm - 24, -1, zo + 1, zm - 6); PutAt(xm - 24, 0, zm - 6, "superconductor_cable"); for (int z = zm - 5; z < zm; z++) Put(xm - 24, 0, z, Super);
        Put(xm - 3, 0, zm, "liquid_pipe"); Put(xm - 2, 0, zm, "liquid_pipe"); Put(xm - 2, 1, zm, "liquid_pipe"); f.Tanks.Add(("LIQUID METHANE", TankBox(xm - 1, 0, zm - 5, 11, 9, 11, xm - 1, 1, zm, "liquid_methane", .5), Id("liquid_methane"))); return f;
    }

    // ---------- what it does ----------
    static string WorksReport(Works w, Fuel f, List<BlockEntity> reactors, double secs)
    {
        var rep = new System.Text.StringBuilder(); string Inv(ItemStack[] inv) => Holds(inv?.Where(s => s is { IsEmpty: false }).GroupBy(s => s.Item).Select(g => new ItemStack(g.Key, g.Sum(s => s.Count))).ToArray());
        if (w != null)
        {
            foreach (var r in w.Rigs) rep.Append($"  RIG {Inv(r.Inv("output"))}: {BEH[r.BlockId].Describe(r)}\n");
            foreach (var b in w.Lines) rep.Append($"  {b.L.Name}: {string.Join(", ", b.Machines.Where(m => m.block != "chest").GroupBy(m => m.block + m.g.In).Select(g => { var es = g.Select(m => E(m.x, 0, m.z)).ToList(); return $"{es.Count} {g.Key} {es.Sum(e => e.Num("batches")):0} batches ({es.Count(e => e.Num("status") == 0)} at work{(es.FirstOrDefault(e => e.Num("status") > 1) is { } st ? "; " + BEH[st.BlockId].Describe(st) : "")})"; }))}; products {string.Join(" | ", b.Products.Select(p => Inv(E(p.x, 0, p.z).Inv("slots"))))}; planned a second: {string.Join(", ", w.Flows[b.L.Name].Out.Select(o => $"{o.Value:0.000} {o.Key}"))}, {w.Flows[b.L.Name].Watts / 1e6:0.0} MW\n");
            rep.Append($"  coal crusher {w.CoalCrusher.Num("batches"):0}, limestone crusher {w.LimeCrusher.Num("batches"):0}; hub {Inv(E(w.Hub, 0, 0).Inv("slots"))}\n"); foreach (var (what, m, c) in w.Hall) rep.Append($"  HALL {what}: {m.Num("batches"):0} batches, in its chest {Inv(c.Inv("slots"))}{(m.Num("batches") == 0 ? $"; holds {Inv(m.Inv("input"))}: {BEH[m.BlockId].Describe(m)}" : "")}\n");
        }
        if (f != null) { foreach (var m in f.Makers) rep.Append($"  {DEFS[m.BlockId].Name}: {BEH[m.BlockId].Describe(m)}\n"); foreach (var (n, r, _) in f.Tanks) rep.Append($"  TANK {n}: {TankPortBehavior.Kg(r) / 1000:0.0} t, {r.Bar:0.00} bar\n"); rep.Append($"  {BEH[f.Rig.BlockId].Describe(f.Rig)}; crusher {f.Crusher.Num("batches"):0}\n"); }
        if (reactors != null) foreach (var r in reactors) rep.Append($"  {BEH[r.BlockId].Describe(r)}\n"); double made = BlockStates.entities.Values.Where(e => BEH[e.BlockId] is SteamTurbineBehavior).Sum(e => e.Num("power")); rep.Append($"  turbines give {made * WaterMachines.JoulesPerE / 1e6:0.0} MW\n"); return rep.ToString();
    }

    // ---------- all of it on one site ----------
    /// <summary>The site the space port needs (cells round its middle), and where its parts are: the rockets' field north, the works round (0, 0), the fuel plant south of them, two rows of power stations at the far end, the main cable
    /// along the east side.</summary>
    const int PortHx = 112, PortZa = -116, PortZb = 140, RocketsZ = -86, FuelX = -34, FuelZ = 62, PowerX = -8, PowerZ = 98, Trunk = 92, TrunkW = 98;
    static (Works w, Fuel f, List<BlockEntity> rs) BuildEarthWorks(int cells, int airs, int reactors)
    {
        // two grids of their own: the fuel plant on the first row of reactors, the works and the hall on the second (one short of power would take it from the other)
        int bx = x0, bz = z0; var w = BuildWorks(); BuildHall(w); foreach (int z in new[] { BusA + 1, BusB - 1 }) Superline(w.Head + 6, TrunkW + 1, -1, z, z); Superline(0, TrunkW + 1, -1, BusA + 2, BusA + 2); Superline(TrunkW, TrunkW + 1, -1, BusA + 1, PowerZ + 27);
        x0 = bx + FuelX; z0 = bz + FuelZ; var f = BuildFuel(cells, airs); x0 = bx; int fx = FuelX + cells * 3 + 4; Superline(fx, Trunk + 3, -1, -1, 0); Superline(fx, Trunk + 3, -2, -1, -1); Superline(fx, Trunk + 3, -1, 7, 7); z0 = bz; for (int y = -2; y <= -1; y++) Superline(Trunk, Trunk + 1, y, FuelZ - 1, PowerZ + 9);
        var rs = new List<BlockEntity>(); for (int k = 0; k < 2; k++)
        {
            x0 = bx + PowerX; z0 = bz + PowerZ + 18 * k; int n = k == 0 ? (reactors + 1) / 2 : reactors / 2; if (n == 0) break; rs.AddRange(PowerRow(n)); x0 = bx; if (k == 0) for (int y = -2; y <= -1; y++) Superline(PowerX, Trunk + 1, y, 8, 9); else Superline(PowerX, TrunkW + 1, -1, 8, 9);
        }
        foreach (var e in BlockStates.entities.Values) if (BEH[e.BlockId] is BatteryBehavior) e.SetNum("energy", EnergyRules.Kwh(400) * .95);
        x0 = bx; z0 = bz; WaterSim.WAct.Clear(); WaterSim.wactQ.Clear(); WaterSim.Reservoir = WaterSim.DefaultReservoir; Kinetics.Clock = 300; return (w, f, rs);
    }
    /// <summary>A dry, fairly level site of that size near the equator, made level.</summary>
    static bool PortSite(out LandingSite.Spot spot) => LevelSite(-PortHx, PortHx, PortZa, PortZb, out spot);
    static bool LevelSite(int xa, int xb, int za, int zb, out LandingSite.Spot spot)
    {
        spot = null; int midX = (xa + xb) / 2, midZ = (za + zb) / 2; for (int i = 0; i < 6000; i++) { spot = LandingSite.Find(.03 + .004 * (i % 60), i * .37); if (!spot.Ok || spot.Alt <= 3 || !FieldSite(M.Nrm(spot.Top), (xb - xa) / 2, (zb - za) / 2, 16)) continue; x0 -= midX; z0 -= midZ; LoadBox(xa - 4, xb + 4, -18, 40, za - 4, zb + 4); Level(xa, xb, za, zb, "stone", 16); int pave = Id("concrete_grey"); for (int x = xa; x <= xb; x++) for (int z = za; z <= zb; z++) Cell(x, -1, z, pave); return true; } return false;
    }
    /// <summary>--demoworks [--demosecs S]: the works alone, nothing saved: does every machine get what it needs?</summary>
    public static int RunWorksTest(double secs, string part)
    {
        World.InitWorldData(0, 0, Universe.Find("Earth", out _)); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); GasRooms.Reset(); EnergyRules.Mult = EnergyRules.Normal; P.on = false; var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!PortSite(out var spot)) { Console.WriteLine("WORKS no site"); return 1; } Console.WriteLine($"WORKS level {sw.ElapsedMilliseconds} ms at {spot.Lat * 57.3:0.0} {spot.Lon * 57.3:0.0}, {spot.Biome}, {spot.Alt:0} m");
        var (w, f, rs) = BuildEarthWorks(6, 2, 14); Console.WriteLine($"WORKS built {BlockStates.entities.Count} entities, {sw.ElapsedMilliseconds} ms"); sw.Restart(); long water = 0;
        for (int i = 0; i < (int)(secs * 10); i++) { if (i == 200) { Array.Clear(BlockActions.Prof); Array.Clear(EnergyNet.PP); EnergyNet.TypeProf = new(); } BlockActions.Tick(.1); long w0 = System.Diagnostics.Stopwatch.GetTimestamp(); WaterSim.WaterStep(); water += System.Diagnostics.Stopwatch.GetTimestamp() - w0; if ((i + 1) % 1000 == 0) Console.WriteLine($"  {(i + 1) / 10} s: {sw.ElapsedMilliseconds / (double)(i + 1):0.0} ms a tick"); }
        double F = System.Diagnostics.Stopwatch.Frequency / 1000.0 * Math.Max(1, secs * 10 - 200); Console.WriteLine($"  ms a tick: water {water / F:0.00}; {string.Join(" ", BlockActions.Prof.Select(q => $"{q / F:0.00}"))}; energy: plan, solve, loads, settle {string.Join(" ", EnergyNet.PP.Select(q => $"{q / F:0.00}"))}; {string.Join(", ", EnergyNet.TypeProf.OrderByDescending(q => q.Value).Take(8).Select(q => $"{q.Key} {q.Value / F:0.00}"))}"); EnergyNet.TypeProf = null;
        Console.WriteLine(WorksReport(w, f, rs, secs));
        foreach (string q in (Environment.GetEnvironmentVariable("CP_NET") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) { var c = q.Split(',').Select(int.Parse).ToArray(); var p = At(c[0], c[1], c[2]); Console.WriteLine($"NET {q}: {DEFS[p.Id]?.IdName} {(EnergyNet.IsCable(p.Id) ? EnergyNet.DescribeCable(p) : BlockStates.entities.TryGetValue(p.Key, out var pe) ? BEH[pe.BlockId].Describe(pe) + " holds " + string.Join(" / ", pe.Inventories.Select(v => v.Key + ": " + Holds(v.Value))) : "")} | {Multimeter.Report(p)}"); }
        return 0;
    }
}
