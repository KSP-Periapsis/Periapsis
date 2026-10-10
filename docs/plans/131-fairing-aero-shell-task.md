# 131 task — fairing aero shell

Read `docs/plans/131-fairing-aero-shell.md` and `AGENTS.md`, plus the "Review the seams" frames section and
`docs/23` (axes).

Read:
- how craft parts' modules are parsed into `CraftAssemblyPart` (grep `CraftPart`, `CraftAssembly.Build`, and how
  other per-part craft module state is carried, e.g. engine modes or deploy states from the craft file);
- `sim/Physics/VesselCollisionShape.cs` (`PartBoxes`, the frame chain);
- `sim/Aero/DragOcclusion.cs` (`VesselDragOcclusion`, `CubeOverrides`, `NoBodyLift`);
- `sim/Aero/VesselAeroSampler.cs`;
- `sim/Presentation/DemoFreePlaySession.Thermal.cs` (exposure);
- staging: how a staged part's module action is applied (grep `StageActionModules`, decoupler / chute staging
  paths);
- `PartStagingEligibility` (it already names the fairing somewhere: grep `ProceduralFairing`).

Steps:
1. Plan §1–§5 in `data/` and `sim/`, with tests per the plan's Verification. Corpus-guarded tests read the stock
   craft through the existing corpus helper.
2. `dotnet test Periapsis.sln` green: report every moved test and why. Then run
   `powershell -File unity/sync-plugins.ps1`.
3. If `DescribeAero` (harness) should show the fairing state (closed or open, enclosed part count), add it. Keep to
   C# 9, with no raw newline in a string literal. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.

Do not commit, and do not open Unity.

## Acceptance

- [x] Parse + census; enclosure; shielding; shell drag; deploy; tests; moved tests explained
- [x] Harness readout; offline compile 0 errors; `dotnet test` green
- [x] Live: Ariane 5 ascent (reviewer): still tumbles, known-bugs
