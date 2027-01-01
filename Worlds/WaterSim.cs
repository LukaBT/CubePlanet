namespace CubePlanet;

// Every liquid block (placed or natural: water, lava, oil, liquid oxygen; model "liquid" with a "level" state) is 8 units, never created or
// destroyed by the simulation (except where liquids react: lava meeting water turns to stone / obsidian and boils a little water off into the
// water cycle; liquid oxygen open to the air boils away). The level is the block's "level" state (1..8, default 8): only disturbed cells have
// a state word, so oceans & lakes cost nothing until disturbed, then flow like placed liquid. Rules per tick: fall; spread sideways to equalise
// (plus slope relaxation: a 1-unit step that continues downhill is smoothed); pressure: for liquid under a ceiling or a column, a bounded
// flood-fill finds the highest and lowest surface of the connected body and moves one unit between them (U-tubes, tunnels, communicating
// pools). Different liquids do not mix: a heavier one sinks under a lighter one (water under oil); a thick one (lava) moves only every few
// ticks. The mesher blends neighbouring heights so levels look smooth.
/// <summary>Finite liquid simulation and the bucket.</summary>
public static class WaterSim
{
    static StateSchema.Field levelField;
    static StateSchema.Field LevelField => levelField ??= DEFS[Water].State.Find("level") ?? throw new InvalidDataException("the water block needs an instance_state field \"level\" (integer 1..8, default 8)");
    /// <summary>State word of a liquid cell holding lvl units (1..8). Every liquid block has the same "level" field as water.</summary>
    public static int LevelState(int lvl) => (int)LevelField.With(0, Math.Clamp(lvl, 1, 8) - LevelField.Min);
    /// <summary>Liquid level stored in a state word.</summary>
    public static int LevelOf(int state) => LevelField.Value((uint)state);
    internal static readonly Dictionary<long, (int b, int f, int x, int y, int z)> WAct = new();
    internal static readonly Queue<long> wactQ = new();
    internal static readonly int[][] N4 = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
    internal static readonly Random wrng = new();
    internal static double wAcc;
    static long tickNo;
    /// <summary>Cells to look at again next tick (thick liquids waiting, liquid oxygen boiling).</summary>
    static readonly List<(int b, int f, int x, int y, int z)> nextTick = new();
    /// <summary>Another world: what waited in the last one is not there.</summary>
    internal static void Forget() { WAct.Clear(); wactQ.Clear(); nextTick.Clear(); allowance = 0; Pouring.Clear(); }

