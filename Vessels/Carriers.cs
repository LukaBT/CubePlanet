namespace CubePlanet;

/// <summary>
/// A carrier's gear (VESSELS.md section 56), blocks any vessel or the ground can have:
/// <list type="bullet">
/// <item>A catapult: a line of catapult blocks. A wheeled vessel on one, its throttle at least <see cref="Full"/> and its brakes off, is
/// pushed along the blocks' facing with the catapult's force (not its tyres' grip: a shuttle pulls its nose wheel), and whatever the
/// catapult is built on takes the push back. Each block spends the energy of the push across it (the force times the speed along it) from
/// what it keeps, refilled from its network: an unpowered catapult pushes nothing.</item>
/// <item>A tail hook and arresting wires: a vessel's hook, lowered (<see cref="Vessel.HookDown"/>), passing over an arresting wire block within its reach is caught; it is braked
/// against the wire's vessel (or the ground) to a stop over the hook's run-out (its speed squared over twice the run-out left, at most its
/// most braking), at the hook, and the wire's vessel takes the pull back. Caught and stopped, it lets go; it catches again only once it has
/// gone 30 m.</item>
/// </list>
/// </summary>
public static class Carriers
{
    /// <summary>The throttle a catapult launches at.</summary>
    public const double Full = .9;

    /// <summary>The cell at world point q of ground g (null: the planet), if there is one loaded.</summary>
    public static BlockPos? CellAt(Vessel g, V3 q)
    {
        if (g == null) return BlockPos.TryAt(q.X, q.Y, q.Z, out var p) && p.Loaded ? p : null;
        if (g.Ring != null) return null; V3 l = g.ToLocal(q); return BlockPos.InVessel(g.Id, (int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z));
    }
    /// <summary>The vessel whose block is just under world point top (a deck under a pad's top), and that point in its grid; or null.</summary>
    public static Vessel ShipUnder(V3 top, out V3 local)
    {
        local = new V3(); V3 q = top - M.Nrm(top) * .3;
        foreach (var u in Vessels.All)
        {
            if (u.Count == 0 || u.Ring != null || (u.BoundsCentre - q).Len > u.BoundsRadius + 1) continue;
            if (CellAt(u, q) is { } c && c.Id != 0) { local = u.ToLocal(top); return u; }
        }
        return null;
    }
    /// <summary>A block's north (its facing) in the world.</summary>
    public static V3 North(BlockPos p)
    {
        var d = DEFS[p.Id]; V3 n = VesselPhysics.NorthDir(d, p.State);
        if (p.Vessel is { } v) return M.Nrm(v.DirToWorld(v.CellDir(p.X, p.Y, p.Z, n)));
        var (ax, ay, az) = p.Axes(); return M.Nrm(ax * n.X + ay * n.Y + az * n.Z);
    }

    static BlockEntity Ent(BlockPos p) => p.Vessel is { } v ? v.Entity(p.X, p.Y, p.Z) : BlockStates.Entity(p);

