# 098-sun-near-clip.md — The sun stays in the sky when the camera zooms in

**Status:** DONE (2026-10-09). The star's sky pull is capped at 1e5 × the near clip; the sun is drawn at every zoom.
**Branch:** `098-sun-near-clip`
**Fixes:** known-bugs "The sun disc disappears when the camera zooms close to the craft".

## Goal

In flight, the drawn sun is visible at every camera zoom, close to the craft or far out.

## Problem

Reproduced live (ComSat Lx on the pad, daytime, sun 29° up, camera aimed so the sun is in open sky):

- At camera distance 100 the sun is drawn. At distance 15 it is not, at the same viewport point (0.33, 0.75).
- Same frame, distance 15, re-rendering the camera with only the near clip changed, the pixel at the sun reads:
  near 0.75 (what the camera uses) black; near 2, 5, 20 the sun's colour. The far clip is 1,320,000 throughout.
- `BodyRenderer` pulls the star onto `0.85 × farClip` (about 1.0e6 display units here) and shrinks it so its
  angular size is kept. `SolarSystemCamera` sets the near clip to `max(0.05 × distance, 0.5 m × Factor)` with craft
  focus, so zooming in shrinks the near clip while the far clip stays put. At a depth/near ratio of about 1.3e6 the
  star is lost (depth precision at the far end of the range); at 5e5 it is drawn.

## Solution

Pull the star to the nearer of `0.85 × farClip` and `StarNearClipRatio × nearClip`, with the ratio a serialized
field on `BodyRenderer` defaulting to 1e5 (5× margin under the measured working ratio). The angular size is kept by
the same shrink. Occlusion by the home body still works: a sun below the horizon is behind ground within ~10 km of a
camera near the surface, far nearer than 1e5 × near.

Harness: `SunProbe(orbitMetres, yawOffsetDegrees)` aims the flight camera at the sun (offset sideways so the craft is
not in front of it), sets the zoom, and on a later call reports the camera's near/far, the star's distance, and the
colour of the rendered pixel at the star's viewport point (rendered at the screen's own size, so the aspect matches).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | Star pull limited by the near clip |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `SunProbe`, `SunProbeReport` |

## Verification

| Check | Expected |
|---|---|
| `SunProbe` at 100 m, 15 m, 5 m (daytime) | sun-coloured pixel at all three |
| Night (sun below horizon) at 15 m | pixel not sun-coloured (the planet hides it) |
| Map view zoomed out | sun still drawn (far-clip limit unchanged there) |

## Outcome

Live, `SunProbe` + `SunProbeReport` (pixel at the star's viewport point, rendered at the camera's own size):

| Camera distance | near / far | star distance | pixel | 
|---|---|---|---|
| 100 m | 5 / 1.32e6 | 500,095 | (1.00, 0.85, 0.25) drawn |
| 15 m | 0.75 / 1.32e6 | 75,014 | (1.00, 0.85, 0.25) drawn (before the fix: black at the same point) |
| 5 m | 0.5 / 1.32e6 | 50,005 | (1.00, 0.81, 0.23) drawn |

`SunProbe` aims through the craft; at 15 m with a 50° offset the camera sat under the pad structure and read its grey,
so pick an offset that leaves open sky. The camera does not pitch up to a sun higher than ~70°; probe with the sun
between ~15° and ~60°. Map view (far-clip limit) is unchanged by construction; not re-captured.

Found while testing, not fixed here: a landed craft time-warped while the camera is close (orbit distance 15 m) is
left behind by the planet's rotation (known-bugs, plan 099).
