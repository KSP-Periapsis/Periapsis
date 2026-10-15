# 268-godot-part-windows.md — Part action windows, messages and heat; fly to orbit (Godot step 4, part C)

**Status:** DONE (2026-10-15). Part window model, heat warning and message rules shared; Godot part picking/windows, messages, heat indicator; Kerbal X flown to orbit from player inputs (Pe 73,050 m). Reviewer Unity smoke check: flight scene, HUD and navball active, no errors, launch 3895.4942 m.

## Goal

In the Godot head the player can click a part to open its window (info and actions: activate, decouple, deploy, chute,
thrust limit, engine mode, crew EVA, …), sees flight messages ("Gear: extended", staging and warnings) and the overheat
indicator, and can fly Kerbal X from the pad to a stable orbit with keyboard and screen alone. This closes roadmap step 4.

## Problem

- Unity: `Parts/PartActionWindows.cs` (part picking, window lifecycle, action rows), `Parts/PartPickMarker.cs`,
  `Ui/PartWindowView.cs`, `Ui/UiWindow*.cs` (draggable windows), `FlightMessage.cs`, `HeatIndicator.cs`.
- Actions and info already come from the session (`sim/Presentation/PartActions.cs`: the action list with ids and labels,
  `ExecuteAction`; `PartInfoSnapshot`). Rules that may still sit in Unity: which rows a window shows and in what order, the
  formatting of info values, which actions need confirmation, heat warning thresholds (`HeatIndicator`), message texts and
  durations. These move to `sim/Presentation` if found.
- Step 4's "done when" includes a launch-to-orbit flown from the keyboard and screen alone — not yet shown.

## Solution

- **Shared:** window row model (sections, labels, values, action buttons with their ids, enabled state) built by a
  `PartWindowModel` in `sim/Presentation` from `PartInfoSnapshot` + the action list; heat warning levels; message texts. Unity's
  `PartActionWindows`/`PartWindowView` render the model; behaviour unchanged.
- **Godot:** part picking by ray from the mouse against the vessel's part meshes (the vessel nodes know which part each mesh
  belongs to); highlight on hover; `PartWindow` (kit window: title bar, close, drag, sections, buttons, a slider for thrust
  limit) rendering the model and calling `ExecuteAction`; several windows can be open; windows follow nothing (screen-fixed),
  as Unity. `FlightMessages` toasts (kit); `HeatIndicator` bar near a hot part or in the HUD as Unity does.
