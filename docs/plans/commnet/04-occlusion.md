# CommNet 04: occlusion by bodies

**Status:** DONE (2026-10-20), plan 428 (with step 03). Every formula is a `[H]`; the record is `docs/38` section 7; the observations needed are items 8 to 12 there.

**Size:** M. **Depends on:** 03. **Ships:** links blocked when a body lies on the line between the two ends, including the horizon of a ground station and a landed vessel.

## Goal

A link exists only if the straight line between its ends is clear of every body (planets and moons, with the atmosphere ignored). A vessel behind the home body loses the station; a vessel on the surface only sees the sky above its horizon; ground stations see over their local horizon.

## What exists to build on

`sim/Bodies` radii and positions at a time (`sim/Orbit`), the body-fixed frames (`docs/23`), step 03's pair test (the place to insert the occlusion test), the landed-vessel state.

## Data to decode

None; body radii are decoded (`docs/15`).

## New shared sim rules

- `Occlusion.Blocked(a, b, bodies, t)`: for each body, the closest approach of the segment a-b to the body's centre is below the body's radius (plus a small margin [VERIFY]). Tests every body in the system (n is about 17), in the frame of the vessel's sphere of influence or in the heliocentric frame with body positions at time t (the segment is short in comparison to body motion, so a single-time test is fine).
- Endpoints on a body: a landed vessel or a station sits at the surface; the test treats its own body as blocking only for directions below the local horizon: a small epsilon above the radius, so the endpoint is not blocked by the body it stands on. A vessel on the surface can see up but not around the limb.
- Local terrain (hills) does **not** block [VERIFY: the original ignores terrain] (a sphere is used).
- Atmosphere does not block or attenuate [VERIFY].
- Optional: a "line of sight" flag in the connection record for the overlay's colour.

## UI

Debug: the blocking body named in the path report ("blocked by the home body").

## Save format

None.

## Verification

Unit: segment-sphere closest-approach table (clear, grazing, passing through, endpoint on the surface, the far side of a body, a moon occluding a vessel from the parent body's station), margin sensitivity. Harness: a probe in a circular orbit around the home body loses the station for the expected fraction of each orbit (computed in closed form as the geometry of the shadow cylinder for a station at the sub-point) and a relay in a higher orbit restores it.

## Risks

The grazing case flickers at the limb: add a small hysteresis in the solver (a link changes state only after it has held for one solve). Landed vessels near the horizon on bodies with relief: ignore.

## Owner observations needed

[VERIFY] Whether terrain ever blocks; the margin; whether atmosphere matters (it does not, as far as is known, but confirm by watching a vessel set behind the limb).
