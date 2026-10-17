# Unity–Godot parity audit (plan 307)

Read-only audit, 2026-10-16, after roadmap steps 1–10 (plans 259–306). Method: walked `unity/Assets/Periapsis/Scripts/**` by area (flight, map, editor,
hub, menus, settings, tools, effects, crew, saves, input bindings) and looked for the same behaviour in `godot/Scripts/**` by reading and grepping;
nothing was run. `PeriapsisHarness`, `DemoFreePlayHost` test hooks, `PartDemoBootstrap` and the Godot `*Check` scenarios are excluded as harness-only.
"Lacks" means no code path found; where a Godot file only half-covers a feature it is marked partial. Items marked (unverified) were not traced to the end.

Rank: gameplay > correctness > looks > perf. Size: S about a day, M 2–4 days, L a week.

Already at parity (not repeated below): terrain, space-centre facilities and collision, part state (gimbals, wheels, clamps, deploys, chutes, lights, heat), navball, staging stack,
time warp, resources, part windows, flight messages, map camera and orbit lines, manoeuvre nodes and burn bar, boot flow, saves, settings (General, Controls, Graphics, Cache),
vessel editor core, staging and crew, gizmo, interiors, plumes, smoke, RCS puffs, atmosphere, starfield, shadows, crew figures, EVA, ladders, flags, docking, vessel switching,
flight report, force overlay, transfer tool.

## 1. Unity has it, Godot lacks or only partly has it

