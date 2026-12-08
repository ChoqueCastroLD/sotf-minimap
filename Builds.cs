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
    static readonly HashSet<int> _dirty = new();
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
        _dirty.Clear();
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

    static readonly List<Vector3> _v = new();
    static readonly List<Color32> _c = new();
    static readonly List<int> _t = new();

    static void Make(int key)
    {
        _v.Clear(); _c.Clear(); _t.Clear();
        var gone = new List<IntPtr>();
        foreach (var (ptr, e) in _all)
        {
            if (e.Key != key) continue;
            if (!e.Obj) { gone.Add(ptr); continue; }
            try
            {
                if (e.Screw) Screw(e.Obj);
                else Logs(e.Obj.TryCast<Structure>());
            }
            catch (Exception x) { Core.Err(x); }
        }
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
        Boxes = _v.Count / 20;
    }

    static void Logs(Structure s)
    {
        if (!s) return;
        var n = s.CountElements();
        for (var i = 0; i < n; i++)
        {
            var el = s.GetNthElement(i);
            if (!el) continue;
            Box(el.CalcBounds(), World.Wood);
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
        if (any) Box(b, World.Built);
    }

    static void Box(Bounds b, Color c)
    {
        var size = Vector3.Max(b.size, new Vector3(0.6f, 0.4f, 0.6f));
        if (size.x > 60 || size.z > 60 || size.y > 60) return;
        b.size = size;
        Vector3 mn = b.min, mx = b.max;
        Quad(new(mn.x, mx.y, mn.z), new(mn.x, mx.y, mx.z), new(mx.x, mx.y, mx.z), new(mx.x, mx.y, mn.z), Vector3.up, c);
        Quad(new(mn.x, mn.y, mn.z), new(mn.x, mx.y, mn.z), new(mx.x, mx.y, mn.z), new(mx.x, mn.y, mn.z), Vector3.back, c);
        Quad(new(mx.x, mn.y, mx.z), new(mx.x, mx.y, mx.z), new(mn.x, mx.y, mx.z), new(mn.x, mn.y, mx.z), Vector3.forward, c);
        Quad(new(mn.x, mn.y, mx.z), new(mn.x, mx.y, mx.z), new(mn.x, mx.y, mn.z), new(mn.x, mn.y, mn.z), Vector3.left, c);
        Quad(new(mx.x, mn.y, mn.z), new(mx.x, mx.y, mn.z), new(mx.x, mx.y, mx.z), new(mx.x, mn.y, mx.z), Vector3.right, c);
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
