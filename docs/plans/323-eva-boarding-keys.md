# 323-eva-boarding-keys.md — EVA collides with the drawn craft; B boards; the original's default keys by physical position

**Status:** DONE (2026-10-16). Godot head; shared rules in `sim/` and `data/`. Unity is frozen (ADR-017): nothing under `unity/` was touched or checked.

## Goal

Owner's reports from testing the Godot head: (1) a person walking on the ground collides with the landed pod a couple of metres from where it is drawn and walks through the pod where it is; (2) B must board on EVA (it is the brake in the craft: the two never apply at once), a "B Board" prompt must show when boarding is possible, and a right click on the pod from outside must offer Board; (3) the default key bindings must be the original game's, read by key **position**, so they work on a Nordic keyboard where `;` is not a single key.

## Causes (measured, not guessed)

### 1. A person collides with a landed craft one frame of ground speed away from where it is drawn

`ResolveHeldPieceCollisions` (a craft held on the ground, `LandedBodyFixed`) took the held craft's position from its rails record (`entry.Vessel.RelativeState`). That record is written by the world's rails step *after* the collision pass, so it is one step old, and a point on the turning home body moves 175 m/s: **3.5 m at 20 ms, 2.9 m at 60 Hz**. The person was blocked 2.1 m from that stale point and walked through the pod that was drawn. `PositionOf` (used by boarding) had the same lag. (Plan 214's ladder code, `TryHostFrame`, already carried a held craft to the primary's time; the collision path did not.) Second, a person had no shape of their own: with no part boxes they fell back to a 1 m bounding sphere against the pod's 1.14 m sphere, so even with the right position they would have stopped 1.2 m short of a hull.

