namespace CubePlanet;

/// <summary>
/// Balloons and airships (VESSELS.md section 87): a closed envelope of any shape, a Balloon Regulator in its wall (the room's valve), and whatever hangs under it. Nothing knows it is an airship: it
/// is held up by the weight of the air it takes the place of, less what is in it, on any world with air (<see cref="Buoyancy.Air"/>).
/// <list type="bullet">
/// <item><b>Hydrogen</b>: from the liquid hydrogen tanks aboard. The rest of the envelope is a bag of outside air, as in an airship: pumped in by the regulator it weighs the ship down, let out it
/// makes it lighter, and no hydrogen is lost. The bag keeps the envelope full: what the air outside does with height is made up for by it, and only when there is none left in it hydrogen goes out.
/// The gas is as warm as the air outside (nothing keeps it warmer).</item>
/// <item><b>Hot air</b>: the envelope is open at the bottom, the outside's air in it heated by the regulator's burner (liquid methane from tanks aboard, where the air has oxygen to burn it in), else
/// by electricity. It loses heat through its cloth, and is let cool through a flap on top.</item>
/// <item><b>The pilot</b>: H up, N down; let go, it holds the height it is at, with nobody aboard too. On the ground it stays there.</item>
/// </list>
/// </summary>
public static class Balloons
{
    public sealed class Cell { public int X, Y, Z; public VesselPart.BalloonDef D; }
    /// <summary>How fast it goes back to a height it holds at most (m/s; with the key held three times that is asked of it: as fast as its lift goes through the air); how long its speed takes to follow at least (s), and its height (s); how much hotter than the air outside its cloth stands (K); the share of its
    /// hot air the flap lets out a second; what air pumped in, let out goes at (m^3 a second and m^3 of envelope); how full it is filled (share of what its cloth holds over the outside), and with spare lift asked for: more hydrogen, held down by air pressed into the bag, for what will stand on it.</summary>
    public const double MaxClimb = 4, T1 = 3, T2 = 20, Hotter = 100, Flap = .03, Out = .004, Taut = .12, TautSpare = .85, MethaneJ = 50e6;
    public static GasRoom Room(BlockPos p) => GasRooms.Of(p) is { } r && r.Valve.Key == p.Key ? r : null;
    public static bool Hot(BlockEntity e) => e.Num("hot") > .5;
    static double Mol(double[] comp) => Substance.MolarMass(comp);

    /// <summary>What the envelope holds up (kg; less what is in it): the air outside it takes the place of. bar, t, mol: that air's pressure, temperature and molar mass, rho its density.</summary>
    static double Lift(GasRoom r, BlockEntity e, double rho, in Atmosphere.Air air)
    {
        if (r.Leaking || r.Cells == null || rho <= 0 || air.Bar <= 0) return 0; if (Hot(e)) { double tOut = e.Num("t_out") is > 0 and var o ? o : air.T; return r.Free * rho * (1 - tOut / Math.Max(r.Temp, tOut)); }
        double bag = e.Num("bag"), n = r.C.GasMol + bag; if (n <= 0) return 0; double full = Math.Min(1, n * CubePlanet.Gas.R * air.T / (r.Volume * air.Bar * 1e5));
        return r.Free * rho * full - r.C.Kg - bag * Mol(air.Comp ?? CubePlanet.Gas.CompOf(air.Gas));
    }
    public static double Lift(GasRoom r, double rho) => BlockStates.entities.TryGetValue(r.Valve.Key, out var e0) ? Lift(r, e0, rho, Atmosphere.Outside(r.Valve)) : r.Valve.Vessel?.Entity(r.Valve.X, r.Valve.Y, r.Valve.Z) is { } e ? Lift(r, e, rho, Atmosphere.Outside(r.Valve)) : 0;
    /// <summary>Its pressure over the outside's (bar).</summary>
    static double Over(GasRoom r, BlockEntity e, in Atmosphere.Air air) => Hot(e) ? 0 : (r.C.GasMol + e.Num("bag")) * CubePlanet.Gas.R * air.T / (r.Volume * 1e5) - air.Bar;

