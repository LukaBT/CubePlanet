using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>What a sound counts as: each has its own volume in the options, and its own folder in Assets/sounds.</summary>
public enum SoundGroup { Ships, World, Machines, Blocks, Screen }

/// <summary>A sound of sound_definitions.txt and its files.</summary>
public sealed class Sound
{
    public int Id; public string IdName, About; public string[] Files; public SoundGroup Group; /** <summary>How loud it is a metre away (dB), where nothing says otherwise.</summary> */ public double Level;
    /// <summary>How much its pitch differs from time to time (a share); does it go round and round (else it is heard once and over)?</summary>
    public double Vary; public bool Loop; float[][] takes; Task reading; int last = -1;
    /// <summary>How strong the loudest twentieth of a second of every sound is (of 1), so that a level in dB says how loud it is heard, however loud its file is.</summary>
    public const double Strength = .126;
    static readonly HashSet<string> Keys = new() { "id", "id_name", "about", "group", "level", "vary", "loop", "files" };
    internal static Sound Parse(JsonElement e, string file)
    {
        string n = Str(e, "id_name"), who = $"{file}: sound '{n}'"; if (n.Length == 0) throw new InvalidDataException($"{file}: a sound has no id_name"); foreach (var p in e.EnumerateObject()) if (!Keys.Contains(p.Name)) throw new InvalidDataException($"{who}: unknown key '{p.Name}' (known: {string.Join(", ", Keys)})");
        if (!Enum.TryParse(Str(e, "group", "blocks"), true, out SoundGroup g)) throw new InvalidDataException($"{who}: group is one of ships, world, machines, blocks, screen");
        var s = new Sound { Id = (int)Num(e, "id"), IdName = n, About = Str(e, "about"), Group = g, Level = Num(e, "level", 60), Vary = Num(e, "vary", .06), Loop = Get(e, "loop") is { ValueKind: JsonValueKind.True } };
        s.Files = Get(e, "files") is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(q => q.GetString() ?? "").ToArray() : Array.Empty<string>(); if (s.Files.Length == 0) throw new InvalidDataException($"{who}: it names no files"); return s;
    }
    /// <summary>What is played: one of its files (null: still being read, on the side; the next time it is heard).</summary>
    public float[] Take(int k, bool wait = false)
    {
        var t = Volatile.Read(ref takes); if (t != null) return t[k % t.Length]; Task r; lock (this) r = reading ??= Task.Run(Read); if (!wait) return null; r.Wait(); return takes[k % takes.Length];
    }
    /// <summary>Any of them, but not the same one twice running: that sounds like a machine.</summary>
    public float[] Any(Random rnd, bool wait = false) { int n = Files.Length, k = rnd.Next(n); if (k == last && n > 1) k = (k + 1 + rnd.Next(n - 1)) % n; var s = Take(k, wait); if (s != null) last = k; return s; }
    void Read()
    {
        var l = new List<float[]>(); foreach (var f in Files) try { l.Add(Even(Wav.Read(SoundRegistry.PathOf(f), Loop))); } catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Console.Error.WriteLine($"warning: sound '{IdName}': {f}: {x.Message}"); }
        if (l.Count == 0) l.Add(new float[16]); Volatile.Write(ref takes, l.ToArray());
    }
    static float[] Even(float[] f)
    {
        double s = Strongest(f); if (s < 1e-9) return f; float top = f.Max(q => Math.Abs(q)), k = (float)Math.Min(Strength / s, .95 / top); for (int i = 0; i < f.Length; i++) f[i] *= k; return f;
    }
    /// <summary>The mean strength of its loudest twentieth of a second.</summary>
    public static double Strongest(float[] s)
    {
        int w = Math.Min(s.Length, Mixer.Rate / 20); double sum = 0, best = 0; for (int i = 0; i < s.Length; i++) { sum += (double)s[i] * s[i]; if (i >= w) sum -= (double)s[i - w] * s[i - w]; if (i >= w - 1) best = Math.Max(best, sum); } return Math.Sqrt(best / w);
    }
}

