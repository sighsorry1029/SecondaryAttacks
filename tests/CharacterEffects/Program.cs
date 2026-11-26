using SecondaryAttacks;
using UnityEngine;

internal static class Program
{
    private static readonly ZNetPeer AliceAtServer = new(2), BobAtServer = new(3);
    private static readonly ZNetPeer ServerAtAlice = new(1), ServerAtBob = new(1);
    private static Player _alice = null!, _bob = null!;
    private static int _checks;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        _checks++;
    }

    private static void Switch(long local)
    {
        var net = ZNet.instance;
        net.Local = local;
        net.Server = local == 1;
        Player.m_localPlayer = local == 2 ? _alice : local == 3 ? _bob : null!;
        net.Peers.Clear();
        if (net.Server) net.Peers.AddRange(new[] { AliceAtServer, BobAtServer });
        else net.Peers.Add(local == 2 ? ServerAtAlice : ServerAtBob);
        foreach (var peer in net.Peers) CharacterEffectNetwork.AddPeer(peer);
    }

    private static T Actor<T>(long owner, uint number, string prefab, long? creator = null) where T:Character,new()
    {
        T actor = new();
        actor.Data = new ZDO { Owner = owner, m_uid = new ZDOID(creator ?? owner, number), Prefab = prefab.GetStableHashCode() };
        actor.gameObject = new GameObject { name = prefab, Actor = actor };
        ZNetScene.instance.Objects.Add(actor.GetZDOID(), actor.gameObject);
        ZNetScene.instance.Prefabs[actor.Data.Prefab] = actor.gameObject;
        ZDOMan.instance.Objects.Add(actor.GetZDOID(), actor.Data);
        return actor;
    }

    private static SecondaryAttackDefinition Weapon(string name, object behavior)
    {
        var def = new SecondaryAttackDefinition { PrefabName = name, Behavior = behavior };
        ZNetScene.instance.Prefabs.Add(name.GetStableHashCode(), new GameObject { name = name });
        SecondaryAttackRuntimeFacade.Definitions.Add(name, def);
        return def;
    }

    private static (string, byte[]) Cast(SecondaryAttackDefinition def)
    {
        Switch(2);
        var attack = new Attack { m_character = _alice };
        Check(StaffRuntimeSystem.TryTriggerStaffSpecialFromRuntimeFacade(attack, new ActiveSecondaryAttack { Definition = def }),
            "staff trigger");
        return ServerAtAlice.m_rpc.Outbox.Last();
    }

    public static void Main()
    {
        _alice = Actor<Player>(2, 1, "Player");
        _bob = Actor<Player>(3, 1, "Player");
        AliceAtServer.m_characterID = _alice.GetZDOID();
        BobAtServer.m_characterID = _bob.GetZDOID();
        var first = Actor<Character>(3, 2, "Summon");
        var second = Actor<Character>(3, 3, "Summon", creator: 0);
        var other = Actor<Character>(3, 4, "Other");
        var shield = Weapon("ShieldStaff", new ShieldConvertSecondaryBehavior());
        var empower = Weapon("SummonStaff", new SummonEmpowerSecondaryBehavior());
        Switch(1);
        CharacterEffectNetwork.Enable();

        first.Effects.Shield = new();
        second.Effects.Shield = new();
        other.Effects.Shield = new();
        _alice.Data.Weapon = shield.PrefabName.GetStableHashCode();
        var cast = Cast(shield);
        Switch(1);
        AliceAtServer.m_rpc.Receive(cast, BobAtServer.m_rpc);
        BobAtServer.m_rpc.Receive(cast);
        Check(BobAtServer.m_rpc.Outbox.Count == 0, "connection and caster must match");
        AliceAtServer.m_rpc.Receive(cast);
        AliceAtServer.m_rpc.Receive(cast);
        Check(BobAtServer.m_rpc.Outbox.Count == 1, "one approval for the owner's targets");
        var approved = BobAtServer.m_rpc.Outbox.Single();
        _alice.Data.Weapon = 0; // already cast
        other.Enemy = true;
        Switch(3);
        ServerAtBob.m_rpc.Receive(approved, ServerAtAlice.m_rpc);
        Check(first.Healing == 0, "only the active server connection may approve");
        ServerAtBob.m_rpc.Receive(approved);
        Check(first.Healing == 10 && second.Healing == 10 && other.Healing == 0, "local shields and live allegiance");
        first.Effects.Shield = new();
        ServerAtBob.m_rpc.Receive(approved);
        Check(first.Effects.Shield != null && first.Healing == 10, "a replay must leave the new shield intact");
        var noWeapon = Cast(shield);
        Switch(1);
        AliceAtServer.m_rpc.Receive(noWeapon);
        Check(BobAtServer.m_rpc.Outbox.Count == 1, "unobserved equipment");
        _alice.Data.Weapon = shield.PrefabName.GetStableHashCode();
        var early = Cast(shield);
        Switch(1);
        AliceAtServer.m_rpc.Receive(early);
        Check(BobAtServer.m_rpc.Outbox.Count == 1, "a fresh serial cannot bypass the minimum configured cooldown");

        _alice.Data.Weapon = empower.PrefabName.GetStableHashCode();
        var summonCast = Cast(empower);
        Switch(1);
        AliceAtServer.m_rpc.Receive(summonCast);
        second.X = 99;
        Time.time += 2;
        Switch(3);
        ServerAtBob.m_rpc.Receive(BobAtServer.m_rpc.Outbox.Last());
        Check(StaffRuntimeSystem.TryGetSummonEmpower(first, out float move, out float speed, out float seconds) &&
              move == 2 && speed == 3 && seconds == 18, "configured factors and expiry from cast time");
        Check(!StaffRuntimeSystem.TryGetSummonEmpower(second, out _, out _, out _) &&
              !StaffRuntimeSystem.TryGetSummonEmpower(other, out _, out _, out _), "radius and configured prefab");

        HitData hit = new() { Player = _alice };
        var state = BackstabSkillGainSystem.CaptureBackstabState(first, hit);
        var open = ServerAtBob.m_rpc.Outbox.Last();
        first.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(first, hit, state);
        var confirm = ServerAtBob.m_rpc.Outbox.Last();
        Switch(1);
        BobAtServer.m_rpc.Receive(open);
        ZDOMan.instance.Objects.Remove(first.GetZDOID());
        ZNetScene.instance.Objects.Remove(first.GetZDOID());
        BobAtServer.m_rpc.Receive(confirm);
        BobAtServer.m_rpc.Receive(confirm);
        Check(AliceAtServer.m_rpc.Outbox.Count == 1, "one reward after lethal hit and despawn");
        Switch(2);
        SecondaryAttacksPlugin.BackstabSneakSkillRaiseAmount.Value = 2;
        var reward = AliceAtServer.m_rpc.Outbox.Single();
        ServerAtAlice.m_rpc.Receive(reward);
        ServerAtAlice.m_rpc.Receive(reward);
        Check(_alice.Sneak == 2, "recipient config and single delivery");

        Switch(3);
        var miss = BackstabSkillGainSystem.CaptureBackstabState(second, hit);
        int before = ServerAtBob.m_rpc.Outbox.Count;
        BackstabSkillGainSystem.TryGrantForBackstab(second, hit, miss);
        Check(before == ServerAtBob.m_rpc.Outbox.Count, "unsuccessful backstab sends no confirmation");
        var missStart = ServerAtBob.m_rpc.Outbox.Last();
        Switch(1);
        AliceAtServer.m_rpc.Receive(missStart);
        AliceAtServer.m_rpc.Receive(confirm);
        Check(AliceAtServer.m_rpc.Outbox.Count == 1, "another connection cannot confirm the witness's hit");

        Switch(3);
        second.Ai.Alerted = true;
        before = ServerAtBob.m_rpc.Outbox.Count;
        var alerted = BackstabSkillGainSystem.CaptureBackstabState(second, hit);
        BackstabSkillGainSystem.TryGrantForBackstab(second, hit, alerted);
        Check(before == ServerAtBob.m_rpc.Outbox.Count, "ordinary alerted combat sends no messages");
        second.Ai.Alerted = false;
        var outer = BackstabSkillGainSystem.CaptureBackstabState(second, hit);
        var inner = BackstabSkillGainSystem.CaptureBackstabState(second, hit);
        second.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(second, hit, inner);
        BackstabSkillGainSystem.TryGrantForBackstab(second, hit, outer);
        var nested = ServerAtBob.m_rpc.Outbox.Skip(before).ToArray();
        Check(nested.Length == 3, "nested observations confirm one vanilla backstab");
        Switch(1);
        BobAtServer.m_rpc.Receive(nested[0]);
        BobAtServer.m_rpc.Receive(nested[1]);
        second.Data.Owner = 2;
        BobAtServer.m_rpc.Receive(nested[2]);
        Check(AliceAtServer.m_rpc.Outbox.Count == 2, "accepted victim ownership survives handoff");

        // A reconnect with the same player/peer IDs starts a new connection.
        first.Data.Owner = 3;
        ZDOMan.instance.Objects[first.GetZDOID()] = first.Data;
        Switch(3);
        Time.time++;
        var reconnectHit = BackstabSkillGainSystem.CaptureBackstabState(first, hit);
        var beginReconnect = ServerAtBob.m_rpc.Outbox.Last();
        first.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(first, hit, reconnectHit);
        var endReconnect = ServerAtBob.m_rpc.Outbox.Last();
        Switch(1);
        BobAtServer.m_rpc.Receive(beginReconnect);
        CharacterEffectNetwork.RemovePeer(AliceAtServer);
        CharacterEffectNetwork.AddPeer(AliceAtServer);
        BobAtServer.m_rpc.Receive(endReconnect);
        Check(AliceAtServer.m_rpc.Outbox.Count == 2, "old reward cannot cross an attacker reconnect");

        Switch(2);
        var localHit = BackstabSkillGainSystem.CaptureBackstabState(second, hit);
        second.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(second, hit, localHit);
        Check(_alice.Sneak == 4, "local owner receives configured XP directly");
        Switch(1);
        var dedicatedVictim = Actor<Character>(1, 9, "Summon");
        var serverHit = BackstabSkillGainSystem.CaptureBackstabState(dedicatedVictim, hit);
        dedicatedVictim.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(dedicatedVictim, hit, serverHit);
        Check(AliceAtServer.m_rpc.Outbox.Count == 3, "dedicated owner reports a remote player's backstab");
        Switch(2);
        SecondaryAttacksPlugin.BackstabSneakSkillRaiseAmount.Value = 0;
        ServerAtAlice.m_rpc.Receive(AliceAtServer.m_rpc.Outbox.Last());
        Check(_alice.Sneak == 4, "disabled XP remains disabled on delivery");
        SecondaryAttacksPlugin.BackstabSneakSkillRaiseAmount.Value = 1;
        Switch(1);
        Time.time++;
        var stale = BackstabSkillGainSystem.CaptureBackstabState(dedicatedVictim, hit);
        Time.time += 11;
        dedicatedVictim.m_backstabTime = Time.time;
        BackstabSkillGainSystem.TryGrantForBackstab(dedicatedVictim, hit, stale);
        Check(AliceAtServer.m_rpc.Outbox.Count == 3, "an expired receipt grants no reward");
        CharacterEffectNetwork.Clear();
        BobAtServer.m_rpc.Receive(open);
        BobAtServer.m_rpc.Receive(confirm);
        Check(AliceAtServer.m_rpc.Outbox.Count == 3, "world teardown removes peer handlers");
        Console.WriteLine($"{_checks} character effect checks passed.");
    }
}
