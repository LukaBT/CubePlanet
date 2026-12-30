using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>What a sound counts as: each has its own volume in the options.</summary>
public enum SoundGroup { Ships, World, Machines, Blocks, Screen }
/// <summary>What a part of a sound is made of. Noise: a rush between two notes; Tone: a clear note; Metal: something struck that rings; Grains: many small knocks (gravel, crackling, drops).</summary>
public enum SoundMake { Noise, Tone, Metal, Grains }

/// <summary>One part of a sound ("parts" of sound_definitions.txt); every key is explained in SOUNDS.md.</summary>
public sealed class SoundPart
{
    public SoundMake Make; public double At, Attack, Hold, Fade, Low, High, Pitch, PitchTo, Loud, Beat, Depth, Swell, Period, Grain, Count; public int Harmonics;
    static readonly HashSet<string> Keys = new() { "make", "at", "attack", "hold", "fade", "low", "high", "pitch", "pitch_to", "loud", "beat", "depth", "swell", "period", "grain", "count", "harmonics" };
    internal static SoundPart Read(JsonElement e, string who)
    {
        SoundDefs.Known(e, Keys, who); if (!Enum.TryParse(Str(e, "make", "noise"), true, out SoundMake m)) throw new InvalidDataException($"{who}: make is one of noise, tone, metal, grains");
        var p = new SoundPart
        {
            Make = m, At = Num(e, "at"), Attack = Num(e, "attack", .002), Hold = Num(e, "hold"), Fade = Num(e, "fade", .2), Low = Num(e, "low", 200), High = Num(e, "high", 2000), Pitch = Num(e, "pitch", 440), Loud = Num(e, "loud"),
            Beat = Num(e, "beat"), Depth = Num(e, "depth", 1), Swell = Num(e, "swell"), Period = Num(e, "period", 3), Grain = Num(e, "grain", .02), Count = Num(e, "count", 20), Harmonics = (int)Num(e, "harmonics", 1),
        };
        p.PitchTo = Num(e, "pitch_to", p.Pitch); if (p.Low <= 0 || p.High <= p.Low || p.High > 20000) throw new InvalidDataException($"{who}: low is more than 0, high more than low and at most 20000");
        if (p.Pitch <= 0 || p.PitchTo <= 0 || p.Fade <= 0 || p.Grain <= 0 || p.Period <= 0 || p.Harmonics < 1) throw new InvalidDataException($"{who}: pitch, fade, grain, period and harmonics are more than 0"); return p;
    }
    /// <summary>Seconds till it is over.</summary>
    public double Ends => At + Attack + Hold + Fade;
}

