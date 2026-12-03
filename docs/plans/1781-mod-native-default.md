# Plan 1781: the native mod DLL layer on by default, running the enabled mods

**Status:** in progress on branch `mod-native-default` (owner decision, 2026-11-18), squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.

## Decision (owner, 2026-11-18)

On the mod branch the native DLL host is on by default. It runs the DLLs of every mod the player has enabled (the Mods menu, the saved enabled set
of plan 1746, or `-mods`), not a fixed folder list.

## Change

- `modhost/Runtime/NativeModLoader.cs` `NativeModules.Enabled`: true unless `PERIAPSIS_MODHOST_NATIVE` is `0` or `false`.
- `modhost/Runtime/NativeModuleProvider.cs`:
  - `ResolveFolders(enabledMods, overrideList)`: the enabled set in order, trimmed, without blanks or repeats. `PERIAPSIS_MODHOST_NATIVE_MODS`,
    when set and not empty, replaces it. `DefaultFolders` (`DMagicOrbitalScience`) is removed.
  - `InstallIfEnabled(installRoot, enabledMods)`: installs nothing when the folder list is empty (no mod enabled and no override), so a player with
    no mods gets the stock flight.
  - `LoadedLoader()`: the one place the loader is created. A load that throws is logged (`Error`, `[modhost-native]`) and the game runs without the
    mods; each DLL that did not load is logged the same way. The head prints these as warnings.
- `modhost/Runtime/NativeModLoader.cs` `Load`: a DLL whose types cannot be registered is recorded in `Failures` and the others still register.
- `modhost/Runtime/NativeBodySources.cs`: the planet packs (Kopernicus, EVE) register when the layer is on and a mod is enabled.
- Head: `godot/Scripts/Boot.cs`, `godot/Scripts/Boot/BootFlow.cs` and `godot/Scripts/Editor/VesselEditor.cs` pass `ModSelection.Loaded?.Folders`.
- Code libraries (for example `000_Harmony`) stay in the list so the DLLs that need them resolve. They register no module and no addon.
- Docs: `docs/42-modding-surface.md` (the paragraph after the status table), `modhost/README.md` (the opening section).

## Tests

- `modhost/Tests/NativeModDefaultTests.cs`: the layer is on unset and off for `0`/`false`; the folder list is the enabled set in order; no mod and no
  override gives no folders; the override replaces the set and an empty override is ignored; no folders installs nothing; a corrupt DLL is reported in
  `Failures` and `Load` returns.

## Outcome

**Flight freeze (all mods, Kerbal X on the pad).** Three runs of one build froze a few frames after the loading frames (flight frames 1497
to 1526): the main thread sat in `EngineRuntime.Tick` looping in `Live` (`GameObject.activeInHierarchy`) at 100 % CPU, the process grew to 6.4 GB,
and the log stopped. Managed stacks (`dotnet-stack report`, three samples each) showed nothing else.

Root cause: **not confirmed.** Changes made against it:
- `Transform.SetParent(p, worldPositionStays)` had no cycle guard; `SetParent(p)` and the `parent` setter did. A cycle makes every hierarchy walk
  never end, which fits the freeze. Both overloads now refuse a parent that is the transform or one of its descendants (the error names the caller
  frames). Test: `modhost/Tests/TransformCycleTests.cs`.
- `NativeModuleProvider.PartScale` was not cached: every craft part's build (`CraftModuleMass.Bind`, the draft loader, the editor readouts) built a
  throwaway editor part with every mod's modules. It is kept per part name and saved node text, as `EditorFields` is.
- Two later runs of the same build did not freeze and reached the harness's end. A run with the cache off did not freeze either, so the cache is
  not what stopped it. The frozen runs also had a different state at the same frame (137 behaviours, against 1,254 in the runs that finished): the
  loading frames end after a count of quiet frames measured against the wall clock, so the flight's starting state varies. The freeze is
  **intermittent and unexplained**, not fixed.
- Diagnostics (a per-frame behaviour count, a parent-walk cap that would name a cycle) were added and removed; none is in the tree.

**Measurements.** Fresh copy `C:/tmp/nat1-modtest` (all mod folders of `-mods`), `--max-fps 30`, `--audio-driver Dummy`, temp saves and settings,
`-harness pad-idle`, one run each, same build. Off = `PERIAPSIS_MODHOST_NATIVE=0`.

| | layer on (default) | layer off |
|---|---|---|
| whole process, start to exit | 116 s | 71 s |
| `frameTimeMeanMs` | 69.2 | 6.1 |
| `frameTimeMaxAfterWarmupMs` | 63.2 | 12.1 |
| `framesOver50msAfterWarmup` | 18 | 0 |
| `wallFrameMeanMs` (vsync-capped at 30) | 44.8 | 33.3 |
| `modExceptions.total` | 2,190 | none |

Not measured in this pass: the hub load and the pad launch-ready seconds (only pad-idle ran). Both runs exit with code 1 after writing their JSON
(Godot reports two leaked textures at shutdown); not investigated.

**Decision.** Whole-process time is 1.6x with the layer on, under the 2x rule, but the flight's frame CPU time is about 11x (69 against 6 ms), which
is over the 2x line. Per the owner's rule the work is committed with the default **on**; the numbers are for the owner to judge. The next target is
the per-frame cost: 2,190 exceptions in about ten seconds (top groups: TweakScale's `Update`, FAR's `DoRebuildMeshFlight` coroutine, Kopernicus'
`SinkingBugFix.FixedUpdate`), three methods muted.

**Tests.** `NativeRuntimeTests.A_mod_dll_binds_to_the_stand_ins...` asserted that the DLL class does not resolve with the flag off by default; it
now asserts the class resolves, since the default is on. Quick tier: `Periapsis.Data.Tests` 1318 passed, `Periapsis.ModHost.Native.Tests` 104
passed, `Periapsis.Sim.Tests` 6187 passed and 1 skipped. On the merged result (on top of plans 1780 to 1782) the ModHost count is 106 and
`SolarPanelShadeTests.One_measurement_on_a_600_part_craft...` (a sub-millisecond timing bound, 2.4 ms under load) failed once and passed alone.
Warnings: 0 for `godot/Periapsis.Godot.csproj` and `modhost/Tests` (`--no-incremental`).
