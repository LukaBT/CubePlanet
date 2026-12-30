namespace CubePlanet;

/// <summary>
/// All that is heard. Anything in the game makes a sound by its name; how loud it arrives, how dull, from where and when works out <see cref="Hearing"/>:
/// <code>Sounds.Play("dock", at, ship: v);              // once
/// Sounds.Hold(key, "hiss", at, ship, 90);       // goes on as long as it is asked for again
/// Sounds.Of(id, "break", at);                   // what a block sounds like</code>
/// What goes on by itself (engines, wind, rain, the sea, fires, machines) is gathered each frame in SoundSources.cs. Off (tests, benches without a tape) all of it does nothing.
/// </summary>
public static partial class Sounds
{
    /// <summary>Is anyone listening?</summary>
    public static bool On { get; private set; }
    static int thread; static double clock; static bool quiet = true; static readonly Random rnd = new(11);
    /// <summary>A sound under way to the ears, or waiting for its moment.</summary>
    sealed class Waiting { public SoundDef D; public V3 P; public Vessel Ship; public double Air, Solid, Speed, Since, After; }
    static readonly List<Waiting> waiting = new(); static readonly Dictionary<string, (double at, int n)> lately = new();
    /// <summary>One that lasts.</summary>
    sealed class Lasting { public Mixer.Voice V; public SoundDef D; public Hearing.Way Way; public double Far = double.NaN, Speed = 1; public int Seen; }
    static readonly Dictionary<long, Lasting> lasting = new(); static int frame;
    /// <summary>The last ones that reached the ears (tests, F3): name, dB, Hz, when.</summary>
    public static readonly List<(string name, double db, double cut, double at)> Log = new();
    public static int Going => lasting.Count; public static int Under => waiting.Count; public static double Clock => clock; /** <summary>Milliseconds the last frame's work took, and the most since it was last set to 0.</summary> */ public static double Ms, Worst;

    public static void Begin(bool speakers) { On = true; thread = Environment.CurrentManagedThreadId; Clear(); if (speakers) SoundOut.Start(); }
    public static void End() { if (!On) return; On = false; SoundOut.Stop(); Clear(); Mixer.Clear(true); }
    static void Clear() { waiting.Clear(); held.Clear(); tracks.Clear(); lately.Clear(); Log.Clear(); foreach (var l in lasting.Values) l.V?.End(); lasting.Clear(); Machines.Clear(); quiet = true; Hearing.Fresh(); Steps.Fresh(); }
    /// <summary>The file was read again: what goes on begins anew with the new ones.</summary>
    internal static void Forget() { foreach (var l in lasting.Values) l.V?.End(); lasting.Clear(); waiting.Clear(); }
    static bool Mine => On && Environment.CurrentManagedThreadId == thread;

    static double Volume(SoundGroup g) { var s = SET; return s.volAll * g switch { SoundGroup.Ships => s.volShips, SoundGroup.World => s.volWorld, SoundGroup.Machines => s.volMachines, SoundGroup.Blocks => s.volBlocks, _ => s.volScreen }; }
    /// <summary>A slider's place as loudness: half way down sounds half as loud.</summary>
    static float Heard(SoundGroup g) { double v = Volume(g); return away ? 0 : (float)(v * v); }
    static bool away; /** <summary>Another window is in front.</summary> */ public static void Away(bool a) => away = a && SET.volAway < .5;

