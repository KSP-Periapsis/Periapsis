# 2044 task: the small scan map from the big map's icon button

Plan: `docs/plans/2044-small-scan-map-from-big-map.md`.

1. `godot-modapi/Mods/ModUiContributions.cs`: `RailButton` on `ModToolContribution` (default true, documented).
2. `godot/Scripts/Hud.cs`: skip the rail button for `RailButton` false; wire `ScanMap.OpenSmallMap` to `TogglePanel(ScanSmallMap, ...)` after the windows exist.
3. `mods/ScanMap/Head/ScanMapHead.cs`: the small contribution is `RailButton: false`; `SmallMapIconBody` is `internal`; doc comments updated.
4. `mods/ScanMap/Head/ScanMapWindow.cs`: `SmallMapButton` and `OpenSmallMap`, as in plan 1699 (commit `143c1e32`).
5. `godot/Scripts/Harness/Map/MapCheck.ScanMap.cs`: steps 265 to 267 as in the plan's table.
6. `mods/ScanMap/README.md`: the rail description and the seams.
7. Verify: `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental` at 0 warnings; quick tier (Data and Sim `Passed!`); the scanmap harness phase with the mod on, and the PNG of the big map with the icon button and the open small map.
