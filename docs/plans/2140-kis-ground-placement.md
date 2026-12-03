# Plan 2140: KIS CB1 ground placement sinks into the ground

**Status:** partly done on branch `2140-kis-ground-placement` (from `experimental-native-modssupport`, c5d1ba38 then rebased onto abab4971). The ground-normal fix is in; the item still lands tilted and sunk (see Outcome). Not merged, not pushed.

## Problem

The owner places a KIS "CB1 Ground Base" item (`kis_concreteBase1`) in the world. Its preview sits below the ground: the part is sunk into the terrain instead of resting on the surface. In the original, KIS takes the ray hit on the ground as the placement point and turns the part to the hit's normal, with its bottom node on the hit.

## Investigation

Reproduction (owner's path, on a copy of the owner's `modtest` quicksave, never the owner's folder): the base is in the cargo container's KIS inventory (slot 0). The check drags it out of the container with a real press in the slot, glides to a point on the ground 1.6 m beside the person with the button held, and releases there. KIS's placement pointer then runs in drop mode with the item in hand (`-harness kis-attach -kis-ground-hand`, `godot/Scripts/Harness/Flight/KisAttachCheck.GroundHand.cs`).

Measurements (the preview's lowest point against KIS's hit point, metres, positive = below the hit):

| Run | Hit normal | Lowest-point method | Preview lowest below hit |
|---|---|---|---|
| k9 | (-0.3, -0.6, 0.8): the reversed camera ray | mesh box (AABB) | 0.872 |
| k10 | (-0.5, 0, 0.8): the ground's up | mesh box (AABB) | 0.680 |
| k11 | (-0.5, 0, 0.8) | lowest mesh vertex | 0.464 |

Other readings, run k12:
- The ground under the person is flat: the drawn terrain around the person is flat to 0.000 m out to 3 m (`GroundReliefAround`, run k4), and the person stands 6.200 m above the drawn terrain on the pad deck. The flat ground plane is not the cause.
- The attach node `bottom` (local position (0, -0.2, 0), local orientation (0, -1, 0)) sits exactly on the hit: its world position is (1.9, 0, 0), the hit point.
- The node's world direction is (-0.8, 0, -0.5), perpendicular to the ground's up (-0.5, 0, 0.8). So the item is turned about 90° from the surface after placement, even with the correct normal. That second mismatch is not yet diagnosed.

## Cause (fixed)

`Physics.Raycast`, the ground hit the stand-in answers for KIS's pointer, reported the hit normal as `-dir`, the reversed ray. KIS's camera ray is oblique, so the normal was tilted by the ray's slope. KIS turns the part to that normal, so the part tipped and its low side sank into the ground. Measured: the hit normal was (-0.3, -0.6, 0.8) against the ground's up (-0.5, 0, 0.8), 37° off.

## Fix

- `modhost/Stubs/UnityEngine.PhysicsModule/Physics.cs`: the host hook `PeriapsisGround` returns the surface's normal as a third element; `Raycast` and `RaycastAll` report it (no longer `-dir`).
- `modhost/Stubs/UnityEngine.PhysicsModule/RaycastTriggers.cs`: `SphereCastAll` reports the same normal for the ground hit.
- `modhost/Runtime/NativeModuleProvider.cs`: `CastAtGround` returns the ground plane's up as its normal.

The host still answers every cast from the plane under the nearest landed vessel; only the normal changed.

## Tests

- `modhost/Tests/RaycastGroundTests.cs` (new): an oblique ray (0.6, -0.8, 0) at a flat ground hook reports the ground's up as its normal (`Physics.Raycast` and `RaycastAll`). The negative control asserts the reversed ray is not the reported normal; the old stub would fail the first assertion.
- `modhost/Tests/QuaternionLookRotationTests.cs` (new): `LookRotation(down)` is `Euler(90, 0, 0)` and `LookRotation(up)` is `Euler(-90, 0, 0)`, both keeping +X; a non-degenerate case (forward along X, and a diagonal) is unchanged. Negative control: with the old fallback put back, the two degenerate tests fail (2 of 4), and the new expectations are the ones that fail.
- Targeted: `RaycastGroundTests` and `QuaternionLookRotationTests`, 5 of 5 pass.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1395 passed, Sim 6342 passed with 1 skipped, none failed. Full modhost native project: 653 passed, 8 skipped, none failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings each.

## Outcome

- The hit normal is now the ground's up (run k10 onward). Preview lowest below the hit: 0.872 m to 0.680 m with the same box method (-22 %).
- Second mismatch, fixed (run k28, `-kis-ground-hand`): the preview's lowest point was 0.464 m below the hit with the bottom node's world direction perpendicular to the hit normal (dot 0). After the fix it is 0.000 m below the hit (lowest above ground -0.000 m), and the bottom node's direction (0.5, 0, -0.8) is antiparallel to the hit normal (-0.5, 0, 0.8): the node points into the surface, as a stack node should.
- Cause, read from KIS's own IL (`KISAddonPointer.set_currentAttachNode` -> `KIS_Shared.GetNodeRotation(node)` = `Quaternion.LookRotation(node.orientation)`, and `UpdatePointer` -> `MoveAlign(pointer, pointerNodeTransform, hit)`): the bottom node's orientation is straight down, parallel to `LookRotation`'s default up. That is the degenerate case, and the host's `Quaternion.LookRotation` stub (`modhost/Stubs/UnityEngine.CoreModule/Values.cs`) turned the result a quarter turn about the node's own axis (its fallback crossed with the X axis). The part's model, its composed rotation and the config were all correct (the renderer's rotation matched the model's composed rotation).
- Fix: the degenerate branch keeps the X axis, which is Unity's convention (`LookRotation(down)` = `Euler(90, 0, 0)`, `LookRotation(up)` = `Euler(-90, 0, 0)`). The non-degenerate branch is unchanged.
- The harness is fixed as well: the flight-ready wait is bounded (90 s, then it fails naming the missing piece); `Flag()` tests a flag's presence (the old `FlowCheckInput.Arg` read a flag last on the command line as absent); the native mod host needs `PERIAPSIS_MODHOST_NATIVE=1` and `PERIAPSIS_MODHOST_NATIVE_MODS` in the environment, or the run loads no mods and the provider is null.
- A part dropped by KIS's context-menu Drop is only adopted by the sim when KIS places it (`OnVesselPlaced` -> `EmitDropped`). Not a host bug; the harness needed the drag-to-ground path instead.

Harness probes left in the tree (read-only, for this investigation): `KisFlightPlacement`, `KisFlightPlacementDetail`, `GroundReliefAround`, `-kis-relief`, `-kis-drop-base`, `-kis-ground-hand`.
