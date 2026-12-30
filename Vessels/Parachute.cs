namespace CubePlanet;

/// <summary>
/// Parachutes (VESSELS.md section 68). A packed parachute is a block of a vessel; opened, its canopy pulls at the block, against the way the
/// block goes through the air: 1/2 rho v^2 Cd A. So a ship with its parachutes on top hangs upright under them, and how fast it comes down
/// follows from its mass, the planet's gravity and its air, nothing else.
/// <list type="bullet">
/// <item>It opens over a distance fallen (its fill, in canopy widths), and only as far as its pull stays under the hardest pull asked for (g for
/// the whole ship, shared by the open parachutes) and under what it can bear: a line round its skirt lets it out as the ship slows.</item>
/// <item>Air pressing harder on its cloth than it bears, or a pull over its strength, tears it off; so does air so hot from the speed that its cloth melts. A torn one is no use: a new block.</item>
/// <item>It can be opened only where it would work (<see cref="Why"/>): in flight, in air that fills it, under the speed it bears, with nothing over it, not into the flames of the engines.</item>
/// <item>Down on the ground or afloat it collapses; at rest it can be packed again.</item>
/// </list>
/// Its state is kept in the block's own numbers ("state", "open", "auto", "auto_h", "max_g"), so it is saved, loaded and goes along with a stage.
/// </summary>
public static class Parachutes
{
    public const int Packed = 0, Open = 1, Gone = 2, Used = 3;
    /// <summary>The share of its strength it fills itself up to, and of the air's press it bears that one opened by height waits for.</summary>
    const double Trust = .9, Early = .8;
    /// <summary>The heat an airflow gives a surface across it, as a share of the heat it carries past (Stanton number), and the canopy's emissivity.</summary>
    const double Stanton = .005, Emits = .9, Boltzmann = 5.670e-8;

    /// <summary>A parachute of a vessel: its cell, its definition, where its lines leave the block (the vessel's frame).</summary>
    public sealed class Cell
    {
        public int X, Y, Z; public VesselPart.ParachuteDef D; public V3 At;
        /// <summary>This step's pull (N).</summary>
        public double Pull;
        internal double Rest, Was;
    }
    /// <summary>What is seen of an open one: the way its lines go, and when it collapsed (ms).</summary>
    public sealed class Look { public V3 Dir; public long At, Down; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BlockEntity, Look> looks = new();
    public static Look LookOf(BlockEntity e) => looks.GetOrCreateValue(e);

    internal static Cell Make(Vessel v, int x, int y, int z, int id, int st, VesselPart.ParachuteDef d) =>
        new() { X = x, Y = y, Z = z, D = d, At = v.Point(x + .5, y + .5, z + .5) + VesselPhysics.NorthDir(DEFS[id], st) * .5 };

    public static BlockEntity Ent(Vessel v, Cell c) => v.Entity(c.X, c.Y, c.Z);
    public static int State(Vessel v, Cell c) => (int)(Ent(v, c)?.Num("state") ?? Gone);
    /// <summary>The pull (N) of a canopy filled to a share of its area, in air of density rho at speed s.</summary>
    static double PullAt(VesselPart.ParachuteDef d, double open, double rho, double s) => .5 * rho * s * s * d.CdA * open;
    /// <summary>The fastest (m/s) it can be opened in air this thick without tearing.</summary>
    public static double SafeSpeed(VesselPart.ParachuteDef d, double rho) => rho > 0 ? Math.Sqrt(2 * d.Bears / rho) : double.PositiveInfinity;
    /// <summary>Does air of density rho flowing past at s m/s melt its cloth: the heat the stopped air gives it against what it radiates at its melting point.</summary>
    static bool Melts(VesselPart.ParachuteDef d, Atmosphere.Air air, double rho, double s)
    {
        if (rho <= 0 || air.Gas <= 0) return false;
        double cp = 3.5 * air.Bar * 1e5 / (Math.Max(1e-12, air.Density) * air.T), hot = air.T + s * s / (2 * cp); // (its gas constant from its own pressure and density)
        return hot > d.Melts && Stanton * rho * s * cp * (hot - d.Melts) > 2 * Emits * Boltzmann * Math.Pow(d.Melts, 4);
    }

