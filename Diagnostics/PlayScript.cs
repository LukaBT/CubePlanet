using OpenTK.Windowing.GraphicsLibraryFramework;

namespace CubePlanet;

/// <summary>
/// Benches: CP_PLAY plays a world as a player would, in the game loop: "time:action[=arg];..." (seconds from the bench's start), each
/// done once its time has come:
/// <list type="bullet">
/// <item>key=F: a key pressed (as typed: Space twice within 0.3 s toggles flying, F leaves a seat, R the tail hook, P the landing autopilot)</item>
/// <item>hold=W / free=W: a key held down, or let go (W A S D Space LeftShift LeftControl: walking, jumping, flying; in a seat any of its keys)</item>
/// <item>stick=pitch,roll,yaw: the seat's stick held there (-1..1), as the arrow-less keys would; stick=off lets go</item>
/// <item>turn=yaw,pitch: the view turned (degrees)</item>
/// <item>pic=name: a picture, CP_PLAYSHOT_name.png (CP_PLAYSHOT: the path's start), and a line of what is happening</item>
/// <item>set=Name,throttle: a vessel's throttle (someone at its helm); sit=Name: into a vessel's seat</item>
/// <item>blast=kg,ahead,right,up: an explosion there from the eyes (m); blow=Vessel,kg,x,y,z: one at a vessel's local point; report: what the last explosion did</item>
/// <item>goto=block,m: the player so far before the nearest charge (or chest) of that kind, looking at it; slot=n: the hotbar's; use: a right click</item>
/// <item>shoot=block,n,m/s,ahead: a cube of n blocks a side thrown the way the eyes look; look=Vessel,x,y,z: at a place on it; impact: what the last fast one did</item>
/// <item>at=lat,lon,height,heading,pitch: flying over that place; eye=x,y,z,tx,ty,tz: the eyes at a place of the world, looking at another</item>
/// <item>see=Name,up,height,sun: where that planet or moon (or sun) stands so many degrees up and the sun so many, looking at it; day=n; sun=degrees round</item>
/// <item>mouse=x,y,1: the pointer there, its button held (2: the right one, 0: none); grip=n,pull,1: on grip n of the burn picked on the map (0: the burn itself), its button held, pulled so far; way=share: on that share of the ship's way on the map</item>
/// <item>moon=Name: the ship's autopilot flies to that moon (empty: back to the planet); warp=level; fc=page, press=button: the flight computer; face=Name: the eyes on that body</item>
/// <item>map=universe | near | system | a star's number | Body[,radii off] | off: the universe map</item>
/// <item>log: that line alone; quit: the bench ends</item>
/// </list>
/// Each second a PLAY line: the player (aboard what, flying, height over it) and the vessel being flown.
/// </summary>
public static class PlayScript
{
    static readonly List<(double t, string a, string arg)> steps = Parse(Environment.GetEnvironmentVariable("CP_PLAY"));
    static int next; static double lastLog = -1, lastEl;
    static readonly HashSet<Keys> held = new();
    static (double p, double r, double y)? stick;
    public static bool Active => steps.Count > 0;
    public static bool Quit, Pressing, Digs; static (double x, double y, bool held, bool right)? mouse; static bool was, wasR;
    /// <summary>The script's pointer instead of the real one.</summary>
    public static void Pointer() { if (mouse is not { } m) return; UI.mx = m.x; UI.my = m.y; UI.down = m.held; UI.rdown = m.right; if (m.held && !was) UI.clicked = true; was = m.held; if (m.right && !wasR) UI.rclicked = true; wasR = m.right; }

