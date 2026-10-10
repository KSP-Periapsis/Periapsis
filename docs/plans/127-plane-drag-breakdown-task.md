# 127 task — plane drag breakdown (instrument only)

Read `docs/plans/127-plane-drag-breakdown.md` and `AGENTS.md`.

Read:
- `sim/Aero/VesselAeroSampler.cs` (whole);
- `sim/Aero/DragCubeSampler.cs`;
- `sim/Aero/LiftingSurfaceSampler.cs`;
- `sim/Aero/DragOcclusion.cs`;
- where the session calls `Sample` for the primary and keeps the last frame (grep `LastFrame` / `VesselForceSnapshot`);
- `PeriapsisHarness.DescribeAero`.

## Block 1

1. Opt-in per-part breakdown in `VesselAeroSampler.Sample` (plan §1). Use an optional output list parameter or a
   breakdown sink; no change to results when it is not passed. Test: the parts' sums equal the totals for a
   multi-part craft with a wing.
2. The session keeps the last breakdown for the primary only when asked (a flag the harness sets), so normal flight
   pays nothing.
3. Harness `DragBreakdown(int top = 15)` (plan §2) and `SetDragBreakdown(bool on)`. C# 9, with no raw newline in a
   string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
4. `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

Do not change any aero behaviour. Do not commit, and do not open Unity.

## Acceptance

- [x] Breakdown + test; session flag; harness; offline compile; tests green
- [x] Live diagnosis (reviewer)
