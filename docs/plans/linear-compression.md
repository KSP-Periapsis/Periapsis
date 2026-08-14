# Linear Compression Plan — v2

## Goal
Replace the mixed exponential/logarithmic/compressed scaling system with **pure linear scaling**, **no clamping**, **no tier-based overrides**. Preserve exact real-world proportions: ratio of any two distances = ratio of their display distances. Body radii and orbit SMA scale by the same Factor. This gives a real 1:10 solar-system snapshot that fits safely inside f32 coordinate range.

## Current State (to be discarded)

| Quantity | Current formula | Problem |
|----------|----------------|---------|
| Body radius | `radius × Factor`, clamped to MinRadius | Clamping crushes proportionality for small bodies |
| Root-body position | Square-root compressed beyond 100 m (`100 + 0.3√(d/100)`) | Distorts all inter-planetary spacing ratios |
| Nested-orbit offset | Distance × Factor, clamped to MinRadius | Different formula from root bodies AND clamped |
| Orbit sampling | Routes through `CompressHopOffset` (log if parent is root, linear otherwise, also clamped) | Orbit shapes depend on ancestor tree, not on real geometry |
| LOD tiers | Affect body size in addition to visibility | Adds branches that fight uniform scaling |

**Root cause**: Three independent formulas (sqrt compression, linear Factor, power-law) plus per-function clamping. Bodies, positions, and orbits do not share a single mathematical operation.

## Design Principles

1. **One multiplier — zero exceptions.** `WorldScale.Factor` multiplies every raw length: body radius, inter-body displacement, orbit SMA. No `Max(MinRadius, ...)`. No `if (magnitude > threshold)`. No clamping anywhere.
2. **Linear, always.** `display = sim_value × Factor`. Nothing else.
3. **Proportions are sacred.** Earth's orbit radius : Mercury's orbit radius must equal their display distance from the Sun. Earth's radius : Moon's radius must equal their display radii. This is the entire purpose.
4. **f32-safe by construction.** Camera at origin (floating origin) — only offsets from camera exist in Unity. With Factor tuned correctly, largest offset stays well within f32 precision headroom. No compression needed for precision; f32 provides ~7 decimal digits natively.

## Target Values

Default `Factor = 1e-6` (simulation-space metres, which are already 1:10 compressed from real SI):

| Quantity | Sim value (metres) | Display value | Notes |
|----------|-------------------|---------------|-------|
| Kerbin diameter | 12 742 000 | ~12.7 | Comfortably walkable — metres-scale features visible |
| Sun radius | 69 600 000 | 69.6 | Large sphere, clearly bigger than planets |
| Mercury orbit | ~5.8e9 | 5 800 | Inner planetary zone |
| Kerbin orbit | ~1.5e10 | 15 000 | ~15 km circle, reasonable to fly around |
| Kerbin SOI | ~1.2e9 | 1 200 | Moon zone sits well outside planet surface |
| Eeloo orbit | ~9.7e10 | 97 000 | Outer edge of system |
| Sun→Eeloo gap | ~9.7e10 | 97 000 | Within f32 (3.4e38), precision ~= 0.01 m at this distance |

With Factor = 1e-6:
- **Surface walking**: Kerbin ≈ 12.7 units across → metre-level terrain features resolve to centimetre-scale in Unity. Sufficient for ground-scale traversal later.
- **f32 safety**: Largest offset ≈ 97 000. f32 at 97 000 has ~5 significant digits → absolute precision ~0.01 units (1 cm). No precision loss from coordinate magnitude.
- **Whole-system visibility**: System spans ~100 km in display units. User zooms in to inspect individual planets; zooms out to see planetary relationships.

Factor can be adjusted up/down incrementally. Everything stays proportional regardless.

## Target Functions

### `WorldScale` constants
```csharp
public static class WorldScale
{
    public static float Factor = 1e-9f;   // SINGLE multiplier — everything uses this
}
```
No `MinRadius`. No clamping constants.

### `DisplayScale.ComputeDisplayRadius(realRadiusMetres)`
```csharp
public static float ComputeDisplayRadius(float radiusMetres) =>
    radiusMetres * WorldScale.Factor;
```
Single multiplication. No `Mathf.Max`. No floor. Small bodies may render tiny — that's correct.

### `DisplayScale.SimToDisplay(Vector3 simOffset)` — NEW unified name
```csharp
public static Vector3 SimToDisplay(Vector3 simOffset)
{
    var mag = simOffset.magnitude;
    if (mag < 1e-10f) return Vector3.zero;  // only guard against div-by-zero
    return simOffset * WorldScale.Factor;     // UNIFORM scaling, no branches
}
```
Same operation regardless of whether the offset is a body radius, an orbital displacement, a root-body position, or a nested moon orbit. Direction preserved, magnitude scaled linearly.

