namespace CubePlanet;

/// <summary>
/// Liquid on its way through the air: what runs out of a broken tank (<see cref="GasRooms"/>: RunOut), or out of a tank block somebody broke (VESSELS.md section 84). It falls in lumps of whole units
/// (125 l each), thrown out as fast as it left the hole; where one lands it is a liquid block like any other (<see cref="WaterSim"/>): it runs downhill, lies in pools, sinks under a lighter liquid. What
/// it does then follows from the place: liquid methane and oxygen boil away in the warm or in a vacuum, in the air and on the ground (<see cref="Frost.Boils(int, V3)"/>), and on a world as cold as Titan
/// they stay. With no ground under it (space) it flies off and boils. Water lost on the way goes to the planet's reservoir.
/// </summary>
public static class Pouring
{
    sealed class Lump { public V3 P, V; public double T, Life, Size, Seed; public int Id, Units; /** <summary>It burns as it falls (<see cref="FuelFire"/>); the hole it came out of, and where that is.</summary> */ public bool Lit, Fuel, Out; public BlockPos Hole; public V3 From; }
    /// <summary>A lot of liquid let go in one place (a tank come apart): it runs out over some seconds.</summary>
    sealed class Heap { public int Liquid; public double Units, Owed; public V3 At; }
    static readonly List<Lump> falling = new(); static readonly List<Heap> heaps = new(); static readonly Dictionary<long, double> owed = new(); static readonly Random rnd = new(11);
    /// <summary>What is in the air, drawn as drops drawn out along their fall.</summary>
    internal static void Draw() { foreach (var f in falling) { double v = f.V.Len; ParticleDraw.Put("poured", f.P, f.Size * .6, 0, (float)f.Seed, v > .5 ? f.V / v * (f.Size * .6 * Math.Min(2.2, 1 + v * .06)) : new V3(), f.Id); } }
    /// <summary>Most lumps in the air at once (past it they are bigger), how long one flies at most (s), the units a heap lets go a second, the most mist near the player a second.</summary>
    const int Most = 700; const double Longest = 25, HeapRate = 80, MistRate = 45, MistFar = 160;
    /// <summary>Units that landed, and those that boiled or were lost in the air, since the world was opened (tests).</summary>
    public static double Landed, Lost;
    static double mist;
    public static void Clear() { falling.Clear(); heaps.Clear(); owed.Clear(); Landed = Lost = mist = 0; }
    /// <summary>Units in the air, or waiting to run out (tests).</summary>
    public static double InAir => falling.Sum(f => (double)f.Units) + heaps.Sum(h => h.Units) + owed.Values.Sum();

    static V3 Any() => new(rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1);
    static void Gone(int liquid, double units) { Lost += units; if (liquid == Water) WaterSim.Reservoir += units; }
    static void Throw(int liquid, int units, V3 at, V3 vel, BlockPos? hole = null, V3 from = default)
    {
        if (falling.Count >= Most) { var o = falling[rnd.Next(falling.Count)]; if (o.Id == liquid) { o.Units += units; o.Size = SizeOf(o.Units); return; } }
        falling.Add(new Lump { Id = liquid, Units = units, P = at, V = vel, Life = Longest, Size = SizeOf(units), Seed = rnd.NextDouble(), Fuel = FuelFire.Fuel(liquid), Out = hole != null, Hole = hole ?? default, From = from, Lit = hole is { } h && FuelFire.HoleBurns(h) });
    }
    static double SizeOf(int units) => Math.Min(2.5, .9 * Math.Cbrt(units * GasRoom.Unit));
    /// <summary>So many units (any part of one) out of the hole at cell h, from a point, so fast.</summary>
    public static void From(BlockPos h, int liquid, double units, V3 at, V3 vel)
    {
        double have = owed.GetValueOrDefault(h.Key) + units; int n = (int)Math.Floor(have); owed[h.Key] = have - n; if (owed.Count > 5000) owed.Clear();
        while (n > 0) { int k = Math.Min(n, Math.Max(2, n / 8)); n -= k; Throw(liquid, k, at + Any() * .25 + vel * (rnd.NextDouble() * .1), vel * (.93 + .1 * rnd.NextDouble()) + Any() * (.3 + .04 * Math.Min(20, vel.Len)), h, at); }
    }
    /// <summary>Liquid let go all at once at a place: a tank block broken, a tank come apart.</summary>
    public static void Dump(int liquid, double units, V3 at) { if (units > 0 && liquid > 0 && LIQ[liquid]) heaps.Add(new Heap { Liquid = liquid, Units = Math.Max(1, Math.Round(units)), At = at }); }
    /// <summary>What is in a rocket's tank block somebody breaks runs out of it.</summary>
    public static void TankBroken(BlockPos p)
    {
        int id = p.Id; if (id <= 0 || DEFS[id]?.Vessel?.Tank is not { } t || !GameAssets.BlockReg.Has(t.Propellant)) return; double kg = BlockStates.Entity(p)?.Num("fill") ?? 0; int liq = GameAssets.BlockReg.Id(t.Propellant);
        if (kg > 0) Dump(liq, kg / (GasRoom.Unit * LiquidDensity[liq]), p.Center);
    }

    /// <summary>A breath of cold mist where a liquid boils, near the player: so many a second, over dt.</summary>
    public static void Mist(V3 at, V3 vel, double much)
    {
        if (mist < 1 || much < 1 && rnd.NextDouble() > much || (at - new V3(C.x, C.y, C.z)).Len > MistFar) return; mist--; double thin = 1 - Math.Clamp(VesselPhysics.DensityAt(at) / Atmosphere.StdDensity, 0, 1);
        Particles.Summon("cold_mist", at, 1, vel: vel * (thin > .9 ? 1 : .3));
    }

