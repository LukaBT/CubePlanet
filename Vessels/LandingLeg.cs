namespace CubePlanet;

/// <summary>
/// Landing Leg (VESSELS.md section 29): a leg folded against a vessel's hull that comes out <see cref="Length"/> m along its facing (its
/// north face: placed on a rocket's bottom edge facing down) as a strut and a foot pad, so the vessel stands on a wide base: on its engines
/// alone a landed Starship (a base 7 m across under 50 m) balanced on one corner and then another and never settled. Right click: out / in.
/// The landing autopilot puts them out for its landing burn. They only come out into empty cells (into the ground: as far as there is room).
/// The struts' and the foot's mass is in the leg's.
/// </summary>
public sealed class LandingLegBehavior : BlockBehavior
{
    public const int Length = 3;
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
        var (dx, dy, dz) = Dir(v, x, y, z); int id = v.Get(x + dx, y + dy, z + dz); return id != 0 && (id == Strut || id == Foot);
    }
    /// <summary>Puts the leg at (x, y, z) out (struts and a foot into the empty cells along its facing, up to Length) or in; what it did.</summary>
    public static string Set(Vessel v, int x, int y, int z, bool deploy)
    {
        var (dx, dy, dz) = Dir(v, x, y, z); int st = v.StateAt(x, y, z), strut = Strut, foot = Foot;
        if (deploy)
        {
            if (Deployed(v, x, y, z)) return "The landing leg is out";
            int n = 0; while (n < Length && v.Get(x + dx * (n + 1), y + dy * (n + 1), z + dz * (n + 1)) == 0) n++;
            if (n == 0) return "No room for the landing leg to come out";
            for (int i = 1; i <= n; i++) v.Set(x + dx * i, y + dy * i, z + dz * i, i == n ? foot : strut, st);
            return $"Landing leg out ({n} m)";
        }
        int k = 0;
        for (int i = 1; i <= Length; i++) { int id = v.Get(x + dx * i, y + dy * i, z + dz * i); if (id == 0 || id != strut && id != foot) break; v.Set(x + dx * i, y + dy * i, z + dz * i, 0); k++; }
        return k > 0 ? "Landing leg in" : "The landing leg is in";
    }
    /// <summary>All of a vessel's landing legs out (or in); how many moved.</summary>
    public static int SetAll(Vessel v, bool deploy)
    {
        int n = 0;
        foreach (var (x, y, z, id, _) in v.Cells().ToList())
            if (BEH[id] is LandingLegBehavior && Deployed(v, x, y, z) != deploy && Set(v, x, y, z, deploy).StartsWith("Landing leg")) n++;
        return n;
    }
    public override string Describe(BlockEntity e) => "LANDING LEG (RIGHT CLICK: OUT / IN)";
}
