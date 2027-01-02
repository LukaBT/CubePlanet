namespace CubePlanet;

/// <summary>
/// Open fire (VESSELS.md section 97): a block of flames in a free cell beside something that burns. One rule for all of it: a block says how long it burns and how easily it catches ("burns" in block_definitions.txt), the air has to have
/// enough oxygen (<see cref="Atmosphere.CanBurn(BlockEntity)"/>: none on the Moon, none in a sealed room once it is used up).
/// <list type="bullet">
/// <item><b>It eats what it stands on</b> or beside, then goes on into its place, and out when nothing is left.</item>
/// <item><b>It spreads</b> to what is near, up more than down, with the wind more than against it, embers ahead of it in a strong one; slowly where it rained in the last hours, not at all in the rain.</item>
/// <item><b>Rain and water put it out.</b> Under a roof or thick leaves it burns on.</item>
/// <item><b>Spilt fuel</b> (methane, hydrogen) burns off its surface, a whole pool of it within seconds of a spark; what still runs out of a tank burns too (<see cref="FuelFire"/>).</item>
/// <item><b>What lights it</b>: lightning, a rocket's flame, a blast, lava, a lighter. A fire beside a charge lights its fuse.</item>
/// </list>
/// A world can say that fire does not spread (<see cref="Spreads"/>): then it burns where it is lit, eats nothing but methane and small plants, and lightning lights nothing.
/// </summary>
public static class Flames
{
    public static bool Spreads = true;
    /// <summary>So many at once at most; so many new ones a second at most (each makes light, and light is work).</summary>
    public const int Most = 450; const double NewRate = 60;
    /// <summary>How likely a neighbour of the most willing kind catches in a second; how strong a wind (m/s) doubles it that way.</summary>
    public const double Rate = .006, Doubles = 6; const double Every = .5;
    static int id = -2; public static int Id => id != -2 ? id : id = GameAssets.BlockReg.Has("fire") ? GameAssets.BlockReg.Id("fire") : -1;
    static readonly Dictionary<long, (BlockPos p, double at)> alive = new(); static double clock, budget = NewRate, plume; static readonly Random rnd = new(29);
    public static int Count => alive.Count;
    internal static IEnumerable<BlockPos> Burning => alive.Values.Select(static a => a.p);
    /// <summary>Lit, and blocks burnt, since the world was opened (tests).</summary>
    public static int Lit, Eaten;
    public static void Clear() { FuelFire.Clear(); alive.Clear(); dry.Clear(); clock = 0; budget = NewRate; Lit = Eaten = 0; }

    // ---------- what burns
    public static bool Burns(int b) => b > 0 && DEFS[b]?.BurnSeconds > 0;
    static double Catches(int b) => b > 0 && DEFS[b] is { BurnSeconds: > 0 } d ? d.BurnCatches : 0;
    static bool Plant(int b) => Burns(b) && Blocks.SPC[b] != 0 && !LIQ[b];
    /// <summary>May flames stand here: nothing there, or a small plant that burns itself.</summary>
    static bool Free(int b) => b == 0 || Plant(b);
    static readonly (int x, int y, int z)[] Beside = { (0, -1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0) };
    /// <summary>How willingly this cell would catch: the plant in it, or the best of what touches it. (Under snow, less.)</summary>
    static double Willing(BlockPos p)
    {
        int b = p.Id; if (!Free(b)) return 0; double best = Catches(b); foreach (var (x, y, z) in Beside) if (p.TryOffset(x, y, z, out var q) && q.Loaded) { int n = q.Id; if (n == Water) return 0; if (FuelFire.Fuel(n) && y > 0) continue; best = Math.Max(best, Catches(n)); }
        return best;
    }

    // ---------- lighting and putting out
    /// <summary>Flames at p, if they can stand and burn there. What it says else (null: it burns).</summary>
    public static string Light(BlockPos p, bool byHand = false)
    {
        if (Id < 0 || !p.Loaded || p.Id == Id) return "It burns already"; int was = p.Id; if (!Free(was)) return "No room for a fire there"; if (!Atmosphere.CanBurn(p)) return "Too little oxygen for a fire here"; if (Willing(p) <= 0 && !byHand) return "Nothing there burns"; if (!byHand && alive.Count >= Most) return "Enough burns already";
        if (p.V == 0 && WeatherWork.RainOn(p) > .3) return "The rain puts it out"; double own = Plant(was) ? DEFS[was].BurnSeconds : 0; bool gas = Willing(p) >= 1; p.Set(Id); var e = BlockStates.EntityOrNew(p, Id); if (e == null) return "No room for a fire there"; e.SetNum("own", own); e.SetNum("gas", gas ? 1 : 0); e.SetNum("t", rnd.NextDouble() * Every); alive[p.Key] = (p, clock); Lit++; return null;
    }
    public static void Out(BlockPos p, bool steam = false) { alive.Remove(p.Key); if (p.Id != Id) return; BlockStates.entities.Remove(p.Key); p.Set(0); if (steam) Sounds.Play("put_out", p.Center, ship: p.Vessel); if (steam) Particles.Summon("put_out", p.Center, 1, ship: p.Vessel); }

