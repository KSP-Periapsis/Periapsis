# 265-godot-part-state-animations.md — Deploys, chutes, linked meshes, variants, lights and heat (Godot step 3, part B)

**Status:** DONE (2026-10-15). Deploy targets, sun tracking, linked mesh, variant visibility and heat tint rules shared; Godot shows all part state. Chute checked by forced phases on the pad, not a real descent.

## Goal

Everything else a part shows about its state appears in the Godot head as in Unity: deploy animations (gear, solar
panels with sun tracking, antennas, bays), parachute canopies, linked meshes (fuel lines, struts), part variants, part
lights and the reentry heat tint. The rules stay or go in `sim/`; Godot gets presentation only. Closes roadmap step 3.

## Problem

Plan 264 posed gimbals, wheels and clamps. The rest lives in Unity presenters, each mixing a rule with Unity calls:

- `DeployAnimationPresenter.cs` (562 lines): resolves `.mu` clip targets (`ResolveOwner`, `ResolveTarget`, `FindDeepByLeaf`),
  samples the clip at the deploy fraction via the existing `sim/Presentation/ClipPose`, measures strokes, and does sun
  tracking (`ApplyTracking`, `WrapPi`, `SunErrorDegrees`). Target resolution by path and the tracking maths are rules.
- `ChuteCanopyPresenter.cs`: canopy scale/orientation; `sim/Presentation/ChuteCanopyPose` already holds the rule.
- `LinkedMeshPresenter.cs`: stretches and aims a line/anchor mesh at its target (`LinkedMeshAttachment` from the snapshot).
- `PartVesselRenderer.ApplyPartVariantObjects`: shows/hides `GAMEOBJECTS` for the snapshot's `VariantName`.
- `PartLightPresenter.cs` (on/off), `PartHeatTint.cs` (`TintFor(ratio)`: colour from temperature ratio).
- Plan 264 left the Godot deploy hook (`PartPoseNodes.DeployPosedRest`) empty, so retracted gear and wheel posing do not
  compose yet.

## Solution

- **Move the rules.** Clip target resolution by path (on the parsed `ObjectNode` tree, engine-free) and sun-tracking maths →
  `sim/Presentation` beside `ClipPose`; linked-mesh stretch/aim maths (target point in the part's model space → scale and
  rotation of the line transform) → `sim/Presentation`; variant object visibility (which object names to show for a
  variant) → `data/Parts` beside `PartVariantsData`; heat tint colour from ratio → `sim/Presentation`. Each Unity presenter
  calls the moved rule and keeps its transform handling. Behaviour unchanged.
- **Godot presenters,** one small class per concern under `godot/Scripts/Parts/` (or alongside `PartPoseNodes`), applying model-
  space results through plan 264's reflection helper. The deploy pose feeds `DeployPosedRest`, so wheels compose with gear
  deploy as in Unity. Heat tint drives the albedo/emission of the part's materials; lights are `OmniLight3D`/`SpotLight3D`
  from the part's `.mu` light data.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/ClipTargets.cs`, `SunTracking.cs`, `LinkedMeshPose.cs`, `HeatTint.cs` | New | Rules |
| `data/Parts/PartVariantsData.cs` (or new helper) | Modify | Variant visibility |
| `unity/.../DeployAnimationPresenter.cs`, `LinkedMeshPresenter.cs`, `PartHeatTint.cs`, `PartVesselRenderer.cs` | Modify | Call rules |
| `godot/Scripts/…` presenters, `PartPoseNodes.cs`, `VesselNodes.cs`, `Harness.cs` | New/Modify | Apply in Godot |
| `tests/…` | New | Each rule |

## Implementation Order

1. Rules with tests, one at a time, Unity repointed after each; offline compile.
2. Godot deploy (with `DeployPosedRest`) and chute.
3. Godot linked meshes, variants, lights, heat tint.
4. Harness scenarios, docs.

## Verification

- **Unit:** clip target resolution on a real stock `.mu` (solar panel, landing gear) finds the transforms named in its clip
  (hand-listed); sun tracking turns a panel to face a given sun within its limits (hand angle); linked mesh length equals the
  distance between the two attach points (hand numbers from a stock craft with a fuel line); variant visibility for a stock
  variant part matches its `GAMEOBJECTS` lines; tint endpoints at ratio 0 and 1.
- **Godot harness (numbers + viewed screenshots):** `deploy` — Aeris 4A gear retract/extend (`G`): gear node pose at fraction 0
  and 1 equals the clip's sampled pose; a stock solar panel deployed in orbit faces the sun within the tracking limit
  (`SunErrorDegrees`). `chute` — a chute deployed in descent: canopy scale equals `ChuteCanopyPose`. `linked` — a stock craft
  with a fuel line/strut: line end within 1 cm of its target. `variants` — a variant part shows only its variant's objects.
  `heat` — a part at a forced temperature ratio has the expected tint.
