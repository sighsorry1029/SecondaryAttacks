param(
    [Parameter(Mandatory = $true)][string] $HunterDll,
    [Parameter(Mandatory = $true)][string] $OutputDirectory,
    [Parameter(Mandatory = $true)][string] $CecilDll
)
$ErrorActionPreference = 'Stop'
[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($CecilDll)) | Out-Null
$source = [IO.Path]::GetFullPath($HunterDll)
$destination = [IO.Path]::GetFullPath($OutputDirectory)
if ($source.StartsWith($destination.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Fixture directory must be separate from the original DLL directory.'
}
New-Item -ItemType Directory -Path $destination -Force | Out-Null

# Only temporary fixtures are modified. Resources are omitted in every fixture:
# none of these tests runs Awake or loads assets. Original baseline is run separately.
foreach ($mode in @('unrelated-identity', 'reversed-clone', 'changed-start', 'changed-stop')) {
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($source)
    try {
        $assembly.MainModule.Resources.Clear()
        $assembly.MainModule.Mvid = [Guid]::NewGuid()
        $assembly.Name.Version = [Version]'9.8.7.6'
        $plugin = $assembly.MainModule.GetType('Hunter_Legacy.Hunter_LegacyPlugin')
        $identity = $plugin.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' }
        $identity.ConstructorArguments[2] = [Mono.Cecil.CustomAttributeArgument]::new($assembly.MainModule.TypeSystem.String, '9.8.7')
        $ammo = $assembly.MainModule.GetType('Hunter_Legacy.AmmoUsageOverride')
        if ($mode -eq 'reversed-clone') {
            $callback = ($ammo.NestedTypes | Where-Object Name -eq 'Attack_Clone_Patch').Methods | Where-Object Name -eq 'Postfix'
            $instructions = $callback.Body.Instructions
            $write = @($instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'set_Item' })
            if ($write.Count -ne 1) { throw 'Expected exactly one clone dictionary assignment.' }
            $index = $instructions.IndexOf($write[0])
            if ($instructions[$index - 2].OpCode.Code -ne [Mono.Cecil.Cil.Code]::Ldarg_1 -or $instructions[$index - 1].OpCode.Code -ne [Mono.Cecil.Cil.Code]::Ldarg_0) { throw 'Unexpected original mapping stack.' }
            $instructions[$index - 2].OpCode = [Mono.Cecil.Cil.OpCodes]::Ldarg_0
            $instructions[$index - 1].OpCode = [Mono.Cecil.Cil.OpCodes]::Ldarg_1
        }
        elseif ($mode -eq 'changed-start') {
            $callback = ($ammo.NestedTypes | Where-Object Name -eq 'Attack_Start_Patch').Methods | Where-Object Name -eq 'Prefix'
            $secondaryLoads = @($callback.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'm_secondaryAttack' })
            $primaryLoad = $callback.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'm_attack' } | Select-Object -First 1
            if ($secondaryLoads.Count -lt 2 -or !$primaryLoad) { throw 'Expected direct and mapped secondary comparisons.' }
            $secondaryLoads[-1].Operand = $primaryLoad.Operand
        }
        elseif ($mode -eq 'changed-stop') {
            $callback = ($ammo.NestedTypes | Where-Object Name -eq 'Attack_Stop_Patch').Methods | Where-Object Name -eq 'Postfix'
            $instructions = $callback.Body.Instructions
            $trackingRead = $instructions | Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'CloneSources' } | Select-Object -First 1
            $index = $instructions.IndexOf($trackingRead)
            if ($index -lt 0 -or $instructions[$index + 1].OpCode.Code -ne [Mono.Cecil.Cil.Code]::Ldarg_0) { throw 'Unexpected original Stop map key.' }
            $instructions[$index + 1].OpCode = [Mono.Cecil.Cil.OpCodes]::Ldnull
        }
        $fixtureDirectory = Join-Path $destination $mode
        New-Item -ItemType Directory -Path $fixtureDirectory -Force | Out-Null
        $path = Join-Path $fixtureDirectory 'Hunter_Legacy.dll'
        $assembly.Write($path)
        Write-Output "$mode : $path"
    }
    finally { $assembly.Dispose() }
}
