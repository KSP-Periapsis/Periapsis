# 513: every staged part reaches the part-test hook

**Fixes:** owner report 2026-10-22 (a part test of a stack separator still does not complete after plan 507).

## Problem

Plan 507 judged a part test at activation only for decoupler-type parts (`NoteDecouplersFiring`, called just before the split). Engines, parachutes and fairings were left to the polled check, which needs the part in the vessel's activated set; a fairing whose craft carries no shell data never enters it.

## Diagnosis

A stack separator is the same module as the pylon (`ModuleDecouple`, omni flag only) and takes the same staging and split path, so the cause was not found in a module difference. Through the whole session (pad session, staging press, split, contract clock) all four stock separators and all 54 stage-tested stock parts complete a landed test on the pad, with the craft's part names written both as `Separator_0` and as KSP writes them (`Separator.0`), alone in a stage or in the stage of an engine. The one class that did not complete was the three fairings (no shell in a minimal craft). A separator report that still fails in the game after this plan needs the contract panel's detail line ("activated, but ...", or "not activated").

## Change

- `DemoFreePlaySession.NoteStagedPartsFiring`: at the start of a staging press, every part of the fired stage that staging acts on (engine, parachute, fairing, decoupler/separator/clamp, any stage-action module) is judged by `ContractEngine.OnPartsActivated` on the vessel as it stands, before the stage changes anything. Replaces the decoupler-only call in the staging block ("decouple here" keeps its own call).

## Outcome

`PartTestStaging513Tests`: a synthetic and the install's stack separator complete a landed test staged on the pad, a landed test does not count when the separator is staged in orbit while an orbiting one does, and every one of the 54 stage-tested stock parts completes its landed test when staged on the pad (fairings failed before the change). Contracts tests plus these: 136 passed. A staged separator in the Flying situation was not run through a live ascent (the orbit case covers the non-pad path). Full suite and harness not run.
