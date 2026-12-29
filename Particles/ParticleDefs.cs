using System.Globalization;
using System.Text.Json;

namespace CubePlanet;

/// <summary>How one particle is drawn (particle.frag). Puff: a ball of smoke, steam or fire; Flame: a tongue of fire; Spark: a bright streak along its way; Glow: light round something; Shell: the rim of a ball (a blast's front);
/// Drop: a drop of liquid; Plume: an engine's jet; Cube: a small block with a block's texture.</summary>
public enum ParticleLook { Puff, Flame, Spark, Glow, Shell, Drop, Plume, Cube }

/// <summary>A value over a particle's life: a number, or [[age, value], ...] with ages from 0 (just made) to 1 (gone).</summary>
public sealed class LifeCurve
{
    const int N = 32; readonly float[] v = new float[N + 1];
    public float At(double q) { double x = Math.Clamp(q, 0, 1) * N; int i = Math.Min(N - 1, (int)x); return (float)(v[i] + (v[i + 1] - v[i]) * (x - i)); }
    public static LifeCurve Read(JsonElement? e, double flat, string who) => Of(Points(e, flat, who, j => j.ValueKind == JsonValueKind.Number ? j.GetDouble() : throw new InvalidDataException($"{who}: a number is missing")));
    static LifeCurve Of(List<(double at, double v)> p) { var c = new LifeCurve(); for (int i = 0; i <= N; i++) c.v[i] = (float)Lerp(p, i / (double)N); return c; }
    static double Lerp(List<(double at, double v)> p, double q) { if (q <= p[0].at) return p[0].v; for (int i = 1; i < p.Count; i++) if (q <= p[i].at) { double w = p[i].at - p[i - 1].at; return w < 1e-9 ? p[i].v : p[i - 1].v + (p[i].v - p[i - 1].v) * (q - p[i - 1].at) / w; } return p[^1].v; }
    static List<(double, T)> Points<T>(JsonElement? e, T flat, string who, Func<JsonElement, T> read)
    {
        if (e is not { } j) return new() { (0, flat) }; if (j.ValueKind != JsonValueKind.Array) return new() { (0, read(j)) }; var l = new List<(double at, T v)>();
        foreach (var p in j.EnumerateArray()) { if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() != 2 || p[0].ValueKind != JsonValueKind.Number) throw new InvalidDataException($"{who}: a list over its life is [[age, value], ...], ages 0 to 1"); l.Add((p[0].GetDouble(), read(p[1]))); }
        if (l.Count == 0) throw new InvalidDataException($"{who}: an empty list"); return l.OrderBy(q => q.at).ToList();
    }
    /// <summary>A colour, or one over its life: "#rrggbb" as on the screen, kept as light (linear), a curve for each of red, green, blue.</summary>
    public static LifeCurve[] Colour(JsonElement? e, string who)
    {
        var p = Points(e, new V3(1, 1, 1), who, j => { string s = j.ValueKind == JsonValueKind.String ? j.GetString().TrimStart('#') : ""; if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int c)) throw new InvalidDataException($"{who}: a colour is \"#rrggbb\""); double L(int b) => Math.Pow((c >> b & 255) / 255.0, 2.2); return new V3(L(16), L(8), L(0)); });
        return new[] { Of(p.Select(q => (q.Item1, q.Item2.X)).ToList()), Of(p.Select(q => (q.Item1, q.Item2.Y)).ToList()), Of(p.Select(q => (q.Item1, q.Item2.Z)).ToList()) };
    }
}

/// <summary>A number, or [least, most]: one between them for each particle.</summary>
public readonly record struct Span2(double Lo, double Hi)
{
    public double Pick(Random r) => Lo + (Hi - Lo) * r.NextDouble();
    public static Span2 Read(JsonElement? e, double lo, double hi, string who) => e is not { } j ? new(lo, hi) : j.ValueKind == JsonValueKind.Number ? new(j.GetDouble(), j.GetDouble())
        : j.ValueKind == JsonValueKind.Array && j.GetArrayLength() == 2 && j[0].ValueKind == JsonValueKind.Number && j[1].ValueKind == JsonValueKind.Number ? new(j[0].GetDouble(), j[1].GetDouble()) : throw new InvalidDataException($"{who}: a number or [least, most]");
}

