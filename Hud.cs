using Sons.Gui;
using TheForest.Utils;
using TMPro;
using UnityEngine.UI;

namespace Minimap;

// The minimap: a rounded window in the bottom-left corner with the low-poly island seen from behind and above,
// turning with the view. It comes up when it is useful (moving fast, a waypoint set, new ground found, the key
// pressed) and slides away when you stand still.
public static class Hud
{
    public static float Size = 290, MarginX = 44, MarginY = 40;
    public static float Pitch = 52, Fov = 30, NearRadius = 110, FastRadius = 360, Ahead = 0.3f, Inset = 5;

    static GameObject _root;
    static RectTransform _win, _map, _arrow, _north, _wp, _bubble;
    static CanvasGroup _group;
    static RawImage _img;
    static TextMeshProUGUI _wpText, _northText, _bubbleText;
    static RenderTexture _rt;
    static readonly List<(RectTransform rt, Image img)> _mates = new(), _pins = new();
    static readonly List<Transform> _players = new();
    static readonly List<ulong> _playerIds = new();
    static float _nextPlayers;

    public static float Alpha;
    static bool _dirty = true;
    static float _radius = 110, _nextRender, _nextState;
    static Vector3 _lastPos;
    static float _lastYaw, _lastRadius;
    static Matrix4x4 _view, _proj, _vp;
    static Vector3 _eye;

    // visibility
    static bool _pinned, _want;
    static float _holdUntil, _fastFor, _lastTap = -10, _speed, _found, _foundSince;
    static Vector3 _statePos;
    public static string Reason = "";

    public static void Dirty() => _dirty = true;

    public static void Init()
    {
        Clear();
        _root = Gfx.Canvas("MinimapHud", 20);
        var rootRt = new GameObject("Root").AddComponent<RectTransform>();
        rootRt.SetParent(_root.transform, false);
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = Vector2.zero;
        rootRt.sizeDelta = new Vector2(Size, Size);
        _win = rootRt;
        _group = rootRt.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = _group.interactable = false;

        var shadow = Gfx.Img("Shadow", rootRt, Gfx.Rounded(24), new Color(0, 0, 0, 0.35f), Size);
        shadow.type = Image.Type.Sliced;
        Stretch(shadow.rectTransform, -6);
        shadow.rectTransform.anchoredPosition = new Vector2(0, -3);

        var back = Gfx.Img("Window", rootRt, Gfx.Rounded(20), new Color(0.07f, 0.08f, 0.09f, 0.92f), Size);
        back.type = Image.Type.Sliced;
        Stretch(back.rectTransform, 0);
        var mask = back.gameObject.AddComponent<UnityEngine.UI.Mask>();
        mask.showMaskGraphic = true;

        var img = new GameObject("Map").AddComponent<RawImage>();
        img.transform.SetParent(back.transform, false);
        img.raycastTarget = false;
        _img = img;
        _map = img.rectTransform;
        Stretch(_map, Inset);

        // Markers live inside the mask, over the map.
        foreach (var i in Enumerable.Range(0, 4)) _pins.Add(Marker("Pin" + i, back.transform, Gfx.Pin, Color.white, 22));
        _wp = Marker("Waypoint", back.transform, Gfx.Pin, Waypoints.MineColor, 28).rt;
        _wp.pivot = new Vector2(0.5f, 0.05f);
        _wpText = Gfx.Label("Distance", _wp, 19, new Vector2(0, 46));
        foreach (var i in Enumerable.Range(0, 7)) _mates.Add(Marker("Mate" + i, back.transform, Gfx.Arrow, Color.white, 22));
        _arrow = Marker("Player", back.transform, Gfx.Arrow, Color.white, 30).rt;

        var frame = Gfx.Img("Frame", rootRt, Gfx.Rounded(20, 2.2f), new Color(1, 1, 1, 0.22f), Size);
        frame.type = Image.Type.Sliced;
        Stretch(frame.rectTransform, 0);

        // North: a badge riding the window's edge.
        var n = Gfx.Img("North", rootRt, Gfx.Circle, new Color(0.08f, 0.09f, 0.1f, 0.95f), 30);
        _north = n.rectTransform;
        var ring = Gfx.Img("NorthRing", _north, Gfx.Ring, new Color(1, 1, 1, 0.35f), 30);
        _northText = Gfx.Text("N", _north, 18, TextAlignmentOptions.Center);
        _northText.text = "N";
        _northText.rectTransform.sizeDelta = new Vector2(30, 30);

        // A small label for a newly found place.
        var bubble = Gfx.Img("Bubble", rootRt, Gfx.Rounded(10), new Color(0.07f, 0.08f, 0.09f, 0.85f), 10);
        bubble.type = Image.Type.Sliced;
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
        _win.sizeDelta = new Vector2(Size, Size);
        _win.anchoredPosition = new Vector2(MarginX, MarginY - (1 - Ease(Alpha)) * 24);
    }

    public static void Clear()
    {
        if (_root) Object.Destroy(_root);
        _root = null;
        _mates.Clear();
        _pins.Clear();
        _players.Clear();
        _playerIds.Clear();
        Alpha = 0;
        _pinned = false;
        _holdUntil = 0;
    }

