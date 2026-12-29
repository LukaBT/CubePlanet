using System.Collections.Concurrent;
using System.IO.Compression;

namespace CubePlanet;

/// <summary>
/// Pictures of planets and moons from far off (<see cref="Orrery.Paint"/>), kept on disk: each is drawn from the ground one would land on, which takes the terrain
/// generator, and that makes one planet at a time: they are drawn while a world is being made. They are what one sees in the sky, with their clouds; the map and the menus
/// have the ground itself (<see cref="GroundTiles"/>).
/// </summary>
public static class SkyMaps
{
    internal static readonly string Dir = Environment.GetEnvironmentVariable("CUBEPLANET_SKYMAPS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CubePlanet", "skymaps");
    /// <summary>One more when planets are made or drawn another way: then their pictures are drawn again.</summary>
    const int Drawn = 11;
    const int Keep = 600;
    static readonly ConcurrentDictionary<string, byte[]> seen = new(); 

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
}
