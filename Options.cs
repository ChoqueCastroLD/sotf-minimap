using UnityEngine;
using SonsSdk;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap;

// The game's options screen, laid out anew over a red and black backdrop: a SETTINGS heading with the tabs as small
// plates under it, the rows down the left half (large plain labels, thin rules, the row in hand lit by a white wash),
// what the row does on the right, and Reset / Back at the bottom right. The game's own rows stay and keep working,
// only drawn anew. A choice of off / on becomes a switch, one of up to three a row of buttons; both press the game's
// own arrows, so whatever it does when a value changes happens as usual.
public static partial class Options
{
    static readonly Color Red = new(0.9f, 0.14f, 0.1f);
    static readonly Color Ink = new(0.05f, 0.03f, 0.03f, 1);
    const float Left = 60, ContentWidth = 960, Control = 380, RowHeight = 54;

    sealed class Row
    {
        public RectTransform Rt;
        public RawImage Wash;
        public TextMeshProUGUI Label;
        public float Hover;
        public bool Over;
        public TMP_Dropdown D;
        public Button L, R;
        // Key binding rows: the action, which of its keys the row shows, a red ring round a key changed from the
        // game's own, and a reset link beside it while the row is hovered.
        public Sons.Gui.Input.DynamicInputIcon Icon;
        public List<(InputAction a, int i)> Slots;
        public Image Ring;
        public TextMeshProUGUI Undo;
        public bool Changed;
        // A saved game (the load screen): its picture and what is written beside it.
        public Texture Shot;
        public string Title, Text;
    }

    sealed class Choice
    {
        public TMP_Dropdown D;
        // (Or a mod setting's toggle, shown as the same switch.)
        public Toggle Tg;
        public Button Left, Right;
        public bool Switch;
        public RectTransform Knob, Mark, Area;
        public Image Track;
        public TextMeshProUGUI State;
        public List<TextMeshProUGUI> Texts = new();
        public float At, Hover;
        public int Value, Under = -1, LastUnder = -2;
        public bool Over;
        public Image KnobImage;
        public List<Image> Plates = new();
    }

    sealed class Plate
    {
        public RectTransform Rt;
        public Image Bg;
        public TextMeshProUGUI T;
        public Func<bool> Active;
        public Action Go;
        public float On, Hover;
        public bool Over, Target;
    }

    static GameObject _panel;
    static TMP_FontAsset _regular;
    static float _dilate = -0.12f;
    static float _openedAt;
    static TMP_FontAsset _font, _bold;
    static RectTransform _bg, _ui;
    static readonly List<(RawImage img, Vector2 at, float size, Color c, float speed, float phase)> Blobs = new();
    static readonly List<Row> Rows = new();
    static readonly List<Choice> Choices = new();
    static readonly List<(TMP_Dropdown d, TextMeshProUGUI t)> Counters = new();
    static readonly List<Plate> Tabs = new(), Buttons = new();
    static readonly List<(TMP_Text t, TMP_FontAsset font, float size, float spacing, Color c, bool upper)> Styled = new();
    static TextMeshProUGUI _tip, _infoTitle, _infoText;
    static Image _infoRule;
    static string _tipSeen;
    static float _infoAt;
    static Vector2 _look;

    // Called on the title screen, where the font is loaded: kept so the options scene still has it.
    public static void Keep()
    {
        if (_regular) return;
        var f = GameResources.GetFont("Montserrat-Regular SDF");
        if (!f) return;
        f.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        if (f.material) f.material.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        if (f.atlasTexture) f.atlasTexture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        _regular = f;
    }

    // The options scene's manager has just been enabled (see UiHooks): built here, before its first frame is drawn.
    // The pause menu's options, in the world, stay the game's.
    public static void Opened(Sons.Gui.Options.OptionsGuiManager m)
    {
        if (InWorld || IsCustom(m)) return;
        var p = m.gameObject;
        if (_panel && _panel.Pointer == p.Pointer) return;
        if (Switch(p))
        {
            Reopen();
            return;
        }
        if (p.transform.root.Find("ModernBackdrop")) return;
        _panel = p;
        _custom = _saves = _mods = _host = _join = false;
        try { Build(); }
        catch (Exception e) { Core.Err(e); }
    }

    // In a world (the pause menu's pages): the game's own screens stay. (IsInWorld alone is not enough while paused.)
    static bool InWorld => TheForest.Utils.LocalPlayer.IsInWorld || Core.InGame || Sons.Gui.PauseMenu.IsActive || TheForest.Utils.LocalPlayer.Transform;

    // The custom game's settings, on the title screen: the same rows as the options, drawn the same way. Built the
    // first time they open and kept (they go with the title scene); opened again, they fade in again.
    public static void CustomOpened(Component m)
    {
        if (TheForest.Utils.LocalPlayer.IsInWorld) return;
        var p = m.gameObject;
        if (_panel && _panel.Pointer == p.Pointer || Switch(p))
        {
            Reopen();
            return;
        }
        // (The game's settings screen of its own: a canvas under CustomGameSettings.)
        var screen = p.transform.parent ? p.transform.parent.parent : null;
        if (!screen || screen.name != "CustomGameSettings" || screen.Find("ModernBackdrop")) return;
        _panel = p;
        _custom = true;
        _saves = _mods = _host = _join = false;
        try { Build(); }
        catch (Exception e) { Core.Err(e); }
    }

    static bool _custom;

    // (The custom game's manager is one of these too, with an OnEnable of its own: see CustomOpened.)
    static bool IsCustom(Sons.Gui.Options.OptionsGuiManager m) => m.TryCast<Sons.Gui.Options.CustomGameSetupGuiManager>() != null;

    public static void Closed(Sons.Gui.Options.OptionsGuiManager m)
    {
        if (IsCustom(m)) return;
        if (!_panel || _panel.Pointer != m.gameObject.Pointer) return;
        _panel = null;
        Forget();
    }

    // Only while the screen is open, and then only what is moving (see Update).
    public static void Tick()
    {
        if (!_panel || !_ui || !_panel.activeInHierarchy) return;
        Update();
    }

