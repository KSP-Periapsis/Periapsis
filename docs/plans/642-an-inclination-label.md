# 642: the inclination is on the AN marker

**Status:** done. Trivial change (single behaviour, no new files), so no task doc.

**Owner design choice (2026-10-25, "less is more").** The contract target orbit (plan 636: contract window "View in tracking station", the tracking Missions list, the flight map) drew a separate "Inclination: N degrees" label at the orbit's highest point. It is gone. The inclination the contract asks for is on the ascending-node marker instead: "AN 30°". The descending node stays "DN". A contract that states no inclination keeps a plain "AN". When a vessel is tracked against the contract, the match suffix follows the degrees ("AN 40°  -40.0°" for 40 degrees off, "AN 30°  ok").

**Change.** `DemoFreePlaySession.ContractTargets` builds the label as `AN <deg>°`; `OrbitLines.SampleContractOrbits` puts it on the AN marker and no longer adds a `ContractMarkerKind.Inclination` marker (the enum value stays, unused). Tests: `ContractTargets426Tests` and `MapCheck.Contracts` follow.

**Outcome.** `ContractTargets426Tests` 8 of 8 pass; `-harness mission-control` passes, `mc-station-orbit` shows "AN 120°" on the retrograde target and "AN 0°" on the other, "DN" plain.
