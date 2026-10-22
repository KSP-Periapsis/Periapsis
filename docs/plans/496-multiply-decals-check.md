# 496-multiply-decals-check.md - Plan 480's multiply decal change, checked against its other users (2026-10-22)

**Status:** DONE (2026-10-22). Godot head only. **Branch:** `496-multiply-decals-check`.

## Problem

Plan 480 section 5 made the `KSP/Scenery/Decal/Multiply` shader use the picture's alpha as strength (the tier-1 pad's scorch had been black). It did not check the shader's other users.

## What was done

The census (`PERIAPSIS_FACILITY_CENSUS`) lists every material built. Users of the shader: the pad scorch, the tier-1 VAB dirt, rust and two occlusion decals, the research building's occlusion decal at tiers 1 and 2. None on the island airfield or the second launch sites. Before and after pictures (the commit before 480 in a second worktree, plan 480's shader, this plan's) at normal quality with `-harness hub` (close pictures, `PERIAPSIS_SWEEP_*`) and `-harness site` (the pad).

## Fix

Plan 480's strength was the picture's alpha times the material colour's alpha. The occlusion decals have a material colour of alpha 0 (black picture, alpha ramp), so they vanished. `DecalShader`'s multiply code now uses the picture's alpha alone as strength and the colour's rgb as a tint.

## Outcome

Written into plan 480's Outcome section (the evidence belongs with the plan that made the change).
