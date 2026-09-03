# 023b — Task: Stability assist hold targets

Read `docs/plans/023b-stability-hold-modes.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Run `unity/sync-plugins.ps1` after `sim/` changes.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Physics/FlightControls.cs` | `LookRotation`, `ControlTorque`, rate fields; **do not call `Integrate` on the live path** |
| `sim/Presentation/DemoFreePlaySession.cs` | Where controls are applied each step; `StabilityAssistEnabled` |
| `sim/Presentation/NavReference.cs` | Marker directions from 023a |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | `ApplyFlightInput` — stick rates |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | Markers to click |
| `docs/09-simulation-core.md` §1.4.5 | Assist is a toggle, not a permanent damper |

## Block 1 — Enum + hold math

**Files:** `sim/Physics/StabilityHoldMode.cs`, `sim/Physics/StabilityHold.cs` (new)

- Modes listed in the plan, including reserved Target / AntiTarget / Manoeuvre.
- Input: current orientation, desired forward, desired up hint, current body rates,
  player stick rates, max rate (rad/s).
- Output: merged pitch/yaw/roll rates. Player non-zero stick on an axis wins that axis.
- `Current` mode: desired orientation is a stored quaternion, not a marker.
- Reserved modes without a vector: treat as Current.

**Acceptance:** tests in Block 3; no Unity types.

## Block 2 — Session

**File:** `sim/Presentation/DemoFreePlaySession.cs` (modify)

- `StabilityHoldMode` property, default `Current`. Setter.
- When assist turns on into `Current`, snapshot the current attitude as the hold pose.
- Each step, if assist is on, replace the session’s commanded rates with
  `StabilityHold`’s merge *before* `ControlTorque`. Stick values still come from
  `SetControls`.
- Do not call `FlightControls.Integrate`.

**Acceptance:** existing `DemoFreePlayRotationTests` / control-authority tests still pass;
new tests in Block 3 cover hold.

## Block 3 — Tests

**File:** `tests/Periapsis.Sim.Tests/StabilityHoldTests.cs` (new)

- Error-reduction test from the plan.
- Stick override.
- Assist off → no hold rates.
- Switching to Prograde does not require Unity.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 4 — Snapshot + HUD + navball

**Files:** `FlightHudSnapshot.cs`, `FlightHud.cs`, `Navball.cs`

- Snapshot carries the mode and “assist on”.
- HUD: buttons or a short cycle list for the implemented modes; show the active name.
- Navball: clicking a marker sets the matching mode. Click does **not** flip `T`.
- Raycasts must not also rotate the solar-system camera. This is nearly free:
  `SolarSystemCamera` orbits on right-drag only, and `SceneBuilder` already creates the
  `EventSystem`. A `GraphicRaycaster` on the HUD canvas is the whole fix.

**Acceptance:** click prograde, press `T`, nose moves toward the marker in Play mode.

## Implementation notes

- `T` binding stays in the host; do not add a second toggle.
- Wheels-then-RCS blending is unchanged.
- UI copy: “hold prograde”, not original-game product terms.

## Done when

- [ ] Tests green, plugins synced
- [ ] Assist-off tumble still possible
- [ ] Umbrella unchanged-flight check
- [ ] Stop before commit
