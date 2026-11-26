using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace SecondaryAttacks;

internal static class BackstabSkillGainSystem
{
    private const float BackstabTimeDetectionWindow = 1f;
    private static readonly AccessTools.FieldRef<Character, float>? BackstabTimeField = TryCreateBackstabTimeFieldRef();

    private sealed class Observation
    {
        internal int Revision;
        internal float Time;
    }
    private static readonly ConditionalWeakTable<Character, Observation> Observations = new();

    internal static BackstabDamageState CaptureBackstabState(Character target, HitData hit)
    {
        if (target == null || hit == null || !(hit.m_backstabBonus > 1f) ||
            !SecondaryAttackManager.HasCharacterAuthority(target) || target.GetBaseAI() is not BaseAI ai || !(GetRaiseAmount() > 0f) ||
            hit.GetAttacker() is not Player attacker || !TryGetBackstabTime(target, out float previous))
        {
            return default;
        }

        // Capture both participants before vanilla can kill the victim.
        long receipt = attacker != Player.m_localPlayer && !ai.IsAlerted()
            ? CharacterEffectNetwork.BeginHit(target, attacker)
            : 0;
        int revision = Observations.TryGetValue(target, out Observation last) ? last.Revision : 0;
        return new BackstabDamageState(attacker, previous, receipt, revision);
    }

    internal static void TryGrantForBackstab(Character target, HitData hit, BackstabDamageState state)
    {
        if (state.Attacker == null || hit == null || hit.m_attacker != state.Attacker.GetZDOID() ||
            !DidBackstabSucceed(target, state.PreviousBackstabTime, out float backstabTime))
        {
            return;
        }

        // A damage callback can re-enter RPC_Damage on this victim. Both postfixes
        // can see the same vanilla change, even though only the inner hit earned it.
        Observation observation = Observations.GetValue(target, _ => new Observation());
        if (observation.Revision != state.Revision && observation.Time == backstabTime) return;
        observation.Time = backstabTime;
        observation.Revision++;

        if (state.Attacker == Player.m_localPlayer)
        {
            GrantLocal(state.Attacker);
        }
        else
        {
            long receipt = state.Receipt;
            // Ordinary alerted hits send nothing. A mod can calm an enemy during
            // damage processing, so still report a verified success while we own it.
            if (receipt == 0 && SecondaryAttackManager.HasCharacterAuthority(target))
                receipt = CharacterEffectNetwork.BeginHit(target, state.Attacker);
            if (receipt != 0) CharacterEffectNetwork.ConfirmHit(receipt);
        }
    }

    internal static void GrantLocal(Player player)
    {
        float amount = GetRaiseAmount();
        if (player != null && player == Player.m_localPlayer && SecondaryAttackManager.HasCharacterAuthority(player) &&
            amount > 0f && !float.IsInfinity(amount))
        {
            player.RaiseSkill(Skills.SkillType.Sneak, amount);
        }
    }

    private static float GetRaiseAmount()
    {
        return Mathf.Max(0f, SecondaryAttacksPlugin.BackstabSneakSkillRaiseAmount?.Value ?? 0f);
    }

    private static bool DidBackstabSucceed(Character target, float previousBackstabTime, out float currentBackstabTime)
    {
        return TryGetBackstabTime(target, out currentBackstabTime) &&
               currentBackstabTime > previousBackstabTime + 0.001f &&
               currentBackstabTime >= Time.time - BackstabTimeDetectionWindow &&
               currentBackstabTime <= Time.time + 0.001f;
    }

    internal static bool TryReduceBackstabTime(Character target, float seconds)
    {
        if (target == null || seconds <= 0f || !TryGetBackstabTime(target, out float currentBackstabTime))
        {
            return false;
        }

        try
        {
            BackstabTimeField!(target) = currentBackstabTime - seconds;
            return true;
        }
        catch (System.FieldAccessException)
        {
            return false;
        }
    }

    private static bool TryGetBackstabTime(Character target, out float backstabTime)
    {
        if (ReferenceEquals(target, null) || BackstabTimeField == null)
        {
            backstabTime = 0f;
            return false;
        }

        try
        {
            backstabTime = BackstabTimeField(target);
            return true;
        }
        catch (System.FieldAccessException)
        {
            backstabTime = 0f;
            return false;
        }
    }

    private static AccessTools.FieldRef<Character, float>? TryCreateBackstabTimeFieldRef()
    {
        try
        {
            return AccessTools.FieldRefAccess<Character, float>("m_backstabTime");
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    internal readonly struct BackstabDamageState
    {
        internal BackstabDamageState(Player attacker, float previousBackstabTime, long receipt, int revision)
        {
            Attacker = attacker;
            PreviousBackstabTime = previousBackstabTime;
            Receipt = receipt;
            Revision = revision;
        }

        internal Player? Attacker { get; }
        internal long Receipt { get; }
        internal int Revision { get; }
        internal float PreviousBackstabTime { get; }
    }
}

[HarmonyPatch(typeof(Character), "RPC_Damage")]
internal static class CharacterRpcDamageBackstabSkillGainPatch
{
    private static void Prefix(Character __instance, HitData hit, out BackstabSkillGainSystem.BackstabDamageState __state)
    {
        __state = BackstabSkillGainSystem.CaptureBackstabState(__instance, hit);
    }

    private static void Postfix(Character __instance, HitData hit, BackstabSkillGainSystem.BackstabDamageState __state)
    {
        BackstabSkillGainSystem.TryGrantForBackstab(__instance, hit, __state);
    }
}
