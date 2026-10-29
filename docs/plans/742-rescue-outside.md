# 742 - Rescued people are outside, or in a crewed part with a hatch; never in a cockpit

**Status:** implemented. **Owner design decision, 2026-10-29 (an improvement on the original, which stranded people inside cockpits and capsules):** a rescue contract's person is
floating alone outside (an EVA vessel), or sits in a crewed part that is not a cockpit/capsule/pod and has a usable EVA hatch. Correction the same day: some rescues stay inside a part, but only such a part.

## What the code did

Plan 644 and 609 already put a rescued person outside (`SpawnStrandedPerson`, an EVA vessel); no rescue sat in a cockpit. The compound variant strands a part beside the person outside. This plan adds the
inside form with the owner's pool rule.

## Change

- `ContractParameter.PartName` on a `RescuePerson` parameter names the part the person sits in; null (every contract saved before, and the compound variant) means outside, so saves load unchanged.
- `ContractWorldInfo.RescueCabins` (pool) and `IContractHost.SpawnStrandedCabin`; `MakePersonRescue` draws outside or cabin (50/50 when the pool is not empty; no extra draw when it is empty).
- `DemoFreePlaySession.IsRescueCabin`: seats > 0, no `ModuleCommand` (no pod or cockpit), name not a cockpit, and the model has the EVA hatch `GoEva` steps out of (`AirlocksByPartName`, the table `HatchPoint`
  reads). A lone part has no neighbour that could block the hatch.
- The cabin craft is a one-part craft in orbit with the person seated (`Assigned`); cancelling or failing removes the craft and the generated person.
- Contract texts: none say the person is in a capsule (checked `ContractTexts`); unchanged. Recovering a part (no person) is unchanged.
- Orbit only: a person rescue has never been on a surface; not added.

## Evidence

`Contracts742Tests`: seeds 1..400 with a pool give 186 outside and 214 in a cabin, every cabin from the pool; without a pool 0 cabins. Install pool: 5 of 516 parts (crewCabin, MK1CrewCabin, mk3CrewCabin,
Large_Crewed_Lab, mk2CrewCabin), each with seats, a hatch and no `ModuleCommand`.
