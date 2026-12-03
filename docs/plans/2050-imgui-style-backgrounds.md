# 2050: mod IMGUI windows ignore their styles' backgrounds, heights and window colours

Branch `2050-imgui-style-backgrounds`, from `origin/experimental-native-modssupport` (6f9a970d, plan 2049). Not pushed.

## Problem

Owner's report: mod immediate-mode windows still look poor after plans 2046 and 2049 (Kerbal Alarm Clock most of all). Plan 2049 named three
causes it did not fix: a `GUIStyle`'s background is not recorded (the stub's `Texture2D` kept no pixels a style could show, and the element kept only the
style's name), a row of controls does not follow the IMGUI height rules (a style's `fixedHeight` and `stretchHeight` were ignored, so a text toggle and
picture buttons in one row did not line up), and a window given its own style had its frame and title drawn in the head's colours.

## Cause

- `GuiStyleState.background` was recorded nowhere: `GuiElement` had no look, so a control drawn with a mod's style was drawn in the head's fill and frame.
  The stand-in `Texture2D` already kept the pixels a mod set (plan 1624: `SetPixel`, `SetPixels`, `SetPixels32`, `LoadImage`, `Apply`), so the pixels were
  there to draw; nothing carried them to the head.
- `GuiSizes.Text` ignored `GUIStyle.fixedHeight` (IMGUI: it overrides the height the control would calculate). `GUILayout` rows never gave a control the
  row's height (`GUIStyle.stretchHeight`); a control in a row stayed at its own height at the row's top.
- `GuiRecorder.Window` took the style only for its padding; the head drew the title in `UiTheme.Text` and the frame in the head's fill.

## Change

- Stand-in (`modhost/Stubs/UnityEngine.IMGUIModule/`):
  - `GuiStyleLook.cs` (new): what a style paints, per state (normal, hover, active, on): the background picture, the text colour and the border.
    `GuiStyleLook.Of(style)` returns null unless some state has a background that shows (`Texture2D.PeriapsisHasVisiblePixels`): the stand-in
    skin's backgrounds are clear 1 x 1 textures and paint nothing, so a skin-styled control keeps the head's fill as before.
  - `GuiElement.Look` and `GuiWindow.Look`, set in `Context.Add` and `GuiRecorder.Window` from the style.
  - `GuiStyleState.OwnBackground` (internal): the background the mod set, not the getter's shared blank.
  - `GuiSizes.Text`: `style.fixedHeight` (when above 0) is the height.
  - `Draw`/`End`: a control whose style has `stretchHeight` in a horizontal group is recorded in the group (`LayoutGroup.Stretched`) and takes the
    row's height when the row ends. Controls that do not stretch keep their own height at the row's top.
- Stand-in texture (`modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`): every write to the pixels counts (`_pixelWrites`), and
  `PeriapsisHasVisiblePixels` is kept per count (one scan after each change). No new pixel storage: the texture already kept its pixels.
- Model: `sim/World/ExternalGui.cs` gains `ExternalGuiStyle` (four published-texture keys, four text colours, the border), and `Look` on
  `ExternalGuiElement` and `ExternalGuiWindow` (the window's is a trailing optional parameter). `modhost/Runtime/GuiWindowModels.cs` publishes each
  state's picture through `NativeModuleProvider.PublishedTexture` (the key a texture element gets) and compares the look in `SameElement`/`SameWindow`.
- Head (`godot/Scripts/Ui/ExternalGuiLayer.cs`):
  - `DrawStyleBackground`: a picture stretched over the rectangle, or nine-sliced by the style's border (corners and edges keep their size, in texture
    pixels; a border larger than the rectangle is halved).
  - `StyleFill`: the state a control is in (on toggle, held over, hovered, normal; a state the mod gave no picture for shows the normal one). Labels,
    boxes, buttons and button-drawn toggles draw their picture in place of the head's fill and frame; their text takes the state's colour.
  - Windows: a window whose style paints a background draws it in place of the head's frame; its title takes the style's normal text colour.
  - `UpdateHover` (in `_Process`): the control under the pointer (`Hit`, read only) and whether the left button is held. Only a control with a look
    is redrawn when the pointer moves onto or off it. The press itself is untouched (plan 2047 owns click handling).
- Harness: `godot/Scripts/Harness/Boot/ModWindowControls.cs` `Dump` gives each element its look (the states that paint, the border).
- Tests: `modhost/Tests/GuiStyleLookTests.cs` (new, 8): a texture keeps the pixels a mod sets and says whether any shows, a write after a check is
  seen; a button with a painted style records its backgrounds, state colours and border; a skin-styled control and a clear background record nothing;
  a window records its style background and title colour; `fixedHeight` overrides a button's height; a `stretchHeight` control takes its row's height
  and a plain one keeps its own; a painted texture is published under a readable key.

## Measured

Harness: `-harness editor-part-mods -mods-flight-computers`, the standard list (`modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`,
`PERIAPSIS_MODHOST_NATIVE_MODS` = that list), install `KSP-modtest` (read only), `--max-fps 30`, `-harness-stall 900`, `--audio-driver Dummy`,
temp `-saves`, `-content-settings` and `-game-settings`. Before: the plan 2049 run of the same commit (`C:\tmp\p2049-runs\after`, not re-run).
After: `C:\tmp\p2050-runs\after`.

| | before (`p2049-runs\after`) | after (`p2050-runs\after`) |
|---|---|---|
| KAC window: elements with a style look (`look` in the dump) | not recorded (no look field) | 0 of 12 (all `look: null`) |
| Exit code | 1 (the known MissingFieldException check) | 1 (the same check; 12 mod exceptions, as before) |

Pictures: `C:\tmp\p2049-runs\after\flight-kac.png` and `C:\tmp\p2050-runs\after\flight-kac.png`, and the MechJeb frame
`flight-mechjeb-ker.png` in both. The KAC window and the MechJeb, Flight Engineer and Ascent Settings windows draw as before.

The result is honest: none of the mod windows this scenario opens has a style with a visible background, so nothing in these pictures changes.
The new path is covered by the unit tests, not by a picture. The before run is the plan 2049 run of the same commit (6f9a970d), not re-run.

## Tests

- Targeted (`GuiStyleLookTests`, `GuiPictureControlTests`, `GuiLayoutSizingTests`, `GuiPressTests`, `GuiWindowTitleStripTests`): 33 passed, 0 failed
  (8 of them new).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1389 passed; ModHost Native 508 passed, 8 skipped; Sim 6222
  passed, 1 skipped; 0 failed (three `Passed!` lines).
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done

- **Window chrome beyond the style.** The close X, the title strip's height and the fallback font are the head's (plans 2033, 2034, 2036).
- **Texture2D.LoadRawTextureData** is still a no-op (a mod that writes its pixels that way keeps none). Not on the path of the styles here.
- **Toolbar cells and text fields** take no style picture: the head draws their own fill.
- **Stretched heights** only in a horizontal group, for direct children (a control in a vertical group in a row keeps its own height).
- **`fixedWidth`** is not applied (only the height is, as this plan was asked).
- **Hover and held states** are read from the pointer in the head: a mod's `onHover`/`onActive` states are not recorded (only the four states above).
