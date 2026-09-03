# 023d — Task: Planning nodes and ghost orbits

Read `docs/plans/023d-manoeuvre-nodes.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Run `unity/sync-plugins.ps1` after `sim/` changes.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Vessel/ManoeuvreNode.cs` | Existing DTO |
| `sim/Vessel/RailsPropagator.cs` | `PreviewManoeuvre` / `ExecuteManoeuvre` |
| `sim/Orbit/ForwardOrbitPath.cs` | Ghost samples |
| `sim/Orbit/TrueAnomalyTiming.cs` | Default node placement |
| `sim/Orbit/OrbitalBasis.cs` | Burn direction for navball / hold |
| `tests/Periapsis.Sim.Tests/PreviewManoeuvreTests.cs` | Behaviour to match |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Where the ghost line goes |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | `IsMapView` — do not rebind `M` |

## Block 1 — ManoeuvrePlan

**File:** `sim/Vessel/ManoeuvrePlan.cs` (new)

- Ordered list of nodes, selected index.
- Add at UT (must be ≥ vessel UT), edit components, delete.
- `Preview(vessel, bodies, positions, maxStep)` → rails vessel, no mutation.
- Keep this type Unity-free.

**Acceptance:** `ManoeuvrePlanTests`.

## Block 2 — Session + snapshot

**File:** `DemoFreePlaySession.cs`, `FlightHudSnapshot.cs`

- Session owns a `ManoeuvrePlan`.
- Add-node uses current primary rails (or physics→rails when legal). Default UT = now +
  a quarter period on a bound ellipse; otherwise fail with a reason string.
- Execute: rails → `ExecuteManoeuvre` + replace primary; physics → no impulse.
- Snapshot: selected node Δv, UT, burn direction for the navball.

If 023b’s `Manoeuvre` hold exists, feed the burn direction.

**Acceptance:** tests through the session, not only the plan type.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 3 — Ghost line

**File:** `OrbitLineRenderer.cs`

- Second polyline from `ForwardOrbitPath` on the previewed vessel.
- **Model it on the existing `_vesselPatchLines` dictionary** (same file, next to
  `_vesselLines`): a per-vessel-index `LineRenderer` map with its own colour field, reusing
  the shape-cache and rebuild path. Do not write a new line-management scheme.
- Distinct colour, same pixel-width policy (`maxOrbitWorldWidth`) as the live vessel line.
- Hidden when there is no node or preview failed.

**Acceptance:** in Play mode, raising prograde Δv visibly changes the ghost, not the live
line.

## Block 4 — HUD

**File:** `FlightHud.cs` (and navball marker if the snapshot has the vector)

- Add / delete / execute.
- Edit prograde, normal, radial, and time (or anomaly).
- Show |Δv| and UT.
- Execute is a no-op in physics except for a short HUD note (“fly the burn”).

**Acceptance:** map view not required for the HUD to work, but the ghost is easier to see
there. `M` still toggles map framing.

## Implementation notes

- Do not invent a second impulse integrator.
- Do not hand-edit the scene; `OrbitLineRenderer` is already on SimHost.
- British spelling: manoeuvre, matching existing types.

## Done when

- [ ] Tests green, plugins synced
- [ ] Ghost is preview-only
- [ ] Umbrella unchanged-flight check
- [ ] Stop before commit
