using System.Reflection;
using SonsSdk;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Minimap;

// RedLoader's list of installed mods, drawn like the other title screens: the mods down the left as plain rows (a
// letter, the name, version and author, the first words of what it does), and the one in hand on the right with all
// that is known of it: what it does, when it was installed, its size, where it runs, how many settings it has, what it
// needs, and its settings, page and folder as buttons. RedLoader's own panel stays, unseen, and still closes it.
public static partial class Options
{
    const string ModList = "ModListPanel";
    static bool _mods;
    static TextMeshProUGUI _modDesc, _modNeeds, _modNeedsHead, _setHead;
    static RectTransform _setView;
    const float SetScale = 0.8f;
    static readonly Dictionary<Row, ModEntry> ModOf = new();
    static readonly List<Plate> ModButtons = new();

    sealed class ModEntry
    {
        public string Id, Name, Version, Author, Description, Platform, Url, Failed;
        public string[] Needs;
        public long Size = -1;
        public DateTime Updated;
        public int Settings = -1;
        public bool HasSettings;
        public Dictionary<string, Action<SUI.SBgButtonOptions>> Actions;
    }

    // RedLoader showed or hid a panel (UiHooks): its mod list is drawn anew the first time it shows.
    public static void ModsToggled()
    {
        if (TheForest.Utils.LocalPlayer.IsInWorld) return;
        var p = SUI.SUI.GetPanel(ModList)?.Root;
        if (!p || !p.activeSelf)
        {
            // (The list closed with a mod's settings in its card: they are closed and saved, and go home.)
            if (SettingsHome.Moved) SonsGameManager.ModSettingsUi.Close();
            return;
        }
        if (_panel && _panel.Pointer == p.Pointer || Switch(p))
        {
            Reopen();
            Remod();
            return;
        }
        // (Drawn before but its state lost: drawn again.)
        if (p.transform.Find("ModernScreen") is { } old)
        {
            // (RedLoader's settings rows may be in its card: they go home first.)
            SettingsHome.Back();
            if (SUI.SUI.GetPanel("ModSettingsPanel")?.Root is { } home)
                foreach (var sr in old.GetComponentsInChildren<ScrollRect>(true))
                    if (sr.name.StartsWith("SUI_ScrollContainer")) sr.transform.SetParent(home.transform, false);
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        _panel = p;
        _custom = _saves = _host = _join = false;
        _mods = true;
        try { Build(); }
        catch (Exception e) { RedLoader.RLog.Error("[Minimap] " + e); }
    }

    static void ForgetMods()
    {
        ModOf.Clear();
        ModButtons.Clear();
        _modDesc = _modNeeds = _modNeedsHead = _setHead = null;
        _setView = null;
    }

    static void BuildMods()
    {
        var root = _panel.transform;
        // RedLoader's blurred backing and its card stay, unseen (Escape still closes the panel through it).
        if (root.GetComponent<Image>() is { } blur) blur.enabled = false;
        for (var i = 0; i < root.childCount; i++)
            if (root.GetChild(i).name != "ModernScreen") root.GetChild(i).gameObject.SetActive(false);

        var holder = New<RectTransform>("ModernScreen", root);
        Cover(holder);
        Backdrop(holder);
        _ui = New<RectTransform>("ModernOptions", holder);
        Stretch(_ui);
        Heading();
        Info();
        Buttons.Add(MakePlate("Back", 21, () => true, () =>
        {
            SonsGameManager.ModSettingsUi.Close();
            SUI.SUI.TogglePanel(ModList, false);
        }));

        var entries = Entries();
        var count = NewText(_ui, _font, 18, 0.3f, TextAlignmentOptions.TopLeft);
        count.color = new Color(1, 1, 1, 0.55f);
        var loaded = entries.Count(e => e.Failed == null);
        var failed = entries.Count - loaded;
        count.text = $"{loaded} {(loaded == 1 ? "mod" : "mods")} loaded" + (failed > 0 ? $"   ·   {failed} could not load" : "") +
                     $"   ·   RedLoader {RedLoader.Utils.LoaderEnvironment.RedloaderVersionString}";
        Place(count.rectTransform, new Vector2(0, 1), new Vector2(Left, -100), new Vector2(ContentWidth, 30));

        // The list: a scrolling column on the left, under the heading.
        var view = New<RectTransform>("ModList", holder);
        view.anchorMin = Vector2.zero;
        view.anchorMax = new Vector2(0, 1);
        view.pivot = new Vector2(0, 0.5f);
        view.offsetMin = new Vector2(Left - 20, 110);
        view.offsetMax = new Vector2(Left - 20 + ContentWidth, -150);
        view.gameObject.AddComponent<RectMask2D>();
        var catcher = view.gameObject.AddComponent<Image>();
        catcher.color = Color.clear;
        var content = New<RectTransform>("Content", view);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.childControlHeight = vl.childControlWidth = true;
        vl.childForceExpandHeight = false;
        vl.childForceExpandWidth = true;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = view.gameObject.AddComponent<ScrollRect>();
        sr.content = content;
        sr.viewport = view;
        sr.horizontal = false;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 40;

        foreach (var m in entries) ModRow(content, m);
        ModCard();
        Wire(holder);
        if (Rows.Count > 0) Describe(Rows[0]);
    }

    // What RedLoader knows of each mod, and what its files say.
    static List<ModEntry> Entries()
    {
        var list = new List<ModEntry>();
        var mods = RedLoader.Utils.LoaderEnvironment.ModsDirectory;
        foreach (var mod in SonsMod.RegisteredMods)
        {
            var man = mod.Manifest;
            var e = new ModEntry
            {
                Id = mod.ID,
                Name = string.IsNullOrEmpty(man?.Name) ? mod.ID : man.Name,
                Version = man?.Version,
                Author = man?.Author,
                Description = man?.Description,
                Platform = man?.Platform,
                Url = man?.Url,
                Needs = man?.Dependencies,
                HasSettings = SUI.SettingsRegistry.HasSettings(mod.ID),
            };
            if (SUI.SettingsRegistry.TryGetEntry(mod.ID, out var s)) e.Settings = s.ConfigEntries?.Count ?? 0;
            try { e.Actions = (Dictionary<string, Action<SUI.SBgButtonOptions>>)typeof(SonsMod).GetMethod("GetModPanelActions", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(mod, null); }
            catch { }
            // Its dll and its folder of files.
            var dll = mod.ModAssembly != null && !string.IsNullOrEmpty(mod.ModAssembly.Location) ? mod.ModAssembly.Location : Path.Combine(mods, mod.ID + ".dll");
            if (File.Exists(dll))
            {
                var f = new FileInfo(dll);
                e.Size = f.Length;
                e.Updated = f.LastWriteTime;
                var dir = Path.Combine(Path.GetDirectoryName(dll)!, Path.GetFileNameWithoutExtension(dll));
                if (Directory.Exists(dir))
                    try { e.Size += new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(x => x.Length); }
                    catch { }
            }
            list.Add(e);
        }
        // Mods RedLoader found but could not load, with why.
        if (typeof(SonsMod).GetField("ModReports", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) is System.Collections.IEnumerable reports)
            foreach (var r in reports)
            {
                var t = r.GetType();
                var id = t.GetField("ModId")?.GetValue(r) as string;
                list.Add(new ModEntry { Id = id, Name = id, Failed = t.GetField("Message")?.GetValue(r) as string ?? "Could not load" });
            }
        return list.OrderBy(e => e.Failed != null).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static TextMeshProUGUI RowText(Transform row, float size, float alpha, float x, float y, float h)
    {
        var t = NewText(row, _font, size, 0.3f, TextAlignmentOptions.MidlineLeft);
        t.color = new Color(1, 1, 1, alpha);
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        var r = t.rectTransform;
        r.anchorMin = new Vector2(0, 1);
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0, 1);
        r.offsetMin = new Vector2(x, -y - h);
        r.offsetMax = new Vector2(-40, -y);
        return t;
    }

    static void ModRow(Transform content, ModEntry m)
    {
        var rt = New<RectTransform>("Mod", content);
        var le = rt.GetComponent<LayoutElement>();
        le.ignoreLayout = false;
        le.minHeight = le.preferredHeight = 104;
        var hit = rt.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        var r = new Row { Rt = rt };

        r.Wash = New<RawImage>("Wash", rt);
        r.Wash.texture = Fade();
        r.Wash.raycastTarget = false;
        r.Wash.color = Color.clear;
        var w = r.Wash.rectTransform;
        w.anchorMin = Vector2.zero;
        w.anchorMax = new Vector2(0, 1);
        w.pivot = new Vector2(0, 0.5f);
        w.offsetMin = new Vector2(0, 4);
        w.offsetMax = new Vector2(0, -4);
        var rule = New<Image>("Rule", rt);
        rule.raycastTarget = false;
        rule.color = new Color(1, 1, 1, 0.025f);
        var ru = rule.rectTransform;
        ru.anchorMin = Vector2.zero;
        ru.anchorMax = new Vector2(1, 0);
        ru.pivot = new Vector2(0.5f, 0);
        ru.sizeDelta = new Vector2(0, 2);

        // Its first letter on a dark tile, where the saves have their picture (red when it could not load).
        var tile = New<Image>("Tile", rt);
        tile.sprite = Gfx.Rounded(6);
        tile.type = Image.Type.Sliced;
        tile.raycastTarget = false;
        tile.color = m.Failed != null ? new Color(Red.r, Red.g, Red.b, 0.35f) : new Color(1, 1, 1, 0.06f);
        Place(tile.rectTransform, new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(76, 76));
        var letter = NewText(tile.rectTransform, _bold, 38, 0, TextAlignmentOptions.Center, true);
        letter.text = string.IsNullOrEmpty(m.Name) ? "?" : m.Name.Substring(0, 1);
        letter.color = new Color(1, 1, 1, 0.85f);
        Stretch(letter.rectTransform);

        RowText(rt, 23, 1, 124, 10, 34).text = m.Name;
        RowText(rt, 16, 0.6f, 124, 44, 24).text = m.Failed != null ? "Could not load" : Byline(m);
        RowText(rt, 15, 0.42f, 124, 68, 24).text = m.Failed ?? First(m.Description);

        var b = rt.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener((UnityAction)(() => Core.Safe(() => Describe(r))));
        ModOf[r] = m;
        Rows.Add(r);
    }

    static string Byline(ModEntry m)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(m.Version)) parts.Add("Version " + m.Version);
        if (!string.IsNullOrEmpty(m.Author)) parts.Add("by " + m.Author);
        return string.Join("   ·   ", parts);
    }