| # | Gap | Unity file(s) | Godot file(s) | State | Rank | Size |
|---|---|---|---|---|---|---|
| 1 | View-mode cycle (V, Shift+V reverses: Surface / Orbit / Docking). The navball's speed reference and the docking readouts follow it; Godot shows the mode but nothing changes it | `SolarSystemCamera.cs` (CycleViewMode), `FlightHud.cs` | `FlightInput.cs`, `Ui/NavballView.cs` (display only) | partial | gameplay | S |
| 2 | Flight readouts: apoapsis and periapsis lines, TWR, attitude (pitch/heading/roll), total delta-v, the fuel bar beside the next-drop stage row. Ap/Pe exist only on the map in Godot | `FlightHud.cs`, `StageTileBuilder.cs` | `Ui/FlightReadouts.cs`, `Ui/StageStackView.cs` | partial | gameplay | M |
| 3 | Editor autosave craft: launch and Return write `autosave-<facility>.craft`; entering the building restores the craft last flown. Godot's Return writes nothing, so a built craft is lost on Return | `VesselEditor/EditorLaunchUI.cs`, `VesselEditor/EditorSaveLoadUI.cs` | `Editor/VesselEditor.cs`, `Ui/EditorTopBar.cs` | lacks | gameplay | S |
| 4 | Interval flight autosave (300 s, plus on quit); Godot autosaves only on quit and on going to the hub, so a crash loses up to the whole flight | `DemoFreePlayHost.cs` (flightAutosaveIntervalSeconds, AutosaveFlight) | `Boot/QuickSave.cs`, `Hub/Boot.Hub.cs` | partial | gameplay | S |
| 5 | Flight camera focus: Tab cycles bodies then craft then none, Backspace clears focus, double-click on a target focuses it, PageUp/PageDown zoom. In Godot Tab works only in the map and `camera.clear_focus`, `camera.zoom_in`, `camera.zoom_out` are bound to nothing | `SolarSystemCamera.cs` | `OrbitCamera.cs`, `FlightInput.cs`, `Map/MapView.cs` | partial | gameplay | S |
| 6 | Vessel editor Clear (empty the assembly) and CoM/CoT markers | `VesselEditor/EditorToolStrip.cs`, `PartVesselRenderer.cs` (debug markers) | `Ui/EditorToolStrip.cs` | lacks | gameplay | S |
| 7 | Facility tier comes from the active game (`GameInfo.ClampedFacilityTier`); Godot hardcodes tier 3, so a tier-1 game shows the wrong buildings and pad height | `SpaceCenter/SpaceCenterController.cs` (ActiveGameFacilityTier) | `Boot.cs` (`FacilityTier = 3`) | lacks | correctness | S |
| 8 | Start menu: delete a game, overwrite confirmation when a new game's name exists | `StartMenuUI.cs` | `Boot/StartMenu.cs` | lacks | correctness | S |
| 9 | Hub: the tracking station is a scene of its own in Godot (plan 334: list, filters, info, Fly/Recover/Terminate, bodies, warp); Unity still enters the map over the active vessel; other buildings show "Not implemented yet" in both | `DemoFreePlayHost.cs` (EnterTrackingStation) | `Hub/HubController.cs`, `Hub/Boot.Hub.cs` | partial | correctness | S |
| 10 | Settings: resolution list with the revert-in-N-seconds countdown, shadow quality levels (Off/Low/Medium/High) and the Debug/viewer controls tab. Plan 313: Godot has the resolution list with the revert countdown and the four shadow levels through the shared tables; the Debug/viewer controls tab is not ported | `SettingsPaneUI.cs`, `GraphicsSettingsApplier.cs` | `Ui/SettingsGraphicsPage.cs`, `Settings/DisplayApplier.cs` | partial | correctness | M |
| 11 | Dev keys: infinite propellant, CSV flight log, torque-balance dump (F7), orbital spawn fixtures | `DemoFreePlayHost.cs`, `InputBindings.cs` | none | lacks | correctness | S |
| 12 | Flight debug overlay (frame, floating-origin and contact diagnostics) | `DebugOverlay.cs` | none (the harness JSON covers numbers) | lacks | correctness | S |
| 13 | Free camera (WASD, right-drag look, scroll speed) and its six bindings | `FreeCameraController.cs` | none | lacks | looks | S |
| 14 | Attach-node discs shown while building | `AttachNodeVisualizer.cs`, `PartLoader.cs` | none | lacks | looks | S |
| 15 | Start-menu backdrop: the rotating home-body globe | `MenuBackdrop.cs` | none | lacks | looks | M |
| 16 | Loading screen with progress bar and phases while textures and parts load | `LoadingSceneManager.cs` | `TextureCache.cs` (no progress UI) | lacks | looks | M |
| 17 | Far-craft icons: a vessel too small to see is drawn as a sprite (FocusedIconPixels 10, PassiveIconPixels 6) | `VesselDisplay.cs` | `Map/MapMarkers.cs` (focused vessel dot only) (unverified for other vessels) | partial | looks | S |
| 18 | Facility ground shadows baked by a recorder | `FacilityShadowRecorder.cs` | `SunLight.cs` (real shadows instead) | different | looks | S (decide, likely drop) |
| 19 | Developer viewers: engine parts side by side, shadow benchmark, random-part loader | `EnginePartsViewer.cs`, `ShadowBenchmark.cs`, `PartDemoBootstrap.cs` | none | lacks | looks | S each, not worth porting |

## 2. Godot has it, Unity lacks it

| Feature | Godot file(s) | Note |
|---|---|---|
| Pause menu on Escape (Resume, Settings, Space Centre, Quit) and the flight menu | `Ui/PauseMenu.cs`, `Ui/FlightMenu.cs` | Unity has no Escape menu |
| UI scale setting | `Ui/SettingsGeneralPage.cs` | Unity settings have no UI scale |
| MSAA level and borderless window mode | `Ui/SettingsGraphicsPage.cs`, `Settings/DisplayApplier.cs` | Unity has shadows, resolution and fullscreen only |
| Float64 positions as the default (`-precision`) | plan 300 | Unity uses floating origin |
| Moddability spike: plugin load context, runtime glTF and shader | `ModsCheck.cs` | harness only, no in-game mod loader yet |
| Force-vector labels in 3D | `ForceOverlayNodes.cs` | Unity draws the arrows with its own labels (unverified) |
| Craft thumbnails in the picker and catalogue | `CatalogImages.cs` | Unity catalogue uses its preview renderer |
| About 30 harness scenarios with JSON and PNG | `*Check.cs` | Unity harness is one 12,000-line file |

## 3. Neither head has it

