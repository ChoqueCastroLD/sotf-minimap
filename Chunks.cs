using System.Diagnostics;
using UnityEngine.Rendering;

namespace Minimap;

// The detailed map near the player: 128 m squares of ground (8 m low-poly triangles, flat water) and trees, built
// when the view first reaches them, a little each frame, and repainted only when something in them changed.
public static class Chunks
{
    public const float Size = 128, Step = 8;
    const int N = 16;

    public sealed class Chunk
    {
        public int Key, X, Z;
        public Mesh Ground, Wood;
        public Color32[] Base, Cols;
        public Vector3[] Verts;
        public int[] TriCell;
        public bool FogDirty, TreesDirty, HasTrees;
        public float Used;
    }

    static readonly Dictionary<int, Chunk> _all = new();
    public static readonly List<Chunk> Visible = new();
    static readonly List<int> _queue = new();
    static Vector2 _center;
    static float _radius;
    public static float BuildMs, MaxBuildMs, GroundMs, TreeMs;
    public static int TreeVerts => Visible.Sum(c => c.Wood ? c.Wood.vertexCount : 0);
    public static int Built;

    public static int KeyAt(float x, float z) => Key((int)Math.Floor(x / Size), (int)Math.Floor(z / Size));
    static int Key(int cx, int cz) => (cz + 128) * 256 + cx + 128;

    public static void Clear()
    {
        foreach (var c in _all.Values) Free(c);
        _all.Clear();
        Visible.Clear();
        _queue.Clear();
    }

    static void Free(Chunk c)
    {
        if (c.Ground) Object.Destroy(c.Ground);
        if (c.Wood) Object.Destroy(c.Wood);
    }

    // The map wants the ground within r of (x, z): those already built are listed in Visible, the rest are queued.
    public static void Want(float x, float z, float r)
    {
        _center = new Vector2(x, z);
        _radius = r;
        Visible.Clear();
        _queue.Clear();
        int x0 = Mathf.FloorToInt((x - r) / Size), x1 = Mathf.FloorToInt((x + r) / Size);
        int z0 = Mathf.FloorToInt((z - r) / Size), z1 = Mathf.FloorToInt((z + r) / Size);
        var now = Time.unscaledTime;
        for (var cz = z0; cz <= z1; cz++)
            for (var cx = x0; cx <= x1; cx++)
            {
                var k = Key(cx, cz);
                if (_all.TryGetValue(k, out var c))
                {
                    c.Used = now;
                    if (c.Ground) Visible.Add(c);
                }
                else _queue.Add(k);
            }
    }

    static readonly Stopwatch _sw = new();