    /// <summary>What it lifts and what it weighs: all envelopes together (kg), what they could lift with nothing but hydrogen in them (or as hot as they stand).</summary>
    public static (double lift, double most, double weighs, int n) Load(Vessel v)
    {
        double lift = 0, most = 0; int n = 0; foreach (var c in VesselPhysics.Get(v).Balloons) if (v.Entity(c.X, c.Y, c.Z) is { } e && Room(v.At(c.X, c.Y, c.Z)) is { } r)
            {
                var air = Atmosphere.Outside(r.Valve); double rho = air.Density; n++; lift += Lift(r, e, rho, air); if (Hot(e)) { double t = e.Num("t_out") is > 0 and var o ? o : air.T; most += r.Free * rho * (1 - t / (t + Hotter)); } else most += r.Free * (rho - air.Bar * 1e5 * Substance.M[Substance.H2] / (CubePlanet.Gas.R * air.T));
            }
        return (lift, most, v.Mass, n);
    }

    /// <summary>One step of a vessel's regulators (h s), before its forces.</summary>
    public static void Step(Vessel v, VesselPhysics.Info inf, V3 comW, V3 g, double h)
    {
        var list = inf.Balloons; double gl = g.Len; if (list.Count == 0 || gl <= 0) return; V3 up = M.Nrm(comW); var first = v.Entity(list[0].X, list[0].Y, list[0].Z); if (first == null) return;
        double alt = comW.Len - R, vz = M.Dot(v.Vel, up), acc = first.Num("acc"), last = first.Num("vz"); acc += ((vz - last) / h - acc) * Math.Min(1, h / .5); first.SetNum("vz", vz); first.SetNum("acc", acc);
        double cmd = M.Dot(v.DirToWorld(v.Trans), up), want = double.NaN; bool down = M.Dot(v.ContactAcc, up) > .5; // (the ground under it; what stands on it pushes the other way)
        if (Math.Abs(cmd) > .1) { want = Math.Sign(cmd) * MaxClimb * 3; first.SetNum("asked", Math.Sign(cmd)); first.SetNum("holds", 0); }
        else if (first.Num("asked") != 0) { bool hold = !(down && first.Num("asked") < 0); first.SetNum("asked", 0); first.SetNum("holds", hold ? 1 : 0); first.SetNum("hold", alt); }
        if (double.IsNaN(want) && first.Num("holds") > .5) { double off = first.Num("hold") - alt; want = Math.Sign(off) * Math.Min(MaxClimb, Math.Min(Math.Abs(off) / T2, Math.Sqrt(Math.Abs(off) * .12))); }
        // heavier (+) or lighter by so many kg a second: all of them together, each its share
        if (first.Num("holds") > .5 && Math.Abs(alt - first.Num("hold")) < .3 && Math.Abs(vz) < .02) want = double.NaN; // (there, and still)
        double all = 0, lift = 0, quick = 0; foreach (var c in list) if (v.Entity(c.X, c.Y, c.Z) is { } e0 && Room(v.At(c.X, c.Y, c.Z)) is { Leaking: false, Cells: not null } r0)
            { var a0 = Atmosphere.Outside(r0.Valve); double rho0 = a0.Density, l0 = Lift(r0, e0, rho0, a0); all += r0.Free; lift += l0; quick += Hot(e0) ? c.D.BurnerKw * 1000 / Math.Max(r0.HeatCap, 1) * r0.Free * rho0 / Math.Max(250, r0.Temp) * .5 : Math.Max(.3 * r0.Free * Out, Math.Min(r0.Free * Out, .6 * c.D.PumpKw * 1000 / Math.Max(500, Over(r0, e0, a0) * 1e5))) * rho0; }
        if (all <= 0 || quick <= 0) return;
        // what it would have over its weight for the speed wanted: as strong as what changes its lift can follow in some seconds (chasing the speed itself it swung up and down for ever). What else
        // holds it up or down (its blocks' own volume, other rooms, a ship standing on it) shows in how it speeds up, less the air's drag
        double excess = lift - v.Mass, bias = first.Num("bias"), tv = Math.Max(T1, v.Mass / gl * MaxClimb / (6 * quick)); if (!down) { double drag = .5 * Atmosphere.Outside(comW.Len).Density * vz * Math.Abs(vz) * inf.CdA[M.Dot(v.Ey, up) * vz >= 0 ? 2 : 3]; bias += (excess - (v.Mass * acc + drag) / gl - bias) * Math.Min(1, h / 4); first.SetNum("bias", bias); }
        double rate = double.IsNaN(want) ? 0 : (excess - bias - v.Mass / gl * (want - vz) / tv) / 1.5;
        // several of them hold it level too: more in those on its high side (less what its rocking is already taking it back by)
        V3 tilt = new(); double lever = 0; if (list.Count > 1) { V3 ax = M.Cross(v.Ey, up); V3 wh = v.AngVel - up * M.Dot(v.AngVel, up); tilt = ax - wh * 6; if (tilt.Len > .3) tilt = tilt / tilt.Len * .3; if (tilt.Len < .002) tilt = new(); foreach (var c in list) lever = Math.Max(lever, Level(v, c, up).Len); }
        foreach (var c in list)
        {
            var e = v.Entity(c.X, c.Y, c.Z); var r = Room(v.At(c.X, c.Y, c.Z)); if (e == null || r == null || r.Cells == null || r.Leaking) { if (e != null) { e.SetNum("ask", 0); e.SetNum("burns", 0); } continue; }
            var air = Atmosphere.Outside(r.Valve); if (air.IsVacuum) continue; double q = rate * r.Free / all, rho = air.Density; if (tilt.Len2 > 0 && lever > 0) q -= M.Dot(M.Cross(Level(v, c, up), up), tilt) / lever * r.Free * Out * rho * 2; if (Hot(e)) Heat(v, inf, c, e, r, air, rho, q, h, !double.IsNaN(want) || first.Num("holds") > .5); else Pump(v, inf, c, e, r, air, rho, q, h);
        }
    }
    /// <summary>An envelope's middle from the vessel's middle of mass, level (world).</summary>
    static V3 Level(Vessel v, Cell c, V3 up) { V3 at = new(c.X + .5, c.Y + .5, c.Z + .5); if (Room(v.At(c.X, c.Y, c.Z)) is { Box.Set: true } r) at = new((r.Box.X0 + r.Box.X1 + 1) * .5, (r.Box.Y0 + r.Box.Y1 + 1) * .5, (r.Box.Z0 + r.Box.Z1 + 1) * .5); V3 d = v.DirToWorld(at - v.CoM); return d - up * M.Dot(d, up); }
    /// <summary>Each envelope's part of what they carry, so that it hangs level: even, and more where it is heavy (all on one line: along it only).</summary>
    static double[] Shares(Vessel v, List<Cell> l)
    {
        int n = l.Count; var s = new double[n]; V3 up = M.Nrm(v.ToWorld(v.CoM)), x = M.Nrm(v.Ex - up * M.Dot(v.Ex, up)), z = M.Cross(x, up); var p = l.Select(c => Level(v, c, up)).Select(d => (x: M.Dot(d, x), z: M.Dot(d, z))).ToList(); double mx = p.Average(q => q.x), mz = p.Average(q => q.z);
        double xx = p.Sum(q => (q.x - mx) * (q.x - mx)) + 1e-6, zz = p.Sum(q => (q.z - mz) * (q.z - mz)) + 1e-6, xz = p.Sum(q => (q.x - mx) * (q.z - mz)), det = xx * zz - xz * xz, a = 0, b = 0; if (det > 1e-3 * xx * zz) { a = (-mx * zz + mz * xz) / det; b = (-mz * xx + mx * xz) / det; } else if (xx > zz) a = -mx / xx; else b = -mz / zz;
        for (int i = 0; i < n; i++) s[i] = Math.Max(0, 1.0 / n + a * (p[i].x - mx) + b * (p[i].z - mz)); double all = s.Sum(); for (int i = 0; i < n; i++) s[i] /= all; return s;
    }
    /// <summary>Outside air into the bag, by the pump, or out of it.</summary>
    static void Pump(Vessel v, VesselPhysics.Info inf, Cell c, BlockEntity e, GasRoom r, in Atmosphere.Air air, double rho, double q, double h)
    {
        double mol = Mol(air.Comp ?? CubePlanet.Gas.CompOf(air.Gas)), bag = e.Num("bag"), over = Over(r, e, air); if (over < 0) q = Math.Max(q, 1e9); // (limp: air in, whatever its height does)
        if (over > r.WeakRating * .9 && q > 0) q = 0;
        double flow = 0, press = Math.Max(500, over * 1e5), most = Math.Min(r.Free * Out, .6 * c.D.PumpKw * 1000 / press) * rho; // (kg/s)
        if (q > 0) { flow = Math.Min(q, most); e.SetNum("ask", Math.Clamp(flow / rho * press / (.6 * c.D.PumpKw * 1000), 0, 1)); flow *= e.Num("powered"); if (over < 0) flow = Math.Min(flow, -over * 1e5 * r.Volume / (CubePlanet.Gas.R * air.T) * mol / h); }
        else { e.SetNum("ask", 0); flow = -Math.Min(Math.Min(-q, r.Free * Out * rho), Math.Max(0, over) * 1e5 * r.Volume / (CubePlanet.Gas.R * air.T) * mol / h); } // (never under the outside's: it would go limp)
        bag = Math.Max(0, bag + flow * h / mol); if (q < -.5 && over < .003 && bag > 0)
        {   // nothing left to let out, and too heavy still (something was put on it): hydrogen from its tanks in the place of air
            double n = Math.Min(bag, Math.Min(-q / (mol - Substance.M[Substance.H2]), 1000) * h), got = Draw(v, inf, "liquid_hydrogen", n * Substance.M[Substance.H2]) / Substance.M[Substance.H2]; if (got > 0) { var cc = r.C; cc.G[Substance.H2] += got; r.Write(cc); bag -= got; }
        }
        e.SetNum("bag", bag); e.SetNum("flow", flow); Relief(r, e, air);
    }
    /// <summary>Just closed: the outside's air in it.</summary>
    internal static void Limp(GasRoom r, in Atmosphere.Air air) { r.Write(new Contents { T = air.T }); r.Temp = GasRooms.OutsideT(r.Valve); if (BlockStates.EntityOrNew(r.Valve, r.Valve.Id) is { } e) e.SetNum("bag", air.IsVacuum ? 0 : air.Bar * 1e5 * r.Volume / (CubePlanet.Gas.R * air.T)); }
    /// <summary>What its cloth can't hold goes out: air from the bag first, then hydrogen.</summary>
    static void Relief(GasRoom r, BlockEntity e, in Atmosphere.Air air)
    {
        double over = Over(r, e, air) - r.WeakRating; if (over <= 0) return; double n = over * 1e5 * r.Volume / (CubePlanet.Gas.R * air.T), bag = e.Num("bag"), b = Math.Min(n, bag); e.SetNum("bag", bag - b);
        if (n - b > 0) { var cc = r.C; cc.Take(r.Volume, n - b); r.Write(cc); }
    }
    public static void Relief(GasRoom r) { if (r.Valve.Vessel?.Entity(r.Valve.X, r.Valve.Y, r.Valve.Z) is { } e && !Hot(e)) Relief(r, e, Atmosphere.Outside(r.Valve)); }

