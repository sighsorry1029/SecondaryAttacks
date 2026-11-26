using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace SecondaryAttacks;

internal static class StaffRuntimeSystem
{
    internal const string StaffTargetEffectRpcName = "SecondaryAttacks_SpawnStaffTargetEffect";

    private const string SummonEmpowerExpiryZdoKey = "SecondaryAttacks_SummonEmpowerExpiry";
    private const string SummonEmpowerMoveSpeedBonusZdoKey = "SecondaryAttacks_SummonEmpowerMoveSpeedBonus";
    private const string SummonEmpowerAttackCooldownReductionZdoKey = "SecondaryAttacks_SummonEmpowerAttackCooldownReduction";
    private const string ShieldRemainingDisplayZdoKey = "SecondaryAttacks_ShieldRemainingDisplay";
    private const string ShieldDisplayExpiryZdoKey = "SecondaryAttacks_ShieldDisplayExpiry";
    private const string SummonEmpowerPresetName = "summonEmpower";
    private const string ShieldConvertPresetName = "shieldConvert";
    private const string StaffTargetEffectPrefabName = "fx_bloodweapon_hit";

    internal static bool TryTriggerStaffSpecialFromRuntimeFacade(Attack attack, ActiveSecondaryAttack activeAttack)
    {
        if (activeAttack.Triggered)
        {
            return true;
        }

        if (!TryConsumeStaffSpecialCooldown(attack, activeAttack.Definition))
        {
            return false;
        }

        activeAttack.Triggered = true;
        SecondaryAttackManager.PlayTriggeredAttackEffects(attack, activeAttack.Definition.DurabilityFactor);

        if (attack.m_character is Player player)
        {
            CastStaffEffect(player, activeAttack.Definition);
        }

        return true;
    }

    private static bool TryConsumeStaffSpecialCooldown(Attack attack, SecondaryAttackDefinition definition)
    {
        if (attack?.m_character == null)
        {
            return true;
        }

        if (!TryResolveStaffSpecialCooldown(definition, out string presetName, out MeleePresetCooldownDefinition cooldown))
        {
            return true;
        }

        return MeleePresetCooldownSystem.TryConsume(
            attack.m_character,
            attack.m_weapon,
            presetName,
            cooldown);
    }

    internal static bool CanStartStaffSpecial(Humanoid humanoid, ItemDrop.ItemData weapon)
    {
        if (humanoid == null || weapon == null)
        {
            return true;
        }

        SecondaryAttackManager.EnsureRuntimeWeaponDefinitionApplied(weapon);
        if (!SecondaryAttackRuntimeFacade.TryGetDefinition(weapon, out SecondaryAttackDefinition definition) ||
            !TryResolveStaffSpecialCooldown(definition, out string presetName, out MeleePresetCooldownDefinition cooldown))
        {
            return true;
        }

        return MeleePresetCooldownSystem.IsReady(humanoid, presetName, cooldown);
    }

    internal static bool TryResolveStaffSpecialCooldown(
        SecondaryAttackDefinition definition,
        out string presetName,
        out MeleePresetCooldownDefinition cooldown)
    {
        if (definition.Behavior is SummonEmpowerSecondaryBehavior summonEmpower)
        {
            presetName = SummonEmpowerPresetName;
            cooldown = summonEmpower.PresetCooldown;
            return true;
        }

        if (definition.Behavior is ShieldConvertSecondaryBehavior shieldConvert)
        {
            presetName = ShieldConvertPresetName;
            cooldown = shieldConvert.PresetCooldown;
            return true;
        }

        presetName = "";
        cooldown = null!;
        return false;
    }

