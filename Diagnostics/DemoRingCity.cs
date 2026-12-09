namespace CubePlanet;

/// <summary>
/// The big station's ring made a place to live (VESSELS.md section 22, step 3): ground, a sky, a main avenue round the ring with a plaza
/// and an elevator tower to the ceiling at every spoke, and four districts between the spokes: the City (apartment towers, shops), the
/// Farms, the Village (houses, workshop, warehouse, utilities) and the Lake park. Ring cells: i round the ring (0 at the first spoke),
/// k across it (1..W-2 inside), y up from the floor (1 = the ground layer; people walk on y = 2).
/// </summary>
public static partial class DemoWorld
{
    sealed class RingCity
    {
        public readonly Vessel V; public readonly RingBand B; public readonly int N, W, T, Top; const int RX = Vessel.RX;
        readonly HashSet<long> keep = new(); public readonly Random Rnd = new(2026);
        public readonly List<(int i, int k)> Spokes = new(); public readonly List<(int i, int k)> Trunks = new();
        public int Cells; readonly Dictionary<string, int> ids = new();
        /// <summary>Where the ring's power main runs round the ring (k), under the avenue's north pavement.</summary>
        public int Main => (W - 1) / 2 - 12;
        public RingCity(Vessel v)
        {
            V = v; B = v.Ring; N = B.N; W = B.W; T = B.T; Top = T - 1;
            int ladder = Id("ladder"), cab = Id("diamond_cable");
            foreach (var (x, y, z, id, _) in v.Cells())
            {
                if (x < RX / 2 || y < 1 || y >= Top || z < 1 || z > W - 2) continue;
                keep.Add(Vessel.CellKey(x, y, z)); // the frame's own: ladders and the power trunk coming down from the spokes
                if (y == 1 && id == ladder) Spokes.Add((x - RX, z)); if (y == 1 && id == cab) Trunks.Add((x - RX, z));
            }
            Spokes.Sort();
        }
        public int Id(string n) { if (!ids.TryGetValue(n, out int v)) ids[n] = v = GameAssets.BlockReg.Id(n); return v; }
        public int Wr(int i) => ((i % N) + N) % N;
        public int Get(int i, int y, int k) => V.Get(RX + Wr(i), y, k);
        bool Kept(int i, int y, int k) => keep.Contains(Vessel.CellKey(RX + Wr(i), y, k));
        bool Inside(int y, int k) => k >= 1 && k <= W - 2 && y >= 1 && y < Top;
        /// <summary>A block in a cell inside the hall (over what is there, but never over the frame's own ladders and trunk).</summary>
        public void Set(int i, int y, int k, string n, int st = 0) => Set(i, y, k, n == null ? 0 : Id(n), st);
        public void Set(int i, int y, int k, int id, int st = 0)
        {
            if (!Inside(y, k) || Kept(i, y, k)) return;
            var d = id > 0 ? DEFS[id] : null;
            V.Set(RX + Wr(i), y, k, id, st, d != null && d.State.Entity.Count > 0 ? new BlockEntity(default, id, d.State) : null); Cells++;
        }
        public void Fill(int i0, int i1, int y0, int y1, int k0, int k1, string n) { int id = n == null ? 0 : Id(n); for (int i = i0; i <= i1; i++) for (int y = y0; y <= y1; y++) for (int k = k0; k <= k1; k++) Set(i, y, k, id); }
        /// <summary>A hollow box: walls (and a floor and a roof) of one block.</summary>
        public void Shell(int i0, int i1, int y0, int y1, int k0, int k1, string wall, string floor = null, string roof = null)
        {
            for (int i = i0; i <= i1; i++) for (int y = y0; y <= y1; y++) for (int k = k0; k <= k1; k++)
                    {
                        bool side = i == i0 || i == i1 || k == k0 || k == k1;
                        if (y == y0 && floor != null) Set(i, y, k, floor); else if (y == y1 && roof != null) Set(i, y, k, roof); else if (side) Set(i, y, k, wall); else Set(i, y, k, 0);
                    }
        }
        /// <summary>A block placed as a player would, its front toward (fi, fk) round / across the ring (doors, beds, furniture, stairs).</summary>
        public bool Place(int i, int y, int k, string n, int fi, int fk, bool upper = false)
        {
            if (!Inside(y, k) || Kept(i, y, k)) return false; int x = RX + Wr(i);
            V3 look = V.DirToWorld(V.CellDir(x, y, k, new V3(-fi, 0, -fk)));
            bool ok = VesselEditing.Place(V, x, y, k, Id(n), look, out _, upper); if (ok) Cells++; return ok;
        }
        /// <summary>A block with a facing set straight into its cell (no placing rules: a roof's stairs over nothing yet), its front toward
        /// (fi, fk) as <see cref="Place"/> would turn it.</summary>
        public void Put(int i, int y, int k, string n, int fi, int fk)
        {
            int id = Id(n); var d = DEFS[id]; var ff = d.State.Find("facing");
            int st = ff == null ? 0 : (int)ff.With(0, VesselEditing.FacingFor(d, new V3(-fi, 0, -fk)));
            Set(i, y, k, id, st);
        }
        /// <summary>A door, left open (shut, the flat behind it would be a pocket of vacuum, its door and windows blowing out against the hall's
        /// air; open, every room shares it).</summary>
        public void Door(int i, int y, int k, int fi, int fk) { if (Place(i, y, k, "oak_door", fi, fk)) VesselEditing.Use(V, RX + Wr(i), y, k); }
        public BlockEntity E(int i, int y, int k) => BlockStates.EntityOrNew(V.At(RX + Wr(i), y, k), Get(i, y, k));
        public void Sign(int i, int y, int k, string text, int fi, int fk, double size = 1, bool post = false)
        {
            if (!Place(i, y, k, post ? "sign_post" : "sign", fi, fk)) return;
            var e = E(i, y, k); if (e == null) return; e.Text = text; if (size > 1) e.SetNum("size", size);
        }
        public void Tree(int i, int k, int kind)
        {
            var (log, leaves, h) = kind switch { 0 => ("oak_log", "oak_leaves", 5), 1 => ("birch_log", "birch_leaves", 6), 2 => ("cherry_log", "cherry_leaves", 5), _ => ("spruce_log", "spruce_leaves", 7) };
            for (int y = 2; y < 2 + h; y++) Set(i, y, k, log);
            int top = 2 + h;
            for (int y = top - 3; y <= top; y++)
            {
                int r = y == top ? 1 : y == top - 3 ? 1 : 2;
                for (int a = -r; a <= r; a++) for (int c = -r; c <= r; c++)
                    {
                        if (Math.Abs(a) == r && Math.Abs(c) == r && (r > 1 || Rnd.NextDouble() < .5)) continue;
                        if (Get(i + a, y, k + c) == 0) Set(i + a, y, k + c, leaves);
                    }
            }
        }
        public string Plant() => new[] { "tall_grass", "tall_grass", "tall_grass", "dandelion", "poppy", "cornflower", "allium", "fern", "pink_tulip", "lavender" }[Rnd.Next(10)];
        /// <summary>An elevator: rails up from y0 to y1 at (ri, rk), the motor over them, a 3 x 3 car hung toward (ci, ck), a stop on every
        /// landing given (the block the stop stands on beside the rails is solid: it is put there). Returns the motor's cell.</summary>
        public (int i, int y, int k) Elevator(int ri, int rk, int y0, int y1, int ci, int ck, IEnumerable<int> landings, int stopI, int stopK)
        {
            for (int y = y0; y <= y1; y++) Set(ri, y, rk, "guide_rail");
            int motor = Id("elevator"); Set(ri, y1 + 1, rk, motor); var mp = V.At(RX + Wr(ri), y1 + 1, rk); BEH[motor].OnPlace(mp, motor);
            BlockStates.EntityOrNew(mp, motor)?.SetNum("energy", ElevatorBehavior.Buffer);
            int car = Id("elevator_car_3x3"); Set(ri + ci, y0, rk + ck, car); BEH[car].OnPlace(V.At(RX + Wr(ri + ci), y0, rk + ck), car);
            foreach (int f in landings) { if (Get(stopI, f - 1, stopK) == 0) Set(stopI, f - 1, stopK, "concrete_grey"); Set(stopI, f, stopK, "elevator_stop"); }
            return (ri, y1 + 1, rk);
        }
        /// <summary>A run of power cable from a to b along i then k (on layer y), over air or the ground.</summary>
        public void Cable(int i0, int k0, int i1, int k1, int y)
        {
            int c = Id("diamond_cable"), s = Math.Sign(i1 - i0);
            for (int i = i0; i != i1; i += s) Set(i, y, k0, c);
            int t = Math.Sign(k1 - k0); for (int k = k0; k != k1 + t; k += t == 0 ? 1 : t) { Set(i1, y, k, c); if (t == 0) break; }
        }
    }

