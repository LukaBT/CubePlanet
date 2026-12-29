using System.Text.Json.Nodes;

namespace CubePlanet;

/// <summary>
/// The landing autopilot (VESSELS.md section 28): P seated in a pod, in orbit or falling: flies the vessel down onto its home launch pad
/// (the pad the last launch left from) tail first, with nothing but a pilot's controls (throttle, steering, RCS). It works against the
/// ground, where the pad is a fixed point (where the planet turns: <see cref="Turning"/>). The program:
/// <list type="number">
/// <item>Separate: just undocked (another vessel within <see cref="Separation.Clear"/> m), RCS away from it.</item>
/// <item>Deorbit: tail first (its engines along its velocity), it waits until a retrograde burn of <see cref="DeorbitDv"/> would bring it
/// down on the pad (<see cref="Impact"/>: a point mass with the planet's gravity and the air's drag on the vessel's tail-first drag area),
/// then burns the change that does (solved for its along-track and cross-track parts).</item>
/// <item>Coast: tail first; above the air, and again high in it, the predicted touchdown is corrected with a small burn.</item>
/// <item>Descent: tail first through the air until its stopping distance at <see cref="BurnShare"/> of its thrust is its height over
/// the pad.</item>
/// <item>Landing burn: the push steered so its fall follows a speed profile that ends at <see cref="TouchSpeed"/> m/s on the pad, its
/// drift toward the pad closed meanwhile; engines off on touching down.</item>
/// </list>
/// </summary>
public static class LandingAutopilot
{
    public const int Separate = 0, Deorbit = 1, DeorbitBurn = 2, Coast = 3, Descent = 4, LandingBurn = 5, Landed = 6, Failed = 7;
    static readonly string[] names = { "SEPARATING", "WAITING FOR THE DEORBIT POINT", "DEORBIT BURN", "COASTING DOWN", "FALLING TAIL FIRST", "LANDING BURN", "LANDED", "FAILED" };
    /// <summary>One vessel's landing: all this autopilot knows about it. The player's own (what <see cref="V"/>, <see cref="Phase"/> and the rest say from outside), and one for each booster flying home (<see cref="BoosterReturn"/>):
    /// the same program flies them all, one after the other each tick (<see cref="cur"/>: the one it is at).</summary>
    public sealed class Flight
    {
        public Vessel V, Ship; public int Phase, corrections; public double Clock, PhaseClock; public string State = ""; public readonly List<string> Log = new(); public V3 PadTop, PadUp; internal bool picked;
        // (lastK, dragK, dragW: the drag it really meets over what the tail-first drag area gives, learnt as it falls through the air; the predictions use it)
        internal V3 shipPad, padVel, burnDir, dvLeft, lastVel, fallVel; internal double padLead, burnBias, missAt, nextSolve, bottomY, still, lastK, dragK = 1, dragW, kPrior = 1, kLo, wLo, kHi, wHi, kHeld = 1, dbgAt, burnIn = -1, siteAt, leadAt, levelAt, openAt, holdN, holdVac, holdFlow, burnHad, burnPlan, burnBest;
        internal (double a, double b) plan; internal Separation away; internal List<(VesselPart.ParachuteDef d, double g, bool open)> chutes = new(); internal bool holding, footDown;
        /// <summary>A booster flying home (null: a ship).</summary>
        public BoosterReturn.Trip Trip;
    }
    static readonly Flight mine = new(); static Flight cur = mine;
    /// <summary>f with that flight as the one it is about.</summary>
    internal static T With<T>(Flight of, Func<T> f) { var was = cur; cur = of; try { return f(); } finally { cur = was; } }
    /// <summary>Does it fly this vessel (the player's, or a booster on its way home)?</summary>
    public static bool Flies(Vessel v) => mine.V == v || BoosterReturn.Flies(v);
    public static ref Vessel V => ref cur.V; public static ref int Phase => ref cur.Phase; public static ref double Clock => ref cur.Clock; public static ref double PhaseClock => ref cur.PhaseClock; public static ref string State => ref cur.State; public static List<string> Log => cur.Log;
    static ref bool picked => ref cur.picked; static ref V3 shipPad => ref cur.shipPad; static ref V3 padVel => ref cur.padVel; static ref double padLead => ref cur.padLead; static ref V3 burnDir => ref cur.burnDir; static ref V3 dvLeft => ref cur.dvLeft; static ref V3 lastVel => ref cur.lastVel; static ref V3 fallVel => ref cur.fallVel;
    static ref double burnBias => ref cur.burnBias; static ref double missAt => ref cur.missAt; static ref double nextSolve => ref cur.nextSolve; static ref double bottomY => ref cur.bottomY; static ref double still => ref cur.still; static ref int corrections => ref cur.corrections; static ref (double a, double b) plan => ref cur.plan; static ref Separation away => ref cur.away;
    static ref double lastK => ref cur.lastK; static ref double dragK => ref cur.dragK; static ref double dragW => ref cur.dragW; static ref double kPrior => ref cur.kPrior; static ref double kLo => ref cur.kLo; static ref double wLo => ref cur.wLo; static ref double kHi => ref cur.kHi; static ref double wHi => ref cur.wHi; static ref double kHeld => ref cur.kHeld;
    static ref double dbgAt => ref cur.dbgAt; static ref double burnIn => ref cur.burnIn; static ref double siteAt => ref cur.siteAt; static ref double leadAt => ref cur.leadAt; static ref double levelAt => ref cur.levelAt; static ref double openAt => ref cur.openAt; static ref double holdN => ref cur.holdN; static ref double holdVac => ref cur.holdVac; static ref double holdFlow => ref cur.holdFlow;
    static ref double burnHad => ref cur.burnHad; static ref double burnPlan => ref cur.burnPlan; static ref double burnBest => ref cur.burnBest;
    static ref bool holding => ref cur.holding; static ref bool footDown => ref cur.footDown; static ref List<(VesselPart.ParachuteDef d, double g, bool open)> chutes => ref cur.chutes;
    /// <summary>The retrograde burn it plans to drop out of orbit with (m/s); the share of the thrust the landing burn plans on (the rest
    /// steers); the speed it touches down at (m/s).</summary>
    public static double DeorbitDv = 180; public const double GiveUp = 2000, IgniteShare = .85, BurnShare = .7, TouchSpeed = 1.5;
    // the last metres (below Straight, m): straight down, a drift braked (Still0, 1/s) and drawn to the middle only gently (Pull0, 1/s^2), its fall brought to what it should be in Lag0 (s)
    /// <summary>The landing burn is lit this high at the latest (m).</summary>
    internal const double LitBy = 300;
    const double Straight = 12, Still0 = .5, Pull0 = .05, Lag0 = .8, Touch = .35;
    /// <summary>The push (m/s^2) that brings it to rest over the middle, so far beside it and drifting so.</summary>
    internal static V3 Over(V3 off, V3 drift) => off * -.12 - drift * .75;
    /// <summary>How hard its thrusters push it sideways at least, whichever way (m/s^2), a fifth kept back; 0: too weak to land by.</summary>
    internal static double SidePush(Vessel v) { double f = Math.Min(Math.Min(Thrusters.Force(v, new V3(1, 0, 0)), Thrusters.Force(v, new V3(-1, 0, 0))), Math.Min(Thrusters.Force(v, new V3(0, 0, 1)), Thrusters.Force(v, new V3(0, 0, -1)))) / v.Mass; return f > .15 ? f * .8 : 0; }
    /// <summary>How far beside the middle it will stand, coming down so from this height: its legs are made for the ground there, not in the middle
    /// (made for the middle, on ground with steps, a foot 2 m beside it stood on the next step and the ship 8 degrees over).</summary>
    static V3 Settles(V3 off, V3 drift, double height, double fall, double tall, double g, double side = 0)
    {   // (side: how hard strong thrusters push it over its place, upright, m/s^2)
        if (side > 0) { const double t0 = .05; for (int i = 0; i < 1200 && height > Touch; i++) { V3 a = Over(off, drift); if (a.Len > side) a = a * (side / a.Len); drift += a * t0; off += drift * t0; fall += (TouchSpeed + height * .15 - fall) / Lag0 * t0; height -= Math.Max(.2, fall) * t0; } return off; }
        // (off: of its centre of mass. Its feet, tall under it, run ahead of that as it leans back against its drift, and the pull to the middle goes by them)
        const double dt = .05; for (int i = 0; i < 1200 && height > Touch; i++) { V3 feet = off + drift * (tall * Still0 / g); drift += (drift * -Still0 - feet * (feet.Len < 30 ? Pull0 : 0)) * dt; off += drift * dt; fall += (TouchSpeed + height * .15 - fall) / Lag0 * dt; height -= Math.Max(.2, fall) * dt; } return off;
    }
    /// <summary>Where it lands: the middle of the top there (world) and its up; the home pad, where P takes it.</summary>
    public static ref V3 PadTop => ref cur.PadTop; public static ref V3 PadUp => ref cur.PadUp; public static V3 Home; public static bool HasPad;
    public static void SetPad(V3 top) { Home = top; HasPad = true; At(top); HomeShip = Carriers.ShipUnder(top, out HomeOnShip); }
    // ---------- a pad on a moving vessel (a ship's deck: VESSELS.md section 56) ----------
    /// <summary>The vessel the home pad is on (null: the ground) and the pad's middle top in its grid: P takes it back there, wherever it has
    /// sailed. Saved with the world.</summary>
    public static Vessel HomeShip; public static V3 HomeOnShip;
    /// <summary>The vessel it is landing on (null: a place on the ground) and the pad's middle top in its grid. While it falls it aims where
    /// the pad will be when it gets there (the vessel's velocity over the time left); in the landing burn it flies in the pad's frame
    /// (its velocity against the pad's, the pad's top where it is now), and touches down at the touchdown speed against the deck.</summary>
    public static ref Vessel Ship => ref cur.Ship;
    /// <summary>The middle of the top of the launch pad blocks in vessel s (in its grid; the ones nearest its middle, a 9 m square round
    /// the nearest), or null.</summary>
    public static V3? PadOn(Vessel s)
    {
        if (s == null || s.Ring != null) return null;
        if (padCache.TryGetValue(s, out var pc) && pc.Item1 == s.Ver) return pc.Item2;
        var at = FindPad(s); padCache.AddOrUpdate(s, Tuple.Create(s.Ver, at)); return at;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, Tuple<int, V3?>> padCache = new();
    static V3? FindPad(Vessel s)
    {
        int pad = GameAssets.BlockReg.Id("launch_pad"); if (pad <= 0) return null; var cells = new List<(int x, int y, int z)>();
        for (int x = s.MinX; x <= s.MaxX; x++) for (int y = s.MinY; y <= s.MaxY; y++) for (int z = s.MinZ; z <= s.MaxZ; z++) if (s.Get(x, y, z) == pad && s.Get(x, y + 1, z) == 0) cells.Add((x, y, z));
        if (cells.Count == 0) return null; V3 c0 = s.CoM; var n = cells.OrderBy(c => (new V3(c.x + .5, c.y + .5, c.z + .5) - c0).Len2).First();
        var g = cells.Where(c => Math.Abs(c.x - n.x) <= 4 && Math.Abs(c.z - n.z) <= 4 && c.y == n.y).ToList();
        return new V3(g.Average(c => c.x + .5), n.y + 1, g.Average(c => c.z + .5));
    }
    /// <summary>Lands on vessel ship's pad (<see cref="PadOn"/>) from where it is.</summary>
    public static bool StartOnShip(Vessel v, Vessel ship, out string why) { string w = null; bool ok = Turning.Ground(() => OnShip(v, ship, out w)); why = w; return ok; }
    static bool OnShip(Vessel v, Vessel ship, out string why)
    {
        if (PadOn(ship) is not { } pl) { why = $"{ship.Name} has no launch pad on top"; return false; }
        At(ship.ToWorld(pl)); picked = true; if (!Begin(v, out why)) return false; Follow(ship, pl); return true;
    }
    /// <summary>Running already (onto where the vessel's pad was when it was picked): follows the vessel's pad from now on.</summary>
    public static void Follow(Vessel ship, V3? padLocal = null)
    {
        if (ship == null || (padLocal ?? PadOn(ship)) is not { } pl) return; Ship = ship; shipPad = pl; padLead = 0; ShipPad(); Note($"onto {ship.Name}'s pad, going {padVel.Len:0.0} m/s");
    }
    /// <summary>The ship's pad now: PadTop where it will be in padLead s (now, in the landing burn), padVel its velocity.</summary>
    static void ShipPad()
    {
        V3 top = Ship.ToWorld(shipPad); padVel = Ship.Asleep ? new V3() : Vessels.PointVel(Ship, top);
        At(top + padVel * padLead);
    }
    static void At(V3 top) { PadTop = top; PadUp = M.Nrm(top); }
    /// <summary>Is it landing somewhere picked (not on its home pad)?</summary>
    public static bool OnSite => V != null && picked;
    public static JsonArray SavePad() => !HasPad ? null : HomeShip != null && Vessels.All.Contains(HomeShip) ? new JsonArray(Home.X, Home.Y, Home.Z, HomeShip.Id, HomeOnShip.X, HomeOnShip.Y, HomeOnShip.Z) : new JsonArray(Home.X, Home.Y, Home.Z);
    public static void LoadPad(JsonNode n)
    {
        HasPad = false; HomeShip = null; if (n is not JsonArray a || a.Count < 3) return;
        Home = new V3((double)a[0], (double)a[1], (double)a[2]); HasPad = true; At(Home);
        if (a.Count == 7 && Vessels.ById((int)a[3]) is { } s) { HomeShip = s; HomeOnShip = new V3((double)a[4], (double)a[5], (double)a[6]); } // (a ship's: where it is on the ship)
    }
    /// <summary>The world's named landing pads (a demo builds them round the planet): the LANDING page lists them, each picked as built (the
    /// middle of its top), not looked for a flat place round it. Saved with the world.</summary>
    public static readonly List<(string Name, V3 Top)> Pads = new();
    public static JsonArray SavePads() => Pads.Count == 0 ? null : new JsonArray(Pads.Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["top"] = new JsonArray(p.Top.X, p.Top.Y, p.Top.Z) }).ToArray());
    public static void LoadPads(JsonNode n) { Pads.Clear(); if (n is JsonArray a) foreach (var o in a.OfType<JsonObject>()) if (o["top"] is JsonArray t && t.Count == 3) Pads.Add(((string)o["name"] ?? "PAD", new V3((double)t[0], (double)t[1], (double)t[2]))); }

    static double Mu => VesselPhysics.RailMu;
    /// <summary>The air's density at radius r, as the physics sees it (tests set it).</summary>
    static double Rho(double r) => VesselPhysics.DensityOverride ?? Atmosphere.Outside(r).Density;
    /// <summary>The drag factor at dynamic pressure q (Pa): the drag it really meets over its tail's. Low (under Q0) its wheels hold it
    /// within a degree or so of its tail; high (over Q1) the air turns it several degrees off and its long sides add their drag (the
    /// Starship's ship: 1.1 and 1.5). Each level starts there and is measured as it falls; in between they blend.</summary>
    static double K(double q)
    {
        double lo = wLo > .3 ? kLo / wLo : kPrior;
        if (holdN > 0) return q > QHold ? wHi > .3 ? kHi / wHi : kHeld : lo; // (held on its engines it stays tail first: another drag from there, learnt apart)
        double hi = wHi > .3 ? kHi / wHi : Math.Max(lo, kPrior) + .4;
        double f = Math.Clamp((q - Q0) / (Q1 - Q0), 0, 1); return lo + (hi - lo) * f * f * (3 - 2 * f);
    }
    const double Q0 = 25000, Q1 = 40000;
    /// <summary>How far past the pad the burns above the air aim (m): the corrections in the air can only brake (it falls tail first),
    /// so each aims a little long and the next takes it back.</summary>
    public static double Overshoot = 1500;
    /// <summary>Under this much left of a burn (m/s) it keeps its direction.</summary>
    const double Settle = 2;
    /// <summary>How far to the side of its way a burn in the air may point (the tangent: 3 degrees).</summary>
    const double AirLean = .05;
    /// <summary>The same with parachutes aboard: farther, for under them it can't fly far on its engines, while a touchdown past the place is brought back by opening them sooner.</summary>
    static double Long => cur.Trip != null ? BoosterReturn.Past : chutes.Count > 0 ? Overshoot * 5 / 3 : Overshoot;
    public static bool Debug = Environment.GetEnvironmentVariable("CP_LAND_DEBUG") == "1";
    /// <summary>The longest game-time step it may be ticked with: a second while it waits or coasts above the air, 0.1 s otherwise.</summary>
    public static double MaxDt => Math.Min(MaxDtNow, BoosterReturn.MaxDt);
    internal static double MaxDtNow => V == null ? double.PositiveInfinity : Phase == Deorbit && burnIn > TurnLead + 2 ? Math.Clamp((burnIn - TurnLead) / 2, 1, 60) : Phase is Deorbit or Coast && Height() > LaunchAutopilot.AirTop + 2000 ? 1 : .1;
    /// <summary>Waiting for the deorbit point, it coasts (no steering: on rails, time warp at no cost) till this long before the burn,
    /// then turns to it. Before, it held its attitude all the way round: half an hour of short steps.</summary>
    public const double TurnLead = 120;

    /// <summary>P in a pod: starts it (why: what it does, or why it can't).</summary>
    public static bool Start(Vessel v, out string why) { string w = null; bool ok = Turning.Ground(() => StartNow(v, out w)); why = w; return ok; }
    static bool StartNow(Vessel v, out string why)
    {
        if (World.Rock) return MoonPilot.TouchDown(v, out why); if (!HasPad) { why = "no home pad: it lands on the pad the last launch left from"; return false; }
        if (HomeShip != null)
        {
            if (!Vessels.All.Contains(HomeShip)) { why = $"its home pad was on {HomeShip.Name}, which is gone"; return false; }
            At(HomeShip.ToWorld(HomeOnShip)); picked = false; if (!Begin(v, out why)) return false; Follow(HomeShip, HomeOnShip); why = $"Landing autopilot: down onto {HomeShip.Name}'s pad (time warp: . and , ; P: off)"; return true;
        }
        if (!v.Asleep && VesselPhysics.Clear(v))
        {   // the pad has gone on round with the ground since the launch: its orbit first brought over where the pad will be
            var spot = LandingSite.AtPad(Home, "THE LAUNCH PAD"); var say = LandingSite.Look(v, spot, LaunchAutopilot.DvLeft(v, true)); if (!say.Ok) { why = "it can't get to the launch pad: " + say.Why.ToLowerInvariant(); return false; }
            bool wait = say.Goal.Hold > 0, ok = OrbitAutopilot.Start(v, say.Goal, out why, Home); if (ok && !wait) why = $"Landing autopilot: down onto the launch pad, {say.Dv:0} m/s (time warp: . and ,)"; return ok;
        }
        At(Home); picked = false; return Begin(v, out why);
    }
    /// <summary>The same onto any place (the top of the ground there, world).</summary>
    public static bool StartAt(Vessel v, V3 top, out string why) { string w = null; bool ok = Turning.Ground(() => { At(top); picked = !HasPad || (top - Home).Len > 1; return Begin(v, out w); }); why = w; return ok; }
    static bool Begin(Vessel v, out string why)
    {
        why = null; if (World.Rock) return MoonPilot.TouchDown(v, out why); if (World.Void) { why = "there is no ground here"; return false; } if (AirlessPilot.Here) return AirlessPilot.Land(v, PadTop, out why); // (no air to slow it down)
        var inf = VesselPhysics.Get(v);
        if (inf.Main.Count == 0) { why = "this vessel has no engines"; return false; }
        if (v.Asleep) { why = "it stands on the ground already"; return false; } // (on the pad it lit the booster's engines)
        if (Carriers.ShipUnder(v.ToWorld(new V3(v.CoM.X, v.SMinY, v.CoM.Z)), out _) is { } deck && deck != v && (v.Vel - Vessels.PointVel(deck, v.ToWorld(v.CoM))).Len < 1)
        { why = $"it stands on {deck.Name} already"; return false; } // (carried on a ship's deck it is awake: it tried to fly away from it, unlit, for ever)
        if (inf.FuelPorts.Count > 0) TankPortBehavior.Lumps(v, inf.FuelPorts.Select(p => (p.x, p.y, p.z))); // (its tanks' liquid weighed now: just loaded, it isn't till its first burn)
        DockAutopilot.Yield(v); if (LaunchAutopilot.V == v) LaunchAutopilot.Abort(); if (OrbitAutopilot.V == v) OrbitAutopilot.Abort();
        Fresh(v); double h = Height(); bool orbit = OrbitLow() > LaunchAutopilot.AirTop; away = Separation.For(v);
        if (!orbit) while (corrections < Heights.Length && h < Heights[corrections] * LaunchAutopilot.AirScale) corrections++; // (begun half way down: the corrections made higher up are past. It began with the first, and burnt on at an eighth of its thrust into the ground)
        Go(away != null ? Separate : orbit ? Deorbit : h > 3000 ? Coast : Descent);
        Note($"to the pad {Ground(v.ToWorld(v.CoM)) / 1000:0.0} km away round the planet, {h / 1000:0.0} km up; {LaunchAutopilot.DvLeft(v):0} m/s in its tanks, {Mass.Text(v.Mass)}");
        v.Sas = true; v.HoldSpin = false; why = $"Landing autopilot: down onto {(picked ? "the place picked" : "the launch pad")} (time warp: . and , ; P: off)"; return true;
    }
    /// <summary>A booster's flight begun, onto that place: burning back first (<see cref="BoosterReturn"/>), then <see cref="ComeDown"/>.</summary>
    internal static void Take(Vessel v, V3 top) { At(top); picked = true; Fresh(v); }
    internal static void ComeDown(Vessel v) { SetHold(v, false); fallVel = v.Vel; Go(Height() > 3000 ? Coast : Descent); }
    /// <summary>All it knows of a flight as at its start.</summary>
    static void Fresh(Vessel v)
    {
        V = v; Ship = null; padVel = new V3(); Clock = 0; Log.Clear(); corrections = 0; nextSolve = 0; siteAt = 0; burnIn = -1; openAt = 0; plan = (DeorbitDv, 0); away = null; kPrior = dragK = PriorK(v, FreeLean); kHeld = PriorK(v, HeldLean); dragW = 0; kLo = wLo = kHi = wHi = 0; holding = false; SetHold(v, SeaThrust(v) >= v.Mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM)) * 2); still = 0; fallVel = v.Vel;
        bottomY = v.SMinY; chutes = Useful(v); if (chutes.Count == 0 && Parachutes.Left(v).Count > 0) Note($"its parachutes stay packed: here it falls no faster than {Settled(v, CdaTail(v)):0} m/s without them"); else if (chutes.Count > 0) Note($"{chutes.Count} parachutes: it opens them on the way down, each once it is slow enough for it");
    }
    /// <summary>The vacuum engines it put out for a landing burn: lit again for whoever takes over (switched off half way down, a Starship was left with half its engines).</summary>
    static readonly List<(int id, long key)> putOut = new();
    static void GiveBack(Vessel v) { foreach (var e in VesselPhysics.Get(v).Engines) if (putOut.Contains((v.Id, e.Key))) { v.Engines.Add(e.Key); e.Out = false; } putOut.RemoveAll(p => p.id == v.Id); }
    public static void Abort() { if (V != null) { GiveBack(V); Quiet(V); } V = null; Ship = null; State = ""; }
    static void Go(int p) { Phase = p; PhaseClock = Clock; Note(names[p]); }
    internal static void Note(string s) { Log.Add($"{Clock,7:0.0} s  {s}"); if (Program.PlayLaunch != null) Console.WriteLine("LANDING " + Log[^1]); }
    static void Quiet(Vessel v) { v.Throttle = 0; v.Trans = new V3(); v.Pitch = v.Yaw = v.Roll = 0; v.RcsTurn = new V3(); }
    internal static void Fail(string why) { Note("FAILED: " + why); Phase = Failed; if (V != null) Quiet(V); V = null; State = "FAILED: " + why; }

    // ---------- where things are ----------
    /// <summary>The lowest point of the vessel's straight cells along its axis (its engines' ends), world.</summary>
    static V3 Bottom(Vessel v) => v.ToWorld(new V3(v.CoM.X, bottomY, v.CoM.Z));
    /// <summary>Height of its bottom over the pad's top (along the pad's up near the pad, the radius past the pad's elsewhere).</summary>
    static readonly bool BurnDbg = Environment.GetEnvironmentVariable("CP_LAND_DBG") != null; static int dbgN;
    static double Height() { if (V == null) return 0; V3 b = Bottom(V); return b.Len - PadTop.Len; }
    /// <summary>Distance round the planet from a point to the pad (m, along the pad's sphere).</summary>
    static double Ground(V3 p) => Math.Acos(Math.Clamp(M.Dot(M.Nrm(p), PadUp), -1, 1)) * PadTop.Len;
    /// <summary>Height of the lowest point of its path (m; a hyperbola's too: falling fast onto a small planet is no orbit).</summary>
    static double OrbitLow()
    {
        if (Mu <= 0) return double.NegativeInfinity;
        V3 r = V.ToWorld(V.CoM), vv = Turning.Seen(r, V.Vel); double rl = r.Len, en = vv.Len2 / 2 - Mu / rl; V3 hv = M.Cross(r, vv);
        double e = (M.Cross(vv, hv) / Mu - r / rl).Len, p = hv.Len2 / Mu; return p / (1 + e) - R;
    }
    static double CdaTail(Vessel v) => Math.Max(1, VesselPhysics.Get(v).CdA[3]);
    /// <summary>How far off its tail its wheels leave it in the thin air, and its engines in the thick air (degrees; measured on the Starship's ship).</summary>
    const double FreeLean = 1.8, HeldLean = .3;
    /// <summary>The drag it expects before it has met any air: its tail's, and its long sides' this many degrees off it.</summary>
    static double PriorK(Vessel v, double lean)
    {
        var c = VesselPhysics.Get(v).CdA; double side = Math.Max(Math.Max(c[0], c[1]), Math.Max(c[4], c[5]));
        return 1 + Math.Sin(lean * Math.PI / 180) * side / Math.Max(1, c[3]);
    }

    /// <summary>The parachutes the ship still has: it opens them as it falls, each once it bears the speed, and lands on its engines from the speed they leave.
    /// The predictions count them from this high over the sea's level down (m): on the way down about where it means to open them, in the descent from where it is.</summary>
    static double ChutesUnder => Phase is Descent or LandingBurn && V != null ? double.PositiveInfinity : 8000 * LaunchAutopilot.AirScale;
    /// <summary>What they have to save of its fall to be used (m/s): under them a ship can hardly fly to its place. In Titan's thick air a Starship falls at 45 m/s without them.</summary>
    const double WorthIt = 60;
    /// <summary>The parachutes it counts on: those it has, if they are open already or save it enough.</summary>
    static List<(VesselPart.ParachuteDef d, double g, bool open)> Useful(Vessel v)
    {
        var l = Parachutes.Left(v); if (l.Count == 0 || l.Any(c => c.open)) return l; double cda = CdaTail(v), with = cda + l.Sum(c => c.d.CdA);
        return Settled(v, cda) - Settled(v, with) > WorthIt ? l : new();
    }
    /// <summary>The speed a vessel falls at near the ground with this drag area (m/s).</summary>
    static double Settled(Vessel v, double area) => Math.Sqrt(2 * v.Mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM)) / (Math.Max(1e-6, VesselPhysics.SurfaceDensity) * area));
    /// <summary>When to open them is what steers it: a ship under parachutes hardly flies on, so opened later it comes down farther on. Opened when doing so now puts
    /// the touchdown on the place (or past it); at the latest when less height would leave it faster than they can make it.</summary>
    static void OpenChutes(Vessel v, V3 com, V3 vel, double m, double cda, double hh)
    {
        if (chutes.Count == 0 || Clock < openAt || !Parachutes.AnyReady(v)) return; openAt = Clock + .2;
        var (at, _, hit, w) = ImpactV(com, vel, m, cda); double shortBy = hit ? Miss(at, M.Nrm(M.Cross(com, vel))).along : 0, area = chutes.Sum(c => c.d.CdA) + cda, settled = Settled(v, area);
        if (shortBy > 0 && w.Len < settled * 1.15) { State += $"  PARACHUTES: NOT YET ({shortBy:0} M SHORT)"; return; }
        int n = Parachutes.OpenReady(v); Note($"{n} parachute{(n == 1 ? "" : "s")} opening at {hh:0} m, {vel.Len:0} m/s (the touchdown {Math.Abs(shortBy):0} m {(shortBy > 0 ? "short of" : "past")} the place at {w.Len:0} m/s)");
    }

    // ---------- the touchdown predicted ----------
    /// <summary>The wind there on average, in the frame the landing is worked out in.</summary>
    static V3 WindOf(V3 r, double ahead = 0) => !Weather.Any ? default : Turning.FromGround(WeatherWork.Mean(Turning.ToGround(r), ahead));
    /// <param name="wind">The wind there (none given: as it is now).</param>
    static V3 Acc(V3 r, V3 v, double m, double cda, V3? wind = null)
    {
        V3 fall = VesselPhysics.FallAt(r, v); v -= Turning.GroundVel(r) + (wind ?? WindOf(r)); // (against the air, which goes round with the ground, and the wind in it)
        double rho = Rho(r.Len), q = .5 * rho * v.Len2, s = v.Len; if (chutes.Count > 0 && s > 1e-3 && r.Len - R < ChutesUnder) fall -= v * (Parachutes.PullOf(chutes, m, rho, s) / (m * s));
        return fall - v * (.5 * rho * s * cda * K(q) / m) - (q > QHold && s > 1 ? v * (HoldN(r.Len) / (m * s)) : new V3());
    }
    /// <summary>Through the thick air (dynamic pressure over QHold, Pa) it holds itself tail first on its sea-level engines at HoldThrottle:
    /// their gimbals turn it twenty times harder than its reaction wheels, which the air overpowers there (it trimmed 4 to 7 degrees off
    /// its tail and its drag jumped by a third, where it would come down with it). The predictions count that push (holdN, N).</summary>
    public const double QHold = 12000, HoldThrottle = .08;
    /// <summary>The hold's push at radius r (its engines push harder in thinner air: Isp from sea level to vacuum).</summary>
    static double HoldN(double r) => holdN + (holdVac - holdN) * Math.Clamp(1 - (VesselPhysics.BarOverride ?? Atmosphere.Outside(r).Bar) / Math.Max(VesselPhysics.SurfaceBar, 1e-6), 0, 1);
    /// <summary>Where a point mass from (r, v) of mass m and drag area cda (tail first) reaches the pad's radius, and when; hit false when it
    /// doesn't within a few hours (still in orbit).</summary>
    public static (V3 at, double t, bool hit) Impact(V3 r, V3 v, double m, double cda) { var (a, t, h, _) = ImpactV(r, v, m, cda); return (a, t, h); }
    /// <summary>How fast a vessel falls when it gets near the ground without burning, from an orbit this high (m): its tail first through the air.</summary>
    internal static double FallSpeed(Vessel of, V3 top, double m, double cda, double height)
    {
        var had = chutes; chutes = Useful(of); V3 keep = PadTop; PadTop = M.Nrm(top) * (top.Len + 2500); V3 r = M.Nrm(top) * (R + height), v = M.Nrm(M.Cross(new V3(.3, .8, .5), r)) * (Math.Sqrt(Mu / r.Len) - DeorbitDv); var (_, _, hit, w) = ImpactV(r, v, m, cda); PadTop = keep; chutes = had; return hit ? w.Len : 0;
    }
    /// <summary>How long it falls to a place after leaving an orbit this high (s), and how far round the planet it gets meanwhile (rad).</summary>
    internal static (double time, double angle) FallFrom(Vessel of, V3 top, double m, double cda, double height)
    {
        var had = chutes; chutes = Useful(of); V3 keep = PadTop; PadTop = top; V3 r = M.Nrm(top) * (R + height), v = M.Nrm(M.Cross(new V3(.3, .8, .5), r)) * (Math.Sqrt(Mu / r.Len) - DeorbitDv); var (at, t, _, _) = ImpactV(r, v, m, cda); PadTop = keep; chutes = had; return (t, Math.Acos(Math.Clamp(M.Dot(M.Nrm(at), M.Nrm(r)), -1, 1)));
    }
    /// <summary>How long the last way predicted was through air so thick that it holds itself on its engines (s).</summary>
    internal static double HeldFor;
    /// <summary><see cref="Impact"/> with the velocity there.</summary>
    public static (V3 at, double t, bool hit, V3 vel) ImpactV(V3 r, V3 v, double m, double cda)
    {
        double rPad = PadTop.Len, t = 0, top = R + LaunchAutopilot.AirTop, least = m * .3; HeldFor = 0;
        for (int i = 0; i < 40000 && t < 12000; i++)
        {
            double rl = r.Len, h = rl - rPad; if (h <= 0) return (r, t, true, v);
            double dt = rl > top + 5000 ? Math.Clamp((rl - top) / Math.Max(1, -M.Dot(v, r) / rl) * .2, 1, 10) : Math.Clamp(h / Math.Max(1, v.Len) * .05, .02, 1);
            V3 blows = rl < top ? WindOf(r, t) : default, a1 = Acc(r, v, m, cda, blows), rm = r + v * (dt / 2), vm = v + a1 * (dt / 2), a2 = Acc(rm, vm, m, cda, blows);
            V3 rn = r + vm * dt, vn = v + a2 * dt;
            if (rn.Len < rPad) { double f = (rl - rPad) / Math.Max(1e-9, rl - rn.Len); return (r + (rn - r) * f, t + dt * f, true, v + (vn - v) * f); }
            if (rl < top && .5 * Rho(r.Len) * (v - Turning.GroundVel(r) - blows).Len2 > QHold) { HeldFor += dt; if (holdFlow > 0 && m > least) m -= holdFlow * dt; } // (the hold's propellant: the Starship's ship burns 25 t of it on the way down, a tenth of itself, and the air slows it that much more)
            r = rn; v = vn; t += dt;
        }
        return (r, t, false, v);
    }
    /// <summary>The miss of a touchdown point: along the track (positive: short of the pad) and across it (m on the ground).</summary>
    static (double along, double cross) Miss(V3 at, V3 n, double bias = 0)
    {
        V3 a = M.Nrm(at); V3 tr = M.Nrm(M.Cross(n, PadUp)); // (the way the orbit goes, at the pad)
        double ang = LaunchAutopilot.Ahead(a, PadUp, n); // (the pad ahead of the touchdown: positive)
        double cross = M.Dot(a - PadUp, n) * PadTop.Len;
        _ = tr; return (ang * PadTop.Len + bias, cross);
    }
    /// <summary>The velocity change (retrograde part a, along the orbit's normal b, m/s) that puts the touchdown on the pad, by Newton's
    /// method from a guess; its miss (m) after.</summary>
    static (double a, double b, double miss) Solve(V3 r, V3 v, double m, double cda, double a0, double b0, double bias = 0)
    {
        V3 n = M.Nrm(M.Cross(r, v)), back = -M.Nrm(v); double a = a0, b = b0, miss = double.MaxValue;
        (double al, double cr, bool hit) F(double da, double db) { var (at, _, hit) = Impact(r, v + back * da + n * db, m, cda); var (al, cr) = Miss(at, n, bias); return (al, cr, hit); }
        for (int it = 0; it < 8; it++)
        {
            var f0 = F(a, b); if (!f0.hit) { a += 20; continue; }
            miss = Math.Sqrt(f0.al * f0.al + f0.cr * f0.cr); if (miss < 20) break;
            var fa = F(a + 1, b); var fb = F(a, b + 1);
            double j11 = fa.al - f0.al, j21 = fa.cr - f0.cr, j12 = fb.al - f0.al, j22 = fb.cr - f0.cr, det = j11 * j22 - j12 * j21;
            if (Math.Abs(det) < 1e-9) break;
            double da = (-f0.al * j22 + f0.cr * j12) / det, db = (-f0.cr * j11 + f0.al * j21) / det;
            double k = Math.Min(1, 60 / Math.Max(1e-9, Math.Sqrt(da * da + db * db))); a += da * k; b += db * k;
        }
        return (a, b, miss);
    }

    // ---------- each tick ----------
    public static void Step(double dt) { LaunchAutopilot.Thrifty = false; StepNow(dt); BoosterReturn.Step(dt); }
    /// <summary>The heights its corrections are made at, above the air and in it (m, on Earth).</summary>
    static readonly double[] Heights = { 80000, 40000, 25000, 15000 };
    /// <summary>One tick of the flight it is at.</summary>
    internal static void StepNow(double dt)
    {
        if (V == null) return;
        if (!Vessels.All.Contains(V)) { Fail("the vessel is gone"); return; }
        var v = V; Clock += dt; var inf = VesselPhysics.Get(v);
        V3 com = v.ToWorld(v.CoM), vel = v.Vel; double m = v.Mass, cda = CdaTail(v);
        if (Ship != null)
        {   // landing on a vessel: its pad where it will be when it gets there (in the landing burn: where it is)
            if (!Vessels.All.Contains(Ship) || Ship.Count == 0) { Fail($"{Ship.Name} is gone"); return; }
            if (Phase is Descent or LandingBurn) padLead = 0;
            else if (Clock >= leadAt) { leadAt = Clock + 2; var (_, tl, hit) = Impact(com, vel, m, cda); padLead = hit ? tl + 30 : 0; } // (and the landing burn's half minute or so)
            ShipPad();
        }
        double h = Height(); chutes = Useful(v);
        V3 up = M.Nrm(com); double g = VesselPhysics.GravityAt(com).Len;
        State = $"{names[Phase]}  {h / 1000:0.00} KM UP, {vel.Len:0} M/S, {(Ship != null ? Ship.Name.ToUpperInvariant() + "'S PAD" : picked ? "THE PLACE" : "THE PAD")} {Ground(com) / 1000:0.0} KM AWAY";
        {   // the drag learnt: the velocity's change less gravity, over what the model gives, while nothing else pushes (engines and RCS off)
            double rho = Rho(com.Len), model = .5 * rho * vel.Len2 * Math.Max(1, VesselPhysics.Get(v).CdA[3]) / m;
            V3 aNow = (vel - fallVel) * (1 / Math.Max(dt, 1e-6)) - VesselPhysics.FallAt(com, vel) - v.Ey * (v.Throttle * LaunchAutopilot.MaxThrust(v) / m); // (less its engines' push)
            double offTail = Math.Acos(Math.Clamp(M.Dot(v.Ey, -M.Nrm(vel)), -1, 1));
            if (v.Throttle <= HoldThrottle + .01 && Phase != DeorbitBurn && Phase != LandingBurn && !chutes.Any(c => c.open) && v.Trans.Len2 == 0 && model > .05 && dt > 0 && offTail < 10 * Math.PI / 180) // (only near tail first: what the predictions assume)
            {
                double k = Math.Clamp(M.Dot(aNow, -M.Nrm(vel)) / model, .3, 5), w = Math.Min(1, model * dt * .2); lastK = k;
                double q = .5 * rho * vel.Len2; bool high = holdN > 0 ? holding : q > Q1, low = holdN > 0 ? !holding : q < Q0 * .8; double keep = Math.Exp(-dt / 10); // (what it met in the last seconds counts most: the drag grows as it falls)
                if (low) { kLo = kLo * keep + k * w; wLo = wLo * keep + w; } else if (high) { kHi = kHi * keep + k * w; wHi = wHi * keep + w; } dragW += w; dragK = K(q);
            }
            fallVel = vel; if (dragW > 0) State += $"  DRAG X{dragK:0.00}";
        }
        switch (Phase)
        {
            case Separate:
                {
                    if (away == null || away.Step(dt, Note)) { away = null; Go(OrbitLow() > LaunchAutopilot.AirTop ? Deorbit : Coast); return; }
                    State = $"{names[Phase]}  {away.State}"; return;
                }
            case Deorbit:
                {
                    double aimErr = burnIn < 0 || burnIn <= TurnLead + 2 ? LaunchAutopilot.Aim(v, -vel) : 9; if (aimErr == 9) Quiet(v); // (far from the burn: coasting)
                    v.Throttle = 0; v.Trans = new V3();
                    if (Clock < nextSolve) return; nextSolve = Clock + 2;
                    // the touchdown with the planned retrograde burn now: when it has come round to the pad, the burn solved and started
                    var (at, _, hit) = Impact(com, vel - M.Nrm(vel) * DeorbitDv, m, cda);
                    V3 n = M.Nrm(M.Cross(com, vel)); double ahead = hit ? Miss(at, n).along : double.MaxValue;
                    // (ahead is along the ground: up here the way round is longer. Past it: round again)
                    double round = com.Len / PadTop.Len / vel.Len; burnIn = hit && ahead > 0 ? ahead * round : hit && ahead < -30000 ? (2 * Math.PI * PadTop.Len + ahead) * round : -1;
                    State += $"  BURN IN {FlightData.Time(Math.Max(0, burnIn))}";
                    if (!hit || ahead > 0 || ahead < -30000) return; // (just past it: once round)
                    if (aimErr > .1) { State += "  TURNING TO IT"; return; } // (not turned to it yet: it burns once it is, later in this pass, or the next time round)
                    var s = Solve(com, vel, m, cda, DeorbitDv, 0, Long);
                    if (s.miss > 2000 || s.a < 0) { if (Clock - PhaseClock > 7200) Fail($"no deorbit burn found ({s.miss:0} m off)"); return; }
                    plan = (s.a, s.b); dvLeft = -M.Nrm(vel) * s.a + n * s.b; lastVel = vel; nextSolve = Clock + 1; burnBias = Long; burnDir = M.Nrm(dvLeft);
                    Note($"deorbit: {s.a:0.0} m/s back, {s.b:0.0} m/s across, the touchdown {s.miss:0} m from the pad; {LaunchAutopilot.DvLeft(v):0} m/s in its tanks");
                    burnIn = -1; Go(DeorbitBurn); return;
                }
            case DeorbitBurn:
                {
                    // what the engines gave since the last tick taken off what is left; solved again each second from there (the burn takes a
                    // while: a slow turner, and gravity bends its path meanwhile)
                    dvLeft -= vel - lastVel - Acc(com, vel, m, cda) * dt; lastVel = vel; // (not what the air took: the plan counts that. Taken for the engines' work it ended a burn of 41 m/s at 15 km after a second)
                    { V3 n0 = M.Nrm(M.Cross(com, vel)), b0 = -M.Nrm(vel); dvLeft = b0 * M.Dot(dvLeft, b0) + n0 * M.Dot(dvLeft, n0); } // (along the track and across it only)
                    if (Clock >= nextSolve && h > LaunchAutopilot.AirTop) // (in the air it burns what it planned: there the solution moves with the drag it meets)
                    {
                        nextSolve = Clock + 1; V3 n = M.Nrm(M.Cross(com, vel)), back = -M.Nrm(vel);
                        bool air = h < LaunchAutopilot.AirTop;
                        var s = Solve(com, vel, m, cda, M.Dot(dvLeft, back), M.Dot(dvLeft, n), burnBias);
                        if (s.miss < 5000) dvLeft = back * (air ? Math.Max(0, s.a) : s.a) + n * s.b;
                    }
                }
                // (the last 2 m/s along the way it already points: what is left then swings to any side, and turning after it on the engines' gimbals left the ship spinning, sideways into the air)
                V3 dvNow = dvLeft; if (dvLeft.Len > Settle) burnDir = M.Nrm(dvLeft); else dvNow = burnDir * M.Dot(dvLeft, burnDir);
                if (h < LaunchAutopilot.AirTop)
                {   // in the air straight back, leaning to the side by no more than a few degrees (what is left of the way across the landing burn flies): told to burn 30 degrees off its tail the air
                    // held it, and it burnt on the wrong way till its tanks were empty
                    V3 back = -M.Nrm(vel - WindOf(com)); double al = M.Dot(dvLeft, back); V3 side = dvLeft - back * al; double most = Math.Max(0, al) * AirLean; if (side.Len > most) side = side * (most / side.Len); burnDir = back; dvNow = back * al + side;
                }
                bool past = false; if (corrections > 0 && h < LaunchAutopilot.AirTop && Clock >= nextSolve)
                {   // where it comes down as it is now: once that gets worse again it is enough (what it planned at the beginning does not know how the air took it meanwhile: it burnt on, 660 m past its place)
                    nextSolve = Clock + .5; var (now, _, lands) = Impact(com, vel, m, cda); var (al, cr) = Miss(now, M.Nrm(M.Cross(com, vel)), burnBias); double off = lands ? Math.Sqrt(al * al + cr * cr) : double.MaxValue; past = off > burnBest + 40 && burnHad - LaunchAutopilot.DvLeft(v) > burnPlan * .2; burnBest = Math.Min(burnBest, off);
                }
                if (h < LaunchAutopilot.AirTop && M.Dot(vel, up) < -20 && inf.Main.Count > 0 && StopHeight(com, vel, m, cda, LaunchAutopilot.MaxThrust(v) / m * IgniteShare, h) < 300 + vel.Len * 2)
                { Quiet(v); corrections = Heights.Length; Note($"no more time for that: {h / 1000:0.0} km up at {vel.Len:0} m/s"); Go(Descent); SetHold(v, SeaLevelOnly(v)); return; } // (whatever is left of a correction, stopping goes before it)
                if (past || M.Dot(dvLeft, burnDir) < .2 || !LaunchAutopilot.Burn(v, dvNow, .2) || Clock - PhaseClock > (corrections > 0 ? 60 : 600) || corrections > 0 && burnHad - LaunchAutopilot.DvLeft(v) > burnPlan * 1.6 + 25) /* (nor much more than it planned: what gusts take is no work left to do) */ // (done once the way it planned is used up: drag in the air can take it past)
                {
                    Quiet(v); var (at, t, _) = Impact(com, vel, m, cda); var (al, cr) = Miss(at, M.Nrm(M.Cross(com, vel)));
                    Note($"burnt: the touchdown in {t:0} s, {al:0} m short and {cr:0} m across; {LaunchAutopilot.DvLeft(v):0} m/s left"); Go(Coast);
                }
                return;
            case Coast:
                {
                    if (v.Asleep) { Fail("it lies on the ground"); return; }
                    if (h > LaunchAutopilot.AirTop + 2000 && Clock >= nextSolve && OrbitLow() > LaunchAutopilot.AirTop)
                    {   // a burn that left it in orbit (it came round too late to it): the deorbit point again
                        Note("still in orbit: waiting for the deorbit point again"); burnIn = -1; Go(Deorbit); return;
                    }
                    // corrections: above the air and high in it, each a burn to what puts the touchdown on the pad
                    double ks = LaunchAutopilot.AirScale; // (the heights tuned on Earth, as that share of this world's air: in Titan's deep, slow air the last one comes lower)
                    double[] at = { LaunchAutopilot.AirTop + 1000, Heights[1] * ks, Heights[2] * ks, Heights[3] * ks }, aim = { Long, Long * 2 / 3, Long * .4, Long * .25 }; // (each aims a little long: the next brakes)
                    if (corrections < at.Length && h < at[corrections] && Clock >= nextSolve)
                    {
                        nextSolve = Clock + 1;
                        bool air = h < LaunchAutopilot.AirTop; double bias = aim[corrections]; var s = Solve(com, vel, m, cda, 0, 0, bias); corrections++;
                        if (s.miss >= 3000) { Note($"correction {corrections} at {h / 1000:0.0} km: none found ({s.miss / 1000:0.0} km off)"); return; }
                        // (forward it would have to turn right round: at 67 km it did so for 0.9 m/s, met the air nose first and never got its tail down again)
                        if (s.a < 0) { Note($"correction {corrections} at {h / 1000:0.0} km: it would come down {-s.a:0.0} m/s short (no burning forward: the landing burn flies it over)"); return; }
                        if (air && Math.Sqrt(s.a * s.a + s.b * s.b) > 250) { Note($"correction {corrections} at {h / 1000:0.0} km: {s.a:0} m/s is too much in the air"); return; }
                        var (pa0, _, _) = Impact(com, vel, m, cda); var (al0, cr0) = Miss(pa0, M.Nrm(M.Cross(com, vel)), bias);
                        if (Math.Sqrt(al0 * al0 + cr0 * cr0) > 300 && Math.Sqrt(s.a * s.a + s.b * s.b) > .3)
                        {
                            V3 n = M.Nrm(M.Cross(com, vel)); dvLeft = -M.Nrm(vel) * s.a + n * s.b; lastVel = vel; burnBias = bias; burnDir = M.Nrm(dvLeft);
                            Note($"correction {corrections} at {h / 1000:0.0} km: {s.a:0.0} m/s back, {s.b:0.0} m/s across (touchdown {s.miss:0} m off after)"); burnHad = LaunchAutopilot.DvLeft(v); burnPlan = Math.Sqrt(s.a * s.a + s.b * s.b); burnBest = double.MaxValue;
                            plan = (s.a, s.b); Go(DeorbitBurn); return;
                        }
                        Note($"correction {corrections} at {h / 1000:0.0} km: none needed");
                    }
                    if (Debug && Clock >= dbgAt) { dbgAt = Clock + 5; var (pa, pt, _) = Impact(com, vel, m, cda); var (al, cr) = Miss(pa, M.Nrm(M.Cross(com, vel)));
                        double qd = .5 * Rho(com.Len) * vel.Len2;
                        Note($"debug {h / 1000:0.0} km {vel.Len:0} m/s q {qd:0} Pa k(q) {K(qd):0.00} kNow {lastK:0.00}: touchdown {al:0} m short in {pt:0} s, off its tail {Math.Acos(Math.Clamp(M.Dot(v.Ey, -M.Nrm(vel)), -1, 1)) * 180 / Math.PI:0.0} deg, spin {v.AngVel.Len:0.000}"); }
                    if (h < 12000 * ks && corrections >= at.Length) { Go(Descent); SetHold(v, SeaLevelOnly(v)); return; } // (the engines it lands on, from here)
                    if (cur.Trip != null && M.Dot(vel, up) > -20) { LaunchAutopilot.Aim(v, up); v.Throttle = 0; } else Hold(v, vel, com); /* (still climbing: upright, as it will come down) */ v.Trans = new V3(); return;
                }
            case Descent:
            case LandingBurn:
                {
                    double F = LaunchAutopilot.MaxThrust(v); if (F <= 0 && v.Engines.Count == 0) { VesselSplit.Stage(v); F = LaunchAutopilot.MaxThrust(v); }
                    double A = F / m;
                    V3 b = Bottom(v), rel = b - PadTop; double hh = M.Dot(rel, PadUp); V3 off = rel - PadUp * hh;
                    if (off.Len > 1000) hh = b.Len - PadTop.Len; // (far from the pad: over the planet's round)
                    V3 vr = vel - padVel; // (against the pad: a ship's deck moves)
                    double vz = M.Dot(vr, PadUp); V3 vh = vr - PadUp * vz;
                    if (picked && Ship == null && hh < 350 && hh > 40 && Clock >= siteAt)
                    {   // close by now: what really is there
                        siteAt = Clock + 1; V3 t = LandingSite.Loaded(PadTop); if (Math.Abs(t.Len - PadTop.Len) > .4) { Note($"the ground is {t.Len - PadTop.Len:+0.0;-0.0} m from where it was expected"); At(t); }
                    }
                    still = vr.Len < .3 ? still + dt : 0;
                    if (hh < Touch || still > 3 && (hh < 3 || v.Standing) && Clock - PhaseClock > 5) // (standing still near the ground, or on ground higher than the pad: there one burnt its tanks empty standing; still in the air is a hover, not a landing)
                    {
                        Quiet(v); Note($"touched down {off.Len:0.0} m from the pad's middle at {vr.Len:0.0} m/s{(Ship != null ? $" against {Ship.Name}'s deck (it going {padVel.Len:0.0} m/s)" : "")}; {LaunchAutopilot.DvLeft(v):0} m/s left, {Mass.Text(m)}");
                        double tilt = Math.Acos(Math.Clamp(M.Dot(v.Ey, PadUp), -1, 1)) * 180 / Math.PI;
                        if (tilt > 30) { Fail($"came down and tipped over ({tilt:0} degrees), {off.Len:0} m from the pad"); return; }
                        if (off.Len > 100 || vr.Len > 6) { Fail(off.Len > 100 ? $"came down {off.Len / 1000:0.0} km from the pad" : $"hit the ground at {vr.Len:0} m/s"); return; }
                        if (!footDown && LandingLegBehavior.Level(v, null, true) is > 0 and var reach1) Note($"{reach1} landing legs reach down to the ground"); // (the first foot down may be the end of it: the others hung over lower ground, it stood leaning on what it had, and a breeze pushed it over)
                        Go(Landed); V = null; Ship = null; State = names[Landed]; return;
                    }
                    // a foot on the ground, slowly: engines off at once, its legs take it (it kept them on till all of it was down: one that stood on a bump, right on its place, pushed itself over)
                    bool foot = Phase == LandingBurn && v.Standing && hh < 15, straight = M.Dot(v.Ey, PadUp) > Math.Cos(6 * Math.PI / 180); if (foot && straight && vr.Len < 2.5) {
                        Quiet(v); State += "  ON THE GROUND"; if (footDown) return; footDown = true;
                        int lv = LandingLegBehavior.Level(v, null, true); if (lv > 0) { bottomY = v.SMinY; Note($"a foot is on the ground: {lv} landing legs reach down to it"); }
                        return;
                    }
                    // zero-effort-miss guidance: the push (over gravity) that brings its bottom onto the pad's top at the touchdown speed in the
                    // time left (tgo: as if braking evenly from its fall to that speed), planned again every step (the drag it leaves out helps)
                    V3 gv = VesselPhysics.FallAt(com, vel), blown = new(); if (Weather.Any) { blown = VesselPhysics.AirPush(v) / m; blown -= PadUp * M.Dot(blown, PadUp); gv += blown; } /* (what the wind pushes it aside with: planned for) */ double tgo = Math.Clamp(2 * Math.Max(0, hh) / Math.Max(1, -vz + TouchSpeed), .5, 120);
                    double lean = Math.Sin((hh > 600 ? 40 : 25) * Math.PI / 180), reach = .25 * A * lean * tgo * tgo; bool fly = false; // (how far it can still move sideways and stop)
                    if (Phase == LandingBurn && hh > 40 && off.Len > reach * .9)
                    {   // too far for the time it has: with the propellant for it, it holds itself up longer and flies there. It gave places up 800 m off with a third of its tanks left
                        double need = Math.Sqrt(off.Len / (.25 * A * lean * .8)); if (LaunchAutopilot.DvLeft(v) > (vr.Len + g * need) * 1.35) { fly = true; tgo = Math.Max(tgo, need); reach = .25 * A * lean * tgo * tgo; }
                    }
                    V3 goal = off.Len < reach || hh > GiveUp ? PadTop : PadTop + off; // (out of reach this low: it stops its drift and comes down where it is)
                    // (low down it stops its drift before anything: what of the way to the middle it cannot do and stand still at the touchdown, it leaves. Flying on to the middle one came
                    // down 5 m/s sideways and fell over)
                    if (hh < 30 && vh.Len > .5) { V3 way = vh / vh.Len; double more = M.Dot(goal - PadTop - off, way) - vh.Len * tgo / 2; if (more > 0) goal -= way * more; }
                    if (hh < 60 && hh > LandingLegBehavior.Length + LandingLegBehavior.Reach + 1 && Clock >= levelAt) { // (never once a foot could touch: a leg changed under it as it stood rocked it over)
                     levelAt = Clock + (hh < 15 ? .3 : 1); int lv = LandingLegBehavior.Level(v, hh < Straight ? PadTop + Settles(com - PadTop - PadUp * M.Dot(com - PadTop, PadUp), vh, hh, -vz, (com - b).Len, g, SidePush(v)) : goal); if (lv > 0) { bottomY = v.SMinY; Note($"{lv} landing legs reach farther down to the ground under them, {hh:0} m up"); } } // (close by: the ground under each leg)
                    V3 zem = goal - (b + vr * tgo + gv * (tgo * tgo / 2)), zev = PadUp * -TouchSpeed - (vr + gv * tgo); // (in the pad's frame: it goes on as it goes)
                    V3 aCmd = zem * (6 / (tgo * tgo)) - zev * (2 / tgo);
                    if (hh < Math.Max(Straight, LandingLegBehavior.Length + LandingLegBehavior.Reach + 4) && vh.Len < 3) { V3 vhh = vh; double legs = LandingLegBehavior.Length + LandingLegBehavior.Reach + 1, calm = hh < legs + 3 && hh > .8 && LaunchAutopilot.DvLeft(v) > 80 ? Math.Clamp(1.6 - vh.Len * 1.6 - (hh > legs ? Math.Max(0, off.Len - 1.5) * .3 : 0), .05, 1) : 1; /* (still drifting, as in wind: it waits a moment over the ground, with the propellant for it, before its legs are set for the last time) */ aCmd = PadUp * ((-(TouchSpeed + Math.Max(0, hh) * .15) * calm - vz) / Lag0 + g) - vhh * Still0 - off * (off.Len < 30 ? Pull0 : 0) - blown; } // (the last metres: straight down, slowly)
                    v.Trans = new V3(); if (Phase == LandingBurn && hh < 150 && !foot && SidePush(v) is > 0 and var can)
                    {   // strong thrusters push it sideways themselves, so it need not lean for that: over the pad and still sooner, upright. (Leaning on its engines alone a Starship came 20 m beside it and hung there half a minute, creeping back)
                        V3 ah0 = aCmd - PadUp * M.Dot(aCmd, PadUp), mid = com - PadTop; mid -= PadUp * M.Dot(mid, PadUp); bool near = hh < 60; V3 ask = near ? Over(mid, vh) - blown : ah0, /* (its middle over the pad's, not its foot: that swings under it as it comes upright) */ way = M.Nrm(ask); V3 own = new(M.Dot(way, v.Ex), M.Dot(way, v.Ey), M.Dot(way, v.Ez));
                        if (ask.Len > .03) { double s = Math.Min(ask.Len, can); v.Trans = own * (s / Math.Max(can, Thrusters.Force(v, own) / m)); if (near) aCmd += way * (ask.Len - s) - ah0; else if (ah0.Len > 1e-6) { V3 d = M.Nrm(ah0); aCmd -= d * Math.Clamp(s * M.Dot(way, d), 0, ah0.Len); } }
                    }
                    if (foot && !straight) aCmd = PadUp * (g * 1.1); // (a foot down and leaning: up on its engines, upright, and down again)
                    if (Phase == Descent)
                    {
                        Hold(v, vel, com); OpenChutes(v, com, vel, m, cda, hh);
                        State += $"  BRAKING NOW WOULD STOP IT {StopHeight(com, vel, m, cda, A * IgniteShare, hh):0} M UP";
                        if (A < g * 1.05) { if (hh < 3000) Fail($"too heavy to land: thrust {A / g:0.00} g"); return; }
                        double stopAt = StopHeight(com, vel, m, cda, A * IgniteShare, hh); // (lit when braking at the planned share, the air helping, stops it just over the pad)
                        // (coming down far off: lit earlier, time to fly over)
                        if (Clock >= nextSolve) { nextSolve = Clock + .5; var (pa, pt, phit) = Impact(com, vel, m, cda); V3 po = pa - PadTop - padVel * pt; missAt = phit ? (po - PadUp * M.Dot(po, PadUp)).Len : 0; } // (where the pad will be then)
                        // the sideways flight to the pad takes 2 sqrt(miss / a) at a sideways push a (tipped 27 degrees); the burn lasts about its
                        // speed over its braking: lit that much earlier, with propellant to spare: its speed, its weight held up for as long as that takes, and a third more (DvLeft counts vacuum Isp)
                        double upB = A * IgniteShare, tNeed = 2 * Math.Sqrt(missAt / Math.Max(.5, Math.Min(.45 * A, upB * Math.Tan(27 * Math.PI / 180)))), tBurn = vr.Len / Math.Max(1, A * IgniteShare - g); if (missAt > 5 && chutes.Any(c => c.open)) tNeed = tNeed * 1.3 + 1; // (its parachutes hold it back sideways too)
                        double early = LaunchAutopilot.DvLeft(v) > (vr.Len + g * Math.Max(tNeed, tBurn)) * 1.35 ? Math.Max(0, tNeed - tBurn) * -vz : 0;
                        // nor later than while the pad is still in its reach: that shrinks with the square of the time left, faster than it comes nearer (lit 200 m lower than usual, one gave
                        // up a pad 990 m away and came down beside it)
                        bool last = off.Len > reach * .9 && hh < GiveUp && LaunchAutopilot.DvLeft(v) > (vr.Len + g * tgo) * 1.35;
                        if (stopAt < 40 + vel.Len * .3 + early || last || hh < (chutes.Any(c => c.open) ? 220 : LitBy)) { Note($"landing burn at {hh:0} m, {vr.Len:0} m/s ({-vz:0} down, {vh.Len:0} across{(Ship != null ? " the pad" : "")}), {off.Len:0} m off, {tgo:0} s to go; thrust {A / g:0.00} g"); Go(LandingBurn); levelAt = 0; footDown = false; int legs = LandingLegBehavior.SetAll(v, true); if (legs > 0) { bottomY = v.SMinY; Note($"{legs} landing legs out"); } }
                        return;
                    }
                    double brake = 0;
                    // never braking its fall less than stops it at the touchdown speed over the height left (closing a drift late, the guidance
                    // traded the one for the other: a lander 10 m/s across the pad at 35 m reached the deck at 5 m/s), by a metre over it (its push lags)
                    { double fall = -vz, need = (fall * fall - TouchSpeed * TouchSpeed) / (2 * Math.Max(.4, hh - 1)) + g, up0 = M.Dot(aCmd, PadUp); if (fall > TouchSpeed && hh > 0) { if (up0 < need) aCmd += PadUp * (need - up0); brake = need; } }
                    // nor coming to a stop over the ground: at least this fast down, less the lower it is (where its push is many times its weight,
                    // as under weak gravity, the plan above came to rest in the air: its time left grows as its fall slows)
                    { double low = Math.Max(0, hh - 12), least = TouchSpeed + .05 * low; // (and no slower than three fifths of what it could still stop from, if that leaves it the time to get over the pad: lit high it crept down on
                      // its engines, slower and slower, till its tanks were empty 6 m up. Where it weighs little for its engines, as on Titan, hanging there costs little and turning takes long: slower)
                      if (A * IgniteShare > g) least = Math.Max(least, TouchSpeed + Math.Min(.6 * Math.Min(1, 4 * g / A) * Math.Sqrt(2 * (A * IgniteShare - g) * low), low / (1 + 1.7 * Math.Sqrt(off.Len / (.4 * A))))); double up1 = M.Dot(aCmd, PadUp); if (hh > 12 && -vz < least && !fly) { double cap = g - (least + vz) / 2; if (up1 > cap) aCmd += PadUp * (cap - up1); } }
                    // never pushing down (it falls instead), tipped at most 40 degrees from the pad's up high up, 15 near the ground
                    double tipMax = hh > 600 ? 40 : hh > 60 || vh.Len > 3 ? 25 : 10; // (near the ground upright, once its drift is stopped: a drift kept is worse)
                    double tan = Math.Tan(tipMax * Math.PI / 180), av = Math.Max(Math.Max(.05, M.Dot(aCmd, PadUp)), hh > 20 && vz < -3 ? .12 * A : 0); V3 ah = aCmd - PadUp * M.Dot(aCmd, PadUp);
                    if (ah.Len > av * tan) ah = ah * (av * tan / ah.Len); aCmd = PadUp * av + ah;
                    if (aCmd.Len > A) aCmd = aCmd * (A / aCmd.Len);
                    double ang = LaunchAutopilot.Aim(v, aCmd); if (Traced && Clock >= traceAt) { traceAt = Clock + .7; Console.WriteLine($"    TRACE {hh:0.0} m up, {-vz:0.0} down, {vh.Len:0.0} across, {off.Len:0.0} off, goal {(goal - PadTop).Len:0.0}, tgo {tgo:0.0}, leans {Math.Acos(Math.Clamp(M.Dot(v.Ey, PadUp), -1, 1)) * 57.3:0.0} asked {Math.Acos(Math.Clamp(M.Dot(M.Nrm(aCmd), PadUp), -1, 1)) * 57.3:0.0}, standing {v.Standing}, fly {fly}"); }
                    // (never quite off while it falls: only lit engines' gimbals can turn a big ship; its reaction wheels are far too weak)
                    double thr = aCmd.Len / Math.Max(A, 1e-6), floor = hh > 20 && vz < -3 ? .12 : 0;
                    double push = ang < .35 ? thr : ang < .8 ? thr * .5 : 0, upright = M.Dot(v.Ey, PadUp);
                    // (close to the ground its fall is braked whatever way it still has to lean: with half the push while it leaned against its drift one hit the ground at 6 m/s)
                    if (hh < 60 && upright > .8) push = Math.Max(push, Math.Min(1, brake / Math.Max(1e-6, A * upright)));
                    v.Throttle = Math.Clamp(Math.Max(floor, push), 0, 1);
                    if (v.Throttle > 0 && v.Engines.Count == 0) VesselSplit.Stage(v);
                    if (BurnDbg && (dbgN++ % 5) == 0) Console.WriteLine($"LANDBURN {Clock:0.0} h {hh:0} down {-vz:0.0} across {vh.Len:0.0} off {off.Len:0} tgo {tgo:0.0} want {aCmd.Len:0.0} A {A:0.0} tip {Math.Acos(Math.Clamp(M.Dot(M.Nrm(aCmd), PadUp), -1, 1)) * 57.3:0} ang {ang * 57.3:0.0} spin {v.AngVel.Len * 57.3:0.0} thr {v.Throttle:0.00} goal {(goal - PadTop).Len:0}");
                    State += $"  {hh:0} M OVER THE PAD, {-vz:0.0} M/S DOWN, {off.Len:0.0} M OFF, {tgo:0} S TO GO";
                    if (LaunchAutopilot.DvLeft(v) < 1 && still == 0) Fail($"out of propellant {hh:0} m up");
                    return;
                }
        }
    }

    /// <summary>How high over the pad it would stop falling if it braked now at accel a (m/s^2, against its velocity) with the air's drag.</summary>
    static double StopHeight(V3 r, V3 v, double m, double cda, double a, double hh)
    {
        double t = 0; V3 r0 = r;
        while (t < 200)
        {
            double s = v.Len; if (s < 3 || M.Dot(v, M.Nrm(r)) > 0) break;
            double qq = .5 * Rho(r.Len) * s * s;
            V3 acc = Acc(r, v, m, cda) - v * (a / s) + (qq > QHold ? v * (HoldN(r.Len) / (m * s)) : new V3()); // (the hold's push is in Acc: braking replaces it)
            double dt = Math.Clamp(s / Math.Max(1, acc.Len) * .02, .01, .5); v += acc * dt; r += v * dt; t += dt;
        }
        return hh + (r.Len - r0.Len);
    }
    /// <summary>Tail first; in the thick air on its sea-level engines at HoldThrottle (see QHold).</summary>
    static double traceAt; static readonly bool Traced = Environment.GetEnvironmentVariable("CP_LANDTRACE") == "1";
    static void Hold(Vessel v, V3 vel, V3 com)
    { vel -= WindOf(com); /* (tail first into the air as it comes, wind and all: along its way over the ground the wind had its long side to push at) */
        LaunchAutopilot.Aim(v, -vel); double q = .5 * Rho(com.Len) * vel.Len2;
        if (q > QHold && holdN > 0) { if (!holding) { holding = true; SetHold(v, SeaLevelOnly(v)); Note($"holding itself tail first on its engines at {HoldThrottle * 100:0} % ({q / 1000:0.0} kPa)"); } v.Throttle = HoldThrottle; }
        else v.Throttle = 0;
    }
    /// <summary>The hold's push (holdN at the ground's air pressure, holdVac in a vacuum): its sea-level engines' alone, or all its lit engines'.</summary>
    static void SetHold(Vessel v, bool seaOnly)
    {
        var inf = VesselPhysics.Get(v); var lit = inf.Main.Where(e => (v.Engines.Contains(e.Key) || v.Engines.Count == 0) && (!seaOnly || e.D.IspSea >= .8 * e.D.IspVac)).ToList();
        holdN = HoldThrottle * lit.Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)); holdVac = HoldThrottle * lit.Sum(e => e.D.Thrust(0)); holdFlow = HoldThrottle * lit.Sum(e => e.D.Thrust(0) / (e.D.IspVac * VesselPart.G0));
    }
    /// <summary>The push of its sea-level engines (those made for the air) at bar (below 0: the ground's air pressure), N.</summary>
    static double SeaThrust(Vessel v, double bar = -1)
    {
        if (bar < 0) bar = VesselPhysics.SurfaceBar; var inf = VesselPhysics.Get(v); return inf.Main.Where(e => e.D.IspSea >= .8 * e.D.IspVac).Sum(e => e.D.Thrust(bar));
    }
    /// <summary>For the landing burn: only its engines made for the air stay lit (a vacuum engine's Isp at sea level is far below theirs:
    /// the Raptor Vacuum-like one's 220 s against 327), if they can hold it up.</summary>
    static bool SeaLevelOnly(Vessel v)
    {
        var inf = VesselPhysics.Get(v); var vac = inf.Main.Where(e => v.Engines.Contains(e.Key) && e.D.IspSea < .8 * e.D.IspVac).Select(e => e.Key).ToList();
        double seaThrust = inf.Main.Where(e => v.Engines.Contains(e.Key) && !vac.Contains(e.Key)).Sum(e => e.D.Thrust(VesselPhysics.SurfaceBar)), weight = v.Mass * VesselPhysics.SurfaceG(v.ToWorld(v.CoM));
        if (vac.Count == 0) return true;
        if (seaThrust < weight * 2) return false;
        foreach (long k in vac) { v.Engines.Remove(k); putOut.Add((v.Id, k)); }
        Note($"on its {inf.Engines.Count(e => v.Engines.Contains(e.Key) && !e.D.Rcs)} sea-level engines from here (thrust {seaThrust / weight:0.00} x its weight on the ground; {vac.Count} vacuum engines off)");
        return true;
    }
    /// <summary>HUD line while it flies.</summary>
    public static string HudLine() => Mine() + BoosterReturn.HudLine();
    static string Mine() => V == null && Phase == Failed && Log.Count > 0 ? "\nLANDING AUTOPILOT " + State : V == null ? null : $"\nLANDING AUTOPILOT ({V.Name.ToUpperInvariant()}): {State}";
}
