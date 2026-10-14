# 240-atmosphere-rendering.md — Bodies with an atmosphere look like it

**Status:** DONE (2026-10-14). Project-authored scattering shell, terrain haze, sun halo and tinted disc, and star
dimming shipped, tuned with the owner on noon and sunset. Deferred: Duna's faint limb, a slight teal at the noon
horizon, the disc's small offset from the glow, and night-side and look-down captures from orbit.

## Goal

A body with an atmosphere shows one. From orbit it has a glowing limb tinted in that body's own colour. From the
ground the daytime sky is coloured and hides the stars, the horizon is brighter than the zenith, and sunset reddens.
Climbing out, the sky fades to black, and coming down it fades back in. Nothing jumps along the way. Bodies without an
atmosphere look the same as today.

## Problem

- **Observed.** The daylight sky is black with stars on every body. Distant terrain stays dark, with no haze. From
  orbit an atmosphere body is a hard-edged sphere. Plan 224 §101 and the backlog stub recorded this.
- **Root cause.** Nothing draws an atmosphere. "Atmosphere" in code means physics only (`sim/Aero/`, `docs/16` §2–5).
  `StarfieldSkybox.cs` sets a black-and-stars cubemap as `RenderSettings.skybox`. `BodyRenderer.cs` draws each body
  as one sphere (`BodyLOD.shader`, quadtree terrain close in). There is no shell, no scattering and no sky colour. The
  only stand-in is a brightness boost on the menu globe in `MenuGlobe.shader`.
- **Why it matters.** It is the most visible thing missing from flight. Without a sky colour, players also lose
  their cue for how high they are during ascent and re-entry.

## Solution

### Route: a project-authored scattering shader (route 2 of the stub)

The stub listed two routes. **The owner chose route 2 on 2026-10-14**: a custom shader, not the original reused.

- **Route 1 (the original `AtmosphereFromGround`/`AtmosphereFromSpace` shaders) is rejected.** Their inputs are
  known (`27` §1.3), but `16` §9.2 shows the saved material values are stale. The real inputs are computed at run time
  in code we may not read. We would have to guess about a dozen coupled constants and could only judge them by eye.
  The originals also have no Metal or Vulkan programs (`27` §1.1), which breaks ADR-015. Even a perfect match would
  not count as independently implemented (`27` §4.1).
- **Route 2** is single-scattering Rayleigh + Mie, written from the published literature (O'Neil, *GPU Gems 2*
  ch. 16, the model whose vocabulary `16` §9 already identified). It is clean-room, runs on all three platforms, and
  is ours to tune. Only the decoded per-body numbers come from the install.

### What draws what

1. **Atmosphere shell, one per atmosphere body.** A sphere child of the body's display root, scaled to an outer
   radius, drawn with a new `Periapsis/Atmosphere` shader. It is additive, has no depth write, culls front faces,
   and draws in the transparent queue after the body. That one draw covers both views:
   - camera outside the shell → the limb glow and the coloured rim seen from space;
   - camera inside the shell → the sky dome seen from the ground (the back faces are the sky).
   The shader computes the ray segment inside the shell analytically from the camera position and the two radii.
   It clamps the segment at the planet surface so the sky never paints over the ground. The same code path then
   handles orbit, ascent and the ground, with no mode switch. That is what makes the fade continuous.
2. **Aerial perspective on the ground (haze).** `BodyLOD.shader` and the quadtree terrain material get an optional
   in-scattering/extinction term along the camera-to-fragment ray. It uses the same scattering function as the shell
   and is off for bodies without an atmosphere. This is what makes distant terrain blue-grey instead of black.
   **Block 4 below; it can be cut** if it proves costly. The shell alone already fixes the sky.
3. **Stars dim in daylight.** The additive shell over a black skybox already gives a blue sky. Stars would still
   show through it, so `StarfieldSkybox` gets a global exposure factor driven by the sky brightness at the camera.
   The brightness is computed on the CPU from the same model at the zenith, using the sun elevation and the density
   at the camera's altitude.

