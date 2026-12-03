# 2041 task: find and fix the editor's blue pixel

Plan: `docs/plans/2041-editor-blue-pixel.md`.

1. Run `-harness editor` without the native mods and with the full list (`modhost/README.md`), `PERIAPSIS_MODHOST_NATIVE=1` for the second. Read
   the corner pixels (0..12, 0..12) of `editor-empty.png` in each run. Done: plain has none, mods has a cyan dot at (4,4).
2. Add the readout (`godot/Scripts/Harness/Editor/EditorCheck.Corner.cs`, called from the `editor-empty` step of `EditorCheck.cs`). Run it with the
   mods. Done: three FAR `EditorGUI` windows, 1 x 1 px at (4,4).
3. Fix in `godot/Scripts/Ui/ExternalGuiLayer.cs` `Redraw`: skip windows under `MinWindowSide` (2 px). Rebuild with `--no-incremental`, rerun the mods
   run (`d-fixed`), check the corner: no bluish pixel, (4,4) = 60,60,56.
4. Build `godot/` and `Periapsis.sln` with `--no-incremental`: 0 warnings. Quick tier: three `Passed!` lines.
5. Crops for the report: `scratchpad\p2041\before-corner-zoom.png` and `after-corner-zoom.png` (13 x 13 px scaled to 260 x 260, nearest neighbour).
6. Commit on `2041-editor-blue-pixel`. Not pushed.
