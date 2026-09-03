# 025 — Task: Force and torque vector overlay

Read `docs/plans/025-force-vector-overlay.md` for full architectural context, and
`docs/plans/how-to-implement-a-plan.md` for the process. **Stop before committing.**

**Unity scripts are C# 9.** Anything under `unity/Assets/` must compile as C# 9 — no `with` on
structs, no file-scoped namespaces, no `global using`, no raw strings. `sim/` and `data/` may use
modern C#; they reach Unity as netstandard2.1 plugin DLLs.

**If you touch `sim/`, run `unity/sync-plugins.ps1` before considering this done.**

## Context files to read first

| File | Why |
|------|-----|
| `sim/Aero/VesselAeroSampler.cs` | `VesselAeroResult` and `Sample` — where drag and lift are merged into one net force (~lines 220-250) |
| `sim/Aero/LiftingSurfaceSampler.cs` | The lift half of that sum |
| `sim/Physics/FlightControls.cs` | `ControlTorque` — the three components exist as locals and are summed at the return (~line 371) |
| `sim/Physics/PoweredPhysics.cs` | `StepWithAttitude`; `ExtraAcceleration` is thrust + drag together |
| `sim/Physics/FlightSession.cs` (~lines 495-590) | The substep loop, and how plan 024 captured last-applied gimbal deflection out of it — copy that mechanism |
| `sim/Presentation/RenderFrameSnapshot.cs` | Per-vessel snapshot; 024 added `GimbalPitchRadians` here the same way |
| `sim/Presentation/SimPresentationAdapter.cs` | Where snapshots are built and where gravity should be recomputed |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (~lines 85-190) | **The template.** CoM/CoT debug markers: per-vessel GameObject dictionaries, one shared visibility flag, `L`-key toggle, per-vessel cleanup |
| `sim/Physics/MomentOfInertia.cs` | The CoM-relative body-frame convention every application point must use |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Runtime TMP construction style for the magnitude labels |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Where SimHost components are registered |

## Block 1 — Split the merged sources

**Files:** `sim/Aero/VesselAeroSampler.cs`, `sim/Physics/FlightControls.cs`,
`sim/Physics/PoweredPhysics.cs` (all modify)

- `VesselAeroSampler`: report drag force/torque and lift force/torque separately. **Keep the
  existing summed `NetForce`/`NetTorque` as they are** — existing callers must not change
  behaviour — and add the breakdown beside them.
- `ControlTorque`: report the reaction-wheel, gimbal and RCS components on `ControlTorqueResult`
  beside the existing summed `Torque`. They are already separate locals; only the return is lossy.
- `PoweredPhysics`: report thrust acceleration and aero acceleration separately, keeping the summed
  `ExtraAcceleration` (the coast/handoff checks depend on it).

**Acceptance:** Block 5's sum tests pass. No existing test changes behaviour, and none should need
editing — if one does, stop and say so rather than adjusting it.

## Block 2 — Snapshot type

**File:** `sim/Presentation/VesselForceSnapshot.cs` (new)

- One immutable value type holding each vector, its application point (CoM-relative, vessel body
  frame), and its magnitude. Torques carry no application point — they are free moments.
- Every vector must state its frame in its XML doc. Frame confusion is this plan's highest-rated
  risk: an arrow in the wrong frame looks entirely plausible and is entirely wrong.
- No Unity types.

## Block 3 — Capture and carry

**Files:** `sim/Physics/FlightSession.cs`, `sim/Presentation/DemoFreePlaySession.cs`,
`sim/Presentation/RenderFrameSnapshot.cs`, `sim/Presentation/SimPresentationAdapter.cs` (all modify)

- Capture the last-applied set in `AdvancePowered`'s substep loop and carry it on the session,
  mirroring how `LastGimbalPitchRadians` / `LastGimbalYawRadians` already work — read that first and
  follow it rather than inventing a second route.
- Expose it from `DemoFreePlaySession`, carry it per vessel on `RenderFrameSnapshot`, populate it in
  `SimPresentationAdapter`.
- Gravity is not captured from the step: recompute it in the adapter from the vessel's position and
  the body's `mu`, applied at the CoM. It needs no plumbing.
- Do not make the capture conditional on the overlay being visible — see the plan's Cost note.

**Acceptance:** a unit test can read a populated force snapshot off `DemoFreePlaySession` after a
powered step, on the pad and in flight, without Unity.

## Block 4 — The overlay

