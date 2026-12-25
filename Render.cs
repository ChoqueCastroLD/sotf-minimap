using System.Diagnostics;
using UnityEngine.Rendering;

namespace Minimap;

// Draws the map into its own textures with a command buffer: no camera, so nothing of the game's lighting, exposure
// or post-processing is touched. Triangles carry their own shading; the time of day is one colour multiplier.
public static class Render
{
    static Material _solid, _overlay, _leaf, _xray, _fix;
    static Mesh _full;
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
        // Leaves: blended over what is under them, still hiding what is behind.
        _leaf = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "MinimapLeaves" };
        _leaf.SetInt("_ZWrite", 1);
        _leaf.SetInt("_ZTest", (int)CompareFunction.LessEqual);
        _leaf.SetInt("_Cull", (int)CullMode.Off);
        _leaf.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        _leaf.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        // The ground around the player laid back over whatever covers it (see-through).
        _xray = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "MinimapXray" };
        _xray.SetInt("_ZWrite", 0);
        _xray.SetInt("_ZTest", (int)CompareFunction.Always);
        _xray.SetInt("_Cull", (int)CullMode.Off);
        _xray.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        _xray.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        // Blending leaves the texture's alpha below 1 (the panel would show through): adding black with alpha 1 fixes it.
        _fix = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "MinimapAlpha" };
        _fix.SetInt("_ZWrite", 0);
        _fix.SetInt("_ZTest", (int)CompareFunction.Always);
        _fix.SetInt("_Cull", (int)CullMode.Off);
        _fix.SetInt("_SrcBlend", (int)BlendMode.One);
        _fix.SetInt("_DstBlend", (int)BlendMode.One);
        _fix.SetColor("_Color", new Color(0, 0, 0, 1));
        _full = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapFull" };
        _full.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0), new Vector3(1, -1, 0) };
        _full.colors32 = new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
        _full.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        _full.bounds = new Bounds(Vector3.zero, Vector3.one * 1e5f);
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
        World.SnowTick();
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

    // The theme: by day the map in its own colours with pale chrome; by night a dim navy map with dark chrome.
    public static float Night;
    // A veil laid over the drawn map (cheap: no redraw): none by day, sinking it into navy by night.
    public static Color Veil => Color.Lerp(new Color(0.03f, 0.05f, 0.12f, 0f), new Color(0.03f, 0.05f, 0.12f, 0.52f), Night);
    // Panels, badges and buttons, and the text and lines on them.
    public static Color Chrome => Color.Lerp(new Color(0.94f, 0.95f, 0.96f, 0.94f), new Color(0.07f, 0.08f, 0.11f, 0.92f), Night);
    public static Color ChromeHover => Color.Lerp(new Color(0.82f, 0.84f, 0.87f, 0.97f), new Color(0.2f, 0.22f, 0.27f, 0.95f), Night);
    public static Color Ink => Color.Lerp(new Color(0.13f, 0.14f, 0.16f, 1), Color.white, Night);
    public static Color Edge => Color.Lerp(new Color(1, 1, 1, 0.9f), new Color(0.75f, 0.8f, 0.95f, 0.35f), Night);
    // Lines and text drawn straight over the map (scale bar).
    public static Color OverMap => new Color(1, 1, 1, 0.85f);

    // For testing: a fixed hour for the tint (-1: the game's).
    public static float Hour = -1;
    public static void Refresh() => _nextTint = 0;

    static readonly Matrix4x4 Lowered = Matrix4x4.Translate(new Vector3(0, -2.5f, 0));

    // One frame of the map: the island underneath, the near chunks, builds and the overlay (route), all from one view.
    // `xray`: the ground around the player, laid over what covers them; `builds`: false hides what players built;
    // `zones`: the areas other mods marked out.
    public static void Draw(RenderTexture rt, Matrix4x4 view, Matrix4x4 proj, bool near, Mesh overlay, Mesh xray = null, bool builds = true, Mesh zones = null)
    {
        if (!Ready() || !rt) return;
        _sw.Restart();
        var tint = Tint.linear;
        _solid.SetColor("_Color", tint);
        _overlay.SetColor("_Color", Color.white);
        _leaf.SetColor("_Color", tint);
        _xray.SetColor("_Color", tint);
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
                if (builds && Builds.TryGet(c.Key, out var b) && b) cb.DrawMesh(b, Matrix4x4.identity, _solid, 0, 0);
            }
            // Trees last: their leaves blend over the ground and builds already there.
            foreach (var c in Chunks.Visible)
                if (c.Wood && c.Wood.vertexCount > 0) cb.DrawMesh(c.Wood, Matrix4x4.identity, _leaf, 0, 0);
        }
        else if (builds)
            foreach (var b in Builds.Meshes)
                if (b) cb.DrawMesh(b, Matrix4x4.identity, _solid, 0, 0);
        if (zones && zones.vertexCount > 0) cb.DrawMesh(zones, Matrix4x4.identity, _overlay, 0, 0);
        if (xray && xray.vertexCount > 0) cb.DrawMesh(xray, Matrix4x4.identity, _xray, 0, 0);
        if (overlay && overlay.vertexCount > 0) cb.DrawMesh(overlay, Matrix4x4.identity, _overlay, 0, 0);
        cb.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
        cb.DrawMesh(_full, Matrix4x4.identity, _fix, 0, 0);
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
        if (_leaf) Object.Destroy(_leaf);
        if (_xray) Object.Destroy(_xray);
        if (_fix) Object.Destroy(_fix);
        if (_full) Object.Destroy(_full);
        if (Xray.Mesh) Object.Destroy(Xray.Mesh);
        Zones.Dispose();
    }
}

