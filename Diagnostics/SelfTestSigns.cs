namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: signs. Text typed onto a sign on a vessel (capitals, lines, a line's length kept), its lettering laid out on
    // the board's front, kept through saving and loading the world with the vessel.
    static void SignTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_signs_" + Environment.ProcessId);
        try
        {
            Vessels.Clear();
            var v = new Vessel { Name = "Sign Test", Asleep = false, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            int wall = Id("concrete_grey"), sign = Id("sign"); v.Set(0, 0, 1, wall);
            v.Set(0, 0, 0, sign, 0, new BlockEntity(default, sign, DEFS[sign].State)); Vessels.Add(v);
            var e = BlockStates.EntityOrNew(v.At(0, 0, 0), sign);
            UI.OpenSign(e, sign); foreach (char c in "Lake district") UI.SignChar(c); UI.SignNewLine(); foreach (char c in "200 mm") UI.SignChar(c); UI.SignBackspace();
            foreach (char c in new string('X', 40)) { UI.SignNewLine(); UI.SignChar(c); }
            bool editing = UI.SignEditing; UI.CloseScreen();
            var lines = SignBehavior.Lines(e); var (mid, right, upv, n, w, h) = SignBehavior.Face(e);
            Check(editing && !UI.SignEditing && lines.Length == SignBehavior.MaxLines && lines[0] == "LAKE DISTRICT" && lines[1] == "200 M" && lines[2] == "X" && lines[3].Length == SignBehavior.MaxChars,
                  $"typed onto a sign: \"{e.Text.Replace("\n", " / ")}\" ({lines.Length} lines at most {SignBehavior.MaxChars} letters; lower case comes out as capitals, letters it has no shape for are left out)");
            Check(Math.Abs(M.Dot(right, n)) < 1e-9 && Math.Abs(M.Dot(upv, n)) < 1e-9 && Math.Abs(mid.Y - .5) < 1e-9 && w > .5 && h > .3,
                  $"its lettering goes on the board's front: {w:0.00} x {h:0.00} m, across its facing");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            string text = e.Text; int vid = v.Id;
            WorldSave.SaveTo(dir, "signs"); Vessels.Clear(); WorldSave.LoadInto(dir, restorePlayer: false);
            var e2 = Vessels.ById(vid) is { } v2 ? BlockStates.Entity(v2.At(0, 0, 0)) : null;
            Check(e2 != null && e2.Text == text, $"saved and loaded with its vessel the sign still reads \"{e2?.Text.Replace("\n", " / ")}\"");
        }
        finally { UI.CloseScreen(); Vessels.Clear(); try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
    }
}
