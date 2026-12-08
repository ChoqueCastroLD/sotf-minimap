using Sons.Gui;
using TheForest.Utils;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The whole island in the pause menu, north up, beside the menu buttons. Drag to move, wheel to zoom, click to place
// your waypoint, right click to remove it. What nobody has seen yet stays under a dark veil.
public static class FullMap
{
    public static float Pitch = 62, Fov = 30;
    static GameObject _root;
    static RectTransform _panel, _map, _arrow, _wp;
    static RawImage _img;
    static TextMeshProUGUI _hint, _scale, _wpText;
    static RenderTexture _rt;
    static readonly List<(RectTransform rt, Image img)> _mates = new(), _pins = new();
    static bool _open, _dirty;
    static Vector2 _center;
    static float _radius = 700;
    static Matrix4x4 _view, _proj, _vp;
    static Vector2 _press, _last;
    static bool _pressed, _dragging;
    static float _nextRender;

    public static void Dirty() => _dirty = true;

    public static void Open()
    {
        if (!Core.InGame || !LocalPlayer.Transform || Config.Off) return;
        if (!_root) Build();
        var p = LocalPlayer.Transform.position;
        _center = new Vector2(p.x, p.z);
        _open = true;
        _dirty = true;
        _root.SetActive(true);
        Island.FogDirtyAll();
    }

    public static void Close()
    {
        _open = false;
        _pressed = _dragging = false;
        if (_root) _root.SetActive(false);
    }

    public static void Clear()
    {
        Close();
        if (_root) Object.Destroy(_root);
        _root = null;
        _mates.Clear();
        _pins.Clear();
    }

    static void Build()
    {
        _root = Gfx.Canvas("MinimapFull", 30000);
        _root.AddComponent<GraphicRaycaster>();
        var panel = Gfx.Img("Panel", _root.transform, Gfx.Rounded(24), new Color(0.06f, 0.07f, 0.08f, 0.94f), 100);
        panel.type = Image.Type.Sliced;
        _panel = panel.rectTransform;
        _panel.anchorMin = _panel.anchorMax = new Vector2(1, 0.5f);
        _panel.pivot = new Vector2(1, 0.5f);
        panel.gameObject.AddComponent<UnityEngine.UI.Mask>().showMaskGraphic = true;

        var img = new GameObject("Map").AddComponent<RawImage>();
        img.transform.SetParent(_panel, false);
        img.raycastTarget = false;
        _img = img;
        _map = img.rectTransform;
        _map.anchorMin = Vector2.zero;
        _map.anchorMax = Vector2.one;
        _map.offsetMin = new Vector2(8, 44);
        _map.offsetMax = new Vector2(-8, -8);

        foreach (var i in Enumerable.Range(0, 4)) _pins.Add(Marker("Pin" + i, _map, Gfx.Pin, Color.white, 24));
        _wp = Marker("Waypoint", _map, Gfx.Pin, Waypoints.MineColor, 32).rt;
        _wp.pivot = new Vector2(0.5f, 0.05f);
        _wpText = Gfx.Label("Distance", _wp, 20, new Vector2(0, 52));
        foreach (var i in Enumerable.Range(0, 7)) _mates.Add(Marker("Mate" + i, _map, Gfx.Arrow, Color.white, 26));
        _arrow = Marker("Player", _map, Gfx.Arrow, Color.white, 34).rt;

        var frame = Gfx.Img("Frame", _panel, Gfx.Rounded(24, 2.2f), new Color(1, 1, 1, 0.18f), 100);
        frame.type = Image.Type.Sliced;
        var fr = frame.rectTransform;
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = Vector2.one;
        fr.offsetMin = fr.offsetMax = Vector2.zero;

        var n = Gfx.Img("North", _panel, Gfx.Circle, new Color(0.08f, 0.09f, 0.1f, 0.95f), 34);
        n.rectTransform.anchorMin = n.rectTransform.anchorMax = new Vector2(0.5f, 1);
        n.rectTransform.anchoredPosition = new Vector2(0, -28);
        Gfx.Img("Ring", n.transform, Gfx.Ring, new Color(1, 1, 1, 0.35f), 34);
        var nt = Gfx.Text("N", n.transform, 20, TextAlignmentOptions.Center);
        nt.text = "N";
        nt.rectTransform.sizeDelta = new Vector2(34, 34);

        _hint = Gfx.Text("Hint", _panel, 18, TextAlignmentOptions.Left);
        _hint.rectTransform.anchorMin = _hint.rectTransform.anchorMax = new Vector2(0, 0);
        _hint.rectTransform.pivot = new Vector2(0, 0.5f);
        _hint.rectTransform.anchoredPosition = new Vector2(18, 22);
        _hint.color = new Color(1, 1, 1, 0.75f);
        _scale = Gfx.Text("Scale", _panel, 18, TextAlignmentOptions.Right);
        _scale.rectTransform.anchorMin = _scale.rectTransform.anchorMax = new Vector2(1, 0);
        _scale.rectTransform.pivot = new Vector2(1, 0.5f);
        _scale.rectTransform.anchoredPosition = new Vector2(-18, 22);
        _scale.color = new Color(1, 1, 1, 0.75f);
        _root.SetActive(false);
    }