    /// <summary>The burner, or the flap.</summary>
    static void Heat(Vessel v, VesselPhysics.Info inf, Cell c, BlockEntity e, GasRoom r, in Atmosphere.Air air, double rho, double q, double h, bool flown)
    {
        double tOut = GasRooms.OutsideT(r.Valve); e.SetNum("t_out", tOut); r.EnvelopeCap = r.Free * rho * 1005 + Cloth(r); double T = Math.Max(r.Temp, tOut), slope = r.Free * rho * tOut / (T * T); // (kg of lift a kelvin)
        // its heat goes by its own steps while it is under way: what the burner and the current put in, what the flap lets out, what goes out through the cloth
        double loss = GasRooms.HullLoss(air, tOut) * Math.Max(1, r.Cells.Barriers.Count), k = loss * h / r.EnvelopeCap, was = r.Temp; r.Temp = tOut + (was - tOut) * Math.Exp(-k) + (r.HeatIn - r.Cooled) / r.EnvelopeCap; r.HeatInW = r.HeatIn / h; r.CoolW = r.Cooled / h; r.HeatOutW = loss * (was - tOut); r.HeatIn = r.HeaterIn = r.Cooled = 0; r.Temp = Math.Clamp(r.Temp, Math.Min(tOut, was), 1000); T = Math.Max(r.Temp, tOut);
        double dT = -q / Math.Max(slope, 1e-9), hold = flown ? Math.Max(0, r.HeatOutW) : 0, w = dT * r.EnvelopeCap + hold; if (T > tOut + Hotter) w = Math.Min(w, hold * .9);
        e.SetNum("flow", 0); if (w < 0) { e.SetNum("ask", 0); e.SetNum("burns", 0); r.Cooled += Math.Min(-w, Flap * (T - tOut) * r.EnvelopeCap) * h; return; }
        Fire(v, inf, c, e, r, air, w, h);
    }
    static void Fire(Vessel v, VesselPhysics.Info inf, Cell c, BlockEntity e, GasRoom r, in Atmosphere.Air air, double w, double h)
    {
        double most = c.D.BurnerKw * 1000, want = Math.Min(w, most) * h, kg = want / MethaneJ; e.SetNum("burns", 0);
        if (air.O2Bar >= Atmosphere.BurnO2 && want > 0) { double got = Draw(v, inf, "liquid_methane", kg); if (got > 0) { r.HeatIn += got * MethaneJ; e.SetNum("burns", got * MethaneJ / h); e.SetNum("ask", 0); w -= got * MethaneJ / h; if (got >= kg * .999) return; } }
        e.SetNum("ask", Math.Clamp(w / (c.D.HeatKw * 1000), 0, 1)); // (the current's heat gets into the room by itself: EnergyNet)
    }
    /// <summary>So many kg of a liquid out of the tanks aboard; what there was.</summary>
    static double Draw(Vessel v, VesselPhysics.Info inf, string prop, double kg)
    {
        double left = kg; foreach (var t in inf.Tanks) if (left > 0 && t.Prop == prop && v.Entity(t.X, t.Y, t.Z) is { } te && te.Num("fill") is > 0 and var f) { double q = Math.Min(f, left); te.SetNum("fill", f - q); left -= q; } return kg - left;
    }
    static double Tanked(Vessel v, string prop) { double s = 0; foreach (var t in VesselPhysics.Get(v).Tanks) if (t.Prop == prop) s += v.Entity(t.X, t.Y, t.Z)?.Num("fill") ?? 0; return s; }
    /// <summary>What its walls take to warm by a kelvin (J): cloth next to nothing (GasRoom.HeatCap counts a wall as 250 kJ/K).</summary>
    static double Cloth(GasRoom r)
    {
        if (r.ClothOf == r.Cells) return r.ClothCap; double s = 0; foreach (var w in r.Cells.Walls) s += Math.Min(2.5e5, (DEFS[w.Id]?.Mass ?? 0) * 900); r.ClothOf = r.Cells; return r.ClothCap = s;
    }

