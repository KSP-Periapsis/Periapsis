# 418 - task: one result per science subject aboard

1. `HeldSubject` (scan the vessel's science states), `DuplicateMessage`; refuse in `ExperimentRunRefusal` after the situation check.
2. `ContainerCannotTake` takes a `sameVessel` flag and refuses a subject the receiving vessel holds; same-vessel moves pass true; `StoreCarriedData` reports the first refusal.
3. Dialog Keep from inside a crewed part with a container moves the result into it and frees the experiment.
4. `FindBoardTarget` refuses a craft that already holds a carried subject.
5. `Science418Tests`; `docs/33` and `docs/00-project-plan.md` notes.

Acceptance: `Science405*`/`Science418*` pass with `PERIAPSIS_KSP_INSTALL` set; full suite green; all-target builds.