    // ---------- how dry it is: what fell there in the last hours (mm), looked at anew now and then
    static readonly Dictionary<long, (double at, double wet)> dry = new();
    /// <summary>1: nothing fell for hours; less the more did.</summary>
    public static double Dry(V3 p)
    {
        if (!Weather.Any) return 1; V3 u = M.Nrm(p); double lat = Math.Asin(Math.Clamp(u.Y, -1, 1)), lon = Math.Atan2(u.X, u.Z), s = 1200 / Math.Max(World.R, 1); long k = ((long)Math.Floor(lat / s) << 32) ^ (uint)(int)Math.Floor(lon / s); if (dry.TryGetValue(k, out var d) && Math.Abs(Orrery.Hours - d.at) < .25) return 1 / (1 + d.wet / 2);
        double wet = 0; for (int i = 0; i < 12; i++) wet += Weather.Fell(lat, lon, Orrery.Hours - i * .5) * .5 * Math.Exp(-i * .5 / 2.5); if (dry.Count > 500) dry.Clear(); dry[k] = (Orrery.Hours, wet); return 1 / (1 + wet / 2);
    }

    // ---------- one fire
    /// <summary>Does water touch it? (Looked at with every tick: water that runs past is there for a moment only.)</summary>
    internal static bool Wetted(BlockPos p) { foreach (var (x, y, z) in Beside) if (p.TryOffset(x, y, z, out var q) && q.Loaded && q.Id == Water) return true; return false; }
    internal static void Step(BlockEntity e, double h)
    {
        var p = e.Pos; alive[p.Key] = (p, clock); V3 c = p.Center; if (!Atmosphere.CanBurn(e)) { Out(p, true); return; }
        bool open = p.V == 0 && Atmosphere.RoomAt(p) == null; double rain = p.V == 0 ? WeatherWork.RainOn(p) : 0; if (rain > 0 && rnd.NextDouble() < rain * h) { Out(p, true); return; } V3 wind = open ? WeatherWork.Blow(c) : new V3();
        // what it eats: the best of what it touches; water beside it ends it
        double own = e.Num("own"), best = 0; BlockPos food = default; int what = 0; foreach (var (x, y, z) in Beside)
        {
            if (!p.TryOffset(x, y, z, out var q) || !q.Loaded) continue; int n = q.Id; if (n == Water) { Out(p, true); return; } if (ChargeBehavior.Is(n) && BlockStates.Entity(Electric.MainPart(q)) is { } ch && ch.Num("fuse") <= 0) ch.SetNum("fuse", 2);
            if (FuelFire.Fuel(n) && (y > 0 || q.V != 0)) continue; double w = Catches(n); if (w > best) { best = w; food = q; what = n; }
        }
        bool gas = FuelFire.Fuel(what); Show(p, c, gas); if (gas) FuelFire.Under(c, M.Nrm(c), h);
        if (own > 0) e.SetNum("own", own -= h);
        else if (what == 0 && e.Num("gas") > 0) { Carry(p); Out(p); return; }
        else if (what == 0) { double idle = e.Num("idle") + h; e.SetNum("idle", idle); if (idle > 2.5) { Out(p); return; } }
        else if (Spreads || gas)
        {
            e.SetNum("idle", 0); e.SetNum("gas", gas ? 1 : 0); double secs = DEFS[what].BurnSeconds, burnt = e.Num("burnt") + h / secs * (gas ? 8 : 1); if (Atmosphere.RoomAt(p) != null) Fire.Use(e, Math.Min(DEFS[what].Mass, 800) * .5 * Fire.PerKgCoal * h / secs);
            if (burnt >= 1)
            {
                burnt = 0; Eaten++; if (gas) { var w = WaterSim.Wcell(food.B, food.F, food.X, food.Y, food.Z); if (w.ok && w.id == what) WaterSim.Wput(w, WaterSim.Wl(w) - 1, what); }
                else { BlockActions.Break(food, burnt: true); if (Willing(p) <= 0 && Willing(food) > 0) { Out(p); Light(food); return; } } // (it goes on into its place)
            }
            e.SetNum("burnt", burnt);
        }
        else { double idle = e.Num("idle") + h; e.SetNum("idle", idle); if (idle > 30) { Out(p); return; } } // (a world without spreading fire: it burns half a minute and has done no harm)
        // what it lights: some of the cells round it, one farther up; embers with a strong wind
        double damp = open ? Dry(c) * (1 - .9 * rain) : 1; if (!gas && rnd.NextDouble() < (1 - damp) * .07 * h) { Out(p, true); return; } /* (damp wood: it dies down) */ if (!Spreads && !gas || budget < 1) return; V3 up = M.Nrm(p.V != 0 ? p.Axes().y : c); int Tries = gas ? 24 : 8;
        for (int i = 0; i < Tries && budget >= 1; i++)
        {
            int x = rnd.Next(-1, 2), y = rnd.Next(-1, 3), z = rnd.Next(-1, 2); if (x == 0 && y == 0 && z == 0 || !p.TryOffset(x, y, z, out var q) || !q.Loaded) continue; double w = Willing(q); if (w <= 0) continue; V3 d = M.Nrm(q.Center - c);
            double chance = w >= 1 ? 1 : Rate * h * (35.0 / Tries) * w * damp * (y > 0 ? 1.5 : y < 0 ? .5 : 1) * Math.Clamp(1 + M.Dot(d, wind) / Doubles, .15, 4); if (rnd.NextDouble() < chance && Light(q) == null) budget--;
        }
        double blows = wind.Len; if (blows > 5 && rnd.NextDouble() < .012 * h * blows * damp) { V3 at = c + wind / blows * (2 + rnd.NextDouble() * blows) + up * (rnd.NextDouble() * 5 - 3); if (BlockPos.TryAt(at.X, at.Y, at.Z, out var q) && q.Loaded && rnd.NextDouble() < Willing(q) && Light(q) == null) budget--; }
    }

