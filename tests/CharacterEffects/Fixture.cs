extern alias game;
global using ZDOID = game::ZDOID;
global using ZPackage = game::ZPackage;
global using ISerializableParameter = game::ISerializableParameter;
using UnityEngine;

// In-memory connections use Valheim's own parameter serializer and deserializer.
// The simulated scene tracks owners, shield state, healing and skill gains.
internal sealed class ZRpc
{
    private readonly Dictionary<string, Delegate> _handlers = new();
    internal readonly List<(string Name, byte[] Bytes)> Outbox = new();
    internal void Register<T>(string name, Action<ZRpc, T> action) => _handlers[name] = action;
    internal void Register<T,U>(string name, Action<ZRpc, T, U> action) => _handlers[name] = action;
    internal void Register<T,U,V>(string name, Action<ZRpc, T, U, V> action) => _handlers[name] = action;
    internal void Register<T,U,V,W>(string name, Action<ZRpc, T, U, V, W> action) => _handlers[name] = action;
    internal void Unregister(string name) => _handlers.Remove(name);
    internal void Invoke(string name, params object[] args)
    {
        ZPackage bytes = new();
        game::ZRpc.Serialize(args, ref bytes);
        Outbox.Add((name, bytes.GetArray()));
    }
    internal void Receive((string Name, byte[] Bytes) packet, ZRpc? connection = null)
    {
        if (!_handlers.TryGetValue(packet.Name, out Delegate handler)) return;
        var args = new List<object> { connection ?? this };
        game::ZRpc.Deserialize(handler.Method.GetParameters(), new ZPackage(packet.Bytes), ref args);
        handler.DynamicInvoke(args.ToArray());
    }
}

internal sealed class Socket { internal string GetHostName() => "peer"; }
internal sealed class ZNetPeer
{
    internal ZNetPeer(long id) => m_uid = id;
    internal long m_uid;
    internal ZDOID m_characterID;
    internal readonly ZRpc m_rpc = new();
    internal readonly Socket m_socket = new();
    internal bool IsReady() => true;
}
internal sealed class ZNet
{
    internal static readonly ZNet instance = new();
    internal bool Server;
    internal long Local;
    internal bool IsServer() => Server;
    internal bool IsAdmin(string name) => false;
    internal readonly List<ZNetPeer> Peers = new();
    internal List<ZNetPeer> GetPeers() => Peers;
    internal ZNetPeer? GetServerPeer() => Server ? null : Peers.Single();
    internal ZNetPeer? GetPeer(long owner) => Peers.Find(p => p.m_uid == owner);
    internal static long GetUID() => instance.Local;
}
internal sealed class ZRoutedRpc { internal void AddPeer(ZNetPeer p) { } internal void RemovePeer(ZNetPeer p) { } }
internal static class ZDOVars { internal const int s_leftItem = 1, s_rightItem = 2; }
internal sealed class ZDO
{
    internal ZDOID m_uid;
    internal int Prefab, Weapon;
    internal long Owner;
    internal long GetOwner() => Owner;
    internal int GetPrefab() => Prefab;
    internal int GetInt(int key) => key == ZDOVars.s_rightItem ? Weapon : 0;
    private readonly Dictionary<string,float> _values = new();
    internal float GetFloat(string key, float fallback) => _values.TryGetValue(key, out float v) ? v : fallback;
    internal void Set(string key, float value) => _values[key] = value;
}
internal sealed class ZDOMan
{
    internal static readonly ZDOMan instance = new();
    internal readonly Dictionary<ZDOID,ZDO> Objects = new();
    internal ZDO? GetZDO(ZDOID id) => Objects.TryGetValue(id, out var zdo) ? zdo : null;
}
internal sealed class ZNetScene
{
    internal static readonly ZNetScene instance = new();
    internal readonly Dictionary<ZDOID,GameObject> Objects = new();
    internal readonly Dictionary<int,GameObject> Prefabs = new();
    internal GameObject? FindInstance(ZDOID id) => Objects.TryGetValue(id, out var go) ? go : null;
    internal GameObject? GetPrefab(int hash) => Prefabs.TryGetValue(hash, out var go) ? go : null;
}
namespace UnityEngine
{
    internal sealed class GameObject
    {
        internal string name = "";
        internal Character? Actor;
        internal T? GetComponent<T>() where T:class => typeof(T) == typeof(BaseAI) ? Actor?.GetBaseAI() as T : Actor as T;
    }
    internal struct Vector3
    {
        internal float X;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new() { X = a.X - b.X };
        internal float sqrMagnitude => X * X;
    }
    internal static class Time { internal static float time = 100; }
    internal static class Mathf
    {
        internal static float Max(float a,float b) => Math.Max(a,b);
        internal static float Clamp01(float a) => Math.Min(1,Math.Max(0,a));
        internal static bool Approximately(float a,float b) => Math.Abs(a-b) < 1e-5;
    }
}
internal static class Hashes { internal static int GetStableHashCode(this string s) => s.GetHashCode(); }
internal static class Utils { internal static string GetPrefabName(GameObject go) => go.name; }
internal class Character
{
    internal static IEnumerable<Character> GetAllCharacters() => ZNetScene.instance.Objects.Values.Select(o => o.Actor!);
    internal ZDO Data = new();
    internal GameObject gameObject = new();
    internal Character transform => this;
    internal int rotation => 0;
    internal float X, Healing, m_backstabTime = -99999;
    internal bool Enemy;
    internal SEMan Effects = new();
    internal bool IsDead() => false;
    internal bool IsPlayer() => this is Player;
    internal readonly BaseAI Ai = new();
    internal BaseAI? GetBaseAI() => IsPlayer() ? null : Ai;
    internal SEMan GetSEMan() => Effects;
    internal ZDOID GetZDOID() => Data.m_uid;
    internal Vector3 GetCenterPoint() => new() { X = X };
    internal void Heal(float v) => Healing += v;
}
internal class Humanoid : Character { }
internal class Player : Humanoid
{
    internal static Player m_localPlayer = null!;
    internal float Sneak;
    internal void RaiseSkill(Skills.SkillType _, float amount) => Sneak += amount;
}
internal class BaseAI
{
    internal bool Alerted;
    internal bool IsAlerted() => Alerted;
    internal static bool IsEnemy(Player p, Character c) => c.Enemy;
}
internal class Skills { internal enum SkillType { Sneak } }
internal class HitData
{
    internal Player Player = null!;
    internal float m_backstabBonus = 3;
    internal ZDOID m_attacker => Player.GetZDOID();
    internal Character GetAttacker() => Player;
}
internal class SEMan
{
    internal SE_Shield? Shield;
    internal SE_Shield? GetStatusEffect(int hash) => Shield;
    internal bool RemoveStatusEffect(int hash, bool _ = false) { Shield = null; return true; }
}
internal class SE_Shield
{
    internal Character? m_character => null;
    internal float Remaining = 20;
    internal int NameHash() => 7;
    internal void OnDamaged() { }
    internal bool IsDone() => false;
}
internal class ObjectDB
{
    internal static readonly ObjectDB instance = new();
    internal GameObject? GetItemPrefab(int hash) => ZNetScene.instance.GetPrefab(hash);
}
internal class ItemDrop { internal class ItemData { } }
internal class Attack { internal Character m_character = null!; internal ItemDrop.ItemData m_weapon = new(); }
internal class ZNetView { internal const long Everybody = 0; internal void InvokeRPC(long to, string name) { } }