    static TMP_FontAsset Find(string name)
    {
        if (GameResources.GetFont(name) is { } f && f) return f;
        foreach (var a in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (a.name == name) return a;
        return null;
    }

    static void Forget()
    {
        Rows.Clear();
        Choices.Clear();
        Counters.Clear();
        Tabs.Clear();
        Buttons.Clear();
        Blobs.Clear();
        Styled.Clear();
        Caps.Clear();
        Known.Clear();
        Pending.Clear();
        Loose.Clear();
        Items.Clear();
        _list = null;
        _current = _listed = null;
        _bg = _ui = null;
        _tip = _infoTitle = _infoText = null;
        _infoRule = null;
        _tipSeen = null;
        _uiGroup = null;
        _openK = _restyleUntil = 0;
        _infoShown = -1;
        _listLaid = _rebound = _tipDirty = false;
        _listValue = -1;
        _selected = IntPtr.Zero;
        ForgetSaves();
        ForgetMods();
        Servers.Clear();
    }

    // ---------------------------------------------------------------- building

    static void Fonts()
    {
        var medium = GameResources.GetFont("Montserrat-Medium SDF") ?? GameResources.GetFont("Roboto-Regular SDF") ?? TMP_Settings.defaultFontAsset;
        // The options scene lets the regular weight go unless the title screen kept it; the medium one, thinned, will do.
        _font = _regular ? _regular : medium;
        _dilate = _regular ? -0.1f : -0.2f;
        _bold = Find("RobotoCondensed-Bold SDF") ?? medium;
    }

    static void Build()
    {
        Forget();
        Fonts();

        _openedAt = Time.unscaledTime;
        if (_saves)
        {
            BuildSaves();
            return;
        }
        if (_mods)
        {
            BuildMods();
            return;
        }
        if (_host)
        {
            BuildHost();
            return;
        }
        if (_join)
        {
            BuildJoin();
            return;
        }
        var opts = _panel.transform;
        var root = _custom ? opts.parent.parent : opts.root;

        // No blurred picture and torn frame: the screen is the backdrop.
        Off(root.Find("BlurredTitleScreenBackground"));
        Off(root.Find("PrimaryPanel"));
        if (_custom) Off(opts);
        Backdrop(root);

        // The game's tab strip, tooltip and buttons stay, unseen, for ours to press and read.
        foreach (var n in _custom ? new[] { "TitlePanel", "TooltipPanel", "NavigationPanel", "BottomMenuPanel" } : new[] { "TitlePanel", "TooltipPanel", "Panel" })
            if (opts.Find(n) is { } t)
            {
                var g = t.gameObject.GetComponent<CanvasGroup>();
                if (!g) g = t.gameObject.AddComponent<CanvasGroup>();
                g.alpha = 0;
                g.blocksRaycasts = false;
            }
        _tip = opts.Find("TooltipPanel/Text")?.GetComponent<TextMeshProUGUI>();

        _ui = New<RectTransform>("ModernOptions", root);
        Stretch(_ui);
        Heading();
        Info();
        Bottom();

        var groups = opts.Find("GroupsPanel");
        if (!groups) return;
        // The rows take the left half, under the tabs.
        var gr = groups.GetComponent<RectTransform>();
        gr.anchorMin = Vector2.zero;
        gr.anchorMax = new Vector2(0, 1);
        gr.pivot = new Vector2(0, 0.5f);
        gr.offsetMin = new Vector2(Left - 50, 110);
        gr.offsetMax = new Vector2(Left - 50 + ContentWidth, -150);

        // The heading over each block of rows.
        foreach (var t in groups.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "LabelPanel" || t.parent == null || !t.parent.name.StartsWith("OptionsSubgroup")) continue;
            foreach (var tx in t.GetComponentsInChildren<TextMeshProUGUI>(true)) Type(tx, _bold, 30, 0.5f, Color.white, true, 0);
            foreach (var ri in t.GetComponentsInChildren<RawImage>(true)) ri.enabled = false;
        }
        foreach (var sb in groups.GetComponentsInChildren<Scrollbar>(true)) Scroll(sb);
        foreach (var t in groups.GetComponentsInChildren<Transform>(true))
            if (t.name == "BindingColumnHeaders") Headers(t);
        var onOff = OnOff(groups);
        foreach (var t in groups.GetComponentsInChildren<HorizontalLayoutGroup>(true))
        {
            if (!t.name.EndsWith("OptionGui")) continue;
            var row = t.transform;
            var r = Rowify(row, t);
            Rows.Add(r);
            if (row.Find("InputSelectionPanel") is { } keys) { Known.Add(row.Pointer); Binding(r, keys); continue; }
            var d = row.GetComponentInChildren<TMP_Dropdown>(true);
            var sl = d ? null : row.GetComponentInChildren<UnityEngine.UI.Slider>(true);
            var panel = d ? d.transform.parent : sl ? sl.transform.parent : null;
            if (!panel) continue;
            if (d)
            {
                r.D = d;
                r.L = panel.Find("LeftButton")?.GetComponent<Button>();
                r.R = panel.Find("RightButton")?.GetComponent<Button>();
            }
            var col = panel;
            while (col.parent && col.parent != row) col = col.parent;
            Column(col, Control);
            if (col != panel)
            {
                // The voice chat row: its choice and the microphone meter share the column.
                Off(col);
                var pr = panel.GetComponent<RectTransform>();
                pr.anchorMin = Vector2.zero;
                pr.anchorMax = Vector2.one;
                pr.pivot = new Vector2(0.5f, 0.5f);
                pr.offsetMin = Vector2.zero;
                pr.offsetMax = new Vector2(-44, 0);
                foreach (var v in col.GetComponentsInChildren<Image>(true))
                {
                    if (v.transform.parent == null || v.transform.parent.parent != col || v.transform.IsChildOf(panel)) continue;
                    v.color = v.name switch { "Background" => new Color(1, 1, 1, 0.02f), "Fill" => new Color(Red.r, Red.g, Red.b, 0.8f), _ => new Color(1, 1, 1, 0.25f) };
                }
            }
            if (d)
            {
                var n = d.options.Count;
                var o = Enumerable.Range(0, n).Select(i => d.options[i].text).ToArray();
                if (n == 2 && onOff != null && o[0] == onOff.Value.off && o[1] == onOff.Value.on) Choices.Add(Switch(panel, d));
                else if (n is 2 or 3 && Fits(o, n)) Choices.Add(Segments(panel, d));
                else Stepper(panel, d);
            }
            else Slider(panel);
        }
        Wire(groups);
    }

    // The most common pair of two choices is the game's Off / On, in whatever language it is in.
    static (string off, string on)? OnOff(Transform groups)
    {
        var pairs = new Dictionary<(string, string), int>();
        foreach (var d in groups.GetComponentsInChildren<TMP_Dropdown>(true))
            if (d.options.Count == 2)
            {
                var k = (d.options[0].text, d.options[1].text);
                pairs[k] = pairs.TryGetValue(k, out var c) ? c + 1 : 1;
            }
        if (pairs.Count == 0) return null;
        var best = pairs.OrderByDescending(p => p.Value).First();
        return best.Value >= 4 ? best.Key : null;
    }

    static void Column(Transform t, float w)
    {
        var le = t.GetComponent<LayoutElement>();
        if (!le) le = t.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = w;
        le.minWidth = w;
        le.flexibleWidth = 0;
        var r = t.GetComponent<RectTransform>();
        r.sizeDelta = new Vector2(w, r.sizeDelta.y);
    }

    // (Not `??`: a missing component comes back as a dead object, not null.)
    static T Need<T>(Component c) where T : Component
    {
        var x = c.GetComponent<T>();
        return x ? x : c.gameObject.AddComponent<T>();
    }

    static void Off(Transform t)
    {
        if (t && t.GetComponent<Graphic>() is { } g) g.enabled = false;
    }

    static void Type(TMP_Text t, TMP_FontAsset font, float size, float spacing, Color c, bool upper, float dilate)
    {
        Styled.Add((t, font, size, spacing, c, upper));
        Apply(t, font, size, spacing, c, upper);
        Clean(t, dilate);
    }

