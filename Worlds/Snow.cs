using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// Snow that lies: where it snows (<see cref="Weather"/>) layers of an eighth of a block come down on the ground, one at a time, and go again one at a time once it is warmer than <see cref="Melts"/>.
/// <list type="bullet">
/// <item><b>How deep it lies</b> follows from the place and the hour alone, as the weather does: what fell in the days before, less what melted and settled since. So land one comes to has the snow
/// that fell there while nobody looked, and nothing has to be kept for it.</item>
/// <item><b>Where it lies</b>: on whatever has a whole top and nothing over it that stops rain: ground, leaves, ice, roofs, glass; not on water, plants, lamps, half blocks, nor under a ship.
/// Where the wind left it, it is a layer deeper or shallower than beside it.</item>
/// <item><b>What one does to it stays</b>: only what falls or melts from then on is added or taken away. A path that was cleared is white again after the next snow.</item>
/// <item><b>It is soft</b>: one sinks in by a layer, and a ship's legs and wheels press through it to the ground.</item>
/// </list>
/// The land's own snow (the block <see cref="Snow"/>, where the ground was made with it) stays the year round.
/// </summary>
public static class SnowCover
{
    /// <summary>Over so many degrees C it melts; so many layers an hour and degree over that. (It falls under .8, <see cref="Weather"/>.)</summary>
    public const double Melts = 1, MeltRate = .25;
    /// <summary>The most that comes down by itself (layers; 8: a whole block).</summary>
    public const int Most = 8;
    /// <summary>A layer in mm of rain: an eighth of a cubic metre, new and half as heavy as the block of old, pressed snow (<see cref="Blocks.Snow"/>); so many hours until what lies has settled to a third (new snow is mostly air).</summary>
    static double Mm => DEFS[Blocks.Snow].Mass / 16; const double Settles = 15, Step = .5, Back = 90; /* (so long back that next to nothing is left of what fell before: looked at over three days, old snow was all gone at once, in the hardest frost) */

    // ---------- what fell at a place, by half hours of the weather's clock
    /// <summary>A place some 1.2 km wide: how much came down (layers an hour) and what the hour did to how warm it is (<see cref="Climate.When"/>) at the start of each half hour.</summary>
    sealed class Spot { public long First = long.MinValue; public float[] Fell = new float[N]; public Climate.Then[] Then = new Climate.Then[N]; public double Lat, Lon; }
    const int N = (int)(Back / Step) + 2; static readonly Dictionary<long, Spot> spots = new(); static (PlanetDef p, int level) of;
    public static bool Any => Weather.Any && World.Planet.Sea > 0 && SeaId == Water;

