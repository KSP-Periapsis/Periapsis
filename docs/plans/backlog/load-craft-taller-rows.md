# Backlog: taller rows in the load-craft menu

**Owner, 2026-10-28:** queued, not started.

Make each row of the editor's load-craft list twice as tall, so the craft thumbnail can be drawn at twice its current size.
Keep the row's text (name, part count, cost, and whatever else it shows) laid out next to the larger thumbnail, and check the
list at 1152x648, 1280x720 and 1600x900 with a harness screenshot (scrolling still at least `UiTheme.ScrollStep`).

**Transparent thumbnails (owner, 2026-10-28):** the stock craft thumbnails have a transparent background, so the craft stands out
against the list; the thumbnails we render for the player's own craft have an opaque background. Render ours with a transparent
background too (clear colour alpha 0, saved as PNG with alpha), so all rows look alike.

**Done when:** rows are 2x the current height, thumbnails 2x the current size and still sharp (render or cache them at the new
size, not upscaled), and nothing overlaps at the three sizes.
