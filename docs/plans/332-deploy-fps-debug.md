# 332-deploy-fps-debug.md — Deployable preview and colliders, faster tracking, FPS counter, debug window

**Status:** DONE (2026-10-17). Godot head; shared `sim/`/`data/` rules (the Unity head is frozen, ADR-017).

## Goal

A panel, antenna or gear can be set to start extended or retracted in the editor and the editor shows it (the animation plays when the choice changes); the choice is what the craft
starts in. A click anywhere outside a part window in the editor closes it unless it is pinned. Extended panels are solid (they stop at buildings), fragile (they break off on a hit and in
fast air), and track the sun three and a half times faster. A "Show FPS" setting puts a small counter in a corner of every screen. Alt+F12 (or the settings window) opens a debug window that
puts the active craft into a circular orbit or on the ground at a latitude and longitude (landing legs go down). Item 8 (owner): the hub camera follows the body's spin (`HubController.FollowBodySpin`: the yaw moves by how far the surface north turned in the camera's frame each frame). Item 7 (owner, added in flight): Escape in the space-centre hub opens the same pause menu as flight (Resume, Settings, Save, Debug window, Main menu, Quit with plan 324's save prompt; no reverts, no Space Centre entry), `PauseMenuActions.InHub`.

## Problem

1. The editor's part window already had a "start extended / retracted" row (plan 276) and the launch carried it (plan 075), but the editor drew the model's rest pose whatever the choice said.
2. The window closed only on a still right click on another part; a click on empty space or on the interface left it open.
3. `GetVesselCollisionSpheres` gives every part one sphere from its default drag cube, so an extended panel (a plate sticking 2 to 4 m out of the part) had no collider: it passed through the
   space-centre buildings. No part was fragile: panels broke only like any part (the cascade's crash tolerance).
4. `PanelTrackingState.TrackingSpeedRadPerSec` is 2 deg/s, a quarter turn in 45 s.
5. No frame-rate counter. 6. No way to put the active craft somewhere else for testing.

## Solution

- **Deploy preview (editor).** `EditorDeployPreview` (new, owned by `EditorScene`) captures the flight head's `DeployNodes` for every placed part with a deploy clip and poses it at the fraction the
  part's launch choice gives (`PartWindowModel.EditorStartsExtended`, new, the shared rule over `PartLaunchSettings.Deploy` and the part's default). A rebuild draws the chosen state at once; a launch
  setting change (`EditorPartWindows.SettingChanged`) re-reads the draft, and the parts whose choice changed play toward it at 0.8 of the stroke per second. The launch path is unchanged
  (writer, `ForLaunch`, `DeployFraction` into the drawn nodes); the harness proves it end to end.
- **Outside click.** `EditorPartWindows._Input`: a left press whose position is not inside any open window closes every unpinned window. A right click on empty space is sent to the same
  handler by the placement controller (index -1), so it closes them too; the still right click on a part keeps its toggle.
- **Colliders.** For an extended deployable (solar panel, antenna, radiator with an animation; the part's deploy-blended drag cube, `DeployDragCubeOf`) the part's single sphere is replaced by
  `DeployableBreakage.CoverSpheres`: the cube's long and middle sides tiled with spheres of at least 0.25 m, at most 16, turned by the part's rotation. They follow the deploy state because the
  cube does. The facility probe, the impact cascade and EVA all read `GetVesselCollisionSpheres`, so one change serves them. Hull (support) points are unchanged: a craft still rests on its
  hull, not on a panel tip.
- **Fragility.** The config's `impactResistance` (2 on every stock panel) is the tolerance, read twice because the config gives a number and no unit: `[H]` kilopascals of dynamic pressure
  (`BreakExtendedDeployables`, every physics step: the part is removed the way a burnt part is, with a flight message) and `[H]` metres per second of closing speed (the cascade's tolerance of
  an extended deployable is that number instead of its crash tolerance). A module with `isBreakable = false` or no key never breaks; a folded part is an ordinary part.
- **Tracking.** `PanelTrackingState.TrackingSpeedMultiplier = 3.5` (one constant) on the 2 deg/s base: 7 deg/s. The sim's facing, the charge it computes and the drawn pivot (which follows the
  sim's facing) all come from it.
- **FPS counter.** `GodotGraphicsSettings.ShowFps` (off) and `FpsCorner` (4 corners) in the Godot head's section; `FpsCounter` (a canvas layer above everything, owned by `BootFlow` so every
  screen has it) and two rows on the settings Graphics page.
- **Debug window.** `DemoFreePlaySession.DebugSetCircularOrbit` and `DebugLandOnSurface` (new partial; primary vessel only, a launch clamp still holding the craft is released first);
  `DebugWindow` (Godot UI) opened by Alt+F12 (`Boot.Debug.cs`) or the General page's button; the flight keys are not read while a number is typed.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/DeployableBreakage.cs` | New | Tolerance, cover spheres, air rule |
| `sim/Presentation/DemoFreePlaySession.Deployables.cs` | New | Colliders, impact tolerance, break in air |
| `sim/Presentation/DemoFreePlaySession.Debug.cs` | New | Orbit and landing placements |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Three call sites |
| `sim/Presentation/PartWindowModel.Editor.cs` | Modify | `EditorStartsExtended` |
| `sim/Resources/PanelTrackingState.cs` | Modify | Rate constant |
| `data/Settings/GodotGraphicsSettings.cs` | Modify | Show FPS, corner |
| `godot/Scripts/Editor/EditorDeployPreview.cs`, `EditorScene.cs`, `EditorPartModels.cs`, `VesselEditor.cs` | New/Modify | Preview |
| `godot/Scripts/Ui/EditorPartWindows.cs`, `Editor/EditorPlacementController.cs` | Modify | Outside click |
| `godot/Scripts/Ui/FpsCounter.cs`, `SettingsGraphicsPage.cs`, `Boot/BootFlow.cs` | New/Modify | Counter |
| `godot/Scripts/Ui/DebugWindow.cs`, `Boot.Debug.cs`, `SettingsWindow.cs`, `SettingsGeneralPage.cs`, `Hub/Boot.Hub.cs`, `Boot.cs`, `FlightInput.cs` | New/Modify | Debug window |
| `godot/Scripts/Hub/DeployDebugCheck*.cs` | New | `deploy-debug` scenario |
| `tests/...DeployableBreakage332Tests.cs`, `GraphicsRulesTests.cs` | New/Modify | Unit tests |

## Implementation Order

1. Sim rules and tests (breakage, colliders, placements, rate, settings data).
2. Editor preview and outside click.
3. FPS counter and settings rows.
4. Debug window and its keys.
5. `deploy-debug` harness scenario; run; fix.
6. Docs, full tests, regression scenarios, merge.

## Verification

- Unit: tolerance read, air threshold, cover spheres tile a plate within the cap, rate 7 deg/s, an extended panel strikes a wall the pod does not reach and a folded one does not, air breaks the
  extended panel and leaves the one without a tolerance, orbit and landing placements, the settings round trip.
- Harness `deploy-debug` (numbers in the Outcome): the preview's fraction passes through the middle and ends at the new state, the drawn part grows, the symmetry set follows; the outside
  click cases; the launched craft has exactly the panels chosen extended, drawn extended, with covering spheres, standing still on the pad; the ascent tears a panel off with a message at the
  tolerance; the tracking rate; the counter in every screen and corner; the debug window's orbit and landing on two bodies, and its refusals.
- Regression: `dotnet test Periapsis.Sim`/`Data`; Godot `selftest`, `launch`, `pad-idle`, `hub`, `editor`, `settings`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Cover spheres make a craft with extended panels collide earlier than the drawn plate (fat spheres) | Low | Min radius 0.25 m, cap 16, tiled to the cube |
| `impactResistance` unit is a guess | Low | Documented `[H]`; one number, one place |
| Extended panels on the pad touch the pad structures and push the craft | Medium | Harness: the craft stands still on the pad with probe contacts 0 |
| A debug placement leaves state calibrated to the old place | Low | Ground plane, smoke, input memory are reset |

## Future Enhancements

1. Per-part deploy preview speed from the part's own animation length. 2. A debug window button for time-warp to a given UT. 3. Hull points for deployed panels (resting on a panel).

## Outcome

Harness `deploy-debug` (`-harness deploy-debug`, temp saves/settings; `harness-deploy-debug.json` and `deploy-debug-*.png`), passed. The Kerbal X's two flat panels are swapped for the folding 1x6 ones (written to `-out`).

| Request | Measured |
|---|---|
| 1 preview | toggle at fraction 0 -> mid-way 0.45 (held 0.05..0.95), ends 1.0; box round the drawn panel 0.026 m3 folded, 0.173 mid, 0.175 extended; both symmetry members follow; a rebuilt scene shows the chosen state at once; launched craft: 2 of 2 panels chosen extended are extended in the sim and drawn extended (fraction 1) |
| 2 outside click | press inside a window: 1 open; press on empty space: 0; on the top bar: 0; pinned + unpinned, press outside: 1 left (the pinned); unpinned again: 0; right click on empty space: 0 |
| 3 colliders and break | 7 covering spheres per extended panel (1 folded), plate 2.76 m long; pad: radius drift 0 m, 0 facility contacts, 73 parts; unit A/B: wall reached only by the plate gives a contact with the panel's id extended and none folded; 3 m/s hit removes the extended panel only; ascent: both panels torn off when the previous step's pressure was 1.99 kPa against tolerance 2, message "2 x OX-4L 1x6 Photovoltaic Panels torn off by the airflow" in the feed, 70 -> 68 parts |
| 4 tracking | constant 2 x 3.5 = 7 deg/s; measured in orbit 45.7 deg in 6.42 s = 7.13 deg/s (was 2) |
| 5 FPS | off by default (stored and shown); on in the start menu, hub, editor and flight, in all four corners (pill inside the window, in the right quarter) and through the settings buttons (Off hides, On and Bottom left show and store) |
| 6 debug window | Alt+F12 opens it (the force overlay does not toggle); 150 km: altitude 150000.0 m, speed 2169.977 = circular; after 6 s still 150.0 km; land at 5, -60: latitude/longitude within 1e-8 deg, speed 2e-5 m/s, tilt 0 for 12 s; moon: landed at -12.5, 100, orbit at 40 km; refusals: negative altitude and text come back as text; Settings > General button opens it and closes settings |
| 7 hub menu | Escape in the hub: pause menu with Resume, Settings, Save, Debug window, Main menu, Quit, no Space Centre entry; Quit asks to save; Escape again closes |
| 8 hub spin | 2.4 h of body spin (local time 07:59 to 17:34, 144 deg) in one step: the Vehicle Assembly Building is at (745.5, 257.8) before and (752.1, 234.9) after on a 1152 px screen (24 px; unfixed the whole centre swings round); only sky and light changed in the before/after pictures |

Unit tests: `DeployableBreakage332Tests` (12), `GraphicsRulesTests` (+1). Found and logged, not fixed: a tall craft left standing on the moon topples (`known-bugs.md`).
