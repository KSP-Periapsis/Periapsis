# 008-terrain-bicubic-filter-task.md — Implementation task

Read `docs/plans/008-terrain-bicubic-filter.md` for full architectural context before starting. This task
document is the implementation manifest; it does not repeat the plan's reasoning.

## Context for the implementer

`data/Scene/BodyElevationSampler.cs`'s private `SampleOne` method currently does nearest-neighbour lookup
into a raw elevation-map byte payload. This task replaces it with a Mitchell-Netravali bicubic filter
(B=1, C=0 — the uniform cubic B-spline case), implemented fresh from the published closed-form formula in
the plan. No third-party code is being ported — write the kernel from the formula in the plan document.

Read these existing files first, in this order:

1. `data/Scene/BodyElevationSampler.cs` — the file being modified. `SampleOne` (near the bottom) is the
   method to rewrite; `TryGetElevationMetres` above it (multi-instance summing, body→map lookup, bpp check)
   is unchanged and should stay unchanged.
2. `data/Scene/SceneMapAsset.cs` — `SceneMapAssetData`'s shape (`Width`, `Height`, `BytesPerTexel`,
   `Payload`). The payload is row-major, no per-row padding, one byte per texel for every elevation map in
   the corpus (`BytesPerTexel == 1`; other values are filtered out before `SampleOne` is ever called).
3. `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` — existing test conventions:
   `MakeBinding(name, width, height, payload, a, b)` builds a `HeightBinding` directly, `BuildFromBindings`
   constructs a sampler without a `SerializedFile`. Follow this same pattern for new tests.

## Implementation blocks

### Block 1 — `data/Scene/MitchellNetravaliFilter.cs` (new file)

A small, self-contained, engine-agnostic static class in namespace `Periapsis.Data.Scene`. No Unity
types, no dependency on `SceneMapAssetData` or anything lat/lon-related — this class only knows about
1D/2D kernel weights over integer texel offsets, nothing about bodies or maps.

Responsibilities:

- A 1D kernel function implementing the plan's exact piecewise formula for B=1, C=0 (the uniform cubic
  B-spline). Reference the plan document's formula and citation (Mitchell & Netravali, SIGGRAPH 1988) in
  the XML doc comment, and state explicitly that B/C are fixed constants here, not general parameters —
  there's no other user of this class today, so don't add a general B/C-parameterised API.
- A helper that, given a fractional texel coordinate along one axis (e.g. `double fx`), returns the four
  integer tap offsets and their four corresponding kernel weights needed to cover the nonzero support of
  the kernel around that coordinate. This is the piece `BodyElevationSampler` will call twice (once per
  axis) and then take the outer product of.
- Keep the public surface to what `BodyElevationSampler` actually needs — don't add a generic
  "resample an arbitrary array" API or similar; this project's convention (see CLAUDE.md) is not to build
  for hypothetical future callers.

XML doc comments should state the two properties the plan calls out and relies on elsewhere (partition of
unity summing to 1; the filter is not interpolating at texel centres) since they're non-obvious and a
future reader modifying this file needs to know they're relied upon, not incidental.

### Block 2 — `data/Scene/BodyElevationSampler.cs` (modify)

Rewrite the private `SampleOne(HeightBinding binding, double latitudeRadians, double longitudeRadians)`
method only. Everything above it in the file (the `BodyMapNames` table, `Build`, `BuildFromBindings`,
`TryGetElevationMetres`) is unchanged.

New behaviour:

1. Compute the same `u`/`v` fractional-coordinate values the current code computes (longitude wrapped to
   `[0,1)`, latitude clamped to `[0,1]` — keep this part identical, it's already correct and tested).
2. Convert `u`/`v` into fractional texel coordinates using the standard texel-centre convention
   (`fx = u * map.Width - 0.5`, same pattern for `fy` with `map.Height`) rather than the current
   direct-truncation index.
3. Use Block 1's per-axis helper on `fx` and `fy` independently to get the four x-offsets/weights and four
   y-offsets/weights.
4. For each of the 16 (x-offset, y-offset) pairs: compute the tap's actual texel index — x wraps modulo
   `map.Width` (handle negative results correctly, C#'s `%` does not do a true mathematical modulo on
   negative operands), y clamps to `[0, map.Height - 1]` — read `map.Payload[(tapY * map.Width + tapX) *
   map.BytesPerTexel]` (bpp is always 1 by the time this is reached, but index the same way the existing
   code does for consistency), multiply by the tap's combined weight (`xWeight * yWeight`), and accumulate.
5. Apply the existing `texel / 255.0 * binding.A + binding.B` conversion once to the accumulated weighted
   byte sum — do not apply it per-tap (the plan explains why this is equivalent and cheaper).

Update the method's doc comment: it currently says "Nearest-neighbour" — change this to describe the
bicubic behaviour and link back to the plan document, and keep (don't remove) the existing note about row
order/longitude origin being unverified-but-assumed, since that assumption is orthogonal to this change and
still holds.

### Block 3 — `tests/Periapsis.Data.Tests/MitchellNetravaliFilterTests.cs` (new file)

Unit tests against Block 1 directly, no lat/lon or map fixtures involved:

- Kernel continuity at the piece boundary (`x = 1`, evaluate via both pieces' formulas if the
  implementation exposes them separately, or evaluate at `1 - epsilon` and `1 + epsilon` and assert they're
  close).
- Exact closed-form values at `x = 0` and `x = 2`.
- Partition of unity: for several fractional offsets spanning `[0, 1)` (e.g. 0, 0.25, 0.5, 0.75 and a couple
  of arbitrary non-round values), the four weights returned for that offset sum to 1.0 within a tight
  floating-point tolerance.
- Non-negativity: all four weights are `>= 0` for every tested offset.

### Block 4 — `tests/Periapsis.Data.Tests/BodyElevationSamplerTests.cs` (modify)

Using the existing `MakeBinding`/`BuildFromBindings` pattern already in this file:

- **Remove or rewrite** `SingleInstanceBody_SamplesCentreTexel` — its assertion of an exact single
  nearest-neighbour texel value no longer holds. Either replace it with a hand-computed expected
  weighted-sum value on the same or an adjusted fixture, or fold its wrap/index-arithmetic intent into one
  of the new tests below and delete it — implementer's judgement, document whichever choice is made in the
  test's own comment.
- **Add** a constant-field test: build a map (pick a size that gives a meaningful multi-tap neighbourhood,
  e.g. 8×8) where every texel has the same value, and assert `TryGetElevationMetres` returns the same
  `texel/255*A+B` value at several different lat/lon points, not just one.
- **Add** a no-ringing test: build a map with one texel spike against an otherwise-flat background, and
  assert the sampled elevation at various nearby lat/lon points never falls outside `[background value,
  spike value]` (accounting for sign if `A`/`B` could invert the ordering — pick values where the ordering
  is unambiguous).
- **Add** an antimeridian-continuity test: build a map with distinct values on the leftmost and rightmost
  columns, sample at longitudes just inside `+π` and just inside `-π` (the wrap point), and assert the
  sampled values reflect a blend across the seam rather than an unexplained jump — this specifically
  exercises the per-tap wrap in Block 2 step 4, not just the existing single-value wrap.
- **Leave unchanged in expectation** (verify they still pass, don't need value changes):
  `UnknownBodyId_ReturnsFalse`, `KnownBodyButBindingMissing_ReturnsFalse`, `LongitudeWraps` (its assertion
  is an equality between two samples, not an exact value, so it should still hold),
  `LatitudeClampsRatherThanWraps` (checks finiteness, not an exact value), `VallStyleTwoInstances_*` (1×1
  fixtures degenerate correctly under bicubic — every tap wraps/clamps back onto the single texel),
  `NonElevationBytesPerTexel_IsSkipped` (doesn't reach `SampleOne` at all).

### Block 5 — `docs/00-project-plan.md` (modify)

Update §4.1's "Planetary terrain: quadsphere LOD, heightmaps" bullet (currently carries a stale warning
banner predating Milestone 2 shipping). Add a note recording that elevation sampling moved from
nearest-neighbour to a Mitchell-Netravali (B=1, C=0) bicubic filter, citing this plan and the test evidence
(kernel unit tests + updated sampler tests, with counts). Follow the existing house style in this file:
record the number and denominator, not a bare checkmark — see nearby entries for the expected format.

## Acceptance criteria

- [ ] `MitchellNetravaliFilter` exists in `data/Scene/`, implements the B=1/C=0 kernel from the plan's
      formula, and exposes a per-axis tap-offset/weight helper. No Unity dependency.
- [ ] `BodyElevationSampler.SampleOne` performs a 16-tap bicubic weighted sum instead of a single
      nearest-neighbour index; `TryGetElevationMetres`'s public signature and multi-instance summing
      behaviour are unchanged.
- [ ] Longitude taps wrap correctly (including for tap offsets that push past the array bounds); latitude
      taps clamp correctly (including at/beyond the poles).
- [ ] All new `MitchellNetravaliFilterTests` pass: piece continuity, exact endpoint values, partition of
      unity, non-negativity.
- [ ] `BodyElevationSamplerTests` passes in full after modification — old nearest-neighbour-exact assertions
      replaced, new constant-field/no-ringing/antimeridian tests added and passing, unaffected tests
      unchanged and still green.
- [ ] `QuadsphereTests` and any `BodyHeightMapCatalog`/`SceneMapAsset` tests remain unmodified and green
      (this task doesn't touch those files or the container-reading path).
- [ ] `dotnet test Periapsis.sln` is green with no new warnings introduced.
- [ ] `docs/00-project-plan.md` §4.1 updated per Block 5.
- [ ] Manual Editor check (report back, don't just assume): Surface-mode walking on the home body shows
      visibly smoother terrain than before at typical walking-camera distance, and orbital `Close`-tier
      relief looks smoother without a silhouette-scale change.

## Implementation notes — conventions to follow

- XML doc comments on every public member, matching the density and citation style already used in
  `BodyElevationSampler.cs` and `SceneMapAsset.cs` (inline references to the plan doc where behaviour is
  non-obvious, e.g. "not interpolating by design, see plan 008").
- `sealed` on any new class that isn't meant to be inherited from, matching existing style
  (`BodyElevationSampler` itself is `sealed`).
- No defensive exception handling for conditions that can't occur given this file's own callers (e.g. don't
  add null-checks inside `SampleOne` for a `binding` that's always well-formed by the time it arrives) —
  this project's convention, restated in root `CLAUDE.md`, is to trust internal invariants and only validate
  at real boundaries.
- Stop before committing. Do not run `git add`/`git commit`/merge — leave the working tree for review.