// What covers the player on the minimap is seen through: the ground around them is laid back over it, most at the
// middle and fading out to the rim, rebuilt only as they move.
public static class Xray
{
    public static Mesh Mesh;
    const int G = 18;
    static Vector3 _at;
    static float _r, _alpha = -1;
    static Color32[] _base, _cols;
    static float[] _w;

    public static Mesh Get(Vector3 p, float r, float alpha)
    {
        if (alpha <= 0.004f) return null;
        if (!Mesh || _base == null || (p - _at).sqrMagnitude > 0.16f || Mathf.Abs(r - _r) > r * 0.05f) Build(p, r);
        if (_base == null) return null;
        if (Mathf.Abs(alpha - _alpha) > 0.002f)
        {
            _alpha = alpha;
            for (var i = 0; i < _base.Length; i++)
            {
                var c = _base[i];
                c.a = (byte)(255 * _w[i] * alpha);
                _cols[i] = c;
            }
            Mesh.colors32 = _cols;
        }
        return Mesh;
    }

    static void Build(Vector3 p, float r)
    {
        _at = p;
        _r = r;
        _alpha = -1;
        var outer = r * 1.7f;
        var n = (G + 1) * (G + 1);
        var v = new Vector3[n];
        _base = new Color32[n];
        _cols = new Color32[n];
        _w = new float[n];
        for (var j = 0; j <= G; j++)
            for (var i = 0; i <= G; i++)
            {
                var k = j * (G + 1) + i;
                float x = p.x - outer + 2 * outer * i / G, z = p.z - outer + 2 * outer * j / G;
                var d = Mathf.Sqrt((x - p.x) * (x - p.x) + (z - p.z) * (z - p.z));
                if (Chunks.Sample(x, z, out var y, out var col))
                {
                    var t = World.C01((d - r) / (outer - r));
                    _w[k] = 1 - t * t * (3 - 2 * t);
                }
                else { y = World.H(x, z); col = default; _w[k] = 0; }
                v[k] = World.V(x, y, z);
                _base[k] = col;
            }
        var tris = new int[G * G * 6];
        var q = 0;
        for (var j = 0; j < G; j++)
            for (var i = 0; i < G; i++)
            {
                int a = j * (G + 1) + i, b = a + 1, c = a + G + 1, e = c + 1;
                tris[q++] = a; tris[q++] = c; tris[q++] = e;
                tris[q++] = a; tris[q++] = e; tris[q++] = b;
            }
        if (!Mesh) Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, name = "MinimapXray" };
        Mesh.Clear();
        Mesh.vertices = v;
        Mesh.colors32 = _cols;
        Mesh.triangles = tris;
        Mesh.RecalculateBounds();
    }
}
