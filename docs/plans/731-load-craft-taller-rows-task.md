# Task 731: taller load-craft rows

1. `godot/Scripts/Ui/CraftPicker.cs`: picture 192 x 108, row height follows.
2. `godot/Scripts/ThumbnailCapture.cs`: craft pictures 640 px wide, transparent background, RGBA PNG; drop the backdrop quad.
3. `godot/Scripts/Editor/EditorCheck.cs`: update the thumbnail checks.
4. Verify: `-harness editor` at 1152x648, 1280x720, 1600x900 (temp `-saves`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`); view `editor-craft-list-thumbnails.png`.
5. Build `sim/` (net8.0 and netstandard2.1) and `godot/`; `dotnet test Periapsis.sln` prints two `Passed!` lines.
