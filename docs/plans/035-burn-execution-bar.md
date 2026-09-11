# 035-burn-execution-bar.md — Burn duration estimate, countdown, and depleting execution bar

> **Status: PLAN.** Companion task doc: `docs/plans/035-burn-execution-bar-task.md`.
> **Depends on `033-manoeuvre-node-editing.md`** for the chained plan and for node removal — 035
> consumes both and adds no planning behaviour of its own. Implement 033 first.

## Goal

A small bar that tells the player when to start burning, how long the burn lasts, and how much of it
is left. It shows a countdown to burn start, computed from the node's Δv and the vessel's actual
engine performance; during the burn the bar depletes as Δv is consumed; and when under 1 m/s remains
the node is considered flown and removed, which — via 033's chain — re-anchors any nodes after it
onto the real trajectory.

## Problem

### Nothing currently tracks a burn

Three separate gaps, of increasing severity:

- **No burn duration anywhere.** A grep for `BurnTime`/`BurnDuration` across `sim/` and `unity/`
  returns nothing. The player is told a node's Δv magnitude and its UT, and must judge throttle-up
  time by feel.
- **`ManoeuvreNodeRemainingDeltaV` does not remain anything.** Despite the name, it is computed in
  `DemoFreePlaySession` (`:932-937`) as the magnitude of the node's *planned* Δv components. It is
  constant, and it does not decrease by one metre per second while the engines run. Any bar driven
  from it would sit still for the whole burn. **The name is actively misleading and should be
  corrected as part of this work**, not worked around.
- **Nothing consumes a node.** A node stays in the plan after its burn is flown. The chain in 033
  then keeps folding a burn that has already happened, so every subsequent node is predicted from a
  doubled manoeuvre.

### Why this matters

033 makes multi-burn plans *expressible*. Without execution tracking they are not *flyable*: the
player has no cue when to start, no feedback during, and the plan does not advance when a burn
completes. The auto-remove rule is what closes 033's loop — it is the event that turns a planned path
into the real one.

## Solution

### Burn duration, from the rocket equation

`SimpleThruster` (`sim/Resources/SimpleThruster.cs`) supplies specific impulse and propellant mass
flow, and derives thrust as `Isp · g₀ · ṁ`. `ResourceInventory.TotalMass` supplies wet mass. That is
everything the closed form needs, at full throttle as the user specified:

- exhaust velocity `vₑ = Isp · g₀`
- burn duration `t = (m₀ / ṁ) · (1 − e^(−Δv / vₑ))`
- stage Δv capacity `Δv_max = vₑ · ln(m₀ / (m₀ − m_propellant))`

Burn start follows the standard convention of **centring the burn on the node**: `t_start = t_node −
t/2`. The countdown is `t_start − now`. Centring matters — starting *at* the node puts the entire
impulse late and systematically overshoots.

### The multi-stage limit, stated plainly because it constrains the deliverable

The request was for "performance of the stages involved". **The flight model cannot currently answer
that**, and this is the main finding of the investigation:

- `Staging.ActivateStage(inventory, droppedDryMass)` takes the dropped dry mass as a *caller-supplied
  parameter* — the inventory does not know what a stage weighs.
- `FlightStagingOverview` offers only `RemainingStageBlockCount` and `CurrentStageFuelFraction`.
- There is no in-flight structure mapping a stage to its engines, their Isp, or its propellant.

So a burn estimate spanning future stages is not derivable without first building a per-stage flight
performance model, which is a substantial piece of work in its own right and does not belong inside a
UI bar.

**Therefore this plan scopes the estimate to the active stage**, and is explicit about the boundary
rather than quietly wrong past it: when the node's Δv exceeds the active stage's `Δv_max`, the bar
shows the duration as a **lower bound** and flags that staging is required. A number that silently
assumes one infinite stage would be worse than an acknowledged bound, because the player would trust
it. The per-stage model is the first Future Enhancement.

### Remaining Δv, tracked for real

Remaining Δv must be a live quantity, not a restatement of the plan. At burn start the node's
local-frame Δv is converted once to an inertial vector; each physics tick the actual applied thrust
Δv (acceleration × dt) is subtracted from it. The bar shows its magnitude against the original.

Subtracting the *actual* applied impulse rather than integrating the commanded throttle means the bar
stays honest when the engine flames out, the player throttles down, or staging interrupts the burn.

**Frame discipline.** The remaining vector lives in the inertial frame for the duration of the burn.
The node's stored components are in the orbital local frame at burn epoch (`ManoeuvreNode`'s own doc),
so the conversion happens once at burn start and is not re-derived per tick — re-deriving it against a
*moving* orbital frame would rotate the target under the integration and the bar would never reach
zero. This is the one place in 035 where a frame error is likely, and it produces a plausible-looking
bar that stalls near the end rather than an obvious failure.

### Auto-removal under 1 m/s

When the remaining magnitude falls below 1 m/s the node is removed via the same path 033's context
menu uses. Because 033 derives the chain rather than storing parent links, removal automatically
re-anchors later nodes onto the now-real trajectory — the behaviour requested in 033's third
requirement, triggered here by completion instead of by deletion.

Two details that need to be right:

- **Threshold units.** 1 m/s is a magnitude on the remaining *vector*, not on any single component.
- **Removal is not cancellation.** A node abandoned mid-burn (player throttles down and walks away)
  must keep its reduced remaining Δv and stay in the plan. Only crossing the threshold removes it.
  The bar therefore persists across a paused burn.

### The bar itself

A compact horizontal bar, placed with the existing manoeuvre readout in `FlightHud`, showing:

- **Before the burn** — countdown to burn start, and the estimated duration.
- **During** — remaining Δv as a depleting fill, against the original as the full width.
- **Flagged** — a staging-required marker when Δv exceeds the active stage's capacity.