    public static void Tick()
    {
        if (!World.T) return;
        _sw.Restart();
        // The nearest missing chunk first; at most a couple of milliseconds a frame.
        while (_queue.Count > 0 && _sw.Elapsed.TotalMilliseconds < 2)
        {
            var best = 0;
            var bd = float.MaxValue;
            for (var i = 0; i < _queue.Count; i++)
            {
                var k = _queue[i];
                var d = (Center(k) - _center).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            var key = _queue[best];
            _queue.RemoveAt(best);
            if (_all.ContainsKey(key)) continue;
            var t0 = _sw.Elapsed.TotalMilliseconds;
            var c = new Chunk { Key = key, X = key % 256 - 128, Z = key / 256 - 128, Used = Time.unscaledTime };
            BuildGround(c);
            var tg = _sw.Elapsed.TotalMilliseconds;
            GroundMs = (float)(tg - t0);
            BuildTrees(c);
            TreeMs = (float)(_sw.Elapsed.TotalMilliseconds - tg);
            _all[key] = c;
            Visible.Add(c);
            Built++;
            BuildMs = (float)(_sw.Elapsed.TotalMilliseconds - t0);
            MaxBuildMs = Mathf.Max(MaxBuildMs, BuildMs);
            Hud.Dirty();
            FullMap.Dirty();
        }
        var repaint = 0;
        foreach (var c in Visible)
        {
            if (repaint >= 3) break;
            if (c.FogDirty) { c.FogDirty = false; Repaint(c); repaint++; Hud.Dirty(); }
            if (c.TreesDirty) { c.TreesDirty = false; BuildTrees(c); repaint++; Hud.Dirty(); }
        }
        // Forget chunks the map has not looked at for a while.
        if (_all.Count > 320 && Time.frameCount % 60 == 0)
        {
            var old = _all.Values.Where(c => Time.unscaledTime - c.Used > 30).Select(c => c.Key).ToList();
            foreach (var k in old) { Free(_all[k]); _all.Remove(k); }
        }
    }

    static Vector2 Center(int key) => new(((key % 256) - 128 + 0.5f) * Size, ((key / 256) - 128 + 0.5f) * Size);

    public static void FogDirty(float x, float z)
    {
        if (_all.TryGetValue(KeyAt(x, z), out var c)) { c.FogDirty = true; c.TreesDirty |= c.HasTrees || Trees.Ready; }
    }

    public static void FogDirtyAll()
    {
        foreach (var c in _all.Values) c.FogDirty = c.TreesDirty = true;
    }

    public static void TreesDirty(float x, float z)
    {
        if (_all.TryGetValue(KeyAt(x, z), out var c)) c.TreesDirty = true;
    }

    public static void TreesDirtyAll()
    {
        foreach (var c in _all.Values) c.TreesDirty = true;
    }

    // --- ground ---

    static readonly float[] _h = new float[(N + 1) * (N + 1)], _surf = new float[(N + 1) * (N + 1)];
    static readonly byte[] _wet = new byte[(N + 1) * (N + 1)];
    static readonly List<Vector3> _v = new(4096);
    static readonly List<Color32> _c = new(4096);
    static readonly List<int> _t = new(4096);

    static void BuildGround(Chunk c)
    {
        float x0 = c.X * Size, z0 = c.Z * Size;
        var sea = World.Sea;
        for (var j = 0; j <= N; j++)
            for (var i = 0; i <= N; i++)
            {
                var k = j * (N + 1) + i;
                float x = x0 + i * Step, z = z0 + j * Step;
                var h = World.H(x, z);
                _h[k] = h;
                _wet[k] = 0;
                _surf[k] = h;
                if (h < sea) { _wet[k] = 1; _surf[k] = sea; }
                else if (World.Inside(x, z) && Island.MaybeLake(x, z) && World.Lake(x, h, z, out var s)) { _wet[k] = 2; _surf[k] = s; }
            }
        _v.Clear(); _c.Clear(); _t.Clear();
        var cells = new List<int>(N * N * 2);
        for (var j = 0; j < N; j++)
            for (var i = 0; i < N; i++)
            {
                int a = j * (N + 1) + i, b = a + 1, d = a + N + 1, e = d + 1;
                Tri(x0, z0, i, j, a, d, e, cells);
                Tri(x0, z0, i, j, a, e, b, cells);
            }
        var m = c.Ground ? c.Ground : new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapChunk" };
        m.Clear();
        c.Verts = _v.ToArray();
        m.vertices = c.Verts;
        c.Base = _c.ToArray();
        c.Cols = (Color32[])c.Base.Clone();
        c.TriCell = cells.ToArray();
        Fogging(c);
        m.colors32 = c.Cols;
        m.triangles = _t.ToArray();
        m.RecalculateBounds();
        c.Ground = m;
    }

    static Vector3 V(float x0, float z0, int k, bool flat, float level) =>
        World.V(x0 + k % (N + 1) * Step, flat ? level : Math.Max(_h[k], World.Sea - 0.3f), z0 + k / (N + 1) * Step);

    static float Own(int k) => _wet[k] > 0 ? Math.Max(_surf[k], _h[k]) : Math.Max(_h[k], World.Sea - 0.3f);

    static void Tri(float x0, float z0, int i, int j, int a, int b, int d, List<int> cells)
    {
        var wet = (_wet[a] > 0 ? 1 : 0) + (_wet[b] > 0 ? 1 : 0) + (_wet[d] > 0 ? 1 : 0);
        var water = wet >= 2;
        var level = water ? Math.Max(_wet[a] > 0 ? _surf[a] : -1e5f, Math.Max(_wet[b] > 0 ? _surf[b] : -1e5f, _wet[d] > 0 ? _surf[d] : -1e5f)) : 0;
        var low = water ? Math.Min(_wet[a] > 0 ? _surf[a] : 1e5f, Math.Min(_wet[b] > 0 ? _surf[b] : 1e5f, _wet[d] > 0 ? _surf[d] : 1e5f)) : 0;
        // Streams and lake shores: each corner at its own height (on the ground, never hanging in flat steps), and the
        // water's blue fading to the bank across the triangle, so a stream reads as a soft line instead of a sawtooth.
        var blend = (_wet[a] == 2 || _wet[b] == 2 || _wet[d] == 2) && (wet < 3 || level - low > 1.5f);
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
            col = World.Lit(lake ? World.LakeWater : World.Mix(World.ShallowSea, World.DeepSea, depth / 10f), World.V(0, 1, 0), 0.05f);
        }
        else col = World.Lit(World.Ground(mid.y, n, Trees.Wooded(mid.x, mid.z)), n, 0.5f);
        var s = _v.Count;
        _v.Add(pa); _v.Add(pb); _v.Add(pd);
        if (blend)
        {
            var w = World.Lit(World.LakeWater, World.V(0, 1, 0), 0.05f);
            _c.Add(_wet[a] > 0 ? w : col); _c.Add(_wet[b] > 0 ? w : col); _c.Add(_wet[d] > 0 ? w : col);
        }
        else { _c.Add(col); _c.Add(col); _c.Add(col); }
        _t.Add(s); _t.Add(s + 1); _t.Add(s + 2);
        int fx = Fog.CellX(mid.x), fz = Fog.CellZ(mid.z);
        cells.Add(fx >= 0 && fz >= 0 && fx < Fog.W && fz < Fog.H ? fz * Fog.W + fx : -1);
    }

