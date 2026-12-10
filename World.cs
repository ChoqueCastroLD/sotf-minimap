using Sons.Physics;

namespace Minimap;

// The island: its bounds, heights and water, and the colours the map paints it with.
public static class World
{
    public static Terrain T;
    public static Vector2 Min, Size;
    public static float Sea, Top, SnowLine;
    // Map light from the north-west and a little above, like a printed relief map.
    static readonly Vector3 Light = new Vector3(-0.55f, 1.1f, 0.6f).normalized;

    public static void Init()
    {
        T = Terrain.activeTerrain;
        var d = T.terrainData;
        var o = T.transform.position;
        Min = new Vector2(o.x, o.z);
        _y0 = o.y;
        Size = new Vector2(d.size.x, d.size.z);
        Sea = WaterUtilities.GetSeaLevel();
        Top = o.y + d.size.y;
        SnowLine = MeasureSnow() ?? o.y + 540;
        Winter = IsWinter();
    }

    // Where the snow starts now: the game's own snow height (lower in winter), found by halving.
    public static float? MeasureSnow()
    {
        try
        {
            var m = Sons.Atmosphere.SnowHeightManager.Instance;
            if (!m) return null;
            float lo = Sea, hi = Top;
            if (m.GetSnowDepthAtHeight(hi) <= 0.02f) return Top + 100;
            for (var i = 0; i < 14; i++)
            {
                var mid = (lo + hi) * 0.5f;
                if (m.GetSnowDepthAtHeight(mid) > 0.02f) hi = mid;
                else lo = mid;
            }
            return hi;
        }
        catch { return null; }
    }

    // Checked now and then: when the snow line moved (the seasons, a snowfall) or winter came or went, the map is
    // painted again. Snow comes in over a minute or so, so it is checked every 10 s.
    static float _nextSnow;
    public static bool Winter;
    public static void SnowTick()
    {
        if (Time.unscaledTime < _nextSnow) return;
        _nextSnow = Time.unscaledTime + 10;
        var winter = IsWinter();
        if (MeasureSnow() is not { } h) h = SnowLine;
        if (winter == Winter && Mathf.Abs(h - SnowLine) < 12 && !(h <= Sea + 1 && SnowLine > Sea + 1)) return;
        Core.Log($"snow line {SnowLine:F0} -> {h:F0} winter={winter}");
        SnowLine = h;
        Winter = winter;
        Chunks.Clear();
        Island.Rebuild();
        Hud.Dirty();
        FullMap.Dirty();
    }

    static bool IsWinter()
    {
        try { return Sons.Atmosphere.SeasonsManager.ActiveSeason == Sons.Atmosphere.SeasonsManager.Season.Winter; }
        catch { return false; }
    }

    static float _y0;
    public static float H(float x, float z) => T ? T.SampleHeight(new Vector3 { x = x, z = z }) + _y0 : 0;

    public static bool Inside(float x, float z) => x >= Min.x && z >= Min.y && x <= Min.x + Size.x && z <= Min.y + Size.y;

    // The water surface over a point of ground, if there is a lake or river there (the sea is below Sea level).
    public static bool Lake(float x, float h, float z, out float surface)
    {
        surface = h;
        try
        {
            var depth = WaterUtilities.WorldPositionDepthInWater(new Vector3(x, h + 0.25f, z), true);
            if (depth <= 0.05f) return false;
            surface = h + 0.25f + depth;
            return true;
        }
        catch { return false; }
    }

