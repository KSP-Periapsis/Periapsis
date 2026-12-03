# Plan 2069: Kerbal Engineer's editor windows (close, reopen, placement, drag, header)

**Status:** done in the worktree `C:/tmp/p2069-wt`, branch `2069-ker-editor-windows`, based on `524e5261` (the mod branch when the work began). Not committed, not pushed. The origin branch has moved on since (2068 at `3c8c63f4`); the rebase is not done.

## Problem (owner, VAB and SPH, the mod list)

1. Kerbal Engineer (KER) shows several editor windows. Each closes with our X, but a closed one could not be opened again.
2. The two KER windows locked to the bottom (Vessel and Resources) have a transparent header that is hard to read.
3. Those two overlap the parts list (left panel).
4. Those two cannot be dragged.

## What the original does (KER's own settings, `KerbalEngineer/Settings/BuildOverlay.xml`, `BuildAdvanced.xml`)

- The Build window (`KerbalEngineer.Editor.BuildAdvanced`, title "KERBAL ENGINEER REDUX") is one window with its own toggles in its header (RCS, BODY, ATMOSPHERIC, ALL STAGES, SETTINGS, COMPACT). Its rail button (`KerbalEngineer.Editor.BuildAppLauncher`) turns the whole Build window on and off.
- The overlays (`KerbalEngineer.Editor.BuildOverlayVessel`, `...BuildOverlayResources`) are separate windows with their own open flags (`vesselOpen`, `resourcesOpen`) and `clickToOpen`. Each has a tab, a toggle KER draws in its screen layer above the window's top-left corner, 15 px up. The tab's caption is "VESSEL" or "RESOURCES". A click on the tab is KER's own open/close.

## Causes (measured, `C:/tmp/p2069-runs/base3/out/harness-editor-part-mods.json`, the baseline at `524e5261`)

- **Close.** Our X on an overlay had no route of its own. The provider's `GuiClose` found the lit rail button of the same namespace (`KerbalEngineer.Editor.BuildAppLauncher`) and pressed it, which switched the whole Build window off. The Resources overlay had no rail route and was only hidden in the head (`shownOff=none`). A hidden window stays hidden while the mod keeps drawing it, so it did not come back on a second rail press either.
- **Header.** The tab is an unstyled screen-layer toggle (`look=False`, `style=''`) drawn over the editor with no background. Its caption is barely readable.
- **Placement.** The reserved rectangles (`ModReservedHud`) held the top bar and the staging only. The parts list (`CataloguePanel`) and the bottom bar (`SymmetryBar`, the Symmetry and Axes row) were not registered, and nor was the editor's mod rail (`ExternalSceneHost`'s own rail). The overlays are locked to the bottom of the screen by KER (y = screen height - h), so the first-show placement and the per-pass check (`WindowSpot`) moved them only from the four panels that were registered.
- **Drag.** Both overlays report `draggable=false`: KER never calls `GUI.DragWindow` for them. The head sends its move only for a draggable window.

## Changes

