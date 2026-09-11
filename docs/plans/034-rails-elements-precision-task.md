# 034-rails-elements-precision-task.md — Implementation task

Read `docs/plans/034-rails-elements-precision.md` for full context. This is a small, surgical sim
fix with a large investigation behind it — read the plan's "Root cause" section before touching
anything; it explains *why* the fix is safe, which matters because you'll be tempted to widen scope.

## Context files to read first

| File | Why |
|---|---|
| `sim/Vessel/RailsPropagator.cs:20-51` | `Step` — the method you're changing |
| `sim/Vessel/RailsPropagator.cs:225-247` | `RebindAtInertial` — the round trip being conditionally skipped |
| `sim/Bodies/SphereOfInfluence.cs` | `SelectDominant` — what you'll call to detect a transition |
| `sim/Vessel/RailsVessel.cs` | The type you're constructing; note `Elements` setter runs `elements with { BodyRefId = dominantBodyId }` in the constructor |
| `sim/Orbit/OrbitalElements.cs` | Confirms `Epoch`/`MeanAnomaly` are stored on the elements themselves — this is why unchanged elements still propagate correctly forward in time |
| `tests/Periapsis.Sim.Tests/RailsStepTests.cs` | Existing coverage of `Step` — read every test here before adding yours |
| `tests/Periapsis.Sim.Tests/PropagateRailsTests.cs` | Multi-step propagation coverage |
| `sim/Vessel/RailsPropagator.cs:82-114` (`ApplyImpulsiveDeltaV`) | **Do not touch.** Confirms burns call `RebindAtInertial` directly, bypassing `Step` — this is correct and out of scope |

## The fix

In `Step`, after computing `rel`/`inertial` (the propagated state at `ut1`) exactly as today, check
whether `SphereOfInfluence.SelectDominant(bodies, inertial.Position, bodyPositionsInertial)` returns
the same id as `vessel.DominantBodyId`.

- **If it does not** (an SOI transition): call `RebindAtInertial` exactly as today. No behaviour
  change on this path.
- **If it does** (the common case — no transition): skip `RebindAtInertial`. Construct the returned
  `RailsVessel` directly with the vessel's **existing** `Elements` (do not recompute or copy-modify
  them) and `UniversalTime = ut1`.

This means `Step` computes `SelectDominant` on every call regardless of branch — that's fine, it's a
cheap lookup already paid for inside the round trip you're now sometimes skipping, so the net cost
strictly decreases.

Do not touch `ApplyImpulsiveDeltaV`, `ApplyImpulsiveDeltaVLocal`, `PreviewManoeuvre`, or
`ExecuteManoeuvre` — they call `RebindAtInertial` directly for a real orbital change (a burn) and
must keep doing so unconditionally.

## Tests

Add to `tests/Periapsis.Sim.Tests/RailsStepTests.cs` (or a new file if that one's fixtures don't fit
cleanly — match existing style either way):

1. **Skip path taken when dominant body unchanged.** One `Step` on a vessel comfortably inside a
   body's SOI (no boundary nearby). Assert the returned vessel's `Elements` are bit-identical to the
   input vessel's `Elements` (same values on every field — `SemiMajorAxis`, `Eccentricity`,
   `Inclination`, `LongitudeOfAscendingNode`, `ArgumentOfPeriapsis`, `MeanAnomaly`, `Epoch`). Only
   `UniversalTime` should differ.
2. **SOI transition still re-elementises.** Find or construct a case that crosses into or out of a
   body's SOI within one `Step` call (there should be a precedent in the existing rails/SOI test
   files — check `PropagateRailsTests.cs` and any SOI-transition tests already in the suite). Assert
   `DominantBodyId` changes and the elements are NOT simply carried over (they should differ,
   reflecting the new dominant body).
3. **Position/velocity unaffected.** Propagate the same starting vessel N ticks (both a circular,
   e≈0, and an eccentric test orbit) and assert the resulting position/velocity match what the
   pre-fix code would have produced, within whatever numeric tolerance the existing suite already
   uses for this kind of comparison — find the established tolerance convention in
   `PropagateRailsTests.cs` rather than inventing a new one.
4. **The regression this plan exists to fix.** Step a circular orbit (e < 1e-6, matching the F5
   fixture's shape) forward at least 1000 times. Assert `ArgumentOfPeriapsis` is bit-identical to its
   starting value at the end. **This test must fail against the pre-fix code and pass after** —
   confirm that by running it before making the `Step` change, observing the failure, then
   implementing the fix.

## Full suite

Run `dotnet test tests/Periapsis.Sim.Tests/Periapsis.Sim.Tests.csproj`. It was **1023 of 1023**
passing before this work. It must still be, plus your new tests — with one exception: if an
*existing* test fails after your change, do not simply adjust its assertion to match new output.
Read what it's actually asserting. If it was relying on the old per-tick noise (e.g. asserting that
some error term decays rather than staying exactly zero), that's a sign the old behaviour was masking
something, and the plan's "precision suite implication" section is what to read next. Report any such
case in full rather than quietly patching it.

## Resync plugins

Run `unity/sync-plugins.ps1` after the sim change and tests are green. This touches `sim/`, so the
Unity Editor sees the plugin DLL, not the source, until this runs.

## Acceptance criteria

- [ ] `Step` skips `RebindAtInertial` exactly when `SelectDominant` agrees with the vessel's current `DominantBodyId`
- [ ] On the skip path, returned `Elements` are bit-identical to the input, only `UniversalTime` differs
- [ ] SOI transition path is completely unchanged — same call, same behaviour
- [ ] `ApplyImpulsiveDeltaV`/`ApplyImpulsiveDeltaVLocal`/`PreviewManoeuvre`/`ExecuteManoeuvre` not touched
- [ ] New circular-orbit regression test fails before the fix, passes after — confirm both, don't assert it
- [ ] Position/velocity unaffected within existing tolerances on both circular and eccentric test orbits
- [ ] Full sim suite green (≥1023 + new tests) — report the number; any pre-existing test that newly fails is investigated and reported, not silently adjusted
- [ ] `unity/sync-plugins.ps1` run after the sim change
- [ ] `sim/` has zero `UnityEngine` references (unchanged — you're not adding any)

## Stop before committing

Do not commit. Report what you did, the exact sim suite numbers before and after, and confirmation
that the regression test genuinely failed pre-fix (state what the failure was, not just that you
"verified" it). In-Editor confirmation (F5 fixture frame rate, eccentric-orbit frame rate, a burn on
a circular orbit, an SOI transition) cannot be performed by you — list those as outstanding for a
human.
