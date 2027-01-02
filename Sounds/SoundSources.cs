namespace CubePlanet;

/// <summary>What sounds by itself, gathered each frame: ships (engines, rotors, wheels, the air rushing over them), the wind, the rain, the sea, fires, air leaking out, geysers, machines at work, one's own steps.</summary>
public static partial class Sounds
{
    static void Gather(double dt) { Ships(dt); if (Hearing.Z > 1e-5) { Weather_(); Sea(dt); Fires(dt); Vents(); } Leaks(dt); Machines.Go(dt); if (Hearing.Body) Steps.Go(dt); }
    static double Db(double k) => k <= 0 ? -300 : 10 * Math.Log10(k);
    /// <summary>dB a metre from something that gives off so many watts as sound.</summary>
    static double Watts(double w) => w <= 1e-12 ? 0 : 109 + 10 * Math.Log10(w);

    // ---------- ships
    enum Kind { Rocket, Jet, Thruster, Ion, Rotor, Propeller, Screw, Wheels, Rails, Skid, Rush } const int Kinds = 11;
    static readonly string[] kindName = { "rocket", "jet", "thruster", "ion", "rotor", "propeller", "ship_screw", "wheels", "rails", "skid", "rush" };
    static readonly double[] kAir = new double[Kinds], kSolid = new double[Kinds], kSpeed = new double[Kinds], kPower = new double[Kinds]; static readonly V3[] kAt = new V3[Kinds];
    /// <summary>A share of an engine's jet power becomes sound (measured on real rockets: half a percent); a far smaller one shakes the hull.</summary>
    const double RocketShare = .005, JetShare = .0005, RotorShare = 3e-4, HullShare = 1e-9;

    static void Add(Kind k, double watts, double solid, V3 at, double speed) { int i = (int)k; if (watts <= 0 && solid <= 0) return; double w = Math.Max(watts, solid * 1e3); kAir[i] += watts; kSolid[i] += solid; kAt[i] += at * w; kSpeed[i] += speed * w; kPower[i] += w; }
    static void Ships(double dt)
    {
        foreach (var v in Vessels.All)
        {
            if (v.Rock != null || v.Count == 0 || v.InfoCache is not { } inf) continue; bool mine = v == Hearing.Ship; V3 com = v.ToWorld(v.CoM); double far = (com - Hearing.At).Len; if (!mine && (far > 60000 || Hearing.Z <= 0)) { if (tracks.Count > 0) tracks.Remove(v.Id); continue; }
            Array.Clear(kAir); Array.Clear(kSolid); Array.Clear(kSpeed); Array.Clear(kPower); Array.Clear(kAt); double rho = 0;
            if (!v.Asleep)
            {
                double bar = Atmosphere.Outside(com.Len).Bar; foreach (var e in inf.Engines)
                {
                    if (e.Fire <= 0 || !e.D.Rcs && v.Throttle <= 0) continue; double F = e.D.ThrustVac * e.Fire, ve = e.D.AirBreathing ? 500 : Math.Max(500, e.D.IspVac * 9.81), P = .5 * F * ve, sp = Math.Clamp(Math.Pow((e.D.Rcs ? 400 : 1e6) / Math.Max(1, e.D.ThrustVac), .15), .6, 1.7) * (.75 + .25 * Math.Min(1, e.Fire)); V3 at = e.At - e.Dir * 1.5;
                    if (e.D.Rcs) Add(Kind.Thruster, P * .001, P * HullShare * 5, at, sp); else if (e.D.AirBreathing) Add(Kind.Jet, P * JetShare, P * HullShare * 10, at, sp); else if (e.D.Power > 0) Add(Kind.Ion, 0, 2e-5 * e.Fire, at, 1); else Add(Kind.Rocket, P * RocketShare, P * HullShare, at, sp);
                }
                foreach (var r in inf.Rotors) if (r.Power > 1) Add(Kind.Rotor, r.Power * RotorShare, r.Power * 1e-8, r.At, Math.Clamp(Math.Pow(r.D.Omega / 40, .6), .6, 2.2));
                foreach (var p in inf.Props) { double w = Math.Abs(p.Thrust) * Math.Max(5, p.Wash); if (w < 5) continue; V3 a = v.ToWorld(p.At); bool wet = Blocks.Wet(Hearing.Block(a.X, a.Y, a.Z)); Add(wet ? Kind.Screw : Kind.Propeller, w * (wet ? 3e-6 : 2e-4), w * 2e-8, p.At, wet ? 1 : Math.Clamp(Math.Pow(.9 / Math.Max(.2, p.D.Diameter), .3), .6, 1.4)); }
                int on = 0, skid = 0; bool rail = false; V3 wa = new(); foreach (var w in inf.Wheels) if (w.Touch) { on++; wa += w.At; if (w.Skid) skid++; rail |= w.OnRail; } double go = v.Vel.Len;
                if (on > 0 && go > .4) { wa = wa / on; double q = Math.Pow(10, (78 + 30 * Math.Log10(go / 10) - 109) / 10) * on; Add(rail ? Kind.Rails : Kind.Wheels, q * (rail ? 5 : 1), q * .05, wa, Math.Clamp(.55 + go / 28, .6, 1.9)); if (skid > 0 && go > 2) Add(Kind.Skid, 2.5e-2 * skid * Math.Min(1, go / 10), 1e-3 * skid, wa, 1); }
                rho = VesselPhysics.DensityAt(com); if (!mine && rho > 1e-4) { double s = (v.Vel - WeatherWork.Blow(com)).Len, q = .5 * rho * s * s; if (s > 25) { double p = .002 * q * v.BoundsRadius; Add(Kind.Rush, p * p / 400 * .08, 0, v.CoM, Math.Clamp(.6 + s / 400, .6, 1.6)); } }
            }
            bool any = false; for (int i = 0; i < Kinds; i++) { if (kPower[i] <= 0) { kAir[i] = kSolid[i] = 0; continue; } any = true; kAt[i] /= kPower[i]; kSpeed[i] /= kPower[i]; kAir[i] = Watts(kAir[i]); kSolid[i] = Watts(kSolid[i]); }
            // one far off is heard as it was when its sound left it; aboard, or in time warp, as it is
            if (!mine && TimeWarp.Level == 0) { Track(v, com, any, rho, far); continue; } tracks.Remove(v.Id);
            if (any) for (int i = 0; i < Kinds; i++) if (kPower[i] > 0) Hum(ShipKey(v, i), kindName[i], v.ToWorld(kAt[i]), v, kAir[i], kSolid[i], kSpeed[i], 1);
        }
        if (tracks.Count > 0) { List<int> gone = null; foreach (var (id, t) in tracks) if (t.Seen != frame) (gone ??= new()).Add(id); if (gone != null) foreach (int id in gone) tracks.Remove(id); }
    }
    static long ShipKey(Vessel v, int i) => 1L << 61 | (long)v.Id << 8 | (long)i;

