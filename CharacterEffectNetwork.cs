using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SecondaryAttacks;

// These effects change another owner's state. Each handler belongs to a direct,
// established peer connection. The server forwards approvals on that connection.
internal static class CharacterEffectNetwork
{
    private const string CastRequest = "SecondaryAttacks.Cast.v1";
    private const string CastApproval = "SecondaryAttacks.ApplyCast.v1";
    private const string HitStart = "SecondaryAttacks.BeginBackstab.v1";
    private const string HitSuccess = "SecondaryAttacks.ConfirmBackstab.v1";
    private const string SkillApproval = "SecondaryAttacks.ApplyBackstab.v1";
    private const double MaxAge = 10d;
    private const int MaxTargets = 4096;
    private const int TargetBytes = sizeof(long) + sizeof(uint); // ZPackage.Write(ZDOID)
    private const int HeaderBytes = sizeof(int) + sizeof(bool);
    private static readonly Dictionary<ZNetPeer, Link> Links = new();
    private static readonly HitWindow HostHits = new();
    private static bool _enabled;
    private static long _sequence;

    internal static void Enable()
    {
        _enabled = true;
        if (ZNet.instance != null)
            foreach (ZNetPeer peer in ZNet.instance.GetPeers()) AddPeer(peer);
    }

    internal static void Disable()
    {
        _enabled = false;
        Clear();
    }

    internal static void Clear()
    {
        foreach (Link link in Links.Values) link.Unregister();
        Links.Clear();
        HostHits.Clear();
        // Keep sequence numbers unique across worlds and connections in this process.
    }

    internal static void AddPeer(ZNetPeer peer)
    {
        if (!_enabled || !peer.IsReady() || Links.ContainsKey(peer)) return;
        Link link = new(peer);
        Links.Add(peer, link);
        link.Register(ZNet.instance.IsServer());
    }

    internal static void RemovePeer(ZNetPeer peer)
    {
        if (!Links.TryGetValue(peer, out Link link)) return;
        link.Unregister();
        Links.Remove(peer);
    }

    private static double Now => SecondaryAttackManager.GetNetworkTimeSeconds();
    private static bool Fresh(double time, double now) => time >= now - MaxAge && time <= now + 2d;

    private static Link? GetLink(ZNetPeer? peer) =>
        peer != null && Links.TryGetValue(peer, out Link link) ? link : null;

    internal static void SendCast(Player player, SecondaryAttackDefinition definition, double started, List<ZDOID> targets)
    {
        if (!_enabled || player != Player.m_localPlayer || ZNet.instance == null) return;
        ZDOID caster = player.GetZDOID();
        int weapon = definition.PrefabName.GetStableHashCode();
        bool empower = definition.Behavior is SummonEmpowerSecondaryBehavior;
        if (ZNet.instance.IsServer())
        {
            ForwardCast(caster, weapon, empower, started, targets, definition);
        }
        else if (GetLink(ZNet.instance.GetServerPeer()) is Link server && targets.Count <= MaxTargets)
        {
            server.Peer.m_rpc.Invoke(CastRequest, ++_sequence, new ObjectId(caster), started, new CastTargets(weapon, empower, targets));
        }
    }

    // Only existing objects can participate. The normal ZDOID reader interns
    // unknown creators in a process-wide table, even for a rejected request.
    internal struct ObjectId : ISerializableParameter
    {
        private static readonly List<long>? KnownCreators =
            AccessTools.Field(typeof(ZDOID), "m_userIDs")?.GetValue(null) as List<long>;
        internal ZDOID Value;
        internal ObjectId(ZDOID value) => Value = value;
        public void Serialize(ref ZPackage pkg) => pkg.Write(Value);
        public void Deserialize(ref ZPackage pkg) => Value = Read(pkg);

        internal static ZDOID Read(ZPackage pkg)
        {
            long creator = pkg.ReadLong();
            uint number = pkg.ReadUInt();
            return KnownCreators?.Contains(creator) == true ? new ZDOID(creator, number) : ZDOID.None;
        }
    }

    // Always the trailing RPC parameter. Bound the original buffer before
    // allocating the list of targets.
    internal sealed class CastTargets : ISerializableParameter
    {
        internal int Weapon;
        internal bool Empower;
        internal List<ZDOID>? Ids;

        public CastTargets() { } // Created by ZRpc's parameter deserializer.
        internal CastTargets(int weapon, bool empower, List<ZDOID> ids)
        {
            Weapon = weapon;
            Empower = empower;
            Ids = ids;
        }

