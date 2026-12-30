using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// What a block does as a rocket part (VESSELS.md), from its properties.definition keys. All numbers are real SI units.
/// <list type="bullet">
/// <item>engine {"fuel", "oxidizer", "mix", "thrust_vac", "isp_sea", "isp_vac", "gimbal"}: a rocket engine; it pushes away from its north face
///   (the nozzle; with rotation "all" and placement "away" the nozzle points away from whoever places it). thrust_vac in N, isp in s,
///   mix = oxidizer mass / fuel mass, gimbal in degrees. Mass flow is the same at any pressure (thrust_vac / (isp_vac g0)); thrust falls
///   with the outside pressure as the Isp does. "rcs": true makes it an RCS thruster: it fires when the pilot translates (H / N, J / L,
///   I / K) in its pushing direction, from the same tanks, and is not lit by staging.</item>
///   "power" (E/s at full throttle) makes it electric: an ion engine pushes only as far as its network powers it.
/// <item>fuel_tank {"propellant", "volume"}: holds volume m^3 of a propellant (liquid_hydrogen, liquid_oxygen); full = volume x its density.
///   The block's mass is the empty tank.</item>
/// <item>decoupler {"impulse"}: splits the vessel here; pushes both sides apart with impulse N s.</item>
/// <item>docking_port {"size"}: joins two vessels port to port (size 1 = a 1 m ring).</item>
/// <item>command {"crew", "sas", "nose"}: a seat to fly from (crew seats); sas: it can hold the attitude. nose "up" (a rocket's pod: its
///   top is where it flies) or "forward" (a helm: it faces where it goes; A / D steer about its up, Q / E roll).</item>
/// <item>propeller {"power", "diameter"}: an electric propeller (VESSELS.md section 48): power E/s at full throttle from its network, a disk
///   diameter m across. It pushes away from its north face (like an engine's nozzle) in whatever it is in, air or water: the thrust
///   that power gives a disk that size there (momentum theory), so in water many times what it gives in air. Reverses with the throttle.</item>
/// <item>fin {"area", "aspect", "deflect", "normal"}: a flat plate across the block (its normal along north, or the block's x with
///   normal "x") that lifts in the flow it meets, air
///   or water (a keel, a wing, a tail): area m^2, aspect its span / chord (the lift slope 2 pi A / (A + 2)), stalling past about 17
///   degrees. deflect (degrees): a control surface hinged about the block's up (a rudder, an elevator): it turns to give the torque the
///   pilot (or the SAS) asks for, by where it is.</item>
/// <item>wheel {"radius", "travel", "load", "grip", "steer", "brake", "torque", "power"}: a wheel (VESSELS.md section 50) rolling along its
///   north: a tyre radius m from its hub along the block's down, on a spring that gives travel m (load kg presses it a third of the way),
///   gripping up to grip x its load, steering up to steer degrees, a brake and a motor of torque N m (the motor: power E/s at full throttle
///   from its network; torque and power both or neither).</item>
/// <item>rotor {"diameter", "power", "tip", "cyclic", "reverse", "hand"}: a rotor (VESSELS.md section 51) pushing away from its north face
///   (its mast's way up: a helicopter's rotor faces down): a disk diameter m across of blades whose tips go tip m/s, up to power E/s from its
///   network; how hard it pushes is set for it (its collective) and its push tilted up to cyclic degrees, to lift as the throttle asks
///   and turn the vessel as the pilot or the SAS asks, by where it is; it can push reverse x its most backwards; its torque turns the
///   vessel against its hand (1: anticlockwise seen from where it pushes to).</item>
/// <item>turbine {"power", "fuel", "efficiency"}: a gas turbine: up to power E/s for its network when it is used, burning fuel (a
///   propellant from the tanks its fuel lines reach) with the oxygen of the air at efficiency.</item>
/// <item>reaction_wheel {"torque", "power"}: turns the vessel with torque N m about any axis, using power W while it does.</item>
/// <item>group tag "launch_pad": launch pad and launch clamps; assembling a vessel stops at them (VESSELS.md section 3).</item>
/// </list>
/// </summary>
public sealed class VesselPart
{
    public const double G0 = 9.80665, SeaBar = Atmosphere.Atm;
    public sealed class EngineDef
    {
        public string Fuel = "liquid_hydrogen", Oxidizer = "liquid_oxygen";
        public double Mix = 6, ThrustVac, IspSea, IspVac, Gimbal;
        /// <summary>An RCS thruster: fires for translation (and never with the throttle or staging).</summary>
        public bool Rcs;
        /// <summary>An electric engine (an ion engine): E/s it needs at full throttle; it pushes (and uses propellant) only as far as it gets
        /// them (IonEngineBehavior). 0: a rocket.</summary>
        public double Power;
        /// <summary>A jet (air_breathing): its oxidizer is the air it takes in. Its thrust (ThrustVac: at sea level on Earth) and its fuel go
        /// as the oxygen in the air there (at most 1.2 times), none in a vacuum, in air without oxygen or under water (VesselPhysics.Burn).
        /// Its Isp counts only the fuel it carries.</summary>
        public bool AirBreathing;
        /// <summary>A jet's share of its sea-level thrust at an outside pressure (bar) of Earth's air.</summary>
        public double AirShare(double bar) => Math.Min(1.2, bar / SeaBar);
        /// <summary>kg/s of propellant at full throttle (fuel + oxidizer).</summary>
        public double MassFlow => ThrustVac / (IspVac * G0);
        /// <summary>Isp at an outside pressure (bar): straight line from vacuum to sea level, never below zero.</summary>
        public double Isp(double bar) => Math.Max(0, IspVac - (IspVac - IspSea) * bar / SeaBar);
        /// <summary>Thrust in N at full throttle at an outside pressure (bar).</summary>
        public double Thrust(double bar) => AirBreathing ? ThrustVac * AirShare(bar) : MassFlow * Isp(bar) * G0;
        public double FuelFlow => MassFlow / (1 + Mix);
        public double OxidizerFlow => MassFlow * Mix / (1 + Mix);
    }
    public sealed class TankDef { public string Propellant = ""; public double Volume; public double Capacity => Volume * Propellants.Density(Propellant); }