    /// <summary>Where a ship was and how loud, some times a second: what is heard now left it a while ago. That it comes later, that it is higher as it comes and lower as it goes, and the bang of one faster than sound all follow from it.</summary>
    sealed class Past { public readonly List<(double t, V3 at, float[] air, float[] speed)> L = new(); public int Heard = -1, Seen; public double Was = double.NaN; public Queue<float[]> Spare = new(); }
    static readonly Dictionary<int, Past> tracks = new();
    static void Track(Vessel v, V3 com, bool any, double rho, double far)
    {
        double c = Math.Max(120, Hearing.Speed), v0 = v.Vel.Len; if (!tracks.TryGetValue(v.Id, out var p)) { if (!any) return; tracks[v.Id] = p = new Past(); } p.Seen = frame; var L = p.L;
        if (L.Count == 0 || clock - L[^1].t >= .05)
        {
            float[] New() { var f = p.Spare.Count > 0 ? p.Spare.Dequeue() : new float[Kinds]; Array.Clear(f); return f; } var a = New(); var s = New(); for (int i = 0; i < Kinds; i++) if (kPower[i] > 0) { a[i] = (float)kAir[i]; s[i] = (float)kSpeed[i]; }
            if (L.Count == 0 && v0 < c) L.Add((clock - far / c - .05, com, a, s)); /* (it has been going on before one looked) */ L.Add((clock, com, a, s));
        }
        // the last of them that has arrived
        double Comes(int i) => L[i].t + (L[i].at - Hearing.At).Len / c; int k = L.Count - 1; while (k >= 0 && Comes(k) > clock) k--; if (k < 0) return; double t = L[k].t; V3 at = L[k].at; if (k + 1 < L.Count) { double a = Comes(k), b = Comes(k + 1), q = b > a ? Math.Clamp((clock - a) / (b - a), 0, 1) : 0; t += (L[k + 1].t - t) * q; at += (L[k + 1].at - at) * q; }
        double shift = 1; if (step > 1e-4)
        {
            bool first = double.IsNaN(p.Was); if (first) p.Was = L[0].t; double went = (t - p.Was) / step; if (!first) shift = Math.Clamp(went, .4, 2.2);
            // much of its way heard at once: the front of one faster than sound went by
            if (went > 4 && t - p.Was > .15 && k > 0) { V3 d = L[k].at - L[k - 1].at; double s = d.Len / Math.Max(1e-3, L[k].t - L[k - 1].t), r = Math.Max(20, (at - Hearing.At).Len); if (s > c * 1.02) { double mach = s / c, press = Math.Max(0, Hearing.Bar) * 1e5 * 1.15 * Math.Pow(mach * mach - 1, .125) * Math.Pow(Math.Max(1, v.BoundsRadius * 2), .75) * .35 / Math.Pow(r, .75); Bang(at, press, r); } }
        }
        p.Was = t; var now = L[k]; for (int i = 0; i < Kinds; i++) if (now.air[i] > 0) Hum(ShipKey(v, i), kindName[i], at, null, now.air[i], 0, now.speed[i], shift);
        int old = 0; while (old < k - 1 && old < 64) old++; if (old > 32) { for (int i = 0; i < old; i++) if (!ReferenceEquals(L[i].air, L[i + 1].air)) { p.Spare.Enqueue(L[i].air); p.Spare.Enqueue(L[i].speed); } L.RemoveRange(0, old); } if (L.Count > 5000) L.RemoveRange(0, 1000); if (!any && v0 < 1 && k == L.Count - 1) tracks.Remove(v.Id);
    }
    /// <summary>A shock of so many pascals at the ears, from there, now.</summary>
    static void Bang(V3 at, double pascal, double r) { double db = 20 * Math.Log10(Math.Max(1e-5, pascal) / 2e-5); if (db < 30 || GameAssets.SoundReg.Event("sonic_boom") is not { } d || d.Take(rnd.Next(64)) is not { } s) return; double g = Hearing.Gain(db - (Hearing.Indoors ? 22 : 0)) * Heard(SoundGroup.Ships); var (a, b) = Ears(g, M.Nrm(at - Hearing.At), .4); Mixer.Start(s, false, a, b, 1, Hearing.Indoors ? 300 : 6000); Log.Add(("sonic_boom", db, 6000, clock)); }