**File:** `unity/Assets/Periapsis/Scripts/ForceVectorOverlay.cs` (new)

- Arrow objects per vessel per vector kind, created once and reused. Follow
  `PartVesselRenderer`'s CoM/CoT marker lifecycle exactly: per-vessel dictionaries, one shared
  visibility flag, cleanup when a vessel goes away, no per-frame instantiation.
- **Toggle on `F10`**, via `Keyboard.current` / `wasPressedThisFrame`. Do not choose your own key
  and do not rebind anything existing. The reason `F10` and not a letter: `docs/plans/023-flight-hud-and-orbital-ops.md`
  §3 is the project's flight key census, it reserves `J`/`L` for translate-left/right in 023c, and
  it records that the CoM/CoT toggle's present `L` binding is a live conflict in flight to be moved
  to `F9` by 023c. Function keys are unbound project-wide, which is why that block is where debug
  instrumentation goes. `F10` is the next one.
- **Do not touch the `L` → `F9` move.** It is 023c's, recorded in the umbrella. If you find `L`
  still bound in `PartVesselRenderer.UpdateDebugMarkerToggle`, leave it — that is expected, and
  "helpfully" fixing it here would put two parts on the same binding. The assembly building is
  unaffected either way: its markers are on a toolbar button, not a key.
- Colours exactly as the plan's table specifies — the palette is interface, not decoration.
- **Log-scaled arrow length** between a floor and a ceiling: thrust is ~10⁵ N and pad drag ~10⁰ N,
  and a linear scale makes everything except thrust invisible. TMP label per arrow with the true
  magnitude in newtons (or N·m), plus one on-screen note that lengths are log-scaled — a log arrow
  must never be read as a quantity.
- Forces draw from their application point along their direction; torques draw as axis arrows
  through the CoM, visually distinct in form from force arrows so the two are never confused.
- Convert from the sim's body frame to Unity once, at this boundary, and note the Y↔Z swap the rest
  of the renderer uses. Verify the convention against gravity, whose direction you know
  independently — if the white arrow does not point at the planet, the conversion is wrong and every
  other arrow is wrong with it.
- C# 9 only. No allocation per frame in the update path beyond what the marker template already does.

## Block 5 — Tests

**File:** `tests/Periapsis.Sim.Tests/ForceSnapshotTests.cs` (new)

- **The components sum to the totals** the step already produced — aero, control torque, and
  acceleration. This is the property that keeps the overlay honest; without it the overlay can show
  a coherent fiction. Hand-compute nothing you can instead assert as an identity against the
  existing summed value.
- Drag and lift are separately non-zero for a craft with a lifting surface in atmosphere (today they
  are indistinguishable, so this test is new capability, not a re-test).
- No atmosphere means zero aero force, not a small residue.
- Application points are CoM-relative in the vessel body frame.
- Do not write a test that asserts an expression the test itself computes — it tests nothing.

Then `dotnet test Periapsis.sln` (265 data + 839 sim pass today; all must still pass) and
`unity/sync-plugins.ps1`.

## Block 6 — SceneBuilder and docs

**Files:** `unity/Assets/Periapsis/Editor/SceneBuilder.cs`, `docs/09-simulation-core.md`,
`docs/10-presentation-layer.md` (all modify)

- Register `ForceVectorOverlay` on the WorldScene SimHost beside `FlightHud` and `Navball`. Do not
  edit `WorldScene.unity` by hand.
- `docs/09`: record that per-source force and torque reporting is part of the simulation's
  interface, and that the parts are required to reconstruct the sums.
- `docs/10`: record the overlay, its palette, the log scaling, and plainly that a log-scaled arrow
  length is not a measurement.

## Implementation notes

- Do not change any physics. This plan adds no term, removes none, and alters no result. If a split
  changes a number, that is a bug in the split.
- Do not extend `DebugOverlay` — it owns scalar text; this is world-space geometry.
- Do not bind over an existing key, and do not invent one: `F10`, per Block 4. If it turns out to be
  taken, stop and say so rather than picking a substitute — the census in `023` §3 is the single
  source of truth for bindings and would need correcting first.
- Match surrounding comment density and XML docs. This codebase comments the *why*.

## Done when

- [ ] `dotnet test Periapsis.sln` green
- [ ] `unity/sync-plugins.ps1` run after sim changes
- [ ] Component sums reconstruct the totals, under test
- [ ] Editor checks from the plan's Verification table pass, gravity's direction included
- [ ] SceneBuilder registers the overlay
- [ ] Stop before commit
