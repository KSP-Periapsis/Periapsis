# 749: Tracking station sidebar stays inside the window with many crew

**Status:** done (owner-reported and approved 2026-10-29).

## Problem
Selecting a vessel with many crew made the right-hand info panel run out of the window. The panel already scrolls (plan 640), but the `Crew` line was one unwrapped label holding every name joined by commas, so the row had no maximum width and the panel's content grew sideways.

## Change
- `TrackingStationView.SetInfo`: the `Crew` line is a caption above a left-aligned label that wraps (`WordSmart`) at the panel's inner width (`UiTheme.StationInfoWidth - 2 * PanelPadding`); the existing info scroll (`UiKit.Scroll`, step `UiTheme.ScrollStep`) takes the extra height, bounded by `Place` between the overlays and the body strip. A changed crew text re-places the panels.
- Other station panels checked: the list has its own scroll, the body and waypoint panels hold short fixed text, the overlays window is fixed small. None overflowed.

## Check
`-harness tracking` step M2 gives "Sat 00" 18 crew, selects it, and `CheckInfoFit` asserts the info panel lies inside the window, ends above the version strip (20 px above the bottom edge) and overlaps no other panel. Run at 1152x648, 1280x720, 1600x900: the checks pass; the scenario's only failures are the three `coast-*` speck checks, which are picture checks sensitive to `PERIAPSIS_QUALITY=0` and unrelated.
