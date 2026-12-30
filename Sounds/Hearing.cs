namespace CubePlanet;

/// <summary>
/// How a sound gets from where it is made to one's ears (SOUNDS.md). One rule for all of them:
/// <list type="bullet">
/// <item><b>Through the air</b>: weaker with the distance, and as strong as the air at both ends lets it be: its density times its speed of sound. None on the Moon, faint on Mars, strong on Venus. The air swallows high notes on the way.</item>
/// <item><b>Through walls</b>: the heavier what is between, the weaker and duller. In the same air it also finds a way round.</item>
/// <item><b>Through the hull</b>: aboard, a ship's own engines, pumps and knocks are heard with no air outside at all, as long as one is in its air or touches it.</item>
/// </list>
/// Levels are in dB (of 20 micropascal), a metre from what makes the sound, in air as on Earth.
/// </summary>
public static class Hearing
{
    /// <summary>The ears: where they are, moving how, in which ship, room and air (Z: how well it carries sound, Earth's 1; Speed: of sound in it, m/s).</summary>
    public static V3 At, Vel; public static Vessel Ship; public static GasRoom Room; public static double Z, Speed, Bar, Open = 1, Roof; public static bool Wet, Touch, Indoors, Body;
    static double look;
    /// <summary>Earth's air: density times the speed of sound.</summary>
    const double Earth = 1.204 * 343;
    public static (double z, double c) Carries(Atmosphere.Air a) { double d = a.Density; if (a.Bar < 1e-6 || d <= 0) return (0, 343); double c = Math.Sqrt(1.36 * a.Bar * 1e5 / d); return (d * c / Earth, c); }
    static double Db(double k) => k <= 0 ? -300 : 10 * Math.Log10(k);

    /// <summary>The cell a world point is in: a ship's, or the planet's.</summary>
    static BlockPos? Cell(V3 w, Vessel v) { if (v != null) { v.CellAtLocal(v.ToLocal(w), out int x, out int y, out int z); return v.At(x, y, z); } return BlockPos.TryAt(w.X, w.Y, w.Z, out var p) && p.Loaded ? p : null; }
    /// <summary>The closed room a point is in, or beside (a machine's own cell is no room's): the listener's rather than another.</summary>
    static GasRoom RoomAt(V3 w, Vessel v, GasRoom rather = null)
    {
        if (!GasRooms.Any || Cell(w, v) is not { } p) return null; GasRoom Of(BlockPos q) => GasRooms.Around(q) is { Leaking: false } r ? r : null; var here = Of(p); if (here != null || p.Id == 0) return here;
        GasRoom any = null; foreach (var (x, y, z) in Six) if (p.TryOffset(x, y, z, out var q) && Of(q) is { } r) { if (r == rather) return r; any ??= r; } return any;
    }
    /// <summary>Is a point in the closed room one is in oneself?</summary>
    internal static bool SameRoom(V3 w, Vessel v) => Room != null && RoomAt(w, v, Room) == Room;
    internal static readonly (int, int, int)[] Six = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
    /// <summary>The air at a point: its room's, else the planet's there. A room that is leaking is as thin as it has become.</summary>
    static Atmosphere.Air AirAt(V3 w, Vessel v) { if (GasRooms.Any && Cell(w, v) is { } p && GasRooms.Around(p) is { Cells: not null } r) return new(r.Bar, r.Temp, r.Mol > 0 ? r.Gas : 0, true, r.Mol > 0 ? r.C.GasComp() : null); return Atmosphere.Outside(w.Len); }