The `1e-10f` zero-guard replaces the old `1e-6f` guard (which guarded against the `compressed / magnitude` division in the sqrt path). Under linear scaling, `simOffset * Factor` doesn't divide by magnitude at all, so the guard exists only as a defensive boundary for callers that might pass exactly zero. It can be removed once all callers verify non-zero before calling.

### `DisplayScale.GetBodyDisplayPosition(bodyId, world, origin, cache)`
```
if cached → return cached

if body has parent P:
    diff = bodySimPos - parentSimPos         // double-subtracted Vec3
    hopDisplay = SimToDisplay(diff)           // × Factor
    return GetBodyDisplayPosition(P, ...) + hopDisplay

else:
    // root body (star)
    local = CameraProjection.ProjectToCameraLocal(bodySimPos, origin)
    return SimToDisplay(new Vector3(local.X, local.Z, local.Y))
```

Both branches use `SimToDisplay` — identical code path. Positions are accumulated as sums of constant-scale hops. No special case for root vs nested.

### `DisplayScale.SimToDisplayDouble(double dx, double dy, double dz)` — optional helper
For cases where we want to delay the float cast until after multiplication:
```csharp
public static Vector3 SimToDisplayDouble(double x, double y, double z) =>
    new Vector3((float)(x * Factor), (float)(y * Factor), (float)(z * Factor));
```
This ensures the multiplication happens in double precision, minimizing rounding before the final cast. Not critical for correctness since `CameraProjection` already casts to float before passing to DisplayScale, but useful for clarity.

## What Gets Removed

| Item | Where | Why |
|------|-------|-----|
| `WorldScale.MinRadius` constant | DisplayScale.cs | Clamping destroys proportionality |
| `CompressDistance()` entire function | DisplayScale.cs | Sqrt curve — replaced by uniform × Factor |
| Conditional `if (magnitude > 100f)` block | DisplayScale.cs | Threshold branching — gone under linear policy |
| `parentIsRoot` parameter on `CompressHopOffset` | DisplayScale.cs | Root/nested distinction removed |
| `CompressNestedOrbitOffset()` | DisplayScale.cs | Merged into single `SimToDisplay` |
| Zero-guard `1e-6f` on distance calculations | DisplayScale.cs (multiple sites) | Can simplify to `1e-10f` or be eliminated entirely |
| All power-law / fallback formulas | Any file | Linear-only policy |

## What Stays Unchanged

| Item | Treatment |
|------|-----------|
| LOD tiers (System / Soi / Close) | Visibility toggles ONLY. No effect on body size, position, or orbit formulas. Tier decisions happen elsewhere in the renderer pipeline |
| `ComputeTier` / `ComputeTierWithHysteresis` | Untouched — these operate on camera distance and body display radius independently |
| `CameraProjection.ProjectToCameraLocal` | Untouched — sim-double to float32 projection is the precision bridge, not a compression step |
| Orbit visibility rules (moons hidden at System tier) | Untouched — visibility is separate from geometry |
| `WorldScale.Factor` — just the VALUE changes, not the existence | Default goes from 1e-5 to 1e-9 for fitting full system |

## Changes by File

### `DisplayScale.cs` — main refactoring
1. Delete `WorldScale.MinRadius` constant
2. Change `WorldScale.Factor` default from `1e-5f` to `1e-9f`
3. `ComputeDisplayRadius()`: remove `Mathf.Max`, return plain multiplication
4. Rename `CompressPosition` → `SimToDisplay`, remove sqrt/threshold branches, return `offset × Factor`
5. Merge `CompressHopOffset` and `CompressNestedOrbitOffset` into the same `SimToDisplay` operation
6. `GetBodyDisplayPosition`: remove `parentIsRoot` branch logic, use unified `SimToDisplay` in both paths
7. Pre-build parent-id map in `GetBodyDisplayPosition` (replace N² LINQ scan with O(N) dict lookup)

### `BodyRenderer.cs` — remove size overrides
- `UpdateBody()`: `go.transform.localScale = Vector3.one * displayRadius * 2f;` — this line stays but `displayRadius` now comes from unclamped `ComputeDisplayRadius`
- LOD tiers control **only** visibility via `go.SetActive(visible)`. No tier-dependent scaling adjustments anywhere
- Keep hysteresis in `ComputeTierWithHysteresis` — it prevents zoom-boundary flicker

### `OrbitLineRenderer.cs` — unified orbit positioning
- `SampleOrbit()`: replace `DisplayScale.CompressHopOffset(...)` with `DisplayScale.SimToDisplay(...)`
- Orbit lines become perfect ellipses centered on parent's display position, perfectly sized relative to parent body
- Remove `parentIsRoot` routing; `SimToDisplay` handles everything uniformly

