# Plan 2149: KIS detach turned the whole craft; attach to an anchor turned the anchor

**Status:** fixed and measured on branch `2149-kis-attach-rotation` (from `experimental-native-modssupport`). Not pushed.

## Problem

Owner's reports (2026-12-02):

1. Using KIS to detach a part rotated the whole craft about 90 degrees, so it lay on its side.
2. Attaching a part to a KAS/KIS anchor (ground anchor) gave the anchor a random rotation of at least 90 degrees.

Plan 2143 tried the attach and measured no target turn: its setup never cut a part off a vessel that was not the controlled one.

## Reproduction (harness `kis-attach`, copy of the owner's `modtest` quicksave, person on foot, landed craft `test` of 5 parts)

New flags: `-kis-detach-only` (KIS detach click on `KAS.TJ1`, hanging on the craft), `-kis-ground-hand -kis-place` (the CB1 anchor placed on the ground from the cargo container, as a vessel of its own), `-kis-detach-first` (detach the part, then grab it and attach it to the anchor), `-kis-detach-after` (detach it from the anchor again). `DumpSim` now writes `*.vesselTurns`: every vessel's attitude and the angle in degrees it has turned since the first dump.

Before the fix (run r2, `-kis-detach-only`): after the detach click the craft `test` had turned **89.7 deg**, and the new piece (the part) carried the person's attitude instead of the craft's.

## Cause

`PartActions.SplitAtParts` (the split every decoupling goes through, a stage's and a mod's `Part.decouple`) began with `World.SetAttitude(vesselIndex, EffectiveAttitude)`. `EffectiveAttitude` is the controlled vessel's live attitude. For any other vessel (a landed craft that a mod cuts a part from while the person on foot is controlled) this wrote the person's attitude into the craft's world record before the split read it. The craft turned to the person's attitude, and the piece took the same.

An anchor that carries an attached part is the same vessel kind: cutting the part off it (KIS detach, or KIS's own decouple when a grab takes the part off the anchor) turned the anchor to the person's attitude, so the angle depends on how the person stands (the "random" rotation).

## Fix

`PartActions.SyncSplitAttitude`: the controlled vessel keeps `EffectiveAttitude`; every other vessel keeps its own attitude, where it stands now (`PoseNow`, the same read the couple path uses).

## Tests

`tests/Periapsis.Sim.Tests/SplitOtherVesselAttitudeTests.cs`: splitting a part off a non-controlled vessel that lies at a different attitude from the controlled one leaves it and the piece at its own attitude; the negative control (the controlled vessel's own split) still uses its live attitude.

## Outcome (degrees turned, harness)

| Step | Before | After |
|---|---|---|
| craft `test` after KIS detach of `KAS.TJ1` (r2 / r3) | 89.7 | 0.0 |
| piece (debris) attitude against the craft's | person's | 0.0 |
| anchor after the part is attached to it (r10) | 0.0 | 0.0 |
| anchor after KIS detach of the part from the anchor (r12 / r11) | see below | 0.0 |

The attach click itself (couple path, `MergeVesselsAtJoin`) turned nothing in this setup.

## Measured (runs under `C:\tmp\w2149-runs`, harness JSON `*.vesselTurns`)

Bug 1, craft cut by KIS detach (`-kis-detach-only`): craft `test` 89.7 deg before (r2), 0.0 deg after (r3); the piece's attitude equals the craft's after.

Bug 2, anchor (`-kis-ground-hand -kis-place -kis-detach-first -kis-tool -kis-detach-after`): the part is detached from the craft, grabbed, attached to the placed CB1 anchor, then detached from the anchor again with KIS.

| Step | Before the fix (r12) | After (r11) |
|---|---|---|
| craft after the first detach | 89.7 | 0.0 |
| anchor after the part is attached | 0.0 | 0.0 |
| anchor after KIS detaches the part from it | **175.4** | 0.0 |

So the attach click itself turns nothing; what turned the anchor was cutting a part off it (the person's attitude written into the anchor's record), which is the same one-line cause as bug 1.

PNGs: `C:\tmp\w2149-runs\r2\7-after-detach-click.png` (before, craft on its side), `C:\tmp\w2149-runs\r3\7-after-detach-click.png` (after), `C:\tmp\w2149-runs\r12\` and `C:\tmp\w2149-runs\r11\` (`p1-placed.png`, `8-after-detach-3s.png`).

## Checks

Quick tier and builds: see the hand-back (three `Passed!` lines, 0 warnings). Negative control: with `SyncSplitAttitude` made to write the controlled vessel's attitude for every vessel again, `SplitOtherVesselAttitudeTests` fails (1 of 2) and the harness shows the 89.7 and 175.4 deg turns above.

## Harness changes (kept)

`KisAttachCheck`: `DumpSim` writes `vesselTurns` and `primaryEffectiveAttitude`; flags `-kis-detach-only`, `-kis-place`, `-kis-detach-first`, `-kis-detach-after` (the ground-hand phase's scripted pointer is replaced by `Arm()` and its KIS windows are closed before the grab, or the click lands on a window).