    /// <summary>Furnishes and builds everything in the ring (before its air is let in). Returns a line for the log.</summary>
    static string BuildRingCity(Vessel ring)
    {
        var c = new RingCity(ring); int N = c.N, W = c.W, T = c.T, top = c.Top, mid = (W - 1) / 2;
        double kg0 = ring.Mass;
        // ---- sky: the ceiling's plates become sky panels, a sun strip either side of the window strip; the side walls sky panels too
        {
            int plate = Plate(), sky = c.Id("sky_panel"), sun = c.Id("sun_strip");
            for (int i = 0; i < N; i++)
            {
                for (int k = 1; k < W - 1; k++)
                    if (ring.Get(Vessel.RX + i, top, k) == plate) ring.Set(Vessel.RX + i, top, k, Math.Abs(k - mid) is >= 2 and <= 5 ? sun : sky);
                foreach (int k in new[] { 0, W - 1 })
                    for (int y = 2; y < top; y++) if (ring.Get(Vessel.RX + i, y, k) == plate) ring.Set(Vessel.RX + i, y, k, sky);
            }
        }
        // ---- ground: lawn everywhere; the main avenue (16 wide, its lane lines on the middle) with pavements, two outer ring roads, cross
        //      streets every so often; the spoke plazas paved
        bool Avenue(int k) => Math.Abs(k - mid - .5) <= 8;
        bool Walk(int k) => Math.Abs(k - mid - .5) is > 8 and <= 12;
        bool Ring2(int k) => k is >= 36 and <= 43 or >= 156 and <= 163;
        var cross = new HashSet<int>(); // cross street cells round the ring (8 wide each)
        foreach (var (si, _) in c.Spokes) foreach (int off in new[] { -30, 60, 120, 180, 240 }) for (int d = 0; d < 8; d++) cross.Add(c.Wr(si + off + d));
        bool Plaza(int i, int k) => c.Spokes.Exists(s => Math.Abs(Math.IEEERemainder(i - s.i, N)) <= 20) && Math.Abs(k - mid) <= 20;
        for (int i = 0; i < N; i++)
            for (int k = 1; k < W - 1; k++)
            {
                string g = "lawn";
                if (Plaza(i, k)) g = "pavement";
                else if (Avenue(k)) g = (k == mid || k == mid + 1) ? "asphalt_line" : "asphalt";
                else if (Walk(k)) g = "pavement";
                else if (Ring2(k) || cross.Contains(i)) g = cross.Contains(i) && (Avenue(k) || Ring2(k)) ? "asphalt_crossing" : "asphalt";
                c.Set(i, 1, k, g);
            }
        // street lights along the avenue, benches and trees along its pavements
        for (int i = 0; i < N; i += 12)
            foreach (int k in new[] { mid - 10, mid + 11 })
            {
                if (Plaza(i, k) || cross.Contains(i)) continue;
                for (int y = 2; y <= 4; y++) c.Set(i, y, k, "lamp_post"); c.Set(i, 5, k, "street_light");
                if (i % 24 == 0) { c.Place(i + 4, 2, k, "bench", 0, k < mid ? 1 : -1); c.Set(i + 7, 2, k, "trash_bin"); }
                else c.Tree(i + 6, k + (k < mid ? -3 : 3), 0);
            }

        // ---- the spoke plazas: a fountain, benches, trees in beds, signs, and the elevator tower up to the ceiling by the spoke's ladder
        string[] district = { "FARMS", "VILLAGE", "LAKE PARK", "CITY" }; // the district after each spoke, round the ring
        for (int s = 0; s < c.Spokes.Count; s++)
        {
            var (li, lk) = c.Spokes[s];
            // the tower: rails 3 cells round the ring from the ladder, a 3 x 3 car beyond them, a landing at the ceiling (y 37, its top 38)
            // reaching to the ladder; a railing round it
            int ri = li + 3, rk = lk;
            for (int i = li - 1; i <= ri + 4; i++) for (int k = lk - 2; k <= lk + 2; k++) if (!(i >= ri + 1 && i <= ri + 3 && Math.Abs(k - rk) <= 1) && !(i == ri && k == rk)) c.Set(i, top - 4, k, "concrete_grey");
            for (int i = li - 1; i <= ri + 4; i++) foreach (int k in new[] { lk - 2, lk + 2 }) c.Place(i, top - 3, k, "railing", 0, k < lk ? -1 : 1);
            var m = c.Elevator(ri, rk, 2, top - 2, 1, 0, new[] { 2, top - 3 }, ri, rk - 1);
            // power: the motor to the trunk coming down beside the ladder (along the ceiling's layer under the motor)
            if (c.Trunks.Count > 0)
            {
                var (ti, tk) = c.Trunks.OrderBy(t => Math.Abs(Math.IEEERemainder(t.i - li, N)) + Math.Abs(t.k - lk)).First();
                c.Cable(ri, rk - 1, ri, tk, top - 1); c.Cable(ri, tk, ti, tk, top - 1); // across to the trunk's row first, then round to it (clear of the ladder)
            }
            // fountain in front of the tower: a basin of white concrete, water, a jet column
            int fi = li - 12, fk = mid;
            for (int i = fi - 3; i <= fi + 3; i++) for (int k = fk - 3; k <= fk + 3; k++)
                {
                    bool rim = Math.Abs(i - fi) == 3 || Math.Abs(k - fk) == 3; c.Set(i, 2, k, rim ? "concrete_white" : "water");
                }
            c.Set(fi, 2, fk, "concrete_white"); c.Set(fi, 3, fk, "concrete_white"); // (no water on the column: it would run off it, water flows)
            foreach (int d in new[] { -1, 1 })
            {
                c.Place(fi + 6 * d, 2, fk, "bench", -d, 0); c.Place(fi, 2, fk + 6 * d, "bench", 0, -d);
                for (int y = 2; y <= 4; y++) { c.Set(fi + 8 * d, y, fk + 8, "lamp_post"); c.Set(fi + 8 * d, y, fk - 8, "lamp_post"); }
                c.Set(fi + 8 * d, 5, fk + 8, "street_light"); c.Set(fi + 8 * d, 5, fk - 8, "street_light");
                foreach (int e in new[] { -1, 1 }) { int ti = li + 14 * d, tk = mid + 15 * e; c.Set(ti, 1, tk, "lawn"); c.Tree(ti, tk, 2); }
            }
            c.Sign(ri - 1, 2, rk - 2, $"SPOKE {s + 1}\nLIFT TO THE HUB", 0, -1);
            c.Sign(li - 20, 2, mid - 13, $"SPOKE {s + 1}", 0, 1, 3, true);
            c.Sign(li + 20, 2, mid - 13, $"{district[s]} ->", 0, 1, 3, true);
            c.Sign(li - 20, 2, mid + 14, $"<- {district[(s + 3) % 4]}", 0, -1, 3, true);
        }

        // the districts: each between its spoke's plaza and the next spoke's
        for (int s = 0; s < c.Spokes.Count; s++)
        {
            int a = c.Spokes[s].i + 22, b = (s + 1 < c.Spokes.Count ? c.Spokes[s + 1].i : c.Spokes[0].i + N) - 22;
            switch (district[s])
            {
                case "CITY": BuildCity(c, a, b, mid, cross); break;
                case "FARMS": BuildFarms(c, a, b, mid, cross); break;
                case "VILLAGE": BuildVillage(c, a, b, mid, cross); break;
                case "LAKE PARK": BuildLakePark(c, a, b, mid, cross); break;
            }
        }
        // the ring's power main: a cable round the whole ring under the avenue's north pavement, joined to every spoke's trunk
        for (int i = 0; i < N; i++) c.Set(i, 1, c.Main, "diamond_cable");
        foreach (var (ti, tk) in c.Trunks) for (int k = Math.Min(tk, c.Main); k <= Math.Max(tk, c.Main); k++) c.Set(ti, 1, k, "diamond_cable");
        return $"RINGCITY {c.Cells:N0} cells set, {(ring.Mass - kg0) / 1e6:0.0} kt added, {c.Spokes.Count} spokes, ring now {ring.Count:N0} blocks {ring.Mass / 1e6:0.0} kt";
    }

