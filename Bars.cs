using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
    static readonly Color Fortified = new(0.74f, 0.42f, 1f);

    class Bar
    {
        public RectTransform Clip, Ghost, Cap, Chill;
        public Image Fill, Glyph, Rim;
        public float Shown = -1, GhostShown = -1;
    }

    class Ring_
    {
        public Image Fill, Buff, Track, Disc, Icon;
        public RectTransform Root;
        public float Shown = -1, BuffShown;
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
    static readonly Color[] _plateColor = new Color[10];
    static int _lastLevel = -1;
    static float _lastHealth = -1, _flash, _pop;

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
        var images = ui.GetComponentsInChildren<Image>(true);
        foreach (var im in images)
            if (im.sprite && !sprites.ContainsKey(im.name)) sprites[im.name] = im.sprite;
        var arm = StrengthIcon(images, hud);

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
        _strength = MakeRing("Strength", rt, bx, y, arm);
        _strength.Fill.color = Gold;
        // With the arm in the middle the level is only a small number in the corner; without it, the number is the badge.
        _level = Gfx.Text("Level", _strength.Root, arm ? 11 : 19, TextAlignmentOptions.Center);
        _level.fontStyle = FontStyles.Bold;
        var lr = _level.rectTransform;
        lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.sizeDelta = arm ? new Vector2(14, 14) : new Vector2(Badge, Badge);
        lr.anchoredPosition = arm ? new Vector2(Badge * 0.36f, -Badge * 0.36f) : new Vector2(0, 0.5f);
        if (arm)
        {
            // A dark dot behind the small number, so it reads over the ring.
            var dot = Gfx.Img("LevelDot", _strength.Root, Gfx.DiscHi, new Color(0.02f, 0.025f, 0.03f, 0.9f), 15);
            dot.rectTransform.anchoredPosition = lr.anchoredPosition;
            _level.transform.SetAsLastSibling();
        }
        y -= Badge + BadgeGap;
        _water = MakeRing("Water", rt, bx, y, sprites.GetValueOrDefault("HydrationIcon"));
        y -= Badge + BadgeGap;
        _food = MakeRing("Food", rt, bx, y, sprites.GetValueOrDefault("FullnessIcon"));
        y -= Badge + BadgeGap;
        _rest = MakeRing("Rest", rt, bx, y, sprites.GetValueOrDefault("RestedIcon"));
        _lastLevel = -1;
        _lastHealth = -1;
        _flash = _pop = 0;
        _nextArmour = 0;
        Hide(true);
    }

    // The game's flexed arm for the strength badge. Its exact name is not pinned down, so the first vitals image
    // called something with "Strength" that is an icon (not a ring, fill or backdrop) wins; failing that, the
    // texture of such a piece in the game's 3D gauge. Looked up once, when the bars are built.
    static Sprite StrengthIcon(Il2CppArrayBase<Image> images, Transform hud)
    {
        Image best = null;
        foreach (var im in images)
        {
            if (!im.sprite || !(IconLike(im.name) || IconLike(im.sprite.name))) continue;
            if (!best || !IsIcon(best) && IsIcon(im)) best = im;
        }
        if (best)
        {
            Core.Log($"strength icon: image '{best.name}' sprite '{best.sprite.name}'");
            return best.sprite;
        }
        try
        {
            var gui = hud.GetComponentInChildren<Sons.VitalsGui>(true);
            if (gui && gui._renderersGroup)
                foreach (var r in gui._renderersGroup.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r || !IconLike(r.name) || !r.sharedMaterial) continue;
                    var m = r.sharedMaterial;
                    foreach (var prop in new[] { "_MainTex", "_BaseColorMap", "_UnlitColorMap", "_BaseMap", "_EmissiveColorMap" })
                    {
                        if (!m.HasProperty(prop)) continue;
                        var tex = m.GetTexture(prop)?.TryCast<Texture2D>();
                        if (!tex) continue;
                        Core.Log($"strength icon: gauge mesh '{r.name}' texture '{tex.name}'");
                        var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100);
                        s.hideFlags = HideFlags.HideAndDontSave;
                        return s;
                    }
                }
        }
        catch (Exception e) { Core.Err(e); }
        // Last: any loaded sprite or texture named for strength (one search, once, when the bars are built).
        try
        {
            var found = new List<string>();
            Sprite pick = null;
            foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (!sp || !sp.name.ToLowerInvariant().Contains("strength")) continue;
                found.Add("sprite " + sp.name);
                if (IconLike(sp.name) && !sp.name.ToLowerInvariant().Contains("boost") && (!pick || sp.name.ToLowerInvariant().Contains("icon"))) pick = sp;
            }
            Texture2D tpick = null;
            foreach (var tx in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (!tx || !tx.name.ToLowerInvariant().Contains("strength")) continue;
                found.Add($"texture {tx.name} {tx.width}x{tx.height}");
                // The plain arm, not the boosted one or its outline.
                var tn = tx.name.ToLowerInvariant();
                if (!IconLike(tx.name) || tn.Contains("boost")) continue;
                if (!tpick || tn == "strengthicon" || tn.Contains("icon") && !tpick.name.ToLowerInvariant().Contains("icon")) tpick = tx;
            }
            Core.Log("strength candidates: " + string.Join(", ", found));
            if (pick) { Core.Log("strength icon: sprite " + pick.name); return pick; }
            if (tpick)
            {
                Core.Log("strength icon: texture " + tpick.name);
                var s = Sprite.Create(tpick, new Rect(0, 0, tpick.width, tpick.height), new Vector2(0.5f, 0.5f), 100);
                s.hideFlags = HideFlags.HideAndDontSave;
                return s;
            }
        }
        catch (Exception e) { Core.Err(e); }
        var names = new List<string>();
        foreach (var im in images) if (im.sprite) names.Add(im.name);
        Core.Log("strength icon not found; vitals images: " + string.Join(", ", names));
        return null;
    }

    static bool IconLike(string n)
    {
        n = n.ToLowerInvariant();
        if (!n.Contains("strength")) return false;
        foreach (var bad in new[] { "ring", "fill", "back", "bg", "disc", "glow", "outline", "shadow", "frame", "track" })
            if (n.Contains(bad)) return false;
        return true;
    }

    static bool IsIcon(Image im) => im.name.ToLowerInvariant().Contains("icon") || im.sprite.name.ToLowerInvariant().Contains("icon");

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
        // The part the cold takes on top of that, pale blue.
        var chill = Gfx.Img("Chill", br, Gfx.Rounded(6), new Color(Frost.r, Frost.g, Frost.b, 0.38f), BarW);
        chill.type = Image.Type.Sliced;
        b.Chill = chill.rectTransform;
        b.Chill.anchorMin = b.Chill.anchorMax = b.Chill.pivot = new Vector2(0.5f, 1);
        b.Chill.gameObject.SetActive(false);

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
        // The fortified part (energy drinks, good meals): an arc of its own laid over the end of the fill.
        g.Buff = Gfx.Img("Buff", root, Gfx.RingHi, Gold, Badge);
        g.Buff.type = Image.Type.Filled;
        g.Buff.fillMethod = Image.FillMethod.Radial360;
        g.Buff.fillOrigin = (int)Image.Origin360.Top;
        g.Buff.fillClockwise = true;
        g.Buff.gameObject.SetActive(false);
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
        // A hit flashes the bar white for a moment (raw health, so a bigger max from strength does not count as a hit).
        var hp = v.GetHealth();
        if (_lastHealth >= 0 && hp < _lastHealth - 0.05f) _flash = 1;
        _lastHealth = hp;
        _flash = Mathf.MoveTowards(_flash, 0, dt * 3);
        var hc = v._isCold ? Color.Lerp(Red, Frost, 0.45f) : v.GetSicknessFactor() > 0.05f ? Color.Lerp(Red, Sick, 0.5f) : Red;
        if (low) hc = Color.Lerp(hc, Color.white, 0.35f * (0.5f + 0.5f * Mathf.Sin(t * 7)));
        if (_flash > 0) hc = Color.Lerp(hc, Color.white, 0.8f * _flash);
        _health.Fill.color = hc;
        _health.Glyph.color = low || _flash > 0 ? hc : new Color(Red.r, Red.g, Red.b, 0.95f);
        var rim = v._isCold ? new Color(Frost.r, Frost.g, Frost.b, 0.55f) : Edge;
        _health.Rim.color = _flash > 0 ? Color.Lerp(rim, Color.white, 0.7f * _flash) : rim;

        var sf = Mathf.Clamp01(v.GetStaminaFactor());
        Set(_stamina, sf, sf, dt);
        // Vitality (from food, water and rest) caps how far stamina can refill: the locked part is shaded from the top.
        var vit = Mathf.Clamp01(v.GetVitalityFactor());
        var capped = vit < 0.985f;
        if (_stamina.Cap.gameObject.activeSelf != capped) _stamina.Cap.gameObject.SetActive(capped);
        if (capped) _stamina.Cap.sizeDelta = new Vector2(BarW, Mathf.Max(BarW, _h * (1 - vit)));
        // Cold lowers vitality's ceiling too: that share of the bar is pale blue, so warming up visibly gives it back.
        var lost = v.GetVitalityLostFromCold();
        var chill = lost > 0 ? Mathf.Clamp01(lost / (v.GetResolvedMaxVitality() + lost)) : 0;
        var chilled = chill > 0.01f;
        if (_stamina.Chill.gameObject.activeSelf != chilled) _stamina.Chill.gameObject.SetActive(chilled);
        if (chilled) _stamina.Chill.sizeDelta = new Vector2(BarW, Mathf.Max(BarW, _h * chill));
        _stamina.Fill.color = sf < 0.15f ? Color.Lerp(Teal, Color.white, 0.3f * (0.5f + 0.5f * Mathf.Sin(t * 7))) : Teal;

        if (t >= _nextArmour) Armour(t);
        for (var i = 0; i < 10; i++)
        {
            var a = _plateFill[i];
            var pc = _plateColor[i];
            _plates[i].color = a > 0 ? new Color(pc.r, pc.g, pc.b, 0.3f + 0.7f * a) : Color.clear;
        }

        Badge_(_water, v.GetHydrationFactor(), v.IsHydrationBuffed() ? v.GetHydrationBuffFactor() : 0, Gold, dt, t);
        Badge_(_food, v.GetFullnessFactor(), v.IsFullnessBuffed() ? v.GetFullnessBuffFactor() : 0, Gold, dt, t);
        Badge_(_rest, v.GetRestFactor(), v.IsRestedBuffed() ? v.GetRestedBuffFactor() : 0, Fortified, dt, t);
        Strength(v, dt);
    }

    // Strength: the ring fills toward the next level as you fight, chop and carry; a new level pops the badge.
    static void Strength(Vitals v, float dt)
    {
        var lv = v._currentStrengthLevel;
        var top = lv >= v._maxStrengthLevel;
        var f = top ? 1 : Mathf.Clamp01(v.GetStrengthFactor());
        if (lv != _lastLevel)
        {
            if (_lastLevel >= 0 && lv > _lastLevel) _pop = 1;
            _lastLevel = lv;
            _level.text = lv.ToString();
            _strength.Shown = -1;
        }
        var g = _strength;
        g.Shown = g.Shown < 0 ? f : Mathf.MoveTowards(g.Shown, f, dt * 0.8f);
        g.Fill.fillAmount = _pop > 0 ? 1 : g.Shown;
        g.Fill.color = _pop > 0 ? Color.Lerp(Gold, Color.white, _pop) : top ? Gold : Color.Lerp(Red, Gold, 0.35f + 0.65f * g.Shown);
        if (_pop > 0)
        {
            _pop = Mathf.MoveTowards(_pop, 0, dt * 1.2f);
            g.Root.localScale = Vector3.one * (1 + 0.22f * Mathf.Sin(_pop * Mathf.PI));
        }
        else if (g.Root.localScale.x != 1) g.Root.localScale = Vector3.one;
    }

    static void Set(Bar b, float f, float ghost, float dt)
    {
        b.Shown = b.Shown < 0 ? f : Mathf.MoveTowards(b.Shown, f, dt * 1.6f);
        b.GhostShown = b.GhostShown < 0 ? ghost : Mathf.MoveTowards(b.GhostShown, Mathf.Max(ghost, b.Shown), dt * 1.6f);
        b.Clip.sizeDelta = new Vector2(BarW, _h * b.Shown);
        b.Ghost.sizeDelta = new Vector2(BarW, _h * b.GhostShown);
    }

    static void Badge_(Ring_ g, float f, float buff, Color buffColour, float dt, float t)
    {
        f = Mathf.Clamp01(f);
        g.Shown = g.Shown < 0 ? f : Mathf.MoveTowards(g.Shown, f, dt * 1.2f);
        g.Fill.fillAmount = g.Shown;
        // The fortified share sits at the end of the fill (it is what drains first), turned round to start where it begins.
        var b = Mathf.Min(Mathf.Clamp01(buff), g.Shown);
        g.BuffShown = Mathf.MoveTowards(g.BuffShown, b, dt * 1.2f);
        var fortified = g.BuffShown > 0.004f;
        if (g.Buff.gameObject.activeSelf != fortified) g.Buff.gameObject.SetActive(fortified);
        if (fortified)
        {
            g.Buff.fillAmount = g.BuffShown;
            g.Buff.rectTransform.localEulerAngles = new Vector3(0, 0, -360 * (g.Shown - g.BuffShown));
            g.Buff.color = buffColour;
        }
        var c = Ring;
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
                // Each piece in the game's own colour for it (bone, tech, creepy, golden...); violet if it has none.
                var uc = s.ArmourPiece.UiColor;
                _plateColor[n] = uc.a > 0.05f && uc.r + uc.g + uc.b > 0.15f ? uc : Violet;
                _plateFill[n++] = rating > 0 ? Mathf.Clamp01(s.RemainingArmourpoints / rating) : 1;
            }
        for (var i = n; i < 10; i++) _plateFill[i] = 0;
        _armour.Glyph.color = n > 0 ? new Color(Violet.r, Violet.g, Violet.b, 0.95f) : new Color(1, 1, 1, 0.25f);
    }
}
