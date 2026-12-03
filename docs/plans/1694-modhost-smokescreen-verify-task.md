# 1694 task: SmokeScreen plume in the editor part sweep, verified

Plan: `1694-modhost-smokescreen-verify.md`.

## Blocks
- [x] Sweep run on a double-precision Godot build (`-harness editor-part-mods -mods-part-sweep 1`): no smoke in the first run.
- [x] Cause: the head rewrites the throttle every frame (`FlightInput`), so the harness's `SetControls` lasted one frame. Fix: the throttle step holds throttle and stage through `Flight.ScriptedControls` (`EditorCheck.ModParts.cs`).
- [x] Stack-fed report: `StackFedState` records the VS1 and its feed tank before and after the throttle (`stackFedBeforeThrottle`, `stackFedThrottled`).
- [x] `SmokeScreenEffectsTests`: the craft folder moves under `CorpusCopy.RunRoot` (`C:\tmp\periapsis-tests`) and is deleted in `Dispose`.
- [x] Sweep rerun: `particlesThrottled` 223 (0 before), smoke visible in `partsweep-throttle.png`.
- [x] Quick tier, three `Passed!` lines (see Build below).

## Runs
Temp install copy `C:/tmp/p1694-install` (the Steam install's data folders plus the corpus mods the 1687 sweep names: DMagicOrbitalScience,
NearFutureElectrical, NearFutureSolar, NearFuture* dependencies, SystemHeat, Firespitter, B9PartSwitch, B9AnimationModules, B9_Aerospace,
WildBlueIndustries, SmokeScreen, DynamicBatteryStorage, CommunityResourcePack, 000_Harmony, ModuleManager). Used through `PERIAPSIS_KSP_INSTALL`
and `PERIAPSIS_MOD_CORPUS`. The corpus was only read. Godot: `godot.windows.editor.double.x86_64.llvm.mono.console.exe` from the godot-build tree.

Sweep: `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = the 1687 list, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`,
`-sun-elevation 70`, `-saves` / `-content-settings` / `-game-settings` / `-out` in a fresh folder each run.

| Run | Result |
|---|---|
| 1 (plan 1690 sweep, unchanged) | passed; `particlesThrottled` 0; `thrustingThrottled` false; VS1 `Engine: 0 / 100 kN [active]`; tank 180 / 220 before and after |
| 2 | timed out at 600 s, `presses` empty: the saves folder was reused from run 1, so the start menu skipped the new game (my error, fresh folder fixed it) |
| 3 (stack-fed report added) | passed; tank full before and after, VS1 thrust 0 |
| 4 (engine report added) | passed; VS1 active, thrust 0 of 100,000 N |
| 5 (only the VS1 in the list) | passed; same zero thrust |
| 6 (session flags added) | passed; throttle reads **0** three seconds after the throttle step: the head overwrote it |
| 7 (throttle held through `ScriptedControls`) | passed; `particlesThrottled` 223; VS1 99,645 of 100,000 N; tank LiquidFuel 174,943, Oxidizer 213.82 |

Experiments in the modhost test (temporary `EXPERIMENT_stack_fed_vs1_after_vtol_toggle`, removed before the commit): VTOL toggle, probe core,
Activate before stage, no `istg`. Each burned (output 0.871, thrusting).

## Tests
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~SmokeScreenEffectsTests`: 2 passed (33 s).
- The craft folders: none left under `C:\tmp\periapsis-tests` after the run.

## Build
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental` (first build of this run): 0 warnings, 0 errors.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: see the hand-back for the three counts.
