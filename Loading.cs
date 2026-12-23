using Sons.Gui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap;

// The loading screen in the title screen's style: black with a slow red glow, the logo small in the top-left corner,
// which save is loading and the game's tip in the bottom-left corner, and a thin red line across the bottom with the
// percentage. The game's own screen (its canvas, the logo that fills with red, the tips) stays and keeps the time; it
// is only drawn over. The SotF Mods Launcher covers the game window with its own screen while loading, so there this
// is not seen.
public static class Loading
{
    static readonly Color Red = new(0.9f, 0.14f, 0.1f);
    const float Left = 60;

    static readonly List<SceneLoadingIndicator> Indicators = new();
    static Transform _gui;
    static RectTransform _root, _fill;
    static TextMeshProUGUI _kicker, _heading, _percent;
    static RawImage _glow, _glow2;
    static Transform _hints;
    static float _shown, _nextStyle;
    static string _save;
    static TMP_FontAsset _font, _bold;

    // A loading indicator woke or moved on (UiHooks): kept, so its progress can be read.
    public static void Seen(SceneLoadingIndicator ind)
    {
        if (!Config.Menus || !ind || !ind._image) return;
        foreach (var i in Indicators) if (i && i.Pointer == ind.Pointer) return;
        Indicators.RemoveAll(i => !i);
        Indicators.Add(ind);
    }

    static bool _up;

    static void Build()
    {
        _font = Font("Montserrat-Regular SDF") ?? Font("Montserrat-Medium SDF") ?? TMP_Settings.defaultFontAsset;
        _bold = Font("RobotoCondensed-Bold SDF") ?? _font;
        if (_gui.Find("ModernLoading") is { } old) UnityEngine.Object.Destroy(old.gameObject);

        // The game's logo, its grey copy, the line and the fill bar out of sight (the indicator still runs on them).
        Sprite logo = null;
        foreach (var n in new[] { "GameLogoBackground", "GameLogoLine", "GameLogo", "Panel/Outside", "Panel/Fill" })
            if (_gui.Find(n)?.GetComponent<Image>() is { } img)
            {
                if (n == "GameLogo") logo = img.sprite;
                img.enabled = false;
            }

        _root = New<RectTransform>("ModernLoading", _gui);
        _root.SetAsFirstSibling();
        Stretch(_root);
        var bg = New<RawImage>("Back", _root);
        bg.texture = Texture2D.whiteTexture;
        bg.color = new Color(0.01f, 0.006f, 0.007f, 1);
        Stretch(bg.rectTransform);
        _glow = Glow(new Vector2(1.02f, 1.05f), 2.1f, new Color(0.62f, 0.05f, 0.05f, 0.75f));
        _glow2 = Glow(new Vector2(0.9f, -0.2f), 1.3f, new Color(0.5f, 0.08f, 0.03f, 0.4f));
        var v = New<RawImage>("Vignette", _root);
        v.texture = Vignette();
        Stretch(v.rectTransform);

        if (logo)
        {
            var l = New<Image>("Logo", _root);
            l.sprite = logo;
            l.preserveAspect = true;
            var r = l.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            var h = 150f;
            r.sizeDelta = new Vector2(h * logo.rect.width / Mathf.Max(1, logo.rect.height), h);
            r.anchoredPosition = new Vector2(Left + 60, -70);
        }

        _kicker = Text(_root, _bold, 20, 2, TextAlignmentOptions.BottomLeft, true);
        _kicker.color = Red;
        _kicker.text = "Loading";
        Place(_kicker.rectTransform, new Vector2(Left + 2, 250), new Vector2(900, 26));
        _heading = Text(_root, _bold, 52, 1, TextAlignmentOptions.BottomLeft, true);
        _heading.color = Color.white;
        Place(_heading.rectTransform, new Vector2(Left, 186), new Vector2(1200, 62));
        _heading.text = _save ?? "";

        // The thin line along the bottom, red up to the progress, the percentage at its right end.
        var track = New<Image>("Track", _root);
        track.color = new Color(1, 1, 1, 0.08f);
        var tr = track.rectTransform;
        tr.anchorMin = new Vector2(0, 0);
        tr.anchorMax = new Vector2(1, 0);
        tr.pivot = new Vector2(0, 0);
        tr.offsetMin = new Vector2(Left, 70);
        tr.offsetMax = new Vector2(-Left - 90, 72);
        _fill = New<Image>("Fill", tr).rectTransform;
        _fill.GetComponent<Image>().color = Red;
        _fill.anchorMin = Vector2.zero;
        _fill.anchorMax = new Vector2(0, 1);
        _fill.pivot = new Vector2(0, 0.5f);
        _fill.offsetMin = _fill.offsetMax = Vector2.zero;
        _percent = Text(_root, _bold, 22, 1, TextAlignmentOptions.MidlineRight);
        _percent.color = new Color(1, 1, 1, 0.85f);
        _percent.rectTransform.anchorMin = _percent.rectTransform.anchorMax = _percent.rectTransform.pivot = new Vector2(1, 0);
        _percent.rectTransform.anchoredPosition = new Vector2(-Left, 56);
        _percent.rectTransform.sizeDelta = new Vector2(80, 30);

        // The game's tip: from the middle to the bottom left, over the line.
        _hints = _gui.Find("Panel/HintPanel");
        if (_hints)
        {
            var hr = _hints.GetComponent<RectTransform>();
            hr.SetParent(_root, false);
            hr.anchorMin = hr.anchorMax = hr.pivot = Vector2.zero;
            hr.anchoredPosition = new Vector2(Left, 100);
            hr.sizeDelta = new Vector2(1400, 60);
            if (_hints.GetComponent<HorizontalOrVerticalLayoutGroup>() is { } lg)
            {
                lg.childAlignment = TextAnchor.MiddleLeft;
                lg.padding = new RectOffset();
            }
        }
        _nextStyle = 0;
    }

