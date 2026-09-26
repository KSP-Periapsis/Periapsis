# 049-lifting-surface-frame.md — Wings and fins should lift along their real normal

## Goal

A lifting surface (wing, fin, canard, control surface) should produce lift perpendicular to the
airflow, pushing against the side the air strikes, with a size set by how much the flow meets the
surface's broad face. Concretely: a finned rocket that is pitched off its flight direction should
feel a restoring moment from its fins. Today the fins' lift uses the wrong part axes and a frame
error, so it points the wrong way or vanishes.

---

## Problem

### Where it came from

Plan 048 found that `VesselAeroSampler` sampled drag cubes in body-basis axes, not the part's own
axes (`known-bugs.md`, "Ascent drag", root cause 2). The lifting-surface branch of the same method
builds its axes from the same conjugated part rotation, so it was filed as suspected. Reading the
code shows two faults, not one.

### Fault 1 — the frame step is missing (same as 048)

`VesselAeroSampler.Sample` (lifting-surface block) and `ComputeAngleOfAttack` take part axes as
`partToVessel.Rotate(UnitX / UnitY / UnitZ)`, where `partToVessel = orientation * LocalPose.Rotation`
and `LocalPose.Rotation` is the body-frame pose, conjugated by `CraftAssembly.AssemblyToBodyBasis`
(q' = B q B⁻¹). A vector in the part's own axes needs `partToVessel * B`, the composition 048 added
for drag cubes. Without it, every surface's axes are rotated 90° about X.

### Fault 2 — the code disagrees with itself about which axis is the normal

- `ComputeAngleOfAttack` treats part **+X as the chord** and part **+Z as the normal**.
- The force uses part **+Y as the normal** (`surfaceNormalVessel = partToVessel.Rotate(UnitY)`).

Both cannot be right. The shipped data decides (measured on the reference install, 2026-09-25):

| Evidence | Result | Reading |
|---|---|---|
| Drag-cube face with the largest area, over lifting parts that have a cube | **Z** for 58 of 66; **Y** for 8 of 66 (all 8 are pods/heat shields with body lift) | A flat panel's broad face is its normal: **normal = part Z** for every wing and fin |
| Direction of `node_attach` for lifting parts with one | **X** for 49 of 52 (47 +X, 2 −X); 3 of 52 are fuselage adapters (Z−) | The surface attaches at its root, so **span = part X**; chord is the remaining in-plane axis, **Y** |

So the force's normal (Y) is wrong for every wing, and the angle of attack's chord (X) is actually
the span. `[P]`: both are statistical readings of the part data, not a decoded rule, but the margins
(58/58 wings, 49/52) are wide.

### Fault 2 does not need a chord at all

`LiftingSurfaceSampler.Sample` feeds the lift and drag curves `|sin(AoA)|` and takes the sign from
`sin(AoA)` (docs/09 §lifting surfaces: `lift` converts `Sin(AoA)` to a coefficient). The sine of
the angle between the flow and the surface plane is just the flow's component along the normal:
`sin α = v̂ · n̂`. The chord only matters for which way lift acts *within* the plane, and
`LiftingSurfaceSampler.LiftDirection` already derives that from the flow and the normal. So the
surface model needs **only the normal**. Dropping the chord removes the axis the code got wrong,
and makes spanwise flow produce no lift, which is correct.

### Why it matters

Every craft with fins, wings or control surfaces. A rocket's fins are its passive stability, and
aircraft cannot fly at all. Nothing today measures it: `launch.craft` has no lifting surfaces, and
the existing lift tests use identity part rotations in the frame the old code assumed.

---

## Solution

### Decision 1 — one normal, in the part's own axes

In `VesselAeroSampler`'s lifting-surface block:

- `normal = partToVessel.Rotate(B.Rotate(UnitZ))` with `B = CraftAssembly.AssemblyToBodyBasis`, i.e.
  the part's own +Z taken through the same composition 048 uses for drag cubes.
- `sin α = v̂ · normal`, with `v̂` the velocity relative to the air, and `α = asin(sin α)`, passed to
  `LiftingSurfaceSampler.Sample` unchanged. Lift sign is chosen so that **lift opposes the flow's
  component along the normal**, i.e. it pushes the surface back toward edge-on, which is what makes
  fins stabilising. Verify the sign of `LiftingSurfaceSampler.Force`/`LiftDirection` against this
  and fix at the call site, not in the sampler, if needed.
- `ComputeAngleOfAttack` is replaced by that one line; the chord axis goes away.

Rejected: keep a chord and fix it to Y. It adds an axis nobody needs, and signed AoA from a chord
has to be reduced to `sin α` again anyway.

### Decision 2 — the normal axis is `[P]` and recorded as such

State the Z-normal/X-span reading in code comments and in docs/09's lifting-surface section, with
the counts above and their denominators. Parts whose broad face is not Z (the 8 pods/heat shields)
keep the same rule: their "lift" is body lift and their Z face is not their broad face. Record that
as a known limitation (their lift direction is probably wrong); do not special-case it in 049.

### Decision 3 — tests that need no wheels

1. **Sampler level.** One stock fin (`basicFin`) converted the way flight converts it, fed to
   `VesselAeroSampler` with a known flow. Checks: lift ⟂ flow; lift opposes the normal component
   of the flow; zero lift for flow in the surface plane (both chordwise and spanwise); flipping the
   angle flips the lift; a rotated fin (radial positions round the stack) gives the rotated lift.
2. **Finned rocket, headless.** `launch.craft` plus four fins round the tank bottom (built in the
   Periapsis editor, so the craft file is what the game really writes). Flown straight up in a
   headless reproduction of the Editor session (048's method), with a short pitch input or a small
   initial tilt. Pass: the angle of attack decays after the input stops, faster than without fins;
   without the fix it grows or does not decay. Report the AoA-vs-time numbers, fins and no fins.
3. **Editor.** The same craft, F6 log, same manoeuvre. Acceptance.

An air-spawned glider (spawn at altitude with forward speed) would test lift balancing weight, but
there is no mid-air spawn today (pad, runway, orbit only). Out of scope; file it.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Aero/VesselAeroSampler.cs` | Modify | Normal from part Z via the body basis; `sin α` from the normal; drop `ComputeAngleOfAttack` |
| `sim/Aero/LiftingSurfaceSampler.cs` | Modify only if the sign check requires | Keep the sampler formula; sign fixed at the call site |
| `tests/Periapsis.Sim.Tests/LiftingSurface*Tests.cs` | Modify / new | Real-frame fin tests; update fixtures that assumed the old axes, each with its reason |
| `tools/Headless/Program.cs` | Modify | Pitch-input / initial-tilt option for the finned-rocket run, if the existing flags cannot do it |
| `docs/09-simulation-core.md` | Modify | Surface axes (`[P]`, with counts) |
| `docs/plans/known-bugs.md` | Modify | Close the suspected entry; add body-lift parts' direction; add air-spawn follow-up |
| `docs/00-project-plan.md` | Modify | Record the result |

---

## Implementation Order

1. **Sampler test first, failing.** Write the Decision 3.1 tests against today's code and record
   which fail and how (this is the "before").
2. **Fix** per Decision 1. Sampler tests pass. Full `dotnet test`; update fixtures that encoded the
   old axes, giving the reason for each.
3. **Finned craft.** User builds `launch.craft` + 4 × `basicFin` in the editor (or the implementer
   writes it by hand in the editor's `attN`/`srfN` format, stating so).
4. **Headless run**, fins vs no fins, with the pitch manoeuvre; before and after the fix.
5. `unity/sync-plugins.ps1`; Editor F6 flight (user).
6. Docs: known-bugs, docs/09, 00-project-plan.

---

## Verification

**Sampler (unit):**
- Fin in flight frame: flow along the stack (in the fin's plane) → lift 0.
- Flow with a 5° component toward the fin's +Z face → lift non-zero, ⟂ flow, pointing −Z-ward.
- −5° → equal and opposite.
- Spanwise flow (along part X) → lift 0.
- Fin rotated 90° round the stack axis → lift rotated 90°.

**Finned rocket (headless, then Editor):**
- After a pitch input ends, AoA returns toward 0; report its value 2 s and 5 s after release, fins
  vs no fins. Target: with fins, AoA at 5 s is less than half its peak and less than the no-fins run.
- Ascent performance within a few percent of 048 (fins add some drag; report flameout speed/alt).

**Regression:** full `dotnet test`; 048's `launch.craft` flight unchanged (no lifting surfaces except
the pod's body lift, whose direction changes — report its effect on flameout, expected small).
