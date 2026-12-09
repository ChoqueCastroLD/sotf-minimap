using System.IO.Compression;
using TheForest.Utils;

namespace Minimap;

// What has been seen: the island in 16 m cells, kept in blocks of 32 × 32 cells (128 bytes each, the unit sent over
// the network). A cell is found when a player passes within reach of it; the reach grows when they are high up.
public static class Fog
{
    public const float Cell = 16;
    public const int Block = 32, BlockBytes = Block * Block / 8;
    public static int W, H, BW, BH;
    static byte[][] _blocks;
    public static float Reach = 80, HighReach = 170;
    public static bool Off;
    static Vector3 _last = new(1e9f, 0, 0);
    static float _next;
    public static int Found;

    public static void Init()
    {
        W = Mathf.CeilToInt(World.Size.x / Cell);
        H = Mathf.CeilToInt(World.Size.y / Cell);
        BW = (W + Block - 1) / Block;
        BH = (H + Block - 1) / Block;
        _blocks = new byte[BW * BH][];
        for (var i = 0; i < _blocks.Length; i++) _blocks[i] = new byte[BlockBytes];
        _last = new Vector3(1e9f, 0, 0);
        Found = 0;
        _edgeAt = -1;
    }

    public static void Clear()
    {
        _blocks = null;
        W = H = 0;
    }

    public static bool Ready => _blocks != null;

    public static int CellX(float x) => (int)Math.Floor((x - World.Min.x) / Cell);
    public static int CellZ(float z) => (int)Math.Floor((z - World.Min.y) / Cell);

    public static bool Seen(int cx, int cz)
    {
        if (Off) return true;
        if (_blocks == null || cx < 0 || cz < 0 || cx >= W || cz >= H) return _blocks == null;
        var b = _blocks[cz / Block * BW + cx / Block];
        var i = cz % Block * Block + cx % Block;
        return (b[i >> 3] & (1 << (i & 7))) != 0;
    }

    // (clamped: the island's far edge lies exactly on the last cell's border and belongs to it)
    public static bool SeenAt(float x, float z) => Seen(Mathf.Clamp(CellX(x), 0, Mathf.Max(0, W - 1)), Mathf.Clamp(CellZ(z), 0, Mathf.Max(0, H - 1)));

    static bool Set(int cx, int cz)
    {
        var bi = cz / Block * BW + cx / Block;
        var b = _blocks[bi];
        var i = cz % Block * Block + cx % Block;
        var m = (byte)(1 << (i & 7));
        if ((b[i >> 3] & m) != 0) return false;
        b[i >> 3] |= m;
        Net.Changed(bi);
        return true;
    }

