# Career 09: contracts, the engine

**Size:** XL (split into plans per group below). **Depends on:** 02, 06, 08. **Ships:** contract generation, parameters, checking against play, deadlines, rewards and penalties, all headless and tested; step 10 gives the UI.

## Goal

The game offers contracts, the player accepts some, the simulation checks their parameters while playing, completing pays out funds, science and reputation, and failing or expiring costs. Contract types are data; the engine is generic.

## What exists to build on

The `CareerEvent` bus (README), funds (02), science events (05, 06), reputation (08), crew roster, vessel list and situations (`OrbitSituation`, step 04), the `World` per-frame hooks for vessel state, and prebuilt craft files under `GameData/Squad/Contracts/PrebuiltCraft` (48 craft, `docs/01`) used by rescue and rescue-like contracts.

## Data to decode

- **Contract type definitions.** In the original the contract types are compiled code, not cfgs, so the data is mostly **not in the install** except: the prebuilt craft (`PrebuiltCraft`), the localised text templates (the dictionary; find the contract titles, synopses, completion messages and parameter strings with `@` placeholders), the per-body strings and the `StoryDefs`. Document in a spec what is found (census of dictionary keys per contract type, counts with denominators). Everything else is `[OBS]`: the generator rules below are specified from observation, and the first plan is a **catalogue of observed contract types** with owner screenshots.
- Types to cover, in order of value: **Explore** (reach a body, orbit it, land, return), **Orbit** and **Survey** (record a situation or a biome), **Test** (activate a part in a given situation: "test part X at altitude/speed"), **Satellite** (orbit with given elements and a part), **Rescue** (a stranded vessel from the prebuilt craft), **Station** and **Base**, **Plant flag**, **Science collection** (return or transmit a subject). Start with 4 (Explore, Test, Satellite, Plant flag) in the first plan.
- Parameters: reach situation, orbit with elements/period, crew count, mass, part list, return home, with a **deadline**, a funds / science / reputation reward each for advance, completion, and failure (penalty).
- Reward scaling with reputation and difficulty multipliers; offer count by Mission Control level (step 03); rule that offered contracts rotate.

## New shared sim rules

- `ContractType` (data row: id, title key, parameter list template, reward table, weight, prerequisites like "have reached orbit", min reputation, mission control level), `ContractGenerator` (seeded random from game seed and time, so reproducible in tests; produces offers up to a limit, refreshing on a schedule), `Contract` instance (state: offered, active, complete, failed, expired, declined), `ContractParameter` (state and a `Check(world event)` method).
- Prerequisite discovery: the generator only offers what the player has done the enabling things for (has orbited, has a vessel on a body): a small `ProgressTree` of milestones (first launch, reached space, orbit, moon landing, ...), each milestone also awards a one-time funds, science and reputation reward when first achieved (a standard feature of the original **[OBS values]**).
- Checking: parameter checks subscribe to events (vessel situation change, part activated, experiment, crew change, landing, docking) so no per-frame work.
- Deadlines on UT; time warp and a `ContractExpired` event; the maximum active contracts by building level.
- Accept (advance payment), decline (an offered contract simply disappears), cancel (penalty), complete (auto-complete on conditions met except where the original needs a manual step), fail.
- Reward application via the shared reward function so strategies (12) can adjust.

## UI

Step 10.

## Save format

`career.json`: `contracts` list of {id, typeId, state, seed, parameters with state and target values, deadline, rewards, accepted time}; `milestones`; the generator seed. Revert restores contract progress to launch time.

## Verification

Unit: for each type, a hand-built world and event stream that completes, fails, expires (state machine tests); generator reproducibility with a seed, offer cap, prerequisite gating; reward arithmetic (fixed multiplier and reputation). Harness: scripted scenario for Explore: launch, reach space, the contract completes, funds and reputation change as expected; a deadline expiry under time warp.

## Risks

Largest in the roadmap. The generator is observation-led and can never be exact; aim for plausible and well-bounded, not identical. A mis-tuned generator can leave a game with nothing to do: keep a guaranteed minimum offers rule and a cheat to refresh. Split into 3 plans: framework plus Explore/Plant flag; Test/Orbit/Satellite; Rescue/Station/Base.

## Owner observations needed

A catalogue of contract types seen in the first hour of a game with reward values at two reputation levels; parameter text; offer count per Mission Control level; milestone reward table; deadline lengths and failure penalties.
