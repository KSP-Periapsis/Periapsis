# 266-godot-ui-kit-navball.md — Godot UI kit, flight readouts and navball (Godot step 4, part A)

**Status:** DONE (2026-10-15). Navball pose and HUD text rules in sim/Presentation; Godot UI kit/theme in the new style, navball and readouts. Unity navball/HUD not read in play mode.

## Goal

The Godot head gets its own UI kit in the owner's new style (roadmap step 4, "Look"), and with it the instruments a pilot
needs most: the navball with its markers and heading, speed/altitude readouts, throttle, stability-assist hold modes and the
situation line. One theme file changes the whole look. Part B (plan 267): staging stack, time-warp bar, resources, tool
rail. Part C (plan 268): part action windows, messages, heat indicator.

## Problem

- The Godot HUD is a plain `Label` (`godot/Scripts/Hud.cs`).
- Unity's look lives in `unity/.../Ui/UiTheme*.cs` + `UiKit.cs` (colours, fonts, spacing, panel builders), its navball in
  `Navball.cs` (1109 lines), `NavballAssets.cs`, `NavballSymbols.cs`, and its HUD in `FlightHud.cs` (1161 lines).
- Rules inside those files that another head would copy: the ball's display rotation from the vessel attitude in the nav
  frame (`RotateBallFromAttitude`: look rotation from forward/up, then a 180° yaw, plus a local correction), marker placement
  (`PlaceMarker`: frame-local direction onto the ball, visibility of target/manoeuvre), and HUD text/selection rules
  (`GetSpeedForMode`, `SpeedTag`, `SituationLine`, `ModeNameForDisplay`, `FormatDuration`). Nav frame maths is already in
  `sim/Presentation/NavReference.cs`.

## Solution

- **Shared rules to `sim/Presentation`.** `NavballPose`: given the `NavReferenceFrame` and vessel attitude, the ball rotation
  and each marker's unit direction in a declared navball display frame (state the frame: +X right, +Y up, +Z toward the
  viewer, right-handed, documented in `docs/23`), plus marker visibility (front hemisphere, defined/undefined). `HudText`: the
  speed-for-mode choice and tag, situation line, mode names, duration and number formatting (thousands separators, units).
  Unity's `Navball` and `FlightHud` call them, converting the display frame to Unity once. Behaviour unchanged.
- **Godot UI kit** under `godot/Scripts/Ui/`: a Godot `Theme` built in code from one `UiTheme` class (palette, fonts, sizes,
  corner radii, outline and glow) per the step-4 "Look" brief, plus a few builders (panel, pill, caption+value readout, icon
  button, bar). Every Godot screen uses the kit; no colours or sizes inline elsewhere. UI scale is one setting. The
  scroll-speed floor rule (`UiTheme.ScrollStep` 300) is carried over for any `ScrollContainer`.
