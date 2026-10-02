# 059-prograde-body-spin.md — Put the sea east of the space centre

**Status:** DONE (squash-merged to `main` as `3a998a2`; status line corrected in plan 063 — it was never updated from the approval stage). Branch `059-playtest-fixes` (user's playtest branch, cut from `main` after
058, `2f9be77`).

## Goal

The planet looks the right way round. Standing at the space centre the sea is to the east, the navball's
heading 90° points out over it, the sun rises on that side, and a launch toward heading 90° gets the
planet's rotation for free. Zooming out, the textured globe shows the same coastline in the same place as the
close terrain, with no jump when the view switches between them.

---

## Problem

### Observed (user, playtest 2026-09-28)
- Close terrain: the coastline at the space centre runs to the **north**; it should be to the **east**.
- Zoomed out to the textured globe: the map looks **mirrored east/west and turned ~90° about the pole**, and
  does not match the close terrain.

### Measured (harness + MCP, 2026-09-28)
1. **The two shipped maps agree with each other.** Land/sea masks of the elevation map (`kerbin_height_new`,
   4096×2048) and the scaled-space colour map (8192×4096) match on **91 %** of a 256×128 grid at identity;
   every flip/shift of u, v in 90° steps scores 48–64 %. So the data is self-consistent; the fault is how we
   lay it on the sphere or spin the sphere.
2. **The pad's texel is right.** Of the 8 ways to map the pad's longitude onto the map (plain/mirrored ×
   four 90° offsets), only the current one (`elevLon = 90° − geoLon` = 164.56°) puts the pad on coastal land:
   **+98 m** (the others: −750 … −1,320 m sea, or +431 / +1,090 m inland). Sea level is byte 76.5
   (`elevation = byte/255 × 5000 − 1500`).
3. **Around that texel the sea is at map −u and map +v.**
4. **The frame is a mirror image of geography, twice over, and the two cancel.**
   - `BodyFixedFrame.ToInertial` is R_z(−θ) and `SurfaceVelocity` uses ω = −2π/T: the planet spins
     **clockwise seen from +Z (north)** — retrograde. Surface points move toward decreasing geodetic longitude,
     which is map **+u**.
   - `NavReference` builds `right = Up × Forward` with forward = north (+Z). At +X that is X × Z = **−Y**,
     i.e. geographic *west* in this right-handed Z-up frame (east at +X is +Y). Heading 90° therefore points
     along the (retrograde) spin, so launches still gain rotation — which is why nothing felt broken.
   - Net effect: "east" everywhere is map +u, so the sea (map −u) reads as west, and map +v (north) as the
     coast "pointing north". With geographic east (+Y at +X, = map −u through `elevLon = 90° − geoLon`) the
     sea is **east and north-east** of the pad.
5. **The far globe uses Unity's built-in sphere mesh**, whose UV layout is not `EquirectUv`
   (`u = lon/2π + 0.5`, `lon = atan2(x, z)`). Terrain, sampler and maps all use `EquirectUv`; the far globe
   alone does not, hence the east/west flip and ~90° turn the user sees there.

Nothing in `docs/` records the spin direction; `docs/19` §"Sign trap" documents R_z(−θ) for frame
consistency, not as the planet's real sense. `BodyRecord.InitialPhase` is never set (θ₀ = 0), so no shipped
value depends on the sign.

### Why it matters
Beyond looks: the world is a mirror image of the original, so everything a player learned there (launch
east over the sea, runway orientation, where the sun rises) is reversed, and every later feature that reads
the corpus's geography inherits the mirror.

---

## Solution

### A. Far globe on the project's own UV convention (independent, do first)
- Replace the far globe's mesh (Unity's primitive sphere, `BodyDisplay.PrimitiveMesh`) with a latitude-
  longitude sphere generated in `data/Geometry` whose UVs are exactly `EquirectUv` of each vertex's direction,
  radius 0.5 so the existing `localScale` logic is untouched.
- Duplicate the vertex column at the antimeridian (u = 0 and u = 1) so the texture does not smear across the
  seam, and give the poles a fan per segment (u at the segment centre) so there is no pinch artefact.
- Normals radial; tangents analytic east, as the terrain chunks do (plan 058), so the normal map and height
  gradient on `BodyLOD` shade the same way near and far.
