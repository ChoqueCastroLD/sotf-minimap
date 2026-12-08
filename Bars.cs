using Sons.Wearable.Armour;
using TheForest.Utils;
using TMPro;
using UnityEngine.UI;

namespace Minimap;

// The vitals, redone: the game's round gauge (and the GPS map inside it) gives way to three slim bars in the
// bottom-right corner (armour, health, stamina) beside a column of round badges (strength, water, food, rest)
// that fill like the game's own rings. Built once under the game's HUD so it hides with it; each frame only
// reads the player's numbers and moves what changed.
public static class Bars
{
    public static bool On = true;
    public static float MarginX = 44, MarginY = 40, BarW = 12, Gap = 11, Badge = 38, BadgeGap = 8, IconRow = 24;

    static readonly Color Back = new(0, 0, 0, 0.5f), Edge = new(1, 1, 1, 0.13f);
    static readonly Color Red = new(0.98f, 0.21f, 0.25f), Teal = new(0.16f, 0.84f, 0.86f), Violet = new(0.64f, 0.47f, 1f);
    static readonly Color Ring = new(0.086f, 0.929f, 0.663f), Gold = new(1f, 0.79f, 0.26f), Frost = new(0.55f, 0.85f, 1f), Sick = new(0.62f, 0.86f, 0.25f);

    class Bar
    {
        public RectTransform Clip, Ghost, Cap;
        public Image Fill, Glyph, Rim;
        public float Shown = -1, GhostShown = -1;
    }

    class Ring_
    {
        public Image Fill, Track, Disc, Icon;
        public RectTransform Root;
        public float Shown = -1;
    }

    static GameObject _root, _vanilla;
    // The GPS tracker's round map (bottom right too): its canvases are switched off, the tracker itself keeps running.
    static readonly List<Canvas> _gps = new();
    static Bar _health, _stamina, _armour;
    static Image[] _plates;
    static Ring_ _water, _food, _rest, _strength;
    static TextMeshProUGUI _level;
    static float _h, _next;
    static PlayerArmourSystem _armourSys;
    static float _nextArmour;
    static readonly float[] _plateFill = new float[10];
    static int _lastLevel = -1;

    public static void Init()
    {
        Clear();
        if (!On) return;
        var ui = Find("PlayerVitalsUi");
        var hud = ui ? ui.parent : null;
        if (!hud) return;
        _vanilla = Find("PlayerVitalUiRenderTextureGroup")?.gameObject;
        _gps.Clear();
        if (GameObject.Find("PlayerStandin/PlayerUI/PlayerMiniMap") is { } mm)
            foreach (var c in mm.GetComponentsInChildren<Canvas>(true)) if (c) _gps.Add(c);
        var sprites = new Dictionary<string, Sprite>();
        foreach (var im in ui.GetComponentsInChildren<Image>(true))
            if (im.sprite && !sprites.ContainsKey(im.name)) sprites[im.name] = im.sprite;

        _root = new GameObject("MinimapVitals");
        var rt = _root.AddComponent<RectTransform>();
        rt.SetParent(hud, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
        rt.anchoredPosition = new Vector2(-MarginX, MarginY);
        var badgesH = Badge * 4 + BadgeGap * 3;
        _h = badgesH - IconRow;
        var barsW = BarW * 3 + Gap * 2;
        rt.sizeDelta = new Vector2(barsW + 18 + Badge, badgesH);

        // A soft shade behind, so the bars read over snow and sky.
        var shade = Gfx.Img("Shade", rt, Gfx.SoftBox(20, 26), new Color(0, 0, 0, 0.22f), 10);
        shade.type = Image.Type.Sliced;
        Fill(shade.rectTransform, -34);

        // Right to left: stamina, health, armour (health in the middle, where the eye lands).
        float x = -BarW / 2;
        _stamina = MakeBar("Stamina", rt, x, Teal, Gfx.Bolt);
        x -= BarW + Gap;
        _health = MakeBar("Health", rt, x, Red, Gfx.Heart);
        x -= BarW + Gap;
        _armour = MakeBar("Armour", rt, x, Violet, Gfx.Shield);
        _armour.Clip.gameObject.SetActive(false);
        _armour.Ghost.gameObject.SetActive(false);
        _plates = new Image[10];
        var ph = (_h - 4 - 9 * 3) / 10f;
        for (var i = 0; i < 10; i++)
        {
            var p = Gfx.Img("Plate" + i, _armour.Rim.transform.parent, Gfx.Rounded(3), Violet, 4);
            p.type = Image.Type.Sliced;
            var pr = p.rectTransform;
            pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0);
            pr.sizeDelta = new Vector2(BarW - 4, ph);
            pr.anchoredPosition = new Vector2(0, 2 + i * (ph + 3));
            _plates[i] = p;
        }

        // The badges, top to bottom: strength, water, food, rest.
        var bx = -(barsW + 18 + Badge / 2);
        float y = badgesH - Badge / 2;
        _strength = MakeRing("Strength", rt, bx, y, null);
        _level = Gfx.Text("Level", _strength.Root, 19, TextAlignmentOptions.Center);
        _level.fontStyle = FontStyles.Bold;
        var lr = _level.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.sizeDelta = new Vector2(Badge, Badge);
        lr.anchoredPosition = new Vector2(0, 0.5f);
        y -= Badge + BadgeGap;
        _water = MakeRing("Water", rt, bx, y, sprites.GetValueOrDefault("HydrationIcon"));
        y -= Badge + BadgeGap;
        _food = MakeRing("Food", rt, bx, y, sprites.GetValueOrDefault("FullnessIcon"));
        y -= Badge + BadgeGap;
        _rest = MakeRing("Rest", rt, bx, y, sprites.GetValueOrDefault("RestedIcon"));
        _lastLevel = -1;
        _nextArmour = 0;
        Hide(true);
    }