    // ---------- the weather
    static void Weather_()
    {
        var ears = Hearing.At; bool aboard = Hearing.Ship != null; V3 air = WeatherWork.Blow(ears), vel = Hearing.Vel; double rho = VesselPhysics.DensityAt(ears), s = (air - vel).Len, q = .5 * rho * s * s; if (Hearing.Wet) { Air(1, "underwater", 60, 20000); return; }
        // the wind in one's ears, or over the hull one is in (WindDb)
        if (q > .02) { double db = WindDb(q); if (Hearing.Indoors) { if (aboard && vel.Len > 15) Air(2, "rush", db - 34, 520, Math.Clamp(.6 + s / 400, .6, 1.5)); else if (!aboard || rho > .01) Air(3, "wind", db - 40, 420); } else { double shut = (1 - Hearing.Open) * 17; Air(3, "wind", db - shut - M.Sm(35, 90, s) * 12, 700 + 70 * s, Math.Clamp(.8 + s / 60, .8, 1.5)); if (s > 30) Air(2, "rush", db - shut - (1 - M.Sm(30, 90, s)) * 20, 900 + 40 * s, Math.Clamp(.6 + s / 300, .6, 1.6)); } }
        // rain on the ground, or on what is over one
        double rain = WeatherLook.Rain, roof = Hearing.Roof; if (rain > .02 && WeatherLook.Here.Falls is Weather.Fall.Rain or Weather.Fall.Methane && roof < 4e4) { bool tar = WeatherLook.Here.Falls == Weather.Fall.Methane; double db = 67 + 13 * Math.Log10(rain) - (tar ? 6 : 0); if (roof > 2) Air(4, "rain_roof", db - 3 - 9 * Math.Log10(1 + roof / 60), Math.Clamp(5200 / Math.Sqrt(1 + roof / 40), 260, 5200), tar ? .7 : 1); if (!Hearing.Indoors) Air(5, "rain", db - (roof > 2 ? 9 : 0), roof > 2 ? 3500 : 14000, tar ? .7 : 1); }
        if (WeatherLook.Dust > .12 && !Hearing.Indoors) Air(6, "sand_blowing", 40 + 24 * WeatherLook.Dust + 10 * Math.Log10(1 + s / 5), 9000);
    }
    /// <summary>How loud air streaming by with that pressure (Pa) is meant to be. Its true strength is some 60 dB in a light breeze already, all the time, over the steps and all else one wants to hear; but ears leave out a wind that only goes on.
    /// So a light one is next to nothing, a fresh one is under the steps, a storm is loud, and what tears at a hull (115 dB and more) is as strong as it is.</summary>
    public static double WindDb(double q) { double db = 20 * Math.Log10(Math.Max(1e-9, .003 * q / 2e-5)); return db >= 115 ? db : 115 - (115 - db) * 1.9; }
    /// <summary>Lightning at a place, in so many seconds.</summary>
    public static void Thunder(V3 foot, V3 top, double after) { if (!Mine) return; double r = (foot - Hearing.At).Len; V3 at = foot + (top - foot) * .15; Play("thunder", at, 172, after: after); if (r < 1500) Play("thunder_crack", at, 170, after: after); }

