# 404-career-04-science-defs.md - Science definitions, situations and subjects (career step 04)

**Status:** DONE (2026-10-20). Godot head (Unity frozen, ADR-017); rules in `data/` and `sim/`. **Branch:** `404-career-04`. Implements [`career/04-science-definitions.md`](career/04-science-definitions.md); the roadmap is [`career/README.md`](career/README.md). Independent of career step 01 (game modes): nothing here reads `GameInfo`, `GameModeRules` or `CareerState`; the one outward surface is `DemoFreePlaySession.CurrentScienceSubjectText` for the debug window.

## Goal

At any moment the active vessel has a science subject: which experiment it could run, on which body, in which situation (landed, splashed, flying low, flying high, in space low, in space high) and, where the experiment is biome-bound for that situation, in which biome. No collection, no points, no archive (steps 05 and 06): a decoded catalogue, a classifier, an identity string, a debug readout.

## Problem

- The experiment definitions (`GameData/Squad/Resources/ScienceDefs.cfg`, 18 of them) are not read by anything.
- The per-body science multipliers and the two altitude thresholds are in no cfg (a search of the install's cfgs finds none). They are serialized fields of each body's `CelestialBody` object in `sharedassets9.assets` (`docs/15` section 8 listed that object's fields as not fully decoded). Step 04 said "locate, else owner observation".
- No code says which situation a vessel is in for science.

## Solution

**Decoded from the bytes (new `docs/33-science-data.md`).**
- `ScienceDefs.cfg`: `EXPERIMENT_DEFINITION` blocks: `id`, `title` (a localization key), `baseValue`, `scienceCap`, `dataScale`, `situationMask`, `biomeMask`, `requireAtmosphere`, optional `requireNoAtmosphere` and `requiredExperimentLevel`, and a `RESULTS` block of text keys. Census with denominators.
- Per-body block in `sharedassets9.assets`: seven consecutive `float32` (the six situations, then recovery, in the order the step doc lists them, `[P]`), then two `float32` thresholds (flying, space), then an `int32` 0; found in 17 of 17 body objects by one rule (`BodyScienceReader`), with no table typed from memory.
- Part side: `ModuleScienceExperiment` keys with a part-to-experiment index (which parts can run which experiment).

**Shared code.**
- `data/Science`: `ScienceSituationMask` (bits 1 to 32, as the file's own header comment lists them), `ExperimentDefinition`, `ExperimentCatalogue`, `BodyScienceValues`, `BodyScienceReader`, `ScienceExperimentModule`, `ScienceExperimentModules`.
- `sim/Science`: `ScienceSituation`, `ScienceSituations.Classify` with hysteresis, `ScienceSubject` (id `experiment@BodyNameSituationBiome`, the shape the file's own result keys use), `ScienceSubjects`, `BodyScienceTable` with a source column, `ScienceTuning` (the only `[H]` number: the hysteresis band).
- `DemoFreePlaySession.Science.cs`: the vessel's situation and subject from the state the HUD reads (altitude above sea level, landed, in water, the body's atmosphere top). `FlightSessionBootstrap` loads the catalogue and the body table once.
- Godot `DebugWindow`: a "Science subject" section: the situation, the biome and the subject id for an experiment chosen from the catalogue.

**Rules.** Landed on dry ground is landed; resting on the sea is splashed; otherwise, over a body with an atmosphere, below the atmosphere top it is flying (low under the body's flying threshold, high from it), and at or above the atmosphere top, or anywhere over an airless body, it is in space (low under the space threshold, high from it). Airless bodies have no flying `[P]`. The biome joins the subject only when the experiment's `biomeMask` has the situation's bit; the biome key is the biome name with spaces removed (`docs/14` 7.22.5). `[H]` the hysteresis band.

## Not done on purpose

Collection, transmission, results, points, archive (05, 06); asteroid and comet subjects (no asteroids); any UI beyond the debug rows; whether the original applies hysteresis (it is `[H]`, one constant).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Science/*.cs` | New | Catalogue, per-body block reader, part-side modules |
| `sim/Science/*.cs` | New | Situation, subject, tuning, body table |
| `sim/Presentation/DemoFreePlaySession.Science.cs`, `FlightSessionBootstrap.cs` | New / modify | Live subject; one-time load |
| `godot/Scripts/Ui/DebugWindow.cs`, `Boot.Debug.cs` | Modify | Readout rows |
| `tests/Periapsis.Data.Tests/Science404Tests.cs`, `tests/Periapsis.Sim.Tests/Science404Tests.cs` | New | Corpus census, thresholds, classifier, subjects at the pad, low orbit and the large moon's surface |
| `docs/33-science-data.md`, `docs/00-project-plan.md`, `docs/plans/career/*` | New / modify | The decode, the checklist, step marked done |

## Verification

Data: every experiment parses with zero unread keys (18 of 18); each of 17 bodies has a block with both thresholds and seven multipliers. Sim: hand-computed classifications at the thresholds, hysteresis, the biome-mask rule, the subject id. Session: the pad is landed with a facility biome, a circular orbit above the space threshold is in space high and below it in space low, the large moon's surface is landed with its map biome. Harness: the debug readout.

## Outcome

- **The numbers were in the data.** Each body's `CelestialBody` object holds seven multipliers and two thresholds as consecutive `float32`; one locator rule matches exactly once in 17 of 17 objects (`docs/33` section 3). Independent check: in 5 of 5 atmosphere-bearing bodies threshold A lies under the atmosphere depth `16` decodes separately and B above it. The step doc expected an owner-observation table; what is left for the owner is the slot labels (`[P]`, slots 6 and 7 are equal on 15 of 17 bodies) and the hysteresis (`[H]`).
- **Catalogue:** 18 of 18 experiments read with zero unread keys; 36 `ModuleScienceExperiment` modules over 28 of 358 base parts, all 36 ids resolve, 13 of 18 experiments have a carrying part.
- **Found on the way:** the biome throttle of the HUD (`CurrentBiome`, 250 ms of wall time) is stale for a moment after a placement or switch (the first test read "Launch Pad" in orbit); subjects use `BiomeOfVessel` measured at the call. The debug window grew past a 1152 x 648 screen with the new section, so it now scrolls when taller than the screen and the science section sits at the top.
- **Tests:** `Science404Tests` in `Periapsis.Data.Tests` (6) and `Periapsis.Sim.Tests` (21 incl. theory rows): classifier at every boundary, hysteresis, subject ids, availability, and the live subject at the pad (landed, launch pad), 100 km up (in space low), above the space threshold (in space high), flying low and high inside the atmosphere, and the large moon's surface (landed, its map biome). Harness `deploy-debug` reads the debug window's section on the pad, in orbit and landed (`scienceOnPad`, `scienceInOrbit`, `scienceLanded` in its JSON); its editor steps failed on two mouse-click checks in this environment (a right click closing an unpinned window; the draft holding 71 of 73 parts), both before any debug-window step and in code this plan did not touch.