It is visible only when a node is selected, matching 033's Δv panel.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/BurnEstimate.cs` | New | Rocket-equation duration, stage Δv capacity, staging-required flag. Pure function of thruster + inventory + Δv |
| `sim/Vessel/BurnExecution.cs` | New | Live remaining-Δv vector: conversion at burn start, per-tick subtraction of applied impulse, threshold test |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Drive burn execution from the powered-flight tick; remove the node under threshold; **fix the misnamed `ManoeuvreNodeRemainingDeltaV`** |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Burn duration, countdown to start, live remaining Δv, staging-required flag. Correct the existing field's name/meaning |
| `tests/Periapsis.Sim.Tests/BurnEstimateTests.cs` | New | Rocket-equation cases against independently-known figures |
| `tests/Periapsis.Sim.Tests/BurnExecutionTests.cs` | New | Depletion, frame handling, threshold, abandoned burns |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | The bar |
| `docs/00-project-plan.md` | Modify | Record 035 |

## Implementation Order

1. **`BurnEstimate`.** Pure, no state, trivially testable.
2. **`BurnExecution`.** The live vector and threshold.
3. **Session wiring.** Drive execution from powered flight; remove under threshold; correct the
   snapshot field.
4. **Sim tests.** Blocks 1–3.
5. **`sync-plugins.ps1`** — blocks 1–4 touch `sim/`; Unity sees plugin DLLs, not source.
6. **The bar.**
7. **Project plan.**

## Verification

### Unit (sim, delegable)

| Test | Asserts |
|---|---|
| **Duration against a hand-computable case** | Choose Isp, ṁ, m₀ and Δv so the rocket equation gives a round number, and assert that figure — **not `(m₀/ṁ)(1−e^(−Δv/vₑ))` recomputed in the test**. A test that restates its own formula tests nothing; this project has shipped that defect |
| Thrust consistency | `ThrustForceNewtons` equals `vₑ · ṁ` for the thruster used — an independent cross-check on the constants |
| Small-Δv limit | For Δv ≪ vₑ, duration approaches `m₀ · Δv / F` (the impulsive approximation), derivable without the exponential |
| Stage capacity | `Δv_max` matches `vₑ · ln(m₀/m_dry)` on a hand-computed case |
| Staging-required flag | Set exactly when node Δv exceeds `Δv_max`; duration reported as a lower bound |
| **Depletion reaches zero** | Applying the full planned Δv as actual impulse drives remaining to ~0, not to a residue. A stalled bar is the symptom of the frame defect named above |
| **Frame fixed at burn start** | Over a burn spanning significant true anomaly, remaining depletes monotonically. Re-deriving the frame per tick would show it plateau |
| Partial burn | Applying half the Δv leaves half remaining, and the node stays in the plan |
| Threshold removes | Crossing below 1 m/s removes the node; at 1.5 m/s it stays |
| Threshold is on the vector | A node with components summing to more than 1 m/s individually but under 1 m/s in magnitude is removed |
| **Removal re-anchors (033 integration)** | After auto-removal, a following node's originating state is the real post-burn vessel, and its stored UT and Δv are unchanged |

Sim suite must stay green — **1006 passing** before 033, plus 033's and 035's additions.

### In-Editor (cannot be delegated)

| Check | Expected — and why independently known |
|---|---|
| **Centred burn lands the orbit** | Start the burn at the countdown's zero and hold full throttle. A circularisation node should produce a near-circular orbit. Starting *at* the node instead of half a duration early systematically overshoots — so the resulting orbit is an independent witness that centring is right |
| Bar empties as the burn runs | Fill tracks down smoothly and reaches zero as thrust ends |
| Node disappears at the end | And any following node visibly jumps to the real path (033's behaviour, triggered by completion) |
| Abandoned burn persists | Throttle down halfway; the node stays with reduced Δv and the bar holds its position |
| Staging flag appears | On a node whose Δv exceeds the active stage, the flag shows and the duration is marked a lower bound |
| Countdown matches reality | Time from countdown zero to bar empty is within a few per cent of the quoted duration at full throttle |
| Bar hidden with no selection | Matches 033's Δv panel visibility |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **Remaining vector re-derived against a moving orbital frame each tick** | **High** | Produces a bar that looks right and stalls near zero. Convert once at burn start; the monotonic-depletion test targets it |
| Multi-stage estimate not deliverable from the current model | **Medium — accepted and scoped** | Active stage only, with an explicit staging-required flag and a lower-bound duration. Per-stage model is Future Enhancement 1 |
| `ManoeuvreNodeRemainingDeltaV` already exists and means something else | Medium | Correct the field rather than adding a second one beside it; a HUD reading from the stale one would silently not move |
| 1 m/s threshold removes a node the player still wants | Low | It is the requested rule and matches convention; a node under 1 m/s is flown |
| Subtracting commanded rather than actual impulse | Medium | Specified as actual applied Δv, so flameout and throttle-down stay honest |
| Depends on 033 landing first | Low | Stated; 035 adds no planning behaviour and consumes 033's removal path unchanged |

## Future Enhancements

1. **Per-stage flight performance model** — the real fix for multi-stage burn estimates, and a
   prerequisite for a stage-by-stage Δv budget readout. The largest thing this plan defers.
2. **Throttle-aware countdown** — duration at the current throttle rather than assuming full.
3. **Burn autopilot** — hold the node attitude and throttle automatically, using the existing
   `StabilityHoldMode.Manoeuvre`.
4. **Auto-warp to burn start** — `ClampWarpRate` already stops warp 10 s before a node
   (`DemoFreePlaySession:2258`); warping to `t_start` instead of `t_node` is a small follow-on.
