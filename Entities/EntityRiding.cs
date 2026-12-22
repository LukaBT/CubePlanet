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
    /// <summary>The entity's up in the vessel's frame: in a ring (more than Riding.RingAxisClear from its axis) toward the axis wherever it
    /// is, as the player's; else one of the vessel's axes.</summary>
    public static V3 LocalUp(Entity e) => e.Ride is { } v && Riding.RingUp(v, e.LPos, out var u) ? u : Ax(e.RideAxis) * e.RideSign;
    /// <summary>In a ring, its up toward the axis (not one of the vessel's axes)?</summary>
    public static bool InRing(Entity e) => e.Ride is { } v && Riding.RingUp(v, e.LPos, out _);
    /// <summary>Two directions across the entity's up (vessel frame): in a ring along it and along its axis.</summary>
    public static (V3 a, V3 b) LocalSides(Entity e)
    {
        if (e.Ride is { } v && Riding.RingUp(v, e.LPos, out var u)) return (new V3(-u.Y, u.X, 0), new V3(0, 0, 1));
        return (Ax((e.RideAxis + 1) % 3), Ax((e.RideAxis + 2) % 3));
    }
    /// <summary>Is it high above all land (no block grid there: it never counts as loaded)?</summary>
    public static bool InSpace(Entity e) => e.Ride == null && e.Pos.Len - R > HMAX + 16;

    /// <summary>On the planet, standing on a vessel's blocks (one landed: in at its hatch, up its ramp): aboard it, so it goes where the vessel
    /// goes (an animal brought into a rocket flies with it).</summary>
    public static void BoardIfOn(Entity e)
    {
        if (e.Ride != null || !e.OnGround || Vessels.All.Count == 0) return;
        V3 up = EntityPhysics.Up(e.Pos);
        foreach (var v in Vessels.All) if (v.Count > 0 && Riding.Near(v, e.Pos, 0) && Riding.StandsOn(v, e.Pos, up)) { Board(e, v); return; }
    }
    /// <summary>Puts e aboard v at its current world position and velocity.</summary>
    public static void Board(Entity e, Vessel v)
    {
        V3 vel = e.Vel; e.Ride = v; e.LPos = v.ToLocal(e.Pos); e.PrevL = e.LPos; e.LVel = Loc(v, vel - Vessels.PointVel(v, e.Pos));
        if (e.Def.Behavior == "animal") { e.SetNum("natural", 0); AnimalBehavior.Forget(e); } // taken aboard: kept, not a wild one thinned out; its places were the world's
        e.RideAxis = 1; e.RideSign = 1; e.OnGround = false; e.Rail = null;
        V3 felt = Loc(v, VesselPhysics.FeltAt(v, e.Pos)); if (felt.Len >= Weightless) Orient(e, felt);
    }
    /// <summary>Off the vessel: a free entity at the same place and velocity.</summary>
    public static void Leave(Entity e)
    {
        if (e.Ride is not { } v) return;
        if (Vessels.All.Contains(v)) { e.Pos = v.ToWorld(e.LPos); e.Vel = Vessels.PointVel(v, e.Pos) + v.DirToWorld(e.LVel); }
        e.Ride = null; e.PrevPos = e.Pos; e.LVel = new V3();
        if (e.Def.Behavior == "animal") AnimalBehavior.Forget(e); // (its places were the vessel's)
    }
    static void Orient(Entity e, V3 felt)
    {
        int a = Math.Abs(felt.X) >= Math.Abs(felt.Y) && Math.Abs(felt.X) >= Math.Abs(felt.Z) ? 0 : Math.Abs(felt.Y) >= Math.Abs(felt.Z) ? 1 : 2;
        e.RideAxis = a; e.RideSign = felt[a] > 0 ? -1 : 1;
    }

    /// <summary>Item stacks popping out of a vessel cell: they ride the vessel.</summary>
    public static void DropAt(Vessel v, int x, int y, int z, IEnumerable<ItemStack> stacks)
    {
        V3 c = v.Point(x + .5, y + .5, z + .5), felt = Loc(v, VesselPhysics.FeltAt(v, v.ToWorld(c))); bool floating = felt.Len < Weightless; // (a ring cell's middle: on the ring, not its cell numbers)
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
        V3 u = LocalUp(e); var (a1, a2) = LocalSides(e);
        var br = Bearings.All.Count > 0 ? Bearings.Of(v) : null; Vessel other = br?.Other(v); bool nearPlane = false;
        if (br != null) { var (s0, rho0) = br.Where(v, f); nearPlane = Math.Abs(s0) < h + 1 && rho0 < Bearing.Seal + 1; }
        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = 0; k <= 2; k++)
                {
                    V3 q = f + a1 * (i * hw) + a2 * (j * hw) + u * (.01 + k * (h - .02) / 2);
                    if (v.SolidLocal(q)) return true; // straight cells and a ring's band
                    if (nearPlane && other.SolidLocal(other.ToLocal(v.ToWorld(q)))) return true; // the other half of a ring station's bearing
                }
        return false;
    }

    /// <summary>One tick aboard: felt gravity, the cabin air's drag, collisions with the vessel's blocks, leaving its bounds.</summary>
    public static void Step(Entity e, double dt, double stepUp = 0)
    {
        var v = e.Ride; if (v == null) return;
        if (!Vessels.All.Contains(v)) { e.Ride = null; e.Vel = new V3(); return; } // the vessel went (put back into the planet): stays where it was
        var d = e.Def; double hw = e.HalfW * .9, h = d.Height;
        V3 wl = v.ToWorld(e.LPos), felt = Loc(v, VesselPhysics.FeltAt(v, wl)); // resting there: what decides its floor and floating
        bool floating = felt.Len < Weightless;
        V3 feltMove = (v.AngVel + Turning.W).Len2 > 1e-18 ? Loc(v, VesselPhysics.FeltAt(v, wl, v.DirToWorld(e.LVel))) : felt; // moving as it does (Coriolis)
        if (!floating && !InRing(e)) { int a0 = e.RideAxis, s0 = e.RideSign; Orient(e, felt); if ((a0, s0) != (e.RideAxis, e.RideSign) && Col(v, e, e.LPos, hw, h)) (e.RideAxis, e.RideSign) = (a0, s0); }
        // the air around it slows it (none in a vacuum: it drifts on)
        v.CellAtLocal(e.LPos, out int cx, out int cy, out int cz); var cell = v.At(cx, cy, cz);
        double air = Math.Clamp(Atmosphere.At(cell).Bar, 0, 1);
        V3 lv = e.LVel, u = LocalUp(e);
        if (d.Gravity)
        {
            if (e.OnGround && !floating) { double gm = -M.Dot(feltMove, u); feltMove = -u * gm + Riding.Grip(feltMove + u * gm, gm); } // resting on a floor its grip holds
            lv += feltMove * dt;
        }
        double vu = M.Dot(lv, u); V3 vh = lv - u * vu;
        vh *= Math.Exp(-(d.Drag * air + (e.OnGround && !floating ? d.Friction : 0)) * dt); vu *= Math.Exp(-d.Drag * air * dt);
        lv = vh + u * vu;
        bool blocked = false, down = false;
        // the moves along three directions in turn: the vessel's axes, or in a ring its up and the floor's two ways (round the ring and
        // along its axis: the vessel's x and y both run into its curved floor, and a walk along it stopped dead each step)
        var (r1, r2) = LocalSides(e); bool ring = InRing(e);
        for (int a = 0; a < 3; a++)
        {
            V3 ax = ring ? (a == 0 ? r1 : a == 1 ? r2 : u) : Ax(a);
            double comp = M.Dot(lv, ax), dAll = comp * dt; if (Math.Abs(dAll) < 1e-12) continue;
            int n = (int)Math.Ceiling(Math.Abs(dAll) / Riding.MaxStep); double dd = dAll / n; // in steps under a plate's thickness: none falls through one
            for (int s = 0; s < n; s++)
            {
                V3 np = e.LPos + ax * dd;
                if (!Col(v, e, np, hw, h)) { e.LPos = np; continue; }
                // along a floor (across its up), standing on it: a curved floor (a ring's: a step along it goes into it by step^2 / 2r) or a
                // seam a few mm high is gone over, as the player's walk does (Riding.MaxStep); its gravity puts it back down
                if (e.OnGround && Math.Abs(M.Dot(ax, u)) < .5)
                {
                    bool over = false;
                    foreach (double lift in new[] { .01, .025, Riding.MaxStep }) if (!Col(v, e, np + u * lift, hw, h)) { e.LPos = np + u * lift; over = true; break; }
                    // an animal walking (stepUp: as high as it climbs on the planet) goes up onto a slab, a stair, a ledge
                    for (double lift = .05; !over && lift <= stepUp + 1e-9; lift += .05)
                    {
                        if (Col(v, e, e.LPos + u * lift, hw, h)) break; // no head room
                        if (!Col(v, e, np + u * lift, hw, h)) { e.LPos = np + u * lift; over = true; }
                    }
                    if (over) continue;
                }
                double lo = 0, hi = 1; for (int j = 0; j < 6; j++) { double m = (lo + hi) / 2; if (Col(v, e, e.LPos + ax * (dd * m), hw, h)) hi = m; else lo = m; }
                e.LPos += ax * (dd * lo); blocked = true;
                if (M.Dot(ax, u) * Math.Sign(dd) < -.5) down = true; // stopped moving down (in a ring: the axis the move is mostly along)
                lv += ax * ((floating ? -comp * .3 : 0) - comp); // floating things bounce off the walls a little
                break;
            }
        }
        e.OnGround = !floating && (down || Col(v, e, e.LPos - u * .03, hw, h));
        if (e.OnGround && lv.Len2 < 1e-4) lv = new V3();
        e.LVel = lv; e.Blocked = blocked; e.HitWall = blocked && !down; e.InLiquid = false;
        V3 w = v.ToWorld(e.LPos);
        if (Bearings.All.Count > 0 && Bearings.Of(v) is { } br)
        {   // through a ring station's bearing: past its seal plane near the axis it rides the other half
            var (s, rho) = br.Where(v, e.LPos); if (rho < Bearing.Seal && (s > 0) == (v == br.Ring)) { Sync(e); Leave(e); Board(e, br.Other(v)); return; }
        }
        if (!Riding.Near(v, w, Reach)) { Sync(e); Leave(e); return; }
        Sync(e);
    }

    /// <summary>One tick in space (above all land): its own orbit; boards a vessel it is inside the bounds of and slow against.</summary>
    public static void SpaceStep(Entity e, double dt)
    {
        if (VesselPhysics.OnRails(e.Pos, 2)) Kepler.Advance(ref e.Rail, ref e.Pos, ref e.Vel, new V3(), dt, VesselPhysics.RailMu);
        else { e.Rail = null; e.Vel += VesselPhysics.FallAt(e.Pos, e.Vel) * dt; e.Pos += e.Vel * dt; }
        foreach (var v in Vessels.All)
        {
            if ((v.BoundsCentre - e.Pos).Len > v.BoundsRadius + 2 || !Riding.Near(v, e.Pos, .5)) continue;
            if ((e.Vel - Vessels.PointVel(v, e.Pos)).Len > BoardSpeed) continue;
            Board(e, v); e.PrevL = e.LPos; return;
        }
    }
}
