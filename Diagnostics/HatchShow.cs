namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>--hatchshow (a bench): a stone wall in front of the camera with three Pressure Hatches (VESSELS.md section 16) in openings:
    /// a 3 x 3 closed, a 2 x 2 opened (it swings open while the bench runs) and a 3 x 3 held half way through its swing; and a 2 x 2
    /// Docking Hatch turned to show its docking side (its collar).</summary>
    public static void HatchShow()
    {
        var (up, fwd, ground) = SpotInFront(6);
        V3 g = Ground(ground + fwd * 4 + up * 6, up) + up * .5;
        if (!BlockPos.TryAt(g.X, g.Y, g.Z, out var foot)) return;
        int Id(string n) => GameAssets.BlockReg.Id(n);
        var (ax, ay, az) = foot.Axes(); V3 toCam = -fwd; double dx = M.Dot(toCam, ax), dz = M.Dot(toCam, az);
        var (nx, nz) = Math.Abs(dx) >= Math.Abs(dz) ? (Math.Sign(dx), 0) : (0, Math.Sign(dz));
        var (sx, sz) = (-nz, nx);
        // openings (column range, rows 1..n) and what each hatch does
        var holes = new (int c0, int n, string id, int mode)[] { (-6, 3, "pressure_hatch_3", 0), (-1, 2, "pressure_hatch_2", 1), (3, 3, "pressure_hatch_3", 2), (-10, 2, "docking_hatch_2", 3) };
        bool Hole(int i, int k) => holes.Any(h => i >= h.c0 && i < h.c0 + h.n && k >= 1 && k <= h.n);
        for (int i = -12; i <= 9; i++)
            for (int k = 0; k < 9; k++)
            {
                if (i >= -11 && i <= 7 && k < 5 && foot.TryOffset(sx * i, k, sz * i, out var w)) w.Set(Hole(i, k) ? 0 : Id("stone"));
                for (int d = 1; d <= 10; d++) if (foot.TryOffset(sx * i + nx * d, k, sz * i + nz * d, out var e)) e.Set(0); // a clear view
                for (int d = 1; d <= 3; d++) if (foot.TryOffset(sx * i - nx * d, k, sz * i - nz * d, out var e)) e.Set(0); // room behind it
            }
        foreach (var (c0, n, idn, mode) in holes)
        {
            int id = Id(idn); bool ok = false; BlockPos at = default;
            // the hatch grows from the cell placed along its own right and up: try each corner of the opening
            foreach (var (ci, ck) in new[] { (c0, 1), (c0 + n - 1, 1), (c0, n), (c0 + n - 1, n) })
            {
                if (!foot.TryOffset(sx * ci, ck, sz * ci, out at)) continue;
                if (ok = BlockActions.Place(at, id, mode == 3 ? -fwd : fwd, out _)) break;
            }
            Console.WriteLine($"HATCHSHOW {idn} {(ok ? "placed" : "NOT placed")}{(ok ? $", facing {DEFS[id].State.Describe((uint)at.State)}" : "")}");
            if (!ok || mode is 0 or 3) continue;
            var main = CubePlanet.Electric.MainPart(at); BEH[id].OnUse(main, id, main.State);
            var e = BlockStates.EntityOrNew(main, id);
            if (mode == 2 && e != null) { e.SetNum("angle", Math.PI / 2); e.SetNum("target", Math.PI / 2); } // held half way
            Console.WriteLine($"HATCHSHOW {idn} {(mode == 1 ? "opening" : "held half way")}: open {HatchBehavior.IsOpen(main)}");
        }
        if (!foot.TryOffset(0, 2, 0, out var mc)) return;
        V3 mid = mc.Center, cam = mid + (ax * nx + az * nz) * 10 + up * 2 + (ax * sx + az * sz) * -1;
        C.x = cam.X; C.y = cam.Y; C.z = cam.Z; C.f = M.Nrm(mid - cam); C.u = M.Nrm(up - C.f * M.Dot(up, C.f));
    }
}
