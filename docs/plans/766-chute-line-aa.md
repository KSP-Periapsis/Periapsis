# Plan 766: parachute shroud lines respond to antialiasing

**Owner report (2026-10-30):** the antialiasing setting smooths the scene but not the parachute's shroud lines, which stay jagged.

**Fixes:** the known-bugs entry "Parachute lines are not antialiased" (deleted from `known-bugs.md`).

**Diagnosis (measured):** there are no line primitives. The canopy mesh of a parachute part (`canopy`, one surface, 992 triangles for the Mk16) holds the dome and, in the same surface, 48 shroud lines, each a long quad (24 units) 0.02 to 0.27 units wide: 96 triangles whose area over their longest edge squared is under 0.006 (the dome's are above 0.07). Drawn as triangles they cover no pixel centre at a distance (no antialiasing) and one or two of four samples (MSAA), so they draw as dashes; no antialiasing setting can fix a feature thinner than the sample grid.

**Fix:** `godot/Scripts/ChuteCords.cs`. When a chute's nodes are captured (`ChuteNodes.Capture`), every mesh under the canopy is rebuilt once (cached per source mesh): thin triangles are paired by their shared edge into quads, the quad's end edges (the pairing with the shortest total) give a centre line, and each line becomes a two-triangle ribbon with the end centres, the direction (`NORMAL`), the side (`UV2.x`) and the line's own half width as a model-space vector (`CUSTOM0`). The dome stays a normal surface; the lines get a spatial shader that widens each ribbon in view space to at least 1 pixel (more where the model's own width is wider), one pixel further each side with an alpha ramp, so the edge is a smooth gradient with antialiasing off and under every MSAA level and the upscaler. Cost: one mesh rebuild per distinct canopy mesh, no per-frame work beyond the vertex shader.

**Check:** `-harness chute` (JSON `partState.cordRibbons`, fails when a chute has none; `PERIAPSIS_CHUTE_CORDS=off` draws the model's own quads for a before picture, `PERIAPSIS_CHUTE_SHOT=distance:rise:aimUp` moves the camera) with antialiasing off and 4x, before and after.

**Not done:** the lines are drawn alpha-blended (no depth write, sorted with the other transparent objects); end caps are square.