    // The first sentence of a description.
    static string First(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", "").Replace('\n', ' ').Trim();
        var dot = s.IndexOf(". ", StringComparison.Ordinal);
        return dot > 0 ? s.Substring(0, dot + 1) : s;
    }

    static void ModCard()
    {
        Place(_infoTitle.rectTransform, new Vector2(0, 1), new Vector2(CardX, -118), new Vector2(CardWidth, 56));
        _infoTitle.alignment = TextAlignmentOptions.BottomLeft;
        _infoTitle.fontSize = 44;
        Place(_infoText.rectTransform, new Vector2(0, 1), new Vector2(CardX, -178), new Vector2(CardWidth, 28));
        _infoText.enableWordWrapping = false;
        _infoText.fontSize = 19;
        Place(_infoRule.rectTransform, new Vector2(0, 1), new Vector2(CardX, -220), new Vector2(CardWidth, 2));

        var holder = New<RectTransform>("Card", _ui);
        Place(holder, new Vector2(0, 1), new Vector2(CardX, -246), new Vector2(CardWidth, 740));
        _card = holder.gameObject.AddComponent<CanvasGroup>();
        _card.alpha = 0;

        // Four figures across.
        var col = CardWidth / 4;
        string[] heads = { "Updated", "Size", "Runs on", "Settings" };
        for (var k = 0; k < 4; k++)
        {
            CardText("Head", 13, 0.45f, k * col, 0, col - 12, 18, TextAlignmentOptions.MidlineLeft, true).text = heads[k];
            _stats.Add(CardText("Figure", 26, 1, k * col, -20, col - 12, 36, TextAlignmentOptions.MidlineLeft));
        }

        // What it does, then what it needs (placed under it once its length is known, see DescribeMod).
        CardText("Head", 13, 0.45f, 0, -84, 300, 18, TextAlignmentOptions.MidlineLeft, true).text = "About";
        _modDesc = CardText("About", 20, 0.85f, 0, -106, CardWidth, 200, TextAlignmentOptions.TopLeft);
        _modDesc.enableWordWrapping = true;
        _modDesc.overflowMode = TextOverflowModes.Ellipsis;
        _modDesc.lineSpacing = 10;
        _modNeedsHead = CardText("Head", 13, 0.45f, 0, -250, 300, 18, TextAlignmentOptions.MidlineLeft, true);
        _modNeedsHead.text = "Needs";
        _modNeeds = CardText("Needs", 19, 0.85f, 0, -270, CardWidth, 28, TextAlignmentOptions.MidlineLeft);

        // The mod's own settings, under its buttons (RedLoader's rows, moved in here while it is in hand).
        _setHead = CardText("Head", 13, 0.45f, 0, 0, 300, 18, TextAlignmentOptions.MidlineLeft, true);
        _setHead.text = "Settings";
        _setView = New<RectTransform>("Settings", holder);
        _setView.gameObject.AddComponent<RectMask2D>();
    }

