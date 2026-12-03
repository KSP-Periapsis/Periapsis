# 2166 - The flag patch follows the person's backpack

## Problem

Owner, 2026-12-03, playing: the small agency flag patch on a person's backpack does not move with the backpack. The pack follows the body's animation; the patch stays where it was.

## Cause

`CrewFigureActor.BuildNodes` follows the prefab's own structure. The patch is the prefab node `model01/jetpack01/kbEVA_flagDecals`: one **unskinned** mesh (18 vertices) under `model01/jetpack01`. That node is a plain node, not a bone: the skeleton lives under `globalMove01/joints01/...` and the pack's bone is `bn_jetpack01`. The pack's own meshes are rigid skinned meshes (one bone, weight 1) and `BuildNodes` hangs those from their bone, so they move with every clip. The patch has no skin, so it was added to its holder (`jetpack01/kbEVA_flagDecals`) and stayed at the prefab's rest pose while the pack moved: the patch floated in the figure's frame.

(The clip player writes every holder's transform each frame, so moving the holder is no fix; the mesh has to leave the holder.)

## Change

`godot/Scripts/CrewFigureActor.cs`: an unskinned mesh whose node is under `model01/jetpack01/` is not added to its holder. After the node walk it is hung from the pack's bone (the bone of the pack's base mesh `jetpack_base01`) with the transform `inverse(bone rest transform) * (holder rest transform)`, both taken from the prefab's rest hierarchy, so at the rest pose it is exactly where it was and from then on it moves with the bone in every clip. Nothing is done per frame: no scan, no pose copy; the patch is an ordinary child of the bone like the pack's rigid meshes. A first version borrowed the pack base's bind pose instead and put the patch about 0.3 m away from the pack (checked in a picture with the patch drawn in a flat colour); the rest-pose version places it at the same place the old code did at the first frame (below).

`PERIAPSIS_CREW_PACK_FLAG=rest` draws the patch the old way (diagnostic, for before pictures and numbers).

Harness (`godot/Scripts/Harness/Eva/EvaCheck.PackFlag.cs`, sampled from `ProbeFrame`, reported by the step `packFlagFollows` in every `eva` run): each harness frame the patch's position is read in the space of the pack's base mesh; per clip, the spread of that offset must stay under 2 mm (the patch is rigid with the pack; the limit is float rounding) and the pack must have moved at least 20 mm in the figure's frame (so a figure that stood still cannot pass). `PERIAPSIS_EVA_RADIUS=<metres>` brings the figure pictures nearer.

## Outcome

Measured with `-harness eva` (offset of the patch in the pack base mesh's space over each clip; spread = diagonal of the offset's bounding box):

| Run | Clip | Before: spread | After: spread |
|---|---|---|---|
| `-site pad -eva-script ground` (Crater Crawler) | idle | 102 mm | 0.00 mm |
| | wkC_run (run) | 121 mm | 0.00 mm |
| | rightTurn | 87 mm | 0.00 mm |
| | ladder_grab | 85 mm | 0.00 mm |
| | ladder_up | 55 mm | 0.00 mm |
| | flag_plant | 71 mm | 0.00 mm |
| | suspended | 96 mm | 0.00 mm |
| `-site orbit` | jp_suspended (jetpack) | 13.5 mm | 0.00 mm |
| | suspended | 0.85 mm | 0.00 mm |

The offset at the first sample (rest pose) is (0.000, -0.150, -0.274) before and (0.000, -0.151, -0.275) after: the patch sits where it always sat at rest. The step fails before the change (`packFlagFollows: FAILED`, exit 1) and passes after it (exit 0, no other step failed in either run).

Pictures (sun at 85 degrees, camera 0.9 m from the person, from the side): `eva-fig-idle/walk/climb.png` and `eva-fig-jetpack.png` before and after.

Not measured: a person seated in a command seat is drawn by the same figure code with the same bones, but the harness has no scripted seated check for the patch; the placement is the bone's, so the numbers above apply to whatever clip plays. The patch's picture is still the prefab's own placeholder (nothing paints the person's decal with the agency flag; that is a separate gap).

Quick tier: Data 1395, Sim 6359, ModHost 669 passed; `godot/` builds with 0 warnings.
