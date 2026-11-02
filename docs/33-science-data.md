# Science data: experiment definitions, per-body blocks, situations and subjects

**Status:** draft 3 (2026-11-02; section 11.2 added; draft 2 was 2026-10-20): sections 1 to 8 plan 404 (career step 04), sections 9 to 13 plan 405 (career step 05).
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

## 9. The part-side modules of data (plan 405)

Counts are over the base game's `GameData/Squad/Parts` (358 part files), `tests/Periapsis.Data.Tests/Science405Tests.cs`.

### 9.1 `ModuleScienceExperiment`, the keys plan 404 did not use

36 modules. `experimentActionName`, `resetActionName`, `reviewActionName` (localization keys: the run, reset and review buttons), `useStaging` (**false on 36 of 36**, so nothing sits in a stage), `useActionGroups`, `hideUIwhenUnavailable`, `interactionRange` (1.5 on most that state it, a few 1.2 to 5). `rerunnable` is stated true on 34 of 36 (the goo and the materials bay do not state it: not rerunnable), `resettable = False` on 1 (the infrared telescope).

The install's own craft files (`Contracts/PrebuiltCraft`) name the part actions of the modules: `DeployAction` and `ResetAction` on the experiment, `CollectAllAction` on the container; their saved per-module state is `Deployed`, `Inoperable`, `cooldownToGo`, `stagingEnabled`. These ids are the keys the action-group catalogue uses (`sim/Craft/ActionCatalogue`), byte for byte.

### 9.2 The usage masks `[H]`

`usageReqMaskInternal` and `usageReqMaskExternal` are stated on 24 of 36 modules, in two shapes: **5 and -1 on 15** (the pods' and cockpits' crew report) and **1 and 8 on 9** (the probe-class experiments: thermometer, barometer, goo, materials bay, gravimeter, seismometer, magnetometer, telescope, atmosphere analysis). The person's own modules (surface sample, EVA report, EVA science) state none. The install never says what a bit means. The reading used (`ScienceUsage`, one place, `ScienceTuning.Sources`): internal bit 1 = the vessel's controller may run it, internal bit 4 = it needs a crew member aboard, external bit 8 = a person outside within `interactionRange` may run it; -1 has every bit; a module with no masks is unrestricted. It reproduces what the stock craft are known to offer (a crew report needs a crew; a probe experiment does not) and nothing more; an owner observation of the masks' effect closes it.

### 9.3 `ModuleScienceContainer`

25 modules on 25 parts (the pods, cockpits and cabins, the probe cores, the science box, the lab, the person). Keys: `reviewActionName`, `storeActionName`, `collectActionName`, `evaOnlyStorage` (**true on 21 of 25**: only a person outside can put data in), `storageRange` (1.3 to 4 m), `allowRepeatedSubjects` (5 of 25: the person, the lab, the science box ...), `canBeTransferredToInVessel` and `canTransferInVessel` (5 of 25 carry one or both). None states a capacity: a container holds any number of results, the lab's `dataStorage` limits the lab's. The behaviour built: a person outside within `storageRange` of the part's surface stores what they carry, or takes what it holds; a container without `allowRepeatedSubjects` refuses a second result of one subject; data moves between two containers of a vessel only when the sender states `canTransferInVessel` and the receiver `canBeTransferredToInVessel`. How the range is measured is `[H]` (surface to surface, the boarding rule's sphere).

### 9.4 Reset and rerun `[H]`

A rerunnable experiment is ready again as soon as its result has left it (transmitted, taken, discarded). One that is not rerunnable stays used until it is reset; the goo and the materials bay are reset by a person outside (`[H]`: no key says so, the stock goo canister is reset on EVA). The person's own modules reset on themselves. A result that is kept stays in the module.

### 9.5 Which part holds the person's modules

