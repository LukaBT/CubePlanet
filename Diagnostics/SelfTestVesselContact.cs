namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Vessels against each other (VESSELS.md section 21), far from the ground with no gravity or air: a 3 m stone cube at 2 m/s into a
    /// cube twice its mass head on (they don't pass through each other; momentum kept; they part slowly, the bounce 0.1); one hitting the
    /// other's corner off its middle (it turns it; momentum and angular momentum kept); one at 25 m/s (blocks break); under gravity, a
    /// cube dropped onto a sleeping one rests on it and sleeps (a sleeping vessel is a wall), and a hard hit wakes the one below.
    /// </summary>
    static void VesselContactTest()
    {
        int stone = GameAssets.BlockReg.Id("stone");
        V3 far = new V3(0, 3e7, 0); V3 gUni = new();
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => gUni; VesselPhysics.MuOverride = null;
        Vessel Cube(string name, V3 at, int lx, int ly, int lz)
        {
            var v = new Vessel { Name = name, Asleep = false, Sas = false, Ex = new V3(1, 0, 0), Ey = new V3(0, 1, 0), Ez = new V3(0, 0, 1), Pos = at };
            for (int x = 0; x < lx; x++) for (int y = 0; y < ly; y++) for (int z = 0; z < lz; z++) v.Set(x, y, z, stone);
            Vessels.Add(v); Go(v, new V3()); return v;
        }
        V3 Mom(double t = 0) => Vessels.All.Aggregate(new V3(), (s, v) => s + StarVel(v, t) * v.Mass);
        V3 Com(double t = 0) => Vessels.All.Aggregate(new V3(), (s, v) => s + StarPos(v, t) * v.Mass) * (1 / Vessels.All.Sum(v => v.Mass));
        V3 AngMom(V3 about, double t = 0) => Vessels.All.Aggregate(new V3(), (s, v) => s + M.Cross(StarPos(v, t) - about, StarVel(v, t) * v.Mass) + Still(VesselPhysics.Mul(VesselPhysics.WorldInertia(v), v.AngVel + Turning.W), t));
        bool Inside(Vessel a, Vessel b) => VesselPhysics.Get(a).Shell.Any(s => b.SolidAt(a.ToWorld(VesselPhysics.Inward(a, s, .1))));
        try
        {
            // ---- head on: A (3 x 3 x 3) at 2 m/s into B (3 x 3 x 6, twice the mass), 2 m apart
            Vessels.Clear();
            var a = Cube("A", far, 3, 3, 3); var b = Cube("B", far + new V3(5, 0, -1.5), 6, 3, 3); Go(a, new V3(2, 0, 0));
            V3 p0 = Mom(); bool through = false; double hardest = 0; VesselContacts.LastImpact = 0;
            for (int i = 0; i < 150; i++) { VesselPhysics.Tick(1 / 60.0); through |= Inside(a, b) && (a.ToWorld(a.CoM).X > b.ToWorld(b.CoM).X - 2.5); }
            hardest = VesselContacts.LastImpact;
            const double T = 150 / 60.0; V3 p1 = Mom(T); double gap = Still(b.ToWorld(new V3(0, 0, 0)), T).X - Still(a.ToWorld(new V3(3, 0, 0)), T).X, va = StarVel(a, T).X, vb = StarVel(b, T).X, rel = vb - va;
            Check(!through && (p1 - p0).Len < .01 * p0.Len && vb > .5 && rel >= -1e-6 && rel < .5 && gap > -.05 && Vessels.All.Count == 2 && a.Count == 27 && b.Count == 54,
                  $"a 3 m cube at 2 m/s into one twice its mass: they meet (hit at {hardest:0.00} m/s), don't pass through, momentum kept ({(p1 - p0).Len / p0.Len * 100:0.000} %), B goes on at {vb:0.00} m/s, A at {va:0.00} (parting at {rel:0.00}: bounce 0.1), gap {gap:0.00} m");

            // ---- off its middle: A's front edge into B's corner (1.5 m to the side): B turns; momentum and angular momentum kept
            Vessels.Clear();
            a = Cube("A", far, 3, 3, 3); b = Cube("B", far + new V3(5, 0, 1.5), 3, 3, 3); Go(a, new V3(2, 0, 0));
            p0 = Mom(); V3 c0 = Com(), l0 = AngMom(c0);
            for (int i = 0; i < 150; i++) VesselPhysics.Tick(1 / 60.0);
            p1 = Mom(T); V3 c1 = Com(T), l1 = AngMom(c1, T);
            Check((p1 - p0).Len < .01 * p0.Len && (l1 - l0).Len < .02 * Math.Max(1, l0.Len) + 1 && StarSpin(b).Len > .02 && !Inside(a, b),
                  $"hitting the other's corner off its middle turns it ({StarSpin(b).Len:0.000} rad/s): momentum kept to {(p1 - p0).Len / p0.Len * 100:0.00} %, angular momentum to {(l1 - l0).Len / Math.Max(1, l0.Len) * 100:0.00} %");

            // ---- a crash: at 25 m/s (stone takes 10)
            Vessels.Clear();
            a = Cube("A", far, 3, 3, 3); b = Cube("B", far + new V3(5, 0, 0), 3, 3, 3); a.Vel = new V3(25, 0, 0); int n0 = a.Count + b.Count;
            for (int i = 0; i < 60; i++) VesselPhysics.Tick(1 / 60.0);
            int n1 = Vessels.All.Sum(v => v.Count);
            Check(n1 < n0, $"a cube at 25 m/s into another breaks blocks (stone's crash speed is 10 m/s): {n0 - n1} of {n0} broken, {Vessels.All.Count} pieces");

            // ---- resting under gravity (9.81 down): B asleep (a landed vessel: a wall), A dropped onto it from 0.5 m comes to rest and sleeps
            Vessels.Clear(); gUni = new V3(0, -9.81, 0);
            b = Cube("B", far, 5, 2, 5); b.Asleep = true; a = Cube("A", far + new V3(1, 2.01, 1), 3, 3, 3);
            double t = 0; while (t < 8 && !a.Asleep) { VesselPhysics.Tick(1 / 60.0); t += 1 / 60.0; }
            double bottom = a.ToWorld(new V3(1.5, 0, 1.5)).Y - b.ToWorld(new V3(0, 2, 0)).Y;
            Check(a.Asleep && b.Asleep && Math.Abs(bottom) < .05 && (b.Pos - far).Len < 1e-9,
                  $"set down (from 1 cm) on a sleeping vessel it rests on it ({bottom * 100:0.0} cm off its top) and sleeps after {t:0.0} s; the one below stays put");
            // a hard hit wakes it: A dropped from 4 m (8.9 m/s)
            a.Asleep = false; a.Pos += new V3(0, 4, 0); a.Vel = new V3();
            bool woke = false; for (int i = 0; i < 120 && !woke; i++) { VesselPhysics.Tick(1 / 60.0); woke = !b.Asleep; }
            Check(woke, "dropped onto it from 4 m, the vessel below wakes (it falls too: nothing holds it here)");
        }
        finally
        {
            Vessels.Clear(); VesselContacts.Off = false;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