    static Transform Find(string name)
    {
        // Under the local player's screen HUD (one small walk from the player, not a scene search).
        var root = GameObject.Find("PlayerStandin/PlayerUI/ScreenSpaceCanvas/ToggleableHUD");
        if (!root) return null;
        if (root.name == name) return root.transform;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static void Fill(RectTransform r, float pad)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(pad, pad);
        r.offsetMax = new Vector2(-pad, -pad);
    }

    static Bar MakeBar(string name, RectTransform parent, float x, Color c, Sprite glyph)
    {
        var b = new Bar();
        var r = BarW / 2;
        var back = Gfx.Img(name, parent, Gfx.Rounded(6), Back, BarW);
        back.type = Image.Type.Sliced;
        var br = back.rectTransform;
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(1, 1);
        br.sizeDelta = new Vector2(BarW, _h);
        br.anchoredPosition = new Vector2(x + BarW / 2, 0);

        // What is left: a clip from the bottom up to the value, holding the full-height rounded fill.
        var ghost = new GameObject("Ghost").AddComponent<RectTransform>();
        ghost.SetParent(br, false);
        ghost.anchorMin = ghost.anchorMax = ghost.pivot = new Vector2(0.5f, 0);
        ghost.gameObject.AddComponent<RectMask2D>();
        var gi = Gfx.Img("Fill", ghost, Gfx.Rounded(6), new Color(c.r, c.g, c.b, 0.3f), BarW);
        gi.type = Image.Type.Sliced;
        Anchor(gi.rectTransform);
        b.Ghost = ghost;

        var clip = new GameObject("Clip").AddComponent<RectTransform>();
        clip.SetParent(br, false);
        clip.anchorMin = clip.anchorMax = clip.pivot = new Vector2(0.5f, 0);
        clip.gameObject.AddComponent<RectMask2D>();
        b.Fill = Gfx.Img("Fill", clip, Gfx.Rounded(6), c, BarW);
        b.Fill.type = Image.Type.Sliced;
        Anchor(b.Fill.rectTransform);
        // A thin light streak down the left of the fill, like the game's glossy gauges.
        var shine = Gfx.Img("Shine", clip, Gfx.Rounded(2), new Color(1, 1, 1, 0.28f), 3);
        shine.type = Image.Type.Sliced;
        var sr = shine.rectTransform;
        sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0.5f, 0);
        sr.sizeDelta = new Vector2(3, _h - 8);
        sr.anchoredPosition = new Vector2(-BarW / 2 + 3.5f, 4);
        b.Clip = clip;

