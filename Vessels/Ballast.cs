namespace CubePlanet;

/// <summary>
/// Ballast tanks (VESSELS.md section 53): sealed blocks that hold water, so a vessel can be made heavier or lighter than the water it
/// displaces (a submarine dives and surfaces; a ship trims). Nothing knows it is a submarine.
/// <list type="bullet">
/// <item>A tank floods through its own sea valve when it is under the surface: 0.6 sqrt(2 g d) m^3/s through 0.02 m^2, at most its rate.
/// It empties by its pump, from its network, against the water's pressure at its depth: the pump's power (90 % of it) over that pressure
/// (at 100 m, 9.8 bar: 0.98 MJ a cubic metre), at most its rate.</item>
/// <item>The pilot: H blows them (pumps out: up), N floods them (down). Let go with the vessel wholly under water and the SAS on, they
/// hold the depth it was let go at (never on their own at the surface; up out of the water, no depth is held): their water changed as fast as needed to stop it rising or sinking (a mass rate from its vertical
/// speed and acceleration: no overshoot), and moved between tanks fore and aft, or either side, to hold it level.</item>
/// <item>The water weighs what it is (the tank's block entity "water", kg): the vessel's mass and its centre of mass move with it.</item>
/// </list>
/// </summary>
public static class Ballast
{
    public sealed class Cell { public int X, Y, Z; public VesselPart.BallastDef D; public V3 At; }
    public static Cell Make(Vessel v, int x, int y, int z, VesselPart.BallastDef d) => new() { X = x, Y = y, Z = z, D = d, At = v.Point(x + .5, y + .5, z + .5) };

    /// <summary>The sea valve's area (m^2); the pump's efficiency; the depth hold's time constants (s: how fast its speed follows, how fast it
    /// comes back to its depth) and the most it rises or sinks to get there (m/s); the tilt (rad) that moves water fore and aft at full rate,
    /// and how far ahead (s) its rocking is counted (a boat 12 m long rocks slowly: water moved as fast as its tilt asks swung it 10 degrees).</summary>
    public const double Valve = .02, PumpEta = .9, T1 = 3, T2 = 8, MaxClimb = 1, TrimTilt = .3, TrimLead = 4;

    sealed class State { public double Hold = double.NaN, Acc, LastVz = double.NaN; public string Mode = ""; public bool Asked, Busy; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, State> states = new();
    /// <summary>HUD: what its ballast is doing ("" none), and the depth it holds (NaN: none).</summary>
    public static string Mode(Vessel v) => states.TryGetValue(v, out var s) ? s.Mode : "";
    public static double Holding(Vessel v) => states.TryGetValue(v, out var s) ? s.Hold : double.NaN;
    /// <summary>Is its ballast at work (flooding, pumping, or off the depth it holds): it does not sleep, however near its balance.</summary>
    public static bool Busy(Vessel v) => states.TryGetValue(v, out var s) && s.Busy;
    /// <summary>How deep (m) world point w is under the liquid round v (negative: above it; NaN: no liquid).</summary>
    public static double Depth(Vessel v, V3 w) => v.Hydro is { InLiquid: true } s && !double.IsNaN(s.LevelR) ? s.LevelR - w.Len : double.NaN;
    /// <summary>Is all of it under the surface (its box's highest corner)?</summary>
    public static bool Submerged(Vessel v)
    {
        if (v.Hydro is not { InLiquid: true, TooBig: false } s || s.NCorner == 0) return false;
        double top = double.MinValue; for (int i = 0; i < s.NCorner; i++) top = Math.Max(top, M.Dot(s.Corners[i], s.UpL));
        return top < s.Level;
    }