    // ---------- the City: apartment towers either side of the avenue, shops along it, a small park with a pond ----------
    static void BuildCity(RingCity c, int a, int b, int mid, HashSet<int> cross)
    {
        int towers = 0;
        for (int i0 = a + 2; i0 + 24 < b; i0 += 34)
        {
            if (Enumerable.Range(i0, 26).Any(i => cross.Contains(c.Wr(i)))) { i0 -= 26; i0 += 8; continue; }
            foreach (int side in new[] { -1, 1 })
            {
                int k0 = side < 0 ? 48 : mid + 16, k1 = side < 0 ? mid - 16 : 151;
                if (k1 - k0 < 18) continue;
                int kk0 = side < 0 ? k1 - 20 : k0, kk1 = kk0 + 20; // 21 across, against the avenue
                ApartmentTower(c, i0, i0 + 24, kk0, kk1, side < 0 ? 1 : -1, ++towers);
                // shops on the far side of each tower block toward the ring road: a row of small shops
                int sk0 = side < 0 ? 45 : kk1 + 3, sk1 = side < 0 ? kk0 - 3 : 153;
                if (sk1 - sk0 >= 8) Shop(c, i0, i0 + 24, sk0, Math.Min(sk1, sk0 + 10), towers);
            }
        }
        // the city park: lawn, trees and a pond between the last towers and the next plaza, beyond the ring roads
        int pi = (a + b) / 2;
        for (int i = pi - 30; i <= pi + 30; i++) for (int k = 2; k <= 33; k++) if (c.Rnd.NextDouble() < .03 && !cross.Contains(c.Wr(i))) c.Tree(i, k, c.Rnd.Next(3));
        for (int i = pi - 8; i <= pi + 8; i++) for (int k = 165; k <= 175; k++) { double e = Math.Pow((i - pi) / 8.0, 2) + Math.Pow((k - 170) / 5.0, 2); if (e <= 1) c.Set(i, 1, k, "water"); else if (e <= 1.6) c.Set(i, 1, k, "sand"); }
    }

