# 471-crew-mass.md - A seated person weighs 45 kg

**Status:** DONE (2026-10-21). Shared `sim/`/`data/` rules and the Godot editor (Unity frozen, ADR-017). **Branch:** `471-crew-mass`. **Fixes:** the "A crew member weighs nothing" bullet of the "Stock `Val-Thopter` hovers" entry of `known-bugs.md`. Follow-up to plan 470.

## Goal

Every seated crew member adds `Physics.cfg`'s `kerbalCrewMass` (0.045 t) to its part, so the vessel's mass, centre of mass and inertia include the crew, and the editor's mass, launch-limit and delta-v readouts weigh the crew the craft would launch with.

## Findings

- `kerbalCrewMass` `[C]`: "the mass of a kerbal when in a part ... Independent of Kerbal EVA mass, not used on EVA". Read at runtime (`PhysicsConfig.KerbalCrewMassTonnes`; a config without the key gives 0, so fixtures are unchanged).
- `perSeatReduction = 0.045` and `perCommandSeatReduction = 0.094` ("mass reduction for crewable parts to account for crew member mass") `[H]`: the original probably takes these off a crewable part's config mass, so a full crew weighs what the config says. **Not applied** (owner: a seated person adds the mass); with it, a full Kerbal X pod would be 135 kg lighter than here. An owner reading of the original's pod mass with and without crew would settle it.
- The original's VAB delta-v counts assigned crew `[P]` (the mass shown in the editor changes with the crew dialog); done here for the crew the launch would seat.
- EVA person: `kerbalEVA.cfg` has no `mass` key; `perCommandSeatReduction` (0.094, "kerbal, parachute and jetpack") puts the original's EVA total near 94 kg `[P]` against `EvaMotion.DryMassKg` 90 (`[H]`, within 10 %): unchanged. `massLimit = 0.065` in its inventory module is the pack's capacity, not its weight. `kerbalCrewMass` is not used on EVA, so an EVA vessel is not given crew mass.

> **Correction (plan 475, 2026-10-21): the `perSeatReduction` finding above was the wrong call.** The owner measured the Munsplorer in the original at 6,820 m/s on the pad, the number this plan's editor gave *before* it weighed the pilot; with the pilot added on top it read 6,769, 51 m/s (0.75 %) low. The earlier reading failed because "the original adds the people on top of the config mass" was taken from the `kerbalCrewMass` key alone and `perSeatReduction` was set aside as unproven, when its own comment ("mass reduction for crewable parts to account for crew member mass ... per available seat") says what it is for: the config mass of a crewable part already includes its crew, so each seat takes 45 kg off and each seated person puts 45 kg back, and a full part weighs its config mass. Plan 475 applies it: Munsplorer back to 6,820.3, Kerbal X 6,662.4, stock helicopter trim back to 380 N m. The reduction applies per seat whether or not the seat is filled (an empty pod weighs 45 kg per seat under its config) [H], and `perCommandSeatReduction` (0.094) is not used on parts: with it a full Kerbal X pod would weigh 147 kg under its config, which the Munsplorer reading rules out [H: it is the EVA person's figure]. The Findings, Solution and Outcome below are as plan 471 left them, with `CrewMassKg` now signed (people x unit minus seats x reduction).

## Solution

- `CraftAssemblyPart.CrewMassKg`: the part of `MassKg` that is the people seated in the part.
- `DemoFreePlaySession.SyncCrewMass` (`.CrewMass.cs`): on the step after the crew or the part list changed (launch fill, EVA exit, boarding, loss, load, vessel switch), each part's `CrewMassKg` becomes people x unit; the parts, the inventory's dry mass and the physics state's mass change by the difference, and the craft stays put when the centre of mass moves (`CommitFreshPrimaryParts`).
- `LiveMassRefresh`, `FlightStageAnalysis` and `BuildDryMassByInstanceId` (the split at a decoupler) keep the crew with its part. A save writes part and dry masses without the crew (the `crew` keys say who sits where) and a load weighs them again.
- Editor: `EditorCrewAssignment.OccupiedByEntryId` (the launch's own fill rules), `EditorStageAnalysis.Analyse(crewMassKgByEntryId:)`, `EditorStaging.CrewMassKgByEntryId`/`CrewVersion` (a seat change rebuilds the stage cards), and `VesselEditor` adds the crew to the status line's mass and the launch-limit mass.

## Outcome

- **Delta-v (editor total, default fill):** Munsplorer 6,820.3 to 6,769.1 m/s (1 seated, -51.1, -0.75 %); Kerbal X 6,662.4 to 6,618.7 (3 seated, -43.8, -0.66 %). The flight HUD total of the Munsplorer at orbit start reads 6,769.1, as the editor does.
- **Mass:** Kerbal X 128,790 kg with three people (135 kg of it in the `mk1-3pod`); everybody out removes exactly that from the inventory and the pod.
- **Stock helicopter:** the pitch trim a hover holds fell from 380 to 82 N m (plan 470's test now expects over 30).
- Tests: `CrewMass471Tests` (config value, mass and centre of mass with crew in and out, save round trip, editor weighting by hand, stock craft delta-v); `DvAudit387Tests` and `Helicopter470Tests` expectations moved.
