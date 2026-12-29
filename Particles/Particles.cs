namespace CubePlanet;

/// <summary>One particle: where it is and how fast, in the world or (Air.Ship) in the ship it is aboard.</summary>
public struct Particle { public V3 P, V; public float T, Life, Size, Seed, Turn, Spin; public ParticleKind Kind; public Particles.Air Air; public int Block; /* it lies where it fell */ public bool Rests; }

/// <summary>
/// Particles (VESSELS.md section 98): fire, smoke, blasts, sparks, spray. They are nothing one can touch and are never saved. What there is of them says Assets/particle_definitions.txt: kinds of particle (how one looks and moves) and effects
/// (which of them, how many, which way). Anything in the game makes an effect by its name:
/// <code>Particles.Summon("explosion", at, size: 6);                      // over by itself
/// var fire = Particles.Summon("bonfire", at); ... fire.Stop();           // one that lasts: move it (At, Way), stop it</code>
/// The creative window's EFFECTS page lists them all and summons them too. Drawn by <see cref="ParticleDraw"/>.
/// </summary>
public static class Particles
{
    /// <summary>So many at once at most: near it effects are made of fewer.</summary>
    public const int Most = 6000;
    static readonly Particle[] all = new Particle[Most]; static int count; static readonly List<Emitter> emitters = new(); static readonly Random rnd = new(7); static double clock; static int turn;
    public static int Count => count; public static ReadOnlySpan<Particle> All => all.AsSpan(0, count); public static IReadOnlyList<Emitter> Emitters => emitters;
    /// <summary>Milliseconds the last step took.</summary>
    public static double StepMs;

    /// <summary>What is round an effect, looked up once for all its particles: which way up is, gravity (in Earth's), how thick the air (Earth's at the sea: 1), the wind, the ship it is aboard, the light of a fire beside it, how open it lies to the sky.</summary>
    public sealed class Air { public V3 Up, Fall, Wind; public double G, Thick; public Vessel Ship; public float Lamp, Sky = 1; }

    /// <summary>An effect going on: one that lasts stays till its time is over or it is stopped.</summary>
    public sealed class Emitter
    {
        public EffectDef Def; public V3 At, Way, Vel; public Vessel Ship; public double Size, Amount = 1, Age; public int Block; public float Lamp; public bool Done; internal double[] Owed; internal Air Round; internal double Looked = -9; internal string Place;
        public void Stop() => Done = true;
        /// <summary>Where it is in the world now.</summary>
        public V3 World => Ship != null ? Ship.ToWorld(At) : At;
    }

    public static void Clear() { count = 0; emitters.Clear(); }
    /// <summary>The definitions were read again: what goes on by the old ones ends.</summary>
    internal static void Forget() { var l = emitters.Where(e => e.Def.Endless && ParticleDefs.Effects.ContainsKey(e.Def.IdName)).ToList(); foreach (var e in l) { e.Def = ParticleDefs.Effects[e.Def.IdName]; e.Owed = new double[e.Def.Parts.Length]; } count = 0; emitters.Clear(); emitters.AddRange(l); }

    static V3 Any() { double y = rnd.NextDouble() * 2 - 1, a = rnd.NextDouble() * 2 * Math.PI, q = Math.Sqrt(1 - y * y); return new V3(q * Math.Cos(a), y, q * Math.Sin(a)); }
    static V3 Side(V3 u) => M.Nrm(M.Cross(Math.Abs(u.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0), u));

    /// <summary>What is round a world point (aboard a ship: in the ship's own frame, with the gravity felt there and no wind).</summary>
    public static Air Around(V3 w, Vessel ship = null, float lamp = 0)
    {
        V3 g = ship != null ? VesselPhysics.FeltAt(ship, w) : VesselPhysics.GravityAt(w); double thick = Math.Clamp(VesselPhysics.DensityAt(w) / Atmosphere.StdDensity, 0, 4);
        V3 up = g.Len > 1e-3 ? M.Nrm(g) * -1 : M.Nrm(w); var a = new Air { G = g.Len / 9.81, Thick = thick, Ship = ship, Lamp = lamp };
        if (ship != null) { a.Up = ship.DirToLocal(up); a.Fall = ship.DirToLocal(g); if (Indoors(ship, w)) a.Thick = Math.Max(a.Thick, 1); } else { a.Up = up; a.Fall = g; a.Wind = thick > .001 ? WeatherWork.Blow(w) : new V3(); a.Sky = BlockPos.TryAt(w.X, w.Y, w.Z, out var p) && p.Loaded && !WeatherWork.OpenTo(p) ? .45f : 1; }
        return a;
    }
    static bool Indoors(Vessel v, V3 w) { V3 l = v.ToLocal(w); v.CellAtLocal(l, out int x, out int y, out int z); return Atmosphere.RoomAt(v.At(x, y, z)) != null; }