namespace SecondaryAttacks
{
    internal class ActiveSecondaryAttack { internal bool Triggered; internal SecondaryAttackDefinition Definition = null!; }
    internal class SecondaryAttackDefinition { internal string PrefabName = ""; internal object Behavior = null!; internal float DurabilityFactor => 1; }
    internal class MeleePresetCooldownDefinition { internal float Cooldown = 30, CooldownReductionFactor = 0.5f; }
    internal class SummonEmpowerSecondaryBehavior
    {
        internal MeleePresetCooldownDefinition PresetCooldown = new();
        internal float Radius = 10, MoveSpeedFactor = 2, AttackSpeedFactor = 3, Duration = 20;
        internal string[] SummonSourcePrefabs = { "Summon" };
    }
    internal class ShieldConvertSecondaryBehavior
    {
        internal MeleePresetCooldownDefinition PresetCooldown = new();
        internal float Radius = 10, HealFactor = 0.5f;
        internal int ShieldStatusEffectHash = 7;
    }
    internal static class SecondaryAttackRuntimeFacade
    {
        internal static Dictionary<string,SecondaryAttackDefinition> Definitions = new();
        internal static bool TryGetDefinition(string name, out SecondaryAttackDefinition def) => Definitions.TryGetValue(name,out def!);
        internal static bool TryGetDefinition(ItemDrop.ItemData _, out SecondaryAttackDefinition def) { def = null!; return false; }
    }
    internal static class SecondaryAttackManager
    {
        internal static double GetNetworkTimeSeconds() => Time.time;
        internal static bool HasCharacterAuthority(Character c) => c.Data.Owner == ZNet.GetUID();
        internal static bool TryGetCharacterZdo(Character c, out ZNetView? view,out ZDO? data) { view = new(); data = c.Data; return true; }
        internal static bool TryGetShieldRemaining(Character c,int preferredStatusEffectHash,out SE_Shield? shield,out float remaining,out float remainingTime)
        { shield = c.Effects.Shield; remaining = shield?.Remaining ?? 0; remainingTime = 20; return shield != null; }
        internal static void PlayTriggeredAttackEffects(Attack a,float d) { }
        internal static void EnsureRuntimeWeaponDefinitionApplied(ItemDrop.ItemData i) { }
    }
    internal static class SecondaryAttackFacade { internal static Snapshot CurrentAppliedWorldSnapshot = new(); internal class Snapshot { internal int ApplyRevision => 1; } }
    internal static class SecondaryAttacksPlugin { internal static Setting BackstabSneakSkillRaiseAmount = new(); internal class Setting { internal float Value = 1; } }
    internal static class SecondaryAttackCooldownGroupResolver { internal static string ResolveMeleeGroup(string preset,MeleePresetCooldownDefinition c) => preset; }
    internal static class MeleePresetCooldownSystem
    {
        internal static bool TryConsume(Character c, ItemDrop.ItemData w, string p, MeleePresetCooldownDefinition d) => true;
        internal static bool IsReady(Character c, string p, MeleePresetCooldownDefinition d) => true;
    }
    internal static class SecondaryAttackNamedEffectSystem { internal static void Create(string name,Vector3 v,int r,string context) { } }
    internal static class OverheadStatusUiManager { internal static void RefreshTrackedCharacter(Character c) { } }
    internal static class ShieldAccess { internal static Character? GetSeManCharacter(SEMan se) => null; }
}
