# 008-terrain-bicubic-filter.md — Smooth terrain reconstruction via a Mitchell-Netravali filter

## Goal

Terrain — both the orbital-view body mesh and the on-foot surface/collision mesh from plan 007 — should
read as a smoothly varying surface, not a field of blocky steps. Replace the elevation sampler's
nearest-neighbour texel lookup with a Mitchell-Netravali bicubic reconstruction filter (B=1, C=0), so
displaced geometry varies continuously between the underlying elevation map's texels instead of snapping
to whichever single texel a vertex happens to land nearest.

## Problem

**Observed symptom.** `data/Scene/BodyElevationSampler.cs`'s private `SampleOne` (lines 113–130) is
explicitly nearest-neighbour: it converts a body-fixed lat/lon into a fractional texel coordinate, truncates
to the nearest integer texel index, and returns that one texel's value with no blending. Every vertex of
every quadsphere mesh — the orbital `BodyRenderer` mesh (default 32 subdivisions) and the surface/collision
mesh plan 007 built (default 96 subdivisions) — calls this sampler once via
`Periapsis.Data.Geometry.Quadsphere.Generate`'s `elevationMetresSampler` delegate
(`data/Geometry/Quadsphere.cs` line ~180). Two adjacent vertices that straddle a texel boundary can receive
wildly different elevations with nothing in between, which is exactly what reads as jaggedness at both
distant (orbital) and human (surface-character) scale.

**Root cause.** Nearest-neighbour is a zero-order hold — it was the explicitly-flagged "deliberately the
first cut" placeholder noted in plan 006 §5 and this sampler's own doc comment (`BodyElevationSampler.cs`
lines 67–73), which already names bilinear as the natural next step. This plan goes one step further than
bilinear, per the user's request.

**Why this matters.** Plan 007 already put a first-person character on this terrain, standing and walking
on the same nearest-neighbour-displaced mesh as its ground collider. Blockiness is now something a player
looks at up close, not just a distant silhouette concern the way plan 006 originally scoped it.