    /// <summary>How fast it comes down at the ground here on these parachutes, all of them full (m/s; infinite without air).</summary>
    public static double LandingSpeed(double mass, double cda, V3 at)
    {
        double rho = VesselPhysics.SurfaceDensity; return rho > 0 && cda > 0 ? Math.Sqrt(2 * mass * VesselPhysics.SurfaceG(at) / (rho * cda)) : double.PositiveInfinity;
    }
    /// <summary>Drag areas (m^2): of the parachutes that are open, and of those with the ones still packed.</summary>
    public static (double open, double all) Areas(Vessel v)
    {
        double o = 0, a = 0; foreach (var c in VesselPhysics.Get(v).Chutes) { int s = State(v, c); if (s == Open) o += c.D.CdA; if (s is Open or Packed) a += c.D.CdA; }
        return (o, a);
    }

    /// <summary>How high a point is over the ground (or the water) under it (m).</summary>
    internal static double Alt(V3 p) { V3 d = M.Nrm(p); var (h, water, _) = LandingSite.Ground(d); return p.Len - R - (water ? Math.Max(h, 0) : h); }

    /// <summary>The open ones' pull this step (added to F and T), those set to open at a height opened, and torn ones let go.</summary>
    internal static void Apply(Vessel v, VesselPhysics.Info inf, V3 comW, double rho, double h, double[,] Ii, ref V3 F, ref V3 T)
    {
        int open = 0; bool auto = false;
        foreach (var c in inf.Chutes) { c.Was = c.Pull; c.Pull = 0; var e = Ent(v, c); if (e == null) continue; int st = (int)e.Num("state"); if (st == Open) open++; else if (st == Packed && e.Num("auto") > .5) auto = true; }
        if (auto && rho > 0) open += Auto(v, inf, comW, rho);
        if (open == 0) return;
        double full = 0; int filling = 0; foreach (var c in inf.Chutes) if (Ent(v, c) is { } e && (int)e.Num("state") == Open) { if (e.Num("open") >= 1) full += c.Was; else filling++; }
        foreach (var c in inf.Chutes)
        {
            var e = Ent(v, c); if (e == null || (int)e.Num("state") != Open) continue;
            V3 lever = v.ToWorld(c.At) - comW, va = v.Vel - VesselPhysics.AirVel + M.Cross(v.AngVel, lever); double s = va.Len; if (s < 1e-6) continue;
            V3 dir = va / -s; var lk = LookOf(e); lk.Dir = lk.Dir.Len2 < .5 ? dir : M.Nrm(lk.Dir + (dir - lk.Dir) * Math.Min(1, h * s / c.D.Diameter)); // (the canopy comes round behind as the air takes it)
            if (rho <= 0) continue; var d = c.D; double a = e.Num("open");
            // ---- filling, as far as the pull stays under what is asked for (what the full ones don't take of it, shared by those still filling)
            double asked = Math.Max(.1, e.Num("max_g")) * VesselPart.G0 * v.Mass, limit = Math.Min(Math.Max(0, asked - full) / Math.Max(1, filling), Trust * d.Strength);
            double more = h * s / (d.Fill * d.Diameter), to = Math.Min(1, a + more);
            if (PullAt(d, to, rho, s) > limit) to = Math.Max(a, limit / PullAt(d, 1, rho, s));
            if (to != a) e.SetNum("open", a = to);
            double pull = PullAt(d, a, rho, s);
            if (pull > d.Strength || s > SafeSpeed(d, rho)) { Tear(v, e, $"torn off: it was opened too fast ({s:0} m/s; here it bears {SafeSpeed(d, rho):0})"); continue; }
            if (Melts(d, Atmosphere.Outside(comW.Len), rho, s)) { Tear(v, e, $"burnt: the air is too hot at {s:0} m/s"); continue; }
            // (at most half the speed of the block it pulls at in a step, all of them together: a light ship under a big canopy would be thrown back and forth)
            V3 x = M.Cross(lever, dir); double give = 1 / v.Mass + M.Dot(x, VesselPhysics.Mul(Ii, x)); pull = Math.Min(pull, .5 * s / (h * give * open));
            c.Pull = pull; V3 f = dir * pull; F += f; T += M.Cross(lever, f);
        }
    }

