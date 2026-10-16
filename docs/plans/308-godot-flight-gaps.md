# 308 - Godot flight gaps: view mode, camera keys, readouts

**Status:** DONE (2026-10-16). Godot measured by the harness; Unity C# compiled offline (C# 9, plugins built from this worktree), not run in the Editor.

**Fixes:** audit gaps 1, 2 and 5 of [`godot/parity-audit.md`](godot/parity-audit.md) (plan 307); the stubs `godot-view-mode-cycle`, `godot-flight-camera-keys` and `godot-flight-readouts` are removed from the backlog and their text is here.

Note: plan 305's squash had dropped the plan 307 audit files from `main`; they were restored there (81650272) and this plan only removes the three stubs it finishes.

## Goal

The Godot flight view cycles the view mode with V, has the flight camera focus and zoom keys, and shows the readouts the Unity HUD has (apoapsis and periapsis, thrust-to-weight, attitude, total delta-v, the fuel bar). The rules sit in `sim/Presentation` and both heads call them.

## What was there

`DemoFreePlaySession.CycleViewMode` and the focus slot rules (`MapCameraRules.CurrentFocusSlot`, `NextFocusSlot`, `ResolveFocusSlot`) were already shared. What each head kept for itself: the key reading, the glue that maps a focus to a slot and back (copied in Unity's `SolarSystemCamera` and Godot's `MapView`), the keyboard zoom rate (Unity only), the double-click tolerances (Unity inspector fields and Godot theme constants), and the readout texts (Unity inline). The Godot stage stack already drew the fuel bar on the row `StageStack.FuelBarRowIndex` picks; the audit row was partly wrong there.

## Decisions

1. **Shared rules** (`sim/Presentation`, tested by hand values in `FlightGaps308Tests`):
   - `MapCameraRules.CycleFocus(CameraFocus, direction, bodyIds, craftCount)`: bodies in world order, then craft, then none, wrapping; an unknown body counts as none. Unity `CycleFocusAll` and Godot `MapView.CycleFocus` call it.
   - `MapCameraRules.KeyboardZoomMultiplier` (`KeyboardZoomSpeed` 2.5 per second; full rate on a craft, `min(display / 5, 1)` on a body); `FocusClickPixels` 40, `DoubleClickSeconds` 0.35, `DoubleClickPixels` 12; `NearestFocusCandidate` (screen-space nearest within the tolerance). Unity's keyboard zoom calls the multiplier; its scene field `keyboardZoomSpeed` still scales it.
   - `HudText`: `ApoapsisValue`, `PeriapsisValue`, `ApsisLine`, `TwrValue`, `TwrLine`, `AngleValue`, `AttitudeLine`, `TotalDeltaVValue`, `TotalDeltaVLine`. Unity's Ap/Pe, TWR, attitude and total delta-v labels call the line forms (same text as before, now the invariant culture; a total over 10,000 m/s reads "12.3 km/s" like the stage rows).
2. **Godot view mode.** `FlightInput` reads `camera.cycle_view_mode` (Shift reverses) and calls `Session.CycleViewMode`; the navball reads the snapshot's effective mode, so its caption, speed and chip follow. Like Unity, V does nothing while the map is shown.
3. **Godot camera focus.** `FlightInput.Focus` (`FocusIndex` for a craft, `FocusBodyId` for a body, both -1 for none; the controls stay off unless the focus is the controlled craft, plan 286's rule). Tab and Shift+Tab walk the shared cycle, Backspace clears, PageUp and PageDown zoom. `Boot.Focus.cs` points the orbit camera at the focused craft, the focused body or, with none, the last body focused (Unity's rule), and sets the distance and limits from `MapCameraRules`: a body at its canonical framing (`CloseUpFactor.MapOrbitMetres`) and never inside 1.2 radii, a craft back at the distance it was left at, 3 m to 30 km on a craft (the craft minimum stays the Godot 3 m, Unity's is 5), `Far` and `Near` following the distance away from a craft. A double click (the shared time and distance) focuses the craft or body nearest the cursor on screen. The map keeps its own Tab.
4. **Godot readouts.** A data panel under the altitude readout in the kit style (`UiKit.Panel`, `UiKit.Row`; no new theme colours): APOAPSIS, PERIAPSIS, THRUST / WEIGHT, ATTITUDE, DELTA-V (VAC), values from `HudText`. The heat line moves under it. The fuel bar is the stage stack's own; the harness now holds it to the snapshot.

## Not done / differences from Unity

- The camera's body view is an orbit about the body's centre at the shared distance; Unity's body view uses its display scale. The picture of the home body at 720 km (1.2 radii) and a moon at 625 km is in the harness shots.
- A double click picks by screen position only, with no occlusion test, as Unity does.
- The Godot craft zoom minimum is 3 m (Unity 5 m); not changed here. A real but minor difference, recorded in `known-bugs.md`.
- Unity was not run: the Editor was not opened. The changed Unity files compile at C# 9 against plugins built from this worktree.

## Outcome (2026-10-16)

Harness `input` (new second half; Kerbal X on the pad, in the player's own loop, every key a synthetic event looked up in the bindings), `navball` (pad and orbit), `map`, `launch`: exit 0 each, `input` 36.8 s, no failures.

| Check | Result |
|---|---|
| View mode | V: Auto to Surface (caption "SURFACE VELOCITY", 0.0 m/s); V again: Orbit ("ORBITAL VELOCITY", 175 m/s, the pad's rotation); Shift+V twice back to Surface then Auto. The navball caption, speed text and chip equal `HudText` over the snapshot each time; V and Tab change nothing while the map is shown |
| Tab / Shift+Tab / Backspace | From the craft: none (last body is the home body, target 600,077 m away = the sim's distance within 1e-3, camera 720,000 m = 1.2 radii); body 1 at 654,000,000 m (framing rule); body 2 at 625,000 m; Shift+Tab back to body 1, to none, to the craft (30 m, the distance it was left at); Backspace from a craft and from a body gives none. Camera to target equals the distance in every row |
| Zoom keys | PageDown ratio 4.22 against the product of the shared multiplier 4.57 (8 %, limit 10 %); PageUp 0.252 against 0.232 (8 %); held long: 30,000 m out and 3 m in on a craft, 720,000 m (1.2 radii) on none |
| Double click | On the craft's screen position (800, 176): the craft; on the screen centre (the home body): that body (1,500,000 m, the framing rule); one click alone, and two clicks 113 px apart: nothing; back on the craft: the craft |
| Readouts on the pad | Apoapsis "—", periapsis "0 m", TWR "0.00", attitude "h 0° p 90° r 0°", total delta-v "5818 m/s" equal the `HudText` texts over the snapshot (5817.5); the panel lies inside the 1600 x 900 view; the fuel bar is on stage 7's card only, fraction 1 (snapshot 1), each card's delta-v the row's |
| Readouts after staging at full throttle | TWR "1.92" (snapshot 1.920), apoapsis "105 m", periapsis "-598.4 km", total "5779 m/s"; fuel bar on stage 7, 0.869 (snapshot 0.8689; the bar keeps three decimals) |
| `navball` orbit | Apoapsis "100.0 km", periapsis "100.0 km" at both holds, equal to the snapshot's 100,000.0 m; pad: same rows equal |

Shots looked at: `input-readouts.png`, `input-readouts-staged.png`, `input-focus-none.png`, `input-focus-body1.png`, `input-zoom-out-30km.png`, `harness-navball.png` (orbit). Targeted tests: `FlightGaps308Tests` and `HudTextTests`, 21 passed. Full-suite counts are in the final report.
