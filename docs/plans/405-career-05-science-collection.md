# 405-career-05-science-collection.md - Experiments, data, transmit and recover (career step 05)

**Status:** DONE (2026-10-20). Godot head (Unity frozen, ADR-017); rules in `data/` and `sim/`. **Branch:** `405-career-05`. Implements [`career/05-science-collection.md`](career/05-science-collection.md); the roadmap is [`career/README.md`](career/README.md). Builds on plan 404 (definitions, situations, subjects, [`docs/33`](../33-science-data.md)), 394 (EC; its lab item was deferred "until science exists"), 395 (EVA). Independent of career step 01 (game modes, `CareerState`): the only outward surfaces are two small interfaces, `IScienceLedger` (events out; step 06 implements the real one) and `IScienceLink` (is there a path to the space centre; the comm network replaces the always-yes default).

## Goal

The player runs an experiment from a part's window or an action group, gets a result dialog (title, result text, data amount, Keep / Transmit / Reset / Discard / Lab as the module allows), and the data sits in the vessel until it is transmitted (through an antenna, at its packet rate and EC cost, reduced by the experiment's transmission scalar) or recovered with the vessel. A person outside can take data off a part, store it in a container and reset an experiment. No science points yet (step 06): the session raises collected / transmitted / recovered events with the subject and the data amount to a stub ledger.

## Problem

- Nothing runs an experiment: `ModuleScienceExperiment` is read (plan 404) but there is no part action, no state, no data.
- `ModuleScienceContainer`, `ModuleDataTransmitter`, `ModuleScienceLab` and `ModuleScienceConverter` are not read.
- The world model has no per-part nested state. `WorldVessel` keeps sparse part maps (lights, converters, ...) that every split, dock, rename and save already partition; science data needs the same ride.

## Solution

