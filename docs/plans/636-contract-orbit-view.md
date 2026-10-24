# 636: a contract's target orbit can be seen, and a satellite needs a probe core

**Branch:** `636-contract-orbit-view`. **Status:** done (owner pre-approved, 2026-10-24).

## Problem

The player could not tell the orientation or direction of a satellite or specific-orbit contract's target orbit (periapsis and apoapsis within the larger of 5 % and 750 m, inclination within 10 degrees). The ghost orbit was already computed (`ContractTargets`, `OrbitLines.SampleContractOrbits`) and drawn in the flight map and the tracking station, with Pe/Ap labels, but with periapsis on the ascending node (so Pe and AN overlapped) and no sign of which way it is travelled. Mission Control's "View in tracking station" only knew survey waypoints, and the station's list was a "Survey waypoints" filter with no list. A second blocker: a satellite contract was offered before the player had a probe core.

## Changes

- The ghost orbit carries the argument of periapsis 45 degrees (`DemoFreePlaySession.ContractOrbitArgumentOfPeriapsisDegrees`, `[H]`: the contract leaves the node and the argument free) so Pe, Ap, AN and DN are four distinct points.
- `OrbitLines` adds AN and DN markers and six direction chevrons (`ContractMarkerKind.Direction`, with the velocity direction). `MapMarkers.PlaceChevron` draws a triangle pointing along the line on screen, in both the flight map and the station; no text.
- "View in tracking station" is offered for a contract with a target orbit as well as waypoints (`MissionControlModel.HasWaypoints`), in Mission Control and in the hub's contracts panel (`ContractsWindow.CanViewInStation`). The flight HUD's tracker has none: the station opens only from the space centre. The station selects the orbit and frames it (`MapView.AimAtOrbit`).
- The station's bottom-left section is "Missions": a row per contract waypoint and per target orbit (the waypoint filter still applies); a click focuses it.
- A satellite is offered only when `ContractWorldInfo.HasUnlockedProbeCore` is not false (the session answers: an unlocked part with `ModuleCommand` and `minimumCrew` 0). `[H]`: the install's `Contracts.cfg` Satellite section names no part requirement (only `PART_REQUEST` extras, already limited to unlocked parts); the original gates it in code. The 2/3-star unlock rule is untouched.

- A station or base contract (`MakeBuild`) drew its required capabilities (antenna, docking port, power) from all three whatever the player had. It now draws only from capabilities some unlocked part gives (`ContractWorldInfo.HasUnlockedCapability`, answered from `ContractModules.CapabilitiesOf`), and is not offered while fewer are available than the prestige asks for.

- A part recovery and a compound recovery (plan 609) are offered only once a part with `ModuleGrappleNode` is unlocked; the kerbal-only rescue stays ungated. Owner's rule (`[H]`): `Contracts.cfg` states no such requirement (only the `Allow*` flags).

- Outposts (`MakeBuild`, base) are never offered on the home body (owner's rule, `[H]`: the Base block names no exclusion).
- Tourism: the generator drew only orbit, flyby and landing stops. It now adds a suborbital stop over home (`SituationGoal.Space`, the install's "Suborbital spaceflight on ..." text, `[H]`); orbit, flyby and landing trips to other bodies were already gated by the player's `Orbit:`/`Flyby:`/`Land:` progress and stay so.
- Owner design choice, departing from the original (whose tourists of one contract could each have other destinations): every tourist of a contract takes the same trip, one destination and one kind of visit (one stop, was up to two).

- Part names: a contract names a part by the config spelling (`science_module`), a craft or save by the dotted one (`science.module`), and the contract checks compared them with `==`, so "carry a Science Jr." never turned green. Every comparison (part present, part tested, test lookup, duplicate offer, repeat key) now goes through `ContractPartNames.Same`.

## Tests

- `ContractTargets426Tests.Plan636_*`: prograde (30) and retrograde (150) targets, chevron sense about the pole, nodes on the equator.
- `SatelliteGate636Tests`: no satellite offers without a probe core, offers once there is one.
- `mission-control` harness (`MissionControlCheck.OrbitView.cs`): accepts a retrograde satellite contract, View in tracking station, the orbit, nodes, chevrons and the Missions row in the JSON (`orbitView`), picture `mc-station-orbit-<size>.png`.