    // ---------- the sea
    static double seaLook, seaDb; static V3 seaAt;
    static void Sea(double dt)
    {
        if (World.Void || World.Rock || World.Planet.Sea <= 0 || Hearing.Wet) return; double h = Hearing.At.Len - World.R; if (h > 150 || h < -8) { seaDb = 0; return; } seaLook -= dt; if (seaLook <= 0)
        {
            seaLook = .8; V3 u = M.Nrm(Hearing.At), e = M.Nrm(M.Cross(Math.Abs(u.Y) < .95 ? new V3(0, 1, 0) : new V3(1, 0, 0), u)), n = M.Cross(u, e), sum = new(); double all = 0; int wet = 0, dry = 0;
            for (int i = 0; i < 24; i++) { double a = i * 2.4, r = 3 + 2.6 * i; V3 p = M.Nrm(Hearing.At + e * (Math.Cos(a) * r) + n * (Math.Sin(a) * r)) * (World.R - .4); if (Blocks.Wet(Hearing.Block(p.X, p.Y, p.Z))) { double w = 1 / (r * r + h * h); wet++; sum += p * w; all += w; } else dry++; }
            if (wet == 0) seaDb = 0; else { seaAt = M.Nrm(sum / all) * (World.R + 1.5); /* (over it: under water it would be heard through the water) */ double near = 1 / Math.Sqrt(all / wet), shore = wet > 0 && dry > 0 ? 1 : .3, wind = WeatherWork.Blow(Hearing.At).Len; seaDb = 74 + 10 * Math.Log10(shore) + 12 * Math.Log10(Math.Max(.15, wind / 7)) + Db(wet / 24.0) * .5; if (SET.wvA < .03) seaDb = 0; }
        }
        if (seaDb > 0) Hum(7, "sea", seaAt, null, seaDb + 8);
    }

