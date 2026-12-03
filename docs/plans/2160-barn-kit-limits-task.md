# 2160 task: Custom Barn Kit's limits reach the career

Implement `docs/plans/2160-barn-kit-limits.md`.

1. `sim/World/ExternalModules.cs`: `IExternalFacilityLevels.FacilityLimitRows()` (default null).
2. `sim/Career/FacilityLimitsTable.cs`: `WithRows`. `sim/Career/FacilityLevels.cs`: `ReplaceLimitRows`, `HostLimitRows`, `Table` merges them.
3. `modhost/Runtime/NativeModuleProvider.Facilities.cs`: `FacilityLimitRows()` over the overridden getters of `GameVariables.Instance`.
4. `godot/Scripts/Hub/Boot.ModScenes.cs`: take the rows with the prices. `FacilitiesCheck`: report and check the host limits.
5. Tests: `FacilityHostLimitsTests` (Sim), `CustomBarnKitFromDllTests` (modhost, `PERIAPSIS_MOD_CORPUS`).
6. Docs: the CBK row, `docs/43-mod-compatibility.md`.

Run: quick tier, the targeted tests, `dotnet build godot/Periapsis.Godot.csproj --no-incremental` (0 warnings), `-harness facilities` with the mods.
