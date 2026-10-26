# 661 - Plasma blackout

**Status:** done (branch `661-plasma-blackout`). **Origin:** backlog stub `plasma-blackout` (owner idea 2026-10-24); owner decision 2026-10-24: default on from Hard upward, off for easier presets.

## Problem

The original has a "plasma blackout" comms difficulty option: while the craft is wrapped in re-entry plasma the radio link is cut, so an uncrewed craft loses control and nothing can be transmitted. Plan 429 stored the option (`CommNetOptions.PlasmaBlackout`, `commNetPlasmaBlackout` on the difficulty page, the install's own name `plasmaBlackout`) but nothing read it; plans 646 and 657 gave the sim a plasma level (`AeroFxLevels.Plasma`).

## Design

- **Rule** (`sim/CommNet/PlasmaBlackoutRules.cs`): reads `PrimaryAeroFx().Plasma`, the sim-side level, not the drawn node. On at 0.35 and above, off below 0.15, held between `[H]` (plan 657: a low-orbit re-entry is faint from about 50 km, clear by 45 km; 0.35 starts once the sheet is clearly there, so the blackout covers the bright part and not the first violet; a climb never exceeds 0.1).
- **Effect** (`DemoFreePlaySession.CommNetwork.cs`): each network solve (1 game second) updates the state; while it is on, the active vessel's node keeps existing (state, messages, HUD) but with power 0, so it links with nothing. Control, the connection hold (two solves), the maneuver rules and science all follow from that through the rules of plan 429/444: a probe gets partial control (none when "require signal" is on), a crewed craft keeps full control, a transmission is refused with "radio blackout (re-entry plasma)" and one under way pauses.
- **Player sees why:** messages "Radio blackout: <vessel>" and "Blackout over: <vessel>", and the signal indicator's summary reads "no connection: radio blackout (re-entry plasma)".
- **Option:** `commNetPlasmaBlackout` is now an Active difficulty row (it was Stored). The Hard preset has it on; Easy, Normal and Moderate off; Custom starts from Normal. The wiki table of plan 444 lists it off everywhere: Hard is the owner's choice here. Stored in the game's difficulty (`difficulty.commNet.plasmaBlackout`).
- `DemoFreePlaySession.PlasmaLevelOverride` is a test and harness hook for the level.

## Outcome

`tests/Periapsis.Sim.Tests/PlasmaBlackout661Tests.cs`: the rule (threshold, hysteresis, option off), a 2.5 km/s re-entry reads above the on level and a 1 km/s climb below the off level, presets (Hard only), a probe loses control and regains it with the two messages and the HUD text, signal required gives no control, a crewed craft keeps control, transmission refused then allowed, option off changes nothing. 89 of 89 tests of the plasma, 429 rules and 429 session classes pass. No screenshot: no new UI (the indicator and the difficulty row are existing).

Open: the thresholds are `[H]`; a flight-testing pass in the Godot head on a real re-entry would tune them.