    static List<(double, string, string)> Parse(string s)
    {
        var l = new List<(double, string, string)>(); if (string.IsNullOrWhiteSpace(s)) return l;
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var ta = part.Split(':', 2); if (ta.Length < 2 || !double.TryParse(ta[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t)) continue;
            var aa = ta[1].Split('=', 2); l.Add((t, aa[0].Trim(), aa.Length > 1 ? aa[1].Trim() : ""));
        }
        return l.OrderBy(x => x.Item1).ToList();
    }
    static double[] Nums(string a) => a.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    /// <summary>One frame at el s: the steps due now (press: a key typed into the game).</summary>
    public static void Step(double el, Action<Keys> press)
    {
        PlayStructures.Step(); double gap = (el - lastEl) * 1000; lastEl = el; if (gap > 60 && el > 4) Console.WriteLine($"PLAY {el,5:0.0}s a frame of {gap:0} ms ({Explosions.Count} explosions, the last {Explosions.Last.Kg:0} kg: rays {Explosions.Last.RayMs:0}, breaking {Explosions.Last.BreakMs:0} ms; {Vessels.All.Count} vessels)");
        while (next < steps.Count && steps[next].t <= el && Gpu.ShotPath == null)
        {
            var (t, a, arg) = steps[next++];
            switch (a)
            {
                case "key": Pressing = true; try { press(Enum.Parse<Keys>(arg)); } finally { Pressing = false; } Say(el, $"pressed {arg}"); break;
                case "hold": held.Add(Enum.Parse<Keys>(arg)); Say(el, $"holding {arg}"); break;
                case "free": held.Remove(Enum.Parse<Keys>(arg)); Say(el, $"let go of {arg}"); break;
                case "stick": if (arg == "off") stick = null; else { var n = Nums(arg); stick = (n[0], n[1], n[2]); } Say(el, $"stick {arg}"); break;
                case "turn": { var n = Nums(arg); Camera.Turn(n[0] * Math.PI / 180, n[1] * Math.PI / 180); break; }
                case "pic": Gpu.ShotPath = (Environment.GetEnvironmentVariable("CP_PLAYSHOT") ?? "play") + "_" + arg + ".png"; Say(el, "picture " + arg); break;
                case "moon": { var m = Travel.Moons.FirstOrDefault(q => q.Def.Name == arg); string why = "no pilot"; bool ok = Pilot.Seated && MoonPilot.Start(Pilot.V, m, MoonPilot.Usual(m?.Def ?? World.Planet.Round.Planet), out why); MoonPilot.Loud = true; Say(el, $"to {(arg.Length > 0 ? arg : "the planet")}: {ok} {why}"); break; }
                case "warp": while (TimeWarp.Level < int.Parse(arg)) TimeWarp.Faster(); while (TimeWarp.Level > int.Parse(arg)) TimeWarp.Slower(); break;
                case "fc": if (arg == "off") UI.CloseFlightComputer(); else { if (!UI.fcOpen) UI.ToggleFlightComputer(); UI.FcGo(int.Parse(arg)); } break;
                case "map": if (arg == "off") { if (UI.mapOpen) UI.ToggleMap(); } else if (arg.Length == 0) { if (!UI.mapOpen) UI.ToggleMap(); } else UI.MapShow(arg); break;
                case "press": UI.FcPress = arg; break;
                case "sounds": Say(el, $"SOUNDS {Sounds.Say()} | loudspeakers {SoundOut.Works} | going {Sounds.Going}, under way {Sounds.Under}, voices {Mixer.Voices}, peak {Mixer.Peak:0.00}, frame {Sounds.Ms:0.000} ms (most {Sounds.Worst:0.00}), mix {Mixer.Ms:0.000} ms | at work: {Sounds.Machines.Say()} | ears: Z {Hearing.Z:0.000}, c {Hearing.Speed:0}, open {Hearing.Open:0.00}, roof {Hearing.Roof:0}, {(Hearing.Indoors ? "indoors" : "outside")}{(Hearing.Ship != null ? " aboard " + Hearing.Ship.Name : "")}{(Hearing.Touch ? ", touching" : "")} | {string.Join(", ", Sounds.Log.TakeLast(6).Select(q => $"{q.name} {q.db:0} dB {q.cut:0} Hz at {q.at:0.0}"))}"); Mixer.Peak = 0; Sounds.Worst = 0; break;
                case "tape": if (arg.Length > 0) SoundOut.Record(arg); else SoundOut.Finish(); break; // (what is heard from here on, into a .wav; tape=: the end of it)
                case "fps": Say(el, $"FPS {Hud.fps:0}, map tiles painted {GroundTiles.Painted}, waiting {GroundTiles.Waiting}"); break;
                case "nose": if (Pilot.V is { } nv) { V3 nu = M.Nrm(nv.ToWorld(nv.CoM)), ne = M.Nrm(M.Cross(new V3(0, 1, 0), nu)), nf = -nv.Ez; Say(el, $"heading {(Math.Atan2(M.Dot(nf, ne), M.Dot(nf, M.Cross(nu, ne))) * 180 / Math.PI + 360) % 360:0}, {nv.Vel.Len:0.0} m/s, leaning {Math.Acos(Math.Clamp(M.Dot(nv.Ey, nu), -1, 1)) * 57.3:0}"); } break; // (which way the vessel one sits in points)
                case "wheel": UI.scroll = -Nums(arg)[0]; break;
                case "inv": if (arg == "off") UI.CloseScreen(); else UI.OpenInventory(); break;
                case "type": foreach (char c in arg) UI.FcChar(c); UI.FcCommit(true); break;
                case "plan": { var pm = Travel.Moons.FirstOrDefault(q => q.Def.Name == arg); var pv = Pilot.V; if (pv == null || pm == null) break; var pw = MoonPilot.Look(pv, pm, MoonPilot.Usual(pm.Def), 1e5).Way; if (pw == null) { Say(el, "no way to " + arg); break; } var pb = BurnPlan.Add(pv, pw.T); BurnPlan.Set(pb, BurnPlan.Legs(pv)[^1], Turning.OfStars(pw.V1)); BurnPlan.Changed(pv, pb); Say(el, $"a burn to {arg} planned: {pb.Dv:0.0} m/s in {pb.In:0} s"); break; }
                case "push": { var n = Nums(arg); if (Pilot.V is { } pv2) { V3 c2 = pv2.ToWorld(pv2.CoM), s2 = Turning.Seen(pv2), u2 = M.Nrm(c2); pv2.Vel = Turning.Against(c2, s2 * n[0] + u2 * n[1]); pv2.Rail = null; pv2.Asleep = false; } break; } // (push=times its speed,m/s up)
                case "cabin":
                    {   // cabin=n,door,top,x,y,z: the n-th cabin near (nearest first), its hatches open (1) or shut (0), looked at from there (its own axes: the side hatch toward -z, m from the middle of its floor)
                        var n = Nums(arg); V3 me = new(C.x, C.y, C.z); var l = new List<BlockPos>(); foreach (var v in Vessels.All) foreach (var q in v.Cells()) if (Cabin.Of(q.id) != null && v.Entity(q.x, q.y, q.z) != null) l.Add(v.At(q.x, q.y, q.z));
                        if (l.Count <= n[0]) { Say(el, $"only {l.Count} cabins"); break; } var p = l.OrderBy(q => (q.Center - me).Len).ElementAt((int)n[0]); var ce = BlockStates.EntityOrNew(p, p.Id); CabinBehavior.Set(ce, Cabin.DoorField, n[1] > 0); CabinBehavior.Set(ce, Cabin.TopField, n[2] > 0);
                        var (ax, ay, az) = p.Axes(); var turn = Cabin.Turner(DEFS[p.Id], p.State); V3 W(V3 q) { q = turn(q) - new V3(.5, .5, .5); return p.Center + ax * q.X + ay * q.Y + az * q.Z; } V3 eye = W(new V3(.5 + n[3], n[4], .5 + n[5])), mid = W(new V3(.5, 1.7, .5)); PlayerPhysics.P.on = false; (C.x, C.y, C.z) = (eye.X, eye.Y, eye.Z); C.u = M.Nrm(W(new V3(.5, 1, .5)) - W(new V3(.5, 0, .5))); C.f = M.Nrm(mid - eye); Camera.CamUpdate(0); Say(el, $"{DEFS[p.Id].Name}, side hatch {n[1]}, top {n[2]}"); break;
                    }
                case "target": Pointing.Aim(Vessels.All.FirstOrDefault(o => o.Name == arg), null); break;
                case "mouse": { var n = Nums(arg); mouse = (n[0], n[1], n.Length > 2 && n[2] == 1, n.Length > 2 && n[2] == 2); break; }
                case "grip": { var n = Nums(arg); if (UI.MapGrip((int)n[0], n[1]) is { } g) mouse = (g.x, g.y, n.Length > 2 && n[2] > 0, false); Say(el, $"grip {arg}: {mouse}"); break; }
                case "way": { if (UI.MapWayAt(Nums(arg)[0]) is { } g) mouse = (g.x, g.y, false, false); Say(el, $"way {arg}: {mouse}"); break; }
                case "face": { var b = Orrery.Bodies.FirstOrDefault(q => q.Def.Name == arg); V3 d = arg == "middle" ? Orrery.FromStars(Galaxy.Middle) : arg == "down" ? M.Nrm(new V3(C.x, C.y, C.z)) * -1 : b?.Dir ?? Sky.SUN; C.f = d; C.u = M.Nrm(M.Cross(M.Cross(d, new V3(0, 1, 0)), d)); Say(el, $"facing {arg}{(b == null ? "" : $", {b.Km / World.Planet.Scale:0} km off")}"); break; }
                case "tostar": { var w = World.Planet.Round?.Planet ?? World.Planet; int uni = (w.At ?? Universe.RealPlace(w.Name))?.Universe ?? 1; if (Universe.StarNumber(arg, out long sn)) Travel.Want(PlanetDef.OfStar(new PlanetDef { Star = Universe.StarOf(uni, sn) }, new(uni, sn, 0)), false); Say(el, $"to star {arg} of universe {uni}: {Universe.StarOf(uni, sn).What}"); break; }
                case "facesky": { var kv = arg.Split(','); if (kv.Length > 1) Sky.SetHour(double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture)); Orrery.Step(new V3(C.x, C.y, C.z)); V3 up = M.Nrm(new V3(C.x, C.y, C.z)), to = kv[0] == "sun" ? Sky.SUN : (kv[0] == "host" ? Orrery.Bodies.FirstOrDefault(b => b.Host) : Orrery.Bodies.FirstOrDefault(b => b.Def.Name == kv[0]))?.Dir ?? Sky.SUN; double high = M.Dot(to, up); V3 flat = M.Nrm(to - up * high); C.f = M.Nrm(flat + up * Math.Clamp(high * .75, -.1, .9)); Say(el, $"facing {kv[0]}, {Math.Asin(high) * 180 / Math.PI:0} degrees up"); break; } // (the sun, the planet of a moon, or a body by its name; at an hour)
                case "sun2": { double far = Nums(arg)[0]; V3 v = M.Nrm(new V3(C.x, C.y, C.z)) * (World.R * far); (C.x, C.y, C.z) = (v.X, v.Y, v.Z); C.f = M.Nrm(v) * -1; C.u = M.Nrm(new V3(0, 1, 0) - C.f * C.f.Y); Say(el, $"{far} radii from {World.Planet.Name}"); break; } // (the free camera so many of the star's radii from it, the same way out)
                case "sea": { V3 u = PlanetTerrain.Vents.Length > 0 ? PlanetTerrain.Vents[0] : M.Nrm(new V3(C.x, C.y, C.z)); double ice = PlanetTerrain.IceOver(u, out _, out double to, out double floor); double at = Nums(arg)[0] >= 0 ? to - Nums(arg)[0] : floor - Nums(arg)[0]; V3 e = u * (World.R + at), side = M.Nrm(M.Cross(u, new V3(.3, 1, .2))); (C.x, C.y, C.z) = (e.X, e.Y, e.Z); C.u = u; C.f = M.Nrm(side + u * (Nums(arg)[0] >= 0 ? .5 : -.4)); Say(el, $"{at:0} m, in the sea under {ice:0} m of ice (its floor {floor:0})"); break; } // (so far under its ice, or less than 0: over its floor)
                case "year": Sky.SetYearDay((int)Nums(arg)[0]); Orrery.Step(new V3(C.x, C.y, C.z)); Say(el, $"day {Sky.YearDay()} of the year, {Climate.SeasonName(new V3(C.x, C.y, C.z) / Math.Sqrt(C.x * C.x + C.y * C.y + C.z * C.z))}, {Sky.LocalHour():0.00} h"); break;
                case "empty": Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main); break; // (nothing in the pockets)
                case "guide": if (arg == "off") UI.CloseGuide(); else { UI.OpenGuide(GameAssets.ItemReg.Has(arg) ? GameAssets.ItemReg.Id(arg) : 0); } Say(el, "guide " + arg); break;
                case "structure": Say(el, PlayStructures.Do(arg)); break; // (saved structures, builders, burning leaks: PlayStructures)
                case "settings": UI.settingsOpen = arg != "off"; break;
                case "day": Sky.Day = Nums(arg)[0]; Sky.SunVec(); Orrery.Step(new V3(C.x, C.y, C.z)); Say(el, $"day {arg}"); break;
                case "sun": Sky.SetSun(Nums(arg)[0] * Math.PI / 180); Orrery.Step(new V3(C.x, C.y, C.z)); Say(el, $"sun at {arg}"); break; // (90: over longitude 0)
                case "comet":
                    {   // comet=Name: on to the day in the next 150 years when its tail is longest in this sky, well off the sun
                        var cb = Orrery.Bodies.FirstOrDefault(q => q.Def.Name == arg); if (cb == null) { Say(el, "no comet " + arg); break; } double most = 0, on = Sky.Day; V3 eye0 = new(C.x, C.y, C.z); for (double day = Sky.Day; day < 55000; day += 3) { Sky.Day = day; Orrery.Step(eye0); double wide = Orrery.TailKm(cb.Def, cb.Au) / cb.Km * Geysers.Near(cb.Au, cb.Def) * M.Cross(cb.Light, cb.Dir).Len * (M.Dot(cb.Dir, Sky.SUN) < .7 ? 1 : 0); if (wide > most) { most = wide; on = day; } }
                        Sky.Day = on; Sky.SunVec(); Orrery.Step(eye0); Say(el, $"day {on:0}: {arg} {cb.Au:0.00} AU from its star, {cb.Km / 149.598e6:0.00} from here, its tail {Orrery.TailKm(cb.Def, cb.Au) / 149.598e6:0.00} AU"); break;
                    }
                case "geyser":
                    {   // geyser=m off,m up: beside one the sun shines on, just as it blows; it looks at it
                        var n = Nums(arg); if (PlanetTerrain.Vents.Length == 0) { Say(el, "no geysers here"); break; } var (i, _) = PlanetTerrain.Vents.Select((u, i) => (i, sun: M.Dot(u, Sky.SUN))).OrderBy(q => Math.Abs(q.sun - .5)).First(); double when = Geysers.Clock; for (int k = 0; k < 4000 && !(Geysers.Blow(i, when) > .5 && Geysers.Blow(i, when - 14) > .5 && Geysers.Blow(i, when + 12) > .5); k++) when += .5; Geysers.Clock = when;
                        V3 v = Geysers.At(i), up0 = M.Nrm(v), side = M.Nrm(M.Cross(up0, Sky.SUN)), u0 = M.Nrm(v + side * n[0]); TerrainGen.Terrain(u0.X, u0.Y, u0.Z, 1); V3 at = u0 * (World.R + Math.Max(0, TerrainGen.gH) + n[1]); PlayerPhysics.P.on = false; C.x = at.X; C.y = at.Y; C.z = at.Z; C.u = M.Nrm(at); C.f = M.Nrm(v + up0 * (n.Length > 2 ? n[2] : 30) - at); Camera.CamUpdate(0); Orrery.Step(at); Say(el, $"at geyser {i} of {PlanetTerrain.Vents.Length}, blowing {Geysers.Blow(i, when):0.00}"); break;
                    }
                case "eva": { var ev = Pilot.V ?? P.ride ?? Vessels.All.FirstOrDefault(o => !o.Asleep); if (ev == null) break; if (Pilot.Seated) Pilot.Leave(); P.on = true; P.fly = false; P.ride = null; P.p = ev.BoundsCentre + ev.Ex * (ev.BoundsRadius + Nums(arg)[0]); PlayerPhysics.StartSpace(Vessels.PointVel(ev, P.p)); PlayerPhysics.SyncCam(); Say(el, $"outside {ev.Name}"); break; } // (eva=m: floating so far beside the ship)
                case "want": if (!UI.mapOpen) UI.ToggleMap(); UI.FcPress = arg.ToUpperInvariant(); break; // (a world of the panel's list)
                case "bodies":
                    {   // every body of the sky from here: how high and which way (degrees), how far from the sun, how bright (magnitude), how wide drawn
                        V3 up = M.Nrm(new V3(C.x, C.y, C.z)), east = M.Nrm(M.Cross(new V3(0, 1, 0), up)), north = M.Cross(up, east);
                        string Where(V3 d) { double alt = Math.Asin(Math.Clamp(M.Dot(d, up), -1, 1)) * 180 / Math.PI, az = (Math.Atan2(M.Dot(d, east), M.Dot(d, north)) * 180 / Math.PI + 360) % 360; return $"{alt,6:0.0} up, bearing {az,5:0}"; }
                        Say(el, $"sun: {Where(Sky.SUN)}");
                        foreach (var b in Orrery.Bodies.OrderBy(q => q.Magnitude)) Say(el, $"  {b.Def.Name,-12} {Where(b.Dir)}, {Math.Acos(Math.Clamp(M.Dot(b.Dir, Sky.SUN), -1, 1)) * 180 / Math.PI,5:0.0} deg from the sun, magnitude {b.Magnitude,5:0.0}, drawn {b.Shown * 360 / Math.PI * 60:0.0} arcmin, {b.Km / 1e6:0.0} million km");
                        break;
                    }
                case "see":
                    {   // see=Name,degrees up,m over the ground,the sun's height (degrees): where that body stands so high and the sun so high, on land, looking at it
                        var kv = arg.Split(','); double N(int i) => double.Parse(kv[i], System.Globalization.CultureInfo.InvariantCulture); var b = Orrery.Bodies.FirstOrDefault(q => q.Def.Name == kv[0]); V3 d = kv[0] == "sun" ? Sky.SUN : b?.Dir ?? Sky.SUN; double e = N(1) * Math.PI / 180, best = 1e9; V3 p = M.Nrm(M.Cross(d, Math.Abs(d.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))), at = d;
                        for (int i = 0; i < 720; i++) { V3 u = d * Math.Sin(e) + M.Rot(p, d, i * Math.PI / 360) * Math.Cos(e); TerrainGen.Terrain(u.X, u.Y, u.Z, 30); double off = Math.Abs(Math.Asin(M.Dot(u, Sky.SUN)) * 180 / Math.PI - N(3)) + (TerrainGen.gH < 2 ? 60 : 0); if (off < best) { best = off; at = u; } }
                        TerrainGen.Terrain(at.X, at.Y, at.Z, 1); at *= World.R + Math.Max(0, TerrainGen.gH) + N(2); PlayerPhysics.P.on = false; C.x = at.X; C.y = at.Y; C.z = at.Z; V3 up = M.Nrm(at); C.u = up; C.f = M.Nrm(d - up * (M.Dot(d, up) * .55)); Camera.CamUpdate(0); Orrery.Step(at);
                        Say(el, $"sees {kv[0]}: {(b == null ? "" : $"{b.Km:0} km off (life-size), {b.Angle * 360 / Math.PI:0.00} degrees wide, drawn {b.Shown * 360 / Math.PI:0.00}, {b.Phase * 100:0} % lit, magnitude {b.Magnitude:0.0}; ")}sun {Math.Asin(M.Dot(up, Sky.SUN)) * 180 / Math.PI:0} degrees up, covered {Orrery.Eclipse * 100:0} %"); break;
                    }
                case "set": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } sv) { sv.Throttle = double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture); sv.Asleep = false; } Say(el, $"{kv[0]}'s throttle at {kv[1]} (someone at its helm)"); break; }
                case "sit": { if (Vessels.All.FirstOrDefault(o => o.Name == arg) is { } sv && VesselPhysics.Get(sv).Pod is { } pod) { if (Pilot.Seated) Pilot.Leave(); Pilot.Sit(sv, pod.x, pod.y, pod.z); } Say(el, $"into {arg}'s seat"); break; }
                case "dump":
                    {   // dump=Vessel,block: each such block's state on that vessel (its entity's numbers, its network)
                        var kv = arg.Split(','); int bid = GameAssets.BlockReg.Id(kv[1]);
                        if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } dv)
                            foreach (var c in dv.Cells().Where(c => c.id == bid).Take(6))
                            {
                                var e = dv.Entity(c.x, c.y, c.z);
                                Console.WriteLine($"PLAY dump {kv[1]} ({c.x},{c.y},{c.z}): {(e == null ? "no entity" : string.Join(" ", e.Numbers.Select(n => $"{n.Key}={n.Value:0.###}")) + $" pos.V {e.Pos.V} net {EnergyNet.NetOf.ContainsKey(e.Pos.Key)}")}");
                            }
                        break;
                    }
                case "blast": { var n = Nums(arg); V3 f = C.f, u = C.u, c = new V3(C.x, C.y, C.z) + f * n[1] + C.rt * n[2] + u * n[3]; Explosions.Set(n[0], 0, c, what: "script"); Say(el, $"{n[0]} kg of TNT, {n[1]} m ahead"); break; }
                case "blow": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } bv) { double N(int i) => double.Parse(kv[i], System.Globalization.CultureInfo.InvariantCulture); Explosions.Set(N(1), 0, bv.ToWorld(new V3(N(2), N(3), N(4))), what: "script"); } Say(el, $"a charge on {arg}"); break; }
                case "shoot":
                    {   // shoot=block,n,m/s,ahead: a cube of n blocks a side from that far ahead of the eyes, that fast the way they look
                        var kv = arg.Split(','); int sid = GameAssets.BlockReg.Id(kv[0]), sn = int.Parse(kv[1]); V3 f = C.f, at = new V3(C.x, C.y, C.z) + f * Nums(kv[3])[0];
                        var sv = new Vessel { Name = "Shot", Asleep = false, Sas = false, Home = false, Ez = f * -1, Ex = C.rt, Ey = M.Cross(f * -1, C.rt) }; for (int x = 0; x < sn; x++) for (int y = 0; y < sn; y++) for (int z = 0; z < sn; z++) sv.Set(x, y, z, sid);
                        sv.Pos = at - sv.DirToWorld(new V3(sn, sn, sn) * .5); sv.Vel = f * Nums(kv[2])[0]; Vessels.Add(sv); Say(el, $"shot {arg}"); break;
                    }
                case "impact": { var r = FastImpacts.Last; Say(el, $"{FastImpacts.Count} impacts; the last {r.A} on {r.B} at {r.Speed:0} m/s: {r.BrokeA} and {r.BrokeB} blocks, {r.Kg:0.0} kg of TNT, {r.Through:0} kg through, {r.Fragments} fragments, {r.Ms:0.0} ms ({r.LineMs:0.0} the lines); {Vessels.All.Count} vessels"); break; }
                case "look": { if (Vessels.All.FirstOrDefault(o => o.Name == arg.Split(',')[0]) is { } lv) { var n = Nums(arg[(arg.IndexOf(',') + 1)..]); V3 eye = new(C.x, C.y, C.z); C.f = M.Nrm(lv.ToWorld(new V3(n[0], n[1], n[2])) - eye); } break; }
                case "report": { var r = Explosions.Last; Say(el, $"{Explosions.Count} explosions; the last {r.Kg:0} kg ({r.What}), fire {r.Fire:0} kg: {r.Ground} blocks of the ground, {r.Aboard} of vessels, {r.Pieces} pieces, {r.Set} charges set off, {r.Rays} rays to {r.Reach:0} m, {r.Ms:0} ms (rays {r.RayMs:0}, breaking {r.BreakMs:0}); {Vessels.All.Count} vessels ({Vessels.All.Count(v => !v.Asleep)} awake)"); break; }
                case "goto":
                    {   // before the nearest block of that kind that keeps something (a charge, a chest)
                        var kv = arg.Split(','); int want = GameAssets.BlockReg.Id(kv[0]); double off = kv.Length > 1 ? Nums(kv[1])[0] : 3; V3 me = PlayerPhysics.P.p; if (Pilot.Seated) Pilot.Leave();
                        if (BlockStates.entities.Values.Where(e => e.BlockId == want && e.Pos.Vessel == null).OrderBy(e => (e.Pos.Center - me).Len2).FirstOrDefault() is { } g)
                        {
                            V3 c = g.Pos.Center, u = M.Nrm(c), o = me - c; o = M.Nrm(o - u * M.Dot(o, u)); var P = PlayerPhysics.P; P.ride = null; P.p = c - u * .45 + o * off; P.vh = new V3(); P.vu = 0;
                            V3 eye = P.p + u * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.u = u; C.f = M.Nrm(c - eye);
                        }
                        Say(el, $"before {arg}"); break;
                    }
                case "at":
                    {   // at=lat,lon,height,heading,pitch: flying there (degrees; m over the ground or the water; the heading from north)
                        var n = Nums(arg); double la = n[0] * Math.PI / 180, lo = n[1] * Math.PI / 180, hd = n[3] * Math.PI / 180, pt = n[4] * Math.PI / 180; V3 u = new(Math.Cos(la) * Math.Sin(lo), Math.Sin(la), Math.Cos(la) * Math.Cos(lo)); TerrainGen.Terrain(u.X, u.Y, u.Z, 0);
                        double top = Math.Max(Math.Max(TerrainGen.gH, 0), double.IsNaN(Lakes.gLS) ? 0 : Lakes.gLS); var P = PlayerPhysics.P; P.ride = null; P.p = u * (R + top + n[2]); P.vh = new V3(); P.vu = 0; P.fly = true; P.space = false;
                        V3 east = M.Nrm(M.Cross(new V3(0, 1, 0), u)), north = M.Cross(u, east), f = north * Math.Cos(hd) + east * Math.Sin(hd); V3 eye = P.p + u * PlayerPhysics.EYE; C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.u = u; C.f = M.Nrm(f * Math.Cos(pt) + u * Math.Sin(pt)); Say(el, $"at {arg}"); break;
                    }
                case "snow":
                    {   // snow=: how deep it lies here by the weather, and why
                        V3 p = new(C.x, C.y, C.z), u = M.Nrm(p); PlanetTerrain.Land(u.X, u.Y, u.Z, 0); V3 g = u * (R + TerrainGen.gH); double la = Math.Asin(u.Y), lo = Math.Atan2(u.X, u.Z); double W(double ago) => Climate.OnGround(u, TerrainGen.gH).At(Climate.When(u, Orrery.Hours - ago)); Say(el, $"snow {SnowCover.Depth(g):0.00} layers at {TerrainGen.gH:0} m, {Weather.At(p).T:0.0} C now, by the snow {W(0):0.0}; hours before: {string.Join(" ", Enumerable.Range(0, 24).Select(i => { return $"{W(i * 3):0}C/{Weather.Fell(la, lo, Orrery.Hours - i * 3):0.0}"; }))}"); break;
                    }
                case "drop":
                    {   // drop=high,sinks,side,share: the ship one sits in falls from there, its tail against its way, its tanks filled to that share
                        var q = arg.Split(',').Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); if (!Pilot.Seated) break; var dv = Pilot.V; foreach (var gr in GasRooms.All.Values) if (gr.Valve.V == dv.Id && gr.Holds > 0) gr.Water = gr.Free / GasRoom.Unit * q[3];
                        V3 c0 = dv.ToWorld(dv.CoM), du = M.Nrm(c0), de = M.Nrm(M.Cross(new V3(0, 1, 0), du)); dv.Pos += du * (UI.GroundUnder(c0) + q[0] - c0.Len); dv.Vel = du * -q[1] + de * q[2]; dv.Ey = M.Nrm(dv.Vel) * -1; dv.Ex = M.Nrm(M.Cross(dv.Ey, M.Cross(du, de))); dv.Ez = M.Cross(dv.Ex, dv.Ey); dv.AngVel = new(); dv.Asleep = false; dv.Throttle = 0; Say(el, "drop " + arg); break;
                    }
                case "fire":
                    {   // fire=m: lightning strikes that far ahead (0: a pool of methane there, and a spark)
                        double far = double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); V3 at0 = new(C.x, C.y, C.z), fu = M.Nrm(at0), ff = M.Nrm(C.f - fu * M.Dot(C.f, fu)); if (far > 0) { V3 w = M.Nrm(at0 + ff * far); PlanetTerrain.Land(w.X, w.Y, w.Z, 0); Flames.Struck(w, World.R + Math.Max(0, TerrainGen.gH)); }
                        else { V3 w = at0 + ff * 12; Pouring.Dump(LiquidMethane, 900, w); }
                        Say(el, $"fire {arg}: {Flames.Count}"); break;
                    }
                case "effect":
                    {   // effect=name,ahead,size,higher: summoned that far before the camera
                        var q = arg.Split(','); double N(int i, double d) => q.Length > i ? double.Parse(q[i], System.Globalization.CultureInfo.InvariantCulture) : d; V3 eye = new(C.x, C.y, C.z), up = M.Nrm(eye); Say(el, $"effect {arg}: {(Particles.Summon(q[0], eye + C.f * N(1, 10) + up * N(3, 0), N(2, 0)) != null ? $"{Particles.Count} particles" : "none")}"); break;
                    }
                case "shed":
                    {   // shed=ahead: a wall, a post and a roof of wood there on stone, lit on a side of the wall, on the post and under the roof
                        V3 at = new V3(C.x, C.y, C.z) + C.f * Nums(arg)[0]; if (!BlockPos.TryAt(at.X, at.Y, at.Z, out var o)) break; int pl = GameAssets.BlockReg.Id("oak_planks"), lg = GameAssets.BlockReg.Id("oak_log"); void B(int x, int y, int z, int id) { if (o.TryOffset(x, y, z, out var q)) q.Set(id); }
                        for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) { B(x, -1, z, Stone); for (int y = 0; y < 7; y++) B(x, y, z, 0); } for (int x = -3; x <= 3; x++) { for (int y = 0; y < 4; y++) B(x, y, 0, pl); for (int z = -3; z <= 3; z++) B(x, 4, z, pl); } for (int y = 0; y < 4; y++) { B(-3, y, 3, lg); B(3, y, 3, lg); B(-3, y, -3, lg); B(3, y, -3, lg); }
                        int lit = 0; foreach (var (x, y, z) in new[] { (0, 1, 1), (-1, 2, 1), (1, 3, 2), (2, 1, 3), (0, 1, -1), (1, 2, -1), (-1, 3, -2), (-2, 1, -3), (3, 2, 1), (4, 1, 3), (4, 2, -3), (1, 0, 4) }) if (o.TryOffset(x, y, z, out var q) && Flames.Light(q, true) == null) lit++; Say(el, $"shed: {lit} fires"); break;
                    }
                case "boom": { V3 eye = new(C.x, C.y, C.z); var q = Nums(arg); Explosions.Set(q[1], 0, eye + C.f * q[0], what: "", fire: q.Length > 2 ? q[2] : 0); Say(el, "boom " + arg); break; } // boom=ahead,kg of TNT,kg of fuel
                case "particles": Say(el, $"particles: {Particles.Count}, drawn {ParticleDraw.Drawn}, step {Particles.StepMs:0.00} ms, ready {ParticleDraw.Ms:0.00} ms, {Flames.Count} flames"); break;
                case "count": Say(el, $"count: {Flames.Count} flames, {chunks.Values.Where(q => q.d != null).Sum(q => q.d.Count(i => i == LiquidMethane))} methane"); break;
                case "spark": { V3 w = new V3(C.x, C.y, C.z); for (int k = 0; k < 4000; k++) { V3 d = new((k % 20 - 10) * 1.3, (k / 20 % 10 - 7) * 1.0, (k / 200 - 10) * 1.3); if (BlockPos.TryAt(w.X + d.X, w.Y + d.Y, w.Z + d.Z, out var fp) && fp.Id == 0 && fp.TryOffset(0, -1, 0, out var fb) && fb.Id == LiquidMethane) { Flames.Light(fp); break; } } Say(el, $"spark: {Flames.Count}"); break; }
                case "put":
                    {   // put=block,block,...: those in a row before the camera, their fronts to it
                        var names = arg.Split(','); V3 at0 = new(C.x, C.y, C.z); for (int i = 0; i < names.Length; i++) { V3 q = at0 + C.f * 4.5 + C.rt * ((i - (names.Length - 1) / 2.0) * 1.7); if (!BlockPos.TryAt(q.X, q.Y, q.Z, out var cell)) continue; int id = GameAssets.BlockReg.Id(names[i]); var d = DEFS[id]; int f = BlockActions.FacingFor(d, cell, C.f * (d.FacingAway ? -1 : 1)); var ff = d.State.Find("facing"); cell.Set(id, ff == null ? 0 : (int)ff.With(0, f)); PlayerInventory.Hotbar[i] = new ItemStack(GameAssets.ItemReg.Id(names[i]), 1); } Say(el, "put " + arg); break;
                    }
                case "flakes":
                    {   // flakes=m,heading,pitch: by day where it begins to snow on bare open ground, at the hour it does
                        var n = Nums(arg); double from = Orrery.Hours; int falls = 0, cold = 0, grass = 0; for (int i = 0; i < 900000; i++)
                        {
                            double y = .45 + .45 * ((i * 7 % 997 + .5) / 997), q = Math.Sqrt(1 - y * y), at = from + i * .11; V3 w = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); double la = Math.Asin(y), lo = Math.Atan2(w.X, w.Z); if (Weather.Fell(la, lo, at + 1) < 9 || Weather.Fell(la, lo, at + .5) < 5 || Weather.Fell(la, lo, at) > 2 || Climate.When(w, at).Day < .2) continue; falls++;
                            PlanetTerrain.Land(w.X, w.Y, w.Z, 0); double h = TerrainGen.gH; if (h is < 5 or > 300 || Climate.OnGround(w, h).At(Climate.When(w, at)) is > -.5 or < -12) continue; cold++; TerrainGen.Terrain(w.X, w.Y, w.Z, 0); if (TerrainGen.gT != Grass && TerrainGen.gT != TaigaGrass || TerrainGen.gB is 2 or 3 or 4) continue; grass++; double was = Sky.Day; Sky.Day += (at - Orrery.Hours) / World.Planet.Day; if (SnowCover.Depth(w * (R + h)) > .3) { Sky.Day = was; continue; }
                            V3 east = M.Nrm(M.Cross(new V3(0, 1, 0), w)), north = M.Cross(w, east); double hd = n[1] * Math.PI / 180, pt = n[2] * Math.PI / 180; var P = PlayerPhysics.P; P.p = w * (R + h + n[0]); P.vh = new V3(); P.vu = 0; P.fly = true; (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.u = w; V3 f = north * Math.Cos(hd) + east * Math.Sin(hd); C.f = M.Nrm(f * Math.Cos(pt) + w * Math.Sin(pt)); Say(el, $"it begins to snow at {la * 57.2958:0.000},{lo * 57.2958:0.000}, {at - from:0} h from now ({i} looked at)"); return;
                        }
                        Say(el, $"no such place: {falls} snowfalls or rains begin, {cold} in the cold, {grass} over open grass"); break;
                    }
                case "bolt": WeatherLook.Test(double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture)); break;
                case "wx":
                    {   // wx=kind,m,heading,pitch[,back]: over the ground where that weather (rain, storm, snow, fog, dust, clear) is strongest by day now; back: so many km south of it
                        var wa = arg.Split(','); double best = -1; V3 u = new(0, 0, 1); double F(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture); double Much(Weather.Now w) => wa[0] switch { "storm" => w.Storm, "snow" => w.Falls == Weather.Fall.Snow ? w.Rain : 0, "fog" => w.Fog, "dust" => w.Dust, "clear" => .5 - w.Cover - w.Rain, _ => w.Falls == Weather.Fall.Snow ? 0 : w.Rain * (1 - .5 * w.Storm) };
                        for (int i = 0; i < 30000; i++) { double y = 1 - 2 * (i + .5) / 30000, q = Math.Sqrt(1 - y * y); V3 w = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); if (M.Dot(w, Sky.SUN) < .35) continue; double m = Much(Weather.At(w * R, Orrery.Hours + 1e-9)); if (m <= best) continue; TerrainGen.Terrain(w.X, w.Y, w.Z, 60); if (TerrainGen.gH < 2 && World.Planet.Sea > 0) m *= .8; else if (TerrainGen.BNM[TerrainGen.gB] is var bn && (bn.Contains("Forest") || bn.Contains("Taiga") || bn.Contains("Jungle") || bn.Contains("Swamp") || bn.Contains("Growth"))) m *= .7; if (m > best) { best = m; u = w; } }
                        V3 east = M.Nrm(M.Cross(new V3(0, 1, 0), u)), north = M.Cross(u, east); if (wa.Length > 4) u = M.Nrm(u * R - north * (F(wa[4]) * 1000)); TerrainGen.Terrain(u.X, u.Y, u.Z, 0); double hd = F(wa[2]) * Math.PI / 180, pt = F(wa[3]) * Math.PI / 180;
                        var P = PlayerPhysics.P; P.p = u * (R + Math.Max(0, TerrainGen.gH) + F(wa[1])); P.vh = new V3(); P.vu = 0; P.fly = true; (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.u = u; V3 f = north * Math.Cos(hd) + east * Math.Sin(hd); C.f = M.Nrm(f * Math.Cos(pt) + u * Math.Sin(pt)); var n = Weather.At(P.p); Say(el, $"{wa[0]} {best:0.00}: here {n.Falls} {n.Rain:0.00}, storm {n.Storm:0.00}, fog {n.Fog:0.00}, dust {n.Dust:0.00}, cover {n.Cover:0.00}, wind {n.Wind.Len:0.0} m/s, {n.T:0} C"); break;
                    }
                case "beach":
                    {   // beach=m,pitch,n: so high over the n-th flat shore there is (sand sloping gently into the sea), looking along it
                        var n = Nums(arg); int left = (int)n[2]; for (int i = 0; i < 400000; i++)
                        {
                            double y = 1 - 2 * (i % 9973 + .5) / 9973, q = Math.Sqrt(1 - y * y); V3 w = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); if (Math.Abs(y) > .75 || M.Dot(w, Sky.SUN) < .4) continue; TerrainGen.Terrain(w.X, w.Y, w.Z, 0); if (TerrainGen.gH is < .5 or > 2.5 || TerrainGen.gT != Sand) continue;
                            V3 east = M.Nrm(M.Cross(new V3(0, 1, 0), w)), north = M.Cross(w, east), to = default; for (int k = 0; k < 8 && to.Len < .1; k++) { V3 d = north * Math.Cos(k * .785) + east * Math.Sin(k * .785); bool ok = true; double was = 9; foreach (int s in new[] { 15, 30, 45 }) { V3 g = M.Nrm(w * R + d * s); TerrainGen.Terrain(g.X, g.Y, g.Z, 0); ok &= TerrainGen.gH < was && TerrainGen.gH > -1 - s * .09 && (s < 30 || TerrainGen.gH < 0); was = TerrainGen.gH; } if (ok) to = d; }
                            if (to.Len < .1 || left-- > 0) continue; w = M.Nrm(w * R + to * 6); var P = PlayerPhysics.P; P.p = w * (R + 1 + n[0]); P.vh = new V3(); P.vu = 0; P.fly = true; (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.u = w; V3 f = M.Nrm(M.Cross(to, w) + to * .5); C.f = M.Nrm(f * Math.Cos(n[1] * Math.PI / 180) + w * Math.Sin(n[1] * Math.PI / 180));
                            Say(el, $"beach at {Math.Asin(w.Y) * 180 / Math.PI:0.0000},{Math.Atan2(w.X, w.Z) * 180 / Math.PI:0.0000},{n[0]}, heading {Math.Atan2(M.Dot(f, east), M.Dot(f, north)) * 180 / Math.PI:0},{n[1]} ({i} looked at)"); break;
                        }
                        break;
                    }
                case "deep":
                    {   // deep=m,heading,pitch: so far over the floor of the deepest sea there is
                        var n = Nums(arg); double h = 0; V3 u = new(0, 0, 1); for (int i = 0; i < 30000; i++) { double y = 1 - 2 * (i + .5) / 30000, q = Math.Sqrt(1 - y * y); V3 w = new(q * Math.Cos(2.39996 * i), y, q * Math.Sin(2.39996 * i)); TerrainGen.Terrain(w.X, w.Y, w.Z, 60); if (TerrainGen.gH < h) { h = TerrainGen.gH; u = w; } }
                        var P = PlayerPhysics.P; P.p = u * (R + h + n[0]); P.vh = new V3(); P.vu = 0; P.fly = true; V3 east = M.Nrm(M.Cross(new V3(0, 1, 0), u)), north = M.Cross(u, east), f = north * Math.Cos(n[1] * Math.PI / 180) + east * Math.Sin(n[1] * Math.PI / 180); (C.x, C.y, C.z) = (P.p.X, P.p.Y, P.p.Z); C.u = u; C.f = M.Nrm(f * Math.Cos(n[2] * Math.PI / 180) + u * Math.Sin(n[2] * Math.PI / 180)); Say(el, $"{h + n[0]:0} m, the floor {n[0]:0} m under"); break;
                    }
                case "eye":
                    {   // eye=x,y,z,tx,ty,tz: flying with the eyes at that place in the world, looking at the other (demo worlds print theirs)
                        var n = Nums(arg); V3 eye = new(n[0], n[1], n[2]), u = M.Nrm(eye), aim = new(n[3], n[4], n[5]); var P = PlayerPhysics.P; if (Pilot.Seated) Pilot.Leave(); P.ride = null; P.p = eye - u * PlayerPhysics.EYE; P.vh = new V3(); P.vu = 0; P.fly = true; P.space = false;
                        C.x = eye.X; C.y = eye.Y; C.z = eye.Z; C.u = u; C.f = M.Nrm(aim - eye); Say(el, $"eye {arg}"); break;
                    }
                case "flat": { for (int i = 0; i < 4000; i++) if (LandingSite.Find(.03 + .004 * (i % 60), i * .37) is { Ok: true, Rough: < 1.5, Alt: > 3 } fs) { V3 fu = M.Nrm(fs.Top), fe = fs.Top + fu * 6; var P = PlayerPhysics.P; P.ride = null; P.on = true; P.p = fe; P.vh = new V3(); P.vu = 0; P.fly = true; P.space = false; fe += fu * PlayerPhysics.EYE; (C.x, C.y, C.z) = (fe.X, fe.Y, fe.Z); C.u = fu; C.f = M.Nrm(M.Cross(fu, new V3(.1, 1, .2))); Say(el, $"over flat ground, {fs.Rough:0.0} m rough, {fs.Alt:0} m up"); break; } break; } // (flat: over some)
                case "open": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } ov) BlockActions.Use(ov.At(int.Parse(kv[1]), int.Parse(kv[2]), int.Parse(kv[3]))); break; } // open=Vessel,x,y,z: a block's screen
                case "spawn": Say(el, Hangar.Find(arg) is { } hd0 ? Hangar.Spawn(hd0) : "no " + arg); break; // (spawn=Starship: from the vessels tab)
                case "break": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } bv2) { var n = kv.Skip(1).Select(int.Parse).ToArray(); int was2 = bv2.Get(n[0], n[1], n[2]); VesselEditing.Break(bv2, n[0], n[1], n[2]); Say(el, $"broke {DEFS[was2]?.IdName ?? "nothing"} of {kv[0]}"); } break; } // (break=Vessel,x,y,z: as a player does)
                case "view": { var kv = arg.Split(','); if (Vessels.All.FirstOrDefault(o => o.Name == kv[0]) is { } wv) { var n = Nums(string.Join(',', kv.Skip(1))); V3 e2 = wv.ToWorld(new V3(n[0], n[1], n[2])); PlayerPhysics.P.on = false; (C.x, C.y, C.z) = (e2.X, e2.Y, e2.Z); C.u = M.Nrm(e2); C.f = M.Nrm(wv.ToWorld(new V3(n[3], n[4], n[5])) - e2); } Say(el, "view " + arg); break; } // (view=Vessel,from x,y,z,to x,y,z: the free camera there)
                case "tanks": foreach (var r in GasRooms.All.Values.Where(r => r.Propellant)) Say(el, $"tank y {r.BottomY} to {r.BottomY + (r.LayerY?.Length ?? 0)}: {r.Free:0} m3, {DEFS[r.Holds]?.IdName} {r.Water:0} units to {r.SurfaceY:0.0}, {r.Bar:0.00} bar, {r.Outside:0.00} outside{(r.Leaking ? $", open: {string.Join(" ", r.HoleCells?.Select(h => $"{h.X},{h.Y},{h.Z}") ?? Array.Empty<string>())}" : "")}; {Pouring.InAir} lumps falling, {Pouring.Landed:0} units landed, {Pouring.Lost:0} boiled in the air, {Particles.Count} bits"); break;
                case "dig": Digs = arg != "off"; break; // (the left button held)
                case "give": { var kv = arg.Split(','); PlayerInventory.Add(new ItemStack(GameAssets.ItemReg.Id(kv[0]), kv.Length > 1 ? int.Parse(kv[1]) : 1)); break; } // (give=item,n)
                case "wear": ItemState.Use(PlayerInventory.Held, int.Parse(arg)); Say(el, string.Join("; ", ItemState.Tell(PlayerInventory.Held).Select(q => q.text))); break; // (the tool in the hand, used so often)
                case "cave":
                    {   // the eyes into the longest cave round here (from so deep), a light beside them: what one sees of the rock
                        V3 from = new(C.x, C.y, C.z), up = M.Nrm(from), best = new(), way = new(); double far = 0; var (ga, gb) = Collision.GridAx(from, up); var r = new Random(7); for (int i = 0; i < 60000; i++)
                        {
                            V3 q = from - up * (double.Parse(arg) + r.NextDouble() * 30) + ga * (r.NextDouble() * 120 - 60) + gb * (r.NextDouble() * 120 - 60); if (!BlockPos.TryAt(q.X, q.Y, q.Z, out var c) || !c.Loaded || c.Id != 0) continue; double turn = r.NextDouble() * 6.283; V3 d = M.Nrm(ga * Math.Cos(turn) + gb * Math.Sin(turn) - up * .15); double s = 0; while (s < 24 && BlockPos.TryAt(q.X + d.X * s, q.Y + d.Y * s, q.Z + d.Z * s, out var n) && n.Loaded && n.Id == 0) s += .5; if (s < 24 && s > far) { far = s; best = q; way = d; }
                        }
                        if (far > 0) { PlayerPhysics.P.on = false; (C.x, C.y, C.z) = (best.X, best.Y, best.Z); C.f = way; C.u = up; int lamp = GameAssets.BlockReg.Id("sea_lantern"); for (double s = -1; s < far; s += 7) for (int k = 0; k < 9; k++) { V3 q = best + way * s + up * k; if (BlockPos.TryAt(q.X, q.Y, q.Z, out var c) && c.Id != 0) { if (k > 1) c.Set(lamp); break; } } } Say(el, $"a cave {far:0.0} m long"); break;
                    }
                case "pail": { if (PlayerInventory.Hotbar.Concat(PlayerInventory.Main).FirstOrDefault(s => s is { IsEmpty: false } && s.Def?.Behavior == "bucket") is { } b) b.State = b.Def.State.Find("fill").With(b.State, int.Parse(arg)); break; } // (pail=n: so much water in one's bucket)
                case "have": Say(el, string.Join(", ", PlayerInventory.Hotbar.Concat(PlayerInventory.Main).Where(s => s is { IsEmpty: false }).Select(s => s.ToString()))); break;
                case "slot": PlayerInventory.Selected = int.Parse(arg); break;
                case "use": UI.rclicked = true; BlockEditing.Edit(false, true, false, true); Say(el, $"right click ({PlayerInventory.Held?.Def?.IdName ?? "empty hand"}): {UI.NoteText}"); break;
                case "log": Say(el, $"{arg} note: {UI.NoteText}"); break;
                case "quit": Quit = true; break;
            }
        }
        if (el >= lastLog + 1) { lastLog = Math.Floor(el); Say(el, null); }
    }
    static void Say(double el, string what)
    {
        var P = PlayerPhysics.P; string where;
        if (Pilot.Seated) where = $"seated in {Pilot.V.Name}";
        else if (P.ride is { } v) { V3 l = v.ToLocal(P.p); where = $"aboard {v.Name} at ({l.X:0.0}, {l.Y:0.0}, {l.Z:0.0}), {(P.fly ? "FLYING" : Riding.Ground ? "standing" : Riding.Floating ? "floating" : "in the air")}"; }
        else where = $"{(P.space ? "free flight" : P.fly ? "FLYING over the planet" : P.gnd ? "on the ground" : P.wet ? "in water" : "in the air")}";
        string fl = Pilot.V is { } pv ? $" | {pv.Name}: {pv.Vel.Len:0.0} m/s, {pv.ToWorld(pv.CoM).Len - World.R:0} m up, throttle {pv.Throttle:0.00}{(pv.HookDown ? ", hook down" : "")}{(Carriers.HookText(pv) is { Length: > 0 } ht ? ", " + ht : "")}" : "";
        string land = LandingAutopilot.V != null || LandingAutopilot.Phase is LandingAutopilot.Landed or LandingAutopilot.Failed ? " | landing: " + (LandingAutopilot.V != null ? LandingAutopilot.State : LandingAutopilot.Log.LastOrDefault()?.Trim()) : "";
        string others = string.Join(", ", Vessels.All.Where(o => o.Count > 0 && o != Pilot.V).Take(8).Select(o => $"{o.Name} {o.Vel.Len:0.0} m/s{(o.Asleep ? " asleep" : "")}"));
        Console.WriteLine($"PLAY {el,5:0.0}s {(what != null ? "[" + what + "] " : "")}{where}, speed {(P.ride != null || P.space ? Riding.WorldVel() : P.vh + PlayerPhysics.UpVec(P.p) * P.vu).Len:0.0} m/s{fl}{land} | {others}{(UI.toast is { Length: > 0 } t ? " | note: " + t : "")}{(MoonPilot.V != null || MoonPilot.Phase == MoonPilot.Failed ? " | moon: " + MoonPilot.State : "")}{(OrbitAutopilot.V != null ? " | orbit: " + OrbitAutopilot.State : "")}{(TimeWarp.Level > 0 || TimeWarp.Level > 0 ? $" | {TimeWarp.Text} (steps up to {TimeWarp.Longest:0.#} s: moon {MoonPilot.MaxDt:0.#}, travel {Travel.MaxDt:0.#})" : "")}");
    }
    /// <summary>Does the script hold k? (The seat's keys: Pilot.Controls.)</summary>
    public static bool Down(Keys k) => held.Contains(k);
    /// <summary>The keys the script holds, in place of the keyboard's (benches ignore the keyboard).</summary>
    public static void Input(ref double fw, ref double sd, ref bool jump, ref bool sneak, ref bool ctrl)
    {
        if (held.Count == 0) return;
        fw = (held.Contains(Keys.W) ? 1 : 0) - (held.Contains(Keys.S) ? 1 : 0); sd = (held.Contains(Keys.D) ? 1 : 0) - (held.Contains(Keys.A) ? 1 : 0);
        jump = held.Contains(Keys.Space); sneak = held.Contains(Keys.LeftShift); ctrl = held.Contains(Keys.LeftControl);
    }
    /// <summary>The seat's stick, where the script holds it.</summary>
    public static void Stick() { if (stick is { } s && Pilot.Seated) { Pilot.V.Pitch = s.p; Pilot.V.Roll = s.r; Pilot.V.Yaw = s.y; } }
}
