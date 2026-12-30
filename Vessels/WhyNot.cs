namespace CubePlanet;

/// <summary>
/// Why a vessel does not go (MECHANICS.md): somebody at its controls gives it power and it stands still. What pushes it is looked at in turn, and the first thing that is missing is said in plain words with what helps.
/// </summary>
public static class WhyNot
{
    static Vessel who; static double since; static string said = "";
    /// <summary>A line for the flight display, after two seconds of no answer to the throttle.</summary>
    public static string HudLine() => who != null && Pilot.V == who && said.Length > 0 ? "\n" + said : null;
    public static void Step(double dt)
    {
        if (InFlight(dt)) return; var v = Pilot.Seated ? Pilot.V : null; bool asks = v != null && !EngineGroups.Auto(v) && (Math.Abs(v.Throttle) > .05 || v.RotorClimb > 0) && Speed(v) < .4; if (!asks || who != v) { who = asks ? v : null; since = 0; said = ""; if (!asks) return; }
        since += dt; if (since > 2) { said = Of(v) ?? ""; since = 1; }
    }
    static double dry; static bool told; static double look;
    /// <summary>In flight, at once: throttle and no engine burning (the reason, on the display and as a note), or hardly anything left to burn. With empty tanks nothing but a small number said so.</summary>
    static bool InFlight(double dt)
    {
        var v = Pilot.Seated ? Pilot.V : null; if (v == null || v.Asleep || Speed(v) < 3 || EngineGroups.Auto(v)) { dry = 0; told = false; return false; } var main = VesselPhysics.Get(v).Main; if (main.Count == 0 || v.Throttle <= .02) { dry = 0; told = false; return false; }
        if (main.Any(e => e.Fire > 0))
        {
            dry = 0; told = false; look -= dt; if (look <= 0) { look = .5; who = v; said = ""; double flow = main.Where(e => e.Fire > 0).Sum(e => e.D.FuelFlow * e.Fire), kg = main.Where(e => e.Fire > 0).Select(e => VesselPhysics.Available(v, VesselPhysics.Get(v), e, e.D.Fuel)).DefaultIfEmpty(0).Max(); if (flow > 0 && kg / flow < 20) said = $"PROPELLANT FOR {kg / flow:0} S AT THIS THROTTLE"; } return true;
        }
        dry += dt; if (dry < .4) return true; who = v; said = NoThrust(v, main); if (!told) { told = true; UI.Note(said[0] + said[1..].ToLowerInvariant(), 6); } return true;
    }
    static string NoThrust(Vessel v, List<VesselPhysics.EngineCell> main)
    {
        var lit = main.Where(e => v.Engines.Contains(e.Key)).ToList(); if (lit.Count == 0) return $"ITS ENGINES ARE OFF: {Keybinds.Name("stage")} STARTS THEM"; double bar = Atmosphere.Outside(v.ToWorld(v.CoM).Len).Bar; var e0 = lit[0]; if (lit.All(e => e.D.AirBreathing)) return "NOT ENOUGH OXYGEN IN THE AIR HERE FOR ITS JETS"; if (lit.All(e => e.D.Power > 0)) return "NO POWER FOR ITS ENGINES";
        string lacks = VesselPhysics.Available(v, VesselPhysics.Get(v), e0, e0.D.Fuel) <= 1e-6 ? e0.D.Fuel : e0.D.Oxidizer; bool ran = GasRooms.All.Values.Any(r => r.Valve.V == v.Id && r.Propellant && r.Leaking); return ran ? $"NO {Name(lacks)} LEFT: A TANK IS BROKEN OPEN AND IT RAN OUT" : $"OUT OF {Name(lacks)}: THE TANKS OF THIS STAGE ARE EMPTY{(VesselPhysics.Get(v).Decouplers.Count > 0 ? $" ({Keybinds.Name("stage")}: NEXT STAGE)" : "")}";
    }
    static double Speed(Vessel v) => v.Hydro is { InLiquid: true } || !v.Asleep ? Turning.OverGround(v).Len : 0;
    static string Name(string prop) => prop.Replace('_', ' ').ToUpperInvariant();
    /// <summary>What keeps it from going; null: nothing that one could name.</summary>
    public static string Of(Vessel v)
    {
        var inf = VesselPhysics.Get(v); V3 at = v.ToWorld(v.CoM), up = M.Nrm(at); var air = Atmosphere.Outside(at.Len); double w = v.Mass * VesselPhysics.GravityAt(at).Len; var main = inf.Main; string Fill() => " (TAB, SHIP: FILL TANKS AND BATTERIES)";
        if (v.Brake > 0) return "THE BRAKES ARE ON"; if (Bearings.Of(v) == null && v.Home && inf.Pod == null) return null;
        if (main.Count > 0)
        {
            var lit = main.Where(e => v.Engines.Contains(e.Key)).ToList(); if (lit.Count == 0) return $"ITS ENGINES ARE OFF: {Keybinds.Name("stage")} STARTS THEM";
            if (lit.All(e => e.D.AirBreathing && air.O2Bar < .01)) return "NO OXYGEN IN THE AIR HERE FOR ITS JETS"; var dry = lit.FirstOrDefault(e => e.Out); if (dry != null && lit.All(e => e.Out)) { string lacks = VesselPhysics.Available(v, inf, dry, dry.D.Fuel) <= 1e-6 ? dry.D.Fuel : dry.D.Oxidizer; return $"OUT OF {Name(lacks)}" + Fill(); }
            if (lit.All(e => e.D.Thrust(air.Bar) <= 0)) return $"ITS ENGINES DON'T PUSH UNDER {air.Bar:0} BAR"; double push = lit.Sum(e => Math.Max(0, M.Dot(v.DirToWorld(e.Dir), up)) * (e.D.AirBreathing ? e.D.ThrustVac : e.D.Thrust(air.Bar))); if (push > .5 * lit.Sum(e => e.D.ThrustVac) * .5 && push < w) return $"TOO HEAVY: ITS ENGINES PUSH {push / 1000:0} KN, IT WEIGHS {w / 1000:0} KN{Pockets(v)}";
        }
        if (inf.Rotors.Count > 0 && inf.Props.Count + main.Count == 0) { if (air.Density < .01) return "NO AIR FOR ITS ROTORS"; if (Weak(inf.Rotors.Select(c => v.Entity(c.X, c.Y, c.Z)))) return Power(v, inf) + Fill(); if (!Rotors.Lifts(v)) return $"TOO HEAVY FOR ITS ROTORS: {Mass.Text(v.Mass).ToUpperInvariant()}{Pockets(v)}"; }
        if (inf.Props.Count > 0) { if (Weak(inf.Props.Select(c => v.Entity(c.X, c.Y, c.Z)))) return Power(v, inf) + Fill(); if (inf.Props.All(p => Propulsion.Rho(v, p.At, air.Density) < .01)) return "NOTHING ROUND ITS PROPELLERS TO PUSH ON"; }
        var driven = inf.Wheels.Where(q => q.D.Power > 0).ToList(); if (driven.Count > 0 && inf.Props.Count + main.Count == 0) { if (!driven.Any(q => q.Touch)) return "ITS DRIVEN WHEELS DON'T TOUCH THE GROUND"; if (Weak(driven.Select(c => v.Entity(c.X, c.Y, c.Z)))) return Power(v, inf) + Fill(); }
        if (main.Count + inf.Props.Count + inf.Rotors.Count + driven.Count == 0) return "NOTHING ON IT PUSHES IT: IT NEEDS ENGINES, PROPELLERS, ROTORS OR DRIVEN WHEELS";
        if (Pockets(v) is { } much) return "TOO HEAVY" + much;
        if (Step(v, inf, up)) return "A STEP IN THE GROUND STOPS ITS WHEELS: IT NEEDS LEVEL GROUND, A ROAD OR A RUNWAY";
        if (inf.Wheels.Count > 0 && inf.Wheels.Count(q => q.Touch) < Math.Min(3, inf.Wheels.Count) || inf.Wheels.Count is 1 or 2) return "IT DOES NOT STAND ON ITS WHEELS: SOME ARE BROKEN OFF, OR ITS BODY RESTS ON THE GROUND"; return v.Hydro is { InLiquid: true } ? null : "SOMETHING HOLDS IT: THE GROUND OR A BLOCK IS IN ITS WAY";
    }
    /// <summary>What of its weight is in its pilot's pockets, when that is a good part of it (blocks weigh tonnes), and how to be rid of it; else null.</summary>
    static string Pockets(Vessel v) => v.RiderMass > 300 && v.RiderMass > .3 * v.Mass ? $": {Mass.Text(v.RiderMass).ToUpperInvariant()} OF ITS {Mass.Text(v.Mass).ToUpperInvariant()} ARE IN YOUR POCKETS ({Keybinds.Name("blocks")}: CLEAR INVENTORY)" : null;
    /// <summary>Is there a block right before or behind one of its wheels, as high as the wheel's middle?</summary>
    static bool Step(Vessel v, VesselPhysics.Info inf, V3 up)
    {
        foreach (var q in inf.Wheels)
        {
            if (!q.Touch) continue; V3 c = v.ToWorld(v.Point(q.X + .5, q.Y + .5, q.Z + .5)); foreach (V3 way in new[] { v.Ez, v.Ez * -1, v.Ex, v.Ex * -1 }) for (double s = .6; s < 1.4; s += .25) for (double y = -.45; y < .3; y += .35) { V3 at = c + way * s + up * y; int id = BlockAccess.GetAt(at.X, at.Y, at.Z); if (id > 0 && Blocks.COLL[id] is null or { Length: > 0 } && !Blocks.LIQ[id]) return true; }
        }
        return false;
    }
    static bool Weak(IEnumerable<BlockEntity> es) => es.All(e => e == null || e.Num("powered") < .05);
    static string Power(Vessel v, VesselPhysics.Info inf)
    {
        bool battery = false, turbine = inf.Turbines.Count > 0; double e = 0; foreach (var c in v.Cells()) if (BEH[c.id] is BatteryBehavior) { battery = true; e += v.Entity(c.x, c.y, c.z)?.Num("energy") ?? 0; } if (battery && e < 1) return "ITS BATTERIES ARE EMPTY"; if (turbine) return "NO POWER: ITS GAS TURBINE HAS NO FUEL OR NO AIR"; return battery ? "NO POWER WHERE IT IS NEEDED: NO CABLE FROM THE BATTERIES" : "NO POWER: NOTHING ON IT MAKES OR KEEPS ANY";
    }
    /// <summary>Its tanks and batteries full again (creative rules). What was filled.</summary>
    public static string Fill(Vessel v)
    {
        int tanks = 0, cells = 0; foreach (var c in v.Cells().ToList())
        {
            var d = DEFS[c.id]; if (d.Vessel?.Tank is { } t) { var e = BlockStates.EntityOrNew(v.At(c.x, c.y, c.z), c.id); double was = e.Num("fill"); if (was < t.Capacity - 1e-6) { e.SetNum("fill", t.Capacity); v.AdjustMass(c.x, c.y, c.z, t.Capacity - was); tanks++; } }
            else if (BEH[c.id] is BatteryBehavior && v.Entity(c.x, c.y, c.z) is { } b && b.Num("energy") < BatteryBehavior.Capacity * .999) { b.SetNum("energy", BatteryBehavior.Capacity); cells++; }
            else if (BEH[c.id] is TankPortBehavior && v.Entity(c.x, c.y, c.z) is { } p && TankPortBehavior.Tank(p.Pos) is { Leaking: false } r && TankPortBehavior.Kg(r) < r.Free * Propellants.Density(TankPortBehavior.Prop(p)) * .999) { BEH[c.id].UiSet(p, "fill", 1); tanks++; }
            else if (BEH[c.id] is CabinBehavior && Cabin.Of(c.id) is { } cab && v.Entity(c.x, c.y, c.z) is { } ce) { ce.SetNum("energy", CabinBehavior.Capacity(cab)); ce.SetNum("o2", cab.Has.O2); ce.SetNum("n2", cab.Has.N2); }
        }
        v.RefreshContents(); VesselPhysics.WeighTanks(v); foreach (var e in VesselPhysics.Get(v).Engines) e.Out = false; EnergyNet.Changed(); v.Asleep = false; v.SleepT = 0; return tanks + cells == 0 ? "Everything is full already" : $"Filled: {tanks} tank{(tanks == 1 ? "" : "s")}, {cells} batter{(cells == 1 ? "y" : "ies")}. {v.Name} weighs {Mass.Text(v.Mass)}";
    }
}