    /// <summary>One step (h s) of v's ballast tanks, before its forces: their water as the pilot or the SAS asks, as their valves and pumps allow.</summary>
    public static void Step(Vessel v, VesselPhysics.Info inf, V3 comW, V3 g, double h)
    {
        var tanks = inf.Ballast; if (tanks.Count == 0) return;
        var st = states.GetOrCreateValue(v); double gl = g.Len; V3 up = M.Nrm(comW);
        double rho = v.Hydro is { Rho: > 0 } hs ? hs.Rho : 1000;
        double vz = M.Dot(v.Vel, up), a = double.IsNaN(st.LastVz) ? 0 : (vz - st.LastVz) / h; st.LastVz = vz;
        st.Acc += (a - st.Acc) * Math.Min(1, h / .5);
        double cmd = M.Dot(v.DirToWorld(v.Trans), up); bool under = Submerged(v), wet = v.Hydro is { InLiquid: true };
        // the mass rate asked of all of them together (kg/s, + flooding), and to move between them (a torque to level it)
        double rate = 0; string mode = "";
        bool asked = Math.Abs(cmd) > .1;
        if (!asked && st.Asked && under) st.Hold = Depth(v, comW); // (let go under water: that depth is held, with the SAS)
        st.Asked = asked;
        if (cmd < -.1) { rate = double.PositiveInfinity; st.Hold = double.NaN; mode = "FLOODING"; }
        else if (cmd > .1) { rate = double.NegativeInfinity; st.Hold = double.NaN; mode = "BLOWING"; }
        else if (v.Sas && under && gl > 0 && !double.IsNaN(st.Hold))
        {
            double dep = Depth(v, comW);
            double want = Math.Clamp((dep - st.Hold) / T2, -MaxClimb, MaxClimb); // (deeper than held: up)
            rate = v.Mass / gl * ((vz - want) / (T1 * T1) + st.Acc / T1);        // (rising faster than wanted: more water)
            mode = $"HOLDING {st.Hold:0} M";
        }
        else if (!under) st.Hold = double.NaN;
        // trim: water moved toward the tanks on the side that is high (SAS, nothing asked of the pitch or roll), as far as it is tilted
        V3 tiltAxis = new(); bool trim = v.Sas && under && v.Pitch == 0 && v.Roll == 0 && v.Yaw == 0;
        if (trim)
        {   // (its tilt, less what its rocking is already taking it back by in TrimLead s: no swinging past)
            V3 e = M.Cross(v.Ey, up); double s = Math.Asin(Math.Clamp(e.Len, 0, 1)); V3 tilt = s > 1e-6 ? e / e.Len * s : new V3();
            V3 wh = v.AngVel - up * M.Dot(v.AngVel, up); tilt -= wh * TrimLead;
            if (tilt.Len > .002) tiltAxis = tilt / tilt.Len * Math.Min(1, tilt.Len / TrimTilt);
        }
        double lever = 0; foreach (var t in tanks) { V3 r = v.DirToWorld(t.At - v.CoM); r -= up * M.Dot(r, up); lever = Math.Max(lever, r.Len); }
        int n = tanks.Count; double pw = WaterMachines.JoulesPerE; double moved = 0;
        foreach (var t in tanks)
        {
            var e = v.Entity(t.X, t.Y, t.Z); if (e == null) continue;
            double water = e.Num("water"), cap = t.D.Volume * rho, d = Depth(v, v.ToWorld(t.At));
            double floodMax = wet && d > 0 && water < cap ? rho * Math.Min(t.D.Rate, .6 * Valve * Math.Sqrt(2 * gl * d)) : 0;
            double dp = Math.Max(0, rho * gl * Math.Max(d, 0)), powered = e.Num("powered");
            double pumpMax = water > 0 ? rho * Math.Min(t.D.Rate, dp > 0 ? PumpEta * t.D.Power * pw / dp : t.D.Rate) : 0;
            // its share: the common rate, and the trim (adding water at r makes a torque about up x r ... its lever across the tilt)
            double q = double.IsInfinity(rate) ? rate : rate / n;
            if (tiltAxis.Len2 > 0 && lever > 0) { V3 r = v.DirToWorld(t.At - v.CoM); r -= up * M.Dot(r, up); q += -M.Dot(M.Cross(r, up), tiltAxis) / lever * rho * t.D.Rate; }
            double flow = Math.Clamp(q, -pumpMax * powered, floodMax); // (kg/s; the pump as powered as its network let it be)
            e.SetNum("water", Math.Clamp(water + flow * h, 0, cap));
            // what its pump asks of its network next: the power for the rate wanted against the pressure there (near the surface, little)
            double wantQ = q < 0 ? Math.Min(-q, pumpMax) / rho : 0;
            e.SetNum("pump", Math.Clamp(wantQ * dp / PumpEta / (t.D.Power * pw), 0, 1));
            e.SetNum("flow", flow / rho); moved += Math.Abs(flow) / rho;
        }
        st.Mode = mode; st.Busy = moved > 1e-4 || mode.StartsWith("HOLDING") && Math.Abs(Depth(v, comW) - st.Hold) > .3;
    }
}

/// <summary>A ballast tank (<see cref="Ballast"/>): its water ("water", kg) and its flow ("flow", m^3/s: + flooding); its pump asks its
/// network for the power it needs ("pump": its share of its power) and is powered as far as it gets it ("powered").</summary>
public sealed class BallastBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static double Want(BlockEntity e) => e.Pos.V != 0 && DEFS[e.BlockId]?.Vessel?.Ballast is { } d ? d.Power * e.Num("pump") : 0;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 1); }
    public override void OnTick(BlockEntity e, double dt) { if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Ballast; if (d == null) return "BALLAST TANK";
        double f = e.Num("flow");
        return $"BALLAST TANK: {e.Num("water"):0} KG OF WATER ({e.Num("water") / (d.Volume * 1000) * 100:0}%){(f > 1e-4 ? $", FLOODING {f * 1000:0} L/S" : f < -1e-4 ? $", PUMPING {-f * 1000:0} L/S ({e.Num("powered") * 100:0}% POWERED)" : "")}  H: BLOW  N: FLOOD";
    }
}
