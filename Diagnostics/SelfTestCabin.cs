namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>Puts a cabin (a command pod, a lander's cabin) into a vessel, its main cell (the middle of its floor) at x, y, z, charged and full. orient: how it is turned (0: upright).</summary>
    internal static void PutCabin(Vessel v, int x, int y, int z, string name, string facing = "north", int orient = 0)
    {
        int id = GameAssets.BlockReg.Id(name); var d = DEFS[id]; uint word = (uint)BlockOrient.With(FacingOf(id, facing), orient);
        for (int i = d.Parts.Length - 1; i >= 0; i--)
        {
            var (ox, oy, oz) = BlockActions.PartOffset(facing, orient, d.Parts[i]); v.Set(x + ox, y + oy, z + oz, id, (int)d.State.Apply(word, d.Parts[i].State), i == 0 ? new BlockEntity(default, id, d.State) : null);
        }
        CabinBehavior.Fill(v.Entity(x, y, z), d.Cabin);
    }

    // VESSELS.md section 70: a command pod one sits in. It is a closed room of its own, keeps the air in it breathable out of its bottles as long as it has power, takes it from the ship and gives it back, its hatches let
    // one through and the air out, one sits in its seats, and it is all still so after a docking that turned it over and after saving
    static void CabinTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n); string dir = Path.Combine(Path.GetTempPath(), "cubeplanet_selftest_cabin_" + Environment.ProcessId);
        void Ticks(int n) { for (int i = 0; i < n; i++) BlockActions.Tick(.1); }
        Vessel New(string name, double h, bool over = false)
        {
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); var v = new Vessel { Name = name, Asleep = true, Sas = false }; v.Ey = over ? up * -1 : up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey); v.Pos = up * (R * 3 + h); return v;
        }
        var keepV = P.on; bool chase = Pilot.Chase; Pilot.Chase = false;
        try
        {
            foreach (var (name, seats, free) in new[] { ("crew_capsule", 3, 12.0), ("lander_cabin", 2, 12.0) })
            {
                Vessels.Clear(); GasRooms.Reset(); int id = Id(name); var c = Cabin.Of(id); var v = New("Pod", 0); PutCabin(v, 0, 0, 0, name); v.Set(0, -1, 0, Id("battery"), 0, new BlockEntity(default, Id("battery"), DEFS[Id("battery")].State)); Vessels.Add(v);
                var e = v.Entity(0, 0, 0); var r = GasRooms.Form(e.Pos); var inf = VesselPhysics.Get(v); var seat = c.Seats[0];
                Check(r != null && !r.Leaking && r.Holes == 0 && r.Outside == 0 && c.Seats.Length == seats && c.Volume > free, $"{DEFS[id].Name}: {c.Cells.Count} cells, a closed room of {c.Volume:0.0} m3 ({r?.Describe() ?? "no room"}), {c.Seats.Length} seats");
                Check(inf.Pod == seat && Vessels.IsSeat(id, v.StateAt(seat.x, seat.y, seat.z)) && !Vessels.IsSeat(id, v.StateAt(0, 0, 0)), $"{DEFS[id].Name}: the ship is flown from the pilot's seat {seat}, its wall is no seat");
                Check(Math.Abs(v.Mass - Mass.OfBlock(id) - Mass.OfBlock(Id("battery"))) < 1, $"{DEFS[id].Name}: its mass counts once ({v.Mass:0} kg with a battery)");
                if (r == null) continue;

                // a new one comes full of air, that once: formed again (a hatch had been open) it has the outside's
                Check(Math.Abs(r.Bar - Atmosphere.Atm) < .001 && Math.Abs(r.C.PartialBar(Substance.O2, r.Volume) - .21) < .005, $"{DEFS[id].Name}: new, it is full of air: {r.Bar:0.000} bar"); GasRooms.Reset(); r = GasRooms.Form(e.Pos); Check(r != null && r.Mol < 1e-9, $"{DEFS[id].Name}: formed again in space it has none ({r?.Bar:0.000} bar)"); if (r == null) continue;
                // the air: from nothing to what one breathes, out of its bottles; the bottles lose what the room gained
                double o0 = e.Num("o2"), n0 = e.Num("n2"); Ticks(1800); double o2 = r.C.PartialBar(Substance.O2, r.Volume), kgO = r.C.G[Substance.O2] * Gas.MolarMass[Gas.Oxygen], kgN = r.C.G[Substance.N2] * Gas.MolarMass[Gas.Nitrogen];
                Check(Math.Abs(r.Bar - Atmosphere.Atm) < .02 && Math.Abs(o2 - .21) < .005 && Math.Abs(o0 - e.Num("o2") - kgO) < .02 && Math.Abs(n0 - e.Num("n2") - kgN) < .02, $"{DEFS[id].Name}: empty in space, it fills itself with air: {r.Bar:0.000} bar, {o2:0.000} of it oxygen, {o0 - e.Num("o2"):0.00} kg oxygen and {n0 - e.Num("n2"):0.00} kg nitrogen out of its bottles ({kgO:0.00} and {kgN:0.00} in the room)");
                Check(Math.Abs(r.Temp - CabinBehavior.Warm) < 2, $"{DEFS[id].Name}: and keeps it at {r.Temp - 273.15:0.0} C");
                // carbon dioxide breathed out is taken out
                r.C.G[Substance.CO2] += 5; r.C.Equilibrate(r.Volume); r.Write(r.C); double c0 = r.C.PartialBar(Substance.CO2, r.Volume); Ticks(24000); double c1 = r.C.PartialBar(Substance.CO2, r.Volume);
                Check(c0 > .005 && c1 < CabinBehavior.Clean * 1.1, $"{DEFS[id].Name}: the carbon dioxide breathed out is taken out of the air: {c0 * 1000:0.0} mbar to {c1 * 1000:0.0} in forty minutes");
                // power: the ship's battery fills its own; without any it stops
                var bat = v.Entity(0, -1, 0); BlockEntity E() => v.Entity(0, 0, 0); bat.SetNum("energy", BatteryBehavior.Capacity); E().SetNum("energy", CabinBehavior.Capacity(c) * .5); double e0 = E().Num("energy"), b0 = bat.Num("energy"); Ticks(300);
                Check(e0 - E().Num("energy") < .05 * (b0 - bat.Num("energy")) && b0 - bat.Num("energy") > .9 * E().Num("uses") * 30, $"{DEFS[id].Name}: on the ship's network the ship's battery carries its load: {b0 - bat.Num("energy"):0.000} E out of it in half a minute (it uses {E().Num("uses"):0.0000} E a second), its own {e0:0.0000} to {E().Num("energy"):0.0000} E");
                v.Set(0, -1, 0, 0); E().SetNum("energy", 0); r.C.G[Substance.O2] *= .8; r.C.Equilibrate(r.Volume); r.Write(r.C); double was = r.C.PartialBar(Substance.O2, r.Volume); Ticks(300);
                Check(Math.Abs(r.C.PartialBar(Substance.O2, r.Volume) - was) < .002 && E().Num("o2") > 1, $"{DEFS[id].Name}: without power it adds no oxygen ({was:0.000} bar stays {r.C.PartialBar(Substance.O2, r.Volume):0.000})");
                CabinBehavior.Fill(E(), c); Ticks(300);

                // sitting in it, in every seat, and up again: inside it
                P.on = true;
                foreach (var s in c.Seats)
                {
                    Pilot.Sit(v, s.x, s.y, s.z); bool sat = Pilot.Seated && Breathing.Room() == r; V3 eye = v.ToLocal(new V3(C.x, C.y, C.z)); Pilot.Follow(); eye = v.ToLocal(new V3(C.x, C.y, C.z)); bool eyeIn = c.Hollow(eye.X - .5, eye.Y, eye.Z - .5); Pilot.Leave(); V3 feet = v.ToLocal(P.p); bool inside = c.Hollow(feet.X - .5, feet.Y + .3, feet.Z - .5) && c.Hollow(feet.X - .5, feet.Y + 1.6, feet.Z - .5);
                    Check(sat && eyeIn && inside, $"{DEFS[id].Name}: seat {s}: sits in its air ({sat}), the eyes inside ({eyeIn}), up again one stands in it (feet at {feet.X - .5:0.00} {feet.Y:0.00} {feet.Z - .5:0.00}: {inside})");
                }
                P.on = false; P.ride = null;

                // the side hatch: opened in space the air goes out; shut, it fills again
                var door = v.Cells().First(q => q.id == id && Cabin.RoleOf(id, v.StateAt(q.x, q.y, q.z)) == Cabin.Role.Door && q.z == v.Cells().Where(w => w.id == id && Cabin.RoleOf(id, v.StateAt(w.x, w.y, w.z)) == Cabin.Role.Door).Min(w => w.z)); double kept = r.Bar;
                BEH[id].OnUse(v.At(door.x, door.y, door.z), id, v.StateAt(door.x, door.y, door.z)); bool asks = !CabinBehavior.IsOpen(E(), Cabin.DoorField); BEH[id].OnUse(v.At(door.x, door.y, door.z), id, v.StateAt(door.x, door.y, door.z)); bool opened = CabinBehavior.IsOpen(E(), Cabin.DoorField); Ticks(50); var r2 = GasRooms.All.Values.FirstOrDefault(q => q.Valve.V == v.Id); double left = r2?.Bar ?? 0;
                {   // the open leaf hangs on the wall: its hinge's edge is where it was shut (along the outside, below where the wall bends), the rest swung out clear of the hull
                    var cab = Cabin.Of(id); V3[] Leaf(bool open) => cab.Look(open, false).Where(q => q.Tex == "door").SelectMany(q => new[] { q.A, q.B, q.C, q.D }).ToArray(); var shut = Leaf(false); var wide = Leaf(true); double hx = shut.Max(q => q.X), gap = 0, into = 0; int hung = 0; double Out(V3 q) => Math.Sqrt((q.X - .5) * (q.X - .5) + (q.Z - .5) * (q.Z - .5)) - cab.R(q.Y);
                    for (int i = 0; i < shut.Length; i++) if (Math.Abs(shut[i].X - hx) < 1e-6 && Math.Abs(Out(shut[i])) < 1e-6 && cab.R(shut[i].Y) > cab.R(cab.Door1 * .8) - 1e-9) { gap = Math.Max(gap, (shut[i] - wide[i]).Len); hung++; } foreach (V3 q in wide) into = Math.Min(into, Out(q));
                    Check(hung > 0 && gap < .03 && into > -.05, $"{DEFS[id].Name}: its open side hatch hangs on its hinge ({gap * 100:0.0} cm off at most) and cuts {Math.Max(0, -into) * 100:0} cm into the hull");
                }
                Check(asks && opened && left < kept * .5, $"{DEFS[id].Name}: its side hatch asks a second time in space ({asks}), then opens ({opened}): the air goes, {kept:0.00} bar to {left:0.00}");
                CabinBehavior.Set(E(), Cabin.DoorField, false); Ticks(2400); r2 = CabinBehavior.Room(E());
                Check(r2 != null && !r2.Leaking && r2.Bar > .95, $"{DEFS[id].Name}: shut again it fills once more ({(r2 == null ? "no room" : $"{r2.Bar:0.00} bar")}, {E().Num("n2"):0.0} kg nitrogen left)");

                // docked nose to nose with another: that one's cabin is turned over, and still a cabin; the way through is open
                int hatch = Id("docking_hatch_1"); int topY = v.Cells().Where(q => q.id == id).Max(q => q.y) + 1; PutPart(v, 0, topY, 0, hatch, "up"); var w2 = New("Other", topY * 2 + 2.02, true); PutCabin(w2, 0, 0, 0, "lander_cabin", "east"); int ty = w2.Cells().Max(q => q.y) + 1; PutPart(w2, 0, ty, 0, hatch, "up");
                w2.Pos = v.ToWorld(new V3(0, topY + 1 + ty + 1, 1)); w2.Ex = v.Ex; w2.Ey = v.Ey * -1; w2.Ez = v.Ez * -1; Vessels.Add(w2); Ticks(20);
                var pv = VesselDocking.Ports(v).FirstOrDefault(); var pw = VesselDocking.Ports(w2).FirstOrDefault(); int before = Vessels.All.Count; double sum = v.Mass + w2.Mass; string why = "";
                Check(pv != null && pw != null && pv.Size == 1 && (pv.Face - pw.Face).Len < .1, $"{DEFS[id].Name}: 1 x 1 docking hatches on both noses, face to face ({(pv == null || pw == null ? "missing" : $"{(pv.Face - pw.Face).Len:0.00} m apart")})");
                for (int i = 0; i < 100 && Vessels.All.Count == before; i++) VesselDocking.Tick(.1); var both = Vessels.All.First(); Ticks(20); int lid = Id("lander_cabin");
                var mains = both.Cells().Where(q => Cabin.Of(q.id) is { } cc && both.Entity(q.x, q.y, q.z) != null).Select(q => both.At(q.x, q.y, q.z)).ToList();
                Check(Vessels.All.Count == before - 1 && Math.Abs(both.Mass - sum) < 1 && mains.Count == 2 && mains.All(q => { var l = new List<(BlockPos, int)>(); BlockActions.Parts(q, q.Id, q.State, l); return l.All(z => z.Item1.Id == q.Id) && GasRooms.Form(q) is { Leaking: false, Holes: 0 }; }), $"{DEFS[id].Name}: docked with a lander's cabin turned over: one ship of {both.Mass:0} kg, both cabins whole and closed{why}");
                if (mains.Count == 2 && Vessels.All.Count == before - 1)
                {
                    Ticks(1200); foreach (var q in mains) CabinBehavior.Set(BlockStates.EntityOrNew(q, q.Id), Cabin.TopField, true); foreach (var q in both.Cells().Where(q => q.id == hatch).ToList()) { var hp = both.At(q.x, q.y, q.z); BEH[hatch].OnUse(hp, hatch, hp.State); } Ticks(100);
                    var ra = CabinBehavior.Room(BlockStates.EntityOrNew(mains[0], mains[0].Id)); var rb = CabinBehavior.Room(BlockStates.EntityOrNew(mains[1], mains[1].Id));
                    Check(ra != null && ra == rb && !ra.Leaking && ra.Bar > .9, $"{DEFS[id].Name}: with the four hatches open the two are one room, {(ra == null ? "none" : $"{ra.Free:0} m3 of {ra.Bar:0.00} bar")} (the same: {ra == rb})");
                }

                // saved and loaded
                // (an engine on each: docked, the ship is flown by the one that pushes its way only)
                if (Directory.Exists(dir)) Directory.Delete(dir, true); int vid = both.Id; var eb = both.Entity(0, 0, 0); eb?.SetNum("o2", 12.5); int cells = both.Count; WorldSave.SaveTo(dir, "cabin"); Vessels.Clear(); GasRooms.Reset(); WorldSave.LoadInto(dir, restorePlayer: false); Ticks(30);
                var nv = Vessels.ById(vid); var ne = nv?.Entity(0, 0, 0); var nr = ne == null ? null : CabinBehavior.Room(ne);
                Check(nv != null && nv.Count == cells && ne != null && Math.Abs(ne.Num("o2") - 12.5) < .2 && nr != null && nr.Bar > .9, $"{DEFS[id].Name}: saved and loaded, it has its bottles ({ne?.Num("o2"):0.0} kg), its charge and its air ({(nr == null ? "no room" : $"{nr.Bar:0.00} bar")})");
                if (nv == null) continue;

                // apart again: the other's grid turned back, its cabin upright in it, where it was, with its air
                foreach (var q in nv.Cells().Where(q => q.id == hatch).ToList()) { var hp = nv.At(q.x, q.y, q.z); if (HatchBehavior.IsOpen(hp)) BEH[hatch].OnUse(hp, hatch, hp.State); } Ticks(100); var om = nv.Cells().First(q => q.id == lid && nv.Entity(q.x, q.y, q.z) != null && (q.x, q.y, q.z) != (0, 0, 0)); V3 whereW = nv.At(om.x, om.y, om.z).Center; CabinBehavior.Set(nv.Entity(om.x, om.y, om.z), Cabin.TopField, false); CabinBehavior.Set(nv.Entity(0, 0, 0), Cabin.TopField, false); Ticks(1200);
                int n1 = VesselDocking.Undock(nv); Ticks(20); var off = Vessels.All.FirstOrDefault(q => q.Get(0, 0, 0) == 0 && q.Name == "Other") ?? Vessels.All.FirstOrDefault(q => q.Name == "Other"); var oc = off?.Cells().FirstOrDefault(q => q.id == lid && off.Entity(q.x, q.y, q.z) != null) ?? default; var oe = off?.Entity(oc.x, oc.y, oc.z); var orr = oe == null ? null : CabinBehavior.Room(oe);
                Check(n1 == 1 && oe != null && BlockOrient.Of(off.StateAt(oc.x, oc.y, oc.z)) == 0 && M.Dot(off.Ey, M.Nrm(whereW)) < -.99 && (off.At(oc.x, oc.y, oc.z).Center - whereW).Len < .05 && orr != null && Math.Abs(orr.Bar - 1) < .1 && off.Entity(oc.x, oc.y, oc.z).Num("o2") > 1 && VesselPhysics.Get(off).Ports.Count == 1, $"{DEFS[id].Name}: undocked ({n1}{VesselDocking.UndockRefused}), the other one's grid is turned back to its own up, where it was ({(oe == null ? "gone" : $"{(off.At(oc.x, oc.y, oc.z).Center - whereW).Len:0.000} m")}), its air in it ({orr?.Bar:0.00} bar); vessels: {string.Join(", ", Vessels.All.Select(q => $"{q.Name} {q.Count} ({q.MinX}..{q.MaxX} {q.MinY}..{q.MaxY} {q.MinZ}..{q.MaxZ})"))}");
            }
        }
        finally { P.on = keepV; Pilot.Chase = chase; P.ride = null; if (Pilot.Seated) Pilot.Leave(); Vessels.Clear(); GasRooms.Reset(); try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
    }
}
