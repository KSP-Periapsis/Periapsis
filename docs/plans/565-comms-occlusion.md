# Plan 565: radio links must not pass through the home planet

## Problem
Owner report 2026-10-23: from the launch pad, the map showed signal from ground stations on the far side of the home planet.

## Diagnosis
The line-of-sight test (`Occlusion`) was correct, including the rule that an end on a surface does not occlude itself. The input was wrong:
`DemoFreePlaySession.BuildCommOccluders` scaled the whole radius of a body with an atmosphere by the difficulty's atmosphere multiplier
(default 0.75), so the home planet blocked only as a sphere of 0.75 R and chords between points on the surface passed through it unblocked.

## Change
A body with an atmosphere blocks at its radius plus the atmosphere top times the multiplier (`R + top x 0.75`, `[H]`; never below the surface).
A body without an atmosphere keeps `R x vacuum multiplier` (0.9). The map overlay already draws only unblocked links as signal; blocked pairs stay
a dim dashed diagnostic by design (`OverlayLink.Blocked`), so no overlay change.

## Tests
`CommNetSession429Tests`: the occluder radius expectations updated; new `Install_a_pad_craft_has_no_link_through_the_home_planet` (every solved
link has a clear line, the five remote stations are blocked by the home body). `CommNetwork428Tests` already covers the pure geometry
(far side blocked, own-surface end clear, planet between two satellites).

## Outcome
219 of 219 CommNet/overlay/map tests pass. Before the change the home planet blocked as 0.75 R; the pad craft's five remote-station pairs are now all blocked by the home body.
