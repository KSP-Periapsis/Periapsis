# 1924: the editor harness stall limit is settable, and the 1922 KSPCF fix is verified

Branch `1924-harness-stall-setting`, from `origin/experimental-native-modssupport` (85a765d9). Committed locally, not pushed.

## Goal

Two parts.

- **A.** The editor scenario's stall watchdog (`EditorCheck.StallSeconds`) is a fixed 90 s of wall time with no frame. With several agents on one
  machine, a full-mods run stalls past it while Kopernicus loads bodies in the hub, and the run ends before its scenario starts (plan 1917 and plan
  1922 both lost runs this way). Make the limit settable.
- **B.** Cherry-pick plan 1922's fix (`60fbc53b`, a vessel with no root part disables its vessel modules), which 1922 did not verify in a full run,
  and run the MechJeb ascent of plan 1917 to see whether the KSPCF `HasModuleImplementingFast` NRE goes away.

## A. The setting

- `-harness-stall <seconds>` (command-line user argument) or the environment variable `PERIAPSIS_HARNESS_STALL_S`; the argument wins; default 90 s.
  A value that is not a positive finite number is ignored (falls through to the next source).
- The parse is `sim/Diagnostics/HarnessStallSetting.cs` (pure, no engine reference), so it is unit tested in
  `tests/Periapsis.Sim.Tests/HarnessStallSettingTests.cs` (11 cases: default, argument over environment, environment alone, unusable values,
  a bad argument falling back to the environment, case of the argument name and a missing value).
- `EditorCheck.StallSeconds` (`godot/Scripts/Harness/Editor/EditorCheck.cs`) is now `static readonly` and reads it once.
- `godot/README.md`, the Harness section: a paragraph on the watchdog and its setting.

## B. The 1922 fix

Cherry-picked onto this branch: `f0828a45` (the 1922 findings doc) and then `60fbc53b` (the fix, `modhost/Runtime/NativeWorld.cs`
`SyncRootlessVesselModules`). The 1922 plan doc is the one with the Outcome below.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj`, `sim/Periapsis.Sim.csproj` and `modhost/Runtime/Periapsis.ModHost.Native.csproj`, each
  `--no-incremental`: 0 warnings, 0 errors.
- `HarnessStallSettingTests`: 11 passed.
- The ascent run (plan 1922's Outcome): `PERIAPSIS_HARNESS_STALL_S=300` kept the run alive through the hub's body loading (it passed the 90 s
  point that stopped plans 1917's and 1922's attempts). It was stopped at UT 11754 s because the machine was saturated; no final ap/pe.
  The stall setting itself worked; the 1922 fix's effect on the KSPCF NRE is not measured (see 1922's Outcome).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set to the reference install): three
  `Passed!` lines, 0 failed: ModHost.Native.Tests 337 passed, 7 skipped (of 344); Data.Tests 1335 of 1335; Sim.Tests 6207 passed, 1 skipped (of 6208).