    // --- palette (sRGB; Lit() turns a colour into the linear value the map's render texture expects) ---
    public static Color DeepSea = new(0.16f, 0.36f, 0.55f), ShallowSea = new(0.28f, 0.56f, 0.70f), LakeWater = new(0.25f, 0.50f, 0.68f);
    public static Color Sand = new(0.86f, 0.80f, 0.60f), GrassLow = new(0.50f, 0.66f, 0.35f), GrassHigh = new(0.42f, 0.55f, 0.33f);
    public static Color Forest = new(0.36f, 0.40f, 0.25f), Rock = new(0.58f, 0.56f, 0.53f), Snow = new(0.94f, 0.95f, 0.97f);
    public static Color Conifer = new(0.17f, 0.42f, 0.27f), Broadleaf = new(0.38f, 0.60f, 0.24f);
    // Under snow: woods read as dark green-grey through the white, conifers keep snow on their branches, broadleaf trees
    // are bare, and lakes are frozen over in winter.
    public static Color SnowForest = new(0.52f, 0.60f, 0.56f), SnowConifer = new(0.42f, 0.55f, 0.50f), BareBroadleaf = new(0.62f, 0.60f, 0.58f);
    public static Color Ice = new(0.74f, 0.84f, 0.92f);
    public static Color LakeColour => Winter ? Ice : LakeWater;
    public static Color TreeColour(bool cone, float y) => y > SnowLine ? (cone ? SnowConifer : BareBroadleaf) : cone ? Conifer : Broadleaf;
    public static Color Wood = new(0.86f, 0.64f, 0.40f), Built = new(0.92f, 0.82f, 0.64f), BuildEdge = new(0.20f, 0.14f, 0.09f);
    public static Color Veil = new(0.075f, 0.08f, 0.095f);
    public static float VeilAmount = 0.95f;

    // The hot paths below (thousands of triangles a chunk) use plain float maths: in this game every call into a
    // Unity struct method (Vector3.Cross, Color.Lerp, Color.linear, Mathf.Clamp01...) crosses into native code.
    public static float C01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

    public static Color Mix(Color a, Color b, float t)
    {
        t = C01(t);
        return new Color { r = a.r + (b.r - a.r) * t, g = a.g + (b.g - a.g) * t, b = a.b + (b.b - a.b) * t, a = 1 };
    }

    public static Color Ground(float h, Vector3 n, float trees)
    {
        var snowy = h > SnowLine;
        if (n.y < (snowy ? 0.66f : 0.72f)) return Rock;
        // Snow down to the shore covers the beach as well, all but the wet strip at the water.
        if (h < Sea + 2.2f && !(snowy && h > Sea + 0.6f)) return Sand;
        if (snowy)
        {
            var s = Mix(Rock, Snow, C01((h - SnowLine) / 12f) * C01((n.y - 0.66f) * 8));
            return trees > 0 ? Mix(s, SnowForest, trees * 0.8f) : s;
        }
        var c = Mix(GrassLow, GrassHigh, (h - Sea) / 300f);
        if (n.y < 0.82f) c = Mix(c, Rock, (0.82f - n.y) * 6);
        return Mix(c, Forest, trees);
    }

    static readonly byte[] _lin = MakeLin();
    static byte[] MakeLin()
    {
        var t = new byte[1024];
        for (var i = 0; i < t.Length; i++)
        {
            var v = i / 1023.0;
            var l = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            t[i] = (byte)Math.Round(l * 255);
        }
        return t;
    }

    // sRGB 0..1 to a linear byte (the map's render texture is linear).
    public static byte Lin(float v) => _lin[(int)(C01(v) * 1023 + 0.5f)];

    public static Color32 Lin(Color c) => new() { r = Lin(c.r), g = Lin(c.g), b = Lin(c.b), a = 255 };

    public static Color32 Lit(Color c, Vector3 n, float shade = 0.4f)
    {
        var k = 1 - shade + shade * C01((n.x * Light.x + n.y * Light.y + n.z * Light.z) * 1.1f);
        return new Color32 { r = Lin(c.r * k), g = Lin(c.g * k), b = Lin(c.b * k), a = 255 };
    }

    public static Color32 Fogged(Color32 c)
    {
        // Unexplored: no colour, only a faint trace of the relief's light and shade on a dark veil.
        var lum = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f) * (1 - VeilAmount) * 0.6f;
        _veil ??= Lin(Veil);
        var v = _veil.Value;
        return new Color32 { r = (byte)Math.Min(255, v.r + lum), g = (byte)Math.Min(255, v.g + lum), b = (byte)Math.Min(255, v.b + lum), a = 255 };
    }

    static Color32? _veil;
    public static void PaletteChanged() => _veil = null;

    // Plain-float vector helpers for the same reason.
    public static Vector3 V(float x, float y, float z) => new() { x = x, y = y, z = z };

    public static Vector3 UpNormal(Vector3 a, Vector3 b, Vector3 d)
    {
        float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = d.x - a.x, vy = d.y - a.y, vz = d.z - a.z;
        float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
        var l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (l < 1e-6f) return V(0, 1, 0);
        if (ny < 0) l = -l;
        return V(nx / l, ny / l, nz / l);
    }
}
