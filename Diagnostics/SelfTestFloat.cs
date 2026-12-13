namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 47: water and air for every vessel (Buoyancy). On a flat sea (a surface at one radius) under 9.81 m/s^2:
    // a sealed box floats as deep as its weight needs; an open one floats with its hold dry; a hole under the waterline floods it over
    // seconds and it sinks; a tilted box rights itself; water slows it far more than air would; a room of hydrogen lifts a fabric
    // balloon, and the same room of air doesn't.
    static void FloatTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int planks = Id("oak_planks"), glass = Id("glass"), fabric = Id("envelope_fabric"), valve = Id("valve");
        double gs = 9.81, Rw = R; V3 up0 = new(0, 1, 0), along = new(1, 0, 0);
        VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 1; VesselPhysics.GravityOverride = p => p * (-gs / p.Len);
        Buoyancy.LevelOverride = Rw;
        try
        {
            // a box of planks (8 x 5 x 8 outside), sealed or not, glass floor or not; its bottom starts at the surface
            Vessel Box(string name, bool lid, bool glassFloor, int sx = 8, int sy = 5, int sz = 8)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = new Vessel { Name = name, Asleep = false, Sas = false };
                v.Ey = up0; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = up0 * Rw;
                for (int x = 0; x < sx; x++) for (int y = 0; y < sy; y++) for (int z = 0; z < sz; z++)
                        {
                            bool wall = x == 0 || x == sx - 1 || y == 0 || z == 0 || z == sz - 1 || y == sy - 1 && lid;
                            if (wall) v.Set(x, y, z, y == 0 && glassFloor ? glass : planks);
                        }
                Vessels.Add(v); return v;
            }
            void Run(Vessel v, double secs) { for (double t = 0; t < secs - 1e-9; t += .1) VesselPhysics.Tick(.1); }
            double Draft(Vessel v) => Rw - v.ToWorld(new V3(4, 0, 4)).Len; // the surface above its bottom (m)
            double Tilt(Vessel v) { V3 u = M.Nrm(v.ToWorld(v.CoM)); return Math.Acos(Math.Clamp(M.Dot(v.Ey, u), -1, 1)) * 180 / Math.PI; }

            // ---- sealed: as deep as its weight needs (64 m^2 across: d = m / (1,000 x 64))
            var a = Box("sealed", true, false); double want = a.Mass / (1000 * 64);
            Run(a, 40); double d = Draft(a);
            Check(Math.Abs(d - want) < .05 && Math.Abs(M.Dot(a.Vel, up0)) < .05 && a.Hydro is { InLiquid: true },
                  $"a sealed box of planks ({a.Mass / 1000:0} t) floats {d:0.00} m deep (its weight needs {want:0.00} m), still ({M.Dot(a.Vel, up0):0.000} m/s)");
            Check(Buoyancy.DryAt(a.ToWorld(new V3(4.5, 1.5, 4.5))), "its inside under the waterline is dry (the sea there not drawn, not swum in)");

            // ---- open on top: its hold stays dry while the rim is out of the water
            var b = Box("open", false, false); want = b.Mass / (1000 * 64);
            Run(b, 40); d = Draft(b);
            Check(Math.Abs(d - want) < .05 && d < 4.5 && Buoyancy.DryAt(b.ToWorld(new V3(4.5, 1.5, 4.5))),
                  $"an open box floats {d:0.00} m deep ({want:0.00} m), its rim {5 - d:0.00} m out, its hold dry");

            // ---- a glass floor: sealed it floats deep; a hole in the floor floods it over seconds and it sinks
            var c = Box("ballast", true, true); want = c.Mass / (1000 * 64);
            Run(c, 40); d = Draft(c);
            Check(Math.Abs(d - want) < .05, $"with a glass floor ({c.Mass / 1000:0} t) it floats {d:0.00} m deep ({want:0.00} m)");
            c.Set(4, 0, 4, 0); c.Asleep = false; // a hole in the floor
            Run(c, 1); var s = c.Hydro; int wet1 = s.WetN; double held1 = s.Held;
            Run(c, 2); int wet3 = c.Hydro.WetN;
            Check(held1 > .85 && wet3 > wet1 && c.Hydro.Flooding > 0, $"holed: it floods over seconds (wet cells {wet1} after 1 s, {wet3} after 3 s; held up {held1 * 100:0} % of its weight)");
            double under = -1; for (int t = 3; t < 63; t++) { Run(c, 1); if (under < 0 && Draft(c) > 5) under = t + 1; }
            d = Draft(c);
            Check(d > 6 && under > 5, $"and sinks: its deck goes under {under:0} s after the hole was made; a minute later its bottom is {d:0.0} m down");

            // ---- tipped 15 degrees, it rights itself (heavy glass floor low)
            var e = Box("tipped", true, true); V3 ax = along; double an = 15 * Math.PI / 180;
            V3 com0 = e.ToWorld(e.CoM); e.Ey = M.Rot(e.Ey, ax, an); e.Ez = M.Rot(e.Ez, ax, an); e.Pos = com0 - e.DirToWorld(e.CoM) - up0 * 3.5;
            Run(e, 40);
            Check(Tilt(e) < 1.5, $"tipped 15 degrees it rights itself: {Tilt(e):0.0} degrees after 40 s");

            // ---- water drag: afloat and pushed sideways at 3 m/s, it slows (in air it would keep most of it)
            var f = Box("drift", true, false); Run(f, 20); f.Vel += along * 3; f.Asleep = false;
            Run(f, 5); double side = M.Dot(f.Vel, along);
            Check(side < 1.5 && side > 0, $"pushed at 3 m/s on the water it slows to {side:0.00} m/s in 5 s");

            // ---- a balloon: a 12 m cube of fabric with a valve, in air (1.2 kg/m^3), the sea far below
            Buoyancy.LevelOverride = Rw - 1000; VesselPhysics.DensityOverride = 1.2;
            int Plate(int k) { var ff = DEFS[fabric].State.Find("facing"); for (int i = 0; ff != null && i < ff.Values.Length; i++) { int st = (int)ff.With(0, i); if (Blocks.SealedFaces(fabric, st) == 1 << k) return st; } return -1; }
            Vessel Balloon(int gas)
            {
                Vessels.Clear(); GasRooms.Reset();
                var v = new Vessel { Name = "balloon", Asleep = false, Sas = false };
                v.Ey = up0; v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = up0 * (Rw + 100);
                const int L = 12;
                for (int i = 0; i < L; i++) for (int j = 0; j < L; j++)
                    {
                        v.Set(-1, i, j, fabric, Plate(0)); v.Set(L, i, j, fabric, Plate(1));
                        v.Set(i, -1, j, fabric, Plate(2)); v.Set(i, L, j, fabric, Plate(3));
                        v.Set(i, j, -1, fabric, Plate(4)); v.Set(i, j, L, fabric, Plate(5));
                    }
                v.Set(-1, 6, 6, valve, 0, new BlockEntity(default, valve, DEFS[valve].State));
                Vessels.Add(v);
                var room = GasRooms.Form(v.At(-1, 6, 6)); room?.Set(gas, room.MolAt(1.0));
                return v;
            }
            Check(Plate(0) >= 0 && Plate(5) >= 0, "envelope fabric lies on any face (it seals the one it lies on)");
            var h = Balloon(Gas.Hydrogen); var hr = GasRooms.All.Values.FirstOrDefault(); double h0 = h.ToWorld(h.CoM).Len;
            Run(h, 10); double rose = h.ToWorld(h.CoM).Len - h0;
            Check(hr != null && hr.Free > 1700 && rose > 2, $"a 12 m fabric balloon of hydrogen ({h.Mass:0} kg, {hr?.Free ?? 0:0} m^3, {hr?.Kg ?? 0:0} kg of gas) rises {rose:0.0} m in 10 s");
            var ai = Balloon(Gas.Air); double a0 = ai.ToWorld(ai.CoM).Len;
            Run(ai, 10); double fell = a0 - ai.ToWorld(ai.CoM).Len;
            Check(fell > 2, $"filled with air at 1 bar it falls ({fell:0.0} m in 10 s)");
        }
        finally
        {
            Vessels.Clear(); GasRooms.Reset(); Buoyancy.LevelOverride = null;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