    // ---------- once
    /// <summary>A sound at a world point (with ship: it goes along with it, and through its hull). air, solid: dB a metre away (nothing given: its own, and 14 less through the hull). after: seconds from now.</summary>
    public static void Play(string name, V3 at, double air = double.NaN, Vessel ship = null, double solid = double.NaN, double speed = 1, double after = 0)
    {
        if (!Mine || quiet || SoundDefs.Find(name) is not { } d) return; if (double.IsNaN(air)) air = d.Level; if (double.IsNaN(solid)) solid = ship != null ? air - 14 : 0; if (TimeWarp.Level > 1 && ship != Hearing.Ship) return;
        // (a hundred blocks breaking at once are not a hundred sounds: four of a kind in a tenth of a second)
        if (after <= 0) { var (t, n) = lately.GetValueOrDefault(name); if (clock - t > .1) (t, n) = (clock, 0); if (++n > 4) return; lately[name] = (t, n); }
        if (waiting.Count > 300) return; d.Take(0); waiting.Add(new Waiting { D = d, P = ship != null ? ship.ToLocal(at) : at, Ship = ship, Air = air, Solid = solid, Speed = speed * (1 + d.Vary * (rnd.NextDouble() * 2 - 1)), Since = clock, After = after });
    }
    /// <summary>One of the screen: a click.</summary>
    public static void Ui(string name) { if (!Mine || SoundDefs.Find(name) is not { } d || d.Take(rnd.Next(64)) is not { } s) return; float v = Heard(SoundGroup.Screen) * .5f; Mixer.Start(s, false, v, v, 1, 20000); }
    /// <summary>To try one out: as it is, right here (the options).</summary>
    static Mixer.Voice tried; public static void Try(SoundDef d) { tried?.End(); if (!Mine) return; float v = Heard(d.Group) * (float)Hearing.Gain(Math.Clamp(d.Level, 70, 105)); tried = Mixer.Start(d.Take(rnd.Next(64), true), d.Loop > 0, v, v, 1, 20000); if (tried != null && d.Loop > 0) tryTill = Environment.TickCount64 + 4000; } static long tryTill;

    /// <summary>What a block sounds like: "break", "place", "step", "hit", "use", "shut". Its own where it names one, else what it is made of.</summary>
    public static (string name, double more, double speed) Named(int id, string what)
    {
        if (id <= 0 || id >= DEFS.Length || DEFS[id] is not { } d) return (null, 0, 1); if (d.Sounds.TryGetValue(what, out var own)) return (own, 0, 1); if (what is "use" or "run") return (null, 0, 1); if (what == "shut") return d.Sounds.TryGetValue("use", out own) ? (own, 0, .93) : (null, 0, 1);
        if (!d.Sounds.TryGetValue("material", out var m)) return (null, 0, 1); if (SoundDefs.Has($"{m}_{what}")) return ($"{m}_{what}", 0, 1); return what switch { "place" => ($"{m}_break", -5, 1.12), "hit" => ($"{m}_break", 8, .85), _ => ($"{m}_step", 0, 1) };
    }
    public static void Of(int id, string what, V3 at, Vessel ship = null, double more = 0, double speed = 1) { if (!Mine) return; var (n, m, s) = Named(id, what); if (n != null) Play(n, at, SoundDefs.Find(n).Level + m + more, ship, speed: s * speed); }
    /// <summary>The same at a cell.</summary>
    public static void Of(int id, string what, BlockPos p, double more = 0) { if (Mine && p.Loaded) Of(id, what, p.Center, p.Vessel, more); }

    /// <summary>Something struck: J of energy (a kilogram falling a metre is 10).</summary>
    public static void Knock(int id, V3 at, double J, Vessel ship) { if (!Mine || J < .5) return; var (n, _, _) = Named(id, "hit"); if (n != null) { double l = Math.Min(150, 79 + 10 * Math.Log10(J)); Play(n, at, l, ship, l - 12, Math.Clamp(1.25 - .06 * Math.Log10(J), .55, 1.2)); } }

    // ---------- as long as it is asked for
    static readonly Dictionary<long, (string n, V3 p, Vessel ship, double air, double solid, double speed, double till)> held = new();
    /// <summary>One that goes on: asked for again at least every third of a second (a machine's tick is a tenth), else it ends. key: one's own number for it.</summary>
    public static void Hold(long key, string name, V3 at, Vessel ship, double air, double solid = double.NaN, double speed = 1) { if (Mine) held[key ^ 0x5A5A_0000_0000_0000] = (name, ship != null ? ship.ToLocal(at) : at, ship, air, double.IsNaN(solid) ? ship != null ? air - 14 : 0 : solid, speed, clock + .35); }

