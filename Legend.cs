using Bolt;
using TheForest.Utils;
using TMPro;
using UnityEngine.UI;

namespace Minimap;

// The pause map's list down the left side: everything the map can show, grouped (players, companions, places, caves,
// bunkers, vehicles, other, waypoints). Floating over the map without a panel. A group folds; anything (or a whole
// group) can be hidden, highlighted or made the target (the waypoint, following what moves). What is hidden,
// highlighted and folded is kept between games.
public static class Legend
{
    public static readonly string[] Cats = { "Players", "Companions", "Areas", "Places", "Caves", "Bunkers", "Vehicles", "Other", "Waypoints" };

    static readonly HashSet<string> _hidden = new(), _hiddenCats = new(), _closed = new(), _lit = new();
    public static bool AnyLit;
    // 0..1, over and over: the highlight's ring.
    public static float Pulse;

    // --- what the views ask ---

    public static bool Shows(string key, string cat) => !_hiddenCats.Contains(cat) && !_hidden.Contains(key);
    public static bool Shows(Marks.Mark m) => Shows(m.Key, m.Cat);
    public static bool Lit(string key) => AnyLit && _lit.Contains(key);

    // --- state, kept in the settings file (players are not: their ids change every game) ---

    public static void Load()
    {
        Read(Config.HiddenEntry?.Value, _hidden);
        Read(Config.HiddenCatsEntry?.Value, _hiddenCats);
        Read(Config.ClosedEntry?.Value, _closed);
        Read(Config.LitEntry?.Value, _lit);
        AnyLit = _lit.Count > 0;
    }

    static void Read(string s, HashSet<string> into)
    {
        into.Clear();
        if (string.IsNullOrEmpty(s)) return;
        foreach (var k in s.Split(';')) if (k.Length > 0) into.Add(k);
    }

    static string Write(HashSet<string> set) => string.Join(";", set.Where(k => !k.StartsWith("P:") && !k.StartsWith("W:")));

    static void Changed()
    {
        AnyLit = _lit.Count > 0;
        _rowsDirty = true;
        Hud.Dirty();
        FullMap.Dirty();
        if (Config.HiddenEntry == null) return;
        Config.HiddenEntry.Value = Write(_hidden);
        Config.HiddenCatsEntry.Value = string.Join(";", _hiddenCats);
        Config.ClosedEntry.Value = string.Join(";", _closed);
        Config.LitEntry.Value = Write(_lit);
        Config.Save();
    }

    // --- the entries ---

    sealed class Entry
    {
        public string Key, Cat, Name;
        public Marks.Mark Mark;
        public Transform Body;
        public ulong Player;
        public Place Place;
        public bool Mine;
        public bool Moving => Body || Mark != null && (Mark.Cat == "Companions" || Mark.Cat == "Vehicles");

        public Vector3? Pos
        {
            get
            {
                if (Body) return Body.position;
                if (Mark != null) return Mark.Alive ? Mark.Where : null;
                if (Place != null) return Place.Pos;
                if (Mine) return Waypoints.Has ? Waypoints.Mine : null;
                if (Player != 0) return Waypoints.Others.TryGetValue(Player, out var w) ? w : null;
                return null;
            }
        }
    }

    static readonly List<Entry> _entries = new();
    static readonly Dictionary<ulong, string> _names = new();

