namespace CubePlanet;

/// <summary>
/// --stationcheck prefix (a bench with --world of a --demostation world and --benchplayer): a scripted look around the station in a window,
/// a picture (prefix_N.png) and the HUD in the console at each step: the beds, the cable main and its HUD line, the regulator valve, a hull
/// wall (no planet glow through it), the planet through the cupola window, a block broken (its item floats along), the free camera (V)
/// backed off 3 m (it must stay put in the station), and back as the player.
/// </summary>
public static class StationCheck
{
    static int shot = -1; static double next; static Vessel v; static V3 lookAt; static bool looking; static V3 camL0;

    static void Look(V3 local)
    {
        if (v == null) return;
        V3 eye = new(C.x, C.y, C.z), f = M.Nrm(v.ToWorld(local) - eye), up = v.Ey;
        if (Math.Abs(M.Dot(f, up)) > .98) up = v.Ez;
        C.f = f; C.u = M.Nrm(up - f * M.Dot(up, f));
    }
    static void Shot(string what)
    {
        shot++; Gpu.ShotPath = $"{Program.StationCheck}_{shot}.png";
        string hud = Hud.HudText(); int i = hud.IndexOf("\nABOARD", StringComparison.Ordinal);
        Console.WriteLine($"STATIONCHECK {shot}: {what} | aboard {PlayerPhysics.P.ride != null}, free camera {!PlayerPhysics.P.on}{(i >= 0 ? " | " + hud[(i + 1)..].Replace("\n", " | ") : "")}");
    }
    static void Stand(double x, double y, double z) { PlayerPhysics.P.lp = new V3(x, y, z); PlayerPhysics.P.lv = new V3(); }

    public static void Step(double el)
    {
        var P = PlayerPhysics.P;
        v ??= P.ride; if (v == null) { if (el > 6 && shot < 0) { shot = 0; Console.WriteLine($"STATIONCHECK not aboard a vessel after 6 s (space {P.space})"); } return; }
        if (looking && P.on) Look(lookAt);
        if (Gpu.ShotPath != null || el < next) return;
        switch (shot)
        {
            case -1: Stand(.5, -2, 9.5); lookAt = new V3(-1.5, -1.6, 6); looking = true; next = el + 1.5; shot = -2; return; // settle, then the first picture
            case -2: shot = -1; Shot("the beds (two cells each)"); next = el + 1.5; lookAt = new V3(2.5, 2.5, 8.5); return;
            case 0: Shot("the copper main on the ceiling (joined to its neighbours; its HUD line)"); next = el + 1.5; Stand(.5, -2, 23.5); lookAt = new V3(3.2, -1.5, 26.5); return;
            case 1: Shot("the regulator valve (its HUD line)"); next = el + 1.5; Stand(.5, -2, 10.5); lookAt = new V3(-3, .5, 10.5); return;
            case 2: Shot("a hull wall toward the planet's limb (no glow through it)"); next = el + 1.5; lookAt = new V3(.2, -3.5, 10.5); return;
            case 3: Shot("down through the cupola window"); next = el + 1.5; lookAt = new V3(2.5, 2.5, 13.5); return;
            case 4:
                VesselEditing.Break(v, 2, 2, 13); Console.WriteLine($"STATIONCHECK broke the cable at 2,2,13: {Entities.All.Count(e => e.Ride == v)} item(s) aboard");
                lookAt = new V3(2, 1.5, 13.5); Shot("a cable just broken: its item"); next = el + 4; return;
            case 5:
                var it = Entities.All.FirstOrDefault(e => e.Ride == v && e.Item != null);
                Shot($"4 s later: the item {(it == null ? "GONE" : $"aboard at {it.LPos.X:0.00}, {it.LPos.Y:0.00}, {it.LPos.Z:0.00}")}"); next = el + 1.5; return;
            case 6:
                looking = false; PlayerPhysics.SetMode(false); Camera.CamMove(-3, 0, 0, false); next = el + .5; shot = 60; return;
            case 60: camL0 = v.ToLocal(new V3(C.x, C.y, C.z)); shot = 6; Shot("free camera, backed off 3 m"); next = el + 4; return;
            case 7:
                double moved = (v.ToLocal(new V3(C.x, C.y, C.z)) - camL0).Len;
                Shot($"free camera 4 s later: moved {moved:0.000} m in the station"); next = el + 1.5; return;
            case 8: PlayerPhysics.SetMode(true); next = el + 1; shot = 80; return;
            case 80: shot = 8; Shot("back as the player"); next = 1e9; return;
        }
    }
}
