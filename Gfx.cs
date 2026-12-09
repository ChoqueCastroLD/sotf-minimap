using SonsSdk;
using TMPro;
using UnityEngine.UI;

namespace Minimap;

// The map's UI pieces, drawn once in code: rounded panels, the player arrow, pins and dots.
public static class Gfx
{
    static readonly Dictionary<string, Sprite> _cache = new();

    static Sprite Make(string key, int w, int h, Func<float, float, Color> px, Vector4 border = default)
    {
        if (_cache.TryGetValue(key, out var s) && s) return s;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Minimap" + key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var cols = new Color[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                cols[y * w + x] = px(x + 0.5f, y + 0.5f);
        t.SetPixels(cols);
        t.Apply(false, true);
        s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
        s.hideFlags = HideFlags.HideAndDontSave;
        return _cache[key] = s;
    }

    static float Box(float x, float y, float w, float h, float r)
    {
        var dx = Mathf.Max(Mathf.Abs(x - w / 2) - (w / 2 - r), 0);
        var dy = Mathf.Max(Mathf.Abs(y - h / 2) - (h / 2 - r), 0);
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    // A rounded rectangle (9-sliced), filled; or only its outline of thickness `line`.
    public static Sprite Rounded(int r, float line = 0)
    {
        var n = r * 2 + 4;
        return Make($"round{r}_{line}", n, n, (x, y) =>
        {
            var d = Box(x, y, n, n, r);
            var a = Mathf.Clamp01(0.5f - d);
            if (line > 0) a *= Mathf.Clamp01(d + line + 0.5f);
            return new Color(1, 1, 1, a);
        }, new Vector4(r + 1, r + 1, r + 1, r + 1));
    }

    public static Sprite Circle => Make("circle", 64, 64, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(32, 32));
        return new Color(1, 1, 1, Mathf.Clamp01(30.5f - d));
    });

    public static Sprite Ring => Make("ring", 64, 64, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(32, 32));
        return new Color(1, 1, 1, Mathf.Clamp01(30.5f - d) * Mathf.Clamp01(d - 25.5f));
    });

    // A soft rounded-box shadow (9-sliced): radius r, fading out over `blur` around it.
    public static Sprite SoftBox(int r, int blur)
    {
        var R = r + blur;
        var n = R * 2 + 4;
        return Make($"soft{r}_{blur}", n, n, (x, y) =>
        {
            var d = Box(x - 2, y - 2, n - 4, n - 4, R);
            var a = Mathf.Clamp01(-d / blur);
            return new Color(1, 1, 1, a * a * (3 - 2 * a));
        }, new Vector4(R + 2, R + 2, R + 2, R + 2));
    }

    // A large disc (the round minimap's window and mask) and its rim: fine enough to stay smooth at any HUD size.
    public static Sprite Disc => Make("disc", 512, 512, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(256, 256));
        return new Color(1, 1, 1, Mathf.Clamp01(254.5f - d));
    });

    public static Sprite Rim(float line) => Make("rim" + line, 512, 512, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(256, 256));
        return new Color(1, 1, 1, Mathf.Clamp01(254.5f - d) * Mathf.Clamp01(d - (254.5f - line)));
    });

    // A soft round shadow.
    public static Sprite Glow => Make("glow", 256, 256, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(128, 128)) / 128f;
        var a = Mathf.Clamp01((1 - d) / 0.12f);
        return new Color(1, 1, 1, a * a * (3 - 2 * a));
    });

    // The player arrow: a chevron pointing up, white with a dark edge.
    public static Sprite Arrow => Make("arrow", 64, 64, (x, y) =>
    {
        var inside = Chevron(x, y, 0);
        var edge = Chevron(x, y, 3.5f);
        var c = Color.Lerp(new Color(0.08f, 0.09f, 0.1f, 1), Color.white, inside);
        c.a = Mathf.Max(edge * 0.9f, inside);
        return c;
    });

    static float Chevron(float x, float y, float grow)
    {
        // Distance to an arrow head: tip at the top, two wings, a notch at the bottom.
        Vector2 p = new(x - 32, y - 32);
        Vector2 tip = new(0, 26 + grow), l = new(-20 - grow, -24 - grow), r = new(20 + grow, -24 - grow), notch = new(0, -12 + grow * 0.6f);
        var inside = In(p, tip, r, notch) || In(p, tip, notch, l);
        var d = Mathf.Min(Seg(p, tip, r), Seg(p, r, notch), Seg(p, notch, l), Seg(p, l, tip));
        return inside ? 1 : Mathf.Clamp01(1 - d);
    }

    static bool In(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float s(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        var d1 = s(p, a, b); var d2 = s(p, b, c); var d3 = s(p, c, a);
        var neg = d1 < 0 || d2 < 0 || d3 < 0;
        var pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static float Seg(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    // A map pin: a round head on a point, with a dark rim and a hole.
    public static Sprite Pin => Make("pin", 64, 80, (x, y) =>
    {
        Vector2 p = new(x - 32, y - 50);
        var head = 28 - p.magnitude;
        // the point below the head
        var cone = y < 50 ? (20 - Mathf.Abs(p.x) * (60f / Mathf.Max(1, y + 4)) * 0.5f) : -1;
        var shape = Mathf.Max(head, Mathf.Min(cone, y - 2));
        var a = Mathf.Clamp01(shape + 0.5f);
        var rim = Mathf.Clamp01(shape - 3.5f);
        var hole = Mathf.Clamp01(p.magnitude - 9.5f);
        var c = Color.Lerp(new Color(0.08f, 0.08f, 0.1f), Color.white, rim * hole);
        c.a = a * Mathf.Max(hole, 0.85f);
        return c;
    });

    // A waypoint: a small diamond with a thin dark rim and a dark dot in the middle, like the game's flat map glyphs.
    // Only the light part takes the Image colour, so the rim stays dark whatever the player colour.
    public static Sprite Diamond => Make("diamond", 64, 64, (x, y) =>
    {
        float u = x / 32 - 1, v = y / 32 - 1, px = 1 / 32f;
        var d = (Mathf.Abs(u) + Mathf.Abs(v)) * 0.7071f;
        var outer = Mathf.Clamp01((0.66f - d) / px + 0.5f);
        var core = Mathf.Clamp01((0.53f - d) / px + 0.5f);
        var dot = Mathf.Clamp01((Len(u, v) - 0.12f) / px + 0.5f);
        var c = Color.Lerp(new Color(0.05f, 0.055f, 0.06f), Color.white, core * dot);
        c.a = outer * 0.96f;
        return c;
    });

    // A distance under a waypoint: small text on a faint plate that hugs it (Fit sizes it when the text changes).
    public static TextMeshProUGUI Tag(string name, Transform parent, float size)
    {
        var t = Label(name, parent, size, Vector2.zero);
        var plate = t.transform.parent.GetComponent<Image>();
        plate.sprite = Rounded(6);
        plate.color = new Color(0.04f, 0.045f, 0.05f, 0.62f);
        t.fontStyle = FontStyles.Normal;
        return t;
    }

    public static void Fit(TextMeshProUGUI t, string text)
    {
        if (t.text == text) return;
        t.text = text;
        t.transform.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(t.preferredWidth + 10, t.fontSize + 5);
    }

    static TMP_FontAsset _font;
    static TMP_FontAsset Font => _font ??= GameResources.GetFont("RobotoCondensed-Bold SDF") ?? GameResources.GetFont("RobotoCondensed-Regular SDF") ?? GameResources.GetFont("Roboto-Regular SDF") ?? TMP_Settings.defaultFontAsset;

    public static TextMeshProUGUI Text(string name, Transform parent, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.font = Font;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        return t;
    }

    // A short text on a small dark plate (distances on the map).
    public static TextMeshProUGUI Label(string name, Transform parent, float size, Vector2 at)
    {
        var plate = Img(name, parent, Rounded(10), new Color(0.06f, 0.07f, 0.08f, 0.82f), 10);
        plate.type = Image.Type.Sliced;
        var r = plate.rectTransform;
        r.anchoredPosition = at;
        r.sizeDelta = new Vector2(size * 4.6f, size + 8);
        var t = Text("Text", r, size, TextAlignmentOptions.Center);
        t.fontStyle = FontStyles.Bold;
        var tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        return t;
    }

    public static Image Img(string name, Transform parent, Sprite s, Color c, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var i = go.AddComponent<Image>();
        i.sprite = s;
        i.color = c;
        i.raycastTarget = false;
        i.rectTransform.sizeDelta = new Vector2(size, size * s.rect.height / s.rect.width);
        return i;
    }

    public static GameObject Canvas(string name, int order)
    {
        var go = new GameObject(name);
        Object.DontDestroyOnLoad(go);
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var s = go.AddComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920, 1080);
        s.matchWidthOrHeight = 1;
        return go;
    }

    // --- the game's own GPS pieces (sprites borrowed from its tracker; ours drawn in code when it is not found) ---

    static Sprite _vArrow, _vCircle;
    static float _nextLook;

    static void LookVanilla()
    {
        if (_vArrow && _vCircle || Time.unscaledTime < _nextLook) return;
        _nextLook = Time.unscaledTime + 10;
        try
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<Sons.Gameplay.GPS.GPSTrackerSystem>())
            {
                if (!t) continue;
                if (!_vArrow && t._playerArrow)
                    foreach (var img in t._playerArrow.GetComponentsInChildren<Image>(true))
                        if (img.sprite && img.sprite.name == "Arrow") { _vArrow = img.sprite; break; }
                if (!_vCircle && t._gpsLocatorVisual)
                    foreach (var img in t._gpsLocatorVisual.GetComponentsInChildren<Image>(true))
                        if (img.sprite && img.sprite.name == "Circle") { _vCircle = img.sprite; break; }
                if (_vArrow && _vCircle) break;
            }
        }
        catch (Exception e) { Core.Err(e); }
    }

    public static Sprite GpsArrow { get { LookVanilla(); return _vArrow ? _vArrow : Arrow; } }
    public static Sprite GpsCircle { get { LookVanilla(); return _vCircle ? _vCircle : Circle; } }
    public static bool HasGpsArrow { get { LookVanilla(); return _vArrow; } }

    // The GPS player arrow: a dark arrow with a coloured one inside (yellow for you, the player colour for others).
    public static (RectTransform rt, Image inner) PlayerArrow(string name, Transform parent, float size, Color inside)
    {
        var outer = Img(name, parent, GpsArrow, HasGpsArrow ? Color.black : Color.white, size);
        var rt = outer.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        var inner = Img("Inner", rt, GpsArrow, inside, size * 0.58f);
        inner.rectTransform.anchoredPosition = new Vector2(0, -size * 0.02f);
        if (!HasGpsArrow) inner.gameObject.SetActive(false);
        rt.gameObject.SetActive(false);
        return (rt, inner);
    }

    public static readonly Color GpsYellow = new(1f, 0.961f, 0f);

    public static RawImage Raw(string name, Transform parent, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var r = go.AddComponent<RawImage>();
        r.raycastTarget = false;
        r.rectTransform.sizeDelta = new Vector2(size, size);
        return r;
    }

    // --- small line icons for the pause map's list and buttons (white, tinted by the Image colour) ---

    // An icon from a distance function over [-1, 1]² (negative inside), anti-aliased over a pixel.
    static Sprite Shape(string key, Func<float, float, float> sdf, int n = 48) => Make("icon_" + key, n, n, (x, y) =>
    {
        var px = 2f / n;
        var d = sdf(x / n * 2 - 1, 1 - (1 - y / n) * 2);
        return new Color(1, 1, 1, Mathf.Clamp01(0.5f - d / px));
    });

    static float Len(float x, float y) => Mathf.Sqrt(x * x + y * y);
    static float SegD(float px, float py, float ax, float ay, float bx, float by) => Seg(new Vector2(px, py), new Vector2(ax, ay), new Vector2(bx, by));

    // An eye (shown), and the same struck through (hidden).
    public static Sprite Eye => Shape("eye", (x, y) =>
    {
        var lid = Mathf.Max(Len(x, y - 0.75f) - 1.05f, Len(x, y + 0.75f) - 1.05f);
        var outline = Mathf.Abs(lid) - 0.09f;
        var pupil = Len(x, y) - 0.22f;
        return Mathf.Min(outline, pupil);
    });

    public static Sprite EyeOff => Shape("eyeoff", (x, y) =>
    {
        var lid = Mathf.Max(Len(x, y - 0.75f) - 1.05f, Len(x, y + 0.75f) - 1.05f);
        var outline = Mathf.Abs(lid) - 0.09f;
        var slash = SegD(x, y, -0.75f, -0.75f, 0.75f, 0.75f) - 0.1f;
        var gap = SegD(x, y, -0.75f, -0.75f, 0.75f, 0.75f) - 0.24f;
        return Mathf.Min(Mathf.Max(outline, -gap), slash);
    });

    // A four-point sparkle: highlight.
    public static Sprite Sparkle => Shape("sparkle", (x, y) =>
    {
        float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
        return Mathf.Pow(ax, 0.55f) + Mathf.Pow(ay, 0.55f) - 0.95f;
    });

    // Cross-hairs: set as the target.
    public static Sprite Target => Shape("target", (x, y) =>
    {
        var ring = Mathf.Abs(Len(x, y) - 0.55f) - 0.09f;
        var ax = Mathf.Abs(x);
        var ay = Mathf.Abs(y);
        var ticks = Mathf.Min(Mathf.Max(ax - 0.09f, Mathf.Abs(ay - 0.75f) - 0.22f), Mathf.Max(ay - 0.09f, Mathf.Abs(ax - 0.75f) - 0.22f));
        var dot = Len(x, y) - 0.14f;
        return Mathf.Min(Mathf.Min(ring, ticks), dot);
    });

    // A small triangle pointing right (turned down when a group is open).
    public static Sprite Fold => Shape("chevron", (x, y) => Mathf.Min(SegD(x, y, -0.25f, 0.55f, 0.3f, 0), SegD(x, y, 0.3f, 0, -0.25f, -0.55f)) - 0.13f);

    public static Sprite Plus => Shape("plus", (x, y) => Mathf.Min(SegD(x, y, -0.6f, 0, 0.6f, 0), SegD(x, y, 0, -0.6f, 0, 0.6f)) - 0.11f);

    public static Sprite Cross => Shape("cross", (x, y) => Mathf.Min(SegD(x, y, -0.5f, -0.5f, 0.5f, 0.5f), SegD(x, y, -0.5f, 0.5f, 0.5f, -0.5f)) - 0.11f);

    public static Sprite Pencil => Shape("pencil", (x, y) =>
    {
        var body = SegD(x, y, -0.55f, -0.55f, 0.5f, 0.5f) - 0.16f;
        return Mathf.Max(body, -(SegD(x, y, 0.28f, 0.28f, 0.6f, 0.6f) - 0.05f));
    });

    // A house: buildings on the minimap.
    public static Sprite House => Shape("house", (x, y) =>
    {
        var walls = Mathf.Max(Mathf.Abs(x) - 0.55f, Mathf.Abs(y + 0.32f) - 0.42f);
        var roof = Mathf.Max(0.08f - y, (Mathf.Abs(x) + y) * 0.7f - 0.58f);
        var door = Mathf.Max(Mathf.Abs(x) - 0.14f, Mathf.Abs(y + 0.55f) - 0.22f);
        return Mathf.Max(Mathf.Min(walls, roof), -door);
    });

    // A diagonal stroke, laid over a button's icon when what it shows is switched off.
    public static Sprite Slash => Shape("slash", (x, y) => SegD(x, y, -0.7f, -0.7f, 0.7f, 0.7f) - 0.09f);

    // A map pin outline: icons on the minimap.
    public static Sprite PinIcon => Shape("pinicon", (x, y) =>
    {
        var head = Len(x, y - 0.25f) - 0.5f;
        var tip = Mathf.Max(Mathf.Abs(x) * 1.6f + (y + 0.1f) * 0.9f - 0.45f, -y - 0.85f);
        var body = Mathf.Min(head, Mathf.Max(tip, y - 0.25f));
        var hole = Len(x, y - 0.25f) - 0.2f;
        return Mathf.Max(body, -hole);
    });

    // The minimap window: its visibility setting.
    public static Sprite Window => Shape("window", (x, y) =>
    {
        var outer = Box(x * 24 + 24, y * 24 + 24, 48, 34, 8) / 24f;
        return Mathf.Abs(outer) - 0.09f;
    });

    // --- the vitals bars' glyphs ---

    // A heart (health), from the usual heart distance function.
    public static Sprite Heart => Shape("heart", (x, y) =>
    {
        const float k = 0.62f;
        float px = Mathf.Abs(x) * k, py = y * k + 0.56f;
        float d;
        if (py + px > 1) d = Len(px - 0.25f, py - 0.75f) - 0.35355f;
        else
        {
            var m = 0.5f * Mathf.Max(px + py, 0);
            d = Mathf.Sqrt(Mathf.Min((px * px) + (py - 1) * (py - 1), (px - m) * (px - m) + (py - m) * (py - m))) * Mathf.Sign(px - py);
        }
        return d / k;
    }, 64);

    // A lightning bolt (stamina).
    public static Sprite Bolt => Shape("bolt", (x, y) =>
    {
        var a = SegD(x, y, 0.32f, 0.86f, -0.26f, 0.02f);
        var b = SegD(x, y, -0.26f, 0.02f, 0.26f, 0.02f);
        var c = SegD(x, y, 0.26f, 0.02f, -0.32f, -0.86f);
        return Mathf.Min(a - 0.2f + y * 0.05f, Mathf.Min(b - 0.2f, c - 0.2f - y * 0.05f));
    }, 64);

    // A shield (armour): two arcs meeting in a point at the bottom, cut flat on top.
    public static Sprite Shield => Shape("shield", (x, y) =>
    {
        var v = Mathf.Max(Len(x - 0.55f, y - 0.25f) - 1.25f, Len(x + 0.55f, y - 0.25f) - 1.25f);
        return Mathf.Max(v, y - 0.78f);
    }, 64);

    // A crisp ring for the vitals badges (radially filled).
    public static Sprite RingHi => Make("ringhi", 128, 128, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(64, 64));
        return new Color(1, 1, 1, Mathf.Clamp01(62.5f - d) * Mathf.Clamp01(d - 52.5f));
    });

    public static Sprite DiscHi => Make("dischi", 128, 128, (x, y) =>
    {
        var d = Vector2.Distance(new Vector2(x, y), new Vector2(64, 64));
        return new Color(1, 1, 1, Mathf.Clamp01(62.5f - d));
    });

    public static string Distance(float m) => m >= 1000 ? (m / 1000f).ToString(m >= 10000 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " km" : (Mathf.Round(m / 10) * 10).ToString("0") + " m";
}
