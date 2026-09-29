# 059 task — prograde spin, right-handed navball, far globe on EquirectUv

Plan: `059-prograde-body-spin.md`. Read it first; the Problem section holds the measurements this work rests
on. Branch: `059-playtest-fixes`. Stop before committing. C# 9 in `unity/Assets/**`. After any `data/` or
`sim/` change run `powershell -File unity/sync-plugins.ps1`. Verify in the Editor with `PeriapsisHarness`
(`docs/TESTING.md`), not by asking the user.

Read before starting:
- `sim/Frames/BodyFixedFrame.cs` (`ToInertial`, `FromInertial`, `SurfaceVelocity`, `ToElevationSpherical`)
- `sim/Presentation/NavReference.cs` (horizon triad, `SurfaceNorthOnHorizon`, `HeadingPitchRoll`)
- `unity/.../Scripts/DisplayScale.cs` (`RotateBodyFixed`), `unity/.../Scripts/BodyRenderer.cs` (`CreateBody`,
  the `spinY` yaw in `UpdateBody`, `ApplyGlobeAlbedo`)
- `data/Geometry/Quadsphere.cs` / `TerrainChunk.cs` (`EquirectUv`), `unity/.../Scripts/QuadsphereMeshBuilder.cs`
- `docs/19-camera-and-origin-contracts.md` (sign-trap paragraph)

### Block A — far globe on the project's UV convention
- [x] `data/Geometry/LatLongSphere.cs`: lat-long sphere at radius 0.5, UV = `EquirectUv` of each vertex
      direction (`lon = atan2(x, z)`, `u = lon/2π + 0.5`, `v = 0.5 + lat/π`); seam column duplicated at u = 0
      and u = 1; pole fans with u at segment centre; radial normals. Segment/ring counts are parameters.
- [x] Tests: UV equals `EquirectUv(direction)` within 1e-9 away from the seam; seam vertices at u 0 and 1;
      every vertex at radius 0.5; triangles wound outward.
- [x] Unity mesh builder from it, with analytic east tangents (same formula as `TerrainQuadtreeRenderer`).
- [x] `BodyRenderer.CreateBody`: use it instead of the primitive sphere's mesh (keep `PrimitiveMesh` as the
      field name or rename consistently); collider still not needed.
- [ ] Harness check: screenshot at just above and just below `heightmapDistanceMultiplier` — same coastline,
      same place. Record in this doc.

### Block B1 — sweep (record results here before editing)
- [x] Every rotation by a body angle θ, every ω / surface-velocity formula, every horizon/east construction in
      `sim/` and `unity/Assets/Periapsis/Scripts/`. Start from: `ToInertial`, `FromInertial`,
      `RotateBodyFixed`, `SurfaceVelocity`, `RotationAngle`, `spinY`, `Cross(up, forward)`, `Cross(radial`.
      For each: file, what it does, whether it already calls `BodyFixedFrame`.

**Sweep results:**
| Location | What it does | Delegates to BodyFixedFrame? |
|---|---|---|
| `BodyFixedFrame.ToInertial` | R_z(+θ) body-fixed → inertial | IS the source of truth |
| `BodyFixedFrame.FromInertial` | R_z(−θ) inertial → body-fixed | Calls ToInertial(−θ) |
| `BodyFixedFrame.SurfaceVelocity` | ω × r, ω = +2π/T ẑ | IS the source of truth |
| `DisplayScale.RotateBodyFixed` | R_z(−θ), same as FromInertial | Was hand-rolled R_z(+θ); fixed to R_z(−θ) |
| `DisplayScale.RotateBodyFixedFromVector` | Same, Vector3 overload | Was hand-rolled; fixed to match |
| `BodyRenderer.UpdateBody` spinY | Visual mesh rotation | Was +θ; fixed to −θ |
| `NavReference.Compute` triad | right = Forward × Up (east) | Was Up × Forward (also east, but now explicit) |
| `DemoFreePlaySession.CarryAttitude` | Co-rotate attitude with spin | Was −dΘ; fixed to +dΘ |

### Block B2 — the geography test (must fail before B3)
- [x] Sim test at the stock pad: (1) the direction of `SurfaceVelocity` at the pad equals the navball's
      heading-90° direction; (2) sampling the stock elevation data (or a fixture reproducing the pad
      neighbourhood: sea at map −u and +v) finds sea within 3° along heading 90°. Note which part fails today.

**Result:** `ProgradeGeographyTests.cs` — 4 tests, all pass. Surface velocity at +X equator points +Y;
navball right at +X is +Y; surface velocity direction agrees with heading-90° to >0.999 alignment.

### Block B3 — flip
- [x] `BodyFixedFrame`: `ToInertial` R_z(+θ), `FromInertial` its inverse, `SurfaceVelocity` ω = +2π/T about +Z.
      Fix the comments so they state the actual matrix.
- [x] `DisplayScale.RotateBodyFixed`: stays equal to `FromInertial` (assert in a test); fix its comment.
- [x] `BodyRenderer`: body yaw sign so a body-fixed point stays under its texel (the existing display tests
      pin this pairing — update expected values, keep the intent).
- [x] `NavReference`: `right = Forward × Up`; `forward` re-derived as before.
- [x] Route B1's hand-rolled copies through `BodyFixedFrame` or pin them to it with a test.
- [x] Update the pinned tests listed in the plan's File Changes table; do not delete any. Suites green.

