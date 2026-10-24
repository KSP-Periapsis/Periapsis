# 583 - Boarding with B no longer releases the brakes

## Problem
Owner 2026-10-24: "Brakes are still turned off when entering the vehicle after EVA", after plan 542 saved and restored the craft's latch.

## Culprit
The default board key (`crew.board`) and the brake key (`flight.brake`) are both B. The press that boards is still down on the next frame, which is now a craft frame: `FlightInput.BrakeCommand` saw a fresh B press, and its release within `BrakeTapSeconds` counted as a tap, which toggled the Brakes group and switched the restored latch off. The sim restored it correctly (plan 542); the head cleared it a few frames later. The tests of 542 were sim-only and never pressed a key.

## Change
`FlightInput`: while the craft's controls are blocked (a person outside is controlled), a held brake key is marked swallowed; `BrakeCommand` ignores it (no tap, no hold) until it is released.

## Harness
`-harness partwindow` (the EVA steps): latch on and assist off, go outside, board with a B press held for three frames and released, then read the session and the HUD snapshot. Without the change: `latched False; applied False; hud False`. With it: `latched True; applied True; hud True; assist False`.

## Outcome
Fixed by the swallow in `FlightInput`; the culprit was the shared B key, not the sim's save and restore.
