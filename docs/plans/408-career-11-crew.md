# 408-career-11-crew.md - Crew experience, levels, hiring and what a level opens (career step 11)

**Status:** IMPLEMENTED (2026-10-20), branch `408-career-11`. Shared `sim/` and `data/` plus the Godot head (Unity frozen, ADR-017). Step doc: [`career/11-crew.md`](career/11-crew.md); roadmap [`career/README.md`](career/README.md). Builds on plans 395 (traits shown; levels were left out because the install holds no table), 402 (modes, difficulty, `CareerState`), 344 and 334 (crew lost, recovered), 404 and 405 (`BodyScienceValues.Recovery`, recovery of science). Decode and rules: [`docs/35-crew-experience.md`](../35-crew-experience.md).

## Goal

A career game gives each person a level from 0 to 5 that follows from the flights they have recovered; the level is on the crew panel, the part window, the editor's seats, the tracking station and the new Astronaut Complex window, which also hires and dismisses. Sandbox and science give everyone the top level. A level opens abilities: the personal parachute, repacking a used parachute, a scientist's bonus on recovered science, and the repair gates. Stability assist needs a pilot or an SAS part, in every mode.

## Sources (this plan is built on three kinds, each labelled)

1. **The install `[C]`.** Searched for a level or experience table: none in any `.cfg`, `.craft`, `.sfs` or the dictionary. What it holds: `Squad/Experience/Traits.cfg` (the trait effects, section 1.1 of `docs/35`), the log format in the saves (`extraXP`, `CAREER_LOG`, `FLIGHT_LOG`, event census), the option and screen words in the dictionary (read at run time), and `ModuleSAS` / `SASServiceLevel` on 16 parts.
2. **An owner-approved secondary source `[P]`.** The experience rules (points per achievement, the home body's fixed values, the recovery multiplier, once per body, the thresholds, crediting on recovery, the flag) are from the public wiki page `https://wiki.kerbalspaceprogram.com/wiki/Experience`, read by the owner and summarised to the project. It is documentation, not decoded data; each value is `[P]` and carries the page as its source in `CrewExperienceRules.Sources`. Nothing is copied from it; no decompiled code was read.
3. **Owner observations `[P]`.** No pilot and no SAS part means no assist; level 1 repacks parachutes; engineers repair legs at level 2 and wheels at level 3; solar panels at level 4 is the owner's own design choice (not the original's; moved to level 5 by plan 433, which adds antennas and radiators at level 4).

## Findings

- **The recovery slot is slot 7.** The wiki's per-body multiplier equals plan 404's seventh body multiplier: the sun is 4 in both (its slot 6 is 2), the inner hot planet is 7 in both. Slots 6 and 7 differ on only two bodies, the sun and the home body, and the sun settles it. Plan 404's slot-6-or-7 question is closed `[P]`.
- **The install's option text confirms the off state `[C]`:** with experience off every astronaut starts with maximum experience. The defaults per mode (on in career, off in sandbox and science) are `[P]`.
- **Nothing can be broken in the sim**, so the repair actions have nothing to repair: panels, antennas and radiators are torn off whole (plan 332), legs and wheels never fail. The level gates and their texts are built and tested; the actions and the broken state are the stub `plans/backlog/part-breakage.md` (written with this plan).
- **The saves hold no level**; it is derived from the career log (plus the flight in progress with the "levels up immediately" option).

## Solution

**Data.** `data/Crew/TraitCatalogue` reads `Traits.cfg` (name, title key, effects with `level` and `modifiers`). `data/Parts/SasServiceData` reads `ModuleSAS` and its `SASServiceLevel` (absent: 0). `FacilityAction.AstronautComplex` for the hub.

