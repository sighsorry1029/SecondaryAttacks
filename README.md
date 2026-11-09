# SecondaryAttacks

![](https://i.ibb.co/PsySGSqH/sentinelcover.gif)

Adds secondary attacks for bows, staves, bombs, melee weapons, and Blood Magic, with auto presets, per-prefab overrides, summon tools, cooldown HUD, and localization. Preserves loaded weapons, adds an optional quickstep for knives and fist weapons, and improves Sneak and Blood Magic progression.

## Highlights

- Adds new secondary attacks for ranged weapons, melee weapons, bombs, elemental staves, and Blood Magic staves.
- Lets weapon groups use default presets from config while individual prefabs can be tuned through YAML.
- Syncs YAML configuration through ServerSync for dedicated servers and multiplayer clients.
- Supports cooldowns, durability cost, resource cost, ammo cost, skill gain, adrenaline gain, and HUD feedback.
- Shares cooldowns by automatically recognized weapon family, with preset-based fallback for unrecognized weapons; Blood Magic summon and shield families remain independent.
- Optionally replaces dodge with a fixed quickstep while a knife or Unarmed weapon is equipped.
- Remembers the last equipped shield and automatically equips it alongside a one-handed weapon when the left hand is empty.
- Includes compatibility support for MagicPlugin summon projectiles and the companion WarfareTweaks mod.

## Ranged Presets

`SecondaryAttacks.Ranged.yml` controls bows, crossbows, thrown bombs, and projectile staves. Weapon groups can be assigned a default preset in config, then individual prefabs can override that behavior in YAML.

### Sentinel

![](https://i.ibb.co/WWBPDnq6/sentinelgreen.gif)

Press the secondary attack key to spawn temporary sentinels that hover near you, search for targets, and fire on their own.

![](https://i.ibb.co/b5zS7vdB/extremesentinel.gif)

Sentinel count, lifetime, hover position, orbit speed, detection range, attack delay, and firing interval can all be tuned.

### Ranged Tuning

![](https://i.ibb.co/R42m619t/bowpresettest.gif)

Swap ranged presets by weapon group in config, or use `SecondaryAttacks.Ranged.yml` for per-prefab overrides.

![](https://i.ibb.co/F4ZJs2N3/fireballpresettest.gif)

Change spacing, interval, projectile speed, spread, damage, cost, and other preset values to build very different attacks from the same weapon.

### Spiral

![](https://i.ibb.co/B2q50Y9M/spiralburst.gif)

Spiral fires a configurable burst along a rotating pattern. Multi-projectile presets scale skill and adrenaline rewards so high projectile counts do not over-reward a single attack.

### Piercing

![](https://i.ibb.co/dwnYdtJK/piercingdundr.gif)

Piercing lets projectiles pass through enemies, with damage reduced after each character hit.

### Meteor

![](https://i.ibb.co/sd9wy7P6/greenmeteor.gif)

Meteor calls projectiles down from above. Count, interval, impact radius, spawn height, projectile scale, and area size are configurable.

### Volley

![](https://i.ibb.co/mrkq8chV/crossbowvolley.gif)

Volley drops aimed projectiles around a target point and can be especially strong against large enemies.

### Scatter

![](https://i.ibb.co/3yBLtsmT/bowscatter.gif)

Scatter splits after the first non-character hit, creating ricocheting projectiles that can catch nearby enemies.

![](https://i.ibb.co/kg1zqnQr/scatterfireball.gif)

Scattered projectiles lose speed and damage on each bounce through the `ricochetDecay` setting.

## Melee Presets

`SecondaryAttacks.Melee.yml` controls melee skills, copied throws, bombs, and utility-style secondaries. Several presets can use `copyFrom`, letting one weapon borrow another weapon's projectile or secondary attack pattern before applying its own preset behavior.

With FearNoSpear, recoverable copied throws carry the thrower's ID so other players cannot auto-pick up the landed weapon. Manual pickup and boomerang returns are unchanged. Use the updated versions on participating clients. FearNoSpear is optional, and virtual follow-up projectiles do not create protected item drops.

### Cleaving Thrust

![](https://i.ibb.co/NG62PSy/cleavingthrust.gif)

Greatswords can turn their secondary attack into a wider thrust with increased reach and push force.

### Rift Trail

![](https://i.ibb.co/0R82ZhFV/rifttrail.gif)

One-handed swords can leave a damaging rift trail that ticks against enemies inside it.

### Launch Slam

![](https://i.ibb.co/r2VmB8fF/launchslam.gif)

Maces can launch enemies into the air. When they land, nearby enemies take impact damage based on the falling target.

### Sneak Ambush

![](https://i.ibb.co/zh3ghDCN/sneakambush.gif)

Knives can charge an ambush while sneaking. Higher charge improves the aggro reset radius, non-aggro duration, and the next backstab window. Higher Sneak skill charges the attack faster.

### Aftershock

![](https://i.ibb.co/zW1gmBNX/aftershock1.gif)

Sledges can create forward-moving aftershocks with reduced damage and radius.

![](https://i.ibb.co/Kxq0MpNH/aftershockstay.gif)

Set the travel distance low and increase the delay to create a more stationary aftershock style.

### Knockback Chain

![](https://i.ibb.co/8yZwfGy/knockbackchain.gif)

Unarmed kicks can apply heavy push force, causing launched enemies to damage other nearby enemies on collision.

### Boomerang

![](https://i.ibb.co/B2vTtNvj/boomerang.gif)

One-handed axes can fly out in an arc, cut enemies or trees, then return to your hand.

### Impact Burst

![](https://i.ibb.co/p6Fp87XK/impactburst.gif)

Battleaxes can be thrown into an area burst that damages and pushes enemies near the impact point.

![](https://i.ibb.co/60nNWZjP/impactbursttree.gif)

Impact Burst can also be configured to affect destructibles such as trees.

### Spear Rain

![](https://i.ibb.co/h03YdLv/spearrain-1.gif)

Mark a target with your spear throw, then call additional spears down from above.

### Fracture Line

![](https://i.ibb.co/d0YPDxTc/fractureline.gif)

Pickaxe-style weapons can create a forward fracture that deals repeated damage to ore, rocks, and enemies along the line.

### Spinning Sweep

![](https://i.ibb.co/gbdbb7RJ/sweepingswip.gif)

Atgeirs can keep sweeping as long as you have enough stamina and durability to maintain the attack.

### Harvest Sweep

![](https://i.ibb.co/Pzg99DmX/harvestsweep.gif)

Scythes can use a steerable harvesting sweep for faster crop gathering.

### Sticky Detonator

![](https://i.ibb.co/1Y9kwYMr/stickydetonate2.gif)

Throw sticky bombs with the secondary attack key, then detonate active charges later with the block key.

![](https://i.ibb.co/r2PbW2Gd/stickydetonate.gif)

Blob bombs can be set up as delayed traps and detonated when enemies move into position.

### Overcharged Bomb

![](https://i.ibb.co/N2HWQ8RP/overchargedbomb.gif)

Overcharged Bomb greatly increases bomb damage and area size, at the cost of consuming multiple bombs at once.

## Quickstep

`Quickstep Enabled` defaults to on in fresh configurations. It replaces dodge with a short dash while an equipped weapon uses the `Knives` or `Unarmed` skill; bare fists are excluded. Existing saved config values are retained.

Quickstep uses fixed behavior: 200 horizontal acceleration for 0.25 seconds, full-duration invincibility without a shield, 0.15 seconds of invincibility with a shield, and a 0.5-second cooldown. Quickstep consumes 60% of the current vanilla dodge stamina cost. Pressing dodge again during the dash hands off to a regular roll for another 60%; without enough stamina, the dash continues and the second input is consumed. During the quickstep cooldown, a standalone regular roll remains available at its full vanilla cost. If the standalone `shudnal.Quickstep` plugin is loaded, the integrated implementation disables itself to avoid competing dodge patches.

## Last Equipped Shield

`Auto Equip Last Shield` is a client-only option that defaults to on. After a shield is successfully equipped, the mod remembers that exact item. Equipping a one-handed weapon later also equips the remembered shield when it is in the player inventory and the left hand is empty. Existing torches and other left-hand equipment are never replaced, and a missing or broken shield simply remains unequipped.

The remembered item survives inventory moves, storage, tombstones, and logout through namespaced item and player save data. If the standalone `vapok.mods.shieldmebruh` plugin is loaded, the integrated implementation disables itself to avoid competing equipment patches.

## Blood Magic

`SecondaryAttacks.BloodMagic.yml` adds special support for Blood Magic staves.

### Shield Convert

![](https://i.ibb.co/8ns41wbW/shieldconvert.gif)

Shield Convert reads the active shield amount on you and nearby allies, then converts remaining shield into healing.

### Summon Empower

![](https://i.ibb.co/wFJXgXtn/empowertroll.gif)

Summon Empower buffs nearby summons with configurable duration, a factor for non-crouching movement, matching acceleration and turn speeds, and an attack speed factor. The remaining empowered time is shown in the HUD.

![](https://i.ibb.co/1SKgq5S/empowersample2.gif)

Blood Magic summon quality can scale in two ways: `levelByQuality` increases summon level by staff quality, while `countByQuality` increases the number of active summons.

Both presets use actual staff quality, including Idol upgrades, up to a fixed quality cap of 10. `levelByQuality` keeps one summon; `countByQuality` keeps summons at level 1. Normal crafting upgrade limits are preserved. The former YAML `summon.maxQuality` key is still accepted for compatibility but its value is ignored; existing YAML files do not need editing. This also means an old value of 4 no longer prevents Idol qualities above 4 from improving summons. The built-in star HUD supports up to level 10 (9 stars).

Tamed creatures newly summoned directly by a Blood Magic staff can also create friendly sub-summons through `SpawnAbility`. Their immediate child creatures are tamed and use the `PlayerSpawned` faction, with a fixed maximum of two living children per parent and no additional YAML or config options. Further creation is skipped until a child dies or is confirmed destroyed; the parent's attack animation, cooldown, and pre-spawn effects can still run. Existing vanilla spawn restrictions still apply. Parent/child tracking survives world saves and network ownership changes; an unloaded or not-yet-synchronized child is not treated as dead. A remote destruction confirmation may make capacity available on the next summon attempt.

This support starts with newly cast direct summons; resummon existing casters to enable it. Wild or unrelated tamed casters are unaffected, and support does not propagate to grandchildren or non-`SpawnAbility` spawning systems. Child levels, drops, lifetime and removal when their parent dies continue to follow the original creature behavior; the staff's quality/lifetime settings are not propagated to them.

Fresh configurations default Blood Magic summon lifetimes to `1200` seconds; existing saved config values are retained. Set `Blood Magic Summon Lifetime Seconds` in `2 - Blood Magic` to a positive whole number to enable lifetime assignment, expiration, restoration, and HUD timers. A value of `0` disables the entire lifetime feature, including staff-specific YAML overrides. When enabled, a staff entry can set a positive integer `summon.lifetimeSeconds` in `SecondaryAttacks.BloodMagic.yml` to override the global base lifetime. Staff YAML takes precedence over the positive global value, and Blood Magic skill scaling is applied after the base lifetime is selected. Omitting the YAML value keeps the global fallback.

## Configuration

The mod creates these files in `BepInEx/config/SecondaryAttacks/`:

- `SecondaryAttacks.Ranged.yml`
- `SecondaryAttacks.Melee.yml`
- `SecondaryAttacks.BloodMagic.yml`
- `SecondaryAttacks_AnimationReferences.txt`

Use `SecondaryAttacks_AnimationReferences.txt` when choosing values for YAML `animation` fields.

The generated `.cfg` options are grouped as `1 - General`, `2 - Blood Magic`, `3 - Ranged`, and `4 - UI`. General lists configuration locking first, followed by the client-only last-shield and admin cooldown conveniences, player movement, backstab, and Sneak adjustments. `Auto Equip Last Shield` defaults to on and is added as on when the key is absent from an existing configuration. `Keep Crouching During Elemental Damage Over Time` defaults to on in fresh configurations and preserves crouching through periodic Fire, Spirit, and Poison ticks while leaving direct, lethal, stagger, and knockback damage unchanged. Existing saved values for established keys are retained.

Hovering the Blood Magic or Sneak icon in the Skills tab shows a tooltip beside the Skills panel, following the hovered row. Descriptions are left-aligned, section headings are centered, and the vanilla text width is preserved with separate background padding. The localized SecondaryAttacks section describes enabled skill-related mechanics without replacing the vanilla skill description.

`Sneak Visibility Skill Effect Factor` and `Sneak Movement Speed Skill Factor` default to `2` in fresh configurations. These strengthen the skill-based visibility reduction and scale crouched movement speed up to twice vanilla at Sneak 100; existing saved values remain unchanged.

Ranged automatic assignment is controlled by the `3 - Ranged` config options. Select `Off` for a weapon group to disable its automatic preset. Ranged `Global` blocks only define preset default values; prefab entries are used for exact per-prefab overrides.

`One-Handed Elemental Weapon Preset` is server-synced and defaults to `Barrage`. It covers one-handed ElementalMagic weapons whose primary attack fires an actual Projectile, taking precedence over animation-based staff groups. Automatic assignment preserves existing native secondary attacks unless a matching `Native Secondary Override` setting allows replacement; Aoe, summon and melee primary attacks are excluded. These weapons share a cooldown group. The existing `Global.barrage` values and the weapon's primary animation are reused, and explicit prefab YAML rules still take priority.

Offensive two-handed BloodMagic staves with a normal Projectile payload use the existing `Fireball Staff Preset`, `Rapidfire Staff Preset`, or `Reload Staff Preset` according to their primary animation. They share the corresponding elemental staff cooldown group while retaining Blood Magic skill scaling, health/Eitr costs and original projectiles. Existing native secondary attacks are preserved automatically unless a matching `Native Secondary Override` setting allows replacement; explicit `SecondaryAttacks.Ranged.yml` entries can replace them, and `preset: none` restores the original. Aoe/SpawnAbility payloads, hybrid payloads containing those components, one-handed BloodMagic weapons and unknown staff animations are outside this automatic group. No new YAML schema is required.

Reviewed against Vikings Summoner 1.5.3: Cursed Moon Staff (`RD_inv_staff_plains`) and its other five fireball staves use the Fireball group (default `Sentinel`); Glacial Shadow Staff (`RD_inv_staff_mountain`) uses the Rapidfire group (default `Spiral`). Vikings Summoner is optional. Cursed Moon's separate ground AOE retains its own damage settings; the preset's projectile damage multiplier does not scale that independent AOE. Multiple projectiles can create multiple ground effects. This support does not change Vikings Summoner's totem or summon-management systems.

`5 - Compatibility` provides four server-synced enum settings, all defaulting to `Off`:

| Setting | Scope |
| --- | --- |
| `Magic Supremacy Native Secondary Override` | Weapons identified through Magic Supremacy's asset bundle or reviewed fallback names. |
| `Wizardry Native Secondary Override` | Weapons identified through Wizardry's item registry or reviewed fallback names. |
| `MagicPlugin Native Secondary Override` | Flame, Ice and Lightning Scepters. |
| `Vikings Magic Native Secondary Override` | Seven biome staves and First Oath Staff. Wands and books retain their existing rules. |

`Off` keeps native secondary attacks during automatic assignment; it does **not** disable automatic presets for weapons without a native secondary. `Override` lets the existing weapon-group presets replace native attacks on the identified weapons. Unsupported weapon families remain unsupported, and a group's `Off` still disables its automatic assignment. Enabled explicit prefab YAML presets take priority in either mode, including `preset: none` to restore/keep the original. Disabling or removing a YAML entry returns to automatic policy. Settings reapply in the current world using the existing attack restoration and inventory refresh paths. Other compatibility work, including MagicPlugin's current native cost restoration and Vikings Magic's own cooldowns, remains active. The stronger Hunter Legacy and Vikings Archer exclusions below take priority over these settings and YAML.

When Magic Supremacy or Wizardry is installed, its weapons that already have a native secondary attack keep that attack by default. Use its `Native Secondary Override` setting for automatic replacement, or add an enabled prefab entry to `SecondaryAttacks.Ranged.yml` for a specific weapon; `preset: none` restores and keeps the original mod's attack. Wizardry's Surtling and Golem summon staves have no native secondary attack and remain eligible for automatic Blood Magic presets. Neither mod is required.

Vikings Magic 1.1.8's seven biome staves retain their native nova/meteor secondary attacks by default. First Oath Staff (`RDM_staff_begin`) has no native secondary and remains in the Fireball group (default `Sentinel`); its four wands remain in the one-handed group (default `Barrage`). Healing books are outside these automatic groups. Vikings Magic is optional, and protection is limited to its reviewed staff names rather than every `RDM_` item. Explicit prefab YAML overrides remain available; `preset: none` restores the original, while removing the entry returns to the selected automatic policy. Vikings Magic's own shared secondary cooldown (default 30 seconds for the seven biome staves) and status icon still apply to automatic or explicit SA overrides, alongside any SecondaryAttacks cooldown. This compatibility does not bypass that cooldown or change its native damage modifiers, costs, or saved cooldown data.

MagicPlugin's Flame, Ice, Lightning and Poison Wands use the one-handed automatic group; its Flame, Ice and Lightning Scepters keep their native secondary attacks by default. When reverting a Scepter YAML override, the current MagicPlugin Stamina/Eitr source and secondary cost are restored along with its native attack. MagicPlugin's projectile tuning runs before SecondaryAttacks handles preset firing; preset-specific spread rules still apply. Existing totem cooldowns and summon quality/lifetime behavior are unchanged. MagicPlugin remains optional.

Hunter Legacy is optional and detected automatically. Its bows, crossbows, slingshots and wrist crossbows retain Hunter's own input, attacks, charge stages, ammunition and reload handling. SecondaryAttacks skips both automatic presets and explicit prefab YAML overrides for these weapons; an attempted override logs a warning once per prefab. `preset: none` remains a silent opt-out. Wrist crossbows are also excluded from last-shield auto equip, including previously remembered selections; saved item identities are retained. No additional config or YAML keys are needed.

This is native-weapon compatibility, reviewed against Hunter Legacy 1.1.4. Hunter Technique effects from armor (Phantom Arrow and Rapid Reload) are not yet integrated with SecondaryAttacks' custom projectile presets on vanilla or other mods' weapons. Hunter's normal attack paths remain unchanged. For 1.1.4, SecondaryAttacks also removes only its own preparation-only attack clones from Hunter's clone tracking; actual attack tracking is retained. If that private contract or version changes, this cleanup is disabled with a warning while native-weapon protection remains active.

Vikings Archer is optional and detected automatically. When installed, **all weapons with primary bow draw enabled**, including vanilla and other mods' bows, retain Archer's input, manual abilities, attacks and ammunition handling. SecondaryAttacks skips both automatic presets and explicit prefab YAML overrides for these weapons, even without a manual equipped. Attempted YAML overrides warn once per prefab; `preset: none`, disabled entries and automatic fallback remain silent. No extra config is required. Non-bow-draw weapons keep their existing SecondaryAttacks rules. This scope follows Archer's ability eligibility rather than an `RDA_` name prefix; runtime rebinding and native-attack restoration also leave these weapons untouched. Reviewed against Vikings Archer 1.2.9 without a runtime version lock. This prevents competing bow attack handlers; it does not add a general quiver-ammunition bridge for SA attacks on other weapon types.

EpicLoot is optional; the shared-weapon damage contract reviewed in 0.14.13 and the hit-damage contract reviewed in 0.15.6 are supported without requiring PoVPlus Compat. For local ammo-using `Burst` attacks, each actual shot independently rolls EpicLoot's multishot effect and pays the YAML ammo cost multiplied by its proc projectile count. With default `count: 3`, `ammoConsumption: 1` and Triple Shot's three projectiles, zero/one/two/three procs cost 3/5/7/9 ammo before conservation. YAML `damageFactor` still applies to every projectile, including additional projectiles. For example, `damageFactor: 0.7` and an EpicLoot hit-damage factor of 0.4 produce 28% per projectile before subsequent effects and target mitigation. The shot and remaining burst stop if the selected ammo prefab cannot cover that shot; different ammo prefabs are not combined. Payment occurs at the actual shot, including delayed first shots. Extra resource checks run before the new EpicLoot contract's base payment so an exact base-plus-extra budget is sufficient. EpicLoot's Ammo Conservation callback supplies its refund (one item in the reviewed implementation), and the last successful shot determines whether the burst preserves its loaded state. `ammoConsumption: 0` stays free and cannot generate conservation refunds. PoV additional projectiles remain included when EpicLoot rebuilds the primary projectile pattern.

Compatibility checks callback signatures, writable state and actual Harmony registrations rather than requiring a particular version or DLL hash. Registrations are rechecked at attack boundaries; partial or mixed callback layouts disable only local ammo-using SA Burst attacks with a log warning. Ordinary attacks, other presets, remote attacks and play without EpicLoot remain available. No new configuration is required. Metadata is cached for the plugin lifetime; runtime DLL replacement and delayed registration after initialization are unsupported. These checks do not prove that future callback bodies preserve the same behavior; effect formulas remain delegated to EpicLoot. Temporary damage, projectile and effect state is restored on exceptions and nested callbacks. Attack-start costs and the game's earlier trigger animation/durability effects are not rolled back when an actual shot fails; unexpected exceptions after resource payment also do not refund resources because emission may have partially succeeded.

CombatMeter is optional. Compatibility with its 0.12.0 summon observer preserves its existing damage attribution while keeping SecondaryAttacks' sub-summon limit: successful spawns continue through CombatMeter's observer and vanilla setup; denied spawns skip both. No extra config is required. This does not expand CombatMeter's supported summon types or multiplayer modes.

Melee and Blood Magic presets use `Global` blocks for shared defaults and prefab entries for overrides. Use `preset: none` to opt out a specific prefab and keep its original secondary behavior. Disabled examples can remain in the YAML with `enabled: false`, so you can enable one sample at a time without rebuilding the whole entry.

Cleaving Thrust extends the original greatsword secondary's collision sweeps using actual character colliders, including contacts already overlapping the start of the thrust. It preserves the original attack angle, ray thickness, origin and aim; with the default `rangeFactor: 3`, vanilla greatswords extend from 3m to 9m. The nearest eligible character receives damage without the multi-target penalty; other characters and destructible objects keep the existing full target-count penalty, and knockback is unchanged. Environment obstruction checks still apply. The retained `cleavingThrust.angle` field does not override the weapon's native angle.

## Misc

Copied melee throws capture the equipped weapon appearance before it leaves the hand, including appearances applied by Armoire. The projectile carries that visual and variant to other players and preserves it during boomerang returns and spear-rain follow-ups; the actual weapon, stats, damage, hit effects, drops and returned item remain unchanged. Armoire is optional and has no version gate. Hidden or unavailable appearances use the weapon's normal visual, and this does not replace arrows, spells or reflected projectiles.

- Preserves loaded weapon state for crossbows and other reload-based weapons, so secondary handling does not unnecessarily lose a loaded shot.
- Replaces heavier MagicPlugin projectile compatibility work with lighter runtime hooks for ElementalMagic projectile tuning.
- Adds General config tweaks for Sneak scaling, including sneak movement speed, visibility reduction, and backstab skill gain tuning.
- Adds Blood Magic config tweaks for summon lifetime and health-cost behavior, including max-health based costs and Blood Magic skill gain from health-cost abilities.

## Path of Valheiman compatibility

Optional integration reviewed against Path of Valheiman 5.3.2; the earlier extra-burst contract remains supported when present. The bridge checks the callbacks, state fields and installed Harmony patches instead of requiring that exact version. It adds no settings or YAML keys and leaves PoV's node formulas, frozen skill levels, equipment skill bonuses and experience conversion in PoV's control.

Ammo-using `Burst` adopts PoV's additional projectile clusters. With PoV 5.3.2, crossbow extra-bolt nodes increase magazine capacity instead of extending SA's configured sequence. Older PoV contracts with separate extra bursts still extend the sequence up to the existing 16-shot limit. Actual shots use PoV's ammo-saving roll. EpicLoot multishot and its one-item refund still apply when present; recoverable ammunition is limited to what was actually paid after refunds. Empty native firing callbacks do not charge ammo or apply extra recoil. Zero configured ammo cost remains free. Shortages stop the remaining sequence without partial ammo payment.

With PoV's magazine contract, one configured crossbow Burst is one trigger: its first successful shot determines magazine consumption and first/last-loaded-shot tags, while each repeat still pays its configured inventory ammo. PoV records the trigger immediately; an exhausted weapon unloads when the Burst finishes. A conserved first shot keeps that magazine position even if a later repeat pays ammo. PoV owns magazine restoration after weapon switches, so SA's saved loaded flag cannot refill a partially used magazine. Custom projectile aim queries do not charge PoV's additional volley resources a second time.

Custom projectile damage and delayed Aftershock waves retain their source attack and weapon while PoV processes them. Configured projectile Eitr costs receive PoV's cost multiplier without charging for unsupported extra magic projectiles. Melee preparation runs after PoV's area/charge patches, Aftershock retains the prepared radius, and hits already rejected by an earlier patch do not trigger SA hit effects. Piercing and Scatter keep control of their own continuation; PoV pierce/chain/bounce counters are disabled only on those projectiles, while its ignore/volley filters are retained. Fixed formations keep their configured counts and spread; PoV extra-shot, ammo-saving and ammo-recovery extensions are supported only for ammo-using Burst in this release.

For marked Blood Magic summons and their immediate children, PoV's keeper lookup uses the stored summoner ID, unless PoV already has an explicit owner. An offline summoner does not fall back to another nearby player. Existing unmarked creatures are unchanged. Skill tooltip text reflects PoV's backstab and experience policies. This is targeted compatibility, not support for every node/preset combination: magic extra-shot budgets, combined piercing/chain behavior, PoV's melee aim redirection and full delayed action-ID propagation remain outside this integration. Actual game, host/client and dedicated-server validation is still required.

## Github
https://github.com/sighsorry1029?tab=repositories