    /// <summary>A tower of flats: 9 floors of 4 m, a corridor down its middle (round the ring), an elevator and a ladder at its avenue end,
    /// four flats a floor (a living room with a sofa, TV and table, a kitchen, a bedroom, a bathroom), windows all round, a roof garden.</summary>
    static void ApartmentTower(RingCity c, int i0, int i1, int k0, int k1, int toAvenue, int no)
    {
        const int Floors = 9, H = 4; int yTop = 2 + Floors * H; // the roof slab
        int kc = (k0 + k1) / 2; // the corridor: kc-1..kc+1
        string wall = new[] { "plaster_cream", "plaster_sky", "plaster_salmon", "brick_yellow", "plaster_sage" }[no % 5];
        for (int f = 0; f <= Floors; f++)
        {
            int y = 1 + f * H; // floor slab (f = 0: the ground floor's floor on the ground layer)
            for (int i = i0; i <= i1; i++) for (int k = k0; k <= k1; k++) c.Set(i, y, k, f == Floors ? "pavement" : f == 0 ? "tiles_white" : "parquet");
            if (f == Floors) break;
            for (int yy = y + 1; yy < y + H; yy++)
                for (int i = i0; i <= i1; i++)
                    for (int k = k0; k <= k1; k++)
                    {
                        bool outer = i == i0 || i == i1 || k == k0 || k == k1;
                        if (outer) c.Set(i, yy, k, yy == y + 2 && (i - i0) % 3 != 0 && (k - k0) % 3 != 0 || yy == y + 2 && (i == i0 || i == i1) && (k - k0) % 3 != 0 ? "window_glass" : wall);
                        else c.Set(i, yy, k, 0);
                    }
        }
        // the shaft and the stairwell at the end toward the next tower (i0 side): elevator rails at (i0+1, kc), car toward +i; a ladder up the corridor's end
        int ri = i0 + 1, rk = kc;
        var landings = Enumerable.Range(0, Floors).Select(f => 2 + f * H).ToList();
        for (int f = 1; f < Floors; f++) for (int i = ri; i <= ri + 3; i++) for (int k = rk - 1; k <= rk + 1; k++) c.Set(i, 1 + f * H, k, 0); // the shaft through the slabs
        c.Elevator(ri, rk, 2, yTop - 1, 1, 0, landings, ri, rk - 2 < k0 + 1 ? rk + 2 : rk - 2);
        int sk = rk - 2 < k0 + 1 ? rk - 1 : rk + 1; // the side of the rails away from the stops: a cable up to the motor, and from its foot to the main
        for (int y = 1; y <= yTop; y++) c.Set(ri, y, sk, "diamond_cable");
        c.Cable(ri, sk, ri, c.Main, 1);
        for (int f = 0; f < Floors; f++) for (int yy = 2 + f * H; yy <= 1 + (f + 1) * H; yy++) c.Place(i0 + 5, yy, kc + 1, "ladder", 0, -1); // up through a hole by the corridor's end
        for (int f = 1; f <= Floors; f++) c.Set(i0 + 5, 1 + f * H, kc + 1, 0);
        // the ground floor's way in: a double door in the avenue-side wall at the corridor... and the corridor's walls, flats either side
        int wallK = toAvenue > 0 ? k1 : k0;
        for (int yy = 2; yy <= 3; yy++) for (int k = kc - 1; k <= kc + 1; k++) c.Set(i0 + 6, yy, wallK, 0);
        c.Set(i0 + 6, 2, wallK, 0); c.Sign(i0 + 8, 4, wallK + toAvenue, $"TOWER {no}\nFLATS 1-36", 0, toAvenue);
        int fl = 0;
        for (int f = 0; f < Floors; f++)
        {
            int y = 2 + f * H; // the floor's walking level
            // corridor walls along i, from past the shaft to the end; a door into each flat
            for (int i = i0 + 6; i < i1; i++) foreach (int k in new[] { kc - 2, kc + 2 }) for (int yy = y; yy < y + H - 1; yy++) c.Set(i, yy, k, "plaster_white");
            // flats: 2 each side, split at im
            int im = (i0 + 6 + i1) / 2;
            for (int yy = y; yy < y + H - 1; yy++) foreach (int k in Enumerable.Range(k0 + 1, kc - 3 - k0).Concat(Enumerable.Range(kc + 3, k1 - kc - 3))) c.Set(im, yy, k, "plaster_white");
            foreach (int side in new[] { -1, 1 })
                foreach (int half in new[] { 0, 1 })
                {
                    int a0 = half == 0 ? i0 + 7 : im + 1, a1 = half == 0 ? im - 1 : i1 - 1;
                    int b0 = side < 0 ? k0 + 1 : kc + 3, b1 = side < 0 ? kc - 3 : k1 - 1, door = side < 0 ? kc - 2 : kc + 2, inward = side < 0 ? -1 : 1;
                    fl++;
                    c.Set(a0 + 1, y, door, 0); c.Set(a0 + 1, y + 1, door, 0); c.Door(a0 + 1, y, door, 0, -inward);
                    c.Sign(a0 + 3, y + 1, door - inward, $"FLAT {fl}", 0, -inward);
                    Flat(c, a0, a1, b0, b1, y, inward);
                }
            c.Set(i1 - 2, y + H - 2, kc, "ceiling_light"); c.Set(i0 + 10, y + H - 2, kc, "ceiling_light");
        }
        // the roof garden: lawn beds, benches, a railing round the edge
        for (int i = i0 + 1; i < i1; i++) for (int k = k0 + 1; k < k1; k++) if ((i + k) % 7 == 0) { c.Set(i, yTop, k, "lawn"); c.Set(i, yTop + 1, k, c.Plant()); }
        for (int i = i0; i <= i1; i++) { c.Place(i, yTop + 1, k0, "railing", 0, -1); c.Place(i, yTop + 1, k1, "railing", 0, 1); }
        for (int k = k0 + 1; k < k1; k++) { c.Place(i0, yTop + 1, k, "railing", -1, 0); c.Place(i1, yTop + 1, k, "railing", 1, 0); }
    }

