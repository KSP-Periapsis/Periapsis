# 36 - Contracts, agencies, part test subjects and reputation

Derived from the bytes of the install's `GameData/Squad/Contracts/Contracts.cfg`, `constructionContractParts.cfg`, `GameData/Squad/Agencies/Agents.cfg`, the `ModuleTestSubject` blocks of `GameData/Squad/Parts`, the strategies file's reputation requirements and `GameData/Squad/Localization/dictionary.cfg`, read through `data/Contracts/ContractsCatalogue.cs` and `TestSubjectData.cs`. Plan 421 (career steps 08 and 09). Confidence labels as in `04-specification-standard.md`: `[C]` a measured fact of the install, `[P]` a reading the data supports, `[H]` a stand-in, `[OBS]` known only from play and awaiting an owner observation. No game code was consulted. Counts have denominators; `Contracts421Tests` (Data and Sim) and `ContractsInstall421Tests` assert them.

## 1. What is where

| Datum | Where | State |
|---|---|---|
| Contract types, base funds, science and reputation, deadlines, offer windows, request tables | `Contracts.cfg` | `[C]` |
| Agencies and their mentalities | `Agents.cfg` | `[C]` |
| Parts the construction contract asks for | `constructionContractParts.cfg` | `[C]` |
| Which parts can be tested, where, within which limits | `ModuleTestSubject` of 66 part files | `[C]`, meaning of the environment limits `[H]` |
| Contract, parameter, completion and failure texts | `dictionary.cfg`, by key | `[C]` (146 keys listed, 146 resolve; plan 426 added 57) |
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

The data names the three base rewards and nothing else. First-time milestones used: launch (any vessel in flight at home), leaving the atmosphere (sub-orbital or higher at home), orbit of a body, entering the sphere of influence of another body, landing on another body (the pad is not a landing), splashing down, planting a flag, and science from a body. Reward: the base times a share: `PassiveBaseRatio` (0.2) for the home body `[H]`, `PassiveBodyRatio` (0.3) of the body's place factor elsewhere `[H]` (plan 789; the explore offer for the step pays the rest, so a step is paid once in all; it was paid in full and again by the offer). Texts: the dictionary's progression titles, parameter lines, briefings and completion texts (section 7).

## 6. What the data does not hold, and the stand-ins

| Value | Stand-in | Label |
|---|---|---|
| Reputation floor | -1000: one strategy requires exactly that | `[P]` |
| Reputation ceiling | 1000, symmetric (the highest strategy requirement is 950) | `[H]` |
| Crew death penalty | the Recovery type's reputation failure value (15) per person lost | `[H]` |
| Per-body reward scaling | the body's science `Recovery` multiplier (`docs/33`); **since plan 782** only the stand-in for a body with no orbit data. Funds now follow `ContractPricing`: each body's reach, land and return delta-v from its own data, a factor `exp(dv / 1800)` capped at 120, times a goal factor and a per-type base (plan `782-contract-rebalance.md`; tourism too since plan 789, `789-contract-leftovers.md`) | `[H]` |
| Prestige scaling | the comet detection's rows (1, 1.5 or 2 up to 3 for funds) | `[H]` |
| Prestige gating | significant after an orbit of the home body, exceptional once another body is reached; weights 3, 2, 1 shifted by reputation. **Owner decision, 2026-10-24: 2- and 3-star contracts both stay unlocked at the first home orbit "for now"** (plan 588 built it so; plan 640 records it) | `[H]` |
| Explore chain (plan 640) | first launch needs the vessel itself to leave the ground (a person on foot does not count). Order: the home body's moons, then the other bodies in the world's order. Stars: home 1, the home body's moons 2, every other body 3 (the install has no per-body tier; only the reward factor) | `[H]` |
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

146 dictionary keys are listed in `ContractTextKeys` (89 of plan 421 and 57 of plan 426, a key may be listed twice); all resolve in the install's dictionary. Placeholders are `<<n>>`; a number tag, a possessive and the pronoun tags are read as the argument or as "them", "they", "their". The situation phrases of a part test (at the launch site, in flight over, landed at, orbiting, splashed down at, on a sub-orbital trajectory, on an escape trajectory) are separate keys with the body as argument.

