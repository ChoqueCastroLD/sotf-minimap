using Sons.Gui;
using TheForest.Utils;
using TMPro;
using UnityEngine.UI;

namespace Minimap;

// The minimap: a wide rounded window in the bottom-left corner with the low-poly island seen from behind and above,
// turning with the view. It comes up when it is useful (moving fast, a waypoint set, new ground found, the key
// pressed) and slides away when you stand still.
public static class Hud
{
    public static float Size = 290, MarginX = 44, MarginY = 40, Corner = 20;
    // A wide window, scaled by the size setting.
    static float W => Size * 1.3f;
    static float H => Size * 0.8f;
    public static float Pitch = 52, Fov = 30, NearRadius = 75, FastRadius = 260, Ahead = 0.3f, Inset = 5;

    static GameObject _root;
    static RectTransform _win, _map, _arrow, _north, _wp, _bubble;
    public static float NorthSize = 20, WpSize = 18;
    static CanvasGroup _group;
    static RawImage _img;
    static Image _back, _veil, _frame, _northImg, _northRing, _bubbleImg, _arrowInner;
    static RectTransform _marksRoot;
    static readonly List<MarkView> _marks = new();
    static readonly List<Image> _mateInner = new();
    // Off from the pause map's buttons: the GPS icons, and what players built.
    public static bool HideIcons, HideBuilds;
    // What stands over the player is seen through: XrayAlpha at most, fading in and out quickly.
    public static float XrayAlpha = 0.7f, XraySpeed = 7f;
    static float _xray, _xrayGoal;
    static TextMeshProUGUI _wpText, _northText, _bubbleText;
    static RenderTexture _rt;
    static readonly List<(RectTransform rt, Image img)> _mates = new(), _pins = new();
    static readonly List<Transform> _players = new();
    static readonly List<ulong> _playerIds = new();
    static float _nextPlayers;

    public static float Alpha;
    static bool _dirty = true;
    static float _radius = 75, _nextRender, _nextState;
    static Vector3 _lastPos;
    static float _lastYaw, _lastRadius;
    static Matrix4x4 _view, _proj, _vp;
    static Vector3 _eye;

    // visibility
    static bool _pinned, _want;
    static float _holdUntil, _lastTap = -10, _speed, _found, _foundSince;
    static Vector3 _statePos;
    public static string Reason = "";
    // Walking about: more than MoveDist metres in MoveWindow seconds shows the map for MoveHold seconds.
    public static float MoveDist = 20, MoveWindow = 5, MoveHold = 15;
    static readonly Queue<(float t, Vector2 p)> _trail = new();

    public static void Dirty() => _dirty = true;

