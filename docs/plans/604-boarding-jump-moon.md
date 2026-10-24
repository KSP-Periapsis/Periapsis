# Plan 604 — Boarding no longer makes a craft on the Mun jump

**Branch:** `604-boarding-jump-moon`. **Fixes:** `BoardingJump341Tests` (Prospector Rover and Crater Crawler on the Mun) failing on `main`.

## Problem

Two of 4947 Sim tests failed: a craft parked on the Mun rose 0.3 m and reached 0.7 to 0.9 m/s when its crew member boarded again.

## Diagnosis

Bisected by running the class at `d3c2ef07` (fails) and its parent (passes): the culprit is plan 586. A parked craft on a slope creeps at a few tenths of a
metre a second on the Mun, above plan 586's 0.05 m/s "rolling" threshold, so going EVA put it in `_rolling`; `StepRollingCraft`/`HoldRollingCraft` then seated it
on the surface plus `PieceClearance` (no wheel compression), 0.3 m above where its wheels had rested, and boarding handed that back to the contact solver.

## Fix

A craft is taken for rolling at EVA only above `RollingStartSpeedMetresPerSecond` (0.5 m/s); the stop speed stays 0.05. Plan 586's own cases (3 m/s) are unchanged.

## Outcome

`BoardingJump341Tests` 4/4 and `EvaRollingCraft586Tests` pass. Culprit: plan 586 (`d3c2ef07`).
