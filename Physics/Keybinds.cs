using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// Which key does what (README, Options). Every action has its usual key, and that is the only one the rest of the game knows: a key that is pressed is translated into the usual key of what it is set to here, where the
/// window hands it on. On foot and in a seat the same key may do two things (Space: jump, next stage), so each has its own; what is always there shares no key with either. A key that is taken is swapped, never double.
/// Saved with the settings, only what was changed. Not among them: the mouse, Esc, the numbers.
/// </summary>
public static class Keybinds
{
    public enum Where { Foot, Ship, Always }
    /// <summary>An action: its name in the settings file, where it counts, what the options call it, its usual key and the other one of a pair (right Shift).</summary>
    public sealed record Act(string Id, Where In, string Name, Keys Key, Keys Also = Keys.Unknown);
    public static readonly Act[] All =
    {
        new("forward", Where.Foot, "walk forward", Keys.W), new("back", Where.Foot, "walk back", Keys.S), new("left", Where.Foot, "walk left", Keys.A), new("right", Where.Foot, "walk right", Keys.D), new("jump", Where.Foot, "jump (twice: fly)", Keys.Space),
        new("sneak", Where.Foot, "sneak, fly down", Keys.LeftShift, Keys.RightShift), new("run", Where.Foot, "run", Keys.LeftControl, Keys.RightControl), new("fly", Where.Foot, "fly on and off", Keys.F), new("blocks", Where.Foot, "blocks and ready ships", Keys.E),
        new("throw", Where.Foot, "throw what you hold", Keys.Q), new("turn", Where.Foot, "turn the block you place", Keys.R), new("grid", Where.Foot, "building grid", Keys.G), new("floor", Where.Foot, "floating: make it the floor", Keys.B), new("watch", Where.Foot, "watch the launched rocket", Keys.O), new("guide", Where.Foot, "tech tree and guide", Keys.H),
        new("stage", Where.Ship, "engines on, next stage", Keys.Space), new("more", Where.Ship, "more throttle", Keys.LeftShift, Keys.RightShift), new("less", Where.Ship, "less throttle", Keys.LeftControl, Keys.RightControl), new("full", Where.Ship, "full throttle", Keys.Z), new("cut", Where.Ship, "engines off", Keys.X),
        new("nosedown", Where.Ship, "nose down", Keys.W), new("noseup", Where.Ship, "nose up", Keys.S), new("noseleft", Where.Ship, "nose left", Keys.A), new("noseright", Where.Ship, "nose right", Keys.D), new("rollleft", Where.Ship, "roll left", Keys.Q), new("rollright", Where.Ship, "roll right", Keys.E),
        new("sas", Where.Ship, "hold it steady", Keys.T), new("view", Where.Ship, "outside or inside view", Keys.C), new("screens", Where.Ship, "your ship's screens", Keys.Tab), new("leave", Where.Ship, "get up from the seat", Keys.F), new("land", Where.Ship, "autopilot: land", Keys.P), new("launch", Where.Ship, "autopilot: launch", Keys.G),
        new("dock", Where.Ship, "autopilot: dock", Keys.Y), new("undock", Where.Ship, "undock", Keys.U), new("chutes", Where.Ship, "open the parachutes", Keys.O), new("brake", Where.Ship, "wheel brakes", Keys.B), new("hook", Where.Ship, "move by thrusters; tail hook", Keys.R),
        new("goup", Where.Ship, "thrusters up", Keys.H), new("godown", Where.Ship, "thrusters down", Keys.N), new("goleft", Where.Ship, "thrusters left", Keys.J), new("goright", Where.Ship, "thrusters right", Keys.L), new("goahead", Where.Ship, "thrusters forward", Keys.I), new("goback", Where.Ship, "thrusters back", Keys.K),
        new("map", Where.Always, "the map: where to?", Keys.M), new("camera", Where.Always, "a free camera", Keys.V), new("faster", Where.Always, "time faster", Keys.Period), new("slower", Where.Always, "time slower", Keys.Comma), new("normal", Where.Always, "time as usual", Keys.Slash),
        new("full screen", Where.Always, "full screen", Keys.F11), new("vsync", Where.Always, "vsync on and off", Keys.F10), new("numbers", Where.Always, "technical numbers", Keys.F3),
    };
    static readonly Dictionary<string, Act> byId = All.ToDictionary(a => a.Id);
    /// <summary>Keys that cannot be given to anything: they lead out of every screen, are text, or are the numbers of the hotbar.</summary>
    public static bool Allowed(Keys k) => k is not (Keys.Unknown or Keys.Escape or Keys.Enter or Keys.KeyPadEnter or Keys.LeftSuper or Keys.RightSuper or Keys.PrintScreen or Keys.LeftAlt or Keys.RightAlt) && !(k >= Keys.D0 && k <= Keys.D9) && Enum.IsDefined(k);

