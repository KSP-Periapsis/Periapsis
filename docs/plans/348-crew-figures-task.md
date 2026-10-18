# 348 task - crew figures, skinned and animated

Read `docs/plans/348-crew-figures.md`, `AGENTS.md`, `docs/30-crew-figure.md`, plans 285 (EVA), 323, 335 (`SkinNodes`). Branch `348-crew-figures`. Godot head plus `data/` and `sim/`; Unity is frozen. Install content is read at run time only: never commit or copy it.

## Blocks

1. `data/Scene`: `CrewFigureSkin`, `CrewFigureReader`, `FigureClip` (`FigureCurve`, `FigureClipParser`), `FigureAnimator`; `FacilityModelExtractor.IncludeSkin`.
2. Bind-pose oracle and the spec's denominators as tests (`CrewFigure348Tests`); `FigureAnimator348Tests`.
3. `sim/Presentation/CrewAnimationRules.cs` (`CrewMotion`, `CrewClipTable`, `CrewAnimationController`); `DemoFreePlaySession.CrewMotionOf` and the flag-plant window; tests.
4. Godot: `CrewFigureActor`, `CrewFigureLibrary`, `SkinNodes` in floats, `FacilityTextures.Prepare`, the wiring in `VesselNodes` / `OtherVesselNodes` / `Boot`, the background prefetch.
5. Harness: `eva` close pictures and clip checks.
6. Docs: `docs/30` (q2 closed, measurements, `[H]` table), `docs/00-project-plan.md`, `godot/README.md`, the backlog stub.
7. Finish: `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set (two `Passed!` lines), the regression scenarios, merge by the guarded squash.

## Rules to keep

- The reader takes the data folder as an argument; no path to the install in code. A missing prefab is logged and the stand-in is drawn; a missing install is not a mode.
- `[H]` stays `[H]`: the clip table, the pack choice and the fidget timing are choices and are labelled so in `docs/30` and in the code.
- Agents' Godot runs: low quality (shadows off, Low preset, 960 x 540) unless the point is a picture; temp saves, content settings and game settings; one launch at a time.

## Checklist

- [x] 1 to 4: reader, animator, rules, figure, wiring.
- [x] 5: pictures of idle, walking, climbing, floating, the jetpack pose, the hanging chute and the female figure.
- [x] 6: docs.
- [x] 7: full test and regression (numbers in the report), squash merge.
