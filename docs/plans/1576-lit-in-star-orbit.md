# Plan 1576: a craft that has the star as its dominant body is lit

**Branch:** `1576-lit-in-star-orbit`. Task doc: `1576-lit-in-star-orbit-task.md`. Owner report 2026-11-08: on an interplanetary transfer (the dominant body is the star, between the home planet and the innermost planet) the sun is in the sky but the craft has no lighting at all.

## Problem (measured)

- **The sun light's level was the horizon rule applied to the star.** `AtmosphereNodes.Update` set `SunLevel = AtmosphereRules.SunVisibility(up, towardsSun, focusRadius, distance)` with the focus body the craft's dominant body. Around the star, "up" (away from the body's centre) points away from the sun, so the elevation is -90 degrees; the horizon dip at the transfer's distance (acos of 2.6e8 m over 4e9 m, 87 degrees) does not make up for it, and the rule gave 0 (a unit test reproduces it: 4e9 m from the star's centre, `SunVisibility` = 0.0). The light's energy was 0 and the ambient fell to its night share: a dark craft under a visible sun disc (the disc is drawn from the star's own position and has no such term).
- **Not the cause:** the light's direction (`CameraLocalSunDirection` is the root body's direction, whatever the dominant body), the shadow distance (not tied to a body), the eclipse test (`SunExposure` and `ElectricalSystem.FindOccluderAt` skip the star), solar panels (the harness run below: share 1, no occluder, distance scale 10.2, generation 3 EC/s).

## Change

- `AtmosphereRules.SunLightLevel(focusIsStar, up, towardsSun, radius, distance)`: 1 when the dominant body is the star, the horizon rule for any other body. `AtmosphereNodes` calls it (the other planets' shadows, `BodyShadowShare`, still multiply, so a real eclipse still darkens).
- Harness: the report has `sunLight` (dominant body id, the light's level, the ambient energy, the panels' shadow flag, occluder, sun share, distance scale and generation).

## Tests

`AtmosphereRules283Tests`: `SunLightLevel_AroundTheStar_IsFullWhereAPlanetReadsDark` (the old rule's 0, the new 1, a planet unchanged), `BodyShadow_AroundTheStar_...` (the star is no occluder of its own light, a planet behind still eclipses).

## Outcome

`-harness pad-idle -site orbit -orbit-body 1 -orbit-alt 4e9` (Kerbal X, 4 000 Mm over the star): `sunLight` lightLevel 1, ambient 1, dominant body 1, ecInShadow false, ecSunShare 1, ecDistanceScale 10.18, generation 3/s; the picture shows the craft lit. Not verified: a play session on the owner's save.