    /// <summary>Each frame, after the camera: the player's own ears, wherever the picture is taken from; the free camera's place when there is no player.</summary>
    public static void Listen(double dt)
    {
        var P = PlayerPhysics.P; Body = P.on || Pilot.Seated; V3 up; if (Pilot.Seated) { var v = Pilot.V; Ship = v; At = v.ToWorld(v.Point(Pilot.PX + .5, Pilot.PY + .7, Pilot.PZ + .5)); Vel = Vessels.PointVel(v, At); Touch = true; up = M.Nrm(At); }
        else if (P.on && P.ready)
        {
            Ship = P.ride; up = P.ride != null ? P.ride.DirToWorld(Riding.UpLocal) : M.Nrm(P.p); At = P.p + up * PlayerPhysics.EYE; Vel = P.ride != null ? Riding.WorldVel() : P.space ? P.vel : P.fly ? new V3() : P.vh + up * P.vu; Touch = P.ride != null && Riding.Ground;
        }
        else { Ship = P.ride; At = new(C.x, C.y, C.z); Vel = P.ride != null ? Vessels.PointVel(P.ride, At) : new V3(); Touch = false; up = M.Nrm(At); }
        look -= dt; if (look > 0) return; look = .1; Room = RoomAt(At, Ship); var air = AirAt(At, Ship); (Z, Speed) = Carries(air); Bar = air.Bar; Indoors = Room != null;
        Wet = Blocks.Wet(Hearing.Block(At.X, At.Y, At.Z)) && !Buoyancy.DryAt(At) || GasRooms.PoolAt(At) > 0; if (Wet) (Z, Speed) = (1, 1480); Around(up);
    }
    static int turn; static readonly double[] free = new double[12]; static double roof;
    /// <summary>How open it is round the ears (a wall, a cave, a wood keep the wind off): a few looks each time, twelve ways in all; and what is over one (kg a square metre).</summary>
    static void Around(V3 up)
    {
        V3 e = M.Nrm(M.Cross(Math.Abs(up.Y) < .95 ? new V3(0, 1, 0) : new V3(1, 0, 0), up)), n = M.Cross(up, e); for (int k = 0; k < 4; k++, turn = (turn + 1) % 12) { double a = turn * Math.PI / 6; free[turn] = Matter(At, At + (e * Math.Cos(a) + n * Math.Sin(a) + up * .25) * 14, null) < 2 ? 1 : 0; }
        if (turn == 0) { roof = Matter(At, At + up * 45, null); if (roof > 2 && free.Sum() == 0 && Matter(At, At + (up + e) * 25, null) > 2 && Matter(At, At + (up - e) * 25, null) > 2) roof += 1e5; } Roof = roof; Open = free.Sum() / 12; // (underground: no rain is heard)
    }
    public static void Fresh() { look = 0; turn = 0; roof = Roof = 0; Array.Fill(free, 1); }

    /// <summary>The block at a world point, only where the land is there already (0 elsewhere): asking the world itself makes land that is not, up to a second of work.</summary>
    internal static int Block(double x, double y, double z) => BlockPos.TryAt(x, y, z, out var p) && p.Loaded ? p.Id : 0;
    static bool[] gap; // (what can stand open: doors and hatches. A parachute's "open" is a number, how far it is)
    /// <summary>What stands on the straight line between two points (kg a square metre): the first 24 m from the ears and the last 10 before the source. An open door is nothing.</summary>
    static double Matter(V3 a, V3 b, Vessel of)
    {
        if (gap == null || gap.Length != DEFS.Length) { gap = new bool[DEFS.Length]; for (int i = 1; i < DEFS.Length; i++) gap[i] = DEFS[i]?.State.Find("open") is { Type: "boolean", Packed: true }; }
        V3 d = b - a; double len = d.Len; if (len < 1) return 0; d = d / len; const double S = .5; double sum = 0; List<Vessel> near = null; foreach (var v in Vessels.All) { V3 m = v.ToWorld(v.CoM) - a; double t = Math.Clamp(M.Dot(m, d), 0, len); if ((m - d * t).Len < v.BoundsRadius * 1.6 + 2) (near ??= new()).Add(v); }
        for (double s = .6; s < len - .8; s += S)
        {
            if (s > 24 && s < len - 10) s = len - 10; V3 p = a + d * s; int id = Hearing.Block(p.X, p.Y, p.Z), st = 0; if (id > 0 && !LIQ[id]) { if (gap[id] && BlockPos.TryAt(p.X, p.Y, p.Z, out var c)) st = c.State; Count(id, st); }
            if (near != null) foreach (var v in near) { v.CellAtLocal(v.ToLocal(p), out int x, out int y, out int z); if (v.Get(x, y, z) is > 0 and var i && !LIQ[i]) Count(i, gap[i] ? v.StateAt(x, y, z) : 0); }
            if (sum > 4e4) break;
        }
        return sum; void Count(int id, int st) { if (DEFS[id] is not { } q || gap[id] && q.State.Find("open").Index((uint)st) != 0) return; sum += q.Mass * S; }
    }

