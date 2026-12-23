using System.Collections;
using RedLoader;
using SonsSdk;

namespace Minimap;

// The whole island at 16 m, in 64 tiles of 512 m (one tile = one fog block). It is the full map, and the far ground
// under the minimap's detailed chunks. Built over a second of frames when the world loads.
public static class Island
{
    const int Q = 32;
    public sealed class Tile
    {
        public int Index;
        public Mesh Mesh;
        public Color32[] Base, Cols;
        public int[] TriCell;
        public bool FogDirty;
    }

    public static readonly List<Tile> Tiles = new();
    // Lake surfaces on the 16 m grid, sampled once (NaN: dry, 0: not sampled yet). The detailed chunks only look
    // for water where this grid found some nearby.
    static float[] _lake;
    static int GW => Fog.W + 1;
    static int _gen;
    public static bool Ready;

    public static void Clear()
    {
        _gen++;
        foreach (var t in Tiles) if (t.Mesh) Object.Destroy(t.Mesh);
        Tiles.Clear();
        _lake = null;
        Ready = false;
    }

    public static void Build()
    {
        Clear();
        Fill(_gen).RunCoro();
    }

    // After the trees are known: the forest tint goes in.
    public static void Rebuild() => Fill(++_gen).RunCoro();

    static IEnumerator Fill(int gen)
    {
        _lake ??= new float[(Fog.W + 1) * (Fog.H + 1)];
        var made = new List<Tile>();
        for (var bz = 0; bz < Fog.BH; bz++)
            for (var bx = 0; bx < Fog.BW; bx++)
            {
                if (gen != _gen || !World.T) yield break;
                var t = Tiles.FirstOrDefault(x => x.Index == bz * Fog.BW + bx) ?? new Tile { Index = bz * Fog.BW + bx };
                try { Make(t, bx, bz); }
                catch (Exception e) { Core.Err(e); }
                made.Add(t);
                if (!Tiles.Contains(t)) Tiles.Add(t);
                yield return null;
            }
        Ready = true;
        SaveLand();
        FullMap.Dirty();
        Hud.Dirty();
    }

    static byte[] _land;

    // Written once (the island does not change), the first time a world is drawn.
    static void SaveLand()
    {
        try
        {
            if (_land == null || File.Exists(SaveInfo.LandPath)) return;
            using var w = new BinaryWriter(File.Create(SaveInfo.LandPath));
            w.Write(Fog.BW);
            w.Write(Fog.BH);
            w.Write(_land);
        }
        catch (Exception e) { Core.Err(e); }
    }

    static readonly float[] _h = new float[(Q + 1) * (Q + 1)], _surf = new float[(Q + 1) * (Q + 1)];
    static readonly byte[] _wet = new byte[(Q + 1) * (Q + 1)];

    static void Make(Tile tile, int bx, int bz)
    {
        const float s = Fog.Cell;
        float x0 = World.Min.x + bx * Q * s, z0 = World.Min.y + bz * Q * s;
        var sea = World.Sea;
        for (var j = 0; j <= Q; j++)
            for (var i = 0; i <= Q; i++)
            {
                var k = j * (Q + 1) + i;
                float x = x0 + i * s, z = z0 + j * s;
                var h = World.Inside(x, z) ? World.H(x, z) : sea - 20;
                _h[k] = h;
                _wet[k] = 0;
                _surf[k] = h;
                if (h < sea) { _wet[k] = 1; _surf[k] = sea; }
                else if (LakeAt(bx * Q + i, bz * Q + j, x, h, z, out var w)) { _wet[k] = 2; _surf[k] = w; }
            }
        Bridge(_wet, _surf, _h, Q + 1);
        // Which cells are land (any corner above the sea), for the share of the island explored shown with a save.
        if (_land == null || _land.Length != Fog.BW * Fog.BH * Fog.BlockBytes) _land = new byte[Fog.BW * Fog.BH * Fog.BlockBytes];
        for (var j = 0; j < Q; j++)
            for (var i = 0; i < Q; i++)
            {
                int a = j * (Q + 1) + i, d = a + Q + 1;
                if (_wet[a] == 1 && _wet[a + 1] == 1 && _wet[d] == 1 && _wet[d + 1] == 1) continue;
                var bit = j * Q + i;
                _land[(bz * Fog.BW + bx) * Fog.BlockBytes + (bit >> 3)] |= (byte)(1 << (bit & 7));
            }
        var v = new List<Vector3>(Q * Q * 6);
        var c = new List<Color32>(Q * Q * 6);
        var t = new List<int>(Q * Q * 6);
        var cells = new List<int>(Q * Q * 2);
        for (var j = 0; j < Q; j++)
            for (var i = 0; i < Q; i++)
            {
                int a = j * (Q + 1) + i, b = a + 1, d = a + Q + 1, e = d + 1;
                // Past the island's edge (the last tiles overhang it): the nearest edge cell's fog.
                var cell = Fog.W > 0 ? Mathf.Min(bz * Q + j, Fog.H - 1) * Fog.W + Mathf.Min(bx * Q + i, Fog.W - 1) : -1;
                Tri(x0, z0, a, d, e, v, c, t);
                Tri(x0, z0, a, e, b, v, c, t);
                cells.Add(cell);
                cells.Add(cell);
            }
        var m = tile.Mesh ? tile.Mesh : new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapIsland" };
        m.Clear();
        m.vertices = v.ToArray();
        tile.Base = c.ToArray();
        tile.Cols = (Color32[])tile.Base.Clone();
        tile.TriCell = cells.ToArray();
        Fogging(tile);
        m.colors32 = tile.Cols;
        m.triangles = t.ToArray();
        m.RecalculateBounds();
        tile.Mesh = m;
    }

