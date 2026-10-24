# 631: no on-rails warp inside an atmosphere

**Fixes:** owner report 2026-10-24 ("I was able to 10x into the atmosphere on kerbin, should stop at 70k and drop to 1x. Only allowed on non-atmos ones").

## Problem

Plan 602 replaced the space-boundary rule (70 km at the home planet, refused every rails rate below it) with the install's per-body altitude list. The list
says 10x from 30 km at the home planet, so 10x was allowed from 30 to 70 km, inside the atmosphere. The original game refuses on-rails warp inside the atmosphere
whatever the list says, and drops the warp to 1x when the craft enters it.

## Change

- `SpaceBoundary.WarpAllowedAt`: false for any body with an atmosphere (`AtmosphereTopAltitude > 0`) below its top, for every rails rate. Bodies without an atmosphere keep the 602 list.
- `DemoFreePlaySession.ClampWarpRate`: a descent toward the top of an atmosphere cuts the rate to 1x once one step (`AtmosphereWarpLookaheadSeconds`, 0.25 s of wall time at the requested rate) could carry the craft below the line, so the warp stops at the boundary and does not overshoot into the air. Inside the air a refused rails request gives 1x. Physics warp (up to 4x) is untouched.
- The warp bar shows the refusal as before (`FlightInput.RequestWarp` / the held-rate clamp).
- Harness: `-harness warp -site orbit -warp-descent 1` places the craft at 75 km falling at 300 m/s, asks for 10x and records the altitude at which the warp fell to 1x and the lowest altitude.

## Outcome

Tests `WarpAtmosphere631Tests`: 10x refused at 50 km at the home planet; 4x allowed there; 10x allowed at 5 km over the airless moon; a 10x descent from 75 km ends at 1x with the lowest altitude 69.5 km or more. `WarpLimits602Tests` now expects 10x refused at 35 km at the home planet. Harness (`-harness warp -site orbit -warp-descent 1`, 75 km, falling 300 m/s, 10x asked): warp seen 10x, fell to 1x at 70,920 m (lookahead margin about 900 m above the 70,000 m top), lowest altitude 70,920 m; a rails request in the air then gives 1x, the 4x physics rate 4x. Pass.
