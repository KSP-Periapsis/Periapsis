# 1407: Undock at a docking port does nothing

**Status:** done. **Branch:** `1407-undock-regression`.

## Problem

Owner (2026-11-02, stock game): right-click the docking port, press Undock, nothing happens (no message, no separation).

## Diagnosis

Not a regression in the action path: `GetAvailableActions`/`ExecuteAction` route `UndockHere` to `UndockAtPart` unchanged by plans 1390 to 1403, and the stock ports still carry an undock impulse (install test below). The `docking` harness scenario reproduced it: `ExecuteAction` returns `null` and the vessel count is 2 right after the call, then 1 on the very next frame.

Cause: the split leaves the halves with their ports face to face (distance about 0), inside `DockingMagnet.CaptureRangeMetres`. `ApplyDockingMagnet` pulls them together and sets `_pendingAutoCaptureIndex` on the first step, so `TryDockWithTarget` merges them again before the 0.01 m/s undock push can separate them. The player sees nothing happen. The synthetic-catalogue unit tests never step the magnet, so they passed.

## Fix

`UndockAtPart` records the new vessel(s) in `_undockHoldIndices`; `ApplyDockingMagnet` skips a held vessel (no pull, no capture) until the best port pair is out of the magnet's acquire range, then drops the hold.

## Tests

- `DockingPortSeatingTests` (was `UndockStockPorts1407Tests`; renamed by plan 1410): every stock docking port has an undock impulse (install tier).
- `-harness docking` now logs the vessel count for 10 frames after the undock; its `undocked` step passes (2 vessels, 4.8 m apart) where it failed before.
