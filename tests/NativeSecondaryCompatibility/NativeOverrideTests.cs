using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using MagicPlugin.Functions;
using SecondaryAttacks;
using UnityEngine;

internal static class NativeOverrideTests
{
    private sealed class MagicPluginMarker { }
    private static int _assertions;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        _assertions++;
    }

    private static GameObject Weapon(string name, bool bloodMagic = false, string animation = "native") => new(name, new ItemDrop
    {
        m_itemData = new()
        {
            m_shared = new()
            {
                m_itemType = bloodMagic ? ItemDrop.ItemData.ItemType.TwoHandedWeapon : ItemDrop.ItemData.ItemType.OneHandedWeapon,
                m_skillType = bloodMagic ? Skills.SkillType.BloodMagic : Skills.SkillType.ElementalMagic,
                m_attack = new()
                {
                    m_attackType = Attack.AttackType.Projectile, m_attackAnimation = "staff_fireball",
                    m_attackProjectile = new("primary", component: new Projectile())
                },
                m_secondaryAttack = new()
                {
                    m_attackAnimation = animation, m_attackEitr = 80,
                    m_attackProjectile = new("native_payload", component: new Aoe())
                }
            }
        }
    });

    private static ItemDrop.ItemData.SharedData Shared(GameObject item) => item.Item!.m_itemData.m_shared;
    private static bool Preserved(GameObject item) => NativeSecondaryAttackCompat.ShouldPreserveNativeSecondary(item.name, item.Item!);
    private static ObjectDB Db(params GameObject[] items) { var db = new ObjectDB(); db.m_items.AddRange(items); return db; }
    private static void Reapply(ObjectDB db)
    {
        SecondaryAttackObjectDbStateStore.Restore(db);
        NativeSecondaryAttackCompat.PrepareForApply(db);
    }

    private static void Replace(ObjectDB db, GameObject item)
    {
        NativeSecondaryAttackCompat.CaptureMagicWeaponOverride(item.name, item.Item!);
        SecondaryAttackObjectDbStateStore.CaptureSecondaryAttack(db, item.name, Shared(item).m_secondaryAttack);
        Shared(item).m_secondaryAttack = new() { m_attackAnimation = "SA", m_attackEitr = 12 };
    }

    public static int Run(string mode)
    {
        bool loaded = mode == "override";
        if (loaded)
        {
            Chainloader.PluginInfos.Add(NativeSecondaryAttackCompat.MagicSupremacyGuid, new PluginInfo(new MagicSupremacyPlugin()));
            Chainloader.PluginInfos.Add(NativeSecondaryAttackCompat.WizardryGuid, new PluginInfo(new WizardryPlugin()));
            Chainloader.PluginInfos.Add(NativeSecondaryAttackCompat.VikingsMagicGuid, new PluginInfo(new object()));
            Chainloader.PluginInfos.Add(SecondaryAttacksPlugin.MagicPluginGuid, new PluginInfo(new MagicPluginMarker()));
            Chainloader.PluginInfos.Add(HunterLegacyCompat.PluginGuid, new PluginInfo(new object()));
        }
        HunterLegacyCompat.Initialize();
        var settings = new ConfigEntry<NativeSecondaryOverrideMode>[]
        {
            SecondaryAttacksPlugin.MagicSupremacyNativeSecondaryOverride,
            SecondaryAttacksPlugin.WizardryNativeSecondaryOverride,
            SecondaryAttacksPlugin.MagicPluginNativeSecondaryOverride,
            SecondaryAttacksPlugin.VikingsMagicNativeSecondaryOverride
        };
        var weapons = new[]
        {
            Weapon("StaffFirecallerBlaster_DO"), Weapon("StaffBlackforest_TW", bloodMagic: true),
            Weapon("BMP_FlameScepter"), Weapon("RDM_staff_plains")
        };
        // Every fixture also satisfies a generic preservation rule: Override
        // must bypass that rule for the identified owner, not for other mods.
        var discoveredMagic = Weapon("DiscoveredMagicStaff");
        var discoveredWizardry = Weapon("DiscoveredWizardryStaff");
        MagicSupremacyPlugin.MainAssetBundle = new AssetBundle("assets/DiscoveredMagicStaff.prefab");
        ItemManager.PrefabManager.Register(discoveredWizardry);
        var db = Db(weapons.Concat(new[] { discoveredMagic, discoveredWizardry }).ToArray());
        Reapply(db);
        foreach (GameObject weapon in weapons) Check(Preserved(weapon), weapon.name + " default Off preserves native");

        for (int selected = 0; selected < settings.Length; selected++)
        {
            settings[selected].Value = NativeSecondaryOverrideMode.Override;
            for (int owner = 0; owner < weapons.Length; owner++)
                Check(Preserved(weapons[owner]) == !(loaded && selected == owner), "only matching loaded owner may override");
            Check(Preserved(discoveredMagic) == !(loaded && selected == 0), "discovered Magic Supremacy ownership");
            Check(Preserved(discoveredWizardry) == !(loaded && selected == 1), "discovered Wizardry ownership");
            settings[selected].Value = NativeSecondaryOverrideMode.Off;
        }

        foreach (ConfigEntry<NativeSecondaryOverrideMode> setting in settings) setting.Value = NativeSecondaryOverrideMode.Override;
        foreach (string name in new[] { "Foreign_TW", "Foreign_DO", "BMP_FlameScepter_Clone", "BMP_UnknownScepter", "RDM_staff_future", "RDM_wand_plains" })
            Check(Preserved(Weapon(name)), "unreviewed names/generic protection retained: " + name);
        Check(Preserved(Weapon("ForeignBloodStaff", bloodMagic: true)), "foreign BloodMagic protection retained");
        var hunter = Weapon("BowEvoCoreBlackforest_DO");
        Check(HunterLegacyCompat.ShouldSkipWeapon(hunter.name, hunter.Item!, false) == loaded, "Hunter automatic exclusion unaffected");
        Check(HunterLegacyCompat.ShouldSkipWeapon(hunter.name, hunter.Item!, true) == loaded, "Hunter explicit YAML exclusion unaffected");

        for (int owner = 0; owner < weapons.Length; owner++)
        {
            var item = weapons[owner];
            var primary = Shared(item).m_attack;
            var payload = Shared(item).m_secondaryAttack.m_attackProjectile;
            foreach (bool nextWorld in new[] { false, true })
            {
                settings[owner].Value = NativeSecondaryOverrideMode.Override;
                Replace(db, item); // Existing world-apply capture before replacement.
                settings[owner].Value = NativeSecondaryOverrideMode.Off;
                Reapply(nextWorld ? Db(item) : db);
                Check(Preserved(item) && Shared(item).m_secondaryAttack.m_attackAnimation == "native", item.name + " Off restores native");
                Check(Shared(item).m_secondaryAttack.m_attackEitr == 80, item.name + " restores cost");
                Check(ReferenceEquals(Shared(item).m_secondaryAttack.m_attackProjectile, payload), item.name + " restores payload");
                Check(ReferenceEquals(Shared(item).m_attack, primary), item.name + " never changes primary");
            }
            settings[owner].Value = (NativeSecondaryOverrideMode)999;
            Check(Preserved(item), "unknown enum cannot opt into overwrite");
            settings[owner].Value = NativeSecondaryOverrideMode.Off;
        }

        var scepter = weapons[2];
        settings[2].Value = NativeSecondaryOverrideMode.Override;
        Replace(db, scepter);
        ConfigSetup._flameScepterSource!.Value = MagicSource.Stamina;
        ConfigSetup._flameScepterMagicSourceSecondary!.Value = 64;
        settings[2].Value = NativeSecondaryOverrideMode.Off;
        Reapply(Db(scepter));
        Check(Shared(scepter).m_secondaryAttack.m_attackStamina == (loaded ? 64 : 0), "MagicPlugin restores current stamina cost");
        Check(Shared(scepter).m_secondaryAttack.m_attackEitr == (loaded ? 0 : 80), "MagicPlugin restores current resource source");

        foreach (string name in new[] { "StaffGolem_TW", "StaffFirecallerRing_DO", "BMP_LightningScepter", "RDM_staff_begin" })
        {
            var empty = Weapon(name, animation: "");
            var emptyDb = Db(empty);
            Reapply(emptyDb);
            foreach (NativeSecondaryOverrideMode value in new[] { NativeSecondaryOverrideMode.Off, NativeSecondaryOverrideMode.Override })
            {
                foreach (var setting in settings) setting.Value = value;
                Check(!Preserved(empty), name + " empty native remains eligible in " + value);
                Check(SecondaryAttackWeaponFamilyResolver.ResolveRangedFamily(empty.Item!) != RangedAutomaticWeaponFamily.None,
                    name + " retains automatic family in " + value);
            }
            Replace(emptyDb, empty);
            foreach (var setting in settings) setting.Value = NativeSecondaryOverrideMode.Off;
            Reapply(Db(empty));
            Check(!Preserved(empty) && Shared(empty).m_secondaryAttack.m_attackAnimation == "", name + " empty native survives world change");
        }
        Console.WriteLine($"PASS {mode}: {_assertions} assertions; ownership/policy/restoration doubles, no game execution.");
        return 0;
    }
}