    static (float l, float r) Ears(double gain, V3 from, double side)
    {
        double x = M.Dot(from, C.rt) * side, a = (1 + .82 * x) * Math.PI / 4; return ((float)(gain * Math.Cos(a) * 1.414), (float)(gain * Math.Sin(a) * 1.414));
    }
    /// <summary>One that lasts, this frame: from there, so strong. shift: its pitch by how it moves (0: worked out here from how fast it comes nearer).</summary>
    static void Hum(long key, string name, V3 at, Vessel ship, double air, double solid = 0, double speed = 1, double shift = 0)
    {
        if (SoundDefs.Find(name) is not { } d || d.Loop <= 0) return; lasting.TryGetValue(key, out var l); if (l != null && l.D != d) { l.V?.End(); l = null; } double far = (at - Hearing.At).Len;
        if (l == null) { if (air - 20 * Math.Log10(Math.Max(1, far)) < 5 && !(solid > 15 && ship == Hearing.Ship && ship != null)) return; lasting[key] = l = new Lasting { D = d }; } l.Seen = frame; var h = Hearing.Hear(at, ship, air, solid, ref l.Way, clock);
        if (shift <= 0) { shift = 1; if (!double.IsNaN(l.Far) && step > 1e-4 && ship != Hearing.Ship && TimeWarp.Level == 0) { double v = (far - l.Far) / step, c = Math.Max(100, Hearing.Speed); if (Math.Abs(v) < c) shift = Math.Clamp(1 - v / c, .5, 1.9); } } l.Far = far; l.Speed += (shift * speed - l.Speed) * (l.V == null ? 1 : Math.Min(1, step * 8)); Put(l, h);
    }
    /// <summary>One heard all round (the wind, the rain): how loud it is at the ears.</summary>
    static void Air(long key, string name, double db, double cut, double speed = 1, V3 from = default, double side = 0)
    {
        if (SoundDefs.Find(name) is not { } d || d.Loop <= 0) return; if (!lasting.TryGetValue(key, out var l)) { if (db < 12) return; lasting[key] = l = new Lasting { D = d }; } l.Seen = frame; l.Speed = speed; Put(l, new(db, cut, from, side));
    }
    static void Put(Lasting l, Hearing.Heard h)
    {
        double g = Hearing.Gain(h.Loud) * Heard(l.D.Group); var (a, b) = Ears(g, h.From, h.Side); if (l.V == null || l.V.Over) { if (g < 1e-4 || l.D.Take(0) is not { } s) return; l.V = Mixer.Start(s, true, a, b, (float)l.Speed, (float)h.Cut, rnd.NextDouble()); if (l.V == null) return; }
        l.V.L = a; l.V.R = b; l.V.Speed = (float)l.Speed; l.V.Cut = (float)h.Cut;
    }

