# 054-chute-canopy.md — Draw the parachute canopy, and fix the chute descent rate

**Status:** IMPLEMENTED (canopy confirmed on the Mk16 in flight, 2026-09-27; follow-ups in `known-bugs.md`). Depends on 053 (merged to `main` as `f7128ec`). Branch
`054-chute-canopy`, cut from `main` after 053.

## Goal

A deployed chute is visible: the cap pops off, the canopy grows through its semi-deployed and fully
deployed shapes, points into the airflow, and disappears on cut. And a Mk1 pod under one small chute
lands at the reference descent rate (**5.2 m/s**, measured by the user in the original, 2026-09-26)
instead of ~20 m/s.

The two halves are independent (one is presentation, one is the sim drag path). They share a plan
because both are "chutes do not look or behave right yet" and the descent fix is small. Part A can
merge without Part B if B's residual stays open.

---

## Problem

### A. Canopy not drawn (`known-bugs.md` "Chute canopy not drawn")
The sim deploys chutes (plan 050), but Unity draws the packed model for the whole flight. The only
signal is 052's stage-icon tint. What exists:
- **Sim state is ready.** `ParachuteState(Phase, DeployFraction)` (`sim/Craft/ParachuteState.cs:41`),
  per part instance, on the vessel record, exposed as `DemoFreePlaySession.ParachuteStates`
  (`:499`). Phases: Stowed, Armed, SemiDeploying, SemiDeployed, Deploying, Deployed, Cut.
  `DeployFraction` runs 0→1 during each deploying phase.
- **The configs name what to animate.** All five stock chutes carry, in `ModuleParachute`:
  `capName = cap`, `canopyName = canopy`, `invertCanopy = true`, and
  `semiDeployedAnimation` / `fullyDeployedAnimation` (`semiDeploySmall`/`fullyDeploySmall` on the
  single chute, `semiDeployLarge`/`fullyDeployLarge` on the other four).
- **The model loader cannot animate yet.**
  - `PartLoader.BuildMeshHierarchy` (`unity/.../PartLoader.cs:316`) builds one flat child per mesh
    name. There is no real transform parenting, so a canopy's pivot and its parent chain are lost.
  - The `.mu` animation chunk (tag 2) is specified [C] in `docs/02` §8.10, but both readers skip it
    (`MuReader.TryReadAnimation` walks and discards; `MuMeshExtractor` calls `TrySkipAnimation`).
  - So neither the clips nor the transforms they target are available to Unity.

### B. Chute descent ~3.8x too fast
The user measured 5.2 m/s in the original for a Mk1 pod + Mk16 chute. We land at ~20 m/s.
- **Cause found (probable):** `DRAG_CD` in `Physics.cfg` ends at `key = 1 1 1 1`, and
  `HermiteCurve.Evaluate` clamps past the last key (`sim/Curves/HermiteCurve.cs`, remarks: clamp is
  our own `[H]` choice, never falsified).
- The chute's `DEPLOYED` cube faces have Cd 6.5–8.6 (`PartDatabase.cfg`, `parachuteSingle`), so every
  face is read as Cd 1, a ~7.5x drag loss.
- Measured on the install: **26 of 787** drag cubes have a face Cd > 1. They are every chute
  SEMIDEPLOYED/DEPLOYED cube, the deployed landing gear, three pods (`kv1Pod`–`kv3Pod` Default), and
  12 asteroid/comet shapes.
- Hand arithmetic (sea level, 900 kg, overall low-Mach factor 0.5 × 8 × 0.1 = 0.4):

  | `DRAG_CD` reading past the last key | Terminal velocity |
  |---|---|
  | Clamp (today) | 17.9 m/s |
  | Extend along the last key's tangent (slope 1, so Cd = x) | 6.5 m/s |
  | Reference | 5.2 m/s |

- **Residual:** extrapolation explains ~7.5x of the ~14.8x drag gap. ~1.6x remains, not diagnosed
  (candidates: low-Mach `DRAG_MULTIPLIER` 0.5, face/direction mapping `docs/09` Q5a, leeward face
  handling, the altitude of the reference reading). This plan measures it and does **not** guess a
  factor to close it.

---

## Solution

### Part B first (sim, small, measurable)
1. **Headless descent measurement.** Add a Headless mode (or a sim test) that drops the pod + chute
   craft from the install at altitude, deploys, and reports terminal velocity at sea level with the
   drag terms per part. This is the instrument for both the before and after numbers.
2. **Curve extrapolation past the last key.** Add a `HermiteCurve` evaluation option that extends
   linearly along the boundary keyframe's tangent. Use it for `DRAG_CD` only. Every other curve keeps
   the clamp, because nothing else has evidence for a change.
   - Mark it `[H]` in `docs/09` with this plan's reasoning: the last key's tangent is 1 exactly, so the
     curve would read as identity above Cd 1.
   - Record the clamp reading as refuted by the 5.2 m/s reference, in place, per the corrections rule.
3. **Guard the ascent.** The 048 ascent reference (Mach ~1, within 5 %) must not move. Its parts have
   no face Cd > 1, so it should not change. The existing ascent tests prove it.
4. **Residual.** Report the measured descent rate against 5.2 m/s. If the gap is under 10 %, close the
   known-bugs item. If not, leave it open with the new number and the ranked candidates above.
   Tuning a factor to hit 5.2 is **not** allowed without evidence.

