# 133-ascent-harness-sweep.md — Stock rockets through the ascent harness

**Status:** DONE (2026-10-10). Harness fixes only; the sweep's sim defects were fixed in plans 130 and 132.
**Branch:** `133-ascent-harness-sweep`

## Goal

Fly every stock rocket class through `AscentToOrbitReport` (plan 128), fix the harness wherever it, rather than the sim,
caused a failure, and file sim defects as they turn up.

## Harness fixes

- **Circularise stop.** "e < 0.01" now also needs the periapsis above the atmosphere top + 1 km. The GDLV3 had stopped
  at 80.7 × 67.7 km.
- **Trim hysteresis 500 m → 2 km.** A high-thrust craft reaching the target apoapsis low (ComSat Lx at 24 km) toggled a
  trim burn every 0.3 s for minutes.
- **Spent stack.** Two consecutive stage presses that drop nothing and light nothing mark the stack as spent, and no
  more presses follow. The ComSat Lx had pressed every second all the way to the ground.

## Sweep (pad, target Ap 80 km, turn at 80 m/s)

| Craft | Kick | Result |
|---|---|---|
| `Kerbal X` | 15° | orbit 70.1 × 110.8 km (after plan 130: no battery loss) |
| `Science Jr` | 12° | orbit 75.9 × 92.8 km |
| `Ariane 5` | 12° | before plan 132: tumbled at max Q and crashed. After: stable through max Q; the circularisation overshot (harness) |
| `GDLV3` | 12° | 80.7 × 67.7 km, max Q 63 kPa: the stop rule, fixed above |
| `ComSat Lx` | 12° / 20° | sub-orbital: apoapsis reached at 24 km on a steep, high-thrust ascent; the booster ran dry at the start of circularisation, leaving a 2 kN satellite engine against 1.9 km/s. A profile limit of this simple autopilot, not a sim defect |

Sim defects found by the sweep: ascent heating of radial parts (fixed, plan 130) and stack occlusion at origin nodes
(fixed, plan 132).

Not run: `Z-MAP Satellite Launch Kit`, `PT Series Munsplorer`, `Kerbal 1-5`, `Rover + Skycrane`, `Super-Heavy Lander`.

## Later note (plan 139 session)

- **Another autopilot limit.** The circularise plan uses the thrust of the stage burning when it plans. If that stage
  is nearly empty, the burn starts too late for the weaker next stage. `Science Jr` failed this way on a re-run: the
  core flamed out 0.2 s into the burn, the 60 kN upper stage started at 517 m/s, and it sank back into the air and burned
  up. It reached orbit earlier only because a trim burn had emptied the core first.
- **Fixed in plan 140:** the per-stage burn estimate, plus a pitch-up while sinking in the burn.