    // ---------- each frame
    static double step;
    /// <summary>After the camera is where it is. dt: real seconds. inWorld: false on the start screen and while a world is opened: all is quiet but the clicks.</summary>
    public static void Frame(double dt, bool inWorld)
    {
        if (!Mine) return; long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); step = dt; clock += dt; frame++; SoundDefs.Watch(dt); if (tried != null && tried.S != null && Environment.TickCount64 > tryTill && tryTill > 0) { tried.End(); tried = null; tryTill = 0; }
        if (!inWorld) { if (!quiet) { Clear(); Mixer.Room(0, .3); } SoundOut.Passed(dt); return; } quiet = false; Hearing.Listen(dt);
        for (int i = waiting.Count - 1; i >= 0; i--) if (Arrived(waiting[i])) { waiting[i] = waiting[^1]; waiting.RemoveAt(waiting.Count - 1); }
        Gather(dt); List<long> gone = null; foreach (var (k, q) in held) if (clock > q.till) (gone ??= new()).Add(k); else Hum(k, q.n, q.ship != null ? q.ship.ToWorld(q.p) : q.p, q.ship, q.air, q.solid, q.speed); if (gone != null) foreach (var k in gone) held.Remove(k);
        gone = null; foreach (var (k, l) in lasting) if (l.Seen != frame) { l.V?.End(); (gone ??= new()).Add(k); } if (gone != null) foreach (var k in gone) lasting.Remove(k);
        // the echo of the room one is in: long in a hall, none in the open
        if (Hearing.Room is { } room && Hearing.Z > .01 && !Hearing.Wet) { double q = Math.Cbrt(Math.Max(1, room.Free)); Mixer.Room(Math.Clamp(.1 + .02 * q, 0, .55), Math.Clamp(.16 * q, .12, 3.5)); } else Mixer.Room(Hearing.Open < .25 && Hearing.Z > .01 && !Hearing.Wet ? .3 * (1 - Hearing.Open * 4) : 0, 1.1); // (a cave)
        double at0 = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; if (at0 > Worst) { Worst = at0; } if (at0 > 3 && Program.Bench > 0) Console.WriteLine($"SLOW SOUND {at0:0.0} ms at {clock:0.0}, {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, paused {GC.GetTotalPauseDuration().TotalMilliseconds:0}, voices {Mixer.Voices}, going {lasting.Count}"); Ms = at0; SoundOut.Passed(dt);
    }
    /// <summary>Is it there by now? Then it is heard (or not, so far off). It goes at the speed of sound: thunder comes after the lightning.</summary>
    static bool Arrived(Waiting w)
    {
        double t = clock - w.Since - w.After; if (t < 0) return false; if (w.Ship != null && !Vessels.All.Contains(w.Ship)) { w.P = w.Ship.ToWorld(w.P); w.Ship = null; } V3 at = w.Ship != null ? w.Ship.ToWorld(w.P) : w.P; double r = (at - Hearing.At).Len; bool aboard = w.Ship != null && w.Ship == Hearing.Ship;
        if (!aboard && Hearing.Z <= 0 || t > 200) return true; if (!aboard && TimeWarp.Level == 0 && t * Hearing.Speed < r) return w.Air - 20 * Math.Log10(Math.Max(1, r)) < 0 && r > 100; var s = w.D.Take(rnd.Next(64)); if (s == null) return t > r / Hearing.Speed + 1.5; // (not made yet: a moment later)
        var way = new Hearing.Way(); var h = Hearing.Hear(at, w.Ship, w.Air, w.Solid, ref way, clock); double g = Hearing.Gain(h.Loud) * Heard(w.D.Group); if (Log.Count > 200) Log.RemoveRange(0, 100); Log.Add((w.D.IdName, h.Loud, h.Cut, clock)); if (g < 1e-4) return true;
        var (a, b) = Ears(g, h.From, h.Side); Mixer.Start(s, false, a, b, (float)w.Speed, (float)h.Cut); return true;
    }
    /// <summary>How loud one that lasts is now (dB; tests): by the sound's name, the loudest.</summary>
    public static double Now(string name) { double best = 0; foreach (var l in lasting.Values) if (l.D.IdName == name && l.V != null) best = Math.Max(best, Math.Max(l.V.L, l.V.R)); return best; }
    /// <summary>... and how fast it is played.</summary>
    public static double Pitch(string name) { double p = 0, best = -1; foreach (var l in lasting.Values) if (l.D.IdName == name && l.V != null && l.V.L + l.V.R > best) { best = l.V.L + l.V.R; p = l.Speed; } return p; }
    /// <summary>What lasts now, for benches: name, how loud, cut, speed.</summary>
    public static string Say() => string.Join(", ", lasting.Values.Where(l => l.V != null && Math.Max(l.V.L, l.V.R) > 1e-4).OrderByDescending(l => l.V.L + l.V.R).Take(12).Select(l => $"{l.D.IdName} {20 * Math.Log10(Math.Max(l.V.L, l.V.R)):0} dB/{l.V.Cut:0} Hz x{l.V.Speed:0.00}"));
}
public static partial class Sounds
{
    /// <summary>A block was used and is another now (a door opened, a switch): its "use", or "shut" when it closed.</summary>
    public static void Used(BlockPos p, int id, int was)
    {
        if (!Mine || !p.Loaded) return; bool shut = p.Id == id && DEFS[id]?.State.Find("open") is { Packed: true } f && f.Index((uint)was) != 0 && f.Index((uint)p.State) == 0; Of(id, shut ? "shut" : "use", p);
    }
    /// <summary>--sounds FOLDER: each sound as a .wav, to listen to or to change and use as its "file".</summary>
    public static int Export(string folder)
    {
        Directory.CreateDirectory(folder); long t0 = Environment.TickCount64; var all = SoundDefs.All.ToList(); Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, d => { var s = d.Take(0, true); var o = new float[s.Length * 2]; for (int i = 0; i < s.Length; i++) o[i * 2] = o[i * 2 + 1] = s[i]; Wav.Write(Path.Combine(folder, d.IdName + ".wav"), o); });
        Console.WriteLine($"{all.Count} sounds in {Environment.TickCount64 - t0} ms, {all.Sum(d => (long)d.Take(0, true).Length) / (double)Mixer.Rate:0} s"); return 0;
    }
}
