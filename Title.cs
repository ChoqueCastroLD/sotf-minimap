using UnityEngine;
using Sons.Gui;
using Sons.Save;
using SonsSdk;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The title screen as a plain list: the game's logo at the top left and its menu down the left side, over the title
// scene, which stays in full view. Each line stands for one of the game's own buttons and pressing it presses theirs,
// so every screen they open is the game's own. The game's bar and its small pop-up choices (single player: continue /
// new game; multiplayer: join / host) stay where they are, invisible; the list shows whichever is open.
public static class Title
{
    sealed class Line
    {
        public RectTransform Rt;
        public TextMeshProUGUI T, Sub;
        public RawImage Glow;
        public Image Accent;
        public Action Go;
        public float Y, H, Hover, Flash;
    }

    const float X = 150, Width = 460, Step = 50, SubStep = 22, Size = 23, Row = Size + 17;
    static readonly string[] Dialogs = { "SinglePlayerTypeDialog", "SinglePlayerOptionsDialog", "MultiPlayerModeDialog", "MultiPlayerTypeDialog", "MultiPlayerOptionsDialog" };

    static bool _wanted, _built;
    static Transform _menu, _bottom, _logo, _logoParent;
    static Vector2 _logoMin, _logoMax, _logoPivot, _logoPos, _logoSize;
    static Vector3 _logoScale;
    static readonly List<(Graphic g, bool on)> Hidden = new();
    static readonly List<(CanvasGroup g, float alpha, bool interactable, bool blocks)> Groups = new();
    static GameObject _root;
    static RectTransform _list;
    static TextMeshProUGUI _footer;
    static CanvasGroup _group;
    static readonly List<Line> Lines = new();
    static string _set;
    static int _sel, _count;
    static float _shownAt, _repeatAt;
    static Vector2 _mouse;
    static TMP_FontAsset _font;

    // The title scene is up (or the mod loaded while it was): the menu is built if the game has shown it already;
    // otherwise it is built when the game shows it (Shown).
    public static void Enter()
    {
        if (!Config.Menus) return;
        _wanted = true;
        if (!_built) Shown();
    }

    // The game enabled its title menu (UiHooks), also when coming back from the options: built before it is drawn.
    public static void Shown()
    {
        if (!Config.Menus) return;
        _wanted = true;
        if (_built) Clear();
        if (!Find()) return;
        Build();
        _built = true;
    }

    // The game took its title menu down (the options open on a scene of their own).
    public static void Gone()
    {
        if (_built) Clear();
    }

    public static void Tick()
    {
        Options.Tick();
        if (_built) Update();
    }

    // Something the list follows may have changed (a pop-up of the game's or a RedLoader panel opened or closed, or a
    // line was pressed): looked at once, on the next frame.
    public static void Changed()
    {
        if (_built) _dirty = true;
    }

    static bool Find()
    {
        var menu = GameObject.Find("TitleMenu");
        var bottom = GameObject.Find("BottomCanvas/BottomMenuPanel");
        if (!menu || !bottom) return false;
        _menu = menu.transform;
        _bottom = bottom.transform;
        return true;
    }

    // ---------------------------------------------------------------- building