### Per-body parameters: what is decoded, what is chosen

The shader takes O'Neil's parameter set. Each one is labelled by where it comes from. Every chosen value goes in one
place, a `BodyAtmosphereVisual` record, with a comment saying it is a project choice.

| Parameter | Source |
|---|---|
| Has a visual atmosphere | decoded: presence of the shell component, 5 bodies (`16` §9.1), **not** the star |
| Wavelengths R,G,B (µm) | decoded, `16` §9.3 `+48`, for 4 bodies. **Home body is stored as zero.** Use the published default (0.650, 0.570, 0.475) and record it as a project choice, as `16` §9.3 directs |
| Inner radius | the body's radius (`15`) |
| Outer radius | **project choice:** inner + physics `atmosphereDepth` (`16` §3.3, already in `BodyRecord.AtmosphereTopAltitude`). The files hold no visual outer radius (`16` §9.1 open question 2) |
| Scale depth | **project choice:** 0.25 of the shell thickness (published default) |
| Kr, Km, ESun, g, samples | **project choice:** published defaults (Kr 0.0025, Km 0.0010, ESun from `16` §9.3's constant 10 *as a starting value*, g −0.95 for the sky and −0.75 for haze, 5 samples), tuned in the Editor |
| Duna-style extra factor (`+252`) | **not used.** Meaning `[H]`. Recorded in the record's remarks |
| `CelestialBody` colour (`16` §9.4) | **not used.** It also appears on airless bodies, so it is not a sky colour |

The decoded fields are read by a new small reader in `data/Scene/`, next to `AtmosphereReader.cs`, which finds the
`6BC69BCE…` shell component and reads `+48..+63` per `16` §9.3. That keeps the install as the only source of
per-body tint, with no hardcoded table of body names (which would also break the trademark rule).

### Display scale and precision

Bodies are drawn at `DisplayScale`/`WorldScale.Factor` (`docs/19`). Display-time exaggeration (`BodyRenderer`'s
`ComputeExaggeratedRadius`) scales the body when zoomed out. The shell is a child of the same scaled transform as the
body visual (`display.Spin`), so it inherits exaggeration and the star "sky-pull" for free. Radii go to the shader
in **body-mesh-local units** (inner radius 0.5, the same space `ApplyGlobeAlbedo` already uses for the camera,
`BodyRenderer.cs` ~1068). Camera position goes in the same space, so precision does not depend on Factor (the
`docs/19` §4 trap). Per-body constants go into a `MaterialPropertyBlock`. Per-frame camera and sun inputs are set in
`BodyRenderer.LateUpdate` after body placement.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/AtmosphereVisualReader.cs` | New | Reads the shell component's wavelength colour per body (`16` §9.3) |
| `data/Scene/BodyCatalogue.cs` (or its loader) | Modify | Exposes the visual record alongside the physics atmosphere |
| `sim/Bodies/BodyRecord.cs` | Modify | Optional `BodyAtmosphereVisual` (wavelengths + presence), plus its project-chosen defaults |
| `unity/Assets/Periapsis/Shaders/Atmosphere.shader` + `AtmosphereScatter.cginc` | New | Shell shader; the shared scattering function in the include |
| `unity/Assets/Periapsis/Shaders/BodyLOD.shader` + quadtree terrain material shader | Modify | Optional haze term (block 4) |
| `unity/Assets/Periapsis/Scripts/AtmosphereShell.cs` | New | Builds the shell, owns its property block, per-frame inputs, zenith brightness |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | Creates a shell for atmosphere bodies, calls its update after placement |
| `unity/Assets/Periapsis/Scripts/StarfieldSkybox.cs` | Modify | Star exposure driven by sky brightness |
| `unity/ProjectSettings/GraphicsSettings.asset` | Modify | `Periapsis/Atmosphere` in `m_AlwaysIncludedShaders` (AGENTS.md rule) |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Capture scenarios: ground noon/sunset, 20/40/70/100 km ascent, orbit limb |
| `sim.Tests` / `data.Tests` | New tests | Reader corpus test; outer-radius/default invariants |
| `docs/16-atmosphere-data.md` §9.6, `docs/10-presentation-layer.md`, `docs/00-project-plan.md` | Modify | Record which values are project choices; check off |
| `docs/plans/backlog/atmosphere-rendering.md` + backlog README row | Delete | Picked up |

## Implementation Order

1. **Data.** The visual reader, the record on `BodyRecord`, and the corpus test. Run `unity/sync-plugins.ps1`.
2. **Shell shader + `AtmosphereShell`** on the home body only. Get the limb from orbit right, then the sky from the
   ground, using harness captures.
3. **All five bodies + star exposure.** Check each body's tint against the "known tint" column of `16` §9.3.
4. **Haze on terrain** (cuttable).
5. **Tune constants** against harness captures, then write the chosen values back into the record's remarks and
   `docs/16` §9.6.

## Verification

Visual, so it is done in the Editor with harness captures (`feedback-use-the-harness`). These have answers known
independently of the code:

| Check | Expected | Independent because |
|---|---|---|
| Home body, ground, sun at zenith | blue sky, stars hidden, horizon lighter than zenith | Rayleigh λ⁻⁴ with blue the shortest λ |
| Home body, sun at the horizon | sky near the sun orange-red, opposite side dark blue | longest path is through the lower atmosphere |
| Ascent 0→100 km | sky brightness falls steadily to black at ≈ atmosphereDepth, no step | density is exponential in height |
| Orbit, limb | thin bright rim, tint per body: blue / violet / red / green / blue | `16` §9.3 smallest-λ test, 4 of 4 |
| Airless body and the star | unchanged from main (pixel diff) | no shell is created |
| Night side from orbit | limb dark except the terminator | sun direction |
| Inside the shell, looking down | terrain visible, not washed out by the shell | the surface clamp |

**Unit tests:** the reader finds exactly 5 shells in the corpus, with 4 non-zero wavelength triples (`16` §9.7). The
outer radius is greater than the inner radius for every atmosphere body. No visual record exists for bodies without
an atmosphere or for the star. `AlwaysIncludedShadersTests` passes.

**Regression:** quadtree terrain, water, the menu globe, map view, the frame-time budget (MCP profiler: the shell
adds at most one draw per visible atmosphere body).

### Results (2026-10-14, Editor, harness)

| Check | Result |
|---|---|
| Home body, ground, noon | Blue, lighter at the horizon. Stars dimmed but still faintly visible |
| Home body, sun at the horizon | Amber band on the horizon facing away from the sun; glare low on the sun side |
| Ascent 20/40/70/100 km | Steady fade to black; thin glowing limb at 100 km, no step |
| Orbit limb, per body (isolated swatch) | Rim RGB: home (0.31, 0.42, 0.56) blue; Eve (0.70, 0.65, 0.68) violet; Duna (0.076, 0.045, 0.032) red, faint; Jool (0.10, 0.12, 0.05) green; Laythe (0.06, 0.14, 0.32) blue. **5 of 5** |
| Airless body | No shell built; swatch rim (0, 0, 0). Scene shells: the 5 atmosphere bodies only |
| Frame time | Median 23.45 ms on / 23.23 ms off (6 x 30 interleaved frames, 1920x1080, runway). No measurable cost |

**Defects found and fixed in review.** Each is recorded at the point of the fix in the code:
1. The in-scatter used the published sky-from-ground optical-depth polynomial for every ray. That polynomial is only
   fitted for upward rays, so every ray looking down at the planet blew up (a hard white disc on the planet from
   orbit). The view-path optical depth is now a running sum along the ray, the polynomial is used only towards the
   sun, and samples in the planet's shadow are skipped.
2. Exposure 1 gave a dark navy noon sky. It is now 4, which with the stored ESun of 10 equals the published sample's
   ESun 20 x exposure 2 (project choice).
3. With one Kr for every body, a thin-air body's limb saturated to white. `BodyAtmosphereVisual.DensityScale` scales Kr
   and Km by (sea-level pressure / 101.325 kPa) x (atmTop / 70 km), clamped to 0.05–2 (project choice; a ceiling of 4
   still washed the densest body out).
4. The 24-segment primitive showed a polygonal limb at 100 km; the shell now uses a 256 x 128 lat-long sphere.
5. Harness: changing the time and capturing in the same call photographed the old sun, and deferred destroys stacked
   every earlier swatch's shell into the next. `CaptureAtmosphereSet` now runs in steps, and the swatch destroys its
   objects immediately.

6. **Owner review, sunset.** With the sun on the horizon the sky stayed bright blue-grey with a white glare. Single
   scattering with the published constants cannot redden a low sun on a body this small without turning the noon
   horizon olive. Fixed together: the sun-path optical depth is now marched (the published polynomial only fits scale
   depth 0.25), scale depth 0.12, Kr 0.02, Km 0.0005, g −0.85, exposure 1.2, home fallback wavelengths 0.68/0.55/0.44,
   and extinction along the view path ×0.3 as a stand-in for multiple scattering. Chosen from side-by-side sheets of
   noon (sun 50°) and sunset (sun 1°) captures. The sun disc's texture was also changed from orange-yellow to
   near-white (owner report).

7. **Owner review, low sun and the far sky.** Without a halo the sun read as a bare disc at every height. `AtmSunHalo`
   adds a two-lobe glow (intensity 6, cosine power 600) lit by the same sun-path transmittance as the sky, so it is
   white and wide with the sun high and smaller, dimmer and orange near the horizon, and gone when the planet hides
   the sun. The sky opposite a low sun was too bright: the view-path extinction multiplier now blends from 0.3
   (sun above about 15 degrees) to 2.0 (sun at or below the horizon) by the sun's elevation where the view segment
   starts (judging it at the camera dimmed the limb seen from orbit over the night side). The sun disc is tinted by
   the same sunlight transmittance at the camera (`AtmosphereShell.LastSunlight`), so a low sun is an orange disc
   inside an orange glow. Ground captures moved to 15 m so the craft does not hide a low sun (owner note).

**Still open.** Duna's limb is faint by design of the density floor; raise `MinDensityScale` if it should read more
strongly. In-flight captures at 40 and 100 km show stars where the ground is, because the capture camera is far
above the loaded terrain (a harness limit, not the shell). "Night side from orbit" and "inside the shell looking
down" were not captured separately.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Original shader not reused | — | Decided by the owner (2026-10-14). The original may still serve as an Editor-only visual oracle (`27` §4.1) |
| Constants are chosen, not decoded, so the look differs from the original | Medium | Expected and labelled. Tuning is an explicit step. An optional side-by-side against the original shader on Windows can follow |
| Exaggerated radius when zoomed out makes the shell look too thick or thin | Medium | The shell scales with the body. If needed, thin it with a tier factor, as `_LodBlend` does |
| Floating-point error in the ray/sphere maths near the surface at Factor 1 | Medium | Mesh-local units (inner radius 0.5), as for the camera in `ApplyGlobeAlbedo` |
| Haze in the terrain shaders costs fill-rate | Low–Med | Block 4 can be cut. Use few samples. Profile it |
| Additive sky over terrain inside the atmosphere | Medium | The surface-intersection clamp in the shell, verified by the "looking down" check |

## Future Enhancements

1. A side-by-side reference capture against `AtmosphereFromGround` on Windows, used as a visual oracle for tuning.
2. Clouds and an ocean tint seen from orbit.
3. Re-entry plasma glow (a separate effect, already listed under `smoke-effects`/`engine-flames`).
4. Underwater sky (the original's `_underwater*` inputs suggest it exists).
