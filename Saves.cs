using UnityEngine;
using TMPro;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Minimap;

// The lists of saved games (single player and multiplayer), drawn like the options: the heading at the top left, the
// saves down the left half as plain rows (picture, day and mode, when it was saved), the one in hand lit by the white
// wash with a Delete link beside it, and its picture large on the right with what is known of it. The game's own slots
// stay and keep working, only drawn anew.
public static partial class Options
{
    static bool _saves;
    static Row _described;
    static RawImage _shot;

    // A screen of the title menu woke (UiHooks): a list of saves is drawn anew the first time, then faded in again.
    public static void MenuShown(Component helper)
    {
        if (!TheForest.Utils.LocalPlayer.IsInWorld && helper && IsHost(helper.gameObject))
        {
            HostShown(helper.gameObject);
            return;
        }
        if (TheForest.Utils.LocalPlayer.IsInWorld || !helper || !helper.GetComponent<Sons.Gui.LoadMenu>()) return;
        var p = helper.gameObject;
        if (_panel && _panel.Pointer == p.Pointer || Switch(p))
        {
            Reopen();
            // (Slots the game made while another screen was in hand.)
            Adopt(p.transform);
            return;
        }
        if (p.transform.Find("ModernScreen")) return;
        _panel = p;
        _custom = _mods = _host = _join = false;
        _saves = true;
        try { Build(); }
        catch (Exception e) { RedLoader.RLog.Error("[Minimap] " + e); }
    }

    // The game (re)made its slots (UiHooks): new ones are drawn anew.
    public static void SlotsMade(Component menu)
    {
        if (!_saves || !_ui || !menu || !_panel || _panel.Pointer != menu.gameObject.Pointer) return;
        try { Adopt(_panel.transform); }
        catch (Exception e) { RedLoader.RLog.Error("[Minimap] " + e); }
    }

    static void Reopen()
    {
        if (!_ui) return;
        _openedAt = Time.unscaledTime;
        _openK = 0;
        if (_uiGroup) _uiGroup.alpha = 0;
        Resync();
        Relayout();
        _hit = _moving = _tipDirty = true;
    }

    static void ForgetSaves()
    {
        _described = null;
        _shot = null;
        _card = null;
        _storyFill = null;
        _stats.Clear();
        _mates.Clear();
    }

    static void BuildSaves()
    {
        var opts = _panel.transform;
        // The game's dark backing and its own title and Back stay, unseen.
        Off(opts.Find("SaveLoadPanelBacking"));
        foreach (var n in new[] { "TitlePanel", "BackButton" })
            if (opts.Find(n) is { } t)
            {
                var g = Need<CanvasGroup>(t);
                g.alpha = 0;
                g.blocksRaycasts = false;
            }
        // The backdrop and ours fill the screen, whatever the panel's own size.
        var holder = New<RectTransform>("ModernScreen", opts);
        holder.SetAsFirstSibling();
        Cover(holder);
        Backdrop(holder);
        _ui = New<RectTransform>("ModernOptions", holder);
        Stretch(_ui);
        Heading();
        Info();
        Bottom();

        // The saves take the left half, under the heading.
        if (opts.Find("OptionsScrollPanel") is { } scroll)
        {
            // (Moved under ours, so it is laid out on the same full screen.)
            scroll.SetParent(holder, false);
            var gr = scroll.GetComponent<RectTransform>();
            gr.anchorMin = Vector2.zero;
            gr.anchorMax = new Vector2(0, 1);
            gr.pivot = new Vector2(0, 0.5f);
            gr.offsetMin = new Vector2(Left - 20, 110);
            gr.offsetMax = new Vector2(Left - 20 + ContentWidth, -150);
            Off(scroll);
            foreach (var sb in scroll.GetComponentsInChildren<Scrollbar>(true)) Scroll(sb);
        }

        // The chosen save, on the right: its picture large, then what is known of it.
        Card();
        ReadSaves();

        Adopt(holder);
        Wire(holder);
    }

    // Laid over the whole screen (the panel itself is a little smaller), in the panel's own units.
    static void Cover(RectTransform r)
    {
        var screen = r.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>();
        var c = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
        screen.GetWorldCorners(c);
        var parent = r.parent.GetComponent<RectTransform>();
        Vector2 a = parent.InverseTransformPoint(c[0]), b = parent.InverseTransformPoint(c[2]);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        var mid = parent.rect.center;
        r.anchoredPosition = (a + b) / 2 - mid;
        r.sizeDelta = b - a;
    }

    static void Below(RectTransform r, float y)
    {
        r.offsetMin -= new Vector2(0, y);
        r.offsetMax -= new Vector2(0, y);
    }