    static void Build()
    {
        _font = Font();
        Options.Keep();
        _root = new GameObject("ModernTitle");
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1;
        _group = _root.AddComponent<CanvasGroup>();
        _group.alpha = 0;
        _group.blocksRaycasts = false;
        var rt = _root.GetComponent<RectTransform>();

        // A shade down the left side, so the list reads over the brightest scene.
        var shade = new GameObject("Shade").AddComponent<RawImage>();
        shade.transform.SetParent(rt, false);
        shade.texture = Gradient();
        shade.color = Color.white;
        shade.raycastTarget = false;
        var s = shade.rectTransform;
        s.anchorMin = Vector2.zero;
        s.anchorMax = new Vector2(0, 1);
        s.pivot = new Vector2(0, 0.5f);
        s.sizeDelta = new Vector2(900, 0);

        // The game's own logo, moved to the top left.
        var logo = _menu.Find("MenuBottomStripWithLogo/GameLogo");
        if (logo)
        {
            var l = logo.GetComponent<RectTransform>();
            _logo = logo;
            _logoParent = logo.parent;
            (_logoMin, _logoMax, _logoPivot, _logoPos, _logoSize, _logoScale) = (l.anchorMin, l.anchorMax, l.pivot, l.anchoredPosition, l.sizeDelta, l.localScale);
            logo.SetParent(rt, false);
            l.anchorMin = l.anchorMax = l.pivot = new Vector2(0, 1);
            l.anchoredPosition = new Vector2(X - 12, -110);
            l.sizeDelta = new Vector2(300, 249);
            l.localScale = Vector3.one * 0.65f;
        }

        // The game's dark strip along the bottom goes; its buttons stay, unseen, for the list to press.
        var strip = _menu.Find("MenuBottomStripWithLogo");
        if (strip) foreach (var g in strip.GetComponentsInChildren<Graphic>(true)) Hide(g);
        Fade(_bottom);
        foreach (var d in Dialogs) if (_menu.Find(d) is { } t) Fade(t);

        // The build number and RedLoader's mod count, small, on one line at the bottom right.
        _footer = Text(rt, 15, 2.5f);
        _footer.font = GameResources.GetFont("Roboto-Regular SDF") ?? _font;
        _footer.alignment = TextAlignmentOptions.BottomRight;
        var f = _footer.rectTransform;
        f.anchorMin = f.anchorMax = f.pivot = new Vector2(1, 0);
        f.anchoredPosition = new Vector2(-36, 26);
        f.sizeDelta = new Vector2(800, 24);
        _footer.color = new Color(1, 1, 1, 0.38f);

        _list = new GameObject("List").AddComponent<RectTransform>();
        _list.SetParent(rt, false);
        _list.anchorMin = _list.anchorMax = _list.pivot = new Vector2(0, 1);
        _list.anchoredPosition = new Vector2(X, -600);
        _set = null;
        Stage();
        Footer();
        _dirty = _moving = true;
    }

    // ---------------------------------------------------------------- the scene behind

    // The game's shot of the arms in the water, turned a little to the left so they sit low on the right, on a wider
    // lens, under red light instead of blue. The camera drifts slowly instead of running the game's animation.
    static readonly Vector3 CamPos = new(5.37f, 0.82f, -200.88f), CamRot = new(-7, 257, -6);
    const float CamFov = 22;
    static readonly Color Red = new(1, 0.13f, 0.08f);
    static Camera _cam;
    static Animator _camAnim;
    static readonly List<(Light l, Color c, bool temp)> Lights = new();

    static void Stage()
    {
        var cam = Camera.main;
        // Only the title scene we know: if a game update moves it, leave it as the game made it.
        if (cam && (cam.transform.position - CamPos).sqrMagnitude < 4)
        {
            _cam = cam;
            _camAnim = cam.GetComponent<Animator>();
            if (_camAnim) _camAnim.enabled = false;
        }
        var scene = GameObject.Find("TwinsTitleScene");
        if (!scene) return;
        foreach (var l in scene.GetComponentsInChildren<Light>(true))
        {
            Lights.Add((l, l.color, l.useColorTemperature));
            l.useColorTemperature = false;
            l.color = Red;
        }
    }

    static Vector2 _look;

