# 1110-crew-iva-live-props.md - the rest of the first-person room, in slices

**Status:** slice 1 DONE (2026-11-01); further slices open. Godot head. **Branch:** `1110-crew-iva-live-props`. Works down the backlog stub `crew-iva-portraits` (plans 403, 683 and 787 did the room, the window cameras and the first gauges). Owner, 2026-11-01: start without a separate go-ahead; defaults follow the original game; values from install data, guesses `[H]`.

## Goal

The first-person room is alive and complete. Each slice is merged on its own, in the order of what the player notices most.

## Slices

| # | Slice | State |
|---|-------|-------|
| 1 | The last live props the install names: axis indicators (`InternalAxisIndicatorPitch/Yaw/Roll`), the speed panel (`InternalSpeed`) and the mouse-pressed buttons (`InternalButtonLight`) | done |
| 2 | The room's own lighting (branch `1130-crew-cabin-lighting`, owner yes 2026-11-01): the models' lamps tinted the Mk1-3 cabin cyan; they are now warm white. Constants `InteriorNodes.CabinLampWarmWhite`, `CabinLampOwnColourShare` (0), `CabinLampEnergyScale` (1), all `[H]`; `PERIAPSIS_IVA_LAMP_SHARE=1` (harness) restores the models' colour. Check in `iva-gauges`: mean colour of the picture (without the version strip), before R 0.508 G 0.728 B 0.750, after R 0.767 G 0.737 B 0.680; fails when G or B exceeds R by 0.06. | done |
| 3 | The overlay frame (`OverlayMasks`) and normal and light maps of the room's materials | open |
| 4 | Other rooms: a neighbouring part's room seen through a window; the room of a craft that is not the controlled one | open |
| 5 | The `slimSuitIVAMale/Female` rigs (the roster has no suit choice) and the five unbound clips | open |

Slices 3 to 5 stay in the stub `crew-iva-portraits` until picked up.

## Slice 1 - Solution

All three modules are named in the install's prop configs (`Props/AxisIndicator/*Config.cfg`, `Props/ledPanelSpeed`, `Props/ButtonSquare`, `Props/squareButton`); nothing in them says what the instrument reads, so the readings are our own (as plan 787 chose) and labelled `[H]`.

- **Axis indicators.** The bar node (`indicatorName`) slides from the config's `min` to `max` with the commanded rate of its axis (`IvaGaugeRules.AxisFraction`: the held key's 45 degrees per second is full deflection, positive in the command's own sense, toward `max`). The session's `CurrentControls` is read at the gauge rate (20 Hz) and the bar eases like the needles.
- **Speed panel.** A `Label3D` over the model's green quad (`ledPanel`; the model's `textLabel` node is an empty transform), rewritten only when the text changes: `SRF 123.4 m/s`, `ORB`, `TGT` (`IvaGaugeRules.SpeedText`: m/s under 10 km/s, km/s above). The panel's two round buttons (`toggleButton`, `circularButton`) step surface, orbit, target (skipped with no target) on a mouse press `[H]`.
- **Buttons.** `InternalButtonLight` buttons (two rooms: the laboratory and the Mk2 lander can) carry their own copy of the material and turn between `buttonColorOff` and `buttonColorOn` on a press; `defaultValue` is the start. A press is a left-button release within 5 px of the press (a longer drag is the head turn); the hover shows the hand cursor. The ray is tested against the boxes of the node's meshes (`InteriorGauges.PickClickable`), not physics bodies: nothing is built for it.
- Switches and their guards (`InternalSwitch`-like props have no module in their config) stay at rest.

**Performance.** Nothing is built before the room. One extra ray test a frame (the hover) against a handful of boxes (2 to 6 clickables in the rooms that have any, 0 in the others), the speed label writes at most when the text changes.

## Verification

- Sim (`IvaGaugeRulesTests`): axis fraction at the held rate, clamp and NaN; the speed mode cycle with and without a target; the text format (m/s, km/s, NaN).
- Harness `iva-spaces` (all 23 rooms): clickables, buttons, presses found at each clickable's centre, lamps lit after presses; 0 problems. `iva-gauges` (Mk1-3 on the pad, a climb): the pitch bar moved, the speed text read `SRF 55.1 m/s` after the climb, 0 problems.

## Outcome (slice 1)

- Coverage (`iva-spaces`, 23 rooms): speed panels and their buttons found in the rooms that carry them (clickables 2 to 6), the laboratory's 4 of 4 buttons pressed and lit; axis indicators bound in the rooms that carry them (Mk1-3: 3 of 3).
- Picture (sun high, pad): `iva-gauges-flight.png` shows `SRF 50.9 m/s` on the panel and the pitch bar moved. Pictures show install content and are not committed.
- Tests: quick tier, Data 1104 passed (4 skipped), Sim 5072 passed (1 skipped). Build: 0 warnings.