    /// <summary>One flat (a0..a1 round, b0..b1 across, floor y): the door's end has the living room and kitchen, the far end a wall with a
    /// bedroom and a bathroom behind it.</summary>
    static void Flat(RingCity c, int a0, int a1, int b0, int b1, int y, int inward)
    {
        int bDoor = inward > 0 ? b0 : b1, bFar = inward > 0 ? b1 : b0, dir = inward; // across, from the corridor inward
        int part = bDoor + dir * ((Math.Abs(b1 - b0) + 1) / 2); // the bedroom wall
        for (int i = a0; i <= a1; i++) for (int yy = y; yy < y + 3; yy++) c.Set(i, yy, part, "plaster_white");
        int am = (a0 + a1) / 2; c.Set(am, y, part, 0); c.Set(am, y + 1, part, 0); c.Door(am, y, part, 0, -dir);
        int bathA = am + 1; for (int k = part + dir; k != bFar + dir; k += dir) for (int yy = y; yy < y + 3; yy++) c.Set(bathA, yy, k, "tiles_white");
        c.Set(bathA, y, part + dir, 0); c.Set(bathA, y + 1, part + dir, 0); c.Door(bathA, y, part + dir, 1, 0);
        // living room: carpet, sofa facing a TV, a table with chairs, a plant, a bookshelf
        for (int i = a0; i <= a1; i++) for (int k = bDoor + dir; k != part; k += dir) if (c.Get(i, y, k) == 0 && (i + k) % 4 != 0) c.Set(i, y, k, "carpet_grey");
        c.Place(a0 + 2, y, part - dir, "sofa_blue", 0, -dir); c.Place(a0 + 3, y, part - dir, "sofa_blue", 0, -dir);
        c.Place(a0 + 2, y, bDoor + dir, "tv", 0, dir); c.Place(a1, y, bDoor + dir * 2, "bookshelf", -1, 0); c.Set(a0, y, part - dir, "potted_plant");
        // kitchen along the far end round the ring
        c.Place(a1, y, part - dir, "fridge", -1, 0); c.Place(a1 - 1, y, part - dir, "stove", 0, -dir); c.Place(a1 - 2, y, part - dir, "kitchen_sink", 0, -dir); c.Place(a1 - 3, y, part - dir, "kitchen_counter", 0, -dir);
        c.Set(a1 - 2, y, part - 2 * dir, "table"); c.Place(a1 - 3, y, part - 2 * dir, "chair", 1, 0); c.Place(a1 - 1, y, part - 2 * dir, "chair", -1, 0);
        // bedroom: a bed, a wardrobe, a desk
        c.Place(a0 + 1, y, bFar - dir, "red_bed", 0, dir); c.Place(a0, y, part + dir, "wardrobe", 1, 0); c.Place(am - 1, y, bFar, "desk", 0, -dir);
        // bathroom
        c.Place(a1, y, bFar, "bathtub", -1, 0); c.Place(bathA + 1, y, bFar, "toilet", 0, -dir); c.Place(a1, y, part + dir, "bathroom_sink", -1, 0);
        c.Set(a0 + 2, y + 2, bDoor + dir * 2, "ceiling_light"); c.Set(a0 + 2, y + 2, bFar - dir, "ceiling_light");
    }

    /// <summary>A row of shops: a single storey, shelves, a counter, a vending machine, a sign over each door.</summary>
    static void Shop(RingCity c, int i0, int i1, int k0, int k1, int no)
    {
        c.Shell(i0, i1, 1, 6, k0, k1, "brick_red", "tiles_checker", "concrete_grey");
        string[] names = { "GROCER", "BAKERY", "TOOLS", "CAFE", "PHARMACY", "BOOKS", "CLOTHES", "HARDWARE" };
        int n = 3, len = (i1 - i0) / n;
        for (int s = 0; s < n; s++)
        {
            int a = i0 + s * len, b = a + len; if (s > 0) for (int y = 2; y <= 5; y++) for (int k = k0 + 1; k < k1; k++) c.Set(a, y, k, "brick_red");
            int dk = k0; c.Set(a + 3, 2, dk, 0); c.Set(a + 3, 3, dk, 0); c.Door(a + 3, 2, dk, 0, -1);
            for (int i = a + 1; i < b - 1; i++) { c.Set(i, 3, dk, i == a + 3 ? null : "window_glass"); }
            c.Sign(a + 3, 5, dk - 1, names[(no * 3 + s) % names.Length], 0, -1, 2);
            for (int i = a + 2; i < b - 1; i += 2) { c.Place(i, 2, k1 - 2, "shop_shelf", 0, -1); c.Place(i, 3, k1 - 2, "shop_shelf", 0, -1); }
            c.Place(a + 1, 2, k0 + 3, "shop_counter", 1, 0); c.Place(b - 1, 2, k0 + 1, "vending_machine", -1, 0); c.Set(a + 4, 5, (k0 + k1) / 2, "ceiling_light");
        }
    }

