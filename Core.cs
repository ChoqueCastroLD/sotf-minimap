using Bolt;
using RedLoader;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Utils;

namespace Minimap;

public static class Core
{
    public static bool InGame;
    public static bool Online => BoltNetwork.isRunning;
    public static bool Client => BoltNetwork.isClient;
    public static bool Host => !Client;
    static HarmonyLib.Harmony _h;
    static LemonAction _upd;
    static LemonAction<ESonsScene> _scene;
    static LemonAction<Sons.Gui.PauseMenu> _paused, _resumed;
    static readonly HashSet<string> Seen = new();
    static float _enterAt = -1;

    public static void Boot()
    {
        if (AppDomain.CurrentDomain.GetData("minimap.stop") is Action old) try { old(); } catch (Exception e) { RLog.Error(e); }
        _h = new HarmonyLib.Harmony("minimap");
        Patch();
        Packets.Register(Net.Event);
        _upd = () => Safe(Tick);
        _scene = s => { if (s != ESonsScene.Game) Leave(); if (s == ESonsScene.Title) Title.Enter(); else Title.Leave(); };
        _paused = _ => Safe(FullMap.Open);
        _resumed = _ => Safe(FullMap.Close);
        GlobalEvents.OnUpdate.Subscribe(_upd);
        SdkEvents.OnSonsSceneInitialized.Subscribe(_scene);
        SdkEvents.OnPauseMenuOpened.Subscribe(_paused);
        SdkEvents.OnPauseMenuClosed.Subscribe(_resumed);
        AppDomain.CurrentDomain.SetData("minimap.stop", (Action)Stop);
        // The first title screen may already be up when the mod loads.
        Title.Enter();
    }

    // Each hook class on its own, so one that no longer fits the game doesn't stop the others (PatchAll gives up at the
    // first). If a menu hook fails, the game keeps its own menus this session: a restyled title screen missing some of
    // its hooks has no buttons.
    static void Patch()
    {
        if (PatchEach() || !Config.Menus) return;
        Config.MenusBroken = true;
        Log("a menu hook failed (error above): the game's own menus this session");
        _h.UnpatchSelf();
        PatchEach();
    }

    // False when one of the menu hooks failed.
    static bool PatchEach()
    {
        var menus = true;
        // (Like PatchAll: types that fail to load are left out instead of stopping everything.)
        foreach (var t in HarmonyLib.AccessTools.GetTypesFromAssembly(typeof(Core).Assembly))
        {
            try { _h.CreateClassProcessor(t).Patch(); }
            catch (Exception e)
            {
                Err(e);
                if (t.DeclaringType == typeof(UiHooks)) menus = false;
            }
        }
        return menus;
    }

    static void Stop()
    {
        Leave();
        Title.Leave();
        GlobalEvents.OnUpdate.Unsubscribe(_upd);
        SdkEvents.OnSonsSceneInitialized.Unsubscribe(_scene);
        SdkEvents.OnPauseMenuOpened.Unsubscribe(_paused);
        SdkEvents.OnPauseMenuClosed.Unsubscribe(_resumed);
        Packets.Unregister(Net.Event);
        _h?.UnpatchSelf();
        Render.Dispose();
    }

    public static void Log(object o) => RLog.Msg("[Minimap] " + o);

    public static void Err(Exception e)
    {
        if (Seen.Add(e.Message)) RLog.Error("[Minimap] " + e);
    }

    public static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Err(e); }
    }

    static void Tick()
    {
        Title.Tick();
        Loading.Tick();
        if (!InGame)
        {
            if (!LocalPlayer.IsInWorld || !LocalPlayer.Transform || !Terrain.activeTerrain) { _enterAt = -1; return; }
            // A moment after the world is there, so structures and trees have been placed.
            if (_enterAt < 0) _enterAt = Time.unscaledTime + 2;
            if (Time.unscaledTime >= _enterAt) Enter();
            return;
        }
        if (!LocalPlayer.Transform) return;
        Bars.Tick();
        Fog.Tick();
        Chunks.Tick();
        Builds.Tick();
        Hud.Tick();
        FullMap.Tick();
        Shift.Tick();
        Net.Tick();
    }

    static void Enter()
    {
        InGame = true;
        _enterAt = -1;
        World.Init();
        Fog.Init();
        Safe(Store.Apply);
        Safe(Trees.Build);
        Safe(Builds.Init);
        Safe(Island.Build);
        Safe(Hud.Init);
        if (Online) Safe(Net.Hello);
        Log($"world {World.Min} size {World.Size} sea {World.Sea:F1}");
    }

    static void Leave()
    {
        _enterAt = -1;
        if (!InGame) return;
        InGame = false;
        Shift.Restore();
        Bars.Clear();
        FullMap.Clear();
        Hud.Clear();
        Chunks.Clear();
        Builds.Clear();
        Trees.Clear();
        Island.Clear();
        Fog.Clear();
        Waypoints.Clear();
        Marks.Clear();
        Places.Clear();
        Zones.Clear();
        Legend.Forget();
    }

    public static ulong Me => Online && LocalPlayer.Transform && LocalPlayer.Transform.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 1;

    public static ulong IdOf(GameObject p) => p && p.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 0;
}
