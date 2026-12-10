namespace CubePlanet;

public static partial class SelfTest
{
    // Thermostat and radiators (VESSELS.md section 27): a sealed cabin in orbit with a battery, a thermostat and two heaters touching on its
    // floor and nine radiators in its wall (one face each to space). The thermostat runs the heaters to hold its target (what the hull loses,
    // plus a trim toward it), turns them off when the room is too warm and, with radiators, takes the heat out through them; a heater with
    // no thermostat on its network keeps its own.
    static void ThermostatTest()
    {
        int Id(string n) => GameAssets.BlockReg.Id(n);
        int wallId = Id("tank_wall"), valveId = Id("valve"), heaterId = Id("heater"), thermoId = Id("thermostat"), radId = Id("radiator"), batId = Id("battery");
        BlockEntity bat = null; double extra = 0; // W put into the room by "other machines" each step (a stand-in)
        GasRoom room = null;
        void Ticks(int n) { for (int i = 0; i < n; i++) { if (bat != null && i % 10 == 0) bat.SetNum("energy", BatteryBehavior.Capacity); if (room != null) room.HeatIn += extra * .1; BlockActions.Tick(.1); } }
        double u0 = GasRooms.HullU;
        try
        {
            Vessels.Clear(); GasRooms.Reset(); ThermostatBehavior.Reset();
            var v = new Vessel { Name = "Warm Cabin", Asleep = true, Sas = false };
            V3 up = M.Nrm(new V3(C.x, C.y, C.z)); v.Ey = up; v.Ex = M.Nrm(M.Cross(up, Math.Abs(up.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0))); v.Ez = M.Cross(v.Ex, v.Ey);
            v.Pos = up * (R * 3);
            for (int x = 0; x <= 8; x++) for (int y = 0; y <= 8; y++) for (int z = 0; z <= 8; z++)
                        if (x == 0 || x == 8 || y == 0 || y == 8 || z == 0 || z == 8) v.Set(x, y, z, wallId);
            void Put(int x, int y, int z, int id) => v.Set(x, y, z, id, 0, new BlockEntity(default, id, DEFS[id].State));
            Put(8, 4, 4, valveId); Put(1, 1, 4, batId); Put(1, 1, 5, thermoId); Put(2, 1, 4, heaterId); Put(3, 1, 4, heaterId);
            Vessels.Add(v);
            room = GasRooms.Form(v.At(8, 4, 4)); room?.SetAir(1); Ticks(20);
            room = GasRooms.Of(v.At(8, 4, 4));
            bat = BlockStates.EntityOrNew(v.At(1, 1, 4), batId); var th = BlockStates.EntityOrNew(v.At(1, 1, 5), thermoId);
            var h1 = BlockStates.EntityOrNew(v.At(2, 1, 4), heaterId); var h2 = BlockStates.EntityOrNew(v.At(3, 1, 4), heaterId);
            if (room == null || room.Leaking || th == null) { Check(false, "the thermostat cabin is a sealed room with a thermostat"); return; }
            double cap = room.HeatCap, hMax = 2 * HeaterBehavior.Power(heaterId) * WaterMachines.JoulesPerE;

            // ---- holding 25 C: from 24.95 C it warms to 25 and then gives what the hull loses
            th.SetNum("target_c", 25); room.Temp = 298.10; Ticks(30);
            double f0 = th.Num("heat_f"); bool runs = ThermostatBehavior.Of(h1) != null && ThermostatBehavior.Of(h2) != null;
            Ticks(6000);
            double trim = cap * (298.15 - room.Temp) / 600, wantW = room.HeatOutW + trim; // (it closes in on the target over about 10 min)
            Check(runs && f0 > 0 && f0 < 1 && Math.Abs(room.Temp - 298.15) < .025 && room.Temp < 298.15 && Math.Abs(room.HeaterInW - wantW) < .1 * wantW && th.Num("n_heat") == 2,
                  $"a thermostat set to 25 C runs the two heaters on its network ({hMax / 1e3:0.0} kW): {f0:P0} of them at 24.95 C, then after 10 min the room is at {room.Temp - 273.15:0.000} C, the heaters giving {UI.Watts(room.HeaterInW)}: the {UI.Watts(room.HeatOutW)} its hull loses and {UI.Watts(trim)} to close in ({cap / 1e6:0} MJ a kelvin)");
            Check(th.Pos.Id == thermoId && new ThermostatBehavior().UiText(th, "status").StartsWith("HOLDING"), $"its screen says: {new ThermostatBehavior().UiText(th, "status")}");

            // ---- too warm, no radiators: the heaters go off, it cools only through the hull
            room.Temp = 300.15; Ticks(30);
            string st = new ThermostatBehavior().UiText(th, "status");
            Check(th.Num("heat_f") == 0 && th.Num("cool_f") == 0 && room.HeaterInW == 0 && st.Contains("NO RADIATORS"), $"at 27 C the heaters stay off and with no radiators it says so: {st}");

            // ---- radiators: nine in the wall by the battery, a face each to space
            for (int y = 1; y <= 3; y++) for (int z = 3; z <= 5; z++) Put(0, y, z, radId);
            Ticks(30); room = GasRooms.Of(v.At(8, 4, 4));
            var rad = BlockStates.EntityOrNew(v.At(0, 2, 4), radId); double radW = RadiatorBehavior.Capacity(rad, 300.15) * 9;
            double tA = room.Temp; Ticks(100); double fell = tA - room.Temp;
            Check(!room.Leaking && RadiatorBehavior.Faces(rad) == 1 && th.Num("n_rad") == 9 && th.Num("cool_f") > .99 && Math.Abs(room.CoolW - radW) < .02 * radW && fell > .9 * (radW + room.HeatOutW) * 10 / cap,
                  $"nine radiators in its wall, one face each open to space: the room stays sealed, they take out {UI.Watts(room.CoolW)} at 27 C ({UI.Watts(radW / 9)} each, emissivity 0.9 against a 150 K sky), the heaters off; in 10 s it cooled {fell * 1000:0.00} mK");

            // ---- holding against machines putting in more than the hull loses: the radiators take the rest
            extra = 2000; th.SetNum("target_c", 25); room.Temp = 298.17; Ticks(6000);
            double wantC = extra - room.HeatOutW + cap * (room.Temp - 298.15) / 600;
            Check(Math.Abs(room.Temp - 298.15) < .025 && room.HeaterInW == 0 && Math.Abs(room.CoolW - wantC) < .1 * wantC && th.Num("cool_f") > 0 && th.Num("cool_f") < 1,
                  $"machines putting 2 kW into it: the thermostat holds {room.Temp - 273.15:0.000} C with the radiators at {th.Num("cool_f"):P0} taking {UI.Watts(room.CoolW)} (the hull {UI.Watts(room.HeatOutW)})");
            extra = 0;

            // ---- a radiator inside the room has no face to space
            Put(6, 1, 4, radId); Ticks(30); var inner = BlockStates.EntityOrNew(v.At(6, 1, 4), radId);
            Check(RadiatorBehavior.Faces(inner) == 0 && RadiatorBehavior.Capacity(inner, 300) == 0, "a radiator standing inside the room has no face open to space: it takes nothing out");
            v.Set(6, 1, 4, 0);

            // ---- switched off: everything on its network idle; taken away: the heaters keep their own thermostats (20 C)
            th.SetNum("on", 0); room.Temp = 288.15; Ticks(30);
            Check(room.HeaterInW == 0 && room.CoolW == 0, "switched off, the thermostat keeps its heaters and radiators idle (the room at 15 C)");
            v.Set(1, 1, 5, 0); Ticks(30);
            Check(ThermostatBehavior.Of(h1) == null && room.HeaterInW > .9 * hMax, $"with the thermostat taken away the heaters keep their own thermostats again (20 C): {UI.Watts(room.HeaterInW)} into the room at 15 C");
        }
        finally
        {
            GasRooms.HullU = u0; Vessels.Clear(); GasRooms.Reset(); ThermostatBehavior.Reset();
        }
    }
}
