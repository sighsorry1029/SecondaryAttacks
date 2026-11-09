using BepInEx;
using BepInEx.Bootstrap;
using SecondaryAttacks;
using UnityEngine;

internal static class ArcherTests
{
    private static int _assertions;

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
        _assertions++;
    }

    private static GameObject Weapon(string name, bool bowDraw = true)
    {
        var prefab = new GameObject(name, new ItemDrop());
        var item = prefab.Item!.m_itemData;
        item.m_dropPrefab = prefab;
        item.m_shared.m_itemType = ItemDrop.ItemData.ItemType.Bow;
        item.m_shared.m_skillType = Skills.SkillType.Bows;
        item.m_shared.m_attack = new Attack { m_bowDraw = bowDraw, m_attackType = Attack.AttackType.Projectile, m_attackAnimation = "bow_fire" };
        item.m_shared.m_secondaryAttack = new Attack { m_attackAnimation = "original" };
        return prefab;
    }

    internal static int Run(string mode)
    {
        bool loaded = mode == "archer";
        if (loaded)
        {
            // Identity/version is diagnostic; no whole-version runtime gate.
            Chainloader.PluginInfos.Add(VikingsArcherCompat.PluginGuid,
                new PluginInfo(new object()) { Metadata = new() { Version = new(99, 0, 0) } });
        }
        VikingsArcherCompat.Initialize();
        Check(SecondaryAttacksPlugin.ModLogger.Info.Count == (loaded ? 1 : 0), "optional startup logging");

        foreach (string name in new[] { "RDA_bow_meadows", "RDA_bow_bforest", "RDA_bow_swamp", "RDA_bow_mountain",
                     "RDA_bow_plains", "RDA_bow_mistlands", "RDA_bow_ashlands", "BowFineWood", "OtherModBow" })
        {
            GameObject bow = Weapon(name);
            Check(VikingsArcherCompat.ShouldSkipWeapon(name, bow.Item!, false) == loaded, name + " automatic policy");
        }
        Check(SecondaryAttacksPlugin.ModLogger.Warnings.Count == 0, "automatic exclusion is silent");
        GameObject explicitBow = Weapon("BowFineWood");
        Check(VikingsArcherCompat.ShouldSkipWeapon(explicitBow.name, explicitBow.Item!, true) == loaded, "explicit YAML excluded");
        VikingsArcherCompat.ShouldSkipWeapon("bowfinewood", explicitBow.Item!, true);
        Check(SecondaryAttacksPlugin.ModLogger.Warnings.Count == (loaded ? 1 : 0), "one warning per prefab ignoring case");

        GameObject unusual = Weapon("NoBowName");
        unusual.Item!.m_itemData.m_shared.m_itemType = ItemDrop.ItemData.ItemType.OneHandedWeapon;
        unusual.Item.m_itemData.m_shared.m_skillType = Skills.SkillType.ElementalMagic;
        Check(VikingsArcherCompat.ShouldPreserveWeapon(unusual.Item.m_itemData) == loaded, "scope matches primary bow-draw, not skill/type/name");
        unusual.Item.m_itemData.m_shared.m_attack.m_bowDraw = false;
        unusual.Item.m_itemData.m_shared.m_secondaryAttack.m_bowDraw = true;
        Check(!VikingsArcherCompat.ShouldPreserveWeapon(unusual.Item.m_itemData), "secondary-only bow-draw is outside Archer scope");
        Check(!VikingsArcherCompat.ShouldSkipWeapon("RDA_crossbow", Weapon("RDA_crossbow", false).Item!, true), "prefix does not imply protection");
        Check(!VikingsArcherCompat.ShouldPreserveWeapon(null), "null item");
        unusual.Item.m_itemData.m_shared.m_attack = null!;
        Check(!VikingsArcherCompat.ShouldPreserveWeapon(unusual.Item.m_itemData), "null primary");

        ObjectDB.instance = new ObjectDB();
        CheckRebind(loaded, true);
        CheckRebind(loaded, false);
        CheckNativeRestore(loaded);

        VikingsArcherCompat.Dispose();
        Check(!VikingsArcherCompat.ShouldPreserveWeapon(explicitBow.Item!.m_itemData), "dispose clears presence");
        SecondaryAttacksPlugin.ModLogger.Warnings.Clear();
        VikingsArcherCompat.Initialize();
        VikingsArcherCompat.ShouldSkipWeapon(explicitBow.name, explicitBow.Item!, true);
        Check(SecondaryAttacksPlugin.ModLogger.Warnings.Count == (loaded ? 1 : 0), "reinitialize resets warning state");
        Console.WriteLine($"PASS {mode}: {_assertions} assertions");
        return 0;
    }

    private static void CheckRebind(bool loaded, bool bowDraw)
    {
        GameObject prefab = Weapon(bowDraw ? "BowFineWood" : "CrossbowArbalest", bowDraw);
        // Inventory instances may carry an Archer-modified secondary different
        // from the ObjectDB template, even without any SA definition.
        var item = new ItemDrop.ItemData { m_dropPrefab = prefab };
        item.m_shared.m_attack = prefab.Item!.m_itemData.m_shared.m_attack.Clone();
        var snapshot = new SecondaryAttackAppliedWorldSnapshot();
        foreach (string policy in new[] { "missing", "configured", "dynamic" })
        {
            snapshot.ApplyRevision++;
            snapshot.DefinitionsByPrefabName.Clear();
            if (policy != "missing")
            {
                snapshot.DefinitionsByPrefabName.Add(prefab.name, new()
                {
                    ConfiguredSecondaryAttack = new Attack { m_attackAnimation = "configured" },
                    CooldownFallbackSecondaryAttack = new Attack { m_attackAnimation = "dynamic" },
                    DynamicOriginalSecondary = policy == "dynamic"
                });
            }
            Attack live = new() { m_attackAnimation = "manual_selection" };
            item.m_shared.m_secondaryAttack = live;
            SecondaryAttackRuntimeWeaponRebind.Apply(item, snapshot);
            if (loaded && bowDraw)
                Check(ReferenceEquals(item.m_shared.m_secondaryAttack, live), policy + " preserves Archer carrier identity");
            else
                Check(item.m_shared.m_secondaryAttack.m_attackAnimation == (policy == "missing" ? "original" : policy), policy + " retains normal rebind");

            // Same-revision use after a manual change must also retain live state.
            item.m_shared.m_secondaryAttack = live;
            SecondaryAttackRuntimeWeaponRebind.Apply(item, snapshot);
            Check(ReferenceEquals(item.m_shared.m_secondaryAttack, live), policy + " repeated equip keeps live state");
        }
        Player.m_localPlayer = new Player();
        Player.m_localPlayer.GetInventory().GetAllItems().Add(item);
        snapshot.ApplyRevision++;
        Attack inventoryCarrier = new() { m_attackAnimation = "inventory_carrier" };
        item.m_shared.m_secondaryAttack = inventoryCarrier;
        SecondaryAttackRuntimeWeaponRebind.RefreshLocalPlayerInventory(snapshot);
        Check(ReferenceEquals(item.m_shared.m_secondaryAttack, inventoryCarrier) == (loaded && bowDraw), "inventory refresh ownership");
        Player.m_localPlayer = null;
    }

    private static void CheckNativeRestore(bool loaded)
    {
        Chainloader.PluginInfos.Add(NativeSecondaryAttackCompat.MagicSupremacyGuid, new PluginInfo(new MagicSupremacyPlugin()));
        Chainloader.PluginInfos.Add(NativeSecondaryAttackCompat.WizardryGuid, new PluginInfo(new WizardryPlugin()));
        var db = new ObjectDB();
        var magicBow = Weapon("BowFrostcallerIce_DO");
        var wizardryBow = Weapon("FutureWizardryBow");
        ItemManager.PrefabManager.Register(wizardryBow);
        var staff = Weapon("StaffFirecallerBlaster_DO", false);
        db.m_items.AddRange(new[] { magicBow, wizardryBow, staff });
        NativeSecondaryAttackCompat.PrepareForApply(db);

        foreach (GameObject weapon in db.m_items)
        {
            Attack live = new() { m_attackAnimation = "live_native_update" };
            weapon.Item!.m_itemData.m_shared.m_secondaryAttack = live;
            NativeSecondaryAttackCompat.PrepareForApply(db);
            bool protectedBow = loaded && weapon != staff;
            Check(ReferenceEquals(weapon.Item.m_itemData.m_shared.m_secondaryAttack, live) == protectedBow,
                weapon.name + " native restoration respects ownership");
            var nextDb = new ObjectDB();
            nextDb.m_items.Add(weapon);
            NativeSecondaryAttackCompat.PrepareForApply(nextDb);
            Check(ReferenceEquals(weapon.Item.m_itemData.m_shared.m_secondaryAttack, live) == protectedBow,
                weapon.name + " ownership across worlds");
        }

        // Exercise the separate identity-scoped generic-magic restoration path.
        GameObject hybrid = Weapon("HybridMagicBow");
        var shared = hybrid.Item!.m_itemData.m_shared;
        shared.m_itemType = ItemDrop.ItemData.ItemType.OneHandedWeapon;
        shared.m_skillType = Skills.SkillType.ElementalMagic;
        shared.m_attack.m_attackProjectile = new GameObject("projectile", component: new Projectile());
        NativeSecondaryAttackCompat.CaptureMagicWeaponOverride(hybrid.name, hybrid.Item);
        Attack hybridLive = new() { m_attackAnimation = "hybrid_live" };
        shared.m_secondaryAttack = hybridLive;
        db.m_items.Add(hybrid);
        NativeSecondaryAttackCompat.PrepareForApply(db);
        Check(ReferenceEquals(shared.m_secondaryAttack, hybridLive) == loaded, "generic magic restoration respects Archer");
    }
}
