using System.Runtime.CompilerServices;
using UnityEngine;

namespace SecondaryAttacks;

internal static class SecondaryAttackRuntimeWeaponRebind
{
    private static readonly ConditionalWeakTable<ItemDrop.ItemData, RuntimeWeaponDefinitionState> WeaponStates = new();

    public static void Apply(ItemDrop.ItemData? weapon, SecondaryAttackAppliedWorldSnapshot appliedWorldSnapshot)
    {
        // Even the no-definition fallback would overwrite Archer's live carrier.
        // Archer configures each SharedData only once, so leave it untouched.
        if (weapon?.m_dropPrefab == null || VikingsArcherCompat.ShouldPreserveWeapon(weapon))
        {
            return;
        }

        int currentApplyRevision = appliedWorldSnapshot.ApplyRevision;
        RuntimeWeaponDefinitionState state = WeaponStates.GetValue(weapon, _ => new RuntimeWeaponDefinitionState());
        if (state.AppliedWorldRevision == currentApplyRevision)
        {
            return;
        }

        ItemDrop? prefabItemDrop = weapon.m_dropPrefab.GetComponent<ItemDrop>();
        if (prefabItemDrop == null)
        {
            return;
        }

        if (appliedWorldSnapshot.DefinitionsByPrefabName.TryGetValue(weapon.m_dropPrefab.name, out SecondaryAttackDefinition definition) &&
            definition.AppliesSecondaryOverride &&
            ObjectDB.instance != null)
        {
            if (ProjectilePresetCooldownPolicy.UsesDynamicOriginalSecondary(definition))
            {
                weapon.m_shared.m_secondaryAttack = SecondaryAttackManager.CloneAttack(
                    definition.CooldownFallbackSecondaryAttack ?? prefabItemDrop.m_itemData?.m_shared?.m_secondaryAttack);
            }
            else if (definition.ConfiguredSecondaryAttack != null)
            {
                weapon.m_shared.m_secondaryAttack = SecondaryAttackManager.CloneAttack(definition.ConfiguredSecondaryAttack);
            }
            else
            {
                Attack sourceAttack = SecondaryAttackManager.ResolveSourceAttack(ObjectDB.instance, prefabItemDrop, definition);
                Attack configuredSecondaryAttack = SecondaryAttackManager.BuildSecondaryAttack(sourceAttack, definition);
                SecondaryAttackManager.NormalizeCopiedProjectileAim(configuredSecondaryAttack, definition);
                weapon.m_shared.m_secondaryAttack = configuredSecondaryAttack;
            }
        }
        else
        {
            weapon.m_shared.m_secondaryAttack = SecondaryAttackManager.CloneAttack(prefabItemDrop.m_itemData?.m_shared?.m_secondaryAttack);
        }

        state.AppliedWorldRevision = currentApplyRevision;
    }

    public static void RefreshLocalPlayerInventory(SecondaryAttackAppliedWorldSnapshot appliedWorldSnapshot)
    {
        Player? localPlayer = Player.m_localPlayer;
        Inventory? inventory = localPlayer?.GetInventory();
        if (inventory == null)
        {
            return;
        }

        foreach (ItemDrop.ItemData item in inventory.GetAllItems())
        {
            Apply(item, appliedWorldSnapshot);
        }
    }

    private sealed class RuntimeWeaponDefinitionState
    {
        internal int AppliedWorldRevision = -1;
    }
}