    // The game's font materials carry outlines and shadows that grey out dark text on the white plates.
    static void Clean(TMP_Text t, float dilate)
    {
        var m = t.fontMaterial;
        m.SetFloat(ShaderUtilities.ID_FaceDilate, dilate);
        m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0);
        m.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0);
        m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0);
        m.SetColor(ShaderUtilities.ID_UnderlayColor, Color.clear);
        m.DisableKeyword(ShaderUtilities.Keyword_Underlay);
        m.DisableKeyword(ShaderUtilities.Keyword_Glow);
        m.DisableKeyword(ShaderUtilities.Keyword_Outline);
    }

    static void Apply(TMP_Text t, TMP_FontAsset font, float size, float spacing, Color c, bool upper)
    {
        t.font = font;
        t.fontSize = size;
        t.enableAutoSizing = false;
        t.characterSpacing = spacing;
        t.color = c;
        t.fontStyle = upper ? FontStyles.UpperCase : FontStyles.Normal;
    }

    static TextMeshProUGUI NewText(Transform parent, TMP_FontAsset font, float size, float spacing, TextAlignmentOptions align, bool upper = false)
    {
        var t = New<TextMeshProUGUI>("Text", parent);
        t.font = font;
        t.fontSize = size;
        t.characterSpacing = spacing;
        t.enableWordWrapping = false;
        t.raycastTarget = false;
        t.alignment = align;
        t.fontStyle = upper ? FontStyles.UpperCase : FontStyles.Normal;
        Clean(t, font == _font ? _dilate : 0);
        return t;
    }

    static T New<T>(string name, Transform parent) where T : Component
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (!go.GetComponent<RectTransform>()) go.AddComponent<RectTransform>();
        go.AddComponent<LayoutElement>().ignoreLayout = true;
        go.GetComponent<RectTransform>().sizeDelta = Vector2.zero;
        return typeof(T) == typeof(RectTransform) ? go.GetComponent<T>() : go.AddComponent<T>();
    }

    static void Stretch(RectTransform r, float l = 0, float b = 0, float rr = 0, float t = 0)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(l, b);
        r.offsetMax = new Vector2(-rr, -t);
    }

    static void Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = r.pivot = anchor;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    // ---------------------------------------------------------------- the backdrop

    // Black, warmed from the top right by a wide red glow and from below by a deeper one; the glows breathe and drift
    // slowly and lean away from the mouse. The left side stays darker under the rows; a vignette closes the edges.
    static void Backdrop(Transform root)
    {
        var bg = New<RawImage>("ModernBackdrop", root);
        bg.transform.SetAsFirstSibling();
        bg.texture = Texture2D.whiteTexture;
        bg.color = new Color(0.01f, 0.006f, 0.007f, 1);
        bg.raycastTarget = true;
        _bg = bg.rectTransform;
        Stretch(_bg);

        Blob(new Vector2(1.02f, 1.05f), 2.1f, new Color(0.62f, 0.05f, 0.05f, 0.85f), 0.05f, 0);
        Blob(new Vector2(0.72f, 0.55f), 1.1f, new Color(0.45f, 0.03f, 0.06f, 0.35f), 0.07f, 2);
        Blob(new Vector2(0.95f, -0.15f), 1.3f, new Color(0.5f, 0.08f, 0.03f, 0.45f), 0.06f, 4);
        Blob(new Vector2(0.15f, 1.1f), 1.0f, new Color(0.3f, 0.01f, 0.04f, 0.4f), 0.04f, 1);

        var shade = New<RawImage>("Shade", _bg);
        shade.texture = Shade();
        shade.raycastTarget = false;
        Stretch(shade.rectTransform);

        var v = New<RawImage>("Vignette", _bg);
        v.texture = Vignette();
        v.raycastTarget = false;
        Stretch(v.rectTransform);
    }

    static void Blob(Vector2 at, float size, Color c, float speed, float phase)
    {
        var b = New<RawImage>("Glow", _bg);
        b.texture = Radial();
        b.color = c;
        b.raycastTarget = false;
        var r = b.rectTransform;
        r.anchorMin = r.anchorMax = at;
        r.pivot = new Vector2(0.5f, 0.5f);
        Blobs.Add((b, at, size, c, speed, phase));
    }

    static Texture2D _radial, _vignette, _shade, _fade;

    static Texture2D Tex(string name, int w, int h, Func<int, int, Color32> px)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Modern" + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var cols = new Color32[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                cols[y * w + x] = px(x, y);
        t.SetPixels32(cols);
        t.Apply(false, true);
        return t;
    }

    static byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255), 0, 255);
    static float Dither => (UnityEngine.Random.value - 0.5f) / 255f;

    static Texture2D Radial() => _radial ? _radial : _radial = Tex("Radial", 256, 256, (x, y) =>
    {
        var d = new Vector2(x - 127.5f, y - 127.5f).magnitude / 128f;
        var a = Mathf.Exp(-d * d * 4.5f) * Mathf.Clamp01((1 - d) * 3);
        return new Color32(255, 255, 255, B(a + Dither));
    });

    static Texture2D Vignette() => _vignette ? _vignette : _vignette = Tex("Vignette", 128, 128, (x, y) =>
    {
        var p = new Vector2(x / 127.5f - 1, y / 127.5f - 1);
        var d = Mathf.Clamp01((p.magnitude - 0.6f) / 0.9f);
        return new Color32(0, 0, 0, B(d * d * 0.8f + Dither));
    });

    // Darker toward the left, where the rows are.
    static Texture2D Shade() => _shade ? _shade : _shade = Tex("Shade", 256, 1, (x, _) =>
    {
        var k = Mathf.Clamp01(1 - x / 255f / 0.65f);
        return new Color32(0, 0, 0, B(0.55f * k * k * (3 - 2 * k) + Dither));
    });

    // White fading out to the right, gone before the control column: the wash behind the row in hand.
    static Texture2D Fade() => _fade ? _fade : _fade = Tex("Fade", 256, 1, (x, _) =>
    {
        var k = Mathf.Clamp01(1 - x / 255f / 0.72f);
        return new Color32(255, 255, 255, B(0.95f * Mathf.Pow(k, 1.6f)));
    });

    // ---------------------------------------------------------------- heading, tabs, info, buttons

    static void Heading()
    {
        var title = NewText(_ui, _bold, 44, 1, TextAlignmentOptions.TopLeft, true);
        title.text = _mods ? "Mods" : "Settings";
        // Other screens than the options are named by the game's own title.
        if ((_custom || _saves || _host || _join) && _panel.transform.Find(_join ? "Layout/Dialog/TitlePanel" : "TitlePanel") is { } tp)
            for (var i = 0; i < tp.childCount; i++)
                if (tp.GetChild(i).gameObject.activeSelf && tp.GetChild(i).Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() is { } own && !string.IsNullOrWhiteSpace(own.text))
                {
                    title.text = own.text.Trim();
                    break;
                }
        title.color = Color.white;
        Place(title.rectTransform, new Vector2(0, 1), new Vector2(Left, -38), new Vector2(900, 50));
        // The multiplayer saves are the same list: the small line over the heading says which.
        if (_saves && _panel.name.Contains("Multi") && !title.text.Contains(" - "))
            title.text = "Multiplayer - " + title.text;
        // "Multiplayer - Host": the last part is the heading, the first a small line over it.
        var dash = title.text.LastIndexOf(" - ", StringComparison.Ordinal);
        if ((_host || _join || _saves) && dash > 0)
        {
            var over = NewText(_ui, _bold, 20, 2, TextAlignmentOptions.TopLeft, true);
            over.text = title.text.Substring(0, dash).Trim();
            over.color = new Color(Red.r, Red.g, Red.b, 1);
            Place(over.rectTransform, new Vector2(0, 1), new Vector2(Left + 2, -22), new Vector2(600, 24));
            title.text = title.text.Substring(dash + 3).Trim();
            title.rectTransform.anchoredPosition = new Vector2(Left, -48);
        }

        var strip = _panel.transform.Find("TitlePanel");
        var groups = _panel.transform.Find("GroupsPanel");
        if (!strip) return;
        var x = Left;
        // A single tab is no choice: none are shown (the custom game's settings).
        var shown = 0;
        for (var i = 0; i < strip.childCount; i++) if (strip.GetChild(i).gameObject.activeSelf) shown++;
        if (shown < 2) return;
        for (var i = 0; i < strip.childCount; i++)
        {
            var t = strip.GetChild(i);
            if (!t.gameObject.activeSelf || !t.name.EndsWith("Title") || t.GetComponent<Button>() is not { } button) continue;
            var label = t.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>()?.text ?? t.name.Replace("Title", "");
            var panel = groups ? groups.Find(t.name.Replace("Title", "Panel"))?.gameObject : null;
            var p = MakePlate(label, 22, () => panel && panel.activeSelf, () => button.onClick.Invoke());
            Place(p.Rt, new Vector2(0, 1), new Vector2(x, -100), new Vector2(p.Rt.sizeDelta.x, 40));
            x += p.Rt.sizeDelta.x + 6;
            Tabs.Add(p);
        }
    }

    static Plate MakePlate(string label, float size, Func<bool> active, Action go)
    {
        var bg = New<Image>("Tab", _ui);
        bg.sprite = Gfx.Rounded(3);
        bg.type = Image.Type.Sliced;
        var p = new Plate { Rt = bg.rectTransform, Bg = bg, Active = active, Go = go };
        p.T = NewText(p.Rt, _bold, size, 1, TextAlignmentOptions.Center, true);
        p.T.text = label;
        Stretch(p.T.rectTransform);
        p.Rt.sizeDelta = new Vector2(p.T.GetPreferredValues(label.ToUpperInvariant()).x + 36, 40);
        Paint(p);
        var b = bg.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener((UnityAction)(() => Core.Safe(go)));
        return p;
    }

    // What the row in hand does, on the right: its name, a rule and the game's description of it.
    static void Info()
    {
        _infoTitle = NewText(_ui, _bold, 34, 0.5f, TextAlignmentOptions.BottomLeft, true);
        var r = _infoTitle.rectTransform;
        r.anchorMin = new Vector2(0, 1);
        r.anchorMax = new Vector2(1, 1);
        r.pivot = new Vector2(0, 0);
        r.offsetMin = new Vector2(Left + ContentWidth + 160, -232);
        r.offsetMax = new Vector2(-80, -192);
        _infoRule = New<Image>("Rule", _ui);
        _infoRule.raycastTarget = false;
        var rr = _infoRule.rectTransform;
        rr.anchorMin = new Vector2(0, 1);
        rr.anchorMax = new Vector2(1, 1);
        rr.pivot = new Vector2(0, 1);
        rr.offsetMin = new Vector2(Left + ContentWidth + 160, -244);
        rr.offsetMax = new Vector2(-80, -242);
        _infoText = NewText(_ui, _font, 21, 0.3f, TextAlignmentOptions.TopLeft);
        _infoText.enableWordWrapping = true;
        _infoText.lineSpacing = 12;
        var tr = _infoText.rectTransform;
        tr.anchorMin = new Vector2(0, 1);
        tr.anchorMax = new Vector2(1, 1);
        tr.pivot = new Vector2(0, 1);
        tr.offsetMin = new Vector2(Left + ContentWidth + 160, -460);
        tr.offsetMax = new Vector2(-80, -262);
    }

    static void Bottom()
    {
        const string strip = "GameServerBottomStrip/OptionsPanel/";
        var names = _saves ? new[] { ("BackButton", "Back") } : _join
            ? new[] { (strip + "BackButton", "Back"), (strip + "DirectJoinButton", "Direct"), (strip + "RefreshButton", "Refresh") } : _host
            ? new[] { ("OptionsPanel/BackButton", "Back"), ("OptionsPanel/StartHostButton", "Start") } : _custom
            ? new[] { ("BottomMenuPanel/BackButton", "Back"), ("BottomMenuPanel/SinglePlayerStartButton", "Start"), ("BottomMenuPanel/MultiPlayerHostButton", "Host") }
            : new[] { ("Panel/RightAnchor/ApplyButton", "Apply"), ("Panel/RightAnchor/ApplyButton (1)", "Apply"), ("Panel/LeftAnchor/ResetButton", "Reset"), ("Panel/LeftAnchor/BackButton", "Back") };
        foreach (var (path, fallback) in names)
        {
            if (_panel.transform.Find(path) is not { } t || t.GetComponent<Button>() is not { } button) continue;
            var label = t.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>()?.text;
            var go = t.gameObject;
            var p = MakePlate(string.IsNullOrWhiteSpace(label) ? fallback : label, 21, () => go.activeInHierarchy, () => button.onClick.Invoke());
            Buttons.Add(p);
        }
    }

    // ---------------------------------------------------------------- rows

    // A key binding row: no dark box behind the keys, the keys at the right, the shouted name written normally.
    static void Binding(Row r, Transform keys)
    {
        Off(keys);
        Off(keys.Find("Panel"));
        Fit(keys);
        foreach (var b in keys.GetComponentsInChildren<Button>(true))
        {
            b.transition = Selectable.Transition.None;
            if (b.GetComponent<Image>() is { } img) img.color = new Color(1, 1, 1, 0);
            // The game's key button is taller than the row and hung from its top: centred on the row instead.
            Fit(b.transform);
        }
        if (keys.Find("Panel")?.GetComponent<HorizontalLayoutGroup>() is { } pl) pl.childAlignment = TextAnchor.MiddleRight;
        if (r.Label) Caps.Add(r.Label);
        if (keys.Find("Panel") is { } kp)
            foreach (var t in kp.GetComponentsInChildren<Transform>(true))
                if (t.name == "InputIcon") t.localScale = Vector3.one * 0.72f;
        r.Icon = r.Rt.GetComponent<Sons.Gui.Input.DynamicInputIcon>();
        if (!r.Icon) return;
        // Rows made from an already restyled template carry its (unwired) copies.
        foreach (var t in r.Rt.GetComponentsInChildren<Transform>(true))
            if (t.name is "Changed" or "ResetKey") UnityEngine.Object.Destroy(t.gameObject);

        // Both hang on the key's icon (scaled down with it), so they follow the key wherever the row is.
        var icon = keys.Find("Panel")?.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "InputIcon");
        if (!icon) return;
        const float scale = 0.72f;
        r.Ring = New<Image>("Changed", icon);
        r.Ring.sprite = Gfx.Rounded(6, 4);
        r.Ring.type = Image.Type.Sliced;
        r.Ring.color = Red;
        r.Ring.raycastTarget = false;
        Stretch(r.Ring.rectTransform, -5, -5, -5, -5);
        r.Ring.gameObject.SetActive(false);

        r.Undo = NewText(icon, _font, 17 / scale, 0.5f, TextAlignmentOptions.MidlineRight);
        r.Undo.name = "ResetKey";
        r.Undo.text = "Reset";
        r.Undo.raycastTarget = true;
        var ur = r.Undo.rectTransform;
        ur.anchorMin = ur.anchorMax = new Vector2(0, 0.5f);
        ur.pivot = new Vector2(1, 0.5f);
        ur.anchoredPosition = new Vector2(-16 / scale, 0);
        ur.sizeDelta = new Vector2(90 / scale, 40 / scale);
        var press = r.Undo.gameObject.AddComponent<Button>();
        press.transition = Selectable.Transition.None;
        press.navigation = new Navigation { mode = Navigation.Mode.None };
        var row = r;
        press.onClick.AddListener((UnityAction)(() => Core.Safe(() => Restore(row))));
        r.Undo.gameObject.SetActive(false);
        Look(r);
    }

    // Which bindings of which actions the row shows: the game's definition for its action names the actions (one per
    // input map) and, for a part of a composite (forward of the move axis), which part; the row's device picks the group.
    static List<(InputAction a, int i)> Slots(Row r)
    {
        if (r.Slots != null) return r.Slots;
        var list = new List<(InputAction, int)>();
        var bd = r.Icon._bindingData;
        var id = r.Icon._actionId;
        var asset = bd ? bd.CurrentInputActionAsset : null;
        if (!asset || string.IsNullOrEmpty(id)) return r.Slots = list;
        Sons.Gui.Input.InputBindingDefinition def = null;
        foreach (var d in bd.BindingDefinitions)
            if (d.MatchesAction(id)) { def = d; break; }
        if (def == null) return r.Slots = list;
        var group = r.Rt.name.Contains("Gamepad") ? Sons.Gui.Input.InputBindingData.GamepadOverrideGroup : Sons.Gui.Input.InputBindingData.KeyboardOverrideGroup;
        foreach (var path in def.GetActionPaths())
        {
            var a = asset.FindAction(path);
            if (a == null) continue;
            var bs = a.bindings;
            var part = -1;
            for (var q = 0; q < bs.Count; q++)
            {
                var b = bs[q];
                if (b.isComposite) { part = -1; continue; }
                if (string.IsNullOrEmpty(b.groups) || !b.groups.Contains(group)) continue;
                if (def.IsComposite != b.isPartOfComposite) continue;
                if (def.IsComposite && ++part != def.CompositeIndex) continue;
                list.Add((a, q));
                break;
            }
        }
        return r.Slots = list;
    }

    // A key counts as changed when the player's choice differs from the game's.
    static void Look(Row r)
    {
        if (!r.Icon || !r.Ring) return;
        var changed = false;
        foreach (var (a, i) in Slots(r))
        {
            var b = a.bindings[i];
            if (!string.IsNullOrEmpty(b.overridePath) && b.overridePath != b.path) changed = true;
        }
        if (r.Changed == changed && r.Ring.gameObject.activeSelf == changed) return;
        r.Changed = changed;
        r.Ring.gameObject.SetActive(changed);
        _moving = true;
    }

    // Back to the game's key for this row only, kept in the settings at once like the game's own rebinding.
    static void Restore(Row r)
    {
        foreach (var (a, i) in Slots(r)) InputActionRebindingExtensions.RemoveBindingOverride(a, i);
        Sons.Input.InputSystem.SaveInputBindingsSettings();
        var bd = r.Icon._bindingData;
        // The game keeps each action's key path aside for its icons; it reads them again from the bindings.
        bd.ForceRefreshAllControlPaths(bd.CurrentInputActionAsset);
        bd.RaiseOnActionBindingChanged(r.Icon._actionId);
        // The key cap is drawn once per key; it is drawn anew for the restored key.
        r.Icon.InvalidateInstancesAndRefresh();
        Look(r);
    }

    static void Fit(Transform t)
    {
        var le = t.GetComponent<LayoutElement>();
        if (!le) le = t.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = RowHeight;
        var rt = t.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, RowHeight);
    }

    // Over the bindings: Reset bindings on the left, the keyboard / gamepad switch as plates on the right.
    static void Headers(Transform h)
    {
        Off(h);
        Fit(h);
        if (h.GetComponent<LayoutElement>() is { } hl) hl.minHeight = hl.preferredHeight = RowHeight + 10;
        if (h.Find("InputSelectionPanel") is { } isp)
        {
            Off(isp);
            Fit(isp);
            Off(isp.Find("Panel"));
            if (isp.Find("Panel")?.GetComponent<HorizontalLayoutGroup>() is { } pl)
            {
                pl.childAlignment = TextAnchor.MiddleRight;
                pl.childForceExpandHeight = false;
                pl.childControlHeight = true;
            }
            foreach (var n in new[] { "MouseKeyboardHeader", "XboxGamepadHeader", "PsGamepadHeader" })
                if (isp.Find("Panel/" + n)?.GetComponent<Image>() is { } img)
                {
                    img.sprite = Gfx.Rounded(3);
                    img.type = Image.Type.Sliced;
                    img.color = new Color(1, 1, 1, 0.035f);
                    if (img.GetComponent<Button>() is { } b) b.transition = Selectable.Transition.None;
                    if (img.GetComponent<LayoutElement>() is { } le) le.minHeight = le.preferredHeight = 40;
                    var ir = img.rectTransform;
                    ir.sizeDelta = new Vector2(ir.sizeDelta.x, 40);
                }
        }
        if (h.GetComponentInChildren<Button>(true) is { } reset && reset.name == "ResetBindingsButton")
        {
            // Its own text is animated by the game; ours sits on the same button instead.
            var label = reset.transform.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>()?.text ?? "Reset bindings";
            var g = Need<CanvasGroup>(reset);
            g.alpha = 0;
            g.blocksRaycasts = false;
            var bg = New<Image>("ResetBindings", h);
            bg.sprite = Gfx.Rounded(3);
            bg.type = Image.Type.Sliced;
            var p = new Plate { Rt = bg.rectTransform, Bg = bg, Active = () => false, Go = null };
            var press = bg.gameObject.AddComponent<Button>();
            press.transition = Selectable.Transition.None;
            press.navigation = new Navigation { mode = Navigation.Mode.None };
            press.onClick.AddListener((UnityAction)(() => Core.Safe(() => reset.onClick.Invoke())));
            p.T = NewText(p.Rt, _bold, 20, 1, TextAlignmentOptions.Center, true);
            p.T.text = label;
            Stretch(p.T.rectTransform);
            Place(p.Rt, new Vector2(0, 0.5f), Vector2.zero, new Vector2(label.Length * 10.5f + 36, 40));
            p.Rt.pivot = new Vector2(0, 0.5f);
            p.Rt.anchoredPosition = new Vector2(6, 0);
            Paint(p);
            Loose.Add(p);
        }
        if (h.Find("LabelPanel") is { } lp && lp.GetComponent<HorizontalLayoutGroup>() is { } ll) ll.childAlignment = TextAnchor.MiddleLeft;
    }

    // The game writes the binding names in capitals; they read like the other rows instead.
    static readonly List<TMP_Text> Caps = new();
    static readonly List<Plate> Loose = new();

    // The game makes binding rows from a template when a list is shown (anew for the gamepad), after the screen was
    // built. Each new row is noted when it wakes (UiHooks) and restyled on the next frame, once the game has named it.
    static readonly HashSet<IntPtr> Known = new();
    static readonly List<Transform> Pending = new();

    public static void Spawned(Component c)
    {
        if (_ui && c) Pending.Add(c.transform);
    }

    static void Adopt()
    {
        foreach (var row in Pending)
        {
            if (!row || !row.name.EndsWith("OptionGui") || !Known.Add(row.Pointer)) continue;
            if (row.Find("InputSelectionPanel") is not { } keys || row.GetComponent<HorizontalLayoutGroup>() is not { } lg) continue;
            Row r;
            if (row.Find("Wash")?.GetComponent<RawImage>() is { } wash)
            {
                // Made from the template after it was restyled: it has the wash and rule already.
                r = new Row { Rt = row.GetComponent<RectTransform>(), Wash = wash, Label = row.Find("LabelPanel/Label")?.GetComponent<TextMeshProUGUI>() };
                if (r.Label) Type(r.Label, _font, 21, 0.3f, new Color(1, 1, 1, 0.88f), false, _dilate);
            }
            else r = Rowify(row, lg);
            Rows.Add(r);
            Binding(r, keys);
            if (r.Label) Sentence(r.Label);
            Look(r);
        }
        Pending.Clear();
        _hit = _moving = true;
    }

    static void Sentence(TMP_Text t)
    {
        if (!t) return;
        if ((t.fontStyle & FontStyles.UpperCase) != 0) t.fontStyle &= ~FontStyles.UpperCase;
        var s = t.text;
        if (string.IsNullOrEmpty(s) || s != s.ToUpperInvariant() || s == s.ToLowerInvariant()) return;
        var low = s.ToLowerInvariant();
        t.text = char.ToUpperInvariant(low[0]) + low.Substring(1);
    }

    static Row Rowify(Transform row, HorizontalLayoutGroup lg)
    {
        var r = new Row { Rt = row.GetComponent<RectTransform>() };
        // Taller rows; the label takes what the control column leaves.
        var le = Need<LayoutElement>(row);
        le.minHeight = le.preferredHeight = RowHeight;
        r.Rt.sizeDelta = new Vector2(r.Rt.sizeDelta.x, RowHeight);
        if (lg) lg.childForceExpandWidth = false;
        if (row.Find("LabelPanel") is { } lp)
        {
            var ll = Need<LayoutElement>(lp);
            ll.flexibleWidth = 1;
            ll.minWidth = 0;
            ll.preferredWidth = ContentWidth - Control - 40;
        }

        r.Wash = New<RawImage>("Wash", row);
        r.Wash.transform.SetAsFirstSibling();
        r.Wash.texture = Fade();
        r.Wash.raycastTarget = false;
        var w = r.Wash.rectTransform;
        w.anchorMin = Vector2.zero;
        w.anchorMax = new Vector2(0, 1);
        w.pivot = new Vector2(0, 0.5f);
        w.offsetMin = new Vector2(0, 2);
        w.offsetMax = new Vector2(0, -2);

        var rule = New<Image>("Rule", row);
        rule.raycastTarget = false;
        rule.color = new Color(1, 1, 1, 0.025f);
        var ru = rule.rectTransform;
        ru.anchorMin = Vector2.zero;
        ru.anchorMax = new Vector2(1, 0);
        ru.pivot = new Vector2(0.5f, 0);
        ru.sizeDelta = new Vector2(0, 2);

        r.Wash.color = Color.clear;
        r.Label = row.Find("LabelPanel/Label")?.GetComponent<TextMeshProUGUI>();
        if (r.Label)
        {
            Type(r.Label, _font, 21, 0.3f, new Color(1, 1, 1, 0.85f), false, _dilate);
            r.Label.rectTransform.anchoredPosition = new Vector2(18, r.Label.rectTransform.anchoredPosition.y);
        }
        return r;
    }

    static void Bare(Transform panel)
    {
        Off(panel);
        Off(panel.Find("DropdownBacking"));
        if (panel.Find("Label") is { } l)
        {
            if (l.GetComponent<CanvasGroup>() is { } cg) cg.alpha = 0;
            else Off(l);
        }
        Arrows(panel, false);
    }

    // The game's arrows: shown small at the right end, or hidden (still there for the gamepad).
    static void Arrows(Transform panel, bool show)
    {
        var x = -18f;
        foreach (var n in new[] { "RightButton", "LeftButton" })
        {
            if (panel.Find(n) is not { } b) continue;
            var br = b.GetComponent<RectTransform>();
            if (b.GetComponent<Image>() is { } hit) hit.raycastTarget = show;
            if (show) Place(br, new Vector2(1, 0.5f), new Vector2(x, 0), new Vector2(34, 34));
            br.pivot = new Vector2(0.5f, 0.5f);
            if (show) br.anchoredPosition = new Vector2(x - 17, 0);
            x -= 36;
            foreach (var g in b.GetComponentsInChildren<Image>(true))
            {
                if (g.transform == b) continue;
                g.enabled = show;
                var gr = g.rectTransform;
                gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.5f);
                gr.anchoredPosition = Vector2.zero;
                gr.sizeDelta = new Vector2(15, 15);
                g.color = new Color(1, 1, 1, 0.75f);
            }
        }
    }

    static Choice Base(Transform panel, TMP_Dropdown d)
    {
        Bare(panel);
        var c = new Choice
        {
            D = d,
            Left = panel.Find("LeftButton")?.GetComponent<Button>(),
            Right = panel.Find("RightButton")?.GetComponent<Button>(),
            At = d.value,
        };
        var area = New<Image>("Choice", panel);
        area.color = new Color(1, 1, 1, 0);
        c.Area = area.rectTransform;
        c.Area.anchorMin = new Vector2(0, 0.5f);
        c.Area.anchorMax = new Vector2(1, 0.5f);
        c.Area.pivot = new Vector2(0.5f, 0.5f);
        c.Area.sizeDelta = new Vector2(0, 36);
        c.Area.anchoredPosition = Vector2.zero;
        return c;
    }

    // A switch at the right end, its state written beside it.
    static Choice Switch(Transform panel, TMP_Dropdown d)
    {
        var c = Base(panel, d);
        c.Switch = true;
        c.Track = New<Image>("Track", c.Area);
        c.Track.sprite = Gfx.Rounded(12);
        c.Track.type = Image.Type.Sliced;
        c.Track.raycastTarget = false;
        Place(c.Track.rectTransform, new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(46, 24));
        var k = New<Image>("Knob", c.Track.rectTransform);
        k.sprite = Gfx.Circle;
        k.raycastTarget = false;
        c.Knob = k.rectTransform;
        c.KnobImage = k;
        c.Knob.anchorMin = c.Knob.anchorMax = new Vector2(0, 0.5f);
        c.Knob.pivot = new Vector2(0.5f, 0.5f);
        c.Knob.sizeDelta = new Vector2(18, 18);
        c.State = NewText(c.Area, _font, 19, 0.3f, TextAlignmentOptions.MidlineRight);
        Place(c.State.rectTransform, new Vector2(1, 0.5f), new Vector2(-72, 0), new Vector2(200, 30));
        var b = c.Area.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener((UnityAction)(() => Core.Safe(() => Pick(c, 1 - c.D.value))));
        return c;
    }

    // Each choice has to fit its plate, or the list is stepped through instead.
    static bool Fits(string[] o, int n)
    {
        var probe = NewText(_ui, _bold, 19, 0.5f, TextAlignmentOptions.Center, true);
        var w = (Control - 6 * (n - 1)) / n - 20;
        var ok = o.All(x => probe.GetPreferredValues(x).x <= w);
        UnityEngine.Object.Destroy(probe.gameObject);
        return ok;
    }

    // A row of plates, one per choice; the chosen one white, like the open tab.
    static Choice Segments(Transform panel, TMP_Dropdown d)
    {
        var c = Base(panel, d);
        var n = d.options.Count;
        var m = New<Image>("Mark", c.Area);
        m.sprite = Gfx.Rounded(3);
        m.type = Image.Type.Sliced;
        m.color = Color.white;
        m.raycastTarget = false;
        for (var i = 0; i < n; i++)
        {
            var seg = New<Image>("Segment", c.Area);
            seg.sprite = Gfx.Rounded(3);
            seg.type = Image.Type.Sliced;
            seg.color = new Color(1, 1, 1, 0.035f);
            var r = seg.rectTransform;
            r.anchorMin = new Vector2(i / (float)n, 0);
            r.anchorMax = new Vector2((i + 1) / (float)n, 1);
            r.offsetMin = new Vector2(i == 0 ? 0 : 3, 0);
            r.offsetMax = new Vector2(i == n - 1 ? 0 : -3, 0);
            var tx = NewText(r, _bold, 19, 0.5f, TextAlignmentOptions.Center, true);
            tx.text = d.options[i].text;
            Stretch(tx.rectTransform);
            c.Texts.Add(tx);
            c.Plates.Add(seg);
            var b = seg.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var at = i;
            b.onClick.AddListener((UnityAction)(() => Core.Safe(() => Pick(c, at))));
        }
        m.transform.SetAsLastSibling();
        foreach (var t in c.Texts) t.transform.parent.SetAsLastSibling();
        c.Mark = m.rectTransform;
        // Under every plate, so the chosen one's dark text shows on it.
        m.transform.SetAsFirstSibling();
        return c;
    }

    // Longer lists: the value, its place in the list and two small arrows, all at the right.
    static void Stepper(Transform panel, TMP_Dropdown d, bool count = true)
    {
        Off(panel);
        Off(panel.Find("DropdownBacking"));
        if (panel.Find("Label")?.GetComponent<TextMeshProUGUI>() is { } l)
        {
            Type(l, _font, 19, 0.3f, Color.white, false, _dilate);
            l.alignment = TextAlignmentOptions.MidlineRight;
            var r = l.rectTransform;
            r.anchorMin = new Vector2(0, 0);
            r.anchorMax = new Vector2(1, 1);
            r.offsetMin = Vector2.zero;
            r.offsetMax = new Vector2(-150, 0);
        }
        Arrows(panel, true);
        if (!count) return;
        var n = NewText(panel, _font, 17, 0.5f, TextAlignmentOptions.MidlineRight);
        n.color = new Color(1, 1, 1, 0.45f);
        Place(n.rectTransform, new Vector2(1, 0.5f), new Vector2(-88, 0), new Vector2(60, 30));
        Counters.Add((d, n));
    }

    // A thin track, red up to the value, a small white bar for the handle, and the value at the right.
    static void Slider(Transform panel)
    {
        Off(panel);
        Off(panel.Find("SliderBacking"));
        Arrows(panel, false);
        if (panel.Find("ReadoutLabel")?.GetComponent<TextMeshProUGUI>() is { } l)
        {
            Type(l, _font, 19, 0.3f, Color.white, false, _dilate);
            l.alignment = TextAlignmentOptions.MidlineRight;
            var r = l.rectTransform;
            r.anchorMin = new Vector2(1, 0);
            r.anchorMax = new Vector2(1, 1);
            r.pivot = new Vector2(1, 0.5f);
            r.anchoredPosition = new Vector2(-12, 0);
            r.sizeDelta = new Vector2(64, 0);
        }
        var s = panel.GetComponentInChildren<UnityEngine.UI.Slider>(true);
        if (!s) return;
        var sr = s.GetComponent<RectTransform>();
        sr.anchorMin = new Vector2(0, sr.anchorMin.y);
        sr.anchorMax = new Vector2(1, sr.anchorMax.y);
        sr.offsetMin = new Vector2(60, sr.offsetMin.y);
        sr.offsetMax = new Vector2(-100, sr.offsetMax.y);
        var h = sr.rect.height;
        if (h <= 0) h = 25;
        if (s.transform.Find("SliderBackground")?.GetComponent<Image>() is { } bg)
        {
            bg.sprite = null;
            bg.type = Image.Type.Simple;
            bg.color = new Color(1, 1, 1, 0.07f);
            var r = bg.rectTransform;
            r.anchorMin = new Vector2(0, 0.5f);
            r.anchorMax = new Vector2(1, 0.5f);
            r.sizeDelta = new Vector2(0, 6);
        }
        if (s.fillRect && s.fillRect.GetComponent<Image>() is { } fill)
        {
            fill.sprite = null;
            fill.type = Image.Type.Simple;
            fill.color = Red;
            s.fillRect.sizeDelta = new Vector2(0, 6 - h);
        }
        if (s.handleRect && s.handleRect.GetComponent<Image>() is { } bar)
        {
            bar.sprite = null;
            bar.type = Image.Type.Simple;
            bar.color = Color.white;
            s.handleRect.sizeDelta = new Vector2(4, 20 - h);
        }
    }

    // The game's glitchy scrollbar as a faint thin line.
    static void Scroll(Scrollbar sb)
    {
        if (sb.GetComponent<Image>() is { } track) track.color = new Color(1, 1, 1, 0.01f);
        if (sb.handleRect)
            foreach (var g in sb.handleRect.GetComponentsInChildren<Image>(true))
            {
                if (g.transform == sb.handleRect) continue;
                if (g.name == "HandleW")
                {
                    g.color = new Color(1, 1, 1, 0.12f);
                    g.sprite = Gfx.Rounded(2);
                    g.type = Image.Type.Sliced;
                    var h = g.rectTransform;
                    h.anchorMin = new Vector2(0.5f, 0);
                    h.anchorMax = new Vector2(0.5f, 1);
                    h.sizeDelta = new Vector2(3, 0);
                    h.anchoredPosition = Vector2.zero;
                }
                else g.enabled = false;
            }
    }

    // The game's own arrows step its list one at a time, so whatever it does when a value changes happens as usual.
    static void Pick(Choice c, int i) => Pick(c.D, c.Left, c.Right, i);

    static void Pick(TMP_Dropdown d, Button left, Button right, int i)
    {
        if (!d || i < 0 || i >= d.options.Count) return;
        for (var guard = 0; guard < 64 && d.value != i; guard++)
        {
            var b = i > d.value ? right : left;
            var before = d.value;
            if (b && b.interactable) b.onClick.Invoke();
            if (d.value == before) d.value = i;
        }
    }

    // ---------------------------------------------------------------- events

    // Hooked once the screen is built: whatever changes it is told, nothing is looked for.
    static void Wire(Transform groups)
    {
        _uiGroup = _ui.GetComponent<CanvasGroup>();
        if (!_uiGroup) _uiGroup = _ui.gameObject.AddComponent<CanvasGroup>();
        _uiGroup.alpha = 0;
        foreach (var sr in groups.GetComponentsInChildren<ScrollRect>(true))
            sr.onValueChanged.AddListener((UnityAction<Vector2>)(_ => _hit = true));
        var seen = new HashSet<IntPtr>();
        foreach (var r in Rows)
            if (r.D && seen.Add(r.D.Pointer))
            {
                var d = r.D;
                var language = r.Rt.name.Contains("Language");
                d.onValueChanged.AddListener((UnityAction<int>)(_ => Core.Safe(() =>
                {
                    Sync(d);
                    // The game puts its own fonts back on the texts it translates.
                    if (language) _restyleUntil = Time.unscaledTime + 2;
                })));
            }
        if (_panel.transform.Find("TooltipPanel")?.GetComponent<Sons.Gui.Options.OptionGuiTooltipController>() is { } tip && tip._localizedString)
            tip._localizedString.OnUpdateString.AddListener((UnityAction<string>)(_ => _tipDirty = true));
        Resync();
        Retab();
        Relayout();
        _restyleUntil = Time.unscaledTime + 0.5f;
        _tipDirty = _hit = _moving = true;
    }

    // A choice changed: its switch, plates, count and the value list follow.
    static void Sync(TMP_Dropdown d)
    {
        if (!d) return;
        var v = d.value;
        foreach (var c in Choices)
        {
            if (!c.D || c.D.Pointer != d.Pointer) continue;
            c.Value = v;
            if (c.State && v >= 0 && v < d.options.Count) c.State.text = Soft(d.options[v].text);
        }
        foreach (var (cd, t) in Counters)
            if (cd.Pointer == d.Pointer && t) t.text = $"{v + 1} / {d.options.Count}";
        if (_listed != null && _listed.D && _listed.D.Pointer == d.Pointer) _listValue = v;
        _moving = true;
    }

    // "OFF" as "Off": a word the game shouts reads like the rest.
    static string Soft(string s) =>
        string.IsNullOrEmpty(s) || s != s.ToUpperInvariant() || s == s.ToLowerInvariant() ? s
            : System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());

    static void Resync()
    {
        foreach (var c in Choices) if (c.D) Sync(c.D);
        foreach (var (d, _) in Counters) Sync(d);
    }

    // The open tab (UiHooks: the game switched it).
    public static void Retab()
    {
        if (!_ui) return;
        // (The game fills a tab's values in without telling the dropdowns' listeners: read again.)
        Resync();
        foreach (var t in Tabs) t.Target = t.Active();
        _restyleUntil = Mathf.Max(_restyleUntil, Time.unscaledTime + 0.5f);
        _hit = _moving = true;
    }

    // Reset / Back, and Apply when there is something to apply (UiHooks: the game showed or hid it), from the right.
    public static void Relayout()
    {
        if (!_ui) return;
        var x = -Left;
        for (var i = Buttons.Count - 1; i >= 0; i--)
        {
            var b = Buttons[i];
            var on = b.Active();
            if (b.Rt.gameObject.activeSelf != on) b.Rt.gameObject.SetActive(on);
            if (!on) continue;
            Place(b.Rt, new Vector2(1, 0), new Vector2(x, 44), b.Rt.sizeDelta);
            x -= b.Rt.sizeDelta.x + 8;
        }
        _hit = _moving = true;
    }

    // The game reset every option: values are read again.
    public static void WasReset()
    {
        if (!_ui) return;
        Resync();
        Rebound();
        Relayout();
    }

    // A key was bound, cleared or put back (UiHooks): the changed marks are worked out on the next frame.
    public static void Rebound()
    {
        if (_ui) _rebound = true;
    }

    public static void Tooltip()
    {
        if (_ui) _tipDirty = true;
    }

    // ---------------------------------------------------------------- per frame

    static CanvasGroup _uiGroup;
    static float _openK, _restyleUntil;
    static bool _hit, _moving, _rebound, _tipDirty, _byMouse;
    static Vector2 _mouseAt = new(-1, -1);
    static IntPtr _selected;
    static int _listValue = -1;

    // Eases v toward `to`; false once it is there (then nothing is written).
    static bool Ease(ref float v, float to, float rate, float dt)
    {
        if (Mathf.Abs(v - to) < 0.002f)
        {
            if (v == to) return false;
            v = to;
            return true;
        }
        v = Mathf.Lerp(v, to, 1 - Mathf.Exp(-dt * rate));
        return true;
    }

    static void Update()
    {
        var dt = Time.unscaledDeltaTime;
        var now = Time.unscaledTime;
        var mouse = Application.isFocused ? Mouse.current : null;
        var p = mouse != null ? mouse.position.ReadValue() : new Vector2(-1, -1);

        // Fading in once, then the backdrop's slow drift (on a canvas of its own, so nothing else is redrawn for it).
        if (_openK < 1)
        {
            _openK = Mathf.Min(1, (now - _openedAt) / 0.6f);
            if (_uiGroup) _uiGroup.alpha = Smooth(_openK);
            // (Once faded in: values the game set quietly after the screen was built.)
            if (_openK >= 1) Resync();
        }
        Drift(mouse, p, dt, now);

        if (Pending.Count > 0) Adopt();
        if (_rebound)
        {
            _rebound = false;
            foreach (var r in Rows) if (r.Icon) Look(r);
        }
        if (_restyleUntil > now) Restyle();
        if (_tipDirty) { _tipDirty = false; Describe(); }
        SavesRead();

        // What is under the mouse or holding the gamepad's selection, worked out only when one of them moved.
        var sel = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        var selPtr = sel ? sel.Pointer : IntPtr.Zero;
        if (mouse != null && mouse.scroll.ReadValue().y != 0) _hit = true;
        var moved = (p - _mouseAt).sqrMagnitude > 0.25f;
        if (_hit || selPtr != _selected || moved)
        {
            // The row in hand follows what was used last: the mouse, or the keys / gamepad moving the selection.
            if (moved && _mouseAt.x >= 0) _byMouse = true;
            else if (selPtr != _selected && !moved) _byMouse = false;
            _hit = false;
            _selected = selPtr;
            _mouseAt = p;
            Hit(mouse != null, p, sel);
            _moving = true;
        }
        if (_moving) _moving = Animate(dt);
    }

    static bool Over(RectTransform r, bool mouse, Vector2 p) => mouse && r && r.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(r, p, null);

    static void Hit(bool mouse, Vector2 p, GameObject sel)
    {
        foreach (var r in Rows)
        {
            r.Over = r.Rt && r.Rt.gameObject.activeInHierarchy && (_byMouse ? Over(r.Rt, mouse, p) : sel && sel.transform.IsChildOf(r.Rt));
            if (r.Over) _current = r;
        }
        if (_saves && _current != null && _current != _described) Describe(_current);
        if (_host && _current != null && _current != _described) HostDescribe(_current);
        // (The mod in hand stays lit: it is chosen by a click, so the mouse can go to its buttons.)
        if (_mods)
            foreach (var r in Rows)
                r.Over |= r == _described;
        foreach (var list in new[] { Tabs, Buttons, Loose })
            foreach (var t in list) t.Over = Over(t.Rt, mouse, p);
        foreach (var c in Choices)
        {
            c.Over = Over(c.Area, mouse, p);
            c.Under = -1;
            if (c.Over && !c.Switch)
                for (var i = 0; i < c.Texts.Count; i++)
                    if (i != c.Value && Over(c.Texts[i].rectTransform, true, p)) c.Under = i;
        }
        foreach (var it in Items) it.Over = Over(it.Rt, mouse, p);
        foreach (var r in Rows)
            if (r.Undo)
            {
                var on = r.Undo.gameObject.activeSelf && Over(r.Undo.rectTransform, mouse, p);
                var style = on ? FontStyles.Underline : FontStyles.Normal;
                if (r.Undo.fontStyle != style) r.Undo.fontStyle = style;
            }
        // The value list follows the row in hand.
        var row = !_join && _current != null && _current.D && _current.Rt && _current.Rt.gameObject.activeInHierarchy ? _current : null;
        if (row != _listed) List(row);
    }

    // One step of everything still on its way; true while anything is.
    static bool Animate(float dt)
    {
        var moving = false;
        foreach (var r in Rows)
        {
            if (!r.Rt) continue;
            var undo = r.Undo && r.Changed && r.Hover > 0.02f;
            if (r.Undo && r.Undo.gameObject.activeSelf != undo) r.Undo.gameObject.SetActive(undo);
            if (!Ease(ref r.Hover, r.Over ? 1 : 0, r.Over ? 16 : 9, dt)) continue;
            moving = true;
            var h = Smooth(r.Hover);
            r.Wash.rectTransform.sizeDelta = new Vector2(r.Rt.rect.width * (0.55f + 0.45f * h), r.Wash.rectTransform.sizeDelta.y);
            r.Wash.color = new Color(1, 1, 1, 0.1f * h);
            if (r.Undo && r.Undo.gameObject.activeSelf) r.Undo.color = new Color(1, 1, 1, (r.Undo.fontStyle == FontStyles.Underline ? 1 : 0.6f) * h);
            if (r.Label)
            {
                r.Label.color = new Color(1, 1, 1, 0.85f + 0.15f * h);
                r.Label.rectTransform.anchoredPosition = new Vector2(18 + 6 * h, r.Label.rectTransform.anchoredPosition.y);
            }
        }

        moving |= Plates(Tabs, true, dt);
        moving |= Plates(Buttons, false, dt);
        moving |= Plates(Loose, false, dt);

        foreach (var c in Choices)
        {
            if (!c.Area) continue;
            var a = Ease(ref c.At, c.Value, 16, dt);
            var b = Ease(ref c.Hover, c.Over ? 1 : 0, 12, dt);
            if (!a && !b && c.Under == c.LastUnder) continue;
            c.LastUnder = c.Under;
            moving |= a || b;
            if (c.Switch)
            {
                var k = Smooth(Mathf.Clamp01(c.At));
                c.Track.color = Color.Lerp(new Color(1, 1, 1, 0.07f + 0.04f * c.Hover), Red, k);
                c.Knob.anchoredPosition = new Vector2(12 + 22 * k, 0);
                c.KnobImage.color = new Color(1, 1, 1, 0.7f + 0.3f * k);
                c.State.color = new Color(1, 1, 1, 0.55f + 0.45f * k);
            }
            else
            {
                var n = c.Texts.Count;
                var w = c.Area.rect.width;
                var seg = (w - 6 * (n - 1)) / n;
                var mr = c.Mark;
                mr.anchorMin = mr.anchorMax = new Vector2(0, 0.5f);
                mr.pivot = new Vector2(0, 0.5f);
                mr.anchoredPosition = new Vector2(c.At * (seg + 6), 0);
                mr.sizeDelta = new Vector2(seg, c.Area.rect.height);
                for (var i = 0; i < n; i++)
                {
                    var k = 1 - Mathf.Clamp01(Mathf.Abs(c.At - i));
                    var under = i == c.Under;
                    c.Texts[i].color = Color.Lerp(new Color(1, 1, 1, under ? 1 : 0.7f), Ink, k);
                    c.Plates[i].color = new Color(1, 1, 1, under ? 0.08f : 0.035f);
                }
            }
        }

        moving |= Listing(dt);
        moving |= Fade(dt);
        return moving;
    }

    // The backdrop's glows drift and lean away from the mouse.
    static void Drift(Mouse mouse, Vector2 p, float dt, float now)
    {
        if (!_bg) return;
        var size = _bg.rect.size;
        var aim = mouse != null && Screen.width > 0 ? new Vector2(p.x / Screen.width * 2 - 1, p.y / Screen.height * 2 - 1) : Vector2.zero;
        _look = Vector2.Lerp(_look, aim, 1 - Mathf.Exp(-dt * 0.9f));
        var open = Smooth(_openK);
        for (var i = 0; i < Blobs.Count; i++)
        {
            var (img, _, s, c, speed, phase) = Blobs[i];
            if (!img) continue;
            var t = now * speed + phase;
            var r = img.rectTransform;
            var depth = 0.5f + i * 0.3f;
            r.anchoredPosition = new Vector2(Mathf.Sin(t) * 0.05f * size.x - _look.x * 16 * depth, Mathf.Cos(t * 0.8f) * 0.04f * size.y - _look.y * 10 * depth);
            var k = s * size.y * (1 + Mathf.Sin(t * 1.3f) * 0.05f);
            r.sizeDelta = new Vector2(k * 1.3f, k);
            if (open < 1 || img.color.a != c.a) img.color = new Color(c.r, c.g, c.b, c.a * open);
        }
    }

    // For a moment after the game switched tab or language: it puts its own fonts and capitals back on its texts.
    static void Restyle()
    {
        foreach (var (t, f, size, sp, c, up) in Styled)
            if (t && (!t.font || t.font.Pointer != f.Pointer) && t.gameObject.activeInHierarchy) { Apply(t, f, size, sp, c, up); Clean(t, f == _font ? _dilate : 0); }
        foreach (var t in Caps)
            if (t && t.gameObject.activeInHierarchy) Sentence(t);
    }

    // Under the description, every value the row in hand can take, the chosen one marked; any of them can be clicked.
    // The list stays with the last row touched, so the mouse can travel over to it.
    sealed class Item
    {
        public RectTransform Rt;
        public RawImage Wash;
        public Image Bar;
        public TextMeshProUGUI T;
        public float On, Hover;
        public int Index;
        public bool Over;
    }

    static Row _current, _listed;
    static RectTransform _list;
    static readonly List<Item> Items = new();
    static float _listAt;

    // A new row in hand: its values are written into the list (or the list empties).
    static void List(Row row)
    {
        if (!_list)
        {
            _list = New<RectTransform>("Values", _ui);
            _list.anchorMin = _list.anchorMax = _list.pivot = new Vector2(0, 1);
        }
        _listed = row;
        _listAt = 0;
        foreach (var it in Items) it.Rt.gameObject.SetActive(false);
        if (row == null) return;
        _listValue = row.D.value;
        Sync(row.D);
        for (var i = 0; i < row.D.options.Count; i++)
        {
            var it = i < Items.Count ? Items[i] : NewItem();
            it.Index = i;
            it.T.text = row.D.options[i].text;
            it.On = it.Hover = 0;
            it.Over = false;
            it.Rt.gameObject.SetActive(true);
        }
        _listLaid = false;
        _moving = true;
    }

    static bool _listLaid;
    static float _listStep, _listWidth;

    static bool Listing(float dt)
    {
        var row = _listed;
        if (row == null || !_infoText) return false;
        var n = row.D.options.Count;
        if (!_listLaid)
        {
            // Below the description, as many lines as fit above the buttons.
            _listLaid = true;
            var top = 262 + _infoText.preferredHeight + 30;
            _listStep = Mathf.Clamp((1080 - 130 - top) / Mathf.Max(1, n), 18, 34);
            _listWidth = _ui.rect.width - (Left + ContentWidth + 160) - 80;
            _list.anchoredPosition = new Vector2(Left + ContentWidth + 160, -top);
            _list.sizeDelta = new Vector2(_listWidth, _listStep * n);
            for (var i = 0; i < n && i < Items.Count; i++)
            {
                var it = Items[i];
                Place(it.Rt, new Vector2(0, 1), new Vector2(0, -i * _listStep), new Vector2(Mathf.Min(_listWidth, 420), _listStep));
                it.T.fontSize = Mathf.Min(20, _listStep * 0.62f);
            }
        }
        var moving = _listAt < 1;
        _listAt = Mathf.MoveTowards(_listAt, 1, dt * 4);
        for (var i = 0; i < n && i < Items.Count; i++)
        {
            var it = Items[i];
            var a = Ease(ref it.On, i == _listValue ? 1 : 0, 16, dt);
            var b = Ease(ref it.Hover, it.Over ? 1 : 0, 14, dt);
            var appearing = _listAt * 3 - i * 0.08f < 1.01f;
            if (!a && !b && !appearing && !moving) continue;
            moving |= a || b;
            var appear = Smooth(Mathf.Clamp01(_listAt * 3 - i * 0.08f));
            it.Rt.anchoredPosition = new Vector2(8 * (1 - appear), -i * _listStep);
            it.T.color = new Color(1, 1, 1, (0.42f + 0.3f * it.Hover + 0.58f * it.On) * appear);
            it.Bar.color = new Color(Red.r, Red.g, Red.b, it.On * appear);
            it.Wash.color = new Color(1, 1, 1, (0.07f * it.On + 0.04f * it.Hover) * appear);
        }
        return moving;
    }

    static Item NewItem()
    {
        var bg = New<Image>("Value", _list);
        bg.color = new Color(1, 1, 1, 0);
        var it = new Item { Rt = bg.rectTransform };
        it.Wash = New<RawImage>("Wash", it.Rt);
        it.Wash.texture = Fade();
        it.Wash.raycastTarget = false;
        Stretch(it.Wash.rectTransform, 0, 1, 0, 1);
        it.Bar = New<Image>("Bar", it.Rt);
        it.Bar.raycastTarget = false;
        var br = it.Bar.rectTransform;
        br.anchorMin = Vector2.zero;
        br.anchorMax = new Vector2(0, 1);
        br.pivot = new Vector2(0, 0.5f);
        br.offsetMin = new Vector2(0, 4);
        br.offsetMax = new Vector2(3, -4);
        it.T = NewText(it.Rt, _font, 20, 0.3f, TextAlignmentOptions.MidlineLeft);
        Stretch(it.T.rectTransform, 16, 0, 0, 0);
        var b = bg.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener((UnityAction)(() => Core.Safe(() =>
        {
            if (_listed != null) Pick(_listed.D, _listed.L, _listed.R, it.Index);
        })));
        Items.Add(it);
        return it;
    }

    static bool Plates(List<Plate> list, bool tabs, float dt)
    {
        var moving = false;
        foreach (var t in list)
        {
            if (!t.Rt) continue;
            var a = Ease(ref t.On, (tabs ? t.Target : t.Over) ? 1 : 0, 14, dt);
            var b = Ease(ref t.Hover, t.Over ? 1 : 0, 14, dt);
            if (!a && !b) continue;
            moving = true;
            Paint(t);
        }
        return moving;
    }

    static void Paint(Plate t)
    {
        t.Bg.color = Color.Lerp(new Color(1, 1, 1, 0.03f + 0.06f * t.Hover), Color.white, t.On);
        t.T.color = Color.Lerp(new Color(1, 1, 1, 0.72f + 0.28f * t.Hover), Ink, t.On);
    }

    // The game writes "<color=yellow>Name</color> - what it does" for the row in hand: name and text go right.
    static void Describe()
    {
        if (!_infoTitle) return;
        var raw = _tip ? _tip.text : null;
        if (raw != _tipSeen)
        {
            _tipSeen = raw;
            var m = System.Text.RegularExpressions.Regex.Match(raw ?? "", @"^\s*<color=[^>]*>(.*?)</color>\s*-\s*(.*)$", System.Text.RegularExpressions.RegexOptions.Singleline);
            if (m.Success)
            {
                _infoTitle.text = m.Groups[1].Value;
                _infoText.text = m.Groups[2].Value.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(raw))
            {
                _infoTitle.text = "";
                _infoText.text = System.Text.RegularExpressions.Regex.Replace(raw, "<[^>]*>", "");
            }
            _infoAt = 0;
        }
        _listLaid = false;
        _moving = true;
    }

    static bool Fade(float dt)
    {
        if (!_infoTitle) return false;
        var show = !string.IsNullOrEmpty(_infoText.text);
        var to = show ? 1 : 0;
        if (_infoAt == to && _infoShown == to) return false;
        _infoAt = Mathf.MoveTowards(_infoAt, to, dt * 4);
        _infoShown = _infoAt;
        var k = Smooth(_infoAt);
        _infoTitle.color = new Color(1, 1, 1, k);
        _infoText.color = new Color(1, 1, 1, 0.8f * k);
        _infoRule.color = new Color(1, 1, 1, 0.25f * k);
        if (_card) _card.alpha = k;
        if (_shot && _shot.texture) _shot.color = new Color(1, 1, 1, k);
        return _infoAt != to;
    }

    static float _infoShown = -1;

    static float Smooth(float k) => k * k * (3 - 2 * k);
}