    static void Fogging(Chunk c)
    {
        for (var t = 0; t < c.TriCell.Length; t++)
        {
            var cell = c.TriCell[t];
            var seen = cell < 0 ? Fog.Off : Fog.Seen(cell % Fog.W, cell / Fog.W);
            for (var q = t * 3; q < t * 3 + 3; q++) c.Cols[q] = seen ? c.Base[q] : World.Fogged(c.Base[q]);
        }
    }

    static void Repaint(Chunk c)
    {
        if (!c.Ground || c.TriCell == null) return;
        Fogging(c);
        c.Ground.colors32 = c.Cols;
    }

    // --- trees ---

    static void BuildTrees(Chunk c)
    {
        var list = Trees.In(c.Key);
        c.HasTrees = list != null;
        if (list == null) { if (c.Wood) c.Wood.Clear(); return; }
        _v.Clear(); _c.Clear(); _t.Clear();
        foreach (var i in list)
        {
            var p = Trees.Pos[i];
            if (!Fog.SeenAt(p.x, p.z) || !Trees.Standing(i)) continue;
            p.y = Trees.Base(i);
            var k = Trees.Kinds[Trees.KindIx[i]];
            var s = Trees.Scale[i];
            if (k.Cone) Cone(p, k.H * s, k.R * s * 1.1f, k.From);
            else Crown(p, k.H * s, k.R * s * 1.1f, k.From);
        }
        var m = c.Wood ? c.Wood : new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapTrees", indexFormat = IndexFormat.UInt32 };
        m.Clear();
        m.vertices = _v.ToArray();
        m.colors32 = _c.ToArray();
        m.triangles = _t.ToArray();
        m.RecalculateBounds();
        c.Wood = m;
    }

    static readonly Vector3[] _ring = new Vector3[6];
    // Leaves let a little of the ground through.
    public static byte LeafAlpha = 205;