    static Spot At(V3 u)
    {
        if (!ReferenceEquals(of.p, World.Planet) || of.level != Weather.Level || spots.Count > 3000) { spots.Clear(); of = (World.Planet, Weather.Level); }
        double lat = Math.Asin(Math.Clamp(u.Y, -1, 1)), lon = Math.Atan2(u.X, u.Z), s = 1200 / Math.Max(World.R, 1), row = Math.Floor(lat / s), wide = s / Math.Max(.02, Math.Cos(row * s)), col = Math.Floor(lon / wide); long k = ((long)row << 32) ^ (uint)(int)col;
        if (!spots.TryGetValue(k, out var q)) spots[k] = q = new Spot { Lat = Math.Clamp((row + .5) * s, -1.57, 1.57), Lon = (col + .5) * wide };
        long first = (long)Math.Floor(Orrery.Hours / Step) - (N - 2); if (q.First == first) return q;
        long d = first - q.First; int keep = q.First != long.MinValue && d > 0 && d < N ? (int)(N - d) : 0; if (keep > 0) { Array.Copy(q.Fell, N - keep, q.Fell, 0, keep); Array.Copy(q.Then, N - keep, q.Then, 0, keep); }
        V3 mid = new(Math.Cos(q.Lat) * Math.Sin(q.Lon), Math.Sin(q.Lat), Math.Cos(q.Lat) * Math.Cos(q.Lon)); for (int i = keep; i < N; i++) { q.Fell[i] = (float)(Weather.Fell(q.Lat, q.Lon, (first + i) * Step) * WeatherWork.Faster / Mm); q.Then[i] = Climate.When(mid, (first + i) * Step); } q.First = first; return q;
    }
    /// <summary>So many layers more an hour at that temperature: what falls stays if it is cold, what lies melts if it is warm, the faster in the rain.</summary>
    static double Change(double fell, double t) => t < .8 ? fell * Math.Exp(.05 * Math.Min(0, t)) /* (the colder the air, the less water it can carry: little falls in the hardest frost) */ : t > Melts ? -(t - Melts) * MeltRate - fell * .1 : 0;
    static double Change(Spot q, int i, in Climate.Place c) => Change(q.Fell[i], c.At(q.Then[i]));
    /// <summary>What lies after so many hours more. (Its own weight presses it together: the deeper it is, the less a snowfall adds. So it is hardly ever as deep as it can get, and one sees it grow.)</summary>
    static double After(double lies, double change, double hours) => Math.Clamp(lies * (1 - hours / Settles) + (change > 0 ? change * (1 - lies / Most) : change) * hours, 0, Most);
    /// <summary>What lies at the start of a half hour.</summary>
    static double Lies(Spot q, in Climate.Place c, long half)
    {
        double lies = 0; for (int i = 0; i < half - q.First; i++) { if (lies == 0 && q.Fell[i] == 0 && q.Fell[i + 1] == 0) continue; lies = After(lies, (Change(q, i, c) + Change(q, i + 1, c)) / 2, Step); } return lies;
    }
    /// <summary>How deep it lies at p now (layers, 0 to 8).</summary>
    public static double Depth(V3 p)
    {
        if (!Any) return 0; var q = At(M.Nrm(p)); var c = Climate.OnGround(M.Nrm(p), p.Len - World.R); long half = (long)Math.Floor(Orrery.Hours / Step); int k = (int)(half - q.First); double part = Orrery.Hours / Step - half, a = Change(q, k, c), b = Change(q, k + 1, c); return After(Lies(q, c, half), a + (b - a) * part / 2, Step * part);
    }

    // ---------- the whole planet, for the land too far away to have blocks: coarser, every four hours over the same days
    internal const int FarW = 256, FarH = 128; const int FarN = 23; const double FarStep = 4; static readonly Dictionary<long, float[]> hours = new(); static Climate.Place[] farWarm; static (PlanetDef p, int level, double r) farOf;
    /// <summary>How deep it lies all over at an hour (layers; FarW x FarH, as <see cref="Weather.Map"/>'s picture lies).</summary>
    internal static float[] Far(double at)
    {
        var o = new float[FarW * FarH]; double now = at / FarStep; long last = (long)Math.Floor(now) + 1; double part = now - Math.Floor(now);
        lock (hours)
        {
            var key = (World.Planet, Weather.Level, World.R); if (!ReferenceEquals(farOf.p, key.Planet) || farOf.level != key.Level || farOf.r != key.R) 
            {
                hours.Clear(); farOf = key; var w = new Climate.Place[FarW * FarH]; Parallel.For(0, FarH, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, y => { for (int x = 0; x < FarW; x++) { V3 u = Dir(x, y); w[y * FarW + x] = Climate.OnGround(u, Weather.Height(Math.Asin(u.Y), Math.Atan2(u.X, u.Z))); } }); farWarm = w;
            }
            foreach (long k in hours.Keys.Where(k => k > last + 2 || k < last - FarN).ToList()) hours.Remove(k);
            var all = new float[FarN + 1][]; for (int i = 0; i <= FarN; i++) { long k = last - FarN + i; if (!hours.TryGetValue(k, out all[i])) hours[k] = all[i] = Weather.FellAll(k * FarStep, FarW, FarH); }
            var suns = Enumerable.Range(0, FarN + 1).Select(j => Orrery.SunThen((last - FarN + j) * FarStep)).ToArray(); Parallel.For(0, FarH, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, y =>
            {
                for (int x = 0; x < FarW; x++)
                {
                    int n = y * FarW + x; double most = 0; for (int i = 0; i <= FarN; i++) most = Math.Max(most, all[i][n]); if (most == 0) continue; V3 u = Dir(x, y); double lies = 0, a = double.NaN;
                    for (int i = 0; i < FarN; i++)
                    {
                        if (lies == 0 && all[i][n] == 0 && all[i + 1][n] == 0) { a = double.NaN; continue; } double C(int j) => Change(all[j][n] * WeatherWork.Faster / Mm, farWarm[n].At(Climate.When(u, suns[j]))); double p = i == FarN - 1 ? part : 1; if (double.IsNaN(a)) a = C(i); double b = C(i + 1); lies = After(lies, a + (b - a) * p / 2, FarStep * p); a = b;
                    }
                    o[n] = (float)lies;
                }
            });
        }
        return o;
    }

