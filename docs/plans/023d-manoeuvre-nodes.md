# 023d-manoeuvre-nodes.md — Planning nodes and ghost orbits

**Status: READY.** Full plan, ready to delegate. See companion `023d-manoeuvre-nodes-task.md`.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023a (023b optional for hold-to-burn)

## Goal

The player can put a manoeuvre node on the current orbit, edit its prograde / normal /
radial Δv, see the resulting ghost orbit, and — when on rails — execute it as an impulse
at the node’s time. In physics the node is a budget and a ghost the player burns toward.

## Problem

`ManoeuvreNode` and `RailsPropagator.PreviewManoeuvre` / `ExecuteManoeuvre` already do the
math, and `OrbitLineRenderer` already draws the live path via `ForwardOrbitPath`. Nothing
in the session or the HUD owns a *list* of planned nodes, nothing draws the preview as a
second line, and nothing in Unity creates or edits a node. Headless is the only planner.

`M` is map/orbit framing (013). Node work happens there, not in a new scene.

## Solution

**A manoeuvre plan on the session:** an ordered list of `ManoeuvreNode` (UT + three local
Δv components). Start with **one active node** in this part (a list of length 0 or 1).
Multi-node chains are a follow-on; 023e will want two, so the list API should already
accept N even if the HUD only edits the selected one.

**Create.** In map view, a HUD control “add node” (and optionally click the vessel orbit
line) creates a node at a true-anomaly offset from now — default: a quarter period ahead
(`TrueAnomalyTiming`), Δv zero. Reject if the orbit is not a bound ellipse (escape).

**Edit.** HUD sliders or keys while the node is selected: prograde / normal / radial Δv,
and time along track (or true anomaly). Numbers: total |Δv|, estimated burn time if we
have current thrust/mass (optional; skip if messy).

**Ghost.** Each frame, `PreviewManoeuvre` on the primary’s current rails snapshot (if in
physics, convert with the existing handoff helper or sample `PhysicsState.ToRails` when
legal; if conversion fails, hide the ghost and say so). Draw `ForwardOrbitPath` of the
*previewed* vessel as a second, distinct colour on `OrbitLineRenderer`. Do not mutate the
live vessel.

**Copy the existing second-line shape, do not invent one.** `OrbitLineRenderer` already
keeps `_vesselPatchLines` alongside `_vesselLines` — a per-vessel-index dictionary of
`LineRenderer` for the SOI patch, with its own colour (`vesselSoiColor`) under the same
width-clamp policy (`maxOrbitWorldWidth`). The ghost is a third dictionary of exactly that
form. Reuse the shape-caching / rebuild logic rather than writing a parallel one.

**Execute.** HUD “execute” (or a confirm key that is not Space):
- Rails session: `ExecuteManoeuvre`, replace primary, drop the node.
- Physics session: do **not** impulse-teleport. Show remaining Δv vs the burn; the player
  flies it. A later plan may auto-burn. Optional: “warp to node” on rails using existing
  warp, clamped so we do not skip past the UT without executing — if that is fiddly, skip
  warp-to-node and document it as follow-on.

**023b hook.** `StabilityHoldMode.Manoeuvre` uses the node’s burn direction (inertial Δv
via `OrbitalBasis.ToInertial`) as desired forward when a node exists.

**Delete** clears the selected node.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/ManoeuvrePlan.cs` | New | List + selected index + preview helper |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Own the plan; add/edit/execute |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Node Δv, UT, remaining |
| `tests/Periapsis.Sim.Tests/ManoeuvrePlanTests.cs` | New | Preview does not mutate; execute matches Headless impulsive tests |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Modify | Second line for ghost |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Add / sliders / execute / delete |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | Modify | Manoeuvre marker if the vector is on the snapshot |

## Implementation Order

1. `ManoeuvrePlan` + tests against `PreviewManoeuvre` / `ExecuteManoeuvre`.
2. Session ownership + snapshot.
3. `sync-plugins.ps1`.
4. Ghost line.
5. HUD editor, map-view only or always available when flying.

## Verification

**Unit**
- Preview of a prograde node raises SMA; input vessel elements unchanged.
- Execute on a rails fixture matches `LocalDeltaVAndManoeuvreTests` / Headless Δv
  behaviour.
- Node UT in the past is rejected.

**Functional**
- Map (`M`), add node, bump prograde, ghost Ap rises, live orbit unchanged until execute.
- On a rails coast, execute jumps the live orbit onto the ghost.
- In physics on the pad, add is refused or ghost hidden (not a bound orbit) — defined,
  not a throw.

**Regression**
- Live orbit line still updates during a burn. 022 loop. `M` still toggles map framing.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Physics→rails conversion at the pad | Medium | Refuse nodes unless a bound ellipse exists |
| Clicking the orbit line in map view | Medium | HUD button is the mandatory path; line-click is optional |
| Two-node list needed by 023e | Low | Store a list now, HUD edits selected |

## Future Enhancements

1. Multi-node drag gizmos on the map.
2. Autoburn in physics.
3. Warp-to-node.
4. Plane-change and Lambert.
