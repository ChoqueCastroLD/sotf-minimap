using Sons.Gui;
using TheForest.Utils;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The whole island in the pause menu, north up, filling the screen (the menu's own button strip on top). Drag (left or middle
// button) to move, with a little glide when let go; wheel, +/- or the buttons to zoom about the cursor; WASD or the
// arrows to pan; Space to come back to yourself. Click to place your waypoint, right click to remove it. What nobody
// has seen yet stays under a dark veil.
public static class FullMap
{
    public static float Pitch = 62, Fov = 30, MinRadius = 90, MaxRadius = 2400;
    // How high the pause menu's button strip reaches (a fraction of the screen height): the map's own controls sit above it.
    public static float Strip = 0.16f;

    static GameObject _root;
    static RectTransform _panel, _map, _arrow, _wp, _bar, _marksRoot;
    static readonly List<MarkView> _marks = new();
    // Up to this radius the pause map draws the same detailed ground, trees and builds as the minimap.
    public static float DetailRadius = 330;
    static RawImage _img;
    static TextMeshProUGUI _scale, _wpText, _northText;
    static Image _veil, _northImg, _northRing, _barImg;
    static double _wheelAt = -1;
    static RenderTexture _rt;
    static readonly List<(RectTransform rt, Image img)> _mates = new(), _pins = new();
    static readonly List<(RectTransform rt, Image img, int what)> _buttons = new();
    static bool _open, _dirty;
    static Vector2 _center, _goalCenter, _glide;
    static float _radius = 700, _goalRadius = 700, _aspect = 1;
    static Matrix4x4 _view, _proj, _vp;
    static Vector2 _press, _last;
    static bool _pressed, _dragging, _middle;
    static float _nextRender, _lastMove;

    public static void Dirty() => _dirty = true;

    public static void Open()
    {
        if (!Core.InGame || !LocalPlayer.Transform) return;
        if (!_root) Build();
        Home(true);
        _open = true;
        _dirty = true;
        _screen = default;
        _root.SetActive(true);
        Island.FogDirtyAll();
    }

    public static void Close()
    {
        _open = false;
        _pressed = _dragging = false;
        _glide = default;
        if (_root) _root.SetActive(false);
    }

    public static void Clear()
    {
        Close();
        if (_root) Object.Destroy(_root);
        _root = null;
        _mates.Clear();
        _pins.Clear();
        _marks.Clear();
        _buttons.Clear();
    }

    // Back over the player (at once when the map opens, gliding there with Space).
    static void Home(bool snap)
    {
        var p = LocalPlayer.Transform.position;
        _goalCenter = new Vector2(p.x, p.z);
        _glide = default;
        if (snap) _center = _goalCenter;
        _dirty = true;
    }

    static void Build()
    {
        // (Drawn under the game's own UI canvas: the pause menu's button strip stays on top of the map.)
        _root = Gfx.Canvas("MinimapFull", -1);
        _root.AddComponent<GraphicRaycaster>();
        var panel = Gfx.Img("Panel", _root.transform, Gfx.Rounded(2), new Color(0.06f, 0.07f, 0.08f, 1), 100);
        panel.type = Image.Type.Sliced;
        _panel = panel.rectTransform;
        _panel.anchorMin = Vector2.zero;
        _panel.anchorMax = Vector2.one;
        _panel.offsetMin = _panel.offsetMax = Vector2.zero;
        panel.gameObject.AddComponent<RectMask2D>();

        var img = new GameObject("Map").AddComponent<RawImage>();
        img.transform.SetParent(_panel, false);
        img.raycastTarget = false;
        _img = img;
        _map = img.rectTransform;
        _map.anchorMin = Vector2.zero;
        _map.anchorMax = Vector2.one;
        _map.offsetMin = _map.offsetMax = Vector2.zero;
        // The time of day over the map, under the markers.
        _veil = Gfx.Img("Veil", _map, Gfx.Rounded(2), Color.clear, 10);
        _veil.type = Image.Type.Sliced;
        _veil.rectTransform.anchorMin = Vector2.zero;
        _veil.rectTransform.anchorMax = Vector2.one;
        _veil.rectTransform.offsetMin = _veil.rectTransform.offsetMax = Vector2.zero;

        _marksRoot = new GameObject("Marks").AddComponent<RectTransform>();
        _marksRoot.SetParent(_map, false);
        _marksRoot.anchorMin = _marksRoot.anchorMax = new Vector2(0.5f, 0.5f);
        _marksRoot.sizeDelta = Vector2.zero;
        foreach (var i in Enumerable.Range(0, 4)) _pins.Add(Marker("Pin" + i, _map, Gfx.Pin, Color.white, 26));
        _wp = Marker("Waypoint", _map, Gfx.Pin, Waypoints.MineColor, 34).rt;
        _wp.pivot = new Vector2(0.5f, 0.05f);
        _wpText = Gfx.Label("Distance", _wp, 20, new Vector2(0, 54));
        foreach (var i in Enumerable.Range(0, 7)) _mates.Add(Gfx.PlayerArrow("Mate" + i, _map, 22, Color.white));
        _arrow = Gfx.PlayerArrow("Player", _map, 26, Gfx.GpsYellow).rt;

        var n = Gfx.Img("North", _panel, Gfx.Circle, new Color(0.08f, 0.09f, 0.1f, 0.95f), 38);
        n.rectTransform.anchorMin = n.rectTransform.anchorMax = new Vector2(0.5f, 1);
        n.rectTransform.anchoredPosition = new Vector2(0, -36);
        _northImg = n;
        _northRing = Gfx.Img("Ring", n.transform, Gfx.Ring, new Color(1, 1, 1, 0.35f), 38);
        var nt = Gfx.Text("N", n.transform, 21, TextAlignmentOptions.Center);
        _northText = nt;
        nt.text = "N";
        nt.rectTransform.sizeDelta = new Vector2(38, 38);

        // Zoom in, zoom out, back to me: a small column on the right.
        Button("+", 0, 0);
        Button("−", 1, 1);
        Button("◎", 2, 2);

        // Scale bar: a round distance and the line it spans.
        var bar = Gfx.Img("ScaleBar", _panel, Gfx.Rounded(2), new Color(1, 1, 1, 0.8f), 4);
        bar.type = Image.Type.Sliced;
        _bar = bar.rectTransform;
        _bar.anchorMin = _bar.anchorMax = new Vector2(1, 0);
        _bar.pivot = new Vector2(1, 0.5f);
        _bar.anchoredPosition = new Vector2(-30, 0);
        _scale = Gfx.Text("Scale", _panel, 18, TextAlignmentOptions.Right);
        _scale.rectTransform.anchorMin = _scale.rectTransform.anchorMax = new Vector2(1, 0);
        _scale.rectTransform.pivot = new Vector2(1, 0.5f);
        _scale.color = new Color(1, 1, 1, 0.8f);
        _barImg = bar;
        _root.SetActive(false);
        Render.Refresh();
        Theme();
    }

    // The colours of the time of day (called when it changes).
    public static void Theme()
    {
        if (!_root) return;
        _veil.color = Render.Veil;
        _northImg.color = Render.Chrome;
        _northRing.color = Render.Edge;
        _northText.color = Render.Ink;
        foreach (var (rt, img, _) in _buttons)
        {
            img.color = Render.Chrome;
            rt.Find("Edge").GetComponent<Image>().color = Render.Edge;
            rt.Find("Label").GetComponent<TextMeshProUGUI>().color = Render.Ink;
        }
        _barImg.color = Render.OverMap;
        _scale.color = Render.OverMap;
    }

    static void Button(string label, int row, int what)
    {
        var b = Gfx.Img("Button" + what, _panel, Gfx.Rounded(10), new Color(0.08f, 0.09f, 0.1f, 0.9f), 44);
        b.type = Image.Type.Sliced;
        var rt = b.rectTransform;
        rt.sizeDelta = new Vector2(44, 44);
        rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
        rt.pivot = new Vector2(1, 0.5f);
        rt.anchoredPosition = new Vector2(-30, 54 - row * 54);
        var edge = Gfx.Img("Edge", rt, Gfx.Rounded(10, 1.6f), new Color(1, 1, 1, 0.25f), 44);
        edge.type = Image.Type.Sliced;
        edge.rectTransform.sizeDelta = new Vector2(44, 44);
        var t = Gfx.Text("Label", rt, 26, TextAlignmentOptions.Center);
        t.text = label;
        t.rectTransform.sizeDelta = new Vector2(44, 44);
        _buttons.Add((rt, b, what));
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
        Ease();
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
        // Scale over the button strip, bottom right.
        var y = h * Strip + 18;
        _bar.anchoredPosition = new Vector2(-30, y);
        _scale.rectTransform.anchoredPosition = new Vector2(_scale.rectTransform.anchoredPosition.x, y);
        _dirty = true;
    }

    static float Scale => _root.GetComponent<Canvas>().scaleFactor;

    static void Input()
    {
        var mouse = Mouse.current;
        var keys = Keyboard.current;
        var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        var hPx = Mathf.Max(1, _map.rect.height * Scale);
        var perPixel = _radius * 2 / hPx;
        var squash = 1 / Mathf.Sin(Pitch * Mathf.Deg2Rad);

        if (mouse != null)
        {
            var pos = mouse.position.ReadValue();
            // (Not over the menu's button strip.)
            var over = RectTransformUtility.RectangleContainsScreenPoint(_map, pos, null) && pos.y > Screen.height * Strip;
            var button = -1;
            foreach (var (rt, img, what) in _buttons)
            {
                var on = RectTransformUtility.RectangleContainsScreenPoint(rt, pos, null);
                img.color = on ? Render.ChromeHover : Render.Chrome;
                if (on) button = what;
            }
            if (button >= 0) over = false;

            // One step per wheel event (the value can stay set over frames without new input while paused).
            var wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && mouse.lastUpdateTime != _wheelAt)
            {
                _wheelAt = mouse.lastUpdateTime;
                if (over) Zoom(wheel > 0 ? 0.8f : 1.25f, pos);
            }

            if (mouse.leftButton.wasPressedThisFrame && button >= 0)
            {
                if (button == 0) Zoom(0.6f, null);
                else if (button == 1) Zoom(1 / 0.6f, null);
                else Home(false);
            }
            else if (over && (mouse.leftButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
            {
                _pressed = true;
                _middle = !mouse.leftButton.wasPressedThisFrame;
                _dragging = _middle;
                _press = _last = pos;
                _glide = default;
            }
            if (over && mouse.rightButton.wasPressedThisFrame) Waypoints.Remove();

            if (_pressed)
            {
                var held = _middle ? mouse.middleButton.isPressed : mouse.leftButton.isPressed;
                if (held)
                {
                    if (!_dragging && (pos - _press).magnitude > 6) _dragging = true;
                    if (_dragging)
                    {
                        var d = pos - _last;
                        var move = new Vector2(d.x, d.y * squash) * perPixel;
                        _center -= move;
                        _goalCenter = _center;
                        // The speed it was moving at, for the glide when let go.
                        if (dt > 0) _glide = Vector2.Lerp(_glide, -move / dt, 0.5f);
                        if (d.sqrMagnitude > 0) _lastMove = Time.unscaledTime;
                        _dirty = true;
                    }
                    _last = pos;
                }
                else
                {
                    if (!_dragging && over && Ground(pos) is { } hit) Waypoints.Set(hit);
                    // Held still before letting go: no glide.
                    if (Time.unscaledTime - _lastMove > 0.08f) _glide = default;
                    _pressed = _dragging = false;
                }
            }
        }

        if (keys != null)
        {
            var pan = Vector2.zero;
            if (keys.wKey.isPressed || keys.upArrowKey.isPressed) pan.y += 1;
            if (keys.sKey.isPressed || keys.downArrowKey.isPressed) pan.y -= 1;
            if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) pan.x += 1;
            if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) pan.x -= 1;
            if (pan != Vector2.zero)
            {
                var fast = keys.leftShiftKey.isPressed ? 2.5f : 1;
                _goalCenter += pan.normalized * (_radius * 1.1f * fast * dt);
                _glide = default;
            }
            if (keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame) Zoom(0.7f, null);
            if (keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame || keys.qKey.wasPressedThisFrame) Zoom(1 / 0.7f, null);
            if (keys.spaceKey.wasPressedThisFrame || keys.cKey.wasPressedThisFrame) Home(false);
        }
    }

    // Zoom by a factor about a screen point (the ground under it stays under it) or about the middle.
    static void Zoom(float factor, Vector2? at)
    {
        var goal = Mathf.Clamp(_goalRadius * factor, MinRadius, MaxRadius);
        if (Mathf.Approximately(goal, _goalRadius)) return;
        if (at.HasValue && Ground(at.Value) is { } g)
        {
            var p = new Vector2(g.x, g.z);
            _goalCenter = p + (_goalCenter - p) * (goal / _goalRadius);
        }
        _goalRadius = goal;
        _glide = default;
        _dirty = true;
    }

    // Radius and centre ease to where the wheel, keys and buttons asked; a let-go drag glides on and slows.
    static void Ease()
    {
        var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (!_pressed && _glide.sqrMagnitude > 1)
        {
            _goalCenter += _glide * dt;
            _glide *= Mathf.Exp(-dt * 5);
        }
        else if (!_pressed) _glide = default;

        // Keep the island in view: zoomed out, the centre is held in so the map does not slide off into the sea.
        var min = World.Min;
        _goalCenter.x = Hold(_goalCenter.x, min.x, World.Size.x, _goalRadius * _aspect);
        _goalCenter.y = Hold(_goalCenter.y, min.y, World.Size.y, _goalRadius * 0.8f);

        var k = 1 - Mathf.Exp(-dt * 14);
        if (Mathf.Abs(_radius - _goalRadius) > _goalRadius * 0.001f) { _radius = Mathf.Lerp(_radius, _goalRadius, k); _dirty = true; }
        else _radius = _goalRadius;
        if (_pressed) _center = _goalCenter;
        else if ((_center - _goalCenter).sqrMagnitude > 0.01f) { _center = Vector2.Lerp(_center, _goalCenter, k); _dirty = true; }
        else _center = _goalCenter;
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
        _proj = Matrix4x4.Perspective(Fov, _aspect, dist * 0.2f, dist * 4f);
        _vp = _proj * _view;
    }

    static readonly float[] Steps = { 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 };

    static void Draw()
    {
        var w = _map.rect.width * Scale;
        var h = _map.rect.height * Scale;
        if (w < 8 || h < 8) return;
        _aspect = w / h;
        // (At most 2560 wide; the height follows the shape of the map.)
        var s = Mathf.Min(1, 2560 / w);
        var rt = Render.Target(ref _rt, Mathf.RoundToInt(w * s), Mathf.RoundToInt(h * s));
        _img.texture = rt;
        Camera();
        var near = _radius <= DetailRadius;
        if (near) Chunks.Want(_center.x, _center.y, _radius * 1.15f * Mathf.Sqrt(_aspect * _aspect + 1));
        Render.Draw(rt, _view, _proj, near, null);

        // Scale bar: the roundest distance between 70 and 170 UI units long.
        var perUnit = _radius * 2 / Mathf.Max(1, _map.rect.height);
        var step = Steps[0];
        foreach (var st in Steps) if (st / perUnit <= 170) step = st;
        _bar.sizeDelta = new Vector2(Mathf.Max(20, step / perUnit), 4);
        _scale.text = Gfx.Distance(step);
        _scale.rectTransform.anchoredPosition = new Vector2(-42 - _bar.sizeDelta.x, _bar.anchoredPosition.y);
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

        var mk = 0;
        foreach (var m in Marks.All)
        {
            if (!m.L) continue;
            var w = m.L.Position();
            if (!Marks.InRange(m, w, p) || !Project(w, out var lm)) continue;
            if (mk >= _marks.Count) _marks.Add(new MarkView(_marksRoot, 26));
            _marks[mk++].Show(m, lm, 26);
        }
        for (; mk < _marks.Count; mk++) _marks[mk].Hide();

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
