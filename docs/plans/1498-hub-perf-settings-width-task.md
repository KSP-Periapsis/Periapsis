# Task 1498: hub performance breakdown and settings width

Measurement is recorded in `1498-hub-perf-settings-width.md`. Code: `SettingsGeneralPage.Note` (wrapped captions), the General width check in `SettingsMenuCheck`, `-tour-shadow-distance` in `TourCheck`. Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), quick tier, `-harness settings-menu` at 1152x648 and 1920x1080 (`generalWidth` about 692).
