# 411 - Boosters (staging, throttle lock, no shutdown, smoke), splashed state (chutes, recover, swimming, bob) and varied beaches

**Status:** DONE (2026-10-20). Shared `sim/` and `data/` plus the Godot head (Unity frozen, ADR-017). **Branch:** `411-srb-chute-beach`
Builds on plans 365 (auto-staging), 370 (engine Shutdown/Activate in the part window), 377 (booster flame and smoke), 351 (shore sand), 196/329/333 (parachutes, water), 401 (large-craft cost), 348 (crew clips), 363 and 334 (Recover).

## Owner requests

1. Solid boosters: (a) auto-staging put a booster and its own decoupler in one stage; engines and boosters must fire first, each decoupler later than the engines it carries, outer before inner (radial, stacked, asparagus); (b) follow the engine cfg flags `throttleLocked` and `allowShutdown`, ignite only by staging or the explicit Activate action, find how a booster lit without being staged; (c) much more smoke, within the shared pool, with a hard cap and distance thinning, measured.
2. Parachutes never folded after a splashdown.
3. The beach band is too even along the coast.
4. (Added mid-task) a crew member in the sea swims (floats at chest height, counted as splashed, swim clips, WASD at a slow speed, boards from the water).
5. (Added) a splashed capsule sat on top of the water: caused by the canopy never collapsing; verify the normal float depth afterwards.
6. (Added) floating craft and swimmers bob gently with the waves, visual only, fading out for a large craft.
7. (Added) a floating vessel read "Flying over water" and could not be recovered: one splashed state used by every consumer.

## Diagnosis

1. (a) `EditorStaging.FindDecouplerEnginePartner` paired a decoupler with an engine directly above **or below** it. A booster hangs below its decoupler, so the pair shared a stage and the booster was lit and dropped in one press. Placement order then also put the core engine (placed first) in the last stage, after the decouplers.
   (b) The cfg flags were not read anywhere (`throttleLocked`, `allowShutdown` are in the 9 solid-booster parts; `RT-10`, `RT-5`, `BACC`, `S2-17`, `S2-33`, `Sepratron`, the large and massive boosters and the two Mk-series). Throttle scaled every engine; a booster dropped to zero thrust at throttle 0; the part window offered Shutdown. The booster that lit unstaged came from `InitializeActivatedEnginesAtSpawn`: when no engine has a stage (`AnyEngineHasValidStage` false: a craft whose engines are all unstaged) it activates **every** engine so a probe craft flies without a press, and that included solid boosters.
   (c) Plan 377 already thickened the trail, but the shared pool (4,000 puffs) was the limit: four boosters at 80 puffs/s and 14 to 22 s lives want 5,760 live puffs, so the oldest were replaced at about 12 s and the column was short whatever the rate. A 600-part craft with many boosters was worse.
