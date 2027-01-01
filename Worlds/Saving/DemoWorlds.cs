using System.Diagnostics;
using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The ready-made worlds (demo_worlds, README): each a saved world in its folder, what they are in list.json. A new world can be begun as a copy of one (Menu.cs); the ones here are never played themselves. All of them are made by the
/// game's own demo commands, and made anew by --makedemos.
/// </summary>
public static class DemoWorlds
{
    /// <summary>One of them: its name (its folder's too), a few words, what there is to do ({land}: the name of the key that action is on), and the command that makes it (with: the name given to that; from: which of the worlds it makes).</summary>
    public sealed record Demo(string Name, string About, string Raw, string Made, string With, string From)
    {
        public string Folder => Path.Combine(Root, Name);
        public string Text { get { string t = Raw; for (int a; (a = t.IndexOf('{')) >= 0;) { int b = t.IndexOf('}', a); t = t[..a] + Keybinds.Name(t[(a + 1)..b]) + t[(b + 1)..]; } return t; } }
    }

    /// <summary>Their folder: next to the exe, or the project's (as the assets).</summary>
    public static string Root = Find();
    static string Find()
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "demo_worlds"); if (Directory.Exists(exe)) return exe;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "CubePlanet.csproj"))) return Path.Combine(d.FullName, "demo_worlds"); return exe;
    }
    static List<Demo> all;
    /// <summary>Those that are there (none when the game came without them).</summary>
    public static List<Demo> All => all ??= Read(Root).Where(d => File.Exists(Path.Combine(d.Folder, "world.json"))).ToList();
    static List<Demo> Read(string root)
    {
        string f = Path.Combine(root, "list.json"); if (!File.Exists(f)) return new();
        return JsonNode.Parse(File.ReadAllText(f)).AsArray().Select(j => { string S(string k) => (string)j[k]; return new Demo(S("name"), S("about"), S("text"), S("made"), S("with") ?? S("name"), S("from") ?? S("with") ?? S("name")); }).ToList();
    }

    /// <summary>A copy of it among the player's worlds, under its name or the next free one ("Farm 2"). It is whole or not there at all: copied beside them first.</summary>
    public static WorldSave.Info Copy(Demo d)
    {
        var there = WorldSave.List().Select(w => w.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); string name = d.Name; for (int n = 2; there.Contains(name) || Directory.Exists(WorldSave.FolderFor(name)); n++) name = $"{d.Name} {n}";
        string to = WorldSave.FolderFor(name), half = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(WorldSave.Root)), "copying_" + Environment.ProcessId); Directory.CreateDirectory(WorldSave.Root); if (Directory.Exists(half)) Directory.Delete(half, true);
        try { CopyAll(d.Folder, half); Head(half, name); Directory.Move(half, to); } catch { try { if (Directory.Exists(half)) Directory.Delete(half, true); } catch { } throw; }
        return WorldSave.List().First(w => w.Folder == to);
    }
    static void CopyAll(string from, string to) { Directory.CreateDirectory(to); foreach (string f in Directory.GetFiles(from)) File.WriteAllBytes(Path.Combine(to, Path.GetFileName(f)), File.ReadAllBytes(f)); foreach (string s in Directory.GetDirectories(from)) CopyAll(s, Path.Combine(to, Path.GetFileName(s))); }
    /// <summary>Its name in it; it was never opened; played in survival, as every new world is.</summary>
    static void Head(string folder, string name) { var j = WorldSave.ReadInfo(folder).AsObject(); j["name"] = name; j["survival"] = true; j.Remove("opened"); WorldSave.WriteAtomic(Path.Combine(folder, "world.json"), System.Text.Encoding.UTF8.GetBytes(j.ToJsonString())); }

    /// <summary>--makedemos FOLDER [NAME ...]: all of FOLDER's list.json (or those named) made anew by their commands, four at a time, each a run of the game of its own; one that fails leaves the old one as it is.</summary>
    public static int Make(string root, string[] only)
    {
        var l = Read(root).Where(d => only.Length == 0 || only.Contains(d.Name)).ToList(); string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_demos_" + Environment.ProcessId); int bad = 0; if (l.Count == 0) { Console.WriteLine($"MAKEDEMOS nothing to make in {root}"); return 1; }
        try
        {
            Parallel.ForEach(l.GroupBy(d => (d.Made, d.With)), new ParallelOptions { MaxDegreeOfParallelism = 4 }, g =>
            {
                var sw = Stopwatch.StartNew(); var si = new ProcessStartInfo(Environment.ProcessPath, new[] { g.Key.Made, g.Key.With, "--demoroot", Path.Combine(dir, "worlds"), "--assets", AssetPaths.Directory }) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using var run = Process.Start(si); string said = run.StandardOutput.ReadToEnd(); run.WaitForExit();
                foreach (var d in g)
                {
                    string made = Path.Combine(dir, "worlds", Path.GetFileName(WorldSave.FolderFor(d.From))), to = Path.Combine(root, d.Name); if (run.ExitCode != 0 || !File.Exists(Path.Combine(made, "world.json"))) { Interlocked.Increment(ref bad); Console.WriteLine($"MAKEDEMOS {d.Name}: NOT MADE ({run.ExitCode}): {said.TrimEnd().Split('\n')[^1]}"); continue; }
                    Head(made, d.Name); if (Directory.Exists(to)) Directory.Delete(to, true); CopyAll(made, to); Console.WriteLine($"MAKEDEMOS {d.Name}: {Directory.GetFiles(to, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024} KB, {sw.Elapsed.TotalSeconds:0} s");
                }
            });
        }
        finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        return bad;
    }
}
