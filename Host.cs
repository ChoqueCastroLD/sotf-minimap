using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap;

// Hosting a multiplayer game, on the title screen: the game's small torn dialog becomes a full screen like the
// options. The name of the world, the number of players and friends only are rows down the left (a soft field, a
// stepper and a switch), Back and Start at the bottom right. The game's own fields, lists and buttons stay and do the
// work; only how they are drawn changes.
public static partial class Options
{
    static bool _host;

    static bool IsHost(GameObject p) => p.name == "MultiplayerHostOptionsDialog";

    static void HostShown(GameObject p)
    {
        if (_panel && _panel.Pointer == p.Pointer || Switch(p))
        {
            Reopen();
            return;
        }
        if (p.transform.Find("ModernScreen")) return;
        _panel = p;
        _custom = _saves = _mods = _join = false;
        _host = true;
        try { Build(); }
        catch (Exception e) { Core.Err(e); }
    }

    static void BuildHost()
    {
        var opts = _panel.transform;
        // No torn frame; its size stays as it is now that its rows go under ours.
        Off(opts);
        if (opts.GetComponent<ContentSizeFitter>() is { } fit) fit.enabled = false;
        if (opts.GetComponent<VerticalLayoutGroup>() is { } vl) vl.enabled = false;
        foreach (var n in new[] { "TitlePanel", "OptionsPanel" })
            if (opts.Find(n) is { } t)
            {
                var g = Need<CanvasGroup>(t);
                g.alpha = 0;
                g.blocksRaycasts = false;
            }

        var holder = New<RectTransform>("ModernScreen", opts);
        holder.SetAsFirstSibling();
        Cover(holder);
        Backdrop(holder);
        _ui = New<RectTransform>("ModernOptions", holder);
        Stretch(_ui);
        Heading();
        Info();
        Bottom();

        var choices = opts.Find("ChoicesPanel");
        if (!choices) return;
        choices.SetParent(holder, false);
        var cr = choices.GetComponent<RectTransform>();
        cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0, 1);
        cr.anchoredPosition = new Vector2(Left - 50, -150);
        cr.sizeDelta = new Vector2(ContentWidth, RowHeight * 4);
        if (choices.GetComponent<VerticalLayoutGroup>() is { } cl)
        {
            cl.childAlignment = TextAnchor.UpperLeft;
            cl.childForceExpandHeight = false;
            cl.childControlHeight = true;
            cl.childControlWidth = true;
            cl.childForceExpandWidth = true;
            cl.spacing = 0;
            cl.padding = new RectOffset();
        }
        if (choices.GetComponent<LayoutElement>() is { } cle) cle.ignoreLayout = true;

        for (var i = 0; i < choices.childCount; i++)
        {
            var row = choices.GetChild(i);
            Off(row);
            if (row.GetComponent<HorizontalLayoutGroup>() is not { } lg) continue;
            lg.padding = new RectOffset();
            lg.spacing = 0;
            lg.childAlignment = TextAnchor.MiddleLeft;
            if (row.Find("InputPanel") is { } input)
            {
                // (Its label sits in a panel of another name.)
                var lp = row.Find("InputLabelPanel");
                if (lp) lp.name = "LabelPanel";
                if (lp && !lp.Find("Label"))
                    foreach (var tx in lp.GetComponentsInChildren<TextMeshProUGUI>(true)) { tx.name = "Label"; break; }
                var r = Rowify(row, lg);
                Rows.Add(r);
                Column(input, Control);
                Field(input);
                continue;
            }
            var d = row.GetComponentInChildren<TMP_Dropdown>(true);
            if (!d) continue;
            var panel = d.transform.parent;
            var hr = Rowify(row, lg);
            hr.D = d;
            hr.L = panel.Find("LeftButton")?.GetComponent<Button>();
            hr.R = panel.Find("RightButton")?.GetComponent<Button>();
            Rows.Add(hr);
            Column(panel, Control);
            if (d.options.Count == 2) Choices.Add(Switch(panel, d));
            // (No "1 / 7": the game lists the counts from 8 down.)
            else Stepper(panel, d, false);
        }
        Wire(holder);
        HostDescribe(Rows.FirstOrDefault());
    }

    // A text field: a soft plate, the typed name in white, the hint faint.
    static void Field(Transform input)
    {
        var f = input.GetComponentInChildren<TMP_InputField>(true);
        if (!f) return;
        var fr = f.GetComponent<RectTransform>();
        fr.anchorMin = new Vector2(0, 0.5f);
        fr.anchorMax = new Vector2(1, 0.5f);
        fr.pivot = new Vector2(0.5f, 0.5f);
        fr.anchoredPosition = Vector2.zero;
        fr.sizeDelta = new Vector2(0, 40);
        // A plate of our own under the field: the game tints the field's own picture nearly black.
        if (f.GetComponent<Image>() is { } bg) bg.color = new Color(1, 1, 1, 0);
        var plate = New<Image>("Plate", f.transform);
        plate.transform.SetAsFirstSibling();
        plate.sprite = Gfx.Rounded(3);
        plate.type = Image.Type.Sliced;
        plate.color = new Color(1, 1, 1, 0.035f);
        plate.raycastTarget = false;
        Stretch(plate.rectTransform);
        foreach (var img in f.GetComponentsInChildren<Image>(true))
            if (img.transform != f.transform && img != plate) img.color = new Color(1, 1, 1, 0);
        if (f.textViewport) Stretch(f.textViewport, 14, 0, 14, 0);
        if (f.textComponent && f.textComponent.TryCast<TextMeshProUGUI>() is { } t)
        {
            Type(t, _font, 19, 0.3f, Color.white, false, _dilate);
            t.alignment = TextAlignmentOptions.MidlineLeft;
        }
        if (f.placeholder && f.placeholder.TryCast<TextMeshProUGUI>() is { } ph)
        {
            Type(ph, _font, 19, 0.3f, new Color(1, 1, 1, 0.35f), false, _dilate);
            ph.alignment = TextAlignmentOptions.MidlineLeft;
        }
        f.caretColor = Color.white;
        f.customCaretColor = true;
        f.selectionColor = new Color(Red.r, Red.g, Red.b, 0.5f);
        // (Its colour tint, left on the plate, would darken it to nothing.)
        f.transition = Selectable.Transition.None;
        if (f.targetGraphic) f.targetGraphic.canvasRenderer.SetColor(Color.white);
    }

    // What each row is for, on the right (the game's dialog has no descriptions of its own).
    static readonly (string key, string title, string text)[] HostInfo =
    {
        ("WorldName", "World name", "The name of your game in the server list. Players looking for it search by this name."),
        ("Password", "Password", "Players need it to join. Leave it empty and anyone who finds the game can join."),
        ("PlayerCount", "Players", "How many people can be in the world at once, you included."),
        ("Private", "Friends only", "On: only your Steam friends see the game and can join. Off: it is listed for everyone."),
    };

    static void HostDescribe(Row r)
    {
        _described = r;
        if (r == null || !r.Rt || !_infoTitle) return;
        var info = HostInfo.FirstOrDefault(i => r.Rt.name.Contains(i.key));
        if (info.key == null) return;
        _infoTitle.text = info.title;
        _infoText.text = info.text;
        _infoAt = 0;
        _listLaid = false;
        _moving = true;
    }
}
