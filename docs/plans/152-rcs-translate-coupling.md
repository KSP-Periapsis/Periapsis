# 152-rcs-translate-coupling.md — the lander's translate-induced turn is physics, not the translation law

**Status:** DONE (2026-10-10). Measurement only; known-bugs bullet reclassified.
**Branch:** `152-rcs-translate-coupling`

## Measurement (PeriapsisHarness over MCP, `Super-Heavy Lander`, 100 km orbit, RCS on)

- Assist off, `RcsRotationDrift("right", 5)`: 1.43 m/s right, 0.128 rad/s about body Y (unchanged by plans 145, 151).
- Assist on, `SetTranslateInputs(1, 0, 0)` held ~5 s in the live loop, then released: `AngleOfAttack` 1.25 deg,
  sideslip 0.42 deg — the hold absorbs the coupled torque.

`FlightControls.TranslationForce` fires each port by its projection on the command and returns Σ r × F as the coupled
torque. With the CoM off the ports' centre that torque is real. Balancing it would be a new feature (choose duties to
null torque), not a fix; not planned.
