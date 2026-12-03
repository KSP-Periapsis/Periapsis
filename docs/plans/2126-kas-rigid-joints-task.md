# 2126 task: KAS rigid and spring links hold and break

Plan: `2126-kas-rigid-joints.md`. Branch `2126-kas-rigid-joints`, worktree `C:\tmp\w2126-joints`.

1. [x] `IExternalVesselLinks` break force, held and broken queries (`sim/World/ExternalModules.cs`).
2. [x] `VesselLink` break force and the break in `ApplyVesselLinks` (`DemoFreePlaySession.VesselLinkBreak.cs`, call sites take `deltaTime`).
3. [x] `NativeModuleProvider.Joints.cs`: break force of a joint, `ReapBrokenLinks`, release of the owner's link; `SpecOf` and `SameSpec` carry it.
4. [x] Sim tests `VesselLinkBreakTests`; ModHost tests `KasFromDllTests.Joints.cs`.
5. [x] Harness mode `PERIAPSIS_KAS_STRUT=1` in `KasCableCheck` (compiled; not run).
6. [x] Docs: known-bugs, `ModCompatibilityNotes`, `modhost/README.md`, `docs/00-project-plan.md`.
