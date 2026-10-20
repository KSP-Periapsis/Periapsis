# Science data: experiment definitions, per-body blocks, situations and subjects

**Status:** draft 1 (2026-10-20, plan 404, career step 04).
**Derived from:** `GameData/Squad/Resources/ScienceDefs.cfg` (18 `EXPERIMENT_DEFINITION` blocks), the `CelestialBody` objects of `KSP_x64_Data/sharedassets9.assets` (17 bodies; container and object walk as `14` section 7 and `15`), the `ModuleScienceExperiment` blocks of `GameData/Squad/Parts` (28 part files) and `GameData/Squad/Localization/dictionary.cfg` for the titles.
**Deliberately not consulted:** the game's code. The six situation names and the file's own header comment (the six bits) come from `ScienceDefs.cfg` itself and the step doc; no assembly was read. (To check that the per-body block could carry the names the step doc uses, a byte search of the managed assembly for six field-name strings was run once and returned only which files contain them; it was not used to locate or label anything, and nothing was read from it.) The per-body block was found by blind byte-pattern analysis of the shipped bytes (`05`'s method).
**Expansions:** out of scope. `SquadExpansion/Serenity/Resources/ScienceDefs.cfg` holds 38 more definitions (deployed-experiment and surface-feature kinds); they are not read.

Confidence labels as in `04-specification-standard.md`.

## 1. What is where

| Datum | Where | State |
|---|---|---|
| Experiment id, title key, base value, cap, data scale, situation mask, biome mask, atmosphere flags, result texts | `ScienceDefs.cfg` | `[C]` |
| Per-body science multipliers (seven) and the flying and space altitude thresholds | the body's `CelestialBody` object in `sharedassets9.assets`, in no cfg | position `[C]`, meaning `[P]` (section 3) |
| Which parts run which experiment, transmit scalar, collectability, crew requirement | `MODULE { name = ModuleScienceExperiment }` of part cfgs | `[C]` |
| Per-biome multipliers | nowhere (`14` section 7.22.5: the slot is 0 on 145 of 145 attributes) | negative result, stands |

## 2. `ScienceDefs.cfg`

A header comment lists the situation bits: `SrfLanded` 1, `SrfSplashed` 2, `FlyingLow` 4, `FlyingHigh` 8, `InSpaceLow` 16, `InSpaceHigh` 32 `[C]`. Then 18 `EXPERIMENT_DEFINITION` nodes, each with the keys below, plus (all 18) one `RESULTS` child.

### 2.1 Keys

| Key | Present | Value |
|---|---|---|
| `id`, `title`, `baseValue`, `scienceCap`, `dataScale`, `situationMask`, `biomeMask`, `requireAtmosphere` | 18 of 18 | `title` is a `#autoLOC_` key (a `//` comment after it carries the English text; the parser drops the comment, the dictionary resolves the key: 18 of 18) |
| `requireNoAtmosphere` | 6 of 18 (the four comet samples, the magnetometer and the EVA experiment) | `False` on every one |
| `requiredExperimentLevel` | 1 of 18 (`surfaceSample`, 0.5) | read, not used yet |
| `RESULTS` | 18 of 18 | `default` and `<Body><SituationToken><BiomeKey>` keys, each a `#autoLOC_` text key; a key repeats for alternative texts (1 to 77 pairs per definition) |

No other key occurs: **18 of 18 definitions read with zero unread keys** (`ExperimentCatalogue`, `Install_every_experiment_parses_with_no_unread_keys`).

### 2.2 Census

| Bit | Runs in | Biome-bound in |
|---|---|---|
| 1 landed | 16 of 18 | 15 of 18 |
| 2 splashed | 14 of 18 | 13 of 18 |
| 4 flying low | 13 of 18 | 9 of 18 |
| 8 flying high | 13 of 18 | 1 of 18 |
| 16 in space low | 14 of 18 | 2 of 18 |
| 32 in space high | 15 of 18 | 1 of 18 |

15 of 18 have a non-empty `biomeMask`; every biome-bound situation is one the experiment can run in (18 of 18). `requireAtmosphere` is true on 1 of 18 (the atmosphere analysis). The biome mask is not "all or none per experiment": the EVA report is biome-bound in landed, splashed, flying low and in space low (23), the gravity scan in landed, splashed, in space low and in space high (51) and the atmosphere analysis in landed, flying low and flying high (13) `[C]`, so the bit tested must be the situation's own.

### 2.3 Result keys

`<Body><SituationToken><BiomeKey>` as `14` section 7.22.5 decoded (35 of 42 suffixes equal an attribute name with spaces removed). The pad's key is `Launchpad` in the results but the facility roster's name is `LaunchPad`: a lookup against result keys must ignore case `[H]` (`14` 7.22.5).

### 2.4 `dataScale`

Units of data per result (1 to 10). It is the transmission cost in the original; no use yet (step 05).

## 3. The per-body block **[position C; meaning P]**

Each of the 17 `CelestialBody` objects holds, at a body-specific place (the curve arrays of the larger objects shift it), this run, all `float32`:

```
7 x float32   multipliers, each in (0, 100]
1 x float32   threshold A (1,000 .. 1e7)
1 x float32   threshold B (1,000 .. 1e10)
1 x int32     0
```

**Locator rule (`BodyScienceReader`):** a 4-byte-aligned offset where seven consecutive `float32` lie in (0, 100], the next is in [1000, 1e7], the next in [1000, 1e10], and the `int32` after is 0. **The rule matches exactly once in each of the 17 objects** (17 of 17; zero bodies with none or with two). Values are read as the shortest decimal of each `float32` (0.3 not 0.30000001).

### 3.1 The values

| Body | Slot 1 | 2 | 3 | 4 | 5 | 6 | 7 | A | B |
|---|---|---|---|---|---|---|---|---|---|
| Kerbin | 0.3 | 0.4 | 0.7 | 0.9 | 1 | 1.5 | 1 | 18,000 | 250,000 |
| Mun | 4 | 1 | 1 | 1 | 3 | 2 | 2 | 18,000 | 60,000 |
| Minmus | 5 | 1 | 1 | 1 | 4 | 2.5 | 2.5 | 18,000 | 30,000 |
| Gilly | 9 | 1 | 1 | 1 | 8 | 6 | 6 | 18,000 | 6,000 |
| Moho | 10 | 1 | 1 | 1 | 8 | 7 | 7 | 18,000 | 80,000 |
| Eve | 8 | 8 | 6 | 6 | 7 | 5 | 5 | 22,000 | 400,000 |
| Duna | 8 | 1 | 5 | 5 | 7 | 5 | 5 | 12,000 | 140,000 |
| Ike | 8 | 1 | 1 | 1 | 7 | 5 | 5 | 18,000 | 50,000 |
| Dres | 8 | 1 | 1 | 1 | 7 | 6 | 6 | 18,000 | 25,000 |
| Jool | 30 | 1 | 12 | 9 | 7 | 6 | 6 | 120,000 | 4,000,000 |
| Laythe | 14 | 12 | 11 | 10 | 9 | 8 | 8 | 10,000 | 200,000 |
| Vall | 12 | 1 | 1 | 1 | 9 | 8 | 8 | 18,000 | 90,000 |
| Tylo | 12 | 1 | 1 | 1 | 10 | 8 | 8 | 18,000 | 250,000 |
| Bop | 12 | 1 | 1 | 1 | 9 | 8 | 8 | 18,000 | 25,000 |
| Pol | 12 | 1 | 1 | 1 | 9 | 8 | 8 | 18,000 | 22,000 |
| Eeloo | 15 | 1 | 1 | 1 | 12 | 10 | 10 | 18,000 | 60,000 |
| Sun | 1 | 1 | 1 | 1 | 11 | 2 | 4 | 18,000 | 1e9 |

(Body names are the data literals of `06` section 3.) Census: threshold A is 18,000 on **13 of 17** bodies (the other four, the atmosphere-bearing ones other than the home body, 10,000 to 120,000); slot 7 equals slot 6 on **15 of 17** (the home body and the star differ).

### 3.2 Why the thresholds are thresholds, and what the slots are `[P]`

- **An independent oracle for threshold A and B.** `16` decodes the atmosphere depth of the five atmosphere-bearing bodies separately. In **5 of 5**, A lies below the atmosphere depth and B above it (A/B/depth in metres: 18,000 / 250,000 / 70,000; 22,000 / 400,000 / 90,000; 12,000 / 140,000 / 50,000; 10,000 / 200,000 / 50,000; 120,000 / 4,000,000 / 200,000). A is therefore the flying low / flying high boundary and B the in space low / in space high boundary, by position and size; nothing in the bytes names them. `[P]`. Over the 11 airless moons A is 18,000 and means nothing (no atmosphere to fly in): `[P]` that flying does not exist there.
- **The seven slots.** Order follows the step doc's list (landed, splashed, flying low, flying high, in space low, in space high, recovery). The shape supports it: on the 11 airless bodies, slots 2, 3, 4 are 1 (no splashing or flying there), slot 1 falls to slot 5 to slot 6 as the altitude band rises (Mun 4, 3, 2), and on the atmosphere-bearing bodies slots 3 and 4 carry the atmosphere (Eve 6, 6; Laythe 11, 10). Slots 6 and 7 are equal on 15 of 17 bodies, so **which of the two is "in space high" and which is "recovery" is not distinguished by the data** (the home body's 1.5 and 1 and the star's 2 and 4 are the only unequal pairs). `[P]` for slots 1 to 5, `[H]` for the 6 / 7 order. **Owner observation:** the experiment results panel in the original shows the multiplier of the body and situation (or compare a first-time return from a low and a high flight at the home body); either confirms the slot order and the 6 / 7 order.
- **No table was typed from memory:** every number above was read out of the shipped bytes.

## 4. `ModuleScienceExperiment`

36 modules over 28 of the 358 part files of `Squad/Parts` (24 parts with one, the four EVA suits with three each). Keys read (`ScienceExperimentModules`): `experimentID`, `xmitDataScalar`, `dataIsCollectable`, `usageReqMaskInternal`, `usageReqMaskExternal`, `collectActionName`, `resettable`, `resettableOnEVA`, `rerunnable`, `resourceToReset`, `resourceResetCost` and the module's own `situationMask`. All 36 `experimentID`s resolve in the 18 definitions. 13 of 18 experiments have a carrying part; the five without are the asteroid sample and the four comet samples (nothing in the game runs them yet). The crew report is carried by 15 parts; the EVA report, the EVA experiment and the surface sample by the four EVA suits (4 parts each). No `ScienceExperimentModule` carries its own `situationMask` (0 of 36; the three such keys in each suit file sit on other modules).

A text search of the whole install counts 66 module blocks in 48 files (the expansions and the deprecated trees included); `22` section 4 counts 40 parts and 64 instances over a wider tree set. This census is of the base game's `Squad/Parts` only and does not reproduce those totals.

## 5. Situations `[P]`

From a vessel's state at a body, the situation is:

1. **Landed or splashed.** On the ground (or a building): landed. Resting in the sea (the water model of plan 333 says floating): splashed. A vessel in the water is never "landed".
2. **Flying.** Off the ground, over a body with an atmosphere (an atmosphere top above zero), below the atmosphere top: flying low under threshold A, flying high from A to the top.
3. **In space.** At or above the atmosphere top, or over a body with none: in space low under threshold B, in space high from B.
4. **Hysteresis `[H]`.** A vessel inside 1 % of a boundary keeps its previous situation (`ScienceTuning.HysteresisFraction`), applied to A, to the atmosphere top and to B; a craft bobbing 60 m at 18,000 m does not flip (test). The data states no such rule; the step doc asks for one.

All altitudes are above the body's sea-level datum (the same figure the HUD calls sea level).

## 6. Subjects

`ScienceSubject` = (experiment id, body name, situation, biome key). Id string: `experiment@` + body name + situation token (`SrfLanded`, `SrfSplashed`, `FlyingLow`, `FlyingHigh`, `InSpaceLow`, `InSpaceHigh`) + biome key, e.g. `crewReport@KerbinSrfLandedLaunchPad`. The biome key is the biome name with spaces removed (`14` 7.22.5) and is part of the subject only when the experiment's `biomeMask` has the situation's bit **and** the position has a biome (a body without a map gives none). A facility the vessel touches (`FacilityBiomes`, plan 213) outranks the map biome. An experiment can run in a situation when its `situationMask` has the bit and its atmosphere flags allow the body (`ScienceSubjects.Availability`).

## 7. Open items

| Item | State | Observation that closes it |
|---|---|---|
| Slot order and the 6 / 7 labels (section 3.2) | `[P]` / `[H]` | A first-return panel at the home body in a low and a high flight and on a moon's surface |
| Hysteresis (section 5) | `[H]` | Watch the experiment title at a boundary while hovering |
| Splashed uses the water model's "floating" | `[P]` | A craft resting on the sea floor of a shallow sea |
| Whether result keys match case-insensitively (`Launchpad`) | `[H]` | The pad's result text in the original |

## 8. Tooling and tests

No new analysis tool was needed beyond a throwaway probe: the per-body block was found by listing `float32` columns of the six same-size objects (`diffcustom` method, `15` section 10) and then by the locator rule. Tests: `tests/Periapsis.Data.Tests/Science404Tests.cs` (experiments 18 of 18, bodies 17 of 17, modules 36 over 28) and `tests/Periapsis.Sim.Tests/Science404Tests.cs` (classifier, hysteresis, subjects, live readout at the pad, in low and high orbit, flying, and on the large moon's surface).
