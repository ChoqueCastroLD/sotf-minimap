using System.Globalization;
using System.Reflection;
using RedLoader;
using RedLoader.Preferences;
using SonsSdk;
using SonsSdk.Attributes;
using SUI;
using TheForest.Utils;

namespace Minimap;

public class MinimapMod : SonsMod, ICustomSaveable<MapData>
{
    // Only on the official RedLoader (OfficialLoader.cs): on Modstoke the mod is not registered at all.
    protected override void OnPreSupportModule() => OfficialLoader.Check("Modern UI");

    public string Name => "Minimap";
    public bool IncludeInPlayerSave => false;
    public MapData Save() => Store.Save();
    public void Load(MapData data) => Store.Load(data);

    protected override void OnInitializeMod()
    {
        if (OfficialLoader.Missing) return;
        Config.Init();
    }

    protected override void OnSdkInitialized()
    {
        if (OfficialLoader.Missing) return;
        SettingsRegistry.CreateSettings(this, null, typeof(Config));
        Config.Key.Notify(() => Core.Safe(Hud.Tap));
        SonsSaveTools.Register(this);
        Core.Boot();
    }

    static float F(string a, float d) => float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : d;

    [DebugCommand("minimap_reveal")]
    static void Reveal(string a) => Fog.RevealAll();

    [DebugCommand("minimap_fog_reset")]
    static void FogReset(string a) => Fog.Reset();

    [DebugCommand("minimap_stats")]
    static void Stats(string a) => Core.Log(Hud.StatsLine() + $" fog={Fog.Found} tiles={Island.Tiles.Count} trees={Trees.Ready}");

    [DebugCommand("minimap_trees")]
    static void TreesDebug(string a)
    {
        var p = TheForest.Utils.LocalPlayer.Transform.position;
        var list = Trees.In(Chunks.KeyAt(p.x, p.z));
        if (list == null) { Core.Log("no trees here"); return; }
        int seen = 0, standing = 0;
        foreach (var i in list) { if (Fog.SeenAt(Trees.Pos[i].x, Trees.Pos[i].z)) seen++; if (Trees.Standing(i)) standing++; }
        Core.Log($"chunk trees {list.Count} seen {seen} standing {standing}; " + string.Join(" | ", list.Take(5).Select(i => { var k = Trees.KindIx[i] >= 0 ? Trees.Kinds[Trees.KindIx[i]] : null; return $"{Trees.Pos[i]:F0} s={Trees.Scale[i]:F2} k={(k == null ? "-" : $"{k.H:F0}/{k.R:F1}")} d={Vector3.Distance(Trees.Pos[i], p):F0}"; })));
    }

    [DebugCommand("minimap_show")]
    static void Show(string a) => Hud.Tap();

    // minimap_waypoint x z: places our waypoint (no arguments: removes it).
    [DebugCommand("minimap_waypoint")]
    static void Wp(string a)
    {
        var p = (a ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 2) { Waypoints.Remove(); return; }
        Waypoints.Set(new Vector3(F(p[0], 0), 0, F(p[1], 0)));
    }

    // minimap_tune: list every number; minimap_tune <name> <value> to change one live.
    [DebugCommand("minimap_tune")]
    static void Tune(string a)
    {
        var parts = (a ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var fields = new[] { typeof(Hud), typeof(FullMap), typeof(Fog), typeof(World), typeof(Render) }
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static)).Where(f => !f.IsLiteral && !f.IsInitOnly && (f.FieldType == typeof(float) || f.FieldType == typeof(Color))).ToList();
        if (parts.Length < 2)
        {
            foreach (var f in fields) Core.Log($"{f.DeclaringType.Name}.{f.Name} = {f.GetValue(null)}");
            return;
        }
        var field = fields.FirstOrDefault(f => string.Equals(f.Name, parts[0], StringComparison.OrdinalIgnoreCase));
        if (field == null) { Core.Log("no such number: " + parts[0]); return; }
        if (field.FieldType == typeof(float)) field.SetValue(null, F(parts[1], 0));
        else if (parts.Length >= 4) field.SetValue(null, new Color(F(parts[1], 0), F(parts[2], 0), F(parts[3], 0)));
        Core.Log($"{field.Name} = {field.GetValue(null)}");
        Render.Refresh();
        World.PaletteChanged();
        Hud.Init();
        Chunks.Clear();
        Island.Rebuild();
    }
}

public class MapData
{
    public int Version = 1;
    public int BW, BH;
    public string Fog;
    // The team's markers (Places.Save).
    public string Places;
}

static class Store
{
    static MapData _pending;

    public static MapData Save()
    {
        var d = new MapData();
        if (Core.Client || !Fog.Ready) return d;
        d.BW = Fog.BW;
        d.BH = Fog.BH;
        d.Fog = Fog.Save();
        d.Places = Places.Save();
        return d;
    }

    public static void Load(MapData data)
    {
        // The host's map wins: a client learns it over the network.
        if (Core.Client || data == null) return;
        _pending = data;
        if (Core.InGame) Apply();
    }

    public static void Apply()
    {
        var d = _pending;
        _pending = null;
        if (d == null || Core.Client) return;
        Fog.Load(d.Fog, d.BW, d.BH);
        Places.Load(d.Places);
    }
}

