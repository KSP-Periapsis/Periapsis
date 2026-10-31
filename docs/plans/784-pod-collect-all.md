# 784 - "Collect All" on a crewed pod

**Status:** done. Closes the backlog stub `pod-collect-all` (owner idea, 2026-10-23). Plan 673 had closed an earlier copy because the original has none.

## Design (owner design choice, not the original's)

The install's pods state `evaOnlyStorage = True` and no `showStatus`, so the original gives a pod no "Collect All" (plans 568, 569). Here a pod
that holds crew offers it, because the crew carry the data over:

- Listed on a container part (not `showStatus`) only when a person sits in that very part; an empty pod shows no button, a refusal names the crew.
- Gate: the Astronaut Complex level whose `eva` limit is not false. Greyed below it, naming it ("Needs Astronaut Complex level 2"). [H]: the stub's
  example level, not install data. A game without building levels (sandbox) is never gated. Unlike going outside, no home-surface exception.
- Gathering is the plan 568 routine (`CollectAllCandidates`, duplicates dropped, all results incl. other containers' as plan 598). The experiment
  storage unit is unchanged (no crew, no level).

## Change

`DemoFreePlaySession.ScienceRun.cs`: `PodCollectAllRefusal`, `CollectAllRefusal` and the part action use it. Tests in `Science568Tests`
(empty pod; crewed pod gated at level 1, works at level 2). Stub and README row deleted.