    static void Gather()
    {
        _entries.Clear();
        if (Core.Online && PlayerTracker.Instance)
            foreach (var pl in PlayerTracker.Instance.AllPlayers)
            {
                if (!pl || pl.transform == LocalPlayer.Transform) continue;
                var id = Core.IdOf(pl.gameObject);
                if (id == 0 || id == Core.Me) continue;
                _entries.Add(new Entry { Key = "P:" + id, Cat = "Players", Name = NameOf(pl.gameObject, id), Body = pl.transform, Player = id });
            }
        var seen = new HashSet<string>();
        var me = LocalPlayer.Transform ? LocalPlayer.Transform.position : default;
        foreach (var m in Marks.All)
        {
            // (What the GPS only shows from close by is only listed from close by.)
            if (!m.Alive || m.Key == null || !Marks.InRange(m, m.Where, me)) continue;
            var key = m.Key;
            for (var i = 2; !seen.Add(key); i++) key = m.Key + "#" + i;
            m.Key = key;
            _entries.Add(new Entry { Key = key, Cat = m.Cat, Name = m.Name, Mark = m });
        }
        foreach (var m in Zones.Pins) _entries.Add(new Entry { Key = m.Key, Cat = m.Cat, Name = m.Name, Mark = m });
        if (Waypoints.Has) _entries.Add(new Entry { Key = "W:me", Cat = "Waypoints", Name = "Your waypoint", Mine = true });
        foreach (var (id, _) in Waypoints.Others)
            _entries.Add(new Entry { Key = "W:" + id, Cat = "Waypoints", Name = NameOf(null, id) + "'s waypoint", Player = id });
        foreach (var m in Places.Pins)
            _entries.Add(new Entry { Key = m.Key, Cat = "Waypoints", Name = m.Name, Mark = m, Place = Places.Find(uint.Parse(m.Key[2..])) });
    }

    // A player's name: from their network state, once (a plain "Player" when it cannot be read).
    static string NameOf(GameObject body, ulong id)
    {
        if (_names.TryGetValue(id, out var n)) return n;
        if (!body && PlayerTracker.Instance)
            foreach (var pl in PlayerTracker.Instance.AllPlayers)
                if (pl && Core.IdOf(pl.gameObject) == id) { body = pl.gameObject; break; }
        if (!body) return "Player";
        try
        {
            var e = body.GetComponent<BoltEntity>();
            var s = e && e.isAttached ? e.GetState<IPlayerState>() : null;
            n = s?.name;
        }
        catch (Exception ex) { Core.Err(ex); }
        if (string.IsNullOrWhiteSpace(n)) n = "Player " + (_names.Count + 1);
        return _names[id] = n;
    }

    static Vector3? PosOf(string key)
    {
        if (key == null) return null;
        foreach (var e in _entries) if (e.Key == key) return e.Pos;
        return null;
    }

    // --- the list on screen ---

    const float Width = 330, RowH = 30, HeadH = 36;
    static RectTransform _root, _view, _content;
    static readonly List<GameObject> _rows = new();
    static bool _rowsDirty = true;
    static string _shape;
    static float _scroll, _nextGather;
    static readonly List<(Entry e, TextMeshProUGUI dist, Image eye, Image lit, Image target, TextMeshProUGUI name, CanvasGroup icon)> _items = new();
    static readonly List<(string cat, Image eye, Image lit, TextMeshProUGUI count)> _heads = new();

    public static RectTransform View => _view;
    static Image _back;

    public static void Build(RectTransform panel)
    {
        _root = new GameObject("Legend").AddComponent<RectTransform>();
        _root.SetParent(panel, false);
        _root.anchorMin = new Vector2(0, 0);
        _root.anchorMax = new Vector2(0, 1);
        _root.pivot = new Vector2(0, 1);
        // A soft dark plate behind the lines, as tall as the list, so it reads over sand and snow alike.
        _back = Gfx.Img("Back", _root, Gfx.Rounded(14), new Color(0.04f, 0.05f, 0.06f, 0.5f), 10);
        _back.type = Image.Type.Sliced;
        _back.raycastTarget = false;
        var brt = _back.rectTransform;
        brt.anchorMin = brt.anchorMax = new Vector2(0, 1);
        brt.pivot = new Vector2(0, 1);
        brt.anchoredPosition = new Vector2(-14, 12);
        _view = new GameObject("View").AddComponent<RectTransform>();
        _view.SetParent(_root, false);
        _view.anchorMin = Vector2.zero;
        _view.anchorMax = Vector2.one;
        _view.offsetMin = _view.offsetMax = Vector2.zero;
        _view.gameObject.AddComponent<RectMask2D>();
        _content = new GameObject("Content").AddComponent<RectTransform>();
        _content.SetParent(_view, false);
        _content.anchorMin = _content.anchorMax = new Vector2(0, 1);
        _content.pivot = new Vector2(0, 1);
        _content.sizeDelta = new Vector2(Width, 0);
        _rowsDirty = true;
        _shape = null;
    }

