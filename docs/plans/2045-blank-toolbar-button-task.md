# Plan 2045 task: the blank toolbar button of the mod rail

Companion of `2045-blank-toolbar-button.md`.

## Steps done

1. Reproduce: `-harness editor-part-mods -mods-button-lifecycle` with the standard mod list (`modhost/README.md`), `-install` on the read-only
   mod-test install, temporary `-saves`, `-game-settings` and `-content-settings`, `--max-fps 30`, `--log-file` in the run folder.
2. Find the registrant: the stand-in logs each `AddModApplication` (owner, scene mask, texture) at info level. Owner
   `ToolbarControl_NS.ToolbarControl`, scenes `-1`, texture unnamed 38x38 (the Kerbal Alarm Clock icon).
3. Rail fix: `godot/Scripts/Ui/ToolRail.cs` draws `GenericModGlyph()` for a mod button with no picture to show.
4. Check: `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs` (`PictureLoaded`, tooltip test) and the main-menu diagnostics.

## Commands

```
dotnet build godot/Periapsis.Godot.csproj --no-incremental        (0 warnings)
dotnet build Periapsis.sln --no-incremental                        (0 warnings)
dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"   (ModHost, Data, Sim: three Passed! lines)
"$GODOT_BIN" --path godot --audio-driver Dummy --max-fps 30 --log-file <run>/godot.log -- -harness editor-part-mods -mods-button-lifecycle -harness-stall 900 -out <run> -install <KSP-modtest> -saves <run>/saves -game-settings <run>/gs/settings.cfg -content-settings <run>/content.json
```

with `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` (the list in `modhost/README.md`) and `PERIAPSIS_MOD_LOG=info` for the
registration lines.

## Results

- Quick tier: ModHost 488 passed (8 skipped), Data 1388 passed, Sim 6222 passed (1 skipped). No failures.
- Lifecycle harness on the branch: `passed: true`, no failures.
- Build: 0 warnings.