    /// <summary>Makes an effect by its name. at: in the world; size (m): how big (its own usual size where none is given); way: where "along" goes; vel: what it moves with; ship: it stays with that ship; amount: how many of its particles; block: whose bits and
    /// colour it has; lamp: how brightly a fire beside it lights its smoke. Null: there is no such effect, or it is too far off to be seen.</summary>
    public static Emitter Summon(string effect, V3 at, double size = 0, V3 way = default, V3 vel = default, Vessel ship = null, double amount = 1, int block = 0, float lamp = 0, bool wet = false)
    {
        if (!ParticleDefs.Effects.TryGetValue(effect, out var d)) return null; if (size <= 0) size = d.Size; if (!d.Endless && (at - new V3(C.x, C.y, C.z)).Len > d.Far * Math.Max(1, size)) return null;
        var e = new Emitter { Def = d, At = ship != null ? ship.ToLocal(at) : at, Way = way.Len2 > 0 ? M.Nrm(ship != null ? ship.DirToLocal(way) : way) : default, Vel = ship != null ? new V3() : vel, Ship = ship, Size = size, Amount = amount, Block = block, Lamp = lamp, Owed = new double[d.Parts.Length] };
        Look(e, wet); foreach (var p in d.Parts) if (p.Rate <= 0 && p.After <= 0) Burst(e, p, p.Count.Pick(rnd)); if (d.Endless || d.Lasts > 0 || d.Parts.Any(p => p.After > 0)) emitters.Add(e); return e;
    }
    /// <summary>One particle by itself (a block's bit flying from where the block was).</summary>
    public static void One(string kind, V3 at, V3 vel, Air air, double size = 1, int block = 0) { if (count < Most && ParticleDefs.Kinds.TryGetValue(kind, out var k)) Add(k, at, vel, air, size, 1, 0, block); }

    static void Look(Emitter e, bool wet)
    {
        V3 w = e.World; e.Round = Around(w, e.Ship, e.Lamp); e.Looked = e.Age; bool water = wet || e.Ship == null && BlockAccess.GetAt(w.X, w.Y, w.Z) is var id && id > 0 && LIQ[id]; e.Place = water ? "water" : e.Round.Thick > .03 ? "air" : "space";
    }
    /// <summary>Is the ground just under it (what a blast throws up dust from)?</summary>
    static bool OnGround(Emitter e, out int block)
    {
        block = 0; if (e.Ship != null) return false; V3 u = M.Nrm(e.At); for (double h = 0; h <= Math.Max(1.5, e.Size * .6); h += .5) { V3 q = e.At - u * h; int id = BlockAccess.GetAt(q.X, q.Y, q.Z); if (id > 0 && LIQ[id]) return false; if (id > 0 && Collision.TerrainSolidAt(q.X, q.Y, q.Z)) { block = id; return true; } } return false;
    }
    static void Burst(Emitter e, EffectPart p, double many)
    {
        int under = 0; if (p.In.Length > 0 && (p.In == "ground" ? e.Place != "air" && e.Place != "space" || !OnGround(e, out under) : p.In != e.Place)) return;
        double full = count / (double)Most, x = many * e.Amount * (full > .5 ? Math.Max(0, 2 - 2 * full) : 1); int n = (int)Math.Floor(x + rnd.NextDouble()); if (n <= 0) return; var a = e.Round; V3 up = a.Up, way = e.Way.Len2 > 0 ? e.Way : up; double s = e.Size, slow = Math.Pow(Math.Max(.01, s), e.Def.Slower);
        for (int i = 0; i < n && count < Most; i++)
        {
            V3 r = Any(), d = p.Way switch { ParticleWay.Up => up, ParticleWay.Along => way, ParticleWay.Flat => M.Nrm(r - up * M.Dot(r, up) + Side(up) * 1e-6), _ => r }; if (p.Spread > 0) d = M.Nrm(d + Any() * p.Spread); V3 at = e.At + r * (p.Within * s * (p.Way == ParticleWay.Out ? 1 : Math.Cbrt(rnd.NextDouble()))); if (p.Way == ParticleWay.Flat) at = e.At + d * (p.Within * s);
            Add(p.Kind, at, e.Vel + (d * p.Speed.Pick(rnd) + up * p.Lift) * s, a, s * p.SizeBy, slow, p.Over * slow * rnd.NextDouble(), under > 0 ? under : e.Block);
        }
    }
    static void Add(ParticleKind k, V3 at, V3 vel, Air a, double size, double slow, double late, int block)
        => all[count++] = new Particle { Kind = k, P = at, V = vel, Air = a, T = (float)-late, Life = (float)(k.Life.Pick(rnd) * slow), Size = (float)(k.Size.Pick(rnd) * (k.Look is ParticleLook.Spark or ParticleLook.Cube or ParticleLook.Drop ? Math.Pow(size, .4) : size)) /* (a bigger blast throws more of its fire about, not much bigger sparks) */, Seed = rnd.NextSingle(), Turn = rnd.NextSingle() * 6.283f, Spin = (float)(k.Spin.Pick(rnd) * (rnd.Next(2) * 2 - 1) * 6.283 / slow), Block = block };

