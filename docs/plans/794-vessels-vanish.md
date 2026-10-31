# 794 - Vessels vanish (launch and revert wiped the world)

**Fixes:** the known-bugs entry "Tracking station shows no debris" (deleted; same cause).

## Problem

Owner, 2026-10-31: a space station is gone from the tracking station after a moon flyby, and earlier a dropped orbital stage was missing.

## Outcome

**Cause.** `DemoFreePlaySession.TrySpawnCraftOnSurface` (every launch from the hub, and every revert to launch, which launches again) cleared the whole
vessel list (`while (Vessels.Count > 0) RemoveVessel(...)`) and put back only the vessels of accepted rescue contracts (plans 644, 743). So a launch
deleted every station, craft in orbit and piece of debris the game held. A revert to the building (`DiscardFlightForEditor`) did the same.
The owner's `sandbox-63` save held one vessel for this reason. The suspects named in the report were cleared: `DestroyDoomedUnloadedVessels` only judges
vessels on a falling path inside an atmosphere, a recovery (`RemoveVessel`) removes by index only the recovered vessel, and the stage-debris trace
(`TrackingDebrisTests`) kept the stage until a later launch.

**Fix.**
- A launch adds the craft and keeps every other vessel (and their held attitudes); only a vessel held within 100 m of the launch point is dropped, as it would
  overlap the new craft. A craft that cannot be built no longer costs the vessels either.
- `RecordLaunch` keeps a snapshot of the other vessels. A revert to launch removes the flown craft and what the flight made and puts the snapshot back; a revert
  to the building does the same without a new craft. A flight resumed from a save has no snapshot: the vessels that are not the controlled one and not debris stay.
- Tests: `LaunchKeepsOtherVesselsTests` (station through launch, two reverts to launch, warp, hub, save, recovery; revert to building; no snapshot);
  `RescueStation644Tests` updated (a launch now drops nobody).

**Not done.** A landed craft that rests on the pad when a new one is launched still goes (100 m rule); the original refuses the launch there.