    /// <summary>
    /// A catapult's push on v for h s (its throttle at least <see cref="Full"/>, its brakes off): the first of its wheels over a catapult
    /// block, its tyre within 2 m of the block's top, the first block under it (a launch bar on its nose wheel: pulled whether or not the wheel carries weight), is
    /// pushed along the block's facing (and pulled down onto it as hard as keeps that from lifting its nose), and what the catapult is built on (a vessel near: g in near; else the ground) takes it back. Its
    /// energy (the force times the speed along it) comes from the block's store: an empty one pushes nothing.
    /// </summary>
    public static void Catapult(Vessel v, List<WheelPhysics.WheelCell> ws, V3 comW, double[,] Ii, double h, List<Vessel> near)
    {
        if (v.Throttle < Full || v.Brake > 0 || v.Mass <= 0) return;
        foreach (var w in ws)
        {
            V3 hub = v.ToWorld(w.At), s = v.DirToWorld(w.Down);
            for (double d0 = w.D.Radius + .05; d0 < w.D.Radius + 2; d0 += .15)
            {
                V3 q = hub + s * d0; Vessel g = null; BlockPos? cell = null;
                foreach (var u in near) if (CellAt(u, q) is { } c0 && c0.Id != 0) { cell = c0; g = u; break; }
                cell ??= CellAt(null, q);
                if (cell is not { } c || c.Id == 0) continue;
                if (DEFS[c.Id]?.Vessel?.Catapult is not { } d) break; // (the first block under it: not through a deck)
                V3 n = -s, dir = North(c); dir -= n * M.Dot(dir, n); if (dir.Len < .5) return; dir = M.Nrm(dir);
                var e = Ent(c); if (e == null) return;
                V3 moving = Vessels.PointVel(v, hub) - (g is { Asleep: false } ? Vessels.PointVel(g, hub) : new V3());
                double along = Math.Max(0, M.Dot(moving, dir)), need = d.Force * along * h / WaterMachines.JoulesPerE, have = e.Num("charge"), f = d.Force;
                if (have <= 0) return; if (need > have) f *= have / need;
                e.SetNum("charge", Math.Max(0, have - need)); e.SetNum("pushed", e.Num("pushed") + f * along * h / WaterMachines.JoulesPerE);
                // the shuttle: the wheel held on the line's middle, across it (its sideways speed against the deck stopped, and a pull back to the
                // middle over a quarter second), as a catapult's slot holds a launch bar
                V3 r = hub - comW, lat = M.Nrm(M.Cross(n, dir)), mid = c.Center;
                double off = M.Dot(hub - mid, lat), vl = M.Dot(moving, lat), k = 1 / v.Mass + M.Dot(lat, M.Cross(VesselPhysics.Mul(Ii, M.Cross(r, lat)), r));
                // the bar pulls down toward the shuttle too (the nose gear kneels): as hard as keeps the pull along the deck, low under its centre
                // of mass, from lifting its nose (its centre of mass's height over the bar, over how far ahead of it the bar is: at most the push)
                double above = M.Dot(comW - hub, n), ahead = M.Dot(hub - comW, dir), down = ahead > .5 ? Math.Min(f, f * Math.Max(0, above) / ahead) : 0;
                V3 J = dir * (f * h) - n * (down * h) + lat * (-(vl + off / .25) / k);
                v.Vel += J * (1 / v.Mass); v.AngVel += VesselPhysics.Mul(Ii, M.Cross(r, J));
                if (g is { Asleep: false } && g.Mass > 0 && (Bearings.All.Count == 0 || Bearings.Of(g) == null))
                {
                    g.Vel -= J * (1 / g.Mass); g.AngVel -= VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(g)), M.Cross(hub - g.ToWorld(g.CoM), J));
                }
                return; // (once a step)
            }
        }
    }

    public sealed class HookCell { public int X, Y, Z; public VesselPart.HookDef D; public V3 At; }
    public static HookCell MakeHook(Vessel v, int x, int y, int z, VesselPart.HookDef d) => new() { X = x, Y = y, Z = z, D = d, At = v.Point(x + .5, y + .5, z + .5) };
    sealed class Catch { public bool On; public Vessel By; public double Run; public V3 At; public bool Spent; public V3 SpentAt; public string Text = ""; }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Vessel, Catch> catches = new();
    static int arrestor = -1;
    static bool IsWire(int id) { if (arrestor < 0) arrestor = GameAssets.BlockReg.Id("arresting_wire"); return id > 0 && id == arrestor; }
    /// <summary>HUD and tests: caught by a wire (and how far it has run since), or empty.</summary>
    public static string HookText(Vessel v) => catches.TryGetValue(v, out var c) ? c.Text : "";
    public static bool Caught(Vessel v) => catches.TryGetValue(v, out var c) && c.On;

    /// <summary>One step (h s) of v's tail hooks, with its contacts (VesselPhysics.StepParts): catching a wire under one, the braking while caught.</summary>
    public static void Hooks(Vessel v, VesselPhysics.Info inf, V3 comL, double[,] Ii, double h)
    {
        if (inf.Hooks.Count == 0 || v.Mass <= 0) return;
        if (!v.HookDown && !(catches.TryGetValue(v, out var c0) && c0.On)) return; // (raised: it catches nothing, but a caught hook holds on)
        var st = catches.GetOrCreateValue(v); var hk = inf.Hooks[0]; V3 at = v.ToWorld(hk.At), down = -M.Nrm(at), com = v.ToWorld(comL);
        if (st.Spent && (at - st.SpentAt).Len > 30) st.Spent = false;
        if (!st.On)
        {
            if (st.Spent) return;
            // a wire under it, within its reach: the ground's, or a vessel's near
            for (double d = .45; d <= hk.D.Reach + .5 && !st.On; d += .1)
            {
                V3 q = at + down * d;
                if (BlockPos.TryAt(q.X, q.Y, q.Z, out var pp) && pp.Loaded && IsWire(pp.Id)) { st.On = true; st.By = null; }
                else foreach (var u in Vessels.All)
                    {
                        if (u == v || u.Count == 0 || (u.BoundsCentre - q).Len > u.BoundsRadius + 1) continue;
                        if (CellAt(u, q) is { } c && IsWire(c.Id)) { st.On = true; st.By = u; break; }
                    }
            }
            if (!st.On) return;
            V3 rel0 = Vessels.PointVel(v, at) - (st.By is { Asleep: false } b0 ? Vessels.PointVel(b0, at) : new V3());
            if (rel0.Len < 5) { st.On = false; return; } // (rolling slowly over it: not a landing)
            st.Run = 0; st.At = at; st.Text = $"CAUGHT AT {rel0.Len:0} M/S";
        }
        // caught: braked against what holds the wire, to a stop over the run-out
        var by = st.By; if (by != null && !Vessels.All.Contains(by)) { st.On = false; return; }
        V3 vg = by is { Asleep: false } ? Vessels.PointVel(by, at) : new V3(), vr = Vessels.PointVel(v, at) - vg; double s = vr.Len;
        if (s < .3) { st.On = false; st.Spent = true; st.SpentAt = at; st.Text = $"STOPPED BY THE WIRE IN {st.Run:0} M"; return; }
        st.Run += s * h; double left = Math.Max(1, hk.D.RunOut - st.Run), a = Math.Min(hk.D.MaxG * PlanetBody.G0, s * s / (2 * left));
        V3 J = vr * (-v.Mass * Math.Min(a * h, s) / s), r = at - com;
        v.Vel += J * (1 / v.Mass); v.AngVel += VesselPhysics.Mul(Ii, M.Cross(r, J));
        if (by is { Asleep: false } && by.Mass > 0 && (Bearings.All.Count == 0 || Bearings.Of(by) == null))
        {
            by.Vel -= J * (1 / by.Mass); by.AngVel -= VesselPhysics.Mul(VesselPhysics.Inv(VesselPhysics.WorldInertia(by)), M.Cross(at - by.ToWorld(by.CoM), J));
        }
        st.Text = $"CAUGHT: {s:0.0} M/S, {st.Run:0} OF {hk.D.RunOut:0} M, {a / PlanetBody.G0:0.0} G";
    }
}

/// <summary>A catapult block (<see cref="Carriers"/>): it keeps energy ("charge", E) for its push, refilled from its network.</summary>
public sealed class CatapultBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { var d = DEFS[e.BlockId]?.Vessel?.Catapult; if (d == null) return; double room = d.Capacity - e.Num("charge"); if (room > 1e-6) p.Demand = Math.Min(room, d.Power * dt); }
    public void Settle(BlockEntity e, double dt, double made, double got) { var d = DEFS[e.BlockId]?.Vessel?.Catapult; if (d == null) return; e.SetNum("charge", Math.Min(d.Capacity, e.Num("charge") + got)); }
    public override string Describe(BlockEntity e)
    {
        var d = DEFS[e.BlockId]?.Vessel?.Catapult; if (d == null) return "CATAPULT";
        return $"CATAPULT: PUSHES {d.Force / 1000:0} KN ALONG ITS FACING (A WHEELED VESSEL ON IT AT FULL THROTTLE, BRAKES OFF)  CHARGE {Units.E(e.Num("charge"))} / {Units.E(d.Capacity)}";
    }
}
