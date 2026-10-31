# Contract area overlay in the tracking station

**Owner, 2026-10-31.** In the tracking station (and the map), a contract that asks for a place (a biome and situation,
e.g. "splashed down in the deserts", field research, a survey area) can show where on the body that is, drawn as a
striped overlay like the ore (resource) overlay. Where the area is small (water inside a desert, plan 792's table:
29 of 98,737 points), the overlay is what makes the contract findable.

- The area is the cells our own data says satisfy the contract: the biome, and for splashed the cells below sea level
  (plan 792's sampler), for landed the cells above.
- Drawn with the same stripe style as the ore overlay, in its own colour; shown for the selected contract, listed in the
  tool rail's Overlays (AGENTS.md rail rule, `OverlayRegistry.Register`).
- Built once per contract and body (background, cached), not per frame.
