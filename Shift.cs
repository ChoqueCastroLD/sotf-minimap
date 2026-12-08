namespace Minimap;

// The game's pickup messages sit in the bottom-left corner. While the minimap is up they move above it, and go
// back exactly where they were when it hides.
public static class Shift
{
    const string Path = "PlayerStandin/PlayerUI/ScreenSpaceCanvas/ToggleableHUD/MessageList";
    static RectTransform _list;
    static Canvas _canvas;
    static Vector2 _base;
    static float _applied = -1, _nextFind;

    public static void Tick()
    {
        if (!_list)
        {
            if (Time.unscaledTime < _nextFind) return;
            _nextFind = Time.unscaledTime + 5;
            var go = GameObject.Find(Path);
            if (!go) return;
            _list = go.GetComponent<RectTransform>();
            _canvas = go.GetComponentInParent<Canvas>()?.rootCanvas;
            _base = _list.anchoredPosition;
            _applied = -1;
        }
        var px = Hud.TopPixels;
        if (Mathf.Abs(px - _applied) < 0.5f) return;
        _applied = px;
        var scale = _canvas ? _canvas.scaleFactor : 1;
        // Pixels above the bottom the list must start at, less where it already starts.
        var lift = px > 0 ? Mathf.Max(0, (px + 14 * scale) / scale - _base.y) : 0;
        _list.anchoredPosition = _base + new Vector2(0, lift);
    }

    public static void Restore()
    {
        if (_list) _list.anchoredPosition = _base;
        _list = null;
        _applied = -1;
    }
}
