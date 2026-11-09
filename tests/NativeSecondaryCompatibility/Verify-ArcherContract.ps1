param(
    [Parameter(Mandatory = $true)][string]$ArcherDll,
    [Parameter(Mandatory = $true)][string]$ModDll,
    [Parameter(Mandatory = $true)][string]$GameManaged,
    [Parameter(Mandatory = $true)][string]$BepInExCore
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $BepInExCore 'Mono.Cecil.dll')
$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($GameManaged)
$resolver.AddSearchDirectory($BepInExCore)
$resolver.AddSearchDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($ArcherDll)))
$options = [Mono.Cecil.ReaderParameters]::new()
$options.AssemblyResolver = $resolver
$archer = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($ArcherDll, $options)
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($ModDll, $options)
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameManaged 'assembly_valheim.dll'), $options)
$script:checks = 0
function Check($condition, [string]$message) {
    if (!$condition) { throw $message }
    $script:checks++
}
function Method($type, [string]$name) {
    return $type.Methods | Where-Object Name -eq $name | Select-Object -First 1
}
function Calls($method, [string]$typeName, [string]$methodName) {
    return @($method.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and
        $_.Operand.DeclaringType.FullName -eq $typeName -and $_.Operand.Name -eq $methodName
    })
}
try {
    # This identifies the analysis fixture only, never a runtime acceptance gate.
    Check ((Get-FileHash -LiteralPath $ArcherDll -Algorithm SHA256).Hash -eq 'CAA4FE0AB302A67F5593AE3D7D51C3573DA6313C5AB44532ABD8AB7DD3CAFBEB') 'Use the reviewed original Vikings Archer 1.2.9 DLL.'
    $plugin = $archer.MainModule.GetType('Vikings_Archer.Vikings_ArcherPlugin')
    $identity = $plugin.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' }
    Check ($identity.ConstructorArguments[0].Value -eq 'radamanto.Vikings_Archer' -and $identity.ConstructorArguments[2].Value -eq '1.2.9') 'Archer identity differs from the reviewed fixture.'

    $profiles = $archer.MainModule.GetType('Vikings_Archer.AbilityProfiles')
    $scope = Method $profiles 'IsBowDraw'
    $scopeFields = @($scope.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] } |
        ForEach-Object { $_.Operand.DeclaringType.FullName + '::' + $_.Operand.Name } | Sort-Object -Unique)
    $expectedFields = @('Attack::m_bowDraw', 'ItemDrop/ItemData/SharedData::m_attack', 'ItemDrop/ItemData::m_shared') | Sort-Object
    Check (($scopeFields -join '|') -eq ($expectedFields -join '|')) 'Archer ability eligibility no longer reads only the primary bow-draw chain.'
    foreach ($ability in @('MultiShot', 'Barrage', 'Ricochet', 'Sentinel', 'DeathMark')) {
        Check (@(Calls (Method $profiles "TryGet$ability") $profiles.FullName 'IsBowDraw').Count -eq 1) "$ability no longer uses the reviewed scope."
    }
    $inputType = $archer.MainModule.GetType('Vikings_Archer.AbilityInput')
    $ensure = Method $inputType 'EnsureSecondaryAttack'
    Check (@(Calls $ensure 'Attack' 'Clone').Count -eq 1) 'Archer no longer clones the attack template.'
    Check (@(Calls $ensure 'System.Collections.Generic.HashSet`1<ItemDrop/ItemData/SharedData>' 'Add').Count -eq 1) 'Archer one-time configuration contract changed.'
    Check (@($ensure.Body.Instructions | Where-Object {
        $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -eq 'm_secondaryAttack'
    }).Count -eq 1) 'Archer no longer owns the secondary template.'
    $bowDraw = $game.MainModule.GetType('Attack').Fields | Where-Object Name -eq 'm_bowDraw'
    Check ($bowDraw.IsPublic -and $bowDraw.FieldType.FullName -eq 'System.Boolean') 'm_bowDraw must be public on the original game DLL.'

    $saPlugin = $mod.MainModule.GetType('SecondaryAttacks.SecondaryAttacksPlugin')
    $dependency = @($saPlugin.CustomAttributes | Where-Object {
        $_.AttributeType.FullName -eq 'BepInEx.BepInDependency' -and $_.ConstructorArguments[0].Value -eq 'radamanto.Vikings_Archer'
    })
    Check ($dependency.Count -eq 1 -and $dependency[0].ConstructorArguments[1].Value -eq 2) 'Archer must be an optional soft dependency.'
    Check (@($mod.MainModule.AssemblyReferences | Where-Object Name -eq 'Vikings_Archer').Count -eq 0) 'Archer must not become a required assembly reference.'
    $compat = 'SecondaryAttacks.VikingsArcherCompat'
    $awake = Method $saPlugin 'Awake'
    $initialize = @(Calls $awake $compat 'Initialize')
    $patchAll = @(Calls $awake 'HarmonyLib.Harmony' 'PatchAll')
    Check ($initialize.Count -eq 1 -and $patchAll.Count -eq 1 -and $initialize[0].Offset -lt $patchAll[0].Offset) 'Archer presence must initialize before our Harmony patches.'
    Check (@(Calls (Method $saPlugin 'OnDestroy') $compat 'Dispose').Count -eq 1) 'Plugin destruction must clear Archer-owned cache state.'

    $apply = Method ($mod.MainModule.GetType('SecondaryAttacks.SecondaryAttackWorldApplySystem')) 'Apply'
    $guard = @(Calls $apply $compat 'ShouldSkipWeapon')
    $compile = @(Calls $apply 'SecondaryAttacks.SecondaryAttackDefinitionCompiler' 'TryCreateDefinition')
    Check ($guard.Count -eq 1 -and $compile.Count -eq 1 -and $guard[0].Offset -lt $compile[0].Offset) 'Archer exclusion must precede YAML/automatic definition compilation.'
    Check (@(Calls $apply 'SecondaryAttacks.SecondaryAttackDefinitionCompiler' 'IsPresetOptOut').Count -eq 1) 'Explicit opt-out classification must be retained for silent warnings.'

    $native = $mod.MainModule.GetType('SecondaryAttacks.NativeSecondaryAttackCompat')
    $rebind = $mod.MainModule.GetType('SecondaryAttacks.SecondaryAttackRuntimeWeaponRebind')
    foreach ($method in @((Method $native 'PrepareForApply'), (Method $native 'RestoreNativeAttacks'), (Method $rebind 'Apply'))) {
        $guard = @(Calls $method $compat 'ShouldPreserveWeapon')
        $writes = @($method.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -eq 'm_secondaryAttack'
        })
        Check ($guard.Count -eq 1 -and $writes.Count -gt 0 -and $guard[0].Offset -lt $writes[0].Offset) ($method.FullName + ': guard must precede secondary-template writes.')
    }
    Write-Output "PASS Archer original/merged contracts: $script:checks checks. Static IL/metadata only; no Unity/Harmony execution."
} finally {
    $archer.Dispose()
    $mod.Dispose()
    $game.Dispose()
    $resolver.Dispose()
}