    /// <summary>Those set to open by height, falling, under their height and slow enough to bear it; how many opened.</summary>
    static int Auto(Vessel v, VesselPhysics.Info inf, V3 comW, double rho)
    {
        double down = -M.Dot(v.Vel, M.Nrm(comW)), s = v.Vel.Len; if (down < 1) return 0;
        double most = 0; foreach (var c in inf.Chutes) if (Ent(v, c) is { } e && (int)e.Num("state") == Packed && e.Num("auto") > .5) most = Math.Max(most, e.Num("auto_h"));
        if (comW.Len - R > most + HMAX + 64) return 0; double alt = Alt(comW), w = v.Mass * VesselPhysics.GravityAt(comW).Len; int n = 0; string name = null;
        foreach (var c in inf.Chutes)
        {
            if (Ent(v, c) is not { } e || (int)e.Num("state") != Packed || e.Num("auto") < .5 || alt > e.Num("auto_h")) continue;
            if (.5 * rho * s * s > Early * c.D.Bears || PullAt(c.D, 1, rho, s) < .01 * w || Covered(v, c)) continue; // (too fast yet; or no air to speak of)
            Release(e); n++; name = DEFS[e.BlockId].Name;
        }
        if (n > 0 && Pilot.V == v) UI.Note($"{(n == 1 ? name : $"{n} parachutes")} opening, {alt:0} m over the ground", 3);
        return n;
    }

    static void Release(BlockEntity e) { Sounds.Play("chute_open", e.Pos.Center, 112, e.Pos.Vessel); e.SetNum("state", Open); e.SetNum("open", 0); looks.Remove(e); LookOf(e).At = Environment.TickCount64; }
    static void Tear(Vessel v, BlockEntity e, string why) { Sounds.Play("chute_tear", e.Pos.Center, 108, v); e.SetNum("state", Gone); e.SetNum("open", 0); looks.Remove(e); if (Pilot.V == v) UI.Note($"{DEFS[e.BlockId].Name} {why}", 5); else Console.WriteLine($"PARACHUTE of {v.Name}: {why}"); }

    /// <summary>After the step's contacts: standing on something or afloat, an open one collapses.</summary>
    internal static void After(Vessel v, VesselPhysics.Info inf, bool held, double h)
    {
        bool still = held && v.Vel.Len < 1.5;
        foreach (var c in inf.Chutes)
        {
            if (!still) { c.Rest = 0; continue; }
            if ((c.Rest += h) < .3 || Ent(v, c) is not { } e || (int)e.Num("state") != Open) continue;
            e.SetNum("state", Used); e.SetNum("open", 0); LookOf(e).Down = Environment.TickCount64;
        }
    }

    // ---------- for the landing autopilot ----------
    /// <summary>The parachutes a vessel still has (open or packed), as the landing autopilot counts on them.</summary>
    internal static List<(VesselPart.ParachuteDef d, double g, bool open)> Left(Vessel v)
    {
        var l = new List<(VesselPart.ParachuteDef, double, bool)>(); foreach (var c in VesselPhysics.Get(v).Chutes) if (Ent(v, c) is { } e && (int)e.Num("state") is Packed or Open) l.Add((c.D, Math.Max(.1, e.Num("max_g")), (int)e.Num("state") == Open)); return l;
    }
    /// <summary>What they pull altogether (N) at s m/s in air of density rho on a ship of mass m, each open once it bears the speed.</summary>
    internal static double PullOf(List<(VesselPart.ParachuteDef d, double g, bool open)> l, double m, double rho, double s)
    {
        double q = .5 * rho * s * s, sum = 0; int n = 0; foreach (var (d, _, o) in l) if (o || q < Early * d.Bears) n++;
        foreach (var (d, g, o) in l) if (o || q < Early * d.Bears) sum += Math.Min(q * d.CdA, Math.Min(g * VesselPart.G0 * m / n, Trust * d.Strength)); return sum;
    }
    /// <summary>Is there a packed one that bears the speed now?</summary>
    internal static bool AnyReady(Vessel v)
    {
        double q = .5 * VesselPhysics.DensityAt(v.ToWorld(v.CoM)) * v.Vel.Len2; return q > 0 && VesselPhysics.Get(v).Chutes.Any(c => State(v, c) == Packed && q < Early * c.D.Bears);
    }
    /// <summary>Opens every packed one that bears the speed now; how many.</summary>
    internal static int OpenReady(Vessel v)
    {
        V3 com = v.ToWorld(v.CoM); double q = .5 * VesselPhysics.DensityAt(com) * v.Vel.Len2; int n = 0;
        foreach (var c in VesselPhysics.Get(v).Chutes) if (Ent(v, c) is { } e && (int)e.Num("state") == Packed && q > 0 && q < Early * c.D.Bears) { Release(e); n++; } return n;
    }

