# 2022: a mod window first shown at the top left opens centred

Branch `2022-mod-window-center`, from `origin/experimental-native-modssupport` (bff8f3e4, plan 2018). Not pushed.

## Problem

Owner's request (2026-11-24, after plans 2012 and 2014): the IMGUI windows a mod draws (`GUI.Window`, `GUILayout.Window`, `GUI.ModalWindow`)
open in the top-left corner by default. They should open centred on the screen.

## Rule

- The first time a window (owner and id) is shown, if the mod placed it at the top left (its rectangle's x and y both within
  `GuiRecorder.TopLeftMargin` = 10 of 0, which covers the zero or default rectangle a mod uses before it lays out), the window is centred on the
  drawing area. A zero rectangle is sized by its layout first, so the window is centred on its first laid-out size, never on a zero size; a window
  with no size yet is judged again on the next pass.
- After that the window keeps the position the mod or the player gives it: a mod that passes back the rectangle it was answered with keeps the
  centred window, a mod that passes a rectangle of its own is obeyed, and a player's drag moves the window from where it is.
- A mod that ignores the answer (does not assign `rect = GUI.Window(...)`) is answered with the centred rectangle again on each pass, and the
  player's moves go to that answer.
- A window no pass shows is forgotten, so a window closed and opened again at the top left is centred again at its new size.
- A window a mod places away from the top left is not moved.

## Cause

The stand-in (`modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`, `Window`) answers a window with the rectangle the mod passed in (plus a
player's move), and the head (`godot/Scripts/Ui/ExternalGuiLayer.cs`, `KeptOnScreen`) only keeps it on screen with a 4 px margin. A mod that
passes a zero rectangle or (0,0) therefore opens in the top-left corner. Nothing in the chain knew the screen size.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`
  - `Window`: the first-show rule above, `Centred` (the rectangle passed and the one answered, for a mod that keeps or ignores its answer),
    `Shown` (windows a pass has shown). The centring happens after the window function has run and its size is final (layout growth and
    `FitOverflow` included).
  - `EndPass`: windows and centring entries that a published pass does not show are dropped.
  - `ScreenSizeProvider`: the drawing area's size, set by the head. Unset (no head, unit tests): nothing is centred.
  - `DrawTestWindow`: the harness's window, drawn through the same `Window` path (one label, optionally draggable). No mod is involved.
- `modhost/Runtime/NativeModuleProvider.cs`: `GuiScreenSize` (the head's screen size), `AddGuiPassStep` (a step run in every non-layout pass, as a mod's
  window is drawn), `DrawTestWindow` (the harness seam). The godot project cannot name the stand-in types (`HideModHostStandIns`), so the
  seams take primitives.
- `godot/Scripts/Ui/ExternalGuiLayer.cs` `_Ready`: sets `GuiScreenSize` from the head's visible rectangle (the same size `KeptOnScreen` uses).
- `godot/Scripts/Harness/Boot/ModWindowCheck.cs` (`-harness modwindow`), new phases after the existing ones (the existing checks are unchanged):
  - a harness window at 0,0 of 320x240, closed, then the same id at 0,0 of 520x380: each must open with its centre within 4 px of the drawing
    area's centre;
  - a press on the window's empty body and a drag of 120,60 px; the window must end 120,60 from where it was first placed, and stay there on
    the next frames;
  - every window's first shown rectangle (`firstShown`), and the centring checks (`centred`), are written to the JSON.
- `modhost/Tests/GuiWindowCentreTests.cs` (new): 9 tests (top-left centred on first show; zero rectangle sized by layout then centred; a window
  placed away from the top left not moved; no screen size, no centring; a mod that keeps its answer; a mod that ignores its answer; a player move
  after centring; a window closed and shown again is centred again).

## Measured (`-harness modwindow`, the full 60-entry list from `modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`,
install `<modded install>` (read only), screen 1152x648)

| window (first shown) | before (x, y) | after (x, y) |
|---|---|---|
| harness window 320x240, opened from rectangle 0,0 | 4, 4 (rectangle 0,0; edge margin) | 416, 204 (centre 576,324 = screen centre) |
| harness window 520x380, opened from rectangle 0,0 | 4, 4 | 316, 134 (centre 576,324) |
| harness window 520x380, dragged by 120,60 | 4,4 to 120,60 (no centring: the drag ended at its rectangle plus the move) | 316,134 to 436,194; still there on the next frames |
| Kerbal Changelog ("3 mods updated") | 396, 84 (unchanged) | 396, 84 (unchanged) |
| KSPe error box ("Houston, we have a Problem!") | 256, 84 (unchanged) | 256, 84 (unchanged) |

Before: `harness-modwindow-before.json` in `C:/tmp/p2022-runs/before3/out/` (failures: the two centring checks and the drag check).
After: `harness-modwindow-after.json` in `C:/tmp/p2022-runs/after/out/` (failures: none). Existing checks pass in both runs (Changelog wheel 150 px
and window at 396,84; error box wheel, label fit and scroll view).

Pictures (copied to the session scratchpad, not committed): `p2022-before-centred-a.png`, `p2022-after-centred-a.png`,
`p2022-after-dragged.png`, `p2022-before-centred-b.png`, `p2022-after-centred-b.png` under the scratchpad folder.

## Tests

- `GuiWindowCentreTests`: 9 of 9 passed; with `GuiLayoutSizingTests`, 17 of 17 passed (`Periapsis.ModHost.Native.Tests`).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, none failing: ModHost 456 passed, 8 skipped;
  Data 1377 passed; Sim 6222 passed, 1 skipped.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Known limits

- The `modwindow` scenario saw only the Changelog, the KSPe error box and the harness window in the menu and the space centre. A mod window
  that opens at the top left in another scene (flight, the editors) was not measured here, so the before list above does not show which mod
  windows the owner saw. The rule is verified on the harness window and in the unit tests, and it applies to every mod window.
- A mod that ignores its answer and also passes a different rectangle on a later pass is taken as the mod's own rectangle (the centring entry is
  dropped), as for any mod that moves its window.
- A window that a mod closes and opens again at the top left is centred again (its show is a first show). A mod that deliberately keeps a window at
  the top left across a close is not distinguishable from one that resets it to zero; the owner's rule says the first show.
- `GUI.DragWindow(Rect)` still makes the whole window draggable (the rectangle is ignored), as in plans 2010 to 2014.
- The screen size is the head's visible rectangle; the tool rail's column is not excluded (the window is centred on the whole screen, then kept
  left of the rail by `KeptOnScreen` if it reaches under it, as before).
