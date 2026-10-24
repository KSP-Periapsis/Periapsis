# 630 The space-centre monolith meets the ground

**Goal.** Owner report 2026-10-24: "the KSC monolith is still floating". The base of `monolith00` meets the drawn ground, or sinks into it by at most 0.5 m, in the hub view and with the terrain's detail centred far away (a craft on the runway, 2 km off).

## Diagnosis

Plan 591 seated the slab with its own base (`SitePropLocalY`), and logged "gap after -0.10 m". The log was wrong twice; measured against the drawn terrain's triangles (`TerrainNodes.TryRayCast`) and the drawn mesh's lowest vertex the slab floated 2.53 m:

- `SpaceCentreNodes.BaseOf` took the lowest vertex of every mesh of the object, including the **collision-only** mesh (reaches 1.6 m under the drawn base) and without any rotation. The monolith is authored lying down and stood up by the root object's 90 degree turn about x, so the "lowest vertex" was a model-axis value, not a height. The drawn base is at the origin (0.04 m above it); the code thought it was 1.6 m under.
- The ground was the levelled elevation (`TryGetElevationMetres`). The drawn terrain is the render elevation (the site's render drop, plan 220), 1.0 m lower, and the drop reaches the monolith 2 km out.

## Change

- `BaseOf`: drawn meshes only (no collision meshes, inactive or occlusion objects), every object's rotation, then the root's scale and rotation; the footprint is in site axes (no separate yaw).
- `Boot.SitePointHeights`: the drawn ground (`TryGetRenderElevationMetres`).
- `-harness surface-objects`: the views `ksc-monolith-base` (hub, eye level) and `ksc-monolith-far` (the terrain's detail centred on the runway end, so the slab's chunks are level 10, not 12) log the slab's lowest drawn vertex against the drawn terrain under nine points of its base and fail outside float 0.05 m / sink 0.5 m (`MeasureSlab`).
- The slab's collider was already added to the facility world by plan 591 (`AddPropCollision`; ray down from 300 m hits `col_monolith00` 16 m over the origin).

## Outcome

- Before: floats 2.53 m (both views). After: sinks 0.10 m at all nine points, level 12 (near) and level 10 (far).
- Normal-quality side-on picture: `surface-ksc-monolith-base.png`: the base stands on the grass.