`Squad/Parts/Prebuilt/kerbalEVA.cfg` carries the surface sample, the EVA report, the EVA science and the container. `SquadExpansion/Serenity/Parts/Prebuilt/kerbalEVA.cfg` is a fragment with the same part name and one module (a rock-sample experiment of the expansion). The part catalogue keeps the first definition of a name, and it ordered the files by their paths as written: on Windows `Squad` plus a backslash sorts after `SquadExpansion` (a backslash is above a capital letter), on Linux before it, so the person had one module on Windows and four on Linux. Plan 405 orders by path with `/` for every separator, so the base tree wins on every platform.

## 10. `ModuleDataTransmitter`

36 modules on 36 parts: `antennaType` (25 `INTERNAL`, 6 `RELAY`, 5 `DIRECT`), `packetInterval` (0.35 to 1 s), `packetSize` (1 or 2 Mits), `packetResourceCost` (6 to 24 charge per packet), `requiredResource` (the charge, 36 of 36), `antennaPower`, `optimumRange`, `packetFloor`, `packetCeiling` (the last three are the comm network's). A transmission of `m` Mits through one antenna is `ceil(m / packetSize)` packets, one every `packetInterval` seconds, each costing `packetResourceCost` charge from the vessel's pool (`ScienceTransmission`); the data leaves its holder when the last packet is sent, and a packet the pool cannot pay for waits `[P]`. The best antenna of the vessel (the most Mits per second, then the least charge per Mit; a deployable antenna must be extended) is used. Until the comm network exists a link is always there (`IScienceLink`). The value of a transmitted result is the situation value times the experiment's `xmitDataScalar` `[P]` (section 12).

**"Transmit all" (plan 773, our own addition).** The install's antenna has only "Toggle Transmit Incomplete" (`#autoLOC_6001860`); the "Transmit All" text (`#autoLOC_236417`) belongs to the inoperable-experiment warning, so no original action sends everything. A part with an antenna module offers "Transmit all": every result aboard (experiment holders then containers, part by part) is queued through that antenna, one at a time, by the rules above (charge per packet, a shortfall cancels the current result and the rest of the queue stays aboard). A result with `xmitDataScalar` 0 and no lab boost (the samples) is skipped with a message `[H]`. `ScienceTransmitAllTests`.

## 11. `ModuleScienceLab` and `ModuleScienceConverter`

One part (the large crewed lab). Lab: `containerModuleIndex = 0`, `dataStorage = 750`, `crewsRequired = 1`, `canResetConnectedModules`, `canResetNearbyModules`, `interactionRange = 5`, `SurfaceBonus = 0.1`, `ContextBonus = 0.25`, `homeworldMultiplier = 0.1`, `RESOURCE_PROCESS` charge 10. Converter: `dataProcessingMultiplier = 0.5`, `scientistBonus = 0.25` (a comment in the file: per scientist star, 0.25x to 2.5x), `researchTime = 7` ("larger = slower, exponential"), `scienceMultiplier = 5` ("how much science does data turn into"), `scienceCap = 500`, `powerRequirement = 5` charge per second.

The built model is `[P]` and small (`ScienceLabRules`): a lab with its crew aboard and charge works through the data its container holds at `dataProcessingMultiplier x (scientistBonus x total stars) / researchTime` Mits per second (plan 686, owner decision 2026-10-27, `[P]`: the stars are the experience levels of the scientists aboard summed; a level-0 scientist adds nothing, so a lab with only level-0 scientists researches at 0 and the window says it needs a starred scientist; the reason is that the file's comment range 0.25x to 2.5x fits 2 seats x 5 stars x 0.25, see 11.1; the rest of the rate formula is unchanged until `Q-33-lab` readings), paying `powerRequirement` per second; a datum finished is worth `scienceMultiplier` science per Mit, stored up to `scienceCap`, and is transmitted at its full value afterwards; the lab stops at the cap, without charge or crew. The surface, context and homeworld bonuses, the nearby-reset keys and the `RESOURCE_PROCESS` draw are read and not used. Owner observation needed: the lab's rate and what a processed result is worth.

**Correction, plan 791 (2026-10-31, `[P]`, secondary source: the community wiki page https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2, read by the owner).** The rate formula above (`dataProcessingMultiplier x ...`, stars) is replaced: it did not match the page, which says the lab takes a share of the data it holds each day, per scientist level (0.108 %, 0.135 %, 0.162 %, 0.189 %, 0.216 %, 0.243 % for levels 0 to 5, two scientists add; level 0 counts, contradicting plan 686), 5 science per data unit used. Data entering the lab is `value x (1 + 0.1 if landed or splashed) x (1 + 0.25 if taken in the SOI the lab is in) x (0.1 if landed or splashed at the home body)`, rounded up (100 science at the Moon's surface gives 138, in its orbit 125). Limits: 750 data, 500 science (research waits until sent), one result per subject per lab. Research draws a flat 5 EC/s and nothing while the vessel is unloaded; the `RESOURCE_PROCESS` 10 does not apply (plan 788's 15 EC/s was `[H]` and wrong). The lab sends whole science points only. "Level Up Crew" counts the flight's experience with a link home and a scientist aboard. `ScienceLabRules` holds the numbers, each tagged with the URL; the day is taken as six hours `[H]` (the page does not say).

### 11.1 Census, units and what the data does not say (2026-10-27)

**Derived from:** every `.cfg` (755), `.craft` (220) and `.sfs` (75) under the reference install, `Localization/dictionary.cfg` and `Experience/Traits.cfg`. No code consulted.

**Census `[C]`.** `ModuleScienceLab` and `ModuleScienceConverter` appear in **1 of 755** config files (the large crewed lab, `CrewCapacity = 2`, preceded by a `ModuleScienceContainer` — the `containerModuleIndex = 0` target — with `evaOnlyStorage`, `storageRange = 2`, `allowRepeatedSubjects = True`). The keys and values are exactly those of section 11; no other part, expansion or mod config names either module. One more mention: `Contracts.cfg` `PART_REQUEST` (part `Large_Crewed_Lab`, module `ModuleScienceLab`, `MinimumScience = 15`), a station/outpost contract condition, not lab behaviour. **0 of 220** craft files carry the lab.

**Saved state: none in the install `[C]`.** 10 of 75 saves mention the lab, all 14 mentions inside a contract `PartRequestParameter` (`partNames`, `moduleNames`); **0 of 75** hold a vessel with a lab part, so the original's saved lab keys, stored data and processed science cannot be censused, and no pair of saves gives a rate from a delta.

**What the localised text ties to keys.** No key carries its own `#autoLOC` for meaning; the strings below are tied by wording and by their position in the dictionary among lab messages (`#autoLOC_6001028`–`6001038`, "Not Enough Crew", "The lab is full of data", "already has this data"), so each tie is `[P]` unless stated.

| Key | Text | Reading |
|---|---|---|
| `crewsRequired` | `#autoLOC_239317` "Crews Required: <<1>>"; `6001028` "Not Enough Crew (<<1>>/<<2>>)" | crew aboard the lab part, a count `[P]` |
| `dataStorage` | `239318` "Data Storage: <<1>>"; `239144` "not enough data storage to research <<2>>"; `239163` "Lab Analysis on <<1>> Complete (<<2>> data stored)"; `6001035/6` "full of data" | capacity in data units; data elsewhere is shown as "Data Size: <<1>> Mits" (`419739`), so Mits `[P]` |
| (one subject per lab) | `239150` "experiment <<2>> has already been researched in this lab"; `6001037/8` | a subject is accepted once per lab `[P]` |
| `scienceMultiplier` | `6001023` "<<1>> Data = <<2>> Science"; file comment "How much science does data turn into?" | data-to-science ratio shown per lab `[P]` |
| converter rate | `6001025` "<<1>> sci/day"; `6001024` "<<1>>\nTime w/<<2>> Data:\n<<3>>" | **the UI states the rate in science per day** `[P]`; which day (home-world or 24 h) is not in the data |
| `scienceCap` | `237928` "Science Full"; comment "How much science can we store before having to transmit?" | processed science is stored in the lab up to the cap, then must be sent `[P]` |
| `powerRequirement`, `RESOURCE_PROCESS` | `237911` "No Power"; comment "EC/Sec to research" | charge per second while researching (5); the lab's own 10 is a second, separate draw whose trigger is unstated `[H]`; plan 788 pays both while researching (15 per second) |
| crew | `237902` "Research stopped, no scientists present!"; Traits.cfg gives Scientist the `ScienceSkill` and `ScienceResetSkill` effects | research needs a scientist; resetting experiments in range is a scientist skill `[P]` |
| transmit | `238985` "Received science lab research data from <<1>>"; `239337` "not enough useful findings"; `239331` "lab is already transmitting" | results go home by transmission; a minimum amount gates it, value not in data `[H]` |
| `SurfaceBonus`, `ContextBonus`, `homeworldMultiplier`, `researchTime`, `dataProcessingMultiplier`, `interactionRange`, `canReset*` | **no string found** | meanings only from key names and comments |

**Scientist bonus: the shipped comment contradicts section 11's model `[P]`.** The comment reads "Bonus per scientist star - need at least one! So 0.25x - 2.5x". With 0.25 per star, stars 0–5 and at most 2 crew in the part, 0.25x is one scientist at one star and 2.5x is two scientists at five stars (2 × 5 × 0.25). So the factor is **`scientistBonus × Σ stars over scientists aboard`**, not `1 + scientistBonus × scientists`; a zero-star scientist contributes nothing ("need at least one"). The arithmetic fit is the evidence; the reading of "star" as experience level is `[P]` (`35-crew-experience.md`).

**`researchTime` `[H]`.** "Larger = slower. Exponential!" means the rate falls exponentially with the key (e.g. a factor `b^-researchTime`); the base is not in the data. The linear `/ researchTime` of section 11 is contradicted by that comment.

**Bonuses `[H]`.** `SurfaceBonus = 0.1` (presumably while landed), `ContextBonus = 0.25` (by name: data from the body the lab is at), `homeworldMultiplier = 0.1` (by name: a reduction at the home world). The data says neither what each multiplies nor whether they add or multiply. No text, no comment.

**Not in the data, stated plainly:** the rate formula and its time base; whether the rate depends on data still unprocessed (the "Time w/ <<2>> Data" string suggests the time depends on the amount held `[H]`); how bonuses combine; what triggers the 10/s draw; what data enters the lab worth (full Mits or reduced by earlier returns); the saved form. All go to `Q-33-lab` (`observations/QUEUE.md`).

### 11.2 Shipped lab values, saved state and the conflicting models (2026-11-02)

**Shipped values `[C]`.** Read from `GameData/Squad/Parts/Science/LargeCrewedLab/largeCrewedLab.cfg`, the only config with either module (§11.1). Checked against the file on this date.

| Node and key | Value | Shipped comment |
|---|---|---|
| `ModuleScienceLab` `dataStorage` | 750 | none |
| `crewsRequired` | 1 | none |
| `SurfaceBonus` / `ContextBonus` / `homeworldMultiplier` | 0.1 / 0.25 / 0.1 | none |
| `RESOURCE_PROCESS` `ElectricCharge` `amount` | 10 | none |
| `ModuleScienceConverter` `dataProcessingMultiplier` | 0.5 | "Multiplier to data processing rate and therefore science rate" |
| `scientistBonus` | 0.25 | "Bonus per scientist star - need at least one! So 0.25x - 2.5x" |
| `researchTime` | 7 | "Larger = slower.  Exponential!" |
| `scienceMultiplier` | 5 | "How much science does data turn into?" |
| `scienceCap` | 500 | "How much science can we store before having to transmit?" |
| `powerRequirement` | 5 | "EC/Sec to research" |

The UI string `#autoLOC_6001025` is "<<1>> sci/day" `[C]` (text only; which day is `[H]`, §11.1).

**Saved state `[C]`, a negative result.** 0 of 75 saves hold a vessel part named `Large_Crewed_Lab` (no `name = Large_Crewed_Lab` line anywhere). 10 of 75 name it only in the `partNames` of contract `PartRequestParameter` nodes (14 mentions). 0 of 220 craft carry it. The original's saved lab keys, stored data and processed science cannot be censused from the install, and no pair of saves gives a rate.

**Three models, not one.** This document carries three incompatible descriptions of the lab's rate. None is chosen here.

1. **The body of §11 (plan 686, owner decision 2026-10-27):** `dataProcessingMultiplier` x (`scientistBonus` x sum of scientist stars) / `researchTime` Mits a second, with `researchTime` used linearly. A level-0 scientist contributes nothing. §11.1 notes that the shipped comment ("Exponential!") contradicts the linear `researchTime`.
2. **Plan 788:** 15 EC a second while researching (`powerRequirement` 5 plus `RESOURCE_PROCESS` 10). Marked wrong by plan 791.
3. **Plan 791 (2026-10-31, `[P]`, wiki source):** a daily share of the data held, 0.108 % + 0.027 % x (summed scientist level) per day (levels 0 to 5 give 0.108 to 0.243 %; scientists add), level 0 counts, 5 science per data unit, a flat 5 EC a second with `RESOURCE_PROCESS` 10 not applied. The day is taken as six hours `[H]`.

Models 1 and 3 conflict on level 0 (nothing versus a share) and differ in form (a per-second rate scaled by `researchTime` versus a per-day share of held data). The `QUEUE` step that tests 10 against 5 EC a second conflicts with plan 791, which says the 10 is not drawn. `observations/QUEUE.md` is not edited here.

**Owner test, pending.** Nothing below is a result. Each row records the lab's own science-per-day readout, the charge drawn per second, and the data held before and after.

| Row | Setup | What it separates |
|---|---|---|
| R0 | lab with charge and data, no scientist aboard | whether research runs at all (the shipped string "Research stopped, no scientists present!" says it does not) |
| R1a / R1b / R1c | one scientist at level 0, at level 1, at level 5 | whether level 0 counts (models 1 and 3 disagree); the scale of the level |
| R2 | two scientists at level 1 | sum of stars (model 1) against added shares (model 3) |
| R3 | two scientists at level 5 | the same comparison at the top of the scale |
| R4 | the R1b crew, data held at half the storage, then full | whether the rate depends on the data held (the string "Time w/ <<2>> Data") |
| R5 | the R1b crew, real time against a one-day warp | whether the day is six hours or 24 hours, and whether the rate is per day |
| R6 | the R1b crew, the charge draw read while researching | 5 against 10 against 15 EC a second |

Until R0 to R6 are run, the lab's rate is `[P]` only where models 1 and 3 agree (more scientists give more science). §11's built model is kept as written and is not the reading to build on.

## 12. Result texts, values and the save form

**Result text.** The `RESULTS` keys of `ScienceDefs.cfg` are `<Body><token><Biome>` and coarser forms; counted over Kerbin, the Mun, Minmus, the star and two more planets: `SrfLanded` 47, `SrfLanded<Biome>` 38, `InSpace` 16, `InSpaceLow` 10, `FlyingLow<Biome>` 10, `FlyingLow` 9, `InSpaceHigh` 8, `InSpace<Biome>` 7, `Srf` 6, `FlyingHigh` 6, `SrfSplashed<Biome>` 5, and a few single oddities. The pick (`ScienceResultText`, `[H]`): the first key present of `Body+token+Biome`, `Body+Srf|Flying|InSpace+Biome`, `Body+token`, `Body+Srf|Flying|InSpace`, `default`, compared without case; among a repeated key a stable pick per subject id.

**Data amount.** `baseValue x dataScale` Mits (the goo 10, the crew report 5, the thermometer 8, the atmosphere analysis 200).

**Value estimate `[P]`** (`ScienceValueEstimate`): `min(scienceCap, baseValue x situation multiplier)`, times the body's recovery slot when recovered, times `xmitDataScalar` (plus a finished lab's boost, to at most 1) when transmitted. No diminishing returns and no archive: those are step 06's, which receives the events (`ScienceEvent`: collected, transmitted, recovered, lab processed, lab recovered) through `IScienceLedger`.

**Save form.** No stock save or craft in the install carries a result, so the original's `ScienceData` node cannot be censused here. Ours is one `PERIAPSIS_SCIENCE` key per vessel (escaped `partId=text` pairs, `DockedNamesCodec`), the text being `ScienceStateCodec` (experiment module states, stored results, a lab's state); it rides the vessel through splits, dockings and renames as any per-part map, and a revert restores it with the vessel.

