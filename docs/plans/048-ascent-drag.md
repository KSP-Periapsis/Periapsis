# 048-ascent-drag.md — A stacked rocket should have the drag of its outside, not of every part

## Goal

The `launch.craft` stack (pod, long tank, engine) flown straight up at full throttle should reach
roughly the reference's speed and altitude at flameout (~1950 m/s, ~45 km) instead of 831 m/s at
20.9 km. More generally: a part's faces that are covered by the part attached to it must not make
drag, and every part that has drag-cube data must make *some* drag.

---

## Problem

### Observed symptom

Plan 047 fixed propellant flow and pressure-dependent thrust. The Editor flight log for
`launch.craft` (`known-bugs.md`, "Ascent drag several times too high") now shows a correct 58.4 s
burn and thrust rising from 168.5 kN to 208.9 kN, but drag at about half the thrust for most of the
burn:

| Time | Altitude | Speed | Thrust | Drag |
|---|---|---|---|---|
| 21 s | 1.1 km | 171 m/s | 173 kN | 32 kN |
| 38 s | 5.8 km | 334 m/s | 188 kN | 117 kN |
| 67 s | 20.8 km | 828 m/s | 209 kN | 96 kN |

That implies an effective drag area (C_D·A) of about 2–4 m² for a 1.25 m stack.

### Measurement — per-part drag area, isolated

`Headless --drag-cube-probe`, Mach 1.05, ρ = 0.5 kg/m³, flow along the stack axis (±Y part frame):

| Part | Cube used | Flow +Y (nose-first) | Flow −Y |
|---|---|---|---|
| `mk1pod_v2` | `Default` | 0.42 m² | 2.96 m² |
| `fuelTank_long` | `Default` | 2.84 m² | 2.84 m² |
| `liquidEngine2_v2` | *(no `Default`)* | `Clean`: 2.92 m² | `Clean`: 2.12 m² |

The tank's end faces are 1.213 m² each, so ~2.4 m² of its 2.84 m² comes from its **front end
face** alone (Cd ≈ 0.79 after shaping, `DRAG_TIP` ≈ 2.5 near Mach 1), plus ~0.4 m² from its rear
face (`DRAG_TAIL`). Side faces contribute ~0.02 m² — the grazing term is not the problem.

### Root cause 1 — attached faces are not occluded (dominant)

`VesselAeroSampler.Sample` (`sim/Aero/VesselAeroSampler.cs`) sums `DragCubeSampler.Sample` for every
part independently. Each part's cube is its drag *in isolation*, so in a stack every interior
end face — the tank's top (covered by the pod), the tank's bottom and the engine's top (covered by
each other) — is scored as if it met the airflow head-on or trailed it. For this craft the flight
sums roughly pod 0.42 + tank 2.84 = **~3.3 m²**, which matches the 2–4 m² measured in flight. With
the covered faces removed the stack is about pod nose + engine tail, several times less.

