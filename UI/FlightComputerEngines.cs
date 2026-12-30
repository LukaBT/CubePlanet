namespace CubePlanet;

/// <summary>
/// The flight computer's engines page (VESSELS.md section 36): the engines of a stage seen from behind (click or drag over them to pick), the
/// groups made of them (switched, limited, named; keys 1 to 9 in the seat switch them), and what comes apart or joins: decouplers, docking
/// ports and hatches, landing legs.
/// </summary>
public static partial class UI
{
    /// <summary>--fccheck: the mouse put on this engine of the map and clicked.</summary>
    public static int FcPressEngine = -1;
    static int fcStage; static readonly HashSet<long> fcSel = new(); static bool fcPaint, fcPaintOn; static Vessel fcSelV; static int fcSelVer;
    static readonly Col[] kindCol = { new(1, .62f, .3f), new(.5f, .75f, 1), new(.62f, .9f, .55f), new(.85f, .6f, 1), new(1, .88f, .45f) };

    /// <summary>The groups shown (a docked ship's own), numbered from 1: what keys 1 to 9 switch.</summary>
    public static List<EngineGroup> GroupsHere(Vessel v)
    {
        if (v.Groups.Count == 0) return new(); EngineGroups.Clean(v); if (v.Seams.Count == 0) return v.Groups;
        var mine = FlightData.MineOf(v, (Pilot.PX, Pilot.PY, Pilot.PZ)); return v.Groups.Where(g => g.Cells.Any(mine)).ToList();
    }
    /// <summary>A number key in the seat (1 to 9): that group on or off. False: there is no such group (the key picks an item as usual).</summary>
    public static bool GroupKey(Vessel v, int n)
    {
        var gs = GroupsHere(v); if (n < 1 || n > gs.Count) return false; Note($"{n}: " + EngineGroups.Switch(v, gs[n - 1], !EngineGroups.On(v, gs[n - 1])), 2.5); fcAt = 0; return true;
    }