## 8. Owner observations needed

1. Reputation range and the start value; the loss shown for a crew death; one reward at two reputation levels.
2. What a milestone pays at home and at another body (the first orbit, the first landing).
3. How many offers Mission Control shows at its first level and how the list refills.
4. Whether part-test contracts hand out unresearched parts, and when a test counts (at activation, or while activated).
5. How prestige is chosen, and what each prestige pays.
6. The cancel and decline penalties.
7. Whether a revert restores contract progress and reputation.
8. How a rescue is set up (what the stranded vessel is, where).

## 9. Plan 426: survey, station, base and tour; where the rest stand

Derived the same way (`Contracts.cfg`, the dictionary), read through `ContractsCatalogue`; `ContractsInstall426Tests` asserts the counts and writes every new text with the install's dictionary. No game code was consulted. Labels as above.

### 9.1 What each of the 13 types plan 421 did not generate holds, and what was done

| Type | Data | Needs | Done |
|---|---|---|---|
| Survey | 5 `SURVEY_DEFINITION` rows, 8 `PARAM` experiments (3 need no part: EVA report, crew report, surface sample; 5 name the sensor part that has to be unlocked) | waypoint, position, experiment event | generated; data `[C]`, placement `[H]` |
| Station | 3 part, 5 resource, 4 crew requests (per-prestige weight and multipliers) | vessel type, seats, parts, resources, crew traits | generated: a new station, an expansion of one, an asteroid station (plan 783, §9.3.1) |
| Base | the same 3, 5 and 4 rows | the same, landed | generated: a new outpost, an expansion of one, a mobile outpost (plan 783, §9.3.1) |
| Tour | fare 13,000 per destination, 20 reputation, deadline; texts | tourists, visits, home | generated (not the high-gee variant) |
| ISRU | 1 resource row (ore), delivery chance by prestige, forbidden bodies | extraction accounting | not built |
| Grand | rarity 5, rewards | an itinerary: none in the data | not built `[OBS]` |
| ARM, Sentinel, CometDetection, CometSample | asteroid counts, prestige tables | asteroids and comets (the game has none) | not built |
| RoverConstruction, VesselRepair, OrbitalConstruction | 48 prebuilt craft, 17 parts, tech gates, 50 m trigger | a host that spawns a prebuilt craft, a repair model, docking detection | not built |
| Recovery (part, compound) | `AllowPartRecovery`, `AllowCompoundRecovery` | a spawned part or craft to recover | built (plan 609): a one-part craft is put in orbit or on the ground when the contract is accepted; `AllowLandedVacuum` and `AllowLandedAtmosphere` say which bodies may hold a ground one; compound = part plus person, orbit only `[H]` |

### 9.2 Survey

