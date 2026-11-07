# crew-iva-portraits - what remains of the crewed part's interior

**Goal.** The first-person room is alive and complete: the room of another part or craft can be seen, the slim suit shows everywhere, and the clips that bind to nothing are found a home.

**What is done.** Plan **1536** (the navball prop's markers and face: the white square is gone, the room's ball wears the flight navball's face and carries its markers; the monitor's screen and the switches were checked and need nothing, see below). Plans 348 and 352 (the figure and its portrait), **403** (every crewed part's room, seats, first-person camera), **683** (window cameras), **787** and **1110** (the moving gauges, axis indicators, speed panel, pressable button lamps), **1130** (warm cabin lamps) and **1454** (normal maps of the room's materials, the slim-suit in-cockpit rigs chosen by the roster's `suit`) and **1469** (the slim suit on the walking figure and the crew tiles; no UI to choose a suit, the save's `suit = Slim` is read). See `docs/32` and `docs/30` section 11.1.

**Decisions.** The original's overlay frame (`OverlayMasks`) is not reproduced: it belongs to its separate interior camera and this head draws into the one world. No material of a room binds a light map through a property the reader exposes, so none is mapped.

**What is missing.**
- **Switches, guards and the monitor need nothing (plan 1536).** `switch`, `pullSwitch`, `standingSwitch`, `switchGuard`, `switchWithGuards`, `directionalKnob` have `internalGeneric` (no keys) and no animation clip in their models; the original gives them no behaviour. The one monitor prop (`MonitorDockingMode`, two rooms) shows its own `Monitor.dds` ("DOCKING MODE") and renders nothing else (`internalGeneric`). No drawn prop mesh is left without a texture (harness `iva-spaces`, 23 rooms). Left only if the owner wants more than the original: a throw on click for the switches.
- **Navball:** the marker symbols are the project's drawing of the flight ball's shapes, not the install's `navBall_vectors_IVA` atlas cells; the needles' sense of the other gauges is still chosen by looking.
- **Other rooms.** The room of a craft that is not the controlled one, and a neighbouring part's room seen through a window, are not built (a room costs 66 to 117 ms the first time; needs a cost decision).
- **The room-to-part turn is `[P]`** (`docs/32` section 4); a pass against a pair of readings from the original would settle it.
- The five clips whose bindings match no hierarchy in `sharedassets0.assets` (`docs/30` section 9 question 4), the seven animator-level values (type 95) and the quaternion order beyond the first picture.
