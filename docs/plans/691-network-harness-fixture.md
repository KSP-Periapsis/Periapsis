# Plan 691: the map `network` harness phase fixture

**Fixes:** the known-bugs entry "Map `network` harness phase fails: the fixture craft has no connection" (11 failures, found 2026-10-27 in plan 689), deleted from `known-bugs.md`.

## Problem
`PERIAPSIS_MAP_PHASE=network -harness map -site orbit` failed with 11 connectivity checks ("no connection (blocked by Kerbin)", "no link may reach a station when no DSN power is recorded").

## Diagnosis
The sim is right; the fixture was written before plan 444 (DSN powers, wiki combination rules) and plan 565 (the home planet blocks as a real sphere).
- Plan 444: two craft with only direct or built-in antennas never link, and only a craft with a relay antenna passes a signal on. The fixture's relays were copies of the Kerbal X (a Communotron, direct), so none could relay: the harness's own report showed 1 link (the blocked direct one) in the active mode.
- Plan 444: the shipped facility table now holds a DSN power for every tracking station level, so `Facilities = null` no longer means "no DSN power recorded".
- Plan 444: a crewed command module keeps full control without a signal; the Kerbal X is flown with a crew, so the "uncrewed craft, partial control" check read Full.
- Once those were fixed a real HUD defect showed: on the harness's narrow screen the altitude box sits under the status panel and the signal pill ("Partial Control", the widest line) overlapped it.

## Change
- `MapCheck.Network.cs`: each relay copy carries a fixed `RelayAntenna5`; the range multiplier and DSN power are derived from the real antennas (a link's range is the geometric mean of its two powers: craft to relay 7 Mm, DSN to relay 4.5 Mm); the no-network step uses an empty facility table, and the craft is uncrewed for the probe case.
- `Hud.cs`: the signal pill is placed before the career bar and the heat line; if it meets the altitude box, the box goes under the pill.

## Outcome
`-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=network`: 11 failures before, 0 after (active path "Kerbal X -> Relay B -> Relay C -> Kerbin: KSC, 3 hops, signal 88%"; no DSN: Partial Control, stack dimmed, 0 station links). `-harness hud-layout` passes.
