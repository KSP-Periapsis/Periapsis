# Grabbing units latch onto what they touch

**Found:** plan 531 (2026-10-23). The sim has no grapple capture: an armed claw (`GrapplingDevice`, `smallClaw`,
`ModuleGrappleNode`) never latches. Plan 531 added the arm toggle and `AnimateGenericDeploy.IsArmed(state)`.

## Goal

As the original does: an armed claw that touches another vessel or a surface (an asteroid, the ground) latches and
joins the two (a docking-like union at the contact point), with Release, Decouple and Free Pivot in its part menu. A
disarmed claw never latches. The joined state saves and resumes.

## Diagnosis so far

Find how docking ports join vessels (the docking plans) and the contact detection available; the latch must check
`IsArmed` first.
