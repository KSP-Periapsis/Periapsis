# Plan 1623 task

One sea rule (`TerrainDisplayRule.OceanBodyIds` = 5, 3, 12) for the sim's contact floor and water and for the heads' drawn water; Report bug's default repository is `github.com/KSP-Periapsis/Periapsis`.

Verify: `DenseAtmosphereDescentTests`, `ProceduralBodies347Tests`, the water, splash, debug-teleport, build-version and updater tests, quick tier, Godot build 0 warnings, `-harness deploy-debug`.

## Outcome

- Measured before the fix: a 18.7 t craft let go 2 km over the veiled world's land falls at 150 to 156 m/s and is down in 19 s, so there is no hover. Put on the veiled world's sea at 5, 5, it floats splashed at -2.5 m while the head draws no water and the sea floor lies up to 1,500 m below it. Ground below the datum covers 6,258 of 16,200 grid points there, 15,446 of 16,200 on the ocean moon, 2 of 16,200 on id 17 (no sea; contact now follows its ground) and 0 everywhere else.
- After the fix: sea in the sim equals water drawn for all 15 bodies with terrain. A craft on the veiled world's sea is splashed at -2.54 m over drawn water. The 2 km drop still reaches the ground in 19 s.
- Targeted tests: 246 passed, 0 failed, with the install. Quick tier: Data 1,325 passed (4 skipped), Sim 3,604 passed (1 skipped). Godot build: 0 warnings.
- `-harness deploy-debug` (low quality, Dummy audio, 30 fps, temp saves and settings): it fails the same way on `origin/main` without this change. A window-closing check fails, and the home landing does not come to rest, so the craft crashes and every later placement is refused, the new sea-planet landing included. The new `SeaCheck` step (splashed, within 10 m of the datum, water chunks drawn, `deploy-debug-debug-sea-planet.png`) therefore did not get to run on a live craft. The scenario is in `known-bugs.md`.

Not verified: the drawn water on the veiled world and the ocean moon was not seen in a picture. It uses the home sea's colours (the original's sea there is not blue). The tester's own craft and save are not in the repository.
