using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;

namespace SecondaryAttacks;

// Manuals own input, secondary templates, ammo and emission for every bow-draw
// weapon, including vanilla/other mods' bows. YAML cannot safely take these over.
internal static class VikingsArcherCompat
{
    internal const string PluginGuid = "radamanto.Vikings_Archer";
    private static readonly HashSet<string> WarnedOverrides = new(StringComparer.OrdinalIgnoreCase);
    private static bool _loaded;

    internal static void Initialize()
    {
        Dispose();
        // Soft dependency ensures discovery before our Awake. Runtime DLL
        // loading/unloading is unsupported; avoid repeated registry searches.
        _loaded = Chainloader.PluginInfos.ContainsKey(PluginGuid);
        if (_loaded)
        {
            SecondaryAttacksPlugin.ModLogger.LogInfo(
                "Vikings Archer compatibility enabled: all bow-draw weapons keep Archer's attack handling; " +
                "automatic SA presets and explicit YAML overrides are skipped, including vanilla and other mods' bows.");
        }
    }

    internal static bool ShouldPreserveWeapon(ItemDrop.ItemData? weapon) =>
        _loaded && weapon?.m_shared?.m_attack?.m_bowDraw == true;

    internal static bool ShouldSkipWeapon(string prefabName, ItemDrop itemDrop, bool explicitOverride)
    {
        if (!ShouldPreserveWeapon(itemDrop?.m_itemData))
        {
            return false;
        }

        if (explicitOverride && WarnedOverrides.Add(prefabName))
        {
            SecondaryAttacksPlugin.ModLogger.LogWarning(
                $"Skipping SecondaryAttacks YAML override for {prefabName}: Vikings Archer owns bow-draw input, attacks and ammo handling.");
        }
        return true;
    }

    internal static void Dispose()
    {
        _loaded = false;
        WarnedOverrides.Clear();
    }
}
