# Plan 1478: RCS model emitters were rebuilt every frame

**Branch:** `1478-nf-pod-fps`, `1478b-rcs-emitter-check`. **Builds on:** 1444 (model emitters). **Does not touch:** the sim (`BuildRcsThrusters` still makes a new list each physics step).

## 1. Problem

A single Near Future Spacecraft command pod (`command-ppd-1`, `command-25-1`, all pods in `NearFutureSpacecraft/Parts/Command/command-pods`) took the frame time from about 6 ms to 41 to 59 ms. A stock pod did not.

## 2. Cause

The pods carry `ModuleRCSFX` with two `MODEL_MULTI_PARTICLE` effects on a `thrustVector` transform that the model repeats 24 times. `RcsPuffNodes.ModelsFor` rebuilt the emitters whenever the thruster list's reference changed, and the session hands a new list on every physics step (the centre of mass moves with the fuel). So 48 particle nodes, each with its own process material, gradient and curve texture, were freed and made again every frame (14,400 builds in a 600-frame run). The emitters hold 31 and 22 particles each: the count and an idle simulation were not the cost. Colour changer, light and IVA were not involved (`PERIAPSIS_MODEL_EMITTERS=off` gave 6.6 ms on the same pod).

## 3. Fix

`RcsPuffNodes.ModelsFor` keeps the nodes while the layout is the same (same count, part names, instance ids, nozzle indexes, exhaust directions within 1e-9); a nozzle's holder follows the centre of mass and is written only when it moved. A real change of layout rebuilds as before. Every part with RCS model emitters gains (79 `.cfg` files in the modded copy have `MODEL_MULTI_PARTICLE` and `ModuleRCS*`).

The `rcs` harness check (plan 277) now counts the nodes' own `Emitting` state for a part drawn by model emitters, and expects a model-drawn thruster to show something only above its emission curve's start (`RcsPuffNodes.ShouldDraw`), as the stability assist's trickle draws nothing there. It needs `-site orbit`; on the pad the clamps hold the craft and nothing fires.

## 4. Measurements

`-harness pad-idle`, one part, `PERIAPSIS_FRAME_PROF=1`, quality 0, no fps cap, 600 frames, mean frame time (`frameTimeMeanMs`):

| Craft | Before | After |
|---|---|---|
| `command-ppd-1` | 49.1 and 41.2 | 7.2 |
| `command-25-1` | 59.4 | 8.6 |
| `mk1pod_v2` (stock) | 5.7 | 6.9 |
| `command-ppd-1`, emitters off | 6.6 | n/a |

`-harness rcs -site orbit -craft command-ppd-1` (crewless, `PERIAPSIS_RCS_LOOK=7`): before the check change 3 failures (set mismatch on 78 frames, net push, none puffed after release); after: 1 (below). The picture shows the particles at the firing nozzles.

## 5. Open

`rcs` still fails "net pushes of right and up are not perpendicular (dot 0.71)" on this pod: translate right fires 8 of 24 nozzles whose net push is (-0.71, 0.71, 0). That is the session's thruster selection for this part's nozzle layout, not an emitter question; not investigated here.
