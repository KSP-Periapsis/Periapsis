# 2157 task: Custom Barn Kit facility prices

1. Run `CustomBarnKitFromDllTests` with `PERIAPSIS_MOD_CORPUS` set to the modded install (2 of 2 pass).
2. Add the career-side tests to `tests/Periapsis.Sim.Tests/FacilityLevelSourceTests.cs`.
3. Run `-harness facilities` with and without `-mods ModuleManager.4.2.3.dll,CustomBarnKit` on a copy of the install (own folder, deleted after) and compare
   `facilityPrices` in `harness-facilities.json`.
4. Correct the CustomBarnKit row in `sim/Docs/ModCompatibilityNotes.cs`; regenerate `docs/43-mod-compatibility.md` with `tools/ModdingDoc`.
5. Quick tier, `godot/` built with `--no-incremental`, 0 warnings.

## Outcome

Launch pad level 2: 50000 without the mod, 75000 with it (`facilityPriceSource` "install with a host's re-pricing"); VAB, runway and the rest equal the install's
figures where the mod's config equals them. Tests and builds as listed in the commit.
