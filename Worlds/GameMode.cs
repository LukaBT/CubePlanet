namespace CubePlanet;

/// <summary>
/// The player's game mode, picked for a new world and changed whenever one likes (Esc, GAME MODE). CREATIVE: everything is free, blocks break at once. SURVIVAL: a new world begins with bare hands, blocks take time to break
/// (<see cref="Digging"/>), fall to the ground to be picked up and are used up when placed, tools wear out (<see cref="ItemState"/>), and things are made of others (<see cref="Crafting"/>). No hunger, no health.
/// </summary>
public static class GameMode
{
    public static bool Survival;
    /// <summary>In survival: every kind of thing one has had in one's pockets in this world (the tech tree shows how far one is). Saved with it.</summary>
    public static readonly HashSet<int> Had = new(); static double looked;
    /// <summary>A look into the pockets, twice a second.</summary>
    public static void Look(double now) { if (!Survival || now - looked is >= 0 and < 500) return; looked = now; foreach (var l in new[] { PlayerInventory.Hotbar, PlayerInventory.Main }) foreach (var s in l) if (s is { IsEmpty: false }) Had.Add(s.Item); if (UI.cursor is { IsEmpty: false } c) Had.Add(c.Item); }
    public static string Name => Survival ? "SURVIVAL" : "CREATIVE";
    /// <summary>A new world, or leaving one.</summary>
    public static void Begin(bool survival) { Survival = survival; Had.Clear(); if (!survival) return; PlayerInventory.Clear(); P.fly = false; if (Program.Bench <= 0) P.on = true; } // (on one's feet, whatever one did in the world before)
    /// <summary>The other mode, in the middle of a world: the pockets stay as they are; what only creative has (flying, the free camera) ends.</summary>
    public static void Set(bool survival)
    {
        if (Survival == survival) return; Digging.Stop(); if (survival) { P.fly = false; if (!P.on) PlayerPhysics.SetMode(true); } Survival = survival; UI.Note(survival ? "Game mode: Survival" : "Game mode: Creative", 3);
    }

    /// <summary>What was just placed out of the pockets: a tank or a battery comes empty here (in creative they come full).</summary>
    public static void Placed(BlockPos p)
    {
        if (!Survival) return; PlayerInventory.UseOne(); int id = p.Id; if (id <= 0) return;
        if (DEFS[id]?.Vessel?.Tank != null && BlockStates.EntityOrNew(p, id) is { } e && e.Num("fill") is > 0 and var was) { e.SetNum("fill", 0); if (p.Vessel is { } v) v.AdjustMass(p.X, p.Y, p.Z, -was); }
    }
    /// <summary>Said, and true, when something only creative has was asked for.</summary>
    public static bool Not(string what) { if (Survival) UI.Note(what, 4); return Survival; }
}