    // ---------- what the pilot does ----------
    /// <summary>What keeps a packed one from being opened.</summary>
    public enum Bar { None, Still, Water, Airless, Covered, Fast, Hot, Slow, Flame }
    /// <summary>Can it be opened now, and if not, why: only in air that would fill it and not tear or melt it, with nothing over it, in flight. (It can't be opened otherwise at all: it would only be lost.)</summary>
    public static Bar Why(Vessel v, Cell c)
    {
        V3 com = v.ToWorld(v.CoM); double rho = VesselPhysics.DensityAt(com); bool wet = v.Hydro is { InLiquid: true }; if (v.Asleep || (v.Standing || wet) && v.Vel.Len < 1.5) return Bar.Still; if (wet && v.ToWorld(c.At).Len < v.Hydro.LevelR) return Bar.Water;
        if (rho <= 0) return Bar.Airless; if (Covered(v, c)) return Bar.Covered; double s = (v.Vel - WeatherWork.Blow(com)).Len; if (s > OpenUnder(c.D, rho)) return Bar.Fast; if (Melts(c.D, Atmosphere.Outside(com.Len), rho, s)) return Bar.Hot;
        return PullAt(c.D, 1, rho, s) < .01 * v.Mass * VesselPhysics.GravityAt(com).Len ? Bar.Slow : InFlame(v) ? Bar.Flame : Bar.None;
    }
    /// <summary>Would the air carry it back into the flames of the ship's own engines (climbing under power; not braking on the way down)?</summary>
    static bool InFlame(Vessel v) { V3 com = v.ToWorld(v.CoM), back = M.Nrm(WeatherWork.Blow(com) - v.Vel); return VesselPhysics.Get(v).Main.Any(e => e.Fire > 0 && M.Dot(v.DirToWorld(e.Dir), back) < -.5); }
    /// <summary>The fastest it can be opened at in air this thick: a little under where it tears.</summary>
    public static double OpenUnder(VesselPart.ParachuteDef d, double rho) => SafeSpeed(d, rho) * Math.Sqrt(Trust);
    /// <summary>Is there a block of the ship where it would come out (a stage on top of it, say)?</summary>
    internal static bool Covered(Vessel v, Cell c) { V3 n = VesselPhysics.NorthDir(DEFS[v.Get(c.X, c.Y, c.Z)], v.StateAt(c.X, c.Y, c.Z)); return v.Get(c.X + (int)Math.Round(n.X), c.Y + (int)Math.Round(n.Y), c.Z + (int)Math.Round(n.Z)) != 0; }
    /// <summary>In a few words, for the displays.</summary>
    public static string Short(Bar b) => b switch { Bar.Still => "STANDS STILL", Bar.Water => "UNDER WATER", Bar.Airless => "NO AIR", Bar.Covered => "SOMETHING IS ON IT", Bar.Fast => "TOO FAST", Bar.Hot => "AIR TOO HOT", Bar.Slow => "TOO LITTLE AIR FLOW", Bar.Flame => "ENGINES BURN INTO IT", _ => "" };
    static string Say(Vessel v, Cell c, Bar b)
    {
        V3 com = v.ToWorld(v.CoM); double rho = VesselPhysics.DensityAt(com), s = (v.Vel - WeatherWork.Blow(com)).Len; string n = DEFS[v.Get(c.X, c.Y, c.Z)].Name;
        return b switch
        {
            Bar.Still => $"{n}: the ship stands still, it opens only in flight", Bar.Water => $"{n}: it is under water", Bar.Airless => $"{n}: there is no air here to fill it", Bar.Covered => $"{n}: a block of the ship is in its way (a stage on top of it has to go first)",
            Bar.Fast => $"{n}: too fast, at {s:0} m/s it would be torn off. It opens under {OpenUnder(c.D, rho):0} m/s here", Bar.Hot => $"{n}: too fast, the air is so hot at {s:0} m/s that it would burn", Bar.Slow => rho < .02 * VesselPhysics.SurfaceDensity ? $"{n}: the air is still too thin to fill it" : $"{n}: too slow, at {s:0} m/s the air would not fill it", Bar.Flame => $"{n}: it would trail into the engines' flames. Shut them first", _ => "",
        };
    }
    /// <summary>For the displays: can any be opened now, and what keeps the strongest packed one from it (None with none: nothing is packed).</summary>
    public static (bool any, Bar why) Ready(Vessel v) { Bar w = Bar.None; double most = -1; bool any = false; foreach (var c in VesselPhysics.Get(v).Chutes) if (State(v, c) == Packed) { var b = Why(v, c); if (b == Bar.None) any = true; if (c.D.Bears > most) { most = c.D.Bears; w = b; } } return (any, any ? Bar.None : w); }
    /// <summary>Opens the packed ones of the kind that bears the most speed (the braking ones first, the landing ones at the next press), of those that can be opened now; what it did, or why it can't.</summary>
    public static string Press(Vessel v)
    {
        var l = VesselPhysics.Get(v).Chutes.Where(c => State(v, c) == Packed).OrderByDescending(c => c.D.Bears).ToList();
        if (l.Count == 0) return Areas(v).open > 0 ? "All the parachutes are open" : "No packed parachute left (land and pack them again)";
        var can = l.Where(c => Why(v, c) == Bar.None).ToList(); return OpenThese(v, can.Count == 0 ? l : can.Where(c => c.D.Bears > can[0].D.Bears * .999).ToList());
    }
    /// <summary>Opens those of these that can be opened now; what it did, or why it can't.</summary>
    public static string OpenThese(Vessel v, List<Cell> l)
    {
        l = l.Where(c => State(v, c) == Packed).ToList(); if (l.Count == 0) return "Not packed"; var can = l.Where(c => Why(v, c) == Bar.None).ToList(); if (can.Count == 0) return Say(v, l[0], Why(v, l[0]));
        foreach (var c in can) Release(Ent(v, c)); string n = DEFS[Ent(v, can[0]).BlockId].Name; return can.Count == 1 ? $"{n} opening" : $"{can.Count} x {n} opening";
    }
    /// <summary>Can it be packed: the ship at rest on the ground, a deck or the water.</summary>
    static bool AtRest(Vessel v) => v.Asleep || v.Vel.Len < .5 && VesselPhysics.Get(v).Chutes.All(c => c.Pull < v.Mass * .01) && !VesselPhysics.OnRails(v.ToWorld(v.CoM), v.BoundsRadius * 2);
    /// <summary>Packs these (all used ones when null); what it did.</summary>
    public static string Pack(Vessel v, List<Cell> l = null)
    {
        l = (l ?? VesselPhysics.Get(v).Chutes).Where(c => State(v, c) is Used or Open).ToList(); if (l.Count == 0) return "Nothing to pack (a torn parachute needs a new block)";
        if (!AtRest(v)) return "A parachute is packed when the ship stands still on the ground";
        foreach (var c in l) { var e = Ent(v, c); e.SetNum("state", Packed); e.SetNum("open", 0); looks.Remove(e); } return $"{l.Count} parachute{(l.Count == 1 ? "" : "s")} packed again";
    }
    /// <summary>Lets the canopies of these go (it needs a new block then).</summary>
    public static string Cut(Vessel v, List<Cell> l = null)
    {
        l = (l ?? VesselPhysics.Get(v).Chutes).Where(c => State(v, c) == Open).ToList(); if (l.Count == 0) return "No open parachute";
        foreach (var c in l) { var e = Ent(v, c); e.SetNum("state", Gone); e.SetNum("open", 0); looks.Remove(e); } return $"{l.Count} parachute{(l.Count == 1 ? "" : "s")} cut loose";
    }

