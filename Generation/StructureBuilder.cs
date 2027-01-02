namespace CubePlanet;

/// <summary>Collects the blocks of a building as (x, z, y, block | state shifted by 16) from its anchor column; 0 makes air.</summary>
public class Sb
{
    public List<int> L = new(); /** <summary>The columns it stands on.</summary> */ public readonly HashSet<(int x, int z)> On = new();
    public int[] m = { 1000000000, -1000000000, 1000000000, -1000000000, 1000000000, -1000000000 };
    public void Put(int x, int y, int z, int v)
    {
        L.Add(x); L.Add(z); L.Add(y); L.Add(v);
        if (x < m[0]) m[0] = x; if (x > m[1]) m[1] = x;
        if (z < m[2]) m[2] = z; if (z > m[3]) m[3] = z;
        if (y < m[4]) m[4] = y; if (y > m[5]) m[5] = y;
    }
}
