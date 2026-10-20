# Career 04: science definitions, situations, biomes and altitude bands

**Status: DONE (2026-10-20), plan 404** ([`../404-career-04-science-defs.md`](../404-career-04-science-defs.md); spec [`../../33-science-data.md`](../../33-science-data.md)). The per-body multipliers and both altitude thresholds were located in each body's `CelestialBody` object (17 of 17, one locator rule) and are read at run time: no owner observation is needed for the numbers, only for the slot labels (`[P]`) and the hysteresis (`[H]`), listed in `33` section 7. The debug window shows the active vessel's subject (a "Science subject" section).

**Size:** M. **Depends on:** 01. **Ships:** the decoded experiment catalogue and a `ScienceSubject` identity (experiment x body x situation x biome) computed live for the current vessel. No gameplay yet; a debug readout proves it.

## Goal

Know, at any moment, which science subject the craft is in: the experiment id, the body, the situation (landed, splashed down, flying low, flying high, in space low, in space high) and the biome. This is the key every later science step uses for results, archive and diminishing returns.

## What exists to build on

- `GameData/Squad/Resources/ScienceDefs.cfg` (named in `docs/25` section 5; `docs/14` section 7.22 already cross-checked its result-text keys against the biome names).
- `BiomeLookup` and `DemoFreePlaySession.Biome` (current biome every 250 ms), per-body biome maps (plan 210, 213), `OrbitSituation`, atmosphere height per body (`docs/16`), the facility biome names (plan 213).
- `ModuleScienceExperiment` modules on 40 parts (`docs/22`), with `experimentID`.

## Data to decode

All in `ScienceDefs.cfg` per `EXPERIMENT_DEFINITION`: `id`, `title`, `baseValue`, `scienceCap`, `dataScale`, `situationMask`, `biomeMask`, `requireAtmosphere`, `requireNoAtmosphere`, and nested `RESULTS` text keys (by situation and optionally biome; value is the result text). Plus per-body science multipliers: they sit in the body's own data (per-body `science` values: landed, splashed, flying low, flying high, space low, space high, recovery) **[locate: possibly `docs/15`'s `CelestialBody` object doubles, or a PQS/body cfg; if not found, `[OBS]`]**. Altitude band boundaries: per-body `scienceValues` "flying altitude threshold" and "space altitude threshold" (the atmosphere height and a multiple of it) **[locate or OBS]**. Decode with a new `analysis-tools` mode (a census with denominators: number of experiments, how many have each mask bit, how many have biome-specific results), in a `docs/` spec section (a new `32-science-data.md`).

Also decode the part-side config of each `ModuleScienceExperiment`: `experimentID`, `xmitDataScalar` (transmit efficiency), `dataIsCollectable`, `usageReqMaskInternal` (needs crew or not), `collectActionName`, `resettable`, `rerunnable`, `resourceToReset`.

## New shared sim rules

- `ScienceSituation` enum and `ScienceSituations.Classify(vessel state, body)` (landed, splashed, flying low/high by the atmosphere altitude threshold, space low/high by the space-high threshold).
- `ScienceSubject` = (experimentId, bodyId, situation, biome or none). Biome is part of the subject only when the experiment's `biomeMask` has the situation's bit.
- `ExperimentCatalogue` loader.
- Altitude thresholds table with source column (`[C]` if found, `[H]` otherwise).
- Edge cases: situation on a body with no atmosphere (no "flying"), the water case (splashed uses the sea level test of the terrain rule), a vessel just crossing a threshold (hysteresis so a result does not flip on noise).

## UI

A debug window row "science subject: temperature, home body, flying low, shores" and, in sandbox, nothing else. Optionally the part window of an experiment shows its title and whether it can run here.

## Save format

None (derived state). The catalogue is read from the install.

## Verification

Unit: parse of the whole `ScienceDefs.cfg` (denominator: every experiment, zero unparsed keys), classification for hand-picked states (a pad on the home body is "landed, launch pad biome"; 30 km up on the home body is flying high), masks. Harness: drive the existing pad, ascent and orbit scenarios and log the subject at each phase; compare against the expected sequence (landed, flying low, flying high, space low) with the transitions at the expected altitudes.

## Risks

Per-body multipliers and thresholds may not be in a config we can read; they then become an owner-observation item (a table of eight numbers per body for the bodies in the game). The biome mask semantic must be checked per experiment: some experiments are biome-bound only in some situations.

## Owner observations needed

Per-body science multipliers and altitude thresholds if not decodable; confirm the situation boundaries by watching the original's experiment title change on a low and a high flight.
