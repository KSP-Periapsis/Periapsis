# Plan 1649 task: patch guards for the replacement-aerodynamics mod

- [x] `IPeriapsisMod.PatchGuards`, `PatchGuard` (`data/Mods/IPeriapsisMod.cs`), `ModPlugins.PatchGuards`.
- [x] `PatchApplier`: a `MODULE` deletion of a top-level `PART`, a `PART` key change, and a `name` change of a kept `MODULE` from a guarded folder are held back
      and listed in `PatchReport.Guarded`.
- [x] `mods/FerramAerospaceResearch/Sim` (in `mods/Mods.props` and the solution): the guard list and its compatibility row (moved out of `sim/Docs/ModCompatibilityNotes.cs`).
- [x] `tests/Periapsis.Data.Tests/ModPatchGuardTests.cs`: 3 fixture tests (quick) and 1 corpus test (`Tier=Install`).
- [x] `docs/43` regenerated (`tools/modding-doc.ps1 -Mods <copy> -Write`); `docs/42` unchanged. No DLL binding changed, so the per-DLL table of plan 1648 is unchanged.

## Verification
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings.
- Targeted: `ModPatchGuardTests` 4/4 with the mod copy; `ModCompatibilityDoc|ModdingSurface|ModPlugin` 9/9.
- Quick tier: see the plan's Outcome.
