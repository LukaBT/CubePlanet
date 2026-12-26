using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// The heat of going fast through air (VESSELS.md section 72). Air stopped by a ship is as hot as its speed makes it: T + v^2 / 2cp; what it gives the outermost
/// blocks facing it follows Sutton and Graves' law for any gas: K sqrt(p / rn) (h0 - hw), p the pressure of the stopped air, rn how blunt that side is. Nothing here
/// knows a planet: its air's density, temperature and make-up are asked, and how fast ships are there follows from its gravity and size.
/// <list type="bullet">
/// <item>Each outer block has a skin (what of it warms along) with a temperature. It radiates as hot things do. Over its limit the block burns through and is gone, and the one behind it is
/// the outermost then.</item>
/// <item>A heat shield that ablates chars away from a temperature on: that takes the heat, and wears it. Tiles stand more heat than metal and don't wear.</item>
/// <item><b>The multiplier</b> (<see cref="Mult"/>, a world's "heat"): how many times faster than in reality the heat comes. The game's universe is some 21 times smaller than life-size, so ships in it have
/// 21 times less energy a kilogram to lose; that many times the heat gives a ship back what it would have to stand at life size. The air's temperature is never multiplied: a plane or a rocket
/// on its way up meets air no hotter than in reality. 1: as it really would be at the game's size. 0: no heat (worlds from before it).</item>
/// </list>
/// </summary>
public static class Reentry
{
    /// <summary>This world's multiplier; 0: no heating.</summary>
    public static double Mult;
    public static double LifeSize => PlanetDef.Game;
    /// <summary>Blocks burnt off all ships since the start (tests), and the nearest any came to its limit.</summary>
    public static int Burns; public static double Nearest; public static string NearestId = "";
    const double Gas = 8.314, Boltzmann = 5.670e-8, Emits = .85, Every = .1;

    /// <summary>What a block stands: its limit (K), its skin's heat capacity (J/m^2 K), and as an ablating shield where it starts to char (K), what that takes (J/kg) and how much there is (kg/m^2).</summary>
    public sealed class Def
    {
        public double Limit = 1100, Skin = 5e4, Starts, Absorbs, Kg;
        /// <summary>A dished shield: the radius it is bent to, in widths of the shield (0: flat).</summary>
        public double Round;
        /// <summary>The shield is only on its underside (a cabin's).</summary>
        public bool Under;
        public bool Ablates => Kg > 0;
        /// <summary>definition.heat {"limit", "skin" (kJ/m^2 K), "starts", "absorbs" (MJ/kg), "kg", "under", "round"}; without "skin": as much steel as its mass, up to 150 kg/m^2 (deeper the heat doesn't get in the time).</summary>
        public static Def Parse(JsonElement e, string who, double mass)
        {
            const string H = "properties.definition.heat."; var d = new Def { Limit = Num(e, H + "limit", 1100), Skin = Num(e, H + "skin", Math.Clamp(mass, 4, 150) * .5) * 1000, Starts = Num(e, H + "starts"), Absorbs = Num(e, H + "absorbs") * 1e6, Kg = Num(e, H + "kg"), Round = Num(e, H + "round"), Under = Bool(e, H + "under") };
            if (d.Limit <= 0 || d.Skin <= 0 || d.Kg > 0 && (d.Absorbs <= 0 || d.Starts <= 0)) throw new InvalidDataException($"{who}: heat needs limit and skin > 0, and a shield starts and absorbs"); return d;
        }
    }
    /// <summary>An outer block's skin: its temperature, the sides the air heats (bits of the six directions).</summary>
    public sealed class Cell { public double T; public int Sides; internal double In, Rad; }
    /// <summary>A vessel's hot blocks.</summary>
    public sealed class State
    {
        public readonly Dictionary<long, Cell> Cells = new(); internal double Wait;
        /// <summary>The stopped air's temperature now (K), the heat it brings where it hits squarely (W/m^2, multiplied), the way it comes from.</summary>
        public double Air, Flux; public V3 Into;
        /// <summary>The block nearest its limit: its share of the way there from 0 C (1: burning), its temperature and limit, its id.</summary>
        public double Near, Hot, Limit; public int Id; public bool Shield;
        /// <summary>Blocks burnt so far.</summary>
        public int Burnt;
    }

