# Plan 1596: DMagic's anomaly, asteroid and seismic modules

**Branch:** `1596-dmagic-modules`. **Task doc:** `1596-dmagic-world-modules-task.md`. **Builds on:** plan 1476 (the DMagic experiment modules), 1522 (mod registry), 1406 and 1415 (anomaly catalogue, named places), 697 (held asteroids). **Stub:** `backlog/mod-support-queue.md`.
**Provenance:** **[P]**. Rules from DMagic's published source, https://github.com/DMagic1/Orbital-Science (`Source/Part Modules/DMAnomalyScanner.cs`, `DMAsteroidScanner.cs`, `DMSeismicHammer.cs`, `Source/DMSeismometerValues.cs`, `DMSeismicHandler.cs`), read as text on 2026-11-09; numbers from the shipped part and science files of the modded copy. No DLL opened. Owner priority: popular mods first.

## 1. What the source says

- **Anomaly scanner** (`DMAnomalyScanner`): a stock-style experiment whose situation is `SrfLanded` on the ground or the sea and `FlyingLow` otherwise, and whose biome is the name of the anomaly within 250 m (it stops at the first), cleaned up (`Monolith00` is `Monolith 1`, `MSL` is `Mast Camera`, `IslandAirfield` is `Island Airfield`, ...). With none within 250 m nothing runs ("No anomalous signals detected"); further out only a distance hint is shown. The result keys of the shipped science file are `<Body>SrfLanded<Name>` and `<Body>FlyingLow<Name>`, the experiment's masks are 0 (the module finds the situation itself).
- **Asteroid scanner** (`DMAsteroidScanner`): needs a second, deployed and powered unit 2 to 2000 m away and the dish pointing through an asteroid. Subject: in space low over the asteroid's body, biome the asteroid's type and seed. Value: `min(1, chord / width)` of the full value, width by size class A to E 4, 8, 14, 20, 26 m and 40 m for any other.
- **Seismic hammer and pod** (`DMSeismicHammer`, `DMSeismicSensor`): both file `dmseismicHammer`, landed with the biome. The result is scaled by the hammer's score (`DMSeismometerValues.updateScore`): base (hammer 0.4, pod 0.2) plus 0.1 per pod (to 0.2) plus the best near pod (10 m to 2.5 km, 0.15 by distance reaching full at 500 m, 0.05 by bearing 20 to 90 degrees from the far pod) plus the same for the best far pod (2.5 to 15 km, full at 4 km); five pods with two beyond 10 m give 1. A pod files the best score of the hammers within 15 km. Data amount is `baseValue * dataScale * score`.

## 2. Design

Generic rules in `data/Science/ScienceModuleRules.World.cs` (the core names no mod; the mod's definitions write them into the stock experiment node as `periapsisRule`):

| Rule | Written by | Effect |
|---|---|---|
| `near-anomaly:250;MSL=MastCamera,Randolith=RandomMonolith` | `DMAnomalyScanner` | situation Landed (ground, sea) or FlyingLow; biome key is the nearest named place of the body within range (`AnomalyKey`: an alias, else a zero-padded trailing number counted from 1); none in range refuses (the module's `customFailMessage`, else "no anomalous signal within range"); the experiment's situation mask is not asked. The subject carries the biome whatever the experiment's `biomeMask` |
| `chord-scan:4,8,14,20,26,40` | `DMAsteroidScanner` | in space low; the craft must hold an asteroid and carry two units of the module at least 2 m apart; the result is `ChordShare(largest distance between two units, rock size class)` |
| `seismic-hammer:<base>` / `seismic-pod:<base>` | `DMSeismicHammer` / `DMSeismicSensor` (base is the module's `baseExperimentValue`) | the result is scaled by `SeismicScore`; the hammer reads the landed craft with a pod module within 15 km (distance and bearing from its own place), the pod the best hammer within 15 km |

Session side: `DemoFreePlaySession.ScienceRules.cs` (`NearestAnomalyFor`, `ChordScanOf`, `SeismicUnitsAround`, `ScienceShareOf`, `SubjectFor`), and four edits at the existing call sites (`ScienceViewFor`, `SituationRefusal` which now takes the vessel, the subject id in the refusal, the preview and `RunExperiment`, which scales the data amount by `ScienceShareOf`). The anomaly list is the named-places catalogue (plan 1415: facilities included, as the mod loops over every placed object).

## 3. Gaps `[H]`

- Anomaly: no distance and direction hint from further out; the install's object names are mapped by the numbering rule (`Monolith00` to `Monolith1`) and two aliases: a name the shipped result keys write differently falls back to the experiment's default text. The positive path (a run within 250 m of a place) is covered by the rule tests, not by a flight on the modded copy.
- Asteroid: the rock has no type or seed here, so the subject has no biome and the result texts use the default; the chord is the distance between the two units on the craft (both assumed on the rock's surface) rather than a ray through the rock; the paired unit must be on the same craft, not on another vessel on the asteroid; "deployed and powered" is not required.
- Seismic: a pod counts whether armed or not; a hammer on an asteroid (score 1 with a pod aboard) is not special-cased; the thump animation timing and the dry-run "Hammer Test" button are not read; the settings file (`DM_SEISMIC_SETTINGS`) is not read, its code defaults (equal to the shipped file) are constants in `ScienceModuleRules`.
- Hidden legacy reactors (`category = none`, 10 parts): not touched, they never appear in the original either.
