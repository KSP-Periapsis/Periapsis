# 1719 task - Editor: see into fairings and cargo bays

Work in the worktree of branch `1719-editor-see-through-fairings`, from origin/main. Plan: `1719-editor-see-through-fairings.md`.

Steps:
1. `godot/Scripts/FairingShellNodes.cs`: keep each instance by its root (`Of(holder)`), `Expand(bool)` (panels hinge at their bottom edge).
2. `godot/Scripts/Editor/EditorScene.cs`: `SetSeeThrough`, `SeeThroughTransparency`, the expanded set (`ToggleFairingExpanded`, `IsFairingExpanded`), re-apply in `Rebuild` and `SetFairingShell`, see-through reset on rebuild.
3. `godot/Scripts/Editor/EditorPlacementController.cs`: `RawTopIndexUnderCursor`, `SeeThroughEligible`, the pass-through in `SurfaceHitUnderCursor`.
4. `godot/Scripts/Editor/VesselEditor.cs`: `RefreshSeeThrough` next to `RefreshHoverOutline`, the expand request handler.
5. `godot/Scripts/Ui/EditorPartWindows.cs` and `sim/Presentation/PartWindowModel.Editor.cs`: the expand row and action, the `fairingExpanded` argument of `BuildEditor`.
6. `data/Strings/*.cfg`: two keys in all seven files.
7. Harness: `godot/Scripts/Harness/Editor/EditorCheck.SeeThrough.cs`, scenario `editor-seethrough`, wired in `EditorCheck` and `BootFlow`.
8. Verify: `dotnet build godot/Periapsis.Godot.csproj` and the sim with 0 new warnings; the quick tier; the harness scenario with `--max-fps 30 --audio-driver Dummy`; look at the screenshot.
9. Commit (message "1719: ... (#12)") on the branch; squash-merge to main from a fresh worktree; push; merge origin/main into `experimental-native-modssupport` and push.