    // Which save is loading: its day and mode (read off the main thread, the zip can take a moment).
    static void Save()
    {
        _save = null;
        try
        {
            if (!Sons.Gameplay.GameSetup.GameSetupManager.GameLoadedFromSave()) return;
            var id = Sons.Gameplay.GameSetup.GameSetupManager.GetSelectedSaveId();
            var type = Sons.Gameplay.GameSetup.GameSetupManager.GetSaveGameType();
            var zip = Path.Combine(Sons.Save.SaveGameManager.GetSaveGameFolder(type), id.ToString("D10"), "SaveData.zip");
            Task.Run(() =>
            {
                try
                {
                    var info = SaveInfo.Get(zip);
                    if (info != null) _save = $"Day {info.Days}  ·  {Nice(info.Mode)}";
                }
                catch { }
            });
        }
        catch { }
    }

    static string Nice(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();

    // Each frame (Core): only while the loading screen is up.
    public static void Tick()
    {
        if (Indicators.Count == 0) return;
        // The screen the indicators draw on (the game's TitleGui canvas): drawn over when it comes up.
        Transform gui = null;
        foreach (var i in Indicators)
            if (i && i._image && i._image.canvas) { gui = i._image.canvas.rootCanvas.transform; break; }
        var up = gui && gui.gameObject.activeInHierarchy;
        if (!up)
        {
            _up = false;
            return;
        }
        if (!_up)
        {
            _up = true;
            if (!_root || !_gui || _gui.Pointer != gui.Pointer)
            {
                _gui = gui;
                try { Build(); }
                catch (Exception e) { Core.Err(e); _root = null; return; }
            }
            _shown = 0;
            Save();
        }
        if (!_root) return;
        var p = 0f;
        foreach (var i in Indicators)
        {
            if (!i || !i._image) continue;
            var a = i._invert ? 1 - i._image.fillAmount : i._image.fillAmount;
            p = Mathf.Max(p, a);
        }
        _shown = Mathf.MoveTowards(_shown, Mathf.Clamp01(p), Time.unscaledDeltaTime * 0.8f);
        _fill.anchorMax = new Vector2(_shown, 1);
        _percent.text = $"{Mathf.RoundToInt(_shown * 100)}%";
        if (_heading.text != (_save ?? "")) _heading.text = _save ?? "";

        var t = Time.unscaledTime;
        _glow.color = new Color(0.62f, 0.05f, 0.05f, 0.65f + 0.1f * Mathf.Sin(t * 0.5f));
        _glow2.color = new Color(0.5f, 0.08f, 0.03f, 0.35f + 0.08f * Mathf.Sin(t * 0.37f + 2));

        // New tips come in the game's own font: restyled twice a second.
        if (_hints && t >= _nextStyle)
        {
            _nextStyle = t + 0.5f;
            foreach (var tx in _hints.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tx.transform.parent.name.StartsWith("Keyboard")) continue;
                // (The tips are written in capitals: as a sentence, like the rest.)
                var x = tx.text;
                if (!string.IsNullOrEmpty(x) && x == x.ToUpperInvariant() && x != x.ToLowerInvariant())
                    tx.text = char.ToUpperInvariant(x[0]) + x.Substring(1).ToLowerInvariant();
                if (tx.font == _font) continue;
                tx.font = _font;
                tx.fontSize = 24;
                tx.characterSpacing = 0.5f;
                tx.fontStyle = FontStyles.Normal;
                tx.color = new Color(1, 1, 1, 0.8f);
                tx.enableAutoSizing = false;
            }
        }
    }