    public static void Clear()
    {
        _root = _view = _content = null;
        _back = null;
        _rows.Clear();
        _items.Clear();
        _heads.Clear();
        _entries.Clear();
        _names.Clear();
        _shape = null;
        Editor.Close();
    }

    // Where it sits: from under the top edge down to the menu's button strip.
    public static void Layout(float top, float bottom)
    {
        if (!_root) return;
        _root.offsetMin = new Vector2(34, bottom);
        _root.offsetMax = new Vector2(34 + Width + 10, -top);
    }

    public static bool Over(Vector2 screen) => _view && RectTransformUtility.RectangleContainsScreenPoint(_view, screen, null)
        && RectTransformUtility.RectangleContainsScreenPoint(_content, screen, null);

    // Whether a map icon centred at this point would show under the list's plate (with its own radius as `pad`).
    public static bool Covers(Vector3 world, float pad)
    {
        if (!_back || !_back.isActiveAndEnabled) return false;
        var r = _back.rectTransform;
        var p = (Vector2)r.InverseTransformPoint(world);
        var rect = r.rect;
        return p.x > rect.xMin - pad && p.x < rect.xMax + pad && p.y > rect.yMin - pad && p.y < rect.yMax + pad;
    }

    public static void Scroll(float by)
    {
        _scroll += by;
        Clamp();
    }

    static void Clamp()
    {
        var max = Mathf.Max(0, _content.sizeDelta.y - _view.rect.height);
        _scroll = Mathf.Clamp(_scroll, 0, max);
        _content.anchoredPosition = new Vector2(0, _scroll);
    }

    // Keeps the gamepad's focus in sight.
    public static void Reveal(Hot h)
    {
        if (h == null || h.Zone != 1 || !_view) return;
        var top = _view.TransformPoint(new Vector3(0, _view.rect.yMax));
        var bottom = _view.TransformPoint(new Vector3(0, _view.rect.yMin));
        var c = h.Center.y;
        var scale = _view.lossyScale.y;
        if (c > top.y - 20 * scale) Scroll(-((c - (top.y - 20 * scale)) / scale + 10));
        else if (c < bottom.y + 20 * scale) Scroll(((bottom.y + 20 * scale) - c) / scale + 10);
    }

    public static void Tick(bool open)
    {
        Pulse = Mathf.Repeat(Time.unscaledTime * 1.1f, 1f);
        Follow();
        if (!open || !_root) return;
        if (_back) _back.rectTransform.sizeDelta = new Vector2(Width + 28, Mathf.Min(_content.sizeDelta.y, _view.rect.height) + 22);
        if (Time.unscaledTime >= _nextGather)
        {
            _nextGather = Time.unscaledTime + 0.5f;
            Gather();
            var shape = string.Join(",", _entries.Select(e => e.Key + (e.Mark?.Name ?? e.Name) + (e.Place != null ? ":" + e.Place.Col + ":" + e.Place.Icon : "")))
                + "|" + string.Join(",", _closed) + "|" + Waypoints.Has;
            if (shape != _shape) { _shape = shape; _rowsDirty = true; }
            if (_rowsDirty) Rows();
            Refresh();
        }
    }

    // A change that the list should show now.
    public static void Poke() => _nextGather = 0;

    static void Rows()
    {
        _rowsDirty = false;
        foreach (var r in _rows) if (r) Object.Destroy(r);
        _rows.Clear();
        _items.Clear();
        _heads.Clear();
        Ui.Drop(h => h.Zone == 1);
        var y = 0f;
        foreach (var cat in Cats)
        {
            var list = _entries.Where(e => e.Cat == cat).ToList();
            if (list.Count == 0 && cat != "Waypoints") continue;
            y = Head(cat, list.Count, y);
            if (_closed.Contains(cat)) continue;
            foreach (var e in list.OrderBy(e => e.Place != null ? 1 : 0).ThenBy(e => Dist(e)))
                y = Item(e, y);
        }
        _content.sizeDelta = new Vector2(Width, y + 10);
        Clamp();
    }

