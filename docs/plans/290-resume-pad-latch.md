# 290 - Resume keeps the pad-deck latch

**Status:** DONE (2026-10-16). Unity resume spot check pending (the orchestrator runs it after merge).

## Problem
A craft quicksaved standing on the pad deck resumed without the pad-deck latch (`_standingOnPadDeck`): `ApplyLoadedVesselState` set
`SpawnedOnPad` from the footprint test and then called `ClearPadDeckLatch`. `IsOnPadDeck`/`IsRestingOnPad` were false, so the craft
settled on the terrain contact under the pad (0.46 m lower in the owner's Unity measurement; `restingOnPad False`, `aftClearance 0`).

## Fix
In `ApplyLoadedVesselState` (shared by `FlightResume`, so both heads), a craft saved LANDED inside the pad footprint with its tracked
point within 1 m of the deck plane comes back with the latch set. Everything else (runway, mid-air, off the deck) still clears it.

## Verification
`ResumePadLatch290Tests` (pad, raised pad, runway; three fail before the fix). Godot `-harness quicksave -quicksave-idle 1` steps 5 s
after F9 and compares height (1 cm) and `IsRestingOnPad` with what F5 saw; pad and runway.

## Outcome
Sim tests: pad latch lost before (`IsRestingOnPad` false after resume), kept after; height unchanged within 0.01 m.
Godot pad: before `restingOnPad True -> False` (height error 1e-10 m, the Godot pad sits on level ground); after `True -> True`,
error 1e-10 m. Godot runway: `False -> False`, error 2e-9 m. Unity not run: its editor loads plugins synced from the main checkout, which
this worktree must not touch; the Unity host calls the same `FlightResume.Apply`, and no Unity code changed.
