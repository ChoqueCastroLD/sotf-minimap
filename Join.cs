using Sons.Gui.Multiplayer;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap;

// Joining a multiplayer game: the game's server browser (two torn panels over a blurred picture) becomes a full
// screen like the others. The filters are rows down the left, the servers a plain list on the right with the status
// line over it, Back / Direct / Refresh at the bottom right. The game's lists, fields and buttons stay and do the work
// (its list only keeps the rows in view and reuses them, so each row is drawn anew once, when the game first sets it up).
public static partial class Options
{
    static bool _join;
    static readonly HashSet<IntPtr> Servers = new();

    // Where the list starts, right of the filters (canvas units, 1920 wide).
    const float FilterWidth = 600, ListLeft = Left + FilterWidth + 60;

    // The browser's manager has just been enabled (UiHooks).
    public static void JoinOpened(GameServerBrowserGui gui)
    {
        if (TheForest.Utils.LocalPlayer.IsInWorld || !gui) return;
        var p = gui.gameObject;
        if (_panel && _panel.Pointer == p.Pointer || Switch(p))
        {
            Reopen();
            return;
        }
        if (p.transform.Find("ModernScreen")) return;
        _panel = p;
        _custom = _saves = _mods = _host = false;
        _join = true;
        try { Build(); }
        catch (Exception e) { Core.Err(e); }
    }

    static void BuildJoin()
    {
        var gui = _panel.transform;
        Servers.Clear();
        // No blurred picture, torn panels or bottom strip: the screen is the backdrop.
        Off(gui.root.Find("BlurredTitleScreenBackground"));
        var layout = gui.Find("Layout");
        var options = layout ? layout.Find("OptionsDialog") : null;
        var dialog = layout ? layout.Find("Dialog") : null;
        Off(options);
        Off(options ? options.Find("InvertedBackground") : null);
        Off(dialog);
        foreach (var t in new[] { options ? options.Find("TitlePanel") : null, dialog ? dialog.Find("TitlePanel") : null, gui.Find("GameServerBottomStrip") })
            if (t)
            {
                var g = Need<CanvasGroup>(t);
                g.alpha = 0;
                g.blocksRaycasts = false;
            }

        var holder = New<RectTransform>("ModernScreen", gui);
        holder.SetAsFirstSibling();
        Cover(holder);
        Backdrop(holder);
        _ui = New<RectTransform>("ModernOptions", holder);
        Stretch(_ui);
        Heading();
        Bottom();

        // The filters down the left, under the heading.
        if (options && options.Find("SearchOptionsPanel") is { } search)
        {
            search.SetParent(holder, false);
            var sr = search.GetComponent<RectTransform>();
            sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(0, 1);
            sr.anchoredPosition = new Vector2(Left - 50, -150);
            sr.sizeDelta = new Vector2(FilterWidth, RowHeight * 6);
            Off(search);
            if (search.GetComponent<ContentSizeFitter>() is { } fit) fit.enabled = false;
            if (search.GetComponent<VerticalLayoutGroup>() is { } vl)
            {
                vl.childAlignment = TextAnchor.UpperLeft;
                vl.childForceExpandHeight = false;
                vl.childControlHeight = true;
                vl.childControlWidth = true;
                vl.childForceExpandWidth = true;
                vl.spacing = 0;
                vl.padding = new RectOffset();
            }
            for (var i = 0; i < search.childCount; i++) Filter(search.GetChild(i));
        }

        // The status line and the servers on the right.
        var status = dialog ? dialog.Find("StatusBar") : null;
        if (status)
        {
            status.SetParent(holder, false);
            var st = status.GetComponent<RectTransform>();
            st.anchorMin = new Vector2(0, 1);
            st.anchorMax = new Vector2(1, 1);
            st.pivot = new Vector2(0, 1);
            st.offsetMin = new Vector2(ListLeft, -150 - 34);
            st.offsetMax = new Vector2(-80, -150);
            Off(status);
            foreach (var g in status.GetComponentsInChildren<Image>(true)) g.enabled = false;
            foreach (var t in status.GetComponentsInChildren<TextMeshProUGUI>(true))
                Type(t, _font, 17, 0.3f, new Color(1, 1, 1, t.name == "ServerCountValue" ? 0.85f : 0.5f), false, _dilate);
        }
        var scroll = dialog ? dialog.Find("LobbyScrollPanel") : null;
        if (scroll)
        {
            scroll.SetParent(holder, false);
            var sc = scroll.GetComponent<RectTransform>();
            sc.anchorMin = Vector2.zero;
            sc.anchorMax = Vector2.one;
            sc.pivot = new Vector2(0.5f, 0.5f);
            sc.offsetMin = new Vector2(ListLeft - 20, 130);
            sc.offsetMax = new Vector2(-60, -150 - 44);
            Off(scroll);
            foreach (var sb in scroll.GetComponentsInChildren<Scrollbar>(true)) Scroll(sb);
            foreach (var item in scroll.GetComponentsInChildren<ServerInfoGuiItem>(true)) Server(item);
        }
        Wire(holder);
    }

