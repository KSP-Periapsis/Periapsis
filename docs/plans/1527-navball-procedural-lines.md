# Plan 1527: navball lines, marks and numbers drawn by the ball's shader

**Branch:** `1527-navball-procedural-lines`. **Status:** implemented (owner pre-approved 2026-11-07).

## Goal

Owner, 2026-11-07: "Since we are now making the navball ourselves, i think it should look sharper than it does." Plans 1490 and 1512 already render the ball viewport at screen size from a generated 2048 x 1024 map. A map is still a picture of fixed size: lines and digits are magnified near the middle of the visible face and smeared by mipmaps toward the rim.

## Design

- `NavballShader` (Godot spatial shader, unlit): from the ball-local direction it takes longitude `atan2(x, -z)` and latitude (the rule of plan 1490, `NavballTextureGenerator.UvOfDirection`; heading is 180 minus longitude). Sky and ground, the horizon, the pitch ladder (a line every 10 degrees, long and heavy every 30), the heading ticks, the north line, the pole ring and caps are lines with an analytic distance; the edge is one pixel wide from the derivatives of longitude and latitude (taken from the direction's own derivatives, so continuous at the seam and finite at the poles), and no line is thinner than a pixel.
- Numbers and letters: the stroke font becomes a signed distance field (`NavballTextureGenerator.GenerateGlyphField`: 14 cells of 72 x 112 texels, 40 per glyph unit, 8 bits, built on the existing worker thread in `NavballSharpMap`). The shader places each string in its heading cell exactly as the old map did (ribbon digits under the horizon, cardinal letters above, ladder numbers on the 30 lines and the cardinal meridians, every other number on the 60 ring) and cuts the field at its edge; no mipmaps, no fixed-size picture.
- Layout, constants and colours are the generator's (palette from the install's two base colours as in plan 1490). `NavballTextureGenerator.Generate` stays as the reference of the layout (its tests pin the rule, the heading layout and the structure) but the head no longer builds the 2048 x 1024 map: 8 MiB of texture and 60 ms of worker time are gone, replaced by a 110 KiB field.
- Marker symbols (prograde and the rest) are made at 192 px instead of 96 and sampled with anisotropic filtering, so the mip level used is the one nearest the size they have on screen. The bezel, ring and ticks are vector draws (`DrawArc`/`DrawLine`, antialiased) and were already sharp at any scale.
- Per-frame CPU unchanged: only the material on the ball changed; the ball still draws on change (plan 1487).
- The Original texture setting still shows the install's map on the plain material.

## Tests and harness

`NavballGlyphFieldTests` (size, determinism, stroke inside / margin outside / edge value). `-harness navball -site pad` with `PERIAPSIS_NAVBALL_LOOK=1` at 1920 x 1080: six attitudes, the heading and pitch under the reticle equal `NavReference.HeadingPitchRoll` (error 0 degrees in all six); the report's `shader` field says `procedural`.

## Outcome

See the task doc's hand-back and the close-up pair `navball-look-sharp-ui100-level-000.png` (before = origin/main, after = this branch).
