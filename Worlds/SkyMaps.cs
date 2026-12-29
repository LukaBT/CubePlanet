using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;

namespace CubePlanet;

/// <summary>
/// Pictures of planets and moons from far off (<see cref="Orrery.Paint"/>), kept on disk: each is drawn from the ground one would land on, which takes the terrain
/// generator, and that makes one planet at a time. While a world is being made that is this game's own. The universe map asks for pictures while one plays, so
/// there another, windowless run of the game draws them (--skymap), one after the other, below all else.
/// </summary>
public static class SkyMaps
{
    internal static readonly string Dir = Environment.GetEnvironmentVariable("CUBEPLANET_SKYMAPS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CubePlanet", "skymaps");
    /// <summary>One more when planets are made or drawn another way: then their pictures are drawn again.</summary>
    const int Drawn = 11;
    const int Keep = 600;
    static readonly ConcurrentDictionary<string, byte[]> seen = new(); static readonly ConcurrentDictionary<string, bool> asked = new(); static readonly object gate = new(); static readonly List<PlanetDef> queue = new(); static Thread drawer;

    /// <summary>The same for the same planet, wherever it is called what (its values, the version of how it is made and drawn).</summary>
    static string Key(PlanetDef d) => Key(d, $"{Drawn}|{Orrery.MapW}|");
    internal static string Key(PlanetDef d, string how)
    {
        var j = (d with { Name = "", At = null, Round = d.Round == null ? null : d.Round with { Planet = d.Round.Planet with { Name = "", At = null } } }).Save(); var h = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(how + j.ToJsonString())); return Convert.ToHexString(h, 0, 12);
    }
    static string FileOf(string key) => Path.Combine(Dir, key + ".map");
    /// <summary>Its picture if it has been drawn before (RGBA, Orrery.MapW x MapH), else null.</summary>
    public static byte[] Get(PlanetDef d)
    {
        string k = Key(d); if (seen.TryGetValue(k, out var px)) return px;
        try
        {
            string f = FileOf(k); if (!File.Exists(f)) return null; using var z = new DeflateStream(File.OpenRead(f), CompressionMode.Decompress); using var ms = new MemoryStream(); z.CopyTo(ms); var b = ms.ToArray(); if (b.Length != Orrery.MapW * Orrery.MapH * 3) return null;
            px = new byte[Orrery.MapW * Orrery.MapH * 4]; for (int i = 0, o = 0; i < b.Length; i += 3, o += 4) { px[o] = b[i]; px[o + 1] = b[i + 1]; px[o + 2] = b[i + 2]; px[o + 3] = 255; } if (seen.Count > 60) seen.Clear(); return seen[k] = px;
        }
        catch { return null; }
    }
    public static void Put(PlanetDef d, byte[] px)
    {
        string k = Key(d); if (seen.Count > 60) seen.Clear(); seen[k] = px;
        try
        {
            Directory.CreateDirectory(Dir); var b = new byte[px.Length / 4 * 3]; for (int i = 0, o = 0; i < px.Length; i += 4, o += 3) { b[o] = px[i]; b[o + 1] = px[i + 1]; b[o + 2] = px[i + 2]; }
            string f = FileOf(k), tmp = f + "." + Environment.ProcessId; using (var z = new DeflateStream(File.Create(tmp), CompressionLevel.Fastest)) z.Write(b); File.Move(tmp, f, true);
            var old = new DirectoryInfo(Dir).GetFiles("*.map"); if (old.Length > Keep) foreach (var o in old.OrderBy(q => q.LastWriteTimeUtc).Take(old.Length - Keep)) o.Delete();
        }
        catch { } // (only to save the time of drawing it again)
    }
    /// <summary>Its picture, or null while it is being drawn: ask again later (the last one asked for comes first).</summary>
    public static byte[] Want(PlanetDef d)
    {
        if (d.Kind == PlanetKind.Star) return null; string k = Key(d); if (seen.TryGetValue(k, out var px)) return px; if (asked.TryAdd(k, true)) lock (gate) { queue.Add(d); if (drawer == null) { drawer = new Thread(Draw) { IsBackground = true, Name = "sky maps", Priority = ThreadPriority.BelowNormal }; drawer.Start(); } Monitor.Pulse(gate); } return null;
    }
    static void Draw()
    {
        while (true)
        {
            PlanetDef d; lock (gate) { while (queue.Count == 0) Monitor.Wait(gate); d = queue[^1]; queue.RemoveAt(queue.Count - 1); } if (Get(d) != null) continue;
            try
            {
                var p = new ProcessStartInfo(Environment.ProcessPath, new[] { "--skymap", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(d.Save().ToJsonString())) }) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory };
                using var run = Process.Start(p); try { run.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { } if (!run.WaitForExit(60000)) run.Kill(); Get(d);
            }
            catch { }
        }
    }
    /// <summary>--skymap: draws one, for another run of the game.</summary>
    public static int Run(string def) { var d = PlanetDef.Load(System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(def)))); if (d == null) return 1; Orrery.Paint(d); return 0; }
}