    /// <summary>What lies between a source and the ears: worked out now and then, kept with each sound that lasts.</summary>
    public struct Way { public double Z, C, Loss, Cut, Next; public bool Same, Any; }
    static Way Find(V3 from, Vessel ship)
    {
        var w = new Way { Any = true, Cut = 20000 }; var room = RoomAt(from, ship, Room); (w.Z, w.C) = Carries(AirAt(from, ship)); if (room != null) (w.Z, w.C) = Carries(new(room.Bar, room.Temp, room.Mol > 0 ? room.Gas : 0, true, room.Mol > 0 ? room.C.GasComp() : null));
        bool wet = Cell(from, null) is { } c && Blocks.Wet(c.Id) && !Buoyancy.DryAt(from); w.Same = room == Room; if (wet || Wet) { if (wet) (w.Z, w.C) = (1, 1480); if (wet != Wet) { w.Loss = 24; w.Cut = 600; } return w; }
        if (w.Z <= 0 || Z <= 0) return w; double m = Matter(At, from, ship), through = Math.Clamp(20 * Math.Log10(Math.Max(1, 60 * m)) - 47, 0, 46) + 8, dull = Math.Clamp(6000 / Math.Sqrt(Math.Max(1, m)), 170, 6000); if (m < 12) { if (!w.Same) { w.Loss = 3; w.Cut = 6000; } return w; }
        if (w.Same) { bool inside = Room != null; double round = inside ? 6 : 11; if (round < through) (through, dull) = (round, inside ? 3800 : 1500); } w.Loss = through; w.Cut = dull; return w;
    }

    /// <summary>What reaches the ears: how loud (dB), what is higher is lost (Hz), from where, and how much of it comes from there (0: from all round, as through the hull).</summary>
    public readonly record struct Heard(double Loud, double Cut, V3 From, double Side);
    /// <param name="air">dB a metre away in Earth's air.</param><param name="solid">The same through the hull (or what it stands on) of ship, for who is aboard.</param><param name="now">Seconds, for when to look again.</param>
    public static Heard Hear(V3 from, Vessel ship, double air, double solid, ref Way w, double now)
    {
        V3 d = from - At; double r = Math.Max(.6, d.Len), la = -300, ls = -300, ca = 20000, cs = 1500; bool hull = ship != null && ship == Ship && solid > 0;
        if (!w.Any || now >= w.Next) { w = air > 0 && Z > 0 ? Find(from, ship) : new Way { Any = true, C = 343, Cut = 20000 }; w.Next = now + .3 + .2 * Random.Shared.NextDouble(); }
        if (air > 0 && Z > 0 && w.Z > 0)
        {
            double near = r; if (Room != null && w.Same && !Wet) { double hall = Math.Max(1.5, .45 * Math.Cbrt(Room.Free)); near = 1 / Math.Sqrt(1 / (r * r) + 1 / (hall * hall)); } // (in a closed room it goes round and round: past some metres it gets no weaker)
            double km = r / 1000, thin = Math.Sqrt(1 / Math.Clamp(Bar, .01, 1)), eats = 5 * km * thin; ca = Math.Min(20000, 1000 * Math.Pow(10 / Math.Max(1e-4, eats), .6)); la = air - 20 * Math.Log10(near) + Db(w.Z * Z) - w.Loss - 1.2 * km * thin; ca = Math.Min(ca, w.Cut);
        }
        if (hull)
        {   // the hull shakes the air of its rooms; with no air it is felt through the boots
            ls = solid - 8 * Math.Log10(1 + r / 3); double inAir = Z <= 0 ? -300 : Math.Min(3, Db(Z)) - (Indoors ? 0 : 9), boots = Touch ? -15 : -300; if (inAir < boots) cs = 340; ls += Math.Max(inAir, boots); if (Wet) { ls -= 6; cs = 600; }
        }
        double pa = Math.Pow(10, la / 10), ps = Math.Pow(10, ls / 10), all = pa + ps; if (all < 1e-3) return new(-300, 20000, d / r, 0); double k = pa / all;
        return new(10 * Math.Log10(all), Math.Exp(Math.Log(Math.Max(20, ca)) * k + Math.Log(cs) * (1 - k)), d / r, k * Math.Min(1, r / 1.5));
    }
    /// <summary>From a level in dB to how much of a sound's own strength is played: a footstep and a rocket are 130 dB apart, more than loudspeakers and ears bear, so 10 dB are heard as some 3 or 4.</summary>
    public static double Gain(double db)
    {
        if (db < 12) return 0; double g = (db - 97) * .36; if (g > 0) g = 9 * Math.Tanh(g / 9); return Math.Pow(10, g / 20) * Math.Min(1, (db - 12) / 14);
    }
}