    internal static bool Wfree(int id) => id == 0 || SnowCover.Is(id) || id == Flames.Id || (SPC[id] != 0 && ATT[id] == 0 && !UWP[id]);
    internal static int Wl(WC c) => LIQ[c.id] ? (BlockStates.TryGet(c.k, out ushort s) ? LevelOf(s) : 8) : 0;
    // ---------- water cycle: total water = water in the world + Reservoir, never created or destroyed ----------
    /// <summary>Units "in the sea and the air": springs draw from it, the sea surface takes water arriving on top of it back into it.
    /// It starts at roughly the volume of a planet's oceans, so the sea never visibly changes level.</summary>
    public static double Reservoir = DefaultReservoir;
    public const double DefaultReservoir = 1e9;
    /// <summary>The row just above sea level (water resting there on the sea flows into it), outside lakes (a lake near sea level is not
    /// the sea).</summary>
    public static bool AboveSea(int b, int f, int x, int y, int z)
    {
        double rel = bands[b].inner + y + .5 - R; if (!(rel > 0 && rel < 1)) return false;
        return float.IsNaN(ColsOf(bands[b], f, x >> 5, z >> 5).rs[(x & 31) + 32 * (z & 31)]);
    }
    /// <summary>Adds up to 'units' of a liquid to a cell (air or the same liquid; levels above 8 rise into the cells above). Returns units placed.</summary>
    public static int AddWater(WC c, int units) => AddLiquid(c, units, LIQ[c.id] ? c.id : Water);
    public static int AddLiquid(WC c, int units, int liquid)
    {
        int placed = 0;
        for (int i = 0; i < 16 && units > 0 && c.ok; i++)
        {
            if (c.id != liquid && !Wfree(c.id)) break;
            int l = c.id == liquid ? Wl(c) : 0, t = Math.Min(8, l + units);
            if (t > l) { Wput(c, t, liquid); units -= t - l; placed += t - l; }
            c = Wcell(c.b, c.F, c.X, c.Y + 1, c.Z);
        }
        return placed;
    }
    /// <summary>Takes up to 'units' from a liquid cell (and the same liquid above it). Returns units taken.</summary>
    public static int TakeWater(WC c, int units)
    {
        int taken = 0, liq = c.id; if (!LIQ[liq]) return 0; var top = c;
        for (int i = 0; i < 64; i++) { var u = Wcell(top.b, top.F, top.X, top.Y + 1, top.Z); if (!u.ok || u.id != liq) break; top = u; }
        // take from the top of the column down (the surface sinks)
        for (int i = 0; i < 64 && units > 0 && top.ok && top.id == liq; i++)
        {
            int l = Wl(top), m = Math.Min(l, units);
            Wput(top, l - m, liq); units -= m; taken += m;
            if (top.k == c.k) break;
            top = Wcell(top.b, top.F, top.X, top.Y - 1, top.Z);
        }
        return taken;
    }
    /// <summary>Surface height (in blocks along the band's rows) of the liquid column at c, or the cell's floor for air.</summary>
    public static double Surface(WC c)
    {
        if (!c.ok) return double.NaN;
        if (!LIQ[c.id]) return c.Y;
        var top = c;
        for (int i = 0; i < 64; i++) { var u = Wcell(top.b, top.F, top.X, top.Y + 1, top.Z); if (!u.ok || u.id != c.id) break; top = u; }
        return top.Y + Wl(top) / 8.0;
    }

    /// <summary>Cell changes made by the simulation (benchmark counter).</summary>
    public static long Moves;
    // the simulation's changes are meshed by the worker threads (background), not on the main thread in the frame they happen
    internal static void Wput(WC c, int l) => Wput(c, l, LIQ[c.id] ? c.id : Water);
    internal static void Wput(WC c, int l, int liquid) { Moves++; SetCell(c.b, c.F, c.X, c.Y, c.Z, l > 0 ? liquid : 0, l, 0, true); }

    internal static WC Wcell(int bi, int f, int x, int y, int z)
    {
        if (!Norm(bi, f, x, y, z)) return default;
        int b = NB, F = NF, X = NX, Y = NY, Z = NZ; long k = ek(); int id;
        // liquid only moves in loaded chunks (like Minecraft): an unloaded cell acts as a wall. Generating terrain for single cells there
        // made one pressure search take ~20 ms when a body of water reached past the loaded area.
        if (chunks.TryGetValue(ck(b, F, X >> 5, Y >> 5, Z >> 5), out var ch) && ch.d != null) id = ch.d[(X & 31) + 32 * ((Z & 31) + 32 * (Y & 31))];
        else return default;
        return new WC { ok = true, k = k, b = b, F = F, X = X, Y = Y, Z = Z, id = id };
    }
    internal static void Wake(int b, int f, int x, int y, int z)
    {
        for (int d = -1; d < 6; d++)
        {
            var c = d < 0 ? Wcell(b, f, x, y, z) : Wcell(b, f, x + DX[d], y + DY[d], z + DZ[d]);
            if (c.ok && LIQ[c.id] && !WAct.ContainsKey(c.k)) { WAct[c.k] = (c.b, c.F, c.X, c.Y, c.Z); wactQ.Enqueue(c.k); }
        }
    }

    /// <summary>A placed liquid block adds 8 units: it tops up this cell and whatever doesn't fit rises into the cells above.</summary>
    public static void PlaceWater(double x, double y, double z, int amt = 8) => PlaceLiquid(x, y, z, amt, Water);
    public static void PlaceLiquid(double x, double y, double z, int amt, int liquid)
    {
        if (x * x + y * y + z * z < CORE * CORE) { CoreSet(x, y, z, liquid); return; }
        int bi = P2b(x, y, z); if (bi < 0) return;
        var c = Wcell(bi, PF, PX, PY, PZ); if (!c.ok) return;
        int add = amt > 0 ? amt : 8;
        for (int i = 0; i < 200 && add > 0 && c.ok; i++)
        {
            if (c.id != liquid && !Wfree(c.id)) break;
            int l = c.id == liquid ? Wl(c) : 0, t = Math.Min(8, l + add);
            if (t > l) { SetCell(c.b, c.F, c.X, c.Y, c.Z, liquid, t); add -= t - l; }
            c = Wcell(c.b, c.F, c.X, c.Y + 1, c.Z);
        }
    }

