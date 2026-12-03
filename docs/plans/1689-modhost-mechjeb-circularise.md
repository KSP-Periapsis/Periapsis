# 1689: modhost, the autopilot's circularisation (findings, not a fix)

Branch `1689-modhost-mechjeb-circularise` from `origin/experimental-native-modssupport` (head 2655b406, plan 1686), squashed onto it.
Task doc: `1689-modhost-mechjeb-circularise-task.md`. Follows plan 1686 ("Not done": circularisation, landing guidance, `Math.Sign(NaN)`).

## Goal (as asked)
1. Re-run plan 1686's ascent on the current head and report apoapsis and periapsis.
2. Find why the circularisation burn never happens and fix it so the craft reaches a stable ~80 km orbit.
3. Fix the pre-lift-off `Math.Sign(NaN)` in the autopilot's attitude controller if feasible.
4. Mun landing with its landing guidance, if time allows.

## Outcome (2026-11-15)
No code changed. Goal 1 was measured; goals 2 to 4 were not reached. What was found:

- **Ascent on the current head [C, one run].** Apoapsis 80,003 m at t = 11,801 s (114 s after launch at 11,687 s), engines cut there
  (throttle 0), periapsis -458 km. Three stage requests, all from its staging controller (6 to 5 to 4 to 3). 204 mod exceptions
  (the plan 1686 run had 195; the extra are the same pre-lift-off `Math.Sign(NaN)` class, not counted separately).
- **Circularisation never burns, and the attitude loses its torque at about 11,856 to 11,863 s [C for the timing, H for the cause].**
  Until about 11,850 the body rate is damped (|w| 0.005 rad/s, the controller holds). From about 11,863 the commanded rates are
  non-zero (Pitch 0.12 to 1, Yaw -0.66 to -1) and the body rate stays exactly (-0.026, 0.025, 0.001) rad/s for the rest of the run
  (samples 11,873 to 12,049): the command reaches the session but produces no torque. The attitude error is 157 degrees from then on.
  [H] The pod (`mk1-3pod`: reaction wheel, RCS, 150 EC, 30 monopropellant) is the only torque source left after the stages; its EC
  pool is the one that runs out in that window, while the two 400 EC battery packs on `Rockomax16_BW` (stage 1, under the pod's heat
  shield decoupler) were still listed as full at launch. Not verified: the pod's and the batteries' EC were not sampled after launch.
- **The run did not finish.** The harness budget is 600 s of wall clock; the run was still in its ascent sampling when it stopped
  (`failures`: "the scenario did not finish in time"), so the report carries the samples up to UT 12,087 s, with the craft at 12.9 km
  falling. The "flight clock stopped" marker in the report is the end of the samples, not a physics stop.
- **Harness speed on a shared machine.** Each run took 25 to 35 minutes wall clock here (several agents ran Godot at once, the
  native layer's first boot is slow). The first launch of this plan stalled for 10 minutes and was a false alarm (the log is
  buffered until exit); a launch with `PERIAPSIS_MODHOST_WATCHDOG=5` showed the boot progressing.

## Not done
- The cause of the lost torque: next run should sample the pod's and each battery's EC (`ElectricCharge` per part and
  `PoolElectricCharge` of the controlled vessel) every 2 s from launch, and the vessel count with each part's vessel id, to tell
  "the batteries are in another vessel" from "the reaction wheel drains the pool faster than the batteries refill it". A fix follows
  from that reading, not before.
- Circularisation burn, `Math.Sign(NaN)` (`_desired`, `OmegaTarget` and `_distance` are NaN before lift-off, attitude error NaN),
  landing guidance, the Mun landing.
- Roll sign: the ascent's roll command is -1 (saturated) for the first 120 s; not separated from the pitch cause.