    public static void Init()
    {
        Clear();
        _root = Gfx.Canvas("MinimapHud", 20);
        var rootRt = new GameObject("Root").AddComponent<RectTransform>();
        rootRt.SetParent(_root.transform, false);
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = Vector2.zero;
        rootRt.sizeDelta = new Vector2(W, H);
        _win = rootRt;
        _group = rootRt.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = _group.interactable = false;

        var back = Gfx.Img("Window", rootRt, Gfx.Rounded((int)Corner), new Color(0.07f, 0.08f, 0.09f, 0.92f), 10);
        back.type = Image.Type.Sliced;
        Stretch(back.rectTransform, 0);
        _back = back;
        var mask = back.gameObject.AddComponent<UnityEngine.UI.Mask>();
        mask.showMaskGraphic = true;

        var img = new GameObject("Map").AddComponent<RawImage>();
        img.transform.SetParent(back.transform, false);
        img.raycastTarget = false;
        _img = img;
        _map = img.rectTransform;
        Stretch(_map, 0);
        // The time of day over the map: washed out by day, navy by night.
        _veil = Gfx.Img("Veil", back.transform, Gfx.Rounded(2), Color.clear, 10);
        _veil.type = Image.Type.Sliced;
        Stretch(_veil.rectTransform, 0);

        // Markers live inside the mask, over the map: the GPS's marks lowest.
        _marksRoot = new GameObject("Marks").AddComponent<RectTransform>();
        _marksRoot.SetParent(back.transform, false);
        _marksRoot.anchorMin = _marksRoot.anchorMax = new Vector2(0.5f, 0.5f);
        _marksRoot.sizeDelta = Vector2.zero;
        // Waypoints are small diamonds centred on the spot (teammates' a touch smaller than ours).
        foreach (var i in Enumerable.Range(0, 4)) _pins.Add(Marker("Pin" + i, back.transform, Gfx.Diamond, Color.white, WpSize - 2));
        _wp = Marker("Waypoint", back.transform, Gfx.Diamond, Waypoints.MineColor, WpSize).rt;
        _wpText = Gfx.Tag("Distance", _wp, 14);
        foreach (var i in Enumerable.Range(0, 7))
        {
            var (mrt, inner) = Gfx.PlayerArrow("Mate" + i, back.transform, 18, Color.white);
            _mates.Add((mrt, inner));
        }
        (_arrow, _arrowInner) = Gfx.PlayerArrow("Player", back.transform, 22, Gfx.GpsYellow);

        // (The rim also covers the mask's hard edge.)
        var frame = Gfx.Img("Frame", rootRt, Gfx.Rounded((int)Corner, 1.5f), new Color(0.9f, 0.92f, 0.95f, 0.35f), 10);
        frame.type = Image.Type.Sliced;
        Stretch(frame.rectTransform, 0);
        _frame = frame;

        // North: a badge riding the window's edge.
        var n = Gfx.Img("North", rootRt, Gfx.Circle, new Color(0.08f, 0.09f, 0.1f, 0.95f), NorthSize);
        _north = n.rectTransform;
        _northImg = n;
        _northRing = Gfx.Img("NorthRing", _north, Gfx.Ring, new Color(1, 1, 1, 0.35f), NorthSize);
        _northText = Gfx.Text("N", _north, NorthSize * 0.58f, TextAlignmentOptions.Center);
        _northText.text = "N";
        _northText.fontStyle = FontStyles.Bold;
        _northText.rectTransform.sizeDelta = new Vector2(NorthSize, NorthSize);

        // A small label for a newly found place.
        var bubble = Gfx.Img("Bubble", rootRt, Gfx.Rounded(10), new Color(0.07f, 0.08f, 0.09f, 0.85f), 10);
        bubble.type = Image.Type.Sliced;
        _bubbleImg = bubble;
        _bubble = bubble.rectTransform;
        _bubble.anchorMin = _bubble.anchorMax = new Vector2(0.5f, 1);
        _bubble.pivot = new Vector2(0.5f, 0);
        _bubble.anchoredPosition = new Vector2(0, 10);
        _bubbleText = Gfx.Text("Text", _bubble, 18, TextAlignmentOptions.Center);
        Stretch(_bubbleText.rectTransform, 0);
        _bubble.gameObject.SetActive(false);

        Alpha = 0;
        _group.alpha = 0;
        _radius = NearRadius;
        _dirty = true;
        Place();
        Render.Refresh();
        Theme();
    }

    // The colours of the time of day (called when it changes).
    public static void Theme()
    {
        if (!_root) return;
        _veil.color = Render.Veil;
        _back.color = Render.Chrome;
        // A fine, half-clear rim: the window sits into the screen rather than on it.
        var e = Render.Edge;
        _frame.color = new Color(e.r, e.g, e.b, e.a * 0.45f);
        // North stays a black badge with a white N and rim, day and night: it reads on any map.
        _northImg.color = new Color(0.04f, 0.045f, 0.05f, 0.96f);
        _northRing.color = new Color(1, 1, 1, 0.9f);
        _northText.color = Color.white;
        _bubbleImg.color = Render.Chrome;
        _bubbleText.color = Render.Ink;
    }

    static (RectTransform rt, Image img) Marker(string name, Transform parent, Sprite s, Color c, float size)
    {
        var i = Gfx.Img(name, parent, s, c, size);
        var rt = i.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.gameObject.SetActive(false);
        return (rt, i);
    }

    static void Stretch(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }

    static void Place()
    {
        if (!_win) return;
        _win.sizeDelta = new Vector2(W, H);
        _win.anchoredPosition = new Vector2(MarginX, MarginY - (1 - Ease(Alpha)) * 24);
    }

    public static void Clear()
    {
        if (_root) Object.Destroy(_root);
        _root = null;
        _mates.Clear();
        _pins.Clear();
        _marks.Clear();
        _players.Clear();
        _playerIds.Clear();
        Alpha = 0;
        _pinned = false;
        _holdUntil = 0;
    }

    // Screen pixels of the window's top edge, for the HUD shift (0 when hidden).
    public static float TopPixels => _root && Alpha > 0 ? (MarginY + H) * _root.GetComponent<Canvas>().scaleFactor * Ease(Alpha) : 0;