    /// <summary>Asleep in the air: its hot air is kept as warm as it is.</summary>
    internal static void Doze(Vessel v, BlockEntity e, double dt)
    {
        if (e.Num("afloat") > .5 && Math.Abs(v.Mass - e.Num("rest_kg")) > 5) { v.Asleep = false; v.SleepT = 0; return; } // (something put aboard, or somebody)
        if (!Hot(e) || Room(e.Pos) is not { Leaking: false, Cells: not null } r || e.Num("afloat") < .5) return; var inf = VesselPhysics.Get(v); foreach (var c in inf.Balloons) if (c.X == e.Pos.X && c.Y == e.Pos.Y && c.Z == e.Pos.Z)
            { Fire(v, inf, c, e, r, Atmosphere.Outside(e.Pos), Math.Max(0, r.HeatOutW), dt); if (e.Num("burns") <= 0 && e.Num("powered") < .99) v.Asleep = false; }
    }
    /// <summary>Held up in the air, still, at the height it holds: it may sleep there, as a ship does afloat.</summary>
    public static bool Rests(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Balloons.Count == 0 || v.Entity(inf.Balloons[0].X, inf.Balloons[0].Y, inf.Balloons[0].Z) is not { } e) return false; V3 c = v.ToWorld(v.CoM); double vz = M.Dot(v.Vel, M.Nrm(c)); bool still = M.Dot(v.ContactAcc, M.Nrm(c)) < .5 && e.Num("holds") > .5 && Math.Abs(c.Len - R - e.Num("hold")) < .5 && Math.Abs(vz) < .03 && v.Vel.Len < .06;
        foreach (var b in inf.Balloons) if (v.Entity(b.X, b.Y, b.Z) is { } o) { o.SetNum("afloat", still ? 1 : 0); o.SetNum("rest_kg", v.Mass); } return still;
    }

    /// <summary>Fills its envelopes so that together they carry it, taut (creative: out of nothing, else from its hydrogen tanks); hot air: warmed at once (creative). What to say about it.</summary>
    public static string Fill(Vessel v, bool creative)
    {
        var inf = VesselPhysics.Get(v); var l = inf.Balloons.Select(c => (c, e: v.Entity(c.X, c.Y, c.Z), r: Room(v.At(c.X, c.Y, c.Z)))).Where(q => q.e != null && q.r is { Leaking: false, Cells: not null }).ToList(); if (l.Count == 0) return "No closed envelope: airtight blocks all round, the regulator in its wall";
        var air = Atmosphere.Outside(l[0].r.Valve); if (air.IsVacuum) return "There is no air here to float in"; double rho = air.Density, V = l.Sum(q => q.r.Free), kg = v.Mass; foreach (var q in l) q.r.Vent = false;
        if (l.All(q => Hot(q.e)))
        {
            double t = GasRooms.OutsideT(l[0].r.Valve), need = kg / (V * rho), T = need < 1 ? t / (1 - need) : 1e9; bool can = T <= t + Hotter; if (creative) foreach (var q in l) { q.r.Temp = Math.Min(T, t + Hotter); q.e.SetNum("t_out", t); }
            return can ? $"{(creative ? "Heated" : "It flies")} at {T - 273.15:0} C, of {t + Hotter - 273.15:0} its cloth stands. H: up" : $"Too heavy by {Mass.Text(kg - V * rho * (1 - t / (t + Hotter)))} for hot air here: a bigger envelope, or hydrogen";
        }
        double mol = Mol(air.Comp ?? CubePlanet.Gas.CompOf(air.Gas)), h2 = Substance.M[Substance.H2], rt = CubePlanet.Gas.R * air.T, had = 0, put = 0, over = 0; double N = (air.Bar + (l.Any(q => q.e.Num("spare") > .5) ? TautSpare : Taut) * l.Min(q => q.r.WeakRating)) * 1e5 / rt; // (mol a m^3)
        double wantH = Math.Clamp((kg - V * rho + N * V * mol) / (mol - h2), 0, N * V); over = kg - (V * rho - N * V * h2); double tank = creative ? 1e18 : Tanked(v, "liquid_hydrogen");
        foreach (var q in l) had += q.r.C.G[Substance.H2]; double add = Math.Min((wantH - had) * h2, tank); if (!creative && add > 0) Draw(v, inf, "liquid_hydrogen", add); double nH = had + add / h2;
        var parts = Shares(v, l.Select(q => q.c).ToList()); int at = 0; foreach (var q in l)
        {   // (its share of the weight lifted: the hydrogen for that)
            double need = parts[at++] * (V * rho - N * V * mol + nH * (mol - h2)) - q.r.Free * (rho - N * mol), n = Math.Clamp(need / (mol - h2), 0, N * q.r.Free); var cc = new Contents { T = air.T }; cc.G[Substance.H2] = n; q.r.Write(cc); put += n; q.e.SetNum("bag", Math.Max(0, N * q.r.Free - n)); }
        string hy = $"{Mass.Text(nH * h2)} of hydrogen in {V:#,0} m3"; if (over > 0) return $"Too heavy by {Mass.Text(over)}: {hy}. A bigger envelope, or less aboard"; if (nH < wantH * .995) return $"{hy}: it needs {Mass.Text((wantH - nH) * h2)} more (liquid hydrogen tanks aboard)"; return $"{hy}: it floats, and could carry {Mass.Text(-over)} more. H: up, N: down";
    }

    /// <summary>"BALLOON: HOLDS 1,200 M, LIFTS 6.1 T OF ITS 6.1 T" in the seat's HUD.</summary>
    public static string HudText(Vessel v, VesselPhysics.Info inf)
    {
        if (inf.Balloons.Count == 0 || v.Entity(inf.Balloons[0].X, inf.Balloons[0].Y, inf.Balloons[0].Z) is not { } e) return ""; var (lift, most, w, n) = Load(v); if (n == 0) return "\nBALLOON: NO CLOSED ENVELOPE"; if (most < w) return $"\nBALLOON: {Mass.Text(w - most).ToUpperInvariant()} TOO HEAVY FOR THE AIR HERE{(Pilot.V == v && Pilot.Mass() > 200 ? $": YOU CARRY {Mass.Text(Pilot.Mass()).ToUpperInvariant()}, EMPTY YOUR POCKETS" : "")}";
        return $"\nBALLOON: {(e.Num("holds") > .5 ? $"HOLDS {e.Num("hold"):#,0} M" : e.Num("asked") > 0 ? "UP" : e.Num("asked") < 0 ? "DOWN" : "FREE")}, LIFTS {Mass.Text(Math.Max(0, lift)).ToUpperInvariant()} OF ITS {Mass.Text(w).ToUpperInvariant()}  (H: UP  N: DOWN)";
    }
}

