# 475-per-seat-reduction.md - A crewable part's config mass includes its crew

**Status:** DONE (2026-10-21). Shared `sim/`/`data/` rules and the Godot editor (Unity frozen, ADR-017). **Branch:** `475-per-seat-reduction`. Corrects plan 471.

## Goal

A crewable part weighs its config mass when its seats are full: `Physics.cfg` `perSeatReduction` (0.045 t) comes off the config mass for every seat, and each seated person adds `kerbalCrewMass` (0.045 t) back.

## Evidence

The owner read the Munsplorer in the original at 6,820 m/s on the pad `[C]` for that craft. Plan 471 (people added on top of the config mass) gave 6,769.1; the config-mass number is 6,820.3. A net of zero for the one filled command seat reproduces the reading.

## Solution

- `PhysicsConfig.PerSeatReductionTonnes` / `PerCommandSeatReductionTonnes` read at runtime (a config without the keys gives 0, so fixtures are unchanged).
- `PartCrewCapacity.SeatReductionTonnes(definition, perSeat)`: seats x `perSeatReduction`, for every seat, command pod or cabin `[P]`. `perCommandSeatReduction` is not applied to parts `[H]`: with it the Kerbal X pod (3 seats) would weigh 147 kg under its config and the Munsplorer would read above 6,820. Its comment ("the kerbal, parachute and jetpack") fits the EVA person (about 94 kg).
- `CraftAssemblyPart.CrewMassKg` is signed: people x unit minus seats x reduction, set by `DemoFreePlaySession.SyncCrewMass` for every crewable part (filled or not). A save writes part and dry masses without it (config mass); a load re-applies it on the first step. Empty seats weigh 45 kg under the config each `[H]`.
- Editor: `VesselEditor.CrewMassKgByEntry` returns the same signed figure for every crewable entry; the mass readout, launch limit and stage delta-v already add it.

## Outcome

- Editor and flight HUD total delta-v: Munsplorer 6,820.3 m/s (1 of 1 seats filled; owner 6,820), Kerbal X 6,662.4 (3 of 3). Plan 471's 6,769.1 and 6,618.7 are retired.
- Stock helicopter pitch trim back to 380 N m (plan 471 had 82).
- Tests: `CrewMass471Tests` (signed figures, empty seat still reduced, save round trip, stock craft delta-v against the owner's 6,820), `DvAudit387Tests` (6,820), `Helicopter470Tests` (trim above 200).
