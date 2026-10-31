# Backlog: finish the harness folder move (rest of plan 780)

Plan 780 moved the scenario checks under `godot/Scripts/Harness/` (`Flight`, `Effects`, `Terrain`, `Science`, `Eva`,
`Audio`, `Iva`, `Hub`, `Map`, `Boot`) and renamed five plan-numbered partial files to topic names. Left for a follow-up,
to avoid colliding with other work in flight:

- `godot/Scripts/Editor/EditorCheck*.cs` (40 partial files) into `Harness/Editor/`, with the plan-numbered ones
  (`Move764`, `Placement754`, `Reattach755`, `Sym633`, `Sym638`, `Drill664`, `Elevon665`) renamed or folded into topic files,
  their `-sym638`-style flags given topic names with the old flags kept as aliases.
- `godot/Scripts/Tracking/TrackingCheck.cs`, `TourCheck.cs` (the coast checks) into `Harness/Tracking/`.
- Harness-only helpers still beside game code: `ImageCompare.cs`, `FxShots.cs`, `Boot/MenuShot.cs`, `Boot/FlowCheckInput.cs`,
  `Boot/IBootFlowCheck.cs` (check what the game itself uses first), `Boot/BootCheck` is moved already.
- Plan-numbered flag values kept as they are (for example `PERIAPSIS_MAP_PHASE=markers739`): add topic names as aliases.
