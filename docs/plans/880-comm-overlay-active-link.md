# 880 - Communication overlay: the active link only

**Owner, 2026-10-31.** The map's communication overlay (tool rail, Overlays, "Communication links") drew every link of the
active vessel or of the network. Add a mode that draws only the one path the active vessel's signal takes home, each hop
drawn, and make it the default.

## Decisions

- New `NetworkOverlayMode.ActivePath = 3` (1 and 2 keep their stored meaning). The Overlays row cycles
  active link, this vessel's links, all links, off, back to active link. Default (settings file with no value, and the
  map's initial mode) is the active link.
- The path is the solver's own path for the vessel (`CommConnection.Path`), the one its signal and the HUD summary
  already use; the model only filters links to its hops. That path is the strongest one (product of the link strengths),
  which is the shortest by distance whenever strength falls with distance; where a relay makes it differ the drawn path
  is the one actually used, which is what the owner asked to see.
- A vessel with no connection draws the blocked pair(s) that touch it (dim, dashed) so the overlay still explains why;
  a connected vessel draws nothing but its hops.
- Built in `NetworkOverlayModel.Build` at the overlay's existing refresh; nothing per frame.

## Check

- `CommNetRules429Tests`: the hand network draws exactly the two hops S-R, R-P (no P-S, no R2, no Q); an unconnected
  vessel shows only its blocked pair.
- Harness `map` with `PERIAPSIS_MAP_PHASE=network`: default mode is the active link, model links == hops of the path
  (3), all on the path, none dashed; then the cycle reaches this vessel, all, off and back (4 changes).
  `network-map-active-link.png`.
