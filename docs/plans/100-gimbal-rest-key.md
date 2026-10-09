# 100-gimbal-rest-key.md — Each engine type keeps its own gimbal rest pose

**Status:** DONE (2026-10-09). Gimbal rest poses are cached per part type and transform name (`RestKey`).
**Branch:** `100-gimbal-rest-key`
**Fixes:** known-bugs "Engine gimbal rest rotations are cached per vessel by transform name".

## Goal

On a craft that mixes engine types, every engine's nozzle sits at its own model's rest orientation and deflects about
it, whichever engine type was loaded first.

## Problem

`PartVesselRenderer` captures each gimbal transform's authored rest `localRotation` when a vessel's clones are built,
into a per-vessel dictionary keyed by the gimbal transform's **name** only, and skips a name already present
(`RebuildChildren`, plan 024 Block 14). `ApplyGimbalAnimation` then composes the deflection onto the cached rest for
that name. Two engine types on one vessel whose models share a gimbal transform name but author different rest
rotations both use whichever was captured first. Plan 074 fixed the same pattern for wheels with
`WheelRestKey(partName, transformName)`.

## Solution

- Key the gimbal rest cache by part type and transform name, reusing `WheelRestKey` (rename it to a neutral
  `RestKey` with both call families updated, since it is no longer wheel-only).
- Harness `GimbalRestReport(vesselIndex)`: for each engine part on the vessel with gimbal specs, the gimbal transform
  name, the drawn `localRotation` (Euler), and the rest rotation of a freshly loaded clone of that part (same load path
  the renderer uses), with the angle between them. At zero deflection the angle should be ~0 for every engine.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Cache key; a public way for the harness to load a fresh clone of a part by name |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `GimbalRestReport` |

## Verification

- Live: stock `Kerbal X` on the pad (three engine types), zero throttle, stability assist off so no deflection is
  commanded: `GimbalRestReport(0)` angle < 0.5° for every engine. Before the fix, any engine type sharing a gimbal
  name with an earlier type with a different rest shows the difference; record which (if none share, say so — the fix
  is still correct, and the report is the check for the next craft that does).

## Outcome

Live, stock `Kerbal X`, stability assist off, zero throttle: `GimbalRestReport(0)` max angle **0.00° over 8 engines**.
The craft does exercise the bug: `liquidEngine1-2` (rest Euler (0, 180, 0)) and the six `liquidEngine2` (rest
(90, 0, 0)) share the gimbal transform name `thrustTransform`. Under the old key the first captured rest would have been
applied to both types; that "before" is read from the capture order and the two rests, not re-run.
