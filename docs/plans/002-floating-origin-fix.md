# 002-floating-origin-fix.md — Focused body cancels to exact origin

## Goal
Eliminate float32 cancellation noise that makes the focused body render offset from (0,0,0) by ~2000+ display units. Replace the two-stage `ProjectToCameraLocal(root) + SimToDisplay(hop)` pattern with a single `(simPos - origin).SimToDisplay()` computation per body.

## Problem

### Observed bug
When Tab-cycling focus to Kerbin, DebugOverlay logs show:
```
Kerbin [#5]: sim=(1.343279E+010,2.125017E+009,0...) 
             display=(-0.06, 2125.017, -2124.637)
Sun display local=(-1.343285E+010,-2.124637E+009,0...)
```

Kerbin should be at/near (0,0,0) when focused, but displays at Y≈2125, Z≈-2124. Sun's Y value leaks into BOTH channels via the computation chain.

### Root cause
`GetBodyDisplayPosition` computes display position in two stages:
```
// Stage 1: root body
root_display = ProjectToCameraLocal(rootPos, origin) → sim-relative vector
root_display = SimToDisplay(rotated_root_vector)     → scales by Factor ≈1e-6

// Stage 2: child body  
child_diff = childSimPos - parentSimPos               // double Vec3 subtraction
hop_display = SimToDisplay(child_diff)                // × Factor + Y/Z rotate
result = parent_display + hop_display                 // float32 addition
```

For focus on Kerbin (origin = Kerbin.sim):
- Sun proj ≈ (1.5e10, 2.1e9, 0) × 1e-6 → (15000, 2100, 0) in display space
- Kerbin→Sun hop ≈ (-1.5e10, -2.1e9, 0) × 1e-6 → (-15000, -2100, 0)
- Addition: (15000, 2100, 0) + (-15000, -2100, 0) → should cancel to ~(0,0,0)

**But**: these values require ~34 bits to represent precisely. Float32 mantissa is only 23 bits (~7 digits), leaving insufficient precision for clean cancellation. The residual noise appears in all three channels, producing large apparent offsets from origin.

### Why previous fixes didn't help
- `ComputeScaledDoubleOffset` (commit 5373efd): still applies SimToDisplay separately to each component. Arithmetic equivalent to original code.
- Interpolation doesn't affect absolute positions, only smooths between them.
- Double-precision sim data is correct — the bug lives entirely in the rendering pipeline's float32 accumulation step.

## Solution

Replace the nested recursive computation with direct relative-vector computation for every body:

```csharp
// For ALL bodies:
relative = bodySimPos - origin                     // Vec3 subtraction in doubles
display = SimToDisplay(relative)                   // single scale + rotate
cache[bodyId] = display
return display
```

No recursion. No accumulation. One transform per body. Focus body always yields exactly (0,0,0).

For child-body hierarchies, accumulate parent→child hops **in doubles**, then apply SimToDisplay once at the end of the chain:

```csharp
// Accumulate hops as Vec3 deltas in double precision:
accumulatedDelta = childToParentDiff + grandparentToChildDiff + ...
// Then ONE transform:
display = SimToDisplay(accumulatedDelta)
```

With ≤3 hops in real planetary systems, the accumulated delta stays small enough that float32 casting introduces negligible error.

## Design Decisions

| Decision | Choice | Rationale |
|----------|--------|-----------|
| Use `origin` vs `focusBodyId` param | Keep `origin` param | `origin` (= CameraOriginInertial) IS the sim-position of the focus entity. Already passed to caller. Extra lookup unnecessary. |
| Child accumulation in doubles or floats? | Doubles | Avoid accumulating float errors across parent hops. Cast to float only in final SimToDisplay. |
| Preserve cache semantics? | Yes | Cache key remains bodyId. Caller creates fresh Dictionary per frame (BodyRenderer, OrbitLineRenderer). Caching behavior unchanged. |
| Handle focusBodyId < 0 (vessel follow)? | Fallback to `frame.CameraOriginInertial` as origin | Same as today: use vessel position as reference point. |

## File Changes

### `DisplayScale.cs` (`unity/Assets/Periapsis/Scripts/DisplayScale.cs`)
**What changes:**
1. Remove `ComputeScaledDoubleOffset()` method (no longer needed — deltas computed inline in doubles)
2. Refactor `GetBodyDisplayPosition()`:
   - Remove root-vs-child branch distinction
   - Compute `relative = simPos - origin` directly in double precision
   - Transform: `new Vector3((float)(relative.X * Factor), ...)` with Y/Z swap
   - For children: accumulate parent→child Vec3 diffs in doubles, apply SimToDisplay once
   - Cache result keyed by bodyId (unchanged semantics)
3. Update `BuildParentMap()` call site (still used for O(1) parent lookup)
4. Update doc comments to reflect new algorithm

