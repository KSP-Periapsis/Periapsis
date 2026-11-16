# Plan 1733: a Radial twin of a wheel on a Radial truss pair is its reflection, so turning one wheel down turns the other down

**Status:** done (implemented on branch `1733-nested-radial-twin-rotation`; owner report 2026-11-16)
**Fixes:** nothing in known-bugs (the bug was reported directly by the owner on main).

## Problem
Owner build (2026-11-16, main): a truss in the centre, two trusses pointing outward placed with Radial 2x, then two TR-2L wheels (`wheelMed`) placed with Radial 2x, one on each truss. Rotating one wheel so it faces down turns its twin to face up. The twin must stay the exact reflection of the primary, so both face down. The owner's screenshot (`C:\Users\mariuse\AppData\Local\Temp\claude\6b4743c8f8b9adeb\478a72db-4a72-47e5-b07d-7e2f36b5bb76\images\1.webp`) shows the left wheel's suspension mount above its wheel and the right one below.

## Diagnosis
The move and turn path was not at fault. `EditorAssemblyDraft.TwinLocalDelta` converts a delta by the two members' own flip axes, and for a pair of wheels with the same flip it returns the delta unchanged, which is right for a reflection. The fault is that the wheel's twin had no flip at all.

- `EditorPlacement.SurfaceNodeDirection` returned null for any part whose name contains "wheel" (plan 353, which turned a wheel's twin about the vertical so it stays upright). A null node direction means `EditorSymmetry.ReflectAcrossPair` is never asked for a flip, so the twin is stored with `MirrorAxis = -1` (a turned copy).
- A turned copy of an unflipped mesh is a rotation, never the mirror image. Under a flipped parent (the truss twin, which is a reflection) the wheel twin is then wrong in the world: the pose conjugated by the parent's reflection gives the opposite sense of turn. Rotating the primary about its axis turns the twin about the same local axis, which in the world is the opposite turn, hence up for down.
- Measured with a unit test on the owner's build (synthetic truss and wheel with the same placement path): the wheel's twin has `MirrorAxis = -1` while its truss twin is flipped. The probe points of the nudged pair then miss their reflections (the test failed on the flip assertion before the fix).
- Plan 638 made every Radial twin the true reflection, and plan 653 relies on that. The wheel exclusion was the one place a surface-mounted Radial twin was not a reflection; it predates 638 (plan 353 chose the turn to keep wheels upright before the flip existed).

## Fix
- `EditorPlacement.SurfaceNodeDirection` no longer excludes wheels (a wheel's surface node is its mount axis, like any other part's). A surface-mounted wheel's Radial twin is now the reflection of the primary (`ReflectAcrossPair` with a flip axis), so `TwinLocalDelta` moves and turns it exactly as the reflection, at any depth of nesting: the stored poses are absolute, so a flip on the wheel alone is the right description whatever the parent's flip.
- Gear and legs keep their exclusion of the vertical as before (plan 633/638 tests unchanged).
- `TwinLocalDelta` is not changed.

## Checks
- Unit test `EditorRadialMove653Tests.Nudging_a_wheel_on_a_Radial_girder_pair_turns_its_twin_as_the_reflection_of_it_whichever_one_is_nudged`: the owner's build in synthetic parts (a tube root, a truss pair, a wheel pair on the first truss), six moves and turns of each member, probe points within 1e-9 m of the reflection. Fails before the fix (the twin has no flip), passes after.
- Related suites (`Radial`, `Fixes353`, `Symmetr`, `Rover`, `Wheel` filters, 402 tests, 1 skipped install test) pass after the fix.
- Harness: `-harness editor-fixes -sym638 wheelnest` (new mode in `godot/Scripts/Harness/Editor/EditorCheck.Reflection.cs`) places the owner's build through the real hover and click path and checks the drawn wheels against the reflection across the tube's centre plane, placed and after 12 nudges (a move and a 90 degree turn about each axis, the primary then the twin). Numbers and screenshots are in the Outcome section below.

## Outcome
- `-harness editor-fixes -sym638 wheelnest` (owner's build, VAB): 13 of 13 measurements (placed, then after each of 12 nudges: a move and a 90 degree turn about each axis, the primary then the twin) have a worst reflection error of 0.000 mm over 2278 drawn vertices, holder determinants +1 and -1. The same twin drawn only turned would be 1166 mm from the mirror image, so the check separates the two. The primary's flip is -1, the twin's is 2 (the wheel's own axis 2, the mount axis).
- The harness pictures (`wheelnest-placed.png`, `wheelnest-nudged.png`) show the editor's panels over most of the view and only one wheel at the edge, so they do not show the pair; the numbers above are the evidence.
- Unit: `Nudging_a_wheel_on_a_Radial_girder_pair_...` fails before the fix (the twin has no flip) and passes after; the related 402 tests pass.
