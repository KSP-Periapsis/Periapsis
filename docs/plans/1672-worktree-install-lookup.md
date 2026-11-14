# 1672: install-backed tests in a worktree find the reference install, not a sibling copy

**Status:** done.

## Problem

`ChuteWobble329Tests` failed 6 of 6 in every agent worktree under `C:\tmp` (plans 1669, 1670, 1672's own repro):
`FileNotFoundException` for `PartDatabase.cfg` in `C:\tmp\periapsis-tests\run-*\periapsis-stock-view\<key>\`.
It passed in the main checkout and with `PERIAPSIS_KSP_INSTALL` set.

Cause: with no variable set, `KspCorpus.LocateReal` walks up from the test binary and, at every level, accepts any
sub-folder that looks like an install. From `C:\tmp\wNNNN` that scanned the siblings in `C:\tmp`, where other agents
keep copies of a modded install (`mc1673`, `modcorpus-copy*`). The first one found (`mc1673`) has mods (so a stock view
was built of it) and no `PartDatabase.cfg`. Not a regression of plan 1632; the copies appeared in `C:\tmp`.

`SolarPanelShadeTests.One_measurement_on_a_600_part_craft_costs_well_under_a_millisecond_per_cast_set` failed 3 of 3
on an idle machine when run alone: the box build read 1.8 to 3.1 ms against a 2.0 ms limit, because the test warmed up
`Compute` but not `SolarPanelShade.BuildBoxes` (its first 30 calls are tier-0 code inside the timed loop).

## Change

- `tests/Periapsis.Data.Tests/KspCorpus.cs`: a linked git worktree (`.git` is a file `gitdir: <main>/.git/worktrees/<name>`)
  walks from its main checkout (`MainCheckoutOf`), so it finds the install next to the main repository.
- `tests/Directory.Build.targets`: the "no reference install" note follows the same rule.
- `tests/Periapsis.Sim.Tests/SolarPanelShadeTests.cs`: 40 warm-up calls of `BuildBoxes` before its stopwatch; limit unchanged.

## Outcome

- Repro (worktree `C:\tmp\w1672`, no variables): `ChuteWobble329Tests` 0/6 before, 6/6 after; the "no reference install"
  note no longer prints there.
- `SolarPanelShadeTests` run alone: 3 of 3 failed before; 5 of 5 passed after (box build 1.18 to 1.84 ms). The margin
  under 2 ms is thin; a loaded machine can still trip it (the cost of `BuildBoxes`, about 2.5 us a part, is the lever).
- Full Sim project on the branch base with the install: 6993 passed, 4 skipped. Quick tier: two `Passed!` lines. 0 warnings.
