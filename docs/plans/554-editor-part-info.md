# 554 Editor part info on hover

**Request (owner, 2026-10-23):** hovering a part in the editor should give information; the owner was looking for how much heat a part can handle.

## Problem

A catalogue tile's tooltip showed only the display name (and the funds cost line in career). No formatter for a part definition's info existed: `PartWindowModel` and `GetPartInfo` read a flight session, which the editor catalogue does not have.

## Change

- `data/Parts/PartInfoLines.cs`: info lines from the part config alone, in the original's units: title, cost, mass (t), size (first bulkhead profile), crash tolerance (m/s), max temperature and skin max temperature (K, each only when the config has the key, no invented default), crew capacity, resource capacities, and per module: engine thrust (kN), Isp vacuum and sea level (s), propellants; reaction wheel torque; solar panel charge rate; alternator and generator output.
- `CataloguePanel.PartTooltip` builds the tile tooltip from it; the lock words follow the title, and the funds line replaces the plain cost when career gives one.
- `editor-catalogue` harness: hovers a tile and takes `editor-catalogue-hover.png`; checks the tooltip lists mass and crash tolerance.
- Tests: `PartInfoLines554Tests` (engine, tank, pod).

Follow-up: a placed part held under the cursor for 0.5 s (nothing in hand, no drag: exactly when the hover outline is on) shows the same lines in a panel beside the cursor, clamped to the window (`VesselEditor.TickPartInfo`). Tooltips are opaque at theme level: `UiKit.TooltipStyle` (window fill at alpha 0.98) is set as the theme's `TooltipPanel` and used for the placed-part panel, so every tooltip in the game reads over any colour.

## Outcome

Hovering the 24-77 tile prints cost 230, mass 0.08 t, crash tolerance 7 m/s, max temperature 2,000 K, thrust 16 kN, Isp 290/275 s, propellants. Harness `editor-catalogue` passes (no failures); 3 of 3 new data tests pass.
