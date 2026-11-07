# 1549 task

- [x] `EvaCameraBeforeLadder` default false (`DemoFreePlaySession.Ladder.cs`); `EvaCheck.cs` no longer sets it; `rescue` script checks alignment after letting go.
- [x] `EvaLadderSituation520Tests` asserts the default; plan 1547 Outcome updated.
- [x] `DiscardFlownCraftForRevert` + call in `Boot.Vessels.cs` `RevertToLaunchNow` (no-record branch); test in `LaunchKeepsOtherVesselsTests`.
- [x] Known-bugs bullet removed.
- [x] Harness: `-eva-script rescue` (held, then 0.2 deg after release), `-harness report` (revert ok).
