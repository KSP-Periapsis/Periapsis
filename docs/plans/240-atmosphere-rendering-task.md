# 240 — Task: atmosphere rendering

Read `docs/plans/240-atmosphere-rendering.md` for the full context. The route is decided: a **project-authored**
single-scattering shader (O'Neil, *GPU Gems 2* ch. 16). **Never** load, bind or imitate the install's
`AtmosphereFromGround`/`AtmosphereFromSpace` programs.

## Read first

- `AGENTS.md`: C# 9 in `unity/`, licence header on new files, `m_AlwaysIncludedShaders`, no trademarks, epsilon
  float compares.
- `docs/16-atmosphere-data.md` §9 (the per-body visual data) and §3.3 (`atmosphereDepth`).
- `docs/19-camera-and-origin-contracts.md` §1, §4 (spaces, precision at Factor 1).
- `data/Scene/AtmosphereReader.cs`, `data/Scene/CelestialBodyReader.cs`, `data/Scene/BodyCatalogue.cs`.
- `sim/Bodies/BodyRecord.cs` (`AtmosphereTopAltitude`).
- `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`: `UpdateBody`, `ApplyGlobeAlbedo` (the camera in mesh-local
  space, ~line 1068), `UpdateSunLightDirection`, `BodyDisplay`.
- `unity/Assets/Periapsis/Scripts/StarfieldSkybox.cs`, `unity/Assets/Periapsis/Shaders/BodyLOD.shader`.

## Blocks

### Block 1: data (no dependencies)
- `data/Scene/AtmosphereVisualReader.cs`: finds the `MonoBehaviour`s of scriptId `6BC69BCE55E9D444B0588E4B1BF2B148`.
  For each one, it resolves the owning body through the scaled-space parent, the same way the `assetprobe ancestry`
  mode does (the `docs/analysis-tools/assetprobe` source is readable, since it is project code). It reads the
  `Color` at custom-data `+48`. Body names stay data, never identifiers.
- A `BodyAtmosphereVisual` record in `sim/Bodies/` with: wavelengths (R,G,B µm), and the project-chosen constants
  (Kr 0.0025, Km 0.0010, ESun 10, g −0.95 sky / −0.75 haze, scale depth 0.25, samples 5). It also holds the home-body
  fallback wavelength (0.650, 0.570, 0.475), used when the decoded triple is all zero. Every chosen constant
  carries a comment marking it as a project choice, citing `16` §9.3/§9.6.
- An optional `BodyRecord.AtmosphereVisual`, populated by the catalogue loader. Present only when both the shell
  component and `AtmosphereTopAltitude` exist.
- Tests (they return early when `KspCorpus.InstallRoot == null`): exactly 5 shells; 4 non-zero triples, all in
  0.3–0.9; the star has no visual record; for each record the outer altitude is > 0.
- **Run `unity/sync-plugins.ps1`.**

### Block 2: shader (no dependencies)
- `Shaders/AtmosphereScatter.cginc`: the ray/sphere intersection, the scale function, and in-scattering for a ray
  segment (Rayleigh + Mie, phase functions). All in body-mesh-local units.
- `Shaders/Atmosphere.shader` (`Periapsis/Atmosphere`): transparent queue, `Blend One One`, `ZWrite Off`,
  `Cull Front`. Per fragment: the view ray from the camera through the fragment. Clip it to the outer sphere, and end
  it at the inner sphere if it hits. Integrate, then apply exposure (`1 - exp(-exposure * c)`). Inputs: camera
  position and sun direction in mesh-local space, inner/outer radii, inverse wavelength⁴, the constants.
- Add to `m_AlwaysIncludedShaders`.

### Block 3: shell component (depends on 1, 2)
- `Scripts/AtmosphereShell.cs`: a child sphere under `display.Spin` (so it inherits scale, exaggeration and spin),
  `localScale` = outerRadius / innerRadius on the unit sphere the body uses. No collider, no shadows. It holds a
  `MaterialPropertyBlock`. Each frame it sets the camera position and sun direction transformed into the shell
  parent's local space and divided to the inner-radius-0.5 convention. It also exposes `ZenithBrightness(camera)`,
  computed on the CPU with the same formula.
- `BodyRenderer`: creates the shell when a body has `AtmosphereVisual`. Updates it after `UpdateBody` places and
  scales the body, using the same camera (`_camera.UnityCamera`, not `Camera.main`). Hides it when the body is hidden.

### Block 4: stars and haze (depends on 3; the haze half can be cut)
- `StarfieldSkybox`: a tint/exposure on the skybox material, set from the focused body's shell zenith brightness
  (stars at full brightness in vacuum, fading out by a bright day sky).
- Haze: an optional `_AtmoEnabled` path in `BodyLOD.shader` and the quadtree terrain shader. It adds in-scatter and
  attenuates by extinction along camera→fragment, using the include. Default off.

### Block 5: harness and docs (depends on 3)
- `PeriapsisHarness`: capture modes for home-body ground at noon/sunset, ascent captures at 20/40/70/100 km, and
  the orbit limb for each of the 5 atmosphere bodies plus one airless body.
- `docs/16` §9.6: add a column "used by plan 240 as". `docs/10`: a short subsection on the atmosphere shell.
  `docs/00-project-plan.md`: check off with the evidence.

## Acceptance criteria

- [x] Corpus tests pass: 5 shells, 4 non-zero wavelengths, no star record.
- [x] `dotnet test` green; Unity compiles with no new warnings; `AlwaysIncludedShadersTests` passes.
- [ ] Harness captures (checked by eye by the reviewing agent, not just claimed): blue noon sky with no stars; a red
      sunset side; a continuous fade to black by about `atmosphereDepth`; each body's limb tint matches `16` §9.3;
      ground visible beneath the sky when looking down; the airless body is unchanged.
- [ ] The profiler shows at most +1 draw per visible atmosphere body and no measurable frame-time regression in orbit.
- [x] No original shader or material is referenced anywhere in the new code.

## Notes

- Every new file starts with the SPDX/copyright header.
- Seams to double-check: the mesh-local space of camera vs sun (same transform, `InverseTransformPoint` vs
  `InverseTransformDirection`); the sun direction sign (towards the sun); the shell sharing `display.Spin`
  rather than the anchor.
- Stop before committing.