/// <summary>One kind of particle ("particles" of particle_definitions.txt): what it looks like and how it moves. Every key is explained at the top of that file.</summary>
public sealed class ParticleKind
{
    public string IdName; public ParticleLook Look; public Span2 Life, Size, Spin; public LifeCurve Grow, Opacity, Heat; public LifeCurve[] Colour; public bool Lit, Bounces, BlockColour;
    public double Drag, Rise, Fall, Wind, Stir, Stretch, Tall, Soft, Churn, Tint;
    static readonly HashSet<string> Keys = new() { "id_name", "look", "life", "size", "grow", "opacity", "heat", "color", "lit", "bounces", "drag", "rise", "fall", "wind", "stir", "spin", "stretch", "tall", "soft", "churn", "tint" };
    internal static ParticleKind Read(JsonElement e)
    {
        string id = DefinitionFile.Str(e, "id_name"), who = $"particle '{id}'"; if (id.Length == 0) throw new InvalidDataException("a particle without an id_name"); ParticleDefs.Known(e, Keys, who); JsonElement? G(string k) => DefinitionFile.Get(e, k);
        if (!Enum.TryParse(DefinitionFile.Str(e, "look", "puff"), true, out ParticleLook look)) throw new InvalidDataException($"{who}: look is one of {string.Join(", ", Enum.GetNames<ParticleLook>()).ToLowerInvariant()}"); bool block = G("color") is { ValueKind: JsonValueKind.String } c && c.GetString() == "block";
        var k = new ParticleKind
        {
            IdName = id, Look = look, Life = Span2.Read(G("life"), 1, 1, who), Size = Span2.Read(G("size"), .2, .2, who), Spin = Span2.Read(G("spin"), 0, 0, who), Grow = LifeCurve.Read(G("grow"), 1, who), Opacity = LifeCurve.Read(G("opacity"), 1, who), Heat = LifeCurve.Read(G("heat"), 0, who),
            Colour = LifeCurve.Colour(block ? null : G("color"), who), BlockColour = block, Lit = DefinitionFile.Bool(e, "lit", look is ParticleLook.Puff or ParticleLook.Drop or ParticleLook.Cube), Bounces = DefinitionFile.Bool(e, "bounces"), Drag = DefinitionFile.Num(e, "drag"), Rise = DefinitionFile.Num(e, "rise"),
            Fall = DefinitionFile.Num(e, "fall"), Wind = DefinitionFile.Num(e, "wind"), Stir = DefinitionFile.Num(e, "stir"), Stretch = DefinitionFile.Num(e, "stretch"), Tall = DefinitionFile.Num(e, "tall", 1), Soft = DefinitionFile.Num(e, "soft", .4), Churn = DefinitionFile.Num(e, "churn", .25), Tint = DefinitionFile.Num(e, "tint", 1),
        };
        if (k.Life.Lo <= 0 || k.Size.Lo < 0) throw new InvalidDataException($"{who}: life and size are more than 0"); return k;
    }
}

/// <summary>Which way an effect's particles leave: out of its middle, up, the way it was summoned with, flat over the ground, or anywhere.</summary>
public enum ParticleWay { Out, Up, Along, Flat }

/// <summary>What an effect makes of one kind of particle: so many at once ("count"), or so many a second ("rate") while it lasts.</summary>
public sealed class EffectPart
{
    public ParticleKind Kind; public Span2 Count, Speed; public double Rate, Within, Spread, Lift, After, Over, SizeBy; public ParticleWay Way; public string In;
    static readonly HashSet<string> Keys = new() { "particle", "count", "rate", "speed", "within", "spread", "lift", "after", "over", "way", "in", "size" };
    internal static readonly string[] Places = { "", "air", "space", "water", "ground" };
    internal static EffectPart Read(JsonElement e, string who, Dictionary<string, ParticleKind> kinds)
    {
        ParticleDefs.Known(e, Keys, who); string p = DefinitionFile.Str(e, "particle"); if (!kinds.TryGetValue(p, out var k)) throw new InvalidDataException($"{who}: there is no particle '{p}'"); string way = DefinitionFile.Str(e, "way", "out"), place = DefinitionFile.Str(e, "in");
        if (!Enum.TryParse(way, true, out ParticleWay w)) throw new InvalidDataException($"{who}: way is one of out, up, along, flat"); if (Array.IndexOf(Places, place) < 0) throw new InvalidDataException($"{who}: in is one of air, space, water, ground");
        return new() { Kind = k, Way = w, In = place, Count = Span2.Read(DefinitionFile.Get(e, "count"), 0, 0, who), Rate = DefinitionFile.Num(e, "rate"), Speed = Span2.Read(DefinitionFile.Get(e, "speed"), 0, 0, who), Within = DefinitionFile.Num(e, "within"), Spread = DefinitionFile.Num(e, "spread"), Lift = DefinitionFile.Num(e, "lift"), After = DefinitionFile.Num(e, "after"), Over = DefinitionFile.Num(e, "over"), SizeBy = DefinitionFile.Num(e, "size", 1) };
    }
}

