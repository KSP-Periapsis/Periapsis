# Plan 2148: launch pad sloped sides have no collision

**Status: open.** The cause is not confirmed and no fix is committed. This file records what was measured so the next agent starts from evidence.

## Problem

At the fully upgraded launch pad (tier 3, `LaunchPadLevel4` prefab, sandbox), craft and EVA people pass through the angled or sloped sides of the pad.

## What the pad's tier-3 tree gives (install-backed, measured)

Extracted with `FacilitySiteSource.Open(...).Extract(ChosenTierRef(LaunchPad, 3))`.

- Root `LaunchPadLevel4`. The sloped-side candidates are two visual-fallback colliders (`HasMeshCollider` true, no `IsCollision` mesh, so `FacilityCollisionClassification.Classify` uses the node's visual meshes):
  - `launchpad_ramps`: 372 vertices, 2 submeshes, under `model_launchpad_ground_v46n` (sibling of the 38-vertex ground collider `model_launchpad_ground_collider_v46`).
  - `launchpad_shoulders`: 390 vertices, 2 submeshes, under `ksp_pad_launchPad/launchpad`.
- Both become non-ground shapes in the world (`col_launchpad_ramps`, `col_launchpad_shoulders`). Neither is ground, so neither is excluded by the ground rule.

## What the world does (measured)

- `col_launchpad_shoulders` is found near the pad marker: 102 surface samples within 3 m, all at marker height (-2 to 8 m). From the normal side, a 0.5 m ray hits it every time (8 of 8 distinct points). From the back side it never hits, which is the one-sided design.
- `col_launchpad_ramps` is never found by closest-point search: no surface within 12 m of a sample on a 25 m grid across +/-700 m horizontally and +/-150 m vertically around the marker, nor within 3 m of a 3 m grid over +/-120 m. Either the ramp shape sits far from the pad, or its triangles are not where the transform chain puts them. This is the strongest lead.
- Downward rays from above the pad hit the ground collider and the tank and tower shapes, so the pad itself is in the world.

## Ruled out or not supported

- Name filter: `launchpad_ramps` and `launchpad_shoulders` are not `IsGroundSurfaceNode`. Their names contain neither "ground" nor "filler". Not ground.
- Box slab rule: not a box.
- Winding alone: a centroid-based orientation test is unreliable on open sheets (the known-good ground collider reads as "inward" on it), so it proves nothing.

## Open questions for the next agent

1. Where are the `launchpad_ramps` triangles? Compute their world positions with the builder's own transform chain (root `rootMatrix`, then each node's TRS) and compare with the marker. If they are displaced, the bug is in the transform of a visual-fallback mesh under `model_launchpad_ground_v46n`. Check whether that node carries a rotation (the Orient dump did not print rotations).
2. If the ramps are correctly placed, the cause is the probe rather than the world: `FacilityContactProbe` skips any shape in `_roofShapes` (non-ground shapes hit by a downward ray in the same measurement) for sideways sweeps (`broad = castHit && !(IsGround || roof)`). A sloped side that a downward ray reaches would then be ignored sideways. Check whether `launchpad_shoulders` enters `_roofShapes` during a craft or EVA approach.
3. Plan 042b records "driving into the launch pad structures stops the craft (currently passes through)" and says the name filter made it pass. That fix was for ground names; the sloped-side case is a different cause unless 1 or 2 says otherwise.

## Diagnostic used

A temporary install-backed test class (`PadDump2148Tests`) built the real world with `FacilityCollisionWorld263Tests.BuildRealWorld()` and ran the queries above. It was not committed. A copy is kept outside the repo in the session scratchpad (`PadDump2148Tests.cs`) and can be copied back into `tests/Periapsis.Sim.Tests/` to re-run.

## Outcome

Not yet fixed. No test added. The acceptance test (a point or ray against a sloped side of the full pad hits) is still to write once the ramp placement or the roof rule is confirmed as the cause.

## Outcome (second pass)

**Cause (measured).** The tier-3 pad's `Launch Pad` node (under `ksp_pad_launchPad/launchpad`, mesh `collider_pad`, 80 triangles: 8 up-facing, 22 sloped, 50 wall; the whole pad block with deck, flame trench and sloped and walled sides) carries a MeshCollider but **no MeshFilter**. `FacilityModelExtractor` took a collision mesh only from the MeshFilter, so the node reached the collision world with `HasMeshCollider` true and zero meshes: no shape at all (the builder counts such a node as a collider, which is why the count test against the original build's 77 still passed). The pad's own sides therefore had no collider; what remained was `launchpad_shoulders` (visual fallback, one-sided) and `launchpad_ramps`. The same gap held for `collider_roost` (sphere tank), the three `Water Tower` colliders of each tower and the runway's `runway_collider`.

**Earlier leads, corrected.** `launchpad_ramps` is in the world and correctly placed: 198 triangles, centroid 20 m from the marker and 4.2 m below it (the previous "never found" came from `TryClosestPoint` returning only the nearest shape, which is the ground collider). From the front every one of its triangles and 217 of 218 of the shoulders' are hit by a ray; their normals face outward. The ramps are only 1.2 m high 21 degree ramps. The `_roofShapes` rule is real but is not what leaves the pad side open.

**Fix.** `FacilityModelExtractor` reads the MeshCollider's own mesh (the last PPtr of the component) when the node has no mesh from a filter, and flags it as collision.

**Evidence.** `PadSideCollisionTests` (install-backed): the world now holds `col_Launch Pad` (not ground); a ray down from 10 m above the marker meets it 10.12 m along (deck 0.1187 m under the marker, plan 294's 0.1208 within 0.4 m); level rays 2.5 m under the deck from 24 bearings 200 m out hit it at least at half of the bearings, every hit within 90 m of the marker (before the fix none could: the world had no shape for the node). `PadDeck294Tests` now sees the deck, then the apron at -4.9000 m. `FacilityCollisionWorld263Tests` authored counts: pad 77 to 82, hangar 53 to 56, R&D 54 to 57, runway 11 to 12 (the new colliders: pad collider, roost, water towers, `runway_collider`).
Harness (background, low quality): `pad-idle` altitude 13.7071 m at start and end (no drift, clamps unchanged), `site -site pad` exit 0, `launch -site pad` exit 0 reaching 3887 m at 265 m/s. No harness scenario drives a person or part onto the pad's slope, so that is covered by the ray test only.

**Not changed, noted.** `FacilityContactProbe` still skips `_roofShapes` for sideways sweeps (a roof that a downward ray touched is solid ground to stand on, not a wall); with the pad collider now a roof under the craft that is intended. A person on foot (`WorldGroundProbe`, `MinFacing` 0.5) still walks through walls steeper than 60 degrees, since only upward-facing surfaces count for the person; the pad's 50 wall triangles are in the world for craft sweeps and rays but a walking person has no wall collision against any facility. `runway_collider` is not named as ground; if driving tests on the runway ever regress, name it in `IsRunwaySlabNode`.

`runway_collider` is named as a runway slab (ground) in `IsRunwaySlabNode`, so its new mesh stays the surface hold's business, as the runway's other slab meshes are. `-harness site -site runway` exits 1 (the craft's lowest vertex 2.953 m under `End09_Mesh`) identically on `origin/main` and on this branch: a separate, existing problem, not caused by this change.
Tests run: quick tier two `Passed!` lines (Data 1381, Sim 6251 of 6253 on the last run; `LandingPredictionEncounterSkipTests` is a timing test that failed once under load and passes alone; `LandedHold096Tests` Kerbal 1 failed in one run and on a stashed baseline too, passed in another). Status: fixed.