    public static void Tick(double dt)
    {
        mist = Math.Min(MistRate * .5, mist + MistRate * dt); if (heaps.Count == 0 && falling.Count == 0) return;
        for (int i = heaps.Count - 1; i >= 0; i--)
        {
            var h = heaps[i]; h.Owed += Math.Max(HeapRate, h.Units * .25) * dt; int n = (int)Math.Min(h.Units, Math.Floor(h.Owed)); h.Owed -= n; h.Units -= n;
            while (n > 0) { int k = Math.Min(n, Math.Max(4, n / 6)); n -= k; Throw(h.Liquid, k, h.At + Any() * .4, Any() * 2.5); } if (h.Units < 1) heaps.RemoveAt(i);
        }
        FuelFire.Begin(); foreach (var f in falling) if (f.Lit) FuelFire.Burns(f.P);
        int m = Math.Max(1, (int)Math.Ceiling(dt / .03)); double s = Math.Min(dt, .5) / m;
        for (int i = falling.Count - 1; i >= 0; i--)
        {
            var f = falling[i]; bool done = false; f.T += dt; double dense = VesselPhysics.DensityAt(f.P);
            for (int k = 0; k < m && !done; k++)
            {
                f.V += VesselPhysics.FallAt(f.P, f.V) * s; f.V *= 1 / (1 + 2 * dense / (LiquidDensity[f.Id] * Math.Max(.4, f.Size)) * f.V.Len * s); /* (the air's drag, on a lump that comes apart in it: some 35 m/s at most on Earth, 6 on Titan) */ V3 q = f.P + f.V * s, step = q - f.P;
                int parts = Math.Max(1, (int)Math.Ceiling(step.Len / .4)); for (int j = 1; j <= parts && !done; j++) { V3 at = f.P + step * ((double)j / parts); if (Hits(at)) { Land(f, f.P + step * ((j - 1.0) / parts)); done = true; } } f.P = q;
            }
            if (!done && f.Fuel)
            {   // in the fire: it lights the hole it just left, and burns away on its way down
                if (!f.Lit && (f.Lit = FuelFire.Catches(f.P))) FuelFire.Burns(f.P);
                if (f.Lit && f.Out && f.T < 1 && (f.P - f.From).Len < 3) { FuelFire.LightHole(f.Hole, f.From); f.Out = false; }
                if (f.Lit) { if (rnd.NextDouble() < dt * 4 * Math.Min(1, 200.0 / falling.Count)) Particles.Summon("burning_methane", f.P, Math.Max(.6, f.Size), vel: f.V * .4, lamp: .7f); if (rnd.NextDouble() < dt) { int go = Math.Max(1, f.Units / 4); f.Units -= go; Gone(f.Id, go); f.Size = SizeOf(f.Units); } }
            }
            if (!done && !f.Lit && LiquidBoil[f.Id] > 0 && Frost.Boils(f.Id, f.P)) { Mist(f.P, f.V, dt * 1.5); if (rnd.NextDouble() < LiquidBoil[f.Id] * dt) { int go = Math.Max(1, f.Units / 6); f.Units -= go; Gone(f.Id, go); f.Size = SizeOf(f.Units); } }
            if (!done && (f.Units <= 0 || f.T > f.Life)) { Gone(f.Id, f.Units); done = true; } if (done) { falling[i] = falling[^1]; falling.RemoveAt(falling.Count - 1); }
        }
    }
    /// <summary>The planet's cell at a point, in loaded land only (nothing is generated for a drop in the air).</summary>
    static WC CellAt(V3 p) { if (p.Len < World.CORE) return default; int b = BlockAccess.P2b(p.X, p.Y, p.Z); return b < 0 ? default : WaterSim.Wcell(b, BlockAccess.PF, BlockAccess.PX, BlockAccess.PY, BlockAccess.PZ); }
    static bool Hits(V3 p) { var c = CellAt(p); return c.ok ? !WaterSim.Wfree(c.id) : p.Len < World.CORE; }
    /// <summary>It lands at p: into that cell, or the free ones beside and over it.</summary>
    static void Land(Lump f, V3 p)
    {
        int left = f.Units; var c = CellAt(p); if (c.ok) for (int up = 0; up < 3 && left > 0; up++) for (int d = -1; d < 4 && left > 0; d++)
                {
                    var q = d < 0 ? WaterSim.Wcell(c.b, c.F, c.X, c.Y + up, c.Z) : WaterSim.Wcell(c.b, c.F, c.X + WaterSim.N4[d][0], c.Y + up, c.Z + WaterSim.N4[d][1]); if (!q.ok || q.id != f.Id && !WaterSim.Wfree(q.id)) continue;
                    int room = 8 - WaterSim.Wl(q), put = Math.Min(room, left); if (put <= 0) continue; WaterSim.Wput(q, WaterSim.Wl(q) + put, f.Id); left -= put;
                }
        if (f.Fuel && c.ok && left < f.Units) FuelFire.Landed(new BlockPos(false, c.b, c.F, c.X, c.Y, c.Z), f.Lit); Landed += f.Units - left; if (left > 0) Gone(f.Id, left); if (LiquidBoil[f.Id] > 0 && Frost.Boils(f.Id, p)) Mist(p, new V3(), .8);
    }
}
