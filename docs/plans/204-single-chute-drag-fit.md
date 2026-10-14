# 204-single-chute-drag-fit.md — Fit the Mk16 canopy's in-flight drag to the reference descent

**Status:** DONE (2026-10-12). A per-part `[P]` fit with no mechanism, adopted on the owner's instruction.
**Branch:** `204-single-chute-drag-fit`
**Fixes:** known-bugs "`parachuteSingle` landing speed too high".

## Problem

Mk1 pod + `parachuteSingle` landed at 6.70 m/s. The reconstruction's flight lands at 5.58 m/s at ρ 1.085 (5.26 m/s at
sea level), which needs drag/q ≈ 546 m². Its lone deployed cube gives 336 m², the same as ours
(`OBS-2026-10-12-single-chute-descent-reconstruction`, `OBS-2026-10-12-reference-readings-reconstruction` §3). The
large chute already lands at the shipped game's speed (plan 201), so the factor is per part.

## Change

`DragCubeBlend.DeployedDragScale(partName)`: 1.65 for `parachuteSingle`, 1 for everything else. `ForParachuteState`
scales the `DEPLOYED` cube's face areas by it, so the opening blend ramps into the scaled cube. The flight session
passes the part's name; the EVA canopy is unchanged. `DescentRateTests` uses the scaled cube and is re-pinned to
5.076 m/s (sea level, no occlusion).

## Verification

- `dotnet test Periapsis.sln`: Data 754, Sim 2196 passed.
- Live (`Kerbal 1` split to pod + chute, `ChuteDescentReport(14000, 900, 100)`): **5.22 m/s at 10 m**, 5.24 at 100 m,
  against 5.26 m/s. Opening peak 8.87 g deceleration (was 7.25), recorded in the opening-profile entry.
- `parachuteLarge`: scale 1, so it takes the same path as before (4.86 m/s in plan 201). Not re-flown.

Owner decision (2026-10-14): the chute-opening data on record (plan 203 and 204 traces against the reconstruction and
shipped-game readings) is good enough. The linear deploy blend stays, and the known-bugs entry "Chute full-opening
profile" is closed without further measurement.
