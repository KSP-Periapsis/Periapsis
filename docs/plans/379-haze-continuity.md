# 379-haze-continuity: haze that thins smoothly from the ground to orbit, and a thinner haze (Godot head, shared `sim/Presentation`)

**Status:** DONE (2026-10-19). Branch `379-haze-continuity`.

## Goal (owner)

1. During a launch the ground gets foggier and foggier, then suddenly turns clear. The haze (plan 351) is on the terrain and water but not on the far globe (plan 372's `GlobeShader`), so when the globe takes over the haze vanishes. The same aerial-perspective term must be on the globe, with the same inputs, and the haze must thin smoothly with altitude to zero toward space.
2. The haze is a bit thick: about two thirds of the current strength, distant views less milky, one shared constant.

## Diagnosis

- Measured first (`bodylook` climb at the space centre, camera 10 m to 300 km, pitch chosen to look at ground about 40 km away, luminance and saturation of the lower 40 % of each frame): the haze was fully on to 50 km, then the mean luminance fell 0.31 to 0.20 and saturation rose 0.39 to 0.72 between 50 and 70 km. That is the "sudden clear".
- Cause: `AerialPerspectiveRules.SpaceFade` multiplied the **extinction**. Far ground has an optical depth well past 1, so the opacity sat at the 0.7 ceiling while the air thinned, and cleared in the last stretch before the top of the air. The fade has to act on the drawn opacity, not on the extinction.
- The far globe had no haze at all (`GlobeShader` is a separate material). The globe takes over from the terrain at 1.17 radii (about 100 km on the home body), where the fade was already 0, so the owner's hand-over was mostly the fade above; the globe still needs the term for the frames where it is drawn inside the air (terrain not yet built, forced globe, any future shorter terrain distance), and it must agree with the terrain there.

## Change

1. `AerialPerspectiveRules` (shared): new `Strength = 2/3` (the one constant), `Weight(altitude, airDepth) = Strength * SpaceFade`, `Drawn(tau, altitude, airDepth) = Opacity(tau) * Weight`. `SpaceFade` ramp starts at a quarter of the air's depth (was a half) and ends at its top. The extinction is no longer faded. The ceiling for the raw opacity stays 0.7, so the drawn ceiling is 0.47.
2. `HazeShader`: new global `haze_w` (the weight); `haze_opacity()` returns `min(1 - exp(-tau), cap) * haze_w`, the GLSL twin of `Drawn`. `AtmosphereNodes.UpdateHaze` sends the weight instead of fading `k0`.
3. `GlobeShader` includes `HazeShader.Chunk`, and applies the same `colour * (1 - haze) + haze_col * haze` after lighting as the terrain and water. The globe of any body except the camera's own would otherwise take the home body's air, so a per-material `haze_on` (1 only on the camera's body; `AtmosphereNodes.HazeBodyId`, `BodyNodes.SetHazeBody`) gates it.
4. Map view: the globe material is shared with the map view, whose camera and scale the haze globals do not describe, so `AtmosphereNodes.MapViewActive` zeroes the haze while the map is open (terrain and water too).
5. Harness: `BodyLookCheck` waits correctly with `PERIAPSIS_FORCE_GLOBE=1` (terrain-versus-globe pictures at one pose).

Sky shell: unchanged. It is a separate transparent in-scatter shell, and the haze colour is the sky colour toward the horizon, so the blend does not change; no seam was visible at 20, 50 or 100 km.

## Tests

`AerialPerspectiveRules379Tests` (Sim, 3): strength 2/3 and the ceiling, zero weight at and above the top of the air, a climb looking at ground 40 km away is monotonic with no 500 m step over 1.5 %. `AerialPerspectiveRules351Tests` fade test moved to the quarter-depth ramp.

## Outcome

Curve below (mean luminance and saturation of the ground region, same poses before and after, scratchpad `s379/curve-*.txt`; pictures `s379/before-|after-{20000,50000,150000}m.png`, `terrain-vs-globe-10-20-50km.png`).

| height (m) | luminance before | after | saturation before | after |
|---|---|---|---|---|
| 10 | 0.357 | 0.357 | 0.260 | 0.260 |
| 2000 | 0.380 | 0.366 | 0.310 | 0.352 |
| 5000 | 0.408 | 0.382 | 0.230 | 0.289 |
| 10000 | 0.411 | 0.372 | 0.230 | 0.288 |
| 15000 | 0.407 | 0.365 | 0.259 | 0.312 |
| 20000 | 0.398 | 0.354 | 0.284 | 0.333 |
| 27000 | 0.386 | 0.336 | 0.309 | 0.362 |
| 35000 | 0.375 | 0.313 | 0.327 | 0.397 |
| 42000 | 0.353 | 0.285 | 0.352 | 0.447 |
| 50000 | 0.313 | 0.255 | 0.388 | 0.524 |
| 57000 | 0.268 | 0.231 | 0.457 | 0.609 |
| 64000 | 0.223 | 0.211 | 0.614 | 0.692 |
| 70000 | 0.199 | 0.199 | 0.717 | 0.717 |
| 85000 | 0.188 | 0.188 | 0.672 | 0.672 |
| 100000 | 0.176 | 0.176 | 0.643 | 0.643 |
| 110000 | 0.150 | 0.150 | 0.512 | 0.512 |
| 150000 | 0.152 | 0.152 | 0.538 | 0.538 |
| 300000 | 0.150 | 0.150 | 0.574 | 0.574 |

Between 5 and 100 km the largest step between neighbouring frames: luminance 0.045 before, 0.030 after; saturation 0.157 before, 0.085 after. After, luminance falls monotonically from 5 km to 100 km. The 100 to 110 km step (terrain to globe) is the same in both (0.176 to 0.150): the haze is 0 there, and the remainder is the globe's colour map against the water shader (a pose change too: the harness looks at the body's centre from 110 km).

Terrain against globe at one pose (`PERIAPSIS_FORCE_GLOBE=1`, picture `terrain-vs-globe-10-20-50km.png`): the globe's luminance is lower than the terrain's by a constant 0.037 at 20 km (haze on), 0.037 at 100 km (haze 0), 0.047 at 50 km, so the haze itself matches; the offset is the colour map (ocean and land colours) against the terrain and water shaders, present before this plan and outside it.

Strength: a level view over the sea at 40 km was 0.65 covered and is now 0.43 (ceiling 0.47, was 0.7).
Tests: targeted `AerialPerspectiveRules` 9 of 9. Full runs below.
Full `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL`: Data 1256 of 1256, Sim 3373 of 3373; `sim/` and `data/` build for net8.0 and netstandard2.1, `godot/` builds.
