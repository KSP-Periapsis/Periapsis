# 143-rcs-translate-harness.md — Measure RCS translation in orbit

**Status:** DONE (2026-10-10). Harness only. Confirms plan 142's fix live: an RCS translate command now moves a craft
coasting in orbit. A lateral translate on the stock `Super-Heavy Lander` spins it hard; logged in known-bugs.
**Branch:** `143-rcs-translate-harness`

## Goal

Plan 142 found from the code that on rails a coasting craft dropped RCS translation force, and fixed it. That was
not measured live. Measure it.

## Solution

`RcsRotationDrift(axis, seconds)` also takes a full translate command: `forward`, `back`, `up`, `down`, `right`,
`left`. Its report is the same, with the remainder labelled "translation firing".

## Outcome (live)

Stock `Super-Heavy Lander` in a 100 km circular orbit (`PlaceInCircularOrbit(100000)`), 5 s at full command, assist
off:

| Command | Δv from RCS | Split (forward / up / right) | Spin | RCS used | Orbit after |
|---|---|---|---|---|---|
| forward | 10.36 m/s | 10.36 / 0.07 / 0.02 | 0.008 rad/s | 70.1 kg | 113.1 × 100.0 km |
| right | 5.91 m/s | 4.93 / 0.14 / 3.25 | **1.38 rad/s yaw** | 70.1 kg | 119.3 × 100.0 km |

- **Forward:** clean. The force reaches the orbit, which is plan 142's fix seen live.
- **Right:** the lateral firing makes a strong yaw torque. The craft turns through it, so the thrust is smeared into
  forward. This is recorded in known-bugs as a question: the arm from the CoM to the RCS ports, or a sign error in
  the coupled torque.