### Part A (data + presentation)
1. **Decode tag-2 animation clips** in the data layer, into a `ModelAnimation` model:
   - clip name;
   - per curve: target transform path, property name, and keys (time, value, in-slope, out-slope,
     tangent mode);
   - the default clip name.
   Property names are Unity strings the file carries (for example a local-scale component). They are
   quoted as byte-matched literals, never renamed.
   - Acceptance: every tag-2 chunk in the corpus decodes with zero unconsumed bytes, reported with a
     denominator.
2. **Keep transform parenting.** Expose the `.mu` object tree (parent, local pose, name) so the loader
   can build a real hierarchy. The `Parenting` probe in `docs/analysis-tools/muprobe/` already reads it.
   - Scope: build the true hierarchy for **every** part if that passes the regression check (vessel
     looks identical, gimbals still work).
   - Otherwise, build it only for parts with a `ModuleParachute`. The implementer measures which, and
     reports it.
3. **Identify the canopy visually (dump, then ask).** A small tool writes, for each of the five chute
   models: the object tree, which objects the `cap`/`canopy` names resolve to, the clips with their
   target paths and properties, and a Unity capture at clip time 0 / end for each clip.
   - Output goes to a scratch folder. **Stop and ask the user** to confirm canopy, cap and orientation
     before wiring presentation (memory: dump assets for visual ID).
4. **Drive it from sim state** in `PartVesselRenderer`, following the gimbal/exhaust pattern
   (maps keyed vessel → part → component, built on rebuild, cleared on removal):

   | Phase | Cap | Canopy |
   |---|---|---|
   | Stowed / Armed | shown | hidden |
   | SemiDeploying | hidden | semi clip sampled at `DeployFraction` |
   | SemiDeployed | hidden | semi clip at its end |
   | Deploying | hidden | full clip sampled at `DeployFraction` |
   | Deployed | hidden | full clip at its end |
   | Cut | hidden | hidden |

   - The clip is sampled on our own evaluator (the same Hermite keys), so the canopy is deterministic
     from sim state. It does not depend on Unity's Animation playback clock.
5. **Orient into the airflow.** Rotate the canopy so its axis points along the surface-relative
   airflow, not the vessel axis. `invertCanopy = true` flips which way the model's axis faces, and the
   dump in step 3 decides the sign. Smooth the rotation so it does not jitter at low airspeed. Hold
   the last direction below a small airspeed threshold.

### Not in scope
- Canopy cloth or physics, and chute heating or destruction (`known-bugs.md`, deferred).
- Chutes on non-primary vessels stepping (already narrowed in 051). Debris chutes draw from whatever
  state they carry.
- General `.mu` animation playback for other parts (doors, gear, solar panels). The decoder is
  general; wiring other modules is future work.

---

## File Changes Summary

| Area | Files |
|---|---|
| Sim | `sim/Curves/HermiteCurve.cs` (extrapolation option), `sim/Aero/DragCubeSampler.cs` (`DRAG_CD` uses it) |
| Tools | `tools/Headless/Program.cs` (descent mode), chute dump tool (Headless mode or `docs/analysis-tools/muprobe/` mode) |
| Data | `data/Model/MuReader.cs` / `MuMeshExtractor.cs` (decode tag 2), new `data/Model/ModelAnimation.cs`, object tree on `ModelExtract` |
| Unity | `PartLoader.cs` (hierarchy), `PartVesselRenderer.cs` (canopy driver), new `ChuteCanopyPresenter.cs` |
| Tests | curve extrapolation, descent-rate regression, corpus tag-2 decode, clip sampling, phase → visibility table |
| Docs | `docs/09` (DRAG_CD reading, [H]), `docs/02` §8.10 if decoding refines it, `known-bugs.md` (both items), `docs/00-project-plan.md` |

## Implementation Order

1. Headless descent measurement: record today's number (expect ~18–20 m/s).
2. `DRAG_CD` extrapolation, then re-measure. Run the full suite and confirm the ascent tests are
   unchanged.
3. Tag-2 clip decode, with the corpus acceptance run.
4. Object tree plus loader hierarchy, with the regression check.
5. Chute dump. **Stop for user visual confirmation.**
6. Canopy presenter: visibility, clip sampling, airflow orientation.
7. Docs, then sync plugins. The user flies it.

## Verification

- **Descent:** Headless terminal velocity for pod + Mk16 at sea level. The target is 5.2 m/s. Report
  the number and the gap, and the known-bugs item closes only within 10 %. A regression test pins the
  measured value.
- **Ascent unchanged:** all 048 ascent and drag tests pass with unchanged expectations.
- **Other parts with face Cd > 1** (26 of 787 cubes): list which ones change drag, with before and
  after for the landing gear and `kv*Pod` cases. This is an expected change, but it must be reported.
- **Decode:** "N of N tag-2 chunks decoded, 0 unconsumed bytes" across the install's `.mu` files.
- **Visual:** the user confirms from the dump (step 5), then in flight: cap pops, semi and full shapes
  grow, the canopy trails into the airflow, and it vanishes on cut. Stage-icon tint still matches.

## Risk / Trade-offs

- **The extrapolation reading is [H].** It is well motivated (the last tangent is exactly 1), but
  unconfirmed. The residual 1.6x may mean part of it is wrong. The measurement instrument makes that
  visible rather than hidden.
- **Hierarchy change could move every part's visuals.** Hence the regression check and the
  chute-only fallback.
- **Clip semantics.** Mapping `DeployFraction` linearly onto clip time is our choice. The sim's
  deploy timing already comes from its own model (050).

## Future Enhancements (optional)

- Use the clip decoder for gear, bays and solar panels.
- Cloth-like canopy sway and chute heating.
