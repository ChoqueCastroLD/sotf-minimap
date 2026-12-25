using System.Reflection;
using HarmonyLib;
using Sons.Gui.Input;
using Sons.Gui.Options;
using Sons.Input;

namespace Minimap;

// The game's own moments the restyled title and options screens follow, so nothing has to be looked for: they are
// built when the game enables its screen (before that frame is drawn) and updated when the game changes something.
public static class UiHooks
{
    // For the test harness, which loads these on their own.
    public static void Patch(HarmonyLib.Harmony h)
    {
        foreach (var t in typeof(UiHooks).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            h.CreateClassProcessor(t).Patch();
    }

    [HarmonyPatch(typeof(InputActionMapState), nameof(InputActionMapState.OnEnable))]
    static class TitleShown
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(InputActionMapState __instance)
        {
            if (__instance.name == "TitleMenu") Core.Safe(Title.Shown);
        }
    }

    [HarmonyPatch(typeof(InputActionMapState), nameof(InputActionMapState.OnDisable))]
    static class TitleHidden
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(InputActionMapState __instance)
        {
            if (__instance.name == "TitleMenu") Core.Safe(Title.Gone);
        }
    }

    // The game's pop-ups on the title screen (single player / multiplayer choices, the save lists) open and close.
    [HarmonyPatch(typeof(InputGamepadMenuHelper), nameof(InputGamepadMenuHelper.OnEnable))]
    static class MenuShown
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(InputGamepadMenuHelper __instance)
        {
            Title.Changed();
            Core.Safe(() => Options.MenuShown(__instance));
            // (The game's one pop-up dialog: its helper is a child of it.)
            Core.Safe(() =>
            {
                if (__instance.GetComponentInParent<Sons.Gui.DynamicModalDialogGui>() is { } m) Options.ModalShown(m);
            });
        }
    }

    // A save's slot set up: which save it is.
    [HarmonyPatch]
    static class SlotSet
    {
        static bool Prepare() => Config.Menus;

        static IEnumerable<MethodBase> TargetMethods() =>
            typeof(Sons.Gui.SavedSlot).GetMethods().Where(m => m.Name == nameof(Sons.Gui.SavedSlot.Setup) && m.DeclaringType == typeof(Sons.Gui.SavedSlot));

        static void Postfix(Sons.Gui.SavedSlot __instance, object[] __args) =>
            Core.Safe(() =>
            {
                // (Its save's number, the one whole number among the arguments.)
                foreach (var a in __args)
                    if (a is int or uint or long) { Options.SlotSet(__instance, Convert.ToInt64(a)); return; }
            });
    }

    // A save list (re)made its slots.
    [HarmonyPatch(typeof(Sons.Gui.LoadMenu), nameof(Sons.Gui.LoadMenu.SetupSlots))]
    static class SlotsMade
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(Sons.Gui.LoadMenu __instance) => Core.Safe(() => Options.SlotsMade(__instance));
    }

    [HarmonyPatch(typeof(InputGamepadMenuHelper), nameof(InputGamepadMenuHelper.OnDisable))]
    static class MenuHidden
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Title.Changed();
    }

    // RedLoader's mod list and mod settings open and close over the title screen.
    [HarmonyPatch]
    static class ModPanel
    {
        static bool Prepare() => Config.Menus;

        static IEnumerable<MethodBase> TargetMethods() =>
            typeof(SUI.SUI).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(SUI.SUI.TogglePanel));

        static void Postfix(string id)
        {
            Title.Changed();
            if (id == "ModListPanel") Core.Safe(Options.ModsToggled);
        }
    }

    // A mod's settings opened and closed over the mod list.
    [HarmonyPatch(typeof(SonsGameManager.ModSettingsUi), nameof(SonsGameManager.ModSettingsUi.Open), typeof(string))]
    static class ModSettingsOpened
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(string id) => Core.Safe(() => Options.ModSettingsOpened(id));
    }

    // (The one without arguments: other copies of SonsSdk have a second Close, which made a bare name ambiguous.)
    [HarmonyPatch(typeof(SonsGameManager.ModSettingsUi), nameof(SonsGameManager.ModSettingsUi.Close), new Type[0])]
    static class ModSettingsClosed
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Core.Safe(Options.ModSettingsClosed);
    }

    // Buttons other mods put on the title menu (RedLoader's MODS among them), added after the game showed it.
    [HarmonyPatch]
    static class TitleButtonAdded
    {
        static bool Prepare() => Config.Menus;

        // (RedLoader puts them back each time the title scene loads, through this one.)
        static MethodBase TargetMethod() => AccessTools.Method(typeof(SUI.SUI), "AddButtonToBottomCanvas");

        static void Postfix() => Title.Changed();
    }

    // The build number, written after the title screen is up.
    [HarmonyPatch(typeof(Sons.Gui.VersionGui), nameof(Sons.Gui.VersionGui.RefreshVersionReadout))]
    static class VersionShown
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Title.Changed();
    }

    // The server browser (Multiplayer > Join) shown, and each of its rows set up.
    [HarmonyPatch(typeof(Sons.Gui.Multiplayer.GameServerBrowserGui), nameof(Sons.Gui.Multiplayer.GameServerBrowserGui.OnEnable))]
    static class JoinOpened
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(Sons.Gui.Multiplayer.GameServerBrowserGui __instance) => Core.Safe(() => Options.JoinOpened(__instance));
    }

    [HarmonyPatch(typeof(Sons.Gui.Multiplayer.ServerInfoGuiItem), nameof(Sons.Gui.Multiplayer.ServerInfoGuiItem.Setup))]
    static class ServerSet
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(Sons.Gui.Multiplayer.ServerInfoGuiItem __instance) => Core.Safe(() => Options.ServerSet(__instance));
    }

    [HarmonyPatch(typeof(Sons.Gui.Multiplayer.ServerInfoGuiItem), nameof(Sons.Gui.Multiplayer.ServerInfoGuiItem.ApplyButtonsActiveState))]
    static class ServerButtons
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(Sons.Gui.Multiplayer.ServerInfoGuiItem __instance) => Core.Safe(() => Options.ServerButtons(__instance));
    }

    // The loading screen's progress woke.
    [HarmonyPatch(typeof(Sons.Gui.SceneLoadingIndicator), nameof(Sons.Gui.SceneLoadingIndicator.OnEnable))]
    static class LoadingShown
    {
        static bool Prepare() => Config.Menus;
        static void Postfix(Sons.Gui.SceneLoadingIndicator __instance) => Core.Safe(() => Loading.Seen(__instance));
    }

    [HarmonyPatch(typeof(Sons.Gui.SceneLoadingIndicator), nameof(Sons.Gui.SceneLoadingIndicator.UpdateProgress))]
    static class LoadingMoved
    {
        static bool Prepare() => Config.Menus;
        static void Postfix(Sons.Gui.SceneLoadingIndicator __instance) => Core.Safe(() => Loading.Seen(__instance));
    }

    [HarmonyPatch(typeof(OptionsGuiManager), nameof(OptionsGuiManager.OnEnable))]
    static class OptionsOpened
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(OptionsGuiManager __instance) => Core.Safe(() => Options.Opened(__instance));
    }

    [HarmonyPatch(typeof(CustomGameSetupGuiManager), nameof(CustomGameSetupGuiManager.OnEnable))]
    static class CustomOpened
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(CustomGameSetupGuiManager __instance) => Core.Safe(() => Options.CustomOpened(__instance));
    }

    [HarmonyPatch(typeof(OptionsGuiManager), nameof(OptionsGuiManager.OnDisable))]
    static class OptionsClosed
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(OptionsGuiManager __instance) => Core.Safe(() => Options.Closed(__instance));
    }

    // The tab shown.
    [HarmonyPatch]
    static class OptionsTab
    {
        static bool Prepare() => Config.Menus;

        static IEnumerable<MethodBase> TargetMethods() =>
            typeof(OptionsGuiManager).GetMethods().Where(m => m.Name == nameof(OptionsGuiManager.SetActive) && m.DeclaringType == typeof(OptionsGuiManager));

        static void Postfix() => Core.Safe(Options.Retab);
    }

    [HarmonyPatch(typeof(OptionsGuiManager), nameof(OptionsGuiManager.ShowApplyButton))]
    static class ApplyShown
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Core.Safe(Options.Relayout);
    }

    [HarmonyPatch(typeof(OptionsGuiManager), nameof(OptionsGuiManager.HideApplyButton))]
    static class ApplyHidden
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Core.Safe(Options.Relayout);
    }

    [HarmonyPatch(typeof(OptionsGuiManager), nameof(OptionsGuiManager.ResetAllSettingsToDefaultValues))]
    static class AllReset
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Core.Safe(Options.WasReset);
    }

    [HarmonyPatch(typeof(OptionGuiTooltipController), nameof(OptionGuiTooltipController.SetTooltip))]
    static class TooltipSet
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Core.Safe(Options.Tooltip);
    }

    // A binding row made from the template.
    [HarmonyPatch(typeof(RebindingInputOptionGui), nameof(RebindingInputOptionGui.Awake))]
    static class BindingRowMade
    {
        static bool Prepare() => Config.Menus;

        static void Postfix(RebindingInputOptionGui __instance) => Core.Safe(() => Options.Spawned(__instance));
    }

    [HarmonyPatch(typeof(InputBindingData), nameof(InputBindingData.RaiseOnActionBindingChanged))]
    static class KeyChanged
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Options.Rebound();
    }

    [HarmonyPatch(typeof(InputBindingData), nameof(InputBindingData.ClearBindings))]
    static class KeysCleared
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Options.Rebound();
    }

    [HarmonyPatch(typeof(InputBindingData), nameof(InputBindingData.MatchBindingOverrides))]
    static class KeysMatched
    {
        static bool Prepare() => Config.Menus;

        static void Postfix() => Options.Rebound();
    }
}