    public sealed class PropDef { public double Power, Diameter = .9; public double Area => Math.PI * Diameter * Diameter / 4; }
    /// <summary>A fin: its plate's area (m^2) and the aspect of one block alone (fins side by side in one plane are one wing: Propulsion.Panels),
    /// how far it turns (a control surface, degrees), its plate's normal and its hinge in the block's own frame (x, y or z: z its north).</summary>
    public sealed class FinDef { public double Area = 1, Aspect = 1, Deflect; public V3 Normal = new(0, 0, -1), Hinge = new(0, 1, 0); }
    /// <summary>A wheel (Wheels): its tyre's radius (m), how far its spring gives before it bottoms out (m), the load (kg) that presses it a
    /// third of the way in, its grip (the friction of its tyre), how far it steers (degrees), its brake's and its motor's torque (N m) and the
    /// motor's power (E/s at full throttle, from its network; none: it rolls free), its rolling resistance (of its load) and its flange (a rail
    /// wheel's: on a rail it holds the wheel on the rail's line, up to this times its load across it; 0: none).</summary>
    public sealed class WheelDef { public double Radius = .45, Travel = .25, Load = 1000, Grip = 1, Steer, Brake, Torque, Power, Roll = .015, Flange; }
    /// <summary>A rotor (Rotors): its disk's diameter (m), its power (E/s at most, from its network), its blades' tip speed (m/s), how far its
    /// cyclic tilts its push (degrees: 0, none), the share of its push it can give backwards (a tail rotor's pitch both ways) and the way it
    /// turns about its push (1 or -1: its torque turns the vessel the other way).</summary>
    public sealed class RotorDef
    {
        public double Diameter = 10, Power, Tip = 200, Cyclic, Reverse; public int Hand = 1;
        public double Area => Math.PI * Diameter * Diameter / 4;
        /// <summary>Its blades' turning speed (rad/s).</summary>
        public double Omega => 2 * Tip / Diameter;
    }
    /// <summary>A gas turbine (TurbineBehavior): power (E/s at most) for its network on demand, burning fuel (a propellant from the tanks its
    /// fuel lines reach) with the air's oxygen at an efficiency.</summary>
    public sealed class TurbineDef { public double Power, Efficiency = .3; public string Fuel = "liquid_methane"; }
    /// <summary>A ballast tank (Ballast): the water it holds (m^3), how fast its sea valve floods it and its pump empties it at most (m^3/s),
    /// and its pump's power (E/s at full, from its network).</summary>
    public sealed class BallastDef { public double Volume = .9, Rate = .1, Power = 4; }
    public BallastDef Ballast;
    /// <summary>A balloon regulator (Balloons): its air pump, its electric heater and its methane burner (kW).</summary>
    public sealed class BalloonDef { public double PumpKw = 100, HeatKw = 400, BurnerKw = 4000; }
    public BalloonDef Balloon;
    /// <summary>A catapult (Carriers): the push it gives a wheeled vessel on it at full throttle (N), the energy it keeps (E) and how fast its
    /// network refills it (E/s).</summary>
    public sealed class CatapultDef { public double Force = 150e3, Capacity = 40, Power = 20; }
    /// <summary>A tail hook (Carriers): how far under it it catches an arresting wire (m), the run-out it stops in (m), its most braking (g).</summary>
    public sealed class HookDef { public double Reach = 1.2, RunOut = 60, MaxG = 4; }
    /// <summary>An explosive charge (ChargeBehavior): kg of TNT, its fuse (s), the hit (m/s) and the blast energy on it (J) that set it off.</summary>
    public sealed class ChargeDef { public double Kg = 1, Fuse = 5, Impact = 12, Sensitive = 30e3; }
    public ChargeDef Charge;
    public CatapultDef Catapult; public HookDef Hook;
    /// <summary>A parachute (Parachutes): its width laid flat (m), drag coefficient, the press of the air (Pa) and the pull (N) that tear
    /// it, how many widths it falls while it fills, and its cloth's melting point (K).</summary>
    /// <summary>A landing leg of its own kind (LandingLegBehavior.Kind).</summary>
    public LandingLegBehavior.Kind? Leg;
    public sealed class ParachuteDef { public double Diameter = 31, Cd = 1.5, Bears = 24e3, Strength = 4e6, Fill = 8, Melts = 530; public string[] Canopy = { "parachute_orange", "parachute_white" }; public double CdA => Cd * Math.PI / 4 * Diameter * Diameter; }
    public ParachuteDef Parachute;
    public EngineDef Engine; public TankDef Tank; public PropDef Prop; public FinDef Fin; public WheelDef Wheel; public RotorDef Rotor; public TurbineDef Turbine;
    /// <summary>A seat whose front is where it goes (a helm: boats, planes, cars), not its top (a rocket's pod).</summary>
    public bool NoseForward;
    public double DecouplerImpulse, DecouplerFeed, DockingSize, WheelTorque, WheelPower;
    public bool Decoupler, DecouplerEven, DockingPort, Command, Sas, LaunchPad;
    /// <summary>A coupler (Joints: couples with another it meets face to face; breaks past its strength, N) and a pivot (what is built on its
    /// face turns about it).</summary>
    public bool Coupler, Pivot; public double CouplerStrength;
    public int Crew;