- Every body gets it (all bodies' scaled-space maps are authored in the same equirect layout). The Sun keeps
  its unlit material; only the mesh changes.
- Result: far globe and close terrain show the same coastline at the same place, before or after B.

### B. Prograde spin and a right-handed navball
Two sign flips, done together — either alone would make heading 90° a retrograde launch:
- **Spin.** `BodyFixedFrame.ToInertial` becomes R_z(+θ) and `FromInertial` its inverse; `SurfaceVelocity` uses
  ω = +2π/T about +Z. `DisplayScale.RotateBodyFixed` (documented as `FromInertial`) flips with it, and the
  Unity-side body yaw in `BodyRenderer` (`Quaternion.Euler(0, θ, 0)` on `Spin`) is re-derived so a body-fixed
  point stays under the same texel — the existing tests already pin that pairing; they are updated, not
  deleted.
- **Navball east.** `NavReference` uses `right = Forward × Up` (east = north × up), so heading 90° is geographic
  east (+Y at +X). Heading/pitch/roll, markers and manoeuvre directions follow from that triad.
- **One source of truth.** Every place that repeats the rotation matrix or ω by hand is routed through
  `BodyFixedFrame` (or asserted equal to it in a test), so the next sign question has one answer. The comments
  that currently disagree about which way `ToInertial` rotates are corrected.
- **Not changed:** the pad's texel (`elevLon = 90° − geoLon` stays — it is the one measured to be right), the
  maps, the sampler, the site placement code, orbital mechanics (inertial, sign-free).

### C. Docs
`docs/19-camera-and-origin-contracts.md` records the spin sense (prograde, anticlockwise seen from +Z), the
navball handedness, and the measurements above as the reason; its sign-trap paragraph is corrected in place
with the reason the old statement was wrong, per the project's correction rule.

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Geometry/LatLongSphere.cs` | New | Far-globe mesh data with `EquirectUv` UVs, seam and pole handling |
| `unity/.../Scripts/BodyRenderer.cs` | Modify | Far globe uses the new mesh (A); body yaw sign (B) |
| `unity/.../Scripts/QuadsphereMeshBuilder.cs` or new builder | Modify/New | Build a Unity `Mesh` (analytic tangents) from `LatLongSphere` |
| `sim/Frames/BodyFixedFrame.cs` | Modify | `ToInertial`/`FromInertial` R_z(+θ), `SurfaceVelocity` ω = +2π/T, comments |
| `unity/.../Scripts/DisplayScale.cs` | Modify | `RotateBodyFixed` sign + comment |
| `sim/Presentation/NavReference.cs` | Modify | `right = Forward × Up` |
| Any other hand-rolled rotation found in Block B1's sweep | Modify | Route through `BodyFixedFrame` |
| `tests/Periapsis.Sim.Tests/*` (BodyFixedFrame, PadCorotation, SurfacePhysicsStateFrame, BodyFixedDisplay, RunwaySpawn, RestingSurface, BodyPropagator, DemoFreePlaySessionFlight, NavAttitudeAngles, NavballFrameTravel, NavFrameLocal, FlightHudSnapshot, ManoeuvreDirection, DockingTarget) | Modify | Expected signs follow the new convention; intent unchanged |
| `tests/Periapsis.Data.Tests/LatLongSphereTests.cs` | New | UV = `EquirectUv(direction)`, seam duplicated, unit radius |
| New sim test (geography) | New | Sea east of the pad; surface velocity along heading 90° |
| `docs/19-camera-and-origin-contracts.md` | Modify | Spin sense + navball handedness, with the correction |
| `docs/plans/known-bugs.md` | Modify | Close the entry this plan fixes; record any follow-up (runway) |

---

## Implementation Order

1. **A — far globe.** `LatLongSphere` + tests; Unity mesh builder; swap it in for `PrimitiveMesh`. Verify near
   and far show the same coastline (harness screenshot at the swap distance) before touching any sign.
2. **B1 — sweep.** List every rotation-by-θ, ω, and horizon-triad construction in `sim/` and `unity/`
   (start from `ToInertial`, `FromInertial`, `RotateBodyFixed`, `SurfaceVelocity`, `RotationAngle`, `spinY`,
   `Cross(up, forward)`); record the list in the task doc.
3. **B2 — geography test first.** A sim test that fails today: at the stock pad, the direction of the planet's
   surface velocity equals navball heading 90°, and the sampler finds sea within 3° along that heading.
4. **B3 — flip.** Spin sign in `BodyFixedFrame`, `DisplayScale`, `BodyRenderer` yaw; navball triad; route the
   sweep's hand-rolled copies through `BodyFixedFrame`. Update the pinned tests.
5. **B4 — in-game checks** with the harness (see Verification), then docs (C).

---

## Verification

**Functional (harness, in the Editor):**

| Check | Before | After |
|---|---|---|
| Sea direction from the pad (sampler, along navball heading) | heading ~270° / 0° | heading ~90° (east/north-east) |
| Surface velocity at the pad vs navball | along heading 90° | along heading 90° (unchanged — both flipped) |
| Rotation gain for a heading-90° launch | +~175 m/s | +~175 m/s |
| Sun rises (sun elevation increasing) on the side of heading | 270° | 90° |
| Far globe vs close terrain at the swap distance | coastline jumps / mirrored | same coastline, same place |
| Screenshot from above the pad, navball heading 90° to screen right | sea left/up | sea right |

**Regression:** pad spawn height and resting contact unchanged (landed craft still at rest, no sinking);
runway spawn lies level on the runway; orbits from a heading-90° launch reach LEO with the same Δv as before
(±5 %); quicksave/quickload of a landed and an orbiting craft; navball markers (prograde, normal, target) still
agree with velocity; all sim and data suites green.

**Unit:** `LatLongSphere` UVs equal `EquirectUv` of the vertex direction within 1e-9, seam columns at u = 0
and 1, poles fanned; the geography test above; `ToInertial`/`FromInertial` round-trip and `SurfaceVelocity`
= ω × r with ω = +2π/T ẑ; navball `right = forward × up` gives +Y at +X.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A hand-rolled rotation copy is missed, so something rotates the old way | High | B1 sweep recorded in the task doc; B2 test and the in-game checks catch the visible cases |
| Saved games store body-fixed/inertial state computed with the old sign | Medium | Loading a save made before the flip re-derives inertial state from body-fixed where it exists; test one landed and one orbiting save; if a save cannot be converted, say so in the release note rather than guess |
| Space-centre layout was itself placed in the mirrored frame (runway orientation) | Medium | Explicit check: runway axis along navball 90°/270°, sea at the east end. If wrong it is a separate site-frame fix, logged, not patched here |
| Other bodies' maps are not all the same layout | Low | Colour-vs-height agreement test from Problem §1 run per body with a height map |
| Time of day at UT 0 changes (θ₀ = 0 now means a different sun angle over the pad) | Low | Accept; `InitialPhase` is unset, nothing authored depends on it |

---

## Future Enhancements

1. Pack the terrain disk cache per coarse tile (known-bugs, 2× NTFS overhead).
2. Cross-face quadtree balancing (cube-edge cracks).
3. If the runway check fails: a site-frame orientation plan with its own corpus evidence.