    // Every slot of the game's not yet drawn anew.
    static void Adopt(Transform under)
    {
        foreach (var slot in under.GetComponentsInChildren<Sons.Gui.SavedSlot>(true))
            // (Never the game's template, which is copied for each save: its copies would come out drawn but unknown.)
            if (slot.gameObject.activeSelf && slot.name.EndsWith("(Clone)") && !slot.transform.Find("Wash")) Saved(slot.transform);
        // The first save listed, until another is in hand. (Again once the game has filled the slots in.)
        if (_described == null || !Listed(_described))
            foreach (var r in Rows.Where(Listed).OrderBy(r => r.Rt.GetSiblingIndex()).Take(1)) Describe(r);
        _hit = _moving = true;
    }

    static void Saved(Transform slot)
    {
        var r = new Row { Rt = slot.GetComponent<RectTransform>() };
        var le = Need<LayoutElement>(slot);
        le.minHeight = le.preferredHeight = 104;

        // No torn black card, outline or coloured glow: the wash says which is in hand.
        if (slot.Find("BlackBackground") is { } back)
        {
            if (back.GetComponent<Animator>() is { } an) an.enabled = false;
            if (back.GetComponent<Image>() is { } bi)
            {
                bi.sprite = null;
                bi.color = new Color(0, 0, 0, 0);
            }
            if (back.GetComponent<Button>() is { } bb) bb.transition = Selectable.Transition.None;
            for (var i = 0; i < back.childCount; i++) back.GetChild(i).gameObject.SetActive(false);
        }

        r.Wash = New<RawImage>("Wash", slot);
        r.Wash.transform.SetSiblingIndex(1);
        r.Wash.texture = Fade();
        r.Wash.raycastTarget = false;
        r.Wash.color = Color.clear;
        var w = r.Wash.rectTransform;
        w.anchorMin = Vector2.zero;
        w.anchorMax = new Vector2(0, 1);
        w.pivot = new Vector2(0, 0.5f);
        w.offsetMin = new Vector2(0, 4);
        w.offsetMax = new Vector2(0, -4);

        var rule = New<Image>("Rule", slot);
        rule.raycastTarget = false;
        rule.color = new Color(1, 1, 1, 0.025f);
        var ru = rule.rectTransform;
        ru.anchorMin = Vector2.zero;
        ru.anchorMax = new Vector2(1, 0);
        ru.pivot = new Vector2(0.5f, 0);
        ru.sizeDelta = new Vector2(0, 2);

        // A plain picture at the left, the day and mode first beside it, then when it was saved and the game's own line.
        var row = slot.Find("SavedSlot");
        if (row && row.GetComponent<HorizontalLayoutGroup>() is { } hl) hl.enabled = false;
        if (row) Stretch(row.GetComponent<RectTransform>());
        var thumb = row ? row.Find("ThumbnailPanel")?.GetComponent<RectTransform>() : null;
        if (thumb) Place(thumb, new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(136, 76));
        var mask = row ? row.Find("ThumbnailPanel/ThumbnailMask") : null;
        if (mask)
        {
            if (mask.GetComponent<AspectRatioFitter>() is { } af) af.enabled = false;
            Stretch(mask.GetComponent<RectTransform>());
            if (mask.GetComponent<RawImage>() is { } mi) mi.texture = Texture2D.whiteTexture;
        }
        var shot = mask ? mask.Find("ThumbnailImage")?.GetComponent<RawImage>() : null;
        if (shot) Stretch(shot.rectTransform);
        r.Shot = shot ? shot.texture : null;
        var desc = row ? row.Find("DescriptionPanel") : null;
        if (desc)
        {
            if (desc.GetComponent<Image>() is { } di) di.enabled = false;
            if (desc.GetComponent<VerticalLayoutGroup>() is { } vl) vl.enabled = false;
            Stretch(desc.GetComponent<RectTransform>(), 176, 0, 170, 0);
        }
        var info = desc ? desc.Find("GameInfoLabel")?.GetComponent<TextMeshProUGUI>() : null;
        var date = desc ? desc.Find("DateTimeLabel")?.GetComponent<TextMeshProUGUI>() : null;
        var name = desc ? desc.Find("GameNameLabel")?.GetComponent<TextMeshProUGUI>() : null;
        void Line(TMP_Text t, float y, float h)
        {
            var tr = t.rectTransform;
            tr.anchorMin = new Vector2(0, 1);
            tr.anchorMax = Vector2.one;
            tr.pivot = new Vector2(0, 1);
            tr.offsetMin = new Vector2(0, -y - h);
            tr.offsetMax = new Vector2(0, -y);
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
        }
        if (info)
        {
            Type(info, _font, 23, 0.3f, Color.white, false, _dilate);
            Line(info, 6, 34);
        }
        if (date)
        {
            Type(date, _font, 16, 0.3f, new Color(1, 1, 1, 0.6f), false, _dilate);
            Line(date, 40, 24);
        }
        if (name)
        {
            Type(name, _font, 15, 0.3f, new Color(1, 1, 1, 0.42f), false, _dilate);
            Line(name, 62, 24);
        }
        string Plain(TMP_Text t) => t ? System.Text.RegularExpressions.Regex.Replace(t.text ?? "", "<[^>]*>", "").Trim() : "";
        r.Title = Plain(info);
        r.Text = string.Join("\n", new[] { Plain(date), Plain(name) }.Where(x => x.Length > 0));

        // The game's cross becomes a Delete link, shown while the row is in hand; it presses the game's button.
        if ((row ? row.Find("RemoveSavePanel/RemoveButton") : null)?.GetComponent<Button>() is { } remove)
        {
            foreach (var g in remove.GetComponentsInChildren<Graphic>(true)) g.enabled = false;
            r.Undo = NewText(slot, _font, 17, 0.5f, TextAlignmentOptions.MidlineRight);
            r.Undo.name = "Delete";
            r.Undo.text = "Delete";
            r.Undo.raycastTarget = true;
            var ur = r.Undo.rectTransform;
            ur.anchorMin = ur.anchorMax = new Vector2(1, 0.5f);
            ur.pivot = new Vector2(1, 0.5f);
            ur.anchoredPosition = new Vector2(-24, 0);
            ur.sizeDelta = new Vector2(120, 40);
            var press = r.Undo.gameObject.AddComponent<Button>();
            press.transition = Selectable.Transition.None;
            press.navigation = new Navigation { mode = Navigation.Mode.None };
            press.onClick.AddListener((UnityAction)(() => Core.Safe(() => remove.onClick.Invoke())));
            r.Undo.gameObject.SetActive(false);
            r.Changed = true;
        }
        Rows.Add(r);
        Tag(r);
    }

