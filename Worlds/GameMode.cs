namespace CubePlanet;

/// <summary>
/// The player's game mode, changed whenever one likes (Esc, GAME MODE). Every new world starts in survival. CREATIVE: everything is free, blocks break at once. FREE CAMERA: nobody is there, one flies through everything and only looks.
/// SURVIVAL: a new world begins with bare hands, blocks take time to break
/// (<see cref="Digging"/>), fall to the ground to be picked up and are used up when placed, tools wear out (<see cref="ItemState"/>), and things are made of others (<see cref="Crafting"/>). No hunger, no health.
/// </summary>
public static class GameMode
{
    public enum Kind { Survival, Creative, Camera }
    public static bool Survival;
    /// <summary>The free camera was turned on in survival: back from it (<see cref="Camera"/>) is there again.</summary>
    public static bool CameraFromSurvival;
    /// <summary>The mode one is in. (The free camera is being there without a body: P.on is false.)</summary>
    public static Kind Now => Survival ? Kind.Survival : P.on || Pilot.Seated ? Kind.Creative : Kind.Camera;
    /// <summary>In survival: every kind of thing one has had in one's pockets in this world (the tech tree shows how far one is). Saved with it.</summary>
    public static readonly HashSet<int> Had = new(); static double looked;
    /// <summary>A look into the pockets, twice a second.</summary>
    public static void Look(double now) { if (!Survival || now - looked is >= 0 and < 500) return; looked = now; foreach (var l in new[] { PlayerInventory.Hotbar, PlayerInventory.Main }) foreach (var s in l) if (s is { IsEmpty: false }) Had.Add(s.Item); if (UI.cursor is { IsEmpty: false } c) Had.Add(c.Item); }
    public static readonly string[] Names = { "SURVIVAL", "CREATIVE", "FREE CAMERA" }; public static string Name => Names[(int)Now];
    /// <summary>A new world, or leaving one.</summary>
    public static void Begin(bool survival) { Survival = survival; CameraFromSurvival = false; Had.Clear(); if (!survival) return; PlayerInventory.Clear(); P.fly = false; if (Program.Bench <= 0) P.on = true; } // (on one's feet, whatever one did in the world before)
    /// <summary>The other mode, in the middle of a world: the pockets stay as they are; what only creative has (flying) ends. The free camera leaves one where it is, and ends where it has flown to.</summary>
    public static void Set(Kind to)
    {
        var was = Now; if (was == to) return; if (to == Kind.Camera && Pilot.Seated) { UI.Note("Leave the seat first", 3); return; } Digging.Stop(); if (to == Kind.Camera) { CameraFromSurvival = was == Kind.Survival; Survival = false; if (P.on) PlayerPhysics.SetMode(false); }
        else { if (!P.on && !Pilot.Seated) PlayerPhysics.SetMode(true); Survival = to == Kind.Survival; if (Survival) P.fly = false; } UI.Note($"Game mode: {(to == Kind.Camera ? "Free camera" : to.ToString())}", 3);
    }
    /// <summary>The key of the free camera: on in creative, and back to where one came from. In survival it is a game mode to pick, not a key.</summary>
    public static void Camera() { if (Now == Kind.Survival) UI.Note("The free camera is a game mode: Esc, GAME MODE", 4); else Set(Now == Kind.Camera ? CameraFromSurvival ? Kind.Survival : Kind.Creative : Kind.Camera); }
    /// <summary>Said, and false, when there are no hands to do something with: the free camera only looks.</summary>
    public static bool Hands(bool say = false) { if (Now != Kind.Camera) return true; if (say) UI.Note("The free camera only looks. Another game mode: Esc, GAME MODE", 3); return false; }

    /// <summary>What was just placed out of the pockets: a tank or a battery comes empty here (in creative they come full).</summary>
    public static void Placed(BlockPos p)
    {
        if (!Survival) return; PlayerInventory.UseOne(); int id = p.Id; if (id <= 0) return;
        if (DEFS[id]?.Vessel?.Tank != null && BlockStates.EntityOrNew(p, id) is { } e && e.Num("fill") is > 0 and var was) { e.SetNum("fill", 0); if (p.Vessel is { } v) v.AdjustMass(p.X, p.Y, p.Z, -was); }
    }
    /// <summary>Said, and true, when something only creative has was asked for.</summary>
    public static bool Not(string what) { if (Survival) UI.Note(what, 4); return Survival; }
}
