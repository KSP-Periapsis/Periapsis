# 1479 - Mods help click, icon controls, wing lift row

Owner bug (build 2026.11.04.22): on the start menu's Mods page the "How to install a mod" section (plan 1474) did not unfold when clicked. Pre-approved; four small requests rode along (editor catalogue icons, sort arrow, an AGENTS.md rule, wing lift in the part card).

## The bug

The `modlist` harness pressed the header with `EmitSignal(Pressed)`, which skips hit testing. It now clicks with real input: `FlowCheckInput.Click` (move, press, release through `Viewport.PushInput`) at the centre of the header, after hovering over it for three steps (so the tooltip is up), from the New Game route and from the main menu route, at 1152x648 and 2560x1440, with `PERIAPSIS_LOADING=on` and with 60 filler mods. It also reads `GuiGetHoveredControl` (the header itself, no overlay). Open mods folder is clicked the same way.

Result: **every real click unfolded the help**. No sibling or overlay eats the click on the pages and sizes tried, so the owner's case was not reproduced from that side. What the code did allow: `UiKit.CollapsibleSection`'s press handler played the click sound **first** (`Clicked?.Invoke()`, unguarded), then flipped the section. A sound that throws (a stopped or missing player after coming back from a flight) stopped the handler before the fold, leaving the section shut with no message; plan 409 already guarded the flag button for the same reason. The handler now folds first, then plays the sound inside a try/catch (a warning is logged). The harness sets a throwing `UiKit.Clicked` and checks the section still folds and unfolds. This is the best-supported cause, not a proven one: if the owner still sees it, the next step is the log line `click sound failed`.

Separate finding, not fixed here: with 60 filler mods at 1152x648 the page with the help open overflows the window by about 16 px (the list cap reads the body's height before its labels have wrapped). Not part of this bug.

## Also in this plan

- **Icons instead of words in compact controls** (owner, 2026-11-04). `UiKit.GlyphButton` (a square button with a drawn glyph and a tooltip; `DrawEye`, `DrawArrow`). The editor catalogue's "Show hidden parts" text button (a full-width row that took the list's height) is an eye in the sort row (crossed out while hidden parts are not listed), and the sort direction "Asc"/"Desc" is an up/down arrow. Tooltips use the existing Txt keys (all seven languages). Rule added to `AGENTS.md`.
- **Wing lift in the part card.** `PartInfoLines` for `ModuleLiftingSurface` and `ModuleControlSurface`: Relative wing area (the original's own label wording, `deflectionLiftCoeff`), and for a control surface the portion (`ctrlSurfaceArea`, %), max deflection and actuator speed. Four `#PERI_pi_wing_area`, `_cs_portion`, `_cs_deflection`, `_cs_speed` keys in seven languages. Test `Wing_and_control_surface_list_their_lift_number`.

## Checks

`-harness modlist` (real clicks, hover, bad sound), `-harness editor-catalogue` (icon buttons without text, tooltips, eye in the sort row, a wing's card has the area row; `editor-catalogue-icons.png`), quick tier, build 0 warnings.