/// <summary>
/// Every sound from sound_definitions.txt, by its name: {"sounds": [{"id": 1, "id_name": "stone_step", "group": "blocks", "level": 59, "files": ["sounds/blocks/stone_step_1.wav", ...]}]} (SOUNDS.md). Blocks say in properties.definition.sounds
/// what they are made of ("material": its step and break stand in the list "materials"); what else happens in the game stands in the list "events". Blocks also say, and what else they sound like ("use", "shut", "run", or a break, place or step of their own). The files are read when they are first heard,
/// and all of it again whenever one of them is saved while the game runs.
/// </summary>
public sealed class SoundRegistry
{
    readonly Dictionary<string, Sound> byName = new(); public readonly List<Sound> All = new();
    /// <summary>What a material sounds like: "materials": [{"id_name": "stone", "step", "break", "place", "hit"}], each a sound's name. place and hit may be left out.</summary>
    readonly Dictionary<string, Dictionary<string, string>> materials = new();
    /// <summary>Something the game itself makes a sound for: "events": [{"id_name": "dock", "about": "Ships docking", "sound": "dock"}] (sound "": none). Lasts: it goes on, so its sound has to go round ("loop").</summary>
    public sealed record Happening(string IdName, string About, bool Lasts, string Sound);
    public readonly List<Happening> Events = new(); readonly Dictionary<string, Sound> eventSound = new();
    public IEnumerable<string> Materials => materials.Keys;
    /// <summary>The sound for something that happens in the game (Sounds.Play, Hold): the one the list gives it; a sound of that name when it is not in the list.</summary>
    public Sound Event(string name) => name == null ? null : eventSound.TryGetValue(name, out var s) ? s : Find(name);
    /// <summary>A material's sound for "step", "break", "place", "hit", or null.</summary>
    public string Material(string m, string what) => materials.TryGetValue(m, out var d) && d.TryGetValue(what, out var n) ? n : null;
    static SoundRegistry Read()
    {
        string path = PathOf(AssetPaths.SoundDefinitions), file = AssetPaths.SoundDefinitions; if (!File.Exists(path)) throw new FileNotFoundException("Asset file missing: " + path);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); List<JsonElement> L(string k) => Get(doc.RootElement, k) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(e => e.Clone()).ToList() : new();
            return new SoundRegistry(L("sounds"), file, L("materials"), L("events"));
        }
        catch (JsonException e) { throw new InvalidDataException($"{file}: invalid JSON (line {e.LineNumber + 1}): {e.Message}", e); }
    }
    public SoundRegistry(IEnumerable<JsonElement> defs, string file, IEnumerable<JsonElement> mats = null, IEnumerable<JsonElement> events = null) : this(defs, file)
    {
        foreach (var e in mats ?? Array.Empty<JsonElement>())
        {
            string m = Str(e, "id_name"); var d = new Dictionary<string, string>(); foreach (string w in new[] { "step", "break", "place", "hit" }) if (Str(e, w) is { Length: > 0 } n) d[w] = Has(n) ? n : throw new InvalidDataException($"{file}: material '{m}': there is no sound '{n}'");
            if (m.Length == 0 || !d.ContainsKey("step") || !d.ContainsKey("break")) throw new InvalidDataException($"{file}: material '{m}' needs a \"step\" and a \"break\""); if (!materials.TryAdd(m, d)) throw new InvalidDataException($"{file}: material '{m}' is there twice");
        }
        foreach (var e in events ?? Array.Empty<JsonElement>())
        {
            var h = new Happening(Str(e, "id_name"), Str(e, "about"), Get(e, "lasts") is { ValueKind: JsonValueKind.True }, Str(e, "sound")); var s = Find(h.Sound); if (h.Sound.Length > 0 && s == null) throw new InvalidDataException($"{file}: event '{h.IdName}': there is no sound '{h.Sound}'");
            if (s != null && s.Loop != h.Lasts) throw new InvalidDataException($"{file}: event '{h.IdName}': '{h.Sound}' {(h.Lasts ? "is heard once and over, but this goes on: it needs a sound with \"loop\"" : "goes round and round, but this is heard once")}"); if (!eventSound.TryAdd(h.IdName, s)) throw new InvalidDataException($"{file}: event '{h.IdName}' is there twice"); Events.Add(h);
        }
    }
    SoundRegistry(IEnumerable<JsonElement> defs, string file)
    {
        var ids = new HashSet<int>(); foreach (var e in defs)
        {
            var s = Sound.Parse(e, file); if (!byName.TryAdd(s.IdName, s)) throw new InvalidDataException($"{file}: sound '{s.IdName}' is there twice"); if (!ids.Add(s.Id)) throw new InvalidDataException($"{file}: sound '{s.IdName}': the id {s.Id} is there twice"); All.Add(s);
        }
    }
    public Sound Find(string name) => name != null && byName.TryGetValue(name, out var d) ? d : null;
    public bool Has(string name) => byName.ContainsKey(name);
    public bool IsMaterial(string m) => materials.ContainsKey(m);
    /// <summary>Files it names that are not there.</summary>
    public IEnumerable<string> Missing() => All.SelectMany(s => s.Files).Where(f => !File.Exists(PathOf(f)));

    // ---------- the files, also while the game runs
    static string[] roots; static DateTime seen; static double look; static Task<DateTime> asking;
    /// <summary>Where the assets are: beside the program, and (under dotnet run) in the project itself, whose newer files count.</summary>
    static string[] Roots()
    {
        if (roots != null) return roots; var l = new List<string> { Path.GetDirectoryName(AssetPaths.Get(AssetPaths.SoundDefinitions)) };
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "CubePlanet.csproj"))) { l.Add(Path.Combine(d.FullName, "Assets")); break; } return roots = l.Distinct().ToArray();
    }
    /// <summary>The newest file of that name (relative to Assets).</summary>
    internal static string PathOf(string name)
    {
        string best = null; DateTime at = default; foreach (var r in Roots()) { string p = Path.Combine(r, name); if (!File.Exists(p)) continue; var t = File.GetLastWriteTimeUtc(p); if (best == null || t > at) (best, at) = (p, t); } return best ?? Path.Combine(Roots()[0], name);
    }
    /// <summary>When the definitions or any sound were last saved.</summary>
    static DateTime Newest()
    {
        DateTime at = default; foreach (var r in Roots()) try
            {
                var t = File.GetLastWriteTimeUtc(Path.Combine(r, AssetPaths.SoundDefinitions)); if (t > at) at = t; var d = new DirectoryInfo(Path.Combine(r, "sounds")); if (d.Exists) foreach (var f in d.EnumerateFiles("*.wav", SearchOption.AllDirectories)) if (f.LastWriteTimeUtc > at) at = f.LastWriteTimeUtc;
            }
            catch (IOException) { } return at;
    }
    public static SoundRegistry Load() { seen = Newest(); var r = Read(); foreach (var f in r.Missing()) Console.Error.WriteLine($"warning: {AssetPaths.SoundDefinitions}: there is no {f} (it is silent)"); return r; }
    /// <summary>Each frame: once a second, was one of them saved? (Looked up on the side.) A mistake is told, and what there was stays.</summary>
    public static void Watch(double dt)
    {
        if (asking is { IsCompleted: true }) { var at = asking.Result; asking = null; if (at > seen) { seen = at; Again(); } } look -= dt; if (look > 0 || asking != null) return; look = 1; asking = Task.Run(Newest);
    }
    static void Again()
    {
        try { GameAssets.SoundReg = Read(); Sounds.Forget(); UI.Note($"Sounds read again: {GameAssets.SoundReg.All.Count}", 3); }
        catch (IOException) { seen = default; } // (still being written: the next second)
        catch (InvalidDataException x) { UI.Note(x.Message, 10); }
    }
}

