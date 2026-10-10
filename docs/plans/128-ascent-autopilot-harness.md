# 128-ascent-autopilot-harness.md — A harness that flies a rocket to orbit

**Status:** DONE (2026-10-10). `AscentToOrbitReport` flies stock rockets from the pad to orbit; it found one heating
issue (known-bugs).
**Branch:** `128-ascent-autopilot-harness`

## Goal

One harness call flies a stock rocket from the pad to a stable orbit through the real flight path:
- staging, throttle and stability assist;
- aero, heating, crossfeed, part losses.

It reports what happened, so a whole mission can be checked end to end and regressions found that single-feature
checks miss.

## Problem

The harness has single-step tools: `ClimbReport` (built for planes, and it pitches a rocket over), `ReentryRun`,
`StageSequenceReport` and placement helpers. Nothing flies an ascent. The `Kerbal X` ascent has only been checked
vertically to ~14 km (plan 112).

## Solution (harness only, no gameplay change)

`AscentToOrbitReport(double targetApoapsisMetres = 80000, double turnStartSpeed = 80, double kickDegrees = 10,
double maxSeconds = 900)`, synchronous at 0.02 s:

1. **Lift-off.** Throttle 1, stability assist on (hold mode Current), and stage until an engine burns (clamps
   release on the same stage, as on the pad).
2. **Kick.** At `turnStartSpeed` airspeed, tilt the attitude `kickDegrees` from local up toward the east (the
   direction of the body's spin) once, through `SetPrimaryAttitude`. The tilt is about the control frame, so the
   craft does not roll. Then switch assist to `StabilityHoldMode.Prograde`.
3. **Auto-stage.** Stage when no engine is burning, or when the total thrust has dropped by more than 25 % since the
   last stage while some engine still burns (spent boosters), with at least 1 s between stages.
4. **Apoapsis.** When the apoapsis reaches the target, set throttle 0.
5. **Coast and circularise.** Coast with prograde hold to 20 s before apoapsis (warp ×1, synchronous). Then full
   throttle prograde, staging as needed, until the periapsis passes `targetApoapsisMetres − 10 km` or no fuel
   remains. Then throttle 0.
6. **Report.**
   - Every 10 s: t, altitude, airspeed, navball pitch, apoapsis, periapsis, the current stage, thrust, dynamic
     pressure and the hottest part ratio.
   - Events: each stage with the part count, overheats, destroyed parts, flame-outs.
   - Peaks: max Q and max g.
   - The final orbit (Ap / Pe / e), propellant left, Δv used if available, and an outcome of orbit / sub-orbital /
     crashed / time up.

Uses only existing session APIs. If one is missing (for example a hold-mode setter, or apoapsis and periapsis from
the physics state), add a thin public accessor to the session; it must not change behaviour.

## Verification

Live, with the stock `Kerbal X` and one other stock rocket: run, record the report, and file whatever it finds.

## Outcome

- **Built.** `PeriapsisHarness.AscentToOrbitReport(targetAp, turnStartSpeed, kickDegrees, maxSeconds)`:
  - lift-off staging;
  - a kick about the control frame toward the spin direction, then the kicked attitude held until the velocity
    follows (nose within 1.5°), then the prograde hold;
  - auto-staging on no burning engine or a 25 % thrust drop, skipping chute-only stages;
  - a coast with trim burns against drag;
  - a planned circularisation: Δv from vis-viva, starting at half the burn time before apoapsis.
- **Review fixes** (each found in a live run):
  - the circularise stop; a "growing Ap − Pe" counts only with the periapsis already at the target;
  - throttle-0 stops are not flame-outs;
  - no "no engine burning" auto-stage within 1 s of the throttle coming up. This had jettisoned fuelled stages at
    every trim and circularise burn;
  - the circularise burn is steered horizontally (a harness steering cheat), with a runaway stop. A 60 kN upper stage
    had run to escape burning prograde.
- **Live:**

  | Craft | Kick | Result |
  |---|---|---|
  | Stock `Kerbal X` | 15° | **Orbit** 70.2 × 107.6 km (e 0.027); max Q 36.2 kPa, 5.34 g; Δv 3,589 m/s; 3 stages |
  | Stock `Science Jr` | 12° | **Orbit** 75.9 × 92.8 km (e 0.012); max Q 36.7 kPa, 2.77 g; 650 kg LF left |

  Earlier `Kerbal X` runs, before the fixes (10° kick): orbit 70 × 608 km, and a sub-orbital run with a too-steep
  ascent.
- **Found (known-bugs):** on the 15° run, `Kerbal X`'s two radial Z-400 batteries overheated and were destroyed at
  38.4 km and 1,093 m/s during the ascent.
