namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>The mouse in a window and after it: nothing is in one's hand on opening, what is dragged or clicked beside a window is thrown away, and the view is where it was on closing.</summary>
    static void WindowMouseTest()
    {
        int coal = GameAssets.ItemReg.Id("coal"); var cam = (C.x, C.y, C.z, C.f); var modeWas = GameMode.Survival;
        ItemStack Slot(int i) => PlayerInventory.Hotbar[i]; List<int> Lying() => Entities.All.Where(e => !e.Removed && e.Item?.Item == coal).Select(e => e.Item.Count).ToList(); void Fresh(int n) { Entities.Clear(); PlayerInventory.Init(); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main); PlayerInventory.Hotbar[2] = new ItemStack(coal, n); UI.OpenInventory(); UI.MouseFrame(1, 1, false); }
        const double Far = 1278, Low = 300; // (beside the window, its lists and the hotbar)
        try
        {
            var g = SpotInFront(24).Item3; C.x = g.X * 1.001; C.y = g.Y * 1.001; C.z = g.Z * 1.001;
            foreach (bool survival in new[] { true, false })
            {
                GameMode.Begin(survival); string how = survival ? "survival" : "creative";
                // ---- the click that opens a window is not one in it
                Fresh(10); var (sx, sy) = UI.SlotAt("hotbar", 2); UI.mx = sx; UI.my = sy; UI.clicked = UI.rclicked = true; UI.NoPointer(); UI.MouseFrame(UI.mx, UI.my, false); Check(UI.cursor == null && Slot(2)?.Count == 10 && !UI.clicked && !UI.rclicked, $"{how}: a window opened with a click, the pointer where a slot comes up: nothing is taken out of it");
                // ---- dragged out with the button held, and let go
                UI.MouseFrame(sx, sy, true); bool up = UI.cursor?.Count == 10 && Slot(2) == null; UI.MouseFrame(700, 300, true); UI.MouseFrame(Far, Low, true); bool yet = Lying().Count == 0; UI.MouseFrame(Far, Low, false); var l = Lying(); Check(up && yet && UI.cursor == null && l.SequenceEqual(new[] { 10 }), $"{how}: a stack dragged beside the window lies on the ground once the button is let go ({string.Join(", ", l)})");
                // half of it with the right button
                Fresh(10); UI.MouseFrame(sx, sy, false, true); UI.MouseFrame(Far, Low, false, true); UI.MouseFrame(Far, Low, false, false); l = Lying(); Check(l.SequenceEqual(new[] { 5 }) && Slot(2)?.Count == 5 && UI.cursor == null, $"{how}: with the right button half of it ({string.Join(", ", l)})");
                // ---- picked up with a click, then clicks beside the window: right one, left all
                Fresh(10); UI.MouseFrame(sx, sy, true); UI.MouseFrame(sx, sy, false); UI.MouseFrame(Far, Low, false); bool keeps = UI.cursor?.Count == 10 && Lying().Count == 0; UI.MouseFrame(Far, Low, false, true); UI.MouseFrame(Far, Low, false); bool one = UI.cursor?.Count == 9 && Lying().SequenceEqual(new[] { 1 }); UI.MouseFrame(Far, Low, true); UI.MouseFrame(Far, Low, false); Check(keeps && one && UI.cursor == null && Lying().Sum() == 10, $"{how}: a stack on the mouse: only a click beside the window throws it, the right button one piece, the left one the rest");
                // ---- let go in the window, over the hotbar at the bottom, or back on a slot: nothing falls
                Fresh(10); UI.MouseFrame(sx, sy, true); UI.MouseFrame(sx, sy - 9, false); bool inside = UI.cursor?.Count == 10; UI.MouseFrame(sx, sy, true); UI.MouseFrame(sx, sy, false); bool back = UI.cursor == null && Slot(2)?.Count == 10; UI.MouseFrame(sx, sy, true); UI.MouseFrame(640, 700, true); UI.MouseFrame(640, 700, false); Check(inside && back && UI.cursor?.Count == 10 && Lying().Count == 0, $"{how}: let go over the window or the hotbar it stays on the mouse"); UI.CloseScreen(); Check(UI.cursor == null && PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(s => s != null).Sum(s => s.Count) == 10, $"{how}: and goes back into the pockets when the window closes");
            }
            // ---- a tool keeps its wear
            GameMode.Begin(true); Fresh(1); var pick = new ItemStack(GameAssets.ItemReg.Id("iron_pickaxe"), 1); PlayerInventory.Hotbar[2] = pick; ItemState.Use(pick, 7); uint state = pick.State; var (px, py) = UI.SlotAt("hotbar", 2); UI.MouseFrame(px, py, true); UI.MouseFrame(Far, Low, true); UI.MouseFrame(Far, Low, false); var fell = Entities.All.LastOrDefault(e => e.Item?.Item == pick.Item); Check(state != 0 && fell?.Item.State == state, "a worn pickaxe thrown out of the window is as worn on the ground"); UI.CloseScreen();
            // ---- the view and the pointer share a mouse
            double T = 1000; MouseLook.Take(400, 300, T); MouseLook.Frame(); var a = MouseLook.To(900, 40, T + 5); var b = MouseLook.To(640, 360, T + 6); MouseLook.Frame(); var c = MouseLook.To(645, 362, T + 30); var d = MouseLook.To(655, 359, T + 80); Check(a == (0, 0) && b == (0, 0) && c == (0, 0) && d == (10, -3), $"a window closed with the mouse moving: its way to the middle turns nothing, and then each move counts from where it is ({d.dx}, {d.dy})");
            MouseLook.Take(400, 300, T); MouseLook.Frame(); MouseLook.Frame(); var e1 = MouseLook.To(402, 300, T + 5000); Check(e1 == (2, 0), "a mouse left alone after closing a window turns the view by its own move only, not by what it did in the window"); MouseLook.Take(0, 0, T); MouseLook.Frame(); Check(MouseLook.To(300, 0, T + 400) == (0, 0), "a long frame after closing: still nothing turns");
        }
        finally { UI.CloseScreen(); UI.down = UI.rdown = UI.clicked = UI.rclicked = false; (C.x, C.y, C.z, C.f) = cam; GameMode.Begin(modeWas); PlayerInventory.Init(); Entities.Clear(); }
    }
}