    static V3 seenOff; static double seenFar; static long seenAt; static Vessel seenOf;
    /// <summary>For the chase camera: how far from the ship to look (halfway up to its open canopies) and from how far away, coming and going over a second or two.</summary>
    public static (V3 off, double far) View(Vessel v)
    {
        V3 off = new(); double far = 0; int n = 0;
        foreach (var c in VesselPhysics.Get(v).Chutes) if (Ent(v, c) is { } e && (int)e.Num("state") == Open) { V3 d = LookOf(e).Dir; double l = c.D.Diameter * (.35 + .55 * Math.Min(1, (Environment.TickCount64 - LookOf(e).At) / 1500.0)); off += d * (l * .6); far = Math.Max(far, l * 2.3); n++; }
        if (n > 0) off = off / n; long now = Environment.TickCount64; double k = seenOf == v ? 1 - Math.Exp(-(now - seenAt) / 700.0) : 1; seenAt = now; seenOf = v;
        seenOff += (off - seenOff) * k; seenFar += (far - seenFar) * k; return (seenOff, seenFar);
    }

    /// <summary>"PARACHUTES 3: OPEN 62%, PULL 1.2 G  LANDING AT 7.1 M/S": the HUD's line.</summary>
    public static string HudText(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Chutes.Count == 0) return ""; int packed = 0, open = 0, gone = 0, used = 0, auto = 0; double fill = 0, pull = 0;
        foreach (var c in inf.Chutes) { var e = Ent(v, c); switch (State(v, c)) { case Packed: packed++; if (e.Num("auto") > .5) auto++; break; case Open: open++; fill += e.Num("open"); pull += c.Pull; break; case Used: used++; break; default: gone++; break; } }
        var (oa, all) = Areas(v); V3 com = v.ToWorld(v.CoM); double land = LandingSpeed(v.Mass, open > 0 && packed == 0 ? oa : all, com);
        return $"\nPARACHUTES {inf.Chutes.Count}:" + (open > 0 ? $" {open} OPEN ({fill / open * 100:0}%), PULL {pull / (v.Mass * VesselPart.G0):0.0} G" : "") + (packed > 0 ? $"  {packed} PACKED ({(Ready(v) is var (any, why) && any ? "O: OPEN" : "NOT NOW: " + Short(why))}{(auto > 0 ? $"; {auto} BY HEIGHT" : "")})" : "") + (used > 0 ? $"  {used} TO PACK AGAIN" : "") + (gone > 0 ? $"  {gone} GONE" : "")
             + (all > 0 ? double.IsInfinity(land) ? "  NO AIR ON THE GROUND HERE" : $"  LANDING AT {land:0.0} M/S{(open > 0 && packed > 0 ? " (ALL OPEN)" : "")}" : "");
    }
}

