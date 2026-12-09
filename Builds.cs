using Construction;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Sons.Crafting.Structures;
using UnityEngine.Rendering;

namespace Minimap;

// What the players built: log structures (one box per log, wall or floor piece) and placed furniture and
// blueprints (one box each). Learnt once at load, then from the game's own created / changed / destroyed events,
// and drawn per 128 m chunk.
public static class Builds
{
    sealed class Entry
    {
        public Component Obj;
        public int Key;
        public bool Screw;
    }

    static readonly Dictionary<IntPtr, Entry> _all = new();
    static readonly Dictionary<int, Mesh> _mesh = new();
    // The boxes of each chunk, for what stands over the player on the minimap.
    static readonly Dictionary<int, List<Bounds>> _boxes = new();
    static readonly HashSet<int> _dirty = new();
    // Chunks where some pieces stand in fog and were left out: only these are drawn again when fog lifts.
    static readonly HashSet<int> _fogged = new();
    static Il2CppSystem.Action<Structure> _created, _destroying, _moved;
    static Il2CppSystem.Action<Structure, ElementPlaceAnimation, bool> _edited;
    static bool _hooked;
    public static int Boxes;

    public static void Init()
    {
        Clear();
        try
        {
            var db = Object.FindObjectOfType<RuntimeStructureDatabase>();
            if (db && db._structureLists != null)
                foreach (var list in db._structureLists)
                    if (list != null) foreach (var s in list) Add(s, false);
        }
        catch (Exception e) { Core.Err(e); }
        try
        {
            if (ScrewStructureManager.TryGetInstance(out var m) && m && m._structures != null)
                foreach (var s in m._structures) AddScrew(s);
        }
        catch (Exception e) { Core.Err(e); }
        if (!_hooked)
        {
            _hooked = true;
            _created = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Structure>>(new Action<Structure>(s => Core.Safe(() => Add(s, false))));
            _destroying = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Structure>>(new Action<Structure>(s => Core.Safe(() => Remove(s))));
            RuntimeStructureDatabase.RegisterStructureCreatedAction(_created);
            RuntimeStructureDatabase.RegisterOnDestroyingStructureAction(_destroying);
            // A log added to or taken from a structure, or the structure moved.
            _edited = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Structure, ElementPlaceAnimation, bool>>(new Action<Structure, ElementPlaceAnimation, bool>((s, _, _) => Core.Safe(() => Touch(s))));
            _moved = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Structure>>(new Action<Structure>(s => Core.Safe(() => Touch(s))));
            RuntimeStructureDatabase.RegisterStructureEditedElementsAction(_edited);
            RuntimeStructureDatabase.RegisterStructureEditedTransformAction(_moved);
        }
        Core.Log($"builds: {_all.Count} structures");
    }

    public static void Clear()
    {
        _all.Clear();
        foreach (var m in _mesh.Values) if (m) Object.Destroy(m);
        _mesh.Clear();
        _boxes.Clear();
        _dirty.Clear();
        _fogged.Clear();
    }

    // A fog cell was found: a chunk that left builds out for fog is drawn again (at most two chunks a frame, by Tick).
    public static void FogDirty(float x, float z)
    {
        var key = Chunks.KeyAt(x, z);
        if (_fogged.Contains(key)) _dirty.Add(key);
    }

    // The fog was reset, loaded or switched on or off: every chunk with builds is drawn again.
    public static void FogDirtyAll()
    {
        foreach (var e in _all.Values) _dirty.Add(e.Key);
    }

    static void Add(Component s, bool screw)
    {
        if (!s || !Core.InGame) return;
        var key = Chunks.KeyAt(s.transform.position.x, s.transform.position.z);
        if (_all.TryGetValue(s.Pointer, out var old)) _dirty.Add(old.Key);
        _all[s.Pointer] = new Entry { Obj = s, Key = key, Screw = screw };
        _dirty.Add(key);
    }

    static void AddScrew(IScrewStructure s)
    {
        if (s == null) return;
        var c = s.TryCast<Component>();
        if (c) Add(c, true);
    }

    static void Remove(Il2CppSystem.Object s)
    {
        if (s == null || !_all.TryGetValue(s.Pointer, out var e)) return;
        _all.Remove(s.Pointer);
        _dirty.Add(e.Key);
    }

