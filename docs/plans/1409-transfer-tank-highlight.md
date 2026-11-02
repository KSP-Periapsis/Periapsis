# 1409 Transfer tank highlight

**Owner request (2026-11-02):** "For fuel transfer, it would be nice to highlight the tanks we are pushing/pulling fuel from if multiple tanks have the same name."

## Problem

The resource transfer window (plans 758, 1360) lists parts by display name only. A craft with several "FL-T800 Fuel Tank" parts shows identical rows, and the craft itself shows nothing about which tank a transfer takes from or gives to.

## Design (original game: the parts of a transfer are highlighted)

- `PartHeatNodes` gets a transfer mark (`TransferMark.From` / `To`) beside the hover highlight. It rides the same per-part overlay slot; a mark replaces the hover colour with its own (source orange, target green, `UiTheme.TransferFromTint` / `TransferToTint`, `UiKit.PartTintMaterial`). `SetMark` writes nothing when unchanged.
- `ResourceTransferWindow.Marks`: the running transfers (from, to) plus, while the cursor is on a row title, an Out button or an In button, the pair that press would start. Running marks win over the hover. `MarksChanged` fires only when the set changed; closing the window clears it. `PartWindows.TransferMarksChanged` relays it, `Boot` hands the primary vessel's marks to `VesselNodes.TransferMarks`, and `VesselNodes` applies them to the part's overlay in its existing per-part loop.
- Same-named rows get a number ("FL-T800 Fuel Tank #2", counted in the craft's part order among the parts of that name the window lists, this part included); the source line, the rows, the tooltips and the running-transfer lines all use it (`ResourceTransferWindow.LabelOf`).

## Check

`-harness transfer` (`TransferCheck`): same-named rows have different labels; the cursor on Out marks exactly the source part as From and the target as To (read from the part nodes); a running transfer does the same; the marks are gone after Stop. Pictures: `transfer-highlight-hover.png`, `transfer-highlight-craft.png` (HUD hidden).

## Outcome

Numbers in the hand-back report. The check prefers a pair with one display name and moves the combined LF+Ox when that is the pair found.
