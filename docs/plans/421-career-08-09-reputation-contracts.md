# 421-career-08-09-reputation-contracts.md — Reputation and the contracts engine (career steps 08 basics and 09)

**Roadmap:** `docs/plans/career/08-reputation.md` (the core of it) and `09-contracts-engine.md`. The screens are plan 422 (step 10). Depends on plans 402 (modes, `CareerState`), 404 to 408 (science, tech, crew), 415 (funds), 417 (facility limits: `ActiveContractLimit`), 364 (messages, used by plan 422) and 416 (targeting). Godot is the only head; everything here is shared `sim/` and `data/`, plus two small head hooks.

## Goal

In a career game the player has a reputation: a bounded number that rises when contracts are completed and when milestones are reached for the first time, and falls when contracts fail or are cancelled and when crew die. Mission Control offers contracts (about ten at a time), the player can accept, decline and cancel them, and the simulation checks their parameters while playing: reach an orbit, land, fly by, plant a flag, bring science home, test a part under stated conditions, put a satellite in an orbit, rescue a stranded person. Completion pays funds, science and reputation, failure and expiry cost, deadlines run on universal time, and everything is saved and reverts with the flight. All of it is testable headless; plan 422 puts screens on it. Sandbox and Science mode have none of it.

## What the install gives, and what it does not

`GameData/Squad/Contracts/Contracts.cfg` is a real data file (it was not known to be one when the roadmap was written): 20 global settings (weights, the average number of offers, the facility progression factor), 19 contract types each with `Expiration` (minimum and maximum days in the offer list, the deadline in days), `Funds`, `Science` and `Reputation` blocks (advance, reward, failure) and their multipliers, 37 request rows (13 part, 11 resource, 8 crew, 5 survey definitions) with per-prestige weights and multipliers. `Agents.cfg` has 27 issuers with mentalities. `constructionContractParts.cfg` lists 17 parts. 75 part cfgs carry a `ModuleTestSubject` block: the situations a part can be tested in (a bit mask; decoded from the data, see `docs/36`) and per-prestige constraints on altitude, speed, density, body. The dictionary holds the contract, parameter, completion and failure texts by `#autoLOC_` key (about 80 keys with "contract" in them, plus the progress-milestone and satellite texts). The prebuilt craft folders hold only construction, repair and rover craft: **no rescue craft**, so a rescue spawns a person in space, not a prebuilt vessel.

What it does not give: the reputation range, the curve from reputation to offer difficulty, per-body reward scaling ("before planet and difficulty modifiers"), the offer-generation rules, the prestige choice, what counts as a milestone and its reward split, the crew death penalty. Each is a tuning row with a source label, `[H]` until an owner observation cites it, and listed in the owner-observation section below. The strategies cfg gives one bound: a strategy that needs reputation exactly -1000 exists, so the floor is -1000 `[P]`.

## Solution

**Data (`data/Contracts`).** `ContractsCatalogue` reads the three cfgs into typed rows (types, blocks, requests with tiers and `PARAM` children, agents, construction parts); a number the file writes with an `f` suffix is read as the number; anything unreadable is a `Problems` entry, and the corpus test pins zero problems and the counts above. `TestSubjectData` reads each part's `ModuleTestSubject`: staging and event flags, the situation mask and the constraint list (type, comparison, value, prestige, body filter, situation mask).

**Reputation (`sim/Career`).** `ReputationAccount` follows `FundsAccount`: it owns the value in `CareerState`, `Add` applies the difficulty gain or loss multiplier, clamps to the range, keeps a short reason log (last 20, display only) and raises `Changed`. A launch mark and restore put it back on a revert, like funds. The crew death penalty hangs on `RecordCrewLoss` (a person killed with a vessel, never one who is missing and returns), its amount derived from the data: the recovery contract's reputation failure value, `[H]`.

**The reward pipeline (`sim/Career/CareerRewards`).** One function applies a `CareerReward` (funds, science, reputation, reason, label): gains and losses go through the difficulty multipliers, funds through `FundsAccount`, science through the ledger, reputation through the account, and each application is reported once on an event so messages and strategies (step 12) can subscribe. A modifier list is the seam strategies will use. Contracts, milestones, recovery and the crew penalty all go through it.

