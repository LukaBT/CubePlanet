namespace CubePlanet;

public static partial class SelfTest
{
    // VESSELS.md section 22: the big station as a place to live and a ship. Built whole (as --demobigstation builds it): its ring has the
    // city (over a million blocks, signs, lifts at the spokes, a lake), one sealed room of air; its still part a hydrogen tank big enough for
    // 2,000 m/s of the whole station at the Nuclear Engine's Isp; lit, the engines push the ring and the still part as one, by the rocket
    // equation; the solar deck on the still part and the ring's heaters are one power network (through the slip rings and the spokes).
    static void StationTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        bool onWas = P.on;
        try
        {
            Vessels.Clear(); GasRooms.Reset(); Elevator.Cars.Clear(); P.on = false;
            double h = 50000; while (h < 1e6 && Atmosphere.Outside(R + h).Bar > 1e-9) h += 5000; h += 20000;
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)), along = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)));
            var b = DemoWorld.BuildBigStation(up, along, h, out string why);
            if (b == null) { Check(false, "the big station builds: " + why); return; }
            var ring = b.Ring; var sp = b.Spine;
            int Count(Vessel v, string n) { int id = Id(n), k = 0; foreach (var c in v.Cells()) if (c.id == id) k++; return k; }
            int signs = BlockStates.entities.Values.Count(e => e.Pos.V == ring.Id && SignBehavior.IsSign(e.BlockId) && e.Text.Length > 0);
            int lifts = Elevator.Cars.Values.Count(c => c.E.Pos.V == ring.Id && c.E.Num("car") > 0), water = Count(ring, "water");
            var room = GasRooms.All.Values.Where(r => r.Valve.V == ring.Id).OrderByDescending(r => r.CellCount).FirstOrDefault();
            Check(ring.Count > 1_000_000 && signs >= 30 && lifts >= 4 + 8 && water > 5000 && room != null && !room.Leaking && room.CellCount > 9_000_000 && Math.Abs(room.Bar - 1.013) < .01,
                  $"the big station's ring is a city: {ring.Count:N0} blocks, {signs} signs, {lifts} lifts (one at every spoke, one in every tower), {water:N0} cells of water, one room of {room?.CellCount:N0} cells at {room?.Bar:0.000} bar, sealed");
            // the drive
            var inf = VesselPhysics.Get(sp); int lh2 = TankPortBehavior.LiquidOf("liquid_hydrogen");
            var tank = inf.FuelPorts.Select(q => TankPortBehavior.Tank(sp.At(q.x, q.y, q.z))).FirstOrDefault(r => r != null && r.Holds == lh2);
            TankPortBehavior.Lumps(sp, inf.FuelPorts.Select(q => (q.x, q.y, q.z)));
            var nuke = DEFS[Id("nuclear_engine")].Vessel.Engine; double m0 = ring.Mass + sp.Mass, mp = TankPortBehavior.Kg(tank), dv = nuke.IspVac * VesselPart.G0 * Math.Log(m0 / (m0 - mp));
            int nukes = inf.Engines.Count(e => e.D == nuke);
            Check(tank != null && !tank.Leaking && dv >= DemoWorld.DeltaV && nukes == 16,
                  $"its still part carries {mp / 1e6:0.0} kt of liquid hydrogen for {nukes} Nuclear Engines: {dv:0} m/s for the whole station ({m0 / 1e6:0.0} kt full)");
            // power: the solar deck's batteries and the ring's heaters on one network
            for (int t = 0; t < 5; t++) BlockActions.Tick(.1);
            var bat = sp.Ents.Values.FirstOrDefault(e => e.BlockId == Id("battery")); var heat = ring.Ents.Values.FirstOrDefault(e => e.BlockId == Id("heater"));
            var motors = ring.Ents.Values.Where(e => e.BlockId == Id("elevator")).ToList();
            EnergyNet.NetOf.TryGetValue(bat?.Pos.Key ?? 0, out var deck);
            bool Same(BlockEntity e) => e != null && deck != null && EnergyNet.NetOf.TryGetValue(e.Pos.Key, out var n) && n == deck;
            int onDeck = motors.Count(Same);
            Check(Same(heat) && onDeck == motors.Count && motors.Count >= 12,
                  $"the still part's solar deck powers the ring through the slip rings and down the spokes: its heaters {(Same(heat) ? "on it" : "APART")}, {onDeck} of {motors.Count} lift motors on it");
            // a 20 s burn of the whole station
            double k0 = TankPortBehavior.Kg(tank); V3 r0 = StarPos(sp), v0 = StarVel(sp), rr0 = StarPos(ring), rv0 = StarVel(ring); double spin0 = b.RingSpin; V3 Both(V3 s, V3 r) => (s * sp.Mass + r * ring.Mass) / (sp.Mass + ring.Mass); V3 c0 = Both(r0, rr0), cv0 = Both(v0, rv0); // (their common middle: the nearer part is pulled down harder than the other)
            VesselSplit.Stage(sp); sp.Throttle = 1;
            for (int t = 0; t < 200; t++) { VesselPhysics.Tick(.1); BlockActions.Tick(.1); }
            sp.Throttle = 0; double used = k0 - TankPortBehavior.Kg(tank);
            V3 vs = StarVel(sp, 20), vr = StarVel(ring, 20); double dvAll = (Both(vs, vr) - Kepler.Propagate(c0, cv0, PlanetBody.Mu, 20).v).Len, apart = ((vs - vr) - (v0 - rv0)).Len;
            double dvT = nuke.IspVac * VesselPart.G0 * Math.Log(m0 / (m0 - used));
            Check(Math.Abs(used - 16 * nuke.MassFlow * 20) < .02 * used && apart < 1e-3 && dvAll > .95 * dvT && dvAll < 1.02 * dvT && Math.Abs(b.RingSpin - spin0) < 1e-3 * spin0,
                  $"lit 20 s, the engines burn {used / 1000:0.00} t of hydrogen and push the ring and the still part as one: {dvAll * 1000:0.0} mm/s, {apart * 1000:0.00} apart (rocket equation {dvT * 1000:0.0}); the ring keeps its spin ({Pilot.Rpm(b.RingSpin):0.000} rpm)");
        }
        finally { Vessels.Clear(); GasRooms.Reset(); Elevator.Cars.Clear(); P.on = onWas; }
    }
}
