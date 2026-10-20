# Career 05: experiments, data, transmit and recover

**Status: DONE (2026-10-20), plan 405** ([`../405-career-05-science-collection.md`](../405-career-05-science-collection.md); spec [`../../33-science-data.md`](../../33-science-data.md) sections 9 to 13). Built: running experiments from a part's window and from action groups, the result dialog (Keep, Transmit, Reset, Discard, Lab, Take data, Move to), data held in experiment modules and containers, a person taking, storing and collecting data and carrying it aboard, transmitting packet by packet through the best antenna (EC per packet, the transmission scalar), recovery handing every result to the ledger once, a small `[P]` lab, and `collected / transmitted / recovered / lab` events through `IScienceLedger` (a stub until step 06) with `IScienceLink` as the comm network's hook. Not built: stage-stack triggers (0 of 36 experiment modules use staging), comm range, the original's craft-file `ScienceData` node (none in the install to census).

**Size:** L. **Depends on:** 04. **Ships:** running experiments on parts, holding the data in containers, transmitting it (instant value, no network yet) or recovering it with the vessel.

## Goal

The player runs an experiment from a part's window or the crew's EVA, gets a result dialog (result text, science value, Keep, Transmit, Reset, Lab) and the data sits in the vessel until it is recovered (full value) or transmitted (reduced value, EC cost). Crew can take data off one part to a command pod's container and reset experiments.

## What exists to build on

- Part actions and windows (plans 072, 245, 268), EVA (plan 285), the flight messages feed, `PartActions`, `ModuleScienceExperiment` data (step 04), the recover path (plan 334 and step 02), resource and EC consumption (plan 076).
- `ModuleScienceContainer` on command pods and a storage part **[count the parts; census]**, `ModuleScienceLab`.
- The transmit packet cost per antenna (`ModuleDataTransmitter`: `packetSize`, `packetInterval`, `packetResourceCost`, `docs/22` section 3.6) is for the comm network step (commnet 06); here a default instant transmit applies.

## Data to decode

- Module keys listed in step 04 plus: container `canBeTransferred`, `canBeCollected`, `storageRange`, and the experiment module's `evaOnlyStorage`, `interactionRange`, `usageReqMaskInternal`.
- **Transmission value scalar:** `xmitDataScalar` per experiment module (e.g. 0.5 or 1.0) is data; the labs' reset and process keys are in `docs/22`.
- Data amount (Mits): `baseValue x dataScale` per `ScienceDefs`.
- Science formula: `value = baseValue x situationMultiplier(body, situation) x recoveryMultiplier/ transmitMultiplier`, capped at `scienceCap`. The **recovered** value uses the body's `RecoveryValue`, the **transmitted** uses `xmitDataScalar` **[C from cfg for the scalar; formula composition [P], OBS to verify on three experiments]**.
- Result text: from `ScienceDefs` `RESULTS`, with the biome and situation key order (specific biome key first, then the situation default; `docs/14` section on the dictionary).

## New shared sim rules

- `ScienceData` (subject, amount, labBoost, transmit scalar, source part, title); `ExperimentRunner` (can run: situation allowed by the mask, atmosphere requirement, container capacity for a non-rerunnable, crew requirement, already holding the same subject).
- `ScienceContainer` on parts: holds a list of `ScienceData`, rules for transfer (crew by EVA, between pods), collect, discard, and the experiment's reset and rerun.
- `Transmit(data, antenna)`: an interface `IScienceTransmitter` with `Instant` implementation now; reduces by `xmitDataScalar`; the value is reported to step 06 as transmitted value; the data is removed from the container (transmitted data cannot be recovered), except a lab keeps a copy to process.
- Recover: `DemoFreePlaySession.Remove`/`Recover` collects all containers' data and hands it to step 06 as recovered value; the flight report lists them.
- Lab processing (`ModuleScienceLab`, `ModuleScienceConverter`): data in the lab is processed over time into extra science: simple rate rule from the cfg keys (`researchTime`, `scienceCap`, `dataProcessingMultiplier`, `scientistBonus`), `[P]`, with an EC draw (`docs/22`).
- Events: `ExperimentRun`, `DataTransmitted`, `DataRecovered`, for contracts (step 09).

## UI

Result dialog after a run (title, situation line, result text, the value in the status line, buttons Reset, Discard, Keep, Transmit, Lab); the part window gets "run experiment" and "review data" actions; the crew EVA menu gets "take data" and "reset"; the staging stack allows triggering an experiment (the original lets an experiment sit in a stage). A container's contents list in the part window with per-data transfer buttons. Flight messages for completed, transmitted and lost data.

## Save format

Vessel parts save `ScienceData` in the container module state (`ModuleScienceContainer`/`ModuleScienceExperiment` `ScienceData` child nodes, `subjectID`, `data`, `title`, `labBoost`, `xmit`). The key names are the same as the original's save (they appear in the install's stock saves: census them). Revert restores them with the vessel.

## Verification

Unit: can-run matrix for a few experiments over situations; subject id string matches the original's `experiment@Body Situation Biome` form (check against a stock save in the install); transmit reduces by the scalar; recovery hands over everything in all containers once. Harness: run an experiment on the pad, in flight low, and in orbit, verify distinct subjects; transmit and recover each and assert the values.

## Risks

Part modules do not mutate state today in a generic way: the module-state save/load of the existing `World` must support nested node children for `ScienceData`. Crew-required and EVA-only experiments need EVA data transfer that plan 285 has only partly. Result text lookups through the dictionary have fallback rules to copy exactly.

## Owner observations needed

Science value of three experiments at known situations (recover and transmit) to calibrate the formula; the lab's rate; whether data in a probe-only vessel can be retrieved by EVA.
