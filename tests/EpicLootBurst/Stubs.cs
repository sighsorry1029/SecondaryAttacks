using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace BepInEx
{
    public class PluginInfo
    {
        public object Instance = new EpicLoot.TestPlugin();
        public Metadata Metadata = new Metadata();
    }
    public class Metadata { public Version Version = new Version(0, 14, 13); }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader { public static Dictionary<string, BepInEx.PluginInfo> PluginInfos = new Dictionary<string, BepInEx.PluginInfo>(); }
}
namespace UnityEngine
{
    public struct Vector3 { public static Vector3 zero; public static Vector3 operator -(Vector3 v) => v; }
    public struct Quaternion { public static Quaternion LookRotation(Vector3 v) => default; }
    public class Transform { public Vector3 forward; }
    public class GameObject
    {
        public string name;
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : new() => new T();
    }
    public static class Mathf
    {
        public static int Min(int a, int b) => Math.Min(a, b);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 0.0001f;
        public static int Clamp(int v, int min, int max) => Math.Min(max, Math.Max(min, v));
    }
    public static class Random { public static float Range(float min, float max) => min; }
}
public class HitData
{
    public DamageTypes m_damage;
    public struct DamageTypes
    {
        public float m_damage;
        public void Add(DamageTypes damage) => m_damage += damage.m_damage;
        public void Modify(float factor) => m_damage *= factor;
    }
    public short m_toolTier, m_itemLevel;
    public byte m_itemWorldLevel;
    public float m_pushForce, m_backstabBonus, m_staggerMultiplier, m_skillLevel, m_skillRaiseAmount, m_healthReturn;
    public int m_statusEffectHash, m_skill;
    public bool m_blockable, m_dodgeable;
    public enum HitType { PlayerHit, EnemyHit }
    public HitType m_hitType;
    private Character? _attacker;
    public void SetAttacker(Character c) => _attacker = c;
    public Character? GetAttacker() => _attacker;
}
public class StatusEffect { public int NameHash() => 1; }
public class MessageHud { public enum MessageType { Center } }
public class ItemDrop
{
    public class ItemData
    {
        public SharedData m_shared = new SharedData();
        public UnityEngine.GameObject m_dropPrefab = new UnityEngine.GameObject("Bolt");
        public int m_stack;
        public int m_quality, m_worldLevel;
        public HitData.DamageTypes GetDamage() => m_shared.m_damages;
        public readonly Dictionary<string, string> m_customData = new Dictionary<string, string>();
        public bool Crossbow;
        public int Magazine, Used;
        public bool ValidPayload = true;
        public enum ItemType { Ammo, AmmoNonEquipable, Weapon }
        public class SharedData
        {
            public Attack? m_attack;
            public int m_skillType;
            public string m_ammoType = "bolt";
            public ItemType m_itemType = ItemType.Ammo;
            public HitData.DamageTypes m_damages;
            public int m_toolTier;
            public float m_attackForce, m_backstabBonus, m_attackStatusEffectChance = 1f;
            public bool m_blockable, m_dodgeable;
            public StatusEffect? m_attackStatusEffect;
        }
    }
}
public class Inventory
{
    public readonly List<ItemDrop.ItemData> Items = new List<ItemDrop.ItemData>();
    public List<ItemDrop.ItemData> GetAllItems() => Items;
    public bool RemoveItem(ItemDrop.ItemData item, int amount)
    {
        if (item.m_stack < amount) throw new Exception("partial/unavailable payment");
        item.m_stack -= amount;
        if (item.m_stack == 0) Items.Remove(item);
        return true;
    }
    public int Total => Items.Sum(i => i.m_stack);
}
public class Humanoid : Character
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void StartAttack() { }
    public float GetSkillFactor(int skill) => 0f;
    public float GetSkillLevel(int skill) => 0f;
    public SEMan GetSEMan() => new SEMan();
    public Inventory Inventory = new Inventory();
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public int Messages, Resets, SideEffects;
    public Inventory GetInventory() => Inventory;
    public void Message(MessageHud.MessageType type, string text) { Messages++; }
    public bool IsFlying() => false;
    public void Land() { }
    public void TakeOff() { }
    public void ApplyPushback(UnityEngine.Vector3 v, float f) { SideEffects++; }
    public void Damage(HitData hit) { }
    public Attack? m_currentAttack;
    public virtual void ResetLoadedWeapon() { Resets++; ((Player)this).m_weaponLoaded = null; }
}
public class Player : Humanoid
{
    public static Player? m_localPlayer;
    public ItemDrop.ItemData? m_weaponLoaded;
    [MethodImpl(MethodImplOptions.NoInlining)] public override void ResetLoadedWeapon() => base.ResetLoadedWeapon();
    [MethodImpl(MethodImplOptions.NoInlining)] public void SetWeaponLoaded(ItemDrop.ItemData weapon) { m_weaponLoaded = weapon; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void UpdateWeaponLoading(ItemDrop.ItemData weapon) { }
    [MethodImpl(MethodImplOptions.NoInlining)] public bool HaveQueuedChain() => false;
}
public class Attack
{
    public Attack() { m_weapon.m_shared.m_damages.m_damage = 100; }
    public bool IsSecondary = true;
    public float m_attackEitr = 10f;
    public Humanoid m_character = null!;
    public ItemDrop.ItemData m_weapon = new ItemDrop.ItemData();
    public ItemDrop.ItemData? m_ammoItem, m_lastUsedAmmo;
    public int m_projectiles = 1;
    public int m_projectileBursts = 1, m_projectileBurstsFired;
    public float m_projectileAccuracy = 10;
    public bool m_perBurstResourceUsage = true, m_requiresReload = true;
    public bool m_toggleFlying, m_consumeItem;
    public float m_recoilPushback = 1, m_selfDamage;
    public int Stops, ResourcePayments, ExtraPayments, Rolls, Prepares;
    public bool ResourcesAvailable = true, ThrowPrepare;
    public float Resources = 1000, BaseCost = 10;
    public bool RejectPrepare;
    public float m_forceMultiplier = 1, m_staggerMultiplier, m_raiseSkillAmount, m_attackHealthReturnHit;
    public Effects m_burstEffect = new Effects();
    public ItemDrop.ItemData GetWeapon() => m_weapon;
    public void Stop() { Stops++; }
    public void ConsumeItem() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void GetProjectileSpawnPoint(out UnityEngine.Vector3 p, out UnityEngine.Vector3 d) { p = d = default; }
    public static ItemDrop.ItemData? FindAmmo(Humanoid c, ItemDrop.ItemData w) => c.Inventory.Items.FirstOrDefault();
    [MethodImpl(MethodImplOptions.NoInlining)] public float GetAttackEitr(Character character, ItemDrop.ItemData weapon) => 40;
    [MethodImpl(MethodImplOptions.NoInlining)] public float GetAttackEitr() => GetAttackEitr(m_character, m_weapon);
    [MethodImpl(MethodImplOptions.NoInlining)] public void Start() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnAttackTrigger() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void FireProjectileBurst() { }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ModifyDamage(HitData hitData, float damageFactor) => hitData.m_damage.Modify(damageFactor);
    [MethodImpl(MethodImplOptions.NoInlining)] public bool UseAmmo(out ItemDrop.ItemData? ammoItem) { ammoItem = null; return false; }
}
public class Effects
{
    public bool HasEffects() => false;
    public void Create(UnityEngine.Vector3 p, UnityEngine.Quaternion q) { }
}
namespace SecondaryAttacks
{
    internal static class SecondaryAttacksPlugin
    {
        internal static readonly Logger ModLogger = new Logger();
    }
    internal class Logger
    {
        internal void LogInfo(string text) => Console.WriteLine(text);
        internal void LogWarning(string text) => Console.WriteLine(text);
    }
    internal enum SecondaryAttackPreset { Burst, Other }
    internal class ProjectileSecondaryBehavior { internal SecondaryAttackPreset Preset = SecondaryAttackPreset.Burst; internal int ProjectileCount = 3, AmmoConsumption = 1; internal float DamageFactor = 1; }
    internal class SecondaryAttackDefinition { internal object Behavior = new ProjectileSecondaryBehavior(); }
    internal class ActiveSecondaryAttack { internal SecondaryAttackDefinition Definition = new SecondaryAttackDefinition(); internal bool BurstAmmoConserved; }
    internal static class SecondaryAttackRuntimeContext
    {
        internal static readonly Dictionary<Attack, ActiveSecondaryAttack> Active = new Dictionary<Attack, ActiveSecondaryAttack>();
        internal static bool TryGetActiveAttack(Attack a, out ActiveSecondaryAttack? active) => Active.TryGetValue(a, out active);
    }
    internal static partial class SecondaryAttackManager
    {
        internal struct ReloadStateConsumptionScope { }
        internal static int PersistedConsumed;
        private const string ReloadLoadedCustomDataKey = "SecondaryAttacks.ReloadLoaded";
        private static bool IsReloadableWeapon(ItemDrop.ItemData w) => true;
        internal static ReloadStateConsumptionScope BeginReloadStateConsumption(Attack a) => default;
        internal static void EndReloadStateConsumption(ref ReloadStateConsumptionScope scope) { }
        internal static void ConsumePersistedReloadedWeaponState(Player p, ItemDrop.ItemData w) { PersistedConsumed++; }
    }
    internal static partial class SecondaryAttackRuntimeFacade
    {
        internal static readonly Dictionary<ItemDrop.ItemData, SecondaryAttackDefinition> Definitions = new Dictionary<ItemDrop.ItemData, SecondaryAttackDefinition>();
        internal static bool TryGetDefinition(ItemDrop.ItemData weapon, out SecondaryAttackDefinition definition) => Definitions.TryGetValue(weapon, out definition);
        private static bool TryConsumeAttackResources(Attack attack, bool stopAttackOnFailure, bool flashHudOnFailure)
        {
            if (!HasAttackResources(attack, stopAttackOnFailure, flashHudOnFailure)) return false;
            attack.Resources -= attack.BaseCost;
            attack.ResourcePayments++;
            return true;
        }
        private static bool HasAttackResources(Attack attack, bool stopAttackOnFailure, bool flashHudOnFailure) =>
            attack.ResourcesAvailable && attack.Resources >= attack.BaseCost;
        internal static void OuterTrigger(Attack a)
        {
            TrySelectConfiguredAmmo(a.m_character, a.m_weapon, a.m_character.Inventory, "bolt", 1, out ConfiguredAmmoContext c);
            CommitConfiguredAmmo(a, c);
            ConsumePerBurstResourcesIfNeeded(a);
            ApplyAttackTriggerSideEffects(a);
        }
    }
    internal static partial class ProjectileRuntimeSystem
    {
        private const int MaxBurstShotCount = 16;
        private static readonly HashSet<Attack> DeferredBurstFireReloadResets = new HashSet<Attack>();
        internal static readonly List<(int Count, float Damage, float Accuracy)> Shots = new List<(int, float, float)>();
        internal static bool ThrowSpawn;
        internal static Action<Attack>? DuringSpawn;
        internal struct ProjectileLaunchData { internal float Factor, Accuracy; }
        internal static bool TryValidateBurstPresetPayload(Attack a, SecondaryAttackDefinition d, SecondaryAttackPreset p, ItemDrop.ItemData? ammo) => ammo != null && ammo.ValidPayload;
        private static ProjectileLaunchData CreateLaunchData(Attack a, SecondaryAttackDefinition d) => new ProjectileLaunchData { Factor = ((ProjectileSecondaryBehavior)d.Behavior).DamageFactor, Accuracy = a.m_projectileAccuracy };
        private static bool TryValidateProjectilePayload(Attack a, SecondaryAttackDefinition d, ProjectileLaunchData l) => true;
        private static void PrepareCustomProjectileBurst(Attack a) { }
        private static void OrientPlayerBodyToCurrentAim(Attack a) { }
        private static void OrientNonPlayerCharacterBodyToProjectileAim(Attack a, UnityEngine.Vector3 v) { }
        private static UnityEngine.Vector3 ApplyLaunchAngle(Attack a, UnityEngine.Vector3 v) => v;
        private static void SpawnPrimaryProjectileCluster(Attack a, ProjectileLaunchData l, UnityEngine.Vector3 p, UnityEngine.Vector3 d)
        {
            if (ThrowSpawn) throw new InvalidOperationException("spawn failure");
            DuringSpawn?.Invoke(a);
            float damage = 0;
            for (int i = 0; i < a.m_projectiles; i++)
                damage = CreateProjectileHitData(a, a.m_ammoItem, 1f, l.Factor, 1f).m_damage.m_damage;
            Shots.Add((a.m_projectiles, damage, l.Accuracy));
            PassiveTree.ProjectileMods.ObserveEmission(a);
        }
        private static string GetPresetName(SecondaryAttackPreset p) => p.ToString();
        internal static int Scheduled;
        private class BurstFireController { public void Initialize(Attack a, SecondaryAttackDefinition d, int count) { Scheduled = count; } }
        internal static void Finish(Attack a) => ConsumeBurstFireReload(a);
    }
}
namespace EpicLoot { public class TestPlugin { } }
namespace EpicLoot.MagicItemEffects
{
    // Deterministic stand-ins for the reviewed 0.14.13 callbacks. The harness
    // uses real HarmonyX detours, including patches on these patch methods.
    [HarmonyPatch]
    public static class MultiShot
    {
        // Deliberately differ from the reviewed DLL: SA must treat this as opaque.
        public enum PendingShotType : byte { None = 10, TripleBow = 20, DoubleMagic = 30, FutureShot = 40 }
        public static PendingShotType _pendingShot;
        private static bool IsTripleShotActive;
        private static int ShotProjectiles;
        public static bool TripleFlag => IsTripleShotActive;
        public static int ProjectileFlag => ShotProjectiles;
        public static Queue<bool> Procs = new Queue<bool>();
        public static int EffectCount = 3;
        public static int Pending => (int)_pendingShot;
        public static void SeedGlobals() { _pendingShot = PendingShotType.DoubleMagic; IsTripleShotActive = true; ShotProjectiles = 7; }
        public static void Attack_OnAttackTrigger_Prefix(string unrelatedOverload) { }
        [HarmonyPatch(typeof(Attack), nameof(Attack.OnAttackTrigger)), HarmonyPrefix, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_OnAttackTrigger_Prefix(Attack __instance)
        {
            __instance.Rolls++;
            bool proc = Procs.Count > 0 && Procs.Dequeue();
#if EPIC_HIT_DAMAGE
            proc &= __instance.Resources >= (__instance.m_perBurstResourceUsage ? 2 : 1) * __instance.BaseCost;
#endif
            _pendingShot = proc ? PendingShotType.TripleBow : PendingShotType.None;
            IsTripleShotActive = proc;
            ShotProjectiles = proc ? EffectCount : 0;
        }
#if EPIC_HIT_DAMAGE
        private static Attack? _scaledBurstAttack;
        private static float _scaledBurstDamage = 1;
        public static Attack? ScaledAttack => _scaledBurstAttack;
        public static float ScaledDamage => _scaledBurstDamage;
        public static void SeedDamage(Attack? a, float scale) { _scaledBurstAttack = a; _scaledBurstDamage = scale; }
        // An unused legacy overload must not select the obsolete contract.
        public static void Attack_FireProjectileBurst_Prefix(Attack __instance, ref HitData.DamageTypes? __state) { throw new Exception("unused old overload"); }
        [HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst)), HarmonyPrefix, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_FireProjectileBurst_Prefix(Attack __instance)
        {
            __instance.Prepares++;
            _scaledBurstAttack = null;
            if (_pendingShot == PendingShotType.None) return;
            if (__instance.RejectPrepare || __instance.Resources < (__instance.m_perBurstResourceUsage ? 2 : 1) * __instance.BaseCost) return;
            __instance.Resources -= __instance.BaseCost;
            _scaledBurstAttack = __instance;
            _scaledBurstDamage = 0.4f;
            ShotProjectiles = EffectCount;
            __instance.m_projectiles = (__instance.m_weapon.m_shared.m_attack?.m_projectiles ?? 1) * EffectCount;
            __instance.m_projectileAccuracy = 12.5f;
            __instance.ExtraPayments++;
            if (__instance.ThrowPrepare) throw new InvalidOperationException("prepare failure");
        }
        [HarmonyPatch(typeof(Attack), nameof(Attack.ModifyDamage)), HarmonyPostfix, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_ModifyDamage_Postfix(Attack __instance, HitData hitData)
        {
            if (_scaledBurstAttack == __instance) hitData.m_damage.Modify(_scaledBurstDamage);
        }
        [HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst)), HarmonyFinalizer, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_FireProjectileBurst_Finalizer() { _scaledBurstAttack = null; }
#else
        [HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst)), HarmonyPrefix, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_FireProjectileBurst_Prefix(Attack __instance, ref HitData.DamageTypes? __state)
        {
            __instance.Prepares++;
            __state = null;
            if (_pendingShot == PendingShotType.None) return;
            __state = __instance.GetWeapon().m_shared.m_damages;
            __instance.GetWeapon().m_shared.m_damages.m_damage *= 0.4f;
            __instance.m_projectiles = (__instance.m_weapon.m_shared.m_attack?.m_projectiles ?? 1) * EffectCount;
            __instance.m_projectileAccuracy *= 1.25f;
            __instance.ExtraPayments++;
            if (__instance.ThrowPrepare) throw new InvalidOperationException("prepare failure");
        }
        [HarmonyPatch(typeof(Attack), nameof(Attack.FireProjectileBurst)), HarmonyFinalizer, MethodImpl(MethodImplOptions.NoInlining)]
        public static void Attack_FireProjectileBurst_Finalizer(Attack __instance, HitData.DamageTypes? __state)
        {
            if (__state.HasValue) __instance.GetWeapon().m_shared.m_damages = __state.Value;
        }
#endif
    }
}
namespace EpicLoot.Magic.MagicItemEffects
{
    public class AmmoConservation
    {
        public static bool skipReload;
        public static Queue<bool> Procs = new Queue<bool>();
        public static int Calls;
        public static bool PendingReload { get => skipReload; set => skipReload = value; }
        [HarmonyPatch(typeof(Attack), nameof(Attack.UseAmmo))]
        public static class AmmoConservation_Attack_UseAmmo_Patch
        {
            public static void Postfix(Attack __instance, ref bool __result, ItemDrop.ItemData ammoItem)
            {
                Calls++;
                if (Procs.Count == 0 || !Procs.Dequeue()) return;
                __instance.m_character.Inventory.Items.Add(new ItemDrop.ItemData { m_stack = 1, m_dropPrefab = ammoItem.m_dropPrefab });
                if (__instance.m_requiresReload) skipReload = true;
            }
        }
    }
}
