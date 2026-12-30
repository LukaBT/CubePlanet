namespace CubePlanet;

/// <summary>
/// Pressure Hatch (VESSELS.md section 16; key "hatch": {"size"}): a square multiblock in one plane whose leaf, on the room side of its cells
/// (the side opposite its facing), seals them when closed. Right click opens / closes it: the leaf swings 180 degrees about its hinge in
/// <see cref="SwingTime"/> s (the block entity's "angle", drawn as a moving part) to lie flat against the wall beside the opening. It is
/// open (passable, not sealing) from the moment it starts to move until it is shut again.
/// <list type="bullet">
/// <item>The air on its two sides has to be the same, not only as much of it: as many bar of carbon dioxide as there is air inside (44 km over Venus) would mix with it (<see cref="Strange"/>). Then it says
/// what is on the other side and opens only when clicked again.</item>
/// <item>It opens only while the pressures on its two sides differ by less than <see cref="MaxDiff"/> bar. A small closed pocket behind it
/// (the space between two docked hatches) counts as the same pressure: the room just takes it in.</item>
/// <item>Clicked again within <see cref="AskAgain"/> s while the difference holds it shut, it equalises: its small valve lets gas through
/// (between two rooms only, never into the open) until both sides are equal, then it opens.</item>
/// <item>An Airlock Panel whose chamber it is a wall of cycles the airlock instead (<see cref="Airlock"/>).</item>
/// </list>
/// </summary>
public sealed class HatchBehavior : BlockBehavior
{
    public const double SwingTime = 2, MaxDiff = .05, AskAgain = 3, PocketCells = 64;
    /// <summary>Set by the Airlock Panel: a hatch of an airlock chamber that the pressure keeps shut asks the panel to cycle (true: it does).</summary>
    public static Func<BlockPos, bool> Airlock = _ => false;
    /// <summary>Seconds (real time) for the second click.</summary>
    static double Clock => Environment.TickCount64 / 1000.0;

    public override bool Usable => true;
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(Electric.MainPart(p), id);
    public override void OnNeighborChanged(BlockPos p, int id, BlockPos from) => BlockActions.RemoveIfBroken(p, id);

    public static bool IsHatch(int id) => id > 0 && id < BEH.Length && BEH[id] is HatchBehavior;
    public static bool IsOpen(BlockPos p) => DEFS[p.Id]?.State.Find("open") is { } f && f.Index((uint)p.State) == 1;
    /// <summary>The direction (cell axes) from the hatch's room side to its other side (its facing).</summary>
    public static V3 Normal(BlockPos p) => VesselPhysics.NorthDir(DEFS[p.Id], p.State);
    public static BlockPos? Step(BlockPos p, V3 n, int k) => p.TryOffset((int)Math.Round(n.X) * k, (int)Math.Round(n.Y) * k, (int)Math.Round(n.Z) * k, out var q) ? q : null;

    /// <summary>The cell on the leaf's side (the room it swings into) and the hatch cell (on the other side of the leaf).</summary>
    public static (BlockPos? near, BlockPos far) Sides(BlockPos main) => (Step(main, Normal(main), -1), main);

    static void SetOpen(BlockPos main, int id, bool open)
    {
        var f = DEFS[id].State.Find("open"); var parts = new List<(BlockPos pos, int part)>(); BlockActions.Parts(main, id, main.State, parts);
        foreach (var (q, _) in parts) if (q.Id == id) BlockStates.Set(q, (int)f.With((uint)q.State, open ? 1 : 0));
    }

