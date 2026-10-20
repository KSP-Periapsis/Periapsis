# 36 - Contracts, agencies, part test subjects and reputation

Derived from the bytes of the install's `GameData/Squad/Contracts/Contracts.cfg`, `constructionContractParts.cfg`, `GameData/Squad/Agencies/Agents.cfg`, the `ModuleTestSubject` blocks of `GameData/Squad/Parts`, the strategies file's reputation requirements and `GameData/Squad/Localization/dictionary.cfg`, read through `data/Contracts/ContractsCatalogue.cs` and `TestSubjectData.cs`. Plan 421 (career steps 08 and 09). Confidence labels as in `04-specification-standard.md`: `[C]` a measured fact of the install, `[P]` a reading the data supports, `[H]` a stand-in, `[OBS]` known only from play and awaiting an owner observation. No game code was consulted. Counts have denominators; `Contracts421Tests` (Data and Sim) and `ContractsInstall421Tests` assert them.

## 1. What is where

| Datum | Where | State |
|---|---|---|
| Contract types, base funds, science and reputation, deadlines, offer windows, request tables | `Contracts.cfg` | `[C]` |
| Agencies and their mentalities | `Agents.cfg` | `[C]` |
| Parts the construction contract asks for | `constructionContractParts.cfg` | `[C]` |
| Which parts can be tested, where, within which limits | `ModuleTestSubject` of 66 part files | `[C]`, meaning of the environment limits `[H]` |
| Contract, parameter, completion and failure texts | `dictionary.cfg`, by key | `[C]` (89 keys used, 89 resolve) |
| Reputation range and curve, per-body reward scaling, offer rules, prestige choice, milestones, crew death penalty | nowhere | `[H]` or `[OBS]` (section 6) |
| Rescue craft | nowhere: the prebuilt craft folders hold only construction (11), repair (11) and rover (26) craft | negative result, stands |

## 2. `Contracts.cfg`

One `Contracts` node: **20 global settings**, then **19 type nodes** and no unknown node or non-number (0 problems). Settings: `WeightDefault` 30, `WeightMinimum` 10, `WeightMaximum` 90, `WeightAcceptDelta` 12, `WeightDeclineDelta` -8, `WeightWithdrawReadDelta` -2, `WeightWithdrawSeenDelta` -1, `AverageAvailableContracts` 10, `FacilityProgressionFactor` 0.2, `SolarOrbitHeatTolerance` 800, three flags about what offered orbits and waypoints show, and the orbit names. The file writes some numbers with an `f` suffix (`2f`, `1.5f`); they are read as the number.

Every type except `Progression` has an `Expiration` block (minimum and maximum days in the offer list, the deadline in days), `Funds` (`BaseAdvance`, `BaseReward`, `BaseFailure`), `Science` and `Reputation` blocks; the file's comments call them values "before planet and difficulty modifiers".

| Type | Offer days | Deadline days | Advance / reward / failure (funds) | Science | Reputation reward / failure |
|---|---|---|---|---|---|
| Flag | 1-7 | 2130 | 23000 / 58000 / 0 | 0 | 14 / 7 |
| Test | 1-3 | 426 | 18000 / 45000 / 18000 | 6 | 12 / 9 |
| Satellite | 1-7 | 2130 | 16000 / 41000 / 0 (home x2) | 0 (home x0.5) | 10 / 5 (home x1.25) |
| Science | 1-7 | 2130 | 9000 / 22000 / 0 | 3 | 6 / 3 |
| Recovery | 1-7 | 2130 | 26000 / 66000 / 0 | 0 | 15 / 15 |
| Progression | none | none | reward 80000 | 8 | 16 |
| Grand | 7-28 | 2982 | 10000 / 58000 / 0 | 0 | 16 / 8 |
| ARM, Base, ISRU, Station | 1-7 | 2982 | 46000/120000, 36000/91000, 31000/79000, 32000/83000 (advance/reward) | 16, 0, 0, 0 | 26/13, 21/14, 22/11, 18/9 |
| Sentinel, CometDetection, CometSample | 1-7 | 2130, 2130, 7200 | 12000/18000, 18000/26000, 75000/100000 | 3, 6, 25 | 6/3, 10/5, 25/10 |
| Survey, Tour | 1-7 | 2130 | survey 30000/53000 (default), tour fare 13000 | 0 | 9/9, 20/10 |
| RoverConstruction, VesselRepair, OrbitalConstruction | 1-7 | 852 | 32000/100000, 22000/40000/30000, 23000/42000/25000 | 0 | 2/1 |