A definition names its data (`DataName`, `AnomalyName`, `ResultName` as dictionary keys: observational, seismic, temperature, atmospheric, gravimetric) and lists experiments. Each experiment states where it can be asked for as five flags: ground, low, high, water (false for all 8) and vacuum (false for the two atmospheric ones: they need air). Trigger range: 500 m on the ground and 15,000 m high up (`MinimumTriggerRange`, `MaximumTriggerRange`) `[C]` as limits; the band between and the low range (5,000 m) `[H]`. A body without air has a threshold between low and high altitude between 1,400 and 30,000 m (`MinimumThreshold`, `MaximumThreshold`, `ThresholdDeviancy` 10) `[C]`; the share of the radius that picks it, and the air's top as the threshold of a body with air, `[H]`. Rewards: the definition's own (53,000 funds, 0 science, 9 reputation, failure 9 reputation) plus 8,000 funds, 3 science and 3 reputation for each waypoint (`Waypoint*Reward`) `[C]`; that the two add up `[H]`. Waypoints: 1, 2 or 3 by prestige `[H]`; near the space centre (12 km) for an easy survey at home, anywhere on dry land elsewhere `[H]`; the band must be reachable by what the player has done (ground needs a landing, high needs space or an orbit) `[H]`. A waypoint completes when the experiment is run (`ScienceEventKind.Collected`) by a vessel inside the range and band, on EVA where the experiment needs it and with crew where it needs that `[P]`. Texts: `#autoLOC_281262` and `281264` (title, one waypoint or several), `281275` and `281280` (briefings), `281285` (completion), `285739` (the waypoint's name, "(data name) Site"), and each experiment's own description key.

### 9.3 Station and base

`Station` and `Base` carry the same request rows. A new station asks for a crew capacity and some of three capabilities, the install's three phrases ("has an antenna", "has a docking port", "can generate power", `#autoLOC_7001075` to `7001077`, joined by `7001081` to `7001083`); the counts by prestige (2, 4, 6 seats; 1, 2, 3 capabilities) are `[H]`. The parts that give the capabilities (the data transmitter and relay antenna modules, the docking node, generators and solar panels) are a reading `[H]` (`ContractModules`). A request row is a part (`#autoLOC_7001088`), a resource amount (`284677`) or crew of a trait (`6001095`); a row is asked for when the player has the part or a part with the module that triggers it, chosen by the row's weight for the prestige, multiplying the rewards by the row's three multipliers `[C]`; whether the listed parts and modules are requirements or only encourage the row is `[H]` (here: requirements, except that a command module is always there). The vessel has to be a new vessel of type Station or Base (the type the player gives it in the tracking station) in an orbit of the body or landed on it, and one vessel has to meet all of it, as the satellite's orbit and part already did. Texts: `7001020` with `7001022` as the title (two keys joined by a plus), `7001072` and `7001074` (station briefing and completion), `7001080`, `278438` and `278446` (outpost), `7001085` (the build parameter).

#### 9.3.1 Plan 783: expansion, mobile outposts, asteroid stations, field research

From the `Station` and `Base` blocks of `Contracts.cfg` `[C]`: `ContextualChance` 75 and `ContextualAssets` 2 (a body with that many stations, or outposts, gives the full chance of an expansion offer, one asset half of it); `TrivialMobileChance` 0, `SignificantMobileChance` 10, `ExceptionalMobileChance` 30 and `AllowMobile` for outposts; `TrivialAsteroidChance` 0, `Significant` 10, `Exceptional` 20 and `AllowAsteroid` for stations; `MobileMultiplier` (funds 1.5, science 1.25, reputation 1.5) and `AsteroidMultiplier` (1.2, 1.3, 1.3). Texts `7001019`, `280652`, `280660` (station expansion), `7001079`, `278436`, `278444` (outpost expansion), `7001086` (the expansion's line), `7001018` (the mobile outpost's line). What the data does not say, `[H]`: an expansion asks the named vessel for 2, 3 or 4 more seats by prestige and, on two and three stars, a capability it lacks and the player has a part for; an outpost on the home body is not expanded (as none is built there); "mobile" is a vessel with a part that has `ModuleWheelMotor`, and an asteroid station one with a held rock in its part list (plan 697), each asked through the build's capability list (`motorized`, `asteroid`); an asteroid station is drawn only when a part with `ModuleGrappleNode` is unlocked, a mobile outpost only when a motorized wheel is. An expansion is met by the one vessel it names (by id) and keeps no list of excluded vessels. Pay: `ContractPricing.ExpansionPay` (0.4 of the new build's base plus its per-seat and per-capability prices for what is added, times the place), the install's multiplier on the new build's pay for a variant.

Field research is our own design (owner wish 2026-10-29), not in the install; it reads the science type's rewards and expiry. 1, 2 or 3 stars ask for 1, 2 or 3 different experiments the player has a part for, at one body, situation and biome, for subjects the ledger would still pay for (`ScienceLedger.Preview`, at least 1 science); a line shows 0.8 of that as its worth (the number is shown, not measured), and is done when a result of exactly that subject is transmitted or recovered (the science event's subject id, which carries the biome). At most two are offered, one per star level. Pay: 22,000 x 0.7 x the place's factor x the situation's unit, per experiment. **Plan 801 (owner design choices, `[H]`, `ContractTuning.FieldResearch*`):** home units are surface 0.2, flying low 0.3, flying high 0.5, space low 0.8, space high 1.0 (at home space pays more than the ground); a home surface line is multiplied by a travel factor, 1 within 15 km of the launch site rising linearly to 3 at 1,200 km, from the great-circle distance to the nearest cell (2 degree grid of the biome map, not the centroid) of the line's biome, so the farthest ground (0.6) stays under space low. Away from home the surface pays at least 1.1 x the space-high line (landing and returning is harder), on top of plan 782's landing factor; a body with no known launch site has no travel factor.

