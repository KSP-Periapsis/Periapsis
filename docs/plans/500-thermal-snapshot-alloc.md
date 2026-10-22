# 500-thermal-snapshot-alloc.md - The thermal step makes no arrays, dictionaries or lists in steady state, and the launch distances are checked

**Status:** DONE (2026-10-22). Shared `sim/` (Unity frozen, ADR-017). **Branch:** `500-thermal-snapshot-alloc`. Owner pre-approved. Continues plan 499 (`499-hinge-step-3.md`).
**Fixes:** the thermal-snapshot sentences of the known-bugs entry "A moving servo on a large craft still costs about +1 ms and 0.45 MiB a step on 600 parts" (`pw.thermal` 227 KiB and its direction line are deleted from it; the figures are rewritten there).

## Goal

The thermal step of a 600-part craft allocated 227 KiB a step (the snapshot's input, temperature and index arrays, an exposure dictionary and a temperature dictionary of every part, the model's result arrays, the readout list and a dictionary of the last readouts). Make it allocation-free in steady state, to the bit.

## Solution

- **Workspace** (`DemoFreePlaySession.Thermal.cs`, `ThermalWork`). One set of buffers per session, sized to the part list: inputs, temperatures (two, swapped each step), ablator and loss arrays, exposure arrays, the model's overheat list. What a list's lineage fixes (thermal keys, display title, ablator entry) is read once per lineage (`PartListLineage.RootOf`) and again if the catalogue, ablator map or localization is another object; the exposure a part last had (for a step with no cube for it) moves to per-part arrays, rebuilt from the last readouts when the lineage changes.
- **Model** (`PartThermalModel.StepInPlace`). `StepAblating` is now an allocation of its arrays around `StepInPlace`; both run the same statements, so they agree to the bit (`Conduct` indexes the link list instead of a boxed enumerator).
- **Exposure** (`VesselAeroSampler.SampleExposureInto`). Writes into arrays by part index; `SampleExposure` and it share one per-part function.
- **Temperatures.** The world's `PartTemperatures` dictionary is rewritten in place while the part list's lineage holds and the world still holds the session's own dictionary (a servo's move, a mass refresh); a new list, a removed part or any other writer makes a new one. The next step's temperatures are the last step's array, not a lookup per part.
- **Readouts.** Two lists the workspace alternates between (a reader of last step's list sees it whole), filled from the arrays; the occlusion with the deploy cubes laid over it is made again only when its two inputs are other objects.
- New scopes `th.snapshot`, `th.model`, `th.map`, `th.ablator-canopies`, `th.readouts` under `pw.thermal`, which also holds the flight commit before it (about 0.6 KiB).

## File changes summary

| File | Change |
|---|---|
| `sim/Presentation/DemoFreePlaySession.Thermal.cs` | Modify: workspace, snapshot into it, in-place map, readouts from arrays |
| `sim/Thermal/PartThermalModel.cs` | Modify: `StepInPlace`, indexed link loop |
| `sim/Aero/VesselAeroSampler.cs` | Modify: `SampleExposureInto`, shared per-part function |
| `tests/Periapsis.Sim.Tests/ThermalStep500Tests.cs` | New |
| `docs/plans/known-bugs.md` | Modify |

## Verification

| Check | Result |
|---|---|
| Thermal step's own allocation, 600 parts flying (`ThermalStep500Tests`, `th.*` scopes) | 227 KiB to 0.03 KiB a step |
| 600 parts + 20 hinges, at rest (`RoboticsPerf469Tests`) | 366.7 to 140.0 KiB a step |
| One hinge moving | 561.6 to 333 KiB a step |
| `StepInPlace` against `StepAblating`, 160 steps with ablators and links; `SampleExposureInto` against `SampleExposure` | Equal bit for bit (tests) |
| Tests | `dotnet test Periapsis.sln` (see the merge report) |

### Launch distances (`-harness launch -site pad`, Low, `--audio-driver Dummy`, temp saves and settings)

| Run | Altitude | Vertical speed | Reference |
|---|---|---|---|
| Kerbal X, this branch | 3896.5028 m, stage 6, 70 parts | 265.0218 m/s | 3896.5029 m, 265.0219 |
| `CPU Test 600 v23_5`, stage every 2 s (`PERIAPSIS_LAUNCH_STAGE_EVERY=2`), this branch | 2587.3261 m, stage 1, 35 parts | 114.7266 m/s | 2587.3252 m, 114.7269 |

The branch gives what plan 498 saw, so this plan changes nothing in flight. The drift from the references was bisected: both crafts read the references (2587.3252 and 114.7269; 3896.5029 and 265.0219) at `2a39759e` (plan 475) and at `c065d4c7` (plan 476, the block sums), the 600-part craft also at `d46aa8f3`; Kerbal X reads 3896.5029 at `d46aa8f3` and 3896.5028 at `f8207dc6`, the 600-part craft 2587.3261 there. **Plan 490** (`f8207dc6`, "heat shields are not staged unless the player stages them") is the cause: both crafts carry heat shields that a stage press used to activate. The size is 0.9 mm in 2.6 km (3.5e-7) and 3e-4 m/s in 114.7 m/s (2.6e-6), far inside the 10 % rule; the new reference figures are the ones above.

## Not done

- `pw.thermal` still reads 0.55 KiB a step because the flight commit (`CommitFlightToWorld`) runs inside its scope; that is not the thermal step.
- The rails relaxation (`RelaxThermalOnRails`) still makes a dictionary per call; it runs only above the integration warp cap.

## Outcome

See the merge report.
