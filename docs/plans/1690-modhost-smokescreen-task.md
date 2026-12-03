# 1690 task: SmokeScreen particles from a stack-fed engine

Plan: `1690-modhost-smokescreen.md`.

## Blocks
- [x] Diagnosis: the sweep craft surface-mounts the VS1 (no feed); a stack-fed VS1 burns and its plume reaches the provider (test below).
- [x] Sweep craft: `PartSweepStackFed` / `PartSweepFeedTank` in `EditorCheck.ModParts.cs` (stock `fuelTank` under the core, VS1 under the tank).
- [x] `Stack_fed_vs1_engine_burns_and_its_plume_reaches_the_head` in `SmokeScreenEffectsTests.cs`.
- [ ] Harness screenshot of the particles in flight (not taken: no double-precision Godot editor on this machine; see the plan's Not done).

## Runs
Install copy `C:/tmp/mc1690` (the install's Squad and SquadExpansion, plus the mods the test loads from the corpus: SmokeScreen,
B9_Aerospace, B9AnimationModules, Firespitter, DMagicOrbitalScience, CommunityResourcePack, 000_Harmony, B9PartSwitch,
ModuleManager.4.2.3.dll). `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to that copy. The corpus was only read.

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~SmokeScreenEffectsTests`:
  - `Engine_effect_events_reach_smokescreen_and_set_its_emission` (plan 1631, jet pod): passed; 152 effect events, 107 particles.
  - `Stack_fed_vs1_engine_burns_and_its_plume_reaches_the_head`: passed; engine ignited, output 0.871, thrusting, 2 clouds with 218 particles.
  - An earlier draft without Firespitter loaded failed: the VS1 is a stand-in only through Firespitter's `FSVTOLrotator`, so its world had no part.

Harness sweep (`-harness editor-part-mods -mods-part-sweep 1`): not run here (no Godot editor on this machine). Expected evidence for
the owner: `particlesThrottled` > 0 and `partsweep-throttle.png` showing the flame and smoke above the VS1 (sun high, `--max-fps 30`,
`--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp saves and settings).

## Build
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines: ModHost 48, Data 1,349, Sim 6,138 (1 skipped).
- Both SmokeScreen tests re-run after the debug lines were removed: 2 passed.
