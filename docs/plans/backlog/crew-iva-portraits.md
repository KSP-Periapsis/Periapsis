# crew-iva-portraits - what remains of the crewed part's interior

**Goal.** The first-person room is alive and complete: the room of another part or craft can be seen, the slim suit shows everywhere, and the clips that bind to nothing are found a home.

**What is done.** Plans 348 and 352 (the figure and its portrait), **403** (every crewed part's room, seats, first-person camera), **683** (window cameras), **787** and **1110** (the moving gauges, axis indicators, speed panel, pressable button lamps), **1130** (warm cabin lamps) and **1454** (normal maps of the room's materials, the slim-suit in-cockpit rigs chosen by the roster's `suit`). See `docs/32` and `docs/30` section 11.1.

**Decisions.** The original's overlay frame (`OverlayMasks`) is not reproduced: it belongs to its separate interior camera and this head draws into the one world. No material of a room binds a light map through a property the reader exposes, so none is mapped.

**What is missing.**
- **Still at rest:** the switches and their guards (their props carry no module) and every screen. Some props draw a plain white quad where the original renders an image (the navball's markers, a monitor's face). The navball's rest orientation and the needles' sense are chosen by looking.
- **Other rooms.** The room of a craft that is not the controlled one, and a neighbouring part's room seen through a window, are not built (a room costs 66 to 117 ms the first time; needs a cost decision).
- **Slim suit elsewhere.** The walking figure (`kerbalEVA_SlimSuit*`) and the crew window's portrait tiles still use the default suit; there is no UI to choose one (the save's `suit = Slim` is read).
- **The room-to-part turn is `[P]`** (`docs/32` section 4); a pass against a pair of readings from the original would settle it.
- The five clips whose bindings match no hierarchy in `sharedassets0.assets` (`docs/30` section 9 question 4), the seven animator-level values (type 95) and the quaternion order beyond the first picture.
