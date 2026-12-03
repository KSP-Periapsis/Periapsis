# Task 2098: the native mod host's mod start, a few mods to a frame

Plan: `2098-mod-start-over-frames.md`. Branch `2098-mod-start-over-frames` (from `experimental-native-modssupport`).

## Files touched

- `sim/World/ExternalStagedStart.cs` (new): `IExternalStagedStart`, `ExternalStartStep` (phase, mod, index of count, `Progress`), `StagedWork.RunSlice`.
- `modhost/Runtime/NativeModuleProvider.cs`: `EnsureWorld` is now `EnsureWorldSteps`, an enumerator (the old body, with a `yield return` before each unit); `EnsureWorld` runs it to the end, so every other caller is unchanged. `StartModsOneByOne` is an enumerator that yields before each mod's phase. `IExternalStagedStart` is implemented (`StartWorldSteps` wraps each advance in the install-folder scope).
- `modhost/Runtime/NativeWorld.cs`: `MirrorBodiesSteps` (a unit per body); the provider also has `SupplyTerrainSteps` and `_deferTerrain` (the terrain supply a body at a time).
- `godot/Scripts/Hub/Boot.ModScenes.cs`: `ModStartSteps` (loading steps), `ModSceneBodyList`, `ModStartText`; `godot/Scripts/Boot.cs`: the hub branch of `LoadSteps` yields them before `EnterHub`.
- `data/Strings/*.cfg`: four keys (`#PERI_boot_starting_the_mods`, `#PERI_boot_starting_mod_x`, `#PERI_boot_finishing_mod_x`, `#PERI_boot_starting_the_planetary_system`) in all seven languages.
- `tests/Periapsis.Sim.Tests/StagedWorkTests.cs`: the slicing and the progress order.

## Acceptance

- `-harness loading`, modded with the native host: the longest frame of the mod start is the slowest single mod (about a second or two), not 12 s; whole load within 10 % of before; the loading screen text names the mod (log lines `mod start: ...`, one screenshot mid-start); the hub after the load has Kopernicus bodies and no more mod exceptions than before.
- Stock (native host on and off): load unchanged.
- Quick tier, `StagedWorkTests`, the modhost tests that run `EnsureWorld` (`ModLoadBarrier*`), 0 build warnings.
