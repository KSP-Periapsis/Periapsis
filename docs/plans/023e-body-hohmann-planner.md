# 023e-body-hohmann-planner.md — Hohmann transfer to another body

**Status: READY.** Full plan, ready to delegate. See companion
`023e-body-hohmann-planner-task.md`.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023d

## Goal

From a near-circular parking orbit, the player picks another body that shares the current
attractor (the home body’s major moon is the acceptance case), and the planner drops two
manoeuvre nodes: departure now-plus-wait, and circularisation at the target’s SMA. The
ghost from 023d shows the transfer.

## Problem

`HohmannPlanner.Plan` takes a **radius**, not a body. `HohmannPhase.TimeToHohmannPhase`
already computes the wait for a coplanar circular intercept. Nothing in the session or HUD
joins those: no body picker, no wait, no nodes. Headless `--hohmann-to-alt` is same-body
altitude only. A low-home-orbit → major-moon intercept is the transfer M3 actually needs;
heliocentric escape is M4.

## Solution

**`HohmannPlanner.PlanToBody`** (name flexible): given the chaser `RailsVessel`, the body
catalogue, and a target body id,

1. Target must exist, have an ephemeris, and share the chaser’s **current** dominant body
   as parent (chaser in home-body SOI, target is a moon of that body; or chaser in solar
   SOI, target is a planet). Refuse otherwise with a reason.
2. Chaser and target orbits must be near-circular — but **not within the existing
   tolerances**. See “Tolerances” below; this was the one substantive defect in the
   original draft of this plan.
3. Mutual inclination: reuse `RelativePhase.EnsureCoplanar` (`internal`, same assembly —
   no visibility change needed), passing the piloted tolerance below rather than its
   `DefaultCoplanarToleranceRadians`. **Ignore plane change**: the transfer stays coplanar
   with the chaser. Call that out in the HUD as “coplanar approximation”.
4. `r2` = target SMA about the shared parent. `wait = HohmannPhase.TimeToHohmannPhase(...)`.
5. Build two `ManoeuvreNode`s: burn 1 at `chaser.UT + wait` with `HohmannTransfer` Δv1
   prograde; burn 2 at that plus transfer time with Δv2 prograde.

Replace `HohmannPlanner.Plan`’s “burn 1 at current UT” for this entry point — phasing
matters. Keep the old radius API for Headless.

### Tolerances — the existing constants are unusable here

`HohmannPlanner.CircularEccentricityTolerance`, `HohmannPhase.HohmannCircularTolerance`
and `RelativePhase.DefaultCoplanarToleranceRadians` are all **1e-6**. Those are
numerical-test tolerances for synthetic fixtures, not piloting tolerances: a hand-flown
circularisation lands at e ≈ 1e-3…1e-2, and a hand-flown launch is a few degrees off any
given plane. Gating on 1e-6 would make this part’s own acceptance case (“circular parking
orbit, pick the major moon, plan”) refuse every time. Do not reuse them.

Add two constants on `HohmannPlanner`, named and commented as *piloting* tolerances so
nobody later “unifies” them with the 1e-6 ones:

| Constant | Value | Meaning |
|---|---|---|
| `PilotedEccentricityTolerance` | `0.02` | Ceiling on chaser and target `e` for `PlanToBody` |
| `PilotedCoplanarToleranceRadians` | 5° in radians | Ceiling on mutual inclination; plane change is still ignored |

**The error this admits, stated honestly.** The phasing and Δv math treat both orbits as
circles at their SMA. At e = 0.02 the true speed at the node differs from the circular
speed by up to ~2%, so Δv1 can be off by tens of m/s from a low parking orbit, and the
arrival radius drifts correspondingly. That is acceptable *only because 023d’s nodes are
editable* — the planner gives the player a starting plan to trim, not a guaranteed
intercept. Say so in the same HUD line as “coplanar approximation”. Do not widen these
constants to make a test pass; if a case needs more than e = 0.02, it needs a real
non-circular solver, which is a Future Enhancement.

**The underlying helpers throw, so they need an optional parameter.**
`HohmannPhase.TimeToHohmannPhase` (both overloads) hardcodes its e ≤ 1e-6 guard and
throws — yet its body only ever reads `SemiMajorAxis` and `TrueAnomalyAtEpoch`, so the
guard is caller discipline, not a mathematical requirement. Add
`double eccentricityTolerance = HohmannCircularTolerance` as a trailing optional parameter
to both overloads; every existing caller and test is then unchanged by construction.
`HohmannPlanner.Plan(radius)` keeps its own hardcoded 1e-6 guard untouched — `PlanToBody`
does **not** delegate to it, it calls `HohmannTransfer.Plan(mu, r1, r2)` directly (that one
takes radii and has no eccentricity guard) and builds the nodes itself.

