# Plan 1727: the part sweep fails at once when its craft is lost, and never passes with nothing launched

**Fixes:** the part sweep's false pass (`editor-part-mods -mods-part-sweep 1`). It reported `passed: true` with `launchedParts 0` and `partsSwept 0` when the craft was destroyed at launch, and waited silently for its 1500 s timeout when the command part was lost. The arm's own failure is recorded in `known-bugs.md` (not fixed here).

## Problem

Two ways the sweep hid a lost launch:

1. **Destroyed at launch.** The launch wait (`VesselCount >= 1`) passed, the launched-parts read found no part of the sweep, and every part row read "not on the launched vessel". Those rows were printed, not checked. `launchedParts 0` and `partsSwept 0` went into the report with `passed: true`.
2. **Command lost.** The session raises `FlightEndCause.CommandLost` (`DemoFreePlaySession.FlightRecord.cs`), but the sweep's per-press waits only looked at the part's window and readouts. The craft kept its vessel, the presses were refused or read nothing, and the scenario sat until `PartSweepTimeoutSeconds` (1500 s) without a word about why.

The session already keeps the reason in `DemoFreePlaySession.LastFlightEnd` (cause and the one-line message: "Impact at 15.3 m/s." or "The command part is gone; nobody can fly the craft."). The sweep never read it.

## Solution

- `PartSweepLostCraft()` (`EditorCheck.ModParts.cs`) is called every frame from `EditorCheck.Tick`, after the sweep's launch (`_partSweepWatch`, set in the launch press). When the flight has ended (`LastFlightEnd` not null, the flight not in the hub), it writes `flightEnd` into the report and fails the scenario at once with the flight's own message: "Craft destroyed" or "Command lost", then the message.
- A part of the sweep that is not on the launched vessel is a failure (`Check(false, ...)`), not only a row.
- A sweep whose launched vessel has no parts is a failure (`launchedParts 0`), so it never passes.
- The Near Future blanket arm is out of `PartSweepDefaults`. Its box meets the pad's cascade (see the known-bugs entry). It is still reachable with `-mods-part-list`, where it now fails fast.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` | Modify | The watch (`PartSweepLostCraft`, `_partSweepWatch`), the launch checks, the arm removed from the defaults. |
| `godot/Scripts/Harness/Editor/EditorCheck.cs` | Modify | One call in `Tick`: the watch runs every frame. |
| `docs/plans/known-bugs.md` | Modify | The arm entry (open, measured in this plan). No other entry changed. |
| `docs/plans/1727-part-sweep-launch-loss.md` | New | This plan. |
| `docs/plans/1727-part-sweep-launch-loss-task.md` | New | Task document. |

## Verification

Measured on this branch (build 90f5b3e6 plus this plan), modded copy with the stock `PartDatabase.cfg`:

- Arm named (`-mods-part-list`, 13 parts): passed, 15 parts launched, 13 of 13 pressed, 0 failures, about 5 min 40 s. The craft was not destroyed, so the fail-fast path did not run.
- Arm named, `PartDatabase.cfg` moved aside in the copy: passed, same counts, about 5 min 40 s. Not destroyed either.
- Defaults (no arm, 12 parts): passed, 14 parts launched, 12 pressed, 0 failures, about 5 min 30 s.

So the arm's loss at launch is not reproduced on this branch, and the known-bugs entry's "still destroys" claim is in doubt. The fail-fast path is therefore not exercised by a real loss; it is checked only by the build and by reading the code.

- Harness, arm named (`-mods-part-list` with the arm and the other defaults): the scenario must fail with the flight's reason within seconds of the launch, not at the timeout. Time to verdict and the report's `flightEnd` are recorded.
- Harness, defaults (no arm): the sweep passes, with `launchedParts` equal to the parts placed, and the presses recorded.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) and the Godot build with no new warnings.

## Risk / Trade-offs

- A flight that ends for a reason other than the sweep's craft (none is expected: the sweep's craft is the only vessel) would fail the sweep. That is the intent.
- The arm leaves the default sweep, so the default sweep covers one part less. The arm's own failure is in known-bugs.

## Future Enhancements (optional)

- Fix the arm's pad cascade (the box corners of a hull that does not fill its box), then put the arm back in the defaults.
