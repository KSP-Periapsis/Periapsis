# 023d — Task: Planning nodes and ghost orbits

Read `docs/plans/023d-manoeuvre-nodes.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Run `unity/sync-plugins.ps1` after `sim/` changes.

## ⚠ Known bugs — orbit line rendering (researched 2026-09-05)

**Critical for testing this task.** The ghost line (Block 3) shares `OrbitLineRenderer` with the
live vessel line, so these bugs must be fixed first. Investigated via Unity MCP with two crafts in
orbit, map view active.

### Bug 1 — Shadow casting on all orbit lines

`GetOrCreateLine` (~line 643) never sets `shadowCastingMode = Off`. Every `LineRenderer` defaults
to `ShadowCastingMode.On`. Confirmed at runtime: both `OrbitLine_0` and `OrbitLine_1` report
`castShadows: true`, `shadowCastingMode: 1`. For transparent lines this is pure waste — it doubles
the render cost (shadow pass + regular pass) for every line.

**Fix:** add `lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off` in
`GetOrCreateLine`, right after the other `lr.*` assignments.

### Bug 2 — Forward path rebuilt every frame in physics mode

`GetOrRebuildVesselPath` (~line 420) has a `!burning` guard on the cache check. `burning` is true
whenever `FlightMode == FlightMode.Physics` (~line 269), which means a **coasting** craft in
physics mode still rebuilds the entire 2048-sample `ForwardOrbitPath.Sample` every single frame.
That method calls `BodyPropagator.ComputeAll` at each of 2048 time steps — roughly 70,000 body
propagations per frame for 2 vessels. This is the FPS killer.

Body orbit lines don't suffer this because their `CachedOrbit` only rebuilds on shape change
(a, e, i, Ω, ω), not per frame.

**Fix:** remove the `!burning` guard from the cache check. The element comparison in
`CachedVesselPath.Matches` already handles staleness from burns — if elements changed, the cache
misses and rebuilds; if they haven't (coasting), the cache hits. The `!burning` guard is redundant
and harmful.

### Bug 3 — Orbit line only visible on the back half of the planet

The orbit line is visible only on the hemisphere facing away from the camera. The near side
(between camera and body) is missing. The shader uses `ZTest LEqual` + `ZWrite Off` in the
transparent queue — the body renders opaque first and writes depth. The far side of the orbit
(behind the body) should fail the depth test and be occluded; the near side should pass and be
visible. The observed behaviour is the opposite of what the depth test should produce.

**Investigated 2026-09-05, unresolved.** Bugs 1–2 were fixed (shadow casting, cache bypass) but
the visibility issue persists. The ghost line (cyan) is always visible because it's drawn by a
separate method (`UpdatePrimaryGhostLine`) with no visibility restrictions.

**Attempted fixes that did not work:**
- Changed shader to `ZTest Always` — line renders through planet but front half still missing
- Set `allowOcclusionWhenDynamic = false` — no effect
- Set large bounds (1000x1000x1000) on LineRenderer — no effect
- Set bounds after `SetPositions` to prevent recalculation — no effect

**Likely cause:** The orbit line positions may be calculated incorrectly, or Unity's frustum
culling is hiding the front half despite large bounds. The issue appears when the camera stops
zooming in map view, suggesting it's related to camera state or LOD tier changes. Needs deeper
investigation into the rendering pipeline or orbit position calculation.

**Deferred to plan 028** (2026-09-06). The ghost line and transfer arc work correctly; this
visual bug on the live orbit line is a separate rendering investigation.

## Future optimization — Ghost line preview (noted 2026-09-05)

**Problem:** The current ghost line preview propagates the full post-burn orbit, which is expensive
for long-duration transfers (e.g., interplanetary). Even with async calculation on a background
thread, this can cause delays.

**Optimization idea:** Instead of propagating the full post-burn orbit, draw two segments:
1. **Current SOI segment**: Show the current orbit from now to the SOI exit (or node UT if no exit).
   This is already fast and accurate.
2. **Transfer segment**: Calculate where the current body (e.g., Kerbin) will be at the node UT,
   then draw the Hohmann transfer arc from that future position to the target body. This is much
   faster because we don't propagate the full post-burn orbit — we just calculate the transfer
   parameters and draw the arc directly.

**Benefits:**
- Much faster calculation (no full orbit propagation)
- More physically accurate (transfer happens from where the body WILL be, not where it is now)
- Clearer visual of the actual transfer trajectory

**Implementation:** Would require modifying `ManoeuvrePlan.Preview` to return two segments instead
of one, and updating `OrbitLineRenderer.UpdateGhostLine` to draw both segments. The transfer
segment would be calculated from the Hohmann transfer parameters (already available in
`HohmannPlanToBodyResult`).

**Status:** Not implemented. Current async calculation is sufficient for now, but this optimization
would be a nice improvement for future work.

## Known issues — Ghost line visualization (noted 2026-09-05)

**Issue 1: Low poly at periapsis.** The ghost line uses uniform sampling (2048 points over the full
orbit), which results in low polygon density at periapsis (the start of the transfer) where the
vessel is moving fastest. This makes the line look jagged or angular near the node.

**Fix:** Use adaptive sampling — more points near periapsis, fewer near apoapsis. Or use a fixed
angular step instead of fixed time step.

**Issue 2: Line may pass through the planet.** The ghost line shows the post-burn trajectory in the
current SOI, but doesn't account for the planet's position at future times. If the transfer orbit
has a low periapsis, the line may visually pass through the planet body, even though the actual
trajectory doesn't (because the planet moves).

**Fix:** When drawing the ghost line, check for intersections with the planet body and either:
1. Stop the line at the intersection point, or
2. Offset the line to avoid the planet, or
3. Document this as a known limitation and accept it (the line is a preview, not a precise trajectory).

**Issue 3: Solar orbit shows full orbit instead of transfer arc.** For interplanetary transfers,
after the SOI exit, the ghost line shows a full orbit around the sun starting from the SOI exit
point, rather than showing just the transfer arc from the SOI exit to the target body's SOI. This
makes the visualization cluttered and hard to read.

**Fix:** When drawing the next SOI segment (after SOI change), limit the sampling to just the
transfer arc to the target body, not a full orbit. This requires knowing the target body's position
at the arrival time and stopping the sampling when the trajectory intersects the target's SOI.

**Status:** Not fixed. Both issues are cosmetic and don't affect the actual manoeuvre execution.
The ghost line is a visual aid, not a precise trajectory plot.

## Future enhancements (noted 2026-09-05, handover for next thread)

**Enhancement 1: Navball marker for burn direction.** The snapshot has the manoeuvre node's Δv
components (prograde, normal, radial), but there's no visual marker on the navball showing where
to point the craft for the burn. This would be a helpful visual aid, similar to KSP's manoeuvre
node marker on the navball.

**Implementation:** Add a marker to the Navball script that reads the burn direction from the
snapshot and displays it as a colored indicator (e.g., a small triangle or arrow) on the navball
surface, pointing in the direction of the burn.

**Enhancement 2: Manoeuvre node marker on ghost line.** Add a visible marker (e.g., a blue sphere
or diamond) on the ghost line at the exact location of the manoeuvre node. This would make it
clear where the burn will happen, especially useful for timing the burn correctly.

**Implementation:** In `OrbitLineRenderer.UpdateGhostLine`, after drawing the ghost line, add a
small sphere or marker at the node's position (calculated from the node's UT and the vessel's
orbit). The marker should be a distinct color (e.g., bright blue) and visible in both map view
and close view.

**Enhancement 3: Ghost line visualization fixes.** See "Known issues" section above:
- Low poly at periapsis (adaptive sampling)
- Line may pass through planet (intersection detection)
- Solar orbit shows full orbit instead of transfer arc (limit sampling to transfer arc)

**Enhancement 4: Optimized ghost line calculation.** See "Future optimization" section above:
Instead of propagating the full post-burn orbit, draw two segments:
1. Current orbit to SOI exit
2. Transfer arc from body's future position at node UT to target

This would be much faster and more physically accurate.

**Priority:** Enhancement 2 (node marker) is probably the most useful for gameplay. Enhancement 1
(navball marker) is also helpful. Enhancements 3 and 4 are nice-to-have visual improvements.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Vessel/ManoeuvreNode.cs` | Existing DTO |
| `sim/Vessel/RailsPropagator.cs` | `PreviewManoeuvre` / `ExecuteManoeuvre` |
| `sim/Orbit/ForwardOrbitPath.cs` | Ghost samples |
| `sim/Orbit/TrueAnomalyTiming.cs` | Default node placement |
| `sim/Orbit/OrbitalBasis.cs` | Burn direction for navball / hold |
| `tests/Periapsis.Sim.Tests/PreviewManoeuvreTests.cs` | Behaviour to match |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Where the ghost line goes |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | `IsMapView` — do not rebind `M` |