**Not the bottleneck it looks like.** The underlying elevation maps are far higher resolution than any
mesh built from them today (e.g. the home body's map is 4096×2048 texels against a 96-subdivision surface
mesh's 6×96² ≈ 55k grid cells — roughly 1/150th the linear sample density). The texture already holds far
more detail than nearest-neighbour extracts from it. This means the fix here is a **filtering-quality**
change, not a texture-resolution or mesh-density change — no new data, no additional mesh vertices, just a
better reconstruction of the data that already exists. The GPU shading path
(`BodyHeightMapLoader.cs`'s `CreateHeightTexture`, `BodyLOD.shader`) already samples with hardware
`FilterMode.Bilinear` — it does not have this problem and is out of scope here (see Risk/Trade-offs).

## Solution

Add a small, engine-agnostic bicubic kernel and use it inside `BodyElevationSampler.SampleOne` in place of
the current truncating index. No other file in the elevation/mesh pipeline needs to change — `SampleOne` is
already the single seam both the render mesh and the surface/collision mesh go through (per plan 006 §5 and
`SurfaceModeController.BuildGround`'s explicit reuse of the same sampler), so fixing it once fixes both
consumers.

### The filter: Mitchell-Netravali, B=1, C=0

This is the published, general-purpose separable cubic reconstruction filter from Mitchell & Netravali,
*Reconstruction Filters in Computer Graphics*, ACM SIGGRAPH Computer Graphics 22(4), 1988. With the
parameters fixed at B=1, C=0 it reduces to the **uniform cubic B-spline** — the smoothest, blurriest member
of the family (as opposed to, say, Catmull-Rom's B=0, C=0.5, which is sharper and interpolating). This is
implemented fresh from the published closed-form piecewise-cubic formula below; no third-party source is
read, ported, or adapted, so no licence-compatibility question arises.

One-dimensional kernel, for `x` the signed distance in texels from the sample point:

```
k(x) = (3|x|^3 - 6|x|^2 + 4) / 6              for 0 <= |x| < 1
k(x) = (-|x|^3 + 6|x|^2 - 12|x| + 8) / 6      for 1 <= |x| < 2
k(x) = 0                                       otherwise
```

The two-dimensional weight for a tap at integer offset `(dx, dy)` from the fractional sample position is
the separable product `k(dx) * k(dy)`. A sample therefore reads a 4×4 neighbourhood of texels (the four
integer offsets whose kernel value is nonzero on each axis) rather than one.

Two properties worth stating explicitly, because they shape the implementation and the tests:

- **Partition of unity.** The 16 tap weights sum to exactly 1 for any fractional offset. Because the
  existing `texel/255 * A + B` conversion is affine, this means the weighted sum can be taken over raw
  texel bytes first and the `A`/`B` scale applied once afterward, exactly as `SampleOne` does today for its
  single nearest texel — no need to scale per-tap.
- **Not interpolating.** Unlike Catmull-Rom, B=1/C=0 does **not** reproduce the original texel value
  exactly when the sample point sits exactly on a texel centre — it blends in the neighbours too. This is
  the intended smoothing behaviour the user asked for, not a bug, and the existing
  `SingleInstanceBody_SamplesCentreTexel`-style tests (which assert an exact single-texel value) need to be
  replaced rather than "fixed" to pass again unchanged.

### Edge handling

The 4×4 neighbourhood can extend past the map's own bounds in both axes, and the two axes need different
treatment, matching the existing nearest-neighbour code's own asymmetry:

- **Longitude (x) wraps.** An equirectangular elevation map is a full loop in longitude, and the existing
  code already wraps `u` before indexing (`BodyElevationSampler.cs` line 118). Each of the four x-taps
  wraps independently via modulo arithmetic (careful with C#'s `%` on negative operands), not just the
  sample's own fractional coordinate — a tap can cross the seam even when the sample point itself is nowhere
  near it, at low map widths or near the very edge.
- **Latitude (y) clamps, not wraps.** The poles are not a loop. Each of the four y-taps clamps
  independently to `[0, height - 1]`, extending the existing single-clamp behaviour
  (`BodyElevationSampler.cs` line 121) to all four taps rather than changing its character.

### Scope boundary: sampler only, not the shader path

The GPU height texture (`BodyHeightMapLoader.CreateHeightTexture`) already uses hardware bilinear filtering
for its central-difference shading-normal gradient, which is a different problem (surface shading detail,
not vertex-geometry blockiness) sampled at full texel density per fragment already. This plan does not touch
`BodyHeightMapLoader.cs` or `BodyLOD.shader` — see Future Enhancements if a later pass wants a matching
bicubic upgrade there for visual consistency.

Mesh subdivision counts (`BodyRenderer.quadsphereSubdivisions`, `SurfaceModeController.
surfaceQuadsphereSubdivisions`) are also unchanged. The smoothing this plan delivers comes from better
reconstruction of the existing texel data at the existing vertex density, not from adding vertices.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/MitchellNetravaliFilter.cs` | New | Isolates the 1D kernel and 4×4 tap-weight math from `BodyElevationSampler`, which stays about lat/lon/body-map bookkeeping, not filter math. Engine-agnostic, same constraint as the rest of `Periapsis.Data`. |
| `data/Scene/BodyElevationSampler.cs` | Modify | `SampleOne` becomes a bicubic weighted sum over a 4×4 texel neighbourhood instead of a single truncating index. Public method signature (`TryGetElevationMetres`) and all surrounding bookkeeping (body→map table, multi-instance summing, bpp check) are unchanged. |
| `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` | Modify | Replace the tests that assert an exact single nearest-neighbour texel value (no longer true under bicubic blending) with equivalent bicubic-aware assertions; add new tests for the filter's own invariants as they apply through the sampler (see Verification). |
| `tests/Periapsis.Data.Tests/MitchellNetravaliFilterTests.cs` | New | Unit tests for the kernel itself, isolated from lat/lon/body bookkeeping. |
| `docs/00-project-plan.md` | Modify | §4.1's "Planetary terrain" bullet still carries a stale warning banner predating Milestone 2 shipping. Correct it and record this filter change with the corpus/test evidence, per this repo's working agreement to update the plan with a number and denominator, not a bare checkmark. |

## Implementation Order

1. `MitchellNetravaliFilter` — the 1D kernel function and a helper that computes the four per-axis tap
   weights and their corresponding integer offsets from a fractional coordinate. Unit-test this in complete
   isolation first (no lat/lon, no maps) since it is pure numerical code with an exact closed-form to check
   against.
2. `BodyElevationSampler.SampleOne` — rewire to compute fractional (x, y) texel coordinates, generate the
   16 taps via step 1's helper (wrapping x, clamping y per tap), and fold the weighted byte sum through the
   existing `texel/255 * A + B` conversion once. Keep `TryGetElevationMetres`'s multi-instance summing and
   bpp-check logic untouched — only the body of `SampleOne` changes.
3. Update `BodyElevationSamplerTests` — replace the two tests that hardcode an exact nearest-neighbour
   texel value, add the new invariant tests (constant-field, no-ringing, antimeridian continuity, pole
   clamp still non-wrapping). `VallStyleTwoInstances_*` tests can keep 1×1 fixtures (bicubic degenerates
   correctly to the single texel when every tap clamps/wraps back onto it) and don't need to change.
4. Update `docs/00-project-plan.md` §4.1 with this change and its verification evidence.

## Verification

### Unit tests — `MitchellNetravaliFilterTests` (new)

- The kernel is continuous at its piece boundary: `k(1)` computed from either piece's formula agrees to
  floating-point tolerance.
- `k(0)` and `k(2)` match the closed-form values exactly (`4/6` and `0` respectively).
- Partition of unity: for a representative sample of fractional offsets in `[0, 1)`, the four 1D weights
  sum to 1.0 within floating-point tolerance.
- All four weights are non-negative for every offset in `[0, 1)` — the defining, testable property of the
  B=1/C=0 case (no negative lobes, hence no ringing).

### Unit tests — `BodyElevationSamplerTests` (modified/new)

- **Constant-field invariance.** A map filled with a single uniform texel value returns that same
  `texel/255 * A + B` value at any lat/lon — the filter must not perturb a flat field (direct consequence
  of partition of unity, checked end-to-end through the public API rather than just at the kernel level).
- **No ringing.** For a synthetic map with a single texel spike against a flat background, the sampled
  elevation anywhere is bounded between the flat background value and the spike's value — never overshoots
  past either, which is a real chance for a naive bicubic implementation but not for the true B=1/C=0
  kernel.
- **Antimeridian continuity.** Sampling at longitudes just before and just after the ±π wrap point on a map
  with distinct texel values on either side of the seam blends across the seam rather than showing a
  discontinuity — this exercises the per-tap wrap specifically, since a sample point near the edge pulls
  taps from both sides of the array.
- **Pole clamp still non-wrapping.** Existing `LatitudeClampsRatherThanWraps` test still passes conceptually
  (finite result at/beyond the poles); update only if the exact assertion needs it.
- **Vall two-instance summation.** `VallStyleTwoInstances_SumsBothMaps` / `_OneMissing_UsesOnlyTheOther`
  keep their 1×1 fixtures and same expected values — bicubic sampling of a 1×1 map degenerates to the
  single texel exactly (every tap wraps/clamps back onto index 0), so no change needed there beyond
  confirming it still holds.
- **Replaced:** `SingleInstanceBody_SamplesCentreTexel` — its exact-texel assertion no longer holds by
  design; replace with either a hand-computed weighted-sum expectation on the same fixture, or fold its
  wrap/index-arithmetic intent into the antimeridian/constant-field tests above.

### Visual/manual tests (Editor)

- **Surface mode, home body, walking terrain**: run the existing plan-007 on-foot flow and visually confirm
  the ground no longer shows stair-step elevation changes between adjacent mesh cells at typical
  walking-camera distance.
- **Orbital `Close` tier, home body**: compare the mesh silhouette/relief before and after — should read
  smoother without any silhouette-scale change (subdivision count is unchanged).
- **Build-time sanity check**: manually time surface-mesh generation (`SurfaceModeController.BuildGround`)
  before and after: 16 taps per vertex vs. 1 is a one-time cost at mesh-build (not per-frame), and should
  stay comfortably sub-second at the existing 96-subdivision default; note the observed number in the PR
  rather than assume it's fine.

### Regression tests

- `QuadsphereTests` is unaffected — it drives `Quadsphere.Generate` with inline lambda samplers, never
  through `BodyElevationSampler`, so no change needed there.
- `BodyHeightMapCatalogTests` / `SceneMapAsset` parsing tests are unaffected — this plan touches sampling
  only, not the container reader.
- GPU shading path (`BodyLOD.shader`, `_HeightDebug` mode) is untouched and should remain pixel-identical.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| 16 texel taps per vertex vs. 1 — up to 16× the per-vertex sampling cost at mesh-build time, on top of an existing per-instance loop (Vall has 2 map instances). | Low | This cost is paid once per mesh (re)generation, not per frame — `BodyRenderer` regenerates only on LOD-tier transition, `SurfaceModeController` builds once on Surface-mode entry. Managed-code arithmetic on ≤331,776 vertices × 16 taps is a few million operations; verify wall-clock manually rather than assume, per Verification. |
| The B=1/C=0 filter is deliberately non-interpolating — sampled elevation at a texel centre is no longer that texel's exact value. | Low, but must be documented | This is the intended smoothing behaviour, not a defect. Stated explicitly in the class doc comment and this plan so a future reader doesn't "fix" it back to nearest-neighbour-exact behaviour. |
| Longitude wrap must be applied per-tap, not just to the sample's own fractional coordinate — an easy place to reintroduce a seam bug if implemented as a single wrap-then-clamp-all-four-taps shortcut. | Medium | Explicit antimeridian-continuity test (Verification) exercises exactly this case with a synthetic asymmetric map. |
| This plan doesn't touch the GPU shading path, so the shading-normal gradient (bilinear) and the geometry (now bicubic) use different reconstruction filters. | Low | The two consumers serve different purposes (fine shading detail vs. coarse geometric displacement) and already used different filters before this plan (bilinear GPU vs. nearest-neighbour CPU) with no reported visual conflict. Tracked as a Future Enhancement if visual consistency is ever wanted. |
| Existing tests hardcode nearest-neighbour-exact values and will fail unmodified. | Low — expected, not a regression | Called out explicitly in Implementation Order step 3 and Verification; the plan's own acceptance bar includes updating them, not just landing new code alongside failing old tests. |

## Future Enhancements

1. **Bicubic upgrade for the GPU shading-normal path** (`BodyHeightMapLoader.cs`, `BodyLOD.shader`), for
   visual consistency between the shading detail and the now-bicubic geometry. Costs 16 `tex2D` taps per
   fragment instead of 4 (current central-difference gradient already uses 4), so it's a real per-frame
   cost, not a one-time build cost — worth its own measurement before committing.
2. **Calibrate against the shipped GPU bilinear path** — a manual side-by-side comparison at the same
   camera position/tier to confirm the two consumers' differing filters (bicubic geometry, bilinear
   shading) don't produce a visible mismatch at any tested distance.
3. If mesh-build wall-clock time (Verification) turns out to be a real cost at high subdivision counts,
   consider caching per-row tap spans instead of touching mesh density or texture resolution — out of scope
   unless the measurement actually shows a problem.
