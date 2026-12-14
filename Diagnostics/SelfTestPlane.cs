namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A small jet (VESSELS.md section 49) built from blocks: a hull-skin fuselage along -z with a nose cone, a helm on top, a
    /// methane tank amidships with a jet engine each side of it (their push through its centre of mass), wings of 2 x 5 blocks each
    /// side (their roots on the fuselage), ailerons at their tips, a tailplane with elevators and a fin with a rudder. Its x to the right,
    /// y up, z back (it flies along -z).</summary>
    internal static Vessel BuildJet(string name, int wingZ = 5, bool fuel = true)
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int skin = Id("hull_skin"), nose = Id("nose_cone"), tank = Id("liquid_methane_tank"), jet = Id("jet_engine"), wing = Id("wing"), cs = Id("control_surface"),
            fin = Id("fin"), rudder = Id("rudder"), helm = Id("helm");
        int Facing(int id, string f) { var ff = DEFS[id].State.Find("facing"); if (ff == null) return 0; int i = Array.IndexOf(ff.Values, f); return i < 0 ? 0 : (int)ff.With(0, i); }
        var v = new Vessel { Name = name, Asleep = false, Sas = true };
        void Put(int x, int y, int z, int id, string facing = null) { v.Set(x, y, z, id, facing == null ? 0 : Facing(id, facing), DEFS[id].State.Entity.Count > 0 ? new BlockEntity(default, id, DEFS[id].State) : null); }
        Put(0, 0, -1, nose, "north");
        int tz = wingZ - 1;
        for (int z = 0; z <= 11; z++) if (z != tz) Put(0, 0, z, skin);
        Put(0, 0, tz, tank); Put(-1, 0, tz, jet, "south"); Put(1, 0, tz, jet, "south"); // (their north faces astern: they push ahead)
        if (fuel) v.Entity(0, 0, tz)?.SetNum("fill", DEFS[tank].Vessel.Tank.Capacity);
        Put(0, 1, 2, helm, "north"); Put(0, 1, 1, nose, "north"); // (a windscreen)
        for (int s = -1; s <= 1; s += 2)
            for (int i = 1; i <= 5; i++)
            {
                Put(s * i, 0, wingZ, wing, "north"); Put(s * i, 0, wingZ + 1, wing, "north");
                if (i >= 3) Put(s * i, 0, wingZ + 2, cs, "north"); // ailerons
            }
        for (int s = -1; s <= 1; s += 2) for (int i = 1; i <= 3; i++) { Put(s * i, 0, 10, wing, "north"); Put(s * i, 0, 11, cs, "north"); } // tailplane, elevators
        Put(0, 1, 9, fin, "north"); Put(0, 1, 10, fin, "north"); Put(0, 1, 11, rudder, "east");
        v.Engines.Add(Vessel.CellKey(-1, 0, tz)); v.Engines.Add(Vessel.CellKey(1, 0, tz));
        return v;
    }

    // VESSELS.md section 49: wings, control surfaces and jets, under the same rules as any vessel. Sea-level air (1.2 kg/m^3, 1 bar),
    // 9.81 m/s^2 straight down (-y: the test world is 1.2 km across, where 110 m/s would be an orbit), a sea far below.
    static void PlaneTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double gs = 9.81, Rw = R; V3 up0 = new(0, 1, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 1.2; VesselPhysics.BarOverride = 1; VesselPhysics.GravityOverride = p => up0 * -gs;
        Buoyancy.LevelOverride = Rw - 5000;
        bool dbg = Environment.GetEnvironmentVariable("PLANE_DEBUG") != null, dbg2 = Environment.GetEnvironmentVariable("PLANE_DEBUG") == "2";
        try
        {
            // ---- wings: fins side by side in a plane are one wing; its aspect from its span across the flow, twice for a root on the vessel
            {
                Vessels.Clear(); var w = new Vessel { Name = "wing" }; int wing = Id("wing"), skin = Id("hull_skin");
                for (int x = 0; x < 8; x++) w.Set(x, 0, 0, wing);
                var f = VesselPhysics.Get(w).Fins; double lone = f[0].Asp1;
                w.Set(-1, 0, 0, skin); var f2 = VesselPhysics.Get(w).Fins; double rooted = f2[0].Asp1;
                double chord = f2[0].Asp2;
                Check(Math.Abs(lone - 8) < 1e-9 && Math.Abs(rooted - 16) < 1e-9 && Math.Abs(chord - 1 / 8.0) < 1e-9,
                      $"a wing of 8 blocks in a row: aspect {lone:0} spanwise ({chord:0.000} if flown along its span); its root on a block of the vessel: {rooted:0}");
            }

            Vessel Fly(string name, double speed, double alt = 1000, bool fuel = true, double pitchDeg = 0)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = BuildJet(name, 5, fuel); v.Ex = new V3(1, 0, 0);
                v.Ey = M.Rot(up0, v.Ex, pitchDeg * Math.PI / 180); v.Ez = M.Cross(v.Ex, v.Ey);
                v.Pos = up0 * (Rw + alt) - v.DirToWorld(v.CoM); v.Vel = -v.Ez * speed; Vessels.Add(v); return v;
            }
            void Run(double secs, Vessel v = null, Action each = null) { for (double t = 0; t < secs - 1e-9; t += .1) { BlockActions.Tick(.1); VesselPhysics.Tick(.1); each?.Invoke(); } }
            double Alt(Vessel v) => M.Dot(v.ToWorld(v.CoM), up0) - Rw;
            double Pitch(Vessel v) => Math.Asin(Math.Clamp(M.Dot(-v.Ez, up0), -1, 1)) * 180 / Math.PI;
            double Bank(Vessel v) => Math.Atan2(M.Dot(v.Ex, up0), M.Dot(v.Ey, up0)) * -180 / Math.PI;
            string State(Vessel v) { var fins = VesselPhysics.Get(v).Fins; double l = fins.Sum(f => M.Dot(f.Fw, up0)); return $"alt {Alt(v):0} m, {v.Vel.Len:0.0} m/s, climbing {M.Dot(v.Vel, up0):+0.0;-0.0} m/s, pitch {Pitch(v):+0.0;-0.0}, bank {Bank(v):+0;-0}, lift {l / (v.Mass * gs) * 100:0}% of its weight"; }

            // ---- the jet: its thrust at sea level from the oxygen in the air, none in a vacuum, none under water
            {
                var j = Fly("jet", 0); var e = VesselPhysics.Get(j).Engines[0]; j.Throttle = 1;
                double air = VesselPhysics.Burn(j, VesselPhysics.Get(j), j.ToWorld(j.CoM), 1, .001).thrust;
                VesselPhysics.BarOverride = 0; double vac = VesselPhysics.Burn(j, VesselPhysics.Get(j), j.ToWorld(j.CoM), 0, .001).thrust; VesselPhysics.BarOverride = 1;
                double want = 2 * e.D.ThrustVac / VesselPart.SeaBar; // (two of them)
                Check(Math.Abs(air / want - 1) < .01 && vac == 0 && e.D.Mix == 0,
                      $"two jet engines at 1 bar push {air / 1000:0.0} kN (each rated {e.D.ThrustVac / 1000:0} kN at 1.013 bar), each burning {e.D.FuelFlow:0.00} kg/s of methane and no oxygen of its own; in a vacuum {vac:0} N");
                Buoyancy.LevelOverride = Rw + 1001; j.Hydro = null; Run(.3); double wet = VesselPhysics.Last.Thrust; Buoyancy.LevelOverride = Rw - 5000;
                Check(wet < 1, $"under water it gives nothing ({wet:0} N)");
            }

            // ---- hands off with the SAS at full throttle: it flies (its wings hold it up, it climbs on its spare thrust)
            var p = Fly("plane", 60); if (dbg) Console.WriteLine($"PLANE {p.Mass:0} kg, CoM z {p.CoM.Z:0.00}, {VesselPhysics.Get(p).Fins.Count} fins");
            p.Throttle = 1; double a0 = Alt(p);
            int tk = 0; Run(60, p, dbg ? () => { if (++tk % (dbg2 ? 2 : 50) == 0) { Console.WriteLine("  " + State(p)); V3 uu = up0; foreach (var gr in VesselPhysics.Get(p).Fins.GroupBy(f => (f.Z, f.D.Deflect > 0))) Console.WriteLine($"     z {gr.Key.Z} {(gr.Key.Item2 ? "ctl" : "fix")} n {gr.Count()}: up {gr.Sum(f => M.Dot(f.Fw, uu)) / 1000:0.0} kN, aoa {gr.Average(f => f.Aoa) * 180 / Math.PI:0.0}, defl {gr.Average(f => p.Entity(f.X, f.Y, f.Z)?.Num("angle") ?? 0) * 180 / Math.PI:0.0}"); } } : null);
            double a1 = Alt(p), sp1 = p.Vel.Len, lift1 = VesselPhysics.Get(p).Fins.Sum(f => M.Dot(f.Fw, up0)) / (p.Mass * gs);
            Check(Math.Abs(a1 - a0) < 300 && sp1 > 80 && Math.Abs(Bank(p)) < 5 && Math.Abs(Pitch(p)) < 5 && Math.Abs(lift1 - 1) < .15,
                  $"hands off at full throttle the SAS holds it level (its elevators trimmed): after a minute {State(p)}");

            // ---- the elevators: pitching up it climbs harder; the ailerons: it rolls (both ways)
            var q = Fly("pitch", 70); q.Throttle = 1; Run(10); double pa = Pitch(q), ha = Alt(q); q.Pitch = 1; Run(1); double pb = Pitch(q); q.Pitch = 0; Run(15);
            double pc = Pitch(q), climb = M.Dot(q.Vel, up0);
            Check(pb > pa + 10 && Math.Abs(pc - pb) < 5 && climb > 10, $"pitching up for a second its nose rises from {pa:+0;-0} to {pb:+0;-0} degrees; let go, the SAS holds it there ({pc:+0;-0} 15 s on): it climbs at {climb:0} m/s");
            var r = Fly("roll", 70); r.Throttle = .6; Run(3); r.Yaw = 1; double l0 = 0, rl = 0, rr = 0, aL = 0, aR = 0;
            Run(1.5, r, () => { rl = Math.Max(rl, Math.Abs(M.Dot(r.AngVel, -r.Ez)) * 180 / Math.PI); });
            aL = r.Entity(-5, 0, 7)?.Num("angle") ?? 0; aR = r.Entity(5, 0, 7)?.Num("angle") ?? 0; l0 = Bank(r);
            r.Yaw = -1; Run(3); double l1 = Bank(r); r.Yaw = 0;
            Check(Math.Abs(l0) > 20 && Math.Sign(l1 - l0) != Math.Sign(l0) && aL * aR < 0 && rl > 20,
                  $"the ailerons turn opposite ways ({aL * 180 / Math.PI:+0;-0} and {aR * 180 / Math.PI:+0;-0} degrees) and it rolls at up to {rl:0} deg/s: banked {l0:+0;-0} degrees in 1.5 s, then back the other way to {l1:+0;-0}");

            // ---- a turn: rolled to 45 degrees and let go, the SAS holds the bank (and the nose where it was): it turns, its course following
            {
                var tv = Fly("turn", 110, 1000, true, 2); tv.Throttle = 1; Run(5);
                V3 H() { V3 f = -tv.Ez; f -= up0 * M.Dot(f, up0); return M.Nrm(f); }
                V3 hd0 = H(); tv.Yaw = -.4; int n = 0; while (Math.Abs(Bank(tv)) < 40 && n++ < 50) Run(.1); tv.Yaw = 0; double b0 = Bank(tv), al0 = Alt(tv), bmin = 999, bmax = 0, slip = 0; int tt = 0;
                Run(20, tv, () => { double bb = Math.Abs(Bank(tv)); if (tt >= 50) { bmin = Math.Min(bmin, bb); bmax = Math.Max(bmax, bb); } V3 vv = M.Nrm(tv.Vel); slip = Math.Max(slip, Math.Abs(Math.Asin(Math.Clamp(M.Dot(vv, tv.Ex), -1, 1))) * 180 / Math.PI);
                    ++tt; if (dbg && tt % 20 == 0) { Console.WriteLine($"  turn {State(tv)}, heading {Math.Acos(Math.Clamp(M.Dot(hd0, H()), -1, 1)) * 180 / Math.PI:0}, slip {Math.Asin(Math.Clamp(M.Dot(vv, tv.Ex), -1, 1)) * 180 / Math.PI:0.0}, hold {tv.FinHold}");
                        foreach (var fn in VesselPhysics.Get(tv).Fins.Where(f => f.D.Deflect > 0)) Console.Write($" ({fn.X},{fn.Y},{fn.Z}) {tv.Entity(fn.X, fn.Y, fn.Z)?.Num("angle") * 180 / Math.PI:0} t{fn.Trim:0.00}"); Console.WriteLine(); } });
                double turned = Math.Acos(Math.Clamp(M.Dot(hd0, H()), -1, 1)) * 180 / Math.PI;
                Check(bmin > Math.Abs(b0) - 15 && bmax < Math.Abs(b0) + 15 && slip < 10 && turned > 45 && Alt(tv) - al0 > -300,
                      $"rolled to {b0:+0;-0} degrees and let go the SAS holds the bank ({bmin:0} to {bmax:0} degrees from 5 s on) and it turns {turned:0} degrees in 20 s (g tan(bank) / speed: {9.81 * Math.Tan(Math.Abs(b0) * Math.PI / 180) / tv.Vel.Len * 20 * 180 / Math.PI:0}), slipping at most {slip:0.0} degrees ({Alt(tv) - al0:+0;-0} m)");
            }

            // ---- the stall: slow, nose held high, the wings stall and the nose drops
            var st = Fly("stall", 45); st.Throttle = 0; st.Sas = false; st.Pitch = 1; bool stalled = false; double maxP = -90;
            Run(15, st, () => { maxP = Math.Max(maxP, Pitch(st)); stalled |= VesselPhysics.Get(st).Fins.Any(f => f.D.Deflect == 0 && f.Aoa > Propulsion.Stall && f.Speed > 5); });
            double endP = Pitch(st);
            Check(stalled && endP < maxP - 15, $"engine idle and the stick held back its wings stall: its nose up to {maxP:+0;-0} degrees, then down to {endP:+0;-0} ({State(st)})");

            // ---- gliding with no fuel: it comes down slowly, its glide (speed over sink) as its wings and drag give (a blocky jet: its fuselage's
            //      underside meets the air at a slant, all of it drag: about 3 to 1)
            var gl = Fly("glider", 70, 1500, false, -10); int tg = 0; Run(40, gl, dbg ? () => { if (++tg % 40 == 0) Console.WriteLine($"  glider {State(gl)}, drag {VesselPhysics.Last.Drag:0} N, CoM z {gl.CoM.Z:0.00}, mass {gl.Mass:0}"); } : null); double h0 = Alt(gl); Run(20); double sink = (h0 - Alt(gl)) / 20, hv = Math.Sqrt(Math.Max(0, gl.Vel.Len2 - Math.Pow(M.Dot(gl.Vel, up0), 2)));
            Check(sink > 0 && hv / sink > 2.5 && hv / sink < 25, $"without fuel, the SAS holding its nose 10 degrees down, it glides {hv / sink:0.0} m for each metre it sinks ({hv:0} m/s ahead, sinking {sink:0.0} m/s)");

            // ---- drag: a stepped bow (a staircase of blocks) meets the air at a slant: less drag than a flat front
            {
                Vessels.Clear(); int skin = Id("hull_skin");
                var flat = new Vessel { Name = "flat" }; var step = new Vessel { Name = "step" };
                for (int x = -3; x <= 3; x++) for (int y = 0; y < 3; y++) for (int z = 0; z < 6; z++) { flat.Set(x, y, z, skin); if (z >= Math.Abs(x)) step.Set(x, y, z, skin); }
                double cf = VesselPhysics.Get(flat).CdA[5], cs = VesselPhysics.Get(step).CdA[5];
                Check(cs < cf * .75 && cs > cf * .3, $"a 7 m wide front: {cf:0.0} m^2 of drag flat, {cs:0.0} as a stepped bow (each step one block)");
            }
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset(); Buoyancy.LevelOverride = null;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null;
        }
    }
}
