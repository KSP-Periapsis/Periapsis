# 236-gear-collider-offset.md — Landing gear drawn flush in its bay

**Status:** DONE (2026-10-14). The transform a wheel part names in `wheelColliderTransformName` gets an identity local
pose when the part model is built, so the gear model sits at the part origin.
**Fixes:** known-bugs "Craft loading: landing gear sits below the plane" (gear half), and the wheels drawn inside the
runway after a revert.

## Problem

The `Aeris 4A`'s three LY-10 gear bays were drawn as pods lying on the runway about 1.3 m below the fuselage. The physics
was correct: 3/3 wheels loaded, 189 kN against 190 kN weight.

Parsed tree of `GearSmall.mu`: `Small → WheelCollider (0.03, −0.93, −0.40) → Small → Base / WheelRetract …`. The bytes
confirm it: after `WheelCollider`'s tag string (layer 27) and its tag-29 chunk (84 bytes, not decoded; likely the wheel
collider settings), a tag-0 child `Small` follows with no close marker. So the model really is a child of the collider
object, and the reader is right per `docs/02` §8.9.1. The same shape appears in all four wheel models that have one:

| Model | `WheelCollider` offset |
|---|---|
| GearSmall | (0.03, −0.93, −0.40) |
| GearLarge | (0, −1.75, −0.29) |
| GearFree | (0, −0.35, 0) |
| one wheel `model.mu` | (−0.09, −0.03, 0) |

## Solution

`PartLoader.NeutraliseWheelColliderPose`: after the hierarchy is built, the transform named by any module's
`wheelColliderTransformName` gets a zero local position and identity rotation. **[H]**: the reference draws the gear
flush in its bay (owner, 2026-10-14), which only this reading gives. Wheel physics never read this transform (contact
anchors come from the part pose and suspension data), so physics is unchanged. Flight and editor share `PartLoader`.

## Outcome

Live, runway, `Aeris 4A`: side and front captures show the bays flush, struts down, wheels on the runway. Contacts are
unchanged (loads 5.0 / 92.0 / 91.9 kN). Unity console: 0 errors. Not checked: GearLarge, GearFree and the rover wheel
visually; the editor view. The fuel-duct half of the entry stays open.
