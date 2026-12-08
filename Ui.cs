using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// Something on the pause map that can be pointed at and pressed: by the mouse, or by a gamepad moving a focus frame
// between them (in the direction pushed, to the nearest one that way).
public sealed class Hot
{
    public string Id;
    public RectTransform Rt;
    public Action Click;
    public Graphic G;
    public Color Normal = Color.white, Over = Color.white;
    public string Tip;
    // 1: the list, 2: the buttons on the right, 3: the marker editor.
    public int Zone;
    // Only counts inside this (the list's scrolling window).
    public RectTransform Clip;

    public bool Live => Rt && Rt.gameObject.activeInHierarchy && (!Clip || Inside(Center));

    public Vector2 Center => Rt.TransformPoint(Rt.rect.center);

    public bool Contains(Vector2 screen) => RectTransformUtility.RectangleContainsScreenPoint(Rt, screen, null) && (!Clip || Inside(screen));

    bool Inside(Vector2 screen) => RectTransformUtility.RectangleContainsScreenPoint(Clip, screen, null);
}

public static class Ui
{
    public static readonly List<Hot> Hots = new();
    static readonly Dictionary<string, Hot> _byId = new();
    public static Hot Get(string id) => id != null && _byId.TryGetValue(id, out var h) ? h : null;
    public static Hot Hover, Focus;
    static Image _frame;
    static TextMeshProUGUI _tip;
    static Material _shaded;

    public static void Clear()
    {
        Hots.Clear();
        _byId.Clear();
        Hover = Focus = null;
        _frame = null;
        _tip = null;
    }

    public static Hot Add(string id, RectTransform rt, int zone, Action click, Graphic g = null, string tip = null)
    {
        if (_byId.TryGetValue(id, out var old)) Hots.Remove(old);
        var h = new Hot { Id = id, Rt = rt, Zone = zone, Click = click, G = g, Tip = tip };
        if (g) h.Normal = h.Over = g.color;
        Hots.Add(h);
        _byId[id] = h;
        return h;
    }

    public static void Drop(Func<Hot, bool> which)
    {
        foreach (var h in Hots) if (which(h)) _byId.Remove(h.Id);
        Hots.RemoveAll(h => which(h));
    }

    // Colours: what each is at rest and under the pointer (or the gamepad's frame).
    public static void Paint()
    {
        foreach (var h in Hots)
            if (h.G) h.G.color = h == Hover || h == Focus ? h.Over : h.Normal;
    }

    // The mouse: what it is over (only in the open editor, when there is one).
    public static Hot At(Vector2 screen, bool editor)
    {
        Hot found = null;
        foreach (var h in Hots)
        {
            if (editor != (h.Zone == 3) || !h.Live || !h.Contains(screen)) continue;
            found = h;
        }
        return found;
    }

    // The gamepad: from the focused one, the nearest in the direction pushed, in the same zone.
    public static Hot Step(Hot from, Vector2 dir, int zone)
    {
        if (from == null || !from.Live) return First(zone);
        var c = from.Center;
        Hot best = null;
        var bestScore = float.MaxValue;
        foreach (var h in Hots)
        {
            if (h == from || h.Zone != zone || !h.Rt || !h.Rt.gameObject.activeInHierarchy) continue;
            var v = h.Center - c;
            var along = Vector2.Dot(v, dir);
            if (along < 4) continue;
            var side = Mathf.Abs(dir.x * v.y - dir.y * v.x);
            var score = along + side * 2.5f;
            if (score < bestScore) { bestScore = score; best = h; }
        }
        return best ?? from;
    }

    public static Hot First(int zone)
    {
        Hot best = null;
        foreach (var h in Hots)
        {
            if (h.Zone != zone || !h.Live) continue;
            if (best == null || h.Center.y > best.Center.y + 2 || Mathf.Abs(h.Center.y - best.Center.y) <= 2 && h.Center.x < best.Center.x) best = h;
        }
        return best;
    }

