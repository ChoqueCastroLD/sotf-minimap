using HarmonyLib;
using Sons.Gameplay.GPS;
using TheForest.Utils;
using UnityEngine.UI;

namespace Minimap;

// What the game's GPS shows: caves, bunkers, gliders, carts, supplies, Kelvin and Virginia (when they wear a tracker)...
// read from the game's own list of active locators, relearnt when one is switched on or off, drawn with the game's
// own icons. Those the GPS only shows from close by (gliders, carts) follow the same rule here.
public static class Marks
{
    public sealed class Mark
    {
        public GPSLocator L;
        public Texture Icon, Outline;
        public Color Col, Bg;
        public bool Pin;
        public float RangeSqr;
        public string Name, Cat;
        // Its name in the pause map's list (what is hidden or highlighted is kept by it).
        public string Key;
        // Our own markers have no locator: they stay where they were put.
        public Vector3 Pos;
        public bool Fixed;
        public bool Alive => Fixed || L != null && L;
        public Vector3 Where => Fixed ? Pos : L.Position();
    }

    static readonly List<Mark> _all = new();
    static bool _dirty = true;
    static float _next;
    public static int Version;

    public static void Dirty() => _dirty = true;

    public static void Clear()
    {
        _all.Clear();
        _dirty = true;
    }

    public static List<Mark> All
    {
        get
        {
            // Relearnt when a locator changes, and every few seconds anyway (icons can be swapped without either).
            if (_dirty || Time.unscaledTime >= _next) Learn();
            return _all;
        }
    }

    static void Learn()
    {
        _dirty = false;
        _next = Time.unscaledTime + 4;
        _all.Clear();
        try
        {
            var list = GPSLocator._activeLocators;
            if (list == null) return;
            for (var i = 0; i < list.Count; i++)
            {
                var l = list[i];
                if (!l || !l._isActive || !l.isActiveAndEnabled) continue;
                if (l._uiStyle == GPSLocator.Style.PlayerPin) continue;
                var d = l._currentIconData;
                if (d == null || !d._icon) continue;
                var m = new Mark
                {
                    L = l,
                    Icon = d._icon,
                    Outline = d._iconOutline,
                    Col = d._iconColor,
                    Bg = d._backgroundColor,
                    Pin = l._uiStyle == GPSLocator.Style.Pin,
                    RangeSqr = l._hasMaxVisualRange ? l._maxVisualRange * l._maxVisualRange : -1,
                    Name = l._pointOfInterestName,
                };
                Sort(m, d._icon.name);
                _all.Add(m);
            }
            NameCaves();
        }
        catch (Exception e) { Core.Err(e); }
        Version++;
    }

    static void Sort(Mark m, string icon)
    {
        var actor = m.L.GetComponentInParent<Sons.Ai.Vail.VailActor>();
        if (actor)
        {
            m.Cat = "Companions";
            m.Name = actor.TypeId.ToString() switch { "Robby" => "Kelvin", "Virginia" => "Virginia", var t => t };
            m.Key = "C:" + m.Name;
            return;
        }
        if (string.IsNullOrEmpty(m.Name)) m.Name = Pretty(icon);
        m.Cat = icon switch
        {
            "Cave" => "Caves",
            _ when icon.StartsWith("Bunker") => "Bunkers",
            "HangGliderIcon" or "GolfCartIcon" or "HelicopterMapIcon" or "LogsledFlagIcon" or "KnightVIcon" => "Vehicles",
            "WrenchIcon" or "MysteryIcon" or "DeadTactiLogo" or "BatteryPackIcon" or "RadioIcon" or "HeartIcon" or "CrossIcon" or "HouseIcon" => "Places",
            _ => "Other",
        };
        // Places stay put: known by where they are (kept between games). Vehicles move: known by their locator.
        var p = m.L.Position();
        m.Key = m.Cat == "Vehicles" ? $"V:{icon}:{m.L.GetInstanceID()}" : $"{m.Cat}:{icon}:{Mathf.RoundToInt(p.x / 4)}:{Mathf.RoundToInt(p.z / 4)}";
    }

    // Caves by the game's own names: its locators are CaveAEntranceGPS, SnowCaveBEntranceGPS, CaveDAEntranceGPS...
    // ("Cave D" has two entrances: they are told apart by which side they are on).
    static void NameCaves()
    {
        var caves = _all.Where(m => m.Cat == "Caves" && m.L).ToList();
        var parsed = new List<(Mark m, string cave, char door)>();
        foreach (var m in caves)
        {
            var n = m.L.name.Replace("EntranceGPS", "").Replace("Entrance", "").Replace("GPS", "");
            var snow = n.StartsWith("Snow");
            if (snow) n = n.Substring(4);
            if (!n.StartsWith("Cave") || n.Length < 5) continue;
            var id = n.Substring(4);
            parsed.Add((m, (snow ? "Snow cave " : "Cave ") + id[0], id.Length > 1 ? id[1] : ' '));
        }
        foreach (var g in parsed.GroupBy(x => x.cave))
        {
            var list = g.ToList();
            if (list.Count == 1) { list[0].m.Name = g.Key; continue; }
            // Two or more ways in: west/east (or north/south) by where each one is.
            var xs = list.Select(x => x.m.L.Position()).ToList();
            var wide = xs.Max(v => v.x) - xs.Min(v => v.x) >= xs.Max(v => v.z) - xs.Min(v => v.z);
            foreach (var x in list)
            {
                var v = x.m.L.Position();
                var side = wide ? (v.x <= xs.Average(q => q.x) ? "west" : "east") : (v.z >= xs.Average(q => q.z) ? "north" : "south");
                x.m.Name = $"{g.Key} ({side})";
            }
        }
    }

