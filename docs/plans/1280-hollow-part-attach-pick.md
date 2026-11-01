# 1280-hollow-part-attach-pick.md — a tank placed on the hydraulic manifold attached to the core behind it

**Status:** DONE (2026-11-01).
**Branch:** `1280-hollow-part-attach-pick`
**Fixes:** owner report 2026-11-01: fuel lines into a Twin-Boar core did nothing; all tanks drained evenly.

## Problem and cause
The radial decoupler `radialDecoupler1-2` (hydraulic manifold) has a drawn mesh that is open where the player aims (its plate is missing, plan 079). The surface pick ray went through it to the core tank behind, so the outer tank became a radial child of the core with no decoupler between them: one feed section, and the fuel lines added nothing. Fuel flow itself is correct (owner confirmed a tank on the manifold's edge flows right; the regression tests below pass on unchanged flow code).

## Solution
`EditorPlacementController.SurfaceHitUnderCursor`: a decoupler is also picked against the box round its drawn meshes (`EditorSurfaceAttach.RayBox`, in the part's own frame). When the ray meets the box nearer than the drawn hit, that decoupler is the part aimed at. Rule: the mesh pick stays everywhere it works; the box applies to decouplers only, the part type whose mesh is known open. [H] our choice (owner decision 2026-11-01). The box is the visible meshes' bounds, so it is only as wide as what is drawn.

## Tests
`SurfacePickBox1280Tests` (box ray). `FuelLineIntoEngineTank1280Tests` (Install tier, flow regression, unchanged flow code): Twin-Boar and ordinary core, line outer-to-core keeps the core's own tank full until the outer tanks are dry, line core-to-outer gives the core no outer tanks. Not run: the pick in a harness scenario.
