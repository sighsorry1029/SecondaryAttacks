using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace SecondaryAttacks;

// EpicLoot owns its proc chances, effect configuration and resource modifiers.
// SA owns Burst scheduling and cross-stack ammo payment. Bridge at each actual shot.
internal static class EpicLootCompat
{
    internal const string PluginGuid = "randyknapp.mods.epicloot";
    private const string HarmonyId = "sighsorry.SecondaryAttacks.EpicLootBurst";
    private static readonly AccessTools.FieldRef<Attack, Humanoid> Character =
        AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
    private static Api? _api;
    private static Attack? _manualCall;
    private static bool _unavailable;
    [ThreadStatic] private static int _activeShots;

    internal static void Initialize()
    {
        Dispose();
        if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out BepInEx.PluginInfo? plugin) ||
            plugin?.Instance == null)
        {
            return;
        }

        try
        {
            Api api = new(plugin.Instance.GetType().Assembly);
            Harmony harmony = new(HarmonyId);
            harmony.Patch(api.RollMethod, prefix: new HarmonyMethod(typeof(EpicLootCompat), nameof(RunAutomaticRoll)));
            harmony.Patch(api.PrepareMethod, prefix: new HarmonyMethod(typeof(EpicLootCompat),
                api.UsesHitDamage ? nameof(RunAutomaticRoll) : nameof(RunAutomaticPrepare)));
            if (api.UsesHitDamage)
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst"),
                    prefix: new HarmonyMethod(typeof(EpicLootCompat), nameof(BeginNativeBurst)) { priority = Priority.First },
                    finalizer: new HarmonyMethod(typeof(EpicLootCompat), nameof(EndNativeBurst)) { priority = Priority.Last });
            _api = api;
            SecondaryAttacksPlugin.ModLogger.LogInfo(
                $"EpicLoot {plugin.Metadata.Version} Burst compatibility enabled: required callbacks, state fields and Harmony registrations matched.");
        }
        catch (Exception exception)
        {
            Dispose();
            _unavailable = true;
            SecondaryAttacksPlugin.ModLogger.LogWarning($"EpicLoot {plugin.Metadata.Version} Burst compatibility unavailable: {exception.Message}");
        }
    }

    internal static void Dispose()
    {
        _api = null;
        _manualCall = null;
        _unavailable = false;
        new Harmony(HarmonyId).UnpatchSelf();
    }

    // Reject only the local ammo Burst that would otherwise bypass EpicLoot's
    // payment hooks. Normal attacks, other presets and absent EpicLoot are unchanged.
    internal static bool CanUseBurst(Humanoid character, ItemDrop.ItemData weapon, SecondaryAttackDefinition definition)
    {
        if (character != Player.m_localPlayer || string.IsNullOrWhiteSpace(weapon.m_shared.m_ammoType) ||
            definition.Behavior is not ProjectileSecondaryBehavior { Preset: SecondaryAttackPreset.Burst }) return true;
        if (_api != null)
        {
            try { _api.ValidateRegistrations(); }
            catch (Exception exception)
            {
                Dispose();
                _unavailable = true;
                SecondaryAttacksPlugin.ModLogger.LogWarning($"EpicLoot Burst compatibility stopped before firing: {exception.Message}");
            }
        }
        return !_unavailable;
    }

    private static void BeginNativeBurst(Attack __instance, out DamageContext __state)
    {
        Api? api = _api;
        __state = api?.UsesHitDamage == true && (_activeShots > 0 || HandlesAttack(__instance))
            ? new DamageContext(api) : default;
    }

    private static void EndNativeBurst(DamageContext __state) => __state.Restore();

    // EpicLoot's parameterless finalizer clears its damage context even on an
    // empty/nested callback. Restore the enclosing context after that finalizer.
    private readonly struct DamageContext
    {
        private readonly Api? _api;
        private readonly object? _attack, _damage;
        internal DamageContext(Api api)
        {
            _api = api;
            _attack = api.ScaledAttack?.GetValue(null);
            _damage = api.ScaledDamage?.GetValue(null);
        }
        internal void Restore()
        {
            _api?.ScaledAttack?.SetValue(null, _attack);
            _api?.ScaledDamage?.SetValue(null, _damage);
        }
    }

    internal static bool HandlesAttack(Attack attack)
    {
        return _api != null && attack != null &&
               Character(attack) is Player player && player == Player.m_localPlayer &&
               !string.IsNullOrWhiteSpace(attack.GetWeapon()?.m_shared.m_ammoType) &&
               SecondaryAttackRuntimeContext.TryGetActiveAttack(attack, out ActiveSecondaryAttack? active) &&
               active?.Definition.Behavior is ProjectileSecondaryBehavior { Preset: SecondaryAttackPreset.Burst };
    }

    // HarmonyX runs later prefixes even when SA skips the game method. Suppress
    // only these two EpicLoot callbacks, never its normal attacks or other effects.
    private static bool RunAutomaticRoll(Attack __0) => ReferenceEquals(_manualCall, __0) || !HandlesAttack(__0);

    private static bool RunAutomaticPrepare(Attack __0, ref HitData.DamageTypes? __1)
    {
        if (ReferenceEquals(_manualCall, __0) || !HandlesAttack(__0)) return true;
        __1 = null; // EpicLoot's original finalizer must not restore another shot's damage.
        return false;
    }

    internal static Shot? BeginShot(Attack attack) => HandlesAttack(attack) ? new Shot(_api!, attack) : null;

    internal static bool PreservesReload(Attack attack) => HandlesAttack(attack) &&
        SecondaryAttackRuntimeContext.TryGetActiveAttack(attack, out ActiveSecondaryAttack? active) &&
        active != null && active.BurstAmmoConserved;

    internal sealed class Shot : IDisposable
    {
        private readonly Api _api;
        private readonly Attack _attack;
        private readonly ItemDrop.ItemData.SharedData _shared;
        private readonly HitData.DamageTypes _damage;
        private readonly int _projectiles;
        private readonly float _accuracy;
        private readonly object? _pending;
        private readonly object? _triple;
        private readonly object? _count;
        private readonly DamageContext _damageContext;
        private readonly int _effectProjectiles;
        private bool _disposed;

        internal Shot(Api api, Attack attack)
        {
            _api = api;
            _attack = attack;
            _shared = attack.GetWeapon().m_shared;
            _damage = _shared.m_damages;
            _projectiles = attack.m_projectiles;
            _accuracy = attack.m_projectileAccuracy;
            _pending = api.Pending.GetValue(null);
            _triple = api.Triple.GetValue(null);
            _count = api.Count.GetValue(null);
            _damageContext = new DamageContext(api);
            _activeShots++;
            Attack? previous = _manualCall;
            try
            {
                _manualCall = attack;
                api.Roll(attack);
                _effectProjectiles = (int)api.Count.GetValue(null)!;
                AmmoMultiplier = (bool)api.Triple.GetValue(null)!
                    ? Math.Max(1, (int)api.Count.GetValue(null)!) : 1;
                // Match UseAmmo's consumption of the ammo flags; keep pending
                // effect data for Prepare, isolated until this shot is disposed.
                api.Triple.SetValue(null, false);
                api.Count.SetValue(null, 0);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally { _manualCall = previous; }
        }

        internal int AmmoMultiplier { get; }
        internal bool PrepareBeforePayment => _api.UsesHitDamage;

        internal bool PrepareProjectiles()
        {
            Attack? previous = _manualCall;
            try
            {
                _manualCall = _attack;
                bool applied = _api.Prepare(_attack);
                // EpicLoot reconstructs the primary pattern, replacing the
                // PoV extras that SA already adopted and charged for this shot.
                if (applied)
                    _attack.m_projectiles += PathOfValheimanCompat.ExtraAmmo(_attack) * Math.Max(1, _effectProjectiles);
                return !_api.UsesHitDamage || _effectProjectiles <= 0 || applied;
            }
            finally { _manualCall = previous; }
        }

        internal void Complete(ItemDrop.ItemData? ammo, bool paidAmmo)
        {
            bool previous = (bool)_api.SkipReload.GetValue(null)!;
            try
            {
                _api.SkipReload.SetValue(null, false);
                if (paidAmmo && ammo != null)
                {
                    bool used = true;
                    _api.Conserve(_attack, ref used, ammo);
                }

                if (SecondaryAttackRuntimeContext.TryGetActiveAttack(_attack, out ActiveSecondaryAttack? active) && active != null)
                    active.BurstAmmoConserved = (bool)_api.SkipReload.GetValue(null)!;
            }
            finally
            {
                // Burst finalization, not the next Player.Update, owns this
                // reload. Keep unrelated EpicLoot pending reloads untouched.
                _api.SkipReload.SetValue(null, previous);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _shared.m_damages = _damage;
            _attack.m_projectiles = _projectiles;
            _attack.m_projectileAccuracy = _accuracy;
            _api.Pending.SetValue(null, _pending);
            _api.Triple.SetValue(null, _triple);
            _api.Count.SetValue(null, _count);
            _damageContext.Restore();
            _activeShots--;
        }
    }

    internal sealed class Api
    {
        internal delegate void PrepareShot(Attack attack, ref HitData.DamageTypes? state);
        internal delegate void ConserveAmmo(Attack attack, ref bool result, ItemDrop.ItemData ammo);
        internal readonly MethodInfo RollMethod;
        internal readonly MethodInfo PrepareMethod;
        internal readonly Action<Attack> Roll;
        internal readonly Func<Attack, bool> Prepare;
        internal readonly ConserveAmmo Conserve;
        internal readonly FieldInfo Pending, Triple, Count, SkipReload;
        internal readonly FieldInfo? ScaledAttack, ScaledDamage;
        private readonly MethodInfo _finalizer, _refund;
        private readonly MethodInfo? _modifyDamage;
        internal bool UsesHitDamage => ScaledAttack != null;
        private static readonly Dictionary<string, MethodInfo> Targets = new()
        {
            ["OnAttackTrigger"] = AccessTools.DeclaredMethod(typeof(Attack), "OnAttackTrigger"),
            ["FireProjectileBurst"] = AccessTools.DeclaredMethod(typeof(Attack), "FireProjectileBurst"),
            ["UseAmmo"] = AccessTools.DeclaredMethod(typeof(Attack), "UseAmmo", new[] { typeof(ItemDrop.ItemData).MakeByRefType() }),
            ["ModifyDamage"] = AccessTools.DeclaredMethod(typeof(Attack), "ModifyDamage", new[] { typeof(HitData), typeof(float) })
        };

        internal Api(Assembly assembly)
        {
            Type multi = assembly.GetType("EpicLoot.MagicItemEffects.MultiShot", true)!;
            Type conserve = assembly.GetType("EpicLoot.Magic.MagicItemEffects.AmmoConservation", true)!;
            RollMethod = RequireMethod(multi, "Attack_OnAttackTrigger_Prefix", typeof(Attack));
            Roll = (Action<Attack>)Delegate.CreateDelegate(typeof(Action<Attack>), RollMethod);
            MethodInfo? hitPrepare = multi.GetMethod("Attack_FireProjectileBurst_Prefix",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, null, new[] { typeof(Attack) }, null);
            if (hitPrepare != null && IsRegistered("FireProjectileBurst", hitPrepare, HarmonyPatchType.Prefix))
            {
                PrepareMethod = RequireMethod(multi, "Attack_FireProjectileBurst_Prefix", typeof(Attack));
                Action<Attack> prepare = (Action<Attack>)Delegate.CreateDelegate(typeof(Action<Attack>), PrepareMethod);
                _finalizer = RequireMethod(multi, "Attack_FireProjectileBurst_Finalizer");
                _modifyDamage = RequireMethod(multi, "Attack_ModifyDamage_Postfix", typeof(Attack), typeof(HitData));
                ScaledAttack = RequireField(multi, "_scaledBurstAttack", typeof(Attack));
                ScaledDamage = RequireField(multi, "_scaledBurstDamage", typeof(float));
                Prepare = attack => { prepare(attack); return ReferenceEquals(ScaledAttack.GetValue(null), attack); };
            }
            else
            {
                PrepareMethod = RequireMethod(multi, "Attack_FireProjectileBurst_Prefix",
                    typeof(Attack), typeof(HitData.DamageTypes?).MakeByRefType());
                PrepareShot prepare = (PrepareShot)Delegate.CreateDelegate(typeof(PrepareShot), PrepareMethod);
                Prepare = attack => { HitData.DamageTypes? state = null; prepare(attack, ref state); return state.HasValue; };
                _finalizer = RequireMethod(multi, "Attack_FireProjectileBurst_Finalizer",
                    typeof(Attack), typeof(HitData.DamageTypes?));
            }
            Type refundType = conserve.GetNestedType("AmmoConservation_Attack_UseAmmo_Patch", BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new TypeLoadException("EpicLoot AmmoConservation_Attack_UseAmmo_Patch is missing.");
            _refund = RequireMethod(refundType, "Postfix", typeof(Attack), typeof(bool).MakeByRefType(), typeof(ItemDrop.ItemData));
            Conserve = (ConserveAmmo)Delegate.CreateDelegate(typeof(ConserveAmmo), _refund);
            Pending = RequireField(multi, "_pendingShot", null);
            // Opaque state: SA snapshots/restores it but never interprets its values.
            if (!Pending.FieldType.IsEnum)
                throw new MissingFieldException("EpicLoot pending shot contract changed.");
            Triple = RequireField(multi, "IsTripleShotActive", typeof(bool));
            Count = RequireField(multi, "ShotProjectiles", typeof(int));
            SkipReload = RequireField(conserve, "skipReload", typeof(bool));

            // A leftover method with a matching signature is not enough: only
            // bridge callbacks EpicLoot actually installed on the paths we replace.
            ValidateRegistrations();
        }

        internal void ValidateRegistrations()
        {
            RequirePatch("OnAttackTrigger", RollMethod, HarmonyPatchType.Prefix);
            RequirePatch("FireProjectileBurst", PrepareMethod, HarmonyPatchType.Prefix);
            RequirePatch("FireProjectileBurst", _finalizer, HarmonyPatchType.Finalizer);
            RequirePatch("UseAmmo", _refund, HarmonyPatchType.Postfix, typeof(ItemDrop.ItemData).MakeByRefType());
            if (_modifyDamage != null)
                RequirePatch("ModifyDamage", _modifyDamage, HarmonyPatchType.Postfix, typeof(HitData), typeof(float));
            Patches patches = Harmony.GetPatchInfo(Targets["FireProjectileBurst"]);
            if (patches.Prefixes.Any(p => p.PatchMethod.DeclaringType == PrepareMethod.DeclaringType &&
                    p.PatchMethod.Name == PrepareMethod.Name && p.PatchMethod != PrepareMethod) ||
                patches.Finalizers.Any(p => p.PatchMethod.DeclaringType == _finalizer.DeclaringType &&
                    p.PatchMethod.Name == _finalizer.Name && p.PatchMethod != _finalizer))
                throw new NotSupportedException("EpicLoot has mixed multishot callback layouts registered.");
        }

        private static MethodInfo RequireMethod(Type type, string name, params Type[] parameters)
        {
            MethodInfo? method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly,
                null, parameters, null);
            if (method == null || method.ContainsGenericParameters || method.ReturnType != typeof(void) ||
                !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters))
                throw new MissingMethodException(type.FullName, name);
            return method;
        }

        private static FieldInfo RequireField(Type type, string name, Type? fieldType)
        {
            FieldInfo? field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null || field.IsInitOnly || field.IsLiteral ||
                (fieldType != null && field.FieldType != fieldType))
                throw new MissingFieldException(type.FullName, name);
            return field;
        }

        private static void RequirePatch(string targetName, MethodInfo callback, HarmonyPatchType kind, params Type[] parameters)
        {
            if (!IsRegistered(targetName, callback, kind, parameters))
                throw new NotSupportedException($"EpicLoot {callback.DeclaringType?.Name}.{callback.Name} is not registered as an Attack.{targetName} {kind}.");
        }

        private static bool IsRegistered(string targetName, MethodInfo callback, HarmonyPatchType kind, params Type[] parameters)
        {
            MethodInfo? target = Targets[targetName];
            Patches? patches = target == null ? null : Harmony.GetPatchInfo(target);
            return kind switch
            {
                HarmonyPatchType.Prefix => patches?.Prefixes.Any(p => p.PatchMethod == callback) == true,
                HarmonyPatchType.Postfix => patches?.Postfixes.Any(p => p.PatchMethod == callback) == true,
                HarmonyPatchType.Finalizer => patches?.Finalizers.Any(p => p.PatchMethod == callback) == true,
                _ => false
            };
        }
    }
}