Nothing in the shipped data records occlusion: the cubes are per-part, and the only information
about what covers what is the craft's attachment graph (`attN`/`srfN`, already read into
`CraftAssemblyPart.ParentInstanceId`) plus each part definition's attachment nodes (position,
direction, size — `data/Parts/AttachmentNode.cs`). The occlusion rule is therefore **our design,
`[H]`**, not a decoded one (same status as `DragCubeSampler`'s composition — docs/09 §1.5).

### Root cause 2 — parts with no `Default` cube have no drag at all

`VesselAeroSampler` looks up only the `Default` label. In `PartDatabase.cfg`, **163 of 505** part
entries have no `Default` cube (18 are `Fairing;Clean`, like this engine; others are deployable
states such as `RETRACTED;EXTENDED_A;…`, `A;B`, `0;1`; 8 have no cube at all). All of those
currently contribute zero drag. For this craft that hides the engine, which *under*-counts drag and
partly offsets root cause 1; fixing 1 without 2 would leave the engine's tail drag missing.

### Root cause 3 (risk, not yet shown) — face polarity is a convention

`DragCubeSampler` assigns face 0 of each pair to `+` (docs/09 Q5a, **open**). The pod shows why it
matters: 0.42 m² one way, 2.96 m² the other. The flight's total fits the pod scoring 0.42
(nose-first), so the convention looks right for this part, but that is one part, not a finding.
This plan measures it (Verification) and does not change it without evidence.

### Why this matters

Every ascent in the atmosphere is affected, and the error grows with the number of stacked parts:
a taller rocket gets *more* drag per part instead of about the same. Re-entry and aircraft are
affected the same way.

---

## Solution

### Decision 1 — occlusion is computed once per assembly, as per-face area reductions

When the aero parts for a vessel are built (the same place `bodyFrameParts` and the drag-cube map
are assembled today — `DemoFreePlaySession` and Headless's `--attitude` path), compute for each part
a set of six face-area reductions:

- For every attachment link (child → parent via `ParentInstanceId` and the node named in `attN`),
  find, on each side, the cube face whose outward normal (after that part's local rotation) is
  closest to the attach direction — the child's node direction and the parent's opposite.
- Reduce both facing faces by the **overlap area = min(area of the two facing faces)**. Clamp at
  zero. A face covered by several children takes the sum of reductions, still clamped at zero.
- Surface (`srfN`) attachments occlude too, but only the child's attaching face and only by
  `min(child face, parent side face)`; the parent's large side face is left alone (a radial part
  covers a small patch of it). `[H]`, written down as such.

`DragCubeSampler.Sample` gains an optional per-face area override (or a pre-occluded cube copy) so
the formula itself does not change. Occlusion must be recomputed whenever the vessel's part set
changes — staging split (plan 045) and decoupling create new vessels whose exposed faces differ.

Rejected alternatives:
- *Rasterised silhouette per frame*: correct in general, but far more cost and code than the
  stack/radial case needs now.
- *Drop interior parts entirely*: wrong for a pod on a wider tank, where the tank's shoulder is
  exposed; the min-area overlap handles that.

### Decision 2 — pick a cube for parts that have no `Default`

A per-part label choice: `Default` if present; otherwise a small, explicit mapping for label sets
whose meaning is plain from their names (`Fairing;Clean` → `Clean` when nothing is attached to the
node the fairing belongs to, else `Fairing`; `RETRACTED…`/`Retracted`/`PACKED` families → the
retracted/packed state); otherwise the **first stored label**. Deployment-state-driven selection
is out of scope; record it in `known-bugs.md`. Report (once, at load) how many parts fell back to
"first label", with the denominator.

### Decision 3 — measure before and after with the same instruments

- A new Headless mode (or extension of `--drag-cube-probe`) that prints the **whole-vessel** drag
  area for a craft at a given Mach/ρ/flow direction, per part and per face, occluded and
  unoccluded. This is the unit-level evidence.
- The Editor flight log (F6) of `launch.craft` is the acceptance test.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Aero/DragCubeSampler.cs` | Modify | Accept per-face area reductions; formula unchanged |
| `sim/Aero/VesselAeroSampler.cs` | Modify | Use per-part occlusion + chosen cube label |
| `sim/Aero/DragOcclusion.cs` | New | Build per-part face reductions from the attachment graph + node defs |
| `sim/Aero/DragCubeLabelChoice.cs` | New (or inside the above) | Label selection rule of Decision 2 |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Build occlusion with the aero parts; rebuild on staging/decouple |
| `tools/Headless/Program.cs` | Modify | Whole-vessel drag breakdown mode; use occlusion in `--attitude` |
| `tests/Periapsis.Sim.Tests/…` | New | Occlusion and label-choice tests |
| `docs/plans/known-bugs.md` | Modify | Close the 047 drag entry or update it with the new residual; add deploy-state cube selection |
| `docs/00-project-plan.md` | Modify | Record the result with numbers |

---

## Implementation Order

1. **Breakdown tool first.** Headless whole-vessel drag breakdown for `launch.craft` at Mach 0.5,
   1.05, 2 — per part, per face, current behaviour. Record as the "before" table.
2. **Label choice** (Decision 2) + load-time fallback count. Re-run the breakdown: the engine now appears.
3. **Occlusion** (Decision 1), including radial attachments. Unit tests. Re-run the breakdown.
4. **Wire into flight**: `DemoFreePlaySession` aero-part build and every place it is rebuilt after
   staging/decoupling; Headless `--attitude`.
5. **Fly** `launch.craft` in the Editor with F6; compare with the reference and the 047 log.
6. `dotnet test`, `unity/sync-plugins.ps1`, update `known-bugs.md` and `00-project-plan.md`.

---

## Verification

**Acceptance — Editor flight log of `launch.craft`, straight up, full throttle:**

| Metric | 047 (before) | Target |
|---|---|---|
| Burn time | 58.4 s | unchanged (58 ± 2 s) |
| Drag at ~334 m/s, ~5.8 km | 117 kN | several times lower; report the number |
| Speed at flameout | 831 m/s | within 10 % of ~1950 m/s, or residual filed with numbers |
| Altitude at flameout | 20.9 km | within 10 % of ~45 km, or residual filed |

Check which speed the reference figure is (surface or orbital) before judging the 10 %; the
Periapsis log has both (`surfSpeed`, `orbSpeed`).

**Breakdown tool (unit-level evidence):**
- Tank in the stack: both end faces fully occluded; remaining drag area ≈ side faces only (~0.02 m² at Mach 1.05).
- Engine's top face occluded; its tail face still counts.
- A lone part (nothing attached) gives exactly the same result as today.

**Unit tests:**
- Two identical cylinders stacked: each loses one end face; total ≈ one cylinder's front + one tail.
- Narrow part on a wide part: the wide part keeps `wide − narrow` of its facing face.
- Rotated part (flipped 180°): the correct face is occluded.
- Radial child: its attaching face is occluded; the parent's side face is not.
- Label choice: `Default` wins; `Fairing;Clean` with nothing below → `Clean`; unknown set → first label.

**Face polarity (Q5a, informational):** record in the task doc which member of the pod's ±Y pair
scored as windward in the successful flight, as one observation towards Q5a. Do not change
`FaceNormals`.

**Regression:** full `dotnet test`; attitude/stability tests (per-part drag torque now changes for
stacked parts — expected, update fixtures with reasons, not blindly); staging split and decoupling
produce vessels whose occlusion reflects their new part sets.
