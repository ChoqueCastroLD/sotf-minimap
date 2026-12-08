using Sons.Gameplay.GPS;

namespace Minimap;

// Markers players put on the map themselves (a name, a colour and one of the GPS's own icons), shared by the whole
// team. The host keeps the list (saved with the game) and passes every change on; a client asks the host.
public sealed class Place
{
    public uint Id;
    public string Name = "";
    public int Col, Icon;
    public Vector3 Pos;
}

public static class Places
{
    public static readonly List<Place> All = new();
    // The same markers as GPS marks, for drawing with the rest.
    public static readonly List<Marks.Mark> Pins = new();
    public static int Version;

    public static readonly Color[] Colors =
    {
        new(1f, 0.78f, 0.18f), new(1f, 0.5f, 0.2f), new(0.95f, 0.3f, 0.3f), new(1f, 0.45f, 0.75f),
        new(0.7f, 0.5f, 1f), new(0.35f, 0.6f, 1f), new(0.3f, 0.85f, 0.95f), new(0.45f, 0.9f, 0.45f), new(0.92f, 0.92f, 0.9f),
    };

    public static Color ColorOf(Place p) => Colors[Mathf.Clamp(p.Col, 0, Colors.Length - 1)];

    public static Place Find(uint id) => All.FirstOrDefault(p => p.Id == id);

    // A new marker where asked, named after how many there are.
    public static Place Add(Vector3 at)
    {
        at.y = Mathf.Max(World.H(at.x, at.z), World.Sea);
        uint id;
        do id = (uint)UnityEngine.Random.Range(1, int.MaxValue); while (Find(id) != null);
        var n = 1;
        while (All.Any(p => p.Name == "Marker " + n)) n++;
        var icons = Icons;
        var place = new Place { Id = id, Name = "Marker " + n, Col = All.Count % Colors.Length, Icon = icons.Count > 0 ? icons[0]._id : 0, Pos = at };
        Put(place);
        Net.SendPlace(place, true);
        return place;
    }

    // Changed here (name, colour, icon): drawn at once, and sent on.
    public static void Changed(Place p, bool send)
    {
        Rebuild();
        if (send) Net.SendPlace(p, true);
    }

    public static void Delete(Place p)
    {
        if (!All.Remove(p)) return;
        Rebuild();
        Net.SendPlace(p, false);
    }

    // From the network: added, changed or removed.
    public static void Heard(Place p, bool on)
    {
        var old = Find(p.Id);
        if (!on)
        {
            if (old != null) All.Remove(old);
        }
        else if (old != null)
        {
            old.Name = p.Name; old.Col = p.Col; old.Icon = p.Icon; old.Pos = p.Pos;
        }
        else All.Add(p);
        Rebuild();
        Legend.Edited(p.Id, on);
    }

    static void Put(Place p)
    {
        All.Add(p);
        Rebuild();
    }

    public static void Clear()
    {
        All.Clear();
        Pins.Clear();
        Version++;
    }

    public static void Rebuild()
    {
        Pins.Clear();
        foreach (var p in All)
        {
            var d = IconData(p.Icon);
            Pins.Add(new Marks.Mark
            {
                Fixed = true,
                Pos = p.Pos,
                Icon = d?._icon,
                Outline = d?._iconOutline,
                Col = Color.white,
                Bg = ColorOf(p),
                Pin = true,
                RangeSqr = -1,
                Name = p.Name,
                Cat = "Waypoints",
                Key = "M:" + p.Id,
            });
        }
        Version++;
        Hud.Dirty();
        FullMap.Dirty();
    }

    // --- the GPS's own icons (those it lets players pick for their trackers) ---

    static readonly List<GPSLocatorIcons.IconData> _icons = new();
    static float _nextLook;

    public static List<GPSLocatorIcons.IconData> Icons
    {
        get
        {
            if (_icons.Count > 0 || Time.unscaledTime < _nextLook) return _icons;
            _nextLook = Time.unscaledTime + 5;
            try
            {
                foreach (var set in Resources.FindObjectsOfTypeAll<GPSLocatorIcons>())
                {
                    if (!set || set._iconDataList == null) continue;
                    foreach (var d in set._iconDataList)
                        if (d != null && d._icon && d._allowedCustomGpsChoice && !_icons.Exists(o => o._id == d._id)) _icons.Add(d);
                    if (_icons.Count > 0) break;
                }
            }
            catch (Exception e) { Core.Err(e); }
            return _icons;
        }
    }

    public static GPSLocatorIcons.IconData IconData(int id)
    {
        var list = Icons;
        foreach (var d in list) if (d._id == id) return d;
        return list.Count > 0 ? list[0] : null;
    }

    // --- saved with the game: one line per marker ---

    public static string Save() => string.Join("\n", All.Select(p => string.Join("|",
        p.Id.ToString(), Clean(p.Name), p.Col.ToString(), p.Icon.ToString(),
        F(p.Pos.x), F(p.Pos.y), F(p.Pos.z))));

    public static void Load(string s)
    {
        All.Clear();
        if (!string.IsNullOrEmpty(s))
            foreach (var line in s.Split('\n'))
            {
                var f = line.Split('|');
                if (f.Length < 7 || !uint.TryParse(f[0], out var id)) continue;
                All.Add(new Place
                {
                    Id = id, Name = f[1], Col = int.TryParse(f[2], out var c) ? c : 0, Icon = int.TryParse(f[3], out var i) ? i : 0,
                    Pos = new Vector3(P(f[4]), P(f[5]), P(f[6])),
                });
            }
        Rebuild();
    }

    public static string Clean(string name)
    {
        name = (name ?? "").Replace("|", "").Replace("\n", "").Replace("\r", "").Trim();
        return name.Length > 24 ? name[..24] : name;
    }

    static string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    static float P(string s) => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
}
