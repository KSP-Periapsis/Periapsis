# 1959: a kerbal on EVA gets a stand-in part, and KIS gives it an inventory of type 2

**Status:** in progress. Branch `1959-eva-kerbal-standin-part` (from `origin/experimental-native-modssupport`), uncommitted until the owner says so.

## Goal

Plan 1958 found that a person outside is a sim vessel only, so the native host has no part for them and KIS has no inventory on the kerbal to offer Drop or Equip from. This plan gives the person a stand-in part built from the install's `kerbalEVA` definition, hosted by the native module provider like any other part, and makes KIS's kerbal inventory report `invType` 2. The drag and the menu's Drop are the next plan (1960 and after); not done here.

## What the install says (IL and config, read-only)

- **No config gives a kerbal an inventory.** `GameData/KIS` has no `kerbalEVA` entry and no `ModuleKISInventory` in any `Patches/` file (the premise "ModuleManager patches on kerbalEVA parts" does not hold for KIS). `KAS/Patches/MM-Kerbals.cfg` patches `kerbalEVA*` with KAS's own link modules only.
- **The kerbal's inventory is built by KIS's code.** `KISAddonConfig.UpdateEvaPrefab` (the one writer of `invType` for a kerbal) takes the EVA part's prefab, adds `ModuleKISInventory` with `LoadModuleConfig(prefab, typeof(ModuleKISInventory), evaInventory)`, and then does `GetComponent<ModuleKISInventory>().invType = 2` (IL offsets 0x0012 to 0x002F of its body). The other writer, `KISPodInventoryLoader.StartLoad`, sets `invType` on the modules it adds to pods (both found by `Kis_invtype_writers`, a new diagnostic in `modhost/Tests/KisInventoryGuiIlTests.cs`).
- **The module needs its sound group.** `ModuleKISInventory.OnStart` reads `sndFx.audio` without a null check, and `sndFx` is set by nothing in the module's own code (no `stfld sndFx` in OnAwake, OnLoad or OnStart). A container gets it from its prefab's copy; a kerbal's instance had no prefab module, so its start threw a null reference. Found with the test below.
- **`invType` is an enum.** KIS's field reads back as `Eva` for the value 2; reflection's `SetValue(module, 2)` on it works.

## What was built

1. **Sim** (`sim/Presentation/DemoFreePlaySession.ExternalModules.cs`, `LoadedExternalVessels`): a person outside (a `VesselKind.Eva` vessel of one `kerbalEVA` part) is loaded like a craft within the load range, so `EnsureExternalHosts` offers its part to the provider. The unloaded mirror still takes craft only.
2. **Native host** (`modhost/Runtime/NativeWorld.cs`, `NativePartHost.Create`): two optional parameters, `extraModules` (MODULE nodes beyond the config's) and `beforeStart` (a hook run on each module after its config is read, before `OnStart`). The extra nodes go into the prefab too, so the instance copies its module's serialized state as a container's does.
3. **Native provider** (`modhost/Runtime/NativeModuleProvider.cs`, `CreatePart`): a `kerbalEVA` part gets the extra nodes when KIS is loaded (`KerbalExtraModules`), so the gate that refused a part with no DLL module lets it through, and the start hook (`KerbalBeforeStart`) writes `invType` = 2. Both are in `NativeModuleProvider.KisFlight.cs`, next to the other KIS code.
4. **Diagnostic** (`KisFlightKerbalInventories`, unchanged in behaviour): now names the kerbal's part and its inventory's `invType`.
5. **Harness** (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`): `-mods-skip-presses` makes the sweep make no press (the 260 press steps are skipped), so a check of the launched craft does not wait hours. The GUI block is unchanged: it sends the seated person outside (`GoEva`), waits 1 s and writes the `eva kerbal KIS` line.

## Tests

- `Kis_kerbal_stand_in_has_an_inventory_of_type_2_without_exceptions` (`KisInventoryFromDllTests.cs`, install tier): a kerbal built the way the provider builds it has `ModuleKISInventory` with `invType` 2 and no exception while it starts.
- `KerbalStandInTests` (4 quick tests, `modhost/Tests/KerbalStandInTests.cs`): the extra node only for a kerbal and only with KIS loaded; the start hook only for a kerbal.
- `Kis_invtype_writers` (diagnostic, install tier): the writers of `invType` and the places that name `ModuleKISInventory`; asserts at least one writer.
- `EvaStandInPartTests.A_person_outside_is_offered_to_the_provider_as_a_kerbal_part` (sim, quick tier): after `GoEva` and one step, the provider is offered a `kerbalEVA_*` request.

## Measurements

Harness run 1 (`C:\tmp\p1959-runs\run1`, deleted before the hand-back): `-harness editor-part-mods` with `-mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-gui -mods-kis-drop 0 -mods-skip-presses -sun-elevation 70`, install `KSP-modtest` read only, the 55-name plan 1891 list plus `KIS`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, fresh saves and settings.

- The diagnostic line: `eva kerbal KIS: kerbalEVA_708981155: KIS inventory, invType Eva; menu caption Drop` (`Eva` is the enum name of `invType` 2).
- Whole run 60 s (plan 1958's sweep took about 2 h); `modExceptions` 0, `exceptionsAtLaunch` 0, `failures` empty, `passed` true.
- The GUI drop is refused at the window step ("no KIS inventory window drawn"), as expected: the drag into the kerbal's slot is the next plan.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`Periapsis.sln`, `Tier!=Install&Tier!=Slow`): ModHost.Native.Tests 385 passed, 7 skipped; Data.Tests 1347 passed; Sim.Tests 6216 passed, 1 skipped. No failures.
- Install tier, run with `PERIAPSIS_MOD_CORPUS` set: `Kis_kerbal_stand_in_has_an_inventory_of_type_2_without_exceptions` and `Kis_invtype_writers` pass.