    // The mod in hand, on the right, and its buttons under it.
    static void DescribeMod(Row r)
    {
        _described = r;
        if (r == null || !_card || !ModOf.TryGetValue(r, out var m)) return;
        _infoTitle.text = m.Name;
        _infoText.text = m.Failed != null ? "Could not load" : Byline(m) is { Length: > 0 } by ? by : "Mod";
        _modDesc.text = m.Failed ?? (string.IsNullOrWhiteSpace(m.Description) ? "No description." : m.Description.Trim());
        _modDesc.color = m.Failed != null ? new Color(1, 0.55f, 0.5f, 0.9f) : new Color(1, 1, 1, 0.85f);
        _stats[0].text = m.Updated != default ? Ago(m.Updated.ToUniversalTime()) : "–";
        _stats[1].text = m.Size < 0 ? "–" : m.Size < 1 << 20 ? $"{Math.Max(1, m.Size >> 10)} KB" : $"{m.Size / (float)(1 << 20):0.#} MB";
        _stats[2].text = m.Platform switch { null => "–", "Server" => "Server", "Universal" => "Game & DS", _ => "Game" };
        _stats[3].text = m.Settings > 0 ? m.Settings.ToString() : m.HasSettings ? "Yes" : "None";
        _modNeeds.text = m.Needs is { Length: > 0 } ? string.Join(", ", m.Needs) : "Nothing else";
        // (What it needs, and its buttons, follow under however long the description is.)
        var y = -106 - Mathf.Min(200, _modDesc.GetPreferredValues(_modDesc.text, CardWidth, 0).y) - 30;
        _modNeedsHead.rectTransform.anchoredPosition = new Vector2(0, y);
        _modNeeds.rectTransform.anchoredPosition = new Vector2(0, y - 20);

        // Its buttons: its own actions, its page and its folder; then its settings.
        if (SettingsHome.Moved) SonsGameManager.ModSettingsUi.Close();
        foreach (var p in ModButtons)
        {
            Loose.Remove(p);
            if (p.Rt) UnityEngine.Object.Destroy(p.Rt.gameObject);
        }
        ModButtons.Clear();
        var acts = new List<(string, Action)>();
        if (m.Actions != null)
            foreach (var (name, act) in m.Actions)
                acts.Add((name, () => act(null)));
        if (!string.IsNullOrEmpty(m.Url)) acts.Add(("Website", () => Open(m.Url)));
        var dir = Path.Combine(RedLoader.Utils.LoaderEnvironment.ModsDirectory, m.Id ?? "");
        if (m.Id != null && Directory.Exists(dir)) acts.Add(("Folder", () => Open(dir)));
        var x = 0f;
        foreach (var (name, act) in acts)
        {
            var p = MakePlate(name, 20, () => false, act);
            p.Rt.SetParent(_card.transform, false);
            Place(p.Rt, new Vector2(0, 1), new Vector2(x, y - 82), p.Rt.sizeDelta);
            x += p.Rt.sizeDelta.x + 8;
            ModButtons.Add(p);
            Loose.Add(p);
        }
        // (Its settings fill the card down to the Back button.)
        var top = acts.Count > 0 ? y - 82 - 40 - 28 : y - 82 + 12;
        var on = m.HasSettings && m.Failed == null;
        _setHead.gameObject.SetActive(on);
        _setView.gameObject.SetActive(on);
        if (on)
        {
            _setHead.rectTransform.anchoredPosition = new Vector2(0, top);
            Place(_setView, new Vector2(0, 1), new Vector2(0, top - 24), new Vector2(CardWidth, 724 + top - 24));
            SonsGameManager.ModSettingsUi.Open(m.Id);
        }
        _infoAt = 0;
        _hit = _moving = true;
    }