Sound: no `AudioSource` or `AudioStreamPlayer` anywhere (engine, staging, UI). Gameplay rank, L. Not a parity gap; listed so it is not mistaken for one. Part A (controlled vessel's engines, air, staging, button clicks, volume settings, both heads) is plan 315; the rest is the backlog stub `sound-part-b`.

## 4. Game rules still duplicated in Unity scripts (seam audit continuation)

Plan 258's seam audit is closed by plans 259 and 260. These remain; each belongs in `sim/` or `data/` so both heads call one copy.

| # | File | Rule | Move to |
|---|---|---|---|
| 1 | `DemoFreePlayHost.cs` (HandleQuicksave, HandleQuickload, AutosaveFlight) and Godot `Boot/QuickSave.cs` | Find-or-create the sandbox game, write the slot, choose the message; both heads carry a copy | `sim/Save` flight-save service |
| 2 | `DemoFreePlayHost.cs` (flightAutosaveIntervalSeconds = 300, on quit) | The autosave cadence and its triggers | `sim/Presentation` autosave policy (also gap 4) |
| 3 | `DemoFreePlayHost.cs` (RevertToPad, CurrentLaunchSite) and Godot `Boot.Vessels.cs` (RevertToLaunch, FromRunway) | Which site a revert returns to (the session's saved site, else the last) and which craft file | `sim/Presentation` revert rule |
| 4 | `VesselEditor/EditorLaunchUI.cs` and Godot `Editor/VesselEditor.cs` (LaunchSite) | Spaceplane hangar launches at the runway, the assembly building at the pad | `sim/Craft` (`EditorFacility` to launch site) |
| 5 | `VesselEditor/EditorSaveLoadUI.cs` (AutosaveCraftPath), `EditorLaunchUI.cs` (CopyToAutosave) | The `autosave-<facility>.craft` name, location and when it is written | `sim/Craft/EditorCraftFiles` (also gap 3) |
| 6 | `SpaceCenter/SpaceCenterController.cs` (ActiveGameFacilityTier) | Read the facility tier of the active game, clamped | `sim/Save` (also gap 7); Godot hardcodes 3 |
| 7 | `GraphicsSettingsApplier.cs` (ApplyShadows, SunShadowType) | Shadow quality level to cascades, resolution, hard or soft | `data/Settings/ShadowQualityRules` (plan 313: both heads call it) |
| 8 | `PartVesselRenderer.cs` (GetMaxThrust) | Reads `maxThrust` of the first engine module; reimplements `sim/Craft/DemoEngineModule` | `data/Parts` |
| 9 | `SettingsPaneUI.cs` (cache categories: body, part, facility, loose textures) | How cache files are classified for the statistics table | `data/Cache`; Godot's cache page uses other groups |
| 10 | `DemoFreePlayHost.cs` (SpawnOrbital, AddVesselInOrbit; 100 km, 40 m apart) | The docking-pair fixture's orbit and spacing; Godot `Boot.Vessels.cs` SpawnDockingPair repeats it | `sim/Presentation` (next to `OrbitalSpawnCraft`) |
| 11 | `Tools/DockingTool.cs`, `Tools/VesselsTool.cs`, `Tools/TransferTool.cs` | Button enablement and status texts (unverified how much is already shared) | `sim/Presentation` tool models |
| 12 | `FlightGroundCollider.cs` (SimToUnity, UnityToSim) | Axis swap: a convention, not a rule; documented as duplicated on purpose | stays (see `docs/23`) |

Rules 1 to 10 are real duplicates: **10 duplicated rules**. Row 11 needs a closer read; row 12 stays.

## 5. Top 10 gaps (stubs in [`../backlog/`](../backlog/README.md))

1. View-mode cycle (gap 1), S
2. Editor autosave craft (gap 3), S
3. Interval flight autosave (gap 4), S
4. Flight camera focus and zoom keys (gap 5), S
5. Flight readouts: Ap/Pe, TWR, attitude, total delta-v, fuel bar (gap 2), M
6. Editor Clear and CoM/CoT markers (gap 6), S
7. Facility tier from the active game (gap 7), S
8. Start menu delete and overwrite (gap 8), S
9. Settings resolution and shadow levels (gap 10), M (done, plan 313)
10. Sound, both heads (section 3), L (part A done, plan 315; part B in the backlog)
