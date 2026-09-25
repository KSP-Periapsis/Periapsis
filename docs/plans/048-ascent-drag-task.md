# 048 task — ascent drag

Plan: `048-ascent-drag.md`. Branch: `048-ascent-drag`.
Stop before committing. C# 9 in `unity/Assets/**`. No float `==`. Report numbers with denominators.

## Block 1 — whole-vessel drag breakdown
- [x] Headless mode: for a `--craft` + `--install`, print drag area per part and per face at a given
      Mach / ρ / flow direction (default: along the stack axis, nose-first).
- [x] Record `launch.craft` at Mach 0.5, 1.05, 2 as the "before" table below.

`Headless --drag-breakdown`, flow +Y (nose-first), ρ = 0.5, craft = the editor's `launch.craft`.
"047 flight" is what the flight summed: pod + tank, no occlusion, engine missing (no `Default` cube).

| Mach | Pod | Tank | Engine | 047 flight | All parts, no occlusion |
|---|---|---|---|---|---|
| 0.5 | 1.400 | 2.412 | (0) / 2.126 `Clean` | **3.81 m²** | 5.94 m² |
| 1.05 | 0.423 | 2.836 | (0) / 2.924 `Clean` | **3.26 m²** | 6.18 m² |
| 2 | 0.262 | 3.287 | (0) / 3.496 `Clean` | **3.55 m²** | 7.05 m² |

## Block 2 — cube label choice
- [x] `Default` if present; `Fairing;Clean` → `Clean` when its node has nothing attached, else `Fairing`;
      retracted/packed families → that state; otherwise first label.
- [x] Load-time log: how many parts fell back to first label, of how many.
- [x] Tests for each rule.

## Block 3 — occlusion
- [x] Per-part six face-area reductions from the attachment graph (`ParentInstanceId` + node defs):
      facing faces reduced by min(area); radial: only the child's face.
- [x] `DragCubeSampler` accepts the reductions; formula otherwise unchanged; lone part identical to before.
- [x] Tests: stacked cylinders, narrow-on-wide, flipped part, radial child.
- [x] Re-run Block 1: fill the "after" table.

| Mach | Pod | Tank | Engine | Total (occluded) |
|---|---|---|---|---|
| 0.5 | 0.231 | 0.201 | 0.963 | **1.39 m²** |
| 1.05 | 0.056 | 0.018 | 0.224 | **0.30 m²** |
| 2 | 0.040 | 0.008 | 0.126 | **0.17 m²** |

Plan checks: tank's both end faces fully occluded, remaining ≈ side faces (0.018 m² at Mach 1.05,
plan expected ~0.02) ✓. Engine's top occluded, tail counts ✓. Lone part: no reductions (test) ✓.

Review fixes (after the first implementation pass):
- Craft node ids are short (`bottom`, `srfAttach`); definitions use `node_stack_bottom` /
  `node_attach`. The exact-match lookup found nothing, so no face was ever occluded in a real craft.
- Occlusion looked up only `Default`, so the engine contact was skipped. It now uses the chosen label.
- The Periapsis editor writes `attN = <parent's node>,<parent>` on the child only, unlike stock
  (`<own node>,<other>` on both). Stack faces are now picked from the direction between origins and
  each contact is counted from both ends; surface contacts use the child's `node_attach` direction.
  Before this change the breakdown showed the tank's bottom and the engine's *tail* occluded.
- Parent id now comes from `link` lines (a stock root part lists its child in `attN`).
- `Fairing;Clean` → `Fairing` when a stack contact lies along the fairing node (`ModuleJettison`
  `bottomNodeName`); retracted/packed prefix match ignores case.
- Label fallback report: 89 of 491 part entries fall back to first label (153 of 491 lack
  `Default`). Logged by the Unity host via `DemoFreePlaySession.DragCubeLabelReport`.
- Occlusion cached per part list instead of recomputed every step; attach links kept in saves.

## Block 4 — wire into flight
- [x] `DemoFreePlaySession`: build occlusion with the aero parts; rebuild after staging split / decouple.
- [x] Headless `--attitude` uses it.

## Block 5 — fly
- [x] Editor, F6 log of `launch.craft` straight up, full throttle. Fill the acceptance table in the plan,
      noting whether the reference figure is surface or orbital speed.
- [ ] Note which pod ±Y face scored windward (Q5a observation). Do not change `FaceNormals`.

## Block 6 — wrap up
- [x] `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`.
- [x] Update `known-bugs.md` (close or update the 047 drag entry; add deploy-state cube selection).
- [x] Update `00-project-plan.md`. Stop — do not commit.

## Block 5 findings — first Editor flight (after the review fixes)

The F6 log matched 047 almost exactly: burn 58.4 s, 122 kN drag at 328 m/s / 6 km, flameout
760 m/s surface at 19.6 km. The loaded plugin was checked in the Editor: it produced the correct
occlusion for `launch.craft`. A headless reproduction of the same session (stock bodies/atmosphere,
same Create inputs) reproduced the log (122 kN at 327 m/s) and showed CdA 3.32 m² with occlusion,
3.34 without, 3.31 with the flow reversed. So the cube saw the air side-on.

Cause: `VesselAeroSampler` sampled cubes with body-basis axes (see `known-bugs.md`, root cause 2).
Fixed by applying `AssemblyToBodyBasis`. New test `Nose_first_flight_meets_the_cube_on_its_plus_Y_face`;
`Sample_composes_orientation_then_part_rotation_not_the_reverse` updated with the basis step.

Reproduction after the fix: CdA 0.25 m² at Mach 1.05 (the breakdown predicted 0.30), flameout
≈ 1845 m/s surface / 43.2 km. The reference is ~1950 m/s / ~45 km; the surface figure is 5 % low
and the orbital figure (≈ 2020 m/s) 4 % high, so it is within the plan's 10 % either way.

Q5a observation: with the frame fix, nose-first flight scores the pod's +Y face (face 2, 0.05 m² at
Mach 1.05) as windward and the engine's −Y face (face 3) as the trailing tail. The flipped-flow
resample at Mach 1.05 gave 1.49 m², against 0.24 m² nose-first. `FaceNormals` unchanged.

Editor re-flight (F6 log) after the frame fix — matches the reproduction:

| Metric | 047 | 048 | Target |
|---|---|---|---|
| Burn time | 58.4 s | 58.4 s | 58 ± 2 s ✓ |
| Drag at ~340 m/s | 117 kN (5.8 km) | 12.2 kN (3.4 km) | several times lower ✓ |
| Speed at flameout | 831 m/s | 1863 m/s surface / 1868 orbital | ~1950 ± 10 % ✓ (−4.4 %) |
| Altitude at flameout | 20.9 km | 40.4 km | ~45 ± 10 % ✗ (−10.2 %) |

The reference figure is not stated as surface or orbital; on a vertical ascent they differ by only
~5 m/s here, so it does not change the result. The altitude residual is filed in `known-bugs.md`.