        public void Serialize(ref ZPackage pkg)
        {
            pkg.Write(Weapon);
            pkg.Write(Empower);
            foreach (ZDOID id in Ids!) pkg.Write(id);
        }

        public void Deserialize(ref ZPackage pkg)
        {
            int bytes = pkg.Size() - pkg.GetPos() - HeaderBytes;
            int count = bytes / TargetBytes;
            if (count < 1 || count > MaxTargets || bytes % TargetBytes != 0) return;
            Weapon = pkg.ReadInt();
            Empower = pkg.ReadBool();
            Ids = new List<ZDOID>(count);
            for (int i = 0; i < count; i++)
            {
                ZDOID id = ObjectId.Read(pkg);
                if (!id.IsNone()) Ids.Add(id);
            }
        }
    }

    // Resolve owner IDs from server ZDOs. A dedicated server does not have to
    // instantiate the caster, shields or targets to forward the cast.
    private static void ForwardCast(ZDOID caster, int weapon, bool empower, double started,
        IEnumerable<ZDOID> targets, SecondaryAttackDefinition definition)
    {
        Dictionary<Link, List<ZDOID>> recipients = new();
        Player? localCaster = ZNetScene.instance?.FindInstance(caster)?.GetComponent<Player>();
        foreach (ZDOID id in targets)
        {
            ZDO? zdo = ZDOMan.instance.GetZDO(id);
            if (zdo == null || zdo.GetOwner() == 0 ||
                ZNetScene.instance?.GetPrefab(zdo.GetPrefab())?.GetComponent<Character>() == null) continue;
            if (zdo.GetOwner() == ZNet.GetUID())
            {
                if (localCaster != null) ApplyTarget(localCaster, id, definition, started);
            }
            else if (GetLink(ZNet.instance.GetPeer(zdo.GetOwner())) is Link link)
            {
                if (!recipients.TryGetValue(link, out List<ZDOID> ids)) recipients.Add(link, ids = new());
                ids.Add(id);
            }
        }
        foreach (var recipient in recipients)
        {
            recipient.Key.Peer.m_rpc.Invoke(CastApproval, ++_sequence, new ObjectId(caster), started,
                new CastTargets(weapon, empower, recipient.Value));
        }
    }

    private static void ApplyTarget(Player caster, ZDOID targetId, SecondaryAttackDefinition definition, double started)
    {
        ZNetScene scene = ZNetScene.instance;
        if (scene == null) return;
        Character? target = scene.FindInstance(targetId)?.GetComponent<Character>();
        if (target != null) StaffRuntimeSystem.ApplyApprovedTarget(caster, target, definition, started);
    }

    internal static long BeginHit(Character victim, Player attacker)
    {
        if (!_enabled || ZNet.instance == null) return 0;
        long serial = ++_sequence;
        if (ZNet.instance.IsServer())
        {
            HostHits.Begin(serial, attacker.GetZDOID(), Now);
        }
        else if (GetLink(ZNet.instance.GetServerPeer()) is Link server)
        {
            server.Peer.m_rpc.Invoke(HitStart, serial, new ObjectId(victim.GetZDOID()), new ObjectId(attacker.GetZDOID()), Now);
        }
        else return 0;
        return serial;
    }

    internal static void ConfirmHit(long serial)
    {
        if (!_enabled || ZNet.instance == null) return;
        if (ZNet.instance.IsServer()) HostHits.Confirm(serial);
        else GetLink(ZNet.instance.GetServerPeer())?.Peer.m_rpc.Invoke(HitSuccess, serial);
    }

    private static bool IsLocalPlayer(ZDOID player) =>
        Player.m_localPlayer != null && Player.m_localPlayer.GetZDOID() == player && SecondaryAttackManager.HasCharacterAuthority(Player.m_localPlayer);

    private sealed class HitWindow
    {
        // Each damage prefix precedes its postfix on the same ordered connection.
        // Nested hits get independent slots. Failed/interrupted hits expire and
        // never retain a Character, connection or pooled ZDO.
        private readonly (long Serial, ZDOID Attacker, long Connection, double At)[] _hits =
            new (long, ZDOID, long, double)[64];

        internal void Clear() => Array.Clear(_hits, 0, _hits.Length);