    // A structure got a log, lost one or moved: its chunk is drawn again.
    public static void Touch(Component s)
    {
        if (!s) return;
        if (_all.TryGetValue(s.Pointer, out var e)) _dirty.Add(e.Key);
        else Add(s, false);
    }

    [HarmonyPatch(typeof(ScrewStructureManager), nameof(ScrewStructureManager.Register), typeof(IScrewStructure))]
    static class Registered
    {
        static void Postfix(IScrewStructure structure)
        {
            if (Core.InGame) Core.Safe(() => AddScrew(structure));
        }
    }

    [HarmonyPatch(typeof(ScrewStructureManager), nameof(ScrewStructureManager.Unregister), typeof(IScrewStructure))]
    static class Unregistered
    {
        static void Postfix(IScrewStructure structure)
        {
            if (Core.InGame && structure != null) Core.Safe(() => Remove(structure.Cast<Il2CppSystem.Object>()));
        }
    }

    public static void Tick()
    {
        if (_dirty.Count == 0) return;
        var n = 0;
        foreach (var k in _dirty.ToList())
        {
            if (n++ >= 2) break;
            _dirty.Remove(k);
            Make(k);
            Hud.Dirty();
            FullMap.Dirty();
        }
    }

    public static IEnumerable<Mesh> Meshes => _mesh.Values;
    public static bool TryGet(int key, out Mesh m) => _mesh.TryGetValue(key, out m);
    public static List<Bounds> BoxesIn(int key) => _boxes.TryGetValue(key, out var l) ? l : null;

    static readonly List<Vector3> _v = new();
    static readonly List<Color32> _c = new();
    static readonly List<int> _t = new();

    static readonly List<(Bounds b, Color c)> _pieces = new();

    static void Make(int key)
    {
        _v.Clear(); _c.Clear(); _t.Clear();
        if (!_boxes.TryGetValue(key, out var boxes)) _boxes[key] = boxes = new List<Bounds>();
        boxes.Clear();
        _fogged.Remove(key);
        var gone = new List<IntPtr>();
        foreach (var (ptr, e) in _all)
        {
            if (e.Key != key) continue;
            if (!e.Obj) { gone.Add(ptr); continue; }
            try
            {
                _pieces.Clear();
                if (e.Screw) Screw(e.Obj);
                else Logs(e.Obj.TryCast<Structure>());
                Merge();
                foreach (var (b, c) in _pieces)
                {
                    // Unexplored ground keeps its secrets: a piece in fog is left out until its cell is found.
                    if (!Fog.SeenAt(b.center.x, b.center.z)) { _fogged.Add(key); continue; }
                    if (Box(b, c)) boxes.Add(b);
                }
            }
            catch (Exception x) { Core.Err(x); }
        }
        if (boxes.Count == 0) _boxes.Remove(key);
        foreach (var p in gone) _all.Remove(p);
        if (_v.Count == 0)
        {
            if (_mesh.TryGetValue(key, out var old) && old) Object.Destroy(old);
            _mesh.Remove(key);
            return;
        }
        if (!_mesh.TryGetValue(key, out var m) || !m)
            _mesh[key] = m = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapBuilds", indexFormat = IndexFormat.UInt32 };
        m.Clear();
        m.vertices = _v.ToArray();
        m.colors32 = _c.ToArray();
        m.triangles = _t.ToArray();
        m.RecalculateBounds();
        Boxes = _v.Count / 24;
    }

    static void Logs(Structure s)
    {
        if (!s) return;
        var n = s.CountElements();
        for (var i = 0; i < n; i++)
        {
            var el = s.GetNthElement(i);
            if (!el) continue;
            Piece(el.CalcBounds(), World.Wood);
        }
    }

    static void Screw(Component s)
    {
        var b = new Bounds();
        var any = false;
        foreach (var r in s.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            var rb = r.bounds;
            if (rb.size.sqrMagnitude > 40 * 40) continue;
            if (!any) { b = rb; any = true; }
            else b.Encapsulate(rb);
        }
        if (any) Piece(b, World.Built);
    }

