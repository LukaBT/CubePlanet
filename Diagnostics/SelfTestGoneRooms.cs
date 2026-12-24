using static CubePlanet.World;
using static CubePlanet.PlayerPhysics;

namespace CubePlanet;

public static partial class SelfTest
{
    /// <summary>A vessel with rooms and tanks that is gone from one moment to the next (blown up, broken to the last block, tidied away as a crumb, lost): the game goes on, and its rooms go with it.</summary>
    static void GoneRoomsTest()
    {
        bool wasOn = P.on; try
        {
            World.InitWorldData(300000, 1337); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; WorldSave.ResetWorldState(); Vessels.Clear(); GasRooms.Reset(); P.on = false; V3 up = M.Nrm(new V3(.3, .5, .8)), along = M.Nrm(M.Cross(new V3(0, 1, 0), up));
            void Run(double secs) { for (double t = 0; t < secs; t += .1) BlockActions.Tick(.1); }
            (Vessel v, int rooms) New(string n) { Hangar.Raw(Hangar.Find("Car"), up * -1, along); /* (far off, something else that goes on: where there is nothing, nothing ticks) */ var v = Hangar.Raw(Hangar.Find(n), up, along)[0]; Run(1.2); return (v, GasRooms.All.Values.Count(r => r.Valve.V == v.Id)); }
            string Try(string how, Action<Vessel> gone)
            {   // at every tenth of the second the heat is reckoned in
                int had = 0; for (int k = 0; k < 10; k++) { var (v, rooms) = New("Crew Rocket"); had = rooms; Run(k * .1 + .05); int id = v.Id; try { gone(v); Run(2.5); } catch (Exception e) { return $"{how}: {e.GetType().Name} {e.Message}"; } if (GasRooms.All.Values.Any(r => r.Valve.V == id)) return $"{how}: its rooms are still there{(Vessels.ById(id) is { } still ? $", and it itself (at {still.ToWorld(still.CoM).X:0}, {still.Vel.X:0.0} m/s)" : "")}"; Vessels.Clear(); GasRooms.Reset(); }
                return had > 0 ? null : $"{how}: it had no rooms";
            }
            var bad = new[] { Try("taken out", v => Vessels.Remove(v)), Try("broken to the last block", v => VesselSplit.Break(v, v.Cells().Select(c => (c.x, c.y, c.z)).ToList())), Try("its place no number", v => { v.Asleep = false; v.Vel = new V3(double.NaN, 0, 0); VesselPhysics.Tick(.1); }) }.Where(s => s != null).ToList();
            Check(bad.Count == 0, $"a rocket with its tanks and cabin gone from one moment to the next, three ways: the game goes on, its rooms gone with it{(bad.Count > 0 ? ": " + string.Join("; ", bad) : "")}");
            // ---- a rocket that comes down hard, on real ground: broken, its crumbs tidied away
            bool field = false; V3 land = default; for (int i = 0; i < 4000 && !field; i++) { land = LandingSite.Find(.03 + .004 * (i % 60), i * .37) is { Ok: true, Rough: < 4, Alt: > 3 } s ? s.Top : default; field = land.Len > 0 && DemoWorld.FieldSite(M.Nrm(land), 60, 60, 12); } Check(field, "a field to fall on"); if (!field) return;
            string broke = null; int pieces = 0, blocks = 0; foreach (string n in new[] { "Crew Rocket", "Moon Rocket" }) { Vessels.Clear(); GasRooms.Reset(); V3 u = M.Nrm(land), a = M.Nrm(M.Cross(new V3(0, 1, 0), u)); var v = Hangar.Find(n).Build(new Hangar.Pose(land + u * 60, M.Cross(u, a * -1), u, a * -1, 1000))[0]; v.Asleep = false; v.Vel = u * -160 + a * 30; blocks = v.Count; try { for (int i = 0; i < 300; i++) { VesselPhysics.Tick(.05); BlockActions.Tick(.05); } } catch (Exception e) { broke = $"{n}: {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"; } pieces += Vessels.All.Count; }
            Check(broke == null && pieces > 2 && !GasRooms.All.Values.Any(r => r.Valve.V != 0 && Vessels.ById(r.Valve.V) == null), $"two rockets into the ground at 160 m/s: {pieces} pieces left, the game goes on {broke}");
            // ---- the weather asked for at no place at all: no crash
            bool calm = true; try { Climate.At(new V3()); Climate.At(new V3(double.NaN, 0, 1)); } catch { calm = false; } Check(calm, "the weather of no place at all is asked for without harm");
        }
        finally { P.on = wasOn; Vessels.Clear(); GasRooms.Reset(); WorldSave.ResetWorldState(); World.chunks.Clear(); World.chunkMap.Clear(); World.InitWorldData(1200, 1337, 1); ChunkGenerator.mainTid = Environment.CurrentManagedThreadId; }
    }
}
