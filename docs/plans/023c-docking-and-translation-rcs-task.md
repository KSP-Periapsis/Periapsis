# 023c — Task: Craft target, docking readout, translation RCS

Read `docs/plans/023c-docking-and-translation-rcs.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Run `unity/sync-plugins.ps1` after `sim/` changes.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Physics/FlightControls.cs` | Body axes; RCS torque path to mirror for translation drain |
| `sim/Physics/PoweredPhysics.cs` | Extra-acceleration hook |
| `sim/Presentation/DemoFreePlaySession.cs` | RCS join, `Step`/`StepPowered`, vessel list |
| `sim/Vessel/DockingProximity.cs` | Gate |
| `sim/World/World.cs` | `AddVessel`, `TryDock` |
| `tools/Headless` docking flags | Existing distance/speed numbers if any; else pick session constants and document them as synthetic |
| `unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs` | Already draws every `frame.Vessels` entry |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Holds the `L` bind this part must move to `F9` |

## Block 1 — Translation on controls + physics

**Files:** `sim/Physics/FlightControls.cs`, powered-step path used by
`DemoFreePlaySession` (`PoweredPhysics` and/or session)

- Add body-frame translation command (right, up, forward), default zero.
- When RCS is on and thrusters exist, apply `F/m` along the commanded world direction
  (orientation × body command). Drain propellant.
- RCS off or empty: zero force, no drain.
- Do not change the torque blender except to sum mass flow if both fire.

**Acceptance:** `RcsTranslationTests` as in the plan.

## Block 2 — Target + spawn + relative snapshot

**Files:** `DemoFreePlaySession.cs`, `FlightHudSnapshot.cs`, `NavReference.cs`

- `TargetVesselIndex` nullable. Cycle helper skips the primary.
- `SpawnDockingTarget()` adds a vessel nearby, same body, matched velocity.
- Snapshot: distance, rel speed, body-frame direction, can-dock.
- NavReference target vector when set.
- If 023b’s `Target` hold mode is present, feed this vector.

**Acceptance:** `DockingTargetTests` as in the plan.

## Block 3 — Dock command

**File:** `DemoFreePlaySession.cs`

- `TryDockWithTarget()` calls `World.TryDock` with the session’s proximity constants.
- On success, clear the target index (indices may have shifted).

**Acceptance:** covered in `DockingTargetTests`.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 4 — Host + HUD

**Files:** `DemoFreePlayHost.cs`, `FlightHud.cs`, `Navball.cs`

- `H N I K J L` only while craft-focused and RCS on (keys may be read always; sim no-ops
  when RCS is off).
- **First: rebind the 020 debug-marker toggle from `L` to `F9`** in
  `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (`UpdateDebugMarkerToggle`,
  ~line 178) and fix its doc comment. `L` is taken by translate-right; that toggle is
  lower priority. Also add a forward note at
  `docs/plans/020-vessel-attitude-dynamics-task.md` §“Toggle” recording the move and why.
- `Y` cycle target; HUD clear control.
- `Enter` dock when can-dock.
- HUD: distance, direction, rel speed, Place target, Dock.
- Navball: target marker.
- Do not steal `V`, `M`, `T`, `R`, `Tab`, `[`, `]`.

**Acceptance:** Play mode — place target, translate with IJKL, readout moves, dock merges.

## Implementation notes

- Translation must not be implemented as extra pitch/yaw. It is a force.
- Primary vessel index remains 0; spawned target is another slot.
- Trademark-free strings: “target”, “dock”, “place target”.

## Done when

- [ ] Tests green, plugins synced
- [ ] IJKL do not orbit the camera
- [ ] `F9` toggles the 020 debug markers; `L` translates
- [ ] Umbrella unchanged-flight check
- [ ] Stop before commit