    /// <summary>The specific heat (J/kg K) of a gas of this molar mass whose molecules have two atoms (near enough for the others).</summary>
    public static double Cp(double molar) => 3.5 * Gas / molar;
    /// <summary>The temperature of air stopped from s m/s.</summary>
    public static double Stopped(Atmosphere.Air a, double s) => a.T + s * s / (2 * Cp(Molar(a)));
    /// <summary>The air at r, as cold as it is there (a rocket out of Venus's clouds had its tanks burnt off by the ground's 464 C).</summary>
    static Atmosphere.Air Colder(double r) { var a = Atmosphere.Outside(r); return a with { T = a.T * Atmosphere.Cooler(r) }; }
    static double Molar(Atmosphere.Air a) => a.Density * Gas * a.T / Math.Max(1e-12, a.Bar * 1e5);
    /// <summary>What air of density rho flowing at s m/s gives a side rn m blunt, per kelvin it is hotter than the side (W/m^2 K), as in reality.</summary>
    public static double Transfer(Atmosphere.Air a, double rho, double s, double rn) => Substance.HeatOf(a.Comp ?? CubePlanet.Gas.CompOf(a.Gas)) * Math.Sqrt(rho * s * s / (Atmosphere.Atm * 1e5) / Math.Max(rn, .1)) * Cp(Molar(a));

