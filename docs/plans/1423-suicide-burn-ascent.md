# Plan 1423: the suicide-burn readout never says BURN NOW while climbing

**Branch:** `1423-suicide-burn-ascent`. **Task doc:** `1423-suicide-burn-ascent-task.md`. **Kind:** `sim/Orbit` fix; `tests/`. **Fixes:** nothing in `known-bugs.md` (owner report, 2026-11-02).

## Problem

On a small moon, just after take-off (low over the ground, climbing, apoapsis 30 km) the readout said "BURN NOW", and later "burn in 40 minutes". `LandingPrediction.SuicideBurn` tested the margin of a burn started *now*: braking against an upward velocity pushes the craft down, so the margin is small and the result was Late at every height low enough.

## Change

`SuicideBurn` (segments overload) looks at the radial speed at the present time. While climbing, the search for the start starts at the top of the path (first change of the radial speed from up to down, bracketed in 512 samples and bisected), not now; the landing spot is already on the descending branch. If a burn started at the top would already be late, nothing is shown (null). A descending craft behaves as before.

## Tests

`LandingPrediction386Tests.A_craft_climbing_from_the_ground_of_a_small_moon_is_never_told_to_burn_now`: a small moon (radius 65 km), apoapsis 30 km, heights 18 m to 6.3 km, climbing: the start is about 50 minutes ahead and never Late. The existing descending cases (late, on time, two stages, weak stage) pass unchanged.