    /// <summary>The planet's cells as the liquid rules (<see cref="LiquidStep"/>, the same on vessels) see them: band cells in loaded chunks,
    /// down the band's -y.</summary>
    internal readonly struct Cells : ILiquidCells<WC>
    {
        public bool Ok(in WC c) => c.ok;
        public WC Next(in WC c, int face) => Wcell(c.b, c.F, c.X + DX[face], c.Y + DY[face], c.Z + DZ[face]);
        public int Id(in WC c) => c.id;
        public int Level(in WC c) => Wl(c);
        public bool Free(in WC c) => Wfree(c.id);
        public void Put(in WC c, int level, int liquid) => Wput(c, level, liquid);
        public void Flowed(in WC from, int face, int units) => WaterFlow.Move(from, DX[face], DY[face], DZ[face], units);
        public long Key(in WC c) => c.k;
        public int Height(in WC c) => c.Y;
        public bool Comparable(in WC a, in WC b) => a.b == b.b; // (a band's rows: heights within one band)
    }
    static readonly LiquidStep.Budget budget = new();

    /// <summary>Lava touching water: the lava freezes (a full cell to obsidian, else cobblestone) and a unit of the water boils off into the
    /// water cycle. True if cur itself changed.</summary>
    static bool React(WC cur)
    {
        int L = cur.id; if (L != Water && L != Lava) return false; int other = L == Water ? Lava : Water;
        for (int d = 0; d < 6; d++)
        {
            var n = Wcell(cur.b, cur.F, cur.X + DX[d], cur.Y + DY[d], cur.Z + DZ[d]); if (!n.ok || n.id != other) continue;
            WC lava = L == Lava ? cur : n, water = L == Lava ? n : cur;
            SetCell(lava.b, lava.F, lava.X, lava.Y, lava.Z, Wl(lava) >= 8 ? Obsidian : Cobblestone, 0, 0, true); Moves++;
            int lw = Wl(water); Wput(water, lw - 1, Water); Reservoir += 1;
            Wake(lava.b, lava.F, lava.X, lava.Y, lava.Z);
            return true;
        }
        return false;
    }

    /// <summary>Water where there can be no liquid water for long (<see cref="Frost.WaterAt"/>): it freezes, quicker the colder it is (some ten seconds on Titan), or in a vacuum, or it boils
    /// away. A block of ice takes a block of water: what has run apart near it is drawn in. The ground's own seas and rivers stay as they were made. True if cur itself changed.</summary>
    static bool Cold(WC cur, (int b, int f, int x, int y, int z) co)
    {
        if (Atmosphere.Own == null) return false; double rate = Frost.WaterAt(cur); if (rate == 0) return false; nextTick.Add(co);
        if (Strata.Gen(bands[cur.b], cur.F, cur.X, cur.Y, cur.Z) == Water) return false; int l = Wl(cur);
        if (rate > 0 && wrng.NextDouble() >= rate / TicksPerSecond)
        {   // freezing, it hardly runs: it only falls, or sinks through a lighter liquid, and freezes where it comes to lie (running out thin first, it froze in bits too small for a block)
            var dn = Wcell(cur.b, cur.F, cur.X, cur.Y - 1, cur.Z); if (!dn.ok) return true;
            if (Wfree(dn.id)) { WaterFlow.Move(cur, 0, -1, 0, l); Wput(dn, l, Water); Wput(cur, 0, Water); }
            else if (dn.id == Water && Wl(dn) < 8) { int m = Math.Min(l, 8 - Wl(dn)); Wput(dn, Wl(dn) + m, Water); Wput(cur, l - m, Water); }
            else if (LIQ[dn.id] && LiquidDensity[dn.id] < LiquidDensity[Water]) { int ld = Wl(dn), other = dn.id; Wput(dn, l, Water); Wput(cur, ld, other); }
            return true;
        }
        if (rate < 0 && wrng.NextDouble() >= -rate / TicksPerSecond) return false; if (rate < 0) { Wput(cur, l - 1, Water); Reservoir += 1; return true; }
        near.Clear(); seen.Clear(); near.Add(cur); seen.Add(cur.k); for (int i = 0; i < near.Count && i < 96 && l < 8; i++)
        {
            var at = near[i]; for (int d = 0; d < 6 && l < 8; d++)
            {
                var n = Wcell(at.b, at.F, at.X + DX[d], at.Y + DY[d], at.Z + DZ[d]); if (!n.ok || n.id != Water || !seen.Add(n.k)) continue; near.Add(n); int ln = Wl(n), m = Math.Min(ln, 8 - l); if (Strata.Gen(bands[n.b], n.F, n.X, n.Y, n.Z) == Water) continue;
                Wput(n, ln - m, Water); l += m;
            }
        }
        SetCell(cur.b, cur.F, cur.X, cur.Y, cur.Z, l >= 4 ? Ice : 0, 0, 0, true); Moves++; if (l < 4) Reservoir += l; return true; // (a last thin film: frost, gone)
    }
    static readonly List<WC> near = new(); static readonly HashSet<long> seen = new();