    static List<FcBox> FcEngines(Vessel v)
    {
        var res = new List<FcBox>(); var inf = VesselPhysics.Get(v); var mine = inf.Engines.Where(e => fd.Shows(v.At(e.X, e.Y, e.Z))).ToList();
        if (fcSelV != v || fcSelVer != v.PartVer) { var have = inf.Engines.Select(e => e.Key).ToHashSet(); if (fcSelV != v) fcSel.Clear(); fcSel.IntersectWith(have); fcSelV = v; fcSelVer = v.PartVer; }
        bool auto = EngineGroups.Auto(v); EngineGroups.Clean(v);

        // ---- the engines of a stage, from behind
        var stages = fd.Stages.Where(s => s.HasEngines).ToList(); fcStage = Math.Clamp(fcStage, 0, Math.Max(0, stages.Count - 1));
        var map = new FcBox(stages.Count > 0 ? $"{stages[fcStage].Name}: ENGINES FROM BEHIND (CLICK TO PICK)" : "ENGINES") { Col = 0 }; res.Add(map);
        if (stages.Count == 0) map.Note("NO MAIN ENGINES");
        else
        {
            var here = mine.Where(e => !e.D.Rcs && fd.StageOfSeg(e.Seg) == stages[fcStage]).ToList();
            if (stages.Count > 1) map.Buttons(stages.Select((s, i) => ((i == fcStage ? "> " : "") + s.Name, false, (Action)(() => { fcStage = i; fcSel.Clear(); }))).ToArray());
            map.Draw(17, (x, y, w) => FcEngineMap(v, here, x, y, w, 16.4 * lh));
            map.Buttons(("ALL", false, () => fcSel.UnionWith(here.Select(e => e.Key))), ("NONE", false, fcSel.Clear), ("INVERT", false, () => fcSel.SymmetricExceptWith(here.Select(e => e.Key))));
            var kinds = here.GroupBy(e => v.Get(e.X, e.Y, e.Z)).ToList(); int kn = 0;
            foreach (var k in kinds) { var c = kindCol[kn++ % kindCol.Length]; map.Rows.Add((1.15, (x, y, w) => FcPickRow($"{k.Count()} X {(DEFS[k.Key]?.Name ?? "ENGINE").ToUpperInvariant()}", k.ToList(), c, x, y, w))); }
        }

        // ---- thrusters, by the way they push
        var rcs = mine.Where(e => e.D.Rcs).ToList();
        if (rcs.Count > 0)
        {
            var b = new FcBox($"{rcs.Count} THRUSTERS (CLICK TO PICK)") { Col = 0 }; res.Add(b); var (px, py, pz) = Pilot.PodFrame();
            foreach (var (name, d) in new[] { ("PUSH FORWARD (NOSE)", py), ("PUSH BACK (TAIL)", -py), ("PUSH RIGHT", px), ("PUSH LEFT", -px), ("PUSH UP", -pz), ("PUSH DOWN", pz) })
            {
                var es = rcs.Where(e => M.Dot(e.Dir, d) > .7).ToList(); if (es.Count == 0) continue; int off = es.Count(e => v.RcsOff.Contains(e.Key));
                b.Rows.Add((1.15, (x, y, w) => FcPickRow($"{es.Count} {name}{(off > 0 ? $" ({off} OFF)" : "")}", es, cDim, x, y, w)));
            }
        }

        // ---- what is picked, and the groups
        var sel = inf.Engines.Where(e => fcSel.Contains(e.Key)).ToList(); var sb = new FcBox("PICKED") { Col = 0 }; res.Insert(1, sb);
        if (sel.Count == 0) sb.Note("NOTHING: CLICK ENGINES ON THE MAP, THEN MAKE A GROUP"); else FcWhat(sb, v, sel);
        while (sb.Lines < 5.7) sb.Note(""); // (the same height whatever is picked)
        var bs = new List<(string, bool, Action)>();
        if (sel.Count > 0) bs.Add(("MAKE A GROUP", false, () => { var g = new EngineGroup { Name = $"GROUP {v.Groups.Count + 1}", Cells = new(fcSel) }; v.Groups.Add(g); fcSel.Clear(); FcType(g, s => g.Name = string.IsNullOrWhiteSpace(s) ? g.Name : s.Trim()); }));
        if (mine.Any(e => !e.D.Rcs && !v.Groups.Any(g => g.Cells.Contains(e.Key)))) bs.Add(("READY-MADE GROUPS", false, () => Note($"{EngineGroups.Standard(v, e => fd.Stages.Count > 1 ? fd.StageOfSeg(e.Seg)?.No ?? 0 : 0, k => { var (x, y, z) = Vessel.Unkey(k); return fd.Shows(v.At(x, y, z)); })} group(s) made", 3)));
        if (bs.Count > 0) sb.Buttons(bs.ToArray()); if (auto) sb.Note("AN AUTOPILOT FLIES: LIMITS AND SWITCHES WAIT", cWarn);
        int no = 0; double lowest = stages.Count > 0 ? stages[0].MinY : 0;
        foreach (var g in GroupsHere(v))
        {
            no++; var es = EngineGroups.Engines(v, g); bool on = EngineGroups.On(v, g); int n = no; var main = es.Where(e => !e.D.Rcs).ToList();
            bool upper = !on && (SideBoosters.Of(v) is { } sides ? main.Any(e => !sides.First.Contains(e)) : main.Any(e => fd.StageOfSeg(e.Seg) is { } s && s.MinY > lowest + 1)); // (it would fire into the stage under it)
            var b = new FcBox($"{n}  {g.Name}") { Col = 1 + (n - 1) % 2 }; res.Add(b);
            if (fcTyping == g) b.Note("NAME: " + fcName + (Environment.TickCount64 / 400 % 2 == 0 ? "_" : ""), cWarn).Note("ENTER: KEEP IT   ESC: CANCEL");
            int part = main.Count(e => v.Engines.Contains(e.Key)), dry = main.Count(e => v.Engines.Contains(e.Key) && e.Out);
            b.Row("STATE", dry > 0 ? $"{dry} OUT OF PROPELLANT" : on ? "ON" : part > 0 ? $"{part} OF {main.Count} LIT" : "OFF", dry > 0 ? cBad : on ? cGood : part > 0 ? cWarn : cDim); FcWhat(b, v, es, g.Limit);
            b.Rows.Add((1.8, (x, y, w) => FcLimit(g, x, y, w)));
            b.Buttons((on ? $"SWITCH OFF ({n})" : $"SWITCH ON ({n})", upper, () => Note(EngineGroups.Switch(v, g, !on), 3)), ("PICK THESE", false, () => { fcSel.Clear(); fcSel.UnionWith(g.Cells); }));
            var more = new List<(string, bool, Action)> { ("RENAME", false, () => FcType(g, s => { if (!string.IsNullOrWhiteSpace(s)) g.Name = s.Trim(); })) };
            if (sel.Count > 0) more.Add(("SET TO PICKED", false, () => { g.Cells = new(fcSel); fcSel.Clear(); })); more.Add(("DELETE", true, () => v.Groups.Remove(g))); b.Buttons(more.ToArray());
            if (upper && fcAsk == b.Title + $"SWITCH ON ({n})") b.Note("IT WOULD FIRE INTO THE STAGE BELOW IT", cWarn);
        }
        int at = res.Count; FcJoints(v, res, auto); for (int i = at; i < res.Count; i++) res[i].Col = 1 + (no + i - at) % 2; return res;
    }

