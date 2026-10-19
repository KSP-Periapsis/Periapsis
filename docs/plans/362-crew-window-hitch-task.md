# 362-crew-window-hitch-task.md - task list

- [x] Hitch probe in the `portraits` script: `coldOpenHitch`, `openHitch`, `evaHitch`, `evaFigure`; baseline numbers
- [x] Find where the time goes (segment timings): engine-side builds, the craft rebuilt on EVA, the lock held by the prefab read
- [x] `CrewFigureLibrary`: `Ready` (own lock), `MaterialSteps`, `Prebuild`, `SeedFor`
- [x] `CrewWarmup`: stepped warm-up under a 4 ms budget; shaders compiled in a throwaway viewport
- [x] Portrait tiles: lazy viewport, wait for `Ready`, one figure and one tile per frame; `CrewPanel.Prewarm`
- [x] EVA: hand a left craft over (`VesselNodes` stash and adoption), `Prepare` before the other vessels, the person's lowest point without walking faces
- [x] Hatch: `AirlockData`, `GoEva` exit with clearance from the part boxes, boxes at the attitude now; harness checks
- [x] Keys: A/D turn, Q/E strafe; catalogue, 323 test, 358 harness labels
- [x] Tests: `AirlockData362Tests`, `Airlock362Tests`, the swap
- [x] Harness regressions: `portraits`, `hatch` (Kerbal X and Aeris 4A), `ground`, `controls`, `collide`, `orbit`, `chute`
- [x] Docs: this plan, README rows, project plan
- [x] Full `dotnet test` once; guarded squash merge
