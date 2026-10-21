# 459-robotics-07-kal-controller-task.md - Robotics step 7

Read `docs/plans/459-robotics-07-kal-controller.md` for the model and `docs/39-robotic-parts.md` section 5d for the saved form and the rules. Implemented in one pass by the plan's author (the owner pre-approved it); this task doc records the blocks and what "done" meant.

## Blocks

| # | Files | Responsibility |
|---|---|---|
| 1 | `sim/Robotics/KalProgram.cs`, `KalTargets.cs`, `KalEdit.cs` | The model, the closed-form playback, the axis names, the edits |
| 2 | `sim/Robotics/KalCodec.cs`, `ServoMotion.cs` (`ServoState.Kal`), `RoboticModuleCodec.cs`, `sim/World/World.cs` | The original's saved form, the flight record, the dock rename |
| 3 | `sim/Craft/PartLaunchSettings.cs`, `EditorAssemblyDraft.cs`, `EditorAssemblyDraftCraftLoader.cs`, `EditorAssemblyDraftCraftWriter.cs`, `ActionCatalogue.cs` | The program in the draft and the craft file, `persistentId`, the 12 actions |
| 4 | `sim/Presentation/DemoFreePlaySession.Kal.cs`, `.Servos.cs`, `.cs`, `.ActionGroups.cs`, `PartActions.cs`, `PartWindowModel*.cs` | The step, the info, targets and actions, the window rows |
| 5 | `godot/Scripts/Ui/KalWindow.cs`, `KalTimeline.cs`, `KalHosts.cs`, `EditorPartWindows.cs`, `PartWindows.cs`, `godot/Scripts/KalCheck.cs`, `Boot.cs`, `Harness.cs` | The window, its two hosts, the `kal` scenario |
| 6 | `docs/39-robotic-parts.md`, `docs/plans/robotics/*`, `godot/README.md`, tests | Documentation and `Kal459Tests`, `KalInstall459Tests` |

## Acceptance

- [x] The seven checks of the step doc (plan 459, Verification), and the install's 5 crafts played through.
- [x] A craft with no KAL is unchanged (no module is written for a default program; the plan 432, 449 and 458 tests pass unchanged).
- [x] No `==` on doubles outside a deliberate infinity or exact-key comparison; install values read at run time, every other number `[H]` in `KalConstants` or `KalPlayback`.
- [x] The UI is the kit's (`UiKit.TitleBar`, `WindowStyle`, `FitToScreen`, `Segmented`, `ActionButton`); `-harness kal` passes at 1280x720 and 1920x1080.
- [x] Build `sim/` for net8.0 and netstandard2.1, `godot/`; `dotnet test Periapsis.sln` prints two `Passed!` lines.

## Notes

A KAL's record lives in `ServoState.Kal`, so `ServoStates` iterators skip it (they look servos up by id); the part window's KAL line and the actions read `GetKalState`. No `unity/` edit.
