# Career mode: implementation roadmap

Planning only. No code. Each step below is a stub in the sense of [`../godot/README.md`](../godot/README.md): when one is picked up it gets the next plan number, moves to `docs/plans/NNN-career-<slug>.md` with a task doc, per [`../how-to-implement-a-plan.md`](../how-to-implement-a-plan.md), and its section here is replaced by a link. Godot is the only head developed (ADR-017); shared rules go in `sim/` and `data/`, presentation in `godot/`.

Default stance: **follow the original game's behaviour.** Data comes from the install's bytes (clean-room, `docs/04-specification-standard.md`). Behaviour observable only in play is marked **[OBS]**: it needs an owner observation record in `docs/observations/` before it is `[C]`. Until then a value is `[H]` and lives in one tuning table so it can be corrected without code changes. No trademarks in project text (`docs/06-terminology.md`).

## What exists today

- `GameInfo.Mode` (`game.json`, "Sandbox" default), `GameFolder.CreateGame(name, mode)`, `GameModeRules` (one rule: crew of a gone vessel return at once in sandbox, go missing for `CrewRoster.RespawnDelaySeconds` otherwise; plan 344). New-game UI exists (plan 310 added the facility tier, plan 350 the flag).
- `GameInfo.FacilityTier`: one tier for every building (1-3, default 3). `docs/17` has the facility prefabs per tier; plan 252 built the tier switch. Plan 417 gives each building its own level in career (`CareerState.FacilityLevels`); sandbox and science keep this tier.
- `CrewRoster` / `CrewMember` (roles Pilot, Engineer, Scientist, Tourist; statuses incl. Available and Missing), `LaunchCrew`, `EditorCrewAssignment`, crew portraits (plan 352).
- Part catalogue (`data/Parts`, `PartDefinition`) and variants with a cost delta (`PartVariantsData`). Part cfgs carry `cost`, `entryCost`, `TechRequired`, `category`. **First task of steps 02 and 07: confirm each is parsed and exposed by `PartDefinition`.**
- `DemoFreePlaySession.Biome` (`BiomeLookup`, refreshed every 250 ms; `docs/14` section 7.22 decodes the biome map) and `OrbitSituation`.
- Install files under `GameData/Squad/Resources`: `ScienceDefs.cfg`, `TechTree.cfg`, `StoryDefs.cfg` (listed in `docs/25` section 5), `GameData/Squad/Contracts` (prebuilt craft, `docs/01`). `ModuleScienceExperiment` (40 parts, 64 instances, no EC cost, `docs/22` section 4), `ModuleScienceConverter` and `ModuleScienceLab` on the lab part (`docs/22` section 3.6).
- **Not yet decoded:** tech tree nodes, contract definitions, strategy definitions, facility upgrade tables, crew trait data, difficulty presets. Each step names what it decodes and where the bytes are expected. **Locate before assuming** (the `docs/05` method). Some of these may live in compiled assets rather than cfgs; then the step records what it found as `[C]` and the rest as `[OBS]` or `[H]`.
- Known gaps from `known-bugs.md` that touch this work: tier 1 and 2 runway stand-off (the sim uses the tier-3 strip). Fixed by plan 417 (step 03): a runway launch starts on the strip of the levels the pad and runway stand at.

## Ordering

Steps are independently shippable: after each, the game runs, sandbox is unchanged, and career or science mode is coherent (a system not built yet is simply absent, not broken). Sandbox never gains any of these systems.

