# 1350 task - target a docking port

Done in one pass (implementation pre-approved).

- [x] `DemoFreePlaySession.TargetPort.cs`: port target state, lookup, geometry, alignment.
- [x] `TryGetTargetRelativeMotion` adds the port offset (same body and other body branches).
- [x] Clear the port in SetTarget, ClearTarget, SetTargetBody, SetTargetWaypoint, CycleTarget, null target.
- [x] `TargetKey` / `ResolveTargetKey` carry `|port:id`.
- [x] `Hud.OpenVesselMenu` takes the part id; `Boot` passes it; `FlightTargetMarker` sits on the port.
- [x] `FlightToolRules.TargetLine` shows the port and alignment.
- [x] Tests, quick tier (Data 1104 passed, Sim 5129 passed), targeted target/docking classes (41 passed), godot build 0 warnings.