    // Screen pixels of the window's top edge, for the HUD shift (0 when hidden).
    public static float TopPixels => _root && Alpha > 0 ? (MarginY + Size) * _root.GetComponent<Canvas>().scaleFactor * Ease(Alpha) : 0;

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
        _fastFor = _speed > 6.5f ? _fastFor + dt : 0;
        if (_fastFor > 0.8f || LocalPlayer.IsGliding || LocalPlayer.IsInGolfCart) _holdUntil = Mathf.Max(_holdUntil, now + 4);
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
        var px = Mathf.RoundToInt(Mathf.Clamp(_map.rect.width * _root.GetComponent<Canvas>().scaleFactor, 128, 1024));
        var rt = Render.Target(ref _rt, px, px);
        _img.texture = rt;
        var rot = Quaternion.Euler(Pitch, yaw, 0);
        var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var look = p + fwd * (_radius * Ahead);
        var dist = _radius / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
        _eye = look - rot * Vector3.forward * dist;
        _view = Render.View(_eye, rot);
        _proj = Matrix4x4.Perspective(Fov, 1, dist * 0.3f, dist * 3.5f);
        _vp = _proj * _view;
        Chunks.Want(look.x, look.z, _radius * 1.9f);
        Island.Repaint(1);
        Render.Draw(rt, _view, _proj, true, Waypoints.Route(Mathf.Clamp(_radius * 0.035f, 2.5f, 14)));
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

    // Off the map: pinned to the edge, in the direction it lies from the player.
    static Vector2 Edge(Vector2 from, Vector3 target, Vector3 player, float yaw, float pad)
    {
        var d = Quaternion.Euler(0, -yaw, 0) * (target - player);
        var dir = new Vector2(d.x, d.z).normalized;
        var half = _map.rect.size * 0.5f - new Vector2(pad, pad);
        var tx = dir.x != 0 ? ((dir.x > 0 ? half.x : -half.x) - from.x) / dir.x : float.MaxValue;
        var ty = dir.y != 0 ? ((dir.y > 0 ? half.y : -half.y) - from.y) / dir.y : float.MaxValue;
        return from + dir * Mathf.Max(0, Mathf.Min(tx, ty));
    }

    static void Markers(Vector3 p, float yaw)
    {
        Project(p, out var me);
        _arrow.gameObject.SetActive(true);
        _arrow.anchoredPosition = me;
        _arrow.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(yaw, LocalPlayer.Transform.eulerAngles.y));

        // North on the window's edge: where a point far to the north of the player would leave the map.
        var half = _win.rect.size * 0.5f;
        var nd = Quaternion.Euler(0, -yaw, 0) * Vector3.forward;
        var ndir = new Vector2(nd.x, nd.z).normalized;
        var centre = me + _map.anchoredPosition;
        var tx = ndir.x != 0 ? ((ndir.x > 0 ? half.x : -half.x) - centre.x) / ndir.x : float.MaxValue;
        var ty = ndir.y != 0 ? ((ndir.y > 0 ? half.y : -half.y) - centre.y) / ndir.y : float.MaxValue;
        _north.anchorMin = _north.anchorMax = new Vector2(0.5f, 0.5f);
        _north.anchoredPosition = centre + ndir * Mathf.Max(0, Mathf.Min(tx, ty));

        // Our waypoint, with the distance.
        if (Waypoints.Has)
        {
            _wp.gameObject.SetActive(true);
            var w = Waypoints.Mine;
            var inside = Project(w, out var at);
            _wp.anchoredPosition = inside ? at : Edge(me, w, p, yaw, 18);
            _wpText.text = Gfx.Distance(new Vector2(w.x - p.x, w.z - p.z).magnitude);
            // Keep the distance plate inside the window: slid sideways near an edge, below the pin near the top.
            var plate = _wpText.transform.parent.GetComponent<RectTransform>();
            var mh = _map.rect.size * 0.5f;
            var lw = plate.sizeDelta.x * 0.5f + 6;
            var x = _wp.anchoredPosition.x;
            var lx = Mathf.Clamp(0, -mh.x + lw - x, mh.x - lw - x);
            var ly = _wp.anchoredPosition.y + 46 + plate.sizeDelta.y * 0.5f > mh.y ? -40 : 46;
            plate.anchoredPosition = new Vector2(lx, ly);
        }
        else _wp.gameObject.SetActive(false);

        // Other players' waypoints, in their colours.
        var pi = 0;
        foreach (var (id, w) in Waypoints.Others)
        {
            if (pi >= _pins.Count) break;
            var (rt, img) = _pins[pi++];
            rt.gameObject.SetActive(true);
            rt.pivot = new Vector2(0.5f, 0.05f);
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
            if (!t) continue;
            var (rt, img) = _mates[mi++];
            rt.gameObject.SetActive(true);
            img.color = Waypoints.ColorOf(_playerIds[i]);
            var tp = t.position;
            var inside = Project(tp, out var at);
            rt.anchoredPosition = inside ? at : Edge(me, tp, p, yaw, 12);
            rt.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(yaw, t.eulerAngles.y));
            rt.localScale = Vector3.one * (inside ? 1 : 0.75f);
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
