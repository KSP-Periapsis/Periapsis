# Plan 1597: the editor tool row is centred again

**Branch:** `1597-vab-toolbar-centre`. Owner pre-approved the fix: no approval stop.

## Problem

Owner (2026-11-09, build 30cb80b2): in the assembly building the tool row (Place, Move, Rotate, Re-root, Clear, Subassembly, CoM, CoT, CoL) sits off to the left, below the parts and mass readout, instead of centred at the top.

## Diagnosis

Plan 716 made `EditorToolStrip.KeepClear` drop the row below the craft summary pill whenever the centred one-line row would overlap it, and then placed the dropped row between the catalogue and the staging column (`sideLeft` to `sideRight`), not on the window's centre. The two side panels are not the same width (catalogue 420 + margin, staging 340 + margin, and the catalogue grows with the language), so a dropped row is off centre: at 1280x720 its centre was 680 against a window centre of 640.

A second defect, found while measuring: the Subassembly button (plan 751) was a 6 px wide stub in the row. `UiKit.ActionButton` sets `TextOverrunBehavior = TrimEllipsis`, which lets Godot shrink the button's minimum width to nothing; `StripStyle` cleared `ClipText` but not the overrun. With the button at its real width the row's natural width is about 590 px (was 497), so the drop to a second line happens at windows up to about 1450 px wide.

## Change

- `EditorToolStrip.KeepClear`: the row is always on the `CenterTop` anchor. Not dropped: one line, centred as before. Dropped: one line when it fits between the pill's bottom (gap shrunk to 2 px if needed) and the side panels' tops (`EditorCatalogueTop`); otherwise it wraps within the room that is symmetric about the window centre between the two panels. No more `OffsetLeft`.
- `StripStyle`: `TextOverrunBehavior = NoTrimming`, so Subassembly shows its text.
- Harness scenario `editor-toolbar` (`EditorCheck.Toolbar.cs`): the row's centre within 2 px of the window centre, inside the screen, clear of the summary pill, career bar and staging column; the assembly building with an empty craft and with the Kerbal X, the hangar likewise with the Aeris 4A. The report lists the row's children with their sizes.

## Verification

`-harness editor-toolbar` at 1024x640, 1280x720, 1366x768, 1600x900 and 1920x1080, `-language en-us` and `ru`. It fails on the old code (centre 680 against 640 at 1280x720).