- `modhost/Runtime/NativeModuleProvider.cs`: `GuiClose` closes a KER overlay by its tab (a click on the toggle in its screen layer, `OverlayTabOf`) before any rail route. A click on the tab reopens it (the head's Press on the tab sends the same click). The Build window keeps the rail route.
- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`:
  - **Player move.** `PlayerMoves` keeps a window's total move while it is shown. A window the player has moved is placed at its last answer plus each new move (`LastAnswers`), so a mod that places its window again on every pass (KER's bottom lock) no longer undoes the move. This is a rule for every window the player moves, not only KER's.
  - **Tab attachment.** `AttachOverlayTabs` (run at the end of each pass, after the windows' final answers) puts each overlay's tab at its window's top-left corner, 15 px above it. A closed overlay keeps its tab at the last place it was shown (`TabAnchors`).
  - `OverlayTabOwnerPrefix`, and `WindowNotes` (the last input pass's passed, move and answer per window; a diagnostic the harness reads).
- `modhost/Runtime/GuiWindowModels.cs`: every `KerbalEngineer.Editor.` window is movable (`Movable`).
- `sim/World/ExternalGui.cs`: `ExternalGuiOwners.KerOverlayPrefix` and `KerEditorPrefix`, the shared names (the stand-in is a separate assembly and keeps the literal; `GuiPlayerMoveTests` pins the two equal).
- `godot/Scripts/Ui/CataloguePanel.cs`, `SymmetryBar.cs`, `ExternalSceneHost.cs`: the parts list, the bottom bar and the editor's mod rail are registered with `ModReservedHud` (placement only; no rail or panel moves).
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: an overlay's tab is drawn on the window style's opaque background (`UiTheme.WindowBg`, outline `UiTheme.Outline`), so its caption reads.
- Harness: `editor-part-mods -mods-ker-windows` (`godot/Scripts/Harness/Editor/EditorCheck.KerWindows.cs`, router in `EditorCheck.PartMods.cs`). It opens the VAB with the Kerbal X, presses the KER rail button, then closes each window by its X (overlays first), checks each is gone, reopens each by its own route (tab click, rail button), checks no overlay covers a head panel, and drags the Vessel overlay by the head's move (-60, -40), checking that the window and its tab moved together.
- Tests: `modhost/Tests/GuiPlayerMoveTests.cs` (5 cases): a window the mod places again keeps the move; a window that keeps its answer gets it once; a mod that passes another place does not undo the move; the overlay tab sits on its window's top-left corner after a move; another mod's window has no overlay tab; the stand-in and sim prefixes are equal.

## Evidence

Harness runs (`--max-fps 30`, `--audio-driver Dummy`, `--log-file`, temporary `-saves`, `-content-settings`, `-game-settings`, the standard mod list in `modhost/README.md`):

| Run | Build | Result |
|---|---|---|
| `C:/tmp/p2069-runs/base3` | `524e5261` (baseline), 1280x720 | Vessel's X turns the Build rail button off (all windows go); Resources hidden only in the head (`shownOff=none`); both overlays `draggable=false`, at (330,599) and (510,573), over the parts list |
| `C:/tmp/p2069-runs/before1080` | `524e5261`, 1920x1080 | Overlays over the parts list (x 330 to 505 on a 92 to 525 list) |
| `C:/tmp/p2069-runs/fix4/out` | this branch, 1280x720 | `passed: true`. Closes: both overlays by tab (`decision ... tab=...`), the Build window by the rail. Closed step: no KER window shown. Reopen: both tabs clicked, the Build window by the rail. Overlays cover no head panel. Drag: Vessel (560,497) to (500,457), tab (560,482) to (500,442), `windowMovedBy` and `tabMovedWithWindow` true |
| `C:/tmp/p2069-runs/after1080/out` | this branch, 1920x1080 | `passed: true` (same flow) |

Pictures (all looked at): `base3/out/ker-windows-open.png` (before, 1280x720), `before1080/out/ker-windows-open.png` (before, 1920x1080), `fix4/out/ker-windows-{open,closed,reopened,dragged}.png` (after, 1280x720), `after1080/out/ker-windows-{open,closed,reopened,dragged}.png` (after, 1920x1080).

Measured after the fix (1280x720, `fix4`, `reopened` and `dragged` snapshots): the Vessel overlay at (560,497) 175x121 with its tab "VESSEL" at (560,482); the Resources overlay at (592,336) 234x147 with its tab "RESOURCES" at (592,321). After the Vessel drag, Vessel is at (500,457) with its tab at (500,442), and Resources moved to (592,304) to keep clear of it (a host placement, not a player move). Both tabs are on the window style's opaque background. The Build window is at (338,66) 852x168.

Modhost tests: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter GuiPlayerMoveTests|GuiEventPassTests|GuiLayoutSizingTests`: 24 passed, 0 failed.

## Limits (not fixed here)

- **At 1280x720 the Build window cannot clear the parts list and the staging at once.** It is 852 px wide, and the space between the parts list (right edge about 545) and the staging (left edge 843) is about 300 px; with the list and the staging both reserved, no place is clear (the least-overlap place is chosen). In `fix4` it covers the parts list header (x 337 to 545, y 66 to 232) and clears the staging and the rail. At 1920x1080 it clears all of them (`after1080`).
- **A player's move of an overlay is not kept across close and reopen.** The move is forgotten when the window is not shown (so a mod that keeps its own rectangle does not count the move twice); a reopened overlay goes back to its placed home.
- **The drag is the head's move, injected by the harness** (the same `ExternalGuiInput.Move` the head's pointer motion sends). A real pointer drag was not run.
- **Diagnostics.** `WindowNotes` and `WindowNote` are kept for the harness; remove them when the drag is settled.

## Verification

- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors each.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost.Native 539 passed, 8 skipped; Data 1389 passed; Sim 6235 passed, 1 skipped; none failed.
- Targeted: `GuiPlayerMoveTests`, `GuiEventPassTests`, `GuiLayoutSizingTests` (24 passed); harness `editor-part-mods -mods-ker-windows` at 1280x720 and 1920x1080 (both `passed: true`).
