# Plan 453: docking harness setup

**Status:** done (owner pre-approved, unattended).

## Problem

`-harness docking` (and `vessels`, `targeting`) reported `pair: FAILED spawned=False`, one vessel throughout, ending `undocked: FAILED result=not docked`.
Run with the install-relative `-craft "Ships/VAB/Space Station Core.craft"` or, since plan 452, with no `-craft` at all.

## Diagnosis

Not a gameplay regression. With an absolute `-craft` path the scenario passes on current main (pair spawns, canDock after ~25 s, dock merges 25+25 parts, undock gives 2 vessels).
`VesselsCheck` hands `Boot.SpawnDockingPair` the craft string as given; `DemoFreePlaySession.TrySpawnOrbitalDockingPair` requires a path that
`File.Exists`. `-craft` and the plan 452 defaults are install-relative, so the spawn silently returned false.

## Fix

`Boot.cs` passes `VesselsCheck` the craft resolved against the install root when it is not rooted. No sim change, so no new sim test.

## Outcome

`-harness docking` with no `-craft`/`-site` and with the relative `-craft`: all steps ok.
