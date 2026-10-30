# Plan 773: an antenna's "Transmit all"

**Fixes:** `known-bugs.md` entry "Antenna window: add "Transmit all"" (deleted).

**Original:** the install's `ModuleDataTransmitter` has only "Toggle Transmit Incomplete" (`#autoLOC_6001860`); its "Transmit All" / "Transmit Re-usable Ones Only" (`#autoLOC_236417`, `236418`) are the choices of the warning shown when experiment data is removed. No antenna action sends everything, so this is **our own addition** (owner wish, 2026-10-30), recorded in `docs/33` section 10.

**Change:**
1. `DemoFreePlaySession.ScienceTransmit.cs`: `TransmitAll(vessel, antennaPart)` and `TransmitAllRefusal` (the action's enabled state and reason). Results aboard are listed experiment holders then containers, part by part. Each goes through `StartTransmission(..., antennaPartId)`, so the pinned antenna sends it by the same rules (link, charge, plan 770 share and warnings, a 0-science result still counts).
2. Queue: one antenna sends one result at a time (`WaitsForEarlierJob`); a later job waits, nothing is drawn for it. A charge shortfall cancels the current job as plan 703 does (packets sent are banked, the rest stays) and `DropQueuedAfter` drops the jobs behind it with one message.
3. Samples (`TransmitScalar` 0 and no lab boost, `[H]`) are skipped with a "Transmit all" message naming the count; when only samples are aboard the action is disabled ("only samples aboard").
4. `ActionScienceTransmitAll` in the part window of any part with an antenna module while the vessel is controlled from inside (so the pod's internal antenna has it too).

**Check:** `ScienceTransmitAllTests` (order and charge per packet, the queue holds later results aboard while the first sends, samples skipped, charge cancel keeps the rest). Harness `-harness science -science-script transmitall`.
