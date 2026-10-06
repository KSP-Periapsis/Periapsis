# 074 task — animated deployable parts

Read `docs/plans/074-animated-parts.md` first for the full context. Branch: `074-animated-parts`.

**Rules**
- Stop before committing. Block A has its own gate: stop after it and report the two residual numbers.
- `docs/21-part-animation.md` is the source for clip bindings, target kinds, stored pose and keyframe rules.
  Cite its sections and do not re-derive them.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. MCP `RunCommand` cannot see `Periapsis.Sim`
  types, so measurements go through harness methods. Do not hand in-Editor checks back to the user.
- No trademarks in code, comments, docs or UI text (docs/06). Byte-matched literals (module names, cfg keys,
  property strings) are quoted as code literals only.
- Specs come from the bytes of shipped files (docs/04, docs/05): confidence labels, denominators, record
  negative results. The census tool takes the corpus path as an argument; never hardcode it.
- Stay inside this repository. Never read `unity-merged/`, `decompiled/`, `RECONSTRUCTION-NOTES.md`.
- Every tuning constant is public, grouped, doc-commented `[H]` / "our choice".
- Never use Unity's `Animation`/`Animator` or its clock: poses are sampled from sim state.

**Read before starting**
- `docs/21-part-animation.md` in full, especially §1.1, §1.3, §2.1–2.3, §3, §4 and §6.
- `docs/02-mu-model-container.md` §8.9 (anchor consistency) and §8.10 (tag 2 layout and traps).
- `data/Model/ModelAnimation.cs`, `data/Model/MuMeshExtractor.cs` (`TryReadAnimationData` and its caller).
- `sim/Presentation/ChuteCanopyPose.cs`, `unity/Assets/Periapsis/Scripts/ChuteCanopyPresenter.cs` — the
  pattern to generalise.
- `sim/Craft/DeployState.cs`, `sim/Presentation/PartActions.cs` (`DeployStateOf`, launch defaults).
- `sim/Presentation/RenderFrameSnapshot.cs` (`RenderPartSnapshot`), `sim/Presentation/SimPresentationAdapter.cs`
  (where part snapshots are built).
- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (clone build, chute presenter attach and per-frame
  apply, wheel and gimbal animation, pick box sizing).
- `sim/Presentation/PartCatalogue/PartStagingEligibility.cs` (deploy module rules), `data/Parts/SolarPanelData.cs`,
  `data/Parts/WheelPartData.cs`, `unity/Assets/Periapsis/Scripts/PartLoader.cs` (`ExtractModelPath`).
- `docs/analysis-tools/` for existing census style; `docs/observations/` for record format.

## Block A — residual measurements — gate

Already measured in docs/21, so do not redo: key inventory, resolution (159 of 191), target kinds, stored
pose, `deployedPosition`, durations.

- [ ] Extend `animcensus` (corpus path argument): for the clips bound by `ModuleDeployableSolarPanel`,
      `ModuleDeployableAntenna`, `ModuleDeployableRadiator`, `ModuleWheelDeployment`, check whether every
      target path resolves under the object that carries the chunk. Report it with a denominator.
- [ ] Gear/legs: list the transforms that both the deploy clip and `suspensionTransformName` /
      `caliperTransformName` / `wheelTransformName` move.
- [ ] Add both to docs/21 (§5 and a new subsection) with labels.
- [ ] **Stop and report.**

## Block B — data

- [ ] Each decoded animation records the hierarchy path of the object that carries it; existing readers and
      byte-exactness unchanged.
- [ ] Each curve records its target kind (word 0: 0 transform, 1 material, 2 component). Byte consumption
      unchanged and `walk` still 701/702.
- [ ] Deploy-animation spec per part (docs/21 §2.1): solar panel / antenna / radiator → `animationName`
      (absent ⇒ static, nothing to animate); `ModuleWheelDeployment` → clip `animationStateName`, anchor
      `animationTrfName`, `deployedPosition` (0 or 1).
- [ ] `PartLoader`: if `mesh =` does not resolve and the part's directory holds exactly one `.mu`, load that
      (docs/21 §2.3). Otherwise keep the current warning.
- [ ] Tests: nested anchor recorded; target kind read; spec present / absent / static panel /
      `deployedPosition` 0 and 1 / clip missing from model.

## Block C — sim

- [ ] Generic clip sampler: per target path, the position / rotation / scale components a clip drives at a
      clip time; kind-0 curves only (others skipped and counted); Hermite on stored slopes, `tangentMode`
      ignored; untouched components keep rest; rotation normalised; stepped keys as plan 054.
- [ ] Chute posing delegates to it; existing chute tests unchanged and green.
- [ ] `DeployState` fraction toward extended for every phase.
- [ ] Check whether 072c's deploy state covers `ModuleDeployableRadiator`. If it does not, add it the same way
      as antennas and note it in the plan outcome.
- [ ] `RenderPartSnapshot` carries the deploy fraction for deployable parts (null otherwise), filled by
      `SimPresentationAdapter` with 072c's defaults.
- [ ] Tests for the sampler, the fraction, and the snapshot field.

## Block D — Unity

- [ ] Deploy-animation presenter: resolve targets under the anchor once, keep stored poses for undriven
      components, and apply the sampled pose each frame, including in settled states, because the stored pose
      is never trusted (docs/21 §4). Clip time = fraction, or 1 − fraction when `deployedPosition` = 0. No work
      while the fraction is unchanged. Unresolved targets or a missing clip are skipped and logged once.
- [ ] Attached in `PartVesselRenderer` next to the chute presenter; deploy pose applied before wheel offsets.
- [ ] Pick box recomputed when a part's fraction settles.
- [ ] Harness: per animated transform, local pose vs. the sampler's value; a way to set a part's deploy
      fraction directly for screenshots.
- [ ] Snapshot: per-vessel sun direction in the body frame from `ElectricalSystem.ComputeSunDirectionBodyFrame`
      (sim change: run sync-plugins; test it).
- [ ] Tracking spec from cfg: panel tracks when deployable and `isTracking` is not false; radiator tracks when
      `trackingSpeed` > 0; antennas never. Rate = `trackingSpeed`, and the panel default is a public `[H]`
      constant.
- [ ] Radiators: track `pivotName` after the clip pose, only when extended, rate-limited, and ease back to zero
      otherwise. The rotation axis is a single local axis, `[H]` until a screenshot confirms it.
- [ ] Panels: dump each deployable panel's pivot candidates (`breakName` targets, names containing "pivot")
      to a folder with screenshots. **Stop and ask the owner which transform is the pivot.** Then wire it the
      same way.
- [ ] Harness: per tracking part, the angle between the facing axis and the sun direction.
- [ ] known-bugs: visible tracking vs. body +Y generation.
- [ ] Live: panel, antenna, radiator, legs, plane gear (must show stowed when retracted), `roverWheelM1-F`
      stowed / mid / deployed (screenshots); retract reverses;
      mid-extend quicksave reloads at the same pose; deployed panel and radiator follow the sun while the
      vessel rotates, and retracted ones don't; chutes, wheels, gimbals unchanged; no idle frame cost.

**Gate 074:** suite green, live checks reported with screenshots, `known-bugs.md` updated with anything
deferred, plan status updated with outcomes.
