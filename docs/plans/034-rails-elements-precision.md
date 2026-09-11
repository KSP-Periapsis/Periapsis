# 034-rails-elements-precision.md — Stop re-deriving orbital elements every coasting tick

> **Status: PLAN.** Companion task doc: `docs/plans/034-rails-elements-precision-task.md`.
> Inserted ahead of `035-burn-execution-bar.md` after a performance investigation during
> `033-manoeuvre-node-editing.md` traced an 18 fps stall to this defect. Independent of 033/035 —
> no dependency either way — but numbered to land first since it is the more fundamental fix and
> 035's burn-bar work will be easier to verify on top of a renderer that isn't fighting this.

## Goal

A vessel coasting on rails in a circular (or near-circular) parking orbit runs at full frame rate,
the same as any other orbit shape. Circularising is one of the most routine actions in the game —
launch, circularise at apoapsis, park, dock — and today it is also the one that tanks performance
hardest.

## Problem

### Observed symptom

A vessel in a stable, unperturbed circular orbit (200 km, e ≈ 0) drops to 17–20 fps in both normal
flight view and map view, with `OrbitLineRenderer`'s vessel-orbit pass consuming 40–120 ms of a
50–60 ms frame. An elliptical orbit under the same conditions does not exhibit this — the frame
cost was measured at under 0.1 ms for the identical code path.

### Root cause, established by direct measurement and a falsification test

`RailsPropagator.Step` (`sim/Vessel/RailsPropagator.cs:20-51`) advances a coasting vessel by:

1. Evaluating the *stored* orbital elements at the new time via `TwoBody.StateFromElements` to get
   a state vector.
2. Immediately converting that state vector back into a **fresh** set of orbital elements via
   `RebindAtInertial` → `SphereOfInfluence.TransitionToBody` (`sim/Vessel/RailsPropagator.cs:225-247`).

This elements→state→elements round trip runs on **every physics tick**, unconditionally, even when
the vessel stays within the same sphere of influence and no burn was applied — cases where nothing
about the orbit has physically changed and the round trip is pure overhead. The round trip is not
bit-exact: `Matches` (a cache-lookup helper in `OrbitLineRenderer`) recorded per-tick differences of
0.0007–0.006 relative in the re-derived argument of periapsis (`ω`) on a genuinely circular orbit,
and a peak of 1.0 relative (the angle wrapped) across one test session.

**Why circular orbits specifically:** argument of periapsis is a rotation *within the orbital
plane, measured from periapsis*. On a circular orbit there is no periapsis — the quantity is
mathematically undefined, and `dω/de → ∞` as `e → 0`. Any round trip through a state vector, however
small its numerical error, produces an arbitrarily large and effectively directionless change in
the recovered `ω`. This was confirmed by a direct falsification test: spawning the same fixture
(`DemoFreePlaySession.TrySpawnOrbitalDockingPair`) with `e = 0.01` instead of `e = 0` made the stall
disappear entirely, with no other change.

**Why every orbit pays a hidden cost, not only circular ones:** the round trip runs regardless of
shape. On an eccentric orbit `ω` is well-conditioned, so the per-tick noise stays within
`OrbitLineRenderer`'s cache tolerance and the frame-time symptom never appears — but the vessel's
`a, e, i, Ω, ω` are still being needlessly re-derived and perturbed by noise every tick. That noise
is currently invisible because nothing else in the codebase compares consecutive ticks' elements the
way the renderer's cache does — but it is real drift being introduced into the sim's own state on a
schedule with no physical justification.

### Why the round trip exists, and why it is unnecessary for a coasting vessel

`RebindAtInertial` calls `SphereOfInfluence.SelectDominant` to determine which body should be
dominant, then re-elementises about that body. This is essential and correct **at an SOI
transition** — the dominant body has changed, and there is no way to express the new state in the
old elements. But `Step` runs this same expensive, lossy path on *every* tick, including the vast
majority where the dominant body does not change at all.

For a coasting two-body orbit under a fixed attractor, `a, e, i, Ω, ω` are constants of the motion —
only the body's position *along* that fixed ellipse changes with time, and `TwoBody.StateFromElements`
already computes that correctly from the elements' own stored `Epoch` and `MeanAnomaly` without
touching shape or orientation at all. Re-deriving shape every tick adds no fidelity; it only adds
cost and noise.

## Solution

In `RailsPropagator.Step`, check whether `SphereOfInfluence.SelectDominant` returns the **same**
body id the vessel already has, using the newly-computed state vector's position. When it does,
skip `RebindAtInertial` entirely and construct the new `RailsVessel` with the vessel's **existing**
`Elements` (unchanged) and only the advanced `UniversalTime`. `RebindAtInertial` runs only on an
actual SOI transition, which is the one case it was designed for and the only case where it is
mathematically necessary.

### What must not change

- **Burn application is untouched.** `ApplyImpulsiveDeltaV`/`ApplyImpulsiveDeltaVLocal` call
  `RebindAtInertial` directly, not through `Step`'s coast path — a burn always re-elementises,
  correctly, because the orbit has actually changed. This plan does not touch that code path.
- **SOI transitions are untouched.** The moment `SelectDominant` disagrees with the vessel's current
  dominant body, the existing full round trip still runs exactly as before.
- **The propagated position is unaffected either way.** Whether or not the elements are refreshed,
  `TwoBody.StateFromElements` is what produces the position/velocity actually used; this change only
  decides whether the *shape record* gets rewritten from a lossy round trip afterward.