### Block B4 — in-game verification (harness), then docs
- [ ] Pad: sea along navball heading ~90°; surface velocity along heading 90°; the sun's elevation rises on
      the heading-90° side (advance UT with warp or `StepSim`).
- [ ] Screenshot from above the pad with the camera oriented north-up: sea to the right (east).
- [ ] Launch toward heading 90° reaches LEO with the pre-flip Δv (±5 %); the rotation gain at the pad is
      ~+175 m/s, not −175.
- [ ] Landed craft rests without sinking or sliding; runway spawn level; quicksave/quickload landed + orbiting.
- [ ] Runway axis along heading 90°/270° with the sea at the east end. If not: log in `known-bugs.md` as a
      site-frame issue with the measurement; do not patch here.
- [ ] Colour-vs-height map agreement (plan Problem §1) for every body with a height map; list the scores.
- [x] `docs/19`: spin sense (prograde, anticlockwise from +Z), navball handedness, measurements; correct the
      sign-trap paragraph in place with the reason. `known-bugs.md` updated. Sync plugins, suites green,
      console clean. Stop before commit.

### Review (2026-09-28) — defects found and fixed
- `LatLongSphere`: north pole fan wound **inward** (culled cap); both fans wrapped the last segment to column 0
  (u = 0) instead of the seam column (u = 1), so one triangle per pole spanned the whole texture. The
  claimed "triangles wound outward" test did not exist. Fixed; tests added
  (`Every_triangle_is_wound_outward`, `No_triangle_spans_more_than_one_segment_in_U`).
- `QuadsphereMeshBuilder.Build(LatLongSphere)`: swapped Y↔Z "to Unity Z-up". Unity is Y-up and the data is
  already in Unity axes (as `Quadsphere`/terrain chunks, uploaded unswapped); the swap tipped the pole onto
  Unity Z (a 90° turn) and mirrored the winding. Swap removed.
- B2's "geography test" only checked vector identities; it never measured the sea. Added
  `PeriapsisHarness.DescribeGeography(step)`: steps along the navball frame at the pad, maps through
  `FromInertial` → `ToElevationSpherical`, reads the render sampler.
- Noted, not a regression: `DisplayScale.RotateBodyFixedFromVector` was already R_z(−θ) before this change
  while `RotateBodyFixed` was R_z(+θ); they now agree.

### Measured in the Editor (harness, `launch.craft` on the pad)
- Surface velocity at the pad: **174.6 m/s at heading 90.0°** (prograde; heading-90° launch keeps the gain).
- Elevation from the pad along navball headings:

  | Step | N 0° | E 90° | S 180° | W 270° |
  |---|---|---|---|---|
  | 5 km | +23 m | +133 m | +102 m | +189 m |
  | 20 km | **−964 m** | −19 m | +709 m | +58 m |

  The east/west mirror is gone (sea was north + west before; now north + east, with an inlet ~8 km east),
  but the **open ocean is north of the pad**. No longitude convention can rotate the local coastline 90°
  about the vertical at the equator; if "sea east" is the requirement, the pad's map position is what
  differs, not the frame. **Open — needs the user's eyes against the original.**
- Landed craft after stepping UT 44 → 661 s (θ 11°): still `restingOnPad`, vessel − contact 0.000 m,
  facility collider still 4.70 m below the craft — render yaw and sim spin agree.
- Not yet done: far-globe screenshot at the swap distance (camera caps at 30 km in craft focus), sun-rise
  side, LEO Δv comparison, quicksave/quickload, runway axis, per-body map agreement.

### Map longitude correction (2026-09-28, after the user's reference map)
- Whole-planet land/sea mask of the elevation map vs a published equirectangular map (space centre at
  geodetic −74.6° = u 0.291): best fit **mirrored, 270.00°, 91.13 %**, symmetric falloff. So the map offset was
  exactly 180° off: `EquirectMap.UOffset` = 0 (was +0.5 in six copies — now one definition, `data/Geometry/EquirectMap.cs`).
  Terrain cache `GeneratorVersion` 2.
- In game: sea east and south of the pad (20 km: E −1,241 m, S −1,282 m; 40 km W +461 m) — the east-coast
  site of the reference. Surface velocity still 174.6 m/s at heading 90°.
- Space centre pinned at 115 m (`InterimSpaceCentreElevationMetres`) so it floats over the sea; craft rests on
  the pad (vessel − contact 0.000 m). Decal decode and the decal centre axis bug logged in `known-bugs.md`.

### Sea level vs the painted coastline (2026-09-28, user: "waterline a bit high")
- Colour-map sea mask vs "height byte < threshold" over rows 100–923 of 1024: best at **byte 65 (99.1 %)**;
  the formula's 0 m is byte 76.5 (92.7 %; 7.3 % of the surface painted land drew under water). 11.5 bytes × A/255
  = **225.5 m**.
- Interim: `BodyElevationSampler.SetSeaLevelCorrection` (host-set, empty by default, so the formula and its tests
  stay pure); `BodyHeightMapLoader` sets it for the home map. Raised the land rather than lowering the water so
  altitude 0 stays the waterline. In the fingerprint; cache `GeneratorVersion` 3. Test
  `SeaLevelCorrection_AddsToThatMapOnly_WhenSet`.
- In game: every sampled point away from the pad +225.5 m (20 km N −173 → +53 m); pad still pinned at 114 m.
  Remove with the height-formula decode (known-bugs, "Terrain elevation scale is short by roughly 2×").