**Rules** (`sim/Crew`). `CrewExperienceRules`: the two point tables, `PointsFor(log, isHome, multiplier, extra)` (the most valuable achievement per body, once), `LevelFor`, thresholds 0, 2, 8, 16, 32, 64, `Summarise`, `Maximum`. `CrewFlightLog`: the flight and career logs as the roster entry's own `FLIGHT_LOG` and `CAREER_LOG` nodes with the saves' keys (`flight = N`, `N = Event,Body`), `Record` (once per event and body), `Commit` (flight log into career log plus `Recover`, next flight). Kept in `CrewMember.Preserved`, so the roster writes and reads them with no new format. `CrewTraits`: effect lookups from the catalogue (`EvaChuteLevel`, `Modifier`) and the observed gates (`RepackMinLevel` 1, `LegRepairMinLevel` 2, `WheelRepairMinLevel` 3, `SolarRepairMinLevel` 4, with refusal texts). `CrewHiring` and `ICrewFunds`: the hire cost, the applicants as a pure function of seed, round and roster, `Hired` and `Round`.

**Difficulty** (plan 402's list). `enableKerbalExperience` (label `#autoLOC_140970`) and `kerbalsLevelUpImmediately` (`#autoLOC_140984`), listed in career only; `GameModeRules.HasCrewExperienceOption` (career). Experience is on when the mode is career and the option is on; otherwise everyone is level 5.

**Session** (`DemoFreePlaySession.CrewExperience.cs`). `ExperienceOf` (log to points through the home body and each body's recovery slot, or the top level), `LevelOf`, `LevelText`; a recorder once per second of universal time over every vessel with people aboard (the tracking station's situation: landed `Land`, flying `Flight`, sub-orbital `Suborbit`, orbiting `Suborbit` and `Orbit`, escaping `Escape` and `Flyby`), `ExitVessel` and `BoardVessel` at EVA, `PlantFlag` for the planter and each landed person within 2,500 m; recovery commits each person's flight (`FinishRemoval`) and posts a message on a level gain; a person lost gains nothing. The personal parachute needs the trait's `EVAChuteSkill` level (`DeployEvaChute`); a "Repack parachute" action on a cut chute (`ActionRepackChute`, outside, within reach, level 1); a recovered vessel's science is multiplied by the best scientist aboard's `VesselScienceReturn`. **Stability assist:** `SasAvailable` (a pilot of any level aboard, or a `ModuleSAS` part), `SasRefusal`, `SasServiceLevel`, refreshed once per step; the physics (`AssistActive`), the SAS group and the HUD buttons obey it. **Hiring:** `Applicants`, `Hire` (mode, capacity hook `CrewCapacity`, funds through `CrewFunds`), `Fire`, `Hiring`.

**Godot.** `AstronautComplexWindow` (movable window: the roster with trait, stars and status and a tooltip holding the points and the flights, a Dismiss button on an idle person, the applicants with Hire and the price; a game that does not hire shows the roster only), opened by the hub's Astronaut Complex building (`HubClickKind.OpenAstronautComplex`); level stars on the crew panel's tiles and details, the part window, the editor's seat buttons and the tracking station's crew line; the SAS buttons greyed with the reason as a tooltip and the SAS key and button refusing with a message; `CrewCareerLink` keeps the hired count and applicant round in `career.json` (new fields `crewHired`, `applicantRound`) and pays a hire from `CareerState.Funds`.

## Decisions

- **The wiki's rules are `[P]`, labelled in one table with their source**; correcting one is a one-line change there.
- **Log events are mapped from the vessel's situation `[H]`** (the wiki lists achievements, not events); `docs/35` section 2.2.
- **Hire cost and applicant count are `[H]`** (10,000 funds, rising by half the base per hire; 5 applicants, renewed after each hire): the install has the words, no numbers. Step 02 owns spending; until it lands a hire takes the price from `CareerState.Funds`.
- **Trait modifiers are read at index level minus one `[H]`.**
- **Experience is a career option only;** science is always top level, as the owner's summary of the wiki says.
- **`ExitVessel` and `BoardVessel` are logged for fidelity with the saves and are worth nothing.**

## Not done on purpose

Advanced assist modes by level (open owner observation: the data gives the parts' service levels, not the table; `SasServiceLevel` is exposed and nothing is gated); the g blackout and `GeeForceTolerance`; `RepairSkill`, `ConverterSkill`, `DrillSkill` level effects (no data says what they change); breaking and repairing legs, wheels and panels (stub `part-breakage`); a facility-limited roster (step 03 sets `CrewCapacity`); funds beyond taking the hire price (step 02); `Die` log entries; Unity.

## File Changes Summary

| File | Change |
|---|---|
| `data/Crew/TraitCatalogue.cs`, `data/Parts/SasServiceData.cs`, `data/Scene/FacilitySelection.cs` | New / modify |
| `sim/Crew/CrewExperience.cs`, `CrewFlightLog.cs`, `CrewTraits.cs`, `CrewHiring.cs`, `CrewMember.cs`, `CrewRoster.cs`, `EditorCrewAssignment.cs` | New / modify |
| `sim/Career/GameDifficulty.cs`, `DifficultyOptions.cs`, `CareerState.cs`, `sim/Save/GameModeRules.cs` | Modify |
| `sim/Presentation/DemoFreePlaySession.CrewExperience.cs`, `AstronautComplexModel.cs`, and the session, Eva, EvaChute, Remove, Power, ActionGroups, ScienceTransmit, PartActions, HubFacilityRules, CrewPanelModel, PartWindowModel, TrackingStationModel, HudText, FlightHudSnapshot, FlightSessionBootstrap | New / modify |
| `godot/Scripts/Ui/AstronautComplexWindow.cs`, `CrewCareerLink.cs`, `CrewPanel.cs`, `EditorCrewWindow.cs`, `FlightReadouts.cs`, `Hud.cs`, `Hub/*`, `Editor/VesselEditor.cs`, `Boot.cs` | New / modify |
| tests | `Crew408Tests` (Data), `CrewExperience408Tests` (Sim), `FacilitySelectionTests` |
| `docs/35-crew-experience.md`, `docs/00-project-plan.md`, `docs/plans/career/README.md`, `docs/plans/backlog/part-breakage.md`, `README.md` of the backlog | New / modify |

## Verification

Data: the install's 4 traits with their levels and modifier lists, 16 of 516 parts with `ModuleSAS` (levels 0:5, 1:2, 2:3, 3:6). Sim (hand-worked): thresholds at every boundary, a sample log (home orbit 2; a body of multiplier 5 giving flag 12.5 over landing 11.5 over fly-by 5; a body of multiplier 2 giving orbit 3; total 17.5, level 3), once-per-body however many flights, extra points, events with no value, the log's saves-shape (`flight`, numbers, `Recover` without a body) and its round trip through the roster file; sandbox and science top level, career level 0, the option off; recovery credits the flight and posts the level, a terminated vessel gains nothing, the immediate option counts the flight in progress; the recorder logs the pad once; the parachute level gate; the repack gate and the repair gates; assist with no pilot, a scientist, a level-0 pilot, sandbox, and no crew; the hire cost sequence, applicants unique and deterministic and renewed, hire pays and renews, capacity and mode refusals, dismissal rules; the difficulty option listings. Regression: the plan 334, 344, 364, 375, 395, 402, 405 and 406 test classes and the full `dotnet test`.

## Outcome

- **Built as planned**, with the repair actions reduced to gates (nothing can be broken yet; stub `part-breakage`) and the advanced assist modes left ungated (open owner observation).
- **Full run:** `dotnet test Periapsis.sln` (with `PERIAPSIS_KSP_INSTALL` set; install-backed tests ran): Data 1335 passed, Sim 3738 passed. New: `Crew408Tests` (4), `CrewExperience408Tests` (48 cases with theory rows).
- **One regression found and fixed:** the stability-assist rule switched assist off in 9 existing physics tests that fly crewless test craft; they now set `SasRuleEnforced = false` (a fixture switch the game never sets).
- **Harness:** `-harness hub` (1152x648 window) passes with the Astronaut Complex step added (8 crew at level 0 with empty stars, 5 applicants, Hire adds one person and the lists refresh; first run found the window taller than the screen, fixed by shorter lists); `-harness ascent` on the stock Kerbal X reaches 84 km with the pilot aboard. The 1280x720 and 1600x900 sizes were not run. The SAS buttons' greying was covered by unit tests, not by a picture.