**Before → After signature:**
```csharp
// Before: uses origin parameter recursively, mixes ProjectToCameraLocal + hops
public static Vector3 GetBodyDisplayPosition(int bodyId, World world, Vec3 origin, Dictionary<int, Vector3> cache)

// After: same signature, cleaner internal logic
// (no API change required for callers)
```

### `BodyRenderer.cs` (`unity/Assets/Periapsis/Scripts/BodyRenderer.cs`)
**What changes:** None (API-compatible — GetBodyDisplayPosition signature unchanged). Just benefit from fixed algorithm.

### `OrbitLineRenderer.cs` (`unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs`)
**What changes:** Same — API-compatible. `SampleOrbit()` adds centreDisplay to sample positions; centreDisplay now comes from cleaner algorithm.

### `DebugOverlay.cs` — no changes
HUD/debug logging continues to work. Display positions shown will now be correct.

## Implementation Steps

1. **Refactor `GetBodyDisplayPosition()` in DisplayScale.cs:**
   - Remove `else { // root body }` branch that calls `CameraProjection.ProjectToCameraLocal`
   - Remove `ComputeScaledDoubleOffset()` helper method
   - Implement unified path: compute relative vec3, accumulate hops if child, apply SimToDisplay once
   - Keep cache mechanism and BuildParentMap intact
   - Update XML doc comment

2. **Verify no compile errors** in dependent files:
   - BodyRenderer.cs (reads frame.CameraOriginInertial, passes to GetBodyDisplayPosition)
   - OrbitLineRenderer.cs (same pattern)
   - DebugOverlay.cs (calls GetBodyDisplayPosition in LogBodyPositions if present)

3. **Test in Unity:**
   - Launch FreePlay scene
   - Focus on Kerbin → verify it renders at/near (0,0,0)
   - Zoom out → verify all bodies at correct proportional distances
   - Cycle focus (Tab) through multiple bodies → verify each lands cleanly at origin
   - Increase timeScale → verify no positional jitter/new glitches introduced

## Verification

### Expected results after fix
| Test case | Before fix | After fix |
|-----------|-----------|-----------|
| Focus on Kerbin, Kerbin display pos | ~(-0.06, 2125, −2124) | Exactly (0, 0, 0) |
| Sun display pos when focused on Kerbin | ~(-15000, 2100, −2125) | ~(-15000, 2100, −2125) (same, no regression) |
| Moon display pos (focused on Kerbin) | ~(+86, 0, ±small) noise | ~(+86, 0, 0) (clean) |
| All roots render at origin when focused | Off by ~2000 units | At (0, 0, 0) |
| TimeScale = 15120, visual stability | Jumping/jittering | Smooth motion (interpolation unchanged) |

### Unit test (add to tests/Periapsis.Sim.Tests/)
```csharp
[Fact]
public void GetBodyDisplayPosition_focusedBodyReturnsZero()
{
    // Arrange: sun at (0,0,0), Kerbin at (1.5e10, 2.1e9, 0), focus = Kerbin
    var world = CreateTestWorld();
    var kerbinPos = new Vec3(1.5e10, 2.1e9, 0);
    var origin = kerbinPos;                          // camera at Kerbin's sim position
    
    // Act: get Kerbin's display position
    var cache = new Dictionary<int, Vector3>();
    var kerbinDisplay = DisplayScale.GetBodyDisplayPosition(kerbinId, world, origin, cache);
    
    // Assert: focused body must be exactly at origin
    kerbinDisplay.Should().Be(Vector3.zero);
}

[Fact]
public void GetBodyDisplayPosition_childBodyAccumulationIsClean()
{
    // Arrange: 3-level hierarchy: Sun(origin) ← Kerbin ← Moon, focus = Moon
    // Each hop should accumulate in doubles, transform once at end
    
    // Act + Assert: Moon at (0,0,0), Kerbin and Sun at expected offsets
    // Verify no large-channel leakage into Y/Z of focused body
}
```

## Risk / Trade-offs

| Concern | Impact |
|---------|--------|
| Algorithm changes may break existing visual behavior | Low — mathematically equivalent transform, just fewer intermediate casts. Visual output should match except for the focused-body cancellation which was previously buggy |
| Child-hop accumulation in doubles | Negligible — real systems have ≤3 hops (Sun←Kerbin←Moon). Even with 10 hops, double accumulation error < ε × sum ≈ 10⁻¹⁵ m, far below any visible threshold |
| Code becomes shorter (fewer branches) | Positive — removes dead-code path (root branch that did ProjectToCameraLocal + SimToDisplay independently) |
| Cache invalidation semantics unchanged | Safe — callers already create fresh Dictionary per frame, so focus changes don't corrupt stale entries |