    // ---------- fires, holes, geysers
    static double fireLook, leakLook; static V3 fireAt; static double fireDb; static Vessel fireOn; static readonly List<(V3 at, Vessel v, double db, long key)> leaks = new();
    static void Fires(double dt)
    {
        if (Flames.Count + FuelFire.Count == 0) { fireDb = 0; return; } fireLook -= dt; if (fireLook <= 0)
        {
            fireLook = .25; double all = 0, best = 0; V3 sum = new(), first = new(); foreach (var p in Flames.Burning) { if (!p.Loaded) continue; V3 c = p.Center; double r2 = (c - Hearing.At).Len2; if (r2 > 90000) continue; double w = 1 / Math.Max(1, r2); all += w; sum += c * w; if (w > best) { best = w; first = c; fireOn = p.Vessel; } }
            foreach (var (c, on) in FuelFire.Burning) { double w = 6 / Math.Max(1, (c - Hearing.At).Len2); all += w; sum += c * w; if (w > best) { best = w; first = c; fireOn = on; } } // (a burning leak: as loud as a few fires)
            if (all <= 0) fireDb = 0; else { fireAt = (sum / all + first) * .5; fireDb = 66 + Db(all * Math.Max(1, (fireAt - Hearing.At).Len2)); }
        }
        if (fireDb > 0) Hum(8, "fire", fireAt, fireOn, Math.Min(108, fireDb));
    }
    static void Leaks(double dt)
    {
        leakLook -= dt; if (leakLook <= 0)
        {
            leakLook = .3; leaks.Clear(); if (GasRooms.Any) foreach (var r in GasRooms.All.Values)
                { if (!r.Leaking || r.Holds > 0 || r.HoleCells is not { Count: > 0 } hs) continue; double d = Math.Abs(r.Bar - r.Outside); if (d < .004) continue; var h = hs[0]; if (!h.Loaded) continue; if (GasRooms.Around(h) != r) foreach (var (x, y, z) in Hearing.Six) if (h.TryOffset(x, y, z, out var q) && GasRooms.Around(q) == r) { h = q; break; } /* (on its own side of the hole: beyond it there may be no air at all) */ leaks.Add((h.Vessel is { } hv ? hv.ToLocal(h.Center) : h.Center, h.Vessel, 104 + 10 * Math.Log10(d) + 8 * Math.Log10(Math.Max(1, r.Holes)), h.Key)); if (leaks.Count > 6) break; }
        }
        foreach (var (at, v, db, key) in leaks) Hum(key ^ 0x3C3C_0000_0000_0001, "hiss", v != null ? v.ToWorld(at) : at, v, db);
    }
    static void Vents()
    {
        if (!Geysers.Any) return; int i = PlanetTerrain.VentNear(M.Nrm(Hearing.At), out double near); if (i < 0 || near > 3000) return; double b = Geysers.Blow(i, Geysers.Clock); if (b > .01) Hum(9, "geyser", Geysers.At(i) + M.Nrm(Geysers.At(i)) * 3, null, 112 + Db(b));
    }

    // ---------- machines
    /// <summary>The blocks that say what they sound like at work ("run"), by the power that goes through them: a few watts of every megawatt are heard. The dozen loudest each have their own voice, the rest join the nearest of their kind.</summary>
    internal static class Machines
    {
        static string[] run; static double look; static readonly List<(BlockEntity e, string n, V3 at, Vessel v, double w, double near)> found = new(); static readonly List<(long key, string n, V3 l, Vessel v, double w)> loud = new(); const int Voices = 12;
        /// <summary>The nearest at work (benches).</summary>
        public static string Say() => string.Join(", ", found.Take(8).Select(f => $"{DEFS[f.e.BlockId].IdName}{(f.v != null ? " on " + f.v.Name : "")} {f.w:0} W"));
        public static void Clear() { found.Clear(); loud.Clear(); look = 0; }
        /// <summary>Watts going through it now (0: at rest).</summary>
        static double Power(BlockEntity e)
        {
            double f = EnergyNet.Clock - e.FlowAt < 16 ? e.Flow : 0; if (f <= 0) f = Math.Max(e.Num("input_power"), e.Num("run") > 0 ? EnergyRules.Kw(50) : 0); if (f > 0) return f * WaterMachines.JoulesPerE;
            var d = DEFS[e.BlockId]; return d.State.Find("lit") is { Packed: true } l && e.Pos.Loaded && l.Index((uint)e.Pos.State) != 0 ? 3000 : e.Num("spray") > 0 ? 500 : 0;
        }
        public static void Go(double dt)
        {
            if (run == null || run.Length != DEFS.Length) { run = new string[DEFS.Length]; for (int i = 1; i < DEFS.Length; i++) if (DEFS[i] != null && DEFS[i].Sounds.TryGetValue("run", out var r)) run[i] = r; }
            look -= dt; if (look <= 0)
            {
                look = .4; found.Clear(); loud.Clear(); bool airless = Atmosphere.Outside(Hearing.At.Len).Bar < 1e-6; foreach (var e in BlockStates.entities.Values)
                {
                    if (run[e.BlockId] is not { } n) continue; var v = e.Pos.V != 0 ? e.Pos.Vessel : null; if (e.Pos.V != 0 && (v == null || v != Hearing.Ship && (Hearing.Z <= 0 || (v.ToWorld(v.CoM) - Hearing.At).Len > v.BoundsRadius * 2 + 400))) continue; if (v == null && Hearing.Z <= 0) continue; double w = Power(e); if (w < 1) continue; if (v == null && !e.Pos.Loaded) continue;
                    V3 at = e.Pos.Center; double r2 = (at - Hearing.At).Len2; if (r2 > 160000 || v != Hearing.Ship && airless && !Hearing.SameRoom(at, v)) continue; found.Add((e, n, at, v, w, w / Math.Max(2, r2)));
                }
                found.Sort(static (a, b) => b.near.CompareTo(a.near)); foreach (var f in found)
                {
                    int same = -1; if (loud.Count >= Voices) { double best = 1e18; for (int i = 0; i < loud.Count; i++) if (loud[i].n == f.n && loud[i].v == f.v) { double d = ((f.v != null ? f.v.ToWorld(loud[i].l) : loud[i].l) - f.at).Len2; if (d < best) { best = d; same = i; } } if (same < 0) continue; }
                    if (same >= 0) { var o = loud[same]; double was = Math.Max(2, ((o.v != null ? o.v.ToWorld(o.l) : o.l) - Hearing.At).Len2); loud[same] = (o.key, o.n, o.l, o.v, o.w + f.near * was); } else loud.Add((f.e.Pos.Key, f.n, f.v != null ? f.v.ToLocal(f.at) : f.at, f.v, f.w));
                }
            }
            // (a kilowatt is some 66 dB a metre away, a megawatt 90)
            foreach (var (key, n, l, v, w) in loud) { if (v != null && !Vessels.All.Contains(v)) continue; double db = 66 + 8 * Math.Log10(Math.Max(1, w) / 1000) + (GameAssets.SoundReg.Find(n)?.Level ?? 66) - 66; Hum(key ^ 0x1111_0000_0000_0003, GameAssets.SoundReg.Find(n), v != null ? v.ToWorld(l) : l, v, Math.Min(118, db), v != null ? db - 16 : 0); }
        }
    }