2. `ParachuteState.ShouldCut` read only `isLanded`; a vessel held by buoyancy is never landed, so a deployed canopy stayed open (and its drag held the pod up).
3. `TerrainShadingRules.ShoreSand` cut sand by height over the sea (4 to 8 m) and slope only, so on a coast of even slope the band had one width. (Pictures showed an 8 px band all along.)
4. The sim had no splashed state at all. `VesselSituation` ended at landed/flying/sub-orbital/orbiting/escaping, `ClassifySituation` read only `IsLanded`; a floating vessel is not landed (`TryApplyWater` sets `IsLanded = false`) so it fell through to "Flying" (the owner's reading), Recover refused it, the crew log saw no landing and the canopy did not cut. The science classifier already read `IsInWater`. A person outside never entered the water code (a craft path): `CrewMotion.InWater` was hard-wired false, so the swim clips could not play, and the person's ground probe treated the sea-level plane as ground, standing on the water.

## Solution

**Staging (`EditorStaging.cs`, new `EditorStaging.Boosters.cs`).** A decoupler pairs only with the engine **above** it (its parent: that engine lights as the stack below is dropped). After auto-staging, `OrderBoostersAndDecouplers` (only parts this staging placed itself; a loaded or hand-arranged craft keeps its file's staging): every engine with no decoupler below it on a stack node (a booster, or the core engine of a craft with radial boosters) goes to the first stage (the top stage when it holds only engines, else a new one); a decoupler that would fire with or before an engine or decoupler in its subtree moves to a new stage just after the earliest of those. Result: engines first, each decoupler later than what it carries, outer before inner. Plan 365's fuel-line ordering runs after it unchanged.

**cfg flags.** `StockEngineSpec.ThrottleLocked` / `AllowShutdown` read from `ModuleEngines` (shutdown defaults true). `StampEngineSpool`: a locked engine's target is its thrust limit whatever the throttle (the limiter is the only dial, fixed in flight: the part window's Thrust limit is disabled "set in the editor"); `HasLockedEngineActive` keeps the powered path at throttle 0 while one burns (not when starved). `allowShutdown = False`: no Shutdown in the part window once lit, `ShutdownEngine` refuses, and the action-group catalogue offers neither Shutdown nor Toggle for it. Ignition: `CollectAllEnginePartIds` (the spawn fallback) skips throttle-locked engines, so a booster lights only by staging or the Activate action.

**Smoke (`SmokeRules`, `SmokeNodes`).** Booster puffs: 140 per second (was 80), size 22 nozzle radii, 20 to 30 s lives, growth 6, fade holding 0.7 of the life at 0.85 opacity before the fade (`FadeHold`, `Opacity`), a 0.6 m/s^2 lift so the column billows upward. Budget: the pool is sized for High (6,000) and capped per preset (`CapForQuality`: Low 2,500, Medium 4,000, High 6,000; `EffectBudget.Level`, set by `DisplayApplier`); each frame the wanted live count (rate x distance factor x mean life, plus the launch cloud's) sets one `BudgetScale` (plan to 80 % of the cap, at least 0.08) applied to every plume's rate, and `SizeScale` (1 / sqrt, at most 2.5) makes the thinned puffs larger so a column keeps its thickness. `DistanceFactor`: full within 150 m of the camera, 1 / (1 + (d - 150) / 600) beyond, at least 0.2. The replace-oldest hard cap stays.

**Splashed state.** `VesselSituation.Splashed`; `DemoFreePlaySession.IsSplashed` / `IsSplashedVessel(i)`: the live buoyancy state (a part in the water with displaced volume), or a landed/held vessel resting at sea level over deep water (the rails and warp rest), or a swimming person. Used by: the situation readout and vessel list (`HudText`: "Splashed, <biome>"; tracking station text "splashed"), the science classifier, the crew log (a splashdown logs as a Land), Recover (`TrackingStationRules.Recover` accepts it; the pause menu's `RecoverInFlight` allows 2 m/s for a float, 0.5 on land), landing aids (none when splashed) and the canopy cut. `ParachuteState.Step` gets `isSplashed`: cut when splashed and slower than 2 m/s (a float rocks and drifts), the landed limit unchanged.

**Swimming (`EvaMotion.StepSwim`, `StepEva`).** A person over deep water whose ground (the probe finds only the sea-level plane, no pier or hull above it) is the water, at the surface and not lifted by the pack, floats with the centre 0.2 m under the surface (chest height), turns at 1.2 rad/s and swims at 1.0 m/s (0.6 strafing, never above 1.0); the stick is read as on the ground; `CrewMotion.InWater` drives plan 348's swim clips; the person is splashed (not landed), boarding from the water follows the board rule. The personal canopy collapses in the water like a craft's.

**Wave bob (`WaveBobRules`, `VesselNodes.WithWaveBob`).** The first two octaves of the water shader's own field (same hash, smoothing, drift and tile frame) at the floating object's body-local position give a rise of at most 5 cm and a lean of at most 0.95 degrees, faded out for a large craft (all up to 3 m across, none from 25 m). It moves only the drawn root transform; the sim state, the speed Recover reads and the float depth are untouched.

**Beaches (`TerrainShadingRules.ShoreSandWidthFactor`, `TerrainShader`).** Two non-periodic noises (about 700 m and 200 m cells, stretched so some stretches reach nothing and some almost the fourfold width) scale both height limits of the band: up to 4 times at the top of the noise, down to 0.02 at the bottom; on a steep coast the variation is a quarter as strong (full on ground flatter than 6 degrees, a quarter beyond 25). `PERIAPSIS_BEACH_VARY=0` draws the old even band for before pictures.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorStaging.cs`, `EditorStaging.Boosters.cs` | Modify, New | Pairing rule, engines first, decouplers after what they carry |
| `sim/Craft/StockEngineSpec.cs`, `DemoEngineModule.cs`, `ActiveEngines.cs`, `ActionCatalogue.cs` | Modify | cfg flags, spawn fallback, action list |
| `sim/Presentation/DemoFreePlaySession.cs`, `PartActions.cs` | Modify | Locked throttle, rails gate, Shutdown and limiter refusal, splashed canopy |
| `sim/Presentation/DemoFreePlaySession.Water.cs`, `.VesselList.cs`, `.Biome.cs`, `.Science.cs`, `.CrewExperience.cs`, `.Landing.cs`, `.Eva.cs`, `.EvaChute.cs` | Modify | Splashed state and its consumers, swimming |
| `sim/Presentation/HudText.cs`, `FlightToolRules.cs`, `TrackingStationRules.cs` | Modify | Words, Recover rule |
| `sim/Craft/ParachuteState.cs`, `sim/Physics/EvaMotion.cs` | Modify | Splashed cut, swim step |
| `sim/Presentation/SmokeRules.cs`, `WaveBobRules.cs` | Modify, New | Booster look, budget, caps, thinning; wave bob |
| `godot/Scripts/SmokeNodes.cs`, `EffectBudget.cs`, `Settings/DisplayApplier.cs`, `Boot.cs`, `VesselNodes.cs`, `TerrainShader.cs`, `EffectsCheck.cs` | Modify, New | Budgeted pool, preset, bob, beach |
| `data/Geometry/TerrainShadingRules.cs` | Modify | Width factor |
| `tests/...` `SrbStaging411Tests`, `SrbFlight411Tests`, `Splash411Tests`, `Smoke411Tests`, `WaveBob411Tests`, `ShoreSand411Tests`; edits to `EditorStagingTests`, `FuelFlowAsparagus365Tests`, `Aerospike377Tests`, `ExhaustRulesTests` | New, Modify | Evidence |
| `docs/plans/411-*.md`, `docs/00-project-plan.md` | New, Modify | Plan, task, standing plan |

## Verification

See the Outcome. Tests: `SrbStaging411Tests` (radial, stacked, asparagus; flags), `SrbFlight411Tests`, `Splash411Tests`, `Smoke411Tests`, `WaveBob411Tests`, `ShoreSand411Tests`.

## Outcome

**1a staging.** Radial boosters on radial decouplers (placed with a sync after each part and all at once): the core engine and both boosters in the first stage, the decouplers one stage later, a symmetric pair together. Stacked (upper engine over its decoupler over a booster): booster first, the upper engine with its decoupler (2 stages). Asparagus without fuel lines (inner decoupler and booster, outer decoupler on the inner booster): all three engines in the first stage, outer decoupler before inner, 3 stages. Two older tests encoded the bug (engine under a decoupler in one stage; no-fuel-line engines in separate stages) and now state the new rule.
**1b flags.** The install booster `solidBooster_v2` on a pod: with the throttle at 1 and no staging nothing burns and thrust is under 1 N; after staging **198,254 N**, and with the throttle at 0 **198,839 N** (within 0.3 %); the part window lists no Shutdown, `ShutdownEngine` returns "this engine cannot be shut down", the Thrust limit is disabled. How it lit unstaged: the spawn fallback (above), now skipping locked engines.
**1c smoke.** Pictures: `effects-smoke-burn.png` (four-booster GDLV3 at 80 m): a markedly thicker, wider, longer column than the plan 377 one. Cost, harness `launch`, 1280x720, `PERIAPSIS_ASYNC_ANALYSIS=1`, baseline = `origin/main` worktree, alternating, vsync off (means over 1,800 frames, wall frame ms; GPU ms):
| Run | before | after |
|---|---|---|
| the owner's 600-part craft, Low | 21.73 (46 fps), GPU 6.23, smoke 0.88 | 20.16 (50 fps), GPU 6.47, smoke 0.49 |
| the 600-part craft, Medium | 19.65 (51 fps), GPU 8.69, smoke 0.75 | 20.46 (49 fps), GPU 9.20, smoke 0.51 |
| GDLV3 (4 boosters), Medium | 16.68, GPU 7.84 | 16.68, GPU 7.69 |
| GDLV3, High | 16.68, GPU 9.93 | 16.70, GPU 10.71 |
Plan 401's launch numbers were 48 to 51 fps at Low: 50 now. Cost shows as GPU overdraw of the larger puffs (+0.5 ms Medium, +0.8 ms High), the CPU smoke cost falls (the cap and thinning). The two vsync-capped GDLV3 rows say only that nothing was lost at 60 fps.
**2 chutes.** `Splash411Tests`: a pod with a canopy dropped from 300 m at 15 m/s splashes at 32.3 s and the canopy is cut at 32.5 s; the pod settles with its centre 0.23 m under the water plane (its normal float depth); a canopy above 2 m/s is not cut, a landed one keeps its 0.5 m/s rule.
**4 to 7.** The same test: the readout says Splashed (`HudText`: "Splashed, ..."), the science situation is Splashed, Recover is offered (tracking station rule, and the pause menu's with 1.5 m/s, refused at 3 m/s); the person sent outside is floating at 0.2 m under the surface, `CrewMotion.InWater` true, not landed, swims **2.00 m in 2 s** with the stick forward, and boards again (`Board()` null).
**3 beaches.** `before` and `after` pictures of the space-centre coast (north shore, `-harness bodylook -look-lat 0.1991 -look-lon 164.5577`, 900 m, pitch 60): scratchpad `o411/lookbefore2/out/look-5-900m.png` (an even 8 px band) and `o411/lookafter3/out/look-5-900m.png` (a thin band at the left widening to about four times toward the right, irregular edge). Tests: `ShoreSand411Tests` (3).

## Not done / open

- The wave bob's lean and rise are `[H]` constants; the swell is the shader's first two octaves only (not its finer ripples).
- Fuel-line (asparagus) staging keeps plan 365's own ordering; hand-arranged and loaded staging is not touched by the new ordering.
- The buoyancy's 75 % solid fraction of plan 333 is unchanged (the float depth is as plan 333 measured).
