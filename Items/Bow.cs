namespace CubePlanet;

/// <summary>
/// Bows (item behaviour "bow"): hold the right mouse button to draw, let go to shoot. properties.definition: projectile (entity, e.g.
/// base:arrow), ammo (item used up per shot; none = free), draw_time (seconds to a full draw, default 1), max_speed (blocks/s at a full draw,
/// default 50). Like Minecraft, the arrow's speed grows with the draw as (p^2 + 2p) / 3 and a very short draw (under 10 %) shoots nothing.
/// The arrow starts at the eye with the player's own velocity added and remembers its shooter (it never hits them).
/// </summary>
public static class Bow
{
    /// <summary>Seconds the bow in hand has been drawn (0 = not drawing).</summary>
    public static double DrawT;
    public static bool IsBow(ItemStack s) => s is { IsEmpty: false } && s.Def?.Behavior == "bow";
    static double Prop(ItemDefinition d, string k, double def) => DefinitionFile.Num(d.Json, "properties.definition." + k, def);
    public static double Power(ItemDefinition d, double t) { double p = Math.Min(1, t / Math.Max(.05, Prop(d, "draw_time", 1))); return (p * p + 2 * p) / 3; }

    /// <summary>Called every frame: rmb = the right button is held. Draws while held, shoots on release; false if no bow is in hand.</summary>
    public static bool Update(double dt, bool rmb)
    {
        var held = PlayerInventory.Held;
        if (!IsBow(held)) { DrawT = 0; return false; }
        if (rmb)
        {
            if (DrawT == 0 && FindAmmo(held.Def, out _, out _) == null) { UI.Note("No arrows", 1.5); DrawT = -1; } // nothing to shoot: wait for the release
            if (DrawT >= 0) { DrawT += dt; double p = Math.Min(1, DrawT / Math.Max(.05, Prop(held.Def, "draw_time", 1))); UI.Note($"Bow {new string('|', (int)(p * 20)).PadRight(20, '.')} {p * 100:0}%", .3); }
            return true;
        }
        if (DrawT > 0) Shoot(held, DrawT);
        DrawT = 0; return true;
    }

    /// <summary>The ammo stack to use (null if the bow needs ammo and there is none); hotbar first, then the rest of the inventory.</summary>
    static ItemStack FindAmmo(ItemDefinition bow, out ItemStack[] list, out int slot)
    {
        list = null; slot = -1; string ammo = DefinitionFile.Str(bow.Json, "properties.definition.ammo");
        if (ammo.Length == 0) return new ItemStack(0, 0); // free shots
        if (!GameAssets.ItemReg.Has(ammo)) return null; int id = GameAssets.ItemReg.Id(ammo);
        foreach (var l in new[] { PlayerInventory.Hotbar, PlayerInventory.Main })
            for (int i = 0; i < l.Length; i++) if (l[i] is { IsEmpty: false } s && s.Item == id) { list = l; slot = i; return s; }
        return null;
    }

    /// <summary>Shoots the bow drawn for t seconds from the camera along the look direction; the arrow entity, or null.</summary>
    public static Entity Shoot(ItemStack bow, double t)
    {
        var d = bow.Def; double power = Power(d, t);
        if (power < .1) return null;
        string proj = DefinitionFile.Str(d.Json, "properties.definition.projectile"); if (!GameAssets.EntityReg.Has(proj)) return null;
        var ammo = FindAmmo(d, out var list, out int slot); if (ammo == null) { UI.Note("No arrows", 1.5); return null; }
        if (list != null) { ammo.Count--; if (ammo.Count <= 0) list[slot] = null; }
        var pd = GameAssets.EntityReg.Get(proj);
        V3 eye = new(C.x, C.y, C.z), g = EntityPhysics.Up(eye), dir = M.Nrm(C.f);
        V3 own = Entities.Player != null && PlayerPhysics.P.on ? Entities.Player.Vel : new V3();
        var e = Entities.Spawn(pd, eye + dir * .4 - g * (pd.Height * .5), dir * (Prop(d, "max_speed", 50) * power) + own);
        Sounds.Play("bow", eye); e.Look = dir; e.SetNum("owner", Entities.Player?.Uid ?? -1); ItemState.Use(bow);
        return e;
    }
}
