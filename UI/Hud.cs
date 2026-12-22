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
    public static string HudText()
    {
        double r = Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z); double h = LocalHour();
        string mode = P.on ? (P.fly ? "PLAYER FLY" : P.wet ? "SWIM" : P.gnd ? "WALK" : "AIR") : (C.lvl ? "FREECAM LEVEL" : "FREECAM");
        return $"{mode}  ALT {(r - R):0.0}  R {R}  {(P.on ? "" : $"SPEED {SpeedText(Camera.FreeSpeed(P.ride != null || P.space, false))} (WHEEL x{spd:0.00})")}\n" +
               $"LAT {Math.Asin(C.y / r) * 180 / PI:0.0}  LON {Math.Atan2(C.x, C.z) * 180 / PI:0.0}  {(int)h:00}:{(int)((h % 1) * 60):00}{(Climate.SeasonName(new V3(C.x / r, C.y / r, C.z / r)) is { } sn ? "  " + sn : "")}\n" +
               $"RD {RD}  G {GravK(r) * PlayerPhysics.Gravity:0.00}  CHUNKS {chunks.Count}  LOD {lodDrawn}  {fps:0} FPS {(SET.vsync > .5 ? "VSYNC" : "UNCAPPED")}\n{LocInfo()}{Pilot.HudLine() ?? PlayerPhysics.SpaceHud() ?? Riding.Hud()}{TripPilot.HudLine()}{MoonPilot.HudLine()}{AirlessPilot.HudLine()}{CapsuleReturn.HudLine()}{DockAutopilot.HudLine()}{LaunchAutopilot.HudLine()}{OrbitAutopilot.HudLine()}{LandingAutopilot.HudLine()}{Animal() ?? Target()}{VesselEditing.HudLine()}{BlockOrient.HudLine()}{Breathing.Hud()}";
    }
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
        if (BEH[id] != null && (BlockStates.entities.TryGetValue(tp.Key, out var be) || BlockStates.entities.TryGetValue(Electric.MainPart(tp).Key, out be))) { string s = BEH[id].Describe(be); if (s.Length > 0) more = "\n" + s; }
        if (Wires.IsAnchor(tp)) more += "\n" + Wires.Describe(tp);
        else if (EnergyNet.IsCable(id)) more += "\n" + EnergyNet.DescribeCable(tp);
        if (Multimeter.Held) more += Multimeter.Report(tp);
        more += Tools.Hud(PlayerInventory.Held);
        if (EnergyNet.WrongVoltage.TryGetValue(tp.Key, out var wv)) more += $"\nWRONG VOLTAGE ({Voltage.Name(wv)}): MACHINES RUN ON LV, PUT A TRANSFORMER BETWEEN";
        return $"\nTARGET {(d?.Name ?? BN[id]).ToUpperInvariant()}{where}{st}{more}";
    }
    public static void UpdateFps(double dt) { fps += (1 / Math.Max(dt, 1e-3) - fps) * .05; }
}
