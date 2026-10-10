# 158-powered-landing-harness.md — a harness autopilot for powered landings on airless bodies

**Status:** DONE (2026-10-10). `PoweredLandingReport` and `DescribeBodyBelow`; both stock landers land on the first moon.
**Branch:** `158-powered-landing-harness`

## Why

The harness can fly an ascent (`AscentToOrbitReport`) and a parachute return (`DeorbitAndLandReport`), but nothing
lands under power, so every lander craft (`Two-Stage Lander`, `Super-Heavy Lander`, `PT Series Munsplorer`, …) and
everything on an airless body (legs on slopes, touchdown, the surface contact path at low gravity) is untested by
the agents. This is a test instrument, not game code.

## Change (harness only, `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`)

`PoweredLandingReport(double maxSeconds = 900, double touchdownSpeed = 2.0, double dt = 0.02)` on the current primary,
which must be in orbit of a body with no atmosphere (else return why not). Steps the session synchronously like
`AscentToOrbitReport` / `DeorbitAndLandReport` (reuse their helpers: attitude holds through `SetPrimaryAttitude` /
stability assist, throttle through `SetControls`, auto-stage when no engine burns or thrust falls under 75 % of its
peak, the same event-log style, a row every 10 s).

1. **Deorbit:** hold surface-retrograde; full throttle until the horizontal surface speed is under 50 m/s.
2. **Descent (suicide burn):** hold surface-retrograde while surface speed > 5 m/s, then local up (vertical). With
   `h` = radar altitude minus the craft's lowest point (use the HUD radar height; it already measures to the
   lowest part if the harness elsewhere does — check `Describe`'s "lowest craft geometry"), `v` = descent rate,
   `g` local gravity, `a` = available thrust / mass: throttle = clamp(((v² − touchdownSpeed²) / (2·max(h, 0.5)) + g)
   / a, 0, 1), and at h < 10 m hold v at `touchdownSpeed` with the same law. Gear/legs: toggle gear (G) once below
   2 km radar if any are retracted (use the existing `ToggleGear` action).
3. **Stop** when landed (report touchdown vertical and horizontal speed, tilt from local up, parts lost, propellant
   left, elapsed time), crashed (same, plus the impact message), or out of time.

Also `DescribeBodyBelow()`: body name/id, gravity at the surface, atmosphere yes/no — for picking the test body.

## Acceptance (live)

`SpawnVesselInOrbit("Two-Stage Lander", 6, 20000, 0)` (body id 6 is the first moon, `StockBodyConfigGenerator.BodyIdByName`),
`SwitchTo(1)`, `PoweredLandingReport()`: lands with touchdown < 5 m/s, tilt < 10°, no parts lost. Record the numbers.
Repeat with `Super-Heavy Lander`. Anything that fails is a finding (game bug or harness limit), recorded either way.

## Outcome (live)

| Craft (20 km orbit, body 6) | Time | Touchdown v / h (m/s) | Tilt | Parts | Fuel left (LF) |
|---|---|---|---|---|---|
| `Two-Stage Lander` | 187.5 s | −0.01 / 0.07 | 4.2° | 45 → 45 | 1,257 kg |
| `Super-Heavy Lander` | 192.0 s | −0.01 / 0.05 | 5.5° | 45 → 45 | 2,218 kg |

Both: deorbit to 50 m/s horizontal, gear down at 2 km (0 → 4 legs), suicide burn from ~1.1–1.5 km at ~200 m/s.

**Correction (plan 159):** not a game bug. The report pointed the nose with `SetPrimaryAttitude` every step, and that
placement call resets the contact state including the 0.25 s landing dwell. Original note, kept as the record:
`IsLanded` lags. On the first run the `Two-Stage Lander` stood still on 4 loaded legs (14.1 kN of 14.5 kN
weight) for 180 s of synchronous stepping with `IsLanded` false; it read true in the live loop afterwards. On the
later runs it turned true within the 3 s settle. The report therefore also accepts "2 s still on loaded contacts"
and prints which signal fired. Filed in known-bugs.

Changes beyond the plan text: a latched burn start (the plan's throttle law alone would burn from the first step);
the gear is pressed again if the first press retracted it.