/// <summary>A sound of sound_definitions.txt: made by the game from its parts, or read from a .wav file.</summary>
public sealed class SoundDef
{
    public int Id; public string IdName, About, File; public SoundGroup Group; /** <summary>How loud it is a metre away (dB), where nothing says otherwise.</summary> */ public double Level;
    /// <summary>How much its pitch differs from time to time (a share); seconds it goes round in (0: heard once and over).</summary>
    public double Vary, Loop; public SoundPart[] Parts; float[][] takes; Task making;
    /// <summary>So many different ones of a short sound: the same step twice sounds like a machine.</summary>
    const int Different = 4;
    static readonly HashSet<string> Keys = new() { "id", "id_name", "about", "file", "group", "level", "vary", "loop", "parts" };
    internal static SoundDef Read(JsonElement e)
    {
        string n = Str(e, "id_name"), who = $"sound '{n}'"; if (n.Length == 0) throw new InvalidDataException("a sound has no id_name"); SoundDefs.Known(e, Keys, who);
        if (!Enum.TryParse(Str(e, "group", "blocks"), true, out SoundGroup g)) throw new InvalidDataException($"{who}: group is one of ships, world, machines, blocks, screen");
        var d = new SoundDef { Id = (int)Num(e, "id"), IdName = n, About = Str(e, "about"), File = Str(e, "file"), Group = g, Level = Num(e, "level", 60), Vary = Num(e, "vary", .06), Loop = Num(e, "loop") };
        d.Parts = Get(e, "parts") is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(q => SoundPart.Read(q, who)).ToArray() : Array.Empty<SoundPart>();
        if (d.Parts.Length == 0 && d.File.Length == 0) throw new InvalidDataException($"{who}: it has neither parts nor a file"); if (d.Loop < 0 || d.Loop > 30) throw new InvalidDataException($"{who}: loop is 0 to 30 seconds"); return d;
    }
    /// <summary>What is played (null: still being made, on the side; the next one is heard).</summary>
    public float[] Take(int k, bool wait = false)
    {
        var t = Volatile.Read(ref takes); if (t != null) return t[k % t.Length]; lock (Keys) making ??= Task.Run(Make); if (!wait) return null; making.Wait(); return takes[k % takes.Length];
    }
    void Make()
    {
        if (File.Length > 0)
        {
            string path = AssetPaths.Get(File); try { Volatile.Write(ref takes, new[] { SoundSynth.Even(Wav.Read(path)) }); return; }
            catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { Console.Error.WriteLine($"warning: sound '{IdName}': {File}: {x.Message}"); if (Parts.Length == 0) { Volatile.Write(ref takes, new[] { new float[16] }); return; } }
        }
        Volatile.Write(ref takes, Enumerable.Range(0, Loop > 0 ? 1 : Different).Select(k => SoundSynth.Make(this, k)).ToArray());
    }
}

/// <summary>
/// Assets/sound_definitions.txt: all sounds, by name. Read at the start and again whenever it is saved while the game runs (as the particles are). Blocks say in properties.definition.sounds what they are made of ("material": a step on it is
/// "metal_step", breaking it "metal_break"), and what else they sound like ("use", "shut", "run", or a break, place or step of their own).
/// </summary>
public static class SoundDefs
{
    static Dictionary<string, SoundDef> byName = new(); static DateTime seen; static double look; static string[] files;
    public static IReadOnlyCollection<SoundDef> All => byName.Values;
    public static SoundDef Find(string name) => name != null && byName.TryGetValue(name, out var d) ? d : null;
    public static bool Has(string name) => byName.ContainsKey(name);
    public static bool IsMaterial(string m) => Has(m + "_step") && Has(m + "_break");
    /// <summary>What was wrong with the file last (null: nothing).</summary>
    public static string Wrong;
    internal static void Known(JsonElement e, HashSet<string> keys, string who) { foreach (var p in e.EnumerateObject()) if (!keys.Contains(p.Name)) throw new InvalidDataException($"{who}: unknown key '{p.Name}' (known: {string.Join(", ", keys)})"); }
    static string[] Files()
    {
        if (files != null) return files; var l = new List<string> { AssetPaths.Get(AssetPaths.SoundDefinitions) };
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "CubePlanet.csproj"))) { l.Add(Path.Combine(d.FullName, "Assets", AssetPaths.SoundDefinitions)); break; }
        return files = l.Where(File.Exists).Distinct().ToArray();
    }
    static (string path, DateTime at) Newest() { string best = null; DateTime at = default; foreach (var f in Files()) try { var t = File.GetLastWriteTimeUtc(f); if (best == null || t > at) (best, at) = (f, t); } catch (IOException) { } return (best, at); }
    public static void Load() { files = null; var (path, at) = Newest(); seen = at; Read(DefinitionFile.Load(path ?? AssetPaths.Get(AssetPaths.SoundDefinitions), "sounds")); }
    /// <summary>Takes a file's sounds; it throws at a mistake, and then nothing has changed.</summary>
    public static void Read(IEnumerable<JsonElement> list)
    {
        var l = new Dictionary<string, SoundDef>(); var ids = new HashSet<int>();
        foreach (var e in list) { var d = SoundDef.Read(e); if (!l.TryAdd(d.IdName, d)) throw new InvalidDataException($"sound '{d.IdName}' is there twice"); if (!ids.Add(d.Id)) throw new InvalidDataException($"sound '{d.IdName}': the id {d.Id} is there twice"); }
        byName = l;
    }
    /// <summary>Each frame: once a second, was the file saved?</summary>
    public static void Watch(double dt)
    {
        look -= dt; if (look > 0) return; look = 1; var (path, at) = Newest(); if (path == null || at <= seen) return; seen = at;
        try { Read(DefinitionFile.Load(path, "sounds")); Wrong = null; Sounds.Forget(); UI.Note($"Sounds read again: {byName.Count}", 3); }
        catch (IOException) { seen = default; } // (still being written: the next second)
        catch (InvalidDataException x) { Wrong = x.Message; UI.Note($"{AssetPaths.SoundDefinitions}: {x.Message}", 10); }
    }
}

