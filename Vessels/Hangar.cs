using System.Globalization;

namespace CubePlanet;

/// <summary>
/// Ready-made vessels for the creative window's VESSELS tab (VESSELS.md section 78): those of the demo worlds, built from blocks by the same code, tanks full. A click puts one into the world the
/// player is in: what drives or launches onto the nearest flat ground that has room, a boat onto the nearest water deep enough, what lives in space beside a player who is there, else into an orbit
/// over them. Nothing of the world is changed to make room; where there is none it says what it needs.
/// </summary>
public static class Hangar
{
    public enum Home { Land, Rocket, Water, Space, Air }
    /// <summary>Where a vessel's grid stands: its cell (0, 0, 0)'s corner and its axes; in an orbit the way it flies is -ez... of a rocket ey.</summary>
    public readonly record struct Pose(V3 Pos, V3 Ex, V3 Ey, V3 Ez, double Rho);
    /// <summary>One of them. Build: at a pose (the first is the vessel, others stand on it or beside it); Orbit: round this body, up over its middle, flying along, so high.</summary>
    public sealed class Demo
    {
        public string Name, About, Keys; public Home Home; public Func<Pose, List<Vessel>> Build; public Func<V3, V3, double, List<Vessel>> Orbit;
        /// <summary>Flying from the start, its pilot in the seat: so high over the ground (m), so fast (m/s), its nose so far up (degrees): as it flies level.</summary>
        public double High, Fast, Nose, /* (level ground it needs to take off, m) */ Run;
        /// <summary>Home Air: where the air is 1 bar, however high that is (else at the ground beside the player).</summary>
        public bool Clouds;
        /// <summary>From the catalogue: its mass (kg), its blocks, its straight cells' box (x, y, z from and to).</summary>
        public double Mass; public int Blocks; public int[] Box; public int Picture;
        public double Long => Box[5] - Box[4] + 1; public double Wide => Box[1] - Box[0] + 1; public double Tall => Box[3] - Box[2] + 1;
    }
    static List<Vessel> One(Vessel v, Pose p) { v.Ex = p.Ex; v.Ey = p.Ey; v.Ez = p.Ez; v.Pos = p.Pos; Vessels.Add(v); return new() { v }; }
    static List<Vessel> Own(Vessel v, string why = null) => v != null ? new() { v } : throw new InvalidOperationException(why ?? "it could not be built");
    static List<Vessel> Full(Vessel v) { Vessels.Add(v); v.RefreshContents(); VesselPhysics.WeighTanks(v); return new() { v }; }
    /// <summary>What was made otherwise than usual for where it was put (said with where it stands).</summary>
    static string fitted = "";
    static List<Vessel> Starship(Pose p, bool tanker)
    {
        // (light walls hold 1.5 bar: in air thicker than that over what is breathed inside it gets thick ones)
        bool thick = Atmosphere.Outside(p.Pos.Len).Bar - Regulator.Bar > GasRooms.Rating(GameAssets.BlockReg.Id("hull_skin")); DemoWorld.StarshipTanker = tanker; try { var v = DemoWorld.BuildStarship(p.Pos, p.Ex, p.Ey, p.Ez, DemoWorld.FleetBoosterProp * 1000, DemoWorld.FleetShipProp * 1000, 0, out string why, thick); if (v != null && thick) fitted = $". Its crew space has thick walls: {Atmosphere.Outside(p.Pos.Len).Bar:0} bar outside"; if (v != null && tanker) v.Name = "Starship Tanker"; return Own(v, why); } finally { DemoWorld.StarshipTanker = false; }
    }
    static List<Vessel> Crew(Pose p, bool lander) => Own(DemoWorld.BuildCrewRocket(lander, p.Pos, p.Ex, p.Ey, p.Ez, out string why)?.V, why);
    static List<Vessel> Carrier(Pose p)
    {   // with a jet on its catapult and a lander on its pad
        var l = One(SelfTest.BuildCarrier("Carrier"), p); var ship = l[0]; var jet = SelfTest.BuildJetOnWheels("Carrier Jet"); SelfTest.PutPart(jet, 0, -1, 11, GameAssets.BlockReg.Id("tail_hook"), "down"); jet.Sas = true; jet.Ex = ship.Ex; jet.Ey = ship.Ey; jet.Ez = ship.Ez; jet.Pos = ship.ToWorld(new V3(-5.5, 8.03, 80.5)) - jet.DirToWorld(new V3(.5, -2, .5)); Vessels.Add(jet);
        V3 pad = LandingAutopilot.PadOn(ship) ?? new V3(6, 8, 60); l.Add(jet); l.Add(SelfTest.BuildHopper("Lander", ship.ToWorld(pad) + ship.Ey * .02 - ship.DirToWorld(new V3(.5, 0, .5)), ship.Ex, ship.Ey, ship.Ez)); return l;
    }
    const string Seat = "Right click its seat (or SIT IN IT here)", Rocket = Seat + ". Space lights the engines, Z full throttle, Space again: the next stage. M: the map, its autopilot flies you into an orbit";
    public static readonly Demo[] All =
    {
        new() { Name = "Car", Home = Home.Land, About = "Four wheels, a battery", Keys = Seat + ". Shift / Ctrl throttle, A/D steer, B brake", Build = p => One(SelfTest.BuildCar("Car"), p) },
        new() { Name = "Helicopter", Home = Home.Land, About = "Hovers when let go", Keys = Seat + ". Shift up, Ctrl down, W/S fly, A/D turn; let go: it hovers", Build = p => One(SelfTest.BuildHeli("Helicopter"), p) },
        new() { Name = "Tandem Helicopter", Home = Home.Land, About = "Two rotors, carries more", Keys = Seat + ". Shift up, Ctrl down, W/S fly, A/D turn; let go: it hovers", Build = p => One(SelfTest.BuildTandem("Tandem Helicopter"), p) },
        new() { Name = "Jet", Home = Home.Land, Run = 600, About = "On wheels: takes off in 600 m", Keys = Seat + ". Z full throttle, hold S at 60 m/s to take off: it needs a long flat strip", Build = p => One(SelfTest.BuildJetOnWheels("Jet"), p) },
        new() { Name = "Jet in the Air", Home = Home.Land, High = 900, Fast = 85, Nose = 6, About = "Starts flying, you in it", Keys = "W/S nose down and up, Q/E roll, A/D rudder, Shift / Ctrl throttle", Build = p => One(SelfTest.BuildJetOnWheels("Jet"), p) },
        new() { Name = "Capsule Rocket", Home = Home.Rocket, About = "Small, comes home on parachutes", Keys = Rocket + "; O opens the parachutes", Build = p => Full(DemoWorld.BuildCapsuleRocket("Capsule Rocket", p.Pos, p.Ex, p.Ey, p.Ez, false)) },
        new() { Name = "Booster Rocket", Home = Home.Rocket, About = "Two side boosters, three stages", Keys = Rocket, Build = p => Full(DemoWorld.BuildBoosterRocket("Booster Rocket", 2, p.Pos, p.Ex, p.Ey, p.Ez)) },
        new() { Name = "Returning Booster Rocket", Home = Home.Rocket, About = "Its two boosters fly home and land", Keys = Rocket + "; C watches the boosters", Build = p => Full(DemoWorld.BuildBoosterRocket("Returning Booster Rocket", 2, p.Pos, p.Ex, p.Ey, p.Ez, true)) },
        new() { Name = "Crew Rocket", Home = Home.Rocket, About = "Command pod, docks with stations", Keys = Rocket, Build = p => Crew(p, false) },
        new() { Name = "Moon Rocket", Home = Home.Rocket, About = "Lands on the Moon and comes back", Keys = Rocket, Build = p => Crew(p, true) },
        new() { Name = "Starship", Home = Home.Rocket, About = "122 m tall, lands again", Keys = Rocket, Build = p => Starship(p, false) },
        new() { Name = "Starship Tanker", Home = Home.Rocket, About = "The ship's tanks to the brim", Keys = Rocket, Build = p => Starship(p, true) },
        new() { Name = "Lander", Home = Home.Rocket, About = "One stage, hops and lands", Keys = Seat + ". Space lights the engines, Z full throttle, P lands it", Build = p => Own(SelfTest.BuildHopper("Lander", p.Pos, p.Ex, p.Ey, p.Ez)) },
        new() { Name = "Hot Air Balloon", Home = Home.Air, About = "Burns methane, 24 m across", Keys = Seat + ". H up, N down; let go: it holds its height", Build = p => DemoWorld.Afloat(DemoWorld.BuildHotAirBalloon("Hot Air Balloon"), p.Pos, p.Ex, p.Ey, p.Ez, out _) },
        new() { Name = "Airship", Home = Home.Air, About = "54 m of hydrogen, four propellers", Keys = Seat + ". H up, N down, Shift / Ctrl throttle, A/D steer; let go: it holds its height", Build = p => DemoWorld.Afloat(DemoWorld.BuildAirship("Airship"), p.Pos, p.Ex, p.Ey, p.Ez, out _) },
        new() { Name = "Cloud Base", Home = Home.Air, Clouds = true, About = "Floats where the air is 1 bar: a home over Venus", Keys = "SIT IN IT in this tab takes you there. A rocket of 25 t can stand on its deck", Build = p => DemoWorld.Afloat(DemoWorld.BuildCloudBase("Cloud Base"), p.Pos, p.Ex, p.Ey, p.Ez, out _) },
        new() { Name = "Motorboat", Home = Home.Water, About = "Three propellers, batteries", Keys = Seat + ". Shift / Ctrl throttle, A/D steer", Build = p => One(DemoWorld.BuildMotorboat("Motorboat"), p) },
        new() { Name = "Submarine", Home = Home.Water, About = "Dives, 60 bar hull", Keys = Seat + ". N dive, H rise, Shift / Ctrl throttle, A/D steer", Build = p => One(SelfTest.BuildSub("Submarine", p.Rho), p) },
        new() { Name = "Carrier", Home = Home.Water, About = "100 m, a jet and a lander on it", Keys = "Its helm is at the bow. The jet: Z, the catapult throws it off, S up; the lander: Space, Z, and P lands it back", Build = Carrier },
        new() { Name = "Shuttle", Home = Home.Space, About = "With a small station to dock with", Keys = Seat + ". Y docks it by itself; H/N J/L I/K the thrusters", Orbit = (up, along, h) => { var (st, sh) = DemoWorld.OrbitShips(up * (World.R + h), along, PlanetBody.Mu, 25, new V3(), 0); st.Name = "Small Station"; return new() { sh, st }; } },
        new() { Name = "Space Station", Home = Home.Space, About = "Farms, lab, airlock, a ferry", Keys = "Alt in a seat marks its docking hatches. Its airlock is on the lab's side", Orbit = (up, along, h) => { var v = Own(DemoWorld.MakeStation(up, along, h, out string why, false)?.V, why); v[0].Name = "Space Station"; return v; } },
        new() { Name = "Lunar Station", Home = Home.Space, About = "Two modules, garden, solar wings", Keys = "A docking hatch at both ends", Orbit = (up, along, h) => Own(DemoWorld.LunarStation(up, along, h, out string why), why) },
        new() { Name = "Ring Station", Home = Home.Space, About = "400 m across, turns: 1 g inside", Keys = "Its docking hatch is at the end of the still part", Orbit = (up, along, h) => { var b = DemoWorld.BuildBigStation(up, along, h, out string why); return b == null ? throw new InvalidOperationException(why) : new() { b.Ring, b.Spine }; } },
    };
    public static Demo Find(string name) => All.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ---------- the catalogue: what each weighs and measures, and its picture (Assets; made by --hangar)
    public const string Catalogue = AssetPaths.VesselCatalogue, Pictures = AssetPaths.VesselPictures; public const int PicW = 128, PicH = 96;
    public static void Read()
    {
        string f = AssetPaths.Get(Catalogue); if (!File.Exists(f)) return; int no = 0; foreach (string l in File.ReadLines(f))
        { var p = l.Split('|'); if (p.Length < 4) continue; if (Find(p[0]) is { } d) { d.Mass = double.Parse(p[1], CultureInfo.InvariantCulture); d.Blocks = int.Parse(p[2]); d.Box = p[3].Split(',').Select(int.Parse).ToArray(); d.Picture = no; } no++; }
    }

