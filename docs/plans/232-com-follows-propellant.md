# 232-com-follows-propellant.md — Centre of mass and inertia follow the propellant left

**Status:** DONE (2026-10-14). Part masses follow their tanks' contents (dry + current); CoM and inertia move as fuel drains, with the vessel position shifted so the CoM does not jump.
**Branch:** `232-com-follows-propellant`
**Fixes:** found in plan 231: the centre of mass and moment of inertia are frozen at their launch (full-tank) values.

## Goal

As tanks drain, a craft's centre of mass, moment of inertia and pitch stability change the way its remaining propellant
dictates. A plane at half fuel flies like a plane at half fuel. The craft does not jump or twitch when its centre of
mass moves.

## Problem

- `CraftAssembly.Build(…, resourceDensities)` folds each part's **initial** resource mass into
  `CraftAssemblyPart.MassKg` (sim/Craft/CraftAssembly.cs:62–171). The doc comment at :87–100 calls a time-varying CoM
  out of scope.
- `MassKg` never changes after spawn.
- Every consumer recomputes CoM and inertia from `MassKg` (`CraftAssembly.ComputeCom`, `World.ComputeComLocal`,
  `MomentOfInertia.Compute`). These cover aero moments, thrust and gimbal arms, RCS, wheel and ground contact,
  collision spheres, docking, splits and rendering.
- Measured 2026-10-14: setting the `Aeris 4A`'s propellant to 100 / 50 / 10 % leaves its pitch moment unchanged to
  0.5 %, because only the inventory changes.

## Solution

1. **Live part mass.** Each part's mass is its dry mass plus the current contents of the tanks it owns
   (`ResourceTank.OwnerPartInstanceId`, `ContentsMassKg`). Unowned tanks stay where they were counted at spawn. Do not
   add contents to a `MassKg` that already holds the initial contents: start from dry mass
   (`BuildDryMassByInstanceId` / the spawn dry mass) and add the current contents.
2. **Where it is applied.** The world vessel's `AssemblyParts` get their `MassKg` refreshed from the inventory:
   - after a physics step that drained or transferred resources;
   - when a resource is set (harness, transfer UI, ISRU);
   - throttled, so a refresh only happens when some part's mass changed by > 0.1 % or > 1 kg, to keep allocations low.
   - A single helper does this, so every consumer keeps reading `MassKg` unchanged.
3. **No jump.** When the refresh moves the CoM by Δ (assembly frame), shift the vessel's live physics position by
   `attitude · AssemblyOffsetToDrawnBody(Δ)`, as the dock merge does (`World.cs` ~2709). Do it on the unpacked
   `PhysicsState` while in physics, and on the rails state otherwise. The velocity change (ω × Δ) is negligible at
   these Δ; record it as `[H]` design.
4. **Caches.** Anything cached against the part list or the CoM (collision spheres, drag occlusion keyed on the parts
   reference, contact elements, wheel-steering reference) must still be correct. Refresh, or confirm it is
   mass-independent.
5. **Editor.** `EditorAssemblyDraft.Snapshot` uses dry mass only. Leave it, or make it use the editor's fill levels if
   that is a one-line change; say which.
6. **Docs.** `docs/09-simulation-core.md`, mass/CoM section: one rule line saying CoM and inertia follow the current
   resource mass. Update the `Build` doc comment.
7. **Harness.** `DescribeMassProperties()`: total mass, CoM (assembly frame), scalar inertia, and the top 5 parts by
   mass with their dry and current mass.

## Verification

| Case | Expected |
|---|---|
| Unit: two-tank craft, drain the forward tank | CoM moves aft by the hand-computed amount; inertia changes |
| Unit: refresh is idempotent; no double counting at spawn | CoM at spawn equals plan 020's wet CoM |
| Unit: vessel position shifts by the CoM delta (no jump in the CoM's inertial position across a refresh) | |
| Live: `Aeris 4A` `SetPropellantFraction(1 / 0.5 / 0.1)` then `PitchMomentBreakdown` at 1,050 m/s, AoA ±2 | pitch moments change with fuel; report the slope per fuel level |
| Live: rocket ascent (`AscentToOrbitReport` on `Kerbal X`) | completes as before; no visible twitch at staging or during the burn |
| `dotnet test`, Unity console | green, 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Per-step refresh cost | Medium | Threshold; reuse lists |
| Renderer pivot (vessel root = CoM) moves | Medium | The position shift keeps world placement fixed; check visually |
| Splits and docking assume a stored `MassKg` | Medium | They read the refreshed values; unit test a stage split after drain |

## Outcome

Implemented by Sonnet, reviewed. `dotnet test`: Data 811, Sim 2356 (5 new). Live (2026-10-14):
- `Aeris 4A`, gear up, at 5.8 km: as fuel goes 100 / 50 / 10 %, mass goes 19.96 / 14.75 / 10.57 t, CoM z goes −3.111 / −3.182 / −3.290 (moving
  aft), and inertia goes 149,917 / 134,634 / 122,205 kg·m².
  - Pitch-moment slope at 300 m/s: +3.2 / +5.8 / +9.8 kN·m/deg.
  - At 1,050 m/s: +23 / +42 / +70 kN·m/deg.
  - So the plane gets less stable as it burns fuel. Its pitch instability (known-bugs) is not caused by a frozen CoM: the
    owner reports the reference flies with "only fine adjustments" at full fuel and 300 m/s.
- `Kerbal X` `AscentToOrbitReport(80000)`: reaches orbit (80 × 71 km, max Q 29.5 kPa), with all four staging events clean.
  Afterwards the parts' mass and the inventory mass agree to within 8.7 kg.

Editor CoM still uses dry mass (not a one-line change).