    static void Drift()
    {
        if (!_cam) return;
        var t = Time.unscaledTime;
        // The camera leans a little toward the mouse, easing after it.
        var aim = Vector2.zero;
        if (Application.isFocused && Mouse.current is { } m && Screen.width > 0)
        {
            var p = m.position.ReadValue();
            aim = new Vector2(Mathf.Clamp(p.x / Screen.width * 2 - 1, -1, 1), Mathf.Clamp(p.y / Screen.height * 2 - 1, -1, 1));
        }
        _look = Vector2.Lerp(_look, aim, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 0.9f));
        // It turns toward the mouse, staying where it stands.
        _cam.transform.position = CamPos;
        _cam.transform.eulerAngles = CamRot + new Vector3(-_look.y * 1.2f + Mathf.Sin(t * 0.21f) * 0.2f, _look.x * 2f + Mathf.Sin(t * 0.15f + 1) * 0.3f, -_look.x * 0.45f);
        _cam.fieldOfView = CamFov + Mathf.Sin(t * 0.09f) * 0.3f;
    }

    static void Unstage()
    {
        if (_camAnim) _camAnim.enabled = true;
        _cam = null;
        _camAnim = null;
        foreach (var (l, c, temp) in Lights)
            if (l)
            {
                l.color = c;
                l.useColorTemperature = temp;
            }
        Lights.Clear();
    }

    static void Hide(Graphic g)
    {
        Hidden.Add((g, g.enabled));
        g.enabled = false;
    }

    static void Fade(Transform t)
    {
        // (A screen can only have one. It is put back as it was, not removed: a new one, as it was, changes nothing, and
        // a removed one would still be there, about to go, if the list is built again in the same frame.)
        var g = t.GetComponent<CanvasGroup>();
        if (!g) g = t.gameObject.AddComponent<CanvasGroup>();
        Groups.Add((g, g.alpha, g.interactable, g.blocksRaycasts));
        g.alpha = 0;
        g.interactable = false;
        g.blocksRaycasts = false;
    }

    static Texture2D _gradient;

    static Texture2D Gradient()
    {
        if (_gradient) return _gradient;
        const int w = 256;
        _gradient = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (var x = 0; x < w; x++)
        {
            var k = x / (w - 1f);
            _gradient.SetPixel(x, 0, new Color(0.01f, 0.015f, 0.02f, 0.6f * (1 - k * k * (3 - 2 * k))));
        }
        _gradient.Apply(false, true);
        return _gradient;
    }

    static TMP_FontAsset Font() => GameResources.GetFont("Montserrat-Regular SDF") ?? GameResources.GetFont("Roboto-Regular SDF") ?? TMP_Settings.defaultFontAsset;

    static Texture2D _fade;

    // White fading out to the right: the soft wash behind the chosen line.
    static Texture2D Fade()
    {
        if (_fade) return _fade;
        const int w = 256;
        _fade = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (var x = 0; x < w; x++)
        {
            var k = 1 - x / (w - 1f);
            _fade.SetPixel(x, 0, new Color(1, 1, 1, k * k));
        }
        _fade.Apply(false, true);
        return _fade;
    }

    static TextMeshProUGUI Text(Transform parent, float size, float spacing)
    {
        var t = new GameObject("Text").AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false);
        t.font = _font;
        t.fontSize = size;
        t.characterSpacing = spacing;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        t.alignment = TextAlignmentOptions.TopLeft;
        var r = t.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.sizeDelta = new Vector2(Width, size + 10);
        // A touch thinner than the font's regular weight.
        t.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, -0.18f);
        return t;
    }

    // ---------------------------------------------------------------- the lines

    // What the list shows: a pop-up of the game's when one is open, else its bar (with Continue on top).
    static Transform Current(out string name)
    {
        foreach (var d in Dialogs)
            if (_menu.Find(d) is { } t && t.gameObject.activeInHierarchy)
            {
                name = d;
                return t.Find("ChoicesPanel") ?? t;
            }
        name = "main";
        return _bottom;
    }

    static int ButtonCount(Transform t)
    {
        var n = 0;
        for (var i = 0; i < t.childCount; i++)
            if (t.GetChild(i).gameObject.activeSelf && t.GetChild(i).GetComponent<Button>()) n++;
        return n;
    }

    static void Fill(string name, Transform from)
    {
        foreach (var l in Lines) if (l.Rt) UnityEngine.Object.Destroy(l.Rt.gameObject);
        Lines.Clear();
        _set = name;
        _count = ButtonCount(from);
        if (name == "main" && Latest() is { } save) Add(Label(_menu.Find("SinglePlayerTypeDialog/ChoicesPanel/ContinueButton"), "CONTINUE"), save.info, () => Continue(save.id, save.data));
        for (var i = 0; i < from.childCount; i++)
        {
            var b = from.GetChild(i);
            if (!b.gameObject.activeSelf || b.GetComponent<Button>() is not { } button) continue;
            var label = Label(b, b.name.ToUpperInvariant());
            // In the pop-ups "Continue" opens the list of saves; the list's own Continue loads the latest.
            if (name != "main" && b.name == "ContinueButton" && English) label = "LOAD GAME";
            Add(label, Tip(b), () => button.onClick.Invoke());
        }
        if (name != "main")
        {
            var dialog = _menu.Find(name);
            var back = _menu.Find("CustomGameSettings/PrimaryPanel/GameSettingsPanel/BottomMenuPanel/BackButton");
            Add(Label(back, "BACK"), null, () => { if (dialog && dialog.GetComponent<Sons.Gui.Options.BackButton>() is { } bb) bb.OnBack(); });
        }
        var y = 0f;
        foreach (var l in Lines)
        {
            l.Y = y;
            l.Rt.anchoredPosition = new Vector2(0, -y);
            y += l.H;
        }
        _sel = 0;
        _shownAt = Time.unscaledTime;
    }

    static bool English => UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale?.Identifier.Code?.StartsWith("en") != false;

    // The line the game shows under a choice when it is pointed at (the game modes), shown under it all the time.
    static string Tip(Transform button)
    {
        var t = button.Find("ContentPanel/Tooltip/Fitter")?.GetComponent<TextMeshProUGUI>();
        var s = t ? t.text?.Trim() : null;
        return string.IsNullOrEmpty(s) || s == "HOLO TEXT" ? null : s;
    }

    static string Label(Transform button, string fallback)
    {
        var t = button ? button.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() : null;
        return t && !string.IsNullOrWhiteSpace(t.text) ? t.text.Trim().ToUpperInvariant() : fallback;
    }

    static void Add(string label, string sub, Action go)
    {
        var rt = new GameObject("Line").AddComponent<RectTransform>();
        rt.SetParent(_list, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        var line = new Line { Rt = rt, Go = go, H = Step };
        rt.sizeDelta = new Vector2(Width, Step);

        line.Glow = new GameObject("Glow").AddComponent<RawImage>();
        line.Glow.transform.SetParent(rt, false);
        line.Glow.texture = Fade();
        line.Glow.raycastTarget = false;
        var g = line.Glow.rectTransform;
        g.anchorMin = g.anchorMax = g.pivot = new Vector2(0, 1);
        g.anchoredPosition = new Vector2(-18, 8);

        line.Accent = new GameObject("Accent").AddComponent<Image>();
        line.Accent.transform.SetParent(rt, false);
        line.Accent.raycastTarget = false;
        var a = line.Accent.rectTransform;
        a.anchorMin = a.anchorMax = new Vector2(0, 1);
        a.pivot = new Vector2(0, 0.5f);
        a.anchoredPosition = new Vector2(-18, 8 - Row / 2);

        line.T = Text(rt, Size, 4);
        line.T.text = label;
        if (sub != null)
        {
            line.Sub = Text(rt, 15, 1.5f);
            line.Sub.font = GameResources.GetFont("Roboto-Regular SDF") ?? _font;
            line.Sub.text = sub;
            line.Sub.rectTransform.anchoredPosition = new Vector2(1, -Size - 6);
            line.H += SubStep;
            rt.sizeDelta = new Vector2(Width, line.H);
        }
        Lines.Add(line);
    }

    // ---------------------------------------------------------------- continue

    static (uint id, GameStateData data, string info)? Latest()
    {
        try
        {
            // (SonsTools.TryGetSaveGameIds gives up on the backup zips next to the save folders.)
            var dir = new DirectoryInfo(SaveGameManager.GetSaveGameFolder(SaveGameType.SinglePlayer));
            if (!dir.Exists) return null;
            uint id = 0;
            var newest = DateTime.MinValue;
            foreach (var d in dir.GetDirectories())
            {
                if (!uint.TryParse(d.Name, out var n)) continue;
                var at = d.GetFiles().Select(f => f.LastWriteTimeUtc).DefaultIfEmpty(d.LastWriteTimeUtc).Max();
                if (at > newest) { newest = at; id = n; }
            }
            if (id == 0) return null;
            var data = SaveGameManager.GetData<GameStateData>(SaveGameType.SinglePlayer, (int)id);
            if (data == null) return null;
            var parts = new List<string> { $"Day {data.GameDays}" };
            if (!string.IsNullOrEmpty(data.GameType)) parts.Add(Nice(data.GameType));
            parts.Add(Ago(newest));
            return (id, data, string.Join("  ·  ", parts));
        }
        catch (Exception e)
        {
            Core.Err(e);
            return null;
        }
    }

    static string Nice(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();

    static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 2) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
        if (span.TotalDays < 2) return "yesterday";
        return $"{(int)span.TotalDays} days ago";
    }

    static void Continue(uint id, GameStateData data)
    {
        var load = Resources.FindObjectsOfTypeAll<LoadMenu>().FirstOrDefault(m => m.name == "SinglePlayerLoadPanel");
        if (!load) { Core.Log("no load panel"); return; }
        load.LoadSlotActivated((int)id, data);
    }

    // ---------------------------------------------------------------- per frame

    static bool _dirty, _moving, _show;

    // Nothing is looked for here: what the list shows is worked out when something changed (Changed), the input is
    // the menu's own, and the lines are written only while they are still easing.
    static void Update()
    {
        Drift();
        if (_dirty)
        {
            _dirty = false;
            Restate();
        }
        if (_show && Lines.Count > 0 && Input()) _moving = true;
        if (_moving) _moving = Animate(Time.unscaledDeltaTime);
    }

    // Another screen of the game's own is open on the title menu (the difficulty choice, a list of saves, the game
    // settings): the list steps aside for it.
    static bool Elsewhere()
    {
        for (var i = 0; i < _menu.childCount; i++)
        {
            var c = _menu.GetChild(i);
            if (c.gameObject.activeSelf && Array.IndexOf(Dialogs, c.name) < 0 && (c.GetComponent<Sons.Input.InputGamepadMenuHelper>() || c.name == "CustomGameSettings")) return true;
        }
        return false;
    }

    static void Restate()
    {
        Footer();
        _show = _bottom && _bottom.gameObject.activeInHierarchy && !Covered() && !Elsewhere();
        if (_show)
        {
            var from = Current(out var name);
            if (name != _set || ButtonCount(from) != _count) Fill(name, from);
        }
        else _set = null;
        _moving = true;
    }

    // Lines drift in one after another when the list changes. The chosen one eases to the right and opens up, a soft
    // wash spreads out behind it and a thin line grows from its middle; the others dim back. False once all is still.
    static bool Animate(float dt)
    {
        var to = _show ? 1f : 0f;
        _group.alpha = Mathf.MoveTowards(_group.alpha, to, dt * (_show ? 3 : 8));
        var busy = _group.alpha != to;
        if (!_show) return busy;
        var now = Time.unscaledTime - _shownAt;
        for (var i = 0; i < Lines.Count; i++)
        {
            var l = Lines[i];
            var kk = Smooth(Mathf.Clamp01((now - i * 0.045f) / 0.45f));
            var on = i == _sel ? 1f : 0f;
            l.Hover = Mathf.Lerp(l.Hover, on, 1 - Mathf.Exp(-dt * (on > 0 ? 12 : 8)));
            if (Mathf.Abs(l.Hover - on) < 0.002f) l.Hover = on;
            l.Flash = Mathf.MoveTowards(l.Flash, 0, dt * 2.5f);
            busy |= kk < 1 || l.Hover != on || l.Flash > 0;
            var h = Smooth(l.Hover);
            l.Rt.anchoredPosition = new Vector2(-30 * (1 - kk), -l.Y);
            l.T.rectTransform.anchoredPosition = new Vector2(14 * h, 0);
            l.T.characterSpacing = 4 + 3 * h;
            l.T.color = new Color(1, 1, 1, (0.5f + 0.5f * h) * kk);
            if (l.Sub)
            {
                l.Sub.rectTransform.anchoredPosition = new Vector2(1 + 14 * h, -Size - 6);
                l.Sub.color = new Color(0.8f, 0.8f, 0.8f, (0.4f + 0.35f * h) * kk);
            }
            l.Glow.rectTransform.sizeDelta = new Vector2((Width - 60) * (0.35f + 0.65f * h), l.H - 6);
            l.Glow.color = new Color(1, 1, 1, (0.09f * h + 0.22f * l.Flash) * kk);
            l.Accent.rectTransform.sizeDelta = new Vector2(2, (l.H - 10) * h);
            l.Accent.rectTransform.anchoredPosition = new Vector2(-18, 8 - (l.H - 6) / 2);
            l.Accent.color = new Color(1, 1, 1, 0.9f * h * kk);
        }
        return busy;
    }

    static float Smooth(float k) => k * k * (3 - 2 * k);

    static Graphic _version, _mods;

    // The game's build number and RedLoader's "Loaded N Mods" are moved into one small line; theirs are hidden.
    static void Footer()
    {
        string build = null, mods = null;
        if (!_version) _version = FindVersion();
        if (_version)
        {
            build = _version is TMP_Text vt ? vt.text : (_version as Text)?.text;
            if (_version.enabled) Hide(_version);
        }
        if (!_sui) _sui = GameObject.Find("SUICanvas")?.transform;
        if (!_mods) _mods = _sui ? _sui.Find("ModIndicatorPanel")?.GetComponentInChildren<TMP_Text>(true) : null;
        if (_mods)
        {
            var digits = System.Text.RegularExpressions.Regex.Match(System.Text.RegularExpressions.Regex.Replace(((TMP_Text)_mods).text ?? "", "<[^>]*>", ""), @"\d+");
            if (digits.Success) mods = $"{digits.Value} Mods Loaded";
            if (_mods.enabled) Hide(_mods);
        }
        if (build?.Trim() == "VERSION") build = null;
        _footer.text = string.Join("   ·   ", new[] { build?.Trim(), mods }.Where(x => !string.IsNullOrEmpty(x)));
    }

    static Graphic FindVersion()
    {
        var c = GameObject.Find("VersionCanvas");
        if (!c) return null;
        foreach (var g in c.GetComponentsInChildren<Graphic>(true)) if (g.enabled && g is not TMP_Text) Hide(g);
        foreach (var t in c.GetComponentsInChildren<TMP_Text>(true)) if (!string.IsNullOrWhiteSpace(t.text)) return t;
        foreach (var t in c.GetComponentsInChildren<Text>(true)) if (!string.IsNullOrWhiteSpace(t.text)) return t;
        return null;
    }

    // RedLoader's mod list (and a mod's settings) open over the title screen without closing the game's menu.
    static Transform _sui;

    static bool Covered()
    {
        if (!_sui) _sui = GameObject.Find("SUICanvas")?.transform;
        if (!_sui) return false;
        // (Their panels sit on SUICanvas; RedLoader's TogglePanel tells when one opens or closes.)
        for (var i = 0; i < _sui.childCount; i++)
        {
            var c = _sui.GetChild(i);
            if (c.gameObject.activeSelf && c.name != "ModIndicatorPanel") return true;
        }
        return false;
    }

    // True when the choice moved or a line was pressed.
    static bool Input()
    {
        // The game keeps running behind other windows: a click there must not press anything here.
        if (!Application.isFocused) return false;
        var was = _sel;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            var p = mouse.position.ReadValue();
            var moved = (p - _mouse).sqrMagnitude > 1;
            var click = mouse.leftButton.wasPressedThisFrame;
            _mouse = p;
            // The lines are only looked at under the mouse when it moved or clicked.
            if (moved || click)
            {
                var over = -1;
                for (var i = 0; i < Lines.Count; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(Lines[i].Rt, p, null)) over = i;
                if (moved && over >= 0) _sel = over;
                if (over >= 0 && click) { Press(over); return true; }
            }
        }

        var dir = 0;
        var keys = Keyboard.current;
        if (keys != null)
        {
            if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame) dir = 1;
            if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame) dir = -1;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame) { Press(_sel); return true; }
        }
        var pad = Gamepad.current;
        if (pad != null)
        {
            var y = pad.leftStick.ReadValue().y + (pad.dpad.up.isPressed ? 1 : 0) - (pad.dpad.down.isPressed ? 1 : 0);
            if (Mathf.Abs(y) < 0.5f) _repeatAt = 0;
            else if (Time.unscaledTime >= _repeatAt)
            {
                dir = y < 0 ? 1 : -1;
                _repeatAt = Time.unscaledTime + (_repeatAt == 0 ? 0.35f : 0.12f);
            }
            if (pad.buttonSouth.wasPressedThisFrame) { Press(_sel); return true; }
        }
        if (dir != 0) _sel = (_sel + dir + Lines.Count) % Lines.Count;
        return _sel != was;
    }

    static void Press(int i)
    {
        if (i < 0 || i >= Lines.Count) return;
        _sel = i;
        Lines[i].Flash = 1;
        _dirty = true;
        try { Lines[i].Go(); }
        catch (Exception e) { Core.Err(e); }
    }

    // ---------------------------------------------------------------- leaving

    public static void Leave()
    {
        _wanted = false;
        Clear();
    }

    public static void Clear()
    {
        _built = false;
        Unstage();
        if (_logo && _logoParent)
        {
            var l = _logo.GetComponent<RectTransform>();
            _logo.SetParent(_logoParent, false);
            (l.anchorMin, l.anchorMax, l.pivot, l.anchoredPosition, l.sizeDelta, l.localScale) = (_logoMin, _logoMax, _logoPivot, _logoPos, _logoSize, _logoScale);
        }
        foreach (var (g, on) in Hidden) if (g) g.enabled = on;
        Hidden.Clear();
        foreach (var (g, alpha, interactable, blocks) in Groups)
            if (g) (g.alpha, g.interactable, g.blocksRaycasts) = (alpha, interactable, blocks);
        Groups.Clear();
        if (_root) UnityEngine.Object.Destroy(_root);
        _root = null;
        _logo = _logoParent = _menu = _bottom = null;
        _version = _mods = null;
        Lines.Clear();
        _set = null;
        _dirty = _moving = _show = false;
    }
}
