# Plan 1990: four modhost tests failing in the full corpus suite

**Branch:** `1990-modhost-four-test-failures` (from `experimental-native-modssupport`)
**Status:** done, not pushed

## Problem

Four `Periapsis.ModHost.Native.Tests` failed in the full corpus run and had not been looked at:

- `DeployableEnginesFromDllTests.Lift_fan_shroud_opens_when_the_engine_ignites_from_the_dll`
- `TerrainStandInTests.Planetarium_camera_has_an_empty_target_list_and_its_own_transform`
- `ModuleManagerLoaderTests.Module_manager_starts_through_the_layer_and_its_patching_thread_ends_cleanly`
- `ModWriteOverlayHarnessTests.Plan_1930_a_fresh_overlay_resolves_the_game_assembly_to_an_existing_file`

## Diagnosis

Each test was run alone, then its whole class, with `PERIAPSIS_MOD_CORPUS` set to the mod corpus install.

| Test | Alone | Its class | Verdict |
|---|---|---|---|
| Lift fan shroud (DeployableEngines) | pass | pass (with TerrainStandInTests, 13 of 13) | order-dependent (plan 1989) |
| Planetarium camera (TerrainStandIn) | pass | pass | order-dependent (plan 1989) |
| Plan 1930 overlay resolves (ModWriteOverlayHarness) | pass | pass (5 of 5) | order-dependent (plan 1989) |
| Module manager starts through the layer | **fail** | - | real failure, fixed below |

### Module manager: the stock system prefab read a file the fake install does not have

`SpawnPSystem` (`modhost/Runtime/NativeModuleProvider.cs`) builds the stock system prefab from the install's
`sharedassets9.assets`. Its install root is `StockDataInstallRoot ?? <parent of GameData>`. Plan 1845 (commit `59d26065`)
introduced that read. This test builds a fake install under the run folder (`periapsis-modhost-mm`), so the fallback points at
a `KSP_x64_Data` that holds only a stand-in `Assembly-CSharp.dll`, and `BodyCatalogue.BuildFromInstall` throws
`FileNotFoundException: sharedassets9.assets not found`. Every other test that reaches `SpawnPSystem` sets
`StockDataInstallRoot`; this one did not.

## Fix

`modhost/Tests/ModuleManagerLoaderTests.cs`: the provider sets `StockDataInstallRoot = DMagicFromDllTests.ModRoot()`, the
mod corpus install (read-only, already the test's `[ModCorpusFact]` requirement). The fake install keeps the test's own
GameData, Physics.cfg and stand-in Assembly-CSharp.

The test still checks what it checked: the layer starts ModuleManager with no exception, the post-patch loader is added,
the patching thread ends with 0 patches and no exception.

## Open

- The three order-dependent failures are not reproduced alone or per class. They belong to plan 1989 (suite order leaks and
  the NativeWorld reset); nothing here changes them.
- Plan 1930 test only checks that the overlay's stand-in path is an existing file that is not under the install. It never reads
  the game's own Assembly-CSharp.dll; keep it that way.

## Tests

- `dotnet test modhost/Tests` with `PERIAPSIS_MOD_CORPUS`: the four tests pass alone, the two classes pass whole.
- Quick tier: see the hand-back.