/// <summary>A parachute's block: right click opens its panel (how high it opens by itself, its hardest pull, open, pack, cut loose).</summary>
public sealed class ParachuteBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static (Vessel v, List<Parachutes.Cell> c) Of(BlockEntity e)
    {
        if (e.Pos.Vessel is not { } v) return (null, null); var p = e.Pos; return (v, VesselPhysics.Get(v).Chutes.Where(c => c.X == p.X && c.Y == p.Y && c.Z == p.Z).ToList());
    }
    static string StateText(BlockEntity e) => (int)e.Num("state") switch { Parachutes.Packed => "PACKED", Parachutes.Open => $"OPEN {e.Num("open") * 100:0}%", Parachutes.Used => "USED: PACK IT AGAIN", _ => "GONE: PLACE A NEW ONE" };
    public override string UiText(BlockEntity e, string key)
    {
        var d = DEFS[e.BlockId].Vessel.Parachute; var (v, _) = Of(e); double rho = VesselPhysics.SurfaceDensity;
        switch (key)
        {
            case "now": return $"{StateText(e)}   {d.Diameter:0} M ACROSS, BEARS {d.Strength / 1000:0} KN";
            case "bears": return rho > 0 ? $"NEAR THE GROUND HERE: IT OPENS UNDER {Parachutes.OpenUnder(d, rho):0} M/S" : "NO AIR ON THIS WORLD: IT DOES NOTHING HERE";
            case "lands":
                if (v == null) return "IT WORKS ON A VESSEL";
                double a = Parachutes.Areas(v).all; return a <= 0 || rho <= 0 ? "" : $"THE SHIP ({CubePlanet.Mass.Text(v.Mass)}) LANDS AT {Parachutes.LandingSpeed(v.Mass, a, v.ToWorld(v.CoM)):0.0} M/S ON ALL OF THEM";
            case "auto": return e.Num("auto") > .5 ? "OPENS BY HEIGHT: ON" : "OPENS BY HEIGHT: OFF";
        }
        return null;
    }
    public override void UiSet(BlockEntity e, string key, double val)
    {
        if (key is not ("do_open" or "do_pack" or "do_cut")) { base.UiSet(e, key, val); return; }
        var (v, l) = Of(e); if (v == null) { UI.Note("Parachutes work on vessels", 2); return; }
        UI.Note(key == "do_open" ? Parachutes.OpenThese(v, l) : key == "do_pack" ? Parachutes.Pack(v, l) : Parachutes.Cut(v, l), 4);
    }
    public override string Describe(BlockEntity e) => $"PARACHUTE: {StateText(e)}{(e.Num("auto") > .5 && (int)e.Num("state") == Parachutes.Packed ? $"  OPENS {e.Num("auto_h"):0} M OVER THE GROUND" : "")}  (RIGHT CLICK: ITS PANEL; O WHILE FLYING: OPEN)";
}
