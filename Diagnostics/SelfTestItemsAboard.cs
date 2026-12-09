namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 24: items on a spinning ring's floor stay on it. Items popped out of broken blocks round the ring (they were put at
    // the cells' numbers, not their place on the ring: far off it, they fell away), and items thrown along the floor (with the spin,
    // against it, across it, up), land and come to rest on the floor: none drifts off or climbs.
    static void ItemsAboardTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        double Rw = 300000, gm = 9.81 * Rw * Rw; V3 face = new V3(0, Rw + 150000, 0), along = new V3(1, 0, 0);
        bool onWas = P.on; VesselPhysics.NoContacts = true; VesselPhysics.DensityOverride = 0; VesselPhysics.BarOverride = 0; VesselPhysics.GravityOverride = p => p * (-gm / Math.Pow(p.Len, 3)); VesselPhysics.MuOverride = gm;
        var made = new List<Entity>();
        try
        {
            Vessels.Clear(); P.on = false;
            const int T = 14, Wd = 9; var rb = new RingBand(60, T, Wd); int N = rb.N, RX = Vessel.RX;
            var v = new Vessel { Name = "Item Ring", Asleep = false, Sas = false, Ring = rb };
            v.Ey = M.Nrm(face); v.Ex = along; v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = face;
            int wall = Id("tank_wall"), stone = Id("stone");
            for (int i = 0; i < N; i++) { for (int k = 0; k < Wd; k++) v.Set(RX + i, 0, k, wall); for (int y = 1; y <= 4; y++) { v.Set(RX + i, y, 0, wall); v.Set(RX + i, y, Wd - 1, wall); } } // a floor, walls 4 high either side
            Vessels.Add(v); v.Vel = along * Math.Sqrt(gm / v.ToWorld(v.CoM).Len);
            v.AngVel = v.Ez * Math.Sqrt(9.81 / 59.5); // 1 g on the floor
            void Run(double secs, Action each = null) { for (double t = 0; t < secs; t += .05) { VesselPhysics.Tick(.05); Entities.Tick(.05); each?.Invoke(); } }
            double Layer(Entity e) => v.GridCoords(e.LPos, true).Y; // its feet's layer (the floor's top: 1)
            // popped out of broken blocks (on the floor, every 18 cells round)
            for (int i = 0; i < N; i += 18) { int x = RX + i; v.Set(x, 1, 4, stone); VesselEditing.Break(v, x, 1, 4); }
            var popped = Entities.All.Where(e => e.Item != null && !e.Removed && e.Ride == v).ToList(); made.AddRange(popped);
            // thrown along the floor from 1 m up: with the spin, against it, across it, up (in the ring's grid at each)
            var thrown = new List<(Entity e, string how)>();
            string[] hows = { "with the spin", "against the spin", "across", "up" };
            for (int j = 0; j < 16; j++)
            {
                int x = RX + 9 + j * 18; V3 c = new(x + .5, 2, 4.5); var w = v.ToWorld(v.Point(c.X, c.Y, c.Z));
                var e = Entities.DropItem(new ItemStack(GameAssets.ItemReg.Id("stone"), 1), w, Vessels.PointVel(v, w), 0); EntityRiding.Board(e, v);
                V3 dir = j % 4 == 0 ? new V3(1, 0, 0) : j % 4 == 1 ? new V3(-1, 0, 0) : j % 4 == 2 ? new V3(0, 0, 1) : new V3(0, 1, 0);
                e.LVel = v.CellDir(x, 2, 4, dir) * (j % 4 == 3 ? 5 : 6); e.PrevL = e.LPos; EntityRiding.Sync(e);
                thrown.Add((e, hows[j % 4])); made.Add(e);
            }
            Run(4);
            var all = popped.Concat(thrown.Select(t => t.e)).ToList();
            double worst = 0, fastest = 0; int off = 0; string worstHow = "";
            Run(20, () =>
            {
                foreach (var e in all)
                {
                    if (e.Removed) continue;
                    if (e.Ride != v) { off++; continue; }
                    double above = Layer(e) - 1; if (above > worst) { worst = above; worstHow = thrown.FirstOrDefault(t => t.e == e).how ?? "popped"; }
                    fastest = Math.Max(fastest, e.LVel.Len);
                }
            });
            int resting = all.Count(e => !e.Removed && e.Ride == v && e.OnGround && Layer(e) - 1 < .05 && e.LVel.Len < .05);
            Check(off == 0 && worst < .1 && resting == all.Count(e => !e.Removed),
                  $"items on a spinning ring's floor (1 g) stay on it: {popped.Count} popped out of broken blocks and {thrown.Count} thrown (with the spin, against it, across, up) all come to rest ({resting} on the floor, still); over 20 s after landing at most {worst:0.000} m above it ({worstHow}), at most {fastest:0.00} m/s, {off} off the ring");
        }
        finally
        {
            foreach (var e in made) e.Removed = true;
            Vessels.Clear(); P.on = onWas;
            VesselPhysics.NoContacts = false; VesselPhysics.DensityOverride = VesselPhysics.BarOverride = null; VesselPhysics.GravityOverride = null; VesselPhysics.MuOverride = null;
        }
    }
}