    // One filter: a choice, a switch or the name field, drawn like the options' rows.
    static void Filter(Transform row)
    {
        // (The browser's filters are a label over a control: laid out here as one row, label left, control right.)
        if (row.GetComponent<VerticalLayoutGroup>() is not { } vl || !row.gameObject.activeSelf) return;
        vl.enabled = false;
        Off(row);
        var lp = row.Find("InputLabelPanel") ?? row.Find("LabelPanel");
        if (lp && lp.name != "LabelPanel") lp.name = "LabelPanel";
        if (lp && !lp.Find("Label"))
            foreach (var tx in lp.GetComponentsInChildren<TextMeshProUGUI>(true)) { tx.name = "Label"; break; }
        if (lp) Stretch(lp.GetComponent<RectTransform>(), 0, 0, Control, 0);
        var d = row.GetComponentInChildren<TMP_Dropdown>(true);
        var control = row.Find("InputPanel") ?? (d ? d.transform.parent : null);
        if (!control) return;
        var cr = control.GetComponent<RectTransform>();
        cr.anchorMin = new Vector2(1, 0);
        cr.anchorMax = new Vector2(1, 1);
        cr.pivot = new Vector2(1, 0.5f);
        cr.anchoredPosition = Vector2.zero;
        cr.sizeDelta = new Vector2(Control, 0);
        if (!d)
        {
            Rows.Add(Rowify(row, null));
            Column(control, Control);
            Field(control);
            return;
        }
        var panel = control;
        var r = Rowify(row, null);
        r.D = d;
        r.L = panel.Find("LeftButton")?.GetComponent<Button>();
        r.R = panel.Find("RightButton")?.GetComponent<Button>();
        Rows.Add(r);
        Column(panel, Control);
        var n = d.options.Count;
        var o = Enumerable.Range(0, n).Select(i => d.options[i].text).ToArray();
        // (The source's list holds stand-ins, "A" "B" "C": the game writes the real name on its label.)
        if (o.Any(x => x.Trim().Length <= 1)) Stepper(panel, d, false);
        else if (n == 2 && o.Any(x => x.Trim().Equals("off", StringComparison.OrdinalIgnoreCase))) Choices.Add(Switch(panel, d));
        else if (n is 2 or 3 && Fits(o, n)) Choices.Add(Segments(panel, d));
        else Stepper(panel, d);
    }

    // A server row the game has just set up (UiHooks): drawn anew the first time.
    public static void ServerSet(ServerInfoGuiItem item)
    {
        if (!_join || !_ui || !item) return;
        Server(item);
    }

    static void Server(ServerInfoGuiItem item)
    {
        var slot = item.transform;
        if (!Servers.Add(slot.Pointer)) return;
        // (The game's template is drawn anew first; its copies come out drawn and only need their row.)
        if (!slot.Find("Wash")) DrawServer(slot);
        var r = new Row
        {
            Rt = slot.GetComponent<RectTransform>(),
            Wash = slot.Find("Wash")?.GetComponent<RawImage>(),
            Label = slot.Find("Name")?.GetComponent<TextMeshProUGUI>(),
        };
        if (!r.Wash) return;
        Rows.Add(r);
        ServerButtons(item);
        _hit = _moving = true;
    }

