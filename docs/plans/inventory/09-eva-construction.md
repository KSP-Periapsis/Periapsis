# Inventory step 9: EVA construction (LATER)

**Status:** DONE for stack-node parts (plan 1460, 2026-11-04, see [`../1460-eva-construction.md`](../1460-eva-construction.md)); ground parts (anchor, lights, deployed science), the editor gizmo is still LATER; surface mounts are in plan 1463. Roadmap: [`README.md`](README.md). The rules came from the public wiki ("EVA Construction Mode"), not the install.

## Goal

A person outside takes a stored part from their inventory and attaches it to a vessel, or sets a ground part (anchor, light, deployed science) on the terrain.

## What is known `[C]`

- Storable cargo that is also a placeable part: `groundAnchor` (`ModuleGroundPart`, `attachRules = 0,0,1,1,0`, volume 40, 0.05 t, `TechRequired = specializedConstruction`), two ground lights with `ModuleGroundPart`, four Serenity deployed-science parts with `ModuleGroundExperiment` (volume 25, 0.04 t, `miniaturization`).
- Ordinary parts have `packedVolume = -1` and are not carried `[H]`.
- Everything about the interaction (attach nodes while outside, which parts, tools, mass limits, a construction mode) is not in the bytes: `[H]`, owner observation 8.

## Design (outline only)

- Reuse the editor's attach-node and symmetry code in a flight "placement mode" for a stored part.
- Ground parts: place on terrain, deploy (animation per cfg `fxGroupDeploy`), anchor uses the ground like a plan 341-style contact.
- Deployed science: runs the experiment when placed (a link to `docs/33` and the Serenity cfgs).
- Result is a vessel mutation: part joins or leaves a vessel (merge/split code of plans 015, 020).

## Checks (to define when scheduled)

Part count and mass conserved across place and take; save round trip; no part is created from nothing.

## Risks

The widest step (vessel mutation, collisions, mass changes in flight). Its plan starts with the owner's description.
