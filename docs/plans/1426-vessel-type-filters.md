# 1426: vessel type filters shared by the Tracking Station, the Vessels window and the maps

**Status:** implemented and merged (owner approved the work 2026-11-03).

## Problem

The flight map and the Tracking Station map skipped every flag that was not selected or targeted, whatever the station's filters said (`MapView.Station.cs`, `MapView.Target.cs`).
The flight's Vessels window had no filter at all. The owner wants (2026-11-02): enabling a vessel type (flags) shows those objects in the maps too, as in the original;
the filter lives at the top of the rail's Vessels tool as one row of small icon buttons with hover tooltips; the Tracking Station and the Vessels window read and write the same saved state.

## Design

- `sim/Presentation/VesselTypeFilter.cs`: the set of shown `TrackingClass` kinds (craft, debris, crew, flags, asteroids), every kind shown by default, with
  `Shows(row)` / `Shows(kind, name, typeName)`, `Toggle`, `ShowOnly`, the mapping to and from the station's single-choice `TrackingFilter`, and a one-line file text (`shown = Craft,Flag`).
  `TrackingStationModel.ClassOf` gained an overload on (kind, name, typeName) so the map's world vessels and the list's rows are classed by one rule.
- `GameFolder.ReadVesselTypeFilter` / `WriteVesselTypeFilter`: `vesseltypes.cfg` in the game's folder (per game, like `windows.cfg`).
- `godot/Scripts/Ui/VesselTypeFilterStore.cs`: the static current filter, `Use(folder, slug)` called when the flight and the station start, written on every change.
- `godot/Scripts/Ui/VesselTypeFilterRow.cs`: the row of five icon toggles (new `ToolIcons` for craft, debris, flag and asteroid; crew reuses the crew icon); lit = shown; tooltip names the kind and what a press does.
- Vessels window: the row sits under the title; the list (and header count) is filtered; the controlled vessel is always listed.
- Tracking Station: its segmented control (All, Craft, ...) now writes the shared set (`SetFromTrackingFilter`) and its list reads it; with several kinds on (set from the Vessels window) no segment is lit.
  The station list and the two maps hide a hidden kind's markers; the selected vessel (station) and the target (flight) are always marked.
- The hard flag skips are gone. Default (every kind on) means flags are now marked in both maps.

## Tests

- `VesselTypeFilterTests` (sim): defaults, toggling and world-vessel decisions, the station-filter mapping, file round trip and bad text.
- Harness `-harness typefilters -site orbit -craft "<install>/Ships/VAB/Space Station Core.craft"`: a second vessel made a flag; the window lists it and the map marks it; the flag button hides it from both
  and shows it again; the station's Craft choice hides it too. Pictures `typefilters-flag-shown.png`, `typefilters-flag-hidden.png`. `-harness tracking` still passes (no failures).