    static void DrawServer(Transform slot)
    {
        var r = new Row();

        // No grey card: the wash says which is in hand, a faint rule under each.
        if (slot.Find("Background")?.GetComponent<Image>() is { } bg) bg.color = new Color(0, 0, 0, 0);
        r.Wash = New<RawImage>("Wash", slot);
        r.Wash.transform.SetSiblingIndex(1);
        r.Wash.texture = Fade();
        r.Wash.raycastTarget = false;
        r.Wash.color = Color.clear;
        var w = r.Wash.rectTransform;
        w.anchorMin = Vector2.zero;
        w.anchorMax = new Vector2(0, 1);
        w.pivot = new Vector2(0, 0.5f);
        w.offsetMin = new Vector2(0, 3);
        w.offsetMax = new Vector2(0, -3);
        var rule = New<Image>("Rule", slot);
        rule.raycastTarget = false;
        rule.color = new Color(1, 1, 1, 0.025f);
        var ru = rule.rectTransform;
        ru.anchorMin = Vector2.zero;
        ru.anchorMax = new Vector2(1, 0);
        ru.pivot = new Vector2(0.5f, 0);
        ru.sizeDelta = new Vector2(0, 2);

        if (slot.Find("Name")?.GetComponent<TextMeshProUGUI>() is { } name)
        {
            Type(name, _font, 21, 0.3f, Color.white, false, _dilate);
            r.Label = name;
        }
        var right = slot.Find("RightAnchor");
        if (right)
        {
            Off(right);
            if (right.Find("Info/GameModeText")?.GetComponent<TextMeshProUGUI>() is { } mode) Type(mode, _font, 18, 0.3f, new Color(1, 1, 1, 0.6f), false, _dilate);
            if (right.Find("Info/Ping")?.GetComponent<TextMeshProUGUI>() is { } ping) Type(ping, _font, 15, 0.3f, new Color(1, 1, 1, 0.4f), false, _dilate);
            foreach (var n in new[] { "Info/HasFriends", "Info/HasSaveImage", "Info/IconStack/InLobbyImage", "Info/IconStack/HasPassword" })
                if (right.Find(n)?.GetComponent<Image>() is { } icon) icon.color = new Color(1, 1, 1, 0.7f);
            if (right.Find("PlayerCount") is { } count)
            {
                Off(count);
                Plain(count);
                // (The game draws the count at 60 %.)
                count.localScale = Vector3.one;
                if (count.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() is { } ct) Type(ct, _bold, 21, 1, Color.white, false, 0);
            }
            // Join / Continue / New game, shown by the game on the row in hand: small plates.
            foreach (var n in new[] { "JoinButton", "ContinueButton", "NewButton" })
                if (right.Find(n) is { } b)
                {
                    Plain(b);
                    b.localScale = Vector3.one;
                    Fill(b);
                    if (b.Find("ContentPanel/Background")?.GetComponent<Image>() is { } plate)
                    {
                        Stretch(plate.rectTransform, 0, 16, 8, 16);
                        plate.enabled = true;
                        plate.sprite = Gfx.Rounded(3);
                        plate.type = Image.Type.Sliced;
                        plate.color = n == "JoinButton" ? new Color(1, 1, 1, 0.9f) : new Color(1, 1, 1, 0.08f);
                        if (plate.GetComponent<Animator>() is { } an) an.enabled = false;
                    }
                    if (b.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() is { } bt)
                    {
                        Type(bt, _bold, 18, 1, n == "JoinButton" ? Ink : Color.white, true, 0);
                        Stretch(bt.rectTransform, 0, 16, 8, 16);
                        bt.alignment = TextAlignmentOptions.Center;
                    }
                }
        }
    }

    // The game showed or hid a row's buttons (UiHooks): only the shown ones take room, so the name keeps its width.
    public static void ServerButtons(ServerInfoGuiItem item)
    {
        if (!_join || !item) return;
        var right = item.transform.Find("RightAnchor");
        if (!right) return;
        foreach (var n in new[] { "JoinButton", "ContinueButton", "NewButton" })
            if (right.Find(n) is { } b)
            {
                var shown = b.Find("ContentPanel") is { } cp && cp.gameObject.activeSelf;
                var le = Need<LayoutElement>(b);
                le.minWidth = le.preferredWidth = shown ? (n == "JoinButton" ? 104 : 150) : 0;
            }
    }

    // The game's glitchy lettering and torn backings under a button or count: gone, the text stays.
    static void Plain(Transform t)
    {
        foreach (var c in t.GetComponentsInChildren<Transform>(true))
            if (c.name == "HologramLetteringCanvas") c.gameObject.SetActive(false);
        foreach (var a in t.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        if (t.Find("ContentPanel/Background")?.GetComponent<Image>() is { } bg) bg.enabled = false;
        if (t.Find("ContentPanel/ButtonPanel") is { } bp) bp.gameObject.SetActive(false);
    }
}
