using Sons.Gui;
using TheForest.Utils;
using TMPro;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The whole island in the pause menu, north up, filling the screen (the menu's own button strip on top). Drag (left or middle
// button) to move, with a little glide when let go; wheel, +/- or the buttons to zoom about the cursor; WASD or the
// arrows to pan; Space to come back to yourself. Click to place your waypoint, right click to remove it, Shift + click
// to add a marker. What nobody has seen yet stays under a dark veil. The list of what is on the map runs down the left;
// the map's own controls sit on the right. With a gamepad, the MAP button in the menu hands the map the controls.
public static class FullMap
{
    public static float Pitch = 62, Fov = 30, MinRadius = 90, MaxRadius = 2400;
    // How high the pause menu's button strip reaches (a fraction of the screen height): the map's own controls sit above it.
    // (The pause menu's bar is across the top now, PauseBar; only the resume hint is at the bottom.)
    public static float Strip => Config.PauseBar ? 0.06f : 0.16f;

    static GameObject _root;
    static RectTransform _panel, _map, _arrow, _wp, _bar, _marksRoot;
    static readonly List<MarkView> _marks = new();
    // Up to this radius the pause map draws the same detailed ground, trees and builds as the minimap.
    public static float DetailRadius = 330;
    static RawImage _img;
    static TextMeshProUGUI _scale, _wpText, _northText;
    static Image _veil, _northImg, _northRing, _barImg, _plate;
    static double _wheelAt = -1;
    static RenderTexture _rt;
    static readonly List<(RectTransform rt, Image img)> _mates = new(), _pins = new();
    static readonly List<(RectTransform rt, Image img, int what)> _buttons = new();
    static readonly Dictionary<int, (Image icon, Image slash, TextMeshProUGUI label)> _faces = new();
    static Image _cross;
    static TextMeshProUGUI _hints;

    // The pause map's layer (for the marker card).
    public static RectTransform Layer => _panel;

    // The ground in the middle of the map.
    public static Vector3 Centre => new(_center.x, Mathf.Max(World.H(_center.x, _center.y), World.Sea), _center.y);

    // Glides over a place (closer in when zoomed far out).
    public static void LookAt(Vector3 p)
    {
        _goalCenter = new Vector2(p.x, p.z);
        _glide = default;
        if (_goalRadius > 500) _goalRadius = 500;
        _dirty = true;
    }
    static bool _open, _dirty;
    static Vector2 _center, _goalCenter, _glide;
    static float _radius = 700, _goalRadius = 700, _aspect = 1;
    static Matrix4x4 _view, _proj, _vp;
    static Vector2 _press, _last;
    static bool _pressed, _dragging, _middle;
    // Orbit (right drag): which way the map faces and how steeply it looks down.
    static float _yaw, _goalYaw, _tilt = Pitch, _goalTilt = Pitch;
    static Vector2 _rPress, _rLast;
    static bool _rPressed, _orbiting;
    const float MinTilt = 32, MaxTilt = 88;

    // A move on screen (right, up) as a move over the ground, for the way the map faces.
    static Vector2 Turn(Vector2 v)
    {
        var r = _yaw * Mathf.Deg2Rad;
        float c = Mathf.Cos(r), sn = Mathf.Sin(r);
        return new Vector2(v.x * c + v.y * sn, -v.x * sn + v.y * c);
    }

    // North up and the usual tilt again.
    static void Unturn()
    {
        _goalYaw = Mathf.Round(_yaw / 360) * 360;
        _goalTilt = Pitch;
        _dirty = true;
    }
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
        Legend.Poke();
        Core.Safe(PauseButton);
        Core.Safe(PauseBar.Show);
    }

    public static void Close()
    {
        PadLeave(false);
        Editor.Close();
        _open = false;
        _pressed = _dragging = false;
        _glide = default;
        if (_root) _root.SetActive(false);
        PauseBar.Hide();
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
        _faces.Clear();
        Ui.Clear();
        Legend.Clear();
        PauseBar.Clear();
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
        // The same small waypoint diamonds as the minimap, the distance just over ours.
        foreach (var i in Enumerable.Range(0, 4)) _pins.Add(Marker("Pin" + i, _map, Gfx.Diamond, Color.white, 20));
        _wp = Marker("Waypoint", _map, Gfx.Diamond, Waypoints.MineColor, 22).rt;
        _wpText = Gfx.Tag("Distance", _wp, 15);
        _wpText.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 25);
        foreach (var i in Enumerable.Range(0, 7)) _mates.Add(Gfx.PlayerArrow("Mate" + i, _map, 22, Color.white));
        _arrow = Gfx.PlayerArrow("Player", _map, 26, Gfx.GpsYellow).rt;

        var n = Gfx.Img("North", _panel, Gfx.Circle, new Color(0.08f, 0.09f, 0.1f, 0.95f), 38);
        n.rectTransform.anchorMin = n.rectTransform.anchorMax = new Vector2(0.5f, 1);
        n.rectTransform.anchoredPosition = new Vector2(0, -PauseBar.Room - 36);
        _northImg = n;
        _northRing = Gfx.Img("Ring", n.transform, Gfx.Ring, new Color(1, 1, 1, 0.35f), 38);
        var nt = Gfx.Text("N", n.transform, 21, TextAlignmentOptions.Center);
        _northText = nt;
        nt.text = "N";
        nt.rectTransform.sizeDelta = new Vector2(38, 38);
        Ui.Add("north", n.rectTransform, 2, Unturn, n, "North up");

        // Zoom in, zoom out, back to me: a small column on the right; under them, what the minimap shows.
        Button("+", null, 0, 0, "Zoom in");
        Button("−", null, 1, 1, "Zoom out");
        Button("◎", null, 2, 2, "Back to you");
        Button("", Gfx.PinIcon, 3, 3, "");
        Button("", Gfx.House, 4, 4, "");
        Button("", Gfx.Window, 5, 5, "");
        Faces();

        // The list of what is on the map, down the left.
        Legend.Build(_panel);

        // Gamepad: a cross in the middle (where A puts the waypoint) and what the buttons do.
        _cross = Gfx.Img("Cross", _map, Gfx.Plus, new Color(1, 1, 1, 0.85f), 28);
        _cross.rectTransform.anchorMin = _cross.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        _cross.gameObject.SetActive(false);
        _hints = Ui.Shaded(Gfx.Text("Hints", _panel, 18, TextAlignmentOptions.Center));
        _hints.rectTransform.anchorMin = _hints.rectTransform.anchorMax = new Vector2(0.5f, 0);
        _hints.rectTransform.sizeDelta = new Vector2(1400, 30);
        _hints.gameObject.SetActive(false);

        // Scale bar: a round distance and the line it spans (with a soft dark edge, so it reads over snow too).
        _plate = Gfx.Img("ScalePlate", _panel, Gfx.Rounded(14), new Color(0, 0, 0, 0.3f), 28);
        _plate.type = Image.Type.Sliced;
        var prt = _plate.rectTransform;
        prt.anchorMin = prt.anchorMax = new Vector2(1, 0);
        prt.pivot = new Vector2(1, 0.5f);
        _bar = new GameObject("ScaleBar").AddComponent<RectTransform>();
        _bar.SetParent(_panel, false);
        _bar.anchorMin = _bar.anchorMax = new Vector2(1, 0);
        _bar.pivot = new Vector2(1, 0.5f);
        _bar.anchoredPosition = new Vector2(-30, 0);
        _bar.sizeDelta = new Vector2(100, 4);
        var edge = Gfx.Img("Shade", _bar, Gfx.Rounded(2), new Color(0, 0, 0, 0.5f), 4);
        edge.type = Image.Type.Sliced;
        edge.rectTransform.anchorMin = Vector2.zero;
        edge.rectTransform.anchorMax = Vector2.one;
        edge.rectTransform.offsetMin = new Vector2(-1.5f, -2.5f);
        edge.rectTransform.offsetMax = new Vector2(1.5f, 0.5f);
        var bar = Gfx.Img("Line", _bar, Gfx.Rounded(2), new Color(1, 1, 1, 0.8f), 4);
        bar.type = Image.Type.Sliced;
        bar.rectTransform.anchorMin = Vector2.zero;
        bar.rectTransform.anchorMax = Vector2.one;
        bar.rectTransform.offsetMin = bar.rectTransform.offsetMax = Vector2.zero;
        _scale = Ui.Shaded(Gfx.Text("Scale", _panel, 18, TextAlignmentOptions.Right));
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
        if (Ui.Get("north") is { } nh) { nh.Normal = Render.Chrome; nh.Over = Render.ChromeHover; }
        _northRing.color = Render.Edge;
        _northText.color = Render.Ink;
        foreach (var (rt, img, what) in _buttons)
        {
            if (Ui.Get("btn" + what) is { } h) { h.Normal = Render.Chrome; h.Over = Render.ChromeHover; }
            img.color = Render.Chrome;
            rt.Find("Edge").GetComponent<Image>().color = Render.Edge;
            rt.Find("Label").GetComponent<TextMeshProUGUI>().color = Render.Ink;
        }
        Faces();
        _barImg.color = Render.OverMap;
        _scale.color = Render.OverMap;
    }

    static void Button(string label, Sprite icon, int row, int what, string tip)
    {
        var b = Gfx.Img("Button" + what, _panel, Gfx.Rounded(10), new Color(0.08f, 0.09f, 0.1f, 0.9f), 44);
        b.type = Image.Type.Sliced;
        var rt = b.rectTransform;
        rt.sizeDelta = new Vector2(44, 44);
        rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
        rt.pivot = new Vector2(1, 0.5f);
        // (A gap between the map's own controls and the minimap's.)
        rt.anchoredPosition = new Vector2(-30, 54 - row * 54 - (row >= 3 ? 22 : 0));
        var edge = Gfx.Img("Edge", rt, Gfx.Rounded(10, 1.6f), new Color(1, 1, 1, 0.25f), 44);
        edge.type = Image.Type.Sliced;
        edge.rectTransform.sizeDelta = new Vector2(44, 44);
        var t = Gfx.Text("Label", rt, icon ? 11 : 26, TextAlignmentOptions.Center);
        t.text = label;
        t.rectTransform.sizeDelta = new Vector2(44, 44);
        if (icon)
        {
            t.fontStyle = FontStyles.Bold;
            t.characterSpacing = 4;
            var i = Gfx.Img("Icon", rt, icon, Color.white, 22);
            var slash = Gfx.Img("Slash", rt, Gfx.Slash, Color.white, 26);
            slash.gameObject.SetActive(false);
            _faces[what] = (i, slash, t);
        }
        _buttons.Add((rt, b, what));
        var h = Ui.Add("btn" + what, rt, 2, () => Press(what), b, tip);
        h.Normal = new Color(0.08f, 0.09f, 0.1f, 0.9f);
        h.Over = new Color(0.16f, 0.17f, 0.19f, 0.95f);
    }

    static void Press(int what)
    {
        switch (what)
        {
            case 0: Zoom(0.6f, null); break;
            case 1: Zoom(1 / 0.6f, null); break;
            case 2: Home(false); break;
            case 3: Config.SetIcons(Hud.HideIcons); break;
            case 4: Config.SetBuilds(Hud.HideBuilds); break;
            case 5: Config.NextMode(); break;
        }
        Faces();
    }

    // The minimap's buttons show what it is set to: struck through when switched off, and the visibility by name.
    public static void Faces()
    {
        if (!_root) return;
        var ink = Render.Ink;
        void Face(int what, bool off, string tip, string label = null)
        {
            if (!_faces.TryGetValue(what, out var f)) return;
            f.icon.color = new Color(ink.r, ink.g, ink.b, off ? 0.4f : 1);
            f.slash.color = ink;
            f.slash.gameObject.SetActive(off && label == null);
            if (label != null)
            {
                f.label.text = label;
                f.label.color = ink;
                f.icon.rectTransform.anchoredPosition = new Vector2(0, 6);
                f.icon.rectTransform.sizeDelta = new Vector2(20, 20);
                f.label.rectTransform.anchoredPosition = new Vector2(0, -13);
            }
            if (Ui.Get("btn" + what) is { } h) h.Tip = tip;
        }
        Face(3, Hud.HideIcons, Hud.HideIcons ? "Minimap icons: hidden" : "Minimap icons: shown");
        Face(4, Hud.HideBuilds, Hud.HideBuilds ? "Minimap structures: hidden" : "Minimap structures: shown");
        var mode = Config.Off ? "OFF" : Config.Always ? "ON" : "AUTO";
        Face(5, Config.Off, "Minimap: " + (Config.Off ? "always off" : Config.Always ? "always on" : "when useful"), mode);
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
        Legend.Tick(_open && _root && _root.activeSelf);
        if (!_open || !_root) return;
        var hide = SubMenu();
        PauseBar.Tick(hide);
        if (_root.activeSelf == hide) _root.SetActive(!hide);
        if (hide) return;
        Layout();
        Render.UpdateTint();
        if (Island.Repaint(6)) _dirty = true;
        Editor.Tick();
        Input();
        Pad();
        Ease();
        if (_dirty && Time.unscaledTime >= _nextRender)
        {
            _nextRender = Time.unscaledTime + 1f / 30;
            _dirty = false;
            Draw();
        }
        Markers();
        Chrome();
    }

    static Hot _paintedHover, _paintedFocus;

    // Hover colours, the gamepad's frame, a button's name.
    static void Chrome()
    {
        if (_paintedHover != Ui.Hover || _paintedFocus != Ui.Focus)
        {
            _paintedHover = Ui.Hover;
            _paintedFocus = Ui.Focus;
            Ui.Paint();
        }
        Ui.Frame(_panel);
        Ui.Tip(_panel, PadMode && Ui.Focus != null ? Ui.Focus : Ui.Hover);
        var cross = PadMode && _zone == 0 && !Editor.IsOpen;
        if (_cross.gameObject.activeSelf != cross) _cross.gameObject.SetActive(cross);
        if (_hints.gameObject.activeSelf != PadMode) _hints.gameObject.SetActive(PadMode);
        if (PadMode)
            _hints.text = Editor.IsOpen ? "<b>A</b> choose    <b>B</b> done"
                : _zone == 0 ? "<b>L</b> move    <b>R</b> orbit    <b>LT/RT</b> zoom    <b>A</b> waypoint    <b>X</b> marker    <b>Y</b> back to you    <b>LB/RB</b> list · buttons    <b>B</b> menu"
                : "<b>A</b> select    <b>LB/RB</b> map · list · buttons    <b>B</b> map";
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
        Legend.Layout(PauseBar.Room + 30, h * Strip + 24);
        _hints.rectTransform.anchoredPosition = new Vector2(0, h * Strip + 22);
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
        var squash = 1 / Mathf.Sin(_tilt * Mathf.Deg2Rad);

        if (mouse != null)
        {
            var pos = mouse.position.ReadValue();
            var editor = Editor.IsOpen;
            var hot = Ui.At(pos, editor);
            Ui.Hover = hot;
            var list = !editor && Legend.Over(pos);
            // (Not over the menu's button strip, the list or a button.)
            var over = !editor && hot == null && !list && RectTransformUtility.RectangleContainsScreenPoint(_map, pos, null) && pos.y > Screen.height * Strip && pos.y < Screen.height - PauseBar.Room * Scale;

            // One step per wheel event (the value can stay set over frames without new input while paused).
            var wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && mouse.lastUpdateTime != _wheelAt)
            {
                _wheelAt = mouse.lastUpdateTime;
                if (list) Legend.Scroll(wheel > 0 ? -66 : 66);
                else if (over) Zoom(wheel > 0 ? 0.8f : 1.25f, pos);
            }

            if (mouse.leftButton.wasPressedThisFrame && hot != null)
            {
                if (PadMode && hot.Zone != 3) PadLeave(true);
                hot.Click?.Invoke();
            }
            else if (mouse.leftButton.wasPressedThisFrame && editor && !Editor.Contains(pos)) Editor.Close();
            else if (over && (mouse.leftButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
            {
                _pressed = true;
                _middle = !mouse.leftButton.wasPressedThisFrame;
                _dragging = _middle;
                _press = _last = pos;
                _glide = default;
            }
            // Right button: a drag orbits (sideways turns, up and down tilts); a click removes the waypoint.
            if (over && mouse.rightButton.wasPressedThisFrame)
            {
                _rPressed = true;
                _orbiting = false;
                _rPress = _rLast = pos;
            }
            if (_rPressed)
            {
                if (mouse.rightButton.isPressed)
                {
                    if (!_orbiting && (pos - _rPress).magnitude > 6) _orbiting = true;
                    if (_orbiting)
                    {
                        var d = (pos - _rLast) / Scale;
                        _goalYaw = _yaw = _yaw - d.x * 0.3f;
                        _goalTilt = _tilt = Mathf.Clamp(_tilt - d.y * 0.2f, MinTilt, MaxTilt);
                        _dirty = true;
                    }
                    _rLast = pos;
                }
                else
                {
                    if (!_orbiting && over) Waypoints.Remove();
                    _rPressed = _orbiting = false;
                }
            }

            if (_pressed)
            {
                var held = _middle ? mouse.middleButton.isPressed : mouse.leftButton.isPressed;
                if (held)
                {
                    if (!_dragging && (pos - _press).magnitude > 6) _dragging = true;
                    if (_dragging)
                    {
                        var d = pos - _last;
                        var move = Turn(new Vector2(d.x, d.y * squash) * perPixel);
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
                    if (!_dragging && over && Ground(pos) is { } hit)
                    {
                        // Shift + click: a marker for the team; a click: our waypoint.
                        if (keys != null && keys.shiftKey.isPressed) Editor.Open(Places.Add(hit));
                        else Waypoints.Set(hit);
                    }
                    // Held still before letting go: no glide.
                    if (Time.unscaledTime - _lastMove > 0.08f) _glide = default;
                    _pressed = _dragging = false;
                }
            }
        }

        if (Editor.Typing) return;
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
                _goalCenter += Turn(pan.normalized) * (_radius * 1.1f * fast * dt);
                _glide = default;
            }
            if (keys.equalsKey.wasPressedThisFrame || keys.numpadPlusKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame) Zoom(0.7f, null);
            if (keys.minusKey.wasPressedThisFrame || keys.numpadMinusKey.wasPressedThisFrame || keys.qKey.wasPressedThisFrame) Zoom(1 / 0.7f, null);
            if (keys.spaceKey.wasPressedThisFrame || keys.cKey.wasPressedThisFrame) Home(false);
        }
    }

    // --- the gamepad: the MAP button hands the map the controls ---

    public static bool PadMode;
    static int _swallow = -10;

    // The menu's own Back (gamepad B, Escape): kept for the map while the gamepad is on it, or closes the marker card.
    [HarmonyLib.HarmonyPatch(typeof(PauseMenu), nameof(PauseMenu.OnBack))]
    static class Back
    {
        static bool Prefix()
        {
            if (!_open) return true;
            if (Editor.IsOpen) { Editor.Close(); _swallow = Time.frameCount; return false; }
            return !PadMode && Time.frameCount - _swallow > 2;
        }
    }
    // 0: the map, 1: the list, 2: the buttons.
    static int _zone;
    static bool _navWas;
    static GameObject _mapButton;

    public static void PadEnter()
    {
        if (!_open || PadMode) return;
        PadMode = true;
        _zone = 0;
        Ui.Focus = null;
        var es = EventSystem.current;
        if (es)
        {
            _navWas = es.sendNavigationEvents;
            es.sendNavigationEvents = false;
            es.SetSelectedGameObject(null);
        }
        Home(false);
    }

    // Back to the menu (its MAP button selected again when it was a gamepad that left).
    public static void PadLeave(bool keepMouse)
    {
        if (!PadMode) return;
        PadMode = false;
        Ui.Focus = null;
        var es = EventSystem.current;
        if (es)
        {
            es.sendNavigationEvents = _navWas || !keepMouse;
            if (!keepMouse && _mapButton) es.SetSelectedGameObject(_mapButton);
        }
    }

    static void Zone(int z)
    {
        _zone = (z + 3) % 3;
        Ui.Focus = _zone == 0 ? null : Ui.First(_zone);
        if (_zone != 0 && Ui.Focus == null) _zone = 0;
        Legend.Reveal(Ui.Focus);
    }

    static void Pad()
    {
        var pad = Gamepad.current;
        if (!PadMode || pad == null) return;
        var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        var a = pad.buttonSouth.wasPressedThisFrame;
        var b = pad.buttonEast.wasPressedThisFrame;
        if (b) _swallow = Time.frameCount;

        if (Editor.IsOpen)
        {
            if (Ui.Focus == null || Ui.Focus.Zone != 3) Ui.Focus = Ui.First(3);
            var step = Ui.NavStep(pad);
            if (step != Vector2.zero) Ui.Focus = Ui.Step(Ui.Focus, step, 3);
            if (a) Ui.Focus?.Click?.Invoke();
            else if (b) Editor.Close();
            if (!Editor.IsOpen) Zone(_zone);
            return;
        }

        if (pad.rightShoulder.wasPressedThisFrame) { Zone(_zone + 1); return; }
        if (pad.leftShoulder.wasPressedThisFrame) { Zone(_zone - 1); return; }

        if (_zone == 0)
        {
            var move = pad.leftStick.ReadValue() + pad.dpad.ReadValue();
            if (move.magnitude > 0.15f)
            {
                _goalCenter += Turn(Vector2.ClampMagnitude(move, 1)) * (_radius * 1.2f * dt);
                _glide = default;
                _dirty = true;
            }
            // Right stick: orbit; pressed in: north up again.
            var orbit = pad.rightStick.ReadValue();
            if (orbit.magnitude > 0.15f)
            {
                _goalYaw = _yaw = _yaw - orbit.x * 90 * dt;
                _goalTilt = _tilt = Mathf.Clamp(_tilt - orbit.y * 45 * dt, MinTilt, MaxTilt);
                _dirty = true;
            }
            if (pad.rightStickButton.wasPressedThisFrame) Unturn();
            var zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            if (Mathf.Abs(zoom) > 0.1f)
            {
                _goalRadius = Mathf.Clamp(_goalRadius * Mathf.Exp(-zoom * dt * 1.8f), MinRadius, MaxRadius);
                _dirty = true;
            }
            if (a) Waypoints.Set(Centre);
            if (pad.buttonWest.wasPressedThisFrame) Editor.Open(Places.Add(Centre));
            if (pad.buttonNorth.wasPressedThisFrame) Home(false);
            if (b) PadLeave(false);
            return;
        }

        var nav = Ui.NavStep(pad);
        if (nav != Vector2.zero)
        {
            Ui.Focus = Ui.Step(Ui.Focus, nav, _zone);
            Legend.Reveal(Ui.Focus);
        }
        if (Ui.Focus == null || !Ui.Focus.Rt) Ui.Focus = Ui.First(_zone);
        if (a && Ui.Focus != null)
        {
            var id = Ui.Focus.Id;
            Ui.Focus.Click?.Invoke();
            // (The list may have been rebuilt: keep the frame on the same thing.)
            Legend.Tick(true);
            if (Ui.Get(id) is { } again) Ui.Focus = again;
        }
        if (b) Zone(0);
    }

    // The MAP button in the pause menu, next to BACK: a copy of the menu's own button.
    static void PauseButton()
    {
        if (_mapButton) return;
        var pm = PauseMenu._instance;
        if (!pm) return;
        Transform back = null;
        foreach (var t in pm.GetComponentsInChildren<Transform>(true))
            if (t.name == "BackButton") { back = t; break; }
        if (!back) return;
        var row = back.parent;
        var src = row.Find("MODS") ?? back;
        var go = Object.Instantiate(src.gameObject, row, false);
        go.name = "MinimapMapButton";
        go.transform.SetSiblingIndex(back.GetSiblingIndex() + 1);
        foreach (var c in go.GetComponentsInChildren<Component>(true))
            if (c && c.GetIl2CppType().Name.Contains("Locali")) Object.DestroyImmediate(c);
        foreach (var t in go.GetComponentsInChildren<TMP_Text>(true)) t.text = "MAP";
        var hint = go.transform.Find("ContentPanel/ButtonPanel");
        if (hint) hint.gameObject.SetActive(false);
        var button = go.GetComponent<UnityEngine.UI.Button>();
        if (button)
        {
            button.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
            button.onClick.AddListener((UnityAction)(() => Core.Safe(PadEnter)));
        }
        go.SetActive(true);
        _mapButton = go;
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
        if (Mathf.Abs(_yaw - _goalYaw) > 0.05f || Mathf.Abs(_tilt - _goalTilt) > 0.05f)
        {
            _yaw = Mathf.Lerp(_yaw, _goalYaw, k);
            _tilt = Mathf.Lerp(_tilt, _goalTilt, k);
            _dirty = true;
        }
        else { _yaw = _goalYaw; _tilt = _goalTilt; }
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
        var rot = Quaternion.Euler(_tilt, _yaw, 0);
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
        Render.Draw(rt, _view, _proj, near, null, zones: Zones.Get(1, _radius * 2 / Mathf.Max(1, _map.rect.height)));

        // Scale bar: the roundest distance between 70 and 170 UI units long.
        var perUnit = _radius * 2 / Mathf.Max(1, _map.rect.height);
        var step = Steps[0];
        foreach (var st in Steps) if (st / perUnit <= 170) step = st;
        _bar.sizeDelta = new Vector2(Mathf.Max(20, step / perUnit), 4);
        _scale.text = Gfx.Distance(step);
        _scale.rectTransform.anchoredPosition = new Vector2(-42 - _bar.sizeDelta.x, _bar.anchoredPosition.y);
        var prt = _plate.rectTransform;
        prt.anchoredPosition = new Vector2(-16, _bar.anchoredPosition.y);
        prt.sizeDelta = new Vector2(_bar.sizeDelta.x + 26 + 14 + _scale.preferredWidth + 14, 30);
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
        // (Nothing under the pause menu's bar across the top.)
        return Mathf.Abs(local.x) <= half.x + 20 && local.y >= -half.y - 20 && local.y <= half.y - PauseBar.Room - 10;
    }

    static void Markers()
    {
        var p = LocalPlayer.Transform.position;
        _arrow.gameObject.SetActive(Project(p, out var me));
        _arrow.anchoredPosition = me;
        _arrow.localEulerAngles = new Vector3(0, 0, _yaw - LocalPlayer.Transform.eulerAngles.y);
        _northImg.rectTransform.localEulerAngles = new Vector3(0, 0, _yaw);
        var grow = 1.25f + Legend.Pulse * 0.1f;

        if (Waypoints.Has && Legend.Shows("W:me", "Waypoints") && Project(Waypoints.Mine, out var at))
        {
            _wp.gameObject.SetActive(true);
            _wp.anchoredPosition = at;
            _wp.localScale = Vector3.one * (Legend.Lit("W:me") ? grow : 1);
            Gfx.Fit(_wpText, Gfx.Distance(new Vector2(Waypoints.Mine.x - p.x, Waypoints.Mine.z - p.z).magnitude));
        }
        else _wp.gameObject.SetActive(false);

        var pi = 0;
        foreach (var (id, w) in Waypoints.Others)
        {
            if (pi >= _pins.Count) break;
            var key = "W:" + id;
            if (!Legend.Shows(key, "Waypoints")) continue;
            var (rt, img) = _pins[pi++];
            var vis = Project(w, out var a);
            rt.gameObject.SetActive(vis);
            rt.anchoredPosition = a;
            rt.localScale = Vector3.one * (Legend.Lit(key) ? grow : 1);
            img.color = Waypoints.ColorOf(id);
        }
        for (; pi < _pins.Count; pi++) _pins[pi].rt.gameObject.SetActive(false);

        var mk = 0;
        for (var li = 0; li < 3; li++)
            foreach (var m in li == 0 ? Zones.Pins : li == 1 ? Marks.All : Places.Pins)
            {
                if (!m.Alive || !Legend.Shows(m)) continue;
                var w = m.Where;
                if (!Marks.InRange(m, w, p) || !Project(w, out var lm)) continue;
                // (Not under the list's lines: it has no backing, and an icon there reads as part of a row.)
                if (Legend.Covers(_map.TransformPoint(lm), 14)) continue;
                if (mk >= _marks.Count) _marks.Add(new MarkView(_marksRoot, 26));
                var v = _marks[mk++];
                v.Show(m, lm, 26);
                v.Look(m.Key);
            }
        for (; mk < _marks.Count; mk++) _marks[mk].Hide();
        Zones.Label(1, _marksRoot, Project, 18, 24, true, a => Legend.Covers(_map.TransformPoint(a), 14));

        var mi = 0;
        if (Core.Online && PlayerTracker.Instance)
            foreach (var pl in PlayerTracker.Instance.AllPlayers)
            {
                if (mi >= _mates.Count) break;
                if (!pl || pl.transform == LocalPlayer.Transform) continue;
                var id = Core.IdOf(pl.gameObject);
                if (id == 0 || id == Core.Me || !Legend.Shows("P:" + id, "Players")) continue;
                var (rt, img) = _mates[mi++];
                var vis = Project(pl.transform.position, out var a);
                rt.gameObject.SetActive(vis);
                rt.anchoredPosition = a;
                rt.localEulerAngles = new Vector3(0, 0, _yaw - pl.transform.eulerAngles.y);
                rt.localScale = Vector3.one * (Legend.Lit("P:" + id) ? grow : 1);
                img.color = Waypoints.ColorOf(id);
            }
        for (; mi < _mates.Count; mi++) _mates[mi].rt.gameObject.SetActive(false);
    }
}
