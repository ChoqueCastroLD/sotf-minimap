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

// One drawn GPS mark (pooled): a pin is the icon on a coloured disc with a dark rim; the rest are the bare icon.
public sealed class MarkView
{
    public RectTransform Rt;
    readonly Image _rim, _bg, _halo;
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
        _rim.gameObject.SetActive(m.Pin);
        _bg.gameObject.SetActive(m.Pin);
        _bg.color = m.Bg;
        var s = m.Pin ? size * 0.66f : size;
        _icon.texture = m.Icon;
        _icon.color = m.Col;
        _icon.rectTransform.sizeDelta = new Vector2(s, s);
        _outline.gameObject.SetActive(m.Outline);
        _outline.texture = m.Outline;
        _outline.rectTransform.sizeDelta = new Vector2(s, s);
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