Requests: **37 rows**: 13 `PART_REQUEST` (Base 3, Satellite 7, Station 3), 11 `RESOURCE_REQUEST` (Base 5, ISRU 1, Station 5), 8 `CREW_REQUEST` (Base 4, Station 4), 5 `SURVEY_DEFINITION` (Survey; each lists `PARAM` children naming the experiments). A request names the parts, module or resource that trigger it and, per prestige (`Trivial`, `Significant`, `Exceptional`), a `Weight` and funds, science and reputation multipliers; a satellite's request also has a `MinimumScience`. Type-level prestige tables exist for six types (Sentinel, CometDetection, CometSample, RoverConstruction, VesselRepair, OrbitalConstruction); the comet detection's three rows (funds 1, 2, 3; science 1, 1.5, 2; reputation 1, 1.5, 2) are the only prestige scaling in the file. The satellite type states deviation percentages by prestige (7, 5, 3), a minimum altitude window (750 m) and altitude and inclination difficulty ratios (0.2, 0.4, 0.8).

`Progression` has no expiry and no advance: a milestone block with a base reward in each currency, a few scalars (`PassiveBaseRatio` 0.2, `PassiveBodyRatio` 0.3, `OutlierMilestoneMultiplier` 1.5, three record limits and `RecordSplit`). Only the three base rewards are used here; the ratios' meaning is not stated (section 6).

`constructionContractParts.cfg`: **17 parts**, all for `OrbitalConstruction`.

## 3. `Agents.cfg`

**27 agencies**, each with a name, title and description keys, logo paths and **72 mentality lines** (name, optional weight): Commercial 18, Conglomerate 7, Pioneer 6, Economic 6, Scientific 5, Perfectionist 5, Moral 5, Hasty 5, EasyGoing 5, Stern 2, Industrial 2, Ecomental 2, one with a species-name prefix 2, Record 1, one that opts out of random contracts 1. The header comment gives each mentality's direction in a line (commercial: bigger financial stakes; hasty: shorter deadlines and expiry, more reputation; stern: bigger reputation stakes; easy-going: smaller; scientific: more science contracts; record: records) and marks several "not implemented". The weights found are 0.1 to 1.0 (Stern 0.8 and 1.0, EasyGoing 0.2 to 0.5). The size of an effect is not given `[H]`.

## 4. `ModuleTestSubject`

### 4.1 Shape

**66 of the 358 catalogue parts** carry the module (66 files; a further nine files only mention it in a comment). It has `useStaging` (54 of 66 true), `useEvent` (43 true), a `situationMask` (default all) and **1,206 `CONSTRAINT` nodes**, each with a `type` and a `value`, and optionally `test` (`LT` 518, `GT` 477), `prestige` (Trivial 338, Significant 338, Exceptional 332, none 198), `body` (`_NotSun` 84, `_NotHome` 23, `_Home` 7) and a `situationMask` of its own (366).

### 4.2 The situation mask `[C]`

Seven bits: Landed 1, Splashed 2, PreLaunch 4, Flying 8, SubOrbital 16, Orbiting 32, Escaping 64 (all 127). Evidence: the launch clamp's mask is 4 (it only works on the pad); the five parachutes' is 8; the ion engine's 112 (space only); the air-breathing jets' 15 and the turbofan's 31 (air and the ground, then sub-orbital too); the solid boosters' 60 (not landed or splashed); the nuclear engine's 121; 43 parts take all 127. The file's own comment on a `SITUATION` constraint (value 11) reads "excludes prelaunch", and 11 = 1 + 2 + 8 has no 4. A `SITUATION` constraint with a `body` filter ands its value into the mask for matching bodies (the comments: "prelaunch only at home", "disable all but home").

### 4.3 Constraint types (1,206)

`ALTITUDEENV` 348, `SPEEDENV` 246, `SPEED` 230, `REPEATABILITY` 173, `ALTITUDE` 136, `DENSITY` 35, `SITUATION` 20, `ATMOSPHERE` 13, `OXYGEN` 5. No other type occurs (0 of 1,206).

### 4.4 Meaning `[H]`

