namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The faces of a chunk that are skipped because they look away from the camera (ChunkMeshes.CanFace): never one that looks at it, wherever on the planet, above all where three sides of the cube it is made of meet and
    /// blocks are slanted; and enough are skipped for it to be worth it.</summary>
    static void FacingTest()
    {
        var rng = new Random(5); try
        {
            foreach (double radius in new[] { 1200.0, 20000, 300000 })
            {
                World.InitWorldData(radius, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); int bi = World.bandOf(World.R); Band B = bands[bi]; int n = B.fc, top = Math.Clamp((int)((World.R - B.inner) / CS), 0, B.rows / CS - 1), wrong = 0, looked = 0, skipped = 0; double skew = 0;
                foreach (var (cx, cz) in new[] { (0, 0), (n - 1, 0), (0, n - 1), (n - 1, n - 1), (0, n / 2), (n / 2, 0), (n - 1, n / 2), (n / 2, n / 2), (n / 8, n / 9), (n - 1 - n / 7, n / 10) }) for (int f = 0; f < 6; f++)
                    {
                        V3 P(double x, double y, double z) => Gp(B, f, cz * CS + z, cx * CS + x, B.inner + top * CS + y);
                        V3 ex = P(17, 16, 16) - P(15, 16, 16), ey = P(16, 17, 16) - P(16, 15, 16), ez = P(16, 16, 17) - P(16, 16, 15); var (cen, ax, half, ang) = Mesher.Facing(P(16, 16, 16), ex, ey, ez); skew = Math.Max(skew, Math.Abs(M.Dot(M.Nrm(ex), M.Nrm(ez))));
                        for (int i = 0; i < 60; i++)
                        {
                            V3 cam = P(rng.Next(-60, 92), rng.Next(-20, 60), rng.Next(-60, 92)); for (int fc = 0; fc < 6; fc++)
                            {
                                bool drawn = ChunkMeshes.CanFace(cen, ax, half, ang, cam, fc); looked++; if (drawn) continue; skipped++; var c = CN[fc]; for (int k = 0; k < 24; k++)
                                {
                                    int x = k < 8 ? (k & 1) * 31 : rng.Next(32), y = k < 8 ? (k >> 1 & 1) * 31 : rng.Next(32), z = k < 8 ? (k >> 2) * 31 : rng.Next(32); V3 a = P(x + c[0], y + c[1], z + c[2]), b = P(x + c[3], y + c[4], z + c[5]), e = P(x + c[6], y + c[7], z + c[8]), g = P(x + c[9], y + c[10], z + c[11]); if (M.Dot(M.Nrm(M.Cross(e - a, g - b)), cam - a) > 0) { wrong++; break; }
                                }
                            }
                        }
                    }
                Check(wrong == 0 && skipped > looked / 5, $"a planet of {radius / 1000:0.#} km: of {looked} sides of chunks {skipped * 100 / looked} % are skipped, {wrong} of them look at the camera (blocks slanted by up to {Math.Asin(skew) * 180 / Math.PI:0} degrees)");
            }
        }
        finally { TestWorld(); }
    }
}
