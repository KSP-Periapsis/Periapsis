# 097 task — stock craft fly under their real names

Read `docs/plans/097-stock-craft-names.md` for context, and `AGENTS.md` (hard rules: no trademarks in project-authored
text, so tests must not assert a literal stock display name; assert "not a key, not empty" instead).

Read: `sim/Vessel/CraftSpawn.cs`; `sim/Presentation/DemoFreePlaySession.cs` `Create` (~2155), `Localization` (~283),
every `CraftSpawn.` call site (grep), `TrySpawnCraftOnSurface`, the orbital spawns (~3480-3590);
`sim/Presentation/PartCatalogue/PartNameResolver.cs` (pattern for the lookup, language code); `data/Localization/
LocalizationDictionary.cs`; `sim/World/World.cs` (how a vessel's name is stored, any rename/with-name API);
`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` around `LoadPartLocalization` and the `Create` call (~400-450).

## Block 1 — sim

- Resolver as the plan describes (internal static, unit-testable): inputs name, dictionary (nullable), craft file
  path (nullable).
- `CraftSpawn` entry points: optional name parameter overriding `craft.Ship`. Default behaviour unchanged.
- `Create`: optional `LocalizationDictionary? localization` parameter, stored before any spawn. Every session spawn
  path from a craft passes the resolved name (it knows the craft path in most paths; pass null where it does not).
- `Localization` setter: rename existing vessels whose name is an `#autoLOC` key, keeping a trailing `-debris`.
- Tests in `tests/Periapsis.Sim.Tests/CraftNames097Tests.cs` per the plan's Verification (toy dictionary text built
  in the test; corpus test guarded by `KspCorpus.InstallRoot == null` early return; load the install dictionary from
  `GameData/Squad/Localization/dictionary.cfg` under the install root).
- `dotnet test Periapsis.sln` green; report counts.

## Block 2 — host

- `DemoFreePlayHost`: pass `LoadPartLocalization(...)` into `Create`; keep the later property assignment only if
  something else needs it (say which). C# 9.

Do not commit. Do not use the Unity Editor. Stop and report: changes per file, test counts, decisions.

## Acceptance

- [x] Resolver + spawn + setter tests pass; corpus test ran (not early-returned) or the report says why
- [x] `dotnet test Periapsis.sln` green
- [x] Host passes the dictionary into `Create`
