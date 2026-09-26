# 050 task — parachutes

Plan: `050-parachutes.md`. Branch: `050-parachutes`.
Stop before committing. C# 9 in `unity/Assets/**`. No float `==`. Report numbers with denominators.

## Block 1 — data
- [x] `data/Parts/ParachuteData.cs`: per part, `minAirPressureToOpen`, `deployAltitude`,
      `semiDeploymentSpeed`, `deploymentSpeed`, `autoCutSpeed`. Keyed by `JoinKey`.
- [x] Corpus test: resolves 5 of 5 stock chutes (report matched/total of parts with the module).

## Block 2 — state machine
- [x] `sim/Craft/ParachuteState.cs`: Stowed → Armed → SemiDeploying → SemiDeployed → Deploying →
      Deployed → Cut; deploy fraction at the module rates.
- [x] Tests: arm on stage; no opening below the pressure threshold; semi → full only at ≤
      deployAltitude; staged low passes through semi then full (not instant); cut when landed and
      slower than autoCutSpeed; rates give 2 s / 8.3 s for the Mk16-XL.

## Block 3 — drag
- [x] `VesselDragOcclusion.CubeOverrides`; `VesselAeroSampler` uses it before the label lookup.
- [x] Cube blend (areas and coefficients linear in the deploy fraction).
- [x] Tests: blend end points equal the labels; Mk16-XL `DEPLOYED` falling at Mach 0.02,
      ρ 1.225 gives 234 m² ± 1 % through `VesselAeroSampler`.

## Block 4 — session
- [x] Step chute states each physics step (pressure, radar altitude, landed, speed), rebuild overrides.
- [x] Expose chute states for the log; add a flight-log column (state + fraction of each chute).
- [x] Full `dotnet test`; `powershell -File unity/sync-plugins.ps1`.

## Block 5 — flights
- [ ] Recovery craft (user builds in the editor): Mk16-XL on Mk1 pod, decoupler, tank, engine;
      chute in its own stage.
- [x] Headless: short burn (throttle cut early), coast to apex, stage decoupler, then chute.
      Table: semi-deploy altitude/pressure, full-deploy start height, descent rate at 1000/500/200 m,
      touchdown speed, cut time, peak deceleration.
- [ ] Editor over MCP with the harness; same table.

## Block 6 — wrap up
- [x] docs/09: `ModuleParachute` key table with `[P]`/`[H]`.
- [x] known-bugs: narrow "Drag-cube label ignores deployment state" (chutes done); file canopy
      visuals, chute heating, chute save round-trip.
- [x] `00-project-plan.md`. Stop — do not commit.

## Results (implementation)

- Block 1: 5 of 5 `ModuleParachute` parts parsed (358 parts in `Squad/Parts`).
- Block 3: Mk16-XL `DEPLOYED` through `VesselAeroSampler` = 93.68 m², the probe's 93.7 m². The task's
  234 m² target was 2.5× the probe's own output; corrected in `docs/09` §1.4.4b.
- Block 4 seam found by the flight: staging added only engines to `ActivatedPartIds`, so no chute
  ever armed (188 m/s impact). Fixed in the staging loop; pinned by `ParachuteSessionTests`.
- Block 5 (Headless reproduction, scratch craft pod + Mk16-XL + decoupler + FL-T200 + LV-T45, not the
  user's editor craft):

| Check | Result |
|---|---|
| Semi-deploy | on staging at 5997 m, 0.55 atm (9774 m / 0.38 atm on a 40 s burn). The 0.04 atm threshold is not reached by this craft; unit-tested only |
| Full deploy starts | 997 m |
| Descent rate 1000 / 500 / 200 m | 88.7 (still semi) / 14.3 / 14.1 m/s |
| Touchdown | 13.96 m/s, landed, not crashed |
| Cut | 0.02 s after touchdown |
| Peak deceleration | 28.7 m/s² (2.9 g) at 952 m; largest one-step change 6.6 m/s² |

- Stage-at-altitude harness hook: not added (not needed headless; the Editor run can use `PressStage`).
- Editor flight (user, 2026-09-26): chute stages and deploys; no canopy animation (filed); the
  flight HUD shows no row for the chute's stage because its stage panel lists engine stages only
  (filed in `known-bugs.md`, pre-existing since 046).