    // ---------------------------------------------------------------- the save in hand

    static CanvasGroup _card;
    static TextMeshProUGUI _storyText, _storyCount;
    static Image _storyFill;
    static readonly List<TextMeshProUGUI> _stats = new();
    static readonly List<(TextMeshProUGUI name, TextMeshProUGUI mood, Image fill, Image track)> _mates = new();
    static volatile bool _infoReady;
    static readonly Dictionary<IntPtr, long> SlotIds = new();
    const float CardWidth = 660;
    static float CardX => Left + ContentWidth + 160;

    // The game set a slot up with its save (UiHooks): which save each slot is.
    public static void SlotSet(Component slot, long id)
    {
        if (slot) SlotIds[slot.Pointer] = id;
    }

    static bool Listed(Row r) => r?.Rt && r.Rt.GetComponent<Sons.Gui.SavedSlot>() is { } s && SlotIds.ContainsKey(s.Pointer);

    static string Folder() =>
        Sons.Save.SaveGameManager.GetSaveGameFolder(_panel && _panel.name.Contains("Multi") ? Sons.Save.SaveGameType.Multiplayer : Sons.Save.SaveGameType.SinglePlayer);

    // Every save of this list read on a worker thread; the one in hand is drawn again when they are in.
    static void ReadSaves()
    {
        var dir = new DirectoryInfo(Folder());
        if (!dir.Exists) return;
        SaveInfo.ReadAll(dir.GetDirectories().Select(d => Path.Combine(d.FullName, "SaveData.zip")).Where(File.Exists), () => _infoReady = true);
    }

    // (Options.Update, a flag set by the worker.)
    static void SavesRead()
    {
        if (!_infoReady) return;
        _infoReady = false;
        if (!_saves) return;
        foreach (var r in Rows) Tag(r);
        if (_described != null) Describe(_described, true);
    }

