# Plan 1480: RCS nozzle directions lost the mirror of the model's parents

**Branch:** `1480-rcs-translate-selection`. **Found by:** plan 1478 (open item). **Pre-approved** (owner).

## 1. Problem

On the Near Future Spacecraft pod `command-ppd-1` (24 `thrustVector` nozzles) `-harness rcs -site orbit` failed: translate right fired 8 of 24 nozzles with a net push of (-0.71, 0.71, 0) while translate up gave (0, 1, 0): the two were not perpendicular (dot 0.71).

## 2. Cause

Not the selection rule. `RcsAllocation.Duties` (each nozzle's push projected on the command, kept when the cosine is at least 0.25) is the original's per-nozzle contribution rule and gave the right answer for the directions it was handed. The directions were wrong. `RcsData.CollectDirections` carried only the **rotations** of the model's transform chain from the root to each `thrustVector`. The pod's model holds 8 `Cluster1` parents of 3 nozzles each, the copies mirrored by a **negative local scale** (`(-1,1,1)`, `(1,1,-1)`, ...). The nozzle positions already used the scale (`WalkToTarget`), the directions did not, so all four mirrored copies of each cluster pushed the direction of the unmirrored one: the 12 nozzles of the first four clusters all pushed (-0.5, 0.5, -0.71), (-0.5, 0.5, 0.71) or (0, 1, 0), and no nozzle pushed -Y or +X. A translation then fired whichever diagonal subset lined up and the opposite command had no thruster.

## 3. Fix

`RcsData.DirectionsFromModel` (public, used by `ResolveDirections` and by a test) carries the direction up the whole chain, each link scaling it in its own axes and then rotating it (`CarryDirection`), and normalises it (a root or part scale no longer changes the length). Unmirrored models give the same numbers as before.

## 4. Measurements

All parts with `ModuleRCS*` in the modded copy (`KSP-modtest`, 74 parts) and in the stock install (8), directions before and after (a per-part dump):

| | Parts | Directions changed |
|---|---|---|
| Stock install | 8 (incl. `mk1-3pod`, `RCSBlock`, `RCSBlock_v2`, `RCSblock_01_small`) | 0 |
| Modded copy | 74 | 10: `command-ppd-1`, `command-25-1`, `command-25-landing-1`, `command-125-landing-1`, `command-125-orbit-1`, `command-375-biconic-1`, `command-mk3-9`, `command-mk4-1`, `HL_Aero_Cockpit`, `rcsblock-mpdt-triple-01` |

Stock parts with the `-0.00` sign noise of the dump aside are identical before and after.

`-harness rcs -site orbit -craft <one command-ppd-1 part>` (modded install, `PERIAPSIS_RCS_LOOK=7`): 0 failures (before: net push of right and up at dot 0.71); `effects-rcs-right.png` shows the streaks at the firing nozzles. Stock `Kerbal 2.craft` (24 thrusters): 0 failures.

## 5. Tests

`RcsMirroredNozzleTests` (Sim): a synthetic model of four clusters mirrored by scales of -1 on X and Y, two nozzles each: the eight directions cancel (unmirrored they summed to length 8); translating along each nozzle axis and its opposite pushes along it, the two axes perpendicular.
