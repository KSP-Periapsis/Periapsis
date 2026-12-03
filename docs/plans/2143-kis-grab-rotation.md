# Plan 2143: KIS grab turns the held item; attach turns the target

**Status:** bug 1 fixed and measured; bug 2 not reproduced in the grab-attach path (see Outcome).

## Problem

Owner's report on the latest build:

1. Grabbing an item attached to the pod (KIS grab, G or the part menu) changes the item's orientation.
2. Attaching an item onto another part also turns the target part.

## Cause (bug 1)

KIS aligns its pointer to what its own ray hits. `KISAddonPointer.UpdateHoverDetect` casts from the mouse
with `Physics.Raycast` (mask 163841, no exclude list). `UpdatePointer` then calls
`KIS_Shared.MoveAlign(pointer, hit, LookRotation(hit.normal, hit.transform.up) ...)` every frame, so the
pointer, and the held item drawn at it, takes the orientation of the surface under the cursor.

The held part itself sits under the cursor when it is grabbed. The host's part-collider ray
(`NativeModuleProvider.PartColliders`, the hook `Physics.PeriapsisColliders`) included the held part's own
colliders, so the hit was the item's own face (harness run r11: hit on the item's `model` MeshCollider at
(0.9, 0.9, 1.2), normal (0.3, -0.7, 0.6)). The pointer then turned to that face and the item with it.

The IL of KIS's own grab path (`Pickup`, `HandlePickup`, `StartPointer`, `MakePointer`,
`SetHierarchySelection`, `KISAddonPickup.Update`) was read with the harness IL dump (runs r11, r12, r13, r14,
r16). None of these hides, moves or changes the layer of the held part's colliders, and `MakePointer`'s copy
carries no colliders (run r15: no collider under the pointer). So the original KIS has no
code-level exclusion of the held part from its hover ray either. Whether the real game's collider layer keeps
the held part out of mask 163841 is not visible in the IL; the host's `GameObject.layer` defaults to 0, which
the mask includes.

## Fix

`NativeModuleProvider.Hover.cs`: `PartColliders` skips the part KIS holds in its hand (the pick-up's
`grabbedPart`, read through the KIS assembly by `KisHeldPart`). The filter is `NativeModuleProvider.TakesRay`:
a loaded part takes rays unless it is the held part.

The coordinator's first check (whether the host's pointer copy carries colliders the original's would not)
came back negative: `MakePointer`'s copy has no colliders under the pointer in the host (run r15), so the
copy is not the cause.

## Tests

`modhost/Tests/KisHeldPartRayTests.cs` (quick tier, no install needed):

- `HeldPartTakesNoRay`: the held part takes no ray.
- `NegativeControl_SamePartWithNothingHeldTakesRay`: the same loaded part with nothing held takes the ray,
  so the filter, not the part, decides.
- `OtherLoadedPartTakesRayWhileAnotherIsHeld`: another part still takes rays while one is held.
- `UnloadedOrMissingPartTakesNoRay`: a missing or unloaded part takes none.

## Measurements (harness `kis-attach -kis-grab-only`, copy of the owner's modtest quicksave)

Before (run r11, `g1-held`): pointer turn (0.065, 0.416, -0.752, 0.507), pointer target Part, hit on the
item's own collider at (0.9, 0.9, 1.2).
After (run r17, `g1-held`): pointer turn (-0.004, -0.278, 0.001, 0.961), hit on another part, the item
drawn at the pointer turn; the held item's world turn (-0.284, 0.290, 0.647, -0.646) is unchanged, as before.

The held item no longer aligns to its own face.

## Bug 2 (attach turns the target)

The attach needs a tool in hand. The first attempts failed with "Tool needed". `kis-attach -kis-tool`
(new) gives the person the electric screwdriver and equips it through the item menu, the way `kis-equip` does
(backpack key, real right click on the slot, real click on Equip). A direct call to the item's `Equip()`
leaves it unequipped (run r18).

Run r22 (`-kis-tool -kis-save-only`): the G grab picks KAS.TJ1, the H attach click joins it to
`cargoContainer` (`parent cargoContainer` after the click), and the target's world turn is unchanged at
three decimals through every phase: (-0.196, 0.682, 0.677, 0.197) before and after the attach.
The attached item's world pose is also unchanged in this run (position about (0.84, 0.97, 1.14), turn
(-0.284, 0.290, 0.647, -0.646)), although its pointer turn had been (-0.004, -0.278, 0.001, 0.961). Whether
the host re-poses an attached part after the join is not settled by this run.

Bug 2 is not reproduced on the grab-attach-release path. Still open: the attach-time turn of the joined
part (provider couple turn, sim `JoinPart`), `RaycastTriggers.SphereCastAll` (`normal = -dir` for part
colliders), and `EmitDropped`'s turn from the lone vessel root. Each needs a run that saves and reloads
after the attach.

## Harness changes (diagnostic, kept)

- `KisAttachCheck.Flow.cs`: `-kis-grab-only` (grab with G held, the turns before, during and after),
  `-kis-il Type:Method` IL dump, `-kis-tool` (menu equip of the electric screwdriver, backpack closed by its
  Close button).
- `NativeModuleProvider.Attach.cs`: `KisFlightGrabTurns` (pointer, grabbed part, drawn turn, pointer model,
  KIS hit and its frame).

## Checks

- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines (Data 1395,
  Sim 6342, modhost 658; 0 failed).
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Open

- Bug 2 (see above).
- Whether the real game's held-part collider layer already keeps it out of the mask; the exclusion is the
  host's behaviour, confirmed only by the reported symptom.
