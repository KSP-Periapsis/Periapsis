# 870 - Transfer window: transfer to the current target

**Status:** plan, awaiting approval. **Owner request:** 2026-10-31 (was the backlog stub `transfer-to-target`, now removed). Task doc: `870-transfer-to-target-task.md`.

## Goal

The Transfer tool (tool rail) gets a **Target** choice that plans the transfer to whatever is set as the target: a body, or a vessel (station, asteroid, comet), using the target's orbit. It is disabled with a short reason when there is no target or the target is the craft's own current body. The planning logic is in `sim/` (the planner takes an orbit, not only a body), with tests by numbers.

## What exists (investigated)

- `DemoFreePlaySession.GetEligibleHohmannTargets()` lists the bodies the craft can transfer to: children of its dominant body (moons) and siblings of it (other planets). `TryPlanHohmannTo(bodyId, ...)` calls `HohmannPlanner.TryPlanToBody(vessel, bodies, id, ...)`, adds the departure node to the manoeuvre plan and stores `LastHohmannPlan`.
- `TryPlanToBody` has two branches: **intra-SOI** (target body orbits the dominant body: `TransferAim.TryAim` aims from the real states at the burn time, then searches the aim offset for a safe closest approach) and **interplanetary** (sibling: Hohmann about the parent with `HohmannPhase.TimeToHohmannPhase` for the wait, then the parking-orbit escape burn).
- Plan 416 already makes a body target the pre-selected row: `SuggestedTransferTarget()` returns `TargetBodyId` when it is eligible, and `TransferPanel.Refresh` selects it; choosing a row calls `SetTargetBody`. So a **body** target is already followed by the list; what is missing is (a) an explicit Target entry that shows what is targeted and why it cannot be used, and (b) a **vessel** target: `SuggestedTransferTarget` returns null for it and the planner only accepts a body id.
- A vessel target is `TargetVesselIndex` (`World.Vessels[i].Vessel` is a `RailsVessel`: `DominantBodyId`, `Elements`, `UniversalTime`). The panel's result text and warnings come from `TransferToolModel` (`FlightToolRules.cs`): `Result`, `ClosestApproachLine` (needs a body radius), `PlaneWarning`.

## Design