### 9.4 Tour

Tourists come from the install's tourist role (a crew member of type Tourist). A tour puts one to three tourists in the roster when accepted (they can be given a seat like any crew) and takes them out when it ends `[H]`; its itinerary is one or two places the player has been (an orbit, a fly-by or a landing, harder for higher prestige), each a parameter that needs the tourists aboard, and a last parameter that brings them all home together, met by the recovery event and failed by a tourist's death. The fare is paid per destination and tourist `[H]` (the data says "for each itinerary destination"). Texts: `283467` (title), `7000001` (briefing), `7000004` (the return parameter), `7000006` (success), `7000007` and `7000008` (lost, expired). The briefing's number tags need two additions to the text rendering, read from the texts: `<<n:K[a/b/c]>>` picks the first form for one or none and the last for two or more (`has/has/have`, `destination/destinations/destinations`, `a VIP/tourists`, `/%d`), and `<<a:K>>` writes the argument with `a` or `an`.

### 9.5 What the map shows

An orbit target is drawn as a closed ghost orbit about its body (periapsis, apoapsis and inclination as in the contract; the node and the argument of periapsis are free in the contract and drawn as zero), marked and labelled at periapsis and apoapsis; while the controlled vessel is in a bound orbit of that body each limit is marked ok or off by how many metres (the same tolerances the check uses: the contract's percent of each altitude, at least the data's 750 m window, and its angle). A survey waypoint is a marker with its name on its body; in flight, one within 25 km of the vessel is a marker over the ground with its name and distance. The body an accepted contract is about is named in the contract colour. `DisplayOfferedOrbits` and `DisplayOfferedWaypoints` are true in the data `[C]`, so the tracking station shows offered contracts' orbits and waypoints too; a flight's map shows only accepted ones `[H]`.

### 9.6 Stand-ins added by plan 426

| Value | Stand-in | Label |
|---|---|---|
| Waypoints per survey | 1, 2, 3 by prestige | `[H]` |
| Home survey radius | 12 km round the space centre for the easy ones | `[H]` |
| Low-altitude trigger range | 5,000 m | `[H]` |
| Threshold of a body without air | 5 % of the radius, within the data's limits, 10 % deviancy | `[H]` |
| Station and outpost seats and capabilities | 2, 4, 6 seats; 1, 2, 3 of three capabilities | `[H]` |
| Chance of a request row | 0.6 | `[H]` |
| Tourists and destinations | 1, 2, 3 tourists; 1, 1, 2 destinations | `[H]` |
| Fare | Plan 748, our own design (an improvement on the original's flat `DefaultFare`), owner-chosen: per destination body factor x (10,000 + 6,000 x tourists) x trip factor (suborbital 0.6, flyby 0.7, orbit 1.0, landing 2.5), summed; reputation scales by the same body x trip factors | `[H]` |
| What counts as a capability | modules named in 9.3 | `[H]` |
| Reputation arrow | up or down from the last log entry, kept until the next change | `[H]` |

### 9.7 Owner observations added

1. How survey waypoints are placed and how close the player must be; the total a survey pays.
2. The crew capacity and capabilities of a station and an outpost at each prestige; whether the request rows appear at every prestige.
3. How many tourists and destinations a tour has at each prestige; when the fare is paid; whether tourists show in the crew selection only while the tour is active.
4. How the original shows the last change of reputation (colour, how long) and how its Mission Control draws an agency's logo.
5. Whether an offered orbit shows in a flight's map as well as in the tracking station.
