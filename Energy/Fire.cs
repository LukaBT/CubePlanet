namespace CubePlanet;

/// <summary>
/// Fire, one rule for everything that burns something (MECHANICS.md): the oxygen comes out of the air round it, on a world whose air has enough; out of the air of the closed room it stands in, which has less and less of it and more and
/// more carbon dioxide; or, where there is none, out of an oxygen tank touching the machine or on its pipes (gas or liquid). What it uses is what burns it: a mol for a mol of carbon, two for a mol of methane.
/// </summary>
public static class Fire
{
    /// <summary>Oxygen a kilogram of a solid fuel takes (mol; coal, four fifths of it carbon), and of methane.</summary>
    public const double PerKgCoal = .8 / .01201, PerKgMethane = 2 / .01604;
    /// <summary>Is there oxygen for a fire in this machine?</summary>
    public static bool Can(BlockEntity e) => Atmosphere.CanBurn(e) || Tank(e) > .01;
    const string Lox = "liquid_oxygen";
    /// <summary>Oxygen in tanks touching it or on its pipes, as a gas or liquid (mol).</summary>
    public static double Tank(BlockEntity e) => GasNet.StoredAround(e, Gas.Oxygen) + LiquidLines.Has(e, Lox) / Gas.MolarMass[Gas.Oxygen];
    /// <summary>So much oxygen used (mol). Returns the share of it there was (1: all).</summary>
    public static double Use(BlockEntity e, double mol, double co2 = 1)
    {
        if (mol <= 0) return 1; if (!Atmosphere.CanBurn(e)) { double got = Processing.GasPull(e, Gas.Oxygen, mol), m = Gas.MolarMass[Gas.Oxygen]; if (got < mol - 1e-9) got += LiquidLines.Take(e, Lox, (mol - got) * m) / m; return Math.Clamp(got / mol, 0, 1); }
        if (Atmosphere.RoomAt(e.Pos) is not { Leaking: false, Vent: false } r) return 1; var c = r.C; double n = Math.Min(mol, c.G[Substance.O2]); if (n <= 0) return 0; c.G[Substance.O2] -= n; c.G[Substance.CO2] += n * co2; c.Equilibrate(r.Volume); r.Write(c); return n / mol;
    }
    /// <summary>The oxygen a piece of fuel takes (mol).</summary>
    public static double Of(int item) => Mass.OfItem(item) * PerKgCoal;
    public static string Why(BlockPos p) => $"NO FIRE: TOO LITTLE OXYGEN IN THE AIR ({Atmosphere.At(p).Text}). PUT AN OXYGEN TANK (GAS OR LIQUID) AGAINST IT";
}

/// <summary>
/// Plants, one rule for everything that grows (MECHANICS.md): they need air (a tenth of a bar), between <see cref="Cold"/> (what grows wild: <see cref="Frost"/>) and <see cref="Warm"/> degrees, and light: the open sky of a world
/// near enough to its star, or a lamp close by. Water is the soil's business. Carbon dioxide they take out of a room as far as there is some (Farming); they don't stop without: a farm eats far more than its crew breathes out.
/// </summary>
public static class Plants
{
    public const double LeastBar = .1, Cold = 0, Frost = -30, Warm = 46, LeastSun = .08; public const int Lamp = 5;
    /// <summary>What it lacks here; null: nothing, it grows. wild: grass, leaves and seaweed, which have their own rules of light (BlockGrowth) and stand frost.</summary>
    public static string Why(BlockPos p, bool wild = false)
    {
        var a = Atmosphere.At(p); if (a.Bar < LeastBar) return a.IsVacuum ? "NO AIR" : "AIR TOO THIN"; var room = Atmosphere.RoomAt(p); double t = (room is { Leaking: false } ? room.Temp : GasRooms.OutsideT(p)) - 273.15; if (t < (wild ? Frost : Cold)) return $"TOO COLD ({t:0} C)"; if (t > Warm) return $"TOO HOT ({t:0} C)";
        return !wild && !Lit(p) ? "TOO DARK: IT NEEDS THE OPEN SKY OR A LAMP" : null;
    }
    sealed class Seen { public double At = double.NegativeInfinity; public string Why; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Seen> seen = new();
    /// <summary>The same for a plant that stands there, looked at anew every two seconds.</summary>
    public static string Why(BlockEntity e) { var s = seen.GetOrCreateValue(e); double now = Kinetics.Clock; if (now < s.At || now - s.At >= 2) { s.At = now; s.Why = Why(e.Pos); } return s.Why; }
    static bool Lit(BlockPos p) => GrowLights.Boost(p) > 1 || (p.V != 0 ? p.Vessel is { } v && (VesselLight.InRingHall(v, v.ToLocal(p.Center)) || Window(p)) : Sun(p) >= LeastSun && Open(p)) || ByLamp(p);
    /// <summary>Does a lamp, a lantern or anything else that shines light this cell at <see cref="Lamp"/> or more? The way light goes (BlockLight), backwards: from here out through what lets it pass, one level less a block.</summary>
    static bool ByLamp(BlockPos p)
    {
        var been = new HashSet<long> { p.Key }; var q = new Queue<(BlockPos p, int d)>(); q.Enqueue((p, 0));
        while (q.Count > 0)
        {
            var (c, d) = q.Dequeue(); if (d > 0 && Shines(c) - d >= Lamp) return true; if (d >= 15 - Lamp || d > 0 && !BlockLight.Pass(c.Id)) continue;
            foreach (var (x, y, z) in Around) if (c.TryOffset(x, y, z, out var n) && n.Loaded && been.Add(n.Key)) q.Enqueue((n, d + 1));
        }
        return false;
    }
    static readonly (int, int, int)[] Around = { (0, 1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0) };
    static int Shines(BlockPos p) => Math.Max(Blocks.LIGHTL[p.Id], p.V != 0 ? VesselLight.LampAt(p) : BlockLights.All.TryGetValue(p.Key, out var l) ? l.Level : 0);
    /// <summary>Sunlight there against Earth's (its star, how far it is, what the air lets through).</summary>
    public static double Sun(BlockPos p) => Orrery.Strength * Math.Min(1, Atmosphere.SunThrough(p));
    static bool Clear(int id) => id == 0 || Blocks.OPQ[id] == 0;
    internal static bool Open(BlockPos p) { for (int i = 1; i <= 64; i++) if (!p.TryOffset(0, i, 0, out var q) || !q.Loaded) return true; else if (!Clear(q.Id)) return false; return true; }
    /// <summary>Aboard: does light come in from outside, straight along the ship's grid any way but down?</summary>
    static bool Window(BlockPos p)
    {
        if (Orrery.Strength < LeastSun || p.Vessel is not { } v) return false; foreach (var (x, y, z) in new[] { (0, 1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1) }) { bool clear = true; for (int i = 1; i <= 24 && clear; i++) clear = Clear(v.Get(p.X + x * i, p.Y + y * i, p.Z + z * i)); if (clear) return true; } return false;
    }
}