    public static void Clear()
    {
        _root = null;
        _gui = null;
        Indicators.Clear();
    }

    // ------------------------------------------------------------ small helpers

    static TMP_FontAsset Font(string name)
    {
        if (SonsSdk.GameResources.GetFont(name) is { } f && f) return f;
        foreach (var a in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (a.name == name) return a;
        return null;
    }

    static T New<T>(string name, Transform parent) where T : Component
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (!go.GetComponent<RectTransform>()) go.AddComponent<RectTransform>();
        if (typeof(T) == typeof(RectTransform)) return go.GetComponent<T>();
        var c = go.AddComponent<T>();
        if (c is Graphic g) g.raycastTarget = false;
        return c;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform r, Vector2 at, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
        r.anchoredPosition = at;
        r.sizeDelta = size;
    }

    static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, float size, float spacing, TextAlignmentOptions align, bool upper = false)
    {
        var t = New<TextMeshProUGUI>("Text", parent);
        t.font = font;
        t.fontSize = size;
        t.characterSpacing = spacing;
        t.alignment = align;
        t.enableWordWrapping = false;
        t.fontStyle = upper ? FontStyles.UpperCase : FontStyles.Normal;
        return t;
    }

    static RawImage Glow(Vector2 at, float size, Color c)
    {
        var g = New<RawImage>("Glow", _root);
        g.texture = Radial();
        g.color = c;
        var r = g.rectTransform;
        r.anchorMin = r.anchorMax = at;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(1080 * size, 1080 * size);
        return g;
    }

    static Texture2D _radial, _vignette;

    static Texture2D Tex(int w, int h, Func<int, int, Color32> px)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var cols = new Color32[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                cols[y * w + x] = px(x, y);
        t.SetPixels32(cols);
        t.Apply(false, true);
        return t;
    }

    static byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255), 0, 255);

    static Texture2D Radial() => _radial ? _radial : _radial = Tex(256, 256, (x, y) =>
    {
        var d = new Vector2(x - 127.5f, y - 127.5f).magnitude / 128f;
        return new Color32(255, 255, 255, B(Mathf.Exp(-d * d * 4.5f) * Mathf.Clamp01((1 - d) * 3) + (UnityEngine.Random.value - 0.5f) / 255f));
    });

    static Texture2D Vignette() => _vignette ? _vignette : _vignette = Tex(128, 128, (x, y) =>
    {
        var d = Mathf.Clamp01((new Vector2(x / 127.5f - 1, y / 127.5f - 1).magnitude - 0.6f) / 0.9f);
        return new Color32(0, 0, 0, B(d * d * 0.8f));
    });
}
