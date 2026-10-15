# 272-godot-boot-saves.md — Boot flow and saves in the Godot head (Godot step 6, part A)

**Status:** DONE (2026-10-15). Boot routing, save-point composition and camera pose shared; Godot picker, start menu, new/continue/load, F5/F9. Saves round-trip both ways between heads (position within 3e-8 m).

## Goal

Start the Godot head with no command-line arguments: pick the install folder the first time (remembered), see a start
menu, create a game or pick one and a save point, and go straight into flight from it; quicksave (F5) and quickload (F9)
in flight. A save made in one head loads in the other. Part B (plan 273): space-centre hub, craft picker, settings screens.
Roadmap step 6. Also carries the plan-271 note in `godot/README.md` (winding rule).

## Problem

- Unity: `StartMenuUI.cs` (713), `PathPickerUI.cs` (278), `FolderPicker.cs` (249, three platforms, ADR-015),
  `LoadingSceneManager.cs` (1525: install validation, catalogue warm-up, scene routing), `GameSaveService.cs` (199: game folder,
  sandbox creation, save to slot, camera pose cfg), `EditorLaunchHandoff.cs`, quicksave/quickload in `DemoFreePlayHost`.
- Already shared: `sim/Save` (`GameFolder`, `GameSave`, `FlightSave`, `SavesLocation`, `GameInfo`), `data/Settings`
  (`GameSettingsStore`, `GameSettingsFile`), resume (`FlightResume`, plan 260).
- Rules that may still sit in Unity: install-path validation (what makes a folder a valid install), where the install path is
  remembered, the sandbox-game naming rule (`FindOrCreateSandbox`), save-to-slot composition (which files a save point holds,
  camera pose cfg format `ParseCameraCfg`), the boot routing decision (no install → picker; install → menu; intent → flight/hub).
- The Godot head needs `-install` and `-craft` arguments today.

## Solution

- **Shared:** move install validation, sandbox naming, save-point composition (flight state text + camera pose cfg write/parse)
  and the boot routing decision into `sim/Save` / `data/Settings`; Unity calls them. The camera pose stays a small head-neutral
  record (orbit distance, pitch, yaw) — each head maps it to its own camera.
- **Godot:** `BootFlow` scene state machine: `PathPicker` (Godot `FileDialog` in directory mode — native on all three platforms,
  so no per-OS picker code), `StartMenu` (new game / continue / load: game list with save points, in the kit style), then
  flight via the existing boot with `FlightResume` for a save; F5/F9 quicksave/quickload writing the same files as Unity.
  Command-line arguments still override (harness keeps working).
- **Cross-head saves:** both heads read and write the same `SavesLocation` folder, so a game created in one is listed in the other.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Save/*` (`SavePoint` composition, camera pose record, sandbox rule), `data/Settings/*` (install validation, routing) | New/Modify | Shared rules |
| `unity/.../StartMenuUI.cs`, `PathPickerUI.cs`, `LoadingSceneManager.cs`, `GameSaveService.cs`, `DemoFreePlayHost.cs` | Modify | Call shared code |
| `godot/Scripts/Boot/BootFlow.cs`, `PathPicker.cs`, `StartMenu.cs`, `QuickSave.cs`; `Boot.cs`, `Harness.cs` | New/Modify | Boot and saves |
| `godot/project.godot` | Modify | Main scene = boot flow |
| `tests/…` | New | Rules, round-trip |

## Implementation Order

1. Shared rules + tests; Unity repointed; offline compile.
2. Godot path picker and remembered install.
3. Start menu with game list, new game, continue, load.
4. Quicksave/quickload; resume into flight.
5. Cross-head round trip; docs.

## Verification

- **Unit:** install validation accepts the reference install and rejects an empty folder and a GameData-less folder; sandbox
  naming picks the next free slug; save point written then read gives the same vessels, UT and camera pose.
- **Godot harness:** `boot` — with no install remembered the picker shows; with one (set by the harness in a temp settings
  location) the menu lists the games in a temp saves folder. `quicksave` — F5 in flight writes the save point; move the craft;
  F9 restores UT, vessel count and position within 1 cm.
- **Cross-head (step 6 "done when"):** a quicksave written by Godot loads in Unity (MCP: `PeriapsisHarness` resume of that game)
  with the same vessel count, UT and primary position (1 cm); and the reverse, a Unity quicksave loads in Godot. Use a temp
  saves location for both so the owner's games are untouched.
- **Regression:** `dotnet test`; Unity offline compile; Unity start menu/resume unchanged (MCP smoke); Godot flight scenarios
  unchanged with arguments.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Touching the owner's real saves | High | Tests and harness use a temp `SavesLocation`; never write the real one |
| Settings shared between heads clash | Medium | Shared keys only for install path and game data; head-specific keys namespaced |
| `FileDialog` look | Low | Kit theme applied; native dialog option where Godot offers it |

## Future Enhancements

1. Plan 273: hub, craft picker, settings screens.

## Outcome

- **Shared rules** (`sim/Save/FlightCameraPose`, `GameFolder.FindOrCreateSandbox`, `SavesLocation.ResolveForCurrentOs` + `PERIAPSIS_SAVES_ROOT`,
  `sim/Presentation/FlightSavePoint`, `data/Content/BootRouting`); install validation already lived in `InstallValidator`. Unity repointed
  (`GameSaveService`, `DemoFreePlayHost`, `LoadingSceneManager`; `PeriapsisHarness` gained `UseSavesRoot`, `ResumeSave`, `Plan272State`).
- `dotnet test Periapsis.sln`: Data 930/930 and Sim 2589/2589 (this plan added 5 Data and 12 Sim tests). Unity offline compile (C# 9): 0 errors. Godot build: 24 warnings, all in sim, same as before.
- Godot baselines with Kerbal X, before and after: `launch` altitude 3895.4942 m, vertical 264.8431 m/s, UT 11730.7031, stage 6, 70 parts (identical);
  `staging` altitude 126.8486 m, stage 5, 56 parts, 0 of 361 frames mismatched (identical). Frame time is not comparable (Unity was running).
- `boot`: passed. Picker with no install; a folder without GameData is `MissingGameData` and cannot be accepted; the install is accepted and remembered in the temp settings file; menu lists 2 seeded games and 2 save points; New Game enters flight (1 vessel).
- `quicksave`: F5 at UT 11702.7198 (1 vessel); the craft moved 704.88 m; F9 restored UT with error 0 s, 1 vessel, position error 1.7e-8 m.
- Cross-head: Godot quicksave loaded in Unity (Editor MCP): UT 11702.719791666637 both, 1 vessel, position within 3e-9 m of Godot's. Unity quicksave (UT 11707.724860562044,
  position -305202.82597259257 516664.94147448463 -1014.9689680552324) loaded in Godot: UT identical, position (-305202.8259725924, 516664.94147448457, -1014.9689680865781), 3e-8 m.
- Not done: Godot space-centre hub (plan 273); the native `FileDialog` Browse button was not clicked (a script cannot drive a native dialog; its result path, `SetPath`, was);
  yaw of the camera pose has a different zero per head (only the numbers round-trip); macOS and Linux not run.
