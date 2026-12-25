using TMPro;
using UnityEngine.Rendering;

namespace Minimap;

// What other mods may ask of the map. Found by its name ("Minimap.Api"), so that neither mod needs the other installed.
public static class Api
{
    // Marks out a round area with a border, a badge and a name, or changes it. The key is up to you ("MyMod3"); it is
    // drawn on this machine only, so call it on every player's.
    public static void Zone(string key, string name, float x, float z, float radius, Color colour) => Core.Safe(() => Zones.Put(key, name, x, z, radius, colour));

    public static void Unzone(string key) => Core.Safe(() => Zones.Drop(key));
}

// Areas on the map: a light tint over the ground, a border in the same colour, a badge in the middle and the name under it.
public static class Zones
{
    sealed class Area
    {
        public string Name, Key;
        public float X, Z, R;
        public Color Col;
    }

    static readonly Dictionary<string, Area> _all = new();
    // The same areas as GPS marks: listed, hidden and highlighted with the rest.
    public static readonly List<Marks.Mark> Pins = new();
    static int _version;

    public static void Put(string key, string name, float x, float z, float radius, Color colour)
    {
        if (string.IsNullOrEmpty(key) || radius <= 0) return;
        if (_all.TryGetValue(key, out var a) && a.Name == name && a.X == x && a.Z == z && a.R == radius && a.Col == colour) return;
        _all[key] = new Area { Name = name ?? "", Key = "Z:" + key, X = x, Z = z, R = radius, Col = colour };
        Changed();
    }

    public static void Drop(string key)
    {
        if (key != null && _all.Remove(key)) Changed();
    }

    public static void Clear()
    {
        _all.Clear();
        Changed();
        foreach (var v in _views) v.Names.Clear();
    }

    static void Changed()
    {
        _version++;
        Pins.Clear();
        foreach (var a in _all.Values)
            Pins.Add(new Marks.Mark
            {
                Fixed = true, Pos = new Vector3(a.X, 0, a.Z), Icon = Gfx.House.texture, Col = Color.white, Bg = a.Col, Pin = true, RangeSqr = -1, Name = a.Name, Cat = "Areas", Key = a.Key,
            });
        Places.Version++;
        Legend.Poke();
        Hud.Dirty();
        FullMap.Dirty();
    }

    // --- on the ground ---

    sealed class View
    {
        public Mesh Mesh;
        public int Key;
        public readonly List<TextMeshProUGUI> Names = new();
    }

    // One for the corner map, one for the pause map.
    static readonly View[] _views = { new(), new() };
    const int Sides = 72;
    static readonly (float At, float Alpha)[] Fill = { (0, 0.07f), (0.5f, 0.09f), (0.8f, 0.14f), (1, 0.27f) };

    // All of them in one mesh laid over the ground; `unit`: how many metres one unit of the screen is.
    public static Mesh Get(int view, float unit)
    {
        var v = _views[view];
        if (_all.Count == 0) return null;
        // (Borders keep their width on screen: built again for every step of the zoom.)
        var step = Mathf.RoundToInt(Mathf.Log(Mathf.Max(0.05f, unit), 2) * 3);
        var key = HashCode.Combine(_version, step);
        foreach (var a in _all.Values) key = HashCode.Combine(key, Legend.Shows(a.Key, "Areas"));
        if (v.Mesh && key == v.Key) return v.Mesh;
        v.Key = key;
        v.Mesh = v.Mesh ? v.Mesh : new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapZones", indexFormat = IndexFormat.UInt32 };
        var line = Mathf.Pow(2, step / 3f) * 2.4f;
        List<Vector3> p = new();
        List<Color32> c = new();
        List<int> t = new();

        void Ring(Area a, float r, Color col, float alpha, bool join)
        {
            Color32 k = col.linear;
            k.a = (byte)(alpha * 255);
            for (var i = 0; i <= Sides; i++)
            {
                var w = i * Mathf.PI * 2 / Sides;
                var x = a.X + Mathf.Sin(w) * r;
                var z = a.Z + Mathf.Cos(w) * r;
                p.Add(new Vector3(x, Mathf.Max(World.H(x, z), World.Sea) + 1.5f, z));
                c.Add(k);
                if (!join || i == 0) continue;
                var s = p.Count - 1;
                var o = s - Sides - 1;
                t.Add(o - 1); t.Add(o); t.Add(s);
                t.Add(o - 1); t.Add(s); t.Add(s - 1);
            }
        }

        foreach (var a in _all.Values)
        {
            if (!Legend.Shows(a.Key, "Areas")) continue;
            for (var i = 0; i < Fill.Length; i++) Ring(a, a.R * Fill[i].At, a.Col, Fill[i].Alpha, i > 0);
            // A soft dark edge around the line, so that it reads over snow and sand.
            Ring(a, a.R - line, Color.black, 0, false);
            Ring(a, a.R - line * 0.5f, Color.black, 0.4f, true);
            Ring(a, a.R + line * 0.5f, Color.black, 0.4f, true);
            Ring(a, a.R + line, Color.black, 0, true);
            Ring(a, a.R - line * 0.5f, a.Col, 1, false);
            Ring(a, a.R + line * 0.5f, a.Col, 1, true);
        }
        v.Mesh.Clear();
        v.Mesh.vertices = p.ToArray();
        v.Mesh.colors32 = c.ToArray();
        v.Mesh.triangles = t.ToArray();
        foreach (var m in Pins) m.Pos.y = Mathf.Max(World.H(m.Pos.x, m.Pos.z), World.Sea);
        return v.Mesh;
    }

    // --- their names ---

    public delegate bool Projector(Vector3 world, out Vector2 local);

    // Under each badge; `hide`: something else is there already.
    public static void Label(int view, RectTransform root, Projector project, float size, float below, bool on, Func<Vector2, bool> hide = null)
    {
        var l = _views[view].Names;
        var n = 0;
        if (on)
            foreach (var m in Pins)
            {
                if (!Legend.Shows(m) || !project(m.Where, out var at) || hide != null && hide(at)) continue;
                while (n < l.Count && !l[n]) l.RemoveAt(n);
                if (n >= l.Count)
                {
                    var t = Ui.Shaded(Gfx.Text("Zone", root, size, TextAlignmentOptions.Center));
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    t.rectTransform.sizeDelta = new Vector2(400, size + 8);
                    l.Add(t);
                }
                var x = l[n++];
                if (!x.gameObject.activeSelf) x.gameObject.SetActive(true);
                if (x.text != m.Name) x.text = m.Name;
                x.rectTransform.anchoredPosition = at + new Vector2(0, -below);
                x.alpha = Legend.AnyLit && !Legend.Lit(m.Key) ? 0.4f : 0.95f;
            }
        for (; n < l.Count; n++) if (l[n] && l[n].gameObject.activeSelf) l[n].gameObject.SetActive(false);
    }

    public static void Dispose()
    {
        foreach (var v in _views) if (v.Mesh) Object.Destroy(v.Mesh);
    }
}
