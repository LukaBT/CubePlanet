using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// A big gas tank (multiblock): a cuboid room up to 12 x 12 x 12 whose six faces are tank blocks (tank walls, windows, valves) with at least
/// one gas tank valve and no liquid tank valve. It holds one gas: pV = nRT at 20 C, up to 20 bar above the outside (the walls carry the
/// difference; a safety valve lets out anything more). Unlike a water tank it may have blocks inside (they take up room): it is also a sealed
/// room whose gas is what the machines inside breathe (<see cref="Atmosphere.At"/>). Pump it empty with a gas compressor and it is a vacuum
/// chamber; fill it with air and it is a habitat on a planet without air.
/// <list type="bullet">
/// <item>When it closes it holds the outside air that was in it (a vacuum if there is none).</item>
/// <item>Another gas can go in once it is nearly empty (under 0.05 bar): the rest is let out (a purge).</item>
/// <item>Breaking a face lets the gas out (it is lost). A full 12 x 12 x 12 at 20 bar holds 1.42 million mol: 2.9 t of hydrogen or 45 t of
/// oxygen.</item>
/// </list>
/// </summary>
public sealed class GasRoom : GasStore
{
    public const double Rating = 20, PurgeBar = .05;
    public int B, F, X0, Y0, Z0, X1, Y1, Z1;
    int gas, filter; double mol; public double Free;
    public override long Key => Anchor.Key;
    public override int Gas { get => gas; set => gas = value; }
    public override double Mol { get => mol; set => mol = value; }
    public override double Volume => Free;
    public override int Filter => filter;
    public void SetFilter(int f) => filter = f;
    /// <summary>Pressure outside the walls (bar).</summary>
    public double Outside => Atmosphere.Outside(Anchor).Bar;
    public override double MaxBar => Outside + Rating;
    public override bool Empty => Mol <= 1e-9 || Bar < PurgeBar;
    public int W => X1 - X0 + 1; public int H => Y1 - Y0 + 1; public int D => Z1 - Z0 + 1;
    public BlockPos Anchor => new(false, B, F, X0, Y0, Z0);
    /// <summary>In its shell or inside it.</summary>
    public bool Contains(BlockPos p) => !p.Core && p.B == B && p.F == F && p.X >= X0 - 1 && p.X <= X1 + 1 && p.Y >= Y0 - 1 && p.Y <= Y1 + 1 && p.Z >= Z0 - 1 && p.Z <= Z1 + 1;
    /// <summary>Inside it (not the walls).</summary>
    public bool Inside(BlockPos p) => !p.Core && p.B == B && p.F == F && p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1 && p.Z >= Z0 && p.Z <= Z1;
    /// <summary>Counts the empty cells (what blocks inside take up is not room for gas).</summary>
    public void Recount()
    {
        int n = 0;
        for (int y = Y0; y <= Y1; y++) for (int z = Z0; z <= Z1; z++) for (int x = X0; x <= X1; x++) if (new BlockPos(false, B, F, x, y, z).Id == 0) n++;
        Free = n;
    }
    /// <summary>The safety valve: lets out what is above the rating.</summary>
    public void Settle() { double max = MolAt(MaxBar); if (Mol > max) Mol = max; }
    public string Describe()
    {
        string what = Mol <= 1e-9 || Gas == 0 ? "VACUUM" : $"{CubePlanet.Gas.Name(Gas).ToUpperInvariant()} {CubePlanet.Mass.Text(Kg)} ({Mol:0} MOL)";
        return $"GAS TANK {W}X{H}X{D} ({Free:0} M3 FREE)  {what}  {Bar:0.000} / {MaxBar:0.0} BAR  OUTSIDE {Outside:0.000} BAR  TAKES {(Filter == 0 ? "ANY GAS" : CubePlanet.Gas.Name(Filter).ToUpperInvariant())}";
    }
}

public static class GasRooms
{
    public static readonly Dictionary<long, GasRoom> All = new();
    /// <summary>Goes up when a big gas tank forms, breaks or is loaded.</summary>
    public static int Ver;
    public static bool IsValve(int id) => BEH[id] is GasRoomValveBehavior;
    /// <summary>The room whose shell (or inside) holds this block, if any.</summary>
    public static GasRoom Of(BlockPos p) { foreach (var r in All.Values) if (r.Contains(p)) return r; return null; }
    /// <summary>The room this block is inside of (not its walls), if any.</summary>
    public static GasRoom Around(BlockPos p) { if (All.Count == 0) return null; foreach (var r in All.Values) if (r.Inside(p)) return r; return null; }

