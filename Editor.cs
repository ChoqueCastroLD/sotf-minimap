using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The small card to name a marker and pick its colour and icon. Changes show at once; the team gets them when it closes.
public static class Editor
{
    static RectTransform _card;
    static TextMeshProUGUI _name, _title;
    static Image _field;
    static readonly List<Image> _swatches = new(), _cells = new();
    static Place _place;
    static bool _typing;
    public static bool IsOpen => _place != null && _card;
    public static bool Typing => IsOpen && _typing;

    const float W = 470;

    public static void Open(Place p)
    {
        if (p == null || !FullMap.Layer) return;
        Close();
        _place = p;
        Build(FullMap.Layer);
        // The marker in the middle of the map, beside the card rather than under it.
        FullMap.LookAt(p.Pos);
        _typing = Keyboard.current != null && !FullMap.PadMode;
        Ui.Focus = FullMap.PadMode ? Ui.Get("ed:done") : null;
        Paint();
    }

    // Closes and sends what changed.
    public static void Close()
    {
        if (_place != null && Places.All.Contains(_place))
        {
            if (string.IsNullOrWhiteSpace(_place.Name)) _place.Name = "Marker";
            Places.Changed(_place, true);
        }
        Shut();
    }

    // Removed by someone else.
    public static void Closed(uint id)
    {
        if (_place != null && _place.Id == id) Shut();
    }

    static void Shut()
    {
        _place = null;
        _typing = false;
        Ui.Drop(h => h.Zone == 3);
        if (Ui.Focus != null && Ui.Focus.Zone == 3) Ui.Focus = null;
        if (_card) Object.Destroy(_card.gameObject);
        _card = null;
        _swatches.Clear();
        _cells.Clear();
        Legend.Poke();
    }

    static void Build(RectTransform layer)
    {
        var icons = Places.Icons;
        var perRow = 9;
        var rows = Mathf.Max(1, Mathf.CeilToInt(icons.Count / (float)perRow));
        var h = 70 + 56 + 50 + rows * 46 + 78;
        var bg = Gfx.Img("MarkerCard", layer, Gfx.Rounded(14), new Color(0.07f, 0.08f, 0.09f, 0.94f), 20);
        bg.type = Image.Type.Sliced;
        _card = bg.rectTransform;
        _card.anchorMin = _card.anchorMax = new Vector2(1, 0.5f);
        _card.pivot = new Vector2(1, 0.5f);
        _card.sizeDelta = new Vector2(W, h);
        _card.anchoredPosition = new Vector2(-110, 40);
        var edge = Gfx.Img("Edge", _card, Gfx.Rounded(14, 1.5f), new Color(1, 1, 1, 0.06f), 20);
        edge.type = Image.Type.Sliced;
        Stretch(edge.rectTransform);

        _title = Text("Title", _card, 14, new Vector2(24, -24), new Vector2(300, 20), TextAlignmentOptions.Left);
        _title.text = "MARKER";
        _title.characterSpacing = 8;
        _title.color = new Color(1, 1, 1, 0.5f);

        // The name, typed straight in.
        var field = Gfx.Img("Field", _card, Gfx.Rounded(8), new Color(1, 1, 1, 0.07f), 10);
        field.type = Image.Type.Sliced;
        _field = field;
        var frt = field.rectTransform;
        Top(frt, new Vector2(22, -48), new Vector2(W - 44, 44));
        _name = Text("Name", frt, 24, new Vector2(14, 0), new Vector2(W - 72, 44), TextAlignmentOptions.Left);
        _name.rectTransform.anchorMin = _name.rectTransform.anchorMax = new Vector2(0, 0.5f);
        _name.rectTransform.pivot = new Vector2(0, 0.5f);
        _name.rectTransform.anchoredPosition = new Vector2(14, 0);
        Ui.Add("ed:name", frt, 3, () => { _typing = Keyboard.current != null; Paint(); }, field);

        // Colours.
        var y = -48 - 44 - 22f;
        for (var i = 0; i < Places.Colors.Length; i++)
        {
            var k = i;
            var holder = new GameObject("Colour" + i).AddComponent<RectTransform>();
            holder.SetParent(_card, false);
            Top(holder, new Vector2(24 + i * 47, y), new Vector2(38, 38));
            var ring = Gfx.Img("Ring", holder, Gfx.Ring, Color.white, 38);
            var dot = Gfx.Img("Dot", holder, Gfx.Circle, Places.Colors[i], 28);
            _swatches.Add(ring);
            Ui.Add("ed:col" + i, holder, 3, () => { _place.Col = k; Places.Changed(_place, false); Paint(); }, ring);
        }

        // Icons: the GPS's own, those it lets players choose.
        y -= 38 + 18;
        for (var i = 0; i < icons.Count; i++)
        {
            var d = icons[i];
            var cell = Gfx.Img("Icon" + i, _card, Gfx.Rounded(8), new Color(1, 1, 1, 0.06f), 10);
            cell.type = Image.Type.Sliced;
            var crt = cell.rectTransform;
            Top(crt, new Vector2(22 + i % perRow * 47, y - i / perRow * 46), new Vector2(42, 42));
            var raw = Gfx.Raw("Tex", crt, 30);
            raw.texture = d._icon;
            var id = d._id;
            _cells.Add(cell);
            Ui.Add("ed:icon" + i, crt, 3, () => { _place.Icon = id; Places.Changed(_place, false); Paint(); }, cell);
        }

        // Remove, follow, done.
        ButtonAt("ed:delete", "Delete", new Vector2(22, -h + 22 + 44), 120, new Color(1f, 0.45f, 0.42f), () =>
        {
            var p = _place;
            Shut();
            Places.Delete(p);
        });
        ButtonAt("ed:target", "Set as waypoint", new Vector2(152, -h + 22 + 44), 170, Color.white, () =>
        {
            Waypoints.Set(_place.Pos);
            Close();
        });
        ButtonAt("ed:done", "Done", new Vector2(W - 22 - 116, -h + 22 + 44), 116, Gfx.GpsYellow, Close);
    }

