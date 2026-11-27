# Hunter Legacy tracking contract checks

These checks run the production tracking validator against the **unmodified supplied Hunter Legacy 1.1.13 DLL** and original installed game assemblies in the game's Mono runtime. The optional last argument selects the helper from the final merged SecondaryAttacks DLL; without it the runner uses the source-linked helper. No Hunter plugin `Awake`, asset loading, scene, gameplay attack or multiplayer session is started.

```powershell
dotnet build tests/HunterTrackingContract/HunterTrackingContract.csproj -c Debug
$python = 'C:/Users/blizz/.codex/references/valheim/tools/unitypy-resource-review-r1/Scripts/python.exe'
$game = 'C:/Program Files (x86)/Steam/steamapps/common/Valheim'
$hunter = 'C:/Users/blizz/AppData/Roaming/com.kesomannen.gale/valheim/profiles/asdfasdf/BepInEx/plugins/Dreanegade-Hunter_Legacy/Hunter_Legacy.dll'
$runner = 'tests/HunterTrackingContract/bin/Debug/net48/HunterTrackingContract.exe'
& $python tests/HunterTrackingContract/run_mono.py $game $hunter $runner full bin/Debug/SecondaryAttacks.dll
```

The full suite checks:

- Original private tracking metadata and normalized Clone/Start/Stop tracking IL; absent hooks reject cleanup.
- Actual Harmony registrations in both forward and reverse order; incomplete sets, wrong owner/kind, duplicate callbacks and patched callbacks reject cleanup.
- Removal/re-registration of each of Clone, Start and Stop is recognized without repeating structural validation. An unrelated additional callback on the game method remains allowed.
- The original game `Attack.Clone` plus Hunter's actual postfix records clone → source, and cloning a prepared template records runtime clone → prepared template independently.
- Hunter's actual Stop callback removes only the selected attack's mapping and preserves an unrelated clone.

Adapter-level prepared-clone deletion, native weapon protection and lifecycle/failure behavior are separately covered by `../NativeSecondaryCompatibility`. This runner removes one prepared mapping directly only to isolate the foreign dictionary's runtime-clone semantics; it does not claim to execute SA WorldApply or full attack startup.

## Mutated-copy checks

`Prepare-Fixtures.ps1` reads the original without changing it and writes four temporary copies under the chosen output directory. It strips their embedded assets because no test loads those assets. All fixtures change assembly/plugin version and MVID. The identity-only fixture must pass; changing the Clone mapping direction, mapped secondary comparison in Start, or Stop's removal key must fail.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/HunterTrackingContract/Prepare-Fixtures.ps1 `
  -HunterDll $hunter -OutputDirectory tests/HunterTrackingContract/bin/fixtures `
  -CecilDll "$game/BepInEx/core/Mono.Cecil.dll"
foreach ($name in @('unrelated-identity', 'reversed-clone', 'changed-start', 'changed-stop')) {
    $mode = if ($name -eq 'unrelated-identity') { 'accept' } else { 'reject' }
    & $python tests/HunterTrackingContract/run_mono.py $game `
      "tests/HunterTrackingContract/bin/fixtures/$name/Hunter_Legacy.dll" $runner $mode bin/Debug/SecondaryAttacks.dll
    if ($LASTEXITCODE -ne 0) { throw "Fixture failed: $name" }
}
```

## Recorded result and limits

2026-11-27: final merged SecondaryAttacks SHA-256 `C48304D9A025FF1B9B4CC851B9043BD04E7B0918DBD31536BACDEF77AAE85DAC` passed **43 full-suite checks**, **2 unrelated-identity checks** and **3 changed-contract rejection checks**. Supplied Hunter original SHA-256: `9AC2FFE20C1D94595063485B37D7C8028C886A0F200CE35ADDE68DCA3744D3A1`. Installed original client `assembly_valheim.dll` SHA-256: `B885C68E7F4865BB398543D4A36246B68B547DED9A0FCB8D1CEFE5F762EA3BA0`. Hashes identify the inputs and are not runtime allow-list conditions. Final output is in ignored `bin/final-*.log`.

The standalone host substitutes only `Animator.StringToHash` for unused animation IDs required during patch compilation. The host can print unresolved Unity `StringToHash_Injected` / `Time.get_time` messages and Mono's generic “out of sync” guidance because Unity's native engine is not running; these notices are not evidence that the installed game is broken. No original game or Hunter DLL is publicized or overwritten.

Executing the original Hunter Start callback directly was **excluded** after its prefab-name lookup reached `UnityEngine.Object` native initialization. Its actual tracking IL and Harmony registration are checked, but this is not actual Start execution, ammo accounting or firing validation. No native object model was replaced to turn that exclusion into a passing result. Rendered UI, client/host/dedicated gameplay, ammo counts, reload/cancel and world transitions remain integration-test boundaries.