    /// <summary>The key an action is on now.</summary>
    public static Keys Of(Act a) => Settings.SET.keys is { } d && d.TryGetValue(a.Id, out int k) && Allowed((Keys)k) ? (Keys)k : a.Key;
    static bool On(Act a, Keys k) { var now = Of(a); return now == k || now == a.Key && a.Also != Keys.Unknown && a.Also == k; }
    static bool Counts(Act a, bool seated) => a.In == Where.Always || a.In == (seated ? Where.Ship : Where.Foot);
    /// <summary>What a key that is pressed means here: the usual key of what it is set to; Unknown for a usual key whose action is on another one now; itself when it is none of an action's.</summary>
    public static Keys Map(Keys k, bool seated)
    {
        foreach (var a in All) if (Counts(a, seated) && On(a, k)) return a.Key; foreach (var a in All) if (Counts(a, seated) && (a.Key == k || a.Also == k && k != Keys.Unknown)) return Keys.Unknown; return k;
    }
    /// <summary>Is what usually is on this key held down (raw: is that very key)?</summary>
    public static bool Down(Func<Keys, bool> raw, Keys usual, bool seated)
    {
        foreach (var a in All) if (Counts(a, seated) && (a.Key == usual || a.Also == usual && usual != Keys.Unknown)) { var now = Of(a); return raw(now) || now == a.Key && a.Also != Keys.Unknown && raw(a.Also); } return raw(usual);
    }
    /// <summary>Do these two ever count at the same time?</summary>
    static bool Meet(Act a, Act b) => a.In == b.In || a.In == Where.Always || b.In == Where.Always;
    /// <summary>Puts an action on a key. Those that had it, where both count, get the key this one had: which other actions are on another key now, and on which (null: none).</summary>
    public static string Set(Act a, Keys k)
    {
        if (!Allowed(k)) return null; var was = Of(a); if (was == k || On(a, k)) return null; var before = All.Select(Of).ToArray(); var d = Settings.SET.keys ??= new(); foreach (var o in All) if (o != a && Meet(a, o) && On(o, k)) Put(d, o, was);
        Put(d, a, k); // (one of those moved may meet others on that key: from an action of all places to one of a seat's and one on foot; the check below leaves none double)
        for (int turn = 0; turn < 4; turn++) foreach (var o in All) foreach (var p in All) if (o != p && o != a && Meet(o, p) && Of(o) == Of(p)) { var free = Free(o); if (free != Keys.Unknown) Put(d, o, free); }
        var l = All.Where((o, i) => o != a && Of(o) != before[i]).Select(o => $"{o.Name}: {Name(Of(o))}").ToList(); return l.Count == 0 ? null : string.Join(", ", l);
    }
    static void Put(Dictionary<string, int> d, Act a, Keys k) { if (k == a.Key) d.Remove(a.Id); else d[a.Id] = (int)k; }
    static Keys Free(Act a) { foreach (var k in Enum.GetValues<Keys>().Distinct().Where(k => k >= Keys.A && k <= Keys.Z).Prepend(a.Key)) if (Allowed(k) && All.All(o => o == a || !Meet(a, o) || !On(o, k))) return k; return Keys.Unknown; }
    public static void Reset() => Settings.SET.keys = new();
    public static bool Changed(Act a) => Of(a) != a.Key;

    /// <summary>The key's name on the screen.</summary>
    public static string Name(Keys k) => k switch
    {
        Keys.LeftShift or Keys.RightShift => "SHIFT", Keys.LeftControl or Keys.RightControl => "CTRL", Keys.Period => ".", Keys.Comma => ",", Keys.Slash => "/", Keys.Minus => "-", Keys.Equal => "=", Keys.Semicolon => ";", Keys.Apostrophe => "'", Keys.LeftBracket => "[", Keys.RightBracket => "]", Keys.Backslash => "BACKSLASH", Keys.GraveAccent => "KEY LEFT OF 1",
        Keys.PageUp => "PAGE UP", Keys.PageDown => "PAGE DOWN", Keys.CapsLock => "CAPS LOCK", _ => k.ToString().ToUpperInvariant().Replace("KEYPAD", "PAD ")
    };
    /// <summary>The name of the key an action is on, for what the game says ("SPACE").</summary>
    public static string Name(string id) => Name(Of(byId[id]));
}