    // A row's lower lines say what the save holds: when it was saved, then the story, kills, map and who is alive.
    // (The game's own third line is the world's name, the same on every save.)
    static void Tag(Row r)
    {
        if (r?.Rt == null || r.Rt.GetComponent<Sons.Gui.SavedSlot>() is not { } slot || !SlotIds.TryGetValue(slot.Pointer, out var id)) return;
        var info = SaveInfo.Get(Path.Combine(Folder(), id.ToString("D10"), "SaveData.zip"));
        if (info == null) return;
        var date = r.Rt.Find("SavedSlot/DescriptionPanel/DateTimeLabel")?.GetComponent<TMP_Text>();
        var name = r.Rt.Find("SavedSlot/DescriptionPanel/GameNameLabel")?.GetComponent<TMP_Text>();
        if (date && info.Saved != default) date.text = info.Saved.ToString("d MMM yyyy, h:mm tt") + "   ·   " + Ago(info.Saved.ToUniversalTime());
        if (!name) return;
        var parts = new List<string> { $"Story {info.Story}/{info.StoryOf}", info.Kills == 1 ? "1 kill" : $"{info.Kills} kills" };
        if (info.Map >= 0) parts.Add($"{Mathf.RoundToInt(info.Map * 100)}% explored");
        var with = new[] { ("Kelvin", info.Kelvin), ("Virginia", info.Virginia) }.Where(m => m.Item2 is { Dead: false }).Select(m => m.Item1).ToList();
        if (with.Count > 0) parts.Add("with " + string.Join(" & ", with));
        name.text = string.Join("   ·   ", parts);
    }

    static TextMeshProUGUI CardText(string name, float size, float alpha, float x, float y, float w, float h, TextAlignmentOptions align, bool upper = false, bool bold = false)
    {
        var t = NewText(_card.transform, bold ? _bold : _font, size, upper ? 2.5f : 0.3f, align, upper);
        t.name = name;
        t.color = new Color(1, 1, 1, alpha);
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        Place(t.rectTransform, new Vector2(0, 1), new Vector2(x, y), new Vector2(w, h));
        return t;
    }

    static Image CardBar(string name, float x, float y, float w, float h, float alpha)
    {
        var i = New<Image>(name, _card.transform);
        i.raycastTarget = false;
        i.color = new Color(1, 1, 1, alpha);
        Place(i.rectTransform, new Vector2(0, 1), new Vector2(x, y), new Vector2(w, h));
        return i;
    }

    static void Card()
    {
        _shot = New<RawImage>("Shot", _ui);
        _shot.raycastTarget = false;
        _shot.color = Color.clear;
        Place(_shot.rectTransform, new Vector2(0, 1), new Vector2(CardX, -130), new Vector2(CardWidth, CardWidth * 9 / 16));

        // The day and mode, then when it was saved, over the rule.
        Place(_infoTitle.rectTransform, new Vector2(0, 1), new Vector2(CardX, -548), new Vector2(CardWidth, 44));
        _infoTitle.alignment = TextAlignmentOptions.BottomLeft;
        Place(_infoText.rectTransform, new Vector2(0, 1), new Vector2(CardX, -594), new Vector2(CardWidth, 26));
        _infoText.enableWordWrapping = false;
        _infoText.fontSize = 18;
        Place(_infoRule.rectTransform, new Vector2(0, 1), new Vector2(CardX, -630), new Vector2(CardWidth, 2));

        var holder = New<RectTransform>("Card", _ui);
        Place(holder, new Vector2(0, 1), new Vector2(CardX, -652), new Vector2(CardWidth, 300));
        _card = holder.gameObject.AddComponent<CanvasGroup>();
        _card.alpha = 0;
        _card.blocksRaycasts = false;

        // Four figures across.
        var col = CardWidth / 4;
        string[] heads = { "Time on island", "Map explored", "Kills", "Strength" };
        for (var k = 0; k < 4; k++)
        {
            CardText("Head", 13, 0.45f, k * col, 0, col - 12, 18, TextAlignmentOptions.MidlineLeft, true);
            _card.transform.GetChild(_card.transform.childCount - 1).GetComponent<TextMeshProUGUI>().text = heads[k];
            _stats.Add(CardText("Figure", 28, 1, k * col, -20, col - 12, 38, TextAlignmentOptions.MidlineLeft));
        }

        // The story: the last milestone met, how many of them, a bar.
        CardText("Head", 13, 0.45f, 0, -82, 300, 18, TextAlignmentOptions.MidlineLeft, true).text = "Story";
        _storyText = CardText("Story", 20, 0.9f, 0, -102, CardWidth - 90, 28, TextAlignmentOptions.MidlineLeft);
        _storyCount = CardText("Count", 18, 0.6f, CardWidth - 90, -102, 90, 28, TextAlignmentOptions.MidlineRight);
        CardBar("Track", 0, -136, CardWidth, 4, 0.12f);
        _storyFill = CardBar("Fill", 0, -136, 0, 4, 0.95f);

        // The two companions: alive or not, what they feel for the player, their health.
        CardText("Head", 13, 0.45f, 0, -164, 300, 18, TextAlignmentOptions.MidlineLeft, true).text = "Companions";
        for (var k = 0; k < 2; k++)
        {
            // Name, then how they feel about the player; their health as a short bar at the right.
            var y = -186 - k * 40;
            var name = CardText("Name", 21, 1, 0, y, 130, 30, TextAlignmentOptions.MidlineLeft);
            name.text = k == 0 ? "Kelvin" : "Virginia";
            var mood = CardText("Mood", 18, 0.65f, 130, y, CardWidth - 130 - 220, 30, TextAlignmentOptions.MidlineLeft);
            var track = CardBar("Track", CardWidth - 180, y - 13, 180, 4, 0.14f);
            var fill = CardBar("Fill", CardWidth - 180, y - 13, 0, 4, 0.9f);
            _mates.Add((name, mood, fill, track));
        }
    }

