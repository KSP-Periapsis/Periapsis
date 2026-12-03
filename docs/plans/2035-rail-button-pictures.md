# Plan 2035: mod rail button pictures

**Branch:** `2035-rail-button-pictures` (from `experimental-native-modssupport`). **Source:** the click-through review of every mod window (PNGs in the owner's review scratchpad, items 1 to 3).

## Problem

The review found three kinds of empty rail button and window, in the space centre, the editor and the flight.

1. **The ToolbarControl row.** The review saw a grey pill with no picture and no action.
2. **Empty square buttons.** Rail buttons with no picture, MechJeb's "MJ", and SCANsat's scan map squares.
3. **A narrow empty strip "SCAN_Tool..." in flight**, next to the stage stack.

## Causes

### Rail row 1: ToolbarControl (owner `ToolbarControl_NS.ToolbarControl`)

- The row is not the Toolbar Controller's own button. It is the button of `StockAlarmClockDisabler`, registered through ToolbarControl's
  `AddModApplication`, and its picture is a 38x38 alarm clock PNG (`GetTexture` returns the file's pixels). The texture has no name, so the
  picture name is `external-texture:N:` (an empty name after the key's colon). The name is cosmetic; the picture loads (115 visible pixels).
- The button presses and reaches the mod (`reached` true), but no window opens. The disabler's click path goes to the stock alarm clock app,
  which the disabler turns off. Not fixed: the original's behaviour in this case is not verified (no reference run with the stock app).
  **Open**, see below.
- The Toolbar Controller's own wrench (`001_ToolbarControl/PluginData/Textures/toolbar_38.png`) is not on the stock rail in this build. Its
  picture decodes (38x38, 510 visible pixels, `RailPictureFileTests`).

### Rail row 2: empty squares and MJ

- **WBI's Kerbal Actuators button** (`KerbalActuators.WBIVTOLAppButton`): its picture is `WildBlueIndustries/001KerbalActuators/Icons/VTOLAppButton`,
  a **DDS** file (DXT5, 128x128). The GameDatabase stand-in only decoded PNG, so the texture had no pixels and the rail drew an empty button.
  **Fixed:** `DdsTextureFile` (DXT1 and DXT5 base level, rows flipped to the stand-in's order) is read by `NativeModuleProvider.ReadTextureFile`,
  and `GameDatabase.GetTexture` offers `.dds` files to that hook (`Science.cs`). The decoder is the bundle reader's `BundleTextures.Pixels`.
  Measured: 128x128, 3384 visible pixels; the rail shows it (`2035-after-wbi-vtol-button.png`).
- **MechJeb** (`MuMech.MechJebModuleMenu`): the picture is `MechJeb2/Icons/MJ2`, a 24x24 PNG that is itself the letters "MJ" (181 visible pixels).
  It loads; the text is the mod's own art, not a missing icon. No change.

### Window 3: "SCAN_Tool..." strip and the scan map squares

- The title is SCANsat's own IMGUI window `SCAN_Toolbar` (the flight toolbar strip), shortened to "SCAN_Tool…" by the title fit (plan 1633).
  The strip is narrow because its toggles are drawn with SCANsat's icons, which come from the `Resources/scan_icons.scan` asset bundle
  (`SCAN_UI_Loader.loadIcons`). Those textures do not reach the window's elements, so the toggles are empty boxes.
  The scan map's empty squares have the same cause (the bundle textures are not resolved).
  **Open.** Not checked in code this pass: which bundle objects the loader asks for, and which are missing from the stand-in.

## Harness

- `editor-part-mods -mods-scene-toolbar` (`EditorCheck.ModScenes.cs`) now checks every visible rail's mod buttons in the editor, the space
  centre and the flight (`CheckRailPictures`, `railPictures-<scene>` in the report). A button passes when its mod gave no picture name (its text
  label) or when its picture is published with visible pixels and the rail drew it. Each published picture is saved to the run folder as
  `rail-<scene>-<owner>.png`. The flight leg (Kerbal X launched from the editor) is new in that scenario.
- `editor-part-mods -mods-button-lifecycle` reports `picture` (size and visible pixels) and `railNoPicture` per stage.
- A rail check that read the icon's texture from the button's direct children always found none; the check now searches the whole button
  (`DrawsPicture`), so the `iconLoaded` values of the earlier reports were wrong.

## Measurements

| Run | Scene | Result |
|---|---|---|
| before (`base-scene2`, mods list of `modhost/README.md`) | flight | 1 not loaded: WBI VTOL (`.dds`, "none") |
| after (`fix-scene`) | flight, space centre, editor | 0 not loaded; scenario passed |

Pictures: `2035-before-flight-rail.png`, `2035-after-flight-rail.png`, `2035-before-space-centre-rail.png`, `2035-after-space-centre-rail.png`,
`2035-after-wbi-vtol-button.png` (scratchpad `click/`).

## Tests

- `modhost/Tests/RailPictureFileTests.cs` (install tier, skipped without `PERIAPSIS_KSP_INSTALL`): the ToolbarControl PNG decodes; the WBI DDS
  decodes to visible pixels; a non-DXT DDS is refused.

## Open

1. ToolbarControl alarm-clock row: the press reaches `StockAlarmClockDisabler` and opens no window. Needs the original's behaviour (owner decision).
2. SCANsat's scan map squares and the `SCAN_Toolbar` strip: the `scan_icons.scan` textures do not reach the window elements.