    /// <summary>In air, every step: adds its time up and works the heat out ten times a second. True: blocks burnt away (the vessel is another now).</summary>
    internal static bool Step(Vessel v, VesselPhysics.Info inf, V3 comW, double rho, double h)
    {
        if (Mult <= 0) { v.Hot = null; return false; }
        double s = v.Vel.Len; Atmosphere.Air air = default; bool fast = rho > 0 && s > 50 && (air = Colder(comW.Len)).Gas > 0 && Stopped(air, s) > air.T + 60;
        if (!fast && v.Hot == null) return false;
        var st = v.Hot ??= new State(); if ((st.Wait += h) < Every) return false; double dt = st.Wait; st.Wait = 0;
        if (!fast) { Cool(v, st, dt, air.Gas > 0 ? air.T : Atmosphere.Planet.T * Atmosphere.Cooler(comW.Len)); return false; }
        V3 to = v.Vel / s; st.Into = to; st.Air = Stopped(air, s); st.Flux = 0; foreach (var c in st.Cells.Values) { c.Sides = 0; c.In = c.Rad = 0; }
        for (int k = 0; k < 6; k++)
        {
            double cos = M.Dot(v.DirToWorld(VesselPhysics.Dirs[k]), to); var skin = inf.Skins[k]; if (cos < .02 || skin.Count == 0) continue;
            double a = Mult * Transfer(air, rho, s, Math.Sqrt(skin.Count / Math.PI)); st.Flux = Math.Max(st.Flux, a * cos * (st.Air - air.T));
            foreach (var (x, y, z, slope) in skin)
            {
                long key = Vessel.CellKey(x, y, z); if (!st.Cells.TryGetValue(key, out var c)) st.Cells[key] = c = new Cell { T = air.T };
                c.In += a * cos * slope; c.Rad++; c.Sides |= 1 << k;
            }
        }
        List<(int x, int y, int z)> burnt = null; st.Near = 0; List<long> gone = null;
        foreach (var (key, c) in st.Cells)
        {
            var (x, y, z) = Vessel.Unkey(key); int id = v.Get(x, y, z); if (DEFS[id] is not { } d || id == 0) { (gone ??= new()).Add(key); continue; }
            var def = d.Heat; double n = Math.Max(1, c.Rad), t3 = Emits * Boltzmann * n * c.T * c.T * c.T; bool shield = def.Ablates && (!def.Under || Under(v, d, x, y, z, c.Sides));
            c.T += dt * (c.In * (st.Air - c.T) - t3 * c.T + Emits * Boltzmann * n * Math.Pow(air.T, 4)) / (def.Skin + dt * (c.In + 4 * t3)); // (implicit: it never overshoots however long the step)
            double share, limit = def.Limit;
            if (shield)
            {
                limit = def.Starts; if (c.T > def.Starts)
                {   // charring away: what would warm it further goes into that
                    double kg = (c.T - def.Starts) * def.Skin / def.Absorbs; c.T = def.Starts; var e = Holder(v, d, x, y, z);
                    if (e != null) { int m = def.Under ? Math.Max(1, inf.Skins.Max(q => q.Count(f => v.Get(f.x, f.y, f.z) == id))) : 1; double worn = e.Num("worn") + kg / (def.Kg * m); e.SetNum("worn", Math.Min(1, worn)); if (worn >= 1) (burnt ??= new()).Add((x, y, z)); }
                }
                share = Math.Min(.7, c.T / limit * .7) + .3 * Worn(v, d, x, y, z);
            }
            else { share = c.T / limit; if (c.T >= limit) (burnt ??= new()).Add((x, y, z)); }
            if (share > Nearest) { Nearest = share; NearestId = $"{d.IdName} {c.T:0} K at {s:0} m/s on {v.Name}"; } if (share > st.Near) { st.Near = share; st.Hot = c.T; st.Limit = limit; st.Id = id; st.Shield = shield; }
        }
        if (gone != null) foreach (long k in gone) st.Cells.Remove(k);
        if (burnt == null) return false;
        st.Burnt += burnt.Count; Burns += burnt.Count; foreach (var (x, y, z) in burnt) st.Cells.Remove(Vessel.CellKey(x, y, z));
        var names = burnt.GroupBy(b => v.Get(b.x, b.y, b.z)).OrderByDescending(g => g.Count()).First(); string text = $"{v.Name}: {(burnt.Count == 1 ? DEFS[names.Key].Name : $"{burnt.Count} blocks ({DEFS[names.Key].Name})")} burnt through at {s:0} m/s";
        if (Pilot.V == v || P.ride == v) UI.Note(text, 5); else if (Program.PlayLaunch != null) Console.WriteLine("HEAT " + text);
        VesselSplit.Break(v, burnt); return true;
    }
    /// <summary>Out of the air, coasting or standing: its hot blocks radiate.</summary>
    internal static void Rest(Vessel v, double dt) { if (v.Hot is { } st) Cool(v, st, dt, Atmosphere.Planet.T * Atmosphere.Cooler(v.ToWorld(v.CoM).Len)); }
    static void Cool(Vessel v, State st, double dt, double outside)
    {
        double most = 0; st.Air = st.Flux = st.Near = 0; foreach (var (key, c) in st.Cells)
        {
            var (x, y, z) = Vessel.Unkey(key); double skin = DEFS[v.Get(x, y, z)]?.Heat.Skin ?? 5e4; c.Sides = 0;
            for (double left = dt; left > 0; left -= 20) { double q = Math.Min(left, 20), t3 = Emits * Boltzmann * c.T * c.T * c.T; c.T += q * (Emits * Boltzmann * Math.Pow(outside, 4) - t3 * c.T) / (skin + 4 * q * t3); if (c.T < outside + 40) break; }
            most = Math.Max(most, c.T);
        }
        if (most < outside + 40) v.Hot = null;
    }
    /// <summary>Its hot blocks' temperatures for a part that left it.</summary>
    internal static void Part(Vessel from, Vessel to)
    {
        if (from.Hot is not { } a) return; State b = null; foreach (var (k, c) in a.Cells.ToList()) { var (x, y, z) = Vessel.Unkey(k); if (to.Get(x, y, z) == 0) continue; b ??= new State { Air = a.Air, Flux = a.Flux, Into = a.Into }; b.Cells[k] = c; a.Cells.Remove(k); }
        to.Hot = b;
    }