    /// <summary>Forms a big gas tank behind a gas tank valve: the cuboid room on one of its sides (blocks inside are fine), every face of it
    /// tank blocks, no liquid tank valve among them. It starts with the outside's gas at the outside's pressure.</summary>
    public static GasRoom Form(BlockPos valve)
    {
        if (valve.Core || !valve.Loaded) return null;
        var old = Of(valve); if (old != null) return old;
        foreach (var (b, f, x0, y0, z0, x1, y1, z1) in Tanks.Rooms(valve, id => !Tanks.IsWall(id)))
        {
            if (Tanks.ShellHas(b, f, x0, y0, z0, x1, y1, z1, Tanks.IsValve)) continue; // a liquid tank
            var r = new GasRoom { B = b, F = f, X0 = x0, Y0 = y0, Z0 = z0, X1 = x1, Y1 = y1, Z1 = z1 };
            r.Recount();
            var air = Atmosphere.Outside(r.Anchor);
            if (!air.IsVacuum && air.Gas > 0) { r.Gas = air.Gas; r.Mol = r.MolAt(air.Bar); }
            All[r.Key] = r; Ver++; return r;
        }
        return null;
    }
    static double clock;
    /// <summary>Once a second: loaded rooms whose shell is broken let their gas out; the others recount their room and vent above the rating.</summary>
    public static void Tick(double dt)
    {
        clock += dt; if (clock < 1) return; clock = 0;
        foreach (var r in All.Values.ToArray())
        {
            if (!r.Anchor.Loaded || !new BlockPos(false, r.B, r.F, r.X1, r.Y1, r.Z1).Loaded) continue;
            if (!Tanks.ShellComplete(r.B, r.F, r.X0, r.Y0, r.Z0, r.X1, r.Y1, r.Z1)) { All.Remove(r.Key); Ver++; continue; } // the gas escapes
            r.Recount(); r.Settle();
        }
    }
    public static JsonArray Save()
    {
        var a = new JsonArray();
        foreach (var r in All.Values) a.Add(new JsonObject { ["b"] = r.B, ["f"] = r.F, ["min"] = new JsonArray { r.X0, r.Y0, r.Z0 }, ["max"] = new JsonArray { r.X1, r.Y1, r.Z1 }, ["gas"] = r.Gas, ["mol"] = r.Mol, ["filter"] = r.Filter, ["free"] = r.Free });
        return a;
    }
    public static void Load(JsonNode n)
    {
        All.Clear(); Ver++; if (n is not JsonArray a) return;
        foreach (var x in a)
        {
            var r = new GasRoom { B = (int)x["b"], F = (int)x["f"], X0 = (int)x["min"][0], Y0 = (int)x["min"][1], Z0 = (int)x["min"][2], X1 = (int)x["max"][0], Y1 = (int)x["max"][1], Z1 = (int)x["max"][2], Free = (double)x["free"] };
            r.Gas = (int)x["gas"]; r.Mol = (double)x["mol"]; r.SetFilter((int)x["filter"]);
            All[r.Key] = r;
        }
    }
    public static void Reset() { All.Clear(); Ver++; }
}

/// <summary>Gas tank valve: part of a big gas tank's shell where gas pipes, machines and compressors connect; forms the tank (right after
/// placing, then every second). Right click: which gas it takes. The HUD shows the tank.</summary>
public sealed class GasRoomValveBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        var r = GasRooms.Of(p) ?? GasRooms.Form(p);
        if (r == null) { UI.Note("No gas tank: the valve must be in a face of a closed cuboid room (up to 12x12x12) walled with tank blocks, without liquid tank valves", 3); return true; }
        int f = (r.Filter + 1) % Gas.Names.Length; r.SetFilter(f);
        UI.Note(f == 0 ? "Gas tank: takes any gas" : $"Gas tank: takes only {Gas.Name(f)}", 1.5); return true;
    }
    public override void OnTick(BlockEntity e, double dt)
    {
        double c = e.Num("form_t") - dt; if (c > 0) { e.SetNum("form_t", c); return; }
        e.SetNum("form_t", 1); if (e.Pos.Loaded && GasRooms.Of(e.Pos) == null) GasRooms.Form(e.Pos);
    }
    public override string Describe(BlockEntity e) => GasRooms.Of(e.Pos)?.Describe() ?? "NO GAS TANK: PUT ME IN A FACE OF A CLOSED CUBOID ROOM WALLED WITH TANK BLOCKS";
}