- **Fly to orbit:** a Godot harness scenario `ascent` that drives only the same inputs a player has (keys via `FlightInput`'s
  input-state struct, stage presses), a scripted gravity turn, to a stable orbit (periapsis above the atmosphere). This is a
  test of the controls and HUD wiring, not an autopilot feature.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/PartWindowModel.cs`, `HeatWarning.cs`, message text in `HudText.cs` | New/Modify | Shared rules |
| `unity/.../Parts/PartActionWindows.cs`, `Ui/PartWindowView.cs`, `HeatIndicator.cs`, `FlightMessage.cs` | Modify | Render shared model |
| `godot/Scripts/Ui/PartWindow.cs`, `PartPicker.cs`, `FlightMessages.cs`, `HeatIndicatorView.cs`, `UiKit.cs`, `UiTheme.cs` | New/Modify | Views |
| `godot/Scripts/VesselNodes.cs`, `FlightInput.cs`, `Hud.cs`, `Harness.cs` | Modify | Picking; input hook; scenarios |
| `tests/…` | New | Model, thresholds |

## Implementation Order

1. Shared model + tests; Unity repointed; offline compile.
2. Godot picking and window.
3. Messages and heat indicator.
4. `ascent` scenario; docs; roadmap step 4 closed.

## Verification

- **Unit:** window model for a stock engine, chute and decoupler lists the expected rows in order (hand-written from Unity's
  current window); heat warning level at chosen temperature ratios by hand.
- **Godot harness:** `partwindow` — click (synthetic mouse event) on a known part of Kerbal X: the window for that part opens
  (title = part title); click "Activate" on an engine: the engine ignites (session state); thrust-limit slider to 50 %: the
  session's thrust limit for that part is 0.5. `messages` — toggling gear shows "Gear: …" for its duration. `heat` — forced
  temperature shows the indicator at the right level. `ascent` — Kerbal X reaches periapsis > atmosphere height, using only
  input-state + stage events; report the input log length, final apoapsis/periapsis, time. Screenshots viewed.
- **Regression:** `dotnet test`; Unity offline compile; Unity part window rows unchanged (MCP: window text for the same part
  before/after); Godot `launch`, `staging`, `navball` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Picking through UI panels | Medium | Kit panels stop mouse; picking only when the cursor is over the 3D view |
| Ascent script brittle | Medium | Closed-loop on the HUD values (pitch from altitude/apoapsis), not timed blind |
| Window model misses a Unity special case | Medium | Compare window text per part for a set of stock parts |

## Future Enhancements

1. Step 5: map view and manoeuvres (tool rail Manoeuvre button).

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2552 passed (21 new: `PartWindowModelTests` 9, `HeatWarningTests` 9, `FlightMessageTextTests` 3; plan 267 left 2531). Plugins synced; Unity offline compile (C# 9, real Unity DLLs, csproj in temp) 0 errors. Godot build `--no-incremental`: 24 warnings (all in sim/data, the same as before), none in a godot file.

**Shared rules moved.** `sim/Presentation/PartWindowModel` (rows, order, texts, which actions are buttons / the deploy toggle / the thrust slider, `Build(session, info)`), `HeatWarning`, `FlightMessageFeed`, `BodyRoleNames`, message texts in `HudText`. Unity now renders them: `PartActionWindows.BuildModel` maps the shared model onto its delegate-carrying view model, `PartWindowView` text helpers, `HeatIndicator`, `FlightMessage`, `DemoFreePlayHost` (events through the feed, texts from `HudText`) and `TransferTool.GetBodyRoleName` call the shared code. Small deliberate differences: the temperature and engine lines now format with the invariant culture, and the percent rounding is the shared one. Hand-value tests: texts, deploy label, button texts, snapshot-only model order, structure key, and (Kerbal X from the install) the engine window (thrust slider, one Activate button, Temp before Engine), the chute window (Arm, Deploy, Cut disabled "not deployed" and no Parachute line while stowed) and the decoupler window (Stage, Decouple here); heat levels at 0, 0.49, 0.5, 0.79, 0.8, 1.0, 1.3 and the line text.

**Godot.** `PartPicker` (ray vs drawn triangles, hover, UI blocks it), `Ui/PartWindow`, `Ui/PartWindows`, `Ui/FlightMessages`, `Ui/HeatIndicatorView`, kit additions (slider, divider, action button, highlight material), `PartHeatNodes.SetHighlight` (hover glow as the next pass of the heat overlay; a first try with copied meshes was invisible), `FlightInput` now takes a `FlightKeyState` (and has the G gear key), `Hud` owns the windows, messages and heat line. All style values are in `UiTheme`.

**Harness** (outputs in `<scratchpad>/p268` and `.../after`; screenshots viewed).
- Baselines before and after: `launch` altitude 3895.4942 m, vertical 264.8431 m/s, stage 6, 70 parts, UT 11730.7031, identical; frame mean 8.924 ms before, 8.80/8.95/8.88 ms in three reruns after (one run in a batch gave 11.0, not reproduced). `staging`: 361 frames, 0 mismatches, events and final state equal to the baseline. `navball` (pad): pad object identical, pass. Also run after: `heat`, `resources` (587 frames, 0 mismatches), `gimbal`, `warp` (pad): pass.
- `partwindow` (1600x900): 36 steps, all pass. Engine window title `LV-T45 "Swivel" Liquid Fuel Engine`, buttons `[ActivatePart]`; Activate: engine active, thrust 215.0 of 215.0 kN; slider 50 %: session thrust limit 0.5, thrust ratio 0.500; window dragged by (40, 30) moved by (40, 30); pod, decoupler and parachute windows opened by clicks; fifth part: 4 windows before and after; click inside a window over the vessel opened nothing (UI took it, a landing leg was behind); empty-sky click closed the unpinned one (4 to 3); close button 3 to 2. `partwindow-hover.png`, `partwindow-open.png`.
- `messages` (Ariane 5, no legs): "Gear: no landing legs" appeared 0.0167 s after the key, fully opaque 2.00 s, visible 2.50 s, alpha 1 at 1.9 s and 0.5 at 2.25 s, gone at the end. `messages-gear.png`.
- `heat`: indicator hidden at 0, amber at 0.5 and 0.75 ("Heat 75 %  Mk1-3 Command Pod 1050 K", bar 0.75), red at 1.0 ("... 1400 K", bar 1.0); tint rows unchanged. `harness-heat-warning.png`, `harness-heat.png`. The session's own temperatures were not driven (the HUD is fed a forced readout through the same rule).
- `ascent`: periapsis 73,050.4 m over a 70,000 m atmosphere top, apoapsis 113,353.4 m (not circular: the 8 s early burn start overshoots the apoapsis), situation Orbiting, 264.6 s to the cut-off then 2000.6 s coasted at 100x with apoapsis and periapsis unchanged (within 1 km). Input log length 3744 frames on which the key state changed (1957 frames with a key down), 4 stage presses (stage 7 to 3), max warp 100, about 13,120 frames at 5.3 ms. It reads only `FlightHudSnapshot` values and presses Prograde once through the hold button. Finding: stability assist is ON at spawn in this build (the first runs pressed T and turned it off, and the Prograde hold then did nothing); the script presses T only if the HUD shows it off. Positive yaw (D) swings the nose left in the navball frame as the script measured, so a target on the right uses A. `ascent-climb.png`, `ascent-orbit.png`.

**Not done / not checked.** Unity before/after part window text: the Editor answers over MCP but is stopped, no flight scene was driven and no "before" was captured (the moved text is the same expressions, hand-tested; not compared live). The right-click and short-left-click path with the real mouse (the harness pushes synthetic events into the viewport; real OS input was not used). The session's own overheating (only forced readouts). Window refresh while a mouse button is held. Messages other than the gear refusal (impact, overheat, crew) were not triggered; the feed is tested only for "nothing on a fresh session". Another UI scale or accent. Windows only. `StructureKey` exists twice (shared for Godot, Unity's own for its editor window).
