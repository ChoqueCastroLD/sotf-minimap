using TheForest.Utils;
using UnityEngine.Rendering;

namespace Minimap;

// Each player's own waypoint (placed on the full map), and the route line to ours, laid over the ground.
public static class Waypoints
{
    public static bool Has;
    public static Vector3 Mine;
    // Other players' waypoints this session, by their network id.
    public static readonly Dictionary<ulong, Vector3> Others = new();
    public static readonly Color MineColor = new(1f, 0.78f, 0.18f);
    static readonly Color[] PlayerColors = { new(0.35f, 0.75f, 1f), new(1f, 0.45f, 0.55f), new(0.6f, 1f, 0.45f), new(0.85f, 0.55f, 1f), new(1f, 0.65f, 0.3f), new(0.4f, 1f, 0.9f), new(1f, 1f, 0.5f) };

    public static Color ColorOf(ulong id) => PlayerColors[(int)(id % (ulong)PlayerColors.Length)];

    public static void Set(Vector3 p)
    {
        p.y = Mathf.Max(World.H(p.x, p.z), World.Sea);
        Mine = p;
        Has = true;
        _routeKey = default;
        Net.SendWaypoint(true, p);
        Hud.Dirty();
        FullMap.Dirty();
    }

    public static void Remove()
    {
        if (!Has) return;
        Has = false;
        Net.SendWaypoint(false, default);
        Hud.Dirty();
        FullMap.Dirty();
    }

    public static void Clear()
    {
        Has = false;
        Others.Clear();
        if (_route) _route.Clear();
    }

    public static void Heard(ulong id, bool on, Vector3 p)
    {
        if (id == Core.Me) return;
        if (on) Others[id] = p;
        else Others.Remove(id);
        Hud.Dirty();
        FullMap.Dirty();
    }

    // --- route ---

    static Mesh _route;
    static Vector4 _routeKey;
    static readonly List<Vector3> _v = new();
    static readonly List<Color32> _c = new();
    static readonly List<int> _t = new();

    // The ribbon from the player to the waypoint, rebuilt only when the player moved a few metres or the zoom changed.
    // The route line to the waypoint: switched off for now (to be finished and polished later); the code stays.
    public static bool ShowRoute = false;

    public static Mesh Route(float width)
    {
        if (!Has || !LocalPlayer.Transform) return null;
        var p = LocalPlayer.Transform.position;
        var key = new Vector4(Mathf.Round(p.x / 3), Mathf.Round(p.z / 3), Mathf.Round(width * 4), Mine.x + Mine.z);
        if (_route && key == _routeKey) return _route;
        _routeKey = key;
        _route ??= new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapRoute", indexFormat = IndexFormat.UInt32 };
        _v.Clear(); _c.Clear(); _t.Clear();
        var a = new Vector3(p.x, 0, p.z);
        var b = new Vector3(Mine.x, 0, Mine.z);
        var len = Vector3.Distance(a, b);
        if (len > 4)
        {
            var dir = (b - a) / len;
            var side = new Vector3(-dir.z, 0, dir.x) * (width * 0.5f);
            var steps = Mathf.Clamp(Mathf.CeilToInt(len / 8), 1, 600);
            Color32 col = ((Color)MineColor).linear;
            col.a = 235;
            for (var i = 0; i <= steps; i++)
            {
                var q = Vector3.Lerp(a, b, i / (float)steps);
                q.y = Mathf.Max(World.H(q.x, q.z), World.Sea) + 1.5f;
                _v.Add(q - side);
                _v.Add(q + side);
                _c.Add(col);
                _c.Add(col);
                if (i == 0) continue;
                var s = _v.Count - 4;
                _t.Add(s); _t.Add(s + 1); _t.Add(s + 3);
                _t.Add(s); _t.Add(s + 3); _t.Add(s + 2);
            }
        }
        _route.Clear();
        _route.vertices = _v.ToArray();
        _route.colors32 = _c.ToArray();
        _route.triangles = _t.ToArray();
        return _route;
    }
}