    static V3 Dir(int x, int y) { double lat = Math.PI / 2 - (y + .5) * Math.PI / FarH, lon = (x + .5) * 2 * Math.PI / FarW - Math.PI; return new(Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat), Math.Cos(lat) * Math.Cos(lon)); }

    // ---------- the blocks
    static int layer = -2; public static int Layer => layer != -2 ? layer : layer = GameAssets.BlockReg.Has("snow_layer") ? GameAssets.BlockReg.Id("snow_layer") : -1;
    public static bool Is(int id) => id > 0 && id == Layer;
    /// <summary>Does snow lie on this block: is its top whole, and not hot?</summary>
    public static bool Holds(int id) => id > 0 && !LIQ[id] && !EMI[id] && LIGHTL[id] == 0 && MODEL[id] == ModelCube && (LEAFS[id] || OPQ[id] != 0 || AIRT[id]);
    /// <summary>Is there snow at this place, so high as one stands on it? (What walks sinks in by a layer.)</summary>
    internal static bool Carries(double x, double y, double z, double ly) => BlockPos.TryAt(x, y, z, out var p) && ly < (Layers(p.State) - 1) / 8.0;
    public static int Layers(int state) => (state & 7) + 1;
    /// <summary>Where the wind leaves more of it: 0..1, smooth over some metres and a little from block to block.</summary>
    static double Lie(int f, int x, int z)
    {
        static double H(int f, int x, int z) { uint h = (uint)(x * 374761393 + z * 668265263 + f * 974711); h = (h ^ h >> 13) * 1274126177u; return (h ^ h >> 16) / 4294967296.0; }
        int i = x >> 3, j = z >> 3; double a = (x & 7) / 8.0, b = (z & 7) / 8.0; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); double s = (H(f, i, j) * (1 - a) + H(f, i + 1, j) * a) * (1 - b) + (H(f, i, j + 1) * (1 - a) + H(f, i + 1, j + 1) * a) * b;
        return Math.Clamp(s * .75 + H(f, x + 7919, z) * .25, 0, .9999);
    }

    /// <summary>What is laid out in a chunk: at its eight corners (x, z, y; the same for the chunks that share them, so nothing jumps from one to the next) how warm
    /// it is there (<see cref="Climate.Place"/>), how deep the snow laid out is, how deep it was at the last full half hour, and which that was.</summary>
    public sealed class Laid { internal readonly Climate.Place[] Warm = new Climate.Place[8]; public readonly double[] Deep = new double[8], Then = new double[8], Now = new double[8]; public readonly V3[] At = new V3[8]; public long Half = long.MinValue; public double Most => Deep.Max(); }
    /// <summary>How deep it lay in chunks of the save when they were last looked after (chunk key: its corners).</summary>
    static readonly Dictionary<long, double[]> kept = new();
    static readonly List<Chunk> round = new(); static int next; static double due;
    public static void Reset() { spots.Clear(); kept.Clear(); round.Clear(); next = 0; }
    static bool Touched(Chunk ch) => ecount.TryGetValue(ch.key, out int n) && n > 0 || WorldSave.IsSaved(ch.key);

    /// <summary>Goes round the loaded land, all of it in some three seconds.</summary>
    public static void Tick(double dt)
    {
        if (!World.Started || !Any || Layer < 0) return; if (next >= round.Count) { round.Clear(); next = 0; due = 0; foreach (var ch in chunks.Values) if (!ch.core && ch.built && ch.d != null && (ch.snow != null || Touched(ch))) round.Add(ch); if (round.Count == 0) return; }
        due += round.Count * dt / 3; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); V3 cam = new(C.x, C.y, C.z);
        for (; due >= 1 && next < round.Count; due--, next++)
        {
            var ch = round[next]; if (ch.d == null || !chunks.TryGetValue(ch.key, out var c) || c != ch) continue; double far = (new V3(ch.mx, ch.my, ch.mz) - cam).Len; if (ch.snow == null) Dress(ch); else Follow(ch, far < 100 ? .04 : .2);
            if (System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds > .7) { next++; due = Math.Min(due - 1, 4); break; }
        }
    }
    /// <summary>A chunk just made, before it is drawn: the snow that lies there. (Its neighbours are there: whatever stands over it is known.) Only where there is ground, or something somebody built.</summary>
    internal static void Dress(Chunk ch)
    {
        if (ch.snow != null || ch.core || ch.d == null || Layer < 0 || !Any) return; Band B = bands[ch.band]; double r0 = B.inner + ch.cy * CS - R; if (r0 > HMAX + 40 || r0 + CS < -4) return; if (!Touched(ch)) { var land = ColsOf(B, ch.face, ch.cx, ch.cz); if (r0 + CS < land.lo - 24 || r0 > land.hi + 40) return; }
        var s = ch.snow = new Laid(); for (int i = 0; i < 8; i++) { V3 p = s.At[i] = Gp(B, ch.face, (ch.cz + (i >> 1 & 1)) * CS, (ch.cx + (i & 1)) * CS, R + r0 + (i >> 2) * CS); s.Warm[i] = Climate.OnGround(M.Nrm(p), p.Len - World.R); } if (kept.TryGetValue(ch.key, out var k)) k.CopyTo(s.Deep, 0); Follow(ch, 0);
    }

    /// <summary>Brings the snow of a chunk up to now, once it is by so many layers another.</summary>
    internal static void Follow(Chunk ch, double by)
    {
        if (ch.snow is not { } s) return; long half = (long)Math.Floor(Orrery.Hours / Step); double part = Orrery.Hours / Step - half, off = 0; bool any = false, gone = false;
        for (int i = 0; i < 8; i++)
        {
            var q = At(M.Nrm(s.At[i])); if (s.Half != half) s.Then[i] = Lies(q, s.Warm[i], half); int k = (int)(half - q.First); double a = Change(q, k, s.Warm[i]), b = Change(q, k + 1, s.Warm[i]); double now = s.Now[i] = After(s.Then[i], a + (b - a) * part / 2, Step * part); off = Math.Max(off, Math.Abs(now - s.Deep[i])); any |= now > 0; gone |= now <= 0 && s.Deep[i] > 0;
        }
        s.Half = half; if (off == 0 || off < by && !gone) return; int changed = Lay(ch, s, !any); s.Now.CopyTo(s.Deep, 0); if (changed > 0 && ch.built && (new V3(ch.mx, ch.my, ch.mz) - PlayerPhysics.P.p).Len < ch.cr + 3) Lift();
    }
    /// <summary>What lay so deep lies so deep now: each column by its own share more or less; none: all of it goes.</summary>
    static int Lay(Chunk ch, Laid s, bool none)
    {
        if (ch.solid) return 0; var d = ch.d; int id = Layer, changed = 0; Band B = bands[ch.band]; Chunk Over(int n) => (ch.cy + n) * CS < B.rows && chunks.TryGetValue(ck(ch.band, ch.face, ch.cx, ch.cy + n, ch.cz), out var o) && o.d != null && !o.emp ? o : null; Chunk over = Over(1), over2 = Over(2); List<Vessel> ships = null;
        var land = ColsOf(B, ch.face, ch.cx, ch.cz).h; double r0 = B.inner + ch.cy * CS - R;
        if (!none && Vessels.All.Count > 0) foreach (var v in Vessels.All) if (v.Count > 0 && (v.BoundsCentre - new V3(ch.mx, ch.my, ch.mz)).Len < v.BoundsRadius + ch.cr + 30) (ships ??= new()).Add(v);
        bool under = false, sky = ch.emp; // (nothing in it: only on the row under it can there be ground)
        for (int z = 0; z < CS; z++) for (int x = 0; x < CS; x++)
            {
                int y = sky ? -1 : CS - 1, i = x + CS * z; while (y >= 0 && (d[i + CS * CS * y] is var a && (a == 0 || !WeatherWork.Stops(a) && !LEAFS[a] && a != id && !LIQ[a]))) y--; // (through plants and fences: what stands there keeps the snow off)
                int on; int has = 0; if (y >= 0 && d[i + CS * CS * y] == id) { has = Layers(ch.st?[i + CS * CS * y] ?? 0); y--; on = y >= 0 ? d[i + CS * CS * y] : -1; } else on = y >= 0 ? d[i + CS * CS * y] : -1;
                int at = y + 1; if (at >= CS) continue; int here = d[i + CS * CS * at]; if (here != 0 && here != id) continue;
                double fx = (x + .5) / CS, fz = (z + .5) / CS, fy = (double)at / CS, lie = Lie(ch.face, ch.cx * CS + x, ch.cz * CS + z); double Mean(double[] v) => ((v[0] * (1 - fx) + v[1] * fx) * (1 - fz) + (v[2] * (1 - fx) + v[3] * fx) * fz) * (1 - fy) + ((v[4] * (1 - fx) + v[5] * fx) * (1 - fz) + (v[6] * (1 - fx) + v[7] * fx) * fz) * fy;
                double now = Mean(s.Now); int more = none || now < .01 ? -has : (int)Math.Floor(now + lie) - (int)Math.Floor(Mean(s.Deep) + lie); if (more == 0 || more < 0 && has == 0) continue;
                if (on == -1) { on = Blk(ch.band, ch.face, ch.cx * CS + x, ch.cy * CS - 1, ch.cz * CS + z); }
                int want = !Holds(on) ? 0 : Math.Clamp(has + more, 0, Most); if (want > has && (r0 + at < land[i] - 24 || Covered(over, i) || Covered(over2, i) || ships != null && Under(ships, new BlockPos(false, ch.band, ch.face, ch.cx * CS + x, ch.cy * CS + at, ch.cz * CS + z)))) continue; if (want == has) continue;
                d[i + CS * CS * at] = (ushort)(want == 0 ? 0 : id); BlockStates.Store(ch, i + CS * CS * at, want == 0 ? 0 : want - 1); changed++; under |= at == 0 && (want == 0 || has == 0);
            }
        if (changed > 0) { ch.emp = ch.empty = ch.solid = false; ch.ver++; if (ch.built) ch.relight = true; }
        // (snow come or gone on its lowest row lies on the chunk under it: from far off that one is drawn white, or bare)
        if (under && Norm(ch.band, ch.face, ch.cx * CS + CS / 2, ch.cy * CS - 1, ch.cz * CS + CS / 2) && chunks.TryGetValue(ck(NB, NF, NX >> 5, NY >> 5, NZ >> 5), out var low)) { low.ver++; if (low.built) low.relight = true; }
        return changed;
    }
    /// <summary>Is something over this column in the chunk over it?</summary>
    static bool Covered(Chunk over, int i) { if (over == null) return false; var d = over.d; for (int y = 0; y < CS; y++) { int id = d[i + CS * CS * y]; if (id != 0 && (WeatherWork.Stops(id) || LEAFS[id])) return true; } return false; }
    static bool Under(List<Vessel> ships, BlockPos p) { V3 c = p.Center, u = M.Nrm(c); foreach (var v in ships) for (double h = -.4; h < 24; h += .8) { V3 q = c + u * h; if ((q - v.BoundsCentre).Len < v.BoundsRadius + 1 && v.SolidAt(q)) return true; } return false; }
    /// <summary>One who stands where it got deeper stands higher (pushed out sideways otherwise, as out of a wall).</summary>
    static void Lift() { var p = PlayerPhysics.P; if (!p.on || p.fly || p.ride != null || !Collision.Pcol(p.p, PlayerPhysics.HW)) return; V3 g = M.Nrm(p.p); for (double up = .02; up <= .3; up += .02) if (!Collision.Pcol(p.p + g * up, PlayerPhysics.HW)) { p.p += g * up; return; } }

    /// <summary>Snow somebody put down where none lies by itself (in a room, under a roof, on a summer's day) is come across now and then: a layer goes if it is warm.</summary>
    internal static void Found(BlockPos p)
    {
        if (Atmosphere.RoomAt(p) is { Leaking: false } r) { if (r.Temp > 273.15 + Melts) Take(p); return; }
        if (chunks.TryGetValue(ck(p.B, p.F, p.X >> 5, p.Y >> 5, p.Z >> 5), out var ch) && ch.snow?.Most > 0 && WeatherWork.OpenTo(p)) return; if (Climate.At(p.Center, water: false).T > 273.15 + Melts) Take(p);
    }
    /// <summary>A layer less.</summary>
    static void Take(BlockPos p) { int n = Layers(p.State); if (n > 1) BlockStates.Set(p, n - 2, true); else p.Set(0); }

    // ---------- in a save (world.json): for its chunks that keep what lies in them, how deep it was
    public static JsonNode Save()
    {
        JsonArray A(double[] v) => new(v.Select(x => (JsonNode)Math.Round(x, 2)).ToArray()); var o = new JsonObject(); foreach (var (k, v) in kept) if (!chunks.TryGetValue(k, out var c) || c.snow == null) o[k.ToString("x")] = A(v);
        foreach (var ch in chunks.Values) if (!ch.core && ch.snow?.Most > 0 && Touched(ch)) o[ch.key.ToString("x")] = A(ch.snow.Deep); return o.Count > 0 ? o : null;
    }
    public static void Load(JsonNode j) { Reset(); foreach (var ch in chunks.Values) ch.snow = null; if (j is JsonObject o) foreach (var (k, v) in o) if (v is JsonArray { Count: 8 } a) kept[long.Parse(k, System.Globalization.NumberStyles.HexNumber)] = a.Select(x => (double)x).ToArray(); }
}

/// <summary>A layer of snow, one to eight (state "layers"): another put on it makes it deeper; without something under it, it is gone.</summary>
public sealed class SnowLayerBehavior : BlockBehavior
{
    public override bool CanPlaceAt(BlockPos at, int id, out string why) { why = "Snow needs a whole block under it"; return at.TryOffset(0, -1, 0, out var on) && (SnowCover.Holds(on.Id) || SnowCover.Is(on.Id) && SnowCover.Layers(on.State) == 8); }
    public override void OnNeighborChanged(BlockPos p, int id, BlockPos from) { if (p.TryOffset(0, -1, 0, out var on) && (p.V != 0 || on.Loaded) && !SnowCover.Holds(on.Id) && !SnowCover.Is(on.Id)) BlockActions.Break(p); }
    public override IEnumerable<ItemStack> Harvest(BlockPos p, int id, int state) => new[] { new ItemStack(GameAssets.ItemReg.Id("snow_layer"), SnowCover.Layers(state)) };
}
