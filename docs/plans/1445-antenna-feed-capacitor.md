# Plan 1445: antenna feeds and the discharge capacitor (row F6 of plan 1387)

**Branch:** `1445-antenna-feed-capacitor`. **Task doc:** `1445-antenna-feed-capacitor-task.md`. **Builds on:** 1395, 1397 (curved panels, capacitor fields), 1387.

## 0. Provenance

- Antenna feed rule: the mod's published source and README, read as text `[P]` (a ray from `RayDistance` in front of the feed point runs back to it; the dish colliders of an extended reflector it hits add `AddedRange x FeedScale` to the feeder's range; the nearest dish counts). Reflector dish geometry comes from the mesh named by `DishColliderName` in the part's model. Nothing decompiled.
- Capacitor slider, recharge catch-up and heat: the mod's published module description `[P]`.

## 1. What was built

- `data/Parts/Modules/AntennaFeedModules.cs`: behaviours for `ModuleAntennaFeed`, `ModuleDataTransmitterFeedeable` (stock transmitter equivalent) and `ModuleDeployableReflector` (stock antenna equivalent).
- `sim/CommNet/AntennaFeedGeometry.cs`: feed ray and dish triangles from the part model; `DemoFreePlaySession.AntennaFeed.cs`: finds the hit per feed, adds the bonus to the vessel's antenna power, part window rows (`Effectiveness`, `ReflectorName`, `ReflectorBuff`).
- A reflector counts as a deployable antenna (`PartStagingEligibility.IsDeployableAntenna`, `CraftDeployStates`, `ActionCatalogue`): extend and retract actions, saved state, breakage.
- `DischargeCapacitorBehaviour`: discharge rate slider (half to full), recharge catch-up on load (`catchUp` through the converter step), heat while discharging added to the part's thermal step.
- `sim/Docs/ModdingSurfaceDoc.cs` notes, `docs/42-modding-surface.md` regenerated and a section 9 row.

## 2. Findings

The flight test first failed with the reflector stuck Retracted. Cause: on the pad the dish (hung below the pod) was torn off by the ground when it extended, so the part left the vessel and the state read back as the Retracted default. Not a feed bug. The test now flies in orbit. Separately the reflector had not been counted as a deployable antenna; fixed above.

## 3. Acceptance

Feed family: 52 of 52 module instances have a behaviour (before 0), 29 of 29 parts leave the unsupported list (82 to 53 parts) on the modded copy. A feed facing an extended reflector gives 5 000 + 9 000 000 000 m relay power, folded 5 000. The capacitor slider lowers the rate to 1 600/s and a discharge loses 1 600 per second. Tests: `AntennaFeedFlightTests` (3), `AntennaFeedGeometryTests` (4), `AntennaFeedCapacitorTests`, `ModuleBehaviourFlightTests`.

## 4. Follow-ups

Feeds on a vessel in another physics bubble, ray tests against the reflector's true collider mesh instead of the dish triangles.
