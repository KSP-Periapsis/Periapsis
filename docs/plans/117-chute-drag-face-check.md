# 117-chute-drag-face-check.md — The chute-landing lead checked against the cube data

**Status:** DONE (2026-10-10). Docs only: one candidate in the chute-landing known-bugs entry is narrowed.
**Branch:** `117-chute-drag-face-check`

## Goal

Test the known-bugs lead "face/axis mapping" for the chute landing speed (6.52 against 5.2 m/s) against the shipped
cube data, before anyone changes drag sampling for it.

## Outcome

- **Axis order: refuted as a cause.** In the `parachuteSingle` `DEPLOYED` cube, the middle face pair fills 0.78 of
  its box face, which is a disk (π/4). That pins it as the canopy's axial (Y) pair, and the X, X, Y, Y, Z, Z order
  holds.
- The cube's own sideways area × coefficient (551) exceeds its axial value (452 or 345). So the "backwards" sideways
  reading is the data.
- **Remaining:** the sign within the Y pair (`docs/09` Q5a). The two faces' coefficients, 8.568 and 6.533, differ by
  1.31x. That is about 6.52 → 5.7 m/s if the 8.568 face meets the flow. It stays an observation question.
- Written into known-bugs ("Chute landing speed too high", candidate 1). No code changed.