    /// <summary>Each frame, by the ships' clock.</summary>
    public static void Tick(double dt)
    {
        if (dt <= 0 || count == 0 && emitters.Count == 0) { StepMs = 0; return; } long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); double h = Math.Min(dt, .1); clock += h;
        for (int i = emitters.Count - 1; i >= 0; i--)
        {
            var e = emitters[i]; double was = e.Age; e.Age += h; if (e.Ship != null && !Vessels.All.Contains(e.Ship)) e.Done = true; bool far = false; if (!e.Done) { if (e.Ship == null) e.At += e.Vel * h; far = (e.World - new V3(C.x, C.y, C.z)).Len > e.Def.Far * Math.Max(1, e.Size); if (!far && e.Age - e.Looked > 1) Look(e, false); }
            bool later = false; double slow = Math.Pow(Math.Max(.01, e.Size), e.Def.Slower), lasts = e.Def.Lasts * slow; if (!e.Done) for (int k = 0; k < e.Def.Parts.Length; k++)
                {
                    var p = e.Def.Parts[k]; double after = p.After * slow; if (p.Rate <= 0) { if (p.After > 0 && was < after && e.Age >= after) Burst(e, p, p.Count.Pick(rnd)); later |= p.After > 0 && e.Age < after; continue; }
                    if (e.Age < after || far) continue; e.Owed[k] += p.Rate * h / slow; double whole = Math.Floor(e.Owed[k]); if (whole <= 0) continue; e.Owed[k] -= whole; Burst(e, p, whole);
                }
            if (e.Done || !e.Def.Endless && e.Age >= lasts && !later) { emitters[i] = emitters[^1]; emitters.RemoveAt(emitters.Count - 1); }
        }
        turn++; for (int i = count - 1; i >= 0; i--) if (!Step(ref all[i], h, (i + turn & 3) == 0)) { all[i] = all[--count]; all[count] = default; }
        StepMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
    static bool Step(ref Particle b, double h, bool feel)
    {
        b.T += (float)h; if (b.T >= b.Life) return false; if (b.T < 0 || b.Rests) return true; var k = b.Kind; var a = b.Air; if (a.Ship != null && a.Ship.Count == 0) return false; b.Turn += b.Spin * (float)h;
        if (k.Rise != 0) b.V += a.Up * (k.Rise * a.G * Math.Min(1.5, a.Thick) * h); if (k.Fall != 0) b.V += a.Fall * (k.Fall * h);
        if (k.Drag > 0 && a.Thick > 0) { double f = 1 - Math.Exp(-k.Drag * Math.Min(3, a.Thick) * h); V3 to = a.Wind * k.Wind; b.V += (to - b.V) * f; }
        if (k.Stir > 0 && a.Thick > .02)
        {   // the air's eddies: a smooth push that differs from place to place and goes by
            double q = .9 / Math.Max(.3, b.Size), t = clock * 1.1 + b.Seed * 3; V3 e = a.Up, s = Side(e), n = M.Cross(e, s); double x = M.Dot(b.P, s) * q % 6283.1853, y = M.Dot(b.P, e) * q % 6283.1853, z = M.Dot(b.P, n) * q % 6283.1853;
            b.V += (s * (Math.Sin(y * 1.1 + t) + Math.Sin(z * 1.7 - t * 1.3)) + n * (Math.Sin(x * 1.3 - t * .9) + Math.Sin(y * 1.9 + t * 1.6)) + e * (.6 * Math.Sin(x * 1.5 + z + t))) * (k.Stir * h * 1.6);
        }
        if (k.Bounces && feel && a.Ship == null)
        {   // (each looks for the ground every fourth step, that far ahead)
            V3 way = b.V * (h * 4); int parts = Math.Clamp((int)Math.Ceiling(way.Len / .8), 1, 6); bool hit = false; for (int i = 1; i <= parts && !hit; i++) { V3 q = b.P + way * (i / (double)parts); hit = Collision.TerrainSolidAt(q.X, q.Y, q.Z); }
            if (hit) { double vu = M.Dot(b.V, a.Up); b.V = (b.V - a.Up * vu) * .5 + a.Up * (Math.Abs(vu) * .25); b.Spin *= .5f; if (b.V.Len < 1) { b.V = new V3(); b.Rests = true; return true; } }
        }
        b.P += b.V * h; return true;
    }
}