    /// <summary>The pressure (bar) on each side; pocket: the other side is a small closed space without a room (treated as equal).</summary>
    public static (double near, double far, bool pocket) Pressures(BlockPos main)
    {
        var (near, far) = Sides(main);
        double pn = near is { } n ? Atmosphere.At(n).Bar : 0;
        if (GasRooms.Around(far) is { } fr) return (pn, fr.Bar, false);
        if (Pocket(far)) return (pn, pn, true);
        return (pn, Atmosphere.At(far).Bar, false);
    }
    /// <summary>How much gas (bar) of another kind is on the other side at the same pressure, that a difference stands out (a hundredth of a bar of carbon dioxide is stuffy).</summary>
    public const double MaxStrange = .02;
    /// <summary>Is the gas in a and b another one: the biggest difference of a substance's own pressure (bar) over <see cref="MaxStrange"/>, beyond what their pressures differ by?</summary>
    public static bool Strange(in Atmosphere.Air a, in Atmosphere.Air b)
    {
        if (a.Bar < PumpedOut && b.Bar < PumpedOut) return false; double[] x = Parts(a), y = Parts(b); double most = 0, less = Math.Min(a.Bar, b.Bar) / Math.Max(1e-9, Math.Max(a.Bar, b.Bar)); double kx = a.Bar >= b.Bar ? less : 1, ky = a.Bar >= b.Bar ? 1 : less;
        for (int i = 0; i < x.Length; i++) most = Math.Max(most, Math.Abs(x[i] * kx - y[i] * ky)); return most > MaxStrange;
    }
    const double PumpedOut = .11;
    static double[] Parts(in Atmosphere.Air a) { var r = new double[Substance.Count]; if (a.IsVacuum || a.Gas <= 0 || (a.Comp ?? Gas.CompOf(a.Gas)) is not { } c) return r; double all = c.Sum(); if (all > 0) for (int i = 0; i < r.Length; i++) r[i] = a.Bar * c[i] / all; return r; }
    /// <summary>What it is, for a note: "1.00 bar of carbon dioxide".</summary>
    public static string Named(in Atmosphere.Air a) { if (a.IsVacuum || a.Gas <= 0) return "a vacuum"; var p = Parts(a); int k = Array.IndexOf(p, p.Max()); bool fit = p[Substance.O2] >= Breathing.LowO2 && p[Substance.CO2] < Breathing.HighCO2; return $"{a.Bar:0.00} bar of {(fit ? "air" : p[k] > .8 * a.Bar ? Substance.Names[k] : "gas one can't breathe")}"; }
    /// <summary>The air on its two sides (a small closed space behind it: the same as in here).</summary>
    public static (Atmosphere.Air near, Atmosphere.Air far) Airs(BlockPos main)
    {
        var (near, far) = Sides(main); var a = near is { } n ? Atmosphere.At(n) : default; return (a, GasRooms.Around(far) == null && Pocket(far) ? a : Atmosphere.At(far));
    }
    /// <summary>Is the space air reaches from start (through faces not sealed) closed and small (at most <see cref="PocketCells"/> cells)?</summary>
    public static bool Pocket(BlockPos start)
    {
        var seen = new HashSet<long> { start.Key }; var q = new Queue<BlockPos>(); q.Enqueue(start);
        while (q.Count > 0)
        {
            var c = q.Dequeue(); int mc = Mask(c);
            for (int k = 0; k < 6; k++)
            {
                if ((mc & (1 << k)) != 0) continue;
                if (!c.TryOffset(DX[k], DY[k], DZ[k], out var nb) || !nb.Loaded) return false;
                if ((Mask(nb) & (1 << (k ^ 1))) != 0 || seen.Contains(nb.Key)) continue;
                if (seen.Count >= PocketCells) return false;
                seen.Add(nb.Key); q.Enqueue(nb);
            }
        }
        return true;
    }
    static int Mask(BlockPos p) { int id = p.Id; return id == 0 || !AIRT[id] ? 0 : SealedFaces(id, p.State); }

    public override bool OnUse(BlockPos p, int id, int state)
    {
        var main = Electric.MainPart(p); var e = BlockStates.EntityOrNew(main, id); if (e == null) return true;
        if (IsOpen(main)) { e.SetNum("target", 0); e.SetNum("eq", 0); return true; } // closing (open until the leaf is shut)
        var (pn, pf, _) = Pressures(main); double diff = Math.Abs(pn - pf);
        var (an, af) = Airs(main); bool strange = Strange(an, af); if (diff < MaxDiff && !strange) { Open(main, id, e); return true; }
        if (Airlock(main)) return true;
        if (diff < MaxDiff)
        {
            if (Clock - e.Num("asked") < AskAgain && e.Num("asked") > 0) { Open(main, id, e); return true; }
            e.SetNum("asked", Clock); UI.Note($"The same pressure, but not the same air: {Named(an)} on this side, {Named(af)} on the other. They would mix. Click again to open it all the same; an airlock changes the air", 6); return true;
        }
        if (Clock - e.Num("asked") < AskAgain && e.Num("asked") > 0)
        {
            if (Equaliser(main) == null) { UI.Note($"The other side is open ({pf:0.00} bar): a hatch only equalises between two rooms. An airlock cycles it.", 4); return true; }
            e.SetNum("eq", 1); UI.Note("Equalising: gas flows through the hatch's valve until both sides are equal, then it opens", 4); return true;
        }
        e.SetNum("asked", Clock);
        UI.Note($"The pressure holds it shut: {pn:0.00} bar on this side, {pf:0.00} on the other. Click again to equalise.", 4);
        return true;
    }
    static void Open(BlockPos main, int id, BlockEntity e) { Sounds.Of(id, "use", main); SetOpen(main, id, true); e.SetNum("target", Math.PI); e.SetNum("eq", 0); e.SetNum("asked", 0); }
    /// <summary>Opens it whatever the pressures (an airlock's panel, once it has made them equal).</summary>
    public static void OpenNow(BlockPos main) { if (!IsOpen(main) && BlockStates.EntityOrNew(main, main.Id) is { } e) Open(main, main.Id, e); }
    /// <summary>Starts closing it (it is open until the leaf is shut).</summary>
    public static void CloseNow(BlockPos main) { if (IsOpen(main) && BlockStates.EntityOrNew(main, main.Id) is { } e) { e.SetNum("target", 0); e.SetNum("eq", 0); } }

    /// <summary>The two rooms an equalising valve joins (near, far), or null when one side is not a room.</summary>
    static (GasRoom a, GasRoom b)? Equaliser(BlockPos main)
    {
        var (near, far) = Sides(main);
        var a = near is { } n ? GasRooms.Around(n) : null; var b = GasRooms.Around(far) ?? (Step(far, Normal(main), 1) is { } f2 ? GasRooms.Around(f2) : null);
        return a == null || b == null || a == b ? null : (a, b);
    }
    /// <summary>Gas through a small valve between two rooms over dt: toward equal pressure with time constant 2 s + 0.1 s per m^3 of the
    /// smaller room's share (a 27 m^3 airlock against a station: about 5 s); or a given time constant (an airlock panel's bigger valve).</summary>
    public static void Flow(GasRoom a, GasRoom b, double dt, double tauGiven = 0)
    {
        var ca = a.C; var cb = b.C; double na = ca.GasMol, nb = cb.GasMol, va = a.Volume, vb = b.Volume;
        double wa = va / ca.T, wb = vb / cb.T, want = (na + nb) * wa / (wa + wb), tau = tauGiven > 0 ? tauGiven : 2 + va * vb / (va + vb) * .1, move = (na - want) * (1 - Math.Exp(-dt / tau));
        if (Math.Abs(move) < 1e-12) return;
        var (src, dst, n) = move > 0 ? (ca, cb, na) : (cb, ca, nb); double frac = Math.Min(1, Math.Abs(move) / Math.Max(n, 1e-12));
        double had = dst.GasMol, came = Math.Abs(move); if (had + came > 0) dst.T = (dst.T * had + src.T * came) / (had + came); // (as warm as both together)
        for (int i = 0; i < src.G.Length; i++) { double m = src.G[i] * frac; src.G[i] -= m; dst.G[i] += m; }
        ca.Equilibrate(va); cb.Equilibrate(vb); a.Write(ca); b.Write(cb);
    }

    public override void OnTick(BlockEntity e, double dt)
    {
        var main = e.Pos; if (!main.Loaded || !IsHatch(main.Id)) return;
        if (e.Num("eq") > 0)
        {
            if (Equaliser(main) is not { } rr) { e.SetNum("eq", 0); return; }
            Sounds.Hold(main.Key, "hiss", main.Center, main.Vessel, 88 + 10 * Math.Log10(Math.Max(1e-3, Math.Abs(rr.a.Bar - rr.b.Bar)))); Flow(rr.a, rr.b, dt);
            if (Math.Abs(rr.a.Bar - rr.b.Bar) < MaxDiff * .5) Open(main, main.Id, e);
        }
        double ang = e.Num("angle"), target = e.Num("target"), rate = Math.PI / SwingTime;
        if (Math.Abs(ang - target) < 1e-9) { if (e.Num("speed") != 0) e.SetNum("speed", 0); }
        else
        {
            double na = ang + Math.Sign(target - ang) * Math.Min(rate * dt, Math.Abs(target - ang));
            e.SetNum("angle", na); e.SetNum("speed", Math.Abs(na - target) < 1e-9 ? 0 : Math.Sign(target - ang) * rate);
            ang = na;
        }
        if (target == 0 && ang == 0 && IsOpen(main)) { Sounds.Of(main.Id, "shut", main); SetOpen(main, main.Id, false); } // shut: it seals again
    }

    public override string Describe(BlockEntity e)
    {
        var main = e.Pos; if (!main.Loaded || !IsHatch(main.Id)) return "";
        double ang = e.Num("angle"), target = e.Num("target");
        string st = e.Num("eq") > 0 ? "EQUALISING" : !IsOpen(main) ? "CLOSED" : ang != target ? (target > 0 ? "OPENING" : "CLOSING") : "OPEN";
        var (pn, pf, pocket) = Pressures(main);
        return $"HATCH {st}  THIS SIDE {pn:0.00} BAR  OTHER SIDE {(pocket ? "A SMALL CLOSED SPACE" : $"{pf:0.00} BAR")}";
    }
}
