# 1829: FAR's stress template list is empty under the native host

**Status:** not fixed. Branch `1829-far-stress` (based on `1824-far-climb`). Diagnosis only; no stand-in fix and no unit test yet.

## Reproduction

`-harness launch` with `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, the install `KSP-modtest` (not copied), and every non-stock
GameData folder, plus `ModuleManager.4.2.3.dll`. The file is needed: without it the native host holds back KSPCommunityFixes and
FerramAerospaceResearch ("needs ModuleManager, which is not installed"), and FAR never runs, so no stress exception appears.

| run | setup | mod exceptions |
|---|---|---|
| 1 | folders only | 270, FAR not loaded |
| 2 | folders + `ModuleManager.4.2.3.dll` | 421; `ArgumentOutOfRangeException` 70 x `FARAeroPartModule.Start` via `FARAeroStress.DetermineStressTemplate` |
| 3 | as 2, digest added to the harness report | 421; digest: 40 x `ArgumentOutOfRangeException` at `FARAeroStress.DetermineStressTemplate`, near `(own field) StressTemplates` |

The digest's `near` member is the static field `StressTemplates` of `FARAeroStress`: the method reads that list and indexes it.

## Finding

A reflection probe (temporary, reverted) read `FARAeroStress.StressTemplates` at report time: **count 0**. The stand-in's
`DatabaseConfigs("FARAeroStress")` hook returned **1** node at the same moment (the `FARAeroStress.cfg` top node, which parses).
So FAR's list is empty although the config is available. Most likely FAR fills the list once, before the native world (and
its database hook) exists, and never fills it again. Not confirmed: the timing of FAR's static initialisation was not traced.

## Open

- Trace when `FARAeroStress.StressTemplates` is first filled (before or after `NativeWorld` is created by `EnsureWorld`).
- Fix the load order or the stand-in so the list holds the seven templates of `FARAeroStress.cfg` when the stress code runs.
- Unit test: a stand-in test that loads FAR and asserts the template list is non-empty (install-backed).
- Exception count before 421, after: to be measured.
