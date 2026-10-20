# Robotics step 1: the data reader

**Status:** DONE (plan 432, 2026-10-20; the records are one `RoboticServoSpec` for the four servo and rotor modules rather than one per module; the census and the keys the roadmap missed are in `docs/39` section 1). Roadmap: [`README.md`](README.md). No behaviour; reads the install into typed records and proves it on the whole corpus.

## Goal

`data/Robotics` turns every robotic module of the install into a typed record, with units and each field's confidence, so later steps never touch raw `ConfigNode` text. It also fixes the two things the earlier plan (396) only half read: the hinge and piston limits used for drag cube labels.

## Scope

Readers, one per module, from the part's `SourceNode` (the pattern `ServoDragCubes.InitialFraction` already uses):

| Record | Module | Fields |
|---|---|---|
| `ServoSpec` (shared) | hinge, piston, rotation servo, rotor | `ServoTransformName`, `BaseTransformName`, attach node names (comma list), `ServoSrfMeshNames`, `MainAxis` (X, Y; default per module), `TraverseVelocityMin/Max`, `MaxMotorOutput`, `MotorizedMassPerKN`, `MotorizedCostPerDriveUnit`, `Efficiency`, `BaseResourceConsumptionRate`, `ReferenceConsumptionVelocity`, resource rows (`RESOURCE`, `INPUT_RESOURCE`, `OUTPUT_RESOURCE`: name, rate, flow mode), `ConnectedMassScale` |
| `HingeSpec`, `RotationServoSpec` | angular | `HardMin/Max`, `SoftMin/Max` (`softMinMaxAngles`), `TargetAngle`, `DriveSpringMultiplier`, `DriveDampingMultiplier` (the data's misspelt `...Mutliplier` keys are byte-matched literals) |
| `PistonSpec` | linear | `HardMin/Max`, `SoftMin/Max` (`softMinMaxExtension`), `TargetExtension`, `ServoMass`, `PositionSpringMultiplier`, `PositionDampingMultiplier` |
| `RotorSpec` | rotor, rotor engine | `RpmLimit`, `BrakeTorque`, `RotorSpoolTime`, `RotationMatch`, `AngularPositionSpring`, `AngularPositionDamper`, `RotorTorqueCurveFlag`, intake and alternator companions found on the same part |
| `NodeSetSpec` | `ModuleDynamicNodes` | `autostrut`, each `NODE_SET` (`DisplayText`, `NodePrefix`, `SetCount`, `Symmetry`) |
| `AutoShiftSpec` | `ModuleResourceAutoShiftState` | the shut-off and start-up thresholds, affected module and resource |
| `ControllerSpec` | `ModuleRoboticController` | EC rate, `mapActionsToSymmetryParts` (part level) |

`PartDefinition` exposes `Servo`, `Rotor`, `NodeSets`, `Controller` (null when absent), cached like variants (plan 380).

## Blades

The nine blade parts keep their `ModuleControlSurface` reader (plans 215, 233); step 1 adds only `displaceVelocity` and `velocityOffset` (parsed, not used until step 6) and checks no blade lacks the four inline curves (the plan 215 census says 9 of 9 have them).

## Evidence and checks (all install-backed, with denominators)

1. 21 of 21 servo, rotor and rotor-engine parts and 1 of 1 controller parse with zero unknown keys in the module node; any key the reader does not know is listed, not ignored, so a new field is a finding.
2. Hard limits ordered (`min < max`) and soft limits inside hard limits, N of N.
3. `traverseVelocityLimits` min not above max; `targetAngle` inside the soft limits where present.
4. Every `servoAttachNodes` name resolves to a `node_*` of the part or to a `ModuleDynamicNodes` prefix set (rotors' `N2_1`..`N8_8`): X of X; the rotor engines add `N9_1`.
5. `breakingForce` and `breakingTorque` read for 21 of 21 (all 200 today); cross-check against plan 396's seven `0|50|100` parts: the same fractions come out.
6. Mass: tabulate `mass` against `maxMotorOutput * motorizedMassPerKN` for the 21 parts and report the relation, if any, as `[H]` (observation 3 of the roadmap decides it).

## Not in scope

Behaviour, the editor, saving, EC accounting. The config does not name a KAL timeline, so no timeline reader exists here (step 7).

## Files (to confirm at investigation)

`data/Robotics/*.cs` (new, licence header), `data/Parts/PartDefinition.cs` (accessors), `tests/Periapsis.Data.Tests/Robotics*Tests.cs`; `docs/` section in the part-data spec (a new numbered doc is the plan's choice) with the census table.

## Verification

Data tests green with `PERIAPSIS_KSP_INSTALL` set; a test per rule above; `ServoDragCubes` tests unchanged. Hard rule: no float `==`; epsilons named.
