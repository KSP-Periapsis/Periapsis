# 2040: Kerbal Engineer's title toggles cut in their window; MechJeb's rail picture

Branch `2040-ker-headers-mj-icon`, from `origin/experimental-native-modssupport` (4a465ed9). Not pushed. Source: the owner's click review of the mod windows.

## Problem

1. Kerbal Engineer Redux's editor window (`KERBAL ENGINEER REDUX 1.1.9.5`, IMGUI): the toggles in its title strip were cut at their edge,
   "ATMOSPHERI", "COMPA", "SETTING", "ALL STAGE" (the owner's review words for "ATMOSPHERIC", "COMPACT", "SETTINGS", "ALL STAGES").
2. MechJeb's rail button shows the letters "MJ" where the other rail buttons show a picture. The owner's rule: compact controls use an icon with a
   tooltip, not a text word.

## Cause: Kerbal Engineer

Measured with `-harness editor-part-mods -mods-scene-toolbar` (the full native list, install KSP-modtest, run folders under `C:/tmp/p2040-runs`), run
`ker3` (before the change, with the new `kerElements` dump):

| Toggle | Element (x, width) | Style, font | Head's measure of the text (regular, 11 px) | Text room (width less 22: box and inset) |
|---|---|---|---|---|
| ATMOSPHERIC | 528, 95 | button, 11, bold flag set | 77.0 | 73 |
| ALL STAGES | 626, 80 | button, 11 | 62.0 | 58 |
| SETTINGS | 709, 70 | button, 11 | 51.0 | 48 |
| COMPACT | 782, 65 | button, 11 | 53.0 | 43 |

The mod gives these toggles their own widths (3 px apart, not the layout's text plus 28 px). They were sized for the original's font, which is
narrower than the head's font for the same words. The head draws a toggle's text in the width less 22 px and clips it at that edge
(`ExternalGuiLayer.Text`, `Font.DrawString` with a width), so the last characters went. Plan 2023's fix made layout widths follow the head's measure;
it cannot widen a width the mod gave, so the cut stayed.

## Cause: MechJeb's rail button

It is not missing. MechJeb registers `MechJeb2/Icons/MJ2` (`MuMech.MechJebModuleMenu`). That file is a 24 x 24 PNG whose picture is the letters "MJ"
(181 visible pixels, `external-texture:11`). The rail loads it and draws it: `railPictures-flight`, `railPictures-editor` and
`railPictures-space-centre` list it with `"drawn": true` and no `notLoaded` entry. The "MJ" is the mod's own art, not a missing texture. The rail
button has its tooltip (the owner's rule) from its class name, as every mod button does.

## Change

- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `Text`: a single line wider than its room is drawn at a smaller size, down to 7 px (`FitTextSize`, kept per text, size and room). The baseline
    takes the fitted size. Text that fits is unchanged, so layout-sized controls are not touched.
  - `Baseline` takes an optional font size.
- `godot/Scripts/Harness/Boot/ModWindowControls.cs`: `GuiControlChecks.CutText`: a label, button or toggle whose text is still wider than its room
  at the head's smallest size (7 px) is a cut. Multi-line text is left out.
- `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`: `-mods-scene-toolbar` writes `kerElements` (each KER text control with its measured width)
  and checks `kerCutText` (no cut text in the KER window).

Not changed: the MechJeb picture (see below).

## Measured

| Run | What | Result |
|---|---|---|
| `ker3` | before the fit | ATMOSPHERIC measured 77.0 in a room of 73 (the toggle 95 wide); 4 of the 6 title toggles cut |
| `ker4` | after the fit | `kerCutText` empty; `editor-mod-window.png`: COMPACT is whole (drawn at about 9 px) |

The scenario still ends `passed: false` on one check that predates this plan: the title-strip check of plan 2034 (`no control of a titled mod window
starts above its title strip`), which names the same six toggles at y 5 in a 20 px strip. It failed the same way in run `ker2` before this change.
Not changed here (window placement and title strip are the other agents' code).

Owner check: in `editor-mod-window.png` the MechJeb window is drawn over the KER title strip (MechJeb at 690, 4), so ATMOSPHERIC and ALL STAGES
are hidden under it in this layout. That is window placement (plan 2036), not text.

Pictures (copied to the session scratchpad, not committed): `2040-ker-before-editor-window.png` (ker2), `2040-ker-after-editor-window.png` (ker4),
`2040-mj-flight-rail.png` (`rail-flight-MuMech_MechJebModuleMenu.png`, unchanged).

## MechJeb: decision for the owner

The rail draws MechJeb's registered picture, which is the letters. The original's button uses the mod's own icon, so the head keeps it (follow the
original by default). A generic glyph would replace the mod's art. If the owner wants a glyph for MechJeb, that is a decision on a mod's art, not a
missing texture: the change is one line in the rail's picture choice (`ToolRail.SetExternalButtons`) with a per-mod override.

## Tests

- Build: `dotnet build godot/Periapsis.Godot.csproj` and `Periapsis.sln --no-incremental`: see the hand-back for the counts.
- Quick tier: see the hand-back. No unit test: `FitTextSize` lives in the Godot head, which the test projects do not reference; `CutText` and the
  KER scenario are its checks.