    static void ButtonAt(string id, string label, Vector2 at, float w, Color ink, Action click)
    {
        var b = Gfx.Img(id, _card, Gfx.Rounded(8), new Color(1, 1, 1, 0.08f), 10);
        b.type = Image.Type.Sliced;
        Top(b.rectTransform, at, new Vector2(w, 44));
        var t = Text("Label", b.rectTransform, 18, Vector2.zero, new Vector2(w, 44), TextAlignmentOptions.Center);
        t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        t.rectTransform.anchoredPosition = Vector2.zero;
        t.text = label;
        t.color = ink;
        t.fontStyle = FontStyles.Bold;
        var hot = Ui.Add(id, b.rectTransform, 3, click, b);
        hot.Normal = new Color(1, 1, 1, 0.025f);
        hot.Over = new Color(1, 1, 1, 0.07f);
    }

    static TextMeshProUGUI Text(string name, Transform parent, float size, Vector2 at, Vector2 box, TextAlignmentOptions align)
    {
        var t = Gfx.Text(name, parent, size, align);
        Top(t.rectTransform, at, box);
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    static void Top(RectTransform rt, Vector2 at, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = at;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // Shows what is picked.
    static void Paint()
    {
        if (!IsOpen) return;
        for (var i = 0; i < _swatches.Count; i++)
        {
            var on = i == _place.Col;
            if (Ui.Get("ed:col" + i) is { } h)
            {
                h.Normal = on ? Color.white : new Color(1, 1, 1, 0);
                h.Over = on ? Color.white : new Color(1, 1, 1, 0.45f);
            }
        }
        var icons = Places.Icons;
        for (var i = 0; i < _cells.Count && i < icons.Count; i++)
            if (Ui.Get("ed:icon" + i) is { } h)
            {
                var on = icons[i]._id == _place.Icon;
                h.Normal = on ? new Color(Gfx.GpsYellow.r, Gfx.GpsYellow.g, Gfx.GpsYellow.b, 0.3f) : new Color(1, 1, 1, 0.018f);
                h.Over = on ? new Color(Gfx.GpsYellow.r, Gfx.GpsYellow.g, Gfx.GpsYellow.b, 0.6f) : new Color(1, 1, 1, 0.06f);
            }
        if (Ui.Get("ed:name") is { } nh)
        {
            nh.Normal = new Color(1, 1, 1, _typing ? 0.035f : 0.02f);
            nh.Over = new Color(1, 1, 1, 0.045f);
        }
        Ui.Paint();
    }

    // --- typing the name ---

    static Keyboard _kb;
    static readonly List<char> _typed = new();

    public static void Tick()
    {
        if (!IsOpen) return;
        Hook();
        var kb = Keyboard.current;
        if (_typing && kb != null)
        {
            var name = _place.Name;
            foreach (var c in _typed)
            {
                if (c == '\b') { if (name.Length > 0) name = name[..^1]; }
                else if (!char.IsControl(c) && c != '|' && name.Length < 24) name += c;
            }
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { _typing = false; Paint(); }
            if (name != _place.Name)
            {
                _place.Name = name;
                Places.Changed(_place, false);
            }
        }
        _typed.Clear();
        var blink = _typing && Mathf.Repeat(Time.unscaledTime, 1) < 0.55f;
        _name.text = (string.IsNullOrEmpty(_place.Name) ? "" : _place.Name) + (blink ? "<color=#FFF500>|</color>" : _typing ? "<color=#0000>|</color>" : "");
    }

    static void Hook()
    {
        var kb = Keyboard.current;
        if (kb == null || _kb != null && _kb.Pointer == kb.Pointer) return;
        _kb = kb;
        kb.add_onTextInput((Il2CppSystem.Action<char>)(c => Core.Safe(() => { if (Typing) _typed.Add(c); })));
    }

    public static bool Contains(Vector2 screen) => IsOpen && RectTransformUtility.RectangleContainsScreenPoint(_card, screen, null);
}
