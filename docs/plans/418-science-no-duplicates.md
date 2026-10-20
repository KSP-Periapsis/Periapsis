# 418-science-no-duplicates.md - One result per science subject aboard a vessel

**Status:** DONE (2026-10-20). Godot head (Unity frozen); the rule is in `sim/`. **Branch:** `418-science-dupes`. Builds on plan 405 (collection), 406 (ledger) and 412 (crew report from the Crew window).

## Goal

Close the original game's exploit: run a crew report, go outside, store it in a container, board, run another crew report, repeat, and stack identical reports. **Owner design choice (2026-10-20), an improvement on the original:** a vessel (every container and experiment module together; a person outside is a vessel of their own) holds at most one result per subject (experiment + body + situation + biome). A different situation or biome is a different subject and is allowed.

## Rules

- **Run refused** when the subject of the run is held anywhere on the vessel: "You already have a crew report from landed/LaunchPad aboard" (title, situation words, biome). Checked after the situation rules, so "not in this situation" wins.
- **Keep from inside a crewed part** (owner clarification, same day): the dialog's Keep moves the result into the part's own `ModuleScienceContainer` and frees the experiment at once, so the next report can run in a new situation or biome with no EVA. A part with no container, or no one in it, keeps today's behaviour: the module holds one result until it is dealt with.
- **Store, collect, take refused** when the receiving vessel already holds the subject (the message above); a store or collect-all moves what it can and leaves the rest. A move inside one vessel (transfer between containers, taking a module's data into a person's own container, filing into a lab) adds no second copy and is not checked.
- **Boarding refused** while the person carries a result the craft already holds; the person keeps it and may store or discard it first.
- **Module rules checked (owner, same day):** taking data (`collectable`) needs no scientist, whoever is outside; a rerunnable experiment (`rerunnable = True`: thermometer, barometer, crew report) is ready again as soon as its result leaves it, no reset; only resetting a non-rerunnable one (goo, Science Jr.) from outside needs a scientist ("needs a scientist"). Combined with the rules above: Keep-into-pod frees a rerunnable experiment, and a run is refused only for a held subject.
- This replaces the per-container `allowRepeatedSubjects` check (still read, no longer consulted: the vessel rule is stricter).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/DemoFreePlaySession.ScienceRun.cs` | Modify | `HeldSubject`, `DuplicateMessage`, run refusal, container check, Keep into the pod, first refusal reported by store |
| `sim/Presentation/DemoFreePlaySession.ScienceTransmit.cs`, `.Eva.cs` | Modify | Lab filing is a same-vessel move; boarding refuses a duplicate |
| `tests/Periapsis.Sim.Tests/Science418Tests.cs` | New | Keep-and-rerun sequence, EVA store/collect/board duplicates |
| `docs/33-science-data.md`, `docs/00-project-plan.md` | Modify | Rule recorded as an owner design choice |

## Verification

Keep in the pod then a same-subject run is refused and an orbit run is allowed (two stored); the EVA sequence (take, store, same-subject re-run on the person, store refused, collect-all leaves the pod's copy, boarding refused, allowed after discarding). Full `dotnet test Periapsis.sln`; `sim/` for all targets and `godot/` build.
