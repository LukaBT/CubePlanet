namespace CubePlanet;

/// <summary>Player state: position, velocity (horizontal + along gravity), flags. space: in free flight (out of a flying vessel), moving
/// with vel under gravity alone like a vessel (see PlayerPhysics.SpaceTick); ride: aboard a moving vessel, in its frame (Riding).</summary>
public class Plr
{
    public bool on = true, fly, gnd, wet, head, ready, core; public V3 p, vh, gv = new(0, 1, 0); public double vu; public int rf;
    public bool space; public V3 vel; public Kepler.Rail rail;
    /// <summary>Aboard this moving vessel (Riding): feet at local point lp, moving at lv (local, relative to the vessel).</summary>
    public Vessel ride; public V3 lp, lv;
}
