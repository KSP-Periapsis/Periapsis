# Plan 1536: the first-person room's props that were still at rest

**Branch:** `1536-crew-interior-props`. **Status:** implemented (owner pre-approved 2026-11-07). Works down the backlog stub `crew-iva-portraits` ("Still at rest"); other rooms stay in the stub (they need an owner cost decision).

## Problem

Plans 787 and 1110 move the room's gauges, but a room's navball prop still drew a plain white square. The install's navball props (`NavBall`, `NavBallNoBase`, `IVANavBall`) carry twelve marker quads (prograde, retrograde, normal, radial, the two waypoint pairs, the delta-v pair, the manoeuvre arrow, the nav-waypoint arrow). Every one of them stands at one rest spot on the ball (the same node rotation about the ball's centre), so the ball wore a pile of white shapes, and the one quad whose material names no texture (`NavWaypointVector`) drew as an opaque white square over the others. `-harness iva-gauges` now lists every drawn prop mesh with no albedo texture (`plainFaces`): over the 23 rooms the navball's `NavWaypointVector` is the only one (in the 18 rooms that have a navball; the other 5 have none).

## What the install says about the rest

- **Monitor** (`MonitorDockingMode`, in the Mk1 cockpit and the Mk2 inline cockpit): its screen is the model's own `Monitor.dds` ("DOCKING MODE", textured) with an emissive mask; the module is `internalGeneric`, so nothing is rendered on it. It already draws its image; nothing to add.
- **Switches and guards** (`switch`, `pullSwitch`, `standingSwitch`, `switchGuard`, `switchWithGuards`, `directionalKnob`): `MODULE { name = internalGeneric }` with no keys, and the models carry no animation clips (read with `MuMeshExtractor`: the object trees are `base` + `switch` meshes, the guards are single meshes). The original gives them no behaviour, so none is built here; they stay as the models are.

## Solution

- **Markers.** `IvaNavballRules` (sim, pure) places the nine symbols the flight navball has by its own rule (`NavballPose.MarkerDirection`), shown on the viewer's side of the ball. The room's gauge for `InternalNavBall` hides the twelve prop quads and hangs nine `Sprite3D`s (`NavballSymbols`: the flight ball's own shapes and tints) from a node at the ball's centre in the prop model's frame; each is placed only when the attitude or the reference frame changed (the frame is compared as a value), side 0.45 of the ball's radius `[H]`, 2 % above the surface.
- **The ball's face.** The room's ball wears the flight navball's shader (plan 1527, `NavballShader`), with the palette and glyph field of the HUD's `NavballAssets`, when the navball setting is the generated face (otherwise the install's map as before). The room's mesh is in the model's axes, so the shader has a `to_flight` matrix (identity for the flight ball) and the ball node is turned by `parent frame^-1 * (display-to-model * ball * to-flight)`. Until the worker has drawn the glyph field the install's map shows. Applied once, not per frame.
- Per-frame CPU: nothing new while the interior is not shown; with it, markers and ball are written on change only (the gauges' update already runs at the snapshot rate).

## Tests and harness

- `IvaNavballRulesTests`: order and count, prograde under the nose / retrograde behind, equality with the flight rule, unit length, target and node markers only with a target or node, opposites, constants.
- `-harness iva-gauges -site pad` (Kerbal X): `navball` row: the ball is the flight face, 0 prop quads still drawn, and read from the nodes' global transforms the point under the viewer is the prop's face normal and every shown marker stands in the ball-local direction its frame direction names (both errors under 0.05 degrees). `-harness iva-spaces` (all 23 rooms): a drawn prop mesh with no texture is a problem.

## Not done

Other rooms, the room-to-part turn, the unbound clips (see the stub). The marker symbols are the project's own drawing of the flight ball's shapes; the install's marker atlases (`navBall_vectors_IVA`) are not read.