### Precision suite implication — expected to improve, must be confirmed rather than assumed

The project's own risk register (`00-project-plan.md` §8) flags "Precision bugs at the sim/render
seam" and a general precision suite. Freezing elements between SOI transitions removes a source of
compounding per-tick error rather than introducing one — but "expected to improve" is a claim to
verify, not assert. Any existing precision/regression test that currently passes only *because* of
per-tick re-elementisation (e.g. one relying on error decaying back toward a reference rather than
staying exactly fixed) must be re-examined, not silently left green.

### Rejected alternative

Widening `OrbitLineRenderer`'s cache-comparison tolerance (the mitigation this investigation started
with) was tried and rejected: there is no tolerance that survives `ω`'s divergence at `e → 0`, since
the error is unbounded in the limit, not merely large. It also would have left the underlying waste
and noise-injection in place for every other orbit shape, fixing only the visible symptom.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/RailsPropagator.cs` | Modify | `Step` skips `RebindAtInertial` when the dominant body is unchanged; keeps existing `Elements`, advances `UniversalTime` only |
| `tests/Periapsis.Sim.Tests/RailsStepTests.cs` | Modify | Cover the skip path and confirm SOI transitions still re-elementise |
| `tests/Periapsis.Sim.Tests/PropagateRailsTests.cs` | Modify or confirm | Multi-step propagation across many ticks must still match position/velocity to existing tolerances |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | No change expected | The tolerance-based cache fix already landed in 033's work stays; this plan removes the condition that was defeating it, not the fix itself |
| `docs/00-project-plan.md` | Modify | Record 034 and the finding |

## Implementation Order

1. **`RailsPropagator.Step` fix.** The dominant-body check and conditional skip. Small, isolated
   change with an obvious rollback.
2. **Unit tests.** Cover the skip path, the still-required SOI-transition path, and a multi-tick
   coast that would previously have drifted `ω` and now must not.
3. **Precision suite pass.** Run the full sim suite; investigate rather than dismiss any test whose
   pass condition turns out to have depended on the old per-tick noise.
4. **`sync-plugins.ps1`** — this touches `sim/`; Unity sees the plugin DLLs, not the source.
5. **In-Editor confirmation.** Spawn the F5 docking pair (genuinely circular) and confirm frame rate
   holds; confirm an eccentric orbit is unaffected; confirm a manoeuvre burn and an SOI transition
   still behave correctly.

## Verification

### Unit (sim, delegable)

| Test | Asserts |
|---|---|
| **Skip path taken when dominant body unchanged** | After one `Step` on a coasting vessel with no SOI boundary nearby, the returned vessel's `Elements` are the **same instance or bit-identical values** as before the step — not merely close |
| **SOI transition still re-elementises** | A vessel approaching a moon's sphere of influence still gets fresh elements about the new body at the crossing tick — unchanged behaviour, asserted against a case that already crosses in the existing suite |
| **Position/velocity unaffected** | Propagating N ticks produces the same position and velocity (within existing numeric tolerance) as the pre-fix path, on both a circular and an eccentric test orbit — the fix must be invisible to trajectory, only to the stored shape record |
| **No `ω` drift on a circular orbit over many ticks** | The specific regression this plan exists to fix: step a circular orbit (e ≈ 0) forward 1000+ times and assert `Elements.ArgumentOfPeriapsis` is unchanged — this test must fail against the current code and pass after |
| **Existing precision/regression suite** | Full pass, with any newly-failing test investigated for a real dependency on the old noise rather than reflexively adjusted to pass |

Report the sim suite denominator before and after (1023 of 1023 before this work).

### In-Editor (cannot be delegated)

| Check | Expected |
|---|---|
| F5 docking pair frame rate | Holds at full rate instead of collapsing to ~18 fps |
| Eccentric orbit frame rate | Unaffected (already fine; confirms no regression) |
| Manoeuvre burn on a circular orbit | Still applies correctly and the orbit still visibly changes shape — confirms the burn path (which bypasses `Step`) is untouched |
| SOI transition (leaving a body's sphere of influence) | Still re-elementises and renders correctly on the new body |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A precision test implicitly depends on per-tick re-elementisation | Medium | Explicit suite pass in the implementation order, not assumed; investigate rather than patch around any failure |
| `SelectDominant` itself has a cost paid every tick regardless | Low | Already paid today inside the round trip this plan mostly removes; net cost strictly decreases |
| Missed a second call site with the same round-trip pattern | Low | `ApplyImpulsiveDeltaV`/`ApplyImpulsiveDeltaVLocal` deliberately keep re-elementising (correct, burns change the orbit) — scope is `Step` only, stated explicitly so a future pass does not "fix" those too |
| Floating-point identity check (`Elements` unchanged) is itself fragile | Low | Assert on the reference/values immediately after the fix, not via a tolerance — there is no round trip in the skip path, so the values should be exactly the ones already stored |

## Future Enhancements

1. **Extend the same reasoning to `Epoch`/`MeanAnomaly` handling** if any other consumer is found
   comparing those across ticks the way `OrbitLineRenderer` compared shape.
2. **A regression test asserting zero cumulative drift** in `a, e, i, Ω, ω` across an arbitrarily
   long coast, as a standing precision invariant rather than a one-off check tied to this plan.