1. **Planner takes an orbit.** In `sim/Vessel/HohmannPlanner` add `TryPlanToOrbit(chaser, bodies, OrbitalElements targetElements, targetDominantBodyId, ...)` returning a `HohmannPlanToBodyResult`-like record (`HohmannPlanResult`; `TargetBodyId` becomes nullable-free by carrying a `TargetKind`). Cases, decided by the target's dominant body relative to the craft's:
   - **Same dominant body** (a station or asteroid about the craft's own body, the main new case): coplanar Hohmann between the two orbits at the burn point. Aim like the intra-SOI body branch: `TransferAim.TryAim` from the real states with the target's elements (it already takes elements, not a body) and **no** sphere-of-influence offset search (a vessel has no SOI; aim at the vessel, the closest approach is the rendezvous distance). Departure at the next window (phase wait from `HohmannPhase`/`TryAim`), the second burn of the Hohmann reported as the arrival (circularising) Δv in the result, only the departure node added (as for bodies).
   - **Different dominant body, same parent** (a vessel at a moon while the craft is at the home body, or the reverse): out of scope for this plan; refused with "Target is in another body's orbit (<name>); target its body to plan an escape." (Open question 2.)
   - A target whose orbit is hyperbolic/escaping or landed: refused with a short reason.
2. **Body target through the same entry.** `TryPlanToBody` is left as it is; `TryPlanToTarget` in the session dispatches: body target -> `TryPlanHohmannTo(TargetBodyId)` unchanged, vessel target -> `TryPlanToOrbit`. One result type is read by the panel either way.
3. **Session API.** `DemoFreePlaySession.TransferTargetStatus()` returns `(kind, name, refusal)`: none ("No target set"), the craft's own body ("Already in this body's orbit"), a body the planner cannot reach, a vessel in another body's orbit, a landed or destroyed target, or OK. `TryPlanToTarget(out reason, out wait, out deltaV)` plans it. `SuggestedTransferTarget` is kept for the body rows.
4. **Panel.** `TransferPanel` gets a first row **Target** (the label is just "Target"; the targeted name is in its tooltip and the result) above the body list (toggle button, same group as the body rows, name from `TargetName`, disabled with the refusal as tooltip and as the greyed caption). Selecting it makes it the planned choice; Plan transfer calls `TryPlanToTarget`. With a body target the row and the body's own row are the same choice (the body row stays so the list is complete; selecting one selects the other). The result text uses `TransferToolModel.Result` with the target's name; for a vessel the closest-approach line says "Closest approach to <name>: X m" (the planned departure walked to the target's position at arrival, the rendezvous miss), and the plane warning is the same `PlaneWarning` on the relative inclination of the two orbits. `TransferToolModel` gets the vessel wording; rules and wording stay out of the Godot file.
5. **Rendezvous accuracy.** A Hohmann departure puts the craft on the target's orbit at the target's phase only when the target orbit is circular and coplanar; the result states the predicted miss distance rather than promising an intercept. Eccentric targets use `TryAim`'s real-state aim (as the moon branch).

## Out of scope

Plan changes to match planes or a second burn node (the plan adds the departure burn only, as now); transfers between different bodies' orbits for a vessel target (open question 2); a rendezvous planner (the Hohmann departure with a reported miss distance is the original's behaviour of the manoeuvre tool, not a full intercept solver); other-vessel targeting UI (existing).

## Check by numbers (no screenshots)

- Sim unit tests (`HohmannPlannerTargetTests`): craft in a 100 km circular orbit about the home body, a vessel in a 300 km coplanar circular orbit as target: departure Δv equals the closed-form Hohmann `sqrt(mu/r1)(sqrt(2 r2/(r1+r2)) - 1)` within 0.1 %, arrival after half the transfer period, predicted miss at arrival within the phasing tolerance printed; a lower target orbit gives a negative (retrograde) Δv; a target in the same orbit is refused; a target at another body, landed, or hyperbolic is refused with its reason; a moon set as target gives the same node as `TryPlanHohmannTo(moon)` to the bit; no target and own-body target report the refusals.
- Session tests: `TransferTargetStatus` per target kind; `TryPlanToTarget` adds exactly one node; the added node's UT is at least `MinimumDepartureLeadSeconds` ahead.
- Harness: extend the `transfer` scenario (`TransferCheck`) with the Target row: target a station vessel in a higher orbit, press the row and Plan transfer, read the node's Δv and the result text; target a moon and check the row and the body row agree; clear the target and check the row is disabled with the text "No target set"; own body: disabled. Print rows tested of rows present.

Quick tier plus these and `TransferCheck`; build `godot/` and `sim/`, 0 new warnings.

## Decisions (owner, 2026-11-01; no open questions left)

1. A vessel target gets a node like any body: the departure burn, no intercept search (the reported miss distance stays as information).
2. Current rules: a vessel around another body is refused with the reason.
3. The row is labelled just **Target** for whatever is targeted; if that is a body, the row is that body. The body rows stay as they are (design point 4's "Target: <name>" label and its duplicate-row note are superseded: the row reads "Target", the name shows as the tooltip/result text).
4. No plane change (warning only), as with bodies.

**Status: implemented (owner approved 2026-11-01).**

## Fastest window and the in-plane option (owner, 2026-11-01)

The Transfer tool plans the **first window** by default and may miss an inclined target: the far apsis lands at the target's orbital radius, at the angle the target's position projected into the craft's orbit plane has at arrival; there is no out-of-plane aiming and no normal burn. The option "Wait for an in-plane window" (off by default, `[H]`) looks on, one synodic period at a time, for the window where the target is within 35 % of its sphere's radius of the plane at arrival, which keeps the encounter. Before this the planner always did the in-plane wait (the plane search ran whenever the target had a sphere of influence). Tests: `TransferEncounters384Tests` (install tier): the default to the inclined moon asserts apoapsis radius within 1 % of the target's and the in-plane angle under 1 degree (measured 0.000 degrees, both parking orbits); the option asserts the encounter.

## Outcome

- `HohmannPlanner.TryPlanToOrbit` plans a vessel's orbit about the craft's own body (`TransferAim.TryAim`, no SOI search); `TryAim` got an optional `searchSeconds` because a vessel's window comes once a synodic period, which is more than one chaser orbit for close orbits (the scan keeps its step, so existing plans are unchanged: default 0 = the old one-orbit scan).
- `DemoFreePlaySession.GetTransferTargetStatus` / `TryPlanToTarget` (body -> `TryPlanHohmannTo`, vessel -> `TryPlanToOrbit`; both add the departure node through the shared `AddPlannedTransfer`). The panel's Target row is labelled "Target", greyed with the reason in its tooltip and a note line.
- Numbers (`HohmannPlannerTargetTests`, 7 tests): a station at 1,500 km sma from an 800 km craft gives the closed-form Hohmann departure Δv within 1 %; a lower orbit gives a retrograde node; own orbit, another body's vessel (names the body), open orbit, no target, own body are refused; a moon set as target gives the same node as `TryPlanHohmannTo(moon)` (Δv to 9 digits). Harness `targeting` step `transferTargetRow` passes (moon via the row: 1 node, result names it; no target: row disabled "No target set"; co-orbiting vessel: row enabled, plan refused with the planner's reason).
- Quick tier: Data 1097 passed, Sim 5034 passed; `godot/` builds with 0 warnings. Not run: the install-tier `TransferEncounters384Tests` (no install in the worktree; the `TryAim` default path is unchanged).
