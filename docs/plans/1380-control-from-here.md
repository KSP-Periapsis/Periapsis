# 1380 - Control from here, and an undock push

**Status:** DONE (2026-11-01). Shared `sim/`; the Godot head needed no change (the part window lists whatever `GetAvailableActions` returns). **Branch:** `1380-control-from-here`
Builds on plans 089 (control frame), 094 (dock names), 1350 (target a port).

## Owner request (2026-11-01)

"I need a 'control from here'. I have a docked craft overriding my control direction on my station." And: "undocking should push craft away with a little force."

## Root cause

`ControlFrames.Compute` took the control part as the first part in list order whose definition has a command module. `World.TryDock` appends the target's parts after the host's, so the reference was "whichever command part comes first in the merged list". A station whose list starts with no command part (a hub, a core without a pod, a docking tree) handed the reference to the docked craft's pod, whose forward points the other way after the snap. Nothing stored a choice, so the player could not take it back.

## Solution

- **State:** `WorldVessel.ControlPartId` (part instance id, null = first command part). `World.SetControlPart` validates it against the vessel's parts.
- **Frame:** `ControlFrames.Compute(parts, catalogue, controlPartId)` and `ResolveIndex`. The chosen part's own +Y is forward, for a pod or a docking port alike (a port's +Y is its docking axis, pointing out of the port, as `DockingMagnet.PortsOn` reads it). An id that matches no part falls back to the first command part. The session's `ControlFrame` cache is keyed by the part list and the chosen id, so everything that reads it (navball, SAS holds, stick and RCS axes, wheel steering, Hold Target) follows. `DemoFreePlaySession.ControlPartId` reports the active part.
- **Action:** `ActionControlFromHere` ("Control from here") in `GetAvailableActions` for every part with a command module and every docking port of the controlled vessel; greyed with "already the control point" on the active part. It appears wherever the part window and right-click menu list part actions.
- **Save:** the vessel's `ref` key (the original's name for the reference part), holding the part instance id; `FlightVesselSnapshot.ControlPartId`. A stock `ref` that matches no part is ignored.
- **Dock:** the survivor is the active vessel and keeps its `ControlPartId`; the target's is dropped.
- **Split (undock, decouple, crash breakup):** each piece keeps the id only if that part is in the piece (`KeepControlPart`); otherwise it falls back to its own command part.
- **Undock push:** `SplitAtParts` for an undock now passes an ejection impulse for the cut port and its axis. `DecouplerEjection.UndockImpulseNewtonSeconds` reads `undockEjectionForce` (kN, taken as acting one second) from the port's `ModuleDockingNode`; the install's stock ports carry no such key (0 of 13 modules), so the default is 0.1 kN, `[H]`: 100 N·s. `World.DecouplerSplit` gets `ejectionAxisAssemblyById`: the push is along the port axis (signed to point from the kept half to the leaving half), equal and opposite, split by each piece's mass share (momentum conserved). A craft pair of 850 kg each separates at about 0.24 m/s.

## Not done

- No harness scenario: the action is a call into tested session API and the head draws it through the existing action list.
- The frame only fixes the forward axis (shortest arc from +Z, as plan 089 does); the roll about it is not taken from the part.
- Part-name lookup of the chosen port's `undockEjectionForce` is `[H]` for units; no shipped data fixes it.
- A flipped (mirrored) port's axis is read without `Flipped`, as plan 089 does for a pod.

## Tests

`tests/Periapsis.Sim.Tests/ControlFromHereTests.cs` (9): frame follows the chosen part and falls back; a chosen port points along its docking axis; the bug (a station with no command part is overridden by the visitor's pod) and the fix; dock keeps the active vessel's choice; `ref` round trip through save and reload; undock falls back per half; stale id clears; session action greys the active part, moves the navball frame and `ControlAttitude`; undock separation speed within 10 % of impulse over reduced mass, along the axis, momentum unchanged.
