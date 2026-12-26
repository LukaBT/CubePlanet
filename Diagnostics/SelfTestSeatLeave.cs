namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>
    /// Plates against a floating body, and leaving a seat (VESSELS.md section 14). A wall of envelope fabric (1/16 m, the thinnest sheet) in a cabin in orbit, the
    /// body floating beside it lined up so the plate passes between Col's points (12 cm apart): pushed at the wall's end it stops at it,
    /// and ColFine sees a plate put through the body. The demo hull rocket in orbit: leaving its pod (on the lowest deck, and one moved
    /// next to the hull's wall on a higher deck) puts the body where it fits, in the same deck space, inside the hull.
    /// </summary>
    static void SeatLeaveTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        V3 pWas = P.p; double cx = C.x, cy = C.y, cz = C.z; V3 cf = C.f, cu = C.u; bool onWas = P.on, flyWas = P.fly, coreWas = P.core, dropsWas = Entities.DropsOn;
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        try
        {
            Vessels.Clear(); GasRooms.Reset(); P.on = true; P.fly = false; P.core = false; P.space = false; P.ride = null; Entities.DropsOn = false;
            // ---- a stone cabin (inside 1..7), a wall of fabric across it at z = 3 (the sheet's 1/16 m on that cell's low z side) from x = 4 on
            var v = new Vessel { Name = "Cabin", Asleep = false, Sas = false };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int stone = Id("stone"), plate = Id("envelope_fabric");
            for (int x = 0; x <= 8; x++) for (int y = 0; y <= 8; y++) for (int z = 0; z <= 8; z++)
                        if (x == 0 || x == 8 || y == 0 || y == 8 || z == 0 || z == 8) v.Set(x, y, z, stone);
            for (int x = 4; x <= 7; x++) for (int y = 1; y <= 7; y++) v.Set(x, y, 3, plate);
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            void Step(Vessel q, double dt, double fw = 0)
            {
                VesselPhysics.Tick(dt); Camera.CamUpdate(dt); Riding.Tick(dt, fw, 0, false, false, false);
            }
            double zc = 3.091; // Col's columns at z 2.85, 2.97, 3.09: none in the plate (3 to 3.0625)
            bool missed = !Riding.Col(v, new V3(5.5, 3, zc)), seen = Riding.ColFine(v, new V3(5.5, 3, zc));
            P.p = v.ToWorld(2, 3, zc); C.f = v.Ex; C.u = v.Ey; Camera.CamUpdate(0); Riding.Board(v, Vessels.PointVel(v, P.p));
            for (int i = 0; i < 60; i++) Step(v, .05, fw: 1);
            double front = P.lp.X + PlayerPhysics.HW;
            Check(missed && seen && P.ride == v && Riding.Floating && front > 3.9 && front < 4.001 && !Riding.ColFine(v, P.lp),
                  $"floating at a wall of fabric (1/16 m) lined up between the body's test points (Col sees one through the body: {!missed}, ColFine: {seen}): pushed at its end the body stops at it (its front at x {front:0.000}, the wall's end at 4)");

            // ---- the demo hull rocket in orbit, awake: out of the pod on the lowest deck (14), then of one next to the hull on deck 18
            Vessels.Clear(); GasRooms.Reset(); P.ride = null;
            var rk = DemoWorld.BuildHullRocket(face + along * 50, v.Ex, v.Ey, v.Ez); rk.Asleep = false; rk.Vel = along * Math.Sqrt(gm / rk.ToWorld(rk.CoM).Len); rk.AngVel = new V3();
            var ri = rk.Ring; double rin = ri.RinAt(Math.Max(0, ri.FromVessel(new V3(0, 16, 0)).Z - ri.Z0));
            (bool ok, string text) Out(int px, int py, int pz, int deckBelow, int deckAbove)
            {
                P.ride = null; P.space = false; P.p = rk.ToWorld(px + .5, py, pz + .5); C.f = rk.Ex; C.u = rk.Ey; Camera.CamUpdate(0);
                Pilot.Sit(rk, px, py, pz); Pilot.Leave();
                V3 mid = P.lp + Riding.UpLocal * (Riding.H / 2); V3 b = ri.FromVessel(mid); double rho = Math.Sqrt(Math.Pow(b.X - ri.Cx, 2) + Math.Pow(b.Y - ri.Cy, 2));
                bool ok = P.ride == rk && !Riding.ColFine(rk, P.lp) && P.lp.Y >= deckBelow && P.lp.Y + Riding.H <= deckAbove + .001 && rho + PlayerPhysics.HW * 1.42 < rin && Riding.UpLocal.Y > .99;
                return (ok, $"pod at ({px}, {py}, {pz}): feet at ({P.lp.X:0.00}, {P.lp.Y:0.00}, {P.lp.Z:0.00}), {rho:0.00} m from the axis (skin's inside {rin:0.00}), aboard {P.ride?.Name ?? "nothing"}, in a block: {Riding.ColFine(rk, P.lp)}");
            }
            var a = Out(2, 15, 0, 14, 18);
            rk.Set(3, 19, 1, Id("command_pod")); var b2 = Out(3, 19, 1, 18, 22);
            Check(a.ok && b2.ok, $"leaving the demo rocket's pod in orbit the body floats beside it, clear of every block, in the same deck space, inside the hull: {a.text}; {b2.text}");
        }
        finally
        {
            Pilot.V = null; Vessels.Clear(); GasRooms.Reset(); P.space = false; P.ride = null; P.vel = new V3(); P.p = pWas; P.on = onWas; P.fly = flyWas; P.core = coreWas; Entities.DropsOn = dropsWas;
            C.x = cx; C.y = cy; C.z = cz; C.f = cf; C.u = cu;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
