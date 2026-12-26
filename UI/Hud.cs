namespace CubePlanet;

/// <summary>Text of the HUD (position, mode, FPS, location info).</summary>
public static class Hud
{
    internal static double fps;

    internal static readonly string[] FN = { "+X", "-X", "+Y", "-Y", "+Z", "-Z" };
    internal static string LocInfo()
    {
        V3 p = P.on ? P.p : new V3(C.x, C.y, C.z); int bi = P2b(p.X, p.Y, p.Z);
        if (bi < 0)
        {
            int i = (int)Math.Floor(p.X), j = (int)Math.Floor(p.Y), k = (int)Math.Floor(p.Z);
            if (World.Void || p.Len - R > LaunchAutopilot.AirTop) return $"{(World.Planet.IsMoon || Travel.Parent != null ? $"IN {World.Planet.Name.ToUpperInvariant()}'S SPHERE OF INFLUENCE, {(Travel.Reach(World.Planet) - p.Len) / 1000:N0} KM TO ITS EDGE" : Orrery.AtStar ? $"BETWEEN THE PLANETS, ROUND {World.Planet.Name.ToUpperInvariant()}" : "IN SPACE")}";
            return p.Len2 < CORE * CORE ? $"CARTESIAN CORE (r<{CORE})\nBLOCK x{i} y{j} z{k}\nCHUNK {i >> 5},{j >> 5},{k >> 5}  LOCAL {i & 31},{j & 31},{k & 31}" : "OUTSIDE WORLD";
        }
        Band B = bands[bi]; int pf = PF, px = PX, py = PY, pz = PZ;
        return $"FACE {FN[pf]} (#{pf})  BAND {bi} (r {B.inner}..{B.inner + B.rows})\nBLOCK x{px} y{py} z{pz}\nCHUNK {px >> 5},{py >> 5},{pz >> 5}  LOCAL {px & 31},{py & 31},{pz & 31}\nBIOME {BiomeName(p)}";
    }
    static string SpeedText(double v) => v < 1000 ? $"{v:0} M/S" : $"{v / 1000:0.0} KM/S";
    /// <summary>F3: the numbers only a builder of worlds needs (chunks, bands, the block's own coordinates).</summary>
    public static bool Tech;
    /// <summary>The text at the top left: only what has no gauge of its own (the compass has the place, the dials the air, the flight display the ship and its orbit).</summary>
    public static string HudText()
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); bool flies = Pilot.Seated || P.on && P.space && P.ride == null;
        string mode = P.on ? (P.fly ? "FLYING" : P.wet ? "SWIMMING" : P.gnd ? "ON FOOT" : "IN THE AIR") : (C.lvl ? "FREE CAMERA, LEVEL" : "FREE CAMERA"), first = flies || P.ride != null ? "" : $"{mode}  HEIGHT {r - R:0.0} M  ";
        string tech = !Tech ? "" : $"\nR {R}  RD {RD}  G {GravK(r) * PlayerPhysics.Gravity:0.00}  CHUNKS {chunks.Count}  LOD {lodDrawn}  {(SET.vsync > .5 ? "VSYNC" : "UNCAPPED")}\n{LocInfo()}";
        return $"{first}{(P.on ? "" : $"SPEED {SpeedText(Camera.FreeSpeed(P.ride != null || P.space, false))} (WHEEL x{spd:0.00})  ")}{fps:0} FPS{tech}{(Pilot.Seated ? Pilot.Extras() : PlayerPhysics.SpaceHud() ?? Riding.Hud())}{(flies ? "" : Autopilots())}{Animal() ?? Target()}{VesselEditing.HudLine()}{BlockOrient.HudLine()}";
    }
    /// <summary>What the autopilots do, a line each (in the flight display while one flies oneself).</summary>
    public static string Autopilots() => $"{TripPilot.HudLine()}{MoonPilot.HudLine()}{AirlessPilot.HudLine()}{CapsuleReturn.HudLine()}{DockAutopilot.HudLine()}{LaunchAutopilot.HudLine()}{OrbitAutopilot.HudLine()}{LandingAutopilot.HudLine()}{PlacePilot.HudLine()}{WhyNot.HudLine()}";
    /// <summary>The animal the player looks at: health, how fed and watered it is, what it is doing.</summary>
    static string Animal()
    {
        var e = Entities.Raycast(new V3(C.x, C.y, C.z), C.f, 12, out _); if (e == null) return null;
        string doing = e.Num("flee") > 0 ? "FLEEING" : ((int)e.Num("goal")) switch { 1 => "GOING TO EAT", 2 => "GOING TO DRINK", 3 => "GOING TO EAT", 4 => "HUNTING", _ => e.Num("walk") > 0 ? "WANDERING" : "RESTING" };
        string needs = e.Def.Needs == null ? "" : $"  FOOD {AnimalBehavior.FoodFrac(e) * 100:0}%  WATER {AnimalBehavior.WaterFrac(e) * 100:0}%";
        return $"\n{e.Def.Name.ToUpperInvariant()}  HEALTH {e.Num("health"):0.#}/{e.Def.MaxHealth:0}{needs}  {doing}";
    }
    /// <summary>The targeted block and its state (doors: half / open / facing, water: level ...).</summary>
    static string Target()
    {
        BlockPos tp; int id, state; string where = "";
        if (TG is { id: not 0 } t) { tp = BlockPos.Of(t); id = t.id; state = t.state; }
        else if (Highlight.VP is { } vp && vp.Vessel is { } vv && vp.Id != 0) { tp = vp; id = vp.Id; state = vv.StateAt(vp.X, vp.Y, vp.Z); where = $" (ON {vv.Name.ToUpperInvariant()})"; }
        else return "";
        var d = DEFS[id]; string st = d == null || d.State.Packed.Count == 0 ? "" : " " + d.State.Describe((uint)state).ToUpperInvariant();
        string more = "";
        if (BEH[id] != null && (BlockStates.entities.TryGetValue(tp.Key, out var be) || BlockStates.entities.TryGetValue(Electric.MainPart(tp).Key, out be))) { string s = BEH[id].Describe(be); if (s.Length > 0) more = "\n" + s; if (be.Numbers.TryGetValue("short", out double part)) more += part < .01 ? "\nNO POWER: ITS CABLE HAS NONE, OR THERE IS NO CABLE" : $"\nGETS ONLY {part * 100:0}% OF THE POWER IT WANTS: MORE BATTERIES OR GENERATORS"; }
        if (Wires.IsAnchor(tp)) more += "\n" + Wires.Describe(tp);
        else if (EnergyNet.IsCable(id)) more += "\n" + EnergyNet.DescribeCable(tp);
        if (BlockKinds.CanTurn(id)) more += id == GameAssets.BlockReg.Id(BlockKinds.Pipe) ? "\nCARRIES WHATEVER FLOWS THROUGH IT FIRST, OR RIGHT CLICK TO CHOOSE" : "\nRIGHT CLICK: ANOTHER KIND";
        if (Multimeter.Held) more += Multimeter.Report(tp);
        more += Tools.Hud(PlayerInventory.Held);
        if (EnergyNet.WrongVoltage.TryGetValue(tp.Key, out var wv)) more += $"\nWRONG VOLTAGE ({Voltage.Name(wv)}): MACHINES RUN ON LV, PUT A TRANSFORMER BETWEEN";
        return $"\nTARGET {(d?.Name ?? BN[id]).ToUpperInvariant()}{where}{st}{more}";
    }
    public static void UpdateFps(double dt) { fps += (1 / Math.Max(dt, 1e-3) - fps) * .05; }
}