## 13. Open items (plan 405 and 406)

| Item | State | Observation that closes it |
|---|---|---|
| Usage mask bits (section 9.2) | `[H]` | Which experiments the pod, a probe and a person outside offer in the original |
| Reset of the goo from inside, and what a reset costs (`resourceToReset`, `resourceResetCost` are read and not charged) | `[H]` | Reset a goo canister in the original with and without a person outside |
| The range rule (section 9.3) | `[H]` | The distance at which a person can take or store data |
| Lab rate and result (section 11, 11.1) | `[P]`; scientist factor contradicted by data | `Q-33-lab` |
| Value of a transmitted and a recovered result (section 12) | `[P]` | The first return panel of three experiments, recovered and transmitted |
| Where a boarding person's data goes | `[H]` | Board a pod after an EVA report |
| The points curve and the subject cap (section 14) | `[P]` | One experiment at one situation: the value yielded by the first, second and third recovery, and by a transmission then a recovery |
| Whether a revert restores earned science | `[H]` | Earn science in a flight, revert to launch, read the balance |

## 14. Science points, diminishing returns and the archive (plan 406)

Career step 06 turns the events of section 12 into points. The ledger (`sim/Science/ScienceArchive.cs`, `ScienceLedger`) is the real `IScienceLedger`; the plan 405 stub stays as its event log (`ScienceLedger.Log`). Every row here is in `ScienceTuning.Sources`, none is a measured value.