## Block 1 — ManoeuvrePlan

**File:** `sim/Vessel/ManoeuvrePlan.cs` (new)

- Ordered list of nodes, selected index.
- Add at UT (must be ≥ vessel UT), edit components, delete.
- `Preview(vessel, bodies, positions, maxStep)` → rails vessel, no mutation.
- Keep this type Unity-free.

**Acceptance:** `ManoeuvrePlanTests`.

## Block 2 — Session + snapshot

**File:** `DemoFreePlaySession.cs`, `FlightHudSnapshot.cs`

- Session owns a `ManoeuvrePlan`.
- Add-node uses current primary rails (or physics→rails when legal). Default UT = now +
  a quarter period on a bound ellipse; otherwise fail with a reason string.
- Execute: rails → `ExecuteManoeuvre` + replace primary; physics → no impulse.
- Snapshot: selected node Δv, UT, burn direction for the navball.

If 023b’s `Manoeuvre` hold exists, feed the burn direction.

**Acceptance:** tests through the session, not only the plan type.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 3 — Ghost line

**File:** `OrbitLineRenderer.cs`

- Second polyline from `ForwardOrbitPath` on the previewed vessel.
- **Model it on the existing `_vesselPatchLines` dictionary** (same file, next to
  `_vesselLines`): a per-vessel-index `LineRenderer` map with its own colour field, reusing
  the shape-cache and rebuild path. Do not write a new line-management scheme.
- Distinct colour, same pixel-width policy (`maxOrbitWorldWidth`) as the live vessel line.
- Hidden when there is no node or preview failed.

**Acceptance:** in Play mode, raising prograde Δv visibly changes the ghost, not the live
line.

## Block 4 — HUD

**File:** `FlightHud.cs` (and navball marker if the snapshot has the vector)

- Add / delete / execute.
- Edit prograde, normal, radial, and time (or anomaly).
- Show |Δv| and UT.
- Execute is a no-op in physics except for a short HUD note (“fly the burn”).

**Acceptance:** map view not required for the HUD to work, but the ghost is easier to see
there. `M` still toggles map framing.

## Implementation notes

- Do not invent a second impulse integrator.
- Do not hand-edit the scene; `OrbitLineRenderer` is already on SimHost.
- British spelling: manoeuvre, matching existing types.

## Done when

- [ ] Tests green, plugins synced
- [ ] Ghost is preview-only
- [ ] Umbrella unchanged-flight check
- [ ] Stop before commit