/// <summary>Reads and writes .wav files (PCM of 16 or 24 bits, or floats; the sound is heard as one channel).</summary>
public static class Wav
{
    public static float[] Read(string path)
    {
        var b = File.ReadAllBytes(path); if (b.Length < 44 || BitConverter.ToUInt32(b, 0) != 0x46464952 || BitConverter.ToUInt32(b, 8) != 0x45564157) throw new InvalidDataException("not a .wav file");
        int fmt = 0, ch = 0, rate = 0, bits = 0; for (int i = 12; i + 8 <= b.Length;)
        {
            uint id = BitConverter.ToUInt32(b, i); long len = BitConverter.ToUInt32(b, i + 4); int at = i + 8;
            if (id == 0x20746D66 && at + 16 <= b.Length) { fmt = BitConverter.ToUInt16(b, at); ch = BitConverter.ToUInt16(b, at + 2); rate = BitConverter.ToInt32(b, at + 4); bits = BitConverter.ToUInt16(b, at + 14); if (fmt == 0xFFFE && len >= 26 && at + 26 <= b.Length) fmt = BitConverter.ToUInt16(b, at + 24); }
            if (id == 0x61746164)
            {
                if (ch < 1 || rate < 1000 || !(fmt == 1 && bits is 16 or 24 || fmt == 3 && bits == 32)) throw new InvalidDataException("only 16 or 24 bit PCM, or 32 bit floats"); int w = bits / 8 * ch, n = (int)(Math.Min(len, b.Length - at) / w); if (n < 2) throw new InvalidDataException("it is empty");
                var s = new float[n]; for (int k = 0; k < n; k++) { double sum = 0; for (int c = 0; c < ch; c++) { int o = at + k * w + c * bits / 8; sum += bits == 16 ? BitConverter.ToInt16(b, o) / 32768.0 : bits == 24 ? (b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) / 2147483648.0 : BitConverter.ToSingle(b, o); } s[k] = (float)(sum / ch); }
                if (rate == Mixer.Rate) return s; var r = new float[(int)Math.Min(60L * Mixer.Rate, (long)n * Mixer.Rate / rate)]; for (int k = 0; k < r.Length; k++) { double x = (double)k * rate / Mixer.Rate; int j = Math.Min(n - 2, (int)x); r[k] = (float)(s[j] + (s[j + 1] - s[j]) * (x - j)); } return r;
            }
            long next = at + len + (len & 1); if (next > b.Length) break; i = (int)next;
        }
        throw new InvalidDataException("there is no sound in it");
    }
    /// <summary>Two channels, one after the other, as 16 bits.</summary>
    public static void Write(string path, IReadOnlyList<float> lr)
    {
        using var w = new BinaryWriter(File.Create(path)); int len = lr.Count * 2; w.Write(0x46464952); w.Write(36 + len); w.Write(0x45564157); w.Write(0x20746D66); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Mixer.Rate); w.Write(Mixer.Rate * 4); w.Write((short)4); w.Write((short)16); w.Write(0x61746164); w.Write(len);
        for (int i = 0; i < lr.Count; i++) w.Write((short)(Math.Clamp(lr[i], -1, 1) * 32767));
    }
}