    static void Open(string what) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = what, UseShellExecute = true });

    // Opened again: whether each mod has settings may have changed.
    static void Remod()
    {
        foreach (var m in ModOf.Values)
            if (m.Failed == null && m.Id != null)
                m.HasSettings = SUI.SettingsRegistry.HasSettings(m.Id);
        if (_described != null) DescribeMod(_described);
    }

    // ---------------------------------------------------------------- a mod's settings

    // RedLoader opened a mod's settings (UiHooks): drawn like the options, over the mod list's backdrop on the title
    // screen. Its rows are RedLoader's, restyled where they are; nothing of how they work changes.
    public static void ModSettingsOpened(string id)
    {
        var panel = SUI.SUI.GetPanel("ModSettingsPanel")?.Root;
        if (!panel) return;
        var title = !TheForest.Utils.LocalPlayer.IsInWorld;
        var inline = title && _mods && _setView && _setView.gameObject.activeInHierarchy;
        var reg = _regular ? _regular : GameResources.GetFont("Montserrat-Regular SDF") ?? GameResources.GetFont("Montserrat-Medium SDF") ?? TMP_Settings.defaultFontAsset;
        var bold = Find("RobotoCondensed-Bold SDF") ?? reg;
        void Text(TMP_Text t, TMP_FontAsset f, float size, float spacing, Color c, bool upper)
        {
            Apply(t, f, size, spacing, c, upper);
            Clean(t, f == bold ? 0 : -0.1f);
        }

        var mod = SonsMod.RegisteredMods.FirstOrDefault(m => m.ID == id);
        var name = string.IsNullOrEmpty(mod?.Manifest?.Name) ? id : mod.Manifest.Name;
        var scroll = panel.GetComponentInChildren<ScrollRect>(true);
        if (inline && !scroll) return;
        if (inline)
        {
            // Into the mod list's card, a little smaller (RedLoader's rows are laid out for a wide screen).
            var sr = scroll.GetComponent<RectTransform>();
            SettingsHome.Keep(sr);
            sr.SetParent(_setView, false);
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0, 1);
            sr.anchoredPosition = Vector2.zero;
            sr.sizeDelta = _setView.rect.size / SetScale;
            sr.localScale = Vector3.one * SetScale;
            StyleRows(scroll, reg, bold, Text, name);
            panel.SetActive(false);
            return;
        }

        // The whole screen; see-through on the title screen (the mod list's backdrop shows), dark in the world.
        var root = panel.GetComponent<RectTransform>();
        Stretch(root);
        if (panel.GetComponent<Image>() is { } bg)
        {
            bg.sprite = null;
            bg.material = null;
            bg.color = title ? new Color(0, 0, 0, 0.01f) : new Color(0.03f, 0.02f, 0.02f, 0.96f);
        }
        Hush(true);

        // The mod's name as the heading.
        var head = panel.transform.Find("ModernHeading")?.GetComponent<TextMeshProUGUI>();
        if (!head)
        {
            head = New<TextMeshProUGUI>("ModernHeading", panel.transform);
            head.raycastTarget = false;
            Text(head, bold, 44, 1, Color.white, true);
            head.alignment = TextAlignmentOptions.TopLeft;
            Place(head.rectTransform, new Vector2(0, 1), new Vector2(Left, -38), new Vector2(1400, 50));
            var sub = New<TextMeshProUGUI>("ModernSub", panel.transform);
            sub.raycastTarget = false;
            Text(sub, reg, 18, 0.3f, new Color(1, 1, 1, 0.55f), false);
            sub.alignment = TextAlignmentOptions.TopLeft;
            sub.text = "Settings   ·   kept when you go back";
            Place(sub.rectTransform, new Vector2(0, 1), new Vector2(Left, -100), new Vector2(1400, 30));
        }
        head.text = name;

        // The rows on the left, as on the other screens.
        if (scroll)
        {
            var sr = scroll.GetComponent<RectTransform>();
            sr.anchorMin = Vector2.zero;
            sr.anchorMax = new Vector2(0, 1);
            sr.pivot = new Vector2(0, 0.5f);
            sr.offsetMin = new Vector2(Left - 20, 110);
            sr.offsetMax = new Vector2(Left - 20 + ContentWidth, -150);
            StyleRows(scroll, reg, bold, Text, name);
        }

        // Back and Revert as the other screens' plates, at the bottom right.
        var buttons = new List<Transform>();
        for (var i = 0; i < panel.transform.childCount; i++)
            if (panel.transform.GetChild(i).name == "BgButton(Clone)") buttons.Add(panel.transform.GetChild(i));
        var x = -Left;
        string[] labels = { "Back", "Reset all" };
        for (var i = 0; i < buttons.Count && i < 2; i++)
        {
            var b = buttons[i];
            var t = b.GetComponentInChildren<TMP_Text>(true);
            if (t)
            {
                t.text = labels[i];
                Text(t, bold, 21, 1, new Color(1, 1, 1, 0.85f), true);
                t.alignment = TextAlignmentOptions.Center;
            }
            if (b.GetComponent<Image>() is { } img)
            {
                img.sprite = Gfx.Rounded(3);
                img.type = Image.Type.Sliced;
                img.material = null;
                img.color = new Color(1, 1, 1, 0.07f);
            }
            var w = (t ? t.GetPreferredValues(labels[i].ToUpperInvariant()).x : 80) + 36;
            Place(b.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(x, 44), new Vector2(w, 40));
            x -= w + 8;
        }
    }

    // RedLoader's rows made of the options' own parts: the same labels, switches, sliders, headings and Reset links.
    static void StyleRows(ScrollRect scroll, TMP_FontAsset reg, TMP_FontAsset bold, Action<TMP_Text, TMP_FontAsset, float, float, Color, bool> Text, string modName)
    {
        if (!_font) _font = reg;
        foreach (var sb in scroll.GetComponentsInChildren<Scrollbar>(true)) ModScroll(sb);
        var content = scroll.content ? scroll.content.transform : scroll.transform;
        var name = Bare(modName);

        // Section headings as the options' block headings: no line, no icon glyphs, no colour tags; the one that only
        // repeats the mod's name (written above already) left out.
        foreach (var t in content.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "Divider(Clone)") continue;
            var label = t.GetComponentInChildren<TMP_Text>(true);
            var text = Bare(label ? label.text : "");
            if (text.Length == 0 || string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
            {
                t.gameObject.SetActive(false);
                continue;
            }
            if (label)
            {
                label.text = text;
                Text(label, bold, 30, 0.5f, Color.white, true);
            }
            foreach (var g in t.GetComponentsInChildren<Image>(true)) g.enabled = false;
            foreach (var g in t.GetComponentsInChildren<RawImage>(true)) g.enabled = false;
        }

        // On / off settings: the options' switch.
        foreach (var tg in content.GetComponentsInChildren<Toggle>(true))
        {
            if (tg.transform.Find("Label")?.GetComponent<TMP_Text>() is { } l) RowLabel(l, Text);
            if (tg.transform.Find("Container") is { } box)
                foreach (var g in box.GetComponentsInChildren<Graphic>(true)) g.enabled = false;
            var sw = ModSwitch(tg);
            if (!Choices.Contains(sw)) Choices.Add(sw);
        }

        // Number settings: the options' slider.
        foreach (var t in content.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "Slider(Clone)") continue;
            if (t.GetComponent<Image>() is { } bg) bg.enabled = false;
            if (t.Find("LabelPanel/Label")?.GetComponent<TMP_Text>() is { } l) RowLabel(l, Text);
            if (t.Find("SliderPanel") is { } panel) Slider(panel);
        }

        // Anything else RedLoader draws (a list's choice): plain text on a soft plate.
        foreach (var g in content.GetComponentsInChildren<Image>(true))
        {
            if (!g.enabled || g.GetComponentInParent<Scrollbar>() || g.GetComponentInParent<UnityEngine.UI.Slider>()) continue;
            if (Under(g.transform, "BgButton(Clone)", content)) { g.enabled = false; continue; }
            if (g.color.a > 0.3f && g.color.r < 0.3f && g.color.g < 0.3f && g.color.b < 0.3f)
            {
                g.sprite = Gfx.Rounded(3);
                g.type = Image.Type.Sliced;
                g.material = null;
                g.color = new Color(1, 1, 1, 0.035f);
            }
        }
        foreach (var t in content.GetComponentsInChildren<TMP_Text>(true))
        {
            if (Under(t.transform, "BgButton(Clone)", content))
            {
                // Each row's revert: the options' Reset link.
                t.text = "Reset";
                Text(t, _font, 17, 0.5f, new Color(1, 1, 1, 0.45f), false);
            }
            else if (t.name == "Label" && !Under(t.transform, "Divider(Clone)", content) && !t.GetComponentInParent<Toggle>() && !Under(t.transform, "Slider(Clone)", content))
                RowLabel(t, Text);
        }
        foreach (var b in content.GetComponentsInChildren<Button>(true))
            if (Under(b.transform, "BgButton(Clone)", content) || b.name == "BgButton(Clone)") b.transition = Selectable.Transition.None;
        Choices.RemoveAll(c => !c.Area);
        _moving = true;
    }

    // (Without colour tags and RedLoader's icon glyphs.)
    static string Bare(string s) =>
        System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]*>", ""), "[\uE000-\uF8FF]", "").Trim();

    static void RowLabel(TMP_Text t, Action<TMP_Text, TMP_FontAsset, float, float, Color, bool> Text) =>
        Text(t, _font, 21, 0.3f, new Color(1, 1, 1, 0.85f), false);

    // The options' thin scrollbar.
    static void ModScroll(Scrollbar sb)
    {
        foreach (var g in sb.GetComponentsInChildren<Image>(true))
        {
            var handle = sb.handleRect && g.transform.IsChildOf(sb.handleRect) && g.transform != sb.handleRect;
            g.sprite = Gfx.Rounded(2);
            g.type = Image.Type.Sliced;
            g.material = null;
            g.color = new Color(1, 1, 1, handle ? 0.12f : 0.01f);
        }
    }

    // A mod's toggle as the options' switch (made once per toggle: RedLoader keeps its rows between openings).
    static readonly Dictionary<IntPtr, Choice> ModSwitches = new();

    static Choice ModSwitch(Toggle tg)
    {
        if (ModSwitches.TryGetValue(tg.Pointer, out var old) && old.Area)
        {
            old.Value = tg.isOn ? 1 : 0;
            return old;
        }
        var c = new Choice { Tg = tg, Switch = true, Value = tg.isOn ? 1 : 0 };
        c.At = c.Value;
        var area = New<Image>("ModernSwitch", tg.transform);
        area.color = new Color(1, 1, 1, 0);
        c.Area = area.rectTransform;
        Place(c.Area, new Vector2(1, 0.5f), Vector2.zero, new Vector2(200, 36));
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
        Place(c.State.rectTransform, new Vector2(1, 0.5f), new Vector2(-72, 0), new Vector2(120, 30));
        void Show() => c.State.text = tg.isOn ? "On" : "Off";
        Show();
        // (The toggle's own click area is the whole row; the switch only follows it.)
        tg.transition = Selectable.Transition.None;
        tg.onValueChanged.AddListener((UnityAction<bool>)(on => Core.Safe(() =>
        {
            c.Value = on ? 1 : 0;
            if (c.State) Show();
            _moving = true;
        })));
        ModSwitches[tg.Pointer] = c;
        return c;
    }

    static bool Under(Transform t, string name, Transform stop)
    {
        for (var p = t; p && p != stop; p = p.parent)
            if (p.name == name) return true;
        return false;
    }

    public static void ModSettingsClosed()
    {
        SettingsHome.Back();
        Hush(false);
    }

    // Where RedLoader's settings rows live when they are not in the mod list's card.
    static class SettingsHome
    {
        static RectTransform _rows;
        static Transform _parent;
        static Vector2 _min, _max, _pivot, _offMin, _offMax;

        public static bool Moved => _rows && _parent && _rows.parent != _parent;

        public static void Keep(RectTransform r)
        {
            if (Moved) return;
            _rows = r;
            _parent = r.parent;
            _min = r.anchorMin;
            _max = r.anchorMax;
            _pivot = r.pivot;
            _offMin = r.offsetMin;
            _offMax = r.offsetMax;
        }

        public static void Back()
        {
            if (!Moved) return;
            _rows.SetParent(_parent, false);
            _rows.localScale = Vector3.one;
            _rows.anchorMin = _min;
            _rows.anchorMax = _max;
            _rows.pivot = _pivot;
            _rows.offsetMin = _offMin;
            _rows.offsetMax = _offMax;
        }
    }

    // The mod list (all but its backdrop) hidden while a mod's settings are over it.
    static void Hush(bool on)
    {
        var screen = SUI.SUI.GetPanel(ModList)?.Root?.transform.Find("ModernScreen");
        if (!screen) return;
        for (var i = 0; i < screen.childCount; i++)
        {
            var c = screen.GetChild(i);
            if (c.name == "ModernBackdrop") continue;
            var g = Need<CanvasGroup>(c);
            g.alpha = on ? 0 : 1;
            g.blocksRaycasts = !on;
        }
    }
}
