# Plan 2086: Kerbal Engineer's flight readout stack: place, drag and the empty square

**Status:** implemented in worktree `C:/tmp/p2086-wt`, branch `2086-ker-flight-readout-place` (from `origin/experimental-native-modssupport`, `9a225230`). Committed on the branch, not pushed.

## Problem (owner report, mod branch, native host, Kerbal Engineer on, bundled Readouts off)

1. The Kerbal Engineer top readout stack (its flight sections, the Apoapsis / Altitude boxes) is not where the altitude box was, and it cannot be dragged.
2. A plain square with no icon or text sits inside that stack.

## Owner decisions (binding)

- **The top readout stack is draggable on our host side.** The original's readout windows are not draggable either (the mod never calls its drag), so this
  is an owner design choice that improves on the original (owner, 2026-11-27). It is done by the head and the window layer, never by patching the mod.
- The moved place is kept for the session (plan 2078's `RememberedSpots` rule). The default place stays at the top.
- The Flight Engineer `DisplayStack` window (`KerbalEngineer.Flight.DisplayStack`) takes the same rule, as it is in the same mod's flight group.

## Causes

1. **Drag.** `GuiWindowModels.Movable` made a window draggable only when the mod called `GUI.DragWindow` or the window was a Kerbal Engineer
   editor window (`KerEditorPrefix`, plan 2069). The flight windows are neither, so the head never started a drag on their background.
2. **Place.** The flight sections are placed by the window rule of plan 2078 (`WindowSpot`, `FreeSpot`); no head panel pushes them down. In
   the baseline run (`C:/tmp/p2086-runs/base`, pad, `-bundled-disable Readouts`) the Apoapsis section is at (413,0) and the Altitude section at (1004,0),
   both at the top. The owner's "not at the top" could not be reproduced on a fresh session. In the second drag run the stack started at (473,200), not at the
   top: the window's place was not the default. Our host's own memory is per session (`RememberedSpots` is in memory only), so the earlier place
   came from outside this run; this was not traced further (the mod's own saved state was not inspected).
3. **Square.** It is the mod's `Box` at (3,89) 8x20 inside the Apoapsis section, above its DeltaV line. The record: kind `Box`, text empty, texture empty,
   style name empty, no look (`Element.Look` null). The style's background is a 1 x 1 texture with no visible pixels (the stand-in skin's transparent
   background, `GuiStyleLook.Of` returns null). The head then draws its generic framed square (`ExternalGuiLayer.DrawElement`, Box case, a frame in
   `GaugeTrack`). The mod's record carries no icon, text or picture for this box, so there is nothing to draw from the record. What the mod intends for the
   box (a gauge, an indicator, a spacer) is not established here, and was not read from the mod's code (the decompiled source is off-limits to this
   repository and the mod's internals were not inspected).

## Changes

- `sim/World/ExternalGui.cs`: `ExternalGuiOwners.KerFlightPrefix = "KerbalEngineer.Flight."`; `ExternalGuiPaint.DrawsNoFrame` (a spacer box or button draws no frame).
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: the Box and Button cases use `DrawsNoFrame` before drawing the generic frame.
- `tests/Periapsis.Sim.Tests/ExternalGuiPaintTests.cs` (new): 5 tests of the rule.
- `modhost/Runtime/GuiWindowModels.cs`: `Movable` is also true for `KerFlightPrefix` owners (the design choice above).
- `modhost/Tests/GuiPlayerMoveTests.cs`: `A_Kerbal_Engineer_flight_window_is_movable_and_keeps_the_players_place` (movable; a player's move is kept when the mod passes its own top place again).
- `godot/Scripts/Harness/Flight/KerFlightDragCheck.cs` (new), `godot/Scripts/Harness/Harness.cs` (`KerFlightDragScenario = "ker-flight-drag"`), `godot/Scripts/Boot.cs` (the check is built, sampled, reported and counted in the exit code): the scenario shoots the top stack, moves it by a scripted `Move` (60 px right, 200 px down), shoots it again, and holds it on a later pass. The square is reported (`boxBeside`).

## Square: draws nothing (owner decision, 2026-11-27)

The mod uses the empty Box as a spacer: no text, no picture, and a style background that is fully transparent, so the original draws nothing for it.
The head drew its generic framed square for any such box. Now a Box or Button with no text, no picture and no style background draws no frame
(`ExternalGuiPaint.DrawsNoFrame`, used by `ExternalGuiLayer`'s Box and Button cases). A control with text, a picture or a painted background keeps its
drawing; a Box styled as a button keeps its filled bar. Tests: `tests/Periapsis.Sim.Tests/ExternalGuiPaintTests.cs` (5); the KER window PNG
`C:/tmp/p2086-runs/after3/ker-flight-dragged.png` shows no square.

## Evidence (1920x1080, pad, `-mods KerbalEngineer -bundled-disable Readouts`, `--max-fps 30`, fresh `-saves`)

- Baseline `base/harness-pad-idle.png` (`C:/tmp/p2086-runs/base/harness-pad-idle.png`): the Apoapsis section at (413,0), the Altitude section at (1004,0),
  the square at (420,100) in the Apoapsis box.
- `after2/ker-flight-before.png` (`C:/tmp/p2086-runs/after2/ker-flight-before.png`): the Apoapsis section at (473,200) (the remembered place, see cause 2).
- `after2/ker-flight-dragged.png` (`C:/tmp/p2086-runs/after2/ker-flight-dragged.png`): after the scripted move the stack is at (533,400), kept on the later passes
  (`keptAfterPasses`). Scenario report: `failures: []`, `draggable=True` on both top sections.
- The first run (`after/`) started at (413,0), moved to (473,200), and was kept.

## Verification

- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: 549 + 1391 + 6243 passed, 0 failed (three `Passed!` lines).
- Targeted: `modhost/Tests` `GuiPlayerMoveTests|WindowPlacementTests`: 19 passed.
- Warnings: `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Known limits

- The drag scenario sends the head's move input directly (the same `Move` the head's drag sends); it does not synthesise a mouse press on the window.
- The persisted place in the second run is not traced to its source.
- The square's cause is established (an unnamed transparent-background spacer) and its fix is the owner's rule, not a guess at its icon.