        internal void Begin(long serial, ZDOID attacker, double now)
        {
            ZDO? player = ZDOMan.instance.GetZDO(attacker);
            if (player == null || ZNetScene.instance?.GetPrefab(player.GetPrefab())?.GetComponent<Player>() == null) return;
            Link? recipient = GetLink(ZNet.instance.GetPeer(player.GetOwner()));
            if (recipient == null ? !IsLocalPlayer(attacker) : recipient.Peer.m_characterID != attacker) return;
            _hits[serial % _hits.Length] = (serial, attacker, recipient?.Connection ?? 0, now);
        }

        internal void Confirm(long serial)
        {
            if (serial <= 0) return;
            long slot = serial % _hits.Length;
            var hit = _hits[slot];
            if (hit.Serial != serial) return;
            _hits[slot] = default;
            if (!Fresh(hit.At, Now)) return;
            if (hit.Connection == 0)
            {
                if (IsLocalPlayer(hit.Attacker)) BackstabSkillGainSystem.GrantLocal(Player.m_localPlayer);
                return;
            }
            ZDO? player = ZDOMan.instance.GetZDO(hit.Attacker);
            Link? recipient = player == null ? null : GetLink(ZNet.instance.GetPeer(player.GetOwner()));
            if (recipient?.Connection == hit.Connection && recipient.Peer.m_characterID == hit.Attacker)
                recipient.Peer.m_rpc.Invoke(SkillApproval, ++_sequence, hit.Attacker, hit.At);
        }
    }

    private sealed class Link
    {
        internal readonly ZNetPeer Peer;
        internal readonly long Connection = ++_sequence;
        private long _lastReceived;
        private ZDOID _cooldownPlayer;
        private int _cooldownRevision;
        private readonly Dictionary<string, double> _nextCast = new(StringComparer.OrdinalIgnoreCase);
        private HitWindow? _hits;

        internal Link(ZNetPeer peer) => Peer = peer;

        internal void Register(bool server)
        {
            if (server)
            {
                Peer.m_rpc.Register<long, ObjectId, double, CastTargets>(CastRequest, ReceiveCast);
                Peer.m_rpc.Register<long, ObjectId, ObjectId, double>(HitStart, ReceiveHitStart);
                Peer.m_rpc.Register<long>(HitSuccess, ReceiveHitSuccess);
            }
            else
            {
                Peer.m_rpc.Register<long, ObjectId, double, CastTargets>(CastApproval, ReceiveApprovedCast);
                Peer.m_rpc.Register<long, ZDOID, double>(SkillApproval, ReceiveSkill);
            }
        }

        internal void Unregister()
        {
            Peer.m_rpc.Unregister(CastRequest);
            Peer.m_rpc.Unregister(HitStart);
            Peer.m_rpc.Unregister(HitSuccess);
            Peer.m_rpc.Unregister(CastApproval);
            Peer.m_rpc.Unregister(SkillApproval);
        }

        private bool FromPeer(ZRpc rpc) => ZNet.instance != null && ZNet.instance.IsServer() &&
            ReferenceEquals(Peer.m_rpc, rpc) && ReferenceEquals(ZNet.instance.GetPeer(Peer.m_uid), Peer);

        private bool FromServer(ZRpc rpc) => ZNet.instance != null && !ZNet.instance.IsServer() &&
            ReferenceEquals(Peer.m_rpc, rpc) && ReferenceEquals(ZNet.instance.GetServerPeer(), Peer);

        private bool Accept(long serial)
        {
            if (serial <= _lastReceived) return false;
            _lastReceived = serial;
            return true;
        }

        // Skill level and the attack animation live on the caster. Enforce the
        // shortest legal cooldown for this group; the caster still pays the real cost.
        private bool AdmitCast(ZDOID caster, SecondaryAttackDefinition definition, double started)
        {
            if (!StaffRuntimeSystem.TryResolveStaffSpecialCooldown(definition, out string preset, out var cooldown))
                return false;
            int revision = SecondaryAttackFacade.CurrentAppliedWorldSnapshot.ApplyRevision;
            if (caster != _cooldownPlayer || revision != _cooldownRevision)
            {
                _nextCast.Clear();
                _cooldownPlayer = caster;
                _cooldownRevision = revision;
            }
            if (ZNet.instance.IsAdmin(Peer.m_socket.GetHostName()))
            {
                _nextCast.Clear();
                return true;
            }
            string group = SecondaryAttackCooldownGroupResolver.ResolveMeleeGroup(preset, cooldown);
            if (_nextCast.TryGetValue(group, out double ready) && started + 0.001d < ready) return false;
            _nextCast[group] = started + Mathf.Max(0f, cooldown.Cooldown) * (1f - Mathf.Clamp01(cooldown.CooldownReductionFactor));
            return true;
        }