### `SolarSystemCamera.cs` — minor adjustment
- `distance` field semantics unchanged (already in display units)
- Adjust default `distance = 200f` **upward** to match Factor scale. With Kerbin at ~12.7 units diameter and SOI at ~1 200 units, defaults like `distance = 3000–5000` give a comfortable view of focused planet + moon zone. At System tier zoom-out, distance can climb to tens of thousands for full-system overview.
- `FocusedBodyDisplayRadius` property unchanged — relies on `ComputeDisplayRadius` which now has no clamping

### `DebugOverlay.cs`
- HUD continues to show LOD/debug info. `LogBodyPositions()` already prints `WorldScale.Factor` and computed radii — useful for verifying proportions manually

## Implementation Order

1. **Add `SimToDisplay()` in `DisplayScale.cs`** — single function `return offset × Factor`. No deletions yet. Add it alongside existing functions.
2. **Simplify `ComputeDisplayRadius()`** — remove `Mathf.Max`, return plain multiplication.
3. **Replace `GetBodyDisplayPosition()` callsites** — switch `BodyRenderer`, `OrbitLineRenderer`, and `UpdateVesselOrbits` to use `SimToDisplay()` instead of `CompressHopOffset()` / `CompressPosition()`. Build parent map to avoid LINQ N².
4. **Run visual test** — launch Unity, focus on Kerbin, verify Mun/Minmus at correct proportional distances. Zoom out to system view, verify all planets at correct relative spacing.
5. **Delete old functions** — `CompressDistance`, old `CompressPosition`, old `CompressHopOffset`, old `CompressNestedOrbitOffset`. Clean comments.
6. **Tune Factor** — iterative: start at 1e-9, observe sun radius and outer planets, bump up/down as needed. Document final value.

## Verification

### Unit tests (C#)
- **Identity**: `ComputeDisplayRadius(1000) == 1000 × Factor` (exact check: `Assert.AreEqual(1000 * Factor, result)`)
- **Proportion equality**: `ComputeDisplayRadius(r1) / ComputeDisplayRadius(r2) == r1 / r2` for arbitrary r1, r2
- **Position cascade**: given parent sim pos `(0,0,0)`, child sim pos `(1e10, 0, 0)`, display child pos should be `(1e10 × Factor, 0, 0)` — no compression deviation
- **No-clamp test**: `ComputeDisplayRadius(0.001)` returns `0.001 × Factor`, NOT clamped to any minimum
- **Zero-input**: `SimToDisplay(Vector3.zero)` returns `Vector3.zero`

### Visual tests
1. **All planets at correct angular spacing from Sun** — Mercury closest, Eeloo farthest, ratios match real values
2. **Moons proportional to parent orbits** — Mun at ~3% of Kerbin orbit radius (relative to real SMA ratio)
3. **Sun radius visibly larger than Earth radius** — by correct factor (~109×)
4. **Orbit lines enclose body spheres** — no gaps, no overlaps due to inconsistent compression
5. **Zoom smoothness** — no pop/jitter at any LOD boundary (tier transitions are visibility-only now)
6. **Surface-scale body size** — Kerbin spans >10 units in diameter, enough room to "stand" on it
7. **MOON clearly separated from parent surface** — Kerbin SOI (~1 200 display units) vs Kerbin radius (~6.4) gives clear gap between planet surface and moon zone

## Risk / Trade-offs

| Concern | Mitigation |
|---------|-----------|
| At Factor = 1e-6, outer planets spread far — Eeloo orbits at ~97 000 units | Correct proportionality requires it. User zooms in to inspect individual systems. The camera's near plane and FOV handle framing; coordinate compression does not. |
| At Factor = 1e-6, sun radius ≈ 70 units may dominate screen when focused on inner planets | Physically correct (Sun IS 109× wider than Earth). If Sun gets in the way during close focus, that's a camera/framing problem, not a scale problem. LOD visibility rules can hide non-focused bodies at appropriate tiers |
| Without MinRadius floor, very small radius bodies could produce near-zero transform scales | Physics-correct. Future fix: skip rendering bodies below some radius threshold, or apply per-body LOD exaggeration — neither is a global clamp |
| f32 precision loss at large offsets (Eeloo orbit ≈ 97 000) | f32 at 97k has ~5 significant digits → ~0.01 m absolute error. When camera focuses on Kerbin, only local offsets (≤ few thousand units) matter — sub-millimetre precision there |
| Kerbin orbit spans ~15 km display units — long lines for orbit renderers | OrbitLineRenderer already samples 128 points per orbit. 15 km circumference is trivial for a LineRenderer. No performance concern |
| Surface features later: need metre-level precision on a 12-unit body | Unity renders metres as centimetres of object size. A 2-metre tall character would be ~1/6000th of Kerbin's diameter — easily representable in float32. Later terrain system should use local coordinates relative to surface point |