    private static void CastStaffEffect(Player player, SecondaryAttackDefinition definition)
    {
        double castTime = SecondaryAttackManager.GetNetworkTimeSeconds();
        Vector3 origin = player.GetCenterPoint();
        List<ZDOID>? remoteTargets = null;
        foreach (Character candidate in Character.GetAllCharacters())
        {
            if (!IsStaffTarget(player, candidate, definition, origin))
            {
                continue;
            }
            if (SecondaryAttackManager.HasCharacterAuthority(candidate))
            {
                ApplyStaffEffect(candidate, definition, castTime);
            }
            else if (SecondaryAttackManager.TryGetCharacterZdo(candidate, out _, out ZDO? zdo))
            {
                (remoteTargets ??= new()).Add(zdo!.m_uid);
            }
        }

        if (remoteTargets != null)
        {
            CharacterEffectNetwork.SendCast(player, definition, castTime, remoteTargets);
        }
    }

    internal static bool TryGetStaffDefinition(int weaponHash, bool empower, out SecondaryAttackDefinition definition)
    {
        definition = null!;
        GameObject? weapon = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(weaponHash) : null;
        return weapon != null && SecondaryAttackRuntimeFacade.TryGetDefinition(weapon.name, out definition) &&
               (empower ? definition.Behavior is SummonEmpowerSecondaryBehavior : definition.Behavior is ShieldConvertSecondaryBehavior);
    }

    internal static void ApplyApprovedTarget(Player caster, Character target, SecondaryAttackDefinition definition, double castTime)
    {
        if (SecondaryAttackManager.HasCharacterAuthority(target) && IsStaffTarget(caster, target, definition, caster.GetCenterPoint()))
        {
            ApplyStaffEffect(target, definition, castTime);
        }
    }

    private static bool IsStaffTarget(Player caster, Character target, SecondaryAttackDefinition definition, Vector3 origin)
    {
        return definition.Behavior switch
        {
            SummonEmpowerSecondaryBehavior => IsMatchingSummonEmpowerTarget(caster, target, definition, origin),
            ShieldConvertSecondaryBehavior shield => IsValidShieldConvertTarget(caster, target, shield.Radius, origin),
            _ => false
        };
    }