    static bool LakeAt(int gx, int gz, float x, float h, float z, out float surface)
    {
        surface = h;
        if (_lake == null || gx > Fog.W || gz > Fog.H || !World.Inside(x, z)) return false;
        var k = gz * GW + gx;
        if (_lake[k] == 0) _lake[k] = World.Lake(x, h, z, out var s) ? s : float.NaN;
        if (float.IsNaN(_lake[k])) return false;
        surface = _lake[k];
        return true;
    }

    // Whether the detailed chunks should look for a lake at this point: the 16 m grid has water at one of the four
    // corners around it, or has not been sampled there yet.
    public static bool MaybeLake(float x, float z)
    {
        if (_lake == null) return true;
        var fx = (x - World.Min.x) / Fog.Cell;
        var fz = (z - World.Min.y) / Fog.Cell;
        int x0 = (int)Math.Floor(fx), z0 = (int)Math.Floor(fz);
        for (var dz = -1; dz <= 2; dz++)
            for (var dx = -1; dx <= 2; dx++)
            {
                int gx = x0 + dx, gz = z0 + dz;
                if (gx < 0 || gz < 0 || gx > Fog.W || gz > Fog.H) continue;
                var v = _lake[gz * GW + gx];
                if (v == 0 || !float.IsNaN(v)) return true;
            }
        return false;
    }

    // A thin stream is narrower than the grid, so only some points land in it and it shows as loose blue dots. A dry
    // point with stream water on two opposite sides joins them, so the stream reads as one line.
    public static void Bridge(byte[] wet, float[] surf, float[] h, int n)
    {
        for (var j = 1; j < n - 1; j++)
            for (var i = 1; i < n - 1; i++)
            {
                var k = j * n + i;
                if (wet[k] != 0) continue;
                int p = -1, q = -1;
                if (wet[k - 1] == 2 && wet[k + 1] == 2) { p = k - 1; q = k + 1; }
                else if (wet[k - n] == 2 && wet[k + n] == 2) { p = k - n; q = k + n; }
                else if (wet[k - n - 1] == 2 && wet[k + n + 1] == 2) { p = k - n - 1; q = k + n + 1; }
                else if (wet[k - n + 1] == 2 && wet[k + n - 1] == 2) { p = k - n + 1; q = k + n - 1; }
                // Not over a ridge between two pools.
                if (p < 0 || h[k] > (surf[p] + surf[q]) / 2 + 3) continue;
                wet[k] = 3; // marked, so a filled point never bridges the next one
                surf[k] = Math.Max(h[k], (surf[p] + surf[q]) / 2);
            }
        // Two dry points in a row between stream water: both join in.
        int[] dxs = { 1, 0, 1, 1 }, dzs = { 0, 1, 1, -1 };
        for (var j = 0; j < n; j++)
            for (var i = 0; i < n; i++)
                for (var r = 0; r < 4; r++)
                {
                    int dx = dxs[r], dz = dzs[r];
                    int i0 = i - dx, j0 = j - dz, i3 = i + 2 * dx, j3 = j + 2 * dz;
                    if (i0 < 0 || j0 < 0 || j0 >= n || i3 >= n || j3 < 0 || j3 >= n) continue;
                    int k = j * n + i, k1 = k + dz * n + dx, p = j0 * n + i0, q = j3 * n + i3;
                    if (wet[k] != 0 || wet[k1] != 0 || wet[p] != 2 || wet[q] != 2) continue;
                    var mid = (surf[p] + surf[q]) / 2;
                    if (h[k] > mid + 3 || h[k1] > mid + 3) continue;
                    wet[k] = wet[k1] = 3;
                    surf[k] = Math.Max(h[k], mid);
                    surf[k1] = Math.Max(h[k1], mid);
                }
        for (var k = 0; k < n * n; k++)
            if (wet[k] == 3) wet[k] = 2;
        // A lone point of stream water with nothing around it is a dot, not a stream: leave it dry.
        for (var j = 1; j < n - 1; j++)
            for (var i = 1; i < n - 1; i++)
            {
                var k = j * n + i;
                if (wet[k] != 2) continue;
                var near = false;
                for (var dz = -1; dz <= 1 && !near; dz++)
                    for (var dx = -1; dx <= 1; dx++)
                        if ((dx != 0 || dz != 0) && wet[k + dz * n + dx] != 0) { near = true; break; }
                if (!near) { wet[k] = 0; surf[k] = h[k]; }
            }
    }