/// <summary>Something one can summon by its name (<see cref="Particles.Summon"/>): an explosion, a bonfire, a puff of steam ("effects" of particle_definitions.txt). Written for a size of 1 m; summoned at another, all of it grows with it.</summary>
public sealed class EffectDef
{
    public string IdName, Name, About; public double Size, Lasts, Slower, Far; public bool Endless, Listed; public EffectPart[] Parts;
    static readonly HashSet<string> Keys = new() { "id_name", "name", "about", "size", "lasts", "slower", "seen", "parts" };
    internal static EffectDef Read(JsonElement e, Dictionary<string, ParticleKind> kinds)
    {
        string id = DefinitionFile.Str(e, "id_name"), who = $"effect '{id}'"; if (id.Length == 0) throw new InvalidDataException("an effect without an id_name"); ParticleDefs.Known(e, Keys, who); if (DefinitionFile.Get(e, "parts") is not { ValueKind: JsonValueKind.Array } parts) throw new InvalidDataException($"{who}: it has no parts");
        var d = new EffectDef { IdName = id, Name = DefinitionFile.Str(e, "name", id.Replace('_', ' ')), About = DefinitionFile.Str(e, "about"), Listed = DefinitionFile.Get(e, "about") != null, Size = DefinitionFile.Num(e, "size", 1), Lasts = DefinitionFile.Num(e, "lasts"), Endless = DefinitionFile.Str(e, "lasts") == "forever", Slower = DefinitionFile.Num(e, "slower", .35), Far = DefinitionFile.Num(e, "seen", 300), Parts = parts.EnumerateArray().Select(p => EffectPart.Read(p, who, kinds)).ToArray() };
        if (d.Lasts <= 0 && !d.Endless && d.Parts.Any(p => p.Rate > 0)) throw new InvalidDataException($"{who}: a part with a rate needs \"lasts\" (seconds, or \"forever\")"); return d;
    }
}

/// <summary>
/// Assets/particle_definitions.txt, read at the start and again whenever it is saved while the game runs: a change is seen a second later. Under `dotnet run` the project's own file counts, not only the copy next to the exe. A mistake in it is
/// told on the screen and the last good version stays.
/// </summary>
public static class ParticleDefs
{
    public static readonly Dictionary<string, ParticleKind> Kinds = new(); public static readonly Dictionary<string, EffectDef> Effects = new(); static string[] files; static DateTime seen; static double look;
    /// <summary>What was wrong with the file last (null: nothing).</summary>
    public static string Wrong;
    internal static void Known(JsonElement e, HashSet<string> keys, string who) { foreach (var p in e.EnumerateObject()) if (!keys.Contains(p.Name)) throw new InvalidDataException($"{who}: unknown key '{p.Name}' (known: {string.Join(", ", keys)})"); }
    static string[] Files()
    {
        if (files != null) return files; var l = new List<string> { AssetPaths.Get(AssetPaths.ParticleDefinitions) };
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "CubePlanet.csproj"))) { l.Add(Path.Combine(d.FullName, "Assets", AssetPaths.ParticleDefinitions)); break; } return files = l.Where(File.Exists).ToArray();
    }
    /// <summary>The newer of the copy next to the exe and the project's own.</summary>
    static (string path, DateTime at) Newest() { string best = null; DateTime at = default; foreach (var f in Files()) try { var t = File.GetLastWriteTimeUtc(f); if (best == null || t > at) (best, at) = (f, t); } catch (IOException) { } return (best, at); }
    public static void Load() { files = null; var (path, at) = Newest(); Kinds.Clear(); Effects.Clear(); if (path == null) { Console.Error.WriteLine($"warning: {AssetPaths.ParticleDefinitions} is missing: no fire, smoke or blasts are seen"); return; } seen = at; Read(File.ReadAllText(path)); }
    /// <summary>Reads a whole file's text; it throws at a mistake, and then nothing has changed.</summary>
    public static void Read(string text)
    {
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); var kinds = new Dictionary<string, ParticleKind>(); var effects = new Dictionary<string, EffectDef>();
        foreach (var e in doc.RootElement.GetProperty("particles").EnumerateArray()) { var k = ParticleKind.Read(e); if (!kinds.TryAdd(k.IdName, k)) throw new InvalidDataException($"particle '{k.IdName}' is there twice"); }
        foreach (var e in doc.RootElement.GetProperty("effects").EnumerateArray()) { var d = EffectDef.Read(e, kinds); if (!effects.TryAdd(d.IdName, d)) throw new InvalidDataException($"effect '{d.IdName}' is there twice"); }
        Kinds.Clear(); Effects.Clear(); foreach (var (n, k) in kinds) Kinds[n] = k; foreach (var (n, d) in effects) Effects[n] = d; Particles.Forget();
    }
    /// <summary>Each frame: once a second, was the file saved?</summary>
    public static void Watch(double dt)
    {
        look -= dt; if (look > 0) return; look = 1; var (path, at) = Newest(); if (path == null || at <= seen) return; seen = at;
        try { Read(File.ReadAllText(path)); Wrong = null; UI.Note($"Particles read again: {Kinds.Count} kinds, {Effects.Count} effects", 3); }
        catch (IOException) { seen = default; } // (still being written: the next second)
        catch (Exception x) when (x is JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException) { Wrong = x is JsonException j ? $"line {j.LineNumber + 1}: {x.Message}" : x.Message; UI.Note($"{AssetPaths.ParticleDefinitions}: {Wrong}", 12); }
    }
}
