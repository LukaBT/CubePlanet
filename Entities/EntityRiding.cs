namespace CubePlanet;

/// <summary>
/// Entities aboard a vessel and in space (VESSELS.md section 14). An item dropped on a vessel (a block broken there, Q aboard) rides it:
/// its position and velocity are kept in the vessel's grid (<see cref="Entity.LPos"/>, <see cref="Entity.LVel"/>), it falls with the gravity
/// felt there (none in orbit: it floats, slowed by the cabin's air) and collides with the vessel's blocks, so it moves along with the ship
/// at any speed. Out of the vessel's bounds it flies on its own with the velocity it had. High above the land (no block grid there) an
/// entity coasts on its own trajectory under the planet's gravity and boards a vessel it comes close to and slow against, like the player.
/// </summary>
public static class EntityRiding
{
    /// <summary>Below this felt gravity (m/s^2) things float; out of the bounds by this much (m) they leave; slower than this (m/s) against a
    /// vessel they board it; the pop a broken block's items get while floating (m/s).</summary>
    public const double Weightless = .3, Reach = 1.5, BoardSpeed = 4, FloatPop = .6;

    static V3 Ax(int a) => a == 0 ? new V3(1, 0, 0) : a == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1);
    static V3 Loc(Vessel v, V3 w) => new(M.Dot(w, v.Ex), M.Dot(w, v.Ey), M.Dot(w, v.Ez));
    static V3 With(V3 v, int a, double x) => a == 0 ? new V3(x, v.Y, v.Z) : a == 1 ? new V3(v.X, x, v.Z) : new V3(v.X, v.Y, x);
    /// <summary>The entity's up in the vessel's grid (local unit axis).</summary>
    public static V3 LocalUp(Entity e) => Ax(e.RideAxis) * e.RideSign;
    /// <summary>Is it high above all land (no block grid there: it never counts as loaded)?</summary>
    public static bool InSpace(Entity e) => e.Ride == null && e.Pos.Len - R > HMAX + 16;

    /// <summary>Puts e aboard v at its current world position and velocity.</summary>
    public static void Board(Entity e, Vessel v)
    {
        V3 vel = e.Vel; e.Ride = v; e.LPos = v.ToLocal(e.Pos); e.PrevL = e.LPos; e.LVel = Loc(v, vel - Vessels.PointVel(v, e.Pos));
        e.RideAxis = 1; e.RideSign = 1; e.OnGround = false; e.Rail = null;
        V3 felt = Loc(v, VesselPhysics.FeltAt(v, e.Pos)); if (felt.Len >= Weightless) Orient(e, felt);
    }
    /// <summary>Off the vessel: a free entity at the same place and velocity.</summary>
    public static void Leave(Entity e)
    {
        if (e.Ride is not { } v) return;
        if (Vessels.All.Contains(v)) { e.Pos = v.ToWorld(e.LPos); e.Vel = Vessels.PointVel(v, e.Pos) + v.DirToWorld(e.LVel); }
        e.Ride = null; e.PrevPos = e.Pos; e.LVel = new V3();
    }
    static void Orient(Entity e, V3 felt)
    {
        int a = Math.Abs(felt.X) >= Math.Abs(felt.Y) && Math.Abs(felt.X) >= Math.Abs(felt.Z) ? 0 : Math.Abs(felt.Y) >= Math.Abs(felt.Z) ? 1 : 2;
        e.RideAxis = a; e.RideSign = felt[a] > 0 ? -1 : 1;
    }

    /// <summary>Item stacks popping out of a vessel cell: they ride the vessel.</summary>
    public static void DropAt(Vessel v, int x, int y, int z, IEnumerable<ItemStack> stacks)
    {
        V3 c = new(x + .5, y + .5, z + .5), felt = Loc(v, VesselPhysics.FeltAt(v, v.ToWorld(c))); bool floating = felt.Len < Weightless;
        foreach (var s in stacks)
        {
            if (s == null || s.IsEmpty) continue;
            for (int left = s.Count; left > 0;)
            {
                int n = Math.Min(left, s.MaxStack); left -= n;
                var e = Entities.DropItem(new ItemStack(s.Item, n, s.State), v.ToWorld(c), Vessels.PointVel(v, v.ToWorld(c)), Entities.BlockDropDelay); if (e == null) return;
                Board(e, v);
                V3 up = LocalUp(e), r = new(Entities.Rng.NextDouble() - .5, Entities.Rng.NextDouble() - .5, Entities.Rng.NextDouble() - .5);
                e.LPos = c - up * .3 + (r - up * M.Dot(r, up)) * .5; e.PrevL = e.LPos;
                e.LVel = floating ? M.Nrm(r) * FloatPop : (r - up * M.Dot(r, up)) * 2.4 + up * (2 + Entities.Rng.NextDouble() * 1.5);
                Sync(e);
            }
        }
    }

    /// <summary>The world position from the vessel's current place (every frame: the vessel moves between the entity's ticks).</summary>
    public static void Sync(Entity e) { if (e.Ride is { } v) { e.Pos = v.ToWorld(e.LPos); e.Vel = Vessels.PointVel(v, e.Pos) + v.DirToWorld(e.LVel); } }

    /// <summary>Does a box (feet at local point f, hw half wide, h tall along the entity's up) overlap a block of the vessel?</summary>
    static bool Col(Vessel v, Entity e, V3 f, double hw, double h)
    {
        V3 u = LocalUp(e), a1 = Ax((e.RideAxis + 1) % 3), a2 = Ax((e.RideAxis + 2) % 3);
        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = 0; k <= 2; k++)
                {
                    V3 q = f + a1 * (i * hw) + a2 * (j * hw) + u * (.01 + k * (h - .02) / 2);
                    int x = (int)Math.Floor(q.X), y = (int)Math.Floor(q.Y), z = (int)Math.Floor(q.Z), id = v.Get(x, y, z);
                    if (id != 0 && Collides(id, HASVAR[id] ? v.StateAt(x, y, z) : 0, q.X - x, q.Y - y, q.Z - z)) return true;
                }
        return false;
    }

    /// <summary>One tick aboard: felt gravity, the cabin air's drag, collisions with the vessel's blocks, leaving its bounds.</summary>
    public static void Step(Entity e, double dt)
    {
        var v = e.Ride; if (v == null) return;
        if (!Vessels.All.Contains(v)) { e.Ride = null; e.Vel = new V3(); return; } // the vessel went (put back into the planet): stays where it was
        var d = e.Def; double hw = e.HalfW * .9, h = d.Height;
        V3 felt = Loc(v, VesselPhysics.FeltAt(v, v.ToWorld(e.LPos)));
        bool floating = felt.Len < Weightless;
        if (!floating) { int a0 = e.RideAxis, s0 = e.RideSign; Orient(e, felt); if ((a0, s0) != (e.RideAxis, e.RideSign) && Col(v, e, e.LPos, hw, h)) (e.RideAxis, e.RideSign) = (a0, s0); }
        // the air around it slows it (none in a vacuum: it drifts on)
        var cell = v.At((int)Math.Floor(e.LPos.X), (int)Math.Floor(e.LPos.Y), (int)Math.Floor(e.LPos.Z));
        double air = Math.Clamp(Atmosphere.At(cell).Bar, 0, 1);
        V3 lv = e.LVel, u = LocalUp(e);
        if (d.Gravity) lv += felt * dt;
        double vu = M.Dot(lv, u); V3 vh = lv - u * vu;
        vh *= Math.Exp(-(d.Drag * air + (e.OnGround && !floating ? d.Friction : 0)) * dt); vu *= Math.Exp(-d.Drag * air * dt);
        lv = vh + u * vu;
        bool blocked = false, down = false;
        for (int a = 0; a < 3; a++)
        {
            double dd = lv[a] * dt; if (Math.Abs(dd) < 1e-12) continue;
            V3 np = e.LPos + Ax(a) * dd;
            if (!Col(v, e, np, hw, h)) { e.LPos = np; continue; }
            double lo = 0, hi = 1; for (int j = 0; j < 6; j++) { double m = (lo + hi) / 2; if (Col(v, e, e.LPos + Ax(a) * (dd * m), hw, h)) hi = m; else lo = m; }
            e.LPos += Ax(a) * (dd * lo); blocked = true;
            if (a == e.RideAxis && Math.Sign(dd) == -e.RideSign) down = true;
            lv = With(lv, a, floating ? -lv[a] * .3 : 0); // floating things bounce off the walls a little
        }
        e.OnGround = !floating && (down || Col(v, e, e.LPos - u * .03, hw, h));
        if (e.OnGround && lv.Len2 < 1e-4) lv = new V3();
        e.LVel = lv; e.Blocked = blocked; e.HitWall = blocked && !down; e.InLiquid = false;
        V3 w = v.ToWorld(e.LPos);
        if (!Riding.Near(v, w, Reach)) { Sync(e); Leave(e); return; }
        Sync(e);
    }

    /// <summary>One tick in space (above all land): its own orbit; boards a vessel it is inside the bounds of and slow against.</summary>
    public static void SpaceStep(Entity e, double dt)
    {
        if (VesselPhysics.OnRails(e.Pos, 2)) Kepler.Advance(ref e.Rail, ref e.Pos, ref e.Vel, new V3(), dt, VesselPhysics.RailMu);
        else { e.Rail = null; e.Vel += VesselPhysics.GravityAt(e.Pos) * dt; e.Pos += e.Vel * dt; }
        foreach (var v in Vessels.All)
        {
            if ((v.BoundsCentre - e.Pos).Len > v.BoundsRadius + 2 || !Riding.Near(v, e.Pos, .5)) continue;
            if ((e.Vel - Vessels.PointVel(v, e.Pos)).Len > BoardSpeed) continue;
            Board(e, v); e.PrevL = e.LPos; return;
        }
    }
}
