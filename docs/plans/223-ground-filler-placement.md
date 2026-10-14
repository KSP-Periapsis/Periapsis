# 223-ground-filler-placement.md — Each paved-connector ground filler sits at its own roster node

**Status:** DONE (2026-10-14). Each of the 8 paved-connector fillers is placed at its own roster node, one piece each. Live check (2026-10-14): `DescribeSiteNodes` lists 8 fillers, one each, at their own positions (e.g. `VAB_RnD1` at (-277.4, 22.3, -144.3)); the overview render shows the site joined up between the buildings.
**Branch:** `223-ground-filler-placement`
**Fixes:** known-bugs "Space centre: a grass segment is missing between the research building and the assembly building".

## Goal

The eight paved connectors (`AC_RnD`, `AC_SPH`, `VAB_RnD1`, `VAB_RnD2`, `VAB_TS1`, `VAB_TS2`, `VAB_MC`, `VAB_AC`) each draw
one ground filler at their own place, so no gap is left between buildings.

## Problem

Measured live in the space-centre scene (`KSC_Site` children):

| Names (each appears TWICE, two GameObjects) | Local positions |
|---|---|
| `VAB_MC / VAB_TS2 / AC_SPH / AC_RnD / VAB_RnD2 / VAB_RnD1` `_grounds_3sided` | (-2558.18, 0.00, -152.49) and (188.03, 0.00, -146.10), rotation y 0, **identical for all six** |
| `VAB_TS1 / VAB_AC` `_grounds_4sided` | (-2558.18, 0, 0) and (128.53, 22.40, -277.60), **identical for both** |

Materials `Periapsis/GroundSplat` (`filler_apollo_x1` / `model_filler_1x_type1_v1`, `filler_apollo_x2` / `model_filler_2x_type1_v1`).
So the fillers are stacked at the prefab templates' positions, one copy of each ~2.5 km off-site, and every filler's real
site is empty.

## Root cause (from the data)

`sharedassets9.assets`, probed with `FacilityCatalogue` / `FacilityModelExtractor` (test output, corpus):

- Each connector node holds 2 PPtrs into a pool shared by all eight: `grounds_3sided` pathIds 2678, 2562 and `grounds_4sided`
  2725, 2614. All four are parentless prefab roots at fixed authoring positions (the table above). A pool shared by
  eight nodes cannot carry eight placements; `FacilityCatalogue.ConnectorRefs`' comment ("their own transform IS the
  placement") was wrong.
- The placement is the connector node's own transform: eight distinct positions, `Y` -2.52 (`VAB_TS1` -2.5), under `Grounds`
  (0, 24.8, 0) rotated 90 degrees about y, e.g. `VAB_MC` (-146.12, -2.52, -122.49) rot y 180, `VAB_RnD1` (144.33, -2.52, -277.40). The old code ignored it:
  `SpaceCenterController.BuildFacilityNode`/`AttachConnectorPiece` and `LoadingSceneManager` used the prefab root's transform
  (`HasOwnPlacement`, `PlacementPosition`...).
- Two copies per name: the two refs are two prefab variants, not LODs. Ref 0 has a `filler_apollo_x1/x2` child at the prefab
  origin (placed on the node it sits at site y 22.3, 2.5 m under the 24.8 plateau, i.e. buried). Ref 1 has a
  `model_filler_1x/2x_type1_v1` child offset +2.5 in y (lands at 24.8 plateau level), and for the 3-sided one a 60 degree yaw. Ref 1 is the
  drawn piece; ref 0 is the alternative look. Building both double-draws the filler.
- Template store: prefab pathId -> template, so a prefab shared by eight nodes can hold no per-node placement; placement is
  applied at attach from the node.

## Solution

1. `FacilityNode.SitePosition`/`SiteRotation`: the node transform composed with ancestors below the prefab root
   (`TransformCompose`, pure and tested). Facilities (children of the root) are unchanged; connectors gain `Grounds`' +24.8 in y and its 90 degree yaw.
2. `FacilityNode.PlacedConnectorRef` = `ConnectorRefs[1]` (the `model_filler_*` variant); tests assert the name split for all 8.
3. `SpaceCenterController` (cold and prewarmed paths) and `LoadingSceneManager` build one piece per connector and place it from
   the node (`ApplyConnectorPlacement`). The dead per-template placement fields are removed.
4. CORRECTION notes in `FacilityCatalogue.ConnectorRefs` and `docs/17` §5.1.
5. `PeriapsisHarness.DescribeSiteNodes(nameFilter = "grounds")`; `docs/TESTING.md` row.

## Expected positions (site-local metres, y is above the datum)

| Filler | Site position | Rotation (y) |
|---|---|---|
| `VAB_MC_grounds_3sided` | (-122.49, 22.28, 146.12) | -90 |
| `VAB_TS2_grounds_3sided` | (-122.59, 22.28, -144.37) | -90 |
| `AC_SPH_grounds_3sided` | (-377.48, 22.28, 88.15) | 90 |
| `AC_RnD_grounds_3sided` | (-527.35, 22.28, -57.71) | 90 |
| `VAB_RnD2_grounds_3sided` | (-372.69, 22.28, 0.00) | -90 |
| `VAB_RnD1_grounds_3sided` | (-277.40, 22.28, -144.33) | 90 |
| `VAB_TS1_grounds_4sided` | (-149.98, 22.30, -173.21) | 90 |
| `VAB_AC_grounds_4sided` | (-375.11, 22.28, 44.81) | 30 |

These are the node's local (x, z) turned by `Grounds`' own 90 degree yaw (local (x, z) -> (z, -x)); that rotation is part of
the data (`Grounds` rot (0, 0.7071, 0, 0.7071)) and is why `LocalPosition` alone is wrong in x/z as well as y. Sanity: each lands between
the buildings it is named for (`VAB_RnD1` (-277, -144) between the assembly building (-200, 0) and research (-450, -202)).

One object per name (8 in total, previously 16).

## Verification

- `FacilityConnectorPlacementTests` (corpus): eight distinct site positions at the plateau, shared pool roots (4 distinct),
  ref 1 is the `model_filler` variant, `TransformCompose` maths.
- Live: `PeriapsisHarness.DescribeSiteNodes()` shows eight children, eight distinct positions, one renderer each; overview render
  of the space centre shows no gap between the research and assembly buildings.