The numeric types are bounds (`LT`, `GT`) on altitude, speed or air density; `ATMOSPHERE` and `OXYGEN` are required properties of the body. Rules used: a test is set only for a (body, situation) the mask and the body filters allow, whose atmosphere and oxygen requirements the body meets and whose bounds for the contract's prestige do not contradict each other; at test time every bound that applies must hold while the part is activated (by staging, the one activation the session sees). Altitude is above sea level, speed is relative to the surface in or near air and orbital in space, density is the local air density; the plain and the `ENV` variants are read alike. Whether `ENV` means something else, and whether a test counts only at the instant of activation, are `[OBS]`. Oxygen is taken to exist only in the home body's air `[H]`.

### 4.5 Repeatability `[P]`

Each part states one `REPEATABILITY` per prestige: trivial `ALWAYS` (58 constraints), significant `BODYANDSITUATION` (57), exceptional `ONCEPERPART` (58). Read as: always may be offered again, but only after `SubjectsToRepeat` (6, the Test type's scalar) other tests, to slow repeats; the second is done for good for that body and situation; the third once any test of the part is done. Completed tests are stored as `part|body|situation`.

### 4.6 Feasibility

For each of the 66 subjects there is at least one prestige, body (home or a body without air) and situation that can be planned: 66 of 66, giving 1,959 plans (`ContractsInstall421Tests`).

## 5. Progression milestones `[H]`

The data names the three base rewards and nothing else. First-time milestones used: launch (any vessel in flight at home), leaving the atmosphere (sub-orbital or higher at home), orbit of a body, entering the sphere of influence of another body, landing on another body (the pad is not a landing), splashing down, planting a flag, and science from a body. Reward: the base times a share: `PassiveBaseRatio` (0.2) for the home body `[H]`, the body's reward factor elsewhere. Texts: the dictionary's progression titles, parameter lines, briefings and completion texts (section 7).

## 6. What the data does not hold, and the stand-ins

| Value | Stand-in | Label |
|---|---|---|
| Reputation floor | -1000: one strategy requires exactly that | `[P]` |
| Reputation ceiling | 1000, symmetric (the highest strategy requirement is 950) | `[H]` |
| Crew death penalty | the Recovery type's reputation failure value (15) per person lost | `[H]` |
| Per-body reward scaling | the body's science `Recovery` multiplier (`docs/33`) | `[H]` |
| Prestige scaling | the comet detection's rows (1, 1.5 or 2 up to 3 for funds) | `[H]` |
| Prestige gating | significant after an orbit of the home body, exceptional once another body is reached; weights 3, 2, 1 shifted by reputation | `[H]` |
| Offers | up to `AverageAvailableContracts` (10) and at most 3 of a type, at least 2 whatever the target, topped up at most once a day | `[C]` and `[H]` |
| Weights | the data's default, accept, decline and withdraw deltas and bounds | `[C]` |
| Cancel penalty | the failure penalties in full | `[H]` |
| Decline penalty | none by default (the difficulty's multiplier exists, its base does not) | `[H]` |
| Mentality effect size | 0.25 times the weight | `[H]` |
| Which parts test contracts offer | parts the player has not researched, handed out while the contract is active | `[H]` |
| Satellite orbit | altitude between 0.1 body radii above the air and the smaller of 3 radii and a fifth of the sphere of influence; apoapsis up to the difficulty ratio above periapsis; inclination 0, 90 or up to 90 times the ratio; the tolerance is the deviation percent (angles: percent of 180 degrees), at least the minimum window | `[H]` |
| Rescue | a person alone in a circular orbit 0.15 body radii above the air; no pod | `[H]` |
| New-vessel rule | a vessel or activated part that existed when the contract was accepted does not count until it is gone | `[H]` |

The full table with sources is `ContractTuning.Rows` and `ReputationTuning.Rows`.

## 7. Texts

89 dictionary keys are used (`ContractTextKeys`); all resolve in the install's dictionary. Placeholders are `<<n>>`; a number tag, a possessive and the pronoun tags are read as the argument or as "them", "they", "their". The situation phrases of a part test (at the launch site, in flight over, landed at, orbiting, splashed down at, on a sub-orbital trajectory, on an escape trajectory) are separate keys with the body as argument.

## 8. Owner observations needed

1. Reputation range and the start value; the loss shown for a crew death; one reward at two reputation levels.
2. What a milestone pays at home and at another body (the first orbit, the first landing).
3. How many offers Mission Control shows at its first level and how the list refills.
4. Whether part-test contracts hand out unresearched parts, and when a test counts (at activation, or while activated).
5. How prestige is chosen, and what each prestige pays.
6. The cancel and decline penalties.
7. Whether a revert restores contract progress and reputation.
8. How a rescue is set up (what the stranded vessel is, where).