    // ---------- the Farms: fields of wheat, carrots, potatoes and beetroot round irrigation channels, an orchard, a barn, greenhouses ----------
    static void BuildFarms(RingCity c, int a, int b, int mid, HashSet<int> cross)
    {
        string[] crops = { "wheat", "carrots", "potatoes", "beetroots" };
        int field = 0;
        foreach (var (k0, k1) in new[] { (46, mid - 14), (mid + 15, 153) })
            for (int i0 = a; i0 < b; i0 += 40)
            {
                int i1 = Math.Min(b, i0 + 36); if (i1 - i0 < 12) continue;
                string crop = crops[field++ % crops.Length]; bool orchard = field % 5 == 0;
                for (int i = i0; i <= i1; i++)
                    for (int k = k0; k <= k1; k++)
                    {
                        if (cross.Contains(c.Wr(i))) continue;
                        if (orchard) { c.Set(i, 1, k, "lawn"); if ((i - i0) % 6 == 3 && (k - k0) % 6 == 3) c.Tree(i, k, 2); continue; }
                        if ((k - k0) % 9 == 4) { c.Set(i, 1, k, "water"); continue; } // irrigation channels
                        c.Set(i, 1, k, "farmland", FarmlandWet());
                        c.Set(i, 2, k, crop, Mature(c.Id(crop)));
                    }
                if (!orchard) { c.Set(i0, 2, k0, "sprinkler"); c.Sign(i0 - 1, 2, k0, crop.ToUpperInvariant(), -1, 0, 1, true); }
            }
        // beyond the ring roads: orchards and meadows
        foreach (var (k0, k1) in new[] { (2, 33), (166, 197) })
            for (int i = a; i <= b - 44; i++)
                for (int k = k0; k <= k1; k++)
                {
                    if (cross.Contains(c.Wr(i)) || c.Get(i, 2, k) != 0) continue;
                    if ((i - a) % 7 == 3 && (k - k0) % 7 == 3 && (i - a) / 60 % 2 == 0) c.Tree(i, k, (i / 60) % 2 == 0 ? 2 : 0);
                    else if (c.Rnd.NextDouble() < .15) c.Set(i, 2, k, c.Plant());
                }
        // the barn and the farmhouse by the plaza; greenhouses at the far end
        c.Shell(a + 4, a + 20, 1, 9, 6, 26, "spruce_planks", "spruce_planks", "roof_red");
        for (int y = 2; y <= 4; y++) for (int k = 14; k <= 18; k++) c.Set(a + 20, y, k, 0);
        for (int i = a + 6; i <= a + 18; i += 2) for (int k = 8; k <= 24; k += 3) { c.Set(i, 2, k, "hay_bale"); if (i % 4 == 0) c.Set(i, 3, k, "hay_bale"); }
        c.Sign(a + 21, 5, 16, "BARN", 1, 0, 2);
        House(c, a + 4, mid + 18, 1, "brick_red", "roof_red_stairs", "FARMHOUSE");
        for (int g = 0; g < 2; g++)
        {
            int gi = b - 40 + g * 18; c.Shell(gi, gi + 14, 1, 6, 166, 196, "window_glass", "tiles_white", "window_glass");
            for (int i = gi + 2; i < gi + 13; i++) for (int k = 168; k < 195; k += 2) { c.Set(i, 1, k, "farmland", FarmlandWet()); c.Set(i, 2, k, crops[(g + k) % 4], Mature(c.Id(crops[(g + k) % 4]))); }
            for (int i = gi + 3; i < gi + 13; i += 4) for (int k = 170; k < 194; k += 6) c.Set(i, 5, k, "ceiling_light");
            for (int y = 2; y <= 3; y++) c.Set(gi + 7, y, 166, 0); c.Sign(gi + 7, 5, 165, $"GREENHOUSE {g + 1}", 0, -1, 2);
        }
        // pumpkins and melons by the barn
        for (int i = a + 24; i <= a + 34; i += 2) for (int k = 4; k <= 30; k += 3) c.Set(i, 2, k, (i + k) % 2 == 0 ? "pumpkin" : "melon");
    }
    static int FarmlandWet() { var f = DEFS[GameAssets.BlockReg.Id("farmland")].State.Find("moisture"); return f is not { Packed: true } ? 0 : (int)f.With(0, f.Count - 1); }
    static int Mature(int crop) { var f = DEFS[crop].State.Find("age"); return f is not { Packed: true } ? 0 : (int)f.With(0, f.Count - 1); }

