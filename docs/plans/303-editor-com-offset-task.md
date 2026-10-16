# 303 task: editor CoM offset

1. [x] `CraftAssemblyPart.CoMOffsetOf` shared; `CraftAssembly.Build` uses it.
2. [x] `EditorAssemblyDraft.Snapshot(partCatalogue)` carries the offset; `EditorStageAnalysis.Analyse` passes its catalogue.
3. [x] Tests: `EditorComOffset303Tests` (hand-summed 2 parts; Aeris 4A and Kerbal X editor = flight within 1 mm).
4. [x] known-bugs entry removed; plan 297's Open bullet superseded by this plan.
5. [x] Full `dotnet test Periapsis.sln` with install: Sim 2,806 pass; Data 999 of 1,000 (TerrainBuildQueueTests prebake timing, outside this change). Godot `editor`, `editor-staging` pass; `editor-gizmo` fails only `Sph floor height 0.08 vs 0.100`, identical on origin/main (stash test). Unity not changed, not compiled.
