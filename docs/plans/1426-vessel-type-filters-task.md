# Task 1426: vessel type filters

Implement `docs/plans/1426-vessel-type-filters.md`.

1. `sim/Presentation/VesselTypeFilter.cs`, the `ClassOf(kind, name, typeName)` overload, `GameFolder` read/write of `vesseltypes.cfg`, `tests/Periapsis.Sim.Tests/VesselTypeFilterTests.cs`.
2. `godot/Scripts/Ui/VesselTypeFilterStore.cs`, `VesselTypeFilterRow.cs`, four `ToolIcons`; `Use` in `Boot.cs` (flight) and `Boot.Tracking.cs`.
3. `VesselsPanel` row and filtered list; `TrackingStationController` and `TrackingStationView` read and write the shared set; the flag skips in `MapView.Station.cs` and `MapView.Target.cs` become the filter test.
4. Harness `typefilters` (`VesselsCheck.TypeFilters.cs`).
5. Run the quick tier, the targeted tests (tracking, asteroids, rescue, type filter), `-harness typefilters` and `-harness tracking`; no new build warnings.
