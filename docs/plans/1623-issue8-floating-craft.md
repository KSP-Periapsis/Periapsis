# Plan 1623: a craft on the veiled world floats and never lands (issue 8); Report bug points at the moved repository

## Problem

Issue 8 (tester, build 2026.11.11.3 b28f7a6): a small craft teleported to the veiled world (debug window) "floats and never lands"; the log has only the per-second time lines.
Also: the pause menu's Report bug opened the new-issue page of the old repository address; the repository moved to `github.com/KSP-Periapsis/Periapsis`.

## Cause (measured)

Not the descent. A `Kerbal 1` (18.7 t) let go at rest 2 km over the veiled world's land falls at 150 to 156 m/s at 4 to 5 atm and reaches the ground in 19 s; a 60 km orbit placed with "Allow dangerous" aerobrakes normally. No hover, no rails or rate-selector hold.

The sim and the head disagreed about which bodies have a sea:

- `BodyElevationSampler.FloorsContactAtDatum` held for every body with a stored height map, so the sim treated ground under the datum as sea (contact floored, buoyancy, splashed) on all of them.
- `TerrainDisplayRule.OceanBodyIds` (what the head draws water on) was the home body only.

On a 2-degree grid the veiled world's ground is under the datum at 6,258 of 16,200 points (to -1,500 m) and the ocean moon's at 15,446 of 16,200 (to -2,000 m). A craft put on that sea (`DebugLandOnSurface` at 5, 5) floats splashed at -2.5 m, with the drawn sea floor up to 1.5 km below and no water drawn: a craft hanging in the air that never lands. The third body with a floored datum and ground below it, id 17, has 2 of 16,200 points under -2 m (a basin to -178 m) and no sea at all: a stray false sea.

## Fix

- `TerrainDisplayRule.OceanBodyIds` = home body, veiled world, ocean moon (5, 3, 12): the three bodies whose scene carries an ocean root (`ProceduralTerrainReader`). One rule for both sides.
- `FloorsContactAtDatum` = a sea body, or a body with no terrain at all; every other body's contact follows its ground.
- The sim's water (`TryApplyWater`, `IsDeepWaterBelow`) acts only where `FloorsContactAtDatum` holds.
- `BugReport.DefaultRepositoryUrl` (and the README clone line) = `https://github.com/KSP-Periapsis/Periapsis`; the updater derives its repository from the same constant.
- Tests: `DenseAtmosphereDescentTests` (sea in the sim exactly where drawn, for every body with terrain; a craft on the veiled world's sea floats splashed at the drawn water; a craft let go at 2 km comes down). `-harness deploy-debug` gains a "sea planet 5,5" landing: splashed, within 10 m of the datum, water chunks drawn, `deploy-debug-debug-sea-planet.png`.

## Outcome

See the task doc.
