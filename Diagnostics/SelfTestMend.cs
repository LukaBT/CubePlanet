namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Mending tools (Repair): every tool that wears out can be mended, with no more than it is made of, where it is made; at the anvil by clicks.</summary>
    static void MendTest()
    {
        int Item(string n) => GameAssets.ItemReg.Id(n); var cam = (C.x, C.y, C.z, C.f); bool was = GameMode.Survival; try
        {
            var tools = GameAssets.ItemReg.All.Where(d => ItemState.Most(d) > 0).ToList(); var none = tools.Where(d => Repair.Of(d) == null).Select(d => d.IdName).ToList();
            Check(tools.Count > 10 && none.Count == 0, $"each of the {tools.Count} tools that wear out can be mended ({string.Join("; ", tools.Take(20).Select(d => $"{d.Name}: {Repair.Text(d)}"))}){(none.Count > 0 ? " NOT: " + string.Join(", ", none) : "")}");
            // from worn out to new never takes more of it than making one
            var dear = new List<string>(); foreach (var d in tools) if (Repair.Of(d) is { } w && GameAssets.RecipeReg.Crafts.FirstOrDefault(r => r.Out == d.Id) is { } made) { int n = (int)Math.Ceiling((ItemState.Most(d) - 1.0) / w.Uses), of = made.In.First(q => q.Any.SequenceEqual(w.With.Any)).Count; if (n > of) dear.Add($"{d.IdName} {n} of {of}"); } Check(dear.Count == 0, $"none takes more than a new one ({string.Join(", ", dear)})");
            GameMode.Begin(true); var g = SpotInFront(24).Item3; C.x = g.X * 1.001; C.y = g.Y * 1.001; C.z = g.Z * 1.001; PlayerInventory.Init(); Array.Clear(PlayerInventory.Hotbar); Array.Clear(PlayerInventory.Main); var pick = new ItemStack(Item("iron_pickaxe"), 1); PlayerInventory.Hotbar[3] = pick; int most = ItemState.Most(pick.Def); ItemState.Use(pick, most - 20);
            PlayerInventory.Add(new ItemStack(Item("iron_ingot"), 5)); HashSet<string> hand = new() { "hand" }, anvil = new() { "hand", "anvil" }; var list = Crafting.Find("", anvil); var row = list[0]; bool first = row.Mends == pick; int left0 = ItemState.Left(pick);
            int Ingots() => PlayerInventory.Main.Concat(PlayerInventory.Hotbar).Where(s => s?.Item == Item("iron_ingot")).Sum(s => s.Count); int one = Crafting.Make(row, 1, out _), left1 = ItemState.Left(pick), in1 = Ingots(), rest = Crafting.Make(row, 64, out _), left2 = ItemState.Left(pick), in2 = Ingots(), more = Crafting.Make(row, 1, out string why);
            Check(first && left0 == 20 && one == 1 && left1 == 20 + most / 2 && in1 == 4 && rest == 1 && left2 == most && in2 == 3 && more == 0 && why == "It is as good as new" && pick.State == new ItemStack(Item("iron_pickaxe"), 1).State && !Crafting.Find("", anvil).Any(r => r.Mends != null), $"at the anvil the worn pickaxe stands first in the list: an ingot brings it from {left0} to {left1} uses, the next to {left2} of {most} ({5 - in2} ingots), then: {why}");
            // the window draws it; away from the anvil it says where
            ItemState.Use(pick, 100); UI.OpenInventory(); UI.ScreenFrame(); UI.ScreenFrame(1920, 1061); UI.CloseScreen(); Check(Crafting.Find("", hand)[0].Mends == null && Crafting.Find("pickaxe", hand).Any(r => r.Mends == pick), "away from the anvil it stands below what can be made there");
        }
        finally { PlayerInventory.Init(); GameMode.Begin(was); (C.x, C.y, C.z, C.f) = cam; }
    }

    /// <summary>Ladders on the ground (Ladders): up a house by walking against them, over the edge at the top, hanging with no key held, down with sneak; walking past is walking; on a small moon and in a shaft too.</summary>
    static void LadderTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); bool wasOn = P.on; var cam = (C.x, C.y, C.z, C.f, C.up, C.rt); try
        {
            foreach (string world in new[] { "earth", "moon", "deimos" })
            {
                try { LandOf(world, 12); } catch (Exception e) when (world == "deimos") { Console.WriteLine("  (no land on Deimos for this: " + e.Message + ")"); continue; }
                Vessels.Clear(); P.ride = null; int ladder = Id("ladder"); const int High = 7; BlockPos At(int x, int y, int z) => OnLand(x, y + 4, z); for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++) for (int y = -1; y <= 12; y++) At(x, y, z).Set(y == -1 || z <= -2 && y < High ? Id("stone") : 0);
                var (ax, up, az) = At(0, 0, 0).Axes(); for (int y = 0; y < High; y++) { bool ok = BlockActions.Place(At(0, y, -1), ladder, az * -1, out string why); if (!ok) Check(false, "a ladder goes on the wall: " + why); }
                V3 foot = At(0, 0, 0).Center - up * .48; double Height() => P.p.Len - foot.Len; void Stand(V3 p) { P.on = P.ready = true; P.fly = P.space = P.wet = P.core = false; P.p = p; P.vh = P.vel = new V3(); P.vu = 0; P.gnd = true; }
                void Go(double secs, V3 look, double fw, double sd = 0, bool jump = false, bool sneak = false) { C.f = M.Nrm(look); C.up = up; C.rt = M.Cross(C.f, up); for (double t = 0; t < secs; t += 1 / 60.0) { PlayerPhysics.PStep(1 / 60.0, fw, sd, jump, sneak, false); if (P.space) return; } }
                Stand(foot); Go(.5, az * -1, 1); double a0 = Height(); Go(1, az * -1, 1); double a1 = Height(), speed = a1 - a0; Go(1, az * -1, 0); double hang = Height() - a1; Go(.5, az * -1, 0, sneak: true); double down = a1 - Height(); for (int i = 0; i < 90 && !(P.gnd && Height() > 1); i++) Go(.1, az * -1, 1); double top = Height(); V3 over = P.p - At(0, 0, -1).Center; bool on = P.gnd && M.Dot(over, az) < -.2;
                Check(speed > Riding.ClimbSpeed * .9 && speed < Riding.ClimbSpeed * 1.2 && Math.Abs(hang) < .05 && down is > 1 and < 1.6 && Math.Abs(top - High) < .1 && on && !P.space, $"{world}: {speed:0.0} m/s up, hanging with no key held {hang:0.00} m, down {down:0.0} m in half a second, then over the edge onto the roof at {top:0.0} m ({(on ? "standing there" : "NOT THERE")}{(P.space ? ", FLYING" : "")})");
                Stand(foot); Go(1.2, ax, 1); double side = Math.Abs(M.Dot(P.p - foot, ax)), lift = Height(); Check(side > 2 && lift < .1, $"{world}: walking past it along the wall is walking ({side:0.0} m on, {lift:0.00} m up)");
                // letting go: a step away from it, and down one falls; climbing with the jump key, whichever way one looks
                Stand(At(0, 0, -1).Center - up * .48); Go(1, az, 0, jump: true); double j = Height(); V3 before = P.p; Go(.4, az, 1); double off = M.Dot(P.p - before, az), fell = j - Height(); Check(j > 1.8 && off > .3 && (fell > .1 || world != "earth"), $"{world}: the jump key climbs it facing away ({j:0.0} m), a step away lets go ({off:0.0} m off, {fell:0.0} m lower)");
                // down a shaft one block wide and up again
                if (world == "earth") { for (int y = -1; y > -14; y--) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) At(3 + x, y, 3 + z).Set(x == 0 && z == 0 && y > -12 ? 0 : Id("stone")); for (int y = -1; y > -12; y--) BlockActions.Place(At(3, y, 3), ladder, az * -1, out _); Stand(At(3, 0, 3).Center - up * .48); Go(1.5, az * -1, 0); double hangs = Height(); Go(6, az * -1, 0, sneak: true); double deep = Height(); for (int i = 0; i < 16; i++) { Go(.5, az * -1, 1); } Check(hangs < .1 && deep < -10 && Height() > -.1, $"over a shaft with a ladder one doesn't fall down it ({hangs:0.0} m), sneak goes down ({deep:0.0} m), and up it goes again ({Height():0.0} m)"); }
            }
        }
        finally { P.on = wasOn; P.space = false; (C.x, C.y, C.z, C.f, C.up, C.rt) = cam; HomeAgain(); }
    }

    /// <summary>Burning leaks (FuelFire): what runs out of a tank catches at a flame, in the air and at the hole; a wall in it holds so long, then the tank bursts; with no flame, no oxygen, or oxygen in the tank instead of fuel, nothing burns; a world where fire does not spread loses no tank.</summary>
    static void FuelFireTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); int wall = Id("tank_wall"), port = Id("tank_port"); var beh = (TankPortBehavior)BEH[port]; bool wasOn = P.on;
        (Vessel v, GasRoom r) Tank(int prop, V3 at, V3 up, int w = 2)
        {
            V3 ex = M.Nrm(M.Cross(up, new V3(.3, .9, .1))); var v = new Vessel { Name = "Tank", Asleep = true, Ex = ex, Ey = up, Ez = M.Cross(ex, up) }; v.Pos = at - v.Ex * .5 - v.Ez * .5; for (int x = -w; x <= w; x++) for (int y = 0; y <= 9; y++) for (int z = -w; z <= w; z++) if (Math.Abs(x) == w || Math.Abs(z) == w || y == 0 || y == 9) v.Set(x, y, z, wall);
            v.Set(-w, 1, 0, port, 0, new BlockEntity(default, port, DEFS[port].State)); v.Entity(-w, 1, 0).SetNum("prop", prop); Vessels.Add(v); var r = GasRooms.Form(v.At(-w, 1, 0)); beh.UiSet(v.Entity(-w, 1, 0), "fill", 1); VesselPhysics.WeighTanks(v); return (v, r);
        }
        void Settle() { for (int i = 0; i < 20; i++) GasRooms.Work(1000); }
        void Run(double secs, Func<bool> until = null) { for (double t = 0; t < secs - 1e-9 && until?.Invoke() != true; t += .1) { Flames.Tick(.1); BlockActions.Tick(.1); GasRooms.Work(5); WaterSim.WaterTick(.1); Explosions.Tick(.1); Particles.Clear(); } }
        try
        {
            P.on = false; Weather.Level = 0; foreach (var (world, prop, flame, spreads) in new[] { ("earth", 2, true, true), ("earth", 2, false, true), ("earth", 1, true, true), ("earth", 2, true, false), ("titan", 2, true, true) })
            {
                LandOf(world, 30); Flames.Clear(); Flames.Spreads = spreads; Explosions.Clear(); for (int x = -18; x <= 18; x++) for (int z = -18; z <= 18; z++) for (int y = -1; y < 16; y++) OnLand(x, y, z).Set(y < 0 ? Stone : 0);
                Settle(); V3 at = OnLand(0, 0, 0).Center, up = M.Nrm(at); var (v, r) = Tank(prop, at - up * .5, up, 5); int blocks = v.Count, bangs = Explosions.Count; double all = r.Water;
                // the torch, where the jet out of the hole comes down
                V3 hole = v.ToWorld(5.5, 3.5, .5); if (flame) for (int s = 2; s <= 9; s++) { V3 q = hole + v.Ex * s; BlockPos.TryAt(q.X, q.Y, q.Z, out var tp); while (tp.TryOffset(0, -1, 0, out var b) && b.Id == 0) tp = b; if (tp.Id == 0) tp.Set(Id("torch")); }
                v.Set(5, 3, 0, 0); Settle(); double first = -1, t = 0; for (; t < 70 && Vessels.All.Contains(v) && Explosions.Count == bangs; t += .5) { Run(.5); if (first < 0 && FuelFire.Count > 0) first = t; }
                string what = $"{world}, {DEFS[TankPortBehavior.LiquidOf(TankPortBehavior.Props[prop])].Name.ToLowerInvariant()}, {(flame ? "a torch in its way" : "no flame near")}{(spreads ? "" : ", fire does not spread")}"; bool burnt = Explosions.Count > bangs;
                if (world == "earth" && prop == 2 && flame && spreads) { double holds = FuelFire.Holds(wall); Check(first is >= 0 and < 6 && burnt && FuelFire.Burst == 1 && t > first + holds - 2 && t < first + holds + 8, $"{what}: it burns at the hole after {first:0.0} s, the wall holds {holds:0} s, the tank bursts at {t:0} s ({Explosions.Last.Kg:0} kg of TNT, {Explosions.Last.Fire:0} kg of fuel burning)"); }
                else if (world == "earth" && prop == 2 && flame) Check(first >= 0 && !burnt && v.Count == blocks - 1, $"{what}: it burns ({first:0.0} s), no tank bursts");
                else Check(first < 0 && !burnt && Flames.Count == 0 && v.Count == blocks - 1 && r.Water < all, $"{what}: nothing burns");
            }
            // ---- a tank that stands in burning fuel; one of oxygen beside it does not mind
            foreach (int prop in new[] { 2, 1 })
            {
                LandOf("earth", 30); Flames.Clear(); Flames.Spreads = true; Explosions.Clear(); for (int x = -18; x <= 18; x++) for (int z = -18; z <= 18; z++) for (int y = -1; y < 16; y++) OnLand(x, y, z).Set(y < 0 || y == 0 && (Math.Abs(x) > 5 || Math.Abs(z) > 5) ? Stone : 0); Settle(); V3 at = OnLand(0, 0, 0).Center, up = M.Nrm(at); var (v, r) = Tank(prop, at - up * .5 + up * 1.2, up); int bangs = Explosions.Count;
                void Pour() { for (int x = -5; x <= 5; x++) for (int z = -5; z <= 5; z++) { var w = OnLand(x, 0, z); if (w.Id == 0 || w.Id == LiquidMethane) WaterSim.Wput(WaterSim.Wcell(w.B, w.F, w.X, w.Y, w.Z), 8, LiquidMethane); } } Pour(); Flames.Light(OnLand(4, 1, 4)); double t = 0; for (; t < 80 && Explosions.Count == bangs; t += 1) { Run(1); if (t < 60) Pour(); }
                Check(prop == 2 ? Explosions.Count > bangs && t > 10 : Explosions.Count == bangs, $"a tank of {(prop == 2 ? "methane" : "oxygen")} over a burning pool: {(Explosions.Count > bangs ? $"bursts after {t:0} s" : "it stands")}");
            }
            // ---- a torch put down beside a pool lights it
            LandOf("earth", 20); Flames.Clear(); for (int x = -6; x <= 6; x++) for (int z = -6; z <= 6; z++) for (int y = -1; y < 8; y++) OnLand(x, y, z).Set(y < 0 || y == 0 && (Math.Abs(x) > 2 || Math.Abs(z) > 2) ? Stone : 0); foreach (string liq in new[] { "liquid_methane", "liquid_hydrogen" }) { Flames.Clear(); for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) { OnLand(x, 1, z).Set(0); var w = OnLand(x, 0, z); w.Set(0); WaterSim.Wput(WaterSim.Wcell(w.B, w.F, w.X, w.Y, w.Z), 8, Id(liq)); } var spot = OnLand(4, 1, 0); spot.Set(0); BlockActions.Place(spot, Id("torch"), M.Nrm(spot.Center) * -1, out _); int lit = Flames.Count, most = lit; for (int i = 0; i < 20; i++) { Run(.1); most = Math.Max(most, Flames.Count); } Check(lit > 0 && most > 8, $"a torch put down two blocks from a pool of {DEFS[Id(liq)].Name.ToLowerInvariant()} lights it ({most} flames at most in the next two seconds)"); }
        }
        finally { P.on = wasOn; Weather.Level = 2; Flames.Spreads = true; Flames.Clear(); Explosions.Clear(); HomeAgain(); }
    }
}
