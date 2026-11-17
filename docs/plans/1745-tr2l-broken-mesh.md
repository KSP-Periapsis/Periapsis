# 1745-tr2l-broken-mesh.md — a wheel shows its intact model or its broken one, not both

**Status:** implemented on branch `1745-tr2l-broken-mesh`; the harness screenshot could not be taken on the agent's machine (see the task doc).
**Branch:** `1745-tr2l-broken-mesh`
**Fixes:** the owner's report on main `30af59e2`: the TR-2L rover wheel draws its intact wheel and its broken wheel together.

## Problem

The TR-2L (`wheelMed`, `roverWheelTR-2L.cfg`) names its two objects in `ModuleWheelDamage`: `undamagedTransformName = wheel` and
`damagedTransformName = bustedwheel`. Both are children of `WheelPivot` in `model.mu`, and both are **active** in the file. The model object tree
(read with the data layer, `WheelDamageModelTests`) is:

```
WheelPivot
  wheel          (intact: obj_wheel mesh, collisionEnhancer)
  bustedwheel    (broken: wheelBroken mesh, collisionEnhancer)
```

Nothing in the model file says which one is shown. The head has to hide one. Two head paths build a wheel:

1. **The flight path** (`VesselNodes`, through `PartPoseNodes.Capture`): `Capture` hides the object named by `damagedTransformName`, and
   `ApplyBroken` shows it and hides the intact one when the part breaks (plan 440). This path is correct by reading the code.
2. **The editor path** (`EditorPartModels.Instance`, the VAB and SPH placed parts): it applies `PartVisibility` and never looks at the wheel's damage
   names, so `bustedwheel` stays drawn next to `wheel`. Both wheels show, which is the owner's report.

## Install census (all stock wheel parts)

`WheelDamageModelTests` lists the 14 parts that carry a `ModuleWheelBase`. Five name a broken object (`damagedTransformName`):

| Part (model folder) | Intact object | Broken object | Both found, with mesh | Broken object active in the file |
|---|---|---|---|---|
| `roverWheel1` (roverWheelM1) | `wheel` | `wheelDamaged` | yes | yes |
| `roverWheel2` (roverWheelS2) | `wheel` | `bustedwheel` | yes | yes |
| `wheelMed` (roverWheelTR-2L) | `wheel` | `bustedwheel` | yes | yes |
| `roverWheel3` (roverWheelXL3) | `wheel` | `bustedwheel` | yes | yes |
| `roverWheelM1-F` (SquadExpansion RoverWheel) | `Wheel` | `WheelBroken` | yes | yes |

The other nine (the landing legs and the gears: `landingLeg1`, `landingLeg1-2`, `miniLandingLeg`, `GearFixed`, `GearFree`, `GearSmall`,
`GearMedium`, `GearLarge`, `SmallGearBay`) have no broken object. A broken gear bends its strut and loses its wheel (plan 440), so they cannot draw two
wheels. Every one of the five pairs nests neither object in the other, so hiding the broken object leaves the intact one drawn.

## Decision

1. **The head hides the broken object of every wheel that is not broken.** A new `PartVisibility.HideBrokenWheelObject` does it by name (the
   `damagedTransformName` of the wheel's config, read once per definition). `EditorPartModels.Instance` calls it after `PartVisibility.Apply`.
   The flight path already does the same in `PartPoseNodes.Capture`, so both paths agree: intact hides the broken object, broken shows it.
2. **It is not put in `PartVisibility.Apply`.** `ApplyIfChanged` re-applies a model when its shroud or variant changes, which can happen to a broken
   wheel; putting the hide there would hide a broken wheel's broken look until the next repair.
3. **No change to `ApplyBroken`.** Breaking still shows the damaged object and hides the intact one.

## Not done

- The Godot harness screenshot of a TR-2L was not taken: the double-precision editor binary is not inside the paths this agent may use, so the picture and the
  pad check need the owner's `GODOT_BIN` (see the task doc).
- A wheel of a mod that names its own broken object is not covered by the census (it reads the stock install only).