    static float Ease(float a) => a * a * (3 - 2 * a);

    // --- visibility ---

    public static void Tap()
    {
        if (!Core.InGame || Blocked()) return;
        var now = Time.unscaledTime;
        if (now - _lastTap < 0.4f)
        {
            _pinned = !_pinned;
            _holdUntil = _pinned ? 0 : now + 2;
            _lastTap = -10;
        }
        else
        {
            _lastTap = now;
            if (_pinned) _pinned = false;
            else _holdUntil = Alpha > 0.5f && _holdUntil > now ? 0 : now + 8;
        }
        _nextState = 0;
    }

    public static void Discovered(int n)
    {
        var now = Time.unscaledTime;
        if (now - _foundSince > 3) { _found = 0; _foundSince = now; }
        _found += n;
        if (_found >= 8) _holdUntil = Mathf.Max(_holdUntil, now + 5);
        Dirty();
    }

    static bool Blocked() =>
        !LocalPlayer.IsInWorld || LocalPlayer.IsInCaves || LocalPlayer.IsInInventory || !UiManager.IsHudActive || PauseMenu.IsActive || Config.Off;

    static void State()
    {
        var now = Time.unscaledTime;
        if (now < _nextState) return;
        var dt = Mathf.Max(0.05f, now - (_nextState - 0.2f));
        _nextState = now + 0.2f;
        var p = LocalPlayer.Transform.position;
        var flat = new Vector2(p.x - _statePos.x, p.z - _statePos.z).magnitude;
        _statePos = p;
        var v = Mathf.Min(flat / dt, 80);
        _speed = Mathf.Lerp(_speed, v, 0.5f);
        if (Blocked()) { _want = false; Reason = "blocked"; return; }
        if (Config.Always || _pinned) { _want = true; Reason = _pinned ? "pinned" : "always"; return; }
        // Where we were over the last few seconds (one sample per state tick, five a second).
        var here = new Vector2(p.x, p.z);
        _trail.Enqueue((now, here));
        while (_trail.Count > 1 && now - _trail.Peek().t > MoveWindow) _trail.Dequeue();
        if ((here - _trail.Peek().p).sqrMagnitude > MoveDist * MoveDist) _holdUntil = Mathf.Max(_holdUntil, now + MoveHold);
        if (LocalPlayer.IsGliding || LocalPlayer.IsInGolfCart) _holdUntil = Mathf.Max(_holdUntil, now + 4);
        var wp = Waypoints.Has && new Vector2(Waypoints.Mine.x - p.x, Waypoints.Mine.z - p.z).magnitude > 25;
        _want = wp || now < _holdUntil;
        Reason = wp ? "waypoint" : now < _holdUntil ? "hold" : "idle";
    }

    // --- per frame ---

    public static void Tick()
    {
        if (!_root || !LocalPlayer.Transform) return;
        State();
        var target = _want ? 1f : 0f;
        if (Alpha != target)
        {
            Alpha = Mathf.MoveTowards(Alpha, target, Time.unscaledDeltaTime * (target > Alpha ? 4f : 2.5f));
            _group.alpha = Ease(Alpha);
            Place();
        }
        if (Alpha <= 0) return;
        Render.UpdateTint();

        // Zoom out with speed: fast travel reads further ahead.
        var want = Mathf.Lerp(NearRadius, FastRadius, Mathf.InverseLerp(5, 30, _speed));
        _radius = Mathf.Lerp(_radius, want, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 1.5f));

