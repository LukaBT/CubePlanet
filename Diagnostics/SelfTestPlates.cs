namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Plates go where one points (Sheets), by clicks as a player makes them: on the ground, on a vessel and round a ring; never looked through; a closed room of nothing but clicks.</summary>
    static void PlateTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int plate = Id("steel_plate"), stone = Id("stone"); bool wasOn = P.on, drops = Entities.DropsOn; int sel = PlayerInventory.Selected; var hotWas = PlayerInventory.Hotbar[sel]; var cam = (C.x, C.y, C.z, C.f);
        string[] sides = { "east", "west", "up", "down", "south", "north" }; string SideOf(BlockPos p) { if (p.Id != plate) return DEFS[p.Id]?.Name ?? "nothing"; var f = DEFS[plate].State.Find("facing"); return f.Values[f.Index((uint)p.State)]; }
        try
        {
            P.on = false; Entities.DropsOn = false; PlayerInventory.Hotbar[sel] = new ItemStack(GameAssets.ItemReg.Id("steel_plate"), 64);
            // a point in a cell (its own 0..1) in the world; a click from one at another
            V3 In(BlockPos p, double x, double y, double z) { var (a, b, c) = p.Axes(); return p.Center + a * (x - .5) + b * (y - .5) + c * (z - .5); }
            void Click(V3 eye, V3 at, bool sneak = false) { (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.f = M.Nrm(at - eye); BlockEditing.Edit(false, true, sneak, true); }
            LandOf("earth", 20);
            foreach (bool ship in new[] { false, true })
            {
                Vessels.Clear(); string w = ship ? "aboard" : "on the ground"; Vessel v = null; BlockPos At(int x, int y, int z) => ship ? v.At(x, y, z) : OnLand(x, y + 8, z); void Put(int x, int y, int z, int id) { if (ship) v.Set(x, y, z, id); else At(x, y, z).Set(id); }
                if (ship) { V3 o = OnLand(0, 60, 0).Center, up = M.Nrm(o), ex = M.Nrm(M.Cross(up, new V3(.3, .9, .1))); v = new Vessel { Name = "Plates", Asleep = true, Ex = ex, Ey = up, Ez = M.Cross(ex, up), Pos = o }; v.Set(0, 0, 0, stone); Vessels.Add(v); } else Put(0, 0, 0, stone);
                // a block's top: its middle, and near each edge; sneaking: flat there too
                var bad = new List<string>(); foreach (var (fx, fz, sneak, want) in new[] { (.5, .5, false, "down"), (.9, .5, false, "east"), (.1, .5, false, "west"), (.5, .9, false, "south"), (.5, .1, false, "north"), (.9, .5, true, "down") })
                    foreach (var (ex, ez) in new[] { (.5, .5), (3.0, .4), (-2.0, 2.5) }) { Click(In(At(0, 0, 0), ex, 4, ez), In(At(0, 0, 0), fx, 1, fz), sneak); string got = SideOf(At(0, 1, 0)); if (got != want) bad.Add($"at {fx},{fz} from {ex},{ez}: {got}, not {want}"); if (ship) v.Set(0, 1, 0, 0); else At(0, 1, 0).Set(0); }
                Click(In(At(0, 0, 0), 4, 2.5, .5), In(At(0, 0, 0), 1, .5, .5)); if (SideOf(At(1, 0, 0)) != "west") bad.Add($"its side, looked down on: {SideOf(At(1, 0, 0))}, not against it"); Put(1, 0, 0, 0);
                Check(bad.Count == 0, $"{w}, a plate goes where one points: flat on a face's middle, standing along the edge near which one points, whatever way one looks{(bad.Count > 0 ? ": " + string.Join("; ", bad.Take(6)) : "")}");
                // looked at straight on from anywhere: never through it
                Click(In(At(0, 0, 0), .5, 4, .5), In(At(0, 0, 0), .5, 1, .5)); int through = 0; for (int i = 0; i < 400; i++) { V3 eye = In(At(0, 1, 0), .5, 2 + i * .0171, .5); (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.f = M.Nrm(In(At(0, 1, 0), .5, 0, .5) - eye); if (ship ? Vessels.Raycast(eye, C.f, 10) is not { } h || h.Id != plate : BlockEditing.Raycast(10) is not { } t || t.id != plate) through++; }
                Check(through == 0, $"{w}, a plate looked at straight on from 400 distances is hit every time ({through} times through it)");
                // a room of clicks: the floor's plate (0, 1, 0), walls up along its edges, the roof from a wall's upper edge, over the room from there
                V3 inside = In(At(0, 1, 0), .5, 1.4, .5); var room = new List<string>();
                foreach (var (fx, fz, x, z, want) in new[] { (.92, .5, 1, 0, "west"), (.08, .5, -1, 0, "east"), (.5, .92, 0, 1, "north"), (.5, .08, 0, -1, "south") }) { Click(inside, In(At(0, 1, 0), fx, .125, fz), true); if (SideOf(At(x, 1, z)) != want) room.Add($"the wall at {x},{z}: {SideOf(At(x, 1, z))}, not {want}"); }
                Click(In(At(0, 1, 0), .2, .6, .5), In(At(1, 1, 0), .125, .9, .5), true); if (SideOf(At(1, 2, 0)) != "down") room.Add($"the roof's edge: {SideOf(At(1, 2, 0))}");
                Click(In(At(1, 2, 0), .6, 3, .5), In(At(1, 2, 0), .1, .125, .5)); if (SideOf(At(0, 2, 0)) != "down") room.Add($"the roof: {SideOf(At(0, 2, 0))}");
                var fl = GasRooms.Flood(At(0, 1, 0)); Check(room.Count == 0 && fl.State == 0 && fl.List.Count == 1, $"{w}, six clicks make a closed room of plates round one cell ({(fl.State == 0 ? "closed" : "open")}, {fl.List.Count} cell){(room.Count > 0 ? ": " + string.Join("; ", room) : "")}");
                // floors and walls grow in line, edge to edge, also from the rim; where that is taken the plate goes flat over it
                var line = new List<string>(); for (int i = 2; i <= 5; i++) { Click(In(At(i - 1, 2, 0), .3, 2.5, .4), In(At(i - 1, 2, 0), .95, .125, .5)); if (SideOf(At(i, 2, 0)) != "down") line.Add($"plate {i}: {SideOf(At(i, 2, 0))}"); }
                Click(In(At(5, 2, 0), 3, .03, .5), In(At(5, 2, 0), 1, .03, .5)); if (SideOf(At(6, 2, 0)) != "down") line.Add($"from its rim: {SideOf(At(6, 2, 0))}"); Click(In(At(3, 2, 0), .5, 3, .5), In(At(3, 2, 0), .9, .125, .5)); if (SideOf(At(3, 3, 0)) != "down") line.Add($"over it: {SideOf(At(3, 3, 0))}");
                Click(In(At(1, 1, 0), 3, .8, .5), In(At(1, 1, 0), .125, .5, .95)); if (SideOf(At(1, 1, 1)) != "west") line.Add($"a wall longer: {SideOf(At(1, 1, 1))}");
                Check(line.Count == 0, $"{w}, a floor and a wall grow in line by their edges{(line.Count > 0 ? ": " + string.Join("; ", line) : "")}");
                // the outline is where it goes
                { V3 eye = In(At(6, 2, 0), .3, 2.5, .4); (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.f = M.Nrm(In(At(6, 2, 0), .95, .125, .5) - eye); Sheets.Sneaking = false; bool shown = Sheets.Aimed(out var spot, out int held); var co = shown ? Sheets.Corners(spot, Sheets.Thick(held)) : new V3[8]; V3 mid = default; foreach (var c in co) mid += c * .125; double off = (mid - In(At(7, 2, 0), .5, Sheets.Thick(plate) / 2, .5)).Len; Check(shown && held == plate && off < .02, $"{w}, the outline of a plate in the hand lies where the click puts it ({off * 100:0.0} cm off)"); }
                if (!ship) for (int x = -3; x <= 8; x++) for (int y = 0; y <= 5; y++) for (int z = -3; z <= 3; z++) Put(x, y, z, 0);
            }
            // round a ring station's floor: a plate broken out goes back in line from its neighbour's edge
            { Vessels.Clear(); var hv = DemoWorld.BuildRing(60, 11); V3 o = OnLand(0, 400, 0).Center; hv.Ey = M.Nrm(o); hv.Ex = M.Nrm(M.Cross(hv.Ey, new V3(.3, .9, .1))); hv.Ez = M.Cross(hv.Ex, hv.Ey); hv.Pos = o; Vessels.Add(hv); var hr = hv.Ring; int z = hr.W / 2, n = 0, held = 0; PlayerInventory.Hotbar[sel] = new ItemStack(GameAssets.ItemReg.Id("aluminium_plate"), 64); int alu = Id("aluminium_plate"); var wrong = new List<string>();
              foreach (int x0 in new[] { 0, 40, 130, 251, hr.N - 2 })
              { int x = Vessel.RX + x0, nx = hv.Wrap(x + 1); if (hv.Get(x, 0, z) != alu || hv.Get(nx, 0, z) != alu) continue; n++; int was = hv.StateAt(nx, 0, z); hv.Set(nx, 0, z, 0); Click(hv.ToWorld(hv.Point(x + .4, 2.4, z + .5)), hv.ToWorld(hv.Point(x + .93, .5, z + .5))); if (hv.Get(nx, 0, z) == alu && hv.StateAt(nx, 0, z) == was) held++; else wrong.Add($"{x0}: {DEFS[hv.Get(nx, 0, z)]?.Name ?? "nothing"} {hv.StateAt(nx, 0, z)}, was {was}"); hv.Set(nx, 0, z, alu, was); }
              Check(n >= 3 && held == n, $"round a ring's floor {held} of {n} plates go back in line{(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}"); }
        }
        finally { P.on = wasOn; Entities.DropsOn = drops; PlayerInventory.Hotbar[sel] = hotWas; (C.x, C.y, C.z, C.f) = cam; Vessels.Clear(); HomeAgain(); }
    }
}