    public static void Tick()
    {
        if (_blocks == null || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.4f;
        var t = LocalPlayer.Transform;
        if (!t || LocalPlayer.IsInCaves) return;
        var p = t.position;
        if ((p - _last).sqrMagnitude < 36) return;
        _last = p;
        var high = p.y - World.H(p.x, p.z) > 25;
        var n = Stamp(p, high ? HighReach : Reach);
        if (n > 0) Hud.Discovered(n);
    }

    // Marks every cell within r of p as seen. Returns how many were new.
    public static int Stamp(Vector3 p, float r)
    {
        if (_blocks == null) return 0;
        int x0 = Mathf.Max(0, CellX(p.x - r)), x1 = Mathf.Min(W - 1, CellX(p.x + r));
        int z0 = Mathf.Max(0, CellZ(p.z - r)), z1 = Mathf.Min(H - 1, CellZ(p.z + r));
        var n = 0;
        var r2 = r * r;
        for (var z = z0; z <= z1; z++)
            for (var x = x0; x <= x1; x++)
            {
                var cx = World.Min.x + (x + 0.5f) * Cell - p.x;
                var cz = World.Min.y + (z + 0.5f) * Cell - p.z;
                if (cx * cx + cz * cz > r2 || !Set(x, z)) continue;
                n++;
                Changed(x, z);
            }
        Found += n;
        return n;
    }

    // A cell changed: the meshes drawn over it repaint (once per chunk, batched by Chunks and Island).
    static void Changed(int cx, int cz)
    {
        var x = World.Min.x + (cx + 0.5f) * Cell;
        var z = World.Min.y + (cz + 0.5f) * Cell;
        Chunks.FogDirty(x, z);
        Island.FogDirty(x, z);
        Builds.FogDirty(x, z);
    }

    public static void RevealAll()
    {
        if (_blocks == null) return;
        for (var z = 0; z < H; z++)
            for (var x = 0; x < W; x++)
                if (Set(x, z)) Changed(x, z);
    }

    public static void Reset()
    {
        if (_blocks == null) return;
        foreach (var b in _blocks) Array.Clear(b, 0, b.Length);
        Chunks.FogDirtyAll();
        Island.FogDirtyAll();
        Builds.FogDirtyAll();
        _last = new Vector3(1e9f, 0, 0);
    }

    // How much of the island's outer rim has been seen (0..1): the open sea beyond the terrain takes the colour of
    // the sea along that rim, so a revealed map does not sit in a grey frame. Counted every few seconds, not per frame.
    static float _edge, _edgeAt = -1;
    public static float EdgeSeen
    {
        get
        {
            if (Off || _blocks == null) return Off ? 1 : 0;
            if (Time.unscaledTime < _edgeAt) return _edge;
            _edgeAt = Time.unscaledTime + 2;
            int n = 0, seen = 0;
            for (var x = 0; x < W; x++) { n += 2; if (Seen(x, 0)) seen++; if (Seen(x, H - 1)) seen++; }
            for (var z = 1; z < H - 1; z++) { n += 2; if (Seen(0, z)) seen++; if (Seen(W - 1, z)) seen++; }
            return _edge = n > 0 ? seen / (float)n : 0;
        }
    }

    // --- network blocks ---

    public static int Blocks => _blocks?.Length ?? 0;
    public static byte[] BlockData(int i) => _blocks != null && i >= 0 && i < _blocks.Length ? _blocks[i] : null;

    public static bool Empty(int i)
    {
        var b = BlockData(i);
        if (b == null) return true;
        foreach (var v in b) if (v != 0) return false;
        return true;
    }

    // ORs a block heard from another player into ours. Returns true when it taught us something.
    public static bool Merge(int bi, byte[] data)
    {
        var b = BlockData(bi);
        if (b == null || data == null || data.Length < BlockBytes) return false;
        var any = false;
        for (var i = 0; i < BlockBytes; i++)
        {
            var add = (byte)(data[i] & ~b[i]);
            if (add == 0) continue;
            b[i] |= add;
            any = true;
            for (var bit = 0; bit < 8; bit++)
                if ((add & (1 << bit)) != 0)
                {
                    var c = i * 8 + bit;
                    Changed(bi % BW * Block + c % Block, bi / BW * Block + c / Block);
                }
        }
        return any;
    }

    // True when every cell of ours in block bi is also in data (the host has everything we found there).
    public static bool Covered(int bi, byte[] data)
    {
        var b = BlockData(bi);
        if (b == null || data == null) return true;
        for (var i = 0; i < BlockBytes; i++) if ((b[i] & ~data[i]) != 0) return false;
        return true;
    }

    // --- save ---

    public static string Save()
    {
        if (_blocks == null) return null;
        using var ms = new MemoryStream();
        using (var z = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
            foreach (var b in _blocks) z.Write(b, 0, b.Length);
        return Convert.ToBase64String(ms.ToArray());
    }

    public static void Load(string data, int bw, int bh)
    {
        if (_blocks == null || string.IsNullOrEmpty(data) || bw != BW || bh != BH) return;
        try
        {
            using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(data)), CompressionMode.Decompress);
            foreach (var b in _blocks)
            {
                var read = 0;
                while (read < b.Length)
                {
                    var n = z.Read(b, read, b.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
            }
            Chunks.FogDirtyAll();
            Island.FogDirtyAll();
            Builds.FogDirtyAll();
            var count = 0;
            foreach (var b in _blocks) foreach (var v in b) count += System.Numerics.BitOperations.PopCount(v);
            Core.Log($"fog loaded: {count} cells seen");
        }
        catch (Exception e) { Core.Err(e); }
    }
}
