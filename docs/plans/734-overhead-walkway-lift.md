# 734 - A craft under the research building's walkway bridge is not lifted into it

**Fixes:** known-bugs entry "Space centre: the walkway bridge between two buildings collides far from where it is drawn" (deleted from the list).

## Problem

The owner drove a small craft on the space-centre road and "hit" the research building's elevated truss walkway (level 2) with the craft well below it; the entry guessed the bridge's collider was misplaced (a bounding box, a wrong transform, another level's mesh).

## Findings

**The collider is where the mesh is.** Measured four ways, none shows a misplaced bridge collider:

- Sim, from the install (level 2, `RnD_bridg2`): the collider's triangles and the drawn mesh's, both turned through the object chain, have the same bounds, site-local x -474.3..-455.4, y 28.6..31.1, z -200.3..-169.3 (2292 triangles); 314 of 314 vertical rays down through the footprint hit the world at the independent reference's distance (within 0.05 m). Level 3 (`Bridge_Mesh`, 524 triangles, underside 15 m over the ground): 1919 of 1920 within 0.05 m.
- Every collider mesh of a facility is its drawn mesh: the scene's `MeshCollider` and `MeshFilter` name the same mesh object for all 401 renderer-plus-collider objects checked (`RnD_bridg2`, `Bridge_Mesh`, `AC_right_bridge` among them).
- Godot head, the space centre as built (`-harness site`, `facilities`): 121 of 121 sampled drawn triangle centres of `RnD_bridg2` lie within 0.05 m of the collision world (worst 0.000 m), at level 2 as the only upgraded building, at levels 2 and 3 of every building, and after the level-change rebuild; the level-2 world holds `col_RnD_bridg2` and not `col_Bridge_Mesh`. (A few other objects are off by 0.3 to 1.3 m in the same measure, 5 of 89 at level 3: `obj_tank`, `polySurface846`, `dish_support`, `SPH_2_concretebase`, `FlagPole/Pole`; none is a bridge, and not investigated here: the measure matches any collider, and these may be objects that share a name with a collider elsewhere.)
- No inactive, occlusion-copy or collision-only object in the level-2 or level-3 research prefab (`FacilityTreeBuild` draws neither inactive nor `_occlusion` objects, the collision builder keeps both): none exist there.

**What moved the craft was the hull's surface ray.** `FacilityContactProbe.QueryHullSurfaces` casts down from 1 m above every hull point (`ContactRayLiftMetres`, "so a point that has sunk into a roof still sees it") and takes the nearest upward-facing hit as that point's ground, a roof if the shape is not ground; the session then prefers that bounded plane over the terrain (`PreferredGroundProbe`). The walkway's lower chord is a thin deck 3.76 m over the road: its top face, higher than a tall craft's top, is inside the 1 m lift above that top, so it was taken for a roof the point stood in, the craft was held up on a plane above its own hull and lifted into the truss, with no geometry touching. Measured with the install's `Aeris 4A` (hull 3.22 m high, 0.54 m under the bridge) resting on the level-2 world at four points under the bridge: centre of mass **0.85 m above its open-ground height** (26.364 m against 25.517 m, site-local y), 5 hull points on a "roof" (`HullRoofHitCount`); the bridge's footprint and nothing else changed between the runs.

## Change

`sim/Collision/FacilityContactProbe.cs`, `QueryHullSurfaces`: when a hit lies above the hull point (more than `OverheadMinAboveMetres`, 2 cm, higher than the point), an upward ray from the point looks for a surface facing down between the point and that top (`OverheadToleranceMetres`, 5 cm of slack for a thin sheet). A point that has one is under an overhang: the hit is no ground for it and the shape is not made a roof or a touch, so the sweep still treats a wall or deck as an obstacle. A point that has sunk into a solid roof sees only the roof's own top from inside (a back face the ray ignores) and keeps it, as before; a point resting on a surface is unchanged. One extra ray, only for a hit above the point.

`godot/Scripts/SiteCheck.cs` (`MeasureColliders`, run by `-harness site` and `facilities`): every drawn mesh with a collider of its name against the collision world, up to 120 triangle centres each, within 0.05 m; the walkway bridges must all match or the scenario fails. `FacilitiesCheck` also raises the research building to level 2 alone and checks its world holds its own bridge.

## Measured

| | before | after |
|---|---|---|
| `Aeris 4A` under the level-2 bridge, 4 points: centre of mass above open ground | +0.85 m | +0.016 m (25.533 against 25.517) |
| hull roof hits there | 5 | 0 |
| `RnD_bridg2` triangle centres within 0.05 m of the collider (Godot) | 121 of 121 | 121 of 121 |

`OverheadWalkway734Tests` (3 synthetic: a thin deck over the highest hull point gives no hull hit; a roof the lowest point is 0.3 m inside still gives its roof hit; the resting-on-a-roof case is unchanged; 1 install-backed: the plane at four points under the bridge rests within 0.1 m of its open-ground height with 0 roof hits). Run against the old probe the deck test and the install test fail (0.85 m off).

## Not changed

- The wheels' surface rays (`QueryContactSurfaces`) share the same 1 m lift above the anchor. No case was found; a low awning within a metre above a wheel's anchor would behave the same, and the same overhang check applies if one turns up.
- The sphere sweep uses each part's bounding sphere (half the drag cube's diagonal): up to 0.7 m beyond the stock plane's hull (`Aeris 4A` spheres 4.7 m high, hull 3.2 m). A craft that fits under the bridge by half a metre can still be blocked by a sweep contact short of the geometry. Not measured on the owner's craft (unknown); candidate for a plan of its own if the owner still sees a block.