    static float Dist(Entry e)
    {
        var p = e.Pos;
        if (p == null || !LocalPlayer.Transform) return float.MaxValue;
        var me = LocalPlayer.Transform.position;
        return new Vector2(p.Value.x - me.x, p.Value.z - me.z).magnitude;
    }

    static RectTransform Row(string name, float y, float h)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(_content, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(0, -y);
        rt.sizeDelta = new Vector2(Width, h);
        _rows.Add(rt.gameObject);
        return rt;
    }

    static RectTransform Area(string name, RectTransform row, float x, float w)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(row, false);
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0);
        rt.sizeDelta = new Vector2(w, 0);
        return rt;
    }

    static TextMeshProUGUI Label(string name, Transform parent, float size, float x, float w, TextAlignmentOptions align)
    {
        var t = Ui.Shaded(Gfx.Text(name, parent, size, align));
        var rt = t.rectTransform;
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0);
        rt.sizeDelta = new Vector2(w, 0);
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    // A round action at the right end of a row (from the right: 0, 1, 2...).
    static Image Act(RectTransform row, string id, int slot, Sprite s, Action click)
    {
        var area = Area("Act" + slot, row, Width - 26 - slot * 28, 26);
        var img = Ui.Icon("Icon", area, s, Color.white, 17);
        img.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(13, 0);
        var h = Ui.Add(id, area, 1, click, img);
        h.Clip = _view;
        return img;
    }

    static float Head(string cat, int count, float y)
    {
        var row = Row("Head" + cat, y, HeadH);
        var closed = _closed.Contains(cat);
        var chev = Ui.Icon("Chevron", row, Gfx.Fold, new Color(1, 1, 1, 0.8f), 13);
        var crt = chev.transform.parent.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(0, 0.5f);
        crt.anchoredPosition = new Vector2(10, -2);
        crt.localEulerAngles = new Vector3(0, 0, closed ? 0 : -90);
        var name = Label("Name", row, 17, 22, 170, TextAlignmentOptions.Left);
        name.text = cat.ToUpperInvariant();
        name.fontStyle = FontStyles.Bold;
        name.characterSpacing = 6;
        name.rectTransform.anchoredPosition = new Vector2(22, -2);
        var cnt = Label("Count", row, 15, 22, 200, TextAlignmentOptions.Left);
        cnt.rectTransform.anchoredPosition = new Vector2(24 + name.GetPreferredValues(name.text).x + 8, -2);
        cnt.text = count.ToString();
        var fold = Area("Fold", row, 0, Width - 4 * 28);
        Ui.Add("head:" + cat, fold, 1, () => Toggle(_closed, cat), name).Clip = _view;
        var eye = Act(row, "head:" + cat + ":eye", 0, Gfx.Eye, () => HideCat(cat));
        var lit = Act(row, "head:" + cat + ":lit", 1, Gfx.Sparkle, () => LightCat(cat));
        Act(row, "head:" + cat + ":target", 2, Gfx.Target, () => TargetNearest(cat));
        if (cat == "Waypoints") Act(row, "head:" + cat + ":add", 3, Gfx.Plus, () => Editor.Open(Places.Add(FullMap.Centre)));
        // A thin line under the group's name.
        var line = Gfx.Img("Line", row, Gfx.Rounded(2), new Color(1, 1, 1, 0.18f), 4);
        line.type = Image.Type.Sliced;
        var lrt = line.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0, 0);
        lrt.pivot = new Vector2(0, 0);
        lrt.anchoredPosition = new Vector2(4, 2);
        lrt.sizeDelta = new Vector2(Width - 8, 1.5f);
        _heads.Add((cat, eye, lit, cnt));
        return y + HeadH + 2;
    }

    static float Item(Entry e, float y)
    {
        var row = Row("Item", y, RowH);
        var iconRt = new GameObject("IconAt").AddComponent<RectTransform>();
        iconRt.SetParent(row, false);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0, 0.5f);
        iconRt.anchoredPosition = new Vector2(30, 0);
        iconRt.sizeDelta = new Vector2(22, 22);
        var icon = iconRt.gameObject.AddComponent<CanvasGroup>();
        if (e.Mark != null) new MarkView(iconRt, 22).Show(e.Mark, Vector2.zero, 22);
        else if (e.Body) Gfx.PlayerArrow("Arrow", iconRt, 20, Waypoints.ColorOf(e.Player)).rt.gameObject.SetActive(true);
        else Gfx.Img("Pin", iconRt, Gfx.Diamond, e.Mine ? Waypoints.MineColor : Waypoints.ColorOf(e.Player), 18);
        var slots = e.Place != null || e.Mine ? 4 : 3;
        var name = Label("Name", row, 17, 48, Width - 48 - slots * 28 - 62, TextAlignmentOptions.Left);
        name.text = e.Mark?.Name ?? e.Name;
        var dist = Label("Dist", row, 14, Width - slots * 28 - 62, 58, TextAlignmentOptions.Right);
        dist.color = new Color(1, 1, 1, 0.7f);
        var go = Area("Go", row, 16, Width - 16 - slots * 28);
        Ui.Add("item:" + e.Key, go, 1, () => Locate(e.Key), name).Clip = _view;
        var eye = Act(row, "item:" + e.Key + ":eye", 0, Gfx.Eye, () => HideItem(e.Key, e.Cat));
        var lit = Act(row, "item:" + e.Key + ":lit", 1, Gfx.Sparkle, () => Toggle(_lit, e.Key));
        var target = Act(row, "item:" + e.Key + ":target", 2, Gfx.Target, () => Target(e.Key));
        if (e.Place != null)
        {
            var place = e.Place;
            Act(row, "item:" + e.Key + ":edit", 3, Gfx.Pencil, () => Editor.Open(place));
        }
        else if (e.Mine)
            Act(row, "item:" + e.Key + ":keep", 3, Gfx.Plus, () => Editor.Open(Places.Add(Waypoints.Mine)));
        _items.Add((e, dist, eye, lit, target, name, icon));
        return y + RowH;
    }

    // States and distances, twice a second.
    static void Refresh()
    {
        var me = LocalPlayer.Transform ? LocalPlayer.Transform.position : default;
        foreach (var (cat, eye, lit, count) in _heads)
        {
            var hidden = _hiddenCats.Contains(cat);
            Ui.SetIcon(eye, hidden ? Gfx.EyeOff : Gfx.Eye);
            Rest("head:" + cat + ":eye", hidden ? new Color(1, 1, 1, 0.4f) : new Color(1, 1, 1, 0.75f));
            var all = _entries.Where(e => e.Cat == cat).ToList();
            var allLit = all.Count > 0 && all.All(e => _lit.Contains(e.Key));
            Rest("head:" + cat + ":lit", allLit ? Gfx.GpsYellow : new Color(1, 1, 1, 0.5f));
            Rest("head:" + cat + ":target", new Color(1, 1, 1, 0.5f));
            Rest("head:" + cat + ":add", new Color(1, 1, 1, 0.75f));
            Rest("head:" + cat, new Color(1, 1, 1, hidden ? 0.45f : 0.95f));
            count.color = new Color(1, 1, 1, hidden ? 0.3f : 0.55f);
        }
        foreach (var (e, dist, eye, lit, target, name, icon) in _items)
        {
            var shown = Shows(e.Key, e.Cat);
            var p = e.Pos;
            dist.text = p == null ? "" : Gfx.Distance(new Vector2(p.Value.x - me.x, p.Value.z - me.z).magnitude);
            Ui.SetIcon(eye, _hidden.Contains(e.Key) ? Gfx.EyeOff : Gfx.Eye);
            Rest("item:" + e.Key + ":eye", shown ? new Color(1, 1, 1, 0.6f) : new Color(1, 1, 1, 0.3f));
            Rest("item:" + e.Key + ":lit", _lit.Contains(e.Key) ? Gfx.GpsYellow : new Color(1, 1, 1, 0.35f));
            Rest("item:" + e.Key + ":target", _target == e.Key ? Gfx.GpsYellow : new Color(1, 1, 1, 0.35f));
            Rest("item:" + e.Key + ":edit", new Color(1, 1, 1, 0.6f));
            Rest("item:" + e.Key + ":keep", new Color(1, 1, 1, 0.6f));
            Rest("item:" + e.Key, new Color(1, 1, 1, shown ? 0.95f : 0.4f));
            dist.alpha = shown ? 0.7f : 0.3f;
            if (icon) icon.alpha = shown ? 1 : 0.35f;
        }
        Ui.Paint();
    }

    static void Rest(string id, Color c)
    {
        if (Ui.Get(id) is not { } h) return;
        h.Normal = c;
        h.Over = Color.white;
    }

    // --- what the list does ---

    static void Toggle(HashSet<string> set, string key)
    {
        if (!set.Remove(key)) set.Add(key);
        Changed();
        Poke();
    }

    static void HideCat(string cat)
    {
        if (!_hiddenCats.Remove(cat))
            _hiddenCats.Add(cat);
        else
            foreach (var e in _entries) if (e.Cat == cat) _hidden.Remove(e.Key);
        Changed();
        Poke();
    }

    static void HideItem(string key, string cat)
    {
        if (_hiddenCats.Remove(cat))
        {
            // The group was hidden: only what was clicked comes back.
            foreach (var e in _entries) if (e.Cat == cat && e.Key != key) _hidden.Add(e.Key);
            _hidden.Remove(key);
        }
        else if (!_hidden.Remove(key)) _hidden.Add(key);
        Changed();
        Poke();
    }

    static void LightCat(string cat)
    {
        var all = _entries.Where(e => e.Cat == cat).Select(e => e.Key).ToList();
        if (all.Count == 0) return;
        if (all.All(_lit.Contains)) foreach (var k in all) _lit.Remove(k);
        else foreach (var k in all) _lit.Add(k);
        Changed();
        Poke();
    }

    static void Locate(string key)
    {
        if (PosOf(key) is { } p) FullMap.LookAt(p);
    }

    // --- the target: our waypoint on it, kept on it while it moves ---

    static string _target;
    static Vector3 _setAt;
    static float _nextFollow;

    static void Target(string key)
    {
        if (_target == key && Waypoints.Has)
        {
            _target = null;
            Waypoints.Remove();
        }
        else if (PosOf(key) is { } p)
        {
            _target = key;
            Waypoints.Set(p);
            _setAt = Waypoints.Mine;
        }
        Poke();
    }

    static void TargetNearest(string cat)
    {
        Entry best = null;
        foreach (var e in _entries)
            if (e.Cat == cat && e.Pos != null && (best == null || Dist(e) < Dist(best))) best = e;
        if (best != null) Target(best.Key);
    }

    static void Follow()
    {
        if (_target == null || Time.unscaledTime < _nextFollow) return;
        _nextFollow = Time.unscaledTime + 1;
        // The waypoint was moved or removed by hand: no longer following.
        if (!Waypoints.Has || new Vector2(Waypoints.Mine.x - _setAt.x, Waypoints.Mine.z - _setAt.z).sqrMagnitude > 4)
        {
            _target = null;
            return;
        }
        if (_entries.Count == 0) Gather();
        var p = PosOf(_target);
        if (p == null) return;
        if (new Vector2(p.Value.x - _setAt.x, p.Value.z - _setAt.z).sqrMagnitude < 25) return;
        Waypoints.Set(p.Value);
        _setAt = Waypoints.Mine;
    }

    public static void Forget()
    {
        _target = null;
        _entries.Clear();
    }

    // A marker changed by someone else while it is being edited here: the editor follows (or closes if it was removed).
    public static void Edited(uint id, bool on)
    {
        if (!on) Editor.Closed(id);
        Poke();
    }
}