    static Vector3 V(float x0, float z0, int k, bool flat, float level) =>
        World.V(x0 + k % (Q + 1) * Fog.Cell, flat ? level : Math.Max(_h[k], World.Sea - 0.3f), z0 + k / (Q + 1) * Fog.Cell);

    static float Own(int k) => _wet[k] > 0 ? Math.Max(_surf[k], _h[k]) : Math.Max(_h[k], World.Sea - 0.3f);

    static void Tri(float x0, float z0, int a, int b, int d, List<Vector3> v, List<Color32> cl, List<int> t)
    {
        var wet = (_wet[a] > 0 ? 1 : 0) + (_wet[b] > 0 ? 1 : 0) + (_wet[d] > 0 ? 1 : 0);
        var water = wet >= 2;
        var level = water ? Math.Max(_wet[a] > 0 ? _surf[a] : -1e5f, Math.Max(_wet[b] > 0 ? _surf[b] : -1e5f, _wet[d] > 0 ? _surf[d] : -1e5f)) : 0;
        // Streams and lake shores: each corner at its own height (on the ground, never hanging in flat steps), and the
        // water's blue fading to the bank across the triangle, so a stream reads as a soft line instead of a sawtooth.
        var blend = _wet[a] == 2 || _wet[b] == 2 || _wet[d] == 2;
        if (blend) water = false;
        var pa = blend ? V(x0, z0, a, true, Own(a)) : V(x0, z0, a, water, level);
        var pb = blend ? V(x0, z0, b, true, Own(b)) : V(x0, z0, b, water, level);
        var pd = blend ? V(x0, z0, d, true, Own(d)) : V(x0, z0, d, water, level);
        var n = World.UpNormal(pa, pb, pd);
        var mid = World.V((pa.x + pb.x + pd.x) / 3, (pa.y + pb.y + pd.y) / 3, (pa.z + pb.z + pd.z) / 3);
        Color32 col;
        if (water)
        {
            var lake = _wet[a] == 2 || _wet[b] == 2 || _wet[d] == 2;
            var depth = level - (_h[a] + _h[b] + _h[d]) / 3;
            col = World.Lit(lake ? World.LakeColour : World.Mix(World.ShallowSea, World.DeepSea, depth / 10f), World.V(0, 1, 0), 0.05f);
        }
        else col = World.Lit(World.Ground(mid.y, n, Trees.Wooded(mid.x, mid.z) * 1.15f), n, 0.55f);
        var s = v.Count;
        v.Add(pa); v.Add(pb); v.Add(pd);
        if (blend)
        {
            var w = World.Lit(World.LakeColour, World.V(0, 1, 0), 0.05f);
            cl.Add(_wet[a] > 0 ? w : col); cl.Add(_wet[b] > 0 ? w : col); cl.Add(_wet[d] > 0 ? w : col);
        }
        else { cl.Add(col); cl.Add(col); cl.Add(col); }
        t.Add(s); t.Add(s + 1); t.Add(s + 2);
    }

    static void Fogging(Tile tile)
    {
        for (var i = 0; i < tile.TriCell.Length; i++)
        {
            var cell = tile.TriCell[i];
            var seen = cell < 0 ? Fog.Off : Fog.Seen(cell % Fog.W, cell / Fog.W);
            for (var q = i * 3; q < i * 3 + 3; q++) tile.Cols[q] = seen ? tile.Base[q] : World.Fogged(tile.Base[q]);
        }
    }

    public static void FogDirty(float x, float z)
    {
        int bx = Fog.CellX(x) / Fog.Block, bz = Fog.CellZ(z) / Fog.Block;
        var i = bz * Fog.BW + bx;
        foreach (var t in Tiles) if (t.Index == i) { t.FogDirty = true; break; }
    }

    public static void FogDirtyAll()
    {
        foreach (var t in Tiles) t.FogDirty = true;
    }

    // Repaints up to n tiles whose fog changed. Returns true when something was repainted.
    public static bool Repaint(int n)
    {
        var any = false;
        foreach (var t in Tiles)
        {
            if (n <= 0) break;
            if (!t.FogDirty || !t.Mesh) continue;
            t.FogDirty = false;
            Fogging(t);
            t.Mesh.colors32 = t.Cols;
            n--;
            any = true;
        }
        return any;
    }
}
