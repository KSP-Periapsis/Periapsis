# 273-godot-hub-settings.md — Space-centre hub, craft picker and settings in the Godot head (Godot step 6, part B)

**Status:** DONE (2026-10-16). Craft list, settings mappings, rebinding conflicts and hub facility rules shared; Godot hub, craft picker, settings window, bindings-driven input. Fixes the respawn keeping the previous craft hold. Unity play-mode smoke not run.

## Goal

The Godot head gets the space-centre hub (the site seen from the hub camera, clickable facilities: launch pad and runway open
the craft picker; tracking station and others as Unity offers), the craft picker (craft from the game's and the install's
VAB/SPH folders, with launch), the in-game settings screen (install path, controls/key bindings, graphics, UI scale, cache),
and "return to space centre" from flight. Settings persist in the shared settings file where they mean the same thing in both
heads. Closes roadmap step 6.

## Problem

- Unity: `SpaceCenter/SpaceCenterUI.cs` (170), `SpaceCenter/CraftPickerUI.cs` (305), `SpaceCenter/InteractiveMarker.cs`,
  `SpaceCenterController` facility actions (selection rules already in `data/Scene/FacilitySelection`, plan 262), `SettingsUI.cs`
  (350), `SettingsPaneUI.cs` (3026: install, cache stats/clear, graphics incl. resolution and shadows, controls/key rebinding, UI),
  hub camera in `SolarSystemCamera` (`ApplyHubOrigin`), `EnterSpaceCenterMode`/`LeaveSpaceCenterForFlight` in `DemoFreePlayHost`.
- Shared already: `data/Settings` (`GameSettingsStore`, `ControlsSettings`, `GraphicsSettings`, `UiSettings`, `InputActionCatalog`),
  craft file parsing, plan 260 site spawn.
- Rules still in Unity: craft list composition (which folders, ordering, de-dup, stock vs game), facility → action mapping at
  the UI level, settings value mappings that are rules (slider ↔ shadow distance, cache size formatting, which settings are head-
  specific), key rebinding conflict rules.

## Solution

- **Shared:** craft list composition → `sim/Save` or `data/Craft`; settings value mappings and rebinding conflict detection →
  `data/Settings`; a clear split in `GameSettingsFile` between shared keys (install, controls, UI scale) and head-specific ones
  (graphics per head, namespaced). Unity calls them; behaviour unchanged.
- **Godot hub:** hub mode in the flight scene with the site built (plan 262) and a hub camera orbiting the site; facility
  hover/click via the facility collision world (plan 263) mapped to `FacilitySelection` actions; launch pad / runway open the
  craft picker; selecting a craft launches at that site (plan 260 site spawn); "Space Centre" button / key in flight returns to
  the hub keeping the game (autosave as Unity does, into the active game only — never a harness run on real saves).
