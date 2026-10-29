# 750: The stranded vessel of a rescue in the tracking station and the flight's vessel list

**Status:** done (owner request and approval 2026-10-29). Result: nothing keeps it out today; this plan pins the behaviour with tests and a harness check.

## Request
The stranded person (or crewed part, plan 742) of an accepted rescue contract should be listed in the tracking station under its class, drawn on the map with its orbit, focusable, and switchable with Fly; the same vessel in the flight's vessel list and map. The original game shows rescue targets as normal vessels (no unknown-object stage: that is for asteroids only, docs/41 [P]), so nothing is hidden.

## Findings (what was read and measured)
- `DemoFreePlaySession.SpawnStrandedPerson` adds a `VesselKind.Eva` rails vessel, `SpawnStrandedPart` / `SpawnStrandedCabin` a `VesselKind.Craft` (probe, or ship when a person sits in it). Both go through `World.AddVessel`, the one list `VesselList()` reads.
- `TrackingStationModel.ClassOf` (Eva = Crew, Craft = Craft or Debris by type), `Rows`, `Filter`, `TrackingStationRules.Fly`, `SwitchRefusal`, `VesselsPanel` and `MapView` filter nothing by contract: a contract's vessel is not marked and not skipped. A rescue person is not debris (the debris rule is the type or the name suffix).
- A save and a resume keeps it (`FlightSave` writes `type = EVA`, `FlightResume` loads every vessel).
- So no code change was needed. The accepted rescue is a row in All and in Crew (or Craft for a cabin), selectable and focusable, Fly offered, in the flight's list and map.

## Change
Tests and a harness check only: `RescueTracking750Tests` (list model, both forms, switch, save and resume) and the `mission-control` scenario's accepted-rescue step now also checks the vessel list row, the Crew count, selecting it and Fly, and takes `rescue-tracking-station.png`.

## Observed, not changed (reported to the owner)
- In a hub with no vessel the person is the world's entry 0, so the list marks it "controlled". A save written from the hub with only the stranded person resumes by `FlightResume` as a flight of that person (`HoldsNoVessel` is false) instead of the hub; the save's world mode would tell them apart. Left for a decision.
