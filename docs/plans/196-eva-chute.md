# 196-eva-chute.md — A person outside can open a parachute

**Status:** DONE (2026-10-12). A person outside can open, ride and cut a chute (key `C`, harness); lands at ~2.4 m/s.
**Branch:** `196-eva-chute`
**From backlog:** `crew-and-eva-part-two` (the EVA chute item).

## Goal

A person who steps out in the air, or jumps off a craft, can deploy a parachute and land at a survivable speed. The
chute opens partly at first and fully below its deploy altitude, and is cut on landing.

## Census (`EvaChuteCensus196Tests`, all of `GameData`)

- The full EVA configs (`kerbalEVAFuture`/`Vintage`, male and female) carry `ModuleEvaChute`, identical on all four:
  `stowedDrag 0.22`, `semiDeployedDrag 1`, `fullyDeployedDrag 500`, `minAirPressureToOpen 0.04`, `deployAltitude 1000`,
  `deploymentSpeed 1.0`, `semiDeploymentSpeed 1.0`, `autoCutSpeed 0.5`, `chuteMaxTemp 650`, plus steering keys.
  Their `ModuleInventoryPart` `DEFAULTPARTS` hold `evaChute` and `evaJetpack`, so every person outside carries a chute
  `[P]`. The plain `kerbalEVA` stub Periapsis spawns has none of this; the keys are read from the full variants.
- No `PartDatabase.cfg` entry for any `kerbalEVA*`. The cargo part `evaChute` has one (labels to be read in M2).
- The drag triple equals the stock single chute's `ModuleParachute` keys, so the canopy is the same size class.

## Solution

1. **Data.** Read `ModuleEvaChute` from the first full EVA variant found (no hardcoded values; the part names are
   byte-matched literals). Read the `evaChute` cube set from `PartDatabase.cfg`.
2. **State.** Per person outside: stowed → semi-deployed → fully deployed → cut, reusing `ParachuteState`'s phases and
   timing where it fits. Deploy is a player action (the part window's EVA entry / a key the EVA input already
   maps, following existing EVA actions). It arms only in air at or above 0.04 atm static pressure. Semi becomes
   full below 1,000 m radar altitude. Each transition takes `1/deploymentSpeed` s. It is cut automatically on ground
   contact below `autoCutSpeed`, and the player can cut it.
3. **Drag.** While deployed, `EvaMotion`'s free-flight drag uses the chute's cube for the phase (`evaChute`
   `PACKED`/`SEMIDEPLOYED`/`DEPLOYED`, or whatever labels M2 reads, blended through transitions as plan 050 does).
   It is sampled with the flow along the person's up axis, through `DragCubeSampler`, on top of the person's own
   point drag. Stowed adds nothing.
4. **Presentation.** Out of scope beyond a state readout (the person is a stand-in model). The harness gets
   `DescribeEvaChute()`.
5. **Save.** Chute phase round-trips in flight saves.

## Verification

- Unit: terminal descent speed of a 90 kg person (the EVA mass Periapsis uses) at sea level with the full chute:
  `v = sqrt(2 m g / (ρ · CdA))` with CdA sampled from the shipped cube, asserted against a value computed in the test
  from the cube's own numbers. Deploy refused in vacuum and below 0.04 atm. Semi → full at 1,000 m. Cut on landing.
- Live: EVA from a craft at ~3 km on the home body (harness `PlaceAboveVessel`/drop or `Eva` while airborne). Deploy,
  run `DescribeEvaChute` and the descent rate per second to touchdown, touchdown speed under the EVA crash threshold.

## Outcome

- **Canopy cube `[H]`.** The `evaChute` cargo part has only a `Default` cube (the packed item, faces ~0.04 m²), not a
  canopy. `ModuleEvaChute`'s drag keys (0.22 / 1 / 500) equal `parachuteSingle`'s `ModuleParachute` keys, so the open
  canopy flies the `parachuteSingle` cube set (PACKED/SEMIDEPLOYED/DEPLOYED, plan 050 blend). Named in
  `EvaChuteSpec.CanopyCubePartName`. The module's drag numbers are read but not used.
- Deploy: input action `crew.eva_chute` (default `C`): opens a stowed or cut chute, cuts an open one. Refused on the
  ground and below 0.04 atm ("air too thin (0.001 atm, needs 0.04)" at 40 km). Phase in the person's world record, so
  flight saves carry it. Unit: Data 753, Sim 2180.
- Live, `Kerbal 1`, pod placed at 3 km, 30 m/s, −30°; person out, chute deployed:
  - Semi-deployed at ~45 m/s descent.
  - Full at 984 m radar, 41 → 2.5 m/s in about a second (~4 g).
  - 2.48 → 2.35 m/s down to the ground (the canopy cube's terminal speed rises slightly as the air thickens).
  - Cut automatically on landing. Landed, not crashed.
- Not done: steering keys (`chutePitchRate` and others), drawing a canopy on the stand-in model, the opening shock
  (semi barely slows the fall, so a low EVA meets the 1,000 m opening at ~41 m/s).