    /// <summary>A two-storey house (12 round x 9 across, a door toward +k), a pitched roof of stairs, rooms furnished, a garden fence and a tree.</summary>
    static void House(RingCity c, int i0, int k0, int doorSide, string wall, string roofStairs, string name)
    {
        int i1 = i0 + 11, k1 = k0 + 8;
        for (int i = i0; i <= i1; i++) for (int k = k0; k <= k1; k++) c.Set(i, 1, k, "parquet");
        for (int y = 2; y <= 9; y++)
            for (int i = i0; i <= i1; i++)
                for (int k = k0; k <= k1; k++)
                {
                    bool outer = i == i0 || i == i1 || k == k0 || k == k1;
                    if (y == 5) c.Set(i, y, k, outer ? wall : "parquet");
                    else if (outer) c.Set(i, y, k, (y is 3 or 7) && ((i - i0) % 3 == 1 || (k - k0) % 4 == 2) && !(i == i0 || i == i1) ? "window_glass" : wall);
                    else c.Set(i, y, k, 0);
                }
        // the roof: stairs rising from both long sides to a ridge (y 10..13)
        for (int r = 0; r <= 4; r++)
            for (int i = i0 - 1; i <= i1 + 1; i++)
            {
                c.Put(i, 10 + r, k0 - 1 + r, roofStairs, 0, -1); c.Put(i, 10 + r, k1 + 1 - r, roofStairs, 0, 1);
            }
        for (int i = i0 - 1; i <= i1 + 1; i++) c.Set(i, 14, (k0 + k1) / 2, "roof_grey");
        int dk = doorSide > 0 ? k1 : k0;
        c.Set(i0 + 5, 2, dk, 0); c.Set(i0 + 5, 3, dk, 0); c.Door(i0 + 5, 2, dk, 0, doorSide);
        c.Sign(i0 + 3, 4, dk + doorSide, name, 0, doorSide);
        // inside: downstairs a kitchen and a living room, stairs up; upstairs two bedrooms
        c.Place(i0 + 1, 2, k0 + 1, "fridge", 1, 0); c.Place(i0 + 2, 2, k0 + 1, "stove", 0, 1); c.Place(i0 + 3, 2, k0 + 1, "kitchen_sink", 0, 1); c.Place(i0 + 4, 2, k0 + 1, "kitchen_counter", 0, 1);
        c.Set(i0 + 3, 2, k0 + 3, "table"); c.Place(i0 + 2, 2, k0 + 3, "chair", 1, 0); c.Place(i0 + 4, 2, k0 + 3, "chair", -1, 0);
        c.Place(i1 - 2, 2, k1 - 1, "sofa_red", 0, -1); c.Place(i1 - 3, 2, k1 - 1, "sofa_red", 0, -1); c.Place(i1 - 2, 2, k0 + 2, "tv", 0, 1);
        for (int s = 0; s < 3; s++) { c.Put(i1 - 1, 2 + s, k0 + 2 + s, "oak_stairs", 0, -1); c.Set(i1 - 1, 5, k0 + 2 + s, 0); }
        c.Set(i1 - 1, 5, k0 + 5, 0);
        c.Place(i0 + 1, 6, k1 - 2, "red_bed", 0, -1); c.Place(i0 + 5, 6, k1 - 2, "red_bed", 0, -1); c.Place(i0 + 1, 6, k0 + 1, "wardrobe", 1, 0); c.Place(i0 + 3, 6, k0 + 1, "bookshelf", 0, 1);
        c.Place(i0 + 7, 6, k0 + 1, "bathtub", 0, 1); c.Place(i0 + 8, 6, k0 + 1, "toilet", 0, 1);
        c.Set(i0 + 5, 4, (k0 + k1) / 2, "ceiling_light"); c.Set(i0 + 5, 8, (k0 + k1) / 2, "ceiling_light");
        // the garden on the door's side: a fence, a tree, flowers
        int gk0 = doorSide > 0 ? k1 + 1 : k0 - 6, gk1 = doorSide > 0 ? k1 + 6 : k0 - 1;
        for (int i = i0; i <= i1; i++) for (int k = gk0; k <= gk1; k++)
            {
                bool edge = i == i0 || i == i1 || k == (doorSide > 0 ? gk1 : gk0);
                if (edge && i != i0 + 5) c.Set(i, 2, k, "oak_fence"); else if (c.Rnd.NextDouble() < .2 && i != i0 + 5) c.Set(i, 2, k, c.Plant());
            }
        c.Tree(i0 + 2, (gk0 + gk1) / 2, c.Rnd.Next(3));
    }

