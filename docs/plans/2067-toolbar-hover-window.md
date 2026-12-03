# Plan 2067: toolbar hover window and rail tooltips (mod buttons)

**Status:** implemented in worktree `C:/tmp/p2067-wt`, branch `2067-toolbar-hover-window` (from `ad3aad94`). Committed on that branch only; not pushed.

## Problem (owner)

1. In the space centre, hovering the clock rail button of Kerbal Alarm Clock (KAC, owner key `toolbar/2/ToolbarControl_NS.ToolbarControl`) showed an empty dark window with a close X at the bottom left (about x 8 to 175, y 836 to 855 at 1540x900) for about a second, until the rail tooltip appeared.
2. Every mod rail button should show a proper hover name. The KAC button said "ToolbarControl".

## Causes

1. **The empty window.** KAC's tooltip is a mod window (owner `ToolbarControl_NS.ToolbarControl`, id 12342, 175 x 20, no title). Its one Label ("Kerbal Alarm Clock Updated") sits in a ScrollView whose height is -8, so the scroll view's clip has no area and the label is never visible. The head still drew the window frame and the close X (`ExternalGuiLayer.Redraw`), so the player saw an empty box. Nothing in the head checked whether a mod window had anything visible to draw.
2. **The tooltip.** `ToolRail.SetExternalButtons` labelled a mod button with the last namespace segment of its owner (`owner[(LastIndexOf('.')+1)..]`). For KAC the owner is the wrapper type `ToolbarControl_NS.ToolbarControl`, so the tooltip was its class name. The same rule gave the other mods their class names (`GlobalEVEManager`, `FARDebugAndSettings`, `ChangelogAddonSpaceCenter`).

## Changes

- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `HasDrawableContent(ExternalGuiWindow)`: a non-screen window is drawn (and takes clicks) only when it has a title, or an element other than a scroll view that lies inside its clip with a visible area (a label with text, or any other element). A window with a title is unaffected. A window that gains content is drawn when it does.
  - `Ordered` leaves a window with no drawable content out of its front-to-back list, so `Redraw` and the hit test both skip it. Windows with content keep their order.
- `sim/World/ExternalGui.cs`: `ExternalToolbarButton` gets `Title` (default `""`, so existing call sites are unchanged).
- `modhost/Runtime/NativeModuleProvider.cs`: `ToolbarButtons()` sets each button's `Title` through `ToolbarTitle`. The title is, in order: (1) a display-name string field of the callback's target (`GivenNameOf`, the names in `GivenNameFields`, only plain short text: `IsDisplayName` rejects type names, paths, `_NS` and "ToolbarControl"); (2) the readable name of the mod's folder under `GameData` (`ReadableName`: a leading `NNN_` dropped, underscores and dashes spaced, camel case split); (3) the owner's namespace, readable. A type name is never the title. `ToolbarTitleLog` keeps one line per button for diagnosis (64 lines).
- `godot/Scripts/Ui/ToolRail.cs`: the rail rebuilds its mod buttons when a title changes, and labels each with `Title`, falling back to the owner's last segment only when the title is blank.
- `godot/Scripts/Harness/Hub/ToolbarHoverCheck.cs` (new harness scenario `toolbar-hover`, wired in `BootFlow.cs`): creates a game, enters the space centre, moves the pointer onto the KAC rail button and samples the host's windows and the drawn windows every 0.1 s for 1.5 s, with a picture at each sample. Writes `harness-toolbar-hover-<tag>.json` and `toolbar-hover-<tag>-*.png`. It finds the start menu through the scene tree when its screen callback has already fired, reads the tooltip through the current button (the rail may rebuild the button found first), and allows 900 s for the mod load and flight start.

## Evidence

Run folders (scenario, same mods as the standard list in `modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`, `-harness-stall 400`):

- Before (the window code unchanged, the title code in): `C:/tmp/p2067-runs/before6/`. Sample `hover-02` (0.7 s after the first hover frame) has the host window `ToolbarControl_NS.ToolbarControl` at (-1, 584), 175 x 20, title "", one ScrollView (height -8) and one Label that does not draw. Picture: `C:/tmp/p2067-runs/before6/toolbar-hover-before-hover-02.png` (the empty box with the X at bottom left, y about 584 to 604 at this 1152 x 648 picture).
- After: `C:/tmp/p2067-runs/after1/`. The host still holds the window, and `drawnWindows` is empty in all 16 hover samples and the rest and after samples. Picture: `C:/tmp/p2067-runs/after1/toolbar-hover-after-hover-02.png` (no box; the rail tooltip "Kerbal Alarm Clock Updated" shows beside the button).
- Failed launches before the final run (`before`, `before2` to `before5`) did not reach the flight in time, or the harness read a disposed button. The reasons are in the plan's history only: the disposed-button read is fixed (`CurrentButton()`), the menu lookup and the 900 s timeout are the harness changes above. The machine ran about 15 dotnet processes at once during these runs.

### Rail tooltips (every mod rail button, space centre)

| Key (owner) | Old tooltip (last namespace segment, pre-fix rule) | New tooltip (`Title`) |
|---|---|---|
| `toolbar/0/EVEManager.GlobalEVEManager` | GlobalEVEManager | Environmental Visual Enhancements |
| `toolbar/1/FerramAerospaceResearch.FARDebugAndSettings` | FARDebugAndSettings | Ferram Aerospace Research |
| `toolbar/2/ToolbarControl_NS.ToolbarControl` | ToolbarControl | Kerbal Alarm Clock Updated |
| `toolbar/3/KerbalChangelog.ChangelogAddonSpaceCenter` | ChangelogAddonSpaceCenter | Kerbal Changelog |

The old column is what the pre-fix label rule produces from the owner names (the run did not re-run the old build for it). The new column is read from the `after1` run's `buttons` list.

## Known limits

- The `Title` for a mod is read from its callback's target. A mod whose wrapper names nothing readable falls back to its folder name, so the tooltip is a folder-derived name, not the mod's own display name. Not checked for every mod in the standard list; only the four buttons above were in the scenario's space-centre rail.
- A window with no drawable content is still held by the native host and still takes no clicks; it is only left out of the head's drawing and hit test. A mod that opens a window whose content appears one frame later is drawn one frame later.
- The harness picture check uses the samples' `drawnWindows` list, which is the head's list after the fix.

## Verification

- Builds: `godot/Periapsis.Godot.csproj` 0 errors, 0 warnings (incremental, after each change). The `--no-incremental` builds and the quick tier are in the commit message and the hand-back.