/// <summary>The Balloon Regulator (<see cref="Balloons"/>): an envelope's valve, pump and burner.</summary>
public sealed class BalloonBehavior : BlockBehavior, IEnergyMachine
{
    public override void OnPlace(BlockPos p, int id) => BlockStates.EntityOrNew(p, id);
    static VesselPart.BalloonDef Def(BlockEntity e) => DEFS[e.BlockId]?.Vessel?.Balloon;
    static double Want(BlockEntity e) => Def(e) is { } d && e.Pos.V != 0 ? EnergyRules.Kw(Balloons.Hot(e) ? d.HeatKw : d.PumpKw) * e.Num("ask") : 0;
    public void Plan(BlockEntity e, double dt, ref EnergyPlan p) { double w = Want(e); if (w > 0) p.Demand = w * dt; }
    public void Settle(BlockEntity e, double dt, double made, double got) { double w = Want(e); e.SetNum("powered", w > 0 ? Math.Clamp(got / (w * dt), 0, 1) : 1); }
    public override void OnTick(BlockEntity e, double dt)
    {
        if (!EnergyNet.NetOf.ContainsKey(e.Pos.Key)) e.SetNum("powered", 0); if (e.Pos.V == 0) return; double t = e.Num("form_t") - dt; if (t <= 0) { t = 1; GasRooms.Request(e.Pos); } e.SetNum("form_t", t);
        if (e.Pos.Vessel is { Asleep: true } v) Balloons.Doze(v, e, dt * TimeWarp.Rate);
    }
    public override void UiSet(BlockEntity e, string key, double val)
    {
        if (e.Pos.Vessel is not { } v) { UI.Note("It lifts a vessel: build the balloon and assemble it at its seat", 3); return; }
        if (key == "hot") { foreach (var c in VesselPhysics.Get(v).Balloons) if (v.Entity(c.X, c.Y, c.Z) is { } o) { o.SetNum("hot", val); if (Balloons.Room(v.At(c.X, c.Y, c.Z)) is { } r) { r.Write(new Contents()); r.Temp = GasRooms.OutsideT(r.Valve); r.EnvelopeCap = 0; } o.SetNum("bag", 0); } v.Asleep = false; return; }
        if (key is "fill" or "tanks") { v.Asleep = false; v.SleepT = 0; UI.Note(Balloons.Fill(v, key == "fill"), 6); return; }
        if (key == "hold") { var c = VesselPhysics.Get(v).Balloons[0]; var f = v.Entity(c.X, c.Y, c.Z); bool on = f.Num("holds") < .5; f.SetNum("holds", on ? 1 : 0); f.SetNum("hold", v.ToWorld(v.CoM).Len - R); v.Asleep = false; return; }
        if (key == "spare") { foreach (var c in VesselPhysics.Get(v).Balloons) v.Entity(c.X, c.Y, c.Z)?.SetNum("spare", val); UI.Note(val > .5 ? "Filled next time with more hydrogen, held down by air pressed into it: something heavy can land on it" : "Filled next time for what it weighs", 5); return; }
        e.SetNum(key, val);
    }
    public override string UiText(BlockEntity e, string key)
    {
        var v = e.Pos.Vessel; var r = Balloons.Room(e.Pos); switch (key)
        {
            case "mode": return Balloons.Hot(e) ? "LIFT: HOT AIR" : "LIFT: HYDROGEN";
            case "status":
                if (v == null) return "Build an envelope of airtight blocks with this in its wall, and assemble it at its seat"; if (r == null || r.Cells == null) return "No closed envelope: airtight blocks all round, this in its wall"; if (r.Leaking) return $"The envelope is torn: {r.Holes} holes";
                return $"Envelope {r.Free:#,0} m3: {(Balloons.Hot(e) ? $"air at {r.Temp - 273.15:0} C, {GasRooms.OutsideT(e.Pos) - 273.15:0} outside" : $"{Mass.Text(r.C.Kg)} of hydrogen, {Mass.Text(e.Num("bag") * Substance.MolarMass(Atmosphere.Outside(e.Pos).Comp ?? CubePlanet.Gas.CompOf(Math.Max(1, Atmosphere.Outside(e.Pos).Gas))))} of air in its bag")}";
            case "load": if (v == null || r == null) return ""; var (lift, most, w, _) = Balloons.Load(v); return $"It weighs {Mass.Text(w)}; the envelope lifts {Mass.Text(Math.Max(0, lift))} now, {Mass.Text(Math.Max(0, most))} at most here";
            case "does": double b = e.Num("burns"), f = e.Num("flow"); return b > 0 ? $"Burning methane: {Units.P(b / WaterMachines.JoulesPerE)}" : e.Num("ask") > 0 && e.Num("powered") < .5 ? "No power: batteries on its cables, or touching it" : Balloons.Hot(e) && e.Num("ask") > 0 ? $"Heating with electricity: {Units.P(Want(e))}" : f > .01 ? $"Pumping air in: {f:0.0} kg a second" : f < -.01 ? $"Letting air out: {-f:0.0} kg a second" : "";
            case "hold": if (v == null) return "HOLD HEIGHT"; var c = VesselPhysics.Get(v).Balloons.FirstOrDefault(); return c != null && v.Entity(c.X, c.Y, c.Z) is { } o && o.Num("holds") > .5 ? $"HOLDS {o.Num("hold"):#,0} M" : "HOLD HEIGHT: OFF";
            case "spare": return e.Num("spare") > .5 ? "SPARE LIFT: MUCH" : "SPARE LIFT: LITTLE";
            case "hint": return Balloons.Hot(e) ? "Methane tanks aboard burn where the air has oxygen; else it heats with electricity" : "Liquid hydrogen tanks aboard fill it: one block is 860 m3 of gas on Earth";
        }
        return null;
    }
    public override string Describe(BlockEntity e) => "BALLOON REGULATOR: " + (UiText(e, "status") ?? "").ToUpperInvariant() + (e.Pos.V != 0 && UiText(e, "load") is { Length: > 0 } l ? "  " + l.ToUpperInvariant() : "");
}