    static (RectTransform rt, Image img) Marker(string name, Transform parent, Sprite s, Color c, float size)
    {
        var i = Gfx.Img(name, parent, s, c, size);
        var rt = i.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.gameObject.SetActive(false);
        return (rt, i);
    }

    static bool SubMenu()
    {
        var pm = PauseMenu._instance;
        return !pm || !PauseMenu.IsActive || pm._optionsMenuActive || pm._playersMenuActive || pm._saveMenuActive || pm._loadMenuActive;
    }

    public static void Tick()
    {
        if (!_open || !_root) return;
        var hide = SubMenu();
        if (_root.activeSelf == hide) _root.SetActive(!hide);
        if (hide) return;
        Layout();
        Render.UpdateTint();
        if (Island.Repaint(6)) _dirty = true;
        Input();
        if (_dirty && Time.unscaledTime >= _nextRender)
        {
            _nextRender = Time.unscaledTime + 1f / 30;
            _dirty = false;
            Draw();
        }
        Markers();
    }

    static Vector2 _screen;

    static void Layout()
    {
        var scr = new Vector2(Screen.width, Screen.height);
        if (scr == _screen) return;
        _screen = scr;
        var scale = _root.GetComponent<Canvas>().scaleFactor;
        var w = scr.x / scale;
        var h = scr.y / scale;
        var size = Mathf.Min(h * 0.8f, w * 0.52f);
        _panel.sizeDelta = new Vector2(size, size + 36);
        _panel.anchoredPosition = new Vector2(-w * 0.06f, 0);
        _hint.text = Lang.T(Lang.Hint);
        _dirty = true;
    }