    /// <summary>Rows for a set of engines: how many of which, their thrust here and in a vacuum, their flow.</summary>
    static void FcWhat(FcBox b, Vessel v, List<VesselPhysics.EngineCell> es, double limit = 1)
    {
        foreach (var k in es.GroupBy(e => v.Get(e.X, e.Y, e.Z))) b.Row($"{k.Count()} X {(DEFS[k.Key]?.Name ?? "ENGINE").ToUpperInvariant()}", k.First().D.Rcs ? FcN(k.First().D.ThrustVac) + " EACH" : "");
        var main = es.Where(e => !e.D.Rcs).ToList(); if (main.Count == 0) return; double r = v.ToWorld(v.CoM).Len, bar = Atmosphere.Outside(r).Bar, th = main.Sum(e => e.D.Thrust(bar)) * limit;
        b.Row("THRUST HERE / VACUUM", $"{FcN(th)} / {FcN(main.Sum(e => e.D.ThrustVac) * limit)}").Row("LIFTS THE SHIP AT", $"T/W {(fd.Mass > 0 ? th / (fd.Mass * PlanetBody.Gravity(r)) : 0).ToString("0.00", IC)}").Row("PROPELLANT USED", $"{(main.Sum(e => e.D.MassFlow) * limit / 1000).ToString("N2", IC)} T/S");
    }
    static void FcPickRow(string text, List<VesselPhysics.EngineCell> es, Col c, double x, double y, double w)
    {
        bool all = es.All(e => fcSel.Contains(e.Key)); if (In(x, y - 1.5 * fs, w, 11 * fs)) Rect(x - 2 * fs, y - 1.5 * fs, w + 4 * fs, 11 * fs, 1, 1, 1, .07f);
        Rect(x, y, 7 * fs, 7 * fs, c.R, c.G, c.B, all ? 1 : .3f); Text(text, x + 12 * fs, y, fs, cDim.R, cDim.G, cDim.B); if (all) Text("PICKED", x + w - TextW("PICKED", fs) + fs, y, fs, cWhite.R, cWhite.G, cWhite.B);
        if (clicked && In(x, y - 1.5 * fs, w, 11 * fs)) { clicked = false; if (all) fcSel.ExceptWith(es.Select(e => e.Key)); else fcSel.UnionWith(es.Select(e => e.Key)); }
    }
    static void FcLimit(EngineGroup g, double x, double y, double w)
    {
        double bw = 15 * fs, vx = x + 11 * GW * fs, bx = vx + bw + 4 * fs, bl = w - (bx - x) - bw - 4 * fs; Text("THRUST", x, y + 3 * fs, fs, cDim.R, cDim.G, cDim.B);
        if (FcButton(vx, y, bw, "-", cWhite)) g.Limit = Math.Max(.05, Math.Round(g.Limit - .1, 2)); if (FcButton(x + w - bw, y, bw, "+", cWhite)) g.Limit = g.Limit < .1 ? .1 : Math.Min(1, Math.Round(g.Limit + .1, 2));
        Rect(bx, y, bl, 13 * fs, 1, 1, 1, .1f); var c = g.Limit < 1 ? cWarn : cBlue; Rect(bx, y, bl * g.Limit, 13 * fs, c.R, c.G, c.B, .55f); Text(FcP(g.Limit), bx + bl / 2, y + 3 * fs, fs, 1, 1, 1, 1, true);
        if (clicked && In(bx, y, bl, 13 * fs)) { clicked = false; g.Limit = Math.Clamp(Math.Round((mx - bx) / bl * 20) / 20, .05, 1); }
    }
    /// <summary>The engines as circles where they sit, seen from behind: filled when lit, red out of propellant, a white ring round those picked.</summary>
    static void FcEngineMap(Vessel v, List<VesselPhysics.EngineCell> es, double x, double y, double w, double h)
    {
        Rect(x, y, w, h, 0, 0, 0, .35f); if (es.Count == 0) return; V3 d = new(); foreach (var e in es) d += e.Dir; d = d.Len > 1e-6 ? M.Nrm(d) : new V3(0, 1, 0);
        V3 r = M.Nrm(M.Cross(d, Math.Abs(d.Z) < .9 ? new V3(0, 0, 1) : new V3(1, 0, 0))), u = M.Cross(d, r); double a0 = es.Min(e => M.Dot(e.At, r)), a1 = es.Max(e => M.Dot(e.At, r)), b0 = es.Min(e => M.Dot(e.At, u)), b1 = es.Max(e => M.Dot(e.At, u));
        double s = Math.Min(Math.Min(w / (a1 - a0 + 2), h / (b1 - b0 + 2)), h / 4), cx = x + w / 2, cy = y + h / 2; var kinds = es.Select(e => v.Get(e.X, e.Y, e.Z)).Distinct().ToList(); VesselPhysics.EngineCell hot = null;
        int mk = 0;
        foreach (var e in es)
        {
            double ex = cx + (M.Dot(e.At, r) - (a0 + a1) / 2) * s, ey = cy - (M.Dot(e.At, u) - (b0 + b1) / 2) * s, rad = s * .42; if (FcPressEngine == mk++) { mx = ex; my = ey; clicked = true; FcPressEngine = -1; } var c = kindCol[kinds.IndexOf(v.Get(e.X, e.Y, e.Z)) % kindCol.Length]; bool lit = v.Engines.Contains(e.Key); if (lit && e.Out) c = cBad;
            Circle(ex, ey, rad, true, 1, c.R, c.G, c.B, lit ? .95f : .3f); if (fcSel.Contains(e.Key)) Circle(ex, ey, rad * 1.08, false, Math.Max(2, 2 * fs), 1, 1, 1, 1);
            double mdx = mx - ex, mdy = my - ey; if (mdx * mdx + mdy * mdy < s * s * .22) hot = e;
        }
        if (!down) fcPaint = false;
        if (clicked && In(x, y, w, h)) { clicked = false; fcPaint = true; fcPaintOn = hot == null || !fcSel.Contains(hot.Key); }
        if (fcPaint && hot != null) { if (fcPaintOn) fcSel.Add(hot.Key); else fcSel.Remove(hot.Key); }
        string tip = hot != null ? $"{DEFS[v.Get(hot.X, hot.Y, hot.Z)]?.Name.ToUpperInvariant()}: {(v.Engines.Contains(hot.Key) ? hot.Out ? "OUT OF PROPELLANT" : "LIT" : "OFF")}, {FcN(hot.D.ThrustVac)}" : "BRIGHT: LIT   RING: PICKED"; Text(tip, x + 4 * fs, y + h - 9 * fs, fs, cDim.R, cDim.G, cDim.B);
    }

