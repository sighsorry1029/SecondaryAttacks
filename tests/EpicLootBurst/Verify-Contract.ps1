param(
    [Parameter(Mandatory = $true)][string]$EpicLootDll,
    [Parameter(Mandatory = $true)][string]$ModDll,
    [Parameter(Mandatory = $true)][string]$GameManaged,
    [Parameter(Mandatory = $true)][string]$BepInExCore
)
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $BepInExCore 'Mono.Cecil.dll')))
$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($GameManaged)
$resolver.AddSearchDirectory($BepInExCore)
$resolver.AddSearchDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($EpicLootDll)))
$options = [Mono.Cecil.ReaderParameters]::new()
$options.AssemblyResolver = $resolver
$epic = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($EpicLootDll, $options)
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($ModDll, $options)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameManaged 'assembly_valheim.dll'), $options)
$script:checks = 0
function Check($condition, [string]$message) {
    if (!$condition) { throw $message }
    $script:checks++
}
function Method($type, [string]$name) { return $type.Methods | Where-Object Name -eq $name | Select-Object -First 1 }
function Calls($method, [string]$name) {
    return @($method.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq $name
    })
}
try {
    $fixture = @{
        '802790E0CBD8A6F951627619A488B84E6A406E8770E2687B2FFF8B63D2ADF9EA' = '0.14.13'
        '3BD349EEA71565B43EF7B70D656926039EFDACEC1FD0AEEE97D30787571BDD58' = '0.15.6'
    }
    $version = $fixture[(Get-FileHash -LiteralPath $EpicLootDll -Algorithm SHA256).Hash]
    Check ($null -ne $version) 'Use a reviewed unmodified EpicLoot fixture (0.14.13 or 0.15.6). This is not a runtime gate.'
    $hitDamage = $version -eq '0.15.6'
    $identity = @($epic.MainModule.Types.CustomAttributes | Where-Object {
        $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' -and $_.ConstructorArguments[0].Value -eq 'randyknapp.mods.epicloot'
    })
    Check ($identity.Count -eq 1 -and $identity[0].ConstructorArguments[2].Value -eq $version) 'EpicLoot plugin metadata changed (assembly version is not plugin version).'
    $multi = $epic.MainModule.GetType('EpicLoot.MagicItemEffects.MultiShot')
    $callbacks = if ($hitDamage) { @(@('Attack_OnAttackTrigger_Prefix','Attack'),
        @('Attack_FireProjectileBurst_Prefix','Attack'), @('Attack_FireProjectileBurst_Finalizer',''),
        @('Attack_ModifyDamage_Postfix','Attack,HitData')) } else { @(@('Attack_OnAttackTrigger_Prefix','Attack'),
        @('Attack_FireProjectileBurst_Prefix','Attack,System.Nullable`1<HitData/DamageTypes>&'),
        @('Attack_FireProjectileBurst_Finalizer','Attack,System.Nullable`1<HitData/DamageTypes>')) }
    foreach ($pair in $callbacks) {
        $method = Method $multi $pair[0]
        Check ($method.IsPublic -and $method.IsStatic -and $method.ReturnType.FullName -eq 'System.Void' -and
            ($method.Parameters.ParameterType.FullName -join ',') -eq $pair[1]) ('EpicLoot callback changed: ' + $pair[0])
    }
    if ($hitDamage) {
        foreach ($pair in @(@('_scaledBurstAttack','Attack'), @('_scaledBurstDamage','System.Single'))) {
            $field = $multi.Fields | Where-Object Name -eq $pair[0]
            Check ($field.IsPrivate -and $field.IsStatic -and !$field.IsInitOnly -and $field.FieldType.FullName -eq $pair[1]) ('Hit damage context changed: ' + $pair[0])
        }
        $damage = Method $multi 'Attack_ModifyDamage_Postfix'
        Check (@(Calls $damage 'Modify').Count -eq 1) 'EpicLoot must scale hit damage once.'
        $prepare = Method $multi 'ModifyShot'
        Check (@(Calls $prepare 'TryPayExtraCost').Count -eq 1) 'Original new extra-cost path changed.'
        Check (@(Calls (Method $multi 'TryPayExtraCost') 'CanPayExtraCost').Count -eq 1) 'Original extra-cost preflight changed.'
    }
    foreach ($name in @('IsTripleShotActive', 'ShotProjectiles', '_pendingShot')) {
        $field = $multi.Fields | Where-Object Name -eq $name
        Check ($field.IsStatic -and !$field.IsInitOnly -and $field.IsPrivate -eq ($name -eq '_pendingShot')) ('EpicLoot state field changed: ' + $name)
    }
    $conserve = $epic.MainModule.GetType('EpicLoot.Magic.MagicItemEffects.AmmoConservation')
    $reload = $conserve.Fields | Where-Object Name -eq 'skipReload'
    Check ($reload.IsPrivate -and $reload.IsStatic -and $reload.FieldType.FullName -eq 'System.Boolean') 'Conservation reload flag changed.'
    $refund = Method ($conserve.NestedTypes | Where-Object Name -eq 'AmmoConservation_Attack_UseAmmo_Patch') 'Postfix'
    Check ($refund.IsPublic -and $refund.IsStatic -and ($refund.Parameters.ParameterType.FullName -join ',') -eq 'Attack,System.Boolean&,ItemDrop/ItemData') 'Conservation callback signature changed.'
    Check (@(Calls $refund 'AddItem').Count -eq 1) 'Conservation refund path changed.'

    # The fixture declarations back the runtime registration checks. Runtime
    # acceptance itself uses Harmony.GetPatchInfo, not this fixture's version/hash.
    $registrations = @(
        @((Method $multi 'Attack_OnAttackTrigger_Prefix'), 'OnAttackTrigger', 'HarmonyPrefix'),
        @((Method $multi 'Attack_FireProjectileBurst_Prefix'), 'FireProjectileBurst', 'HarmonyPrefix'),
        @((Method $multi 'Attack_FireProjectileBurst_Finalizer'), 'FireProjectileBurst', 'HarmonyFinalizer'),
        @($refund, 'UseAmmo', 'Postfix'))
    if ($hitDamage) { $registrations += ,@((Method $multi 'Attack_ModifyDamage_Postfix'), 'ModifyDamage', 'HarmonyPostfix') }
    foreach ($contract in $registrations) {
        $callback = $contract[0]
        $attributes = @($callback.CustomAttributes) + @($callback.DeclaringType.CustomAttributes)
        $target = @($attributes | Where-Object {
            $_.AttributeType.FullName -eq 'HarmonyLib.HarmonyPatch' -and $_.ConstructorArguments.Count -eq 2 -and
            $_.ConstructorArguments[0].Value.FullName -eq 'Attack' -and $_.ConstructorArguments[1].Value -eq $contract[1]
        })
        $role = $callback.Name -eq $contract[2] -or @($callback.CustomAttributes | Where-Object {
            $_.AttributeType.FullName -eq ('HarmonyLib.' + $contract[2])
        }).Count -eq 1
        Check ($target.Count -eq 1 -and $role) ('Reference callback registration declaration changed: ' + $callback.Name)
    }

    $attack = $game.MainModule.GetType('Attack')
    $useAmmo = Method $attack 'UseAmmo'
    Check ($useAmmo.IsPrivate -and !$useAmmo.IsStatic -and $useAmmo.ReturnType.FullName -eq 'System.Boolean' -and
        ($useAmmo.Parameters.ParameterType.FullName -join ',') -eq 'ItemDrop/ItemData&') 'Original Attack.UseAmmo registration target changed.'
    $character = $attack.Fields | Where-Object Name -eq 'm_character'
    Check ($character.IsPrivate -and !$character.IsStatic -and $character.FieldType.FullName -eq 'Humanoid') 'Original Attack.m_character access contract changed.'
    Check ((Method $attack 'GetWeapon').IsPublic) 'Attack.GetWeapon must be a public original-game API.'
    foreach ($name in @('m_projectiles', 'm_projectileAccuracy')) {
        Check (($attack.Fields | Where-Object Name -eq $name).IsPublic) ('Original attack field is not public: ' + $name)
    }
    $shared = $game.MainModule.GetType('ItemDrop').NestedTypes | Where-Object Name -eq 'ItemData' |
        ForEach-Object { $_.NestedTypes } | Where-Object Name -eq 'SharedData'
    Check (($shared.Fields | Where-Object Name -eq 'm_damages').IsPublic) 'Original shared damage field is not public.'
    $plugin = $mod.MainModule.GetType('SecondaryAttacks.SecondaryAttacksPlugin')
    $dependency = @($plugin.CustomAttributes | Where-Object {
        $_.AttributeType.FullName -eq 'BepInEx.BepInDependency' -and $_.ConstructorArguments[0].Value -eq 'randyknapp.mods.epicloot'
    })
    Check ($dependency.Count -eq 1 -and $dependency[0].ConstructorArguments[1].Value -eq 2) 'EpicLoot must remain a soft dependency.'
    Check (@($mod.MainModule.AssemblyReferences | Where-Object Name -eq 'EpicLoot').Count -eq 0) 'EpicLoot must not be a required assembly reference.'
    $projectiles = $mod.MainModule.GetType('SecondaryAttacks.ProjectileRuntimeSystem')
    $shot = Method $projectiles 'TryFireBurstShot'
    $offset = -1
    foreach ($name in @('BeginShot','TryCommitCompatibleBurstAmmo','PrepareProjectiles','Complete','CreateLaunchData','SpawnPrimaryProjectileCluster')) {
        $call = @(Calls $shot $name)
        Check ($call.Count -eq 1 -and $call[0].Offset -gt $offset) ('Actual shot sequence changed: ' + $name)
        $offset = $call[0].Offset
    }
    Check (@($shot.Body.ExceptionHandlers | Where-Object HandlerType -eq 'Finally').Count -gt 0) 'Shot needs exception-safe restoration.'
    $payment = Method ($mod.MainModule.GetType('SecondaryAttacks.SecondaryAttackRuntimeFacade')) 'TryCommitCompatibleBurstAmmo'
    $offset = -1
    foreach ($name in @('TrySelectConfiguredAmmo','TryValidateBurstPresetPayload','PrepareProjectiles','ConsumePerBurstResourcesIfNeeded','CommitConfiguredAmmo')) {
        $call = @(Calls $payment $name)
        Check ($call.Count -eq 1 -and $call[0].Offset -gt $offset) ('Payment sequence changed: ' + $name)
        $offset = $call[0].Offset
    }
    $damage = Method $projectiles 'CreateProjectileHitData'
    $native = @(Calls $damage 'ModifyDamage')
    $yaml = @(Calls $damage 'Modify')
    Check ($native.Count -eq 1 -and $yaml.Count -eq 1 -and $yaml[0].Offset -gt $native[0].Offset) 'YAML scaling must follow native/EpicLoot hit damage scaling.'
    Write-Output "PASS: $script:checks EpicLoot original/merged contracts. Static IL/metadata only; no game execution."
} finally {
    $epic.Dispose(); $mod.Dispose(); $game.Dispose(); $resolver.Dispose()
}