**`PlanToBody` pre-checks every gate before calling anything that can throw.** Player input
(“wrong body”, “orbit too eccentric”) returns a structured refusal; an exception escaping
this method is a bug.

**Session command** `PlanHohmannTo(bodyId)` writes both nodes into 023d’s list, selects the
first, and returns wait, Δv totals, and any refusal reason.

**HUD — a dropdown, scoped to exactly two cases.** One control, populated from the
chaser’s **current dominant body**:

| Chaser is in the SOI of | Dropdown lists |
|---|---|
| A planet | that planet’s moons |
| The star | the other planets |

That is the same rule (“siblings under the shared parent, has an ephemeris, excluding the
dominant body itself”) read twice, and it is the whole list — no bodies from other SOIs, no
grandparents, and never the body you are currently orbiting. Empty dropdown (a moon with no
siblings, a system with no sibling ephemeris data) → disable the control with a short
reason; do not show a stale list.

Display uses **role names** from `06` §3 (home body’s major moon, …), never the data
literals as prose. `TMP_Dropdown` built at runtime like the rest of the HUD; there is no
existing runtime-dropdown precedent in the project, so if constructing its template proves
fiddly, a short vertical list of buttons is an acceptable substitute — the requirement is
the *scoping*, not the widget. “Plan transfer” calls the session. Refusal shows the reason.
Success leaves the player in 023d’s editor with a ghost.

**Not in this part:** capture inside the target SOI, mid-course, plane change, Lambert,
autoburn, or departing low home orbit for another planet (that needs an escape burn first).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/HohmannPlanner.cs` | Modify | `PlanToBody` + wait + the two piloted tolerance constants |
| `sim/Orbit/HohmannPhase.cs` | Modify | Optional `eccentricityTolerance` parameter on both `TimeToHohmannPhase` overloads (defaults to today’s value, so no caller changes) |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Eligible bodies + plan command |
| `tests/Periapsis.Sim.Tests/HohmannPlannerBodyTests.cs` | New | Moon-from-parking wait and nodes; refusal cases |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Body list + plan button |
| `tools/Headless/Program.cs` | Modify (optional) | Flag to plan-to-body id for inspection |

## Implementation Order

1. `PlanToBody` + tests with synthetic coplanar circular bodies (do not hardcode stock
   names in tests; use ids and role comments).
2. Session eligible-list + plan → `ManoeuvrePlan`.
3. `sync-plugins.ps1`.
4. HUD picker.

## Verification

**Unit**
- Synthetic parent + moon: wait ≥ 0, node1 Δv prograde matches `HohmannTransfer` at r1→r2,
  node2 UT = node1 UT + transfer time.
- Different parent: refuse.
- `e` above `PilotedEccentricityTolerance`: refuse (structured result, **not** a throw).
- `e` = 0.01 (inside the piloted tolerance, far outside 1e-6): **succeeds**. This is the
  test that would have caught the original defect — do not omit it.
- Mutual inclination above `PilotedCoplanarToleranceRadians`: refuse.
- Eligible-body list from a moon-orbiting chaser contains only sibling moons; from a
  star-orbiting chaser only the other planets; never the dominant body itself.
- Existing `HohmannPlanner.Plan(radius)` and `HohmannPhase` tests unchanged (the new
  tolerance parameter is optional and defaults to the old value).

**Functional**
- In a circular home-body parking orbit, pick the major moon, plan: two nodes appear,
  ghost Ap near the moon’s SMA, live orbit unchanged.
- On the pad: refuse (not a near-circular orbit).

**Regression**
- 023d execute still works on planner-created nodes. Headless `--hohmann-to-alt` unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Major moon inclination vs coplanar solver | Medium | Documented coplanar approximation at `PilotedCoplanarToleranceRadians`; no plane-change Δv |
| Piloted tolerances admit a few percent Δv error | Medium | Nodes are editable (023d); HUD says “approximate plan, trim the node”. Do **not** widen past e = 0.02 |
| Someone later “unifies” the piloted constants with the 1e-6 ones | Medium | Both constants carry a comment saying why they are separate, and a test asserts `PilotedEccentricityTolerance > HohmannCircularTolerance` |
| Circularisation at SMA is not an SOI capture | Medium | Honest HUD copy: “circularise at target orbit radius”, not “land on the moon” |
| Phasing wait can be many days | Low | Show wait on the HUD; player already has warp |

## Future Enhancements

1. Plane-change and inclined Hohmann, and a non-circular (Lambert) solver that would let
   the piloted eccentricity tolerance go away entirely.
2. Patched capture burn at SOI entry (M4).
3. Heliocentric transfer from low home orbit (M4).