| # | Step | Matters in | Size | Depends on |
|---|---|---|---|---|
| 01 | [Game modes and difficulty options](01-modes-and-difficulty.md) **(done: plan 402)** | all | M | none |
| 02 | [Funds: costs, launch, recovery](02-funds.md) **(done: plan 415)** | career | L | 01 |
| 03 | [Facility upgrades and their limits](03-facilities.md) **(done: plan 417; the limit figures are an owner observation, none recorded)** | career | L | 01, 02 |
| 04 | [Science definitions, situations and biomes](04-science-definitions.md) **(done: plan 404)** | science, career | M | 01 |
| 05 | [Experiments: collect, transmit, recover](05-science-collection.md) **(done: plan 405)** | science, career | L | 04 |
| 06 | [Science points, diminishing returns, R&D archive](06-science-archive.md) **(done: plan 406)** | science, career | M | 05 |
| 07 | [The tech tree](07-tech-tree.md) **(done: plan 407)** | science, career | L | 06 (03 for the R&D level gate) |
| 08 | [Reputation](08-reputation.md) **(done: plan 421; the value in the top bar is plan 422, its trend arrow plan 426)** | career | S | 02 |
| 09 | [Contracts: offers, parameters, rewards](09-contracts-engine.md) **(done: plan 421; Flag, Test, Satellite, Science, rescue and milestones, plan 426 adds Survey, Station, Base and Tour; ISRU, Grand, asteroids and comets, rover, repair and orbital construction and part recovery are read and not offered, `docs/36` section 9.1 says what each needs; values in `docs/36` sections 6 and 9.6 are stand-ins)** | career | XL | 02, 06, 08 |
| 10 | [Mission Control UI and contract tracking](10-mission-control-ui.md) **(done: plan 422; plan 426 adds the orbit and waypoint markers in the map, the tracking station and the flight view, the reputation trend arrow and the agency logos)** | career | L | 09 |
| 11 | [Crew: hiring, experience, traits](11-crew.md) **(done: plan 408)** | career, traits also science | L | 02, 03 |
| 12 | [Strategies (Administration)](12-strategies.md) **(done: plan 424; the 11 strategies and 4 departments are the install's, the readings of docs/37 section 4 are labelled and await owner observation)** | career | M | 02, 06, 08, 03 |
| 13 | [Career UI in the hub and in flight](13-career-ui.md) **(done: plan 427; the career bar, toasts, the editor strip and cost note, the window pass; not built: hub notification pips, the flight report's launch and net lines, the in-game difficulty page, the debug cheats by mode)** | career | M | final pass, last |

Steps 04-07 are the first complete deliverable: after 07 the science mode is playable end to end. Steps 02, 03 and 08 touch disjoint files from 04-06, so separate agents can run them in parallel (max 3 worktrees, per the standing rule). 09 is the largest risk and is split from its UI (10) so the engine is unit-tested headless first.

Size: S about a day, M 2-4 days, L about a week, XL several plans.

## Cross-cutting rules (every step)

1. **One data table per decoded source.** Everything decoded from the install lands in `data/` as a typed catalogue (`ScienceDefs`, `TechTree`, `ContractTypes`, `Strategies`, `FacilityLevels`, `CrewTraits`, `DifficultyPresets`), read from the install at runtime, never baked in. Values only observable in play sit in a separate tuning file with a `Source` column (the `RotationPeriods` pattern from the known-bugs rotation entry): `[H]` until an observation record cites them.
2. **Rules in `sim/`, state in one `CareerState`.** A `sim/Career/CareerState` (funds, reputation, science, unlocked nodes, experiment archive, contracts, strategies, facility levels, hired crew) owned by the game; the `World` and session call rule functions with it. Mode checks go through `GameModeRules` (extend it; never scatter `Mode == "Career"`).
3. **Save format.** `game.json` stays version 3. Career data goes in a new versioned `career.json` beside it (missing file = sandbox defaults), not in each save point. Reverting a flight (`RevertRecord`) must say what reverts: funds, science, reputation and contract progress earned in a flight revert with it **[OBS: confirm the original restores the launch-time state]**. Each step that adds a field states its revert behaviour. Old and sandbox games read with no `career.json`.
4. **Events, not polling.** Funds, science and reputation changes are `CareerEvent`s that contracts, strategies and UI subscribe to. One function computes each reward so strategies can modify it later (step 12).
5. **Debug cheats.** The existing debug window gets mode-aware cheats (add funds, science, reputation; unlock all) as each step lands. They are also the harness's scenario setup.
6. **Verification pattern.** Each step: unit tests whose answers are known without the code (hand-computed rewards), a Godot harness scenario driven from player inputs, and both window sizes (1600x900, 1280x720) for any new panel. Harness runs use a temp saves root (AGENTS.md hard rule).
7. **Gating is a filter, not a fork.** The editor, the part catalogue query and launch validation each take one `PartAvailability` predicate from the career state; sandbox's is always true.

## Out of scope

Multiplayer; expansion-pack contracts and parts; story or tutorial scenarios (`StoryDefs`); a mod loader for contracts (design the catalogues so a mod could add rows, per `docs/12`); asteroid and comet contract types until asteroids exist; Unity.

## Owner observations needed (collected)

New-game difficulty presets; starting funds, science and reputation per mode; launch cost and recovery formula; science return per experiment and situation; the diminishing-returns curve; tech node costs if not in the data; contract offer counts and reward scaling; reputation gain and loss values; hire cost progression; strategy effect numbers; facility upgrade costs and limits where not in the data. Each is listed again in the step that needs it.
