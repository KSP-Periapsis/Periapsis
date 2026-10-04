# 054 task — chute canopy and descent rate

Plan: `054-chute-canopy.md`. Read it first. Branch: `054-chute-canopy`. Stop before committing.
C# 9 in `unity/Assets/**`. No float `==`. Report counts with denominators. Never tune a factor to hit
a reference number without evidence. Record refuted readings in place, with the reason.

Read before starting: `sim/Curves/HermiteCurve.cs`; `sim/Aero/DragCubeSampler.cs` (~162–209);
`sim/Aero/DragCubeBlend.cs`; `sim/Craft/ParachuteState.cs`; `DemoFreePlaySession.StepParachutes`;
`data/Model/MuReader.cs` (`TryReadAnimation`); `docs/02-mu-model-container.md` §8.10;
`unity/.../PartLoader.cs` (`BuildMeshHierarchy`); `unity/.../PartVesselRenderer.cs` (gimbal/exhaust
maps); `docs/analysis-tools/muprobe/Parenting.cs`; `AGENTS.md` flight-fixture notes.

## Part B — descent rate

### Block 1 — instrument
- [ ] Headless mode (or install-gated sim test) that spawns `mk1pod_v2` + `parachuteSingle` from the
      install catalogue at 1,500 m, deploys, steps to touchdown, and prints velocity at 100 m and at
      touchdown plus per-part drag terms (face Cd raw → curve → final). Record today's number.

### Block 2 — `DRAG_CD` extrapolation
- [ ] `HermiteCurve`: opt-in linear extrapolation along the boundary key's tangent (both ends). The
      default stays clamp. Unit tests: past the end with tangent 1 → identity; the default is
      unchanged.
- [ ] `DragCubeSampler` evaluates `DRAG_CD` with extrapolation. No other curve changes.
- [ ] Re-measure Block 1. Full suite: 048 ascent/drag tests unchanged. List every test whose result
      moved, with a reason for each.
- [ ] For the 26 cubes with face Cd > 1: before and after drag area for the landing gear and
      `kv1Pod`–`kv3Pod`.
- [ ] Regression test pinning the measured descent rate. The comment gives the 5.2 m/s reference and
      the gap.
- [ ] `docs/09`: DRAG_CD reading past its last key, `[H]`, with the evidence. Clamp recorded as
      refuted.
- [ ] `known-bugs.md` "Chute landing speed": update with the numbers. Close it only if within 10 %.
      Otherwise leave the ranked residual candidates.

## Part A — canopy

### Block 3 — decode tag-2 clips
- [ ] `data/Model/ModelAnimation.cs`: clips (name; curves with path, property, keys of time, value,
      in-slope, out-slope, tangent mode), and the default clip name.
- [ ] `MuReader` / `MuMeshExtractor` return them instead of discarding.
- [ ] Corpus test (install-gated): every tag-2 chunk decodes, 0 unconsumed bytes, "N of N".

### Block 4 — transform hierarchy
- [ ] `ModelExtract` exposes the object tree (name, parent, local pose).
- [ ] `PartLoader` builds real parenting. Check: a stock craft looks identical and gimbals still move.
      If not, restrict to parts with `ModuleParachute` and say why.

### Block 5 — dump and ask (STOP)
- [ ] Tool: for the five stock chutes, write to a scratch folder the object tree, what
      `capName`/`canopyName` resolve to, and the clips with their target paths and properties. Also
      write Unity captures at time 0 and at the end of each clip.
- [ ] **Stop. Ask the user** to confirm canopy, cap and axis direction (`invertCanopy`).

### Block 6 — presenter
- [ ] `ChuteCanopyPresenter` (per chute part, built and cleared like the gimbal map) reads
      `Session.ParachuteStates` each frame and applies the plan's phase table. It samples the
      semi or full clip at `DeployFraction` with our evaluator.
- [ ] Canopy points along the surface-relative airflow, smoothed, held below a small airspeed.
- [ ] Sim-side tests for the pure logic (phase → visibility/clip/time), in `sim/` where it can live.

### Block 7 — wrap-up
- [ ] `docs/02` §8.10 if decoding refined it. `docs/00-project-plan.md` with evidence.
      `known-bugs.md` "Chute canopy not drawn" closed.
- [ ] `powershell -File unity/sync-plugins.ps1`. Unity console clean.
- [ ] Stop before commit. Hand off with the descent numbers, the decode denominator, the list of
      moved tests, and what the user should check in flight.
