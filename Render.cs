using System.Diagnostics;
using UnityEngine.Rendering;

namespace Minimap;

// Draws the map into its own textures with a command buffer: no camera, so nothing of the game's lighting, exposure
// or post-processing is touched. Triangles carry their own shading; the time of day is one colour multiplier.
public static class Render
{
    static Material _solid, _overlay;
    static CommandBuffer _cb;
    static readonly Stopwatch _sw = new();
    public static float LastMs, SumMs, MaxMs;
    public static int Count;
    public static Color Tint = Color.white;
    static float _nextTint;

    public static bool Ready()
    {
        if (_solid && _cb != null) return true;
        var sh = Shader.Find("Hidden/Internal-Colored");
        if (!sh) { Core.Log("map shader missing"); return false; }
        _solid = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "MinimapSolid" };
        _solid.SetInt("_ZWrite", 1);
        _solid.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        _solid.SetInt("_Cull", (int)CullMode.Off);
        _solid.SetInt("_SrcBlend", (int)BlendMode.One);
        _solid.SetInt("_DstBlend", (int)BlendMode.Zero);
        _overlay = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "MinimapOverlay" };
        _overlay.SetInt("_ZWrite", 0);
        _overlay.SetInt("_ZTest", (int)CompareFunction.Always);
        _overlay.SetInt("_Cull", (int)CullMode.Off);
        _overlay.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        _overlay.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        _cb = new CommandBuffer { name = "Minimap" };
        return true;
    }

    public static RenderTexture Target(ref RenderTexture rt, int w, int h)
    {
        if (rt && rt.width == w && rt.height == h) return rt;
        if (rt) { rt.Release(); Object.Destroy(rt); }
        rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Minimap", hideFlags = HideFlags.HideAndDontSave };
        rt.Create();
        return rt;
    }

    public static Matrix4x4 View(Vector3 eye, Quaternion rot) => Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(eye, rot, Vector3.one).inverse;

    // The time of day, as a colour over the whole map: warm at dawn and dusk, blue and dim at night.
    public static void UpdateTint()
    {
        if (Time.unscaledTime < _nextTint) return;
        _nextTint = Time.unscaledTime + 2;
        var h = 12f;
        try { h = Sons.Environment.TimeOfDayHolder.GetTimeOfDay().ToHours(false, false); }
        catch { }
        if (Hour >= 0) h = Hour;
        Color night = new(0.66f, 0.72f, 0.88f), warm = new(1f, 0.91f, 0.82f), day = Color.white;
        Color c;
        if (h < 4.5f || h >= 21) c = night;
        else if (h < 6) c = Color.Lerp(night, warm, (h - 4.5f) / 1.5f);
        else if (h < 8) c = Color.Lerp(warm, day, (h - 6) / 2);
        else if (h < 17.5f) c = day;
        else if (h < 19.5f) c = Color.Lerp(day, warm, (h - 17.5f) / 2);
        else c = Color.Lerp(warm, night, (h - 19.5f) / 1.5f);
        // How much it is night (0 day, 1 night), easing over dawn and dusk: the whole map UI turns with it.
        var dark = h < 4.5f || h >= 21 ? 1 : h < 7 ? 1 - Smooth((h - 4.5f) / 2.5f) : h < 18 ? 0 : Smooth((h - 18) / 3);
        if (c != Tint || Mathf.Abs(dark - Night) > 0.004f)
        {
            Tint = c;
            Night = dark;
            Hud.Dirty();
            FullMap.Dirty();
            Hud.Theme();
            FullMap.Theme();
        }
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

    // The theme: by day a light, washed-out map with pale chrome; by night a dim navy map with dark chrome.
    public static float Night;
    // A veil laid over the drawn map (cheap: no redraw), lightening it by day and sinking it into navy by night.
    public static Color Veil => Color.Lerp(new Color(0.97f, 0.97f, 0.96f, 0.16f), new Color(0.03f, 0.05f, 0.12f, 0.52f), Night);
    // Panels, badges and buttons, and the text and lines on them.
    public static Color Chrome => Color.Lerp(new Color(0.94f, 0.95f, 0.96f, 0.94f), new Color(0.07f, 0.08f, 0.11f, 0.92f), Night);
    public static Color ChromeHover => Color.Lerp(new Color(0.82f, 0.84f, 0.87f, 0.97f), new Color(0.2f, 0.22f, 0.27f, 0.95f), Night);
    public static Color Ink => Color.Lerp(new Color(0.13f, 0.14f, 0.16f, 1), Color.white, Night);
    public static Color Edge => Color.Lerp(new Color(1, 1, 1, 0.9f), new Color(0.75f, 0.8f, 0.95f, 0.35f), Night);
    // Lines and text drawn straight over the map (scale bar).
    public static Color OverMap => Color.Lerp(new Color(0.12f, 0.13f, 0.15f, 0.85f), new Color(1, 1, 1, 0.8f), Night);

    // For testing: a fixed hour for the tint (-1: the game's).
    public static float Hour = -1;
    public static void Refresh() => _nextTint = 0;

    static readonly Matrix4x4 Lowered = Matrix4x4.Translate(new Vector3(0, -2.5f, 0));

    // One frame of the map: the island underneath, the near chunks, builds and the overlay (route), all from one view.
    public static void Draw(RenderTexture rt, Matrix4x4 view, Matrix4x4 proj, bool near, Mesh overlay)
    {
        if (!Ready() || !rt) return;
        _sw.Restart();
        var tint = Tint.linear;
        _solid.SetColor("_Color", tint);
        _overlay.SetColor("_Color", Color.white);
        var cb = _cb;
        cb.Clear();
        cb.SetRenderTarget(rt);
        // Beyond the terrain: open sea, under the unexplored veil as much as the island's rim still is.
        var open = World.Lit(World.DeepSea, World.V(0, 1, 0), 0.05f);
        var sea = Color.Lerp(World.Fogged(open), open, Fog.EdgeSeen) * Tint.linear;
        sea.a = 1;
        // The same linear values as the vertex colours (measured on screen: converting with .gamma came out lighter).
        cb.ClearRenderTarget(true, true, sea);
        // The raw projection: the command buffer turns it into the GPU one itself (flip and reversed depth).
        cb.SetViewProjectionMatrices(view, proj);
        foreach (var t in Island.Tiles)
            if (t.Mesh) cb.DrawMesh(t.Mesh, near ? Lowered : Matrix4x4.identity, _solid, 0, 0);
        if (near)
        {
            // The detailed ground covers the coarse island wherever it is built (the coarse one only fills the gaps).
            cb.ClearRenderTarget(true, false, Color.clear);
            foreach (var c in Chunks.Visible)
            {
                if (c.Ground) cb.DrawMesh(c.Ground, Matrix4x4.identity, _solid, 0, 0);
                if (c.Wood && c.Wood.vertexCount > 0) cb.DrawMesh(c.Wood, Matrix4x4.identity, _solid, 0, 0);
                if (Builds.TryGet(c.Key, out var b) && b) cb.DrawMesh(b, Matrix4x4.identity, _solid, 0, 0);
            }
        }
        else
            foreach (var b in Builds.Meshes)
                if (b) cb.DrawMesh(b, Matrix4x4.identity, _solid, 0, 0);
        if (overlay && overlay.vertexCount > 0) cb.DrawMesh(overlay, Matrix4x4.identity, _overlay, 0, 0);
        Graphics.ExecuteCommandBuffer(cb);
        LastMs = (float)_sw.Elapsed.TotalMilliseconds;
        SumMs += LastMs;
        MaxMs = Mathf.Max(MaxMs, LastMs);
        Count++;
    }

    public static void Dispose()
    {
        _cb?.Release();
        _cb = null;
        if (_solid) Object.Destroy(_solid);
        if (_overlay) Object.Destroy(_overlay);
    }
}
