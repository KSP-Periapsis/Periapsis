# crew-iva-portraits - what remains of the crewed part's interior

**Goal.** The first-person room is alive and complete: gauges move, switches throw, the window cameras work, the lighting is the room's own, the slim-suit rigs are offered, and the clips that bind to nothing are found a home.

**What is done.** Plan 348 draws and animates the outside figure. Plan 352 reads the non-legacy clips and shows each person aboard as a live portrait (`docs/30` section 11.1). **Plan 403** reads every crewed part's internal space and props (`docs/32`: 23 of 23 rooms built, 62 of 62 seats, 824 of 824 props), seats each person in their seat with their plan 352 clips and the vessel's g-load mood, and adds the first-person camera (the C key cycles the external view and each occupied seat; mouse look; the real world through the windows). Built only when entered, freed on leaving. **Plan 683** adds the window cameras (`InternalCameraSwitch`): a double-click on a window's collider moves the view to its camera node, a second double-click or the camera key returns to the seat; the collider highlights under the mouse and the move is eased over 0.35 s.

**What is missing.**
- **Live props.** A prop's `MODULE` (`InternalNavBall`, `InternalVSI`, the throttle, the altimeters, the indicator panel, the switches and their guards) says what it does in the original; none is read, so every gauge sits at rest, the navball does not turn and no screen shows. Some props draw a plain white quad where the original renders an image (the navball's marker, a monitor's face).
- **The room's own lighting and overlay.** The room's lamps are on and the sun lights it through the windows; the original's separate lighting and its overlay frame (the `OverlayMasks` models) are not reproduced. A material's normal map and lightmap are not mapped (the cockpit's lightmap texture is read as the colour map).
- **The room-to-part turn is `[P]`** (a fit of boxes over 23 parts, `docs/32` section 4); a pass against a pair of readings from the original would settle it.
- **Other rooms.** The room of a craft that is not the controlled one, and a neighbouring part's room seen through a window, are not built.
- The `slimSuitIVAMale` / `slimSuitIVAFemale` rigs (read by the same reader, not offered: the roster has no suit choice).
- The five clips whose bindings match no hierarchy in `sharedassets0.assets` (`docs/30` section 9 question 4), the seven animator-level values (type 95) and the quaternion order beyond the first picture (x, y, z, w gave upright, plausible heads).
