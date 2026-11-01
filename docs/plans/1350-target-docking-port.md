# 1350 - Target a docking port of another vessel

**Status:** DONE (2026-11-01). Shared `sim/` and the Godot head. **Branch:** `1350-target-docking-port`
Builds on plans 416 (targeting), 740 (flight target marker), 286 (docking tool), 860 (Hold Target lead).

## Owner request (2026-11-01)

"When close and we want to dock, we should be able to rightclick a docking port on another vessel and set target." The target becomes the port, not the whole vessel, as in the original.

## Solution

- **Model** (`DemoFreePlaySession.TargetPort.cs`): the target stays a vessel (`TargetKind.Vessel`, `TargetVesselIndex`) plus an optional part instance id of one of its docking ports (`TargetPortPartId`). The id, not an index, so it survives a re-sort of the part list. `SetTargetPort(vessel, partId)`, `IsTargetablePort`, `TargetPortGeometry()` (offset from the vessel's centre of mass and the outward docking axis, world axes), `TargetPortAlignmentDegrees()`.
- **Everything aims at the port** because they all read `TryGetTargetRelativeMotion`, which now adds the port's offset to the target vessel's position: the navball target and anti-target markers, the target-relative velocity prograde, the HUD distance and bearing, the Hold Target lead (`TryTargetHoldDirection`), closing speed. The flight marker (`FlightTargetMarker`) sits on the port. The Docking tool's target line adds "port" and the degrees off axis (`FlightToolRules`). `TargetName` reads "Name (docking port)".
- **Fallback:** `TargetPortPartId` is validated on every read; a port that is gone (docked, decoupled, destroyed) clears itself and the target is the vessel. Docking itself clears the target as before.
- **Dropping it:** `SetTarget` (whole vessel), `ClearTarget`, `SetTargetBody`, `SetTargetWaypoint`, `CycleTarget` and a null vessel target all clear the port. A vessel index remap (grapple, EVA, removal) keeps it.
- **Save:** `TargetKey` = `vessel:Name#2|port:partId`; `ResolveTargetKey` sets the vessel then the port, a missing port leaves the vessel as target. Saves with the old key shape load as before.
- **UI:** a right click on a docking port of another vessel opens the target popup titled "Name (docking port)": "Set as target" (port) or "Clear target" when it already is the target, "Target vessel", "Switch to vessel". A right click on any other part of that vessel offers the vessel as before. The controlled vessel's own ports get nothing.

## Not done

- "Control from here" does not exist in this build, so it is not offered.
- The port's own angular velocity (omega x r) is not added to the relative velocity: a spinning target's port moves by a fraction of a metre per second at the ranges where it matters.
- `TryDockWithTarget` still merges through the best facing port pair, not necessarily the targeted one.
- No harness scenario: the right-click path is a three-line call into `Hud.OpenVesselMenu` over the tested session API.

## Tests

`tests/Periapsis.Sim.Tests/TargetDockingPortTests.cs` (8): port position vs vessel centre, HUD distance and navball direction, axis, whole-vessel and clear drop it, only ports of other vessels, fallback when the port is gone, key round trip and a stale port, cycling.