Not the plan-281 frame: the part boxes (`VesselCollisionShape.PartBoxes`) go through `AssemblyToBodyPosition` correctly (the measured box centre and axes are the drawn pod's).

Measured, `EvaVesselCollision323Tests` fixture (the stock pod, home body, person 5 m out on four sides, W held 12 s at 50 Hz), before:

| Direction | End position along the approach (pod centre 0; hull edge 0.625) |
|---|---|
| 0 | 5.63 m (pushed outward from the start, never got closer) |
| 1 | -19.0 m (**walked straight through the pod**) |
| 2 | -1.35 m (through the pod, stopped on the far side at the stale sphere) |
| 3 | -19.0 m (**through**) |

With only the position fixed: all four stopped at 2.14 m (the two spheres), 1.5 m beyond the hull.

### 2. Boarding

`crew.board` had been moved to Semicolon (plan 286) because the key-conflict test treated the brake and boarding as simultaneous. They are not: boarding is read only with a person outside controlled (`CrewInputRules`: outside, the craft controls are blocked), braking only with a craft controlled. Semicolon is not one key on a Nordic keyboard.

### 3. Keys were read by what they type

`Input.IsKeyPressed(Key)` reads the layout key, so `/` (warp reset), `[`, `]`, `;` needed a layout that has them as single keys, and a captured rebinding stored the typed key.

## Fixes

- **sim**: `DemoFreePlaySession.HeldPieceAt` carries a held vessel's body-fixed point and body-fixed attitude to the primary's time; `ResolveHeldPieceCollisions` and `PositionOf` use it. `VesselPartCollision.TrySphereAgainstBoxes`: a person (one `kerbalEVA` part) is a sphere of `EvaMotion.RadiusMetres` (0.35 m) against the other vessel's part boxes, closest point on each oriented box, pushed out through the nearest face from inside; either side of a pair can be the person; no push while a ladder is held (plan 214 holds the person on the hull by design).
- **Boarding (sim)**: `Board()` is `BoardInto`; `BoardPart(vessel, part)`, `WhyCannotBoard()` and `WhyCannotBoardPart` read the same rule (`FindBoardTarget`) without acting. `PartActions`: `ActionBoard` ("Board") is offered on a part of another craft with a free seat while a person is controlled outside, disabled with the reason when out of reach or too fast; `ExecuteAction` runs it for any vessel index. `PartBoxesOf(vessel)` (harness).
- **Keys (data)**: `ControlState` (Craft, Eva, Both) on every `InputActionDefinition` (`ActiveWhile`); `InputActionCatalog.AreSimultaneous` (same context or both in flight/camera/crew, and a controlled state both are read in); `ControlsRules.FindConflict` uses it, so the settings page reports conflicts across the flight scene's contexts and never between the brake and boarding. `crew.board` is **B** again.
- **Keys (Godot)**: `KeyBindings.IsHeld/Matches/Label` read the **physical key** (`Input.IsPhysicalKeyPressed`, `InputEventKey.PhysicalKeycode`); flight input, quick save, map, vessel editor and the settings capture (`KeyMap.NeutralNameOf`) use them. Prompts show the key's cap on the player's own layout (`DisplayServer.KeyboardGetLabelFromPhysical`).
- **Godot UI**: `Hud.BoardPrompt` ("B  Board", centred above the navball, shown while `WhyCannotBoard()` is null); `PartPicker.PickOtherAt/OtherClicked`: a still right (or left) click on a part of another drawn vessel opens its part window, whose Board button boards (the windows close after boarding: the vessel indices move).

## The default bindings and where each comes from

Source "install" is `GameData/Squad/Controls/Qwerty.cfg` of the reference install (the original's default layout; names in brackets). `OriginalDefaultKeys323Tests` reads that file and checks every row marked install. Keys are US-layout positions (`KeyNameCatalog`).

| Action | Default | Source |
|---|---|---|
| flight.pitch_nose_down / up | W / S | install (PITCH_DOWN / PITCH_UP) |
| flight.yaw_negative / positive | A / D | install (YAW_LEFT / YAW_RIGHT) |
| flight.roll_negative / positive | Q / E | install (ROLL_LEFT / ROLL_RIGHT) |
| flight.throttle_up / down | LeftShift / LeftCtrl | install (THROTTLE_UP / THROTTLE_DOWN) |
| flight.throttle_max / cut | Z / X | install (THROTTLE_FULL / THROTTLE_CUTOFF) |
| flight.stage | Space | install (LAUNCH_STAGES) |
| flight.brake | B | install (BRAKES) |
| flight.gear | G | install (LANDING_GEAR) |
| flight.toggle_rcs | R | install (RCS_TOGGLE) |
| flight.toggle_stability_assist | T | install (SAS_TOGGLE) |
| flight.translate_up +/- | I / K | install (the file names them TRANSLATE_DOWN = I, TRANSLATE_UP = K: same letters; the sign of our up axis is the sim's convention, `docs/23`, not changed) |
| flight.translate_right +/- | L / J | install (TRANSLATE_RIGHT / LEFT) |
| flight.translate_forward +/- | H / N | install (TRANSLATE_FWD / BACK) |
| flight.warp_faster / slower / reset | `.` / `,` / `/` (Period, Comma, Slash) | install (TIME_WARP_INCREASE / DECREASE / STOP) |
| flight.quicksave / quickload | F5 / F9 | install (QUICKSAVE / QUICKLOAD) |
| camera.cycle_view_mode | V | install (CAMERA_NEXT) |
| camera.toggle_map | M | install (MAP_VIEW_TOGGLE) |
| camera.cycle_craft_next / previous | `]` / `[` | install (FOCUS_NEXT_VESSEL / FOCUS_PREV_VESSEL) |
| camera.zoom_in / out | **Numpad +** / **Numpad -** (was PageUp / PageDown) | install (ZOOM_IN / ZOOM_OUT = KeypadPlus / KeypadMinus; PageUp/Down are its list-scroll keys) |
| crew.board | **B** (was Semicolon) | install (EVA_Board) |
| crew.grab_ladder | F | install (EVA_Use) |
| crew.eva_chute | **P** (was C) | install (EVA_ChuteDeploy; C is its IVA/camera-mode key) |
| debug.toggle_force_overlay | **F12** (was F10) | install (TOGGLE_FLIGHT_FORCES; F10 is its temperature gauges) |
| ui.toggle_pause | Escape | install (PAUSE) |
| crew.take_control | **Home** (was P) | ours: no counterpart (the original switches vessels with the bracket keys); P is now the parachute, Home is free in flight |
| crew.go_outside | O | ours: the original goes outside from the part menu |
| crew.plant_flag | U | ours: no counterpart (U is the original's EVA/vessel lights key; no lights action exists here) |
| flight.action_group_01 to _10 | **1 to 9, 0** (Digit1 to Digit9, Digit0) | install (CustomActionGroup1 to 10; plan 375) |
| flight.abort | **Backspace** | install (AbortActionGroup; plan 375) |
| camera.cycle_focus | Tab | ours: no counterpart |
| camera.clear_focus / focus_primary_craft | **Delete / End** (were Backspace / 0) | ours: no counterpart; moved by plan 375 because Backspace and 0 are the original's abort and custom group 10 |
| flight.cycle_target / dock_with_target | Y / Enter | ours: no counterpart |
| flight.warp_faster_alt / warp_reset_alt | NumpadPeriod / NumpadDivide | ours, kept from earlier (NumpadPeriod is the original's navball toggle; no such action here) |
| flight.dev_*, debug.*, editor.*, freecam.* | unchanged | not flight/EVA/camera/warp/map; editor W/S/A/D/Q/E, R, X match the original's Editor_* keys |

*(Plan 358 later added the original's EVA ground controls, A/D strafe, Q/E turn, Space jump and R jetpack, as `crew.eva_*` actions; the paragraph below is the state at plan 323.)* Not changed, listed because they differ from the original: its EVA ground controls are A/D strafe and Q/E turn, Space jump, Shift run, R jetpack toggle; here the person's controls are built from the flight axis keys (A/D turn, Shift jump, plan 285). That is behaviour, not a default key, and is its own piece of work.

## Nordic keyboard

Every default is a key position a Nordic ISO keyboard has; nine position names carry a different cap there (Semicolon is Ö, Quote Ä, LeftBracket Å, RightBracket ¨ ^, Backslash ' *, Backquote § ½, Minus + ?, Equals ´ `, Slash - _). The defaults use `,` `.` `/` `[` `]` among them. `No_default_key_is_unreachable_on_a_Nordic_layout` pins the table; the `input` harness sends an event whose physical key is Slash and whose layout key is Minus and the warp resets.

## Evidence

Sim (`EvaVesselCollision323Tests`, install-backed): the person stops at 0.975 m from the pod centre from all four directions at both 50 and 60 Hz (hull edge 0.625 m + 0.35 m radius; error 0.000 to 0.003 m); the part window offers Board, disabled with a reason when 30 m away, and boards when back; hand values for the sphere-box routine. The unit test fails to compile without `TrySphereAgainstBoxes`; the measurements above are the old code's.

Godot harness (`eva -eva-script collide`, pod craft): four walks end at `alongFromCraftCentre` 0.975 (error 0, -0.003) and the nearest drawn vertex minus the radius is 0.001, 0, -0.003, 0 m; the prompt is visible and reads "B  Board"; B boards; B in the craft brakes (1); a pushed right click on the drawn seat opens "Mk1 Command Pod" with an enabled Board button, which boards. `input`: warp by position, brake, go outside then B boards; all earlier checks unchanged (keypad zoom keys).

The Crater Crawler (a rover whose chassis is above 0.7 m) can be walked under; that is the boxes' shape, not a lag.

## Tests

See the task file.
