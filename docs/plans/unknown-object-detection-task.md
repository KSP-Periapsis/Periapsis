# 772 task

1. `FacilityLimitsTable`: tracked object class 0, 0, 1 (owner, `[H]`).
2. `DemoFreePlaySession.UnknownObjectsDetectable` / `SpaceObjectKnown` (level or a `SentinelModule` vessel in space); filter `VesselList()`; filter the station and flight map markers.
3. Tests: level 1 none, level 3 sees, telescope in orbit at level 1 sees, tracked stays; update `Facilities417Tests`.
Acceptance: quick tier green, `dotnet build godot` 0 warnings, `-harness tracking` passes.