    // ---------- the Village: streets of houses, a school, a workshop, a warehouse, the water and air plants, the heating and the batteries ----------
    static void BuildVillage(RingCity c, int a, int b, int mid, HashSet<int> cross)
    {
        string[] walls = { "brick_red", "plaster_cream", "plaster_white", "brick_yellow", "plaster_sky", "plaster_sage" };
        string[] names = { "ADAMS", "BERG", "CHEN", "DUBOIS", "ESPOSITO", "FISCHER", "GARCIA", "HANSEN", "IVANOV", "JONES", "KIM", "LARSEN", "MORI", "NOVAK", "OKAFOR", "PATEL" };
        int h = 0;
        foreach (var (k0, side) in new[] { (mid - 32, 1), (mid + 24, -1), (2, 1), (180, -1) })
            for (int i0 = a + 2; i0 + 12 < b - 60; i0 += 16)
            {
                if (Enumerable.Range(i0 - 1, 14).Any(i => cross.Contains(c.Wr(i)))) continue;
                House(c, i0, k0, side, walls[h % walls.Length], h % 3 == 0 ? "roof_grey_stairs" : "roof_red_stairs", $"NO {h + 1} {names[h % names.Length]}"); h++;
            }
        // utilities at the far end (by the next spoke): a hall each, their machines inside, a sign
        int u = b - 56;
        Utility(c, u, u + 24, 46, 74, "WATER PLANT", (i, k) => { c.Set(i, 2, k, i % 4 == 0 ? "liquid_pump" : "tank_wall"); });
        Utility(c, u, u + 24, 4, 32, "HEATING", (i, k) => c.Set(i, 2, k, "heater"));
        Utility(c, u + 28, u + 52, 46, 74, "BATTERIES", (i, k) => { c.Set(i, 2, k, "battery"); });
        Utility(c, u + 28, u + 52, 4, 32, "WORKSHOP", (i, k) => { c.Set(i, 2, k, i % 3 == 0 ? "electric_furnace" : "charger"); });
        Utility(c, u, u + 52, mid + 15, mid + 40, "WAREHOUSE", (i, k) => { c.Set(i, 2, k, "chest"); c.Set(i, 3, k, "chest"); }, false);
        Utility(c, u, u + 24, 125, 150, "SCHOOL", (i, k) => { if ((k - 125) % 3 == 2 && i % 2 == 0) { c.Set(i, 2, k, "desk"); c.Place(i, 2, k - 1, "chair", 0, 1); } }, false);
    }
    /// <summary>A hall with a door to the avenue side, its machines in rows round the ring (each row's machines touching: one network
    /// node, and a cable at its end; a cable under every machine made the network a grid the flow had to be found through each step),
    /// aisles between, with power a cable down its end to the ring's power main, a sign.</summary>
    static void Utility(RingCity c, int i0, int i1, int k0, int k1, string name, Action<int, int> put, bool power = true)
    {
        c.Shell(i0, i1, 1, 8, k0, k1, "wall_panel", "pavement", "wall_panel");
        for (int k = k0 + 2; k <= k1 - 2; k++) if ((k - k0) % 3 != 1) for (int i = i0 + 2; i <= i1 - 2; i++) put(i, k); // rows two deep, an aisle every third
        if (power)
        {
            for (int k = k0 + 1; k < k1; k++) c.Set(i0 + 1, 2, k, "diamond_cable"); // along the rows' ends
            c.Set(i0 + 1, 1, k1 - 1, "diamond_cable"); c.Cable(i0 + 1, k1 - 1, i0 + 1, c.Main, 1); // down, and to the ring's power main
        }
        int dk = k1 > 100 ? k0 : k1; for (int y = 2; y <= 4; y++) for (int d = -1; d <= 1; d++) c.Set((i0 + i1) / 2 + d, y, dk, 0);
        c.Sign((i0 + i1) / 2, 6, dk + (dk == k1 ? 1 : -1), name, 0, dk == k1 ? 1 : -1, 3);
        for (int i = i0 + 3; i < i1; i += 6) c.Set(i, 7, (k0 + k1) / 2, "ceiling_light");
    }

    // ---------- the Lake park: a lake with a beach and a pier, meadows, woods, paths, a playing field ----------
    static void BuildLakePark(RingCity c, int a, int b, int mid, HashSet<int> cross)
    {
        int ci = (a + b) / 2 - 20, ck = 60; double ra = 55, rb = 22; // (its banks clear of the avenue: the water held in all round)
        for (int i = ci - 62; i <= ci + 62; i++)
            for (int k = 30; k <= 110; k++)
            {
                double e = Math.Pow((i - ci) / ra, 2) + Math.Pow((k - ck) / rb, 2); if (k > mid - 13) continue;
                if (e <= 1) { c.Set(i, 1, k, "water"); c.Set(i, 2, k, e < .7 ? "water" : null); if (e >= .7) c.Set(i, 1, k, "sand"); }
                else if (e <= 1.25) { c.Set(i, 1, k, "sand"); c.Set(i, 2, k, e < 1.1 ? "sand" : null); }
            }
        // the deep middle: its banks a step up (a 2 m lake inside a sandy 1 m beach)
        for (int i = ci - 62; i <= ci + 62; i++) for (int k = 30; k <= 110; k++) { double e = Math.Pow((i - ci) / ra, 2) + Math.Pow((k - ck) / rb, 2); if (e > .7 && e <= 1.1 && k <= mid - 13) c.Set(i, 2, k, "sand"); }
        // a pier out into it
        for (int k = Math.Min(ck + (int)rb + 2, mid - 14); k >= ck + 4; k--) { c.Set(ci, 3, k, "oak_planks"); c.Set(ci + 1, 3, k, "oak_planks"); }
        c.Sign(ci + 3, 2, Math.Min(ck + (int)rb + 6, mid - 14), "LAKE\nNO SWIMMING\nAFTER DARK", 0, 1, 1, true);
        // woods and meadows round it; a playing field across the avenue
        for (int i = a; i <= b; i++)
            for (int k = 1; k <= 198; k++)
            {
                if (cross.Contains(c.Wr(i)) || Math.Abs(k - mid - .5) <= 12 || k is >= 36 and <= 43 or >= 156 and <= 163) continue;
                double e = Math.Pow((i - ci) / ra, 2) + Math.Pow((k - ck) / rb, 2); if (e <= 1.4) continue;
                if (k > mid + 20 && k < 150 && i > a + 20 && i < a + 90) continue; // the field
                double r = c.Rnd.NextDouble();
                if (c.Get(i, 2, k) != 0) continue;
                if (r < .012) c.Tree(i, k, c.Rnd.Next(4)); else if (r < .25) c.Set(i, 2, k, c.Plant());
            }
        // the playing field: lines of white concrete in the lawn, goals of fence
        int f0 = a + 24, f1 = a + 86, g0 = mid + 26, g1 = mid + 66;
        for (int i = f0; i <= f1; i++) { c.Set(i, 1, g0, "concrete_white"); c.Set(i, 1, g1, "concrete_white"); }
        for (int k = g0; k <= g1; k++) { c.Set(f0, 1, k, "concrete_white"); c.Set(f1, 1, k, "concrete_white"); c.Set((f0 + f1) / 2, 1, k, "concrete_white"); }
        foreach (int gi in new[] { f0, f1 }) for (int k = (g0 + g1) / 2 - 3; k <= (g0 + g1) / 2 + 3; k++) { c.Set(gi, 2, k, "oak_fence"); if (Math.Abs(k - (g0 + g1) / 2) == 3) c.Set(gi, 3, k, "oak_fence"); }
        c.Sign(f0 - 2, 2, g0 - 2, "PLAYING FIELD", 0, -1, 2, true);
    }
}