    static string Pretty(string icon)
    {
        switch (icon)
        {
            case "WrenchIcon": return "Equipment";
            case "MysteryIcon": return "Point of interest";
            case "DeadTactiLogo": return "Fallen soldier";
            case "BatteryPackIcon": return "Batteries";
            case "HeartIcon": return "Health";
            case "CrossIcon": return "First aid";
            case "HouseIcon": return "Shelter";
            case "HangGliderIcon": return "Glider";
            case "GolfCartIcon": return "Golf cart";
            case "KnightVIcon": return "Knight V";
            case "LogsledFlagIcon": return "Log sled";
        }
        var s = icon.Replace("MapIcon", "").Replace("Icon", "").Replace("Logo", "");
        var o = new System.Text.StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) o.Append(' ');
            o.Append(s[i]);
        }
        return o.ToString();
    }

    // Shown from where the player is (the GPS's own range rule).
    public static bool InRange(Mark m, Vector3 pos, Vector3 player)
    {
        if (m.RangeSqr < 0) return true;
        var dx = pos.x - player.x;
        var dz = pos.z - player.z;
        return dx * dx + dz * dz <= m.RangeSqr;
    }

    [HarmonyPatch(typeof(GPSLocator), nameof(GPSLocator.OnEnable))]
    static class Enabled { static void Postfix() => _dirty = true; }

    [HarmonyPatch(typeof(GPSLocator), nameof(GPSLocator.OnDisable))]
    static class Disabled { static void Postfix() => _dirty = true; }

    [HarmonyPatch(typeof(GPSLocator), nameof(GPSLocator.SetActive))]
    static class Activated { static void Postfix() => _dirty = true; }
}

// One drawn GPS mark (pooled), as a round GPS badge: a pin is its icon on its coloured disc with a dark rim; the rest
// (caves, bunkers, vehicles) sit on a dark disc with a light rim, so they read on snow as well as forest.
public sealed class MarkView
{
    public RectTransform Rt;
    readonly Image _shadow, _rim, _bg, _halo;
    static readonly Color Dark = new(0.1f, 0.11f, 0.12f, 0.94f), Light = new(0.92f, 0.93f, 0.95f, 0.9f);
    readonly RawImage _icon, _outline;
    readonly CanvasGroup _group;
    Marks.Mark _shown;

    public MarkView(Transform parent, float size)
    {
        var go = new GameObject("Mark");
        go.transform.SetParent(parent, false);
        Rt = go.AddComponent<RectTransform>();
        Rt.anchorMin = Rt.anchorMax = new Vector2(0.5f, 0.5f);
        Rt.sizeDelta = new Vector2(size, size);
        _group = go.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;
        _halo = Gfx.Img("Halo", Rt, Gfx.Ring, Gfx.GpsYellow, size * 1.7f);
        _halo.gameObject.SetActive(false);
        _shadow = Gfx.Img("Shadow", Rt, Gfx.Circle, new Color(0, 0, 0, 0.35f), size * 1.18f);
        _shadow.rectTransform.anchoredPosition = new Vector2(0, -1.5f);
        _rim = Gfx.Img("Rim", Rt, Gfx.GpsCircle, Color.black, size);
        _bg = Gfx.Img("Bg", Rt, Gfx.GpsCircle, Color.white, size * 0.84f);
        _outline = Gfx.Raw("Outline", Rt, size);
        _outline.color = Color.black;
        _icon = Gfx.Raw("Icon", Rt, size);
        go.SetActive(false);
    }

    public void Show(Marks.Mark m, Vector2 at, float size)
    {
        if (!Rt.gameObject.activeSelf) Rt.gameObject.SetActive(true);
        Rt.anchoredPosition = at;
        if (_shown == m) return;
        _shown = m;
        _rim.color = m.Pin ? Color.black : Light;
        _bg.color = m.Pin ? m.Bg : Dark;
        _bg.rectTransform.sizeDelta = Vector2.one * size * (m.Pin ? 0.84f : 0.86f);
        var s = size * (m.Pin ? 0.62f : 0.6f);
        _icon.texture = m.Icon;
        _icon.color = m.Pin ? m.Col : Color.white;
        // (Centred on the badge, whatever the texture's shape.)
        var tw = m.Icon ? m.Icon.width : 1;
        var th = m.Icon ? m.Icon.height : 1;
        var box = tw >= th ? new Vector2(s, s * th / tw) : new Vector2(s * tw / th, s);
        _icon.rectTransform.anchoredPosition = Vector2.zero;
        _icon.rectTransform.sizeDelta = box;
        _outline.gameObject.SetActive(false);
    }

    // Highlighted from the list: bigger, with a pulsing ring; the others fade back while something is highlighted.
    public void Look(string key)
    {
        var lit = Legend.Lit(key);
        if (_halo.gameObject.activeSelf != lit) _halo.gameObject.SetActive(lit);
        var pulse = Legend.Pulse;
        Rt.localScale = Vector3.one * (lit ? 1.3f : 1);
        if (lit)
        {
            _halo.rectTransform.localScale = Vector3.one * (0.85f + pulse * 0.35f);
            _halo.color = new Color(Gfx.GpsYellow.r, Gfx.GpsYellow.g, Gfx.GpsYellow.b, 1 - pulse * 0.8f);
        }
        _group.alpha = !lit && Legend.AnyLit ? 0.4f : 1;
    }

    public void Hide()
    {
        if (Rt.gameObject.activeSelf) Rt.gameObject.SetActive(false);
        _shown = null;
    }
}
