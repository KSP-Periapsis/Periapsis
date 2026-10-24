# 598 - Collect All takes results stored in a pod

**Status:** done. **Owner report:** 2026-10-24 ("Collect All on a storage unit says I do not have any data on the craft, but I have an EVA report in the pod").

## Problem

Plan 568 gathered another container's results only when `TransferAllowed` held: the source container states `canTransferInVessel` and the target
`canBeTransferredToInVessel`. The command pods state neither key (only the experiment storage unit does), so an EVA report stored in a pod was never a candidate and
the action answered "no data elsewhere on the craft".

## Decision

- The collect action takes every result any other container holds. The transfer keys gate only the single-result transfer (`TransferStoredData`), as before.
- Experiment results still need `dataIsCollectable` (the pod's crew report and thermometers are gathered; a non-collectable result stays in its instrument).
- When nothing can be gathered but non-collectable results exist, the reason names how many stay in their instrument.

## Change

- `DemoFreePlaySession.ScienceRun.cs`: `CollectAllCandidates` (no key test for containers), `CollectAllRefusal` (skipped count in the reason).
- Test: `Science568Tests.Install_collect_all_takes_a_result_stored_in_a_pod_without_transfer_keys`.

## Outcome

`Science568Tests`, `Science405Tests`, `Science418Tests`: 24 of 24 pass with the install present. A pod holding a stored result plus a thermometer result: both land in the storage unit,
the pod's container is empty.