    // ---------- what comes apart and joins ----------
    static void FcJoints(Vessel v, List<FcBox> res, bool auto)
    {
        int no = 0;
        foreach (var j in fd.Joints())
        {
            var b = new FcBox($"DECOUPLER {++no}{(j.Far ? " (ON THE DOCKED SHIP)" : j.Hull ? " (WHOLE HULL)" : "")}"); res.Add(b); b.Row("WHERE", j.Far ? j.Cells.Count > 1 ? $"{j.Cells.Count} BLOCKS" : "1 BLOCK" : $"{j.Up.ToString("0", IC)} M UP{(j.Cells.Count > 1 ? $", {j.Cells.Count} BLOCKS" : "")}").Row("BETWEEN", $"{j.A} AND {j.B}").Row("PUSHES APART WITH", $"{(j.Cells.Sum(c => c.Impulse) / 1000).ToString("N1", IC)} KN S");
            b.Buttons(("FIRE IT", true, () => FcDo(v, q => $"{VesselSplit.Fire(q, j.Cells).Count - 1} part(s) let go")), ("SHOW", false, () => FcMark(v, j.Cells.Select(c => (c.X, c.Y, c.Z)))));
        }
        no = 0;
        if (VesselDocking.Broken(v))
        {
            var bb = new FcBox("DOCKED, BUT THE HATCH IS BROKEN"); res.Add(bb); bb.Note("ONLY DOCKING PORTS LET GO: IT CAN'T UNDOCK", cWarn).Note("BUILD A NEW HATCH WHERE IT WAS,").Note("OR MINE THE BLOCKS THAT HOLD THE TWO");
        }
        foreach (var d in fd.Docks())
        {
            var b = new FcBox($"DOCKING {(d.Hatch ? "HATCH" : "PORT")} {++no}"); res.Add(b); b.Row("WHERE", $"{d.Up.ToString("0", IC)} M UP, {d.P.Size} X {d.P.Size}").Row("STATE", d.Docked ? $"DOCKED{(d.With != null ? " TO " + d.With.ToUpperInvariant() : "")}" : "FREE", d.Docked ? cGood : cDim);
            if (d.Hatch) b.Row("HATCH", d.Open ? "OPEN" : "CLOSED", d.Open && !d.Docked ? cBad : null);
            var at = v.At(d.P.X, d.P.Y, d.P.Z); var bs = new List<(string, bool, Action)>();
            if (d.Docked) bs.Add(("UNDOCK", true, () => { if (auto) { Note("An autopilot is flying: switch it off first", 3); return; } int n = VesselDocking.Undock(v, (d.P.X, d.P.Y, d.P.Z)); Note(n > 0 ? $"Undocked ({n})" : VesselDocking.UndockRefused ?? "Not docked", 3); }));
            if (d.Hatch) bs.Add((d.Open ? "CLOSE HATCH" : "OPEN HATCH", false, () => BEH[at.Id].OnUse(at, at.Id, at.State))); bs.Add(("SHOW", false, () => FcMark(v, new[] { (d.P.X, d.P.Y, d.P.Z) }))); b.Buttons(bs.ToArray());
        }
        var ch = VesselPhysics.Get(v).Chutes;
        if (ch.Count > 0)
        {
            var b = new FcBox("PARACHUTES"); res.Add(b); int N(int s) => ch.Count(c => Parachutes.State(v, c) == s); int pk = N(Parachutes.Packed), op = N(Parachutes.Open), us = N(Parachutes.Used), gn = N(Parachutes.Gone);
            foreach (var g in ch.GroupBy(c => v.Get(c.X, c.Y, c.Z))) b.Row($"{g.Count()} X {DEFS[g.Key].Name.ToUpperInvariant()}", $"{g.First().D.Diameter.ToString("0", IC)} M");
            b.Row("STATE", string.Join(", ", new[] { (op, "OPEN"), (pk, "PACKED"), (us, "TO PACK"), (gn, "GONE") }.Where(q => q.Item1 > 0).Select(q => $"{q.Item1} {q.Item2}")), gn > 0 ? cBad : us > 0 ? cWarn : cGood);
            V3 com = v.ToWorld(v.CoM); double rho = VesselPhysics.DensityAt(com), all = Parachutes.Areas(v).all, sp = Parachutes.LandingSpeed(v.Mass, all, com);
            if (all > 0) b.Row("LANDING ON ALL OF THEM", double.IsInfinity(sp) ? "NO AIR HERE" : $"{sp.ToString("0.0", IC)} M/S");
            if (pk > 0 && rho > 0) foreach (var g in ch.Where(c => Parachutes.State(v, c) == Parachutes.Packed).GroupBy(c => v.Get(c.X, c.Y, c.Z))) { double safe = Parachutes.OpenUnder(g.First().D, rho); b.Row($"{DEFS[g.Key].Name.ToUpperInvariant()}: OPENS UNDER", safe > 9999 ? "ANY SPEED" : $"{safe.ToString("0", IC)} M/S", v.Vel.Len > safe ? cBad : null); }
            if (pk > 0) { var (can, why) = Parachutes.Ready(v); b.Row("OPEN NOW", can ? "YES" : "NO: " + Parachutes.Short(why), can ? cGood : cDim); }
            bool byH = ch.All(c => Parachutes.Ent(v, c)?.Num("auto") > .5);
            b.Buttons(("OPEN", false, () => Note(Parachutes.Press(v), 4)), (byH ? "BY HEIGHT: ON" : "BY HEIGHT: OFF", false, () => { foreach (var c in ch) Parachutes.Ent(v, c)?.SetNum("auto", byH ? 0 : 1); Note(byH ? "The parachutes open only by hand" : "The parachutes open by themselves at the height set in their panels", 4); }),
                ("PACK", false, () => Note(Parachutes.Pack(v), 4)), ("CUT LOOSE", true, () => Note(Parachutes.Cut(v), 4)));
        }
        if (fd.Shields.n > 0 || v.Hot != null || Atmosphere.Planet.Bar > 0 && VesselPhysics.Get(v).Engines.Count > 0)
        {
            var b = new FcBox("HEAT OF RE-ENTRY"); res.Add(b); if (fd.Shields.n > 0) b.Row($"{fd.Shields.n} HEAT SHIELD{(fd.Shields.n == 1 ? "" : "S")}", $"{(fd.Shields.left * 100).ToString("0", IC)}% LEFT", fd.Shields.left < .2 ? cBad : fd.Shields.left < .5 ? cWarn : cGood); else b.Row("HEAT SHIELD THAT CHARS", "NONE", cDim);
            if (v.Hot is { Near: > 0 } hot && hot.Id > 0) b.Row("THE AIR IT STOPS", $"{(hot.Air - 273.15).ToString("0", IC)} C").Row("CLOSEST TO ITS LIMIT", $"{DEFS[hot.Id].Name.ToUpperInvariant()} {(hot.Hot - 273.15).ToString("0", IC)} C", hot.Near > .85 ? cBad : hot.Near > .6 ? cWarn : null).Bar(hot.Near, hot.Near > .85 ? cBad : hot.Near > .6 ? cWarn : cGood);
            else { double sp = PlanetBody.OrbitSpeed(v.ToWorld(v.CoM).Len); b.Row($"AIR STOPPED FROM {sp.ToString("0", IC)} M/S", $"{(Reentry.Stopped(Atmosphere.Outside(World.R), sp) - 273.15).ToString("0", IC)} C"); }
            b.Row("IN THIS WORLD", Reentry.Name(Reentry.Mult)); b.Buttons(new[] { 0, 1, Reentry.LifeSize }.Where(m => Math.Abs(m - Reentry.Mult) > .01).Select(m => (Reentry.Name(m), false, (Action)(() => { Reentry.Mult = m; Note($"Heat of re-entry in this world: {Reentry.Name(m).ToLowerInvariant()}", 4); }))).ToArray());
        }
        if (fd.Legs.Count > 0)
        {
            int outs = fd.Legs.Count(l => LandingLegBehavior.Deployed(v, l.x, l.y, l.z)); bool allOut = outs == fd.Legs.Count; var b = new FcBox("LANDING LEGS"); res.Add(b); b.Row($"{fd.Legs.Count} LEGS", allOut ? "OUT" : outs == 0 ? "IN" : $"{outs} OUT", allOut ? cGood : outs == 0 ? cDim : cWarn);
            b.Buttons((allOut ? "FOLD THEM IN" : "PUT THEM OUT", allOut && v.Asleep, () => { int n = 0; foreach (var (x, y, z) in fd.Legs) if (LandingLegBehavior.Deployed(v, x, y, z) == allOut && LandingLegBehavior.Set(v, x, y, z, !allOut).StartsWith("Landing leg")) n++; Note($"{n} landing leg(s) {(allOut ? "in" : "out")}", 3); }));
        }
    }
    static void FcMark(Vessel v, IEnumerable<(int x, int y, int z)> cells) { Highlight.ClearMarks(); foreach (var (x, y, z) in cells) Highlight.Mark(Highlight.CellCorners(v.At(x, y, z)), 1, .85f, .3f, 30); Note("Marked yellow on the ship for 30 s", 3); }
}