**What the data states, and nothing more:** `baseValue` ("points at a body multiplier of 1 and no earlier return"), `scienceCap` ("the most one subject can ever yield"), `dataScale`, the body multipliers and the recovery slot (section 3), `xmitDataScalar` (section 9), the lab converter (section 11). **How they combine is the step doc's wording, `[P]`:**

- subject cap `C = scienceCap x multiplier`;
- a datum of `m` Mits, with the install's own full amount `baseValue x dataScale`, is worth `multiplier x m / dataScale` (a full result `baseValue x multiplier`);
- times the way home: the body's recovery slot when the vessel brings it home, `xmitDataScalar` plus a lab's boost (to at most 1) when it is transmitted;
- times what is left of the subject, `1 - earned / C`, and never more than `C - earned`; `earned` grows by what was banked, so a repeat is worth less each time, a subject at its cap nothing, and a transmitted 30 % leaves the other 70 % to recover;
- the difficulty's reward multiplier scales the points added to the balance and not `earned` (it is 1 until career step 01 supplies one);
- a lab's stored science (section 11) is banked whole when the vessel is recovered, with no subject.

**Consequence worth knowing, from the data:** the crew report, the EVA report, the thermometer, the barometer and the magnetometer have `baseValue` equal to `scienceCap`, so one full result recovered or transmitted at scalar 1 fills the subject (a crew report on the pad is 5 x 0.3 = 1.5 science, all of it) and repeats earn nothing. The goo (10 of 13), the surface sample (30 of 40) and the seismic scan (20 of 22) have room: a goo recovered over and over on the pad gives 3 x recovery, then 3 x recovery x (1 - earned / 3.9), and so on (`Science406Tests`, hand tables on a made-up experiment and the install's numbers).

**Modes.** A science or career game earns; sandbox does not: it keeps the event log, banks nothing, shows no balance and no archive, and the dialog says so. `ScienceModeGate` is the one place that decides (career step 01's `GameModeRules` takes over when it lands). The balance lives in the ledger, or behind the one-member `IScienceBalance` (step 01's `CareerState.Science`).

**Save and revert.** The ledger is a config node `PERIAPSIS_SCIENCE_LEDGER` (balance, one `SUBJECT` per subject met with `earned`, and a `LAUNCH` copy of both): at file scope in a save point (so a quickload or resume puts the points back with the vessel) and alone in the game's `science.cfg`, written at every change. `RecordLaunch` marks the launch and `RestoreLaunchClock` (revert to launch or to the building) puts the balance and the subjects back (`[H]`, `career/README` rule 3). A save with no node leaves the game's own ledger as it is: old games read as nothing earned, and the data they hold is unbanked until it is transmitted or recovered.

**Archive.** `DemoFreePlaySession.BuildScienceArchive` lists the subjects (listed from the first result, `[H]`) by body, situation, biome and experiment, with earned, cap, remaining and the subject's result text, filtered by body, situation, experiment and "still has science left". The research building opens it (`FacilityAction.ScienceArchive`, `ScienceArchiveWindow`); the flight's status panel shows the balance; the science dialog's value line is the ledger's own preview of what a recovery and a transmission would bank now.

## 15. One result per subject aboard (plan 418, owner design choice)

Improving on the original, where a crew report could be stored and re-run to stack identical results: a vessel holds one result per subject across all its containers and experiment modules; a run, store, collect or boarding that would add a second is refused ("You already have a crew report from ... aboard"). A result kept from inside a crewed part goes into the part's own container and frees the experiment. See `plans/418-science-no-duplicates.md`. **Crew report (plans 703, 746, 760, owner design choices).** Plan 703 exempted the crew report from the rule so a vessel held several of one subject; **plan 760 (2026-10-30, owner) undid that for the same subject**: a vessel holds one crew report per subject (body + situation + biome) like every other experiment, and a second run of the same situation is refused with the message above. What stays from plan 746 is the move for a *different* subject: a pod that holds a crew report may run a report of another situation, the earlier result moving into the pod's own container first (no EVA shuffle), so reports of different situations run back to back; only the crew report does this. "Collect All" on a storage unit also takes the crew report out of a pod's experiment (the pod states no `dataIsCollectable`, plan 703).

### 14.1 A subject's transmissions are capped (plan 770, owner design choice)

The rule above scales each transmission by `1 - earned / C`, so the same subject sent again and again paid a little less each time and crept toward the full value. **Our own improvement on the original `[H]` (whether the original creeps is not known from the data):** a subject's transmissions together pay at most `min(C, baseValue x multiplier) x factor`, where `factor` is `xmitDataScalar` plus a lab's boost (to at most 1); a thermometer (0.5) pays half of its value once and 0 after, a crew report (1.0) all of it once and 0 after. `ScienceSubjectRecord.Transmitted` keeps what transmissions paid (saved as `transmitted`; an older save reads 0). Recovering the data still earns the rest (`1 - earned / C` of it). A transmission that pays 0 is allowed and still counts as data received (contracts, messages). The science dialog shows "Transmits: N %" (the same line sits under each experiment in the part window) and an orange "Transmitting gives only 1.2 of 2.4 science" / "gives 0 science" when the result will not pay what a first transmission would (`ScienceLedger.PreviewFirst`). `ScienceTransmitShare770Tests`.