    static void Input()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        var pos = mouse.position.ReadValue();
        var over = RectTransformUtility.RectangleContainsScreenPoint(_map, pos, null);
        var px = _map.rect.width * _root.GetComponent<Canvas>().scaleFactor;
        var perPixel = _radius * 2 / Mathf.Max(1, px);
        if (over)
        {
            var wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                // Zoom about the cursor: the ground under it stays under it.
                var before = Ground(pos);
                _radius = Mathf.Clamp(_radius * (wheel > 0 ? 0.85f : 1 / 0.85f), 120, 2400);
                Camera();
                var after = Ground(pos);
                if (before.HasValue && after.HasValue) _center += new Vector2(before.Value.x - after.Value.x, before.Value.z - after.Value.z);
                _dirty = true;
            }
            if (mouse.leftButton.wasPressedThisFrame) { _pressed = true; _dragging = false; _press = _last = pos; }
            if (mouse.rightButton.wasPressedThisFrame) Waypoints.Remove();
        }
        if (_pressed)
        {
            if (mouse.leftButton.isPressed)
            {
                if (!_dragging && (pos - _press).magnitude > 6) _dragging = true;
                if (_dragging)
                {
                    var d = pos - _last;
                    _center -= new Vector2(d.x, d.y / Mathf.Sin(Pitch * Mathf.Deg2Rad)) * perPixel;
                    _dirty = true;
                }
                _last = pos;
            }
            else
            {
                if (!_dragging && over && Ground(pos) is { } hit) Waypoints.Set(hit);
                _pressed = _dragging = false;
            }
        }
        // Keep the island in view: zoomed out, the centre is held in so the map does not slide off into the sea.
        var min = World.Min;
        _center.x = Hold(_center.x, min.x, World.Size.x, _radius);
        _center.y = Hold(_center.y, min.y, World.Size.y, _radius * 0.8f);
    }

    static float Hold(float c, float lo, float size, float r)
    {
        var inset = Mathf.Min(r * 0.85f, size * 0.5f);
        return Mathf.Clamp(c, lo + inset, lo + size - inset);
    }

    static void Camera()
    {
        var rot = Quaternion.Euler(Pitch, 0, 0);
        var dist = _radius / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        var look = new Vector3(_center.x, World.Sea + 40, _center.y);
        var eye = look - rot * Vector3.forward * dist;
        _view = Render.View(eye, rot);
        _proj = Matrix4x4.Perspective(Fov, 1, dist * 0.2f, dist * 4f);
        _vp = _proj * _view;
    }

    static void Draw()
    {
        var px = Mathf.RoundToInt(Mathf.Clamp(_map.rect.width * _root.GetComponent<Canvas>().scaleFactor, 256, 2048));
        var rt = Render.Target(ref _rt, px, px);
        _img.texture = rt;
        Camera();
        Render.Draw(rt, _view, _proj, false, null);
        _scale.text = Gfx.Distance(_radius * 2);
    }

    // The ground under a screen point: a ray from the map's view, marched over the terrain.
    static Vector3? Ground(Vector2 screen)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_map, screen, null, out var local)) return null;
        var r = _map.rect;
        var ndc = new Vector2((local.x - r.x) / r.width * 2 - 1, (local.y - r.y) / r.height * 2 - 1);
        var inv = _vp.inverse;
        var a = inv.MultiplyPoint(new Vector3(ndc.x, ndc.y, -1));
        var b = inv.MultiplyPoint(new Vector3(ndc.x, ndc.y, 1));
        var dir = (b - a).normalized;
        var len = (b - a).magnitude;
        for (var t = 0f; t < len; t += 4)
        {
            var q = a + dir * t;
            var g = Mathf.Max(World.H(q.x, q.z), World.Sea);
            if (q.y <= g)
            {
                q.y = g;
                return World.Inside(q.x, q.z) ? q : null;
            }
        }
        return null;
    }

    static bool Project(Vector3 w, out Vector2 local)
    {
        var c = _vp * new Vector4(w.x, w.y, w.z, 1);
        local = default;
        if (c.w <= 0.01f) return false;
        var half = _map.rect.size * 0.5f;
        local = new Vector2(c.x / c.w * half.x, c.y / c.w * half.y);
        return Mathf.Abs(local.x) <= half.x + 20 && Mathf.Abs(local.y) <= half.y + 20;
    }

    static void Markers()
    {
        var p = LocalPlayer.Transform.position;
        _arrow.gameObject.SetActive(Project(p, out var me));
        _arrow.anchoredPosition = me;
        _arrow.localEulerAngles = new Vector3(0, 0, -LocalPlayer.Transform.eulerAngles.y);

        if (Waypoints.Has && Project(Waypoints.Mine, out var at))
        {
            _wp.gameObject.SetActive(true);
            _wp.anchoredPosition = at;
            _wpText.text = Gfx.Distance(new Vector2(Waypoints.Mine.x - p.x, Waypoints.Mine.z - p.z).magnitude);
        }
        else _wp.gameObject.SetActive(false);

        var pi = 0;
        foreach (var (id, w) in Waypoints.Others)
        {
            if (pi >= _pins.Count) break;
            var (rt, img) = _pins[pi++];
            var vis = Project(w, out var a);
            rt.gameObject.SetActive(vis);
            rt.pivot = new Vector2(0.5f, 0.05f);
            rt.anchoredPosition = a;
            img.color = Waypoints.ColorOf(id);
        }
        for (; pi < _pins.Count; pi++) _pins[pi].rt.gameObject.SetActive(false);

        var mi = 0;
        if (Core.Online && PlayerTracker.Instance)
            foreach (var pl in PlayerTracker.Instance.AllPlayers)
            {
                if (mi >= _mates.Count) break;
                if (!pl || pl.transform == LocalPlayer.Transform) continue;
                var id = Core.IdOf(pl.gameObject);
                if (id == 0 || id == Core.Me) continue;
                var (rt, img) = _mates[mi++];
                var vis = Project(pl.transform.position, out var a);
                rt.gameObject.SetActive(vis);
                rt.anchoredPosition = a;
                rt.localEulerAngles = new Vector3(0, 0, -pl.transform.eulerAngles.y);
                img.color = Waypoints.ColorOf(id);
            }
        for (; mi < _mates.Count; mi++) _mates[mi].rt.gameObject.SetActive(false);
    }
}