/// <summary>Reads and writes .wav files (PCM of 16 or 24 bits, or floats; the sound is heard as one channel).</summary>
public static class Wav
{
    /// <param name="round">It goes round: its end goes over into its beginning.</param>
    public static float[] Read(string path, bool round = false)
    {
        var b = File.ReadAllBytes(path); if (b.Length < 44 || BitConverter.ToUInt32(b, 0) != 0x46464952 || BitConverter.ToUInt32(b, 8) != 0x45564157) throw new InvalidDataException("not a .wav file");
        int fmt = 0, ch = 0, rate = 0, bits = 0; for (int i = 12; i + 8 <= b.Length;)
        {
            uint id = BitConverter.ToUInt32(b, i); long len = BitConverter.ToUInt32(b, i + 4); int at = i + 8;
            if (id == 0x20746D66 && at + 16 <= b.Length) { fmt = BitConverter.ToUInt16(b, at); ch = BitConverter.ToUInt16(b, at + 2); rate = BitConverter.ToInt32(b, at + 4); bits = BitConverter.ToUInt16(b, at + 14); if (fmt == 0xFFFE && len >= 26 && at + 26 <= b.Length) fmt = BitConverter.ToUInt16(b, at + 24); }
            if (id == 0x61746164)
            {
                if (ch < 1 || rate < 1000 || !(fmt == 1 && bits is 16 or 24 || fmt == 3 && bits == 32)) throw new InvalidDataException("only 16 or 24 bit PCM, or 32 bit floats"); int w = bits / 8 * ch, n = (int)Math.Min(60L * rate, Math.Min(len, b.Length - at) / w); if (n < 2) throw new InvalidDataException("it is empty");
                var s = new float[n]; for (int k = 0; k < n; k++) { double sum = 0; for (int c = 0; c < ch; c++) { int o = at + k * w + c * bits / 8; sum += bits == 16 ? BitConverter.ToInt16(b, o) / 32768.0 : bits == 24 ? (b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) / 2147483648.0 : BitConverter.ToSingle(b, o); } s[k] = (float)(sum / ch); }
                return rate == Mixer.Rate ? s : At(s, rate, round);
            }
            long next = at + len + (len & 1); if (next > b.Length) break; i = (int)next;
        }
        throw new InvalidDataException("there is no sound in it");
    }
    /// <summary>The same sound with the mixer's number of samples a second: each new one from the 24 round it.</summary>
    static float[] At(float[] s, int rate, bool round)
    {
        const int Side = 12; int n = s.Length; var r = new float[(int)Math.Round((double)n * Mixer.Rate / rate)]; double step = (double)n / r.Length, low = Math.Min(1, 1 / step), reach = Side / low;
        Parallel.For(0, (r.Length + 9999) / 10000, part =>
        {
            for (int k = part * 10000; k < Math.Min(r.Length, part * 10000 + 10000); k++)
            {
                double x = k * step, sum = 0, all = 0; for (int j = (int)Math.Ceiling(x - reach); j <= x + reach; j++) { int q = j; if (q < 0 || q >= n) { if (!round) continue; q = ((q % n) + n) % n; } double d = (x - j) * low, a = Math.PI * d, c = (Math.Abs(a) < 1e-9 ? 1 : Math.Sin(a) / a) * (.5 + .5 * Math.Cos(Math.PI * d / Side)); sum += s[q] * c; all += c; }
                r[k] = (float)(round ? sum / all : sum * low);
            }
        });
        return r;
    }
    /// <summary>Two channels, one after the other, as 16 bits.</summary>
    public static void Write(string path, IReadOnlyList<float> lr)
    {
        using var w = new BinaryWriter(File.Create(path)); int len = lr.Count * 2; w.Write(0x46464952); w.Write(36 + len); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Mixer.Rate); w.Write(Mixer.Rate * 4); w.Write((short)4); w.Write((short)16); w.Write(0x61746164); w.Write(len);
        for (int i = 0; i < lr.Count; i++) w.Write((short)(Math.Clamp(lr[i], -1, 1) * 32767));
    }
}