    static void Cone(Vector3 p, float h, float r, float from)
    {
        var top = World.V(p.x, p.y + h, p.z);
        var y = p.y + h * from;
        // The fewest triangles that still read as a tree: a 4-sided pyramid (conifer), an 8-sided diamond (broadleaf).
        Ring(p, y, r * 1.1f, 0, 4);
        var col = Vary(World.Conifer, p);
        for (var i = 0; i < 4; i++) Face(_ring[i], _ring[(i + 1) % 4], top, col, null, null, null, LeafAlpha);
    }

    static void Crown(Vector3 p, float h, float r, float from)
    {
        var bottom = World.V(p.x, p.y + h * from, p.z);
        var top = World.V(p.x, p.y + h, p.z);
        Ring(p, (bottom.y + top.y) * 0.5f, r, 30, 4);
        var col = Vary(World.Broadleaf, p);
        for (var i = 0; i < 4; i++)
        {
            Face(_ring[i], _ring[(i + 1) % 4], top, col, null, null, null, LeafAlpha);
            Face(_ring[(i + 1) % 4], _ring[i], bottom, col, null, null, null, LeafAlpha);
        }
    }

    // Each tree a little lighter or darker than its neighbours, so a forest reads as trees and not a carpet.
    static Color Vary(Color c, Vector3 p)
    {
        var h = (float)(Math.Abs(Math.Sin(p.x * 12.9898 + p.z * 78.233) * 43758.547) % 1.0);
        var k = 0.82f + h * 0.36f;
        return new Color(c.r * k, c.g * (0.9f + h * 0.2f), c.b * k);
    }

    static void Ring(Vector3 p, float y, float r, float turn, int n)
    {
        for (var i = 0; i < n; i++)
        {
            var a = (i * 360f / n + turn + p.x * 7) * (Math.PI / 180);
            _ring[i] = World.V(p.x + (float)Math.Cos(a) * r, y, p.z + (float)Math.Sin(a) * r);
        }
    }

    public static void Face(Vector3 a, Vector3 b, Vector3 d, Color c, List<Vector3> v = null, List<Color32> cl = null, List<int> t = null, byte alpha = 255)
    {
        v ??= _v; cl ??= _c; t ??= _t;
        var n = World.UpNormal(a, b, d);
        if ((b.x - a.x) * (d.z - a.z) - (b.z - a.z) * (d.x - a.x) > 0) (b, d) = (d, b);
        var col = World.Lit(c, n, 0.55f);
        col.a = alpha;
        var s = v.Count;
        v.Add(a); v.Add(b); v.Add(d);
        cl.Add(col); cl.Add(col); cl.Add(col);
        t.Add(s); t.Add(s + 1); t.Add(s + 2);
    }

    public static int Count => _all.Count;

    public static Chunk At(float x, float z) => _all.TryGetValue(KeyAt(x, z), out var c) && c.Ground && c.Verts != null ? c : null;

    // The detailed ground's colour and height at a point (the flat triangle it falls in), if that chunk is built.
    public static bool Sample(float x, float z, out float y, out Color32 col)
    {
        y = 0; col = default;
        var c = At(x, z);
        if (c == null) return false;
        float lx = (x - c.X * Size) / Step, lz = (z - c.Z * Size) / Step;
        int i = Math.Clamp((int)lx, 0, N - 1), j = Math.Clamp((int)lz, 0, N - 1);
        float fx = lx - i, fz = lz - j;
        var t = (j * N + i) * 2 + (fz >= fx ? 0 : 1);
        if (t * 3 + 2 >= c.Verts.Length) return false;
        Vector3 a = c.Verts[t * 3], b = c.Verts[t * 3 + 1], d = c.Verts[t * 3 + 2];
        var det = (b.z - d.z) * (a.x - d.x) + (d.x - b.x) * (a.z - d.z);
        if (Math.Abs(det) < 1e-5f) y = a.y;
        else
        {
            var l1 = ((b.z - d.z) * (x - d.x) + (d.x - b.x) * (z - d.z)) / det;
            var l2 = ((d.z - a.z) * (x - d.x) + (a.x - d.x) * (z - d.z)) / det;
            y = l1 * a.y + l2 * b.y + (1 - l1 - l2) * d.y;
        }
        col = c.Cols[t * 3];
        return true;
    }
}
