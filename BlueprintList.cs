using HarmonyLib;
using Sons.Crafting.Structures;

namespace Minimap;

// The "Gather Sticks 1/24" list the game shows at the left while a blueprint is placed: hidden by a setting.
// The game fills it through two HudGui calls, so skipping them is enough (no searching the HUD, nothing per frame).
public static class BlueprintList
{
    static bool _hide;

    public static bool Hide
    {
        get => _hide;
        set
        {
            if (_hide == value) return;
            _hide = value;
            Core.Safe(Apply);
        }
    }

    // Clears what is already shown when hiding; asks the building system to fill it again when showing.
    static void Apply()
    {
        if (!Core.InGame) return;
        if (_hide)
        {
            if (HudGui._instance) HudGui._instance.ClearAllRequiredCollectionCounts();
        }
        else if (StructureCraftingSystem.TryGetInstance(out var s) && s) s.RefreshRequiredItemsUi();
    }

    [HarmonyPatch(typeof(HudGui), nameof(HudGui.DisplayRequiredCollectionCountForItems))]
    static class Many { static bool Prefix() => !_hide; }

    [HarmonyPatch(typeof(HudGui), nameof(HudGui.DisplayRequiredCollectionCountForItem))]
    static class One { static bool Prefix() => !_hide; }
}
