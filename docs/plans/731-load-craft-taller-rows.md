# Plan 731: taller rows in the load-craft menu, transparent craft pictures

**Status:** done (owner queued it 2026-10-28; implemented 2026-10-29). Branch `731-load-craft-taller-rows`.

## Problem

The editor's load-craft list drew each craft's picture at 96 x 54 layout pixels, too small to read. The stock pictures have a
transparent background; the ones we render for the player's craft had an opaque graded blue (plan 670), so rows looked different.

## Change

- `Ui/CraftPicker`: `ThumbnailWidth`/`ThumbnailHeight` 96 x 54 to 192 x 108; the row is that plus 8 (116 px, twice the old 62).
  Name and the Game/Install and date text stay beside the picture, centred vertically. The picture uses mipmapped linear filtering.
- `ThumbnailCapture`: a craft picture (`onlyLayer` set) is rendered at `CraftWidth` = 640 px (was 320, which would be upscaled at
  192 layout px on a scaled UI), into a `TransparentBg` viewport with a zero-alpha background colour, converted to RGBA8 and saved as
  PNG with alpha. The plan 670 backdrop quad and `BackdropTop`/`BackdropBottom` are removed. Save-point pictures (no `onlyLayer`) are unchanged.
- `EditorCheck`: the thumbnail checks now expect `CraftWidth`, transparent corners and an opaque craft share over 5 %.

Existing opaque thumbnails on disk stay as they are until the craft is saved again.

## Outcome

`-harness editor` passes at 1152x648, 1280x720 and 1600x900: no overlap, the list scrolls as before (`ScrollStep` untouched), the
picture is a 640 px wide transparent PNG (corners alpha 0, craft share 0.126). Pictures: `editor-craft-list-thumbnails.png` in each run folder.