public static class Config
{
    public static ConfigCategory Category;
    public static ConfigEntry<string> ModeEntry;
    public static ConfigEntry<bool> FogEntry;
    public static ConfigEntry<float> SizeEntry;
    public static ConfigEntry<bool> IconsEntry, BuildsEntry, BarsEntry, BlueprintEntry, MenusEntry, PauseBarEntry;
    // The pause map list's state (not in the settings menu).
    public static ConfigEntry<string> HiddenEntry, HiddenCatsEntry, ClosedEntry, LitEntry;
    public static KeybindConfigEntry Key;
    static readonly string[] Modes = { "When useful", "Always", "Off" };

    public static bool Off => ModeEntry?.Value == "Off";
    // Set when a menu hook couldn't be applied (Core.Patch): the game's own menus until the next start.
    public static bool MenusBroken;
    public static bool Menus => !MenusBroken && (MenusEntry == null || MenusEntry.Value);
    public static bool PauseBar => PauseBarEntry == null || PauseBarEntry.Value;
    public static bool Always => ModeEntry?.Value == "Always";

    public static void Init()
    {
        Category = ConfigSystem.CreateFileCategory("Minimap", "Modern UI", "Minimap.cfg");
        ModeEntry = Category.CreateEntry("mode", "When useful", "Minimap", "When useful: shows while you move fast, follow a waypoint or find new ground, and when you press the key. Always: stays on screen. Off: no minimap or pause map.");
        ModeEntry.SetOptions(new[] { "When useful", "Always", "Off" });
        SizeEntry = Category.CreateEntry("size", 290f, "Size", "Size of the minimap.");
        SizeEntry.SetRange(200, 420);
        SizeEntry.OnValueChanged.Subscribe((_, v) => { Hud.Size = v; if (Core.InGame) Hud.Init(); });
        FogEntry = Category.CreateEntry("fog", true, "Fog of war", "Unexplored ground is dark until someone has been near it.");
        FogEntry.OnValueChanged.Subscribe((_, v) => { Fog.Off = !v; Chunks.FogDirtyAll(); Island.FogDirtyAll(); Builds.FogDirtyAll(); });
        Key = Category.CreateKeybindEntry("key", EInputKey.n, "Show minimap", "Tap: show the minimap for a few seconds. Double tap: keep it on (or let it hide again).");
        IconsEntry = Category.CreateEntry("icons", true, "Map icons", "GPS places, vehicles, companions and the team's markers on the minimap.");
        IconsEntry.OnValueChanged.Subscribe((_, v) => { Hud.HideIcons = !v; Hud.Dirty(); FullMap.Faces(); });
        BuildsEntry = Category.CreateEntry("builds", true, "Structures", "What players built, on the minimap.");
        BuildsEntry.OnValueChanged.Subscribe((_, v) => { Hud.HideBuilds = !v; Hud.Dirty(); FullMap.Faces(); });
        ModeEntry.OnValueChanged.Subscribe((_, _) => FullMap.Faces());
        BarsEntry = Category.CreateEntry("vitals_bars", true, "Vitals bars", "Replace the game's round vitals gauge and the GPS tracker's round map with slim bars and badges in the bottom-right corner (the Modern Minimap takes the GPS map's place).");
        BarsEntry.OnValueChanged.Subscribe((_, v) => Bars.On = v);
        BlueprintEntry = Category.CreateEntry("hide_blueprint_list", true, "Hide blueprint gather list", "Hide the list of items still to gather (\"Gather Sticks 1/24\") that the game shows at the left of the screen while a blueprint is placed.");
        BlueprintEntry.OnValueChanged.Subscribe((_, v) => BlueprintList.Hide = v);
        MenusEntry = Category.CreateEntry("modern_menus", true, "Modern menus", "The title screen, its pages (single player, multiplayer, servers, saves, settings, mods), the loading screen and the game's pop-ups in the Modern UI style. Takes effect after restarting the game.");
        PauseBarEntry = Category.CreateEntry("pause_bar", true, "Pause bar", "The pause menu as a bar across the top of the map (tabs, day and time, Q / E to switch). Off: the game's buttons at the bottom.");
        HiddenEntry = Category.CreateEntry("list_hidden", "", "Hidden", "", true, false, null);
        HiddenCatsEntry = Category.CreateEntry("list_hidden_groups", "", "Hidden groups", "", true, false, null);
        ClosedEntry = Category.CreateEntry("list_folded", "", "Folded groups", "", true, false, null);
        LitEntry = Category.CreateEntry("list_highlighted", "", "Highlighted", "", true, false, null);
        Hud.Size = SizeEntry.Value;
        Fog.Off = !FogEntry.Value;
        Hud.HideIcons = !IconsEntry.Value;
        Hud.HideBuilds = !BuildsEntry.Value;
        Bars.On = BarsEntry.Value;
        BlueprintList.Hide = BlueprintEntry.Value;
        Legend.Load();
    }

    // The pause map's buttons: switch what the minimap shows, and how often it shows.
    public static void SetIcons(bool show) { IconsEntry.Value = show; Save(); }
    public static void SetBuilds(bool show) { BuildsEntry.Value = show; Save(); }

    public static void NextMode()
    {
        var i = Array.IndexOf(Modes, ModeEntry.Value);
        ModeEntry.Value = Modes[(i + 1) % Modes.Length];
        Save();
    }

    public static void Save()
    {
        try { Category.SaveToFile(false); }
        catch (Exception e) { Core.Err(e); }
    }
}