    // work per tick: the cells that were active when the tick started (at most 400; a cell moved during the tick is queued again but waits
    // for the next tick, so liquid moves one block per tick: falling and spreading at TicksPerSecond blocks a second) and 6 pressure searches.
    // WaterTick spreads a tick's work over the frames within a time budget.
    public const double TicksPerSecond = 5;
    const int CellsPerTick = 400, PressPerTick = 6, LowerPerTick = 64; const double LowerMs = 2;
    static int allowance;
    static void NewTick()
    {
        tickNo++; budget.Reset(budget.Press, LowerPerTick, LowerMs);
        foreach (var (b, f, x, y, z) in nextTick) { var c = Wcell(b, f, x, y, z); if (c.ok && LIQ[c.id] && !WAct.ContainsKey(c.k)) { WAct[c.k] = (b, f, x, y, z); wactQ.Enqueue(c.k); } }
        nextTick.Clear();
    }
    /// <summary>One whole tick at once (benchmark, tests).</summary>
    public static void WaterStep() { NewTick(); allowance = Math.Min(wactQ.Count, CellsPerTick); budget.Press = PressPerTick; WaterWork(double.MaxValue); }

    static void WaterWork(double budgetMs)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); double perMs = System.Diagnostics.Stopwatch.Frequency / 1000.0;
        while (allowance > 0 && wactQ.Count > 0)
        {
            if ((allowance & 15) == 0 && (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / perMs > budgetMs) return;
            allowance--;
            long k = wactQ.Dequeue(); if (!WAct.Remove(k, out var co)) continue;
            var cur = Wcell(co.b, co.f, co.x, co.y, co.z); if (!cur.ok || !LIQ[cur.id]) continue;
            int L = cur.id;
            if (React(cur)) continue;
            if (L == Water && Cold(cur, co)) continue;
            if (L == Lava) Flames.Hot(new BlockPos(false, cur.b, cur.F, cur.X, cur.Y, cur.Z));
            int visc = LiquidVisc[L];
            if (visc > 1 && (tickNo + co.x + co.z) % visc != 0) { nextTick.Add(co); continue; } // a thick liquid (lava) moves only every few ticks
            int l = Wl(cur);
            var up0 = Wcell(cur.b, cur.F, cur.X, cur.Y + 1, cur.Z);
            if (LiquidBoil[L] > 0 && up0.ok && Wfree(up0.id) && Frost.Boils(L, new BlockPos(false, cur.b, cur.F, cur.X, cur.Y, cur.Z).Center))
            {   // boils away where it is open to the air (liquid oxygen at -183 C), if it is warm enough there
                if (wrng.NextDouble() < LiquidBoil[L] / TicksPerSecond) { l--; Pouring.Mist(new BlockPos(false, cur.b, cur.F, cur.X, cur.Y, cur.Z).Center, new V3(), 1); Wput(cur, l, L); if (l == 0) continue; }
                nextTick.Add(co);
            }
            var dn = Wcell(cur.b, cur.F, cur.X, cur.Y - 1, cur.Z);
            // the sea takes in water arriving on top of it (rivers, waterfalls): it goes back into the reservoir springs draw from
            if (L == SeaId && dn.ok && dn.id == L && Wl(dn) == 8 && AboveSea(cur.b, cur.F, cur.X, cur.Y, cur.Z)) { if (L == Water) Reservoir += l; WaterFlow.Move(cur, 0, -1, 0, l); Wput(cur, 0, L); continue; }
            // then by the liquid rules (the same on vessels): falling, pressure, toward a drop, evening out
            var g = new Cells(); LiquidStep.Step(ref g, cur, 3, wrng.Next(4), budget);
        }
    }
    /// <summary><see cref="TicksPerSecond"/> ticks, each tick's work spread over the frames with at most <see cref="FrameBudgetMs"/> per frame (no frame spikes).</summary>
    public const double FrameBudgetMs = 1.5;
    public static void WaterTick(double dt)
    {
        WaterFlow.Tick(dt); Pouring.Tick(dt);
        wAcc += dt;
        if (wAcc > 1 / TicksPerSecond)
        {
            wAcc = Math.Min(wAcc - 1 / TicksPerSecond, 1 / TicksPerSecond); NewTick();
            // this tick: the cells queued now (those of an unfinished last tick are at the front of the queue)
            allowance = Math.Min(Math.Max(allowance, Math.Min(wactQ.Count, CellsPerTick)), 2 * CellsPerTick); budget.Press = Math.Min(budget.Press + PressPerTick, 2 * PressPerTick);
        }
        if (WAct.Count > 0) WaterWork(FrameBudgetMs);
    }

    // ---------- bucket: break = scoop up to its capacity out of the targeted liquid cell (drains it), place = pour everything held ----------
    internal static WC Wray(double reach)
    {
        for (double t = 0; t <= reach; t += .07)
        {
            double x = C.x + C.f.X * t, y = C.y + C.f.Y * t, z = C.z + C.f.Z * t;
            if (x * x + y * y + z * z < CORE * CORE) return default;
            int bi = P2b(x, y, z); if (bi < 0) continue;
            int f = PF, bx = PX, by = PY, bz = PZ, b = Blk(bi, f, bx, by, bz);
            if (LIQ[b]) return Wcell(bi, f, bx, by, bz);
            if (b != 0 && SPC[b] == 0) return default;
        }
        return default;
    }
    /// <summary>The liquid a bucket holds (its "liquid" state: a liquid block's id_name; water if the item has no such field).</summary>
    public static int BucketLiquid(ItemStack bucket)
    {
        var f = bucket.Def.State.Find("liquid"); if (f == null) return Water;
        string n = f.Values[f.Index(bucket.State)]; return GameAssets.BlockReg.Has("base:" + n) ? GameAssets.BlockReg.Id("base:" + n) : Water;
    }
    /// <summary>Units in a bucket (0: empty, or no bucket).</summary>
    public static int InBucket(ItemStack s) => s is { IsEmpty: false } && s.Def?.Behavior == "bucket" && s.Def.State.Find("fill") is { } f ? f.Value(s.State) : 0;
    /// <summary>Pours up to n units of this liquid out of a bucket: how many came.</summary>
    public static int FromBucket(ItemStack s, int liquid, int n)
    {
        int had = InBucket(s); if (had <= 0 || n <= 0 || BucketLiquid(s) != liquid) return 0; n = Math.Min(n, had); s.State = s.Def.State.Find("fill").With(s.State, had - n); return n;
    }
    internal static bool SetBucketLiquid(ItemStack bucket, int liquid)
    {
        var f = bucket.Def.State.Find("liquid"); if (f == null) return liquid == Water;
        int i = Array.IndexOf(f.Values, DEFS[liquid].IdName); if (i < 0) return false;
        bucket.State = f.With(bucket.State, i); return true;
    }
    /// <summary>A bucket aimed at a vessel (VesselWater: its water in levels): break scoops from the first water cell along the aim, place
    /// pours into the cell in front of the face aimed at (and up over it as it fills). Only water: other liquids aren't loose on vessels.</summary>
    internal static void VesselBucketUse(ItemStack bucket, Vessels.Hit vh, bool brk, bool plc)
    {
        var fillF = bucket.Def.State.Find("fill"); if (fillF == null) return; var v = vh.V;
        int cap = Math.Max(1, bucket.Def.Capacity), bk = fillF.Value(bucket.State);
        if (brk)
        {
            if (bk >= cap) { UI.Note("Bucket is full", 1.2); return; }
            if (bk > 0 && BucketLiquid(bucket) != Water) { UI.Note($"The bucket holds {DEFS[BucketLiquid(bucket)].Name.ToLowerInvariant()}: pour it out first", 1.5); return; }
            V3 cam = new(C.x, C.y, C.z);
            for (double t = 0; t <= vh.Dist + .05; t += .05)
            {
                v.CellAtLocal(v.ToLocal(cam + C.f * t), out int x, out int y, out int z);
                if (v.Get(x, y, z) != Water) continue;
                if (!SetBucketLiquid(bucket, Water)) return;
                int took = VesselWater.Take(v, x, y, z, cap - bk); bucket.State = fillF.With(bucket.State, bk + took); return;
            }
            return;
        }
        if (plc)
        {
            if (bk == 0) { UI.Note("Bucket is empty", 1.2); return; }
            if (BucketLiquid(bucket) != Water) { UI.Note("Only water can be poured on a vessel", 1.5); return; }
            if (!VesselEditing.Target(v, vh.X, vh.Y, vh.Z, vh.Point, C.f, out int tx, out int ty, out int tz, out _, out _)) return;
            int d = VesselWater.DownAt(v, tx, ty, tz), put = VesselWater.Pour(v, tx, ty, tz, bk, d >= 0 ? d ^ 1 : -1);
            if (put == 0) { UI.Note("No room for water there", 1.2); return; }
            bucket.State = fillF.With(bucket.State, bk - put);
        }
    }
    /// <summary>Bucket item (behavior "bucket"): break = scoop up to its capacity, place = pour everything. The fill level is the stack's "fill"
    /// state, the liquid its "liquid" state (one liquid at a time).</summary>
    internal static void BucketUse(ItemStack bucket, bool brk, bool plc)
    {
        double reach = P.on ? 6 : 10; var fillF = bucket.Def.State.Find("fill"); if (fillF == null) return;
        int cap = Math.Max(1, bucket.Def.Capacity), bk = fillF.Value(bucket.State);
        if (brk)
        {
            if (bk >= cap) { UI.Note("Bucket is full", 1.2); return; }
            var c = Wray(reach); if (!c.ok) return;
            if (bk > 0 && BucketLiquid(bucket) != c.id) { UI.Note($"The bucket holds {DEFS[BucketLiquid(bucket)].Name.ToLowerInvariant()}: pour it out first", 1.5); return; }
            if (!SetBucketLiquid(bucket, c.id)) { UI.Note($"A bucket can't hold {DEFS[c.id].Name.ToLowerInvariant()}", 1.5); return; }
            int l = Wl(c), t = Math.Min(cap - bk, l); bucket.State = fillF.With(bucket.State, bk + t); SetCell(c.b, c.F, c.X, c.Y, c.Z, l - t > 0 ? c.id : 0, l - t);
            return;
        }
        if (plc)
        {
            if (bk == 0) { UI.Note("Bucket is empty", 1.2); return; }
            var T = Raycast(reach); if (T == null) return;
            bool rp = T.core ? SPC[T.id] != 0 : SPC[Blk(T.bi, T.f, T.bx, T.by, T.bz)] != 0;
            double X = rp ? T.x : T.px, Y = rp ? T.y : T.py, Z = rp ? T.z : T.pz;
            if ((X - C.x) * (X - C.x) + (Y - C.y) * (Y - C.y) + (Z - C.z) * (Z - C.z) > 1) { PlaceLiquid(X, Y, Z, bk, BucketLiquid(bucket)); bucket.State = fillF.With(bucket.State, 0); }
        }
    }
}