    /// <summary>Is the shield of a block (a cabin's is only under it) on the side k?</summary>
    internal static bool Faces(Vessel v, int x, int y, int z, int k) { var d = DEFS[v.Get(x, y, z)]; return !d.Heat.Under || Under(v, d, x, y, z, 1 << k); }
    /// <summary>Is a cabin's underside among the sides the air heats?</summary>
    static bool Under(Vessel v, BlockDefinition d, int x, int y, int z, int sides)
    {
        var turn = Cabin.Turner(d, v.StateAt(x, y, z)); V3 down = turn(new V3(0, 0, 0)) - turn(new V3(0, 1, 0)); for (int k = 0; k < 6; k++) if ((sides >> k & 1) != 0 && M.Dot(VesselPhysics.Dirs[k], down) > .5) return true; return false;
    }
    /// <summary>The block entity that keeps how worn a shield is.</summary>
    static BlockEntity Holder(Vessel v, BlockDefinition d, int x, int y, int z) => d.Cabin != null ? CabinBehavior.Main(v.At(x, y, z)) : BlockStates.EntityOrNew(v.At(x, y, z), d.Id);
    /// <summary>How much of a shield has charred away (0..1).</summary>
    public static double Worn(Vessel v, BlockDefinition d, int x, int y, int z) => Holder(v, d, x, y, z)?.Num("worn") ?? 0;
    /// <summary>A vessel's ablating shields: how many blocks (a cabin's counts as one), how much the most worn has left (0..1).</summary>
    public static (int n, double left) Shields(Vessel v)
    {
        int n = 0; double left = 1; foreach (var (x, y, z, id, st) in v.Cells()) if (DEFS[id] is { } d && d.Heat.Ablates && d.PartOf((uint)st) <= 0) { n++; left = Math.Min(left, 1 - Worn(v, d, x, y, z)); } return (n, left);
    }

    /// <summary>The HUD's line while a ship is hot.</summary>
    public static string HudText(Vessel v)
    {
        if (v.Hot is not { } st || st.Near <= 0 || st.Id <= 0 || st.Hot < 400) return "";
        return $"\nHEAT: AIR {st.Air - 273.15:0} C  {DEFS[st.Id].Name.ToUpperInvariant()} {st.Hot - 273.15:0} C{(st.Shield ? $" (IT CHARS FROM {st.Limit - 273.15:0} C)  SHIELD LEFT {Shields(v).left * 100:0}%" : $" OF {st.Limit - 273.15:0} C{(st.Near > .85 ? "  TOO HOT!" : "")}")}{(st.Burnt > 0 ? $"  {st.Burnt} BURNT" : "")}";
    }
    public static string Name(double mult) => mult <= 0 ? "OFF" : mult == 1 ? "REAL" : Math.Abs(mult - LifeSize) < .01 ? "LIFE-SIZE" : $"X{mult:0.#}";
}

