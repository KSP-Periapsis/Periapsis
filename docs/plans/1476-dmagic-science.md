# Plan 1476: DMagic Orbital Science's science modules

**Branch:** `1476-dmagic-science`. **Task doc:** `1476-dmagic-science-task.md`. **Builds on:** plans 404/405 (experiments, run, data), 412 (experiment deploy animation), 1395 (module registry, stock equivalents), 1452 and 1464 (mod queue). **Stub:** `backlog/mod-support-queue.md`.
**Provenance:** **[P]**. Keys from the shipped configs of the modded test copy (`GameData/DMagicOrbitalScience`); rules from DMagic's published source, https://github.com/DMagic1/Orbital-Science (`Source/Part Modules/*.cs`, read as text on 2026-11-04, owner permission of 2026-11-02; no DLL opened).
Owner request (2026-11-04): "we should support those science modules". Pre-approved.

## 1. What the source says

`DMModuleScienceAnimate` is a **subclass of the stock experiment module** (same keys, stored data, dialogs) that adds a clip with deploy, retract and toggle events. Of the mod's other experiment modules, `DMSoilMoisture`, `DMSolarCollector`, `DMXRayDiffract`, `DMBioDrill`,
`DMBathymetry`, `DMRoverGooMat`, `DMReconScope`, `DMSIGINT` (through `DMBreakablePart`), `DMAnomalyScanner` and the Universal Storage variants are subclasses of that one, changing only where the vessel counts as being (`getSituation`/`getBiome`), a refusal (`canConduct`) or what the clip does.
So most of the mod reduces to the experiment system the project already has.

## 2. Design

`data/Parts/Modules/DMagicScienceModules.cs`: one definition class, `DMagicScienceModuleDefinition(name, rule)`, registered for 12 module names. Its `StockEquivalents` writes, beside the plugin node, a stock `ModuleScienceExperiment` (every key the two modules share is copied; `usageReqMask*` default to -1, the mod's field default, where the stock reading of an absent key is 0; `periapsisRule` carries the situation rule) and, when the module names a clip, a `ModuleAnimateGeneric`
(plan 412's experiment animation then opens it with the run and closes it with the reset). A module flagged `noScience` (an antenna-only soil probe) or without an `experimentID` makes none. Two modules (`DMMagBoomModule`, `DMEnviroSensor`) are readouts only and are registered with no behaviour.
Every stock system (run, review, keep, transmit, lab, recovery, saves, action groups) then treats the part as the stock thing; nothing in the science code is DMagic-specific.

**Situation rules** (`data/Science/ScienceModuleRules.cs`, read from `ScienceExperimentModule.Rule` by the session's `ScienceViewFor`, which `SituationRefusal`, the run refusal, the preview and `RunExperiment` now use for every module):

| Module | Rule | Source |
|---|---|---|
| `DMReconScope` | in space low reaches 5 times the body's space threshold | `getSituation` |
| `DMSIGINT` | the same, 10 times | `getSituation` |
| `DMBathymetry` | splashed in the sea, in space high anywhere else; the biome key carries `Shallow` | `getSituation`, `getBiome` |
| `DMBioDrill` | refused over an airless body unless it is one of seven the code names | `canConduct` |
| any | `customFailMessage` replaces the generic refusal when the situation does not fit | `canConduct` |

The X-ray drill's ground contact needs no rule: its experiment runs in the landed situation only.

## 3. Gaps `[H]`

- Animation timing (`experimentWaitForAnimation`, `waitForAnimationTime`, `keepDeployedMode`, `oneWayAnimation`, `animSpeed`) is not read: the result is recorded at once and the clip follows the deploy state (opens with the run, closes with the reset).
- `experimentLimit` above 1 (several stored samples; 10 modules) holds one result. `asteroidReports` (14 modules) files nothing under an asteroid.
- Bathymetry depth: the sim has no submerged depth of a part, so a floating part reads `Shallow` (the mod's `Deep` and its doubling are unreachable). The bio drill's doubling at one body, the SIGINT dish's breaking, the soil probe's transmission switch, the recon scan for contracts, the magnetometer field readout and the environment gauges are not applied.
- DMagic's own contract types are out of scope (they need the mod's contract generator; the project's contract engine has no hook for them).
- Not built (no fit): `DMAnomalyScanner` (needs the anomaly list and distances), `DMAsteroidScanner` (an asteroid interior scan on the ore-analysis system), `DMSeismicHammer` and `DMSeismicSensor` (thumps and pods placed on the ground and timed against each other).

## 4. Outcome

- **Census** (modded copy `KSP-modtest`, `DMagicScienceTests.Census_of_the_DMagic_parts_on_the_modded_copy`): the folder has 43 `PART`s; **36 load** (the 7 `dmUS2*` parts are gated on Universal Storage 2, not in the copy, `NEEDS[UniversalStorage2]`, and never reach the catalogue; their module names are registered all the same).
  Parts with no unsupported module: **0 of 36 before, 31 of 36 after**; 33 experiment modules read, every one naming an experiment the mod defines. Unsupported module names left: `DMAnomalyScanner` (1 part), `DMAsteroidScanner` (3), `DMSeismicHammer` (1), `DMSeismicSensor` (1).
  Per module (loaded parts / all in files): the animate module 19 (all supported); the soil, solar, goo and mat, X-ray, bio drill, bathymetry, recon and SIGINT modules all supported; Universal Storage variants registered, untestable without the gate.
- **End to end** (install-tier tests on the copy): the magnetometer boom runs on the pad (`magScan@KerbinSrfLandedLaunchPad`, 4 Mits), the radiometer refuses on the pad with its own text and runs in high orbit (`dmRadiometerScan@KerbinInSpaceHigh`), the recon scope files `dmReconScan@KerbinInSpaceLow` at 600 km (in space high for any other experiment).
- **Harness**: `-harness science -science-script dmagic -install <modded copy>` (pod and boom on the pad): window, run, record, review dialog; 6 of 6 steps pass; pictures `science-dmagic-window.png`, `-recorded.png`, `-dialog.png` read.
- No new interface text: refusals use the mod's own `customFailMessage` or the project's existing raw refusal strings (not localized anywhere in `sim/`); the new one ("not on this body") follows them.
- Tests and build: see the task doc.