    /// <summary>A flame whose liquid ran over it or away from under it goes along: to the nearest free place over some.</summary>
    static bool Carry(BlockPos p)
    {
        BlockPos best = default; double near = 1e9; for (int y = -6; y <= 4; y++) for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) if (x * x + y * y + z * z is var far && far < near && p.TryOffset(x, y, z, out var c) && c.Loaded && Free(c.Id) && Willing(c) >= 1) { near = far; best = c; }
        return near < 1e9 && Light(best) == null;
    }

    // ---------- what lights them
    /// <summary>Lightning at u (a direction): it takes the highest thing round there; the place it struck. In a loaded place it may light it.</summary>
    public static V3 Struck(V3 u, double ground)
    {
        V3 at = u * ground; if (!BlockPos.TryAt(at.X, at.Y, at.Z, out var here) || !here.Loaded) return at; V3 e = M.Nrm(M.Cross(Math.Abs(u.Y) < .95 ? new V3(0, 1, 0) : new V3(1, 0, 0), u)), n = M.Cross(u, e); double best = 0; V3 top = at;
        for (int i = 0; i < 40; i++) { double a = i * 2.4, r = 1.9 * Math.Sqrt(i); V3 q = u * ground + e * (Math.Cos(a) * r) + n * (Math.Sin(a) * r), w = M.Nrm(q); for (double h = 30; h > best; h -= 1) { V3 t = w * (q.Len + h); int b = BlockAccess.GetAt(t.X, t.Y, t.Z); if (b > 0 && !LIQ[b]) { best = h; top = w * (q.Len + h + 1); break; } } }
        if (Spreads && BlockPos.TryAt(top.X, top.Y, top.Z, out var p)) for (int y = 0; y >= -3; y--) if (p.TryOffset(0, y, 0, out var q)) foreach (var (x, dy, z) in Beside) if (q.TryOffset(x, dy, z, out var s) && Willing(s) > 0) Light(s); return top;
    }
    /// <summary>After a blast: what burns round it catches, in the fireball most of it.</summary>
    public static void Blast(V3 c, double kg, double fire)
    {
        double r = Math.Min(16, 1.1 * Math.Cbrt(Math.Max(kg, 0)) + 1.1 * Math.Cbrt(Math.Max(fire, 0))); int n = (int)Math.Min(120, 10 + r * r); for (int i = 0; i < n && budget >= 1; i++)
        {
            V3 d = new(rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1, rnd.NextDouble() * 2 - 1); if (d.Len > 1) continue; V3 q = c + d * r; if (BlockPos.TryAt(q.X, q.Y, q.Z, out var p) && p.Loaded && rnd.NextDouble() < (fire > 0 ? .9 : .35) * Math.Sqrt(Willing(p)) && Light(p) == null) budget--;
        }
    }
    /// <summary>Something very hot at p (lava): what burns beside it catches.</summary>
    public static void Hot(BlockPos p) { foreach (var (x, y, z) in Beside) if (p.TryOffset(x, y, z, out var q) && q.Loaded && Free(q.Id) && rnd.NextDouble() < .1 * Willing(q)) Light(q); }
    /// <summary>The lighter: at what one looks at.</summary>
    public static void ByHand(RayHit t, Vessels.Hit vh)
    {
        BlockPos p; if (vh != null) { V3 q = vh.Point - C.f * .06; vh.V.CellAtLocal(vh.V.ToLocal(q), out int x, out int y, out int z); p = vh.V.At(x, y, z); } else if (t == null) return; else if (Plant(t.id)) p = BlockPos.Of(t); else if (!BlockPos.TryAt(t.px, t.py, t.pz, out p)) return;
        if (Light(p, true) is { } why) UI.Note(why, 2); else ItemState.Use(PlayerInventory.Held);
    }

    /// <summary>Each frame: the flames of rockets near the ground.</summary>
    public static void Tick(double dt)
    {
        FuelFire.Tick(dt); clock += dt; budget = Math.Min(NewRate / 2, budget + NewRate * dt); plume -= dt; if (plume > 0) return; plume = .25; if (alive.Count > 0) foreach (var (k, q) in alive.ToList())
            {   // (methane that runs over a flame carries it on: it goes to the nearest free place over some)
                int now = q.p.Id; if (now == Id && clock - q.at < 5) continue; alive.Remove(k); if (now == Id || !q.p.Loaded) continue; Carry(q.p);
            }
        V3 cam = new(C.x, C.y, C.z); FuelFire.Jets(true); foreach (var v in Vessels.All)
        {
            if (v.Asleep || v.Throttle <= 0 || v.Count == 0 || (v.ToWorld(v.CoM) - cam).Len > 400) continue; var l = VesselPhysics.Get(v).Engines.Where(e => e.Fire > .1 && !e.D.AirBreathing && !(e.D.Power > 0) && e.D.ThrustVac > 2000).ToList();
            double push = l.Sum(e => e.D.ThrustVac * e.Fire);
            for (int i = 0; i < 4 && l.Count > 0; i++)
            {
                var e = l[rnd.Next(l.Count)]; V3 from = v.ToWorld(e.At), way = v.DirToWorld(e.Dir) * -1; double reach = Math.Clamp(.25 * Math.Cbrt(e.D.ThrustVac * e.Fire), 2, 40), blows = Math.Clamp(.35 * Math.Cbrt(push), 3, 120); // (it lights what it reaches, and blows dust off the ground from higher up) V3 off = new((rnd.NextDouble() - .5) * .25, (rnd.NextDouble() - .5) * .25, (rnd.NextDouble() - .5) * .25); way = M.Nrm(way + off); FuelFire.Jets(false, from, from + way * reach);
                BlockPos last = default; bool any = false; for (double s = 1; s < blows; s += .7) { V3 q = from + way * s; if (!BlockPos.TryAt(q.X, q.Y, q.Z, out var p) || !p.Loaded) { any = false; continue; } if (!Free(p.Id)) { if (p.Id != Id && any) { if (s < reach) Light(last); Particles.Summon("launch_dust", last.Center, Math.Clamp(.045 * Math.Cbrt(push), .5, 18), block: p.Id, amount: 1.2 - s / blows); } break; } if (s < reach && Willing(p) > 0) Light(p); last = p; any = true; }
            }
        }
    }

    // ---------- what it looks like
    /// <summary>Which sides of its cell a fire clings to, one bit each in the order of <see cref="Beside"/> (below, +x, -x, +z, -z, above): what burns there, and the floor where it is firm. With neither, whatever wall it was lit at. id: what is on that side.</summary>
    public static int Sides(Func<int, int> id)
    {
        int m = 0, firm = 0; for (int k = 0; k < 6; k++) { int b = id(k); if (b <= 0 || b == Id) continue; if (Burns(b) && (!LIQ[b] || k == 0) && Blocks.SPC[b] == 0) m |= 1 << k; if (OPQ[b] != 0 && !LIQ[b] || LEAFS[b]) firm |= 1 << k; }
        m |= firm & 1; return m != 0 ? m : firm != 0 ? firm : 1;
    }
    static int Sides(BlockPos p) => Sides(k => p.TryOffset(Beside[k].x, Beside[k].y, Beside[k].z, out var q) && q.Loaded ? q.Id : 0);
    /// <summary>The flames' sheets in a cell (0..1 each way) for the sides they cling to: on the floor two crossed and four leaning in from its edges, on a wall one standing off it a little, leaning out at the top, under a ceiling two hanging. add: four corners, the
    /// bottom two first and last (as the crossed quads of a plant); each is seen from both sides.</summary>
    public static void Sheets(int sides, Action<V3, V3, V3, V3> add)
    {
        const double e = .02, H = 1.25; if ((sides & 1) != 0)
        {
            add(new(.1, 0, .1), new(.1, H, .1), new(.9, H, .9), new(.9, 0, .9)); add(new(.9, 0, .1), new(.9, H, .1), new(.1, H, .9), new(.1, 0, .9));
            add(new(e, 0, 0), new(.24, H, 0), new(.24, H, 1), new(e, 0, 1)); add(new(1 - e, 0, 1), new(.76, H, 1), new(.76, H, 0), new(1 - e, 0, 0)); add(new(1, 0, e), new(1, H, .24), new(0, H, .24), new(0, 0, e)); add(new(0, 0, 1 - e), new(0, H, .76), new(1, H, .76), new(1, 0, 1 - e));
        }
        if ((sides & 2) != 0) { add(new(1 - e, 0, 1), new(.8, H, 1), new(.8, H, 0), new(1 - e, 0, 0)); add(new(1 - e, .1, 0), new(1 - e, 1.1, 0), new(1 - e, 1.1, 1), new(1 - e, .1, 1)); }
        if ((sides & 4) != 0) { add(new(e, 0, 0), new(.2, H, 0), new(.2, H, 1), new(e, 0, 1)); add(new(e, .1, 1), new(e, 1.1, 1), new(e, 1.1, 0), new(e, .1, 0)); }
        if ((sides & 8) != 0) { add(new(0, 0, 1 - e), new(0, H, .8), new(1, H, .8), new(1, 0, 1 - e)); add(new(1, .1, 1 - e), new(1, 1.1, 1 - e), new(0, 1.1, 1 - e), new(0, .1, 1 - e)); }
        if ((sides & 16) != 0) { add(new(1, 0, e), new(1, H, .2), new(0, H, .2), new(0, 0, e)); add(new(0, .1, e), new(0, 1.1, e), new(1, 1.1, e), new(1, .1, e)); }
        if ((sides & 32) != 0) { add(new(0, 1 - e, 0), new(0, .62, 1), new(1, .62, 1), new(1, 1 - e, 0)); add(new(1, 1 - e, 1), new(1, .62, 0), new(0, .62, 0), new(0, 1 - e, 1)); }
    }

    /// <summary>With each of its steps (half a second): tongues of fire off the sides it clings to, smoke that goes with the wind, now and then an ember.</summary>
    static void Show(BlockPos p, V3 c, bool gas)
    {
        double far = (c - new V3(C.x, C.y, C.z)).Len; if (far > 260) return; double share = Math.Clamp(150.0 / Math.Max(1, alive.Count), .15, 1) * Math.Clamp(1.4 - far / 180, .25, 1); int m = Sides(p), n = 0; for (int k = 0; k < 6; k++) n += m >> k & 1; int at = rnd.Next(n), side = 0; for (int k = 0; k < 6; k++) if ((m >> k & 1) != 0 && at-- == 0) side = k;
        var (x, y, z) = Beside[side]; V3 to = new V3(x, y, z) * .33; if (p.V != 0) { var (ax, ay, az) = p.Axes(); to = ax * to.X + ay * to.Y + az * to.Z; } else if (p.TryOffset(x, y, z, out var q)) to = M.Nrm(q.Center - c) * .33;
        Particles.Summon(gas ? "burning_methane" : "burning", c + to, 1, ship: p.Vessel, amount: share, lamp: .7f);
    }
}

/// <summary>A cell of flames (<see cref="Flames"/>). Numbers: "own" (s: the small plant it began with), "burnt" (how much of what it eats now is gone), "idle" (s without anything to eat), "gas" (it burns on methane), "t".</summary>
public sealed class FireBehavior : BlockBehavior
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    public override void OnTick(BlockEntity e, double dt) { if (Flames.Wetted(e.Pos)) { Flames.Out(e.Pos, true); return; } double t = e.Num("t") + dt; if (t < .5) { e.SetNum("t", t); return; } e.SetNum("t", 0); Flames.Step(e, t); }
    public override IEnumerable<ItemStack> Harvest(BlockPos p, int id, int state) => Array.Empty<ItemStack>();
}