/// <summary>How a hot vessel looks: its hot faces glow by their temperature, and the air it has heated streams away behind it.</summary>
public static class ReentryLook
{
    static readonly string[] glows = { "heat_glow_1", "heat_glow_2", "heat_glow_3" }; static readonly double[] from = { 800, 1050, 1400 };
    /// <summary>Its glowing quads in the vessel's own frame (corners, normal, texture).</summary>
    public static void Quads(Vessel v, double time, Action<V3, V3, V3, V3, V3, string> put)
    {
        if (v.Hot is not { } st) return; var inf = VesselPhysics.Get(v); var cabins = new HashSet<long>();
        foreach (var (key, c) in st.Cells)
        {
            int g = -1; while (g < 2 && c.T >= from[g + 1]) g++; if (g < 0) continue; var (x, y, z) = Vessel.Unkey(key); int id = v.Get(x, y, z); if (id == 0) continue;
            if (DEFS[id].Cabin != null)
            {   // a cabin: its own round shell where it faces the air
                var m = Electric.MainPart(v.At(x, y, z)); if (!cabins.Add(m.Key)) continue; var d = DEFS[id]; int ms = v.StateAt(m.X, m.Y, m.Z); var turn = Cabin.Turner(d, ms); V3 at = new(m.X, m.Y, m.Z), zero = turn(new V3()), into = v.DirToLocal(st.Into);
                foreach (var q in d.Cabin.Look(Cabin.Open(id, ms, Cabin.DoorField), Cabin.Open(id, ms, Cabin.TopField))) { if (q.In) continue; V3 n = M.Nrm(turn(q.N) - zero); if (M.Dot(n, into) < .25) continue; V3 o = at + n * .02; put(o + turn(q.A), o + turn(q.B), o + turn(q.C), o + turn(q.D), n, glows[g]); }
                continue;
            }
            for (int k = 0; k < 6; k++)
            {
                if ((c.Sides >> k & 1) == 0) continue; V3 n = VesselPhysics.Dirs[k], a = Math.Abs(n.X) > .5 ? new V3(0, 1, 0) : new V3(1, 0, 0), b = M.Cross(n, a); V3 P(double i, double j) => new V3(x + .5, y + .5, z + .5) + n * .51 + a * i + b * j;
                if (v.InRing(x)) { double e = v.Point(new V3(x + .5, 0, z + .5)) is var p0 && v.Point(new V3(x + .5, 1, z + .5)) is var p1 && M.Dot(p0 - p1, n) > 0 ? -.02 : 1.02; V3 R(double i, double j) => v.Point(new V3(x + i, e, z + j)); put(R(0, 0), R(0, 1), R(1, 1), R(1, 0), n, glows[g]); break; }
                put(P(-.5, -.5), P(-.5, .5), P(.5, .5), P(.5, -.5), n, glows[g]);
            }
        }
        // ---- the hot air streaming past its edges
        double how = Math.Clamp((st.Air - 900) / 900, 0, 1) * Math.Clamp(st.Flux / 1e5, 0, 1); if (how < .05) return;
        V3 back = v.DirToLocal(st.Into) * -1; int side = 0; double best = -1; for (int k = 0; k < 6; k++) { double q = -M.Dot(VesselPhysics.Dirs[k], back); if (q > best) { best = q; side = k; } }
        var skin = inf.Skins[side]; if (skin.Count == 0) return; V3 mid = new(); var pts = new List<V3>(skin.Count); foreach (var f in inf.Faces[side]) { pts.Add(f.p); mid += f.p; } mid = mid / pts.Count; V3 across(V3 p) { V3 q = p - mid; return q - back * M.Dot(q, back); }
        double far = pts.Max(p => across(p).Len); var rim = pts.Where(p => across(p).Len > far * .75 - .3).ToList(); int each = Math.Max(1, rim.Count / 40);
        for (int i = 0; i < rim.Count; i += each)
        {
            V3 o = across(rim[i]), w = o.Len > .1 ? o / o.Len : M.Nrm(M.Cross(back, new V3(.3, .5, .8))), t = M.Cross(back, w); double fl = .75 + .25 * Math.Sin(time * 23 + i * 2.4) * Math.Sin(time * 17 + i), len = (2 + far * 2.5) * how * fl, wide = Math.Max(.4, Math.PI * far / Math.Max(3, (double)rim.Count / each) * 1.15); V3 s = rim[i] - back * .3 + w * .35, e = s + back * len + w * (len * .06);
            put(s - t * wide, e - t * (wide * .7), e + t * (wide * .7), s + t * wide, w, "heat_wake");
        }
    }
}

/// <summary>A heat shield block that ablates (key "heat_shield"): keeps how worn it is.</summary>
public sealed class HeatShieldBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override string Describe(BlockEntity e) => $"HEAT SHIELD: {(1 - e.Num("worn")) * 100:0}% LEFT";
}