        var p = LocalPlayer.Transform.position;
        var cam = LocalPlayer.MainCamTr;
        var yaw = cam ? cam.eulerAngles.y : LocalPlayer.Transform.eulerAngles.y;
        var now = Time.unscaledTime;
        if (_xray != _xrayGoal)
        {
            _xray = Mathf.MoveTowards(_xray, _xrayGoal, Time.unscaledDeltaTime * XraySpeed);
            _dirty = true;
        }
        var moved = (p - _lastPos).sqrMagnitude > 0.09f || Mathf.Abs(Mathf.DeltaAngle(yaw, _lastYaw)) > 0.3f || Mathf.Abs(_radius - _lastRadius) > _radius * 0.005f;
        if ((moved || _dirty) && now >= _nextRender)
        {
            _nextRender = now + 1f / 30;
            _lastPos = p;
            _lastYaw = yaw;
            _lastRadius = _radius;
            _dirty = false;
            Draw(p, yaw);
        }
        Markers(p, yaw);
        Late();
    }

    static void Draw(Vector3 p, float yaw)
    {
        var aspect = _map.rect.width / Mathf.Max(1, _map.rect.height);
        var ph = Mathf.RoundToInt(Mathf.Clamp(_map.rect.height * _root.GetComponent<Canvas>().scaleFactor, 96, 768));
        var rt = Render.Target(ref _rt, Mathf.RoundToInt(ph * aspect), ph);
        _img.texture = rt;
        var rot = Quaternion.Euler(Pitch, yaw, 0);
        var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var look = p + fwd * (_radius * Ahead);
        var dist = _radius / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        _eye = look - rot * Vector3.forward * dist;
        _view = Render.View(_eye, rot);
        _proj = Matrix4x4.Perspective(Fov, aspect, dist * 0.3f, dist * 3.5f);
        _vp = _proj * _view;
        Chunks.Want(look.x, look.z, _radius * 1.9f * Mathf.Max(1, aspect));
        Island.Repaint(1);
        _xrayGoal = Covered(p) ? 1 : 0;
        var xray = Xray.Get(p, Mathf.Clamp(_radius * 0.075f, 4, 16), Ease(_xray) * XrayAlpha);
        Render.Draw(rt, _view, _proj, true, Waypoints.ShowRoute ? Waypoints.Route(Mathf.Clamp(_radius * 0.035f, 2.5f, 14)) : null, xray, !HideBuilds);
    }

    // Does a tree or something built stand between the view and the player's arrow?
    static bool Covered(Vector3 p)
    {
        if (!Project(p, out var me)) return false;
        Project(p + Quaternion.Euler(0, _lastYaw, 0) * Vector3.right, out var side);
        var perMetre = Mathf.Max(0.5f, (side - me).magnitude);
        const float arrow = 9;
        var eyeDist = (p - _eye).sqrMagnitude;
        const float reach = 28;
        for (var cz = -1; cz <= 1; cz++)
            for (var cx = -1; cx <= 1; cx++)
            {
                var key = Chunks.KeyAt(p.x + cx * reach, p.z + cz * reach);
                if (cx != 0 || cz != 0)
                    if (key == Chunks.KeyAt(p.x, p.z)) continue;
                if (Trees.In(key) is { } list)
                    foreach (var i in list)
                    {
                        var t = Trees.Pos[i];
                        if (Mathf.Abs(t.x - p.x) > reach || Mathf.Abs(t.z - p.z) > reach) continue;
                        if ((t - _eye).sqrMagnitude > eyeDist + 16 || !Trees.Standing(i)) continue;
                        var k = Trees.Kinds[Trees.KindIx[i]];
                        var sc = Trees.Scale[i];
                        var b = Trees.Base(i);
                        if (b + k.H * sc < p.y + 1) continue;
                        if (!Project(new Vector3(t.x, b + k.H * sc * k.From, t.z), out var lo) || !Project(new Vector3(t.x, b + k.H * sc, t.z), out var hi)) continue;
                        if (SegDist(me, lo, hi) < k.R * sc * 1.1f * perMetre + arrow) return true;
                    }
                if (!HideBuilds && Builds.BoxesIn(key) is { } boxes)
                    foreach (var bx in boxes)
                    {
                        if (bx.max.y < p.y + 0.8f) continue;
                        var c = bx.center;
                        if (Mathf.Abs(c.x - p.x) > reach || Mathf.Abs(c.z - p.z) > reach) continue;
                        if ((bx.ClosestPoint(_eye) - _eye).sqrMagnitude > eyeDist) continue;
                        Vector2 mn = new(1e9f, 1e9f), mx = new(-1e9f, -1e9f);
                        for (var q = 0; q < 8; q++)
                        {
                            var w = new Vector3((q & 1) == 0 ? bx.min.x : bx.max.x, (q & 2) == 0 ? bx.min.y : bx.max.y, (q & 4) == 0 ? bx.min.z : bx.max.z);
                            Project(w, out var s);
                            mn = Vector2.Min(mn, s);
                            mx = Vector2.Max(mx, s);
                        }
                        if (me.x > mn.x - arrow && me.x < mx.x + arrow && me.y > mn.y - arrow && me.y < mx.y + arrow) return true;
                    }
            }
        return false;
    }

    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var l = ab.sqrMagnitude;
        var t = l < 1e-4f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, ab) / l);
        return (a + ab * t - p).magnitude;
    }

    // Where a world point lands on the map (local units from its centre). False when outside the map or behind.
    static bool Project(Vector3 w, out Vector2 local)
    {
        var c = _vp * new Vector4(w.x, w.y, w.z, 1);
        local = default;
        if (c.w <= 0.01f) return false;
        var half = _map.rect.size * 0.5f;
        local = new Vector2(c.x / c.w * half.x, c.y / c.w * half.y);
        return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y;
    }

    // Where a ray from `from` along `dir` leaves the box of half-size `half` (centred on the map).
    static Vector2 Exit(Vector2 from, Vector2 dir, Vector2 half)
    {
        var t = float.MaxValue;
        if (Mathf.Abs(dir.x) > 1e-5f) t = Mathf.Min(t, ((dir.x > 0 ? half.x : -half.x) - from.x) / dir.x);
        if (Mathf.Abs(dir.y) > 1e-5f) t = Mathf.Min(t, ((dir.y > 0 ? half.y : -half.y) - from.y) / dir.y);
        return from + dir * Mathf.Max(0, t == float.MaxValue ? 0 : t);
    }

    // Off the map: pinned to the edge, in the direction it lies from the player.
    static Vector2 Edge(Vector2 from, Vector3 target, Vector3 player, float yaw, float pad)
    {
        var d = Quaternion.Euler(0, -yaw, 0) * (target - player);
        var dir = new Vector2(d.x, d.z).normalized;
        return Exit(from, dir, _map.rect.size * 0.5f - new Vector2(pad, pad));
    }

    static void Markers(Vector3 p, float yaw)
    {
        Project(p, out var me);
        _arrow.gameObject.SetActive(true);
        _arrow.anchoredPosition = me;
        _arrow.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(yaw, LocalPlayer.Transform.eulerAngles.y));

        // North on the frame line, going round it as the view turns (kept off the rounded corners).
        var nd = Quaternion.Euler(0, -yaw, 0) * Vector3.forward;
        var ndir = new Vector2(nd.x, nd.z).normalized;
        _north.anchorMin = _north.anchorMax = new Vector2(0.5f, 0.5f);
        var nh = _win.rect.size * 0.5f;
        // (Centred on the frame line itself, half over the map and half outside, like a car's satnav.)
        var nat = Exit(Vector2.zero, ndir, nh);
        // (Slid along the edge it sits on, off the rounded corners; never pulled in off the line.)
        if (Mathf.Abs(nat.x) >= nh.x - 0.5f) nat.y = Mathf.Clamp(nat.y, -nh.y + Corner, nh.y - Corner);
        else nat.x = Mathf.Clamp(nat.x, -nh.x + Corner, nh.x - Corner);
        _north.anchoredPosition = nat;

        // The GPS's marks and the team's markers, inside the window (what is highlighted also rides the edge).
        var mk = 0;
        var grow = 1.25f + Legend.Pulse * 0.1f;
        if (!HideIcons)
            for (var li = 0; li < 2; li++)
                foreach (var m in li == 0 ? Marks.All : Places.Pins)
                {
                    if (!m.Alive || !Legend.Shows(m)) continue;
                    var at = m.Where;
                    if (!Marks.InRange(m, at, p)) continue;
                    var inside = Project(at, out var lm);
                    if (!inside)
                    {
                        if (!Legend.Lit(m.Key)) continue;
                        // (Far enough in that the badge and its highlight ring stay whole.)
                        lm = Edge(me, at, p, yaw, 26);
                    }
                    if (mk >= _marks.Count) _marks.Add(new MarkView(_marksRoot, 20));
                    var v = _marks[mk++];
                    v.Show(m, lm, 20);
                    v.Look(m.Key);
                }
        for (; mk < _marks.Count; mk++) _marks[mk].Hide();

        // Our waypoint, with the distance.
        if (Waypoints.Has && Legend.Shows("W:me", "Waypoints"))
        {
            _wp.gameObject.SetActive(true);
            _wp.localScale = Vector3.one * (Legend.Lit("W:me") ? grow : 1);
            var w = Waypoints.Mine;
            var inside = Project(w, out var at);
            _wp.anchoredPosition = inside ? at : Edge(me, w, p, yaw, 14);
            Gfx.Fit(_wpText, Gfx.Distance(new Vector2(w.x - p.x, w.z - p.z).magnitude));
            // Keep the distance plate inside the window: over the diamond, under it near the top, pulled in at the sides.
            var plate = _wpText.transform.parent.GetComponent<RectTransform>();
            var half = _map.rect.size * 0.5f;
            var lw = plate.sizeDelta.x * 0.5f + 6;
            var lh = plate.sizeDelta.y * 0.5f + 4;
            var wp = _wp.anchoredPosition;
            var gap = WpSize * 0.5f + 3 + plate.sizeDelta.y * 0.5f;
            var spot = wp + new Vector2(0, wp.y + gap > half.y - lh ? -gap : gap);
            spot.x = Mathf.Clamp(spot.x, -half.x + lw, half.x - lw);
            spot.y = Mathf.Clamp(spot.y, -half.y + lh, half.y - lh);
            plate.anchoredPosition = spot - wp;
        }
        else _wp.gameObject.SetActive(false);

        // Other players' waypoints, in their colours.
        var pi = 0;
        foreach (var (id, w) in Waypoints.Others)
        {
            if (pi >= _pins.Count) break;
            if (!Legend.Shows("W:" + id, "Waypoints")) continue;
            var (rt, img) = _pins[pi++];
            rt.gameObject.SetActive(true);
            rt.localScale = Vector3.one * (Legend.Lit("W:" + id) ? grow : 1);
            img.color = Waypoints.ColorOf(id);
            rt.anchoredPosition = Project(w, out var at) ? at : Edge(me, w, p, yaw, 14);
        }
        for (; pi < _pins.Count; pi++) _pins[pi].rt.gameObject.SetActive(false);

        // Teammates: coloured arrows, pinned to the edge when far.
        Players();
        var mi = 0;
        for (var i = 0; i < _players.Count && mi < _mates.Count; i++)
        {
            var t = _players[i];
            if (!t || !Legend.Shows("P:" + _playerIds[i], "Players")) continue;
            var (rt, img) = _mates[mi++];
            rt.gameObject.SetActive(true);
            img.color = Waypoints.ColorOf(_playerIds[i]);
            var tp = t.position;
            var inside = Project(tp, out var at);
            rt.anchoredPosition = inside ? at : Edge(me, tp, p, yaw, 18);
            rt.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(yaw, t.eulerAngles.y));
            rt.localScale = Vector3.one * (inside ? 1 : 0.75f) * (Legend.Lit("P:" + _playerIds[i]) ? grow : 1);
        }
        for (; mi < _mates.Count; mi++) _mates[mi].rt.gameObject.SetActive(false);
    }

    // The other players, refreshed once a second (the game keeps the list).
    static void Players()
    {
        if (Time.unscaledTime < _nextPlayers) return;
        _nextPlayers = Time.unscaledTime + 1;
        _players.Clear();
        _playerIds.Clear();
        if (!Core.Online || !PlayerTracker.Instance) return;
        foreach (var pl in PlayerTracker.Instance.AllPlayers)
        {
            if (!pl || pl.transform == LocalPlayer.Transform) continue;
            var id = Core.IdOf(pl.gameObject);
            if (id == 0 || id == Core.Me) continue;
            _players.Add(pl.transform);
            _playerIds.Add(id);
        }
    }

    // A place's name, shown over the map for a few seconds.
    static float _bubbleUntil;

    public static void Say(string text)
    {
        if (!_bubble) return;
        _bubbleText.text = text;
        _bubble.sizeDelta = new Vector2(_bubbleText.preferredWidth + 28, 30);
        _bubble.gameObject.SetActive(true);
        _bubbleUntil = Time.unscaledTime + 5;
        _holdUntil = Mathf.Max(_holdUntil, Time.unscaledTime + 5);
    }

    public static void Late()
    {
        if (_bubble && _bubble.gameObject.activeSelf && Time.unscaledTime > _bubbleUntil) _bubble.gameObject.SetActive(false);
    }

    public static string StatsLine() => $"alpha={Alpha:F2} want={_want} reason={Reason} speed={_speed:F1} radius={_radius:F0} pinned={_pinned} chunks={Chunks.Count} visible={Chunks.Visible.Count} build={Chunks.BuildMs:F2}/{Chunks.MaxBuildMs:F2}ms (ground {Chunks.GroundMs:F2} trees {Chunks.TreeMs:F2}) treeVerts={Chunks.TreeVerts} render n={Render.Count} avg={(Render.Count > 0 ? Render.SumMs / Render.Count : 0):F3} max={Render.MaxMs:F3} builds={Builds.Count} net sent={Net.Sent} got={Net.Got} learnt={Net.Learnt} others={Waypoints.Others.Count}";
}