    // ---------- one's own steps
    static class Steps
    {
        static double way, air, fell; static bool wasOn = true, wasWet; static V3 last; static Vessel on;
        public static void Fresh() { way = 0; wasOn = true; wasWet = false; last = default; on = null; }
        static int Under(V3 up, out V3 at)
        {
            var P = PlayerPhysics.P; for (double d = .06; d < .7; d += .2) { at = P.p - up * d; if (P.ride is { } v) { v.CellAtLocal(v.ToLocal(at), out int x, out int y, out int z); if (v.Get(x, y, z) is > 0 and var i) return i; } int b = Hearing.Block(at.X, at.Y, at.Z); if (b > 0 && !LIQ[b]) return b; } at = P.p; return 0;
        }
        public static void Go(double dt)
        {
            var P = PlayerPhysics.P; if (Pilot.Seated || !P.on || P.fly || P.space || !P.ready) { Fresh(); return; } V3 up = P.ride != null ? P.ride.DirToWorld(Riding.UpLocal) : M.Nrm(P.p); bool stands = P.ride != null ? Riding.Ground && !Riding.Floating : P.gnd; V3 vel = P.ride != null ? P.lv : P.vh; double s = vel.Len, sink = P.ride != null ? -M.Dot(P.lv, Riding.UpLocal) : -P.vu;
            bool wet = P.wet; if (wet != wasWet) { if (wet && (sink > 1.5 || !wasOn)) Play("splash", P.p, 66 + 14 * Math.Log10(Math.Max(1, sink))); wasWet = wet; } if (wet) { way += s * dt; if (way > 2.4) { way = 0; Play("swim", P.p); } wasOn = stands; return; }
            if (!stands) { air += dt; fell = Math.Max(fell, sink); wasOn = false; return; }
            if (!wasOn) { if (air > .15 && fell > 2) { int b = Under(up, out V3 at); Of(b, "step", at, P.ride, 5 + 16 * Math.Log10(Math.Max(1, fell / 2)), .85); way = 0; } wasOn = true; air = fell = 0; }
            way += s * dt; if (s < .3) way = Math.Min(way, .5); double stride = s > 5 ? 2 : s < 2.2 ? .9 : 1.5; if (way < stride) return; way = 0; { int b = Under(up, out V3 at); Of(b, "step", at, P.ride, s > 5 ? 4 : s < 2.2 ? -8 : 0); } // (sneaking is quiet)
        }
    }
}
