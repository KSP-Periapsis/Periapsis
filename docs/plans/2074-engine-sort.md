# Plan 2074: engine sort by thrust and Isp

## Problem

The editor's parts list sorts by name, mass, cost or size (plan 1230). An engine player picking an engine has no way to order the Engines category by what engines are for: thrust and specific impulse.

## Decision

- Two more keys in the existing sort dropdown: **thrust** and **Isp**. No new icon or button; the direction arrow applies to them as it does to the others.
- The keys are offered only where engines are listed: the Engines category, or a search whose result includes an engine part. Elsewhere the dropdown shows the four old keys. If a session key is an engine key and the grid moves to a list without engines, the key falls back to name (the direction stays).
- **Thrust** is the engine's `maxThrust` (kN) as the part card's Thrust line shows it: the config value, not corrected for the atmosphere. The config does not say whether that figure is the sea-level or the vacuum value of the original game; this plan does not guess, and it does not correct it. The first engine module that states a `maxThrust` is used.
- **Isp** is the **vacuum** specific impulse (s): the `atmosphereCurve` key at pressure 0 of the first engine module that has one, the figure the part card's Isp line shows as vacuum.
- A part with no such value (no engine module, or no `maxThrust` / no vacuum key) sorts **last in both directions**, in name order. This is the one exception to "descending is the exact reverse of ascending" (the rule for mass, cost and size, which stays as it was): an engine-less part is never listed above an engine.
- Ties keep the name order, as for the other keys.

## Changes

- `data/Parts/PartInfoLines.cs`: `EngineMaxThrustKn` and `EngineVacuumIsp` (the card's own readers, shared with the card's lines through `CurveAt`).
- `data/Parts/PartCatalogueQuery.cs`: `PartSortKey.Thrust`, `PartSortKey.Isp` (appended, so the dropdown's old indices hold); `SortBy` orders them through `SortByEngineValue`.
- `godot/Scripts/Ui/CataloguePanel.cs`: the dropdown's items come from `_sortKeys` (`ReconcileSortKeys`, run in `Rebuild`), not from the enum's index; the engine keys are offered per the rule above.
- `data/Strings/*.cfg` (all seven): `#PERI_cat_key_thrust` and `#PERI_cat_key_isp`. The Isp label is translated in every language (plan 1600's rule: a translated string may not equal the English one). English: "thrust", "Isp"; German "Schub", "spez. Impuls"; Spanish "empuje", "impulso específico"; French "poussée", "impulsion spécifique"; Brazilian Portuguese "empuxo", "impulso específico"; Russian "тяга", "удельный импульс"; Chinese "推力", "比冲".
- `tests/Periapsis.Data.Tests/PartCatalogueQueryTests.cs`: synthetic engines (thrust both ways, Isp both ways, a part with no thrust, a non-engine part last); one install-backed test over the stock Engines category (at least ten stock engines state each value; ascending and descending monotonic over the valued parts, the rest last; the descending valued order is the reverse of the ascending one).
- `godot/Scripts/Harness/Editor/EditorCheck.Catalogue.cs`: the old-key loop skips the engine keys; a new block selects Engines, checks six keys in the dropdown and the ordering both ways, and takes `editor-catalogue-sort-thrust.png` with the sort set to thrust, ascending.

## Verification

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): the first run had Data 1377 of 1378 (the one failure was the plan 1600 "translated, not copied" rule for the Isp label in five languages; fixed by translating the label, see Outcome). The rerun after the fix: Data 1378 of 1378 passed, Sim 6202 passed with 1 skipped (the existing skip, not one of ours).
- Targeted: `PartCatalogueQueryTests` and `OwnTextTests` with `PERIAPSIS_KSP_INSTALL` set to the stock install: 43 passed, 0 skipped (the install-backed stock-engine test ran).
- Harness: `-harness editor-catalogue` (see Outcome for the run and the picture).

## Outcome

Built on `2074-engine-sort` from `origin/main` (d7f3e726). Committed on that branch; not pushed.

- Plan 1600's rule caught the first version: "Isp" is the same word in English, German, Spanish, French, Portuguese and Russian, so each of those five languages got the translated term (see Changes). The first quick-tier run had one failure, which is now fixed; the rerun is in Verification.
- Harness `-harness editor-catalogue` (passed; `--max-fps 30`, background, temp roots): in Engines the dropdown lists six keys; the stock Engines category has 42 parts, and all 42 state a thrust and a vacuum Isp, so the "no engine value, sorts last" path is not exercised by the stock data (the unit tests cover it). Ascending thrust runs from `ionEngine` to `Size3EngineCluster`, ascending Isp from `sepMotor1` to `turboFanSize2`; both directions are monotonic in the harness check.
- Picture `editor-catalogue-sort-thrust.png`: the dropdown reads "Sort: thrust" with the ascending arrow, and the grid shows the 42 engines from the Dawn ion engine onwards. The picture was looked at; the label fits the dropdown in English.