**Contracts (`sim/Contracts`).** `ContractBook` is the saved state: contracts, achieved milestones, completed test keys, per-type weights, the generator seed and round, the next generation time. `ContractEngine` is the rules: offer generation, the state machine (offered, active, completed, failed, cancelled, expired, declined), parameter evaluation, deadlines, rewards. Three kinds of input reach it, all as plain records so tests can feed them: periodic observations of every vessel (body, situation, altitude, orbit, speed, crew, parts and which are activated), discrete events (flag planted, science transmitted or recovered, vessel recovered with named people, a person lost), and the clock. Observations arrive at a one-second cadence from the session, not per frame. A contract is a list of parameters, each with a state; it completes when every parameter is complete and fails when one fails or the deadline passes.

Parameter kinds: reach a situation at a body (orbit, flyby = being in its sphere of influence, landed, splashed), plant a flag at a body, bring science from a body (space or surface), test a part (the part aboard, activated while its constraints hold), reach an orbit within a deviation (apoapsis, periapsis, inclination, with an optional part the satellite must carry), rescue a person (recovered alive, or lost, or too late).

Contract types generated: Flag, Test, Satellite, Science and Recovery (the rescue variant), plus first-time milestones (the Progression block) which are issued and completed on their own. The other types are read and counted but not offered yet: ARM, Base, Grand, ISRU, Sentinel, CometDetection, Station, Survey, Tour, CometSample, RoverConstruction, VesselRepair, OrbitalConstruction (asteroids, comets, stations, outposts, tours, surveys and the prebuilt-craft types each need systems the game does not have yet).

