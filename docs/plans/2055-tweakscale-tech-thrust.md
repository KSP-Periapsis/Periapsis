# Plan 2055: TweakScale tech gate and SRB thrust (native mods on)

> Corrected by plan 2059 (docs/plans/2059-tweakscale-srb-thrust.md): the `#@TWEAKSCALEBEHAVIOR[SRB]` line in `patches/Squad/Engines.cfg` is an active ModuleManager copy, not a comment, so the SRB exponent (maxThrust 3) does reach the Flea, and the stand-in's thrust does follow it (648 kN at 1.875 m). The "inert" conclusion below is wrong for the thrust path, which 2059 fixed for the readers.

Owner reports with TweakScale (native host on, full standard mod list):
1. In a career (and science) game every scale step is offered; the owner expected steps to be limited by researched tech.
2. Scaling an SRB scales its fuel and mass but not its thrust.

Outcome: item 1 is wired generically but has no effect for stock boosters, because the install's TweakScale config gives them no per-step tech. Item 2 is not fixed: the install's TweakScale exponents do not scale engine thrust for these engines, and the sim plumbing for a rescaled thrust is in place but inert. Owner decision needed (see Open).

## Measurements

Install: `KSP-modtest` (read only). Native host on with the standard 58-folder list from `modhost/README.md`. Part: RT-5 `solidBooster_sm_v2` (its engine module is `ModuleEnginesFX`); also BACC `solidBooster1-1`. Editor check `editor-part-mods -mods-tweakscale` (career variant `-mods-tweakscale-career`), fresh `-saves` per run. Scale value 2.5 = 200 % of the stock 1.25; 1.25 = 100 %.

Scale steps the slider offers (`intervals`, identical base and branch, career and sandbox):

    0.1, 0.3125, 0.625, 0.9375, 1.25, 1.875, 2.5, 3.125, 3.75, 5, 7.5, 10, 20, 20.05  (14 steps)

Career: the career probe-core step fails (probe cores are locked in a fresh career), so the career runs read intervals only; no thrust in career.

Thrust (sim, full throttle, stage pressed, pad, after the reloaded craft launches):

| Run | Config maxThrust | Stand-in maxThrust after scale | Sim thrust N | Launch mass kg |
|---|---|---|---|---|
| RT-5 100 %, base | 192 kN | 192 kN | 164,931 | 1,600 |
| RT-5 100 %, branch | 192 kN | 192 kN | 164,931 | 1,600 |
| RT-5 200 %, base | 192 kN | 192 kN | 163,292 | 12,100 |
| RT-5 200 %, branch | 192 kN | 192 kN | 163,289 | 12,100 |
| BACC 200 %, branch | 300 kN | 300 kN | 250,574 | 61,300 |

Mass scales (RT-5 1,600 to 12,100 kg, x7.56; the Part mass exponent 3 alone gives x8; the remaining difference is not reconciled). Thrust does not.

## Causes

1. Tech gate: `ResearchAndDevelopment.GetTechnologyState` and `PartTechAvailable` always answered "available" in the stand-in. The mod does query them, but the shipped config gives stock boosters no per-step `techRequired` (TweakScale README: unmatched steps are unlocked by default), so there is nothing to gate. The part's own `TechRequired` is not confirmed to gate steps.
2. Thrust: the install's TweakScale exponents for engines are keyed by module class name. Boosters here carry `ModuleEnginesFX`. The only `ModuleEnginesFX` entry (`patches/020_ScaleExponents.cfg` line 334) sets engine spool values only. The `ModuleEngines` exponent (maxThrust 2.5) and the SRB behaviour (maxThrust 3, `TWEAKSCALEBEHAVIOR[SRB]`, commented out in `patches/Squad/Engines.cfg`) do not reach these engines. The stand-in's `ModuleEnginesFX` derives from `ModuleEngines` (`modhost/Stubs/Assembly-CSharp/Engines.cs`); the mod still did not rescale `maxThrust` on it (stand-in value unchanged at 200 %), so the lookup does not walk base types, or has no entry for the subclass.

## Changes (branch 2055-tweakscale-tech-thrust)

- `ExternalCareer.Researched` (sim/World/ExternalModules.cs): researched tech nodes handed over by the head. Null in a sandbox.
- `ResearchAndDevelopment.GetTechnologyState` / `PartTechAvailable` (modhost stubs) answer from those nodes.
- Head: hub (`Boot.ModScenes.cs`) and editor (`VesselEditor.SupplyCareerToMods`, `Boot.Hub.cs`) supply the career; `DemoFreePlaySession.ExternalCareerForMods`.
- `ExternalPartScale.EngineMaxThrustKn` (read from the stand-in's `ModuleEngines.maxThrust`), `CraftAssemblyPart.EngineThrustFactor` (default 1), `CraftModuleMass.EngineThrustFactor`, applied in `ActiveEngines`. Inert while the stand-in's thrust is unchanged (factor 1).
- Harness: `-mods-tweakscale-career`, scale-interval probe, thrust readout, engine diagnostics (`EditorCheck.TweakScale.cs`, `ModStateProbe.cs`).
- Tests: `tests/Periapsis.Sim.Tests/RescaledEngineThrustTests.cs` (3), `modhost/Tests/ResearchTechGateTests.cs` (2).

## Verification

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines: ModHost.Native 524 passed (8 skipped), Data 1,389 passed, Sim 6,228 passed (1 skipped). 0 failed.

## Open

Owner decision on item 2:
- (a) Add exponents for `ModuleEnginesFX` maxThrust/minFuelFlow/maxFuelFlow in a Periapsis-side override (2.5, or 3 for SRBs). This invents a value the mod does not ship.
- (b) Accept the mod's configured behaviour: SRB thrust does not follow scale in this install. Ship the plumbing only. (Chosen for this commit.)

Item 1: wired generically; stock boosters offer all steps because the config gives none. Revisit if the owner wants steps gated by the part's own `TechRequired`.