- **Godot navball.** A `SubViewport` with the ball (install navball texture: the 2:1 equirectangular map, unlit — see
  `Navball.SelectBallAlbedo` and `NavballAssets` for which file), markers from the install's navball symbols, the nose
  reticle, inside a circular bezel with ticks and one heading tab (`090°`), flanked by caption+value readouts (surface or
  orbital velocity per mode, vertical speed from plan 259's field). Throttle gauge on the bezel. Mode chip shows the
  speed mode. The AI-generated reference's errors (duplicate heading tab, repeated pitch numbers) are not copied.
- **Godot flight readouts:** altitude (sea level/radar), stability-assist hold buttons (same modes as Unity's
  `BuildStabilityHoldPanel`), situation line. Replaces `Hud.cs`'s label.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/NavballPose.cs`, `HudText.cs` | New | Shared rules |
| `unity/.../Navball.cs`, `FlightHud.cs` | Modify | Call rules |
| `godot/Scripts/Ui/UiTheme.cs`, `UiKit.cs` | New | Kit and theme |
| `godot/Scripts/Ui/NavballView.cs`, `FlightReadouts.cs` | New | Instruments |
| `godot/Scripts/Hud.cs`, `Boot.cs`, `Harness.cs` | Modify | Replace label; scenarios |
| `docs/23-axes-and-handedness.md` | Modify | Navball display frame row |
| `tests/…` | New | Pose and text rules |

## Implementation Order

1. `NavballPose` + tests; Unity repointed; offline compile.
2. `HudText` + tests; Unity repointed.
3. Godot theme and kit.
4. Godot navball, then readouts and hold buttons.
5. Harness, screenshots, docs.

## Verification

- **Unit:** vessel pointing along prograde → prograde marker at ball centre (0,0,1 in the display frame); pointing radial-out
  → radial marker centred and prograde 90° off; heading 090° east level flight → ball shows heading 90 under the reticle
  (hand case from `HeadingPitchRoll`); retrograde marker antipodal to prograde. Text: 1850 → "1,850 m/s"; durations by hand.
- **Godot harness `navball`:** in orbit with the vessel held to prograde, then to normal: the prograde/normal marker's screen
  position is within 2 px of the ball centre; the heading tab's number equals `HeadingPitchRoll` heading rounded; on the pad,
  pitch 90° shows the ball's zenith under the reticle. Screenshot viewed and described.
- **Theme in one place:** change one palette value in `UiTheme` in a harness flag (`-ui-accent`), screenshot shows the
  change on navball, readouts and buttons.
- **Regression:** `dotnet test`; Unity offline compile; Unity navball unchanged (MCP: a marker's local position and the ball
  rotation before/after under a fixed attitude); Godot `launch` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Display-frame handedness slip (mirrored ball) | High | Hand-case unit tests; asymmetric heading check east vs west |
| Style drifting into per-screen code | Medium | Review: no colours/sizes outside `UiTheme` |
| Font licensing | Medium | Use Godot's default font or an OFL font shipped in-repo; nothing from the install |

## Future Enhancements

1. Plan 267: staging stack, time warp, resources, tool rail.
2. Plan 268: part action windows, messages, heat indicator.

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2522 passed (16 new: 8 in `NavballPoseTests`, 8 in `HudTextTests`; the Sim count before this plan was not run, plan 265's Outcome gives 2505, so 1 of the 17 is not traced).
Plugins synced; Unity offline compile (C# 9, real Unity DLLs, csproj in temp) 0 errors. Godot build: 24 warnings with `--no-incremental`, the same as before, none in a godot file.

**What is where.** Shared rules: `sim/Presentation/NavballPose` (orientation rows, display-frame direction, front hemisphere, defined, heading of a direction; display frame in `docs/23`) and `HudText` (speed for mode, tag and caption, situation, mode name,
duration, number formats, the hold-button state rule). Unity: `Navball` (`RotateBallFromAttitude`, `PlaceMarker`) and `FlightHud` (altitude and speed lines, situation, mode name, durations, hold-button states) call them.
Godot: `Scripts/Ui/{UiTheme,UiKit,NavballView,NavballAssets,NavballSymbols,FlightReadouts}.cs`, `Hud` (rewritten, the label is gone), `NavballCheck`, changes to `Boot` and `Harness`.
Decisions: the pose is passed as three rows (frame-local to display, a proper rotation) rather than a quaternion, as the snapshot already carries vectors; `FormatDuration` and the speed and altitude lines now format with the invariant culture (Unity used the
current one: identical on en-US/invariant, a comma-decimal locale would now show a point).

**Unity unchanged?** Not read live: the Editor is not in play mode and `Navball`/`FlightHud` need a flight scene. What was measured instead (Unity MCP, edit mode, UnityEngine maths only): the old `RotateBallFromAttitude` formula against the new
rows-to-`LookRotation` conversion over 200 random attitudes plus 1000 random directions: maximum rotation difference 0 deg, maximum marker position difference 4.8e-7. The rows themselves come from the sim code, which is covered by the unit cases, not
by that script (it re-implements them). Text: the `FlightHud` strings were not compared in the Editor.

**Godot `navball`** (outputs in a temp dir; screenshots viewed). Orbit, Kerbal X, hold prograde: marker offset from the ball centre 0.225 px (0.406 px at UI scale 1.8), settled 1.0 s (it was already on prograde); hold normal: 0.309 px (0.628 px at 1.8),
settled after 32.6 s (33.1 s); the heading tab read `090` then `000` and equalled the rounded `HeadingPitchRoll` heading both times (90 and 0.181 deg), the pose's own heading under the reticle agreed, the opposite marker was hidden. Pad, nose up: radial-out marker at
0.0 px, centre pixels (0.235, 0.651, 0.774) against the colour map's band at the painted zenith pole (0.284, 0.690, 0.804), distance 0.069, against 0.724 to the opposite pole; tab `000` equal to the expected. Screenshots: `pad-default.png`,
`harness-navball.png` (orbit), `navball-ball-Prograde.png` and `navball-ball-Normal.png` in the run's output folder. Seen: sky teal at the zenith on the pad; at heading 090 the painted ribbon reads 45 | 90 | 135 under the reticle, at heading 000
315 | N | 45, with the prograde ring at the right edge and the retrograde cross at the left; the tab, the readouts, the throttle arc and the hold buttons look as the brief describes.

**Defect found on the way, and a question for Unity.** With the pole mapped as the Unity code maps it, the Godot ball's painted heading ribbon read 270 at heading 090 (the ball's azimuth was half a turn out; the markers and the tab were right). The Godot ball mesh now takes a
half turn about its pole (`NavballAssets`), after which the ribbon reads the heading. Unity builds the same ball from the same mesh with zero correction, so the Unity ball may read 270 at heading 090 too (`Navball` records a 180-degree yaw fix of 2026-09-04
that preceded plan 059's east/west flip of the frame): not measured, needs a flight scene in the Editor. Not added to `known-bugs.md` because it is unverified.

**Theme in one place.** `-ui-accent ff8a1c` restyles the navball ring and chip, the panels, the readouts' accent text, the hold buttons and the heading tab; `pad-accent-ff8a1c.png` beside `pad-default.png`. The marker tints, ball colours, gauge track and text
colours are palette entries too but did not change in that pair (they do not use the accent).

**Regression.** Godot `launch` (Kerbal X): simSeconds 30, frames 1800, altitude 3895.4942 m, vertical speed 264.8431 m/s, stage 6, parts 70, gravity angle 0 deg: the same as the baseline. Frame time mean 7.192 -> 8.712 ms, p95 9.762 -> 11.492 ms (the HUD's
extra viewport and panels). Screenshot viewed: navball showing the prograde ring and radial diamond overlaid at the centre during the vertical climb, throttle arc full, tab `274`.

**Not done / not run.** Unity play mode (live ball and marker positions, `FlightHud` text, the hold buttons' look) and a positive check that the Editor recompiled; the mode chip's icon; font beyond Godot's default; the heading ribbon is judged by eye, not numerically;
the hold buttons were not clicked in a harness (their wiring is the one-line setter the Unity panel uses); no `-craft`/`-site` combinations other than Kerbal X pad and orbit; UI scale other than 1 and 1.8 and 2.5 (panels overlap at 1.8 and 2.5 on the default small window).
