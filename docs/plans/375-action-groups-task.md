# 375-action-groups-task.md

Read `docs/plans/375-action-groups.md` for the design, the corpus numbers and the open questions. The owner must approve the plan (and answer its questions) before this is delegated. Branch `375-action-groups`; do not commit unless told to.

Before `dotnet test`, set `PERIAPSIS_KSP_INSTALL` (see AGENTS.md); a run that prints the "no reference install" note did not run the install-backed tests. Harness runs use `-saves <temp> -content-settings <temp>`.

| Block | Files | Responsibility | Check |
|---|---|---|---|
| A. Model | new `sim/Craft/ActionGroupFlags.cs`, `ActionAssignments.cs`, `ActionCatalogue.cs`, `ActionDefaults.cs`, `CraftActionGroups.cs` | the 17 flags and their text form; per-part assignment keyed by module ordinal, module name and action name; catalogue from `PartDefinition` modules; defaults (Light, Gear, Brakes, Brakes, plus `defaultActionGroup`); `.craft` read and write helpers; unknown actions kept verbatim | text round trip on every corpus value; corpus read, write, read on 220 of 220 crafts |
| B. Draft | `sim/Craft/EditorAssemblyDraft.cs`, `EditorAssemblyDraftCraftLoader.cs`, `EditorAssemblyDraftCraftWriter.cs`, `EditorSymmetryCopies.cs` | entry field; defaults on placement; set and remove fan out over the symmetry group; copy with the part; load via `CraftActionGroups.Read`; write ACTIONS inside MODULE blocks | symmetry tests (7,116 of 7,116 agree); unknown-action round trip |
| C. Session | `sim/Presentation/PartActions.cs`, `DemoFreePlaySession.cs`, `DemoFreePlaySession.CraftSwitches.cs`, new `DemoFreePlaySession.ActionGroups.cs` | group state and time; the trigger (flip, record, run assigned actions with the new state, one message per press); engine shutdown and toggle; brake per wheel (or the fallback in the plan); SAS and RCS read from the existing flags; Gear and Light indicators keep reading the parts; Stage latch | sim tests; `-harness switches` unchanged |
| D. Persistence | `sim/World/World.cs`, `sim/Save/FlightVesselSnapshot.cs`, `sim/Save/FlightSave.cs` | `WorldVessel` fields for states and assignments; `ACTIONGROUPS` node and `PERIAPSIS_ACTION_GROUPS`; split, merge, rename, `KeepForParts`; spawn reads the craft | save round trip; split and merge tests; stock `ACTIONGROUPS` read |
| E. Keys | `data/Settings/InputActionCatalog.cs`, `godot/Scripts/FlightInput.cs`, `FlightKeyConflicts286Tests`, `OriginalDefaultKeys323Tests`, the table in `docs/plans/323-eva-boarding-keys.md` | `flight.action_group_01..10` (Digit1-9, Digit0), `flight.abort` (Backspace); move `camera.clear_focus` and `camera.focus_primary_craft` (proposed Delete, End); G, U, B, R, T, Space call the session | conflict and install-key tests |
| F. Editor mode | `godot/Scripts/Editor/VesselEditor.cs`, `Ui/EditorTopBar.cs`, new `Ui/EditorActionGroupsPanel.cs`, `Editor/EditorScene.cs` (highlight and selection reuse) | the mode button; group list with counts; part click selects the set; actions panel with Add or Remove for the selected group; contents panel; hover highlight; Parts mode is the default and the other tools hide in the new mode | `-harness actiongroups`, editor part |
| G. HUD and window | `godot/Scripts/Hud.cs`, `Ui/FlightReadouts.cs`, `sim/Presentation/FlightHudSnapshot.cs`, `PartWindowModel.cs`, `Ui/PartWindow.cs` | BRK, GEAR, LGT, SAS, RCS clicks use the trigger; ABRT button; custom chips (only groups with actions); "Groups:" info lines; engine shutdown and toggle buttons | `-harness actiongroups`, `-harness switches`, window check |
| H. Harness and docs | `godot/Scripts/Hub/CameraInputCheck.ActionGroups.cs` (beside the other harness files), `Boot/BootFlow.cs`, `docs/00-project-plan.md` | scenarios from the plan's Verification; update the project plan with numbers and denominators | harness passes; screenshots |

## Acceptance

- [ ] 220 of 220 corpus crafts read, write and read again with equal assignments; 1,407 assigned nodes counted; 0 anomalies.
- [ ] Every distinct `actionGroup` string of the corpus parses and prints back identically.
- [ ] New leg, light, wheel brake and airbrake parts carry Gear, Light, Brakes, Brakes without editing; G, U and B behave as plan 340 left them.
- [ ] Editor: assigning to Custom 03 on one part of a symmetry set shows the whole set in the group; save, reload, launch, key 3 runs them.
- [ ] Backspace runs the Abort assignments; with none it says so once. Keys 1-0 trigger Custom 01-10.
- [ ] HUD indicators follow the real state however it was changed; ABRT and chips appear only with assignments.
- [ ] `.sfs` state and assignments survive save, split, dock and rename.
- [ ] Two camera keys moved, conflict test green, plan 323 table updated.
- [ ] `dotnet test Periapsis.sln` green with `PERIAPSIS_KSP_INSTALL` set; harness `actiongroups`, `switches` and the editor staging harnesses pass.

## Notes

- Zero `UnityEngine` in `sim/`; nothing under `unity/`. Licence header on every new `.cs`. Floats compared with an epsilon.
- No trademarks in labels or identifiers; the original's action ids are quoted literals the loader must match.
- No no-install fallbacks; tests keep the `InstallRoot == null` early return.
- Settle the plan's open questions first and record the owner's answers in the plan.
- Do not invent a rule the plan marks [P]: put it in the trigger function, one place, and say so in the report.