    /// <summary>Built high over the ground, as it comes: for the catalogue and the tests.</summary>
    internal static List<Vessel> Raw(Demo d, V3 up, V3 along) { if (d.Orbit != null) return Joined(d.Orbit(up, along, 100000)); return Joined(d.Build(new Pose(up * (World.R + 6000), M.Cross(up, along * -1), up, along * -1, 1000))); }
    /// <summary>Its pipes and cables joined to their neighbours: what was built in after its hull went up did not know them.</summary>
    static List<Vessel> Joined(List<Vessel> l) { foreach (var v in l) VesselEditing.Reconnect(v); return l; }

    // ---------- into the world
    /// <summary>The last one put into the world: its vessels' ids, what it is.</summary>
    static readonly List<int> last = new(); public static Demo LastDemo { get; private set; }
    public static Vessel Last => last.Select(Vessels.ById).FirstOrDefault(v => v is { Count: > 0 });
    static Demo want; static int waited;
    /// <summary>Asked for: built after the next picture is drawn (a big one takes a moment).</summary>
    public static void Want(Demo d) { want = d; waited = 0; UI.Note($"Building the {d.Name} ...", 30); }
    public static bool Busy => want != null;
    public static void Step() { if (want == null || waited++ < 1) return; var d = want; want = null; UI.Note(Spawn(d), 10); }

