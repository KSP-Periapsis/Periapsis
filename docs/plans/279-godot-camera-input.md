# 279-godot-camera-input.md — Cameras and flight input fixes in the Godot head

**Reported by the owner, 2026-10-16, testing the Godot head by hand:**

1. Right-click-drag does not move the camera in the hub, nor in flight.
2. The hub camera should start pointing at the flag (the flag pole by the admin/VAB area) **from the south-west**.
3. Flight camera on the runway starts **in front of** the vehicle; it should start **behind** it (as on the pad, looking along the nose).
4. **T** does not toggle SAS (stability assist).
5. There is **no indicator** for RCS on/off.
6. **Esc** in flight opens settings; it should open the **pause screen** (pause menu: resume, settings, space centre, quit — as Unity's), and pause the sim.

## Approach

- Read how Unity does each (`SolarSystemCamera` hub origin and orbit drag, `OrbitCamera` drag button, the pad/runway launch framing
  `PadLaunchOrbitMetres`/initial yaw, `InputBindings` for T/R, Unity's pause menu and Esc handling, the RCS/SAS indicators in `FlightHud`)
  and move any rule (initial camera yaw from the craft heading, hub view pose from the site frame and the flag position) into
  `sim/Presentation` or `data/Scene` so both heads share it.
- Input: find why right-drag and T are dead in Godot (likely the plan-273 binding layer or a UI `MouseFilter` stopping events, or T bound
  to another action). Keys come from the shared bindings (`InputActionCatalog`); fix the binding/dispatch, not with a hard-coded key.
- Pause: a kit pause menu; the sim pauses (warp 0 / session paused) while it is open; smoke and effects honour pause (plan 277 rules).
- Indicators: SAS and RCS state on the HUD (kit style), driven by the session state.

## Done when (harness, synthetic input through the real input path, temp roots only)

- `camera`: right-drag by N px changes the orbit yaw/pitch by the expected amount in hub and flight; runway spawn: camera is behind the
  craft (angle between camera→craft and the craft's nose < 30°); hub: camera position is south-west of the flag (bearing 200–250° from
  the flag to the camera) and the flag is at the screen centre ± 5 %.
- `input`: T toggles stability assist (session state flips twice); R toggles RCS and the indicator follows; Esc opens the pause menu,
  sim UT stops advancing, Esc again resumes.
- Screenshots viewed; regression scenarios pass (`launch`, `hub`, `navball`, `ascent`, `settings`, `map`, `manoeuvre`).

## Outcome (2026-10-16)

Causes and fixes, per reported symptom. Numbers are from `-harness camera` / `-harness input` (temp saves and settings roots, 1600x900).

1. **Right-drag dead.** `OrbitCamera` read the **left** button only (`ButtonIndex == Left`); Unity orbits on the right. Now either button drags, through the shared
   `CameraFramingRules.YawAfterDrag/PitchAfterDrag` (0.005 rad/px). `PartPicker` opened a part window on the right *press*, so it is now a click only when short and still
   (as the left one), else a drag. Measured with a synthetic right press, 100 px across, 40 px down, release: yaw -28.648 degrees (expected -28.648), pitch +11.459 (expected
   11.459), motion after the release 0, in the hub, on the pad and on the runway.
2. **Hub view.** The hub opened at a fixed world-axis yaw (300) about the pad. Now the camera orbits the flag pole (`SpaceCentreNodes.FacilityCentre("FlagPole")`) at the shared
   `CameraFramingRules.HubFlagBearingDegrees` = 225 (south-west), 676 m, 30 degrees. Measured: bearing from the flag 225.0, distance 676.0 m, flag at the screen centre
   (800, 450), off-centre 0.0 %. The pole is a small base on the plaza; in `camera-hub.png` it sits about 2 % below the centre.
3. **Runway camera in front.** `LaunchFromHub` set distance and pitch but left the yaw the hub had, in world axes, so the side depended on where the hub orbit was left. Now a
   launch (and a fresh boot) sets a pending bearing taken at the first calibrated frame from `CameraFramingRules.InitialFlightBearingDegrees(heading, pitch)`: the nose
   heading plus 180, or 270 for a craft on its tail. Measured: runway HUD heading 89.98, camera bearing from the craft 270.04, angle between camera-to-craft and the nose
   (control frame +Z) 14.4 degrees (the camera is 14 degrees above the horizon, so the nose is horizontal and the angle is the pitch); pad: 270.07.
4. **T.** Not dead at the state level: `FlightInput` reads the catalogued `flight.toggle_stability_assist` (T) and the synthetic key event flips
   `StabilityAssistEnabled` true to false to true. What the player saw was no change on screen: the SAS hold button stays lit as the selected mode while assist is off
   (`HudText.HoldButton`, shared with Unity, where the "[x] assist" text carries the state). Fix: the status panel now has a **SAS** row. Not reproduced as a failing
   state before the fix, so the key path is unchanged; the indicator is the fix.
5. **No RCS indicator.** Added the **RCS** row beside SAS (`FlightReadouts`, text from `HudText.ToggleStateText`, ON lit, OFF dim). R flips `RcsEnabled` and the row follows.
6. **Esc opened the settings.** `Boot._UnhandledInput` called `OpenSettings` in any state. Now Escape in flight opens `Ui/PauseMenu` (Resume, Settings, Space Centre, Quit),
   Escape again closes it; in the hub it still opens the settings. While the menu is shown `Boot._Process` runs `RunPausedFrame`: no `Step`, no key read, effects paused (RCS
   puffs get a zero delta). Measured UT advance: 1.023 s before Escape, 0.000000 s in the 1 s while paused, 1.082 s after resuming. The menu's Settings button opens the
   settings with the flight still paused. Quit saves the game (autosave) and exits; it was not exercised by the harness.

Tests: `dotnet test Periapsis.sln` 965 (Data) and 2689 (Sim) passed, 0 failed; the new `CameraFramingRulesTests` hand-value tests are in the Sim count. `SettingsCheck`'s verify
phase pressed Escape in flight and expected the settings; it now expects the pause menu and presses its Settings button.

Regression scenarios, exit code 0: `launch`, `hub`, `navball -site pad`, `settings` (both phases), `map`, `manoeuvre`, `ascent` (the last three with `-craft "<install>/Ships/VAB/Kerbal X.craft"`).
Not run: `navball -site orbit`, the other scenarios, anything in the Unity head (it keeps its own orbit camera and was not changed).