    // The save in hand, on the right. (Read again from its slot each time: the game fills slots after they are made.)
    static void Describe(Row r, bool again = false)
    {
        if (_mods)
        {
            DescribeMod(r);
            return;
        }
        _described = r;
        if (r == null || !_infoTitle || !r.Rt) return;
        var slot = r.Rt.GetComponent<Sons.Gui.SavedSlot>();
        var shot = r.Rt.Find("SavedSlot/ThumbnailPanel/ThumbnailMask/ThumbnailImage")?.GetComponent<RawImage>();
        r.Shot = shot ? shot.texture : null;
        SaveInfo info = null;
        if (slot && SlotIds.TryGetValue(slot.Pointer, out var id))
            info = SaveInfo.Get(Path.Combine(Folder(), id.ToString("D10"), "SaveData.zip"));

        string Plain(string path) =>
            r.Rt.Find(path)?.GetComponent<TMP_Text>() is { } t ? System.Text.RegularExpressions.Regex.Replace(t.text ?? "", "<[^>]*>", "").Trim() : "";
        var day = info != null ? $"Day {info.Days}  ·  {Nice(info.Mode)}" : Plain("SavedSlot/DescriptionPanel/GameInfoLabel");
        _infoTitle.text = day;
        var when = Plain("SavedSlot/DescriptionPanel/DateTimeLabel");
        if (info != null && info.Saved != default) when = info.Saved.ToString("d MMM yyyy, h:mm tt") + "   ·   " + Ago(info.Saved.ToUniversalTime());
        _infoText.text = when;

        if (_shot)
        {
            _shot.texture = r.Shot;
            _shot.color = r.Shot ? Color.white : Color.clear;
        }

        if (_card)
        {
            var known = info != null;
            _stats[0].text = known ? $"{info.Days}d {info.Hours}h" : "–";
            _stats[1].text = known && info.Map >= 0 ? $"{Mathf.RoundToInt(info.Map * 100)}%" : "–";
            _stats[2].text = known ? info.Kills.ToString() : "–";
            _stats[3].text = known && info.Strength > 0 ? $"Lv {info.Strength}" : "–";
            _storyText.text = !known ? "" : info.Story == 0 ? "Just arrived" : info.Story == info.StoryOf ? info.Reached : info.Reached + (info.Next != null ? $"   ·   next: {Lower(info.Next)}" : "");
            _storyCount.text = known ? $"{info.Story} / {info.StoryOf}" : "";
            _storyFill.rectTransform.sizeDelta = new Vector2(known && info.StoryOf > 0 ? CardWidth * info.Story / info.StoryOf : 0, 4);
            for (var k = 0; k < 2; k++)
            {
                var (name, mood, fill, track) = _mates[k];
                var c = !known ? null : k == 0 ? info.Kelvin : info.Virginia;
                mood.text = c == null ? (known ? "Not met" : "") : c.Dead ? "Dead" : c.Mood;
                name.color = new Color(1, 1, 1, c != null && c.Dead ? 0.4f : 1);
                var h = c != null && !c.Dead && c.MaxHealth > 0 ? Mathf.Clamp01(c.Health / c.MaxHealth) : 0;
                fill.rectTransform.sizeDelta = new Vector2(180 * h, 4);
                fill.color = h < 0.35f ? new Color(0.9f, 0.35f, 0.3f, 0.9f) : new Color(1, 1, 1, 0.85f);
                track.enabled = c != null && !c.Dead;
            }
        }
        if (!again) _infoAt = 0;
        _moving = true;
    }

    static string Nice(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
    static string Lower(string s) => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

    static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 2) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
        if (span.TotalDays < 2) return "yesterday";
        return $"{(int)span.TotalDays} days ago";
    }
}
