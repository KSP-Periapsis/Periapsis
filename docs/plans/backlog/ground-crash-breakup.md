# Ground crash: parts break apart and scatter (stub)

**Origin:** owner report 2026-10-28 (stock `Aeris 4A`, cockpit overheated, wreck followed to the ground: it exploded on impact but the parts stayed where they were, whole). Moved here from `../known-bugs.md` by plan 727, which did the control half (Part A) and left this as a feature.

## Goal (as the original)
A crash on the ground breaks the craft up: each part whose impact speed exceeds its `crashTolerance` is destroyed with an explosion, overloaded joints break, and the surviving parts come apart as separate debris vessels with their own physics (tumble, bounce, slide), not frozen in place.

## Diagnosis (plan 727, read from the code; not yet measured in a run)
The impact path already exists and is per part, but ends in a hold, not in motion:

- **Primary vessel** (`DemoFreePlaySession.cs`, `TryResolveGroundContact` around the "Per-part crash tolerance (plan 062)" block, then `ApplyImpactResult`): `ImpactResolution.Resolve` (`sim/Physics/ImpactResolution.cs`) layers the collision spheres bottom-up along the up axis and tests each layer's closing speed against each part's tolerance (`BuildToleranceByInstanceId`, the catalogue's `crashTolerance`, `PartCrashTolerance`). The cascade stops at the first layer in which one part survives.
  - **Verdict `Total`** (every sphere that was closing broke, which is what a fast flat crash gives): `ApplyImpactResult` sets `IsCrashed`, `PinToRadius`, records the impact, and returns. **No part is removed**; the vessel stays one whole vessel pinned at the surface. The head draws one explosion effect (plan 480's `RecordDestruction`) and the flight-over report says "Destroyed". This is the owner's picture: an explosion, and every part still in place.
  - **Verdict `Partial`**: `World.RemoveParts` drops the destroyed parts and splits what is left into connected pieces; every piece is put on the ground with `HoldPieceOnSurface` (`World.SetLandedBodyFixed`: a held vessel, zero velocity, attitude as it was). So even the pieces that do separate do not move after the split.
- **Debris vessels** (`DemoFreePlaySession.Debris.cs`, `LandDebris`): same cascade with the piece's tolerances, then `HoldPieceOnSurface`; a `Total` removes the vessel.
- There is no joint model. `RemoveParts` splits by tree connectivity only; nothing breaks a joint for load or impact (the original breaks joints whose force exceeds the part's `breakingForce` / `breakingTorque`; these are in the part configs and are not read by any sim code).
- There is no rigid-body motion for a non-primary vessel after contact: debris is stepped as a point mass in the bubble (`StepDebrisInBubble`, gravity, drag, a stored turning rate) until its lowest part box reaches the surface, then held. It has no ground contact response (bounce, friction, slide, tumble on a slope).

## What a plan would need (large: a contact and joint model)
1. A ground contact response for a vessel in the bubble: per-part (box) contact points against the terrain, normal impulse with a restitution, Coulomb friction, so a piece bounces, slides and tumbles and comes to rest by itself (the held state becomes the end of that, not its start).
2. Per-part impact: use the closing speed at each contact (linear plus omega x r, as `ImpactResolution` already does per sphere) and destroy a part when it exceeds the tolerance in the same step, with its explosion (the head already draws one per destroyed part id).
3. Joint breaking: from `breakingForce` / `breakingTorque` (data to be read; the unread config keys are the only source), compare the impulse carried through each attachment joint in the impact step and break the joint when it exceeds the limit; the split then goes through `World.RemoveParts`-style connectivity (a new `World.BreakJoints`).
4. Every resulting piece becomes a debris vessel with the linear velocity and turning rate of its own centre of mass at the moment of the break (the primary piece's velocity plus omega x r, plus the contact impulse), so the existing bubble stepping carries it on.
5. A `Total` stops meaning "the vessel stays whole": the surviving parts (a tolerance above the closing speed, or not closing) go on as pieces and the destroyed ones are removed.
6. Harness and tests: a crash scenario (Aeris 4A dived into the ground; a tolerance-12 craft dropped on its side) that checks the part count splits into several vessels, the pieces move (velocity not zero a frame after the break), and settle. Sim tests per AGENTS.md "Writing a flight test" (real physics config, a rotating ground body, real fuel masses).

Open questions for the owner: how much of the original's joint-force model to copy against a simpler energy rule; whether a wreck that explodes leaves persistent debris vessels for the tracking station (the original does, until its debris limit).
