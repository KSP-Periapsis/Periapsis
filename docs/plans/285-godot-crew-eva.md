# 285-godot-crew-eva.md — Crew figures and EVA in the Godot head (Godot step 9, part A)

**Status:** DONE (2026-10-16)

## Goal

In the Godot head a crewed craft can send a person outside and control them: go on EVA from a hatch, walk and turn on the ground, fly
with the jetpack in space, use the EVA parachute, climb ladders, board again, plant a flag, and switch control between the person and
the craft — as in the Unity head, with the crew figure drawn (`Crew/CrewFigures.cs`, `EvaChuteCanopy.cs`). Part B (plan 286 stub):
docking, vessel switching, debris/other vessels, the flight report, force-vector overlay.

## Problem

- Unity: `DemoFreePlayHost.HandleCrewInput` (keys and the person's own controls: ground W/S walk, A/D turn; free flight W/S, A/D, Shift/Ctrl,
  Q/E, I/K, J/L), `RetargetCameraOnSwitch`, `SwitchControlFromTool`, `EvaCameraMetres`/`CraftCameraMetres`, `Crew/CrewFigures.cs`,
  `EvaChuteCanopy.cs`, `Tools/CrewTool.cs`. Plan 258's seam audit and plan 260 left `HandleCrewInput` in Unity for this step.
- The sim already owns EVA (`DemoFreePlaySession.Eva/EvaChute/Ladder/Crew` partials). Rules still in Unity: the EVA key-to-control mapping
  per mode, camera distance and retarget rules on control switch, flag planting trigger, boarding range checks if any.

## Approach

- Move the EVA input mapping and the camera-switch rules into `sim/Presentation` (as plan 259 did for craft flight input), with
  hand-value tests; Unity calls them.
- Godot: crew figure model (the install's EVA part models, as Unity loads them), posed from the sim's EVA state; EVA chute canopy (plan 265
  `ChuteCanopyPose`); input via the shared rules and the shared bindings; camera switch; Crew tool on the rail enabled (go EVA / board).
- Harness `eva`: Kerbal X on the pad → EVA from the pod (person count, position near the hatch), walk 5 m forward (displacement direction
  = facing within 10°), climb the ladder (height increases), board (crew count restored); in orbit: jetpack translate moves the person the
  pressed way (body-frame sign, as plan 278's turn checks); flag planted on the ground. Unity parity on the same steps via MCP (temp saves root).

**Process (owner rule):** targeted tests while working; full `dotnet test` and regression (`launch`, `turns`, `input`, `hub`) once at the end.

## Outcome (2026-10-16)

- **Shared rules (sim/Presentation):** `CrewInputRules` (crew keys, the person's controls per mode), `CameraSwitchRules` (6 m for a person, 25 m back to a craft), `CrewFigureRules` (the project-authored person and flag), `CrewPanelModel` (the crew tool's content). Unity's `HandleCrewInput`, `RetargetCameraOnSwitch` and `CrewFigures` now call them. `CrewInputRulesTests`: 10 hand-value tests.
- **Godot:** crew figure and flag drawn from the shared pieces (`CrewFigureNodes`, `FlagNodes`), crew keys through `FlightInput`, camera distance on a switch, Crew tool on the rail (`CrewPanel`), harness `eva` (`EvaCheck`; scripts `ground`, `hatch`, `orbit`).
- **Deviations from the plan text:** (1) the install's EVA models are not used: the Unity head draws project-authored primitives (plan 071 section 16), and so does this head; the chute canopy in Unity is also project-authored (`EvaChuteCanopy`), not `ChuteCanopyPose`, and is **not yet drawn in Godot**. (2) Kerbal X's pod on the pad is a lethal fall, so the ground steps (walk, flag, ladder, board) run with the Crater Crawler on the pad (`-eva-script ground`); Kerbal X on the pad (`hatch`) covers going out and boarding through the crew panel buttons. (3) The craft left behind is not drawn after control moves to the person (other vessels are plan 286); flags are drawn.
- **Unity behaviour change (one):** on the frame a person goes out, the craft's flight controls are no longer applied to them (the shared `CrewInputRules` treats that frame as already the person's); Unity previously let that frame through.
- **Not run:** Unity parity (the MCP bridge was not connected).