    // The gamepad's focus frame, drawn around the focused one.
    public static void Frame(RectTransform layer)
    {
        if (!_frame)
        {
            _frame = Gfx.Img("Focus", layer, Gfx.Rounded(8, 2), Gfx.GpsYellow, 10);
            _frame.type = Image.Type.Sliced;
        }
        var on = Focus != null && Focus.Rt && Focus.Rt.gameObject.activeInHierarchy;
        if (_frame.gameObject.activeSelf != on) _frame.gameObject.SetActive(on);
        if (!on) return;
        var rt = _frame.rectTransform;
        if (rt.parent != Focus.Rt) rt.SetParent(Focus.Rt, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-4, -3);
        rt.offsetMax = new Vector2(4, 3);
        rt.SetAsLastSibling();
    }

    // A short name beside what is pointed at.
    public static void Tip(RectTransform layer, Hot h)
    {
        if (!_tip)
        {
            _tip = Shaded(Gfx.Text("Tip", layer, 17, TextAlignmentOptions.Right));
            _tip.rectTransform.pivot = new Vector2(1, 0.5f);
            _tip.rectTransform.sizeDelta = new Vector2(300, 30);
        }
        var on = h != null && !string.IsNullOrEmpty(h.Tip) && h.Zone == 2;
        if (_tip.gameObject.activeSelf != on) _tip.gameObject.SetActive(on);
        if (!on) return;
        _tip.text = h.Tip;
        var rt = _tip.rectTransform;
        rt.SetParent(h.Rt, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
        rt.anchoredPosition = new Vector2(-12, 0);
    }

    // Text that reads over any ground without a plate behind it: a soft dark edge around the letters.
    public static TextMeshProUGUI Shaded(TextMeshProUGUI t)
    {
        try
        {
            if (!_shaded)
            {
                _shaded = new Material(t.fontSharedMaterial) { name = "MinimapShadedText", hideFlags = HideFlags.HideAndDontSave };
                _shaded.EnableKeyword("UNDERLAY_ON");
                _shaded.SetColor("_UnderlayColor", new Color(0, 0, 0, 0.85f));
                _shaded.SetFloat("_UnderlayOffsetX", 0.35f);
                _shaded.SetFloat("_UnderlayOffsetY", -0.35f);
                _shaded.SetFloat("_UnderlayDilate", 0.45f);
                _shaded.SetFloat("_UnderlaySoftness", 0.55f);
            }
            t.fontSharedMaterial = _shaded;
        }
        catch (Exception e) { Core.Err(e); }
        return t;
    }

    // An icon with a soft dark copy under it, readable over any ground.
    public static Image Icon(string name, Transform parent, Sprite s, Color c, float size)
    {
        var holder = new GameObject(name).AddComponent<RectTransform>();
        holder.SetParent(parent, false);
        holder.sizeDelta = new Vector2(size, size);
        var shade = Gfx.Img("Shade", holder, s, new Color(0, 0, 0, 0.55f), size + 3);
        shade.rectTransform.anchoredPosition = new Vector2(0.8f, -0.8f);
        var main = Gfx.Img("Main", holder, s, c, size);
        return main;
    }

    public static void SetIcon(Image main, Sprite s)
    {
        if (main.sprite == s) return;
        main.sprite = s;
        if (main.transform.parent.Find("Shade") is { } sh) sh.GetComponent<Image>().sprite = s;
    }

    // --- the gamepad: a stick or pad push as one step (repeating while held) ---

    static Vector2 _held;
    static float _repeatAt;

    public static Vector2 NavStep(Gamepad pad)
    {
        var d = pad.dpad.ReadValue() + pad.leftStick.ReadValue();
        var dir = Vector2.zero;
        if (Mathf.Abs(d.x) > 0.6f || Mathf.Abs(d.y) > 0.6f)
            dir = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? new Vector2(Mathf.Sign(d.x), 0) : new Vector2(0, Mathf.Sign(d.y));
        if (dir == Vector2.zero) { _held = default; return default; }
        var now = Time.unscaledTime;
        if (dir != _held) { _held = dir; _repeatAt = now + 0.38f; return dir; }
        if (now < _repeatAt) return default;
        _repeatAt = now + 0.11f;
        return dir;
    }
}