    private static void ApplyStaffEffect(Character target, SecondaryAttackDefinition definition, double castTime)
    {
        if (definition.Behavior is SummonEmpowerSecondaryBehavior empower)
        {
            float expiry = (float)castTime + Mathf.Max(0.1f, empower.Duration);
            if (IsFinite(expiry) && expiry > (float)SecondaryAttackManager.GetNetworkTimeSeconds() &&
                IsFinite(empower.MoveSpeedFactor) && IsFinite(empower.AttackSpeedFactor))
            {
                ApplySummonEmpowerState(target, expiry, empower.MoveSpeedFactor, empower.AttackSpeedFactor);
            }
        }
        else if (definition.Behavior is ShieldConvertSecondaryBehavior shield && IsFinite(shield.HealFactor))
        {
            ApplyShieldConvertToCharacter(target, shield.HealFactor, shield.ShieldStatusEffectHash);
        }
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static bool IsMatchingSummonEmpowerTarget(Player player, Character candidate, SecondaryAttackDefinition definition, Vector3 origin)
    {
        if (candidate == null || candidate.IsDead() || candidate.IsPlayer())
        {
            return false;
        }

        SummonEmpowerSecondaryBehavior? behavior = definition.Behavior as SummonEmpowerSecondaryBehavior;
        if (behavior == null)
        {
            return false;
        }

        if (!WithinRadius(candidate, origin, behavior.Radius))
        {
            return false;
        }

        string prefabName = Utils.GetPrefabName(candidate.gameObject);
        return behavior.SummonSourcePrefabs.Any(sourcePrefab =>
            string.Equals(sourcePrefab, prefabName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool WithinRadius(Character candidate, Vector3 origin, float radius)
    {
        float distanceSquared = (candidate.GetCenterPoint() - origin).sqrMagnitude;
        return IsFinite(radius) && radius >= 0f && IsFinite(distanceSquared) && distanceSquared <= (double)radius * radius;
    }

    private static bool IsValidShieldConvertTarget(Player player, Character candidate, float radius, Vector3 origin)
    {
        if (candidate == null || candidate.IsDead())
        {
            return false;
        }

        if (!WithinRadius(candidate, origin, radius))
        {
            return false;
        }

        return candidate == player || !BaseAI.IsEnemy(player, candidate);
    }

    private static void ApplySummonEmpowerState(Character character, float expiry, float moveSpeedFactor, float attackSpeedFactor)
    {
        if (!SecondaryAttackManager.TryGetCharacterZdo(character, out _, out ZDO? zdo))
        {
            return;
        }

        zdo!.Set(SummonEmpowerExpiryZdoKey, Mathf.Max(0f, expiry));
        zdo.Set(SummonEmpowerMoveSpeedBonusZdoKey, Mathf.Max(0.05f, moveSpeedFactor));
        zdo.Set(SummonEmpowerAttackCooldownReductionZdoKey, Mathf.Max(0.05f, attackSpeedFactor));
        OverheadStatusUiManager.RefreshTrackedCharacter(character);
        BroadcastStaffTargetEffect(character);
    }

    private static bool ApplyShieldConvertToCharacter(Character character, float healFactor, int shieldStatusEffectHash)
    {
        if (character == null || character.IsDead() || healFactor <= 0f)
        {
            return false;
        }

        if (!SecondaryAttackManager.TryGetShieldRemaining(character, shieldStatusEffectHash, out SE_Shield? shield, out float remaining, out _))
        {
            SyncShieldDisplayState(character);
            return false;
        }

        float healAmount = Mathf.Max(0f, remaining * healFactor);
        if (!IsFinite(healAmount)) return false;
        if (healAmount > 0f)
        {
            character.Heal(healAmount);
        }

        character.GetSEMan().RemoveStatusEffect(shield!.NameHash());

        SyncShieldDisplayState(character);
        BroadcastStaffTargetEffect(character);
        return true;
    }

    internal static void CreateStaffTargetEffect(Character character)
    {
        if (character == null)
        {
            return;
        }

        SecondaryAttackNamedEffectSystem.Create(
            StaffTargetEffectPrefabName,
            character.GetCenterPoint(),
            character.transform.rotation,
            "staff_target_effect");
    }

    private static void BroadcastStaffTargetEffect(Character character)
    {
        if (!SecondaryAttackManager.TryGetCharacterZdo(character, out ZNetView? nview, out _))
        {
            CreateStaffTargetEffect(character);
            return;
        }

        nview!.InvokeRPC(ZNetView.Everybody, StaffTargetEffectRpcName);
    }

    internal static void SyncShieldDisplayState(Character character)
    {
        if (!SecondaryAttackManager.TryGetCharacterZdo(character, out _, out ZDO? zdo))
        {
            return;
        }

        float now = (float)SecondaryAttackManager.GetNetworkTimeSeconds();
        if (SecondaryAttackManager.TryGetShieldRemaining(character, preferredStatusEffectHash: 0, out _, out float remaining, out float remainingTime))
        {
            zdo!.Set(ShieldRemainingDisplayZdoKey, Mathf.Max(0f, remaining));
            zdo.Set(ShieldDisplayExpiryZdoKey, now + Mathf.Max(0f, remainingTime));
            OverheadStatusUiManager.RefreshTrackedCharacter(character);
            return;
        }

        zdo!.Set(ShieldRemainingDisplayZdoKey, 0f);
        zdo.Set(ShieldDisplayExpiryZdoKey, 0f);
        OverheadStatusUiManager.RefreshTrackedCharacter(character);
    }

    internal static bool TryGetSummonEmpower(Character character, out float moveSpeedFactor, out float attackSpeedFactor, out float remainingTime)
    {
        moveSpeedFactor = 1f;
        attackSpeedFactor = 1f;
        remainingTime = 0f;
        if (!SecondaryAttackManager.TryGetCharacterZdo(character, out _, out ZDO? zdo))
        {
            return false;
        }

        float now = (float)SecondaryAttackManager.GetNetworkTimeSeconds();
        float expiry = zdo!.GetFloat(SummonEmpowerExpiryZdoKey, 0f);
        if (expiry <= now)
        {
            if (expiry > 0f && SecondaryAttackManager.HasCharacterAuthority(character))
            {
                zdo.Set(SummonEmpowerExpiryZdoKey, 0f);
                zdo.Set(SummonEmpowerMoveSpeedBonusZdoKey, 0f);
                zdo.Set(SummonEmpowerAttackCooldownReductionZdoKey, 0f);
            }

            return false;
        }

        moveSpeedFactor = Mathf.Max(0.05f, zdo.GetFloat(SummonEmpowerMoveSpeedBonusZdoKey, 1f));
        attackSpeedFactor = Mathf.Max(0.05f, zdo.GetFloat(SummonEmpowerAttackCooldownReductionZdoKey, 1f));
        remainingTime = expiry - now;
        return remainingTime > 0f;
    }

    internal static bool TryGetSummonEmpowerAttackSpeedFactor(Character? character, out float attackSpeedFactor)
    {
        attackSpeedFactor = 1f;
        if (character == null ||
            character.IsPlayer() ||
            !TryGetSummonEmpower(character, out _, out float configuredFactor, out _))
        {
            return false;
        }

        attackSpeedFactor = Mathf.Max(1f, configuredFactor);
        return !Mathf.Approximately(attackSpeedFactor, 1f);
    }

    internal static bool TryGetDisplayedShieldRemaining(Character character, out float remaining)
    {
        remaining = 0f;
        if (!SecondaryAttackManager.TryGetCharacterZdo(character, out _, out ZDO? zdo))
        {
            return SecondaryAttackManager.TryGetShieldRemaining(character, preferredStatusEffectHash: 0, out _, out remaining, out _);
        }

        float now = (float)SecondaryAttackManager.GetNetworkTimeSeconds();
        float expiry = zdo!.GetFloat(ShieldDisplayExpiryZdoKey, 0f);
        if (expiry <= now)
        {
            return false;
        }

        remaining = Mathf.Max(0f, zdo.GetFloat(ShieldRemainingDisplayZdoKey, 0f));
        return remaining > 0f;
    }
}

[HarmonyPatch(typeof(SEMan), "Internal_AddStatusEffect")]
internal static class SEManInternalAddStatusEffectShieldDisplayPatch
{
    private static void Postfix(SEMan __instance, int nameHash)
    {
        if (__instance.GetStatusEffect(nameHash) is not SE_Shield)
        {
            return;
        }

        Character? character = ShieldAccess.GetSeManCharacter(__instance);
        if (character != null)
        {
            StaffRuntimeSystem.SyncShieldDisplayState(character);
        }
    }
}

[HarmonyPatch(typeof(SEMan), nameof(SEMan.RemoveStatusEffect), new[] { typeof(int), typeof(bool) })]
internal static class SEManRemoveStatusEffectShieldDisplayPatch
{
    private static void Prefix(SEMan __instance, int nameHash, out bool __state)
    {
        __state = __instance.GetStatusEffect(nameHash) is SE_Shield;
    }

    private static void Postfix(SEMan __instance, bool __result, bool __state)
    {
        if (!__result || !__state)
        {
            return;
        }

        Character? character = ShieldAccess.GetSeManCharacter(__instance);
        if (character != null)
        {
            StaffRuntimeSystem.SyncShieldDisplayState(character);
        }
    }
}

[HarmonyPatch(typeof(SE_Shield), nameof(SE_Shield.OnDamaged))]
internal static class SEShieldOnDamagedShieldDisplayPatch
{
    private static void Postfix(SE_Shield __instance)
    {
        if (__instance.m_character == null)
        {
            return;
        }

        StaffRuntimeSystem.SyncShieldDisplayState(__instance.m_character);
    }
}

[HarmonyPatch(typeof(SE_Shield), nameof(SE_Shield.IsDone))]
internal static class SEShieldIsDoneShieldDisplayPatch
{
    private static void Postfix(SE_Shield __instance, bool __result)
    {
        if (!__result || __instance.m_character == null)
        {
            return;
        }

        StaffRuntimeSystem.SyncShieldDisplayState(__instance.m_character);
    }
}
