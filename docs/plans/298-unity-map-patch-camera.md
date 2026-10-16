# Plan 298: Unity map patch anchoring and focus camera distance

**Status:** DONE (2026-10-16), merged. Unity compiled offline and not run: the patch-gap and focus-distance readings await the Unity bridge.

**Fixes:** known-bugs "Map view: Unity patch drawn about the body's present position; focusing a body can put the camera inside the Sun" (removed).

## Problem
Unity `OrbitLineRenderer` drew the vessel's SOI patch about the next body's present position (gap on a moving body); `SolarSystemCamera.FocusBody` kept the distance in map view, which can leave the camera inside the Sun.

## Change
- `OrbitLines.PatchCentre` (shared): next body's position at the crossing, so the patch's first point is the current line's last point. The vessel path, the ghost path and the Unity vessel patch use it (Unity via a `centreOverride` on `DrawForwardSegment`).
- Unity `FocusBody` in map view sets the distance with `MapCameraRules.FocusBodyOrbitMetres` + `ClampOrbitMetres` (2.5 to 40 radii), as Godot does.

## Outcome
Tests: `MapPatchCamera298Tests` (hand values: centre (1120,20,0) from current centre (1000,0,0), crossing offset (100,50,0), next start (-20,30,0); star 2.6e8 m from 1.5e6 m gives 6.5e8, from 1e12 gives 1.04e10). Unity offline compile (C# 9, plugins built from this worktree): 0 errors. Not run in Unity (MCP down): no patch-gap or camera-distance reading. Unity ghost patch (inertial path) left as is.