**Decoded from the install (`docs/33` sections 9 to 12).** The keys of the four extra modules with census denominators; the experiment module's remaining keys (`experimentActionName`, `resetActionName`, `reviewActionName`, `useStaging`, `useActionGroups`, `hideUIwhenUnavailable`, `interactionRange`); the action ids the install's own craft files use (`DeployAction` and `ResetAction` on the experiment, `CollectAllAction` on the container); the result-text key shapes (`<Body><Token><Biome>`, `<Body><Token>`, the coarse `Srf` / `Flying` / `InSpace`, `default`). Census findings that shape the design (base game, `Squad/Parts`): no experiment module has `useStaging = True` (0 of 36), so there is no stage-stack trigger to build; 24 of 36 state usage masks (the pods carry the crew report with 5 and -1, the probe-class experiments 1 and 8, a person's own modules none); 21 of 25 containers are `evaOnlyStorage`; one lab part. A first reading of these counts, taken from a part-cfg grep, said 13 of 13 and 16 of 16; the reader counts over the whole base tree.

**Shared code.**
- `data/Science`: `ScienceContainerModule`, `DataTransmitterModule`, `ScienceLabModule`, `ScienceConverterModule` and a reader (`ScienceStorageModules`); `ScienceExperimentModule` gains the remaining keys as trailing optional members.
- `sim/Science`: `ScienceData` (subject, experiment, title, amount, lab boost, transmit scalar, result text key), `PartScienceState` (each experiment module's deployed / inoperable flags and data, the container's stored data, the lab's state) with a text codec, `ScienceUsage` (the usage-mask rule, `[H]`), `ScienceResultText` (key order and pick), `ScienceValueEstimate` (`[P]`), `ScienceTransmission` (packets, EC, duration), `ScienceEvent`, `IScienceLedger` with `StubScienceLedger`, `IScienceLink`.
- `WorldVessel.ScienceStates`: part id to encoded `PartScienceState`, a sparse string map, so the existing generic `KeepForParts` / `RenameKeys` / `MergeById` partition it with the vessel; saved as `PERIAPSIS_SCIENCE` (escaped pairs, `DockedNamesCodec`), restored by `FlightSave`.
- `DemoFreePlaySession.ScienceRun.cs` (run, reset, review, take, store, collect-all, transfer, the dialog queue), `.ScienceTransmit.cs` (jobs by vessel name and antenna part, packet by packet), `.ScienceLab.cs`; `PartActions` offers the actions, `ActionCatalogue` the action-group kinds; `RemoveVessel(Recover)` hands every container's and module's data to the ledger; boarding moves a person's data into the boarded part.
- Godot: `ScienceDialog` (result and review in one window), shown from the HUD when the session queues a request; part windows get the actions and an info line per module for free (they render `PartWindowModel`).

**Rules, with their state.**
- Run is allowed when the experiment's situation mask and atmosphere flags allow it (plan 404), the module is not inoperable, it is not already deployed unless rerunnable, and the usage rule passes (`[H]`: internal mask bit 1 = usable from the controlled vessel, bit 4 = needs a crew member aboard; external mask bit 8 = usable by a person outside within `interactionRange`; absent mask = unrestricted; -1 = anything).
- A result is `ScienceData` with amount `baseValue x dataScale` Mits (from the file), a subject id from plan 404 and a result text picked from the `RESULTS` keys in the order biome key, situation key, coarse key, `default` (case-insensitive, a stable pick among repeats, `[H]`).
- Keep leaves the data in the module (deployed). Transmit needs an antenna and a link, charges EC per packet, and removes the data when the last packet is sent. Reset discards the data and clears deployed (a non-rerunnable experiment needs a person outside, `[H]`). Lab files the data into a lab's container.
- Value estimates (`[P]`; step 06 owns the real numbers): recovered `min(cap, baseValue x situationMultiplier) x recoveryMultiplier`, transmitted the same times `xmitDataScalar`; no diminishing returns.
- The lab (`ModuleScienceLab` + `ModuleScienceConverter`) is a deliberately small `[P]` model: crewed and powered, it turns the data it holds into stored science over time and raises each datum's lab boost; its rate rule is one function with a source column.

## Not done on purpose

Staging triggers (no experiment uses staging, 0 of 36); science points, archive, diminishing returns (step 06); communication range, relays, signal strength (the comm network plan; `IScienceLink` is the hook); the original's craft-file `ScienceData` node (no stock save in the install carries one to census, so ours is `PERIAPSIS_SCIENCE`); crew experience levels (no data); asteroid samples.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Science/ScienceStorageModules.cs`, `ScienceExperimentModules.cs` | New / modify | The extra modules' keys |
| `sim/Science/*.cs` | New | Data, state, codec, rules, events |
| `sim/World/World.cs`, `sim/Save/FlightSave.cs`, `FlightVesselSnapshot.cs` | Modify | One more sparse per-part map and its save |
| `sim/Presentation/DemoFreePlaySession.Science*.cs`, `PartActions.cs`, `PartWindowModel.cs`, `.Remove.cs`, `.Eva.cs` | New / modify | Actions, run, transmit, recover, EVA |
| `sim/Craft/ActionCatalogue.cs` | Modify | Action-group kinds |
| `godot/Scripts/Ui/ScienceDialog.cs`, `Hud.cs`, a harness check | New / modify | Dialog and harness |
| tests | New | Data census, rules, session, harness |
| `docs/33-science-data.md`, `docs/00-project-plan.md`, `docs/plans/career/*` | Modify | Decode, checklist, step marked done |

## Verification

Unit: the can-run matrix over situations and usage masks; subject ids; transmit reduces by the scalar and charges EC per packet; the codec round trip; recovery hands over everything in all containers once; split and dock keep a part's data with the part. Session: a crew report and the goo on the pad (distinct subjects from each other and from an orbit run), transmit, recover, EVA report, a person taking and storing data. Harness: the dialog opens after a run on the pad and its buttons act.

## Outcome

- **Built as planned.** Experiments run from the part window and from action groups (`DeployAction`, `ResetAction`, `CollectAllAction` are the install's own ids), the result goes into the module, the dialog shows it, and Keep / Transmit / Reset / Discard / Lab / Take data / Move to act through `ExecuteScienceDialogAction`. Transmission is a job per vessel name and antenna part, packet by packet, each packet paid from the pool and a poor pool waits. Recovery hands the ledger every result once. A person takes, stores, collects and boards with data.
- **The census changed three assumptions** (`docs/33` sections 9 to 11). No experiment uses staging (0 of 36), so no stage-stack trigger was built. Containers are `evaOnlyStorage` 21 of 25, not all (a first reading from a part-cfg grep said 16 of 16 and 13 of 13). Nothing states a container capacity; the lab's 750 Mits is the only limit. The usage masks (5 / -1 on the pods, 1 / 8 on the probe parts) are `[H]` readings, in one place.
- **Found on the way: the person's modules.** The part catalogue read files in path order as written, and on Windows `Squad` plus a backslash sorts after `SquadExpansion`, so the person had the expansion's fragment (one rock-sample module) instead of the real part (surface sample, EVA report, EVA science, container); on Linux the order differs. `PartCatalogue.FromDirectory` now orders with `/` for every separator. The EVA-suit tests (plan 395) and the part catalogue tests pass unchanged; the flag-decal census (plan 350) now counts 35 parts with the module instead of 31, the four base-game person parts that the fragments had hidden (its expectation was updated with the reason).
- **EVA on the pad.** A person leaving a tall craft's pod has a lethal fall, and one leaving the Crater Crawler's cabin stands on something the ground probe does not know (they hang 2.7 m up, resting on the vehicle, with the free-flight step running and no ground under them). The harness's person script uses the Aeris 4A, whose cockpit is a short step up. The science situation of a person standing on the pad reads biome `Shores`, not the facility: the facility touch is reported for the controlled vessel's own probe contacts only (a plan 404 rule, unchanged here).
- **Lab.** Built small and `[P]` (`ScienceLabRules`): rate `dataProcessingMultiplier x (1 + scientistBonus x scientists) / researchTime`, `scienceMultiplier` science per Mit stored to the cap, the research draw is `powerRequirement`; surface, context and homeworld bonuses and the `RESOURCE_PROCESS` draw are read and unused. The lab's stored science is handed to the ledger when the vessel is recovered. (Plan 788: it can also be transmitted, the lab cleans experiments, and the `RESOURCE_PROCESS` draw is paid `[H]`.)
- **Not done, on purpose:** staging triggers, communication range (the hook is `IScienceLink`), the real points (the stub ledger keeps events and totals), resource cost of a reset (read, not charged), the original's `ScienceData` save node (none to census), experience levels.
- **Full run:** `dotnet test Periapsis.sln` prints two `Passed!` lines: Data 1327, Sim 3613 (with `PERIAPSIS_KSP_INSTALL` set; install-backed tests ran).
- **Tests:** Data `Science405Tests` (3: the sample modules' keys, a part with none, the install census with denominators); Sim `Science405Tests` (19: the codec round trip with awkward text, the result-text order, the usage masks, packets and charge, the value estimate and the cap, the lab rate, the stub ledger, the crew report and the goo on the pad (distinct subjects and texts, amounts from the file, dialog and buttons), a goo that cannot be reset from inside, transmit (charge, scalar, empty canister, a stalled pool), recovery once, terminate loses the data, a save round trip, a person's EVA report taken, stored, collected and boarded, the action-group catalogue and an action group running an experiment) and `Science405LabTests` (3: the hand-computed lab, the cap and the empty pool, the Lab button). Harness `science`: pad script 1600x900 and eva script 1280x720, both pass (steps and ledger events in `harness-science.json`).
- **Owner observations still needed:** section 13 of `docs/33` (usage masks, goo reset, range, lab rate, the value of a transmitted and a recovered result, where a boarding person's data goes).
