using System.Runtime.CompilerServices;

namespace CubePlanet;

/// <summary>
/// Where a machine that makes a liquid propellant puts it (<see cref="LiquefierBehavior"/>, <see cref="SabatierBehavior"/>): into the rocket tanks its liquid pipes reach, as fuel lines do (tank blocks, the
/// rooms of Tank Ports set to that propellant), to the brim, on the ground or aboard; else into a tank by its valve, in whole units, the rest waiting in the machine (its number "carry").
/// </summary>
public static class LiquidLines
{
    sealed class Lines { public int Left; public readonly List<BlockPos> Ports = new(), Blocks = new(); }
    static readonly ConditionalWeakTable<BlockEntity, Lines> known = new();
    static bool Conducts(int id) => id > 0 && DEFS[id] is { } d && (d.Vessel?.Tank != null || d.Vessel is { DockingPort: true } || VesselPhysics.IsFuelLine(id) || BEH[id] is TankPortBehavior or HullFrameBehavior || VesselPhysics.IsFeedthrough(id));
    /// <summary>The rocket tanks its pipes reach (looked up anew every two seconds).</summary>
    static Lines Reach(BlockEntity e)
    {
        var l = known.GetOrCreateValue(e); double now = Kinetics.Clock; int t = (int)Math.Floor(now / 2) + 1; if (l.Left == t) return l; l.Left = t; l.Ports.Clear(); l.Blocks.Clear();
        var seen = new HashSet<long> { e.Pos.Key }; var q = new Queue<BlockPos>(); q.Enqueue(e.Pos); var touch = new List<(BlockPos n, int face)>();
        while (q.Count > 0 && seen.Count < 200000)
        {
            var p = q.Dequeue(); if (p.Key != e.Pos.Key) { int id = p.Id; if (BEH[id] is TankPortBehavior) l.Ports.Add(p); else if (DEFS[id].Vessel?.Tank != null) l.Blocks.Add(p); }
            p.Touching(touch); foreach (var (n, _) in touch) if (n.Loaded && Conducts(n.Id) && seen.Add(n.Key)) q.Enqueue(n);
        }
        return l;
    }
    static double FillOf(BlockPos p, BlockDefinition d) => BlockStates.Entity(p)?.Num("fill") ?? d.State.Find("fill")?.DefNumber ?? 0;
    /// <summary>The tanks of Tank Ports that take this liquid.</summary>
    static IEnumerable<GasRoom> Rooms(Lines l, string liquid)
    {
        int liq = GameAssets.BlockReg.Id(liquid); var seen = new HashSet<GasRoom>(); foreach (var p in l.Ports) if (BEH[p.Id] is TankPortBehavior && TankPortBehavior.Tank(p) is { Cells: not null, Leaking: false } r && r.AcceptsLiquid(liq) && BlockStates.Entity(p) is { } pe && TankPortBehavior.Prop(pe) == liquid && seen.Add(r)) yield return r;
    }
    /// <summary>A tank by its valve that takes this liquid (a Tank Port says itself what it takes: Rooms); not the one another liquid goes to.</summary>
    public static GasRoom Pool(BlockEntity e, string liquid, GasRoom but = null) => WaterMachines.PoolAround(e, GameAssets.BlockReg.Id(liquid), r => r != but && BEH[r.Valve.Id] is not TankPortBehavior);
    /// <summary>Kg in a unit of a room's liquid.</summary>
    public static double Unit(string liquid) => GasRoom.Unit * LiquidDensity[GameAssets.BlockReg.Id(liquid)];
    /// <summary>How much more fits into the rocket tanks it reaches (kg).</summary>
    public static double RocketKg(BlockEntity e, string liquid)
    {
        var l = Reach(e); double kg = 0; foreach (var p in l.Blocks) if (DEFS[p.Id]?.Vessel?.Tank is { } t && t.Propellant == liquid) kg += Math.Max(0, t.Capacity - FillOf(p, DEFS[p.Id]));
        foreach (var r in Rooms(l, liquid)) kg += Math.Max(0, r.Free / GasRoom.Unit - r.Water) * Unit(liquid); return kg;
    }
    /// <summary>How much of a liquid there is in all it reaches: rocket tanks, Tank Ports, a tank by its valve (kg).</summary>
    public static double Has(BlockEntity e, string liquid)
    {
        var l = Reach(e); double kg = 0; foreach (var p in l.Blocks) if (DEFS[p.Id]?.Vessel?.Tank is { } t && t.Propellant == liquid) kg += FillOf(p, DEFS[p.Id]); foreach (var r in Rooms(l, liquid)) kg += r.Water * Unit(liquid); return kg;
    }
    /// <summary>So much of it out of them; what there was (kg).</summary>
    public static double Take(BlockEntity e, string liquid, double kg)
    {
        var l = Reach(e); double left = kg; foreach (var p in l.Blocks)
        {
            if (left <= 1e-12) break; if (DEFS[p.Id]?.Vessel?.Tank is not { } t || t.Propellant != liquid) continue; double was = FillOf(p, DEFS[p.Id]), q = Math.Min(left, was); if (q <= 0) continue; BlockStates.EntityOrNew(p, p.Id).SetNum("fill", was - q); if (p.V != 0) p.Vessel?.AdjustMass(p.X, p.Y, p.Z, -q); left -= q;
        }
        foreach (var r in Rooms(l, liquid)) { if (left <= 1e-12) break; double q = Math.Min(left, r.Water * Unit(liquid)); r.Water -= q / Unit(liquid); left -= q; } return kg - left;
    }
    static double PoolKg(BlockEntity e, GasRoom pool, string liquid, string carry) => pool == null ? 0 : Math.Max(0, pool.LiquidRoom() * Unit(liquid) - e.Num(carry));
    /// <summary>How much more fits into all it reaches (kg).</summary>
    public static double RoomKg(BlockEntity e, string liquid, string carry) => RocketKg(e, liquid) + PoolKg(e, Pool(e, liquid), liquid, carry);
    /// <summary>The liquid goes there, rocket tanks first. What found no place (kg).</summary>
    public static double Pour(BlockEntity e, string liquid, double kg, string carry)
    {
        var l = Reach(e); int liq = GameAssets.BlockReg.Id(liquid); double unit = Unit(liquid);
        foreach (var p in l.Blocks)
        {
            if (kg <= 1e-9) return 0; if (DEFS[p.Id]?.Vessel?.Tank is not { } t || t.Propellant != liquid) continue; double was = FillOf(p, DEFS[p.Id]), put = Math.Min(kg, t.Capacity - was); if (put <= 0) continue;
            BlockStates.EntityOrNew(p, p.Id).SetNum("fill", was + put); if (p.V != 0) p.Vessel?.AdjustMass(p.X, p.Y, p.Z, put); kg -= put;
        }
        foreach (var r in Rooms(l, liquid)) { if (kg <= 1e-9) return 0; double put = Math.Min(kg / unit, r.Free / GasRoom.Unit - r.Water); if (put <= 0) continue; if (r.Water < 1e-9) r.Write(new Contents()); r.Liquid = liq; r.Water += put; kg -= put * unit; }
        return kg <= 1e-9 ? 0 : Fill(e, Pool(e, liquid), liquid, kg, carry);
    }
    /// <summary>Into a room by its valve: whole units, the rest waits. What found no place (kg).</summary>
    public static double Fill(BlockEntity e, GasRoom pool, string liquid, double kg, string carry)
    {
        double take = Math.Min(kg, PoolKg(e, pool, liquid, carry)); if (take <= 0) return kg; double unit = Unit(liquid), have = e.Num(carry) + take; int n = (int)Math.Floor(have / unit + 1e-9); if (n > 0) have -= pool.PutLiquid(n, GameAssets.BlockReg.Id(liquid)) * unit; e.SetNum(carry, Math.Max(0, have)); return kg - take;
    }
}
