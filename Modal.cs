using Sons.Gui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap;

// The game's pop-ups (join by address, a full lobby, the host gone, errors, confirmations) are all one dialog, filled
// in anew each time. Drawn the way of the other screens: the screen dimmed instead of the blurred picture, a plain dark
// card with a thin red mark, the title in the heading font without the glitch, a soft field, and plates for the
// buttons, the last one (the dialog's answer) white. Only how it looks changes; it stays over whatever screen is open.
public static partial class Options
{
    static readonly HashSet<IntPtr> Modals = new();

    // The dialog was shown (UiHooks, through its gamepad helper waking).
    public static void ModalShown(DynamicModalDialogGui m)
    {
        if (!m) return;
        if (!_font || !_bold) Fonts();
        if (Modals.Add(m.Pointer) || !m.transform.Find("Panel/ModernMark")) BuildModal(m);
        PaintModal(m);
    }

    static void BuildModal(DynamicModalDialogGui m)
    {
        var root = m.transform;
        if (root.Find("BlurredTitleScreenBackground")?.GetComponent<Image>() is { } blur)
        {
            // (Its own material blurs what is behind: plain black instead.)
            blur.material = null;
            blur.sprite = null;
            blur.color = new Color(0, 0, 0, 0.94f);
        }
        var panel = root.Find("Panel");
        if (!panel) return;
        if (panel.GetComponent<Image>() is { } card)
        {
            card.material = null;
            card.sprite = Gfx.Rounded(6);
            card.type = Image.Type.Sliced;
            card.color = new Color(0.045f, 0.035f, 0.035f, 1);
        }
        if (panel.GetComponent<VerticalLayoutGroup>() is { } vl) vl.padding = new RectOffset(48, 48, 40, 36);
        var mark = New<Image>("ModernMark", panel);
        mark.color = Red;
        mark.raycastTarget = false;
        Place(mark.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(56, 3));


        if (panel.Find("Title") is { } title)
        {
            Off(title);
            Plain(title);
            foreach (var t in title.GetComponentsInChildren<TextMeshProUGUI>(true))
                if (t.name == "TextBase") ModalText(t, _bold, 30, 1, Color.white, true, 0);
        }
        if (m.ContentText && m.ContentText.TryCast<TextMeshProUGUI>() is { } content) ModalText(content, _font, 20, 0.3f, new Color(1, 1, 1, 0.8f), false, _dilate);
        if (panel.Find("InputField") is { } group)
        {
            if (group.Find("Label")?.GetComponent<TextMeshProUGUI>() is { } label) ModalText(label, _bold, 17, 1.5f, new Color(1, 1, 1, 0.6f), true, 0);
            if (group.Find("InputPanel") is { } input) Field(input);
        }
        if (panel.Find("ButtonsLayout") is { } buttons)
        {
            Off(buttons);
            if (buttons.GetComponent<HorizontalLayoutGroup>() is { } hl) hl.spacing = 10;
            for (var i = 0; i < buttons.childCount; i++)
            {
                var b = buttons.GetChild(i);
                if (b.GetComponent<Button>() is not { } button) continue;
                Plain(b);
                if (b.GetComponent<Animator>() is { } an) an.enabled = false;
                // (Without the game's torn art the button would shrink to its text.)
                var le = Need<LayoutElement>(b);
                le.minWidth = le.preferredWidth = 190;
                le.minHeight = le.preferredHeight = 56;
                Fill(b);
                if (b.Find("ContentPanel/Background")?.GetComponent<Image>() is { } plate)
                {
                    Stretch(plate.rectTransform, 6, 6, 6, 6);
                    plate.enabled = true;
                    plate.sprite = Gfx.Rounded(3);
                    plate.type = Image.Type.Sliced;
                    button.targetGraphic = plate;
                    button.transition = Selectable.Transition.ColorTint;
                    var cb = button.colors;
                    cb.normalColor = new Color(1, 1, 1, 0.8f);
                    cb.highlightedColor = cb.selectedColor = Color.white;
                    cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1);
                    cb.fadeDuration = 0.08f;
                    button.colors = cb;
                }
                if (b.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() is { } bt)
                {
                    ModalText(bt, _bold, 20, 1, Color.white, true, 0);
                    Stretch(bt.rectTransform, 6, 6, 6, 6);
                    bt.alignment = TextAlignmentOptions.Center;
                }
            }
        }
    }

    // The buttons shown this time: the last is the answer (white plate, dark text), the others quiet.
    static void PaintModal(DynamicModalDialogGui m)
    {
        // The screen behind dimmed (the game clears its backing each time, and in a world shows none).
        if (m.transform.Find("BlurredTitleScreenBackground")?.GetComponent<Image>() is { } blur)
        {
            blur.material = null;
            blur.sprite = null;
            blur.enabled = true;
            blur.color = new Color(0, 0, 0, InWorld ? 0.8f : 0.94f);
        }
        var buttons = m.transform.Find("Panel/ButtonsLayout");
        if (!buttons) return;
        Transform last = null;
        for (var i = 0; i < buttons.childCount; i++)
            if (buttons.GetChild(i).gameObject.activeSelf && buttons.GetChild(i).GetComponent<Button>()) last = buttons.GetChild(i);
        for (var i = 0; i < buttons.childCount; i++)
        {
            var b = buttons.GetChild(i);
            var main = b == last;
            if (b.Find("ContentPanel/Background")?.GetComponent<Image>() is { } plate) plate.color = main ? new Color(1, 1, 1, 0.92f) : new Color(1, 1, 1, 0.08f);
            if (b.Find("ContentPanel/TextBase")?.GetComponent<TextMeshProUGUI>() is { } bt) bt.color = main ? Ink : Color.white;
        }
    }

    // Styled at once, not kept with the screen under it (the dialog outlives it).
    static void ModalText(TextMeshProUGUI t, TMP_FontAsset font, float size, float spacing, Color c, bool upper, float dilate)
    {
        Apply(t, font, size, spacing, c, upper);
        Clean(t, dilate);
    }

    // A button's art and text fill the whole button (its own layout would shrink them to the text).
    static void Fill(Transform b)
    {
        if (b.GetComponent<HorizontalLayoutGroup>() is { } hl) hl.enabled = false;
        if (b.Find("ContentPanel") is not { } cp) return;
        if (cp.GetComponent<ContentSizeFitter>() is { } fit) fit.enabled = false;
        if (cp.GetComponent<HorizontalLayoutGroup>() is { } cl) cl.enabled = false;
        Stretch(cp.GetComponent<RectTransform>());
    }
}