- **Godot settings:** kit window with tabs (General/install, Controls with rebinding using `InputActionCatalog` and Godot
  `InputMap`, Graphics with Godot's own options, UI scale, Cache). Changes write through `GameSettingsStore`.
- **Godot flight input** reads bindings from the shared controls settings instead of fixed keys.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Craft/CraftList.cs` (or `sim/Save`), `data/Settings/*` | New/Modify | Shared rules |
| `unity/.../SpaceCenter/CraftPickerUI.cs`, `SettingsPaneUI.cs`, `SettingsUI.cs` | Modify | Call shared code |
| `godot/Scripts/Hub/*`, `godot/Scripts/Ui/SettingsWindow.cs`, `CraftPicker.cs`, `FlightInput.cs`, `Boot/*`, `Harness.cs` | New/Modify | Views |
| `tests/…` | New | Rules |

## Implementation Order

1. Shared rules + tests; Unity repointed; offline compile.
2. Godot hub mode, camera, facility clicks.
3. Craft picker and launch from hub; return to hub from flight.
4. Settings window; flight input from bindings.
5. Harness, docs, roadmap step 6 closed.

## Verification

- **Unit:** craft list for a temp game folder plus the install lists the expected files in order (hand-written); rebinding a key
  already bound in the same context reports the conflict; slider mappings round-trip.
- **Godot harness (temp saves and settings only):** `hub` — boot into a game's hub: clicking the pad (synthetic click at the pad's
  projected position) opens the picker; picking Kerbal X launches on the pad (vessel count 1, landed); from flight, return to hub
  and pick Aeris 4A at the runway (spawned on the runway, heading 090° ± 1°). `settings` — rebind throttle-up to another key,
  restart the head, the new key throttles up; UI scale change applies to the HUD. Screenshots viewed.
- **Shared settings:** a key rebound in Godot appears in Unity's controls settings (read the file via Unity harness or the store).
- **Regression:** `dotnet test`; Unity offline compile; Unity hub/picker/settings smoke (MCP, temp saves root); Godot flight scenarios unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Shared settings file corrupted by one head | High | Round-trip test both heads; unknown keys preserved |
| Writing real saves via hub autosave in tests | High | Harness requires temp roots (AGENTS.md hard rule) |
| Key names differ between engines | Medium | Catalogue stores engine-neutral key names; each head maps them |

## Future Enhancements

1. Step 7: vessel editor (VAB/SPH buttons in the hub).

## Outcome

- **Shared rules** (with tests): `data/Craft/CraftList` (game craft newest first, then install by name, de-duplicated, per building), `sim/Presentation/HubFacilityRules` (what a hub click asks for, facility names), `data/Settings/ControlsRules` + `KeyNameCatalog` (rebinding, same-context conflicts, Escape/unknown keys refused, engine-neutral key names), `SettingsFormat` and `GraphicsSettings` slider mapping, `GameSettingsFile` heads (`Heads.godot`) and `UiSettings.UiScale`, unknown keys kept across a save. Unity repointed: `CraftPickerUI` (same list, same order), `SettingsPaneUI` (slider, byte format, conflict note after a rebinding), `SpaceCenterController.OnPadClicked`. Unity's runway click is still the "not implemented" notice.
- **A sim fix the hub exposed:** `TrySpawnCraftOnSurface` kept the stability hold of the craft before; an Aeris launched on the runway after a Kerbal X flight yawed 13 degrees off in 4 s (heading 103). It now clears the hold (test `RespawnHoldAttitudeTests`, fails without the fix). Launched first, the same craft read 90.08.
- Tests: Data 930 -> 952 (+22), Sim 2589 -> 2596 (+6 hub rules, +1 respawn). Unity offline compile (C# 9): 0 errors, 0 warnings; plugins synced. Godot build: 24 warnings, all in sim/data, as before; none in `godot/`.
- **Baselines** (Kerbal X, before and after): `launch` altitude 3895.4942 m, vertical 264.8431 m/s, UT 11730.7031 (identical); `staging` 126.8486 m, 0 of 361 frames mismatched (identical); `quicksave` position error 1.73e-8 m, UT error 0 (identical). `boot` changed on purpose: New Game ends in the hub (0 vessels). `map` passes; `manoeuvre`, `partwindow`, `messages` exit 1 before and after with the same detail (checked on a stash of this branch).
- **`hub`**: passed. Pad click at its projected point hovers `LaunchPad`, opens the picker (26 VAB craft), Kerbal X lands on the pad (1 vessel, landed, 0 m/s); Space Centre saves `persistent` (46741 bytes) and freezes the flight; a pad click resumes; the runway is found on screen, the hangar picker lists 33 craft, Aeris 4A stands on the runway with nose 090.10 (HUD 089.998). Facility pick: mean 1.6 ms, max 478 ms (cold first casts) over 4603 casts. Screenshots in `<scratchpad>/hubfinal/out/` (`hub-*.png`).
- **`settings`**: rebind phase passed (UI scale 150 %: HUD navball 574 -> 861 px = 1.5, visible area 1152x648 -> 768x432, window fits; throttle up -> Y in the file, conflict with Cycle target reported, Escape cancels; 4x and shadows applied; cache page read 1 file 2 KB and cleared); verify phase (restart) passed: 150 % and 4x at start, Shift 0 throttle, Y 1.0, window shows Y. All 96 neutral key names map to a Godot key and back. Screenshots in `<scratchpad>/set1/out` and `set2/out`.
- **Shared with Unity:** the Godot-written file read through Unity's `InputBindings` in the Editor (MCP, edit mode, env var pointed at the temp file): `flight.throttle_up` = Y, remapped, throttle down LeftCtrl.
- **Real saves and settings protected:** every Godot run passed `-saves`, `-content-settings`, and `PERIAPSIS_*` env vars to temp folders (a harness run without `-game-settings` uses its `-out` folder); `hub`/`settings`/`boot` refuse to run without them; the cache page ran on a temp `-cache`; autosave only writes into the active game, none for a command-line flight. Unity: only the edit-mode read above (no play mode, no `UseGame`; it reloaded the in-memory bindings from the owner's file but wrote nothing).
- **Not run:** Unity play-mode smoke of hub/picker/settings (offline compile and the settings read only); `ascent`, `navball` and the other flight scenarios not listed above; Windowed-to-fullscreen switching and the Browse/Change-install button were not exercised; macOS and Linux; the native file dialog. Not done: tracking-station/runway pick with a kept flight only covered by unit tests of the rule, vessel editor buttons (step 7). The hub's first seconds draw the terrain chunk by chunk (unsettled terrain looks like canyon walls); the harness waits for it.
