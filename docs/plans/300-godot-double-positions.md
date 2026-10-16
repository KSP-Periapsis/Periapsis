# 300-godot-double-positions.md — Double-precision positions in the Godot head: spike, measurement, decision

**Status:** DONE (2026-10-16).

## Goal

The Godot head runs on a double-precision engine build (plan 258) but consumed the camera-local float32 snapshot. Measure the jitter that costs, with
a float64 path end to end and with no floating origin in the scene, and say with numbers whether the rebasing can go.

## Problem

`SimPresentationAdapter.Capture` hands out `float(world - origin)` with the origin at the controlled vessel. The vessel and its parts are exact (the
vessel's camera-local position is 0 and the parts are float64 body-frame poses), but every body is `float(centre - vessel)`: 600 km below a craft on
the pad (float32 step 0.0625 m) and 1.2e6 m from a craft in a 600 km orbit (step 0.125 m). The body node, and with it the terrain, the pad and the
space centre, is rounded to that grid every frame, and because the body spins under the craft the rounding changes every frame.

## Solution

- **Contract: a double variant as additive fields, not a second type.** `RenderBodySnapshot` and `RenderVesselSnapshot` gain
  `CameraLocalPositionExact` (`Vec3`, `world - origin` before the cast to float32). A snapshot built without it widens the float (fixtures keep working).
  `SimPresentationAdapter.Capture` fills it (the subtraction was already done). Unity reads the float field exactly as before; no Unity file changed.
  A second adapter was rejected: both would walk the same world and the same origin rule, and a head reading two sources could disagree.
- **Godot:** `GodotFrames.ExactPositions` chooses the field, `GodotFrames.SceneOrigin` (default zero) says where the camera-local origin sits in the world.
  Every consumer that placed a body or a vessel from the snapshot goes through `GodotFrames.Position(RenderBodySnapshot / RenderVesselSnapshot)`
  (`BodyNodes`, `VesselNodes`, `FlagNodes`, `PadGround`, the focus target).
- **Flag `-precision`:** `double` (new default), `float` (the camera-local float32 behaviour of before), `float-abs` and `double-abs` (the home body held at
  the scene origin, the craft at its true place, 6.0e5 m on the pad and 1.2e6 m in orbit: no floating origin in the scene; an experiment kept for the
  next person who asks).
- **Harness `precision`** (`Scripts/PrecisionCheck.cs`): unlit markers on a part-mesh vertex (child of the craft) and on a body-fixed ground point;
  per frame the metre error against a float64 ideal, the same error through the camera in CPU pixels, and the centroid of each marker in the rendered
  image against the projection of the frame before (GPU pixels); the pose time and a conversion micro-benchmark. 240 frames after 2 s.
  `-precision-readback 0` skips the image read-back for the cost runs (600 frames).

## Verification

Kerbal X, 1600x900, one machine, Godot 4.7.2 double build. Pad = `-site pad` (ground point 8 m to the right of the craft's root on screen, camera about
40 m out); orbit = `-site orbit`, 600 km (ground point = surface point under the craft). "Part vertex" and "ground point" are the markers above.

**Jitter, metres and pixels (240 frames each):**

| site | mode | vessel root vs ideal, max m | ground point vs ideal, rms / max m | ground-to-vertex vector error, CPU px rms / max | rendered ground minus vertex, GPU px sd / max dev |
|---|---|---|---|---|---|
| pad | float | 0 | 0.0128 / 0.0208 | 0.244 / 0.526 | 0.249 / 0.608 |
| pad | double | 0 | 0 / 0 | 0 / 0 | 0.021 / 0.050 |
| pad | float-abs | 0.0208 | 0 / 0 | 0.244 / 0.526 | 0.249 / 0.608 |
| pad | double-abs | 0 | 0 / 0 | 0 / 0 | 0.021 / 0.050 |
| orbit | float | 0 | 0.0369 / 0.0623 | 1e-5 / 2e-5 | n/a (the ground is a point 600 km away) |
| orbit | double | 0 | 0 / 0 | 0 / 0 | n/a |
| orbit | float-abs | 0.0623 | 0 / 0 | 1e-5 / 2e-5 | n/a |
| orbit | double-abs | 0 | 0 / 0 | 0 / 0 | n/a |

- The GPU column of the double rows (0.021 px sd) is the measurement's own floor: the part-vertex marker, which does not move against the camera in any
  mode, reads 0.019 px sd (pad) and 0.031 px sd (orbit) in all four modes, to five digits.
- **The engine draws large coordinates exactly.** With the craft 6.0e5 m (pad) or 1.2e6 m (orbit) from the scene origin the rendered image is
  pixel-identical to the one with the craft at the origin: 0 of 1,440,000 pixels differ by more than 8 levels between `float` and `float-abs` (pad and
  orbit) and between `double` and `double-abs` (orbit; on the pad `double` and `double-abs` are the same picture to the pixel as well, both differ from
  `float` in the same 17,111 pixels). The sky, the terrain, the atmosphere shells and the stars are in those pictures.
- `float` vs `double` on the pad differ in 17,111 pixels (1.19 %) by more than 8 levels: the edges that moved by the 1 cm rounding. In orbit the four
  pictures are identical.
- Orbit: the float32 rounding is 3.7 cm rms (6.2 cm max) of the body centre but the body is 6e5 m away, so it is 1e-5 px. No visible jitter in orbit in
  either path; the part vertex is exact in both because the craft is the origin.

**Cost (600 frames, no read-back, three runs per cell, interleaved; median of the runs' medians, the three values in brackets):**

| site | mode | pose ms (`PoseNodes`, whole) | frame mean ms | GPU render mean ms |
|---|---|---|---|---|
| pad | float | 10.8 (11.7, 10.8, 8.7) | 19.4 (22.9, 19.4, 16.3) | 6.9 (7.7, 6.9, 6.8) |
| pad | double | 9.9 (12.5, 9.9, 9.3) | 18.8 (23.5, 18.8, 17.0) | 6.8 (7.9, 6.4, 6.8) |
| pad | double-abs | 11.6 (11.6, 14.3, 9.2) | 20.6 (20.6, 23.9, 17.5) | 6.6 (6.6, 6.5, 6.6) |
| orbit | float | 7.3 (8.0, 6.5, 7.3) | 18.6 (20.5, 17.6, 18.6) | 1.7 (1.7, 1.9, 1.7) |
| orbit | double | 8.6 (14.0, 6.6, 8.6) | 19.8 (29.0, 17.2, 19.8) | 1.7 (1.7, 1.8, 1.6) |
| orbit | double-abs | 6.8 (8.1, 6.7, 6.8) | 17.4 (20.8, 16.9, 17.4) | 1.9 (1.9, 1.9, 1.8) |

The `float-abs` rows were measured too and match `float` (not shown). Run-to-run spread inside one cell (8.7 to 14.3 ms) is larger than any difference
between cells: the mode does not show in the frame cost. The conversion itself, a micro-benchmark of 4 million calls (Debug build): 40 ns per float32
position conversion, 56 ns per float64 one including the scene-origin add; a frame converts a few dozen. The adapter's extra work is none (the double
subtraction was already done) plus three doubles per body and vessel.

## Decision

- **Double positions from the snapshot: on, default.** Measured gain: the ground jitters 1.3 cm rms (2.1 cm max) against the craft on the pad, 0.24 px rms
  (0.53 px max) at 40 m, which is about 2 px at a 5 m close-up; it is 0 with the float64 field. Measured cost: none visible. No change for Unity.
  `-precision float` is the way back.
- **Floating-origin rebasing: it can go in the Godot head, but there is nothing to gain by removing it.** The engine renders an unrebased scene
  pixel-identically (above), so a head that wants absolute positions (a map-style world, physics bodies, a second camera far from the craft) can have them.
  The jitter is not the rebasing but the float32 cast at the snapshot, and the camera-local float64 path fixes that without touching the scene. The `-abs`
  modes stay as an experiment (not the default; tested only by the `precision` scenario and the pictures above).

## Risk / Trade-offs

- Consumers that still read the float field (hub placement in `Boot.Hub.cs`, the harness gravity probe, the other-vessel range test) work on differences or
  distances and are unaffected; a new consumer that places something must use `GodotFrames.Position(snapshot)`.
- The `-abs` modes assume the craft is the focus: `Boot.PoseNodes` follows `Position(Vessels[0])`; code that hard-codes `Vector3.Zero` for the craft (the
  part-state and animation close-up shots) would be off under `-abs`.
- Orbit pixel jitter was measured on the craft's own vertex only; another vessel or a moon near the camera in orbit (float32 error at their camera-local
  distance) was not measured. Rounding there is a few millimetres at most for anything within 10 km (float32 step 1 mm at 8 km).

## Future Enhancements

If a Godot physics body or a second camera is ever added far from the craft, start from `-precision double-abs`.

## Outcome

Numbers above. `dotnet test Periapsis.sln` once at the end: Data 1000 passed, Sim 2795 passed (2 new: exact positions equal the float64 difference and the
float is its rounding; a snapshot built without the field widens the float). Harness regression, default `double` against `-precision float`: `launch`
altitude 3895.4963 m and vertical 264.8435 m/s at 30 s in both (plan 296 read the same), `pad-idle` 13.7079 m in both; `terrain`, `site`, `map`, `ascent`
exit 0. `atmosphere` exits 1 in both modes ("the sky at the ground is dark: zenith brightness 0.192"), so it is not this plan's; not looked into. Not run:
Unity (no Unity file changed; the added fields are additive; the sim project compiled for netstandard2.1 in the test run), `mirror-parity`, a resolution
other than 1600x900, other craft, a flight at low altitude (the pad stands in for it), the release/export build.