        private void ReceiveCast(ZRpc rpc, long serial, ObjectId source, double started, CastTargets batch)
        {
            ZDOID caster = source.Value;
            double now = Now;
            if (!FromPeer(rpc) || !Accept(serial) || caster.IsNone() || caster != Peer.m_characterID ||
                !Fresh(started, now) || batch.Ids == null || batch.Ids.Count == 0) return;
            int weapon = batch.Weapon;
            ZDO? player = ZDOMan.instance.GetZDO(caster);
            if (player == null || player.GetOwner() != Peer.m_uid ||
                ZNetScene.instance?.GetPrefab(player.GetPrefab())?.GetComponent<Player>() == null ||
                (player.GetInt(ZDOVars.s_rightItem) != weapon && player.GetInt(ZDOVars.s_leftItem) != weapon) ||
                !StaffRuntimeSystem.TryGetStaffDefinition(weapon, batch.Empower, out SecondaryAttackDefinition definition) ||
                !AdmitCast(caster, definition, started)) return;

            ForwardCast(caster, weapon, batch.Empower, Math.Min(started, now), new HashSet<ZDOID>(batch.Ids), definition);
        }

        private void ReceiveApprovedCast(ZRpc rpc, long serial, ObjectId source, double started, CastTargets batch)
        {
            if (!FromServer(rpc) || !Accept(serial) || !Fresh(started, Now) || batch.Ids == null ||
                !StaffRuntimeSystem.TryGetStaffDefinition(batch.Weapon, batch.Empower, out SecondaryAttackDefinition definition)) return;
            ZNetScene scene = ZNetScene.instance;
            if (scene == null) return;
            Player? caster = scene.FindInstance(source.Value)?.GetComponent<Player>();
            if (caster == null) return;
            foreach (ZDOID id in batch.Ids) ApplyTarget(caster, id, definition, started);
        }

        private void ReceiveHitStart(ZRpc rpc, long serial, ObjectId victim, ObjectId attacker, double started)
        {
            if (!FromPeer(rpc) || !Accept(serial) || !Fresh(started, Now)) return;
            ZDO? witness = ZDOMan.instance.GetZDO(victim.Value);
            if (witness == null || witness.GetOwner() != Peer.m_uid) return;
            GameObject? prefab = ZNetScene.instance?.GetPrefab(witness.GetPrefab());
            if (prefab == null || prefab.GetComponent<Character>() == null || prefab.GetComponent<BaseAI>() == null) return;
            (_hits ??= new()).Begin(serial, attacker.Value, Now);
        }

        private void ReceiveHitSuccess(ZRpc rpc, long serial)
        {
            if (FromPeer(rpc)) _hits?.Confirm(serial);
        }

        private void ReceiveSkill(ZRpc rpc, long serial, ZDOID attacker, double started)
        {
            if (FromServer(rpc) && Accept(serial) && Fresh(started, Now) && IsLocalPlayer(attacker))
                BackstabSkillGainSystem.GrantLocal(Player.m_localPlayer);
        }
    }
}

[HarmonyPatch(typeof(ZRoutedRpc), nameof(ZRoutedRpc.AddPeer))]
internal static class CharacterEffectPeerAddedPatch
{
    private static void Postfix(ZNetPeer peer) => CharacterEffectNetwork.AddPeer(peer);
}

[HarmonyPatch(typeof(ZRoutedRpc), nameof(ZRoutedRpc.RemovePeer))]
internal static class CharacterEffectPeerRemovedPatch
{
    private static void Prefix(ZNetPeer peer) => CharacterEffectNetwork.RemovePeer(peer);
}

[HarmonyPatch(typeof(ZNet), "OnDestroy")]
internal static class CharacterEffectWorldDestroyPatch
{
    private static void Prefix(ZNet __instance)
    {
        if (__instance == ZNet.instance) CharacterEffectNetwork.Clear();
    }
}

[HarmonyPatch(typeof(ZNet), "StopAll")]
internal static class CharacterEffectWorldStopPatch
{
    private static void Prefix(ZNet __instance)
    {
        if (__instance == ZNet.instance) CharacterEffectNetwork.Clear();
    }
}