**Generation.** The generator is seeded from the game's seed, the round and the time, so tests reproduce it. It runs when offers fall below the target (the data's average of ten) and at most once a day, never beyond the Mission Control active limit counting active contracts only for acceptance; it picks a type by weight (the data's default 30, raised 12 on accepting, lowered 8 on declining, bounded 10 to 90; withdrawn offers lower it 1 or 2), checks the type's progress prerequisites, picks a body, a prestige and the parameters, scales the data's base rewards by prestige, body and agent mentality, picks an expiry between the type's minimum and maximum days and an agent, and refuses a duplicate of an offer or active contract. A guaranteed minimum rule offers at least two contracts when any type is eligible, and a cheat refreshes the list.

**Progress.** A small progress tree records milestones (launched, reached space, orbit of a body, flyby of a body, landed on a body, flag planted, splashed down, science from a body). It gates offers (a satellite only where the player has been in orbit, a flag only on a body reached) and pays one-time milestone rewards from the Progression block.

**Session wiring (`DemoFreePlaySession.Contracts`).** The session owns an optional engine (set by the host for a career game, like `Funds`), builds the observations in its step at the one-second cadence beside the crew log, forwards the science event, the flag, the recovery and the crew loss, spawns and removes a stranded person for a rescue through a host interface, exposes accept, decline and cancel with refusal text (the active limit, the type rules), the lists the screens read, and a reputation cheat and an offers refresh for the debug window. A contract that tests a part makes that part available in the editor while it is active (a one-line hook in `PartAvailability`). The engine raises notices (offered, accepted, parameter done, completed, failed, expired, withdrawn, milestone) on an event; turning them into messages is plan 422.

**Save and revert.** `career.json` gains `contracts` (the book), `reputationLog`, `launchReputation` and `launchContracts` (the book as at the launch). Reputation and contract progress earned in a flight go with a revert to launch `[OBS: confirm the original restores the launch-time state]`; offers and weights are part of the snapshot, so a revert does not re-roll the list. Old games read with no new fields.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Contracts/ContractsCatalogue.cs` | New | Typed read of Contracts.cfg, Agents.cfg, constructionContractParts.cfg |
| `data/Contracts/TestSubjectData.cs` | New | Typed read of the parts' ModuleTestSubject blocks |
| `sim/Career/ReputationAccount.cs`, `ReputationTuning.cs` | New | The value, its range, log, launch mark; tuning rows with source labels |
| `sim/Career/CareerRewards.cs` | New | The one reward function and its event and modifier seam |
| `sim/Career/CareerState.cs` | Modify | `contracts`, `reputationLog`, launch marks |
| `sim/Contracts/*.cs` | New | Model, tuning, progress tree, generator, engine, texts, observations and events |
| `sim/Presentation/DemoFreePlaySession.Contracts.cs` | New | Wiring, observations, rescue spawn, cheats |
| `sim/Presentation/DemoFreePlaySession.Crew.cs`, `Revert.cs`, `Remove.cs`, `ScienceRun.cs`, `Eva.cs` | Modify | Hooks: crew loss, launch mark and restore, recovery event, science event, flag |
| `sim/Career/TechRules.cs` | Modify | Contract-provided parts are available while their contract is active |
| `godot/Scripts/Ui/CrewCareerLink.cs`, `Ui/DebugWindow.cs` | Modify | Bind the engine for a career game; the debug cheats |
| `docs/36-contracts.md` | New | The data findings with counts and confidence labels |
| `docs/plans/career/README.md`, `08-reputation.md`, `09-contracts-engine.md`, `docs/00-project-plan.md` | Modify | Mark steps, record evidence |
| `tests/Periapsis.Data.Tests/Contracts421Tests.cs`, `tests/Periapsis.Sim.Tests/Contracts421*Tests.cs` | New | Corpus counts, rules, generator, parameters, rewards, round trip |

## Implementation Order

1. Data catalogues and the corpus tests; write `docs/36` from the counts.
2. Reputation account, tuning rows, reward pipeline; unit tests.
3. Contract model, progress tree, texts.
4. Generator; reproducibility and gating tests.
5. Engine: state machine, parameters, deadlines, rewards, weights; tests on simulated events.
6. Save round trip and revert snapshot.
7. Session wiring and the Godot binding; a session-level test with a real session.
8. Debug cheats, docs, roadmap marks, full test run.

## Verification

- Corpus: 19 types, 20 settings, 13/11/8/5 request rows, 27 agents, 17 construction parts, 75 test-subject parts, zero problems; every dictionary key a template uses resolves.
- Rules: reputation add, clamp, multipliers, log, launch restore; crew death versus missing; rewards hand-computed with fixed multipliers; milestone paid once.
- Generator: same seed gives the same offers; a different round differs; gating (no satellite before an orbit, no off-world test before the body is reached); the cap; the minimum; no duplicates.
- Engine: for each parameter kind a world and an event stream that completes, fails and expires it; advance paid on accept, failure penalty, cancel penalty, decline weight change, deadline under warp-sized jumps.
- Save: a book with every state round-trips through JSON and reads equal; a revert puts reputation and contracts back.
- Session: a real session in career mode accepts a contract and completes it from simulated events; sandbox has none.
- Regression: full `dotnet test`, both `sim/` targets, `godot/` build.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The generator, prestige and body scaling are observation-led and cannot be exact | Medium | Every such value is a labelled tuning row; plausible and bounded, never empty (minimum rule and a refresh cheat) |
| Test-part constraints are read from data but their exact semantics (the environment variants) are not documented | Medium | Evaluated as all-applicable-constraints-hold at activation, labelled `[H]`; owner item |
| A rescue spawns an outside-vessel person, not a pod | Low | Matches what the install can supply; owner item |
| Per-second observation of every vessel | Low | One-second cadence, work only while a contract needs it |
| Reputation reverts with a flight | Low | Same pattern as funds; labelled `[OBS]` |

## Owner observations needed

Reputation range and start; the gain or loss of a crew death; one mid-game reward at two reputation levels; offer count at the first Mission Control level; whether test-part contracts offer unresearched parts; what a milestone pays at home and at another body; whether revert restores contract progress; how prestige is chosen; the decline penalty (the difficulty option exists, its size does not).

## Future Enhancements

1. The remaining contract types (surveys, stations, outposts, tours, asteroids, rover and repair craft from the prebuilt folders).
2. Strategies modifying rewards through the pipeline (step 12).
3. Records (distance, depth and speed records from the Progression block).
