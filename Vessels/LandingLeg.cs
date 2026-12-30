namespace CubePlanet;

/// <summary>
/// Landing Leg (VESSELS.md section 29): a leg folded against a vessel's hull that comes out <see cref="Length"/> m along its facing (its
/// north face: placed on a rocket's bottom edge facing down) as a strut and a foot pad, so the vessel stands on a wide base: on its engines
/// alone a landed Starship (a base 7 m across under 50 m) balanced on one corner and then another and never settled. Right click: out / in.
/// The landing autopilot puts them out for its landing burn. They only come out into empty cells (into the ground: as far as there is room).
/// The struts' and the foot's mass is in the leg's.
/// <para>Each reaches down to the ground under it (<see cref="Level"/>): over a step of the blocky ground a leg comes out farther, by up to
/// <see cref="Reach"/> m more, so the vessel stands upright. With legs all the same, a foot on a step of one block leaned the Starship 6 degrees, and
/// on Mars 9 (it tips over at about 10: its centre of mass 21 m over feet 3.5 m from its middle).</para>
/// </summary>
public sealed class LandingLegBehavior : BlockBehavior
{
    /// <summary>How far a leg comes out (m), and how much farther it may to reach the ground under it.</summary>
    public const int Length = 3, Reach = 4;
    /// <summary>A kind of leg (its definition's "landing_leg"): how far it comes out, how much farther it can, and how far to the side first, away from the hull: a small lander, tall for its width, stands on feet well outside it.</summary>
    public readonly record struct Kind(int Length, int Reach, int Wide);
    static Kind Of(Vessel v, int x, int y, int z) => DEFS[v.Get(x, y, z)]?.Vessel?.Leg ?? new Kind(Length, Reach, 0);
    static bool Part(Vessel v, int x, int y, int z) { int id = v.Get(x, y, z); return id != 0 && (id == Strut || id == Foot); }
    /// <summary>The way a leg that goes to the side first goes: where it is out, else away from what it is fixed to, and of those ways the one that leads farthest from the vessel's middle.</summary>
    static (int x, int y, int z) Side(Vessel v, int x, int y, int z)
    {
        var (dx, dy, dz) = Dir(v, x, y, z); var best = (0, 0, 0); double far = double.MinValue; V3 mid = new V3(x + .5, y + .5, z + .5) - v.CoM;
        for (int k = 0; k < 6; k++)
        {
            int a = DX[k], b = DY[k], c = DZ[k]; if (a * dx + b * dy + c * dz != 0) continue; if (Part(v, x + a, y + b, z + c) && Dir(v, x + a, y + b, z + c) == (a, b, c)) return (a, b, c);
            if (v.Get(x - a, y - b, z - c) == 0 || Part(v, x - a, y - b, z - c)) continue; double q = mid.X * a + mid.Y * b + mid.Z * c; if (q > far) { far = q; best = (a, b, c); }
        }
        return best;
    }
    /// <summary>The cell its downward part starts from: its own, or the one to the side.</summary>
    static (int x, int y, int z) Knee(Vessel v, int x, int y, int z) { int w = Of(v, x, y, z).Wide; if (w == 0) return (x, y, z); var (a, b, c) = Side(v, x, y, z); return (x + a * w, y + b * w, z + c * w); }
    static int Facing(int id, (int x, int y, int z) d) { var f = DEFS[id].State.Find("facing"); string n = d switch { (1, 0, 0) => "east", (-1, 0, 0) => "west", (0, 1, 0) => "up", (0, -1, 0) => "down", (0, 0, 1) => "south", _ => "north" }; return f == null ? 0 : (int)f.With(0, Math.Max(0, Array.IndexOf(f.Values, n))); }
    static int Strut => GameAssets.BlockReg.Id("landing_leg_strut");
    static int Foot => GameAssets.BlockReg.Id("landing_leg_foot");
    public override bool Usable => true;
    public override bool OnUse(BlockPos p, int id, int state)
    {
        if (p.V == 0 || p.Vessel is not { } v) { UI.Note("Landing legs work on vessels", 2); return true; }
        UI.Note(Set(v, p.X, p.Y, p.Z, !Deployed(v, p.X, p.Y, p.Z)), 2); return true;
    }
    static (int x, int y, int z) Dir(Vessel v, int x, int y, int z)
    {
        V3 n = VesselPhysics.NorthDir(DEFS[v.Get(x, y, z)], v.StateAt(x, y, z));
        return ((int)Math.Round(n.X), (int)Math.Round(n.Y), (int)Math.Round(n.Z));
    }
    /// <summary>Is the leg at (x, y, z) out?</summary>
    public static bool Deployed(Vessel v, int x, int y, int z)
    {
        if (Of(v, x, y, z).Wide > 0) { var (a, b, c) = Side(v, x, y, z); return Part(v, x + a, y + b, z + c); } var (dx, dy, dz) = Dir(v, x, y, z); return Part(v, x + dx, y + dy, z + dz);
    }
    /// <summary>Puts the leg at (x, y, z) out (struts and a foot into the empty cells along its facing, up to `length` m) or in; what it did.</summary>
    public static string Set(Vessel v, int x, int y, int z, bool deploy, int length = 0)
    {
        var (dx, dy, dz) = Dir(v, x, y, z); int st = v.StateAt(x, y, z), strut = Strut, foot = Foot; var kind = Of(v, x, y, z); if (length <= 0) length = kind.Length; var side = kind.Wide > 0 ? Side(v, x, y, z) : (x: 0, y: 0, z: 0); int kx = x + side.x * kind.Wide, ky = y + side.y * kind.Wide, kz = z + side.z * kind.Wide;
        if (deploy)
        {
            if (Deployed(v, x, y, z)) return "The landing leg is out";
            for (int i = 1; i <= kind.Wide; i++) if (side == (0, 0, 0) || v.Get(x + side.x * i, y + side.y * i, z + side.z * i) != 0) return "No room for the landing leg to come out";
            int n = 0; while (n < length && v.Get(kx + dx * (n + 1), ky + dy * (n + 1), kz + dz * (n + 1)) == 0) n++;
            if (n == 0) return "No room for the landing leg to come out";
            for (int i = 1; i <= kind.Wide; i++) v.Set(x + side.x * i, y + side.y * i, z + side.z * i, strut, Facing(strut, side));
            for (int i = 1; i <= n; i++) v.Set(kx + dx * i, ky + dy * i, kz + dz * i, i == n ? foot : strut, st);
            Sounds.Play("leg", v.ToWorld(v.Point(x + .5, y + .5, z + .5)), 92, v, 82); return $"Landing leg out ({n} m)";
        }
        int k = 0;
        for (int i = 1; i <= kind.Length + kind.Reach; i++) { if (!Part(v, kx + dx * i, ky + dy * i, kz + dz * i)) break; v.Set(kx + dx * i, ky + dy * i, kz + dz * i, 0); k++; }
        for (int i = 1; i <= kind.Wide; i++) if (Part(v, x + side.x * i, y + side.y * i, z + side.z * i)) { v.Set(x + side.x * i, y + side.y * i, z + side.z * i, 0); k++; }
        if (k > 0) Sounds.Play("leg", v.ToWorld(v.Point(x + .5, y + .5, z + .5)), 92, v, 82, .9); return k > 0 ? "Landing leg in" : "The landing leg is in";
    }
    /// <summary>All of a vessel's landing legs out (or in); how many moved. Out, they reach down to the ground if it is under them (<see cref="Level"/>).</summary>
    public static int SetAll(Vessel v, bool deploy)
    {
        int n = 0;
        foreach (var (x, y, z, id, _) in v.Made().ToList())
            if (BEH[id] is LandingLegBehavior && Deployed(v, x, y, z) != deploy && Set(v, x, y, z, deploy).StartsWith("Landing leg")) n++;
        if (deploy && n > 0) Level(v);
        return n;
    }
    /// <summary>How far the leg at (x, y, z) is out (m: its struts and foot).</summary>
    public static int Out(Vessel v, int x, int y, int z)
    {
        var (dx, dy, dz) = Dir(v, x, y, z); int k = 0; var kind = Of(v, x, y, z); var (kx, ky, kz) = Knee(v, x, y, z);
        while (k < kind.Length + kind.Reach && Part(v, kx + dx * (k + 1), ky + dy * (k + 1), kz + dz * (k + 1))) k++;
        return k;
    }
    /// <summary>
    /// Each of a vessel's legs that are out made as long as its foot needs to reach the ground under it when the vessel stands upright (its legs'
    /// facing straight down): the leg over the highest ground <see cref="Length"/>, one over ground a block lower a metre more, at most
    /// <see cref="Reach"/> more. The ground is the planet's blocks straight under each leg (looked for down to <see cref="Look"/> m under its foot);
    /// a leg facing another way than most, or one with no ground under it, is left as it is. over: where it will come down (its centre of mass over
    /// it), when it is not there yet; else where it is. standing: a foot is on the ground already: those still in the air only come out farther, down to it, none is drawn in.
    /// How many legs changed.
    /// </summary>
    public static int Level(Vessel v, V3? over = null, bool standing = false)
    {
        var legs = v.Made().Where(c => BEH[c.id] is LandingLegBehavior && Deployed(v, c.x, c.y, c.z)).Select(c => (c.x, c.y, c.z, d: Dir(v, c.x, c.y, c.z))).ToList();
        if (legs.Count < 2) return 0;
        var down = legs.GroupBy(l => l.d).OrderByDescending(g => g.Count()).First().Key; legs = legs.Where(l => l.d == down).ToList(); if (legs.Count < 2) return 0;
        V3 dl = new(down.Item1, down.Item2, down.Item3), com = v.ToWorld(v.CoM), up = M.Nrm(com), w = M.Nrm(v.DirToWorld(dl * -1)); var need = new double[legs.Count];
        // (where each leg's root will be when it stands upright, its legs straight down: turned about its centre of mass, its heading kept. Measured
        // tilted, a root 21 m under it was 4.6 m beside that, over a pad's edge: on a flat pad the legs came out unlike and it stood 6 degrees over)
        V3 k = M.Cross(w, up); double sn = k.Len, cs = M.Dot(w, up); if (sn > 1e-9) k = k / sn;
        V3 shift = over is { } o ? (o - com) - up * M.Dot(o - com, up) : new V3(); // (still on its way there: the ground where its feet will be)
        V3 Upright(V3 o) => sn <= 1e-9 ? o : o * cs + M.Cross(k, o) * sn + k * (M.Dot(k, o) * (1 - cs));
        for (int i = 0; i < legs.Count; i++)
        {   // (along the vessel's own down: how far its leg's root is from the ground under it, upright)
            var (x, y, z) = Knee(v, legs[i].x, legs[i].y, legs[i].z); V3 root = com + shift + Upright(v.ToWorld(new V3(x + .5, y + .5, z + .5) + dl * .5) - com); double here = M.Dot(root, up), ground = double.NaN;
            V3 e1 = M.Nrm(M.Cross(up, Math.Abs(M.Dot(v.Ez, up)) < .7 ? v.Ez : v.Ex)) * Half, e2 = M.Cross(up, e1);
            for (double t = 0; t < Length + Reach + Look && double.IsNaN(ground); t += .1) for (int c = 0; c < 5; c++) { V3 q = root - up * t + (c == 0 ? new V3() : e1 * ((c & 1) * 2 - 1) + e2 * ((c & 2) - 1)); if (Collision.TerrainSolidAt(q.X, q.Y, q.Z)) { ground = here - t; break; } } // (under all of its foot, the highest: a corner of one on a ledge a block higher than its middle, and the others hung in the air)
            if (double.IsNaN(ground)) return 0; // (no ground under it near enough: as they are)
            need[i] = -M.Dot(new V3(x, y, z), dl) - ground; // (its root's height upright, over the ground under it: any common shift is the vessel's)
        }
        double least = need.Min(); int changed = 0; double held = standing ? Enumerable.Range(0, legs.Count).Min(i => need[i] - Out(v, legs[i].x, legs[i].y, legs[i].z)) : 0;
        for (int i = 0; i < legs.Count; i++)
        {
            var (x, y, z, _) = legs[i]; var kind = Of(v, x, y, z); int has = Out(v, x, y, z), want = standing ? Math.Min(kind.Length + kind.Reach, has + (int)Math.Floor(need[i] - has - held + .1)) : kind.Length + (int)Math.Clamp(Math.Round(need[i] - least), 0, kind.Reach);
            if (has == want || standing && want < has) continue;
            Set(v, x, y, z, false); Set(v, x, y, z, true, want); changed++;
        }
        if (changed > 0) v.RecomputeBounds(); // (a leg drawn in: its lowest point is no longer the vessel's)
        return changed;
    }
    /// <summary>Half a foot, and a little (m).</summary>
    const double Half = .55;
    /// <summary>How far under a leg's longest reach the ground is looked for (m).</summary>
    public const double Look = 80;
    public override string Describe(BlockEntity e) => "LANDING LEG (RIGHT CLICK: OUT / IN)";
}
