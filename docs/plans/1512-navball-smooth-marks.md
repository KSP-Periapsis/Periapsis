# Plan 1512: a smooth navball, a north line, a calmer 60 ring

**Branch:** `1512-navball-smooth-marks`. **Status:** implemented (owner approved 2026-11-06).

## Goal

1. At a low physics rate (10 Hz) the navball stepped: it read the attitude and marker directions of the latest tick. It now draws between the last two ticks with the same alpha as the 3D view (`RenderBlendAlpha`, plan 1485).
2. The generated map marks north: a line from the horizon to the pole along heading 000 in the north colour (the colour of the N letter), as the original does.
3. The 60 degree pitch ring carries every other number (heading multiples of 60). 30 and 70 stay as they were.

## Design

- `sim/Presentation/NavballSmoother.cs` (pure): keeps the inputs (craft forward and up, the whole `NavReferenceFrame`) of the last two ticks, told apart by the session's `PhysicsTicksTotal`; `Smooth(now, tickCounter, alpha)` returns their great-circle blend. No alpha (rails warp, harness) passes the snapshot through. A target or node that exists at one end only is taken from that end.
- `NavballView` runs the snapshot through its smoother; `Boot.UpdateHud` sets `BlendAlpha` and `TickCounter`. Ball orientation and every marker (prograde, retrograde, radial, normal, target, node) go through it. The heading and other text readouts are numbers and stay on the latest tick.
- `NavballTextureGenerator.DrawNorthMeridian`, and the 60 ring rule in `DrawPitchLadder`.

## Tests and harness

`NavballSmootherTests` (a craft turning at 10 Hz ticks drawn at 60 fps: the heading changes evenly every frame, no flat runs), `NavballNorthLineTests`. `-harness navball -site pad` with `PERIAPSIS_NAVBALL_LOOK=1` pictures: the level-000 shot shows the north line, the pitch shots the 60 ring.
