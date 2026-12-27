namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 61: explosions, on a planet of the game's own size: a slab of ground laid over the open sea to blow holes in, vessels
    // beside it, in the air over it and in space. Run last (Run): the world changes under it.
    static void BlastTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId;
        try
        {
            int bi = -1, f = 0, x0 = 0, y0 = 0, z0 = 0; V3 dir0 = new(0, 1, 0), side = new(1, 0, 0);
            for (int t = 0; t < 8000 && bi < 0; t++)
            {
                V3 d = M.Rot(dir0, M.Rot(side, dir0, t * .7), t * .0005 + .9), g = d * (R + HMAX + 20); TerrainGen.Terrain(d.X, d.Y, d.Z, 8); if (TerrainGen.gH > -3 || TerrainGen.gI > 0) continue; /* (open sea) */ int b = P2b(g.X, g.Y, g.Z); if (b < 0) continue; int ff = PF, xx = PX, zz = PZ; var B = bands[b];
                if (xx < 400 || zz < 400 || xx > B.fc * 32 - 400 || zz > B.fc * 32 - 400) continue; double H(int x, int z) => Columns.ColsOf(B, ff, x >> 5, z >> 5).h[(x & 31) + 32 * (z & 31)];
                bool sea = true; for (int x = -60; x <= 60 && sea; x += 10) for (int z = -60; z <= 60 && sea; z += 10) sea = H(xx + x, zz + z) < -10;
                if (sea) { bi = b; f = ff; x0 = xx; z0 = zz; y0 = (int)Math.Round(R - B.inner) + 30; } // (the slab 30 m over the sea: nothing but air under it)
            }
            if (bi < 0) { Check(false, "explosions: no open sea for the test"); return; }
            for (int cx = (x0 - 60) >> 5; cx <= (x0 + 60) >> 5; cx++) for (int cz = (z0 - 60) >> 5; cz <= (z0 + 60) >> 5; cz++) for (int cy = (y0 - 45) >> 5; cy <= (y0 + 60) >> 5; cy++)
                    { long k = ck(bi, f, cx, cy, cz); if (!chunks.TryGetValue(k, out var c)) { c = new Chunk { key = k, band = bi, face = f, cx = cx, cy = cy, cz = cz }; AddChunk(c); } ChunkGenerator.Ensure(c); c.built = true; }
            BlockPos At(int x, int y, int z) => new(false, bi, f, x0 + x, y0 + y, z0 + z);
            void Fill(int xa, int xb, int ya, int yb, int za, int zb, int id) { for (int x = xa; x <= xb; x++) for (int y = ya; y <= yb; y++) for (int z = za; z <= zb; z++) SetCell(bi, f, x0 + x, y0 + y, z0 + z, id); }
            int stone = Id("stone"), dirt = Id("dirt"), concrete = Id("concrete_white"), glass = Id("glass"), tnt = Id("tnt"), dyn = Id("dynamite"), demo = Id("demolition_charge"), hull = Id("hull_skin");
            V3 up = M.Nrm(At(0, 0, 0).Center); void Run(double secs) { for (double t = 0; t < secs - 1e-9; t += .05) { BlockActions.Tick(.05); VesselPhysics.Tick(.05); Explosions.Tick(.05); Explosions.Finish(); } }
            void Clean() { Vessels.Clear(); GasRooms.Reset(); }
            bool dropsWas = Entities.DropsOn; Entities.DropsOn = false;

            // ---- craters: how deep and how many blocks, in dirt and in stone, against what explosives dig in the ground
            var dug = new Dictionary<(int, double), (int n, int deep, double ms)>();
            foreach (int gr in new[] { dirt, stone }) foreach (double kg in new[] { 5.0, 100, 1600 })
                {
                    Clean(); Fill(-16, 16, -16, 0, -16, 16, gr); Fill(-16, 16, 1, 20, -16, 16, 0); var r = Explosions.Detonate(At(0, 1, 0).Center - up * .3, kg); Explosions.Finish();
                    int deep = 0; while (deep < 16 && At(0, -deep, 0).Id == 0) deep++; int n = 0; for (int x = -16; x <= 16; x++) for (int y = -16; y <= 0; y++) for (int z = -16; z <= 16; z++) if (At(x, y, z).Id == 0) n++;
                    dug[(gr, kg)] = (n, deep, r.Ms);
                }
            string Dug(int g, double kg) { var q = dug[(g, kg)]; return $"{q.deep} deep, {q.n} blocks"; }
            Check(dug[(dirt, 5)].n is >= 1 and <= 12 && dug[(stone, 5)].n <= 1 && dug[(dirt, 100)] is { deep: >= 2 and <= 4 } && dug[(stone, 100)] is { deep: >= 1 and <= 4 } && dug[(dirt, 1600)] is { deep: >= 4 and <= 8, n: > 250 and < 900 } && dug[(stone, 1600)] is { deep: >= 2 and <= 6 } && dug[(stone, 1600)].n < dug[(dirt, 1600)].n,
                  $"craters on the ground: 5 kg of TNT in dirt {Dug(dirt, 5)}, in stone {Dug(stone, 5)}; 100 kg {Dug(dirt, 100)} / {Dug(stone, 100)}; 1,600 kg {Dug(dirt, 1600)} / {Dug(stone, 1600)} (a real 1.6 t digs some 400 m^3 of soil; worked out in {dug[(dirt, 5)].ms:0}, {dug[(dirt, 100)].ms:0} and {dug[(dirt, 1600)].ms:0} ms)");

            // ---- a wall shields: glass 12 m off, behind three blocks of concrete and in the open
            Clean(); Fill(-16, 16, -2, 0, -16, 16, concrete); Fill(-16, 16, 1, 20, -16, 16, 0); Fill(5, 7, 1, 6, -6, 6, concrete); Fill(12, 12, 1, 2, -1, 1, glass); Fill(-12, -12, 1, 2, -1, 1, glass);
            Explosions.Detonate(At(0, 1, 0).Center + up * .5, 20); Explosions.Finish(); int behind = 0, open = 0; for (int y = 1; y <= 2; y++) for (int z = -1; z <= 1; z++) { if (At(12, y, z).Id == glass) behind++; if (At(-12, y, z).Id == glass) open++; }
            Check(behind == 6 && open <= 1, $"20 kg of TNT: of six panes 12 m off {open} stand in the open, {behind} behind a wall of concrete three blocks thick");

            // ---- what houses are built of: 100 kg of TNT 6 m from walls two blocks high of planks, bricks and stone bricks
            {
                double far = 0; var stand = new int[3]; var ids = new[] { Id("oak_planks"), Id("brick_red"), Id("stone_bricks") };
                for (int k = 0; k < 3; k++) { Clean(); Fill(-16, 16, -2, 0, -16, 16, concrete); Fill(-16, 16, 1, 20, -16, 16, 0); Fill(6, 6, 1, 2, -2, 2, ids[k]); far = (At(6, 1, 0).Center - At(1, 1, 0).Center).Len; Explosions.Detonate(At(1, 1, 0).Center + up * .5, 100); Explosions.Finish(); for (int y = 1; y <= 2; y++) for (int z = -2; z <= 2; z++) if (At(6, y, z).Id == ids[k]) stand[k]++; }
                Check(stand[0] <= 2 && stand[1] <= 5 && stand[2] == 10, $"100 kg of TNT {far:0.00} m from a wall of 10 blocks: of planks {stand[0]} stand, of red brick {stand[1]}, of stone bricks {stand[2]}");
            }

            // ---- how far glass breaks: about 12 m from a kilogram, ten times that from a tonne
            double GlassTo(double kg) { double r = 1; while (r < 400 && kg * Explosions.Tnt / (4 * Math.PI * r * r) * Math.Exp(-r / (Explosions.AirReach * Math.Cbrt(kg))) > Explosions.Toughness(glass)) r += .5; return r; }
            Check(GlassTo(1) is > 6 and < 20 && GlassTo(1000) is > 70 and < 200 && Math.Abs(Explosions.Overpressure(1, 10, 1) - 10) < 4 && Explosions.Overpressure(1, 1, 1) is > 600 and < 1400,
                  $"its pressure (Kinney and Graham): 1 kg gives {Explosions.Overpressure(1, 1, 1):0} kPa at 1 m, {Explosions.Overpressure(1, 10, 1):0.0} at 10 m; glass breaks to {GlassTo(1):0} m from 1 kg, {GlassTo(1000):0} m from a tonne");

            // ---- charges: a fuse, and a row of five a metre and a half apart, the first lit: each sets off the next
            Clean(); Explosions.Clear(); Fill(-16, 16, -2, 0, -16, 16, concrete); Fill(-16, 16, 1, 20, -16, 16, 0); for (int k = 0; k < 5; k++) { At(k * 2 - 4, 1, 0).Set(dyn); BEH[dyn].OnPlace(At(k * 2 - 4, 1, 0), dyn); }
            int c0 = Explosions.Count; BEH[dyn].OnUse(At(-4, 1, 0), dyn, 0); Run(3.5); int early = Explosions.Count - c0; Run(1.5); int all = Explosions.Count - c0; int left = 0; for (int k = 0; k < 5; k++) if (At(k * 2 - 4, 1, 0).Id == dyn) left++;
            Check(early == 0 && all == 5 && left == 0, $"dynamite's fuse lit: nothing in 3.5 s, then it goes off ({all} explosions within a second, {left} left): each of five in a row sets off the next");

            // ---- the sizes of TNT: each goes off as what it says; a stack is one charge, lit, reached by a blast, or aboard a vessel
            {
                string said = ""; bool ok = true; double was = 0; void Stack(int id) { var d = DEFS[id]; if (d.Parts.Length == 0) At(0, 1, 0).Set(id); else foreach (var q in d.Parts) { var c = At(q.X, 1 + q.Y, q.Z); c.Set(id, (int)d.State.Apply(0, q.State)); } }
                foreach (var name in new[] { "tnt_25", "tnt_250", "tnt_800", "tnt", "tnt_stack_2", "tnt_stack_3" })
                {
                    int id = Id(name), n = (int)Math.Round(Math.Cbrt(Math.Max(1, DEFS[id].Parts.Length))); double kg = DEFS[id].Vessel.Charge.Kg, room = n == 1 ? DEFS[id].Boxes[0].Box is var bx ? (bx.X1 - bx.X0) * (bx.Y1 - bx.Y0) * (bx.Z1 - bx.Z0) : 1 : n * n * n, density = DEFS[id].Mass / room;
                    Clean(); Explosions.Clear(); Fill(-8, 8, 1, 6, -8, 8, 0); Stack(id); var main = CubePlanet.Electric.MainPart(At(n - 1, n, n - 1)); int c2 = Explosions.Count; ChargeBehavior.Fire(BlockStates.EntityOrNew(main, id)); int left2 = 0; for (int k = 0; k < Math.Max(1, DEFS[id].Parts.Length); k++) if (At(k % n, 1 + k / (n * n), k / n % n).Id == id) left2++;
                    bool one = Explosions.DueCount == 1 && Math.Abs(Explosions.DueKg - kg) < 1e-6 && left2 == 0; Explosions.Clear(); ok &= one && kg > was && density is > 1300 and < 1800; was = kg; said += $"{kg:N0} kg ({density:0} kg/m3{(one ? "" : ": NOT ONE CHARGE")}), ";
                }
                int s2 = Id("tnt_stack_2"); Clean(); Explosions.Clear(); Fill(-8, 8, 1, 6, -8, 8, 0); Stack(s2); Explosions.Detonate(At(-3, 1, 0).Center, 25); int hit = Explosions.DueCount; double hitKg = Explosions.DueKg; Explosions.Clear(); Explosions.Finish();
                Clean(); var sv = new Vessel { Name = "box", Sas = false, Asleep = false, Ey = up }; sv.Ex = M.Nrm(M.Cross(up, new V3(.3, .2, .9))); sv.Ez = M.Cross(sv.Ex, sv.Ey); for (int x = -1; x < 4; x++) for (int z = -1; z < 4; z++) sv.Set(x, -1, z, hull);
                for (int k = 0; k < 8; k++) sv.Set(k & 1, k >> 2, k >> 1 & 1, s2, (int)DEFS[s2].State.Apply(0, DEFS[s2].Parts[k].State)); sv.Pos = At(0, 15, 0).Center; Vessels.Add(sv); Explosions.Clear(); Explosions.Detonate(sv.ToWorld(new V3(1, 1, -2)), 25); int aboard = Explosions.DueCount; Explosions.Clear(); Explosions.Finish();
                Check(ok && hit == 1 && hitKg == 13000 && aboard == 1, $"TNT in six sizes, each as dense as TNT is: {said}a blast on a stack of eight blocks sets off {hit} charge of {hitKg:N0} kg, on one aboard a vessel {aboard}");
            }

            // ---- a vessel beside it in the air: broken where it was hit, the rest thrown away from it; momentum by the impulse; in a vacuum far less
            double Thrown(double kg, double dist, double? air, out int broke)
            {
                Clean(); VesselPhysics.DensityOverride = air; V3 at = At(0, 15, 0).Center; var v = new Vessel { Name = "box", Sas = false, Asleep = false, Ey = up }; v.Ex = M.Nrm(M.Cross(up, new V3(.3, .2, .9))); v.Ez = M.Cross(v.Ex, v.Ey);
                for (int x = 0; x < 5; x++) for (int y = 0; y < 5; y++) for (int z = 0; z < 5; z++) v.Set(x, y, z, hull); v.Pos = at + v.Ex * dist - v.Ey * 2.5 - v.Ez * 2.5; Vessels.Add(v); int n = v.Count;
                Explosions.Detonate(at, kg); broke = Explosions.Last.Aboard; var far = Vessels.All.OrderByDescending(o => o.Count).FirstOrDefault(); VesselPhysics.DensityOverride = null; return far == null ? 0 : M.Dot(far.Vel, far.ToWorld(far.CoM) - at) / (far.ToWorld(far.CoM) - at).Len;
            }
            double nearV = Thrown(100, 3, null, out int b3), farV = Thrown(100, 20, null, out int b20), space = Thrown(100, 20, 0, out int bs);
            Check(b3 > 8 && nearV > 5 && b20 == 0 && farV is > .5 and < 20 && space > 0 && space < farV / 4 && bs == 0,
                  $"100 kg of TNT beside a 5 t hull 5 m wide: at 3 m {b3} of its 125 blocks break and the rest is thrown off at {nearV:0} m/s; at 20 m none break, {farV:0.0} m/s; in space at 20 m {space:0.00} m/s (nothing there to carry its wave)");

            // ---- tanks: a lander's oxygen and hydrogen tanks opened go off; methane alone burns in air and does nothing in space
            {
                Clean(); V3 ex = M.Nrm(M.Cross(up, new V3(.3, .2, .9))), ez = M.Cross(ex, up); var hop = BuildHopper("lander", At(0, 15, 0).Center, ex, up, ez); double prop = VesselPhysics.Get(hop).Tanks.Sum(q => hop.Entity(q.X, q.Y, q.Z)?.Num("fill") ?? 0); int n0 = hop.Count, e0 = Explosions.Count;
                Explosions.Detonate(hop.ToWorld(new V3(2.2, 2.5, .5)), 5); Run(.6); int rest = Vessels.All.Sum(v => v.Count); double kg2 = Explosions.Last.Kg; int went = Explosions.Count - e0;
                double Alone(double? air) { Clean(); VesselPhysics.DensityOverride = air; var v = new Vessel { Name = "tank", Sas = false, Asleep = false, Ex = ex, Ey = up, Ez = ez, Pos = At(0, 15, 0).Center }; int mt = Id("liquid_methane_tank"); for (int y = 0; y < 4; y++) { PutPart(v, 0, y, 0, mt); v.Entity(0, y, 0)?.SetNum("fill", DEFS[mt].Vessel.Tank.Capacity); } Vessels.Add(v); int c1 = Explosions.Count; Explosions.Wreck(v, new[] { (0, 1, 0), (0, 2, 0) }, true); Run(.4); VesselPhysics.DensityOverride = null; return Explosions.Count == c1 ? 0 : Explosions.Last.Fire; }
                double burns = Alone(null), vac = Alone(0);
                Check(went >= 2 && kg2 > 5 && rest < n0 / 2 && burns > 100 && vac == 0, $"5 kg of TNT on a fuelled lander ({prop / 1000:0.0} t of hydrogen and oxygen): its tanks go off too ({went} explosions, the last worth {kg2:0} kg of TNT), {rest} of its {n0} blocks left; a tank of methane alone burns as a fireball in air ({burns:0} kg), not in space");
            }

            // ---- a bomb: a charge let fall 60 m onto the slab goes off as it hits; set down gently it does not
            {
                Clean(); Explosions.Clear(); Fill(-16, 16, -8, 0, -16, 16, dirt); Fill(-16, 16, 1, 20, -16, 16, 0); Vessel Bomb(double h, double v0) { var v = new Vessel { Name = "bomb", Sas = false, Asleep = false, Ey = up }; v.Ex = M.Nrm(M.Cross(up, new V3(.3, .2, .9))); v.Ez = M.Cross(v.Ex, v.Ey); PutPart(v, 0, 0, 0, demo); PutPart(v, 0, 1, 0, hull); v.Pos = At(0, 1, 0).Center + up * h; v.Vel = up * -v0; Vessels.Add(v); return v; }
                int c1 = Explosions.Count; Bomb(1, 0); Run(4); int soft = Explosions.Count - c1; Clean(); Bomb(60, 0); Run(6); int hard = Explosions.Count - c1 - soft; int hole = 0; while (hole < 8 && At(0, -hole, 0).Id == 0) hole++;
                Check(soft == 0 && hard == 1 && hole >= 2, $"a 100 kg charge set down from 1 m lies there; let fall 60 m it goes off as it hits ({hard} explosion, a hole {hole} deep)");
            }
            Entities.DropsOn = dropsWas;
        }
        finally
        {
            Explosions.Clear(); VesselPhysics.DensityOverride = null; Pilot.V = null; Vessels.Clear(); GasRooms.Reset();
            TestWorld(); // (the self-test's world back)
        }
    }
}
