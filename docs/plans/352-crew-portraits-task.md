# 352 task - live crew portraits

Read `docs/plans/352-crew-portraits.md`, `AGENTS.md`, `docs/30-crew-figure.md` (§5.3 to 5.5, §7), plan 348. Branch `352-crew-portraits`. Godot head plus `data/` and `sim/`; Unity is frozen. Install content is read at run time only: never commit or copy it.

## Blocks

1. `data/Scene`: `MecanimClip`, `PathHash`, `ParseNonLegacy`, `ToFigureClip`, `CrewFigureReader` `includeNonLegacy`, `FigureAnimator.EvaluateOver`; `MecanimClip352Tests`.
2. `sim/Presentation/CrewPortraitRules.cs` (`CrewMood`, `CrewPortraitController`), `CrewGLoad`, `CrewSpinRate`; tests.
3. Godot: portrait figure, `CrewPortraitTile`, `CrewPanel` (tiles, pager, details, EVA), prefetch.
4. Harness `eva -eva-script portraits`; pictures, expression change, frame cost.
5. Docs; backlog stub; full `dotnet test` once; guarded squash merge.

## Rules to keep

- The reader takes the data folder as an argument. `[H]` stays `[H]`: the clip-to-state table is a choice, labelled in `docs/30` and in the code.
- Updates at 15 fps and only while visible; 112 x 112 textures; at most 6 tiles per page.
- Harness runs: low quality, temp saves, content settings and game settings; one launch at a time.

## Checklist

- [x] 1 reader and tests
- [x] 2 rules and tests
- [x] 3 Godot portraits
- [x] 4 pictures and cost
- [x] 5 docs, full test, merge (see the plan's Outcome)