    /// <summary>Is the player in space (floating there, or in a ship over the air), and where and how fast among the stars?</summary>
    static (V3 at, V3 vel)? InSpace()
    {
        V3 at, vel; if (Pilot.Seated) { if (Pilot.V.Asleep) return null; (at, vel) = (Pilot.V.ToWorld(Pilot.V.CoM), Turning.Seen(Pilot.V)); } else if (PlayerPhysics.P.ride is { Asleep: false } r) (at, vel) = (r.ToWorld(r.CoM), Turning.Seen(r)); else if (PlayerPhysics.P.on && PlayerPhysics.P.space) (at, vel) = (PlayerPhysics.P.p, Turning.Seen(PlayerPhysics.P.p, PlayerPhysics.P.vel)); else return null;
        return World.Void || at.Len > World.R + Math.Max(LaunchAutopilot.AirTop, World.HMAX + 100) ? (at, vel) : null;
    }
    static V3 Eyes => new(Camera.C.x, Camera.C.y, Camera.C.z);
    /// <summary>Puts it into the world; what to say about it.</summary>
    public static string Spawn(Demo d)
    {
        var space = InSpace(); fitted = ""; List<Vessel> l; string where; bool sit = false, on = PlayerPhysics.P.on; try
        {
            PlayerPhysics.P.on = false; // (parts go in as if nobody stood in their way)
            if (d.Box == null) return $"{d.Name}: not in the catalogue";
            if (space != null && d.Home is Home.Space or Home.Rocket) { l = Beside(d, space.Value.at, space.Value.vel); where = Pilot.Seated ? "on your right" : "in front of you"; }
            else if (space != null) return $"{d.Name}: you are in space. {(d.Home == Home.Water ? "It needs water" : d.Home == Home.Air ? "It needs air" : "It needs ground")}: go down first";
            else if (d.Home == Home.Space) { if (MoonPilot.Tiny(World.Planet) || PlanetBody.Mu <= 0) return $"{d.Name}: nothing can orbit {World.Planet.Name}"; double h = MoonPilot.Usual(World.Planet); V3 up = M.Nrm(Eyes); l = d.Orbit(up, Along(up), h); where = $"in an orbit {h / 1000:0} km over you. SIT IN IT in this tab takes you there"; }
            else if (d.Home == Home.Air) { if (InAir(d, out where) is not { } p) return $"{d.Name}: {where}"; l = d.Build(p); foreach (var v in l) v.Vel = WeatherWork.Mean(v.ToWorld(v.CoM)); /* (it goes with the wind from the beginning: put down still in it, it was tilted) */ var (_, most, kg, _) = Balloons.Load(l[0]); if (most < kg) { foreach (var v in l) { GasRooms.Drop(v); Vessels.Remove(v); } return $"{d.Name}: the air here is too thin to carry it ({Mass.Text(kg)}, and it lifts {Mass.Text(Math.Max(0, most))})"; } }
            else if (World.Planet.NoGround) return $"{d.Name}: {World.Planet.Name} has no ground";
            else if (d.Fast > 0) { if (Atmosphere.Airless) return $"{d.Name}: there is no air to fly in"; l = Flying(d); where = "in the air"; sit = true; }
            else if (d.Home == Home.Water) { if (OnWater(d) is not { } p) return $"{d.Name}: no water deep enough within {FarWater} m. Go to a shore first"; l = d.Build(p); where = Off(l[0]); }
            else { if (OnLand(d) is not { } p) return $"{d.Name}: no flat place with room for it within {Far} m (it needs {d.Wide:0} x {d.Long:0} m). Try somewhere more open"; l = d.Build(p); where = Off(l[0]); }
        }
        catch (InvalidOperationException e) { return $"{d.Name}: {e.Message}"; }
        finally { PlayerPhysics.P.on = on; }
        Joined(l); foreach (var v in l) { v.Name = Named(v); v.SleepT = 0; if (d.Home != Home.Space) v.Asleep = false; } last.Clear(); last.AddRange(l.Select(v => v.Id)); LastDemo = d; if (sit) Sit(); return $"{l[0].Name}: {where}{fitted}. {d.Keys}";
    }
    /// <summary>Where something that floats in the air goes: beside the player just over the ground, or up where the air is 1 bar.</summary>
    static Pose? InAir(Demo d, out string where)
    {
        where = "there is no air here to float in"; if (Atmosphere.Airless || Atmosphere.Outside(Math.Max(World.R, Eyes.Len)).IsVacuum) return null; V3 u = M.Nrm(Eyes), f = Ahead(u); double far = 14 + Math.Max(d.Long, d.Wide) / 2, r = Math.Max(World.R, Eyes.Len); V3 at = M.Nrm(u * r + f * far); double top = World.R;
        if (!World.Planet.NoGround) for (int i = 0; i < 25; i++) { V3 q = M.Nrm(at * World.R + f * ((i % 5 - 2) * d.Long / 4) + M.Cross(f, u) * ((i / 5 - 2) * d.Wide / 4)); top = Math.Max(top, World.R + LandingSite.Far(q, 1).h); if (!d.Clouds && Top(q * Eyes.Len, Eyes.Len + 40, Eyes.Len - 60) is var t && !double.IsNaN(t)) top = Math.Max(top, t); } // (trees too)
        if (d.Clouds)
        {
            double h = 0; while (h < 200000 && Atmosphere.Outside(World.R + h).Bar > Regulator.Bar) h += 50; h = Math.Max(h, top - World.R + 300); where = $"{h / 1000:0.0} km up over you, where the air is {Atmosphere.Outside(World.R + h).Bar:0.00} bar"; return At(d, at * (World.R + h), f);
        }
        where = $"{far:0} m in front of you, holding its height"; return At(d, at * Math.Max(top + 1.5, World.Planet.NoGround ? r : 0), f);
    }
    static string Off(Vessel v) { V3 e = Eyes, d = v.BoundsCentre - e, u = M.Nrm(e); d -= u * M.Dot(d, u); V3 n = new V3(0, 1, 0) - u * u.Y, ea = M.Cross(n, u); double a = Math.Atan2(M.Dot(d, ea), M.Dot(d, n)); return $"{d.Len:0} m {new[] { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" }[((int)Math.Round(a / (Math.PI / 4)) + 8) % 8]} of you"; }
    /// <summary>Its name, with a number when another vessel has it.</summary>
    static string Named(Vessel v) { string n = v.Name; for (int i = 2; Vessels.All.Any(o => o != v && o.Name == n); i++) n = $"{v.Name} {i}"; return n; }
    /// <summary>Into its seat, wherever it is.</summary>
    public static string Sit() { if (Last is not { } v) return "It is gone"; var at = last.Select(Vessels.ById).FirstOrDefault(o => o is { Count: > 0 } && VesselPhysics.Get(o).Pod != null); if (at == null) return $"{v.Name} has no seat"; var (x, y, z) = VesselPhysics.Get(at).Pod.Value; Pilot.Sit(at, x, y, z); return null; }
    /// <summary>Out of the world again, with all that stood on it at first.</summary>
    public static string Remove()
    {
        var l = last.Select(Vessels.ById).Where(v => v != null).ToList(); last.Clear(); if (l.Count == 0) return "It is gone already"; string n = l[0].Name; if (Pilot.Seated && l.Contains(Pilot.V)) Pilot.Leave(); if (PlayerPhysics.P.ride is { } r && l.Contains(r)) PlayerPhysics.P.ride = null;
        foreach (var v in l) { if (Pointing.Target == v) Pointing.Clear(); if (Bearings.Of(v) is { } b) { foreach (var o in new[] { b.Ring, b.Spine }) if (o != v && Vessels.All.Contains(o)) { GasRooms.Drop(o); Vessels.Remove(o); } } GasRooms.Drop(v); Vessels.Remove(v); } return $"{n} taken away";
    }

    // ---------- where
    static V3 Along(V3 up) { V3 e = M.Cross(new V3(0, 1, 0), up); return e.Len > .01 ? M.Nrm(e) : M.Nrm(M.Cross(up, new V3(1, 0, 0))); }
    /// <summary>The way the player looks, level.</summary>
    static V3 Ahead(V3 up) { V3 f = Camera.C.f - up * M.Dot(Camera.C.f, up); if (f.Len < .1) f = Camera.C.u - up * M.Dot(Camera.C.u, up); return M.Nrm(f); }
    static Pose At(Demo d, V3 foot, V3 ahead, double under = 0, double rho = 1000)
    {
        V3 ey = M.Nrm(foot), ez = -M.Nrm(ahead - ey * M.Dot(ahead, ey)), ex = M.Cross(ey, ez), mid = new((d.Box[0] + d.Box[1] + 1) / 2.0, d.Box[2], (d.Box[4] + d.Box[5] + 1) / 2.0); return new(foot + ey * (.02 - under) - (ex * mid.X + ey * mid.Y + ez * mid.Z), ex, ey, ez, rho);
    }
    const int Far = 160, FarWater = 600;
    /// <summary>Places round the player, the nearest first, the way they look before the others: so far off as the vessel's length leaves them out of it.</summary>
    static IEnumerable<(V3 foot, V3 ahead)> Round(Demo d, double far, double step)
    {
        V3 e = Eyes, up = M.Nrm(e), f = Ahead(up); double near = Math.Max(d.Long, d.Wide) / 2 + 6; for (double r = near; r <= near + far; r += step) for (int k = 0; k <= 18; k++) for (int s = k is 0 or 18 ? 1 : -1; s <= 1; s += 2) { V3 w = M.Rot(f, up, s * k * Math.PI / 18); yield return (M.Nrm(e + w * r) * e.Len, w); }
    }
    static IEnumerable<V3> Under(Demo d, V3 foot, V3 ahead, double room, double every)
    {
        V3 u = M.Nrm(foot), z = M.Nrm(ahead - u * M.Dot(ahead, u)), x = M.Cross(z, u); double a = d.Wide / 2 + room, b = d.Long / 2 + room; int n = Math.Max(1, (int)Math.Ceiling(2 * a / every)), m = Math.Max(1, (int)Math.Ceiling(2 * b / every)); for (int i = 0; i <= n; i++) for (int j = 0; j <= m; j++) yield return foot + x * (a * (2.0 * i / n - 1)) + z * (b * (2.0 * j / m - 1));
    }
    /// <summary>The top of the ground (or what stands there) at a place, between two radii; no number: water, or nothing.</summary>
    static double Top(V3 p, double from, double to) { V3 u = M.Nrm(p); for (double r = from; r > to; r -= .5) { int id = BlockAccess.GetAt(u.X * r, u.Y * r, u.Z * r); if (id == 0 || COLL[id] is { Length: 0 } && !LIQ[id]) continue; /* (no boxes listed: the whole cube) */ return LIQ[id] ? double.NaN : BlockPos.TryAt(u.X * r, u.Y * r, u.Z * r, out var b) && !b.Core ? World.bands[b.B].inner + b.Y + (COLL[id]?.Max(q => q.Y1) ?? 1) : r; } return double.NaN; }
    /// <summary>Do others lie where it would: by how wide each is round its middle, and how high.</summary>
    static bool Taken(V3 foot, double wide, double tall)
    {
        V3 u = M.Nrm(foot); foreach (var v in Vessels.All)
        {
            if (v.Count == 0 || (v.BoundsCentre - foot).Len > v.BoundsRadius + wide + tall) continue; V3 c = v.BoundsCentre, d = c - foot; double up = M.Dot(d, u), side = (d - u * up).Len, w = 0, h = 0; for (int i = 0; i < 8; i++) { V3 q = v.ToWorld((i & 1) == 0 ? v.MinX : v.MaxX + 1, (i & 2) == 0 ? v.MinY : v.MaxY + 1, (i & 4) == 0 ? v.MinZ : v.MaxZ + 1) - c; double a = M.Dot(q, u); h = Math.Max(h, Math.Abs(a)); w = Math.Max(w, (q - u * a).Len); }
            if (side < w + wide + 1 && up + h > -2 && up - h < tall + 2) return true;
        }
        return false;
    }
    static Pose? OnLand(Demo d)
    {
        double e = Eyes.Len, tall = Math.Max(20, d.Tall + 4), wide = Math.Sqrt(d.Wide * d.Wide + d.Long * d.Long) / 2; bool rough = d.Home == Home.Land; for (int pass = 0; pass < (rough ? 2 : 1); pass++) foreach (var (foot, ahead) in Round(d, Far, 5))
            {   // level under all of it: a rocket on a step falls over; what has wheels stands on one, where there is nothing better
                double lo = 1e18, hi = -1e18; bool ok = true; foreach (V3 p in Under(d, foot, ahead, 1, 1.6)) { double t = Top(p, e + tall, e - 40); if (double.IsNaN(t)) { ok = false; break; } lo = Math.Min(lo, t); hi = Math.Max(hi, t); if (hi - lo > (pass == 0 ? .3 : 1.1)) { ok = false; break; } } if (!ok) continue;
                V3 at = M.Nrm(foot) * hi; if (Taken(at, wide, d.Tall)) continue; if (d.Run <= 0) return At(d, at, ahead);
                // (what rolls to take off: the way with the most level ground ahead, of those with level ground under all of it)
                V3 best = ahead, up = M.Nrm(at); double most = Level(at, ahead, d.Run); for (int i = 1; i < 16; i++) { V3 way = M.Rot(ahead, up, i * Math.PI / 8); double n = Level(at, way, d.Run); if (n > most && Under(d, foot, way, 1, 1.6).All(p => Math.Abs(Top(p, e + tall, e - 40) - hi) < .3)) { most = n; best = way; } }
                if (most < d.Run) fitted = $". ONLY {most:0} M OF LEVEL GROUND AHEAD, IT NEEDS SOME {d.Run:0} TO TAKE OFF: BUILD IT A RUNWAY, OR TAKE THE ONE THAT STARTS IN THE AIR"; return At(d, at, best);
            }
        return null;
    }
    /// <summary>How far the ground stays level from there that way (m, as far as it is loaded, at most so far): a wheel stops at a step of one block.</summary>
    public static double Level(V3 foot, V3 way, double most)
    {
        double r = foot.Len; for (double s = 1; s < most; s++) { V3 q = M.Nrm(foot + way * s) * r; double t = Top(q, r + 3, r - 3); if (double.IsNaN(t) || Math.Abs(t - r) > .6) return s - 1; } return most;
    }
    /// <summary>How deep it lies in a liquid so heavy: the boats' own hulls, a submarine with its deck awash.</summary>
    static double Draught(Demo d, double rho) => d.Name == "Submarine" ? 3.5 : Math.Min(d.Tall, d.Mass / (rho * d.Wide * (d.Long - 2)));
    static Pose? OnWater(Demo d)
    {
        double e = Eyes.Len, wide = Math.Sqrt(d.Wide * d.Wide + d.Long * d.Long) / 2; double foot0 = 0; if (d.Name == "Submarine" && PlanetTerrain.Ocean && PlanetTerrain.IceOver(M.Nrm(Eyes), out _, out foot0, out _) > 1 && e - World.R < foot0 + 60)
        {   // by a sea shut in under the ice: in it, clear of the ice over it
            foreach (var (foot, ahead) in Round(d, 60, 15)) { V3 u = M.Nrm(foot); if (PlanetTerrain.IceOver(u, out _, out double top, out double floor) <= 0 || top - floor < d.Tall + 30) continue; V3 at = u * (World.R + Math.Min(top, foot0) - d.Tall - 20); if (!Taken(at, wide, d.Tall)) return At(d, at, ahead, 0, 1000); }
        }
        foreach (var (foot, ahead) in Round(d, FarWater, 15))
        {
            if (!Buoyancy.Probe(foot, e + 15, e - 80, out double surf, out int liq)) continue; double rho = LiquidDensity[liq], deep = Draught(d, rho); bool ok = true; foreach (V3 p in Under(d, foot, ahead, 2, 4)) { V3 u = M.Nrm(p); int Is(double r) => BlockAccess.GetAt(u.X * r, u.Y * r, u.Z * r); if (!LIQ[Is(surf - deep - 1)] || !LIQ[Is(surf - .6)] || Is(surf + 1.2) != 0 || Is(surf + 4) != 0) { ok = false; break; } } if (!ok) continue;
            V3 at = M.Nrm(foot) * surf; if (!Taken(at, wide, d.Tall)) return At(d, at, ahead, deep, rho);
        }
        return null;
    }
    static List<Vessel> Flying(Demo d) { V3 e = Eyes, u = M.Nrm(e), f = Ahead(u); double g = Math.Max(World.R, e.Len); for (double s = 0; s <= 15000; s += 500) g = Math.Max(g, World.R + LandingSite.Far(M.Nrm(e + f * s), 30).h); /* (over the hills ahead) */ V3 at = u * (g + d.High); var l = d.Build(At(d, at, f)); foreach (var v in l) { V3 c = v.ToWorld(v.CoM); v.Ey = M.Rot(v.Ey, v.Ex, d.Nose * Math.PI / 180); v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = c - v.DirToWorld(v.CoM); } foreach (var v in l) { v.Vel = f * d.Fast; v.Throttle = 1; v.Sas = true; } return l; }
    /// <summary>In space: where the player looks (in a seat: right of the ship as they see it, not behind it), as fast as they are.</summary>
    static List<Vessel> Beside(Demo d, V3 at, V3 vel)
    {
        double far = 30 + Math.Max(d.Long, Math.Max(d.Wide, d.Tall)) / 2 + (Pilot.Seated ? Pilot.V.BoundsRadius : PlayerPhysics.P.ride?.BoundsRadius ?? 0); V3 up = M.Nrm(at), look = Pilot.Seated ? Camera.C.rt : Camera.C.f, f = vel.Len > 1 ? vel - up * M.Dot(vel, up) : look - up * M.Dot(look, up); f = f.Len > .1 ? M.Nrm(f) : Along(up); V3 to = at; for (int i = 0; i < 40; i++, far += 40) { to = at + look * far; if (!Taken(to, d.Wide / 2 + d.Long / 2, d.Tall)) break; }
        var l = d.Orbit != null ? d.Orbit(up, f, at.Len - World.R) : d.Build(new Pose(to, M.Cross(f, up * -1), f, up * -1, 1000));
        V3 off = to - l[0].BoundsCentre; if (l.Select(Bearings.Of).FirstOrDefault(q => q != null) is { } b)
        {   // a turning station: both its halves moved and sped up alike, it goes on turning (it took half a minute to spin up while it was built: it is that far on its way)
            foreach (var v in l) v.Pos += off; V3 com = (b.Spine.ToWorld(b.Spine.CoM) * b.Spine.Mass + b.Ring.ToWorld(b.Ring.CoM) * b.Ring.Mass) / (b.Spine.Mass + b.Ring.Mass), dv = Turning.Against(com, vel) - b.Vcom; foreach (var v in l) { v.Vel += dv; v.Rail = null; } b.Vcom += dv; return l;
        }
        foreach (var v in l) { v.Pos += off; v.Vel = Turning.Against(v.ToWorld(v.CoM), vel); v.AngVel = Turning.W * -1; v.Rail = null; v.Asleep = false; } return l;
    }
}
