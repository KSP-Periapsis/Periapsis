# CommNet 01: antenna data and the decoded power model

**Status:** DONE (2026-10-20), plan 425. The census and the combination rule are in `docs/38`; the part window line was left to the debug readout.

**Size:** S. **Depends on:** none. **Ships:** the antenna catalogue and a per-vessel power summary; no network yet.

## Goal

Every part with `ModuleDataTransmitter` exposes its antenna power, type (internal, direct, relay), combinability and packet data. A vessel's antenna summary (strongest direct, strongest relay, combined power) shows in the part window and in a debug readout.

## What exists to build on

The part config loader and module catalogue (`data/Parts`, `PartDefinition` modules), the part window model (`PartWindowModel`, plans 072, 268) and `docs/22` section 3.6 (the 42 parts and their `packetResourceCost`).

## Data to decode

Census of the 42 `ModuleDataTransmitter` blocks, with denominators, into a new section of `docs/22` or a new spec: `antennaPower` (the range in metres; stock values span about 5 orders of magnitude between internal and the big relay dishes **[census]**), `antennaType` (names and counts), `antennaCombinable` (bool counts), `antennaCombinableExponent` (values), `packetInterval`, `packetSize`, `packetResourceCost` (already counted), plus any key not yet seen (report unknown keys; acceptance bar: zero unconsumed keys). Also: which parts have an **internal** antenna, which command pods and probe cores have one, and whether parts without the module (including crewed pods) are considered to have a minimal internal antenna (in the original, a command part has a built-in "internal" antenna for the control link **[VERIFY: in-game, a probe core with no antenna has a very short range]**).

## New shared sim rules

- `AntennaDefinition` (power, type, combinable, exponent, packet size/interval/cost).
- `VesselAntennas.Summarise(vessel)`: list per active antenna (extended, not broken; deployable antennas are inactive until deployed: they use the existing deploy animation state, `ModuleDeployableAntenna`-style module **[census whether the stock deployable antennas use a separate module and which state key]**).
- Combined power (used by 03) **[VERIFY]**: candidate rule, strongest antenna power P_max, and the sum S of the powers of all combinable antennas of the same group; combined = P_max x (S / P_max)^e, where e is the `antennaCombinableExponent`. Non-combinable antennas never add; only the strongest counts. Relay and direct antennas form separate groups. The function stays swappable until the owner confirms it against the readout.
- Antenna action keys for the part window (deploy, retract, "transmit data" button states later).

## UI

Part window: antenna type, power with the unit auto-scaled (km, Mm, Gm), the packet size and EC per packet; vessel debug line: "direct 500 km combined x relay 2 Gm".

## Save format

None (derived from parts and their deploy state, already saved).

## Verification

Unit: the full census (all 42, zero unconsumed keys), summary for hand-built craft (one antenna, two combinable of the same type, a relay plus a direct), deploy state respected. Harness: print the summary of three stock craft and compare with a hand count.

## Risks

Small. The combinability formula is the one open piece; keep the function swappable.

## Owner observations needed

[VERIFY] The in-game displayed combined range for 1, 2 and 3 identical antennas, and for a mixed set of different ones; the internal antenna range of a bare probe core; whether a deployed versus retracted antenna changes range.