        // The part a cap keeps out of reach (stamina above vitality), shaded from the top.
        var cap = Gfx.Img("Cap", br, Gfx.Rounded(6), new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, 0.22f), BarW);
        cap.type = Image.Type.Sliced;
        b.Cap = cap.rectTransform;
        b.Cap.anchorMin = b.Cap.anchorMax = b.Cap.pivot = new Vector2(0.5f, 1);
        b.Cap.gameObject.SetActive(false);

        b.Rim = Gfx.Img("Rim", br, Gfx.Rounded(6, 1.5f), Edge, BarW);
        b.Rim.type = Image.Type.Sliced;
        Fill(b.Rim.rectTransform, 0);

        b.Glyph = Gfx.Img("Glyph", parent, glyph, new Color(c.r, c.g, c.b, 0.95f), 17);
        var g = b.Glyph.rectTransform;
        g.anchorMin = g.anchorMax = new Vector2(1, 0);
        g.anchoredPosition = new Vector2(x, IconRow / 2 - 3);
        return b;
    }

    static void Anchor(RectTransform f)
    {
        f.anchorMin = f.anchorMax = f.pivot = new Vector2(0.5f, 0);
        f.sizeDelta = new Vector2(BarW, _h);
        f.anchoredPosition = Vector2.zero;
    }

    static Ring_ MakeRing(string name, RectTransform parent, float x, float y, Sprite icon)
    {
        var g = new Ring_();
        var root = new GameObject(name).AddComponent<RectTransform>();
        root.SetParent(parent, false);
        root.anchorMin = root.anchorMax = new Vector2(1, 0);
        root.sizeDelta = new Vector2(Badge, Badge);
        root.anchoredPosition = new Vector2(x, y);
        g.Root = root;
        g.Disc = Gfx.Img("Disc", root, Gfx.DiscHi, new Color(0.02f, 0.025f, 0.03f, 0.72f), Badge);
        g.Track = Gfx.Img("Track", root, Gfx.RingHi, new Color(1, 1, 1, 0.12f), Badge);
        g.Fill = Gfx.Img("Ring", root, Gfx.RingHi, Ring, Badge);
        g.Fill.type = Image.Type.Filled;
        g.Fill.fillMethod = Image.FillMethod.Radial360;
        g.Fill.fillOrigin = (int)Image.Origin360.Top;
        g.Fill.fillClockwise = true;
        if (icon)
        {
            g.Icon = Gfx.Img("Icon", root, icon, Color.white, Badge * 0.56f);
            g.Icon.preserveAspect = true;
        }
        return g;
    }

    public static void Clear()
    {
        Hide(false);
        if (_root) Object.Destroy(_root);
        _root = null;
        _armourSys = null;
    }

    // The game's round gauge: hidden while ours is up, back as it was when ours goes.
    static void Hide(bool hide)
    {
        if (_vanilla && _vanilla.activeSelf == hide) _vanilla.SetActive(!hide);
        foreach (var c in _gps) if (c && c.enabled == hide) c.enabled = !hide;
    }

    public static void Tick()
    {
        if (!On) { if (_root) Clear(); return; }
        if (!_root)
        {
            // Built once the HUD exists; tried again now and then if it was not there yet.
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 2;
            Core.Safe(Init);
            if (!_root) return;
        }
        if (_vanilla && _vanilla.activeSelf) _vanilla.SetActive(false);
        foreach (var c in _gps) if (c && c.enabled) c.enabled = false;
        var v = LocalPlayer.Vitals;
        if (!v) return;
        var dt = Time.unscaledDeltaTime;
        var t = Time.unscaledTime;

        // Health: the bar, and the healing still to come as a pale ghost above it.
        var hf = Mathf.Clamp01(v.GetHealthFactor());
        var low = hf < 0.25f && hf > 0;
        Set(_health, hf, Mathf.Clamp01(v.GetTargetHealthFactor()), dt);
        var hc = v._isCold ? Color.Lerp(Red, Frost, 0.45f) : v.GetSicknessFactor() > 0.05f ? Color.Lerp(Red, Sick, 0.5f) : Red;
        if (low) hc = Color.Lerp(hc, Color.white, 0.35f * (0.5f + 0.5f * Mathf.Sin(t * 7)));
        _health.Fill.color = hc;
        _health.Glyph.color = low ? hc : new Color(Red.r, Red.g, Red.b, 0.95f);
        _health.Rim.color = v._isCold ? new Color(Frost.r, Frost.g, Frost.b, 0.55f) : Edge;

        var sf = Mathf.Clamp01(v.GetStaminaFactor());
        Set(_stamina, sf, sf, dt);
        // Vitality (from food, water and rest) caps how far stamina can refill: the locked part is shaded from the top.
        var vit = Mathf.Clamp01(v.GetVitalityFactor());
        var capped = vit < 0.985f;
        if (_stamina.Cap.gameObject.activeSelf != capped) _stamina.Cap.gameObject.SetActive(capped);
        if (capped) _stamina.Cap.sizeDelta = new Vector2(BarW, Mathf.Max(BarW, _h * (1 - vit)));
        _stamina.Fill.color = sf < 0.15f ? Color.Lerp(Teal, Color.white, 0.3f * (0.5f + 0.5f * Mathf.Sin(t * 7))) : Teal;

        if (t >= _nextArmour) Armour(t);
        for (var i = 0; i < 10; i++)
        {
            var a = _plateFill[i];
            _plates[i].color = a > 0 ? new Color(Violet.r, Violet.g, Violet.b, 0.3f + 0.7f * a) : Color.clear;
        }

        Badge_(_water, v.GetHydrationFactor(), v.IsHydrationBuffed(), dt, t);
        Badge_(_food, v.GetFullnessFactor(), v.IsFullnessBuffed(), dt, t);
        Badge_(_rest, v.GetRestFactor(), v.IsRestedBuffed(), dt, t);
        var lv = v._currentStrengthLevel;
        if (lv != _lastLevel)
        {
            _lastLevel = lv;
            _level.text = lv.ToString();
            _strength.Fill.fillAmount = 1;
            _strength.Fill.color = Gold;
        }
    }

    static void Set(Bar b, float f, float ghost, float dt)
    {
        b.Shown = b.Shown < 0 ? f : Mathf.MoveTowards(b.Shown, f, dt * 1.6f);
        b.GhostShown = b.GhostShown < 0 ? ghost : Mathf.MoveTowards(b.GhostShown, Mathf.Max(ghost, b.Shown), dt * 1.6f);
        b.Clip.sizeDelta = new Vector2(BarW, _h * b.Shown);
        b.Ghost.sizeDelta = new Vector2(BarW, _h * b.GhostShown);
    }

    static void Badge_(Ring_ g, float f, bool buffed, float dt, float t)
    {
        f = Mathf.Clamp01(f);
        g.Shown = g.Shown < 0 ? f : Mathf.MoveTowards(g.Shown, f, dt * 1.2f);
        g.Fill.fillAmount = g.Shown;
        var c = buffed ? Gold : Ring;
        var low = f < 0.2f;
        if (low)
        {
            var p = 0.5f + 0.5f * Mathf.Sin(t * 6);
            c = Color.Lerp(Red, Color.white, 0.25f * p);
            g.Track.color = new Color(Red.r, Red.g, Red.b, 0.18f + 0.22f * p);
            g.Root.localScale = Vector3.one * (1 + 0.06f * p);
        }
        else if (g.Root.localScale.x != 1)
        {
            g.Track.color = new Color(1, 1, 1, 0.12f);
            g.Root.localScale = Vector3.one;
        }
        g.Fill.color = c;
    }

    // Armour: one plate per piece worn, bright while whole and fading as it wears. Read four times a second.
    static void Armour(float t)
    {
        _nextArmour = t + 0.25f;
        if (!_armourSys)
        {
            if (!LocalPlayer.Transform) return;
            _armourSys = LocalPlayer.Transform.GetComponentInChildren<PlayerArmourSystem>(true);
            if (!_armourSys) { _nextArmour = t + 5; return; }
        }
        var list = _armourSys._armourSlotData;
        var n = 0;
        if (list != null)
            foreach (var s in list)
            {
                if (s == null || !s.ArmourPiece || n >= 10) continue;
                var rating = s.ArmourPiece.ArmourRating;
                _plateFill[n++] = rating > 0 ? Mathf.Clamp01(s.RemainingArmourpoints / rating) : 1;
            }
        for (var i = n; i < 10; i++) _plateFill[i] = 0;
        _armour.Glyph.color = n > 0 ? new Color(Violet.r, Violet.g, Violet.b, 0.95f) : new Color(1, 1, 1, 0.25f);
    }
}