- **Regression:** `dotnet test`; Unity offline compile; Unity deploy/sun-tracking unchanged (MCP: a panel's `Describe` before/after);
  Godot `launch`, `wheels`, `contacts` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Clip paths resolve differently on Godot's imported tree | Medium | Resolve on the parsed `ObjectNode` tree, map names to nodes once |
| Sun tracking sign under reflection | High | Tested numerically against `SunErrorDegrees` |
| Scope creep (EVA chutes, fairings) | Low | Out of scope; step 9 |

## Future Enhancements

1. Fairings and cargo bay occlusion (step 9 or a later part-state plan).

## Outcome

Built and measured 2026-10-15. `dotnet test Periapsis.sln`: Data 925 passed, Sim 2505 passed (2492 before, +13 in `PartStateRules265Tests`); the Data count was 920 in plan 264's outcome and the
new Data tests are 3 (`PartVariantsVisibleObjects265Tests`), so 2 of the 5 extra are not mine and were not traced. Plugins synced; Unity offline compile (C# 9, real Unity DLLs) 0 errors; the Editor itself recompiled the
changed scripts (assembly newer than the edits, no new `error CS` in `Editor.log`). Godot build: 24 warnings with `--no-incremental`, the same as before, none in a godot file. `selftest` 41 checks (3 new: a node transform read back as its Unity
TRS round-trips in position, scale and rotation).

**What is where.** New rules: `sim/Presentation/ClipTargets` (target resolution over `IClipTree`, clip time, stroke), `SunTracking`, `LinkedMeshPose`, `HeatTint`, `ChuteCanopyPose.TrailDirection`; `data/Parts/PartVariantsData.VisibleObjects`.
Unity: `DeployAnimationPresenter`, `ChuteCanopyPresenter`, `LinkedMeshPresenter`, `PartHeatTint` and `PartVesselRenderer.ApplyPartVariantObjects` call them (their transform handling stays). Godot: `DeployNodes`, `ChuteNodes`, `LinkedMeshNodes`,
`PartVisibility`, `PartLightNodes`, `PartHeatNodes`, `GodotClipTree`, `AnimationCheck`, and changes to `VesselNodes`, `ModelBuilder`, `PartPoseNodes`, `GodotFrames`, `Harness`, `Boot`.
Decision: the clip target rule is generic over a small tree interface rather than over `ObjectNode`, because the Unity and Godot heads resolve on their own built hierarchies (the Unity clone root need not be the model root, the owner rule tries both).
The tests run it on the parsed `ObjectNode` tree.

**Rule tests (hand values).** Resolution on the stock panel `solarPanels4` (owner `solarPanel4/sunPivot/rotator/solarPanel4panels`; the clip drives that node and `panel2` .. `panel6`) and on the stock gear `GearSmall` (anchor `Medium`; the paths
`Base/BayDoor1`, `Base/BayDoor2`, `prong`, `prong/WheelRetract`, `rod` resolve by leaf name with the parents the model gives); sun tracking +45 and -45 degrees (clip pose +90 about Y), no turn for a sun along the axis; the short way round at a limited rate;
the sun error floor of a one-axis pivot (30 deg for a sun 30 deg off the plane); the line length of Aeris 4A's fuel line PARTDATA (0.24416 m by hand) and its far end landing on the link; a zero-length link; canopy trail (halfway at k = 0.5); heat tint at 0, 0.5, 0.75, 1 and above;
variant objects of the stock `liquidEngine3_v2` (`TrussMount`: `ShortShroud=false,Toroid=false,LgTruss=true,SmTruss=false`, the shown `TallShroud` left to the shroud rule).

**Godot numbers (harness).**

| Check | Result | Held to |
|---|---|---|
| `deploy`, Aeris 4A in orbit, 3 gear: nodes at fraction 0 (6144 samples) and 1 (3600) against the clip's raw end keys | position error 0, rotation error 1.7e-6 deg, scale error 3e-16; the ends differ by up to 135.2 deg | 1e-5 units, 0.01 deg |
| `deploy`, gear lights (ToggleLight at 2 s, off at 8 s) | 1080 samples on, 1440 off, 0 mismatches between the light nodes and `IsLightOn` | 0 |
| `deploy`, Viewmatic Survey Satellite in orbit, 2 tracking panels, session facing | 958 samples, sun error 0.0 deg (floor 0.0 deg), 0.0 deg from the session's facing; the pivot was at -179.5 deg of tracking angle | floor + 1 deg |
| `deploy`, the same panels turned 1 rad away, sun alone | error 55.86 deg right after, 0.0 deg after the seek (242 samples), floor 0.0 deg | floor + 1 deg |
| `chute`: 216 samples over 6 forced phases | 0 visibility mismatches, scale error against `ChuteCanopyPose.SampleScale` 4.8e-16 and against the clips' last keys 4.8e-16 (91 samples), canopy axis to the forced airflow 0.0 deg | 1e-5, 1 deg |
| `linked`: 6 fuel lines of Kerbal X | far end to target anchor 0.0000 m, to the link position 0.0000 m, line origin to part origin 0.0000 m; lengths 0.91145, 0.91146, 1.22499, 1.22499, 1.21665, 1.21666 m = `|pos|` x 1.25 by hand | 0.01 m |
| `variants`: 4 variant parts, 13 `GAMEOBJECTS` entries | all 13 nodes found and visible exactly as the config lines and the shroud rule say (e.g. Poodle `DoubleBell`: `Shroud1` shown, `Shroud`, `Shroud2` hidden, 0 visible meshes under the hidden ones) | all |
| `heat`: 73 parts at ratios 0, 0.5, 0.75, 1.0 | tint and overlay colour equal the hand ramp (0.775, 0.265, 0.06, 0.4 at 0.75; 1.0, 0.45, 0.10, 0.8 at 1.0), max colour error 0; overlay on all meshes exactly when the tint is on | 1e-4 |
| `wheels` (Aeris 4A, runway) with the deploy pose composed | steering largest 23.56 deg, error 0.0000 deg; spin ratios 1.0007, 0.9999, 1.0033; gear lowest vertex -0.0765 m (was -0.0843 m before the deploy pose and the visible-meshes-only measure) | 0.1 deg, 10 %, 0.1 m |
| `launch` | altitude 3895.4942 m, vertical speed 264.8431 m/s, stage 6, 70 parts: identical to the baseline | unchanged |
| `contacts` (runway) | end readout identical to the baseline (87761.8 N, 201.816 m/s, 1604.34 m along, 0.431 m off) | unchanged |
| `gimbal`, `pad-idle` clamps, `asymmetric` | gimbal error 0.0 deg (7 engines); clamp feet 0.0055, 0.0056, 0.0056 m; Orbiter One side right, agrees | as plan 264 |

Screenshots (viewed): `harness-deploy-retracted.png` and `harness-deploy.png` (Aeris 4A nose gear up with its bay doors, then down with the wheel), `harness-deploy.png` of the Viewmatic satellite (the Gigantor arrays and the dish out),
`harness-chute.png` (canopy open, trailing along the forced airflow with its lines to the pod), `harness-linked.png` (fuel lines between the radial tanks and the core, partly hidden by the tanks), `harness-variants.png` (the orange and the black-and-white tank variants drawn once each),
`harness-heat-cool.png` and `harness-heat.png` (the whole Kerbal X at ratio 0 and 1.0: normal, then a solid orange).

**Unity readings (MCP, play mode).** Before (the five changed scripts stashed, Editor recompiled) and after, same crafts. `DescribeDeploy` of the Aeris 4A gear on the runway: `WheelRetract` pos (0, -0.107, -0.505) rot 85 deg about X, `PistonExtend` (0, 0.144, 0.330) 44.8 deg,
`BayDoor1` (-0.138, -0.113, 0.616), `BayDoor2` (0.138, -0.113, 0.616), dPos 0 and dRot 0 for all three gears, identical before and after. The Godot gear nodes read back at the same numbers (extended, see the `deploy` JSON). Viewmatic panels on the pad: clip targets identical
(mount (0.214, 0, 0), panelbase (0.027, 0, 0), panel (-0.082, 0, 0), panelcap (-6.309, 0, 0), dPos 0); the tracking angle reads -180.0 deg before, -179.3 deg after, and -176.2 deg a few minutes later, so it drifts with UT (the sun moves) and the 0.7 deg between the two runs is that drift,
not the rule. `DescribeLinkedParts` on Kerbal X: 6 lines, lengths 0.911, 1.225, 1.217 m (the Godot numbers above), gap 0.0000 m, identical before and after. `PartVariantReport` (37 parts) identical in its first lines.

**Not done and not run.** Unity chute, heat tint (`HeatTintReport` reads 0 tinted parts without a hot part) and variant object visibility were not read in play mode: those three presenters are compile-checked and covered by the unit tests only. The `chute` scenario forces phases on the pad, it is not a real descent (the sim
cuts an open chute on the ground at the next step, so the state is written after the step). The panel `deploy` check had no retracted end: a craft spawned in orbit has its panels already out and the harness took no retract action for them, so panels are held to the extended end only; the gear has both. The sun floor
was 0 deg in the orbit run (the sun in the panel's turning plane), so the floor term was not exercised above zero. Heat is an additive overlay material, not the shader's `_TemperatureColor` glow. Fairings, cargo bay occlusion and plumes are not drawn. `site` and `terrain` scenarios were not re-run.