    /// <summary>The part keys of a block, or null when it has none. Bad numbers throw (the game refuses to start, like other bad content).</summary>
    public static VesselPart Parse(JsonElement e, string who, string[] tags)
    {
        const string D = "properties.definition.";
        var p = new VesselPart(); bool any = false;
        if (Get(e, D + "charge") is { ValueKind: JsonValueKind.Object } cg) { any = true; p.Charge = new ChargeDef { Kg = Num(cg, "tnt", 1), Fuse = Num(cg, "fuse", 5), Impact = Num(cg, "impact", 12), Sensitive = Num(cg, "sensitive", 30) * 1000 }; }
        if (Get(e, D + "engine") is { ValueKind: JsonValueKind.Object } en)
        {
            any = true;
            p.Engine = new EngineDef
            {
                Fuel = Str(en, "fuel", "liquid_hydrogen"), Oxidizer = Str(en, "oxidizer", "liquid_oxygen"), Mix = Num(en, "mix", 6),
                ThrustVac = Num(en, "thrust_vac"), IspSea = Num(en, "isp_sea"), IspVac = Num(en, "isp_vac"), Gimbal = Num(en, "gimbal"), Rcs = Bool(en, "rcs", false), Power = Num(en, "power", 0),
                AirBreathing = Bool(en, "air_breathing", false),
            };
            var g = p.Engine;
            if (g.AirBreathing) { g.ThrustVac = Num(en, "thrust"); g.IspSea = g.IspVac = Num(en, "isp"); g.Mix = 0; } // (a jet: its thrust at sea level, its Isp on its fuel alone)
            if (g.ThrustVac <= 0 || g.IspVac <= 0 || g.IspSea < 0 || g.IspSea > g.IspVac || g.Mix < 0 || g.Gimbal < 0 || g.Gimbal > 30)
                throw new InvalidDataException($"{who}: engine needs thrust_vac > 0, 0 <= isp_sea <= isp_vac, mix >= 0, gimbal 0..30");
            if (!Propellants.Known(g.Fuel) || (g.Mix > 0 && !Propellants.Known(g.Oxidizer)))
                throw new InvalidDataException($"{who}: engine burns an unknown propellant ({g.Fuel} / {g.Oxidizer})");
        }
        if (Get(e, D + "fuel_tank") is { ValueKind: JsonValueKind.Object } tk)
        {
            any = true; p.Tank = new TankDef { Propellant = Str(tk, "propellant"), Volume = Num(tk, "volume") };
            if (!Propellants.Known(p.Tank.Propellant) || p.Tank.Volume <= 0 || p.Tank.Volume > 1)
                throw new InvalidDataException($"{who}: fuel_tank needs a known propellant and volume 0..1 m^3");
        }
        if (Get(e, D + "decoupler") is { ValueKind: JsonValueKind.Object } dc) { any = p.Decoupler = true; p.DecouplerImpulse = Num(dc, "impulse", 1000); p.DecouplerFeed = Num(dc, "feed", 0); p.DecouplerEven = Num(dc, "even", 0) > 0; }
        if (Get(e, D + "docking_port") is { ValueKind: JsonValueKind.Object } dp) { any = p.DockingPort = true; p.DockingSize = Num(dp, "size", 1); }
        if (Get(e, D + "command") is { ValueKind: JsonValueKind.Object } cm)
        {
            any = p.Command = true; p.Crew = (int)Num(cm, "crew", 1); p.Sas = Bool(cm, "sas", true);
            string nose = Str(cm, "nose", "up"); if (nose != "up" && nose != "forward") throw new InvalidDataException($"{who}: command nose must be up or forward");
            p.NoseForward = nose == "forward";
        }
        if (Get(e, D + "propeller") is { ValueKind: JsonValueKind.Object } pr)
        {
            any = true; p.Prop = new PropDef { Power = Num(pr, "power"), Diameter = Num(pr, "diameter", .9) };
            if (p.Prop.Power <= 0 || p.Prop.Diameter <= 0 || p.Prop.Diameter > 30) throw new InvalidDataException($"{who}: propeller needs power > 0 and diameter 0..30 m");
        }
        if (Get(e, D + "fin") is { ValueKind: JsonValueKind.Object } fn)
        {
            any = true; p.Fin = new FinDef { Area = Num(fn, "area", 1), Aspect = Num(fn, "aspect", 1), Deflect = Num(fn, "deflect", 0) };
            V3 Ax(string s) => s switch { "x" => new V3(1, 0, 0), "y" => new V3(0, 1, 0), "z" => new V3(0, 0, -1), _ => throw new InvalidDataException($"{who}: fin normal and hinge are x, y or z") };
            p.Fin.Normal = Ax(Str(fn, "normal", "z")); p.Fin.Hinge = Ax(Str(fn, "hinge", p.Fin.Normal.Y != 0 ? "x" : "y"));
            if (Math.Abs(M.Dot(p.Fin.Normal, p.Fin.Hinge)) > .5) throw new InvalidDataException($"{who}: a fin's hinge lies in its plate (not along its normal)");
            if (p.Fin.Area <= 0 || p.Fin.Aspect <= 0 || p.Fin.Deflect < 0 || p.Fin.Deflect > 60) throw new InvalidDataException($"{who}: fin needs area > 0, aspect > 0, deflect 0..60 degrees");
        }
        if (Get(e, D + "wheel") is { ValueKind: JsonValueKind.Object } wh)
        {
            any = true; p.Wheel = new WheelDef { Radius = Num(wh, "radius", .45), Travel = Num(wh, "travel", .25), Load = Num(wh, "load", 1000), Grip = Num(wh, "grip", 1),
                Steer = Num(wh, "steer", 0), Brake = Num(wh, "brake", 0), Torque = Num(wh, "torque", 0), Power = Num(wh, "power", 0), Roll = Num(wh, "roll", .015), Flange = Num(wh, "flange", 0) };
            var w = p.Wheel;
            if (w.Radius <= 0 || w.Radius > .5 || w.Travel <= 0 || w.Travel >= w.Radius || w.Load <= 0 || w.Grip <= 0 || w.Steer < 0 || w.Steer > 60 || w.Brake < 0 || w.Torque < 0 || w.Power < 0 || (w.Torque > 0) != (w.Power > 0)
                || w.Roll < 0 || w.Roll > .3 || w.Flange < 0 || w.Flange > 3)
                throw new InvalidDataException($"{who}: wheel needs radius 0..0.5 m, travel under the radius, load > 0, grip > 0, steer 0..60 degrees, torque with power (both or neither), roll 0..0.3, flange 0..3");
        }
        if (Get(e, D + "rotor") is { ValueKind: JsonValueKind.Object } ro)
        {
            any = true; p.Rotor = new RotorDef { Diameter = Num(ro, "diameter", 10), Power = Num(ro, "power"), Tip = Num(ro, "tip", 200), Cyclic = Num(ro, "cyclic", 0), Reverse = Num(ro, "reverse", 0), Hand = Num(ro, "hand", 1) < 0 ? -1 : 1 };
            var r = p.Rotor;
            if (r.Diameter <= 0 || r.Diameter > 30 || r.Power <= 0 || r.Tip <= 0 || r.Tip > 300 || r.Cyclic < 0 || r.Cyclic > 15 || r.Reverse < 0 || r.Reverse > 1)
                throw new InvalidDataException($"{who}: rotor needs diameter 0..30 m, power > 0, tip 0..300 m/s, cyclic 0..15 degrees, reverse 0..1");
        }
        if (Get(e, D + "turbine") is { ValueKind: JsonValueKind.Object } tu)
        {
            any = true; p.Turbine = new TurbineDef { Power = Num(tu, "power"), Efficiency = Num(tu, "efficiency", .3), Fuel = Str(tu, "fuel", "liquid_methane") };
            if (p.Turbine.Power <= 0 || p.Turbine.Efficiency <= 0 || p.Turbine.Efficiency > .6 || !Propellants.Known(p.Turbine.Fuel) || Propellants.Lhv(p.Turbine.Fuel) <= 0)
                throw new InvalidDataException($"{who}: turbine needs power > 0, efficiency 0..0.6 and a fuel that burns (liquid_methane, liquid_hydrogen)");
        }
        if (Get(e, D + "reaction_wheel") is { ValueKind: JsonValueKind.Object } rw)
        {
            any = true; p.WheelTorque = Num(rw, "torque"); p.WheelPower = Num(rw, "power");
            if (p.WheelTorque <= 0) throw new InvalidDataException($"{who}: reaction_wheel needs torque > 0");
        }
        if (Get(e, D + "coupler") is { ValueKind: JsonValueKind.Object } cp)
        {
            any = p.Coupler = true; p.CouplerStrength = Num(cp, "strength") * 1000;
            if (p.CouplerStrength <= 0) throw new InvalidDataException($"{who}: coupler needs strength > 0 (kN)");
        }
        if (Get(e, D + "pivot") is { ValueKind: JsonValueKind.Object }) any = p.Pivot = true;
        if (Get(e, D + "catapult") is { ValueKind: JsonValueKind.Object } ca)
        {
            any = true; p.Catapult = new CatapultDef { Force = Num(ca, "force", 150) * 1000, Capacity = Num(ca, "capacity", 40), Power = Num(ca, "power", 20) };
            if (p.Catapult.Force <= 0 || p.Catapult.Capacity <= 0 || p.Catapult.Power <= 0) throw new InvalidDataException($"{who}: catapult needs force (kN), capacity (E) and power (E/s) over 0");
        }
        if (Get(e, D + "hook") is { ValueKind: JsonValueKind.Object } hk)
        {
            any = true; p.Hook = new HookDef { Reach = Num(hk, "reach", 1.2), RunOut = Num(hk, "run_out", 60), MaxG = Num(hk, "max_g", 4) };
            if (p.Hook.Reach <= 0 || p.Hook.RunOut <= 0 || p.Hook.MaxG <= 0) throw new InvalidDataException($"{who}: hook needs reach, run_out and max_g over 0");
        }
        if (Get(e, D + "landing_leg") is { ValueKind: JsonValueKind.Object } lg)
        {
            any = true; p.Leg = new LandingLegBehavior.Kind((int)Num(lg, "length", LandingLegBehavior.Length), (int)Num(lg, "reach", LandingLegBehavior.Reach), (int)Num(lg, "wide")); if (p.Leg.Value.Length < 1 || p.Leg.Value.Reach < 0 || p.Leg.Value.Wide < 0) throw new InvalidDataException($"{who}: landing_leg needs length 1 or more, reach and wide 0 or more (m)");
        }
        if (Get(e, D + "parachute") is { ValueKind: JsonValueKind.Object } pc)
        {
            any = true; p.Parachute = new ParachuteDef { Diameter = Num(pc, "diameter", 31), Cd = Num(pc, "cd", 1.5), Bears = Num(pc, "bears", 24) * 1000, Strength = Num(pc, "strength", 4000) * 1000, Fill = Num(pc, "fill", 8), Melts = Num(pc, "melts", 530) };
            if (p.Parachute.Diameter <= 0 || p.Parachute.Cd <= 0 || p.Parachute.Bears <= 0 || p.Parachute.Strength <= 0 || p.Parachute.Fill <= 0) throw new InvalidDataException($"{who}: parachute needs diameter (m), cd, bears (kPa), strength (kN) and fill (widths) over 0");
            if (Get(pc, "canopy") is { ValueKind: JsonValueKind.Array } cn) p.Parachute.Canopy = cn.EnumerateArray().Select(q => q.GetString()).ToArray();
        }
        if (Get(e, D + "ballast") is { ValueKind: JsonValueKind.Object } bl)
        {
            any = true; p.Ballast = new BallastDef { Volume = Num(bl, "volume", .9), Rate = Num(bl, "rate", .1), Power = Num(bl, "power", 4) };
            if (p.Ballast.Volume <= 0 || p.Ballast.Volume > 1 || p.Ballast.Rate <= 0 || p.Ballast.Power <= 0) throw new InvalidDataException($"{who}: ballast needs volume 0..1 m^3, rate > 0, power > 0");
        }
        if (Get(e, D + "balloon") is { ValueKind: JsonValueKind.Object } bn) { any = true; p.Balloon = new BalloonDef { PumpKw = Num(bn, "pump_kw", 100), HeatKw = Num(bn, "heat_kw", 400), BurnerKw = Num(bn, "burner_kw", 4000) }; }
        if (Array.IndexOf(tags, "launch_pad") >= 0) { any = p.LaunchPad = true; }
        return any ? p : null;
    }
}

/// <summary>Rocket propellants: density in kg/m^3 of the liquid as it is stored.</summary>
public static class Propellants
{
    static readonly Dictionary<string, double> Rho = new()
    {
        ["liquid_hydrogen"] = 70.85, // at 20 K, 1 bar
        ["liquid_oxygen"] = 1141,    // at 90 K, 1 bar
        ["liquid_methane"] = 422.6,  // at 111 K, 1 bar: a sixth of liquid hydrogen's volume for its mass
        ["liquid_argon"] = 1395,     // at 87 K, 1 bar: an ion engine's propellant (the air separator's argon)
    };
    public static bool Known(string name) => name != null && Rho.ContainsKey(name);
    /// <summary>The heat it gives burning in oxygen (J/kg, its lower heating value; 0: it doesn't burn).</summary>
    public static double Lhv(string name) => name switch { "liquid_methane" => 50.0e6, "liquid_hydrogen" => 120.0e6, _ => 0 };
    public static double Density(string name) => name != null && Rho.TryGetValue(name, out double d) ? d : 0;
    public static IEnumerable<string> All => Rho.Keys;
}
