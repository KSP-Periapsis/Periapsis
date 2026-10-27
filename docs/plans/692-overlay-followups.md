# 692: overlay follow-ups (terrain through the stripes, the switch in the tracking station)

**Fixes:** owner feedback on plan 689 (2026-10-27).

## Done

- Diagnosis: the overlay sphere is unshaded with no depth write, so it neither hides nor darkens the terrain: gap pixels equal the no-overlay view to the pixel. The dark body of plan 689's shot was the night side. The bands, however, blended in linear light read as opaque over dark terrain (sea 12,33,60 to 44,130,84), so `AbundanceBandOpacity` went from 0.55 to 0.3.
- `-harness map` (`PERIAPSIS_MAP_PHASE=survey`) looks from the sun's side and closes the Overlays panel for the shot (it stood over the globe): `survey-overlay.png`.
- The tracking station's right-hand column starts with the Overlays panel (`TrackingStationView.Overlays`, the same `OverlaysPanel` over `MapView.Overlays`), shown while the map offers an overlay; the info panels move down and give up that height. The network row is not offered there (the station draws no network lines).
- `-harness tracking`: hidden before a body is surveyed, listed after, inside the window, overlapping neither the info panel nor the bodies strip, a press switches the map's overlay off and on. (Four earlier failures of that scenario, about the low flyer and Fly, are on `origin/main` too and are not this plan's.)
