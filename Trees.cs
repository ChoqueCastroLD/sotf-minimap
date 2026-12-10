using System.Collections;
using HarmonyLib;
using Sons.TerrainDetail;
using RedLoader;
using SonsSdk;

namespace Minimap;

// Every tree on the island, read once when the world loads (a few thousand a frame) and kept by map chunk. A felled,
// burnt or cut tree is skipped when its chunk is drawn; the game tells us when one changes.
public static class Trees
{
    public sealed class Kind
    {
        public float H = 18, R = 3, From = 0.2f;
        public bool Cone = true;
    }

    public static readonly List<Kind> Kinds = new();
    static readonly Dictionary<IntPtr, int> _kindOf = new();
    static readonly Dictionary<int, List<int>> _byChunk = new();
    public static Vector3[] Pos;
    public static float[] Scale;
    public static int[] KindIx;
    static WorldObjectLocator[] _loc;
    // Trees per 16 m fog cell, for the forest tint of the ground.
    public static byte[] Density;
    public static bool Ready;
    static int _gen;

    public static void Clear()
    {
        _gen++;
        _byChunk.Clear();
        Kinds.Clear();
        _kindOf.Clear();
        Pos = null;
        _base = null;
        Scale = null;
        KindIx = null;
        _loc = null;
        Density = null;
        Ready = false;
    }

    public static void Build()
    {
        Clear();
        Fill(_gen).RunCoro();
    }

    static IEnumerator Fill(int gen)
    {
        Il2CppSystem.Collections.Generic.List<WorldObjectLocator> all = null;
        try { if (WorldObjectLocatorManager.TryGetInstance(out var m) && m) all = m.GetAllTreesFromLocators(); }
        catch (Exception e) { Core.Err(e); }
        if (all == null) yield break;
        var n = all.Count;
        Pos = new Vector3[n];
        Scale = new float[n];
        KindIx = new int[n];
        _loc = new WorldObjectLocator[n];
        Density = new byte[Fog.W * Fog.H];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < n; i++)
        {
            if (gen != _gen) yield break;
            try
            {
                var t = all[i];
                _loc[i] = t;
                Pos[i] = t.Position;
                Scale[i] = t._scale.y;
                KindIx[i] = KindOf(t);
                var c = Chunks.KeyAt(Pos[i].x, Pos[i].z);
                if (!_byChunk.TryGetValue(c, out var list)) _byChunk[c] = list = new List<int>(64);
                list.Add(i);
                int fx = Fog.CellX(Pos[i].x), fz = Fog.CellZ(Pos[i].z);
                if (fx >= 0 && fz >= 0 && fx < Fog.W && fz < Fog.H && Density[fz * Fog.W + fx] < 255) Density[fz * Fog.W + fx]++;
            }
            catch (Exception e) { Core.Err(e); KindIx[i] = -1; }
            if ((i & 255) == 255 && clock.ElapsedMilliseconds > 4) { yield return null; clock.Restart(); }
        }
        Ready = true;
        var probe = string.Join(" ", Enumerable.Range(0, 4).Select(k => k * (n / 4)).Where(k => k < n).Select(k => $"{Pos[k].y:F1}/{World.H(Pos[k].x, Pos[k].z):F1}"));
        Core.Log($"{n} trees, {Kinds.Count} kinds; y/ground {probe}; kinds " + string.Join(" ", Kinds.Select(k => $"{(k.Cone ? "c" : "b")}{k.H:F0}/{k.R:F1}")));
        Chunks.TreesDirtyAll();
        Island.Rebuild();
    }

    // Where the trunk meets the ground (the locator's height is not always on the terrain), looked up once.
    static float[] _base;
    public static float Base(int i)
    {
        if (_base == null || _base.Length != Pos.Length) { _base = new float[Pos.Length]; for (var k = 0; k < _base.Length; k++) _base[k] = float.NaN; }
        if (float.IsNaN(_base[i])) _base[i] = Mathf.Max(Pos[i].y, World.H(Pos[i].x, Pos[i].z));
        return _base[i];
    }

    public static List<int> In(int chunk) => Ready && _byChunk.TryGetValue(chunk, out var l) ? l : null;

    public static bool Standing(int i)
    {
        try { return KindIx[i] >= 0 && _loc[i] != null && _loc[i].GetState() == WorldObjectState.Default; }
        catch { return false; }
    }

    // 0..1: how wooded a 16 m cell is.
    public static float Wooded(float x, float z)
    {
        if (Density == null) return 0;
        int fx = Fog.CellX(x), fz = Fog.CellZ(z);
        if (fx < 0 || fz < 0 || fx >= Fog.W || fz >= Fog.H) return 0;
        return Mathf.Clamp01(Density[fz * Fog.W + fx] / 6f);
    }

    static int KindOf(WorldObjectLocator t)
    {
        var data = t._data;
        var key = data ? data.Pointer : IntPtr.Zero;
        if (_kindOf.TryGetValue(key, out var k)) return k;
        var kind = new Kind();
        try
        {
            var pf = t.GetActiveSpawnPrefab(0);
            if (pf)
            {
                var b = new Bounds(Vector3.zero, Vector3.zero);
                foreach (var mf in pf.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh) continue;
                    var mb = mf.sharedMesh.bounds;
                    var m = pf.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    for (var c = 0; c < 8; c++)
                        b.Encapsulate(m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3(c & 1, c >> 1 & 1, c >> 2 & 1) * 2 - Vector3.one)));
                }
                var name = pf.name.ToLowerInvariant();
                kind.H = Mathf.Clamp(b.max.y, 2, 45);
                kind.R = Mathf.Clamp((b.size.x + b.size.z) * 0.25f, 0.8f, 9);
                kind.Cone = name.Contains("spruce") || name.Contains("pine") || name.Contains("fir");
                kind.From = kind.Cone ? 0.18f : 0.4f;
            }
        }
        catch (Exception e) { Core.Err(e); }
        Kinds.Add(kind);
        return _kindOf[key] = Kinds.Count - 1;
    }

    // A tree was felled, burnt, cut to a stump or grew back: its chunk is drawn again.
    [HarmonyPatch(typeof(WorldObjectLocatorManager), nameof(WorldObjectLocatorManager.RecordStateInternal))]
    static class Recorded
    {
        static void Postfix(WorldLocatorId uniqueId) => Changed(uniqueId);
    }

    [HarmonyPatch(typeof(WorldObjectLocatorManager), nameof(WorldObjectLocatorManager.ApplyState))]
    static class Applied
    {
        static void Postfix(WorldLocatorId uid) => Changed(uid);
    }

    static void Changed(WorldLocatorId id)
    {
        if (!Core.InGame || id == null) return;
        try
        {
            var p = id.GetLossyPosition();
            Chunks.TreesDirty(p.x, p.z);
        }
        catch (Exception e) { Core.Err(e); }
    }
}