    // Thin pieces are drawn a little thicker, so a wall of logs still reads at minimap scale.
    static void Piece(Bounds b, Color c)
    {
        var s = b.size;
        s = new Vector3(Math.Max(Math.Abs(s.x), 0.9f), Math.Max(Math.Abs(s.y), 0.5f), Math.Max(Math.Abs(s.z), 0.9f));
        if (s.x > 60 || s.z > 60 || s.y > 60) return;
        _pieces.Add((new Bounds(b.center, s), c));
    }

    // Logs lying side by side (a wall, a floor) become one box: fewer triangles, and a solid shape on the map.
    static void Merge()
    {
        if (_pieces.Count < 2 || _pieces.Count > 3000) return;
        var merged = true;
        while (merged)
        {
            merged = false;
            for (var i = 0; i < _pieces.Count && !merged; i++)
                for (var j = i + 1; j < _pieces.Count; j++)
                {
                    var (a, ca) = _pieces[i];
                    var (b, cb) = _pieces[j];
                    if (ca != cb || !Joins(a, b)) continue;
                    a.Encapsulate(b);
                    _pieces[i] = (a, ca);
                    _pieces.RemoveAt(j);
                    merged = true;
                    break;
                }
        }
    }

    // Two boxes that touch and match on the other two axes (within a few cm): their union is still a box.
    static bool Joins(Bounds a, Bounds b)
    {
        const float tol = 0.25f;
        Vector3 an = a.min, ax = a.max, bn = b.min, bx = b.max;
        bool Same(float p, float q) => Math.Abs(p - q) < tol;
        bool Touch(float lo1, float hi1, float lo2, float hi2) => lo1 <= hi2 + tol && lo2 <= hi1 + tol;
        var sx = Same(an.x, bn.x) && Same(ax.x, bx.x);
        var sy = Same(an.y, bn.y) && Same(ax.y, bx.y);
        var sz = Same(an.z, bn.z) && Same(ax.z, bx.z);
        return (sx && sy && Touch(an.z, ax.z, bn.z, bx.z)) || (sx && sz && Touch(an.y, ax.y, bn.y, bx.y)) || (sy && sz && Touch(an.x, ax.x, bn.x, bx.x));
    }

    static bool Box(Bounds b, Color c)
    {
        var size = b.size;
        if (size.x > 60 || size.z > 60 || size.y > 60) return false;
        Vector3 mn = b.min, mx = b.max;
        // A dark rim on the ground around it, so it stands out from grass and sand.
        const float rim = 0.45f;
        var y0 = mn.y + 0.05f;
        Quad(new(mn.x - rim, y0, mn.z - rim), new(mn.x - rim, y0, mx.z + rim), new(mx.x + rim, y0, mx.z + rim), new(mx.x + rim, y0, mn.z - rim), Vector3.up, World.BuildEdge);
        Quad(new(mn.x, mx.y, mn.z), new(mn.x, mx.y, mx.z), new(mx.x, mx.y, mx.z), new(mx.x, mx.y, mn.z), Vector3.up, c);
        Quad(new(mn.x, mn.y, mn.z), new(mn.x, mx.y, mn.z), new(mx.x, mx.y, mn.z), new(mx.x, mn.y, mn.z), Vector3.back, c);
        Quad(new(mx.x, mn.y, mx.z), new(mx.x, mx.y, mx.z), new(mn.x, mx.y, mx.z), new(mn.x, mn.y, mx.z), Vector3.forward, c);
        Quad(new(mn.x, mn.y, mx.z), new(mn.x, mx.y, mx.z), new(mn.x, mx.y, mn.z), new(mn.x, mn.y, mn.z), Vector3.left, c);
        Quad(new(mx.x, mn.y, mn.z), new(mx.x, mx.y, mn.z), new(mx.x, mx.y, mx.z), new(mx.x, mn.y, mx.z), Vector3.right, c);
        return true;
    }

    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
    {
        var lit = World.Lit(col, n, 0.5f);
        var s = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
        _c.Add(lit); _c.Add(lit); _c.Add(lit); _c.Add(lit);
        _t.Add(s); _t.Add(s + 1); _t.Add(s + 2);
        _t.Add(s); _t.Add(s + 2); _t.Add(s + 3);
    }

    public static int Count => _all.Count;
}
