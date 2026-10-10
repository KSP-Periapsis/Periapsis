# 136-ascent-harness-liftoff.md — The ascent harness stages until the rocket can lift

**Status:** DONE (2026-10-10). Harness only.
**Branch:** `136-ascent-harness-liftoff`

## Problem

`AscentToOrbitReport` stopped pressing stage at lift-off as soon as any engine burned. The stock
`Z-MAP Satellite Launch Kit` lights its core first, and its boosters and clamp release are on the next stage. It sat on
the pad for 900 s with 168 kN of thrust and 5.6 t of solid fuel unburnt.

## Solution

Lift-off presses until `AscentCanLift`: an engine burns and the applied thrust exceeds 1.05 × weight (at most six
presses, as before).

## Outcome

`Z-MAP Satellite Launch Kit`, kick 12°: two presses (84 → 82 parts) to lift off; boosters out at 10.5 km and 550 m/s;
max Q 65.7 kPa; the fairing heats to 29 %; **orbit 74.1 × 89.4 km** (e 0.011). The other sweep craft lift on the first
press, as before.
